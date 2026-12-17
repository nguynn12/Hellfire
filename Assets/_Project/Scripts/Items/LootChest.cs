// Script: LootChest.cs
// Mục đích: Rương vật phẩm Server-Authoritative rơi bùa lợi hoặc vũ khí theo tỷ lệ đặc tả (Mục 6.3).
// Môi trường thực thi: Cả hai (Server tính toán tỷ lệ rơi & Spawn đồ, Client hiển thị hoạt ảnh mở & UI tương tác).

using System.Collections;
using System.Collections.Generic;
using Hellfire.Combat;
using Hellfire.Networking;
using Hellfire.Player;
using Hellfire.UI;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace Hellfire.Items
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public class LootChest : NetworkBehaviour, IWorldInteraction
    {
        [Header("Chest Configuration")]
        [SerializeField] private bool _isBossChest = false;
        [SerializeField] private float _interactionDistance = 3.0f;
        [SerializeField, Min(0f)] private float _interactionHoldSeconds = .7f;
        [SerializeField] private Transform _dropSpawnPoint;
        [SerializeField] private GameObject _itemPickupPrefab;

        [Header("Loot Tables (Mục 6.2 & 6.3)")]
        [SerializeField] private List<PowerUpData> _powerUpPool = new List<PowerUpData>();
        [SerializeField] private List<WeaponData> _weaponPool = new List<WeaponData>();

        [Header("Visuals & Animation")]
        [SerializeField] private Transform _chestLid;
        [SerializeField] private Vector3 _lidOpenRotation = new Vector3(-65f, 0f, 0f);
        [SerializeField] private float _lidOpenSpeed = 3f;
        [SerializeField] private TextMeshPro _promptText;
        [SerializeField] private Light _chestLight;
        [SerializeField] private GameObject _bossRelicPresentation;
        [SerializeField] private Color _normalChestColor = new Color(0.8f, 0.6f, 0.2f);
        [SerializeField] private Color _bossChestColor = new Color(0.9f, 0.2f, 0.8f);

        [Header("Audio")]
        [SerializeField] private AudioSource _audioSource;
        [SerializeField] private AudioClip _openSound;

        // Server-Authoritative Network Variable (Mục 6.3)
        public NetworkVariable<bool> IsOpened { get; } = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        private readonly NetworkVariable<bool> _isBossChestNet = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        private Quaternion _initialLidRotation;
        private Quaternion _targetLidRotation;
        private GameObject _shownRelic;
        private bool _openedOffline;
        internal bool Opened => IsOpened.Value || _openedOffline;

        public bool IsBossChest
        {
            get => _isBossChestNet.Value || _isBossChest;
            set
            {
                _isBossChest = value;
                if (IsServer && NetworkObject != null && NetworkObject.IsSpawned)
                {
                    _isBossChestNet.Value = value;
                }
                UpdateChestVisuals();
            }
        }

        private void Awake()
        {
            if (_chestLid != null)
            {
                _initialLidRotation = _chestLid.localRotation;
                _targetLidRotation = _initialLidRotation * Quaternion.Euler(_lidOpenRotation);
            }

            if (_dropSpawnPoint == null)
            {
                _dropSpawnPoint = transform;
            }

            if (_audioSource == null) _audioSource = GetComponent<AudioSource>();
            if (_promptText == null) _promptText = GetComponentInChildren<TextMeshPro>();
            if (_promptText != null)
                _promptText.gameObject.SetActive(false);
            if (_chestLight == null) _chestLight = GetComponentInChildren<Light>();
        }

        private void Start()
        {
            UpdateChestVisuals();
        }

        public override void OnNetworkSpawn()
        {
            IsOpened.OnValueChanged += HandleChestOpenedChanged;
            _isBossChestNet.OnValueChanged += HandleBossChestChanged;

            if (IsServer)
            {
                _isBossChestNet.Value = _isBossChest;
            }

            UpdateChestVisuals();

            if (IsOpened.Value)
            {
                ApplyLidState(true, true);
                ShowRelic();
            }
        }

        private void UpdateChestVisuals()
        {
            bool isBoss = _isBossChestNet.Value || _isBossChest;
            if (_chestLight != null)
            {
                _chestLight.color = isBoss ? _bossChestColor : _normalChestColor;
            }
        }

        public override void OnNetworkDespawn()
        {
            IsOpened.OnValueChanged -= HandleChestOpenedChanged;
            _isBossChestNet.OnValueChanged -= HandleBossChestChanged;
        }

        private void HandleBossChestChanged(bool previous, bool current) => UpdateChestVisuals();

        private void HandleChestOpenedChanged(bool previousValue, bool newValue)
        {
            if (newValue)
            {
                StartCoroutine(PresentOpenRoutine());
                if (_audioSource != null && _openSound != null)
                {
                    _audioSource.PlayOneShot(_openSound);
                }

                if (_promptText != null)
                {
                    _promptText.gameObject.SetActive(false);
                }
            }
        }

        private void OnEnable() => InteractionPrompt.Register(this);
        private void OnDisable() => InteractionPrompt.Unregister(this);

        string IWorldInteraction.Prompt => "Open Chest";
        float IWorldInteraction.HoldSeconds => _interactionHoldSeconds;
        Vector3 IWorldInteraction.InteractionPoint => transform.position + Vector3.up * .5f;
        bool IWorldInteraction.Confirmed => Opened;

        bool IWorldInteraction.IsAvailable(Vector3 position) =>
            (IsSpawned || GameModeHelper.IsOffline) && !Opened &&
            (transform.position - position).sqrMagnitude <= _interactionDistance * _interactionDistance;

        void IWorldInteraction.Interact(PlayerMovement player)
        {
            if (!((IWorldInteraction)this).IsAvailable(player.transform.position)) return;
            if (GameModeHelper.IsOffline) PerformOpenChestServer(player.gameObject);
            else RequestOpenChestServerRpc();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestOpenChestServerRpc(RpcParams rpcParams = default)
        {
            if (!IsSpawned || IsOpened.Value || GameManager.Instance?.CanPlayerMove() != true) return;

            ulong callerClientId = rpcParams.Receive.SenderClientId;
            if (NetworkManager.Singleton.ConnectedClients.TryGetValue(callerClientId, out var client))
            {
                var playerObj = client.PlayerObject;
                if (playerObj != null && playerObj.TryGetComponent<Health>(out var health) &&
                    !health.IsDowned.Value && !health.IsDead.Value)
                {
                    float distance = Vector3.Distance(transform.position, playerObj.transform.position);
                    if (distance > _interactionDistance + 1.5f)
                    {
                        Debug.LogWarning($"[LootChest] Client {callerClientId} ở quá xa ({distance:F1}m) để mở rương!");
                        return;
                    }

                    // Thực hiện mở rương và rơi vật phẩm
                    PerformOpenChestServer(playerObj.gameObject);
                }
            }
        }

        private void PerformOpenChestServer(GameObject openerPlayer)
        {
            if (GameModeHelper.IsOffline)
            {
                if (_openedOffline) return;
                _openedOffline = true;
                HandleChestOpenedChanged(false, true);
            }
            else
            {
                IsOpened.Value = true;
            }

            // Xác định vật phẩm rơi dựa trên tỷ lệ chốt (Mục 6.3)
            bool isBoss = _isBossChestNet.Value || _isBossChest;
            if (isBoss)
            {
                // RƯƠNG BOSS: 100% rơi ít nhất 1 bùa lợi
                DropRandomPowerUp(GetSpawnOffset(0));

                // TODO(cần xác nhận): tỉ lệ rơi thêm vũ khí ở rương boss tạm đặt 50% theo mục 13
                float extraWeaponRoll = Random.value;
                if (extraWeaponRoll < 0.5f)
                {
                    DropRandomWeapon(openerPlayer, GetSpawnOffset(1));
                }
            }
            else
            {
                // RƯƠNG THƯỜNG: 40% Bùa lợi, 60% Vũ khí (Mục 6.3)
                float roll = Random.value;
                if (roll < 0.40f)
                {
                    DropRandomPowerUp(GetSpawnOffset(0));
                }
                else
                {
                    DropRandomWeapon(openerPlayer, GetSpawnOffset(0));
                }
            }
        }

        private Vector3 GetSpawnOffset(int index)
        {
            Vector3 origin = _dropSpawnPoint != null ? _dropSpawnPoint.position : transform.position + Vector3.up * 0.5f;
            Vector3 offset = (index == 0) ? transform.forward * 0.8f : (transform.forward * 0.8f + transform.right * 0.8f);
            return origin + offset;
        }

        private void DropRandomPowerUp(Vector3 spawnPosition)
        {
            if (_powerUpPool == null || _powerUpPool.Count == 0 || _itemPickupPrefab == null)
            {
                Debug.LogWarning("[LootChest] Danh sách PowerUpPool rỗng hoặc thiếu ItemPickupPrefab!");
                return;
            }

            int index = Random.Range(0, _powerUpPool.Count);
            var chosenPowerUp = _powerUpPool[index];

            GameObject spawnedObj = Instantiate(_itemPickupPrefab, spawnPosition, Quaternion.identity);
            var netObj = spawnedObj.GetComponent<NetworkObject>();
            var pickup = spawnedObj.GetComponent<ItemPickup>();

            if (!GameModeHelper.IsOffline && netObj != null && !netObj.IsSpawned)
            {
                netObj.Spawn(true);
            }

            if (pickup != null)
            {
                pickup.InitializePowerUp(chosenPowerUp);
            }

            Debug.Log($"[LootChest] Đã rơi bùa lợi: {chosenPowerUp.PowerUpName} tại {spawnPosition}");
        }

        private void DropRandomWeapon(GameObject openerPlayer, Vector3 spawnPosition)
        {
            if (_weaponPool == null || _weaponPool.Count == 0 || _itemPickupPrefab == null)
            {
                Debug.LogWarning("[LootChest] Danh sách WeaponPool rỗng hoặc thiếu ItemPickupPrefab!");
                return;
            }

            // Gợi ý loại trừ vũ khí người chơi đang cầm (Mục 6.3)
            WeaponData heldWeapon = null;
            if (openerPlayer != null)
            {
                var weaponCtrl = openerPlayer.GetComponent<WeaponController>();
                if (weaponCtrl != null)
                {
                    heldWeapon = weaponCtrl.CurrentWeaponData;
                }
            }

            var candidates = new List<WeaponData>();
            foreach (var w in _weaponPool)
            {
                if (w != null && (heldWeapon == null || w.WeaponId != heldWeapon.WeaponId))
                {
                    candidates.Add(w);
                }
            }

            // Nếu người chơi đang cầm duy nhất loại đó hoặc danh sách lọc rỗng, dùng toàn bộ pool
            if (candidates.Count == 0)
            {
                candidates.AddRange(_weaponPool);
            }

            var chosenWeapon = candidates[Random.Range(0, candidates.Count)];

            GameObject spawnedObj = Instantiate(_itemPickupPrefab, spawnPosition, Quaternion.identity);
            var netObj = spawnedObj.GetComponent<NetworkObject>();
            var pickup = spawnedObj.GetComponent<ItemPickup>();

            if (!GameModeHelper.IsOffline && netObj != null && !netObj.IsSpawned)
            {
                netObj.Spawn(true);
            }

            if (pickup != null)
            {
                pickup.InitializeWeapon(chosenWeapon);
            }

            Debug.Log($"[LootChest] Đã rơi vũ khí: {chosenWeapon.WeaponName} tại {spawnPosition}");
        }

        private IEnumerator PresentOpenRoutine()
        {
            if (_chestLid != null)
            {
                float elapsed = 0f;
                Quaternion startRot = _chestLid.localRotation;
                while (elapsed < 1.0f)
                {
                    elapsed += Time.deltaTime * _lidOpenSpeed;
                    _chestLid.localRotation = Quaternion.Slerp(startRot, _targetLidRotation, elapsed);
                    yield return null;
                }
                _chestLid.localRotation = _targetLidRotation;
            }
            ShowRelic();
        }

        private void ShowRelic()
        {
            if (!IsBossChest || _bossRelicPresentation == null || _shownRelic != null) return;
            _shownRelic = Instantiate(_bossRelicPresentation, transform, false);
            _shownRelic.name = "UltimateRelicPresentation";
            // The visual floats beside the lid, clear of the loot sockets in front of the chest.
            _shownRelic.transform.SetLocalPositionAndRotation(new Vector3(-.86f, .58f, -.11f), Quaternion.identity);
        }

        private void ApplyLidState(bool isOpen, bool instant)
        {
            if (_chestLid == null) return;

            if (isOpen)
            {
                _chestLid.localRotation = _targetLidRotation;
            }
            else
            {
                _chestLid.localRotation = _initialLidRotation;
            }
        }
    }
}
