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
        protected Transform _currentTarget;
        protected Health _currentTargetHealth;

        private EnemyState _currentState = EnemyState.Idle;
        private float _lastTargetSearchTime;
        protected float _lastAttackTime;
        private Vector3 _spawnPosition;

        private static readonly int BaseColorPropId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorPropId = Shader.PropertyToID("_Color");
        private MaterialPropertyBlock _propBlock;
        private Coroutine _flashCoroutine;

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
            _health = GetComponent<Health>();
            _propBlock = new MaterialPropertyBlock();

            if (_renderers == null || _renderers.Length == 0)
            {
                _renderers = GetComponentsInChildren<Renderer>();
            }
        }

        protected virtual void Start()
        {
            if (GameModeHelper.IsOffline && !IsSpawned)
            {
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
            if (IsServer)
            {
                _health.OnDied -= HandleDeath;
                _health.OnDamageTaken -= HandleDamageTaken;
            }
        }

        protected virtual void Update()
        {
            // BẮT BUỘC: Logic AI chỉ chạy duy nhất trên Server hoặc khi Offline Test, tạm dừng khi đang tạo hầm ngục (Mục 15.1)
            if (!GameModeHelper.IsServerOrOffline || _currentState == EnemyState.Dead || (GameManager.Instance != null && GameManager.Instance.CurrentState.Value == GameState.Generating))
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
                    if (_navAgent.isOnNavMesh)
                    {
                        _navAgent.isStopped = false;
                        _navAgent.speed = _moveSpeed;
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

            if (distToTarget <= _attackRange)
            {
                SetState(EnemyState.Attack);
                return;
            }

            if (_navAgent.isOnNavMesh)
            {
                _navAgent.SetDestination(_currentTarget.position);
            }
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

            // Nếu người chơi chạy ra khỏi tầm tấn công -> quay lại Chase
            if (distToTarget > _attackRange * 1.25f)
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

            // Thực hiện đòn đánh theo nhịp cooldown
            if (Time.time - _lastAttackTime >= _attackCooldown)
            {
                _lastAttackTime = Time.time;
                ExecuteAttack();
            }
        }

        protected virtual void ExecuteAttack()
        {
            if (_currentTargetHealth != null && IsTargetAliveAndValid(_currentTargetHealth))
            {
                // Gây sát thương cận chiến Server-Authoritative lên người chơi qua DamagePayload
                var payload = new DamagePayload(_attackDamage, 0f, HitboxType.Torso, NetworkObjectId);
                _currentTargetHealth.TakeDamage(payload);

                // Phát hiệu ứng đòn đánh cho client
                PlayAttackFeedbackClientRpc();
            }
        }

        [ClientRpc]
        protected void PlayAttackFeedbackClientRpc()
        {
            // Hiệu ứng đòn đánh ngắn hạn
            StartCoroutine(FlashMaterialRoutine(Color.yellow, 0.1f));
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

            if (GameModeHelper.IsOffline)
            {
                if (_flashCoroutine != null) StopCoroutine(_flashCoroutine);
                _flashCoroutine = StartCoroutine(FlashMaterialRoutine(Color.red, 0.12f));
            }
            else
            {
                PlayDamageFeedbackClientRpc();
            }
        }

        [ClientRpc]
        private void PlayDamageFeedbackClientRpc()
        {
            if (_flashCoroutine != null) StopCoroutine(_flashCoroutine);
            _flashCoroutine = StartCoroutine(FlashMaterialRoutine(Color.red, 0.12f));
        }

        protected IEnumerator FlashMaterialRoutine(Color flashColor, float duration)
        {
            if (_renderers == null) yield break;
            if (_propBlock == null) _propBlock = new MaterialPropertyBlock();

            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null)
                {
                    _renderers[i].GetPropertyBlock(_propBlock);
                    _propBlock.SetColor(BaseColorPropId, flashColor);
                    _propBlock.SetColor(LegacyColorPropId, flashColor);
                    _renderers[i].SetPropertyBlock(_propBlock);
                }
            }

            yield return new WaitForSeconds(duration);

            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null)
                {
                    _renderers[i].GetPropertyBlock(_propBlock);
                    _propBlock.Clear();
                    _renderers[i].SetPropertyBlock(_propBlock);
                }
            }
            _flashCoroutine = null;
        }

        protected virtual void HandleDeath(ulong killerId)
        {
            SetState(EnemyState.Dead);
            PlayDeathFeedbackClientRpc();

            // Thưởng tiền Linh hồn cho tất cả người chơi còn sống (Mục 17.7)
            if (IsServer && _soulsReward > 0)
            {
                Hellfire.Player.PlayerWallet.DistributeSoulsToLivingPlayers(_soulsReward);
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
        private void PlayDeathFeedbackClientRpc()
        {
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
                // Nếu va chạm không phải là Player thì bị cản bởi tường
                if (!hit.collider.CompareTag("Player") && hit.transform != target && !hit.transform.IsChildOf(target))
                {
                    return false;
                }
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
