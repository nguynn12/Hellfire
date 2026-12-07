using System;
using System.Collections.Generic;
using Hellfire.Combat;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Hellfire.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health))]
    public sealed class PlayerRosterIdentity : NetworkBehaviour
    {
        public static readonly List<PlayerRosterIdentity> ActivePlayers = new List<PlayerRosterIdentity>(4);
        public static event Action OnRosterChanged;

        public NetworkVariable<int> SlotNumber { get; } = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<FixedString64Bytes> DisplayName { get; } = new NetworkVariable<FixedString64Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<int> AvatarIndex { get; } = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public Health Health => _health;
        public new bool IsLocalPlayer => IsOwner;
        public event Action<PlayerRosterIdentity> OnIdentityChanged;

        private Health _health;
        private bool _isRegistered;

        private void Awake()
        {
            _health = GetComponent<Health>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                if (SlotNumber.Value < 1 || SlotNumber.Value > 4)
                {
                    int slot = FindSmallestFreeSlot();
                    if (slot == 0)
                    {
                        Debug.LogError("[PlayerRosterIdentity] Không còn slot trống cho Player.", this);
                        return;
                    }

                    SlotNumber.Value = slot;
                }

                if (DisplayName.Value.Length == 0)
                    DisplayName.Value = new FixedString64Bytes($"P{SlotNumber.Value}");
            }

            SlotNumber.OnValueChanged += HandleSlotNumberChanged;
            DisplayName.OnValueChanged += HandleDisplayNameChanged;
            AvatarIndex.OnValueChanged += HandleAvatarIndexChanged;

            if (!ActivePlayers.Contains(this))
            {
                ActivePlayers.Add(this);
                _isRegistered = true;
            }

            OnIdentityChanged?.Invoke(this);
            OnRosterChanged?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            SlotNumber.OnValueChanged -= HandleSlotNumberChanged;
            DisplayName.OnValueChanged -= HandleDisplayNameChanged;
            AvatarIndex.OnValueChanged -= HandleAvatarIndexChanged;
            UnregisterFromRoster();
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            UnregisterFromRoster();
        }

        public void SetDisplayName(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName)) return;
            SetDisplayName(new FixedString64Bytes(displayName.Trim()));
        }

        public void SetDisplayName(FixedString64Bytes displayName)
        {
            if (!IsSpawned) return;
            if (IsServer)
            {
                ApplyDisplayName(displayName);
            }
            else if (IsOwner)
            {
                SetDisplayNameServerRpc(displayName);
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void SetDisplayNameServerRpc(FixedString64Bytes displayName, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
            ApplyDisplayName(displayName);
        }

        public void SetAvatarIndex(int avatarIndex)
        {
            if (IsServer && IsSpawned)
                AvatarIndex.Value = Mathf.Max(0, avatarIndex);
        }

        private void ApplyDisplayName(FixedString64Bytes displayName)
        {
            if (displayName.Length > 0)
                DisplayName.Value = displayName;
        }

        private int FindSmallestFreeSlot()
        {
            for (int slot = 1; slot <= 4; slot++)
            {
                bool occupied = false;
                for (int i = 0; i < ActivePlayers.Count; i++)
                {
                    PlayerRosterIdentity player = ActivePlayers[i];
                    if (player != null && player != this && player.SlotNumber.Value == slot)
                    {
                        occupied = true;
                        break;
                    }
                }

                if (!occupied) return slot;
            }

            return 0;
        }

        private void UnregisterFromRoster()
        {
            if (!_isRegistered) return;
            _isRegistered = false;
            if (ActivePlayers.Remove(this))
                OnRosterChanged?.Invoke();
        }

        private void HandleSlotNumberChanged(int previous, int current) => OnIdentityChanged?.Invoke(this);
        private void HandleDisplayNameChanged(FixedString64Bytes previous, FixedString64Bytes current) => OnIdentityChanged?.Invoke(this);
        private void HandleAvatarIndexChanged(int previous, int current) => OnIdentityChanged?.Invoke(this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRosterStatics()
        {
            ActivePlayers.Clear();
            OnRosterChanged = null;
        }
    }
}
