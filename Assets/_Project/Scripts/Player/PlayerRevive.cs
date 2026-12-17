// Script: PlayerRevive.cs
// Mục đích: Quản lý cơ chế tương tác Cứu đồng đội (Revive) khi gục (Mục 3.3).
// Môi trường thực thi: Cả hai (Client gửi input giữ phím E, Server xác thực cự ly 2m và thời gian giữ 3s).

using Hellfire.Combat;
using Hellfire.UI;
using Unity.Netcode;
using UnityEngine;

namespace Hellfire.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health))]
    public class PlayerRevive : NetworkBehaviour
    {
        [Header("Revive Settings (Mục 3.3)")]
        [Tooltip("Khoảng cách tối đa để có thể cứu đồng đội (mét)")]
        [SerializeField] private float _reviveDistance = 2.0f;

        [Tooltip("Thời gian giữ phím tương tác để hoàn tất cứu (giây)")]
        [SerializeField] private float _reviveHoldDuration = 3.0f;

#pragma warning disable CS0067
        public event System.Action<string> OnRevivePromptChanged;
        public event System.Action<float, float> OnReviveProgressChanged;
#pragma warning restore CS0067

        internal float HoldSeconds => _reviveHoldDuration;

        internal Health FindTarget(Camera camera)
        {
            if (!IsOwner || !IsSpawned) return null;
            Health target = null;
            float best = 0f;
            foreach (var teammate in PlayerIdentity.All)
            {
                if (teammate == null || !teammate.IsSpawned || teammate.IsOwner ||
                    !teammate.TryGetComponent<Health>(out var health) || !CanRevive(health)) continue;
                if ((transform.position - teammate.transform.position).sqrMagnitude > _reviveDistance * _reviveDistance)
                    continue;
                float score = InteractionPrompt.LookScore(camera, teammate, teammate.transform.position + Vector3.up * .8f);
                if (score <= best) continue;
                best = score;
                target = health;
            }
            return target;
        }

        internal void Begin(Health target) => StartReviveServerRpc(target.NetworkObjectId);
        internal void Cancel(Health target)
        {
            if (IsSpawned && target != null && target.IsSpawned) CancelReviveServerRpc(target.NetworkObjectId);
        }
        internal void Complete(Health target) => CompleteReviveServerRpc(target.NetworkObjectId);

        private bool CanRevive(Health target) => target != null && target.IsSpawned && target.IsPlayer && target.OwnerClientId != OwnerClientId &&
            target.IsDowned.Value && !target.IsDead.Value;

        // ================= SERVER RPC VALIDATION & TIMING =================

        private Health _myHealth;
        private void Awake() => _myHealth = GetComponent<Health>();

        private bool CanRescue => !_myHealth.IsDowned.Value && !_myHealth.IsDead.Value &&
            Networking.GameManager.Instance?.CanPlayerMove() == true;

        private float _serverReviveStartTime;
        private Health _serverReviveTarget;

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                _myHealth.IsDowned.OnValueChanged += HandleReviveStateChanged;
                _myHealth.IsDead.OnValueChanged += HandleReviveStateChanged;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                _myHealth.IsDowned.OnValueChanged -= HandleReviveStateChanged;
                _myHealth.IsDead.OnValueChanged -= HandleReviveStateChanged;
                ClearReviveAttempt();
            }
            base.OnNetworkDespawn();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void StartReviveServerRpc(ulong targetNetworkId)
        {
            ClearReviveAttempt();
            if (!TryGetReviveTarget(targetNetworkId, out var target)) return;

            _serverReviveTarget = target;
            target.IsDowned.OnValueChanged += HandleReviveStateChanged;
            target.IsDead.OnValueChanged += HandleReviveStateChanged;
            _serverReviveStartTime = Time.unscaledTime;
            Debug.Log($"[PlayerRevive] Server: Bắt đầu theo dõi quá trình cứu của Client {OwnerClientId} cho mục tiêu {targetNetworkId}");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void CompleteReviveServerRpc(ulong targetNetworkId)
        {
            var expected = _serverReviveTarget;
            if (expected == null || expected.NetworkObjectId != targetNetworkId) return;

            float heldTime = Time.unscaledTime - _serverReviveStartTime;
            ClearReviveAttempt();
            if (heldTime < _reviveHoldDuration - 0.25f)
            {
                Debug.LogWarning($"[PlayerRevive] Server: Từ chối cứu vì thời gian giữ chưa đủ ({heldTime:F2}s / {_reviveHoldDuration}s)");
                return;
            }

            if (!TryGetReviveTarget(targetNetworkId, out var target) || target != expected) return;

            target.ServerRevive();
            Networking.MatchSummaryManager.RecordRevive(OwnerClientId);
            Debug.Log($"[PlayerRevive] Server: Cứu thành công mục tiêu {targetNetworkId} bởi Client {OwnerClientId}");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void CancelReviveServerRpc(ulong targetNetworkId)
        {
            if (_serverReviveTarget != null && _serverReviveTarget.NetworkObjectId == targetNetworkId)
                ClearReviveAttempt();
        }

        private bool TryGetReviveTarget(ulong id, out Health target)
        {
            target = null;
            return IsSpawned && CanRescue && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out var networkTarget) &&
                networkTarget.TryGetComponent(out target) && CanRevive(target) && IsReviveReachable(target.transform);
        }

        private bool IsReviveReachable(Transform target)
        {
            // Keep the existing server allowance for replicated position lag.
            float maxDistance = _reviveDistance + 1f;
            Vector3 direction = target.position - transform.position;
            float distance = direction.magnitude;
            if (distance > maxDistance) return false;
            if (distance < .01f) return true;
            Vector3 origin = transform.position + Vector3.up * .8f;
            return !Physics.Raycast(origin, direction / distance, out var hit, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(target);
        }

        private void HandleReviveStateChanged(bool previous, bool current) => ClearReviveAttempt();

        private void ClearReviveAttempt()
        {
            if (_serverReviveTarget != null)
            {
                _serverReviveTarget.IsDowned.OnValueChanged -= HandleReviveStateChanged;
                _serverReviveTarget.IsDead.OnValueChanged -= HandleReviveStateChanged;
            }
            _serverReviveTarget = null;
            _serverReviveStartTime = 0f;
        }
    }
}
