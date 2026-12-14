// Script: PlayerRevive.cs
// The owner handles input and HUD feedback. The server validates and times the revive.

using System;
using ExcavationGame.Combat;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ExcavationGame.Player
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

        private const float TargetSearchInterval = 0.15f;

        private Health _myHealth;
        private Health _currentReviveTarget;
        private float _nextTargetSearch;
        private float _localProgress;
        private bool _isHoldingRevive;
        private uint _localAttempt;
        private float _nextReviveAttempt;

        private Health _serverTarget;
        private float _serverCompleteAt;
        private uint _serverAttempt;

        public event Action<string> OnRevivePromptChanged;
        public event Action<float, float> OnReviveProgressChanged;

        public Health MyHealth => _myHealth;

        private void Awake()
        {
            _myHealth = GetComponent<Health>();
        }

        public override void OnNetworkDespawn()
        {
            _serverTarget = null;
            ResetLocalHold();
            SetLocalTarget(null);
            _nextTargetSearch = 0f;
            _nextReviveAttempt = 0f;
        }

        private void Update()
        {
            if (!IsSpawned) return;

            if (IsOwner) UpdateLocalInput();
            if (IsServer) UpdateServerRevive();
        }

        private void UpdateLocalInput()
        {
            bool holdingKey = Keyboard.current != null && Keyboard.current.eKey.isPressed;
            if (_isHoldingRevive && (!holdingKey || !CanRevive(_currentReviveTarget)))
            {
                CancelReviveServerRpc();
                ResetLocalHold();
            }

            if (_myHealth.IsDowned.Value || _myHealth.IsDead.Value)
            {
                SetLocalTarget(null);
                return;
            }

            if (!_isHoldingRevive && Time.time >= _nextTargetSearch)
            {
                _nextTargetSearch = Time.time + TargetSearchInterval;
                SetLocalTarget(FindDownedTeammateNearby());
            }

            if (!holdingKey || !CanRevive(_currentReviveTarget)) return;

            if (!_isHoldingRevive)
            {
                if (Time.time < _nextReviveAttempt) return;
                _isHoldingRevive = true;
                StartReviveServerRpc(_currentReviveTarget.NetworkObjectId, ++_localAttempt);
                if (!_isHoldingRevive) return;
            }

            float progress = Mathf.Min(_localProgress + Time.deltaTime, _reviveHoldDuration);
            if (progress != _localProgress)
            {
                _localProgress = progress;
                OnReviveProgressChanged?.Invoke(_localProgress, _reviveHoldDuration);
            }
        }

        private Health FindDownedTeammateNearby()
        {
            Health nearest = null;
            float nearestDistanceSquared = _reviveDistance * _reviveDistance;
            Vector3 origin = transform.position;

            foreach (var playerObject in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                if (!playerObject.IsPlayerObject || !playerObject.TryGetComponent<Health>(out var health)
                    || !IsDownedTeammate(health))
                    continue;

                float distanceSquared = (origin - health.transform.position).sqrMagnitude;
                if (distanceSquared <= nearestDistanceSquared)
                {
                    nearestDistanceSquared = distanceSquared;
                    nearest = health;
                }
            }

            return nearest;
        }

        private bool IsDownedTeammate(Health target)
        {
            return target != null && target != _myHealth && target.IsSpawned && target.IsPlayer
                && target.isActiveAndEnabled && target.IsDowned.Value && !target.IsDead.Value;
        }

        private bool CanRevive(Health target)
        {
            return !_myHealth.IsDowned.Value && !_myHealth.IsDead.Value && IsDownedTeammate(target)
                && (transform.position - target.transform.position).sqrMagnitude <= _reviveDistance * _reviveDistance;
        }

        private void SetLocalTarget(Health target)
        {
            bool promptChanged = ReferenceEquals(_currentReviveTarget, null) != ReferenceEquals(target, null);
            _currentReviveTarget = target;
            if (promptChanged)
                OnRevivePromptChanged?.Invoke(target != null ? "Giữ [E] để cứu đồng đội" : null);
        }

        private void ResetLocalHold()
        {
            if (!_isHoldingRevive) return;

            _isHoldingRevive = false;
            _localProgress = 0f;
            OnReviveProgressChanged?.Invoke(0f, _reviveHoldDuration);
        }

        [ServerRpc]
        private void StartReviveServerRpc(ulong targetNetworkId, uint attempt)
        {
            if (_serverTarget != null
                || !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(targetNetworkId, out var targetObject)
                || !targetObject.IsPlayerObject || !targetObject.TryGetComponent<Health>(out var target)
                || !CanRevive(target))
            {
                RejectReviveRpc(attempt);
                return;
            }

            _serverTarget = target;
            _serverCompleteAt = Time.time + _reviveHoldDuration;
            _serverAttempt = attempt;
        }

        [ServerRpc]
        private void CancelReviveServerRpc()
        {
            _serverTarget = null;
        }

        private void UpdateServerRevive()
        {
            if (ReferenceEquals(_serverTarget, null)) return;

            if (!CanRevive(_serverTarget))
            {
                _serverTarget = null;
                RejectReviveRpc(_serverAttempt);
                return;
            }

            if (Time.time < _serverCompleteAt) return;

            Health target = _serverTarget;
            _serverTarget = null;
            target.ServerRevive();
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        private void RejectReviveRpc(uint attempt)
        {
            if (!_isHoldingRevive || attempt != _localAttempt) return;

            ResetLocalHold();
            _nextReviveAttempt = Time.time + TargetSearchInterval;
        }
    }
}
