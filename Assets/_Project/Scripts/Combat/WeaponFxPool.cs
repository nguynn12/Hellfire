// Script: WeaponFxPool.cs
// Mục đích: Quản lý Object Pool tập trung cho toàn bộ hiệu ứng bắn súng chuẩn Juice AAA:
//           - Short Tracers with speed jitter
//           - Snappy Muzzle Flash with random Z rotation
//           - FIFO Shell Casing Ejection (tối đa 100 vỏ, tự sleep physics)
//           - Persistent Bullet Decals Ring Buffer (tối đa 150 vết đạn vĩnh viễn)
//           - Sparks & Flesh Impact Particles
//           - Đạt chuẩn 0 Bytes GC Allocation mỗi frame.
// Môi trường thực thi: Client (hiệu ứng hình ảnh & âm thanh cục bộ).

using System.Collections.Generic;
using UnityEngine;

namespace Hellfire.Combat
{
    [DisallowMultipleComponent]
    public class WeaponFxPool : MonoBehaviour
    {
        private struct TracerPlayback
        {
            public LineRenderer Line;
            public Vector3 Start;
            public Vector3 End;
            public Vector3 Direction;
            public float TotalDistance;
            public float ElapsedDistance;
            public float Speed;
            public float TracerLength;
            public float Remaining;
            public bool Animated;
        }

        private struct TimedPooledObject
        {
            public GameObject Object;
            public float Remaining;
            public Queue<GameObject> Pool;
        }

        private struct ShellSleepTimer
        {
            public GameObject Shell;
            public int Generation;
            public float SleepRemaining;
            public float DespawnRemaining;
            public bool IsSleeping;
        }

        private struct DecalRingEntry
        {
            public GameObject Decal;
            public int Generation;
        }

        private struct DecalLifeTimer
        {
            public GameObject Decal;
            public int Generation;
            public float Remaining;
        }

        public static WeaponFxPool Instance { get; private set; }

        [Header("Shell Lifecycle")]
        [SerializeField] private float _shellLifeTime = 3f;

        [Header("Decal Lifecycle")]
        [SerializeField] private float _bulletHoleLifeTime = 3f;

        private const int MAX_ACTIVE_SHELLS = 100;
        private const int MAX_ACTIVE_DECALS = 150;
        private const float SHELL_SLEEP_DELAY = 1.4f;

        private static Material _sharedTracerMaterial;
        private static Material _sharedSparkMaterial;
        private static Material _sharedFleshMaterial;
        private static Material _sharedBrassMaterial;
        private static Material _sharedDecalMaterial;

        // Pools
        private readonly Queue<LineRenderer> _tracerPool = new Queue<LineRenderer>();
        private readonly Queue<GameObject> _muzzleFlashPool = new Queue<GameObject>();
        private readonly Queue<GameObject> _impactAudioPool = new Queue<GameObject>();
        private readonly Queue<GameObject> _sparkImpactPool = new Queue<GameObject>();
        private readonly Queue<GameObject> _fleshImpactPool = new Queue<GameObject>();
        private readonly Queue<GameObject> _shellPool = new Queue<GameObject>();
        private readonly Queue<GameObject> _activeShells = new Queue<GameObject>();
        private readonly Queue<GameObject> _decalPool = new Queue<GameObject>();
        private readonly Queue<DecalRingEntry> _activeDecals = new Queue<DecalRingEntry>();
        private readonly Dictionary<GameObject, int> _decalGenerations = new Dictionary<GameObject, int>(MAX_ACTIVE_DECALS);
        private readonly List<DecalLifeTimer> _decalLifeTimers = new List<DecalLifeTimer>(64);
        private int _activeDecalCount;
        private readonly Dictionary<GameObject, Queue<GameObject>> _customShellPools = new Dictionary<GameObject, Queue<GameObject>>();
        private readonly Dictionary<GameObject, GameObject> _customShellSourceByInstance = new Dictionary<GameObject, GameObject>();
        private readonly Dictionary<GameObject, int> _shellGenerations = new Dictionary<GameObject, int>();
        private readonly Dictionary<GameObject, Queue<GameObject>> _customDecalPools = new Dictionary<GameObject, Queue<GameObject>>();
        private readonly Dictionary<GameObject, GameObject> _customDecalSourceByInstance = new Dictionary<GameObject, GameObject>();
        private readonly Dictionary<GameObject, Queue<GameObject>> _customMuzzlePools = new Dictionary<GameObject, Queue<GameObject>>();
        private readonly Dictionary<GameObject, GameObject> _customMuzzleSourceByInstance = new Dictionary<GameObject, GameObject>();
        private readonly Dictionary<GameObject, Queue<GameObject>> _customImpactPools = new Dictionary<GameObject, Queue<GameObject>>();
        private readonly Dictionary<GameObject, GameObject> _customImpactSourceByInstance = new Dictionary<GameObject, GameObject>();
        private readonly List<TracerPlayback> _activeTracers = new List<TracerPlayback>(32);
        private readonly List<TimedPooledObject> _activeTimedObjects = new List<TimedPooledObject>(64);
        private readonly List<ShellSleepTimer> _shellSleepTimers = new List<ShellSleepTimer>(64);

        private Transform _poolRoot;
        private Transform _decalsRoot;
        private Transform _shellsRoot;

        private void Update()
        {
            UpdateTracers();
            UpdateTimedObjects();
            UpdateShellSleepTimers();
            UpdateDecalLifeTimers();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            _poolRoot = new GameObject("[WeaponFxPool_Root]").transform;
            _poolRoot.SetParent(transform);

            _decalsRoot = new GameObject("[Decals_Root]").transform;
            _decalsRoot.SetParent(_poolRoot);

            _shellsRoot = new GameObject("[Shells_Root]").transform;
            _shellsRoot.SetParent(_poolRoot);

            InitSharedMaterials();
            PrewarmPools();
        }

        public static WeaponFxPool GetOrCreate()
        {
            if (Instance == null)
            {
                var go = new GameObject("WeaponFxPool");
                Instance = go.AddComponent<WeaponFxPool>();
                DontDestroyOnLoad(go);
            }
            return Instance;
        }

        private static void InitSharedMaterials()
        {
            Shader defaultShader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");

            if (_sharedTracerMaterial == null)
            {
                _sharedTracerMaterial = new Material(defaultShader)
                {
                    color = new Color(1f, 0.90f, 0.45f, 1f)
                };
            }

            if (_sharedSparkMaterial == null)
            {
                _sharedSparkMaterial = new Material(defaultShader)
                {
                    color = new Color(1f, 0.85f, 0.3f, 1f)
                };
            }

            if (_sharedFleshMaterial == null)
            {
                _sharedFleshMaterial = new Material(defaultShader)
                {
                    color = new Color(0.9f, 0.12f, 0.12f, 1f)
                };
            }

            if (_sharedBrassMaterial == null)
            {
                Shader standardShader = Shader.Find("Universal Render Pipeline/Lit") ?? defaultShader;
                _sharedBrassMaterial = new Material(standardShader)
                {
                    color = new Color(0.85f, 0.72f, 0.32f, 1f)
                };
            }

            if (_sharedDecalMaterial == null)
            {
                _sharedDecalMaterial = new Material(defaultShader)
                {
                    color = new Color(0.12f, 0.12f, 0.14f, 0.92f)
                };
            }
        }

        private void PrewarmPools()
        {
            for (int i = 0; i < 25; i++)
            {
                _tracerPool.Enqueue(CreateNewTracer());
                _muzzleFlashPool.Enqueue(CreateNewMuzzleFlash());
                _sparkImpactPool.Enqueue(CreateNewSparkImpact());
                _fleshImpactPool.Enqueue(CreateNewFleshImpact());
                _shellPool.Enqueue(CreateNewShell());
            }

            for (int i = 0; i < 50; i++)
            {
                _decalPool.Enqueue(CreateNewDecal());
            }
        }

        // ================= 1. TRACER POOL (SHORT TRACERS WITH JITTER) =================

        private LineRenderer CreateNewTracer()
        {
            var go = new GameObject("PooledTracer");
            go.transform.SetParent(_poolRoot);
            var line = go.AddComponent<LineRenderer>();
            line.startWidth = 0.04f;
            line.endWidth = 0.015f;
            line.positionCount = 2;
            line.sharedMaterial = _sharedTracerMaterial;
            line.startColor = new Color(1f, 0.95f, 0.5f, 0.95f);
            line.endColor = new Color(1f, 0.45f, 0.15f, 0.25f);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            go.SetActive(false);
            return line;
        }

        public void PlayTracer(Vector3 start, Vector3 end, float duration = 0.045f)
        {
            LineRenderer line = (_tracerPool.Count > 0) ? _tracerPool.Dequeue() : CreateNewTracer();
            if (line == null) return;

            line.gameObject.SetActive(true);
            line.SetPosition(0, start);
            line.SetPosition(1, end);
            _activeTracers.Add(new TracerPlayback
            {
                Line = line,
                Remaining = Mathf.Max(0f, duration)
            });
        }

        public void PlayShortTracer(Vector3 start, Vector3 end, float baseSpeed = 160f, float tracerLength = 3.5f, float jitterPercent = 0.10f)
        {
            LineRenderer line = (_tracerPool.Count > 0) ? _tracerPool.Dequeue() : CreateNewTracer();
            if (line == null) return;

            line.gameObject.SetActive(true);
            line.SetPosition(0, start);
            line.SetPosition(1, start);
            float speedJitter = 1.0f + Random.Range(-jitterPercent, jitterPercent);
            float finalSpeed = Mathf.Max(40f, baseSpeed * speedJitter);
            float totalDist = Vector3.Distance(start, end);
            if (totalDist <= 0.01f)
            {
                RecycleTracer(line);
                return;
            }

            Vector3 direction = (end - start).normalized;
            _activeTracers.Add(new TracerPlayback
            {
                Line = line,
                Start = start,
                End = end,
                Direction = direction,
                TotalDistance = totalDist,
                Speed = finalSpeed,
                TracerLength = tracerLength,
                Animated = true
            });
        }

        private void UpdateTracers()
        {
            float deltaTime = Time.deltaTime;
            for (int i = _activeTracers.Count - 1; i >= 0; i--)
            {
                TracerPlayback tracer = _activeTracers[i];
                if (tracer.Line == null)
                {
                    RemoveTracerAt(i);
                    continue;
                }

                if (!tracer.Animated)
                {
                    tracer.Remaining -= deltaTime;
                    if (tracer.Remaining <= 0f)
                    {
                        RecycleTracer(tracer.Line);
                        RemoveTracerAt(i);
                    }
                    else
                    {
                        _activeTracers[i] = tracer;
                    }
                    continue;
                }

                float currentDistance = tracer.ElapsedDistance + tracer.Speed * deltaTime;
                float headDistance = Mathf.Min(currentDistance, tracer.TotalDistance);
                float tailDistance = Mathf.Max(0f, headDistance - tracer.TracerLength);
                tracer.Line.SetPosition(0, tracer.Start + tracer.Direction * tailDistance);
                tracer.Line.SetPosition(1, tracer.Start + tracer.Direction * headDistance);
                tracer.ElapsedDistance = headDistance;

                if (headDistance >= tracer.TotalDistance)
                {
                    RecycleTracer(tracer.Line);
                    RemoveTracerAt(i);
                }
                else
                {
                    _activeTracers[i] = tracer;
                }
            }
        }

        private void RemoveTracerAt(int index)
        {
            int lastIndex = _activeTracers.Count - 1;
            _activeTracers[index] = _activeTracers[lastIndex];
            _activeTracers.RemoveAt(lastIndex);
        }

        private void RecycleTracer(LineRenderer line)
        {
            if (line != null)
            {
                line.gameObject.SetActive(false);
                line.transform.SetParent(_poolRoot);
                _tracerPool.Enqueue(line);
            }
        }

        // ================= 2. MUZZLE FLASH POOL (RANDOM Z ROTATION & FAST EXPIRY) =================

        private GameObject CreateNewMuzzleFlash()
        {
            var flashObj = new GameObject("PooledMuzzleFlash");
            flashObj.transform.SetParent(_poolRoot);

            var light = flashObj.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.85f, 0.4f);
            light.range = 3.5f;
            light.intensity = 2.8f;
            light.shadows = LightShadows.None;

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "FlashMesh";
            quad.transform.SetParent(flashObj.transform);
            quad.transform.localPosition = Vector3.forward * 0.05f;
            quad.transform.localScale = Vector3.one * 0.22f;
            var col = quad.GetComponent<Collider>();
            if (col != null) Destroy(col);
            var rend = quad.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.sharedMaterial = _sharedSparkMaterial;
            }

            flashObj.SetActive(false);
            return flashObj;
        }

        private GameObject CreateNewImpactAudioSource()
        {
            var audioObject = new GameObject("PooledImpactAudioSource");
            audioObject.transform.SetParent(_poolRoot);
            var source = audioObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            audioObject.SetActive(false);
            return audioObject;
        }

        public void PlayImpactAudio(AudioClip clip, Vector3 position, float volume)
        {
            if (clip == null) return;

            GameObject audioObject = _impactAudioPool.Count > 0 ? _impactAudioPool.Dequeue() : CreateNewImpactAudioSource();
            AudioSource source = audioObject.GetComponent<AudioSource>();
            audioObject.transform.position = position;
            audioObject.SetActive(true);
            source.PlayOneShot(clip, volume);
            _activeTimedObjects.Add(new TimedPooledObject
            {
                Object = audioObject,
                Remaining = Mathf.Max(0.05f, clip.length),
                Pool = _impactAudioPool
            });
        }

        public void PlayMuzzleFlash(Transform muzzlePoint, GameObject customPrefab = null, float duration = 0.04f)
        {
            if (muzzlePoint == null) return;

            if (customPrefab != null)
            {
                Queue<GameObject> customPool = GetOrCreatePrefabPool(customPrefab, _customMuzzlePools);
                GameObject custom = GetPrefabObject(customPrefab, customPool, _customMuzzleSourceByInstance);
                custom.transform.SetParent(muzzlePoint, false);
                custom.transform.localPosition = Vector3.zero;
                custom.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                custom.SetActive(true);
                _activeTimedObjects.Add(new TimedPooledObject { Object = custom, Remaining = Mathf.Max(0.02f, duration), Pool = customPool });
                return;
            }

            GameObject flash = (_muzzleFlashPool.Count > 0) ? _muzzleFlashPool.Dequeue() : CreateNewMuzzleFlash();
            if (flash == null) return;

            flash.transform.SetParent(muzzlePoint);
            flash.transform.localPosition = Vector3.zero;
            // Xoay ngẫu nhiên góc Z để chớp lửa biến đổi sống động
            flash.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            flash.SetActive(true);

            _activeTimedObjects.Add(new TimedPooledObject { Object = flash, Remaining = Mathf.Max(0.02f, duration), Pool = _muzzleFlashPool });
        }

        private static Queue<GameObject> GetOrCreatePrefabPool(GameObject prefab, Dictionary<GameObject, Queue<GameObject>> pools)
        {
            if (!pools.TryGetValue(prefab, out var pool))
            {
                pool = new Queue<GameObject>();
                pools.Add(prefab, pool);
            }
            return pool;
        }

        private GameObject GetPrefabObject(GameObject prefab, Queue<GameObject> pool, Dictionary<GameObject, GameObject> sourceByInstance)
        {
            GameObject instance = pool.Count > 0 ? pool.Dequeue() : Instantiate(prefab, _poolRoot);
            sourceByInstance[instance] = prefab;
            return instance;
        }

        private void UpdateTimedObjects()
        {
            float deltaTime = Time.deltaTime;
            for (int i = _activeTimedObjects.Count - 1; i >= 0; i--)
            {
                TimedPooledObject timed = _activeTimedObjects[i];
                timed.Remaining -= deltaTime;
                if (timed.Remaining > 0f)
                {
                    _activeTimedObjects[i] = timed;
                    continue;
                }

                if (timed.Object != null)
                {
                    timed.Object.SetActive(false);
                    timed.Object.transform.SetParent(_poolRoot);
                    timed.Pool.Enqueue(timed.Object);
                }

                int lastIndex = _activeTimedObjects.Count - 1;
                _activeTimedObjects[i] = _activeTimedObjects[lastIndex];
                _activeTimedObjects.RemoveAt(lastIndex);
            }
        }

        // ================= 3. SHELL CASING EJECTION POOL (FIFO MAX 100) =================

        private GameObject CreateNewShell()
        {
            var shell = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shell.name = "PooledShellCasing";
            shell.transform.SetParent(_shellsRoot);
            shell.transform.localScale = new Vector3(0.02f, 0.045f, 0.02f);

            var rend = shell.GetComponent<Renderer>();
            if (rend != null) rend.sharedMaterial = _sharedBrassMaterial;

            var col = shell.GetComponent<Collider>();
            if (col != null)
            {
                col.isTrigger = false;
            }

            var rb = shell.GetComponent<Rigidbody>();
            if (rb == null)
            {
                rb = shell.AddComponent<Rigidbody>();
            }

            if (rb != null)
            {
                rb.mass = 0.08f;
                rb.linearDamping = 0.2f;
                rb.angularDamping = 0.5f;
                rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            }

            shell.SetActive(false);
            return shell;
        }

        public void EjectShell(Vector3 spawnPos, Vector3 forwardDir, Vector3 rightDir, Vector3 upDir, Vector3 baseVelocity, GameObject customPrefab = null)
        {
            // Dọn các vỏ đã tự thu hồi sau 3s ra khỏi hàng đợi trước khi kiểm tra giới hạn FIFO
            while (_activeShells.Count > 0)
            {
                var front = _activeShells.Peek();
                if (front == null || !front.activeSelf)
                {
                    _activeShells.Dequeue();
                }
                else
                {
                    break;
                }
            }

            // Kiểm tra giới hạn tối đa 100 vỏ đạn (FIFO: Tái sử dụng vỏ cũ nhất)
            while (_activeShells.Count >= MAX_ACTIVE_SHELLS)
            {
                var oldest = _activeShells.Dequeue();
                RecycleShell(oldest);
            }

            Queue<GameObject> shellPool = customPrefab != null
                ? GetOrCreatePrefabPool(customPrefab, _customShellPools)
                : _shellPool;
            GameObject shell = customPrefab != null
                ? GetPrefabObject(customPrefab, shellPool, _customShellSourceByInstance)
                : (shellPool.Count > 0 ? shellPool.Dequeue() : CreateNewShell());
            if (shell == null) return;

            shell.transform.SetParent(_shellsRoot);
            shell.transform.position = spawnPos;
            shell.transform.rotation = Quaternion.LookRotation(forwardDir, upDir);
            shell.SetActive(true);

            var rb = shell.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;

                // Văng sang ngang bên phải với góc tản ngẫu nhiên
                Vector3 ejectionVel = rightDir * baseVelocity.x
                                    + upDir * baseVelocity.y
                                    + forwardDir * (baseVelocity.z + Random.Range(-0.5f, 0.5f));
                rb.linearVelocity = ejectionVel;
                rb.angularVelocity = Random.insideUnitSphere * 28f;
            }

            _activeShells.Enqueue(shell);
            int generation = _shellGenerations.TryGetValue(shell, out int previousGeneration) ? previousGeneration + 1 : 1;
            _shellGenerations[shell] = generation;
            float lifeTime = Mathf.Max(0.1f, _shellLifeTime);
            _shellSleepTimers.Add(new ShellSleepTimer
            {
                Shell = shell,
                Generation = generation,
                SleepRemaining = Mathf.Min(SHELL_SLEEP_DELAY, lifeTime),
                DespawnRemaining = lifeTime,
                IsSleeping = false
            });
        }

        private void RecycleShell(GameObject shell)
        {
            if (shell == null || !shell.activeSelf) return;

            var rb = shell.GetComponent<Rigidbody>();
            if (rb != null)
            {
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.isKinematic = false;
            }

            shell.SetActive(false);
            shell.transform.SetParent(_shellsRoot);
            if (_customShellSourceByInstance.TryGetValue(shell, out GameObject sourcePrefab))
            {
                GetOrCreatePrefabPool(sourcePrefab, _customShellPools).Enqueue(shell);
            }
            else
            {
                _shellPool.Enqueue(shell);
            }

            _shellGenerations[shell] = _shellGenerations.TryGetValue(shell, out int generation) ? generation + 1 : 1;
        }

        private void UpdateShellSleepTimers()
        {
            float deltaTime = Time.deltaTime;
            for (int i = _shellSleepTimers.Count - 1; i >= 0; i--)
            {
                ShellSleepTimer timer = _shellSleepTimers[i];
                bool isValid = timer.Shell != null && timer.Shell.activeInHierarchy &&
                               _shellGenerations.TryGetValue(timer.Shell, out int currentGeneration) &&
                               currentGeneration == timer.Generation;
                if (!isValid)
                {
                    int lastInvalid = _shellSleepTimers.Count - 1;
                    _shellSleepTimers[i] = _shellSleepTimers[lastInvalid];
                    _shellSleepTimers.RemoveAt(lastInvalid);
                    continue;
                }

                timer.DespawnRemaining -= deltaTime;
                if (timer.DespawnRemaining <= 0f)
                {
                    RecycleShell(timer.Shell);
                    int lastExpired = _shellSleepTimers.Count - 1;
                    _shellSleepTimers[i] = _shellSleepTimers[lastExpired];
                    _shellSleepTimers.RemoveAt(lastExpired);
                    continue;
                }

                if (!timer.IsSleeping)
                {
                    timer.SleepRemaining -= deltaTime;
                    if (timer.SleepRemaining <= 0f)
                    {
                        Rigidbody rb = timer.Shell.GetComponent<Rigidbody>();
                        if (rb != null)
                        {
                            if (!rb.isKinematic)
                            {
                                rb.linearVelocity = Vector3.zero;
                                rb.angularVelocity = Vector3.zero;
                            }
                            // Chuyển sang isKinematic để triệt tiêu tải CPU của Physics engine trước khi thu hồi
                            rb.isKinematic = true;
                        }
                        timer.IsSleeping = true;
                    }
                }

                _shellSleepTimers[i] = timer;
            }
        }

        // ================= 4. PERSISTENT BULLET DECALS (RING BUFFER MAX 150) =================

        private GameObject CreateNewDecal()
        {
            var decal = GameObject.CreatePrimitive(PrimitiveType.Quad);
            decal.name = "PooledBulletDecal";
            decal.transform.SetParent(_decalsRoot);
            decal.transform.localScale = Vector3.one * 0.12f;

            var col = decal.GetComponent<Collider>();
            if (col != null) Destroy(col);

            var rend = decal.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.sharedMaterial = _sharedDecalMaterial;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }

            decal.SetActive(false);
            return decal;
        }

        public void SpawnBulletDecal(Vector3 pos, Vector3 normal, Transform hitTransform = null, GameObject customPrefab = null)
        {
            // Ring Buffer tối đa 150 vết đạn đang hiển thị đồng thời
            while (_activeDecalCount >= MAX_ACTIVE_DECALS && _activeDecals.Count > 0)
            {
                DecalRingEntry oldest = _activeDecals.Dequeue();
                if (oldest.Decal != null && oldest.Decal.activeSelf &&
                    _decalGenerations.TryGetValue(oldest.Decal, out int oldestGen) &&
                    oldestGen == oldest.Generation)
                {
                    RecycleDecal(oldest.Decal);
                }
            }

            Queue<GameObject> decalPool = customPrefab != null
                ? GetOrCreatePrefabPool(customPrefab, _customDecalPools)
                : _decalPool;
            GameObject decal = customPrefab != null
                ? GetPrefabObject(customPrefab, decalPool, _customDecalSourceByInstance)
                : (decalPool.Count > 0 ? decalPool.Dequeue() : CreateNewDecal());
            if (decal == null) return;

            // Offset normal 0.0025m để chống triệt để Z-fighting
            decal.transform.position = pos + normal * 0.0025f;
            decal.transform.rotation = Quaternion.LookRotation(-normal, Vector3.up);

            // Bám theo object bị bắn (nếu có) hoặc gắn vào Decals_Root
            if (hitTransform != null && !hitTransform.CompareTag("Player"))
            {
                decal.transform.SetParent(hitTransform, true);
            }
            else
            {
                decal.transform.SetParent(_decalsRoot, true);
            }

            int nextGeneration = _decalGenerations.TryGetValue(decal, out int currentGeneration)
                ? currentGeneration + 1
                : 1;
            _decalGenerations[decal] = nextGeneration;

            decal.SetActive(true);
            _activeDecalCount++;
            _activeDecals.Enqueue(new DecalRingEntry
            {
                Decal = decal,
                Generation = nextGeneration
            });

            if (_bulletHoleLifeTime > 0f)
            {
                _decalLifeTimers.Add(new DecalLifeTimer
                {
                    Decal = decal,
                    Generation = nextGeneration,
                    Remaining = _bulletHoleLifeTime
                });
            }
        }

        private void RecycleDecal(GameObject decal)
        {
            if (decal == null || !decal.activeSelf) return;

            decal.SetActive(false);
            decal.transform.SetParent(_decalsRoot, true);
            if (_activeDecalCount > 0) _activeDecalCount--;

            if (_customDecalSourceByInstance.TryGetValue(decal, out GameObject sourcePrefab))
            {
                GetOrCreatePrefabPool(sourcePrefab, _customDecalPools).Enqueue(decal);
            }
            else
            {
                _decalPool.Enqueue(decal);
            }

            _decalGenerations[decal] = _decalGenerations.TryGetValue(decal, out int generation) ? generation + 1 : 1;
        }

        private void UpdateDecalLifeTimers()
        {
            float deltaTime = Time.deltaTime;
            for (int i = _decalLifeTimers.Count - 1; i >= 0; i--)
            {
                DecalLifeTimer timer = _decalLifeTimers[i];
                bool isValid = timer.Decal != null && timer.Decal.activeInHierarchy &&
                               _decalGenerations.TryGetValue(timer.Decal, out int currentGeneration) &&
                               currentGeneration == timer.Generation;
                if (!isValid)
                {
                    int lastInvalid = _decalLifeTimers.Count - 1;
                    _decalLifeTimers[i] = _decalLifeTimers[lastInvalid];
                    _decalLifeTimers.RemoveAt(lastInvalid);
                    continue;
                }

                timer.Remaining -= deltaTime;
                if (timer.Remaining <= 0f)
                {
                    RecycleDecal(timer.Decal);
                    int lastExpired = _decalLifeTimers.Count - 1;
                    _decalLifeTimers[i] = _decalLifeTimers[lastExpired];
                    _decalLifeTimers.RemoveAt(lastExpired);
                    continue;
                }

                _decalLifeTimers[i] = timer;
            }
        }

        // ================= 5. IMPACT POOL (SPARKS & FLESH) =================

        private GameObject CreateNewSparkImpact()
        {
            var spark = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            spark.name = "PooledSparkImpact";
            spark.transform.SetParent(_poolRoot);
            spark.transform.localScale = Vector3.one * 0.08f;
            var col = spark.GetComponent<Collider>();
            if (col != null) Destroy(col);

            var rend = spark.GetComponent<Renderer>();
            if (rend != null) rend.sharedMaterial = _sharedSparkMaterial;

            spark.SetActive(false);
            return spark;
        }

        private GameObject CreateNewFleshImpact()
        {
            var flesh = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flesh.name = "PooledFleshImpact";
            flesh.transform.SetParent(_poolRoot);
            flesh.transform.localScale = Vector3.one * 0.12f;
            var col = flesh.GetComponent<Collider>();
            if (col != null) Destroy(col);

            var rend = flesh.GetComponent<Renderer>();
            if (rend != null) rend.sharedMaterial = _sharedFleshMaterial;

            flesh.SetActive(false);
            return flesh;
        }

        public void PlayImpact(Vector3 pos, Vector3 normal, bool isFlesh, GameObject customPrefab = null)
        {
            if (customPrefab != null)
            {
                Queue<GameObject> customPool = GetOrCreatePrefabPool(customPrefab, _customImpactPools);
                GameObject custom = GetPrefabObject(customPrefab, customPool, _customImpactSourceByInstance);
                custom.transform.SetParent(_poolRoot, true);
                custom.transform.position = pos;
                custom.transform.rotation = Quaternion.LookRotation(normal);
                custom.SetActive(true);
                _activeTimedObjects.Add(new TimedPooledObject { Object = custom, Remaining = 1.0f, Pool = customPool });
                return;
            }

            Queue<GameObject> targetPool = isFlesh ? _fleshImpactPool : _sparkImpactPool;
            GameObject impactObj = (targetPool.Count > 0) ? targetPool.Dequeue() : (isFlesh ? CreateNewFleshImpact() : CreateNewSparkImpact());
            if (impactObj == null) return;

            impactObj.transform.position = pos;
            impactObj.transform.rotation = Quaternion.LookRotation(normal);
            impactObj.SetActive(true);

            _activeTimedObjects.Add(new TimedPooledObject { Object = impactObj, Remaining = 0.15f, Pool = targetPool });
        }
    }
}
