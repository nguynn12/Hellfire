// Script: RangedZombieVisuals.cs
// Mục đích: Hiển thị quả cầu đang tụ lực, đạn bay và ánh lóe khi phóng.
// Môi trường thực thi: Client-side (nhận sự kiện từ Server qua ClientRpc).

using System.Collections;
using ExcavationGame.Combat;
using UnityEngine;

namespace ExcavationGame.AI
{
    [DisallowMultipleComponent]
    public class RangedZombieVisuals : MonoBehaviour
    {
        [Header("Muzzle Flash Light")]
        [SerializeField] private Color _muzzleFlashColor = new Color(1f, 0.3f, 0.1f);
        [SerializeField] private float _muzzleFlashRange = 3.5f;

        [Header("Projectile Prefab (Visual)")]
        [SerializeField] private GameObject _projectilePrefab;

        [Header("Animator & Character Rig")]
        [SerializeField] private Animator _animator;

        private UnityEngine.AI.NavMeshAgent _navAgent;
        private Health _health;
        private Transform _chargeOrb;
        private Transform _chargeHand;
        private bool _isCharging;
        private float _chargeStartedAt;
        private float _chargeDuration;
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int DieHash = Animator.StringToHash("Die");

        private void Awake()
        {
            if (_animator == null) _animator = GetComponentInChildren<Animator>();
            _navAgent = GetComponent<UnityEngine.AI.NavMeshAgent>();
            _health = GetComponent<Health>();

            if (_health != null)
            {
                _health.OnDied += HandleDied;
            }
        }

        private void OnDestroy()
        {
            if (_health != null)
            {
                _health.OnDied -= HandleDied;
            }
        }

        private void Update()
        {
            if (_animator != null)
            {
                bool isDead = _health != null && _health.IsDead.Value;
                if (!isDead)
                {
                    float speed = 0f;
                    if (_navAgent != null && _navAgent.isOnNavMesh)
                    {
                        speed = _navAgent.velocity.magnitude;
                    }
                    _animator.SetFloat(SpeedHash, speed);
                }
            }
        }

        private void HandleDied(ulong killerId)
        {
            TriggerDeathAnimation();
            SetChargeActive(false);
        }

        private void OnDisable()
        {
            SetChargeActive(false);
        }

        private void LateUpdate()
        {
            if (!_isCharging || _chargeOrb == null) return;

            if (_chargeHand != null) _chargeOrb.position = _chargeHand.position;
            float progress = Mathf.Clamp01((Time.time - _chargeStartedAt) / _chargeDuration);
            _chargeOrb.localScale = Vector3.one * Mathf.Lerp(0.12f, 0.38f, progress);
        }

        public void TriggerAttackAnimation()
        {
            if (_animator != null)
            {
                _animator.SetTrigger(AttackHash);
            }
        }

        public void TriggerDeathAnimation()
        {
            if (_animator != null)
            {
                _animator.SetTrigger(DieHash);
            }
        }

        public void SetChargeActive(bool active, Vector3 origin = default, Transform hand = null, float duration = 0.8f)
        {
            if (_isCharging == active) return;
            _isCharging = active;

            if (!active)
            {
                if (_chargeOrb != null) _chargeOrb.gameObject.SetActive(false);
                return;
            }

            TriggerAttackAnimation();
            if (_chargeOrb == null)
            {
                if (_projectilePrefab == null) return;
                var mesh = _projectilePrefab.GetComponent<MeshFilter>();
                var renderer = _projectilePrefab.GetComponent<MeshRenderer>();
                if (mesh == null || renderer == null) return;

                var orb = new GameObject("ArcherChargeOrb");
                orb.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var orbRenderer = orb.AddComponent<MeshRenderer>();
                orbRenderer.sharedMaterial = renderer.sharedMaterial;
                orbRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _chargeOrb = orb.transform;
            }

            _chargeOrb.SetParent(transform, false);
            _chargeOrb.position = hand != null ? hand.position : origin;
            _chargeHand = hand;
            _chargeOrb.localScale = Vector3.one * 0.12f;
            _chargeStartedAt = Time.time;
            _chargeDuration = Mathf.Max(0.01f, duration);
            _chargeOrb.gameObject.SetActive(true);
        }

        public void SpawnClientProjectile(Vector3 origin, Vector3 direction, float speed)
        {
#if UNITY_EDITOR
            if (_projectilePrefab == null)
            {
                _projectilePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Floor01/_Project/Prefabs/Projectile_Hellfire_Orb.prefab");
            }
#endif
            if (_projectilePrefab != null)
            {
                var proj = Instantiate(_projectilePrefab, origin, Quaternion.LookRotation(direction));
                var pComp = proj.GetComponent<ArcherProjectile>();
                if (pComp != null)
                {
                    pComp.Initialize(direction, speed, 0f, 0, transform, false);
                }
            }
        }

        public void PlayShootVfx(Vector3 origin)
        {
            if (Application.isPlaying) StartCoroutine(MuzzleFlashRoutine(origin));
        }

        private IEnumerator MuzzleFlashRoutine(Vector3 muzzlePos)
        {
            var flashObj = new GameObject("ArcherMuzzleFlash");
            flashObj.transform.position = muzzlePos;

            var light = flashObj.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = _muzzleFlashColor;
            light.range = _muzzleFlashRange;
            light.intensity = 4.0f;

            yield return new WaitForSeconds(0.06f);

            if (flashObj != null) Destroy(flashObj);
        }
    }
}
