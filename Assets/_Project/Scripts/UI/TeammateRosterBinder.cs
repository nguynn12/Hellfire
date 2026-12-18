using System;
using Hellfire.Combat;
using Hellfire.Networking;
using Hellfire.Player;
using Unity.Netcode;
using UnityEngine;

namespace Hellfire.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerHUD))]
    public sealed class TeammateRosterBinder : MonoBehaviour
    {
        [SerializeField] private PlayerHUD _playerHud;
        [SerializeField] private Sprite[] avatarSprites;

        private readonly PlayerRosterIdentity[] _candidatePlayers = new PlayerRosterIdentity[3];
        private BoundTeammate[] _bindings;

        private sealed class BoundTeammate
        {
            private readonly TeammateRosterBinder _owner;

            public readonly int Index;
            public PlayerRosterIdentity Identity;
            public Health Health;
            public string CachedDisplayName;
            public int LastDisplayedDownedSecond = int.MinValue;

            public readonly NetworkVariable<float>.OnValueChangedDelegate CurrentHealthChanged;
            public readonly NetworkVariable<float>.OnValueChangedDelegate MaxHealthChanged;
            public readonly NetworkVariable<bool>.OnValueChangedDelegate DownedChanged;
            public readonly NetworkVariable<bool>.OnValueChangedDelegate DeadChanged;
            public readonly NetworkVariable<float>.OnValueChangedDelegate DownedTimerChanged;
            public readonly Action<PlayerRosterIdentity> IdentityChanged;

            public BoundTeammate(TeammateRosterBinder owner, int index)
            {
                _owner = owner;
                Index = index;
                CurrentHealthChanged = HandleHealthChanged;
                MaxHealthChanged = HandleHealthChanged;
                DownedChanged = HandleStateChanged;
                DeadChanged = HandleStateChanged;
                DownedTimerChanged = HandleDownedTimerChanged;
                IdentityChanged = HandleIdentityChanged;
            }

            private void HandleHealthChanged(float previous, float current) => _owner.Refresh(this);
            private void HandleStateChanged(bool previous, bool current) => _owner.Refresh(this);
            private void HandleDownedTimerChanged(float previous, float current) => _owner.RefreshDownedTimer(this, current);
            private void HandleIdentityChanged(PlayerRosterIdentity identity) => _owner.HandleIdentityChanged(this);
        }

        private void Awake()
        {
            if (_playerHud == null) _playerHud = GetComponent<PlayerHUD>();
            _bindings = new BoundTeammate[3];
            for (int i = 0; i < _bindings.Length; i++)
                _bindings[i] = new BoundTeammate(this, i);
        }

        private void OnEnable()
        {
            PlayerRosterIdentity.OnRosterChanged += RebuildRoster;
            if (_playerHud != null)
                _playerHud.DebugHealthPreviewModeChanged += HandleDebugPreviewModeChanged;
            RebuildRoster();
        }

        private void OnDisable()
        {
            PlayerRosterIdentity.OnRosterChanged -= RebuildRoster;
            if (_playerHud != null)
                _playerHud.DebugHealthPreviewModeChanged -= HandleDebugPreviewModeChanged;
            ClearBindings();
            if (_playerHud != null && !_playerHud.IsDebugHealthPreviewActive)
                _playerHud.SetTeammatesActiveCount(0);
        }

        private void HandleDebugPreviewModeChanged()
        {
            if (_playerHud == null || !_playerHud.IsDebugHealthPreviewActive)
                RebuildRoster();
        }

        private void RebuildRoster()
        {
            if (_playerHud == null) return;
            if (_playerHud.IsDebugHealthPreviewActive) return;

            NetworkManager networkManager = NetworkManager.Singleton;
            if (GameModeHelper.IsOffline || networkManager == null || !networkManager.IsListening)
            {
                ClearBindings();
                _playerHud.SetTeammatesActiveCount(0);
                return;
            }

            bool hasLocalPlayer = false;
            int candidateCount = 0;
            Array.Clear(_candidatePlayers, 0, _candidatePlayers.Length);

            for (int i = 0; i < PlayerRosterIdentity.ActivePlayers.Count; i++)
            {
                PlayerRosterIdentity player = PlayerRosterIdentity.ActivePlayers[i];
                if (player == null || !player.IsSpawned) continue;
                if (player.IsLocalPlayer)
                {
                    hasLocalPlayer = true;
                    continue;
                }

                if (player.Health == null || player.SlotNumber.Value < 1 || player.SlotNumber.Value > 4)
                    continue;

                InsertCandidate(player, ref candidateCount);
            }

            if (!hasLocalPlayer)
            {
                ClearBindings();
                _playerHud.SetTeammatesActiveCount(0);
                return;
            }

            for (int i = 0; i < _bindings.Length; i++)
            {
                BoundTeammate binding = _bindings[i];
                PlayerRosterIdentity desired = i < candidateCount ? _candidatePlayers[i] : null;
                if (binding.Identity != desired)
                {
                    Unbind(binding);
                    if (desired != null) Bind(binding, desired);
                }

                if (binding.Identity != null)
                {
                    RefreshAvatar(binding);
                    Refresh(binding);
                }
            }

            _playerHud.SetTeammatesActiveCount(candidateCount);
        }

        private void InsertCandidate(PlayerRosterIdentity player, ref int count)
        {
            int slot = player.SlotNumber.Value;
            if (count < _candidatePlayers.Length)
            {
                int insertAt = count;
                while (insertAt > 0 && _candidatePlayers[insertAt - 1].SlotNumber.Value > slot)
                {
                    _candidatePlayers[insertAt] = _candidatePlayers[insertAt - 1];
                    insertAt--;
                }
                _candidatePlayers[insertAt] = player;
                count++;
                return;
            }

            if (slot >= _candidatePlayers[_candidatePlayers.Length - 1].SlotNumber.Value) return;
            int target = _candidatePlayers.Length - 1;
            while (target > 0 && _candidatePlayers[target - 1].SlotNumber.Value > slot)
            {
                _candidatePlayers[target] = _candidatePlayers[target - 1];
                target--;
            }
            _candidatePlayers[target] = player;
        }

        private void Bind(BoundTeammate binding, PlayerRosterIdentity identity)
        {
            Health health = identity.Health;
            if (health == null) return;

            binding.Identity = identity;
            binding.Health = health;
            binding.CachedDisplayName = identity.DisplayName.Value.ToString();
            binding.LastDisplayedDownedSecond = int.MinValue;

            identity.OnIdentityChanged += binding.IdentityChanged;
            health.CurrentHealth.OnValueChanged += binding.CurrentHealthChanged;
            health.MaxHealthNet.OnValueChanged += binding.MaxHealthChanged;
            health.IsDowned.OnValueChanged += binding.DownedChanged;
            health.IsDead.OnValueChanged += binding.DeadChanged;
            health.DownedTimer.OnValueChanged += binding.DownedTimerChanged;

            RefreshAvatar(binding);
            Refresh(binding);
        }

        private void Unbind(BoundTeammate binding)
        {
            if (binding.Identity != null)
                binding.Identity.OnIdentityChanged -= binding.IdentityChanged;
            if (binding.Health != null)
            {
                binding.Health.CurrentHealth.OnValueChanged -= binding.CurrentHealthChanged;
                binding.Health.MaxHealthNet.OnValueChanged -= binding.MaxHealthChanged;
                binding.Health.IsDowned.OnValueChanged -= binding.DownedChanged;
                binding.Health.IsDead.OnValueChanged -= binding.DeadChanged;
                binding.Health.DownedTimer.OnValueChanged -= binding.DownedTimerChanged;
            }

            binding.Identity = null;
            binding.Health = null;
            binding.CachedDisplayName = null;
            binding.LastDisplayedDownedSecond = int.MinValue;
        }

        private void ClearBindings()
        {
            if (_bindings == null) return;
            for (int i = 0; i < _bindings.Length; i++)
                Unbind(_bindings[i]);
            Array.Clear(_candidatePlayers, 0, _candidatePlayers.Length);
        }

        private void HandleIdentityChanged(BoundTeammate binding)
        {
            if (binding.Identity != null)
                binding.CachedDisplayName = binding.Identity.DisplayName.Value.ToString();
            RebuildRoster();
        }

        private void RefreshAvatar(BoundTeammate binding)
        {
            int avatarIndex = binding.Identity != null ? binding.Identity.AvatarIndex.Value : -1;
            Sprite avatar = avatarSprites != null && avatarIndex >= 0 && avatarIndex < avatarSprites.Length
                ? avatarSprites[avatarIndex]
                : null;
            _playerHud.SetTeammateAvatar(binding.Index, avatar);
        }

        private void RefreshDownedTimer(BoundTeammate binding, float newValue)
        {
            int displayedSecond = Mathf.CeilToInt(Mathf.Max(0f, newValue));
            if (displayedSecond == binding.LastDisplayedDownedSecond) return;
            Refresh(binding);
        }

        private void Refresh(BoundTeammate binding)
        {
            if (_playerHud == null || _playerHud.IsDebugHealthPreviewActive || binding.Identity == null || binding.Health == null)
                return;

            Health health = binding.Health;
            float currentHealth = health.CurrentHealthValue;
            float maxHealth = health.MaxHealthValue;
            bool isDownedOrDead = health.IsDownedValue || health.IsDeadValue;
            float downedTime = health.IsSpawned ? health.DownedTimer.Value : 0f;
            binding.LastDisplayedDownedSecond = Mathf.CeilToInt(Mathf.Max(0f, downedTime));

            _playerHud.UpdateTeammate(binding.Index, binding.CachedDisplayName, currentHealth,
                maxHealth, isDownedOrDead, downedTime);
        }
    }
}
