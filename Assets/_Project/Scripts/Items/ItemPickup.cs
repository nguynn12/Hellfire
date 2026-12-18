// Script: ItemPickup.cs
// Mục đích: Vật phẩm rơi trên sàn đấu (Bùa lợi hoặc Vũ khí) mà người chơi có thể nhặt (Mục 6.1, 6.2 & 6.3).
// Môi trường thực thi: Cả hai (Server quản lý nhặt và áp dụng, Client hiển thị hoạt ảnh & nhãn tên).

using System.Collections.Generic;
using Hellfire.Combat;
using Hellfire.Networking;
using Hellfire.Player;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Hellfire.Items
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public class ItemPickup : NetworkBehaviour
    {
        [Header("Databases (For Network Lookup)")]
        [SerializeField] private List<PowerUpData> _powerUpDatabase = new List<PowerUpData>();
        [SerializeField] private List<WeaponData> _weaponDatabase = new List<WeaponData>();

        [Header("Direct References (Server Override)")]
        [SerializeField] private ItemPickupType _pickupType = ItemPickupType.PowerUp;
        [SerializeField] private PowerUpData _powerUpData;
        [SerializeField] private WeaponData _weaponData;

        [System.Serializable]
        private struct WeaponDisplay
        {
            public WeaponData Weapon;
            public Mesh Mesh;
            public Material Material;
            public Quaternion Rotation;
        }

        [Header("Visuals & UI")]
        [SerializeField] private MeshRenderer _meshRenderer;
        [SerializeField] private MeshRenderer _powerUpVisual;
        [SerializeField] private WeaponDisplay[] _weaponDisplays = System.Array.Empty<WeaponDisplay>();
        [SerializeField] private Light _pointLight;
        [SerializeField] private TextMeshPro _nameLabel;
        [SerializeField] private float _spinSpeed = 90f;
        [SerializeField] private float _bobFrequency = 2f;
        [SerializeField] private float _bobAmplitude = 0.15f;

        [Header("Audio")]
        [SerializeField] private AudioSource _audioSource;
        [SerializeField] private AudioClip _pickupSound;

        private MaterialPropertyBlock _itemPropBlock;
        private MeshFilter _meshFilter;
        private Mesh _indicatorMesh;
        private Material _indicatorMaterial;
        private Vector3 _indicatorPosition, _indicatorScale;
        private Quaternion _indicatorRotation;
        private float _indicatorLightIntensity, _indicatorLabelSize;
        private Vector3 _indicatorLightPosition;
        private static readonly int BaseColorPropId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorPropId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorPropId = Shader.PropertyToID("_EmissionColor");

        // Network State
        private readonly NetworkVariable<int> _netPickupType = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        private readonly NetworkVariable<FixedString64Bytes> _netItemId = new NetworkVariable<FixedString64Bytes>(
            string.Empty,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        private readonly NetworkVariable<int> _netAmmoInMag = new NetworkVariable<int>(
            -1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        private readonly NetworkVariable<int> _netReserveAmmo = new NetworkVariable<int>(
            -1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        private int _rawAmmoInMag = -1;
        private int _rawReserveAmmo = -1;

        private Vector3 _initialPosition;
        private bool _hasDespawned = false;
        private SphereCollider _pickupTrigger;

        public ItemPickupType Type => (ItemPickupType)_netPickupType.Value;
        public PowerUpData PowerUp => _powerUpData;
        public WeaponData Weapon => _weaponData;
        public int CurrentAmmoInMag => (NetworkObject != null && NetworkObject.IsSpawned) ? _netAmmoInMag.Value : _rawAmmoInMag;
        public int CurrentReserveAmmo => (NetworkObject != null && NetworkObject.IsSpawned) ? _netReserveAmmo.Value : _rawReserveAmmo;

        private float _pickupEnableTime;

        public void SetPickupCooldown(float seconds)
        {
            _pickupEnableTime = Time.time + Mathf.Max(0f, seconds);
        }

        private void Awake()
        {
            _initialPosition = transform.position;
            _pickupTrigger = GetComponent<SphereCollider>();
            if (_meshRenderer == null) _meshRenderer = GetComponentInChildren<MeshRenderer>();
            if (_pointLight == null) _pointLight = GetComponentInChildren<Light>();
            if (_nameLabel == null) _nameLabel = GetComponentInChildren<TextMeshPro>();
            if (_audioSource == null) _audioSource = GetComponent<AudioSource>();
        }

        public override void OnNetworkSpawn()
        {
            _initialPosition = transform.position;
            _netItemId.OnValueChanged += HandleItemIdChanged;
            _netPickupType.OnValueChanged += HandlePickupTypeChanged;

            ResolveItemDataFromNetwork();
            UpdateVisuals();
        }

        public override void OnNetworkDespawn()
        {
            _netItemId.OnValueChanged -= HandleItemIdChanged;
            _netPickupType.OnValueChanged -= HandlePickupTypeChanged;
        }

        private void HandleItemIdChanged(FixedString64Bytes oldVal, FixedString64Bytes newVal)
        {
            ResolveItemDataFromNetwork();
            UpdateVisuals();
        }

        private void HandlePickupTypeChanged(int oldVal, int newVal)
        {
            ResolveItemDataFromNetwork();
            UpdateVisuals();
        }

        /// <summary>
        /// Cấu hình vật phẩm trên Server trước khi Spawn ra mạng.
        /// </summary>
        public void InitializePowerUp(PowerUpData data)
        {
            if (GameModeHelper.IsOffline)
            {
                _pickupType = ItemPickupType.PowerUp;
                _powerUpData = data;
                _weaponData = null;
                UpdateVisuals();
                return;
            }

            bool isServerAuthorized = IsServer || (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer);
            if (!isServerAuthorized && NetworkObject != null && NetworkObject.IsSpawned) return;

            _pickupType = ItemPickupType.PowerUp;
            _powerUpData = data;
            _weaponData = null;

            if (isServerAuthorized)
            {
                _netPickupType.Value = (int)ItemPickupType.PowerUp;
                _netItemId.Value = data != null ? data.Type.ToString() : string.Empty;
            }

            UpdateVisuals();
        }

        /// <summary>
        /// Cấu hình vũ khí trên Server trước khi Spawn ra mạng (hỗ trợ bảo lưu số đạn).
        /// </summary>
        public void InitializeWeapon(WeaponData data, int ammoInMag = -1, int reserveAmmo = -1)
        {
            int finalMag = ammoInMag >= 0 ? ammoInMag : (data != null ? data.MagSize : 0);
            int finalReserve = reserveAmmo >= 0 ? reserveAmmo : (data != null ? data.MaxReserveAmmo : 0);

            _rawAmmoInMag = finalMag;
            _rawReserveAmmo = finalReserve;

            if (GameModeHelper.IsOffline)
            {
                _pickupType = ItemPickupType.Weapon;
                _weaponData = data;
                _powerUpData = null;
                UpdateVisuals();
                return;
            }

            bool isServerAuthorized = IsServer || (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer);
            if (!isServerAuthorized && NetworkObject != null && NetworkObject.IsSpawned) return;

            _pickupType = ItemPickupType.Weapon;
            _weaponData = data;
            _powerUpData = null;

            if (isServerAuthorized)
            {
                _netPickupType.Value = (int)ItemPickupType.Weapon;
                _netItemId.Value = data != null ? data.NetworkKey : string.Empty;
                _netAmmoInMag.Value = finalMag;
                _netReserveAmmo.Value = finalReserve;
            }

            UpdateVisuals();
        }

        private void ResolveItemDataFromNetwork()
        {
            string id = _netItemId.Value.ToString();
            var category = (ItemPickupType)_netPickupType.Value;

            if (category == ItemPickupType.PowerUp)
            {
                _weaponData = null;
                if (_powerUpDatabase != null)
                {
                    _powerUpData = _powerUpDatabase.Find(p => p != null && p.Type.ToString() == id);
                }
            }
            else
            {
                _powerUpData = null;
                if (WeaponData.IsVariantKey(id))
                    _weaponData = WeaponData.ResolveVariantKey(id);
                else if (_weaponDatabase != null)
                    _weaponData = _weaponDatabase.Find(w => w != null && w.WeaponId == id);
            }
        }

        private void UpdateVisuals()
        {
            Color displayColor = Color.white;
            string displayName = "Item";

            ItemPickupType activeType = GameModeHelper.IsOffline ? _pickupType : (ItemPickupType)_netPickupType.Value;

            if (activeType == ItemPickupType.PowerUp && _powerUpData != null)
            {
                displayColor = _powerUpData.PickupColor;
                displayName = $"{_powerUpData.PowerUpName}\n<size=70%>{_powerUpData.Description}</size>";
            }
            else if (activeType == ItemPickupType.Weapon && _weaponData != null)
            {
                displayColor = new Color(1f, 0.6f, 0.1f); // Màu cam vũ khí
                int mag = CurrentAmmoInMag >= 0 ? CurrentAmmoInMag : _weaponData.MagSize;
                displayName = $"{_weaponData.WeaponName}\n<size=70%>Ammo: {mag}/{_weaponData.MagSize} | Damage: {_weaponData.BaseDamage}</size>";
            }

            bool hasModel = _meshRenderer != null &&
                ApplyWeaponDisplay(activeType == ItemPickupType.Weapon ? _weaponData : null);
            bool showAmulet = activeType == ItemPickupType.PowerUp && _powerUpData != null && _powerUpVisual != null;
            if (_powerUpVisual != null)
            {
                _powerUpVisual.enabled = showAmulet;
                if (showAmulet)
                {
                    _itemPropBlock ??= new MaterialPropertyBlock();
                    _itemPropBlock.Clear();
                    _itemPropBlock.SetColor(EmissionColorPropId, Color.Lerp(Color.white, displayColor, .45f) * .36f);
                    _powerUpVisual.SetPropertyBlock(_itemPropBlock);
                }
            }
            if (_meshRenderer != null)
            {
                _meshRenderer.enabled = !showAmulet;
                if (hasModel) _meshRenderer.SetPropertyBlock(null);
                else
                {
                    _itemPropBlock ??= new MaterialPropertyBlock();
                    _meshRenderer.GetPropertyBlock(_itemPropBlock);
                    _itemPropBlock.SetColor(BaseColorPropId, displayColor);
                    _itemPropBlock.SetColor(LegacyColorPropId, displayColor);
                    _meshRenderer.SetPropertyBlock(_itemPropBlock);
                }
            }

            if (_pointLight != null)
            {
                _pointLight.color = Color.Lerp(displayColor, new Color(1f, .95f, .82f), .35f);
                _pointLight.intensity = _indicatorLightIntensity * (hasModel ? .42f : 1f);
                _pointLight.transform.localPosition = _indicatorLightPosition +
                    (hasModel ? Vector3.up * .32f : Vector3.zero);
            }

            if (_nameLabel != null)
            {
                _nameLabel.text = displayName;
                _nameLabel.color = displayColor;
                _nameLabel.fontSize = _indicatorLabelSize * (hasModel ? .80f : 1f);
            }
        }

        private bool ApplyWeaponDisplay(WeaponData item)
        {
            if (_meshFilter == null) return false;
            var visual = _meshFilter.transform;
            foreach (var display in _weaponDisplays)
            {
                if (item == null || item != display.Weapon || display.Mesh == null || display.Material == null) continue;
                var bounds = display.Mesh.bounds;
                float extent = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
                if (extent <= .0001f) continue;
                float scale = .62f / extent;
                Quaternion rotation = Quaternion.Euler(-17f, 28f, -11f) * display.Rotation;
                // The indicator's collider and bob still belong to the pickup root.
                visual.SetLocalPositionAndRotation(_indicatorPosition + Vector3.up * .12f -
                    rotation * (bounds.center * scale), rotation);
                visual.localScale = Vector3.one * scale;
                _meshFilter.sharedMesh = display.Mesh;
                _meshRenderer.sharedMaterial = display.Material;
                return true;
            }

            visual.SetLocalPositionAndRotation(_indicatorPosition, _indicatorRotation);
            visual.localScale = _indicatorScale;
            _meshFilter.sharedMesh = _indicatorMesh;
            _meshRenderer.sharedMaterial = _indicatorMaterial;
            return false;
        }

        private static Camera _cachedMainCamera;

        private void Update()
        {
            // Hoạt ảnh xoay và nhấp nhô cục bộ (Client & Host)
            transform.Rotate(Vector3.up * (_spinSpeed * Time.deltaTime), Space.World);

            float newY = _initialPosition.y + Mathf.Sin(Time.time * _bobFrequency) * _bobAmplitude;
            transform.position = new Vector3(transform.position.x, newY, transform.position.z);

            // Quay text hướng về Camera người chơi (ưu tiên camera local cache để tối ưu CPU)
            if (_nameLabel != null)
            {
                Camera cam = null;
                if (PlayerMovement.LocalInstance != null && PlayerMovement.LocalInstance.PlayerCamera != null)
                {
                    cam = PlayerMovement.LocalInstance.PlayerCamera;
                }
                else
                {
                    if (_cachedMainCamera == null)
                    {
                        _cachedMainCamera = Camera.main;
                    }
                    cam = _cachedMainCamera;
                }

                if (cam != null)
                {
                    _nameLabel.transform.rotation = Quaternion.LookRotation(_nameLabel.transform.position - cam.transform.position);
                }
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            TryCollect(other.GetComponentInParent<PlayerMovement>());
        }

        private void FixedUpdate()
        {
            // The remote owner's CharacterController is disabled on the server.
            // Use its replicated position and the same pickup volume on the server.
            if (!IsServer || !IsSpawned || _hasDespawned || _pickupTrigger == null ||
                !_pickupTrigger.enabled || NetworkManager == null) return;
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;
                var player = client.PlayerObject.GetComponent<PlayerMovement>();
                if (player == null) continue;
                var sample = player.transform.position + Vector3.up * .5f;
                if ((_pickupTrigger.ClosestPoint(sample) - sample).sqrMagnitude <= .0001f)
                    TryCollect(player);
                if (_hasDespawned) break;
            }
        }

        private void TryCollect(PlayerMovement playerMove)
        {
            if (playerMove == null || !GameModeHelper.IsServerOrOffline || _hasDespawned ||
                (!GameModeHelper.IsOffline && !IsSpawned)) return;
            if (GameManager.Instance != null && !GameManager.Instance.CanPlayerMove()) return;
            var playerHealth = playerMove.GetComponent<Health>();
            if (playerHealth != null && (playerHealth.IsDowned.Value || playerHealth.IsDead.Value))
            {
                return; // Người chơi đang gục/chết không nhặt được
            }

            var buffManager = playerMove.GetComponent<PlayerBuffManager>();
            var weaponController = playerMove.GetComponent<WeaponController>();

            var category = GameModeHelper.IsOffline ? _pickupType : (ItemPickupType)_netPickupType.Value;

            if (category == ItemPickupType.PowerUp)
            {
                if (_powerUpData != null && buffManager != null)
                {
                    buffManager.ApplyPowerUp(_powerUpData);
                    Debug.Log($"[ItemPickup] Người chơi đã nhặt bùa: {_powerUpData.PowerUpName}");
                    if (!GameModeHelper.IsOffline)
                    {
                        PlayPickupSoundClientRpc(transform.position);
                    }
                    DespawnItem();
                }
            }
            else if (category == ItemPickupType.Weapon)
            {
                if (_weaponData != null && weaponController != null)
                {
                    weaponController.AddOrSwitchWeapon(_weaponData, CurrentAmmoInMag, CurrentReserveAmmo);
                    Debug.Log($"[ItemPickup] Người chơi đã nhặt vũ khí: {_weaponData.WeaponName} (Đạn: {CurrentAmmoInMag}/{CurrentReserveAmmo})");
                    if (!GameModeHelper.IsOffline)
                    {
                        PlayPickupSoundClientRpc(transform.position);
                    }
                    DespawnItem();
                }
            }
        }

        [ClientRpc]
        private void PlayPickupSoundClientRpc(Vector3 pos)
        {
            if (_pickupSound != null)
            {
                AudioSource.PlayClipAtPoint(_pickupSound, pos, 0.8f);
            }
        }

        private void DespawnItem()
        {
            if (_hasDespawned) return;
            _hasDespawned = true;

            if (GameModeHelper.IsOffline)
            {
                Destroy(gameObject);
            }
            else if (NetworkObject != null && NetworkObject.IsSpawned)
            {
                NetworkObject.Despawn(true);
            }
        }
    }
}
