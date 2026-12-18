// Script: BossStateMachine.cs
// Mục đích: Chúa tể Địa ngục (Hellfire Lord) - 800 HP, 3 trạng thái FSM (Phase1 -> PhaseTransition -> Phase2) (Mục 5.2 đặc tả kỹ thuật).
// Môi trường thực thi: CHỈ TRÊN SERVER (Server-Authoritative).

using System.Collections;
using System.Collections.Generic;
using Hellfire.Combat;
using Unity.Netcode;
using UnityEngine;

namespace Hellfire.AI
{
    public enum BossPhase
    {
        Phase1,
        PhaseTransition,
        Phase2
    }

    [DisallowMultipleComponent]
    public class BossStateMachine : EnemyStateMachine
    {
        [Header("Boss Identity & Phases (Mục 5.2)")]
        [SerializeField] private BossPhase _currentPhase = BossPhase.Phase1;
        [SerializeField] private float _phase1Speed = 3.5f;
        [SerializeField] private float _phase2Speed = 4.5f;
        [SerializeField] private float _phase1MeleeDamage = 30f;
        [SerializeField] private float _phase2FireballDamage = 20f;
        [SerializeField] private float _fireballExplosionRadius = 3f;

        [Header("Boss Visuals")]
        [SerializeField] private Transform _castOrigin;
        [SerializeField] private Material _emberMaterial;
        [SerializeField] private LineRenderer _meleeAreaCue;

        [Header("Boss Reward & Victory (Mục 6.3 & 10.2)")]
        [SerializeField] private GameObject _bossChestPrefab;

        [Header("Minion Summoning (Mỗi 20% máu mất ở Phase 2 triệu hồi 2 Imp)")]
        [SerializeField] private GameObject _impMinionPrefab;
        [SerializeField] private Vector3 _bossRoomCenter;

        private bool _hasTransitioned = false;
        private float _lastSummonHealthThreshold;
        private float _phase2RangedTimer;
        private bool _isPhase2RangedMode = false;
        private readonly HashSet<Health> _playersHit = new HashSet<Health>();
        private readonly RaycastHit[] _areaCoverHits = new RaycastHit[12];
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private const float MeleeWindup = .55f;
        private const float FireballFlightSeconds = .4f;
        private const float FireballReleaseSeconds = .085f;
        private const float MeleeRadius = 2.5f;
        private const int CueSegments = 48;
        private Coroutine _meleeCue;
        private Coroutine _sealPulse;
        private MaterialPropertyBlock _sealProperties;
        private Coroutine _pendingMelee;
        private Material _fireballMaterial;
        private GameObject _fireballVisual;

        public static BossStateMachine ActiveBoss { get; private set; }
        public static event System.Action<BossStateMachine> OnBossSpawned;
        public static event System.Action OnBossDespawned;

        public BossPhase CurrentPhase => _currentPhase;

        protected override void Awake()
        {
            base.Awake();
            _enemyType = EnemyType.BossHellfireLord;
            _moveSpeed = _phase1Speed;
            _attackDamage = _phase1MeleeDamage;
            _attackRange = 4.0f;
            _attackCooldown = 1.8f;
            _detectionRange = 25f;
            _soulsReward = 0; // Boss thưởng 0 Linh hồn trực tiếp (Mục 17.7)
        }

        private bool waitingForArena;

        internal void EnterArena()
        {
            if (!IsServer || !waitingForArena) return;
            waitingForArena = false;
            _health.IsInvulnerable = false;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            ActiveBoss = this;
            OnBossSpawned?.Invoke(this);

            if (IsServer)
            {
                waitingForArena = gameObject.scene.name == Expedition.Fortress;
                if (waitingForArena) _health.IsInvulnerable = true;
                _bossRoomCenter = transform.position;
                _lastSummonHealthThreshold = 400f; // Bắt đầu theo dõi ngưỡng mất 20% từ mốc 50% (400 HP)
            }
        }

        public override void OnNetworkDespawn()
        {
            CancelMelee();
            if (_sealPulse != null) StopCoroutine(_sealPulse);
            SetSealGlow(Color.clear);
            StopMeleeCue();
            if (_fireballVisual != null) _fireballVisual.SetActive(false);
            if (_fireballMaterial != null) Destroy(_fireballMaterial);
            base.OnNetworkDespawn();

            if (ActiveBoss == this)
            {
                ActiveBoss = null;
                OnBossDespawned?.Invoke();
            }
        }

        protected override void Update()
        {
            if (waitingForArena || !IsSpawned || !IsServer || !_health || _health.IsDeadValue) return;
            if (_pendingMelee != null) return;

            // Nếu đang trong PhaseTransition thì không chạy logic thường (đang đợi coroutine chuyển phase)
            if (_currentPhase == BossPhase.PhaseTransition)
            {
                return;
            }

            // Quản lý việc chuyển đổi giữa cận chiến và tầm xa ở Phase 2 (60% melee, 40% ranged)
            if (_currentPhase == BossPhase.Phase2)
            {
                _phase2RangedTimer += Time.deltaTime;
                if (!_isPhase2RangedMode && _phase2RangedTimer >= 6.0f) // 6s cận chiến
                {
                    _isPhase2RangedMode = true;
                    _phase2RangedTimer = 0f;
                    _attackRange = 16f;
                }
                else if (_isPhase2RangedMode && _phase2RangedTimer >= 4.0f) // 4s tầm xa
                {
                    _isPhase2RangedMode = false;
                    _phase2RangedTimer = 0f;
                    _attackRange = 4.0f;
                }
            }

            base.Update();
        }

        protected override void SetState(EnemyState newState)
        {
            base.SetState(newState);

            if (IsServer && (newState == EnemyState.Chase || newState == EnemyState.Attack))
            {
                if (Networking.GameManager.Instance != null && Networking.GameManager.Instance.CurrentState.Value == Networking.GameState.Playing)
                {
                    Networking.GameManager.Instance.SetState(Networking.GameState.BossFight);
                }
            }
        }

        protected override void HandleDamageTaken(float dmg, HitboxType hitbox, ulong attackerId)
        {
            base.HandleDamageTaken(dmg, hitbox, attackerId);

            if (!IsServer || _health.IsDead.Value || _health.CurrentHealth.Value <= 0f) return;

            // Kích hoạt BossFight nếu chưa kích hoạt
            if (Networking.GameManager.Instance != null && Networking.GameManager.Instance.CurrentState.Value == Networking.GameState.Playing)
            {
                Networking.GameManager.Instance.SetState(Networking.GameState.BossFight);
            }

            float currentHp = _health.CurrentHealth.Value;
            float maxHp = _health.MaxHealth;

            // 1. Kiểm tra kích hoạt PhaseTransition khi máu giảm xuống <= 50% lần đầu tiên (Mục 5.2)
            if (!_hasTransitioned && currentHp <= maxHp * 0.5f)
            {
                StartCoroutine(PhaseTransitionRoutine());
                return;
            }

            // 2. Trong Phase 2: Cứ mỗi 20% máu tối đa mất đi (160 HP), triệu hồi 2 Imp (Mục 5.2)
            if (_currentPhase == BossPhase.Phase2)
            {
                float damageSinceLastSummon = _lastSummonHealthThreshold - currentHp;
                float summonInterval = maxHp * 0.20f; // 800 * 0.2 = 160 HP

                if (damageSinceLastSummon >= summonInterval)
                {
                    _lastSummonHealthThreshold = currentHp;
                    SummonImpMinions(2);
                }
            }
        }

        private IEnumerator PhaseTransitionRoutine()
        {
            CancelMelee();
            _hasTransitioned = true;
            _currentPhase = BossPhase.PhaseTransition;

            // BẮT BUỘC: Bật cờ miễn sát thương trong 2 giây (Mục 5.2 đặc tả)
            _health.IsInvulnerable = true;

            // Dừng NavMeshAgent và di chuyển về giữa phòng
            if (_navAgent.isOnNavMesh)
            {
                _navAgent.isStopped = false;
                _navAgent.speed = 6.0f;
                _navAgent.SetDestination(_bossRoomCenter);
            }

            // Báo hiệu cho các Client biết boss đang chuyển phase (gầm thét / hiệu ứng / rung màn hình / banner PHA 2)
            NotifyPhaseTransitionClientRpc();

            yield return new WaitForSeconds(2.0f);
            if (!_health || _health.IsDeadValue || !IsSpawned) yield break;

            // Kết thúc 2 giây bất tử: Tắt cờ miễn sát thương và chuyển sang Phase 2
            _health.IsInvulnerable = false;
            _currentPhase = BossPhase.Phase2;
            _moveSpeed = _phase2Speed;
            _navAgent.speed = _phase2Speed;

            NotifyPhase2StartedClientRpc();

            SetState(EnemyState.Chase);
        }

        [ClientRpc]
        private void NotifyPhaseTransitionClientRpc()
        {
            AnimationPresentation?.PlayPhaseChange();
            StopMeleeCue();
            PulseSeal(new Color(3f, .38f, .035f), 1.65f);

            // Rung màn hình ~0.5s tuân theo công tắc Giảm rung màn hình (Mục 16.6 & 16.9)
            Player.PlayerMovement.TriggerLocalPlayerScreenShake(0.5f, 0.35f);

            // Bật biểu ngữ "PHA 2" (Mục 16.6)
            UI.BossHealthBarUI.Instance?.ShowPhase2Banner();
        }

        [ClientRpc]
        private void NotifyPhase2StartedClientRpc()
        {
            PulseSeal(new Color(2.3f, .24f, .032f), .5f);
            CombatEffects.Emit(transform.position + Vector3.up * .24f, Vector3.up,
                new Color(1f, .54f, .17f, .82f), true);
        }

        protected override void ExecuteAttack()
        {
            if (_currentPhase == BossPhase.Phase1 || !_isPhase2RangedMode)
            {
                // Đòn cận chiến quét rộng AOE 4m (Mục 5.2: trúng nhiều người chơi cùng lúc)
                ExecuteMeleeSwipeAOE();
            }
            else
            {
                // Đòn tầm xa quả cầu lửa AOE 3m (Mục 5.2: 20 sát thương)
                ExecuteFireballRangedAOE();
            }
        }

        private void ExecuteMeleeSwipeAOE()
        {
            Vector3 center = transform.position + transform.forward * 2f;
            WarnMeleeClientRpc(center);
            _pendingMelee = StartCoroutine(ResolveMelee(center));
        }

        [ClientRpc]
        private void WarnMeleeClientRpc(Vector3 center)
        {
            AnimationPresentation?.PlayTelegraph(MeleeWindup);
            PulseSeal(new Color(3.2f, .88f, .10f), MeleeWindup);
            if (_meleeAreaCue != null)
            {
                StopMeleeCue();
                _meleeCue = StartCoroutine(MeleeAreaCueRoutine(center));
            }
        }

        private IEnumerator ResolveMelee(Vector3 center)
        {
            Vector3 attackOrigin = transform.position + Vector3.up * 1.2f;
#if HELLFIRE_PHASE1_SMOKE
            float warned = Time.time;
#endif
            yield return new WaitForSeconds(MeleeWindup);
            _pendingMelee = null;
            if (!IsSpawned || _health.IsDead.Value ||
                Networking.GameManager.Instance?.CurrentState.Value != Networking.GameState.BossFight) yield break;
            DamagePlayersInArea(center, attackOrigin, MeleeRadius, _phase1MeleeDamage, 15f);
#if HELLFIRE_PHASE1_SMOKE
            Debug.Log($"[BOSS_QA] MELEE windup={Time.time - warned:F2} hits={_playersHit.Count} time={Time.time:F2}");
#endif
        }

        private void CancelMelee()
        {
            if (_pendingMelee == null) return;
            StopCoroutine(_pendingMelee);
            _pendingMelee = null;
        }

        private void ExecuteFireballRangedAOE()
        {
            if (_currentTarget == null) return;

            Vector3 targetPos = _currentTarget.position;
            PlayFireballFeedbackClientRpc(targetPos);

            // Nổ AOE tại vị trí người chơi sau 0.4s
            StartCoroutine(FireballExplosionRoutine(targetPos, FireballFlightSeconds));
        }

        private IEnumerator FireballExplosionRoutine(Vector3 center, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (!IsSpawned || _health.IsDead.Value ||
                Networking.GameManager.Instance?.CurrentState.Value != Networking.GameState.BossFight) yield break;
            DamagePlayersInArea(center, center + Vector3.up, _fireballExplosionRadius, _phase2FireballDamage, 20f);
        }

        private void DamagePlayersInArea(Vector3 center, Vector3 attackOrigin, float radius, float damage, float penetration)
        {
            _playersHit.Clear();
            // The player's body, head and controller can all overlap the same attack.
            foreach (var collider in Physics.OverlapSphere(center, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var playerHealth = collider.GetComponentInParent<Health>();
                if (IsTargetAliveAndValid(playerHealth) && !_playersHit.Contains(playerHealth) &&
                    !IsAreaDamageBlocked(attackOrigin, playerHealth.transform.position + Vector3.up))
                {
                    _playersHit.Add(playerHealth);
                    var payload = new DamagePayload(damage, penetration, HitboxType.Torso, NetworkObjectId);
                    playerHealth.TakeDamage(payload);
                }
            }
        }

        private bool IsAreaDamageBlocked(Vector3 origin, Vector3 point)
        {
            Vector3 offset = point - origin;
            float distance = offset.magnitude;
            if (distance < .01f) return false;

            var hits = _areaCoverHits;
            int count = Physics.RaycastNonAlloc(origin, offset / distance, hits, distance,
                _sightObstacleMask, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(origin, offset / distance, distance,
                    _sightObstacleMask, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            // Actors can share the same blast. Solid world geometry provides cover.
            for (int i = 0; i < count; i++)
                if (hits[i].collider.GetComponentInParent<Health>() == null) return true;
            return false;
        }

        [ClientRpc]
        private void PlayFireballFeedbackClientRpc(Vector3 targetPos)
        {
            AnimationPresentation?.PlayAttack();
            // Hiệu ứng quả cầu lửa cho Client
            PulseSeal(new Color(2.1f, .38f, .06f), FireballFlightSeconds);
            StartCoroutine(FireballVisualRoutine(targetPos));
        }

        private IEnumerator FireballVisualRoutine(Vector3 target)
        {
            if (_fireballVisual == null)
            {
                _fireballVisual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _fireballVisual.name = "Fireball visual";
                _fireballVisual.transform.SetParent(transform, true);
                var collider = _fireballVisual.GetComponent<Collider>();
                collider.enabled = false;
                Destroy(collider);
                var renderer = _fireballVisual.GetComponent<Renderer>();
                if (_emberMaterial != null)
                {
                    renderer.sharedMaterial = _emberMaterial;
                }
                else if (_renderers.Length > 0 && _renderers[0] != null && _renderers[0].sharedMaterial != null)
                {
                    _fireballMaterial = new Material(_renderers[0].sharedMaterial) { color = Color.red };
                    renderer.sharedMaterial = _fireballMaterial;
                }
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            var sphere = _fireballVisual;
            sphere.SetActive(true);
            bool hasSocket = _castOrigin != null;
            float release = hasSocket ? FireballReleaseSeconds : 0f;
            Vector3 source = hasSocket ? _castOrigin.position : transform.position + Vector3.up * 2f;
            float started = Time.time;
            while (Time.time - started < release)
            {
                source = _castOrigin.position;
                float charge = (Time.time - started) / release;
                sphere.transform.SetPositionAndRotation(source, Quaternion.identity);
                sphere.transform.localScale = Vector3.one * Mathf.Lerp(.14f, .58f, charge);
                yield return null;
            }

            if (hasSocket) source = _castOrigin.position;
            CombatEffects.Emit(source, target - source, new Color(1f, .54f, .2f, .8f));
            Vector3 flight = target - source;
            Quaternion arcOrientation = flight.sqrMagnitude < .01f ? Quaternion.identity : Quaternion.LookRotation(flight);
            sphere.transform.rotation = arcOrientation;
            while (Time.time - started < FireballFlightSeconds)
            {
                float progress = (Time.time - started - release) / (FireballFlightSeconds - release);
                sphere.transform.position = Vector3.Lerp(source, target, progress);
                float size = Mathf.Lerp(.58f, .30f, progress);
                sphere.transform.localScale = new Vector3(size, size * .8f, size * 1.7f);
                yield return null;
            }
            sphere.SetActive(false);
            CombatEffects.Emit(target + Vector3.up * .12f, Vector3.up,
                new Color(1f, .52f, .16f, .92f), true);
        }

        private IEnumerator MeleeAreaCueRoutine(Vector3 center)
        {
            center.y += .082f;
            _meleeAreaCue.positionCount = CueSegments;
            for (int i = 0; i < CueSegments; i++)
            {
                float angle = (2f * Mathf.PI * i) / CueSegments;
                _meleeAreaCue.SetPosition(i, center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * MeleeRadius);
            }

            _meleeAreaCue.enabled = true;
            float started = Time.time;
            while (Time.time - started < MeleeWindup)
            {
                float charge = Mathf.InverseLerp(0f, MeleeWindup, Time.time - started);
                _meleeAreaCue.widthMultiplier = Mathf.Lerp(.055f, .096f, charge * charge);
                _meleeAreaCue.startColor = _meleeAreaCue.endColor =
                    Color.Lerp(new Color(.93f, .42f, .14f, .73f), new Color(1f, .72f, .34f, .96f), charge);
                yield return null;
            }
            _meleeAreaCue.widthMultiplier = .102f;
            for (int i = 0; i < 4; i++)
                CombatEffects.Emit(_meleeAreaCue.GetPosition(i * CueSegments / 4), Vector3.up,
                    new Color(1f, .6f, .2f, .86f));
            yield return new WaitForSeconds(.105f);
            _meleeAreaCue.enabled = false;
            _meleeCue = null;
        }

        private void StopMeleeCue()
        {
            if (_meleeCue != null) StopCoroutine(_meleeCue);
            _meleeCue = null;
            if (_meleeAreaCue != null) _meleeAreaCue.enabled = false;
        }

        private void PulseSeal(Color color, float duration)
        {
            if (_emberMaterial == null) return;
            if (_sealPulse != null) StopCoroutine(_sealPulse);
            _sealPulse = StartCoroutine(SealPulseRoutine(color, duration));
        }

        private IEnumerator SealPulseRoutine(Color color, float duration)
        {
            SetSealGlow(color);
            yield return new WaitForSeconds(duration);
            SetSealGlow(Color.clear);
            _sealPulse = null;
        }

        private void SetSealGlow(Color color)
        {
            if (_emberMaterial == null || _renderers.Length == 0 || _renderers[0] == null) return;
            _sealProperties ??= new MaterialPropertyBlock();
            if (color == Color.clear)
            {
                _renderers[0].SetPropertyBlock(null, 1);
                return;
            }

            _sealProperties.SetColor(Emission, color);
            _renderers[0].SetPropertyBlock(_sealProperties, 1);
        }

        private void SummonImpMinions(int count)
        {
            if (_impMinionPrefab != null && IsServer) StartCoroutine(SummonImpMinionsRoutine(count));
        }

        private IEnumerator SummonImpMinionsRoutine(int count)
        {
            var spawner = Hellfire.Dungeon.DungeonEnemySpawner.Instance;
            for (int i = 0; i < count; i++)
            {
                Vector3 spawnPos;
                while (true)
                {
                    if (!IsSpawned || _health.IsDead.Value || spawner == null || !spawner.CanSpawnEncounterEnemies) yield break;
                    if (spawner.TryGetBossSummonPosition(out spawnPos)) break;
                    yield return new WaitForSeconds(spawner.SpawnRetryDelay);
                }

                var imp = Instantiate(_impMinionPrefab, spawnPos, Quaternion.identity);
                var minionEnemy = imp.GetComponent<EnemyStateMachine>();
                if (minionEnemy != null)
                {
                    minionEnemy.SetSoulsReward(0); // Quái do boss triệu hồi: 0 Linh hồn (Mục 17.7)
                }

                var netObj = imp.GetComponent<NetworkObject>();
                if (netObj != null)
                {
                    netObj.Spawn(true);
                    PlaySummonCueClientRpc(spawnPos);
                    if (Hellfire.Dungeon.DungeonEnemySpawner.Instance != null)
                    {
                        Hellfire.Dungeon.DungeonEnemySpawner.Instance.RegisterBossSummon(imp);
                    }
                }
            }
        }

        [ClientRpc(Delivery = RpcDelivery.Unreliable)]
        private void PlaySummonCueClientRpc(Vector3 spawn) =>
            CombatEffects.Emit(spawn + Vector3.up * .09f, Vector3.up,
                new Color(.91f, .38f, .18f, .85f), true);

        [ClientRpc]
        private void PulseDeathClientRpc()
        {
            StopMeleeCue();
            PulseSeal(new Color(1.1f, .13f, .022f), .32f);
            if (_castOrigin != null)
                CombatEffects.Emit(_castOrigin.position, Vector3.up, new Color(.84f, .41f, .17f, .7f));
        }

        protected override void HandleDeath(ulong killerId)
        {
            CancelMelee();
            base.HandleDeath(killerId);
            if (IsServer) PulseDeathClientRpc();

            if (!Hellfire.GameModeHelper.IsServerOrOffline) return;

            // Thông báo DungeonManager mở cổng phòng boss và dọn sạch quái triệu hồi (Mục 17.4)
            if (Hellfire.Dungeon.DungeonManager.Instance != null)
            {
                var dungeon = Hellfire.Dungeon.DungeonManager.Instance;
                bool intermediate = dungeon.EncounterBoss != dungeon.Generator.ActiveGrid.BossRoom;
                dungeon.NotifyBossDied(
                    AnimationPresentation != null && AnimationPresentation.PresentsDeath ? gameObject : null);
                if (intermediate)
                {
                    Hellfire.Networking.GameManager.Instance.SetState(Hellfire.Networking.GameState.Playing);
                    return;
                }
            }

            // 1. Sinh Rương Boss (Mục 6.3: 100% rơi bùa lợi, 50% rơi thêm vũ khí)
            Hellfire.Items.LootChest chest = null;
            if (_bossChestPrefab != null)
            {
                Vector3 chestProposed = transform.position + transform.forward * 2f;
                Vector3 chestPos = Hellfire.Dungeon.DungeonEnemySpawner.GetValidSpawnPosition(
                    chestProposed, _bossRoomCenter, "Rương Boss", 3.0f
                );
                var chestObj = Instantiate(_bossChestPrefab, chestPos, Quaternion.identity);
                var netObj = chestObj.GetComponent<NetworkObject>();
                chest = chestObj.GetComponent<Hellfire.Items.LootChest>();
                if (chest != null)
                {
                    chest.IsBossChest = true;
                }
                if (!Hellfire.GameModeHelper.IsOffline && netObj != null && !netObj.IsSpawned)
                {
                    netObj.Spawn(true);
                }
                Debug.Log($"[BossStateMachine] Chúa quỷ bị hạ gục! Đã sinh Rương Boss tại {chestPos}");
            }

            // 2. Kích hoạt trạng thái Victory trên GameManager (Mục 10.2)
            if (Hellfire.Networking.GameManager.Instance != null)
            {
                Hellfire.Networking.GameManager.Instance.TriggerVictory(chest);
            }
        }
    }
}
