// Script: HellspawnArcherAI.cs
// Mục đích: Cung thủ địa ngục (Hellspawn Archer) - Tấn công tầm xa hitscan, giữ khoảng cách 10–20m (Mục 5.1 & 6.2 đặc tả kỹ thuật).
// Môi trường thực thi: CHỈ TRÊN SERVER.

using Hellfire.Combat;
using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hellfire.AI
{
    [DisallowMultipleComponent]
    public class HellspawnArcherAI : EnemyStateMachine
    {
        [Header("Archer Specific Settings (Mục 6.2: 25 HP, 12 DMG, 3.5 m/s, 10–20m range)")]
        [SerializeField] private float _minComfortDistance = 10f; // Nếu người chơi gần hơn 10m thì lùi lại
        [SerializeField] private float _maxCombatDistance = 20f;  // Tầm xa tối đa để bắn
        [SerializeField, Min(0f)] private float _aimSeconds;
        [SerializeField] private Transform _shotOrigin;
        [SerializeField] private LineRenderer _tracerRenderer;

        private Health _aimTarget;
        private float _releaseTime;
        private readonly RaycastHit[] _shotHits = new RaycastHit[16];
        private static readonly IComparer<RaycastHit> ClosestFirst =
            Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));
        private Coroutine _tracerRoutine;

        protected override void Awake()
        {
            base.Awake();
            _enemyType = EnemyType.HellspawnArcher;
            _moveSpeed = 3.5f;
            _attackDamage = 12f;
            _attackRange = 18f;
            _attackCooldown = 1.6f;
            _soulsReward = 8;
        }

        protected override void UpdateChaseState()
        {
            if (_currentTarget == null || !IsTargetAliveAndValid(_currentTargetHealth))
            {
                _currentTarget = null;
                SetState(EnemyState.Idle);
                return;
            }

            float distToTarget = Vector3.Distance(transform.position, _currentTarget.position);

            // Nếu người chơi ở trong cự ly 10–20m và có tầm nhìn -> Vào Attack
            if (distToTarget >= _minComfortDistance && distToTarget <= _maxCombatDistance && HasLineOfSightTo(_currentTarget))
            {
                SetState(EnemyState.Attack);
                return;
            }

            // Nếu người chơi chạy quá xa (> 20m) -> Tiến lại gần
            if (distToTarget > _maxCombatDistance)
            {
                if (_navAgent.isOnNavMesh)
                {
                    _navAgent.isStopped = false;
                    _navAgent.SetDestination(_currentTarget.position);
                }
            }
            // Nếu người chơi quá gần (< 10m) -> Lùi ra xa (kite)
            else if (distToTarget < _minComfortDistance)
            {
                Vector3 retreatDir = (transform.position - _currentTarget.position).normalized;
                Vector3 retreatTarget = transform.position + retreatDir * 5f;

                if (_navAgent.isOnNavMesh)
                {
                    _navAgent.isStopped = false;
                    _navAgent.SetDestination(retreatTarget);
                }
            }
        }

        protected override void SetState(EnemyState newState)
        {
            if (newState != EnemyState.Attack) _aimTarget = null;
            base.SetState(newState);
        }

        public override void OnNetworkDespawn()
        {
            _aimTarget = null;
            if (_tracerRoutine != null) StopCoroutine(_tracerRoutine);
            _tracerRoutine = null;
            if (_tracerRenderer != null) _tracerRenderer.enabled = false;
            base.OnNetworkDespawn();
        }

        protected override void UpdateAttackState()
        {
            if (_currentTarget == null || !IsTargetAliveAndValid(_currentTargetHealth))
            {
                _currentTarget = null;
                SetState(EnemyState.Idle);
                return;
            }

            float distToTarget = Vector3.Distance(transform.position, _currentTarget.position);

            // Nếu người chơi áp sát < 10m hoặc chạy mất tầm nhìn -> chuyển lại Chase để di chuyển
            if (distToTarget < _minComfortDistance || distToTarget > _maxCombatDistance || !HasLineOfSightTo(_currentTarget))
            {
                SetState(EnemyState.Chase);
                return;
            }

            // Xoay mặt về phía người chơi
            Vector3 lookDir = (_currentTarget.position - transform.position);
            lookDir.y = 0f;
            if (lookDir.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), Time.deltaTime * 10f);
            }

            // The server schedules the shot and rechecks sight, range and target
            // before firing. The client Animator only presents Aim and release.
            if (_aimTarget != null)
            {
                if (Time.time < _releaseTime) return;
                Health intendedTarget = _aimTarget;
                _aimTarget = null;
                if (intendedTarget == _currentTargetHealth)
                    ExecuteRangedHitscanAttack();
                return;
            }

            if (Time.time - _lastAttackTime < _attackCooldown) return;
            _lastAttackTime = Time.time;
            if (GameModeHelper.IsOffline) AnimationPresentation?.PlayAttack();
            else BeginRangedAimClientRpc();
            if (_aimSeconds <= 0f)
            {
                ExecuteRangedHitscanAttack();
                return;
            }
            _aimTarget = _currentTargetHealth;
            _releaseTime = Time.time + _aimSeconds;
        }

        [ClientRpc]
        private void BeginRangedAimClientRpc() => AnimationPresentation?.PlayAttack();

        private void ExecuteRangedHitscanAttack()
        {
            if (_currentTarget == null) return;

            Vector3 shootOrigin = transform.position + Vector3.up * 1.5f;
            Vector3 shootTarget = _currentTarget.position + Vector3.up * 1.0f;
            Vector3 shootDir = (shootTarget - shootOrigin).normalized;

            // Server tự raycast độc lập (Mục 5.1). Bổ sung LayerMask loại trừ quái vật và loại trừ collider bản thân (Lỗi 05)
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            int monsterLayer = LayerMask.NameToLayer("Monster");
            int mask = ~0;
            if (enemyLayer >= 0) mask &= ~(1 << enemyLayer);
            if (monsterLayer >= 0) mask &= ~(1 << monsterLayer);

            var hits = _shotHits;
            int count = Physics.RaycastNonAlloc(shootOrigin, shootDir, hits, _maxCombatDistance, mask,
                QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                // A full buffer can omit the closest hit. Keep the original ordered query in that case.
                hits = Physics.RaycastAll(shootOrigin, shootDir, _maxCombatDistance, mask, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            Array.Sort(hits, 0, count, ClosestFirst);

            Vector3 hitPoint = shootOrigin + shootDir * _maxCombatDistance;

            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.collider.transform.root == transform.root) continue;

                hitPoint = hit.point;
                var playerHealth = hit.collider.GetComponentInParent<Health>();
                if (playerHealth != null && playerHealth.IsPlayer && playerHealth != _health && IsTargetAliveAndValid(playerHealth))
                {
                    var payload = new DamagePayload(_attackDamage, 5f, HitboxType.Torso, NetworkObjectId);
                    playerHealth.TakeDamage(payload);
                    break;
                }

                if (hit.collider.gameObject.isStatic || hit.collider.GetComponentInParent<EnemyStateMachine>() == null)
                {
                    break;
                }
            }

            if (GameModeHelper.IsOffline)
            {
                ShowRangedFeedback(shootOrigin, hitPoint);
            }
            else
            {
                SpawnRangedTracerClientRpc(shootOrigin, hitPoint);
            }
        }

        [ClientRpc]
        private void SpawnRangedTracerClientRpc(Vector3 from, Vector3 to)
            => ShowRangedFeedback(from, to);

        private void ShowRangedFeedback(Vector3 from, Vector3 to)
        {
            if (_shotOrigin != null && AnimationPresentation != null && AnimationPresentation.HasBoundRig)
                from = _shotOrigin.position;
            if (_tracerRoutine != null) StopCoroutine(_tracerRoutine);
            _tracerRoutine = StartCoroutine(ArcherTracerRoutine(from, to));
        }

        private static Material _cachedArcherMaterial;

        private System.Collections.IEnumerator ArcherTracerRoutine(Vector3 from, Vector3 to)
        {
            if (_tracerRenderer == null)
            {
                _tracerRenderer = new GameObject("Archer Tracer").AddComponent<LineRenderer>();
                _tracerRenderer.transform.SetParent(transform, false);
                if (_cachedArcherMaterial == null)
                {
                    var shader = Shader.Find("Sprites/Default");
                    if (shader != null) _cachedArcherMaterial = new Material(shader);
                }
                _tracerRenderer.sharedMaterial = _cachedArcherMaterial;
                _tracerRenderer.shadowCastingMode = ShadowCastingMode.Off;
                _tracerRenderer.receiveShadows = false;
            }

            var lr = _tracerRenderer;
            lr.startWidth = .048f;
            lr.endWidth = .018f;
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.startColor = new Color(1f, .66f, .24f, 1f);
            lr.endColor = new Color(1f, .31f, .09f, .52f);
            lr.enabled = true;

            const float duration = .08f;
            float start = Time.time;
            do
            {
                float travel = Mathf.Clamp01((Time.time - start) / duration);
                lr.SetPosition(0, Vector3.Lerp(from, to, Mathf.Clamp01((travel - .30f) * 1.43f)));
                lr.SetPosition(1, Vector3.Lerp(from, to, Mathf.Min(1f, travel + .36f)));
                yield return null;
            } while (Time.time - start < duration);

            lr.enabled = false;
            _tracerRoutine = null;
        }
    }
}
