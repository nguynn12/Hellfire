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
            if (IsSpawned) CancelReviveServerRpc(target.NetworkObjectId);
        }
        internal void Complete(Health target) => CompleteReviveServerRpc(target.NetworkObjectId);

        private bool CanRevive(Health target) => target != null && target.IsPlayer && target.OwnerClientId != OwnerClientId &&
            target.IsDowned.Value && !target.IsDead.Value;

        // ================= SERVER RPC VALIDATION & TIMING =================

        private Health _myHealth;
        private void Awake() => _myHealth = GetComponent<Health>();

        private bool CanRescue => !_myHealth.IsDowned.Value && !_myHealth.IsDead.Value &&
            Networking.GameManager.Instance?.CanPlayerMove() == true;

        private float _serverReviveStartTime;
        private ulong? _serverReviveTargetId;

        [Rpc(SendTo.Server)]
        private void StartReviveServerRpc(ulong targetNetworkId)
        {
            if (!CanRescue || !NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(targetNetworkId, out var targetNetObj))
            {
                return;
            }

            var targetHealth = targetNetObj.GetComponent<Health>();
            if (!CanRevive(targetHealth))
            {
                return;
            }

            float dist = Vector3.Distance(transform.position, targetNetObj.transform.position);
            if (dist > _reviveDistance + 1.0f)
            {
                return;
            }

            _serverReviveTargetId = targetNetworkId;
            _serverReviveStartTime = Time.unscaledTime;
            Debug.Log($"[PlayerRevive] Server: Bắt đầu theo dõi quá trình cứu của Client {OwnerClientId} cho mục tiêu {targetNetworkId}");
        }

        [Rpc(SendTo.Server)]
        private void CompleteReviveServerRpc(ulong targetNetworkId)
        {
            if (_serverReviveTargetId != targetNetworkId)
            {
                Debug.LogWarning($"[PlayerRevive] Server: Từ chối hoàn tất cứu vì mục tiêu không khớp {_serverReviveTargetId} != {targetNetworkId}");
                return;
            }

            float heldTime = Time.unscaledTime - _serverReviveStartTime;
            if (heldTime < _reviveHoldDuration - 0.25f)
            {
                Debug.LogWarning($"[PlayerRevive] Server: Từ chối cứu vì thời gian giữ chưa đủ ({heldTime:F2}s / {_reviveHoldDuration}s)");
                return;
            }

            if (!CanRescue || !NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(targetNetworkId, out var targetNetObj))
            {
                return;
            }

            var targetHealth = targetNetObj.GetComponent<Health>();
            if (!CanRevive(targetHealth))
            {
                return;
            }

            float dist = Vector3.Distance(transform.position, targetNetObj.transform.position);
            if (dist <= _reviveDistance + 1.0f)
            {
                targetHealth.ServerRevive();
                Networking.MatchSummaryManager.RecordRevive(OwnerClientId);
                _serverReviveTargetId = null;
                _serverReviveStartTime = 0f;
                Debug.Log($"[PlayerRevive] Server: Cứu thành công mục tiêu {targetNetworkId} bởi Client {OwnerClientId}");
            }
        }

        [Rpc(SendTo.Server)]
        private void CancelReviveServerRpc(ulong targetNetworkId)
        {
            if (_serverReviveTargetId == targetNetworkId)
            {
                _serverReviveTargetId = null;
                _serverReviveStartTime = 0f;
            }
            Debug.Log($"[PlayerRevive] Client {OwnerClientId} đã hủy cứu người chơi {targetNetworkId}");
        }
    }
}
