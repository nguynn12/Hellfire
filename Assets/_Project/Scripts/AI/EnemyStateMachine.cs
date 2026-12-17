// Script: EnemyStateMachine.cs
// Mục đích: Máy trạng thái hữu hạn (FSM) điều khiển AI quái vật (Mục 5.1 & 6.2 đặc tả kỹ thuật).
// Môi trường thực thi: CHỈ TRÊN SERVER (Server-Authoritative). Client chỉ nhận vị trí qua NetworkTransform.

using System.Collections;
using Hellfire.Combat;
using Hellfire.Networking;
using Hellfire.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace Hellfire.AI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(Health))]
    [RequireComponent(typeof(NetworkObject))]
    public class EnemyStateMachine : NetworkBehaviour
    {
        [Header("Enemy Identity & Stats (Mục 6.2)")]
        [SerializeField] protected EnemyType _enemyType = EnemyType.Imp;
        [SerializeField] protected float _moveSpeed = 5f;
        [SerializeField] protected float _attackDamage = 10f;
        [SerializeField] protected float _attackRange = 2f;
        [SerializeField] protected float _attackCooldown = 1.0f;
        [SerializeField] protected float _detectionRange = 15f;
        [SerializeField, Min(0f)] private float _meleeWindupSeconds;

        [Header("Line of Sight & Targeting")]
        [SerializeField] protected LayerMask _sightObstacleMask = ~0; // Layer kiểm tra vật cản tầm nhìn
        [SerializeField] protected float _targetSearchInterval = 0.5f;

        [Header("Souls Reward (Mục 17.7)")]
        [SerializeField] protected int _soulsReward = 5;

        [Header("Visual & Feedback")]
        [SerializeField] protected Transform _meshRoot;
        [SerializeField] protected Renderer[] _renderers;

        protected NavMeshAgent _navAgent;
        protected Health _health;
        protected Hellfire.Presentation.CharacterAnimationPresentation AnimationPresentation { get; private set; }
        protected Transform _currentTarget;
        protected Health _currentTargetHealth;

        private EnemyState _currentState = EnemyState.Idle;
        private float _lastTargetSearchTime;
        protected float _lastAttackTime;
        private Health _meleeWindupTarget;
        private float _meleeImpactTime;
        private Vector3 _spawnPosition;
        private bool _offlineSimulation;
        private Vector3 _pathDestination;
        private float _nextPathRequestTime;
        private float _normalStoppingDistance;

        private const float PathRequestInterval = .25f;
        private const float PathDestinationToleranceSquared = .25f * .25f;

        public EnemyState CurrentState => _currentState;
        public EnemyType Type => _enemyType;
        public int SoulsReward => _soulsReward;

        public void SetSoulsReward(int value)
        {
            _soulsReward = Mathf.Max(0, value);
        }

        protected virtual void Awake()
        {
            _navAgent = GetComponent<NavMeshAgent>();
            _normalStoppingDistance = _navAgent.stoppingDistance;
            _health = GetComponent<Health>();
            AnimationPresentation = GetComponent<Hellfire.Presentation.CharacterAnimationPresentation>();

            if (_renderers == null || _renderers.Length == 0)
            {
                _renderers = GetComponentsInChildren<Renderer>();
            }
        }

        protected virtual void Start()
        {
            if (GameModeHelper.IsOffline && !IsSpawned)
            {
                _offlineSimulation = true;
                _spawnPosition = transform.position;
                if (_navAgent != null) _navAgent.speed = _moveSpeed;
                if (_health != null)
                {
                    _health.OnDied += HandleDeath;
                    _health.OnDamageTaken += HandleDamageTaken;
                }
                SetState(EnemyState.Idle);
            }
        }

        public override void OnNetworkSpawn()
        {
            if (_offlineSimulation)
            {
                _health.OnDied -= HandleDeath;
                _health.OnDamageTaken -= HandleDamageTaken;
                _offlineSimulation = false;
            }
            if (IsServer)
            {
                _spawnPosition = transform.position;
                _navAgent.speed = _moveSpeed;
                _health.OnDied += HandleDeath;
                _health.OnDamageTaken += HandleDamageTaken;

                SetState(EnemyState.Idle);
            }
            else
            {
                // Trên Client: vô hiệu hóa NavMeshAgent để tránh xung đột với NetworkTransform
                _navAgent.enabled = false;
            }
        }

        public override void OnNetworkDespawn()
        {
            _meleeWindupTarget = null;
            _currentTarget = null;
            _currentTargetHealth = null;
            StopAllCoroutines();
            if (IsServer)
            {
                _health.OnDied -= HandleDeath;
                _health.OnDamageTaken -= HandleDamageTaken;
            }
        }

        protected virtual void Update()
        {
            // BẮT BUỘC: Logic AI chỉ chạy duy nhất trên Server hoặc khi Offline Test, tạm dừng khi đang tạo hầm ngục (Mục 15.1)
            if (!(IsSpawned ? IsServer : _offlineSimulation && GameModeHelper.IsOffline) ||
                _currentState == EnemyState.Dead || _health.IsDead.Value ||
                (GameManager.Instance != null && GameManager.Instance.CurrentState.Value == GameState.Generating))
            {
                return;
            }

            // Định kỳ quét tìm người chơi gần nhất còn sống (mục 5.1: mỗi 0.5s, không tính mỗi frame)
            if (Time.time - _lastTargetSearchTime >= _targetSearchInterval)
            {
                _lastTargetSearchTime = Time.time;
                SearchNearestLivingPlayer();
            }

            switch (_currentState)
            {
                case EnemyState.Idle:
                    UpdateIdleState();
                    break;
                case EnemyState.Chase:
                    UpdateChaseState();
                    break;
                case EnemyState.Attack:
                    UpdateAttackState();
                    break;
            }
        }

        protected virtual void SetState(EnemyState newState)
        {
            if (_currentState == newState) return;

            _currentState = newState;
            if (newState != EnemyState.Attack) _meleeWindupTarget = null;

            switch (_currentState)
            {
                case EnemyState.Idle:
                    if (_navAgent.isOnNavMesh)
                    {
                        _navAgent.isStopped = true;
                        _navAgent.ResetPath();
                    }
                    break;

                case EnemyState.Chase:
                    _nextPathRequestTime = 0f;
                    if (_navAgent.isOnNavMesh)
                    {
                        _navAgent.isStopped = false;
                        _navAgent.speed = _moveSpeed;
                        _navAgent.stoppingDistance = _normalStoppingDistance;
                    }
                    break;

                case EnemyState.Attack:
                    if (_navAgent.isOnNavMesh)
                    {
                        _navAgent.isStopped = true;
                    }
                    break;

                case EnemyState.Dead:
                    if (_navAgent.isOnNavMesh)
                    {
                        _navAgent.isStopped = true;
                        _navAgent.enabled = false;
                    }
                    break;
            }
        }

        protected virtual void UpdateIdleState()
        {
            if (_currentTarget != null && HasLineOfSightTo(_currentTarget))
            {
                SetState(EnemyState.Chase);
            }
        }

        protected virtual void UpdateChaseState()
        {
            if (_currentTarget == null || !IsTargetAliveAndValid(_currentTargetHealth))
            {
                _currentTarget = null;
                SetState(EnemyState.Idle);
                return;
            }

            float distToTarget = Vector3.Distance(transform.position, _currentTarget.position);

            if (distToTarget <= _attackRange && HasLineOfSightTo(_currentTarget))
            {
                SetState(EnemyState.Attack);
                return;
            }

            NavigateTo(_currentTarget.position, _normalStoppingDistance);
        }

        protected float NormalStoppingDistance => _normalStoppingDistance;

        protected void NavigateTo(Vector3 destination, float stoppingDistance)
        {
            if (!_navAgent.isOnNavMesh) return;

            bool changedIntent = _navAgent.stoppingDistance != stoppingDistance;
            _navAgent.stoppingDistance = stoppingDistance;
            if (!changedIntent && (_navAgent.pathPending || Time.time < _nextPathRequestTime)) return;
            if (!changedIntent && _navAgent.hasPath && _navAgent.pathStatus == NavMeshPathStatus.PathComplete &&
                (destination - _pathDestination).sqrMagnitude < PathDestinationToleranceSquared)
                return;

            _nextPathRequestTime = Time.time + PathRequestInterval;
            _pathDestination = destination;
            _navAgent.isStopped = false;
            _navAgent.SetDestination(destination);
        }

        protected virtual void UpdateAttackState()
        {
            if (_currentTarget == null || !IsTargetAliveAndValid(_currentTargetHealth))
            {
                _currentTarget = null;
                SetState(EnemyState.Idle);
                return;
            }

            float distToTarget = Vector3.Distance(transform.position, _currentTarget.position);

            // Leaving range or losing sight cancels a pending swing through SetState.
            if (distToTarget > _attackRange || !HasLineOfSightTo(_currentTarget))
            {
                SetState(EnemyState.Chase);
                return;
            }

            // Xoay mặt về phía người chơi
            Vector3 lookDir = (_currentTarget.position - transform.position);
            lookDir.y = 0f;
            if (lookDir.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), Time.deltaTime * 8f);
            }

            // The server owns both the cadence and impact. Leaving Attack clears a pending swing.
            if (_meleeWindupTarget != null)
            {
                if (Time.time < _meleeImpactTime) return;

                var target = _meleeWindupTarget;
                _meleeWindupTarget = null;
                if (target != _currentTargetHealth || !IsTargetAliveAndValid(target)) return;

                ApplyMeleeDamage(target);
                Vector3 contact = target.transform.position + Vector3.up;
                if (GameModeHelper.IsOffline) ShowMeleeImpact(contact);
                else PlayMeleeImpactClientRpc(contact);
                return;
            }

            if (Time.time - _lastAttackTime < _attackCooldown) return;

            _lastAttackTime = Time.time;
            if (_meleeWindupSeconds <= 0f)
            {
                ExecuteAttack();
                return;
            }

            _meleeWindupTarget = _currentTargetHealth;
            _meleeImpactTime = Time.time + _meleeWindupSeconds;
            if (GameModeHelper.IsOffline) AnimationPresentation?.PlayAttack();
            else BeginMeleeWindupClientRpc();
        }

        protected virtual void ExecuteAttack()
        {
            if (_currentTargetHealth != null && IsTargetAliveAndValid(_currentTargetHealth))
            {
                // Gây sát thương cận chiến Server-Authoritative lên người chơi qua DamagePayload
                ApplyMeleeDamage(_currentTargetHealth);

                // Phát hiệu ứng đòn đánh cho client
                Vector3 contact = _currentTargetHealth.transform.position + Vector3.up;
                if (GameModeHelper.IsOffline) ShowAttackFeedback(contact);
                else PlayAttackFeedbackClientRpc(contact);
            }
        }

        protected virtual void ApplyMeleeDamage(Health target)
        {
            var payload = new DamagePayload(_attackDamage, 0f, HitboxType.Torso, NetworkObjectId);
            target.TakeDamage(payload);
        }

        [ClientRpc]
        private void BeginMeleeWindupClientRpc() => AnimationPresentation?.PlayAttack();

        [ClientRpc]
        private void PlayMeleeImpactClientRpc(Vector3 contact) => ShowMeleeImpact(contact);

        private void ShowMeleeImpact(Vector3 contact)
            => CombatEffects.Emit(contact, contact - transform.position,
                new Color(1f, .54f, .19f, .84f), _enemyType == EnemyType.Brute);

        [ClientRpc]
        private void PlayAttackFeedbackClientRpc(Vector3 contact) => ShowAttackFeedback(contact);

        private void ShowAttackFeedback(Vector3 contact)
        {
            AnimationPresentation?.PlayAttack();
            ShowMeleeImpact(contact);
        }

        protected virtual void HandleDamageTaken(float dmg, HitboxType hitbox, ulong attackerId)
        {
            if (IsServer && attackerId != ulong.MaxValue)
            {
                Networking.MatchSummaryManager.RecordDamage(attackerId, dmg);
            }

            // Khi bị bắn trúng: dù chưa thấy cũng lập tức chuyển sang Chase và nhắm vào người bắn (Mục 5.1)
            if (_currentState != EnemyState.Dead && NetworkManager.Singleton != null)
            {
                if (NetworkManager.Singleton.ConnectedClients.TryGetValue(attackerId, out var client))
                {
                    if (client.PlayerObject != null)
                    {
                        var health = client.PlayerObject.GetComponent<Health>();
                        if (IsTargetAliveAndValid(health))
                        {
                            _currentTarget = client.PlayerObject.transform;
                            _currentTargetHealth = health;
                            SetState(EnemyState.Chase);
                        }
                    }
                }
            }

        }

        protected virtual void HandleDeath(ulong killerId)
        {
            SetState(EnemyState.Dead);
            if (IsSpawned) PlayDeathFeedbackClientRpc();
            else ShowDeathFeedback();

            // Thưởng tiền Linh hồn cho tất cả người chơi còn sống (Mục 17.7)
            if (IsServer && (_soulsReward > 0 || (this is BossStateMachine && Hellfire.Player.PlayerWallet.UsesSupply)))
            {
                int reward = this is BossStateMachine ? 150 : this is BruteAI ? 70 :
                    this is RangedZombieAI || this is HellspawnArcherAI ? 40 : 30;
                Hellfire.Player.PlayerWallet.DistributeSoulsToLivingPlayers(
                    Hellfire.Player.PlayerWallet.UsesSupply ? reward : _soulsReward);
            }

            // Ghi nhận chỉ số hạ gục cho tổng kết lượt chơi (Mục 16.11)
            if (IsServer && killerId != ulong.MaxValue)
            {
                Networking.MatchSummaryManager.RecordKill(killerId);
            }

            // Báo xác nhận hạ gục cho người bắn (Mục 16.7)
            if (IsServer && NetworkManager.Singleton != null && NetworkManager.Singleton.ConnectedClients.TryGetValue(killerId, out var killerClient))
            {
                if (killerClient.PlayerObject != null)
                {
                    var wp = killerClient.PlayerObject.GetComponent<WeaponController>();
                    if (wp != null)
                    {
                        wp.NotifyKillConfirmedClientRpc();
                    }
                }
            }

            // Tự hủy sau 3 giây (duy nhất trong FSM quái vật, tránh duplicate race condition Lỗi 02)
            StartCoroutine(DespawnRoutine(3.0f));
        }

        /// <summary>
        /// Tác động lực đẩy văng quái vật khi chết (Death Impulse / Ragdoll Fling).
        /// </summary>
        public void ApplyDeathImpulse(Vector3 hitDirection, float impulseForce)
        {
            if (impulseForce <= 0.01f) return;

            if (GameModeHelper.IsOffline || NetworkObject == null || !NetworkObject.IsSpawned)
            {
                ExecuteDeathImpulsePhysical(hitDirection, impulseForce);
            }
            else if (IsServer)
            {
                ExecuteDeathImpulsePhysical(hitDirection, impulseForce);
                ApplyDeathImpulseClientRpc(hitDirection, impulseForce);
            }
        }

        [ClientRpc]
        private void ApplyDeathImpulseClientRpc(Vector3 hitDirection, float impulseForce)
        {
            if (IsServer) return;
            ExecuteDeathImpulsePhysical(hitDirection, impulseForce);
        }

        private void ExecuteDeathImpulsePhysical(Vector3 hitDirection, float impulseForce)
        {
            if (_navAgent != null)
            {
                _navAgent.enabled = false;
            }

            var rb = GetComponent<Rigidbody>();
            if (rb == null)
            {
                rb = gameObject.AddComponent<Rigidbody>();
                rb.mass = 35f;
                rb.linearDamping = 0.5f;
                rb.angularDamping = 1.0f;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }

            rb.isKinematic = false;
            rb.useGravity = true;

            Vector3 forceVector = hitDirection.normalized * impulseForce + Vector3.up * (impulseForce * 0.45f);
            rb.linearVelocity = forceVector;
            rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 8f;
        }

        [ClientRpc]
        private void PlayDeathFeedbackClientRpc() => ShowDeathFeedback();

        private void ShowDeathFeedback()
        {
            CombatEffects.Emit(transform.position + Vector3.up * .48f, Vector3.up,
                new Color(.92f, .43f, .18f, .66f));
            if (AnimationPresentation != null && AnimationPresentation.PresentsDeath) return;
            if (_meshRoot != null)
            {
                _meshRoot.localRotation = Quaternion.Euler(75f, 0f, 0f);
            }
            else
            {
                transform.localRotation = Quaternion.Euler(75f, 0f, 0f);
            }
        }

        private IEnumerator DespawnRoutine(float delay)
        {
            yield return new WaitForSeconds(delay);

            if (GameModeHelper.IsOffline || NetworkObject == null || !NetworkObject.IsSpawned)
            {
                Destroy(gameObject);
            }
            else if (IsServer && NetworkObject.IsSpawned)
            {
                NetworkObject.Despawn(true);
            }
        }

        /// <summary>
        /// Quét tìm người chơi gần nhất còn sống và không ở trạng thái Downed (Mục 5.1).
        /// </summary>
        protected void SearchNearestLivingPlayer()
        {
            if (GameModeHelper.IsOffline)
            {
                if (PlayerMovement.LocalInstance != null)
                {
                    var localHealth = PlayerMovement.LocalInstance.GetComponent<Health>();
                    if (IsTargetAliveAndValid(localHealth))
                    {
                        float dist = Vector3.Distance(transform.position, PlayerMovement.LocalInstance.transform.position);
                        if (dist <= _detectionRange && HasLineOfSightTo(PlayerMovement.LocalInstance.transform))
                        {
                            _currentTarget = PlayerMovement.LocalInstance.transform;
                            _currentTargetHealth = localHealth;
                            return;
                        }
                    }
                }
            }

            if (NetworkManager.Singleton == null) return;

            float closestDistSqr = _detectionRange * _detectionRange;
            Transform bestTarget = null;
            Health bestTargetHealth = null;

            Vector3 currentPos = transform.position;

            foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;

                var health = client.PlayerObject.GetComponent<Health>();
                if (!IsTargetAliveAndValid(health)) continue;

                Transform playerTrans = client.PlayerObject.transform;
                Vector3 toPlayer = playerTrans.position - currentPos;
                float distSqr = toPlayer.sqrMagnitude;

                if (distSqr < closestDistSqr)
                {
                    if (HasLineOfSightTo(playerTrans))
                    {
                        closestDistSqr = distSqr;
                        bestTarget = playerTrans;
                        bestTargetHealth = health;
                    }
                }
            }

            if (bestTarget != null)
            {
                _currentTarget = bestTarget;
                _currentTargetHealth = bestTargetHealth;
            }
        }

        protected bool HasLineOfSightTo(Transform target)
        {
            if (target == null) return false;

            Vector3 eyePos = transform.position + Vector3.up * 1.2f;
            Vector3 targetCenter = target.position + Vector3.up * 1.0f;
            Vector3 dir = targetCenter - eyePos;
            float dist = dir.magnitude;

            if (dist > _detectionRange) return false;

            // Raycast kiểm tra vật cản tường (không nhìn xuyên tường)
            if (Physics.Raycast(eyePos, dir.normalized, out RaycastHit hit, dist, _sightObstacleMask, QueryTriggerInteraction.Ignore))
            {
                return hit.transform == target || hit.transform.IsChildOf(target);
            }

            return true;
        }

        protected bool IsTargetAliveAndValid(Health targetHealth)
        {
            if (targetHealth == null) return false;
            // Mục tiêu phải là người chơi, còn sống và không trong trạng thái gục (Downed) - (Lỗi 05)
            return targetHealth.IsPlayer && !targetHealth.IsDead.Value && !targetHealth.IsDowned.Value;
        }
    }
}
