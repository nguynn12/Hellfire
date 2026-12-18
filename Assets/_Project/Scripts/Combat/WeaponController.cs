using Hellfire.AI;
// Script: WeaponController.cs

// Mục đích: Quản lý toàn bộ vũ khí súng tầm xa (Ranged Guns), bắn Hitscan, nạp đạn vô hạn không giới hạn số lần.

//           Hỗ trợ Nâng Cấp Vũ Khí Toàn Cục (Global Weapon Stats & Modifiers) — giữ nguyên và áp dụng cho TẤT CẢ vũ khí khi đổi súng.

// Môi trường thực thi: Cả hai (Client dự đoán & phát hiệu ứng, Server xác thực & trừ máu).



using System;

using System.Collections;

using System.Collections.Generic;

using Hellfire.Player;

using Hellfire.Networking;
using Hellfire.Core;

using Unity.Netcode;

using UnityEngine;

using UnityEngine.InputSystem;



namespace Hellfire.Combat

{

    [DisallowMultipleComponent]

    public partial class WeaponController : NetworkBehaviour

    {

        // ================= GIỚI HẠN VŨ KHÍ (SLOT LIMITS) =================

        public const int MaxWeaponSlots = 2; // Chỉ có thể cầm tối đa 2 loại súng (Slot 1 & Slot 2)



        [Header("Weapon Configuration")]

        [Tooltip("Danh mục cố định toàn bộ WeaponData để tra cứu theo WeaponId trên cả Server & Client (tuyệt đối không Clear runtime)")]
        [SerializeField] private List<WeaponData> _weaponCatalog = new List<WeaponData>();

        [SerializeField] private WeaponData _currentWeapon;

        [SerializeField] private List<WeaponData> _availableWeapons = new List<WeaponData>();

        [Tooltip("Súng lục mặc định khi bắt đầu game (luôn có sẵn ở Slot 1)")]

        [SerializeField] private WeaponData _starterPistolData;

        [Tooltip("Prefab vật phẩm rơi trên sàn đấu khi nhặt đổi súng")]

        [SerializeField] private GameObject _itemPickupPrefab;

        [Header("Debug Test Loadout")]

        [Tooltip("Bật để tự động lắp sẵn 2 khẩu súng khi vào game nhằm test chuyển đổi Slot 1 <-> Slot 2 trên HUD")]
        [SerializeField] private bool _startWithTwoWeaponsForTest = true;

        [Tooltip("Khẩu súng thứ 2 dùng để test (nếu để trống sẽ tự lấy trong _weaponCatalog khác Slot 1, ưu tiên Rifle hoặc SMG)")]
        [SerializeField] private WeaponData _secondaryTestWeapon;



        [Header("References")]

        [SerializeField] private Camera _playerCamera;

        [SerializeField] private Transform _weaponHolder;

        [SerializeField] private Transform _worldWeaponHolder;

        [SerializeField] private Transform _weaponMuzzlePoint;

        [SerializeField] private Health _playerHealth;

        [SerializeField] private AudioSource _audioSource;

        [Tooltip("AudioSource 3D riêng để phát tiếng súng và nạp đạn của đồng đội trên mạng LAN")]
        [SerializeField] private AudioSource _remoteAudioSource;
        private AudioSource _remoteReloadAudioSource;



        [Header("Visual Effects & Recoil")]

        [SerializeField] private float _tracerDuration = 0.05f;

        [Tooltip("Bật/tắt lực đẩy lùi nhân vật về phía sau khi bắn súng (vẫn giữ giật viewmodel và camera)")]
        [SerializeField] private bool _enableFirePushback = false;



        private PlayerMovement _playerMovement;
        private WeaponBase _activeWeapon;

        public WeaponBase ActiveWeapon => _activeWeapon;
        public LayerMask RaycastMask => _cachedRaycastMask != 0 ? _cachedRaycastMask : ~LayerMask.GetMask("Viewmodel", "PlayerBody");
        public bool IsAdsActive => _currentAdsFactor > 0.5f;

        private Vector3 _recoilOffset;

        private Vector3 _recoilRotation;

        // ADS, Input Buffering, Sway & Bobbing

        private bool _isAiming = false;

        private float _currentAdsFactor = 0f;

        [SerializeField] private float _defaultCameraFov = 90f;

        private bool _hasBufferedFireInput = false;

        private Vector3 _currentSwayOffset = Vector3.zero;

        private Vector3 _targetSwayOffset = Vector3.zero;

        private Vector3 _bobOffset = Vector3.zero;

        private float _bobTimer = 0f;



        // ================= GIỚI HẠN TỐI ĐA (MAX CAPS) CHO CHỈ SỐ SÚNG =================

        public const float MAX_DAMAGE_MULTIPLIER = 3.0f;       // Tối đa x3 sát thương (+200%)

        public const float MAX_APS_MULTIPLIER = 2.5f;          // Tối đa x2.5 tốc độ bắn (+150%)

        public const float MAX_ARMOR_PENETRATION = 50f;        // Tối đa 50 điểm xuyên giáp

        public const float MAX_CRIT_CHANCE = 1.0f;             // Tối đa 100% tỉ lệ chí mạng

        public const float MAX_CRIT_MULTIPLIER = 3.0f;         // Tối đa +300% sát thương chí mạng

        public const float MAX_RELOAD_SPEED_MULTIPLIER = 2.5f; // Tối đa x2.5 tốc độ nạp (giảm thời gian nạp còn 40%)

        public const float MAX_ACCURACY_BONUS = 0.65f;         // Giảm tối đa 65% độ tản đạn (tăng độ chính xác)

        public const float MAX_BONUS_MAG_PERCENT = 1.0f;       // Tối đa +100% kích thước băng đạn (gấp đôi)

        public const float MAX_RECOIL_REDUCTION = 0.70f;       // Triệt tiêu tối đa 70% độ giật



        // ================= GLOBAL WEAPON STATS (FALLBACK OFFLINE + NETWORK VARIABLES) =================

        private float _rawGlobalDamageMultiplier = 1.0f;

        private float _rawGlobalAttackSpeedMultiplier = 1.0f;

        private float _rawGlobalArmorPenetration = 0f;

        private float _rawGlobalCritChanceBonus = 0f;

        private float _rawGlobalCritMultiplierBonus = 0f;

        private float _rawGlobalReloadSpeedMultiplier = 1.0f;

        private float _rawGlobalAccuracyBonus = 0f;

        private float _rawGlobalBonusMagPercent = 0f;

        private float _rawGlobalRecoilReduction = 0f;

        private int _rawGlobalUpgradeLevel = 0;



        public NetworkVariable<float> GlobalDamageMultiplierNet { get; } = new NetworkVariable<float>(

            1.0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server

        );



        public NetworkVariable<float> GlobalAttackSpeedMultiplierNet { get; } = new NetworkVariable<float>(

            1.0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server

        );



        public NetworkVariable<float> GlobalArmorPenetrationNet { get; } = new NetworkVariable<float>(

            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server

        );



        public NetworkVariable<float> GlobalCritChanceBonusNet { get; } = new NetworkVariable<float>(

            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server

        );



        public NetworkVariable<float> GlobalCritMultiplierBonusNet { get; } = new NetworkVariable<float>(

            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server

        );



        public NetworkVariable<float> GlobalReloadSpeedMultiplierNet { get; } = new NetworkVariable<float>(

            1.0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server

        );



        public NetworkVariable<float> GlobalAccuracyBonusNet { get; } = new NetworkVariable<float>(

            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server

        );



        public NetworkVariable<float> GlobalBonusMagPercentNet { get; } = new NetworkVariable<float>(

            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server

        );



        public NetworkVariable<float> GlobalRecoilReductionNet { get; } = new NetworkVariable<float>(

            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server

        );



        public NetworkVariable<int> GlobalUpgradeLevelNet { get; } = new NetworkVariable<int>(

            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server

        );



        // Safe Accessors cho chỉ số hỏa lực toàn cục (hỗ trợ đọc an toàn cả Online lẫn Offline)

        public float GlobalDamageMultiplier => IsSpawned ? GlobalDamageMultiplierNet.Value : _rawGlobalDamageMultiplier;

        public float GlobalAttackSpeedMultiplier => IsSpawned ? GlobalAttackSpeedMultiplierNet.Value : _rawGlobalAttackSpeedMultiplier;

        public float GlobalArmorPenetration => IsSpawned ? GlobalArmorPenetrationNet.Value : _rawGlobalArmorPenetration;

        public float GlobalCritChanceBonus => IsSpawned ? GlobalCritChanceBonusNet.Value : _rawGlobalCritChanceBonus;

        public float GlobalCritMultiplierBonus => IsSpawned ? GlobalCritMultiplierBonusNet.Value : _rawGlobalCritMultiplierBonus;

        public float GlobalReloadSpeedMultiplier => IsSpawned ? GlobalReloadSpeedMultiplierNet.Value : _rawGlobalReloadSpeedMultiplier;

        public float GlobalAccuracyBonus => IsSpawned ? GlobalAccuracyBonusNet.Value : _rawGlobalAccuracyBonus;

        public float GlobalBonusMagPercent => IsSpawned ? GlobalBonusMagPercentNet.Value : _rawGlobalBonusMagPercent;

        public float GlobalRecoilReduction => IsSpawned ? GlobalRecoilReductionNet.Value : _rawGlobalRecoilReduction;

        public int GlobalUpgradeLevel => IsSpawned ? GlobalUpgradeLevelNet.Value : _rawGlobalUpgradeLevel;



        public int CurrentMagSize => GetEffectiveMagSize(_currentWeapon);



        public int GetEffectiveMagSize(WeaponData weapon = null)

        {

            var w = weapon != null ? weapon : _currentWeapon;

            if (w == null) return 0;

            int bonus = Mathf.RoundToInt(w.MagSize * GlobalBonusMagPercent);

            return Mathf.Min(Mathf.RoundToInt(w.MagSize * (1.0f + MAX_BONUS_MAG_PERCENT)), w.MagSize + bonus);

        }



        public float EffectiveReloadTime => (_currentWeapon != null && _currentWeapon.ReloadTime > 0.01f)

            ? (_currentWeapon.ReloadTime / Mathf.Clamp(GlobalReloadSpeedMultiplier, 0.5f, MAX_RELOAD_SPEED_MULTIPLIER))

            : 0f;



        public float CurrentDamage

        {

            get

            {

                if (_currentWeapon == null) return 0f;

                int starLevel = CurrentRuntimeWeapon != null ? CurrentRuntimeWeapon.UpgradeLevel : 0;

                float levelMult = 1.0f + (starLevel * 0.20f);

                float buffMult = _buffManager != null ? _buffManager.DamageMultiplier : 1.0f;

                return _currentWeapon.BaseDamage * levelMult * GlobalDamageMultiplier * OperatorPower * buffMult;

            }

        }



        public float CurrentAPS

        {

            get

            {

                if (_currentWeapon == null) return 0f;

                int starLevel = CurrentRuntimeWeapon != null ? CurrentRuntimeWeapon.UpgradeLevel : 0;

                return _currentWeapon.AttackRateAPS * (1.0f + starLevel * 0.05f) * GlobalAttackSpeedMultiplier;

            }

        }



        public float CurrentArmorPen => _currentWeapon != null ? (_currentWeapon.ArmorPenetration + GlobalArmorPenetration) : 0f;

        public float CurrentCritChance => _currentWeapon != null ? Mathf.Clamp01(_currentWeapon.CritChance + GlobalCritChanceBonus) : 0f;

        public float CurrentCritDamageMultiplier => _currentWeapon != null ? (_currentWeapon.CritDamageMultiplier + GlobalCritMultiplierBonus) : 1.5f;



        // Danh sách Modifier toàn cục (gắn ngọc/phụ kiện có hiệu lực trên mọi khẩu súng)

        private readonly List<IWeaponModifier> _globalModifiers = new List<IWeaponModifier>();



        // Runtime states

        private readonly List<RuntimeWeapon> _runtimeWeapons = new List<RuntimeWeapon>();

        private int _currentAmmo;

        private float _nextFireTime;

        private bool _isReloading;

        private float _reloadTimer;

        private int _currentWeaponIndex = 0;



        private static Material _cachedFxMaterial;

        private PlayerBuffManager _buffManager;



        // Events for UI HUD

        public event Action<int, int> OnAmmoChanged;              // currentAmmo, magSize

        public event Action<int, int, int> OnAmmoDetailsChanged;   // currentAmmo, magSize, reserveAmmo

        public event Action<string> OnWeaponChanged;               // weaponName

        public event Action<string> OnWeaponSwitched;              // weaponName (alias for uGUI GameplayHUD)

        // Chỉ phát khi chọn/thay vũ khí, không phát theo từng viên đạn.
        public event Action OnWeaponSelectionChanged;

        public event Action<bool> OnReloadStateChanged;           // isReloading

        public event Action<bool> OnHitTargetConfirmed;           // isHeadshot

        public event Action<int> OnWeaponUpgraded;                 // newLevel



        public WeaponData CurrentWeaponData => CurrentRuntimeWeapon != null ? CurrentRuntimeWeapon.BaseData : _currentWeapon;

        public RuntimeWeapon CurrentRuntimeWeapon => (_runtimeWeapons != null && _currentWeaponIndex >= 0 && _currentWeaponIndex < _runtimeWeapons.Count) ? _runtimeWeapons[_currentWeaponIndex] : null;

        public IReadOnlyList<RuntimeWeapon> RuntimeWeapons => _runtimeWeapons;

        public IReadOnlyList<WeaponData> AvailableWeapons => _availableWeapons;

        public IReadOnlyList<WeaponData> WeaponCatalog => _weaponCatalog;

        public IReadOnlyList<IWeaponModifier> GlobalModifiers => _globalModifiers;



        public int CurrentWeaponIndex => _currentWeaponIndex;

        public int CurrentAmmo => _currentAmmo;

        public int CurrentReserveAmmo => CurrentRuntimeWeapon != null ? CurrentRuntimeWeapon.ReserveAmmo : (_currentWeapon != null ? _currentWeapon.MaxReserveAmmo : 0);

        public bool IsReloading => _isReloading;

        public float ReloadProgress => (_isReloading && _currentWeapon != null && EffectiveReloadTime > 0.01f) ? Mathf.Clamp01(1.0f - (_reloadTimer / EffectiveReloadTime)) : 0f;

        public float CurrentAdsFactor => _currentAdsFactor;

        public bool IsAiming => _isAiming;



        private void Awake()

        {

            AutoResolveReferences();

        }



        private void AutoResolveReferences()

        {

            if (_playerCamera == null) _playerCamera = GetComponentInChildren<Camera>(true);

            if (_playerCamera != null && _playerCamera.fieldOfView > 0)

            {

                _defaultCameraFov = _playerCamera.fieldOfView;

            }

            if (_playerHealth == null) _playerHealth = GetComponent<Health>();

            if (_audioSource == null)

            {

                _audioSource = GetComponent<AudioSource>();

                if (_audioSource == null) _audioSource = gameObject.AddComponent<AudioSource>();

                _audioSource.spatialBlend = 0f;

            }

            EnsureRemoteAudioSource();



            if (_weaponHolder == null)

            {

                _weaponHolder = transform.Find("CameraPivot/PlayerCamera/WeaponViewmodel");

            }



            if (_weaponMuzzlePoint == null)

            {

                var viewmodel = transform.Find("CameraPivot/PlayerCamera/WeaponViewmodel/GunMesh");

                if (viewmodel != null) _weaponMuzzlePoint = viewmodel;

                else if (_weaponHolder != null) _weaponMuzzlePoint = _weaponHolder;

            }



            if (_buffManager == null) _buffManager = GetComponent<PlayerBuffManager>();

            if (_playerMovement == null) _playerMovement = GetComponent<PlayerMovement>();



        }



        private void Start()

        {

            if (GameModeHelper.IsOffline && !IsSpawned)

            {

                InitializeWeapons();

                if (OfflineManager.Instance != null && OfflineManager.Instance.InitialWeaponIndex >= 0 && OfflineManager.Instance.InitialWeaponIndex < _availableWeapons.Count)

                {

                    _currentWeaponIndex = OfflineManager.Instance.InitialWeaponIndex;

                    _currentWeapon = _availableWeapons[_currentWeaponIndex];

                    _currentAmmo = _currentWeapon.MagSize;

                }

                UpdateWeaponVisuals(_currentWeaponIndex);

                NotifyWeaponUI();

                OnWeaponSelectionChanged?.Invoke();

            }

        }



        private void InitializeWeapons()
        {
            // Bảo vệ _weaponCatalog cố định: tuyệt đối không Clear; nếu prefab/scene cũ chưa gán thì nạp dự phòng trước khi Clear slot runtime
            EnsureWeaponCatalogPopulated();

            if (_runtimeWeapons.Count == 0)
            {
                // Tìm súng lục Pistol khởi đầu: ưu tiên _starterPistolData, sau đó tìm trong _weaponCatalog, _currentWeapon hoặc _availableWeapons
                WeaponData starter = _starterPistolData;

                if (starter == null && _weaponCatalog != null && _weaponCatalog.Count > 0)
                {
                    starter = _weaponCatalog.Find(w => w != null && w.WeaponId.IndexOf("pistol", StringComparison.OrdinalIgnoreCase) >= 0);
                }

                if (starter == null && _currentWeapon != null && _currentWeapon.WeaponId.IndexOf("pistol", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    starter = _currentWeapon;
                }

                if (starter == null && _availableWeapons != null && _availableWeapons.Count > 0)
                {
                    starter = _availableWeapons.Find(w => w != null && w.WeaponId.IndexOf("pistol", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (starter == null) starter = _availableWeapons[0];
                }

                if (starter == null && _weaponCatalog != null && _weaponCatalog.Count > 0)
                {
                    starter = _weaponCatalog.Find(w => w != null);
                }

                // Luôn bắt đầu ván đấu với duy nhất 1 khẩu súng lục (Pistol) ở Slot 1, slot 2 để trống chờ nhặt
                _availableWeapons.Clear();
                _runtimeWeapons.Clear();

                if (starter != null)
                {
                    _availableWeapons.Add(starter);
                    _runtimeWeapons.Add(new RuntimeWeapon(starter));
                    _currentWeapon = starter;
                    _currentWeaponIndex = 0;
                    _currentAmmo = starter.MagSize;

                    // [TEST LOADOUT] Lắp tạm khẩu thứ 2 vào Slot 2 (đầy đạn) để test chuyển đổi viền vàng WeaponSlot_1 <-> WeaponSlot_2
                    if (Expedition.Stage == 2 || _startWithTwoWeaponsForTest)
                    {
                        WeaponData secondary = Expedition.Stage == 2
                            ? _weaponCatalog.Find(w => w && w.WeaponId == "rifle") ?? ResolveSecondaryTestWeapon(starter)
                            : ResolveSecondaryTestWeapon(starter);
                        if (secondary != null)
                        {
                            _availableWeapons.Add(secondary);
                            var secondaryRw = new RuntimeWeapon(secondary)
                            {
                                CurrentAmmo = secondary.MagSize,
                                ReserveAmmo = secondary.MaxReserveAmmo
                            };
                            _runtimeWeapons.Add(secondaryRw);
                        }
                    }
                }
            }

            if (_availableWeapons.Count > 0 && _currentWeapon == null)
            {
                _currentWeapon = _availableWeapons[0];
                _currentWeaponIndex = 0;
            }

            if (_currentWeapon != null && _currentAmmo <= 0)
            {
                _currentAmmo = _currentWeapon.MagSize;
            }
        }

        // [TEST LOADOUT] Lấy khẩu súng thứ 2 khác khẩu Slot 1 (ưu tiên _secondaryTestWeapon, nếu trống tự chọn Rifle/SMG từ _weaponCatalog)
        private WeaponData ResolveSecondaryTestWeapon(WeaponData primaryWeapon)
        {
            if (_secondaryTestWeapon != null && !IsSameWeapon(_secondaryTestWeapon, primaryWeapon))
            {
                return _secondaryTestWeapon;
            }

            if (_weaponCatalog == null || _weaponCatalog.Count == 0) return null;

            WeaponData smgCandidate = null;
            WeaponData fallbackCandidate = null;

            for (int i = 0; i < _weaponCatalog.Count; i++)
            {
                WeaponData candidate = _weaponCatalog[i];
                if (candidate == null || IsSameWeapon(candidate, primaryWeapon)) continue;

                bool isRifle = candidate.WeaponId.IndexOf("rifle", StringComparison.OrdinalIgnoreCase) >= 0
                               || candidate.name.IndexOf("rifle", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isRifle) return candidate;

                if (smgCandidate == null)
                {
                    bool isSmg = candidate.WeaponId.IndexOf("smg", StringComparison.OrdinalIgnoreCase) >= 0
                                 || candidate.name.IndexOf("smg", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isSmg) smgCandidate = candidate;
                }

                if (fallbackCandidate == null)
                {
                    fallbackCandidate = candidate;
                }
            }

            return smgCandidate != null ? smgCandidate : fallbackCandidate;
        }

        private static bool IsSameWeapon(WeaponData a, WeaponData b)
        {
            if (a == null || b == null) return false;
            if (a == b) return true;
            return !string.IsNullOrEmpty(a.WeaponId) && string.Equals(a.WeaponId, b.WeaponId, StringComparison.OrdinalIgnoreCase);
        }

        private void EnsureWeaponCatalogPopulated()
        {
            if (_weaponCatalog == null)
            {
                _weaponCatalog = new List<WeaponData>();
            }

            if (_starterPistolData != null && !_weaponCatalog.Contains(_starterPistolData))
            {
                _weaponCatalog.Add(_starterPistolData);
            }

            if (_secondaryTestWeapon != null && !_weaponCatalog.Contains(_secondaryTestWeapon))
            {
                _weaponCatalog.Add(_secondaryTestWeapon);
            }

            if (_currentWeapon != null && !_weaponCatalog.Contains(_currentWeapon))
            {
                _weaponCatalog.Add(_currentWeapon);
            }

            if (_availableWeapons != null)
            {
                for (int i = 0; i < _availableWeapons.Count; i++)
                {
                    WeaponData w = _availableWeapons[i];
                    if (w != null && !_weaponCatalog.Contains(w))
                    {
                        _weaponCatalog.Add(w);
                    }
                }
            }
        }



        public override void OnNetworkSpawn()

        {

            AutoResolveReferences();

            InitializeWeapons();



            _rawGlobalDamageMultiplier = GlobalDamageMultiplierNet.Value;

            _rawGlobalAttackSpeedMultiplier = GlobalAttackSpeedMultiplierNet.Value;

            _rawGlobalArmorPenetration = GlobalArmorPenetrationNet.Value;

            _rawGlobalCritChanceBonus = GlobalCritChanceBonusNet.Value;

            _rawGlobalCritMultiplierBonus = GlobalCritMultiplierBonusNet.Value;

            _rawGlobalReloadSpeedMultiplier = GlobalReloadSpeedMultiplierNet.Value;

            _rawGlobalAccuracyBonus = GlobalAccuracyBonusNet.Value;

            _rawGlobalBonusMagPercent = GlobalBonusMagPercentNet.Value;

            _rawGlobalRecoilReduction = GlobalRecoilReductionNet.Value;

            _rawGlobalUpgradeLevel = GlobalUpgradeLevelNet.Value;



            GlobalUpgradeLevelNet.OnValueChanged += HandleGlobalUpgradeLevelChanged;



            if (IsOwner)
            {
                UpdateWeaponVisuals(_currentWeaponIndex);
                NotifyWeaponUI();
                OnWeaponSelectionChanged?.Invoke();
            }
            else if (_currentWeapon != null)
            {
                // Observer Clients hiển thị model vũ khí khởi đầu trên tay nhân vật đồng đội
                UpdateWorldModelVisuals(_currentWeapon);
            }

        }



        public override void OnNetworkDespawn()

        {

            GlobalUpgradeLevelNet.OnValueChanged -= HandleGlobalUpgradeLevelChanged;

        }



        private void HandleGlobalUpgradeLevelChanged(int prevVal, int newVal)

        {

            _rawGlobalUpgradeLevel = newVal;

            if (IsOwner)

            {

                NotifyWeaponUI();

                OnWeaponUpgraded?.Invoke(newVal);

            }

        }



        private void Update()

        {

            if (IsServer && IsSpawned) CompleteServerReloadIfReady();
            if (!GameModeHelper.CanLocalControl(this)) return;



            // Nếu người chơi đang gục hoặc chết -> Không cho phép bắn / nạp đạn (kiểm tra an toàn cả Online lẫn Offline)

            if (_playerHealth != null)

            {

                bool isDownedOrDead = _playerHealth.IsSpawned

                    ? (_playerHealth.IsDowned.Value || _playerHealth.IsDead.Value)

                    : (_playerHealth.IsDownedValue || _playerHealth.IsDeadValue);



                if (isDownedOrDead)

                {

                    if (_isReloading || _awaitingReload != 0) CancelReload();
                    _pendingSlot = -1;
                    return;

                }

            }



            HandleAdsInput();

            HandleViewmodelSwayAndBobbing();

            HandleWeaponSwitching();

            AdvanceDraw();
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && !IsAttackInputBlocked())
                _reloadRequestUntil = Time.unscaledTime + .65f;
            if (_pendingSlot < 0 && _drop <= 0f)
            {
                HandleReloading();
                HandleAttackInput();
            }

            HandleRecoilRecovery();

        }



        /// <summary>
        /// Kiểm tra các trạng thái UI chặn input chiến đấu hoặc chuột đang mở khóa.
        /// </summary>
        private bool IsAttackInputBlocked()
        {
            // Chặn khi con trỏ chuột chưa khóa (Pause menu, màn hình kết quả, fallback modal, ESC)
            if (Cursor.lockState != CursorLockMode.Locked) return true;

            // Chặn khi bất kỳ modal UI nào (TabStatusHUD, ShrineChoiceModal, WeaponChoiceModal, Pause) đang mở
            if (Hellfire.UI.GameplayHUD.BlocksGameplayInputThisFrame) return true;

            return false;
        }



        private void HandleAdsInput()

        {

            bool inputBlocked = IsAttackInputBlocked();

            _isAiming = !inputBlocked && Mouse.current != null && Mouse.current.rightButton.isPressed

                        && !_isReloading && _currentWeapon != null && _currentWeapon.HasAds;



            _currentAdsFactor = Mathf.MoveTowards(_currentAdsFactor, _isAiming ? 1.0f : 0.0f, Time.deltaTime * 10f);



            if (_playerCamera != null && _currentWeapon != null)

            {

                _playerCamera.fieldOfView = Mathf.Lerp(_defaultCameraFov, _currentWeapon.AdsFov, _currentAdsFactor);

            }

        }



        private void HandleViewmodelSwayAndBobbing()

        {

            // 1. Mouse Sway: Độ trễ và nghiêng theo quán tính lia chuột

            Vector2 mouseDelta = Vector2.zero;

            if (Mouse.current != null && Cursor.lockState == CursorLockMode.Locked)

            {

                mouseDelta = Mouse.current.delta.ReadValue() * 0.0015f;

            }

            float swayX = Mathf.Clamp(-mouseDelta.x, -0.04f, 0.04f);

            float swayY = Mathf.Clamp(-mouseDelta.y, -0.04f, 0.04f);

            _targetSwayOffset = new Vector3(swayX, swayY, 0f);

            _currentSwayOffset = Vector3.Lerp(_currentSwayOffset, _targetSwayOffset, Time.deltaTime * 12f);

            _targetSwayOffset = Vector3.Lerp(_targetSwayOffset, Vector3.zero, Time.deltaTime * 8f);



            // 2. Movement Bobbing: Nhấp nhô tự nhiên theo bước chân

            if (_playerMovement != null && _playerMovement.IsMoving)

            {

                float speedMult = _playerMovement.IsSprinting ? 14f : 9f;

                _bobTimer += Time.deltaTime * speedMult;

                float bobX = Mathf.Cos(_bobTimer * 0.5f) * 0.012f;

                float bobY = Mathf.Sin(_bobTimer) * 0.012f;

                _bobOffset = new Vector3(bobX, bobY, 0f);

            }

            else

            {

                _bobOffset = Vector3.Lerp(_bobOffset, Vector3.zero, Time.deltaTime * 8f);

            }

        }



        private void HandleRecoilRecovery()
        {
            float recoverySpeed = _currentWeapon != null ? _currentWeapon.RecoilRecoverySpeed : 12f;
            float lerpFactor = 1f - Mathf.Exp(-recoverySpeed * Time.deltaTime);

            _recoilOffset = Vector3.Lerp(_recoilOffset, Vector3.zero, lerpFactor);
            _recoilRotation = Vector3.Lerp(_recoilRotation, Vector3.zero, lerpFactor);

            if (_currentViewmodelInstance != null && _currentWeapon != null)
            {
                Vector3 basePos = Vector3.Lerp(_currentWeapon.ViewmodelOffset + FloorViewOffset, _currentWeapon.AdsOffset, _currentAdsFactor);
                Vector3 baseRot = Vector3.Lerp(_currentWeapon.ViewmodelRotation, _currentWeapon.ViewmodelRotation + _currentWeapon.AdsRotation, _currentAdsFactor);
                Vector3 motionOffset = (_currentSwayOffset + _bobOffset) * (1.0f - _currentAdsFactor * 0.75f);

                if (FloorViewOffset != Vector3.zero)
                {
                    float t = Mathf.SmoothStep(0f, 1f, _drop);
                    motionOffset += new Vector3(.045f, -.39f, -.075f) * t;
                    baseRot += new Vector3(31f, -12f, -19f) * t;
                    if (_isReloading)
                    {
                        var pose = WeaponPresentationMotion.Reload(_currentWeapon.WeaponId, ReloadProgress) + FloorReload.Presentation(_currentWeapon.WeaponId, ReloadProgress);
                        motionOffset += pose.Position;
                        baseRot += pose.Angles;
                    }
                }
                _currentViewmodelInstance.transform.localPosition = basePos + _recoilOffset + motionOffset;
                _currentViewmodelInstance.transform.localRotation = Quaternion.Euler(baseRot + _recoilRotation);
            }
        }



        private void HandleWeaponSwitching()

        {

            if (IsAttackInputBlocked()) return;

            if (_availableWeapons == null || _availableWeapons.Count <= 1) return;



            // 1. Chuyển đổi bằng phím số 1 và 2

            if (Keyboard.current != null)

            {

                if (Keyboard.current.digit1Key.wasPressedThisFrame && _availableWeapons.Count > 0)

                {

                    SwitchWeapon(0);

                    return;

                }

                if (Keyboard.current.digit2Key.wasPressedThisFrame && _availableWeapons.Count > 1)

                {

                    SwitchWeapon(1);

                    return;

                }

            }



            // 2. Chuyển đổi bằng con lăn chuột (Mouse Scroll Wheel)

            if (Mouse.current != null && _availableWeapons.Count > 1)

            {

                float scroll = Mouse.current.scroll.ReadValue().y;

                if (Mathf.Abs(scroll) > 0.05f)

                {

                    int nextIndex = (_currentWeaponIndex == 0) ? 1 : 0;

                    SwitchWeapon(nextIndex);

                }

            }

        }



        private float _reloadRequestUntil = -1f;
        private int _pendingSlot = -1;
        private float _drop;

        private void AdvanceDraw()
        {
            bool lowering = _pendingSlot >= 0;
            _drop = Mathf.MoveTowards(_drop, lowering ? 1f : 0f, Time.deltaTime / (lowering ? .23f : .32f));
            if (!lowering || _drop < 1f) return;
            int next = _pendingSlot;
            _pendingSlot = -1;
            ApplyLocalSlotSwitch(next, sendServerRpc: true, forceVisualRefresh: false);
        }

        public void SwitchWeapon(int index)
        {
            if (index < 0 || index >= _availableWeapons.Count || !_availableWeapons[index] || index == _currentWeaponIndex) return;
            if (_isReloading || _awaitingReload != 0) CancelReload();
            if (FloorViewOffset != Vector3.zero && ActiveVisual)
            {
                if (index >= 0 && index < _availableWeapons.Count && _availableWeapons[index])
                    _pendingSlot = index == _currentWeaponIndex ? -1 : index;
                return;
            }
            ApplyLocalSlotSwitch(index, sendServerRpc: true, forceVisualRefresh: false);
        }

        private void ApplyLocalSlotSwitch(int index, bool sendServerRpc, bool forceVisualRefresh)
        {
            if (index < 0 || index >= _availableWeapons.Count || _availableWeapons[index] == null) return;
            if (!forceVisualRefresh && index == _currentWeaponIndex && _currentWeapon == _availableWeapons[index]) return;

            // Lưu số đạn của vũ khí hiện tại vào RuntimeWeapon
            if (CurrentRuntimeWeapon != null)
            {
                CurrentRuntimeWeapon.CurrentAmmo = _currentAmmo;
                if (_activeWeapon != null)
                {
                    CurrentRuntimeWeapon.ReserveAmmo = _activeWeapon.ReserveAmmo;
                }
            }

            _currentWeaponIndex = index;
            _currentWeapon = _availableWeapons[index];
            if (_isReloading || _awaitingReload != 0) CancelReload();
            _isReloading = false;
            _hasBufferedFireInput = false;
            _recoilOffset = Vector3.zero;
            _recoilRotation = Vector3.zero;
            _nextFireTime = Time.time + 0.15f;

            // Khôi phục số đạn đã lưu của vũ khí mới
            if (CurrentRuntimeWeapon != null)
            {
                _currentAmmo = CurrentRuntimeWeapon.CurrentAmmo;
            }
            else
            {
                _currentAmmo = _currentWeapon.MagSize;
            }

            bool isLocalOwnerOrOffline = GameModeHelper.IsOffline || !IsSpawned || IsOwner;
            if (isLocalOwnerOrOffline)
            {
                UpdateWeaponVisuals(index);
                NotifyWeaponUI();
                OnWeaponSelectionChanged?.Invoke();
            }
            else
            {
                UpdateWorldModelVisuals(_currentWeapon);
            }

            // Chỉ Owner Client mới gửi SwitchWeaponServerRpc lên Server
            if (sendServerRpc && !GameModeHelper.IsOffline && IsSpawned && IsOwner)
            {
                SwitchWeaponServerRpc(index);
            }

            Debug.Log($"[WeaponController] Đã đổi sang vũ khí: {_currentWeapon.WeaponName} (Kế thừa Nâng cấp Level {GlobalUpgradeLevel})");
        }



        internal Vector3 FloorViewOffset { get; set; }
        // Cosmetic pose in player space, independent of camera and world orientation.
        public struct ArmPose : INetworkSerializeByMemcpy, System.IEquatable<ArmPose>
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public float Reload;
            public int Slot;
            public bool Equals(ArmPose other) => Position.Equals(other.Position) && Rotation.Equals(other.Rotation)
                && Reload.Equals(other.Reload) && Slot == other.Slot;
        }
        public NetworkVariable<ArmPose> SwatPose = new NetworkVariable<ArmPose>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        internal Transform WorldVisual => _currentWorldModelInstance ? _currentWorldModelInstance.transform : null;
        internal Transform ActiveVisual => _currentViewmodelInstance ? _currentViewmodelInstance.transform : null;
        private GameObject _currentViewmodelInstance;

        private GameObject _currentWorldModelInstance;



        private void TriggerAmmoChanged()

        {

            int mag = CurrentMagSize;

            int reserve = CurrentReserveAmmo;

            OnAmmoChanged?.Invoke(_currentAmmo, mag);

            OnAmmoDetailsChanged?.Invoke(_currentAmmo, mag, reserve);

        }



        public void UpdateWeaponVisuals(int index)

        {

            if (_weaponHolder == null)

            {

                _weaponHolder = transform.Find("CameraPivot/PlayerCamera/WeaponViewmodel");

            }

            if (_weaponHolder == null) return;



            // Đảm bảo WeaponViewmodel luôn chuẩn hóa vị trí, góc xoay (0,0,0) và scale (1,1,1) chuẩn hệ FPS

            _weaponHolder.localPosition = Vector3.zero;

            _weaponHolder.localRotation = Quaternion.identity;

            _weaponHolder.localScale = Vector3.one;



            // 1. Tắt placeholder box GunMesh nếu có

            var oldPlaceholder = _weaponHolder.Find("GunMesh");

            if (oldPlaceholder != null)

            {

                oldPlaceholder.gameObject.SetActive(false);

            }



            // 2. Dọn dẹp model súng cũ

            if (_currentViewmodelInstance != null)

            {

                Destroy(_currentViewmodelInstance);

                _currentViewmodelInstance = null;

            }



            for (int i = _weaponHolder.childCount - 1; i >= 0; i--)

            {

                Transform child = _weaponHolder.GetChild(i);

                if (child.name != "GunMesh" && (child.name.StartsWith("[Model]") || child.name.StartsWith("ViewModel_") || child.name.StartsWith("[VM]")))

                {

                    Destroy(child.gameObject);

                }

            }



            if (index < 0 || index >= _availableWeapons.Count) return;

            WeaponData data = _availableWeapons[index];

            if (data == null) return;



            // 3. Khởi tạo mô hình súng mới (từ Prefab hoặc tự sinh Procedural)

            if (data.ViewmodelPrefab != null)

            {

                _currentViewmodelInstance = Instantiate(data.ViewmodelPrefab, _weaponHolder);
                if (operatorOwner) AlignOperatorModel(_currentViewmodelInstance,data);

                _currentViewmodelInstance.name = $"[Model]_{data.WeaponId}";

                _currentViewmodelInstance.transform.localPosition = data.ViewmodelOffset;

                _currentViewmodelInstance.transform.localRotation = Quaternion.Euler(data.ViewmodelRotation);

            }

            else

            {

                _currentViewmodelInstance = ProceduralWeaponModelBuilder.BuildProceduralGun(data, false);

                _currentViewmodelInstance.transform.SetParent(_weaponHolder, false);

                _currentViewmodelInstance.transform.localPosition = data.ViewmodelOffset;

                _currentViewmodelInstance.transform.localRotation = Quaternion.Euler(data.ViewmodelRotation);

            }



            // Vô hiệu hóa va chạm Collider với CharacterController người chơi

            var colliders = _currentViewmodelInstance.GetComponentsInChildren<Collider>();

            for (int i = 0; i < colliders.Length; i++)

            {

                colliders[i].enabled = false;

            }



            // Gán layer Viewmodel (Layer 7) cho toàn bộ bộ phận súng

            int vmLayer = LayerMask.NameToLayer("Viewmodel");

            if (vmLayer >= 0)

            {

                SetLayerRecursively(_currentViewmodelInstance, vmLayer);

            }



            // 4. Tìm Socket đầu nòng súng (Muzzle / MuzzlePoint)

            _weaponMuzzlePoint = FindMuzzlePoint(_currentViewmodelInstance.transform);

            if (_weaponMuzzlePoint == null)

            {

                _weaponMuzzlePoint = _currentViewmodelInstance.transform;

            }

            Transform ejectionSocket = FindEjectionSocket(_currentViewmodelInstance.transform);

            // 5. Gắn và khởi tạo Component WeaponBase tương ứng (OOP Architecture)
            if (_activeWeapon != null)
            {
                _activeWeapon.OnAmmoChanged -= HandleActiveWeaponAmmoChanged;
                _activeWeapon.OnReloadStarted -= HandleActiveWeaponReloadStarted;
                _activeWeapon.OnReloadCompleted -= HandleActiveWeaponReloadCompleted;
                _activeWeapon = null;
            }

            _activeWeapon = _currentViewmodelInstance.GetComponent<WeaponBase>();
            if (_activeWeapon == null)
            {
                if (data.WeaponId.IndexOf("shotgun", StringComparison.OrdinalIgnoreCase) >= 0 || data.PelletCount > 1)
                {
                    _activeWeapon = _currentViewmodelInstance.AddComponent<ShotgunWeapon>();
                }
                else if (data.IsAutomatic || data.WeaponId.IndexOf("rifle", StringComparison.OrdinalIgnoreCase) >= 0 || data.WeaponId.IndexOf("smg", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _activeWeapon = _currentViewmodelInstance.AddComponent<AutomaticWeapon>();
                }
                else
                {
                    _activeWeapon = _currentViewmodelInstance.AddComponent<PistolWeapon>();
                }
            }

            if (_activeWeapon != null)
            {
                _activeWeapon.Initialize(data, this, _weaponMuzzlePoint, ejectionSocket);
                RuntimeWeapon currentRw = GetRuntimeWeaponByIndex(index);
                if (currentRw != null)
                {
                    _activeWeapon.SetAmmo(currentRw.CurrentAmmo, currentRw.ReserveAmmo);
                }
                _activeWeapon.OnAmmoChanged += HandleActiveWeaponAmmoChanged;
                _activeWeapon.OnReloadStarted += HandleActiveWeaponReloadStarted;
                _activeWeapon.OnReloadCompleted += HandleActiveWeaponReloadCompleted;
            }

            // 6. Cập nhật WorldModel cho đồng đội góc nhìn thứ 3

            UpdateWorldModelVisuals(data);

        }



        private void UpdateWorldModelVisuals(WeaponData data)

        {

            if (_worldWeaponHolder == null)

            {

                _worldWeaponHolder = transform.Find("WorldWeaponHolder") ?? transform.Find("RightHandSocket") ?? transform.Find("PlayerBodyMesh/RightHandSocket");

                if (_worldWeaponHolder == null)

                {

                    var holderObj = new GameObject("WorldWeaponHolder");

                    holderObj.transform.SetParent(transform, false);

                    holderObj.transform.localPosition = new Vector3(0.28f, 0.85f, 0.35f);

                    _worldWeaponHolder = holderObj.transform;

                }

            }



            if (_currentWorldModelInstance != null)

            {

                Destroy(_currentWorldModelInstance);

                _currentWorldModelInstance = null;

            }



            for (int i = _worldWeaponHolder.childCount - 1; i >= 0; i--)

            {

                Transform child = _worldWeaponHolder.GetChild(i);

                if (child != null) Destroy(child.gameObject);

            }



            if (data != null && data.WorldModelPrefab != null)

            {

                _currentWorldModelInstance = Instantiate(data.WorldModelPrefab, _worldWeaponHolder);
                if (operatorOwner) AlignOperatorModel(_currentWorldModelInstance,data);

                _currentWorldModelInstance.name = $"[WorldModel]_{data.WeaponId}";

                _currentWorldModelInstance.transform.localPosition = Vector3.zero;

                _currentWorldModelInstance.transform.localRotation = Quaternion.identity;



                var cols = _currentWorldModelInstance.GetComponentsInChildren<Collider>();

                for (int i = 0; i < cols.Length; i++) cols[i].enabled = false;



                bool isLocalPlayer = IsOwner || GameModeHelper.IsOffline || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening;

                if (isLocalPlayer)

                {

                    int bodyLayer = LayerMask.NameToLayer("PlayerBody");

                    SetLayerRecursively(_currentWorldModelInstance, bodyLayer >= 0 ? bodyLayer : 6);

                }

            }

        }



        private static void SetLayerRecursively(GameObject obj, int newLayer)

        {

            if (obj == null) return;

            obj.layer = newLayer;

            foreach (Transform child in obj.transform)

            {

                if (child != null) SetLayerRecursively(child.gameObject, newLayer);

            }

        }



        private static Transform FindMuzzlePoint(Transform root)

        {

            if (root == null) return null;

            if (root.name.Equals("Muzzle", StringComparison.OrdinalIgnoreCase) ||

                root.name.Equals("MuzzlePoint", StringComparison.OrdinalIgnoreCase) ||

                root.name.Equals("Socket_Muzzle", StringComparison.OrdinalIgnoreCase))

            {

                return root;

            }



            foreach (Transform child in root)

            {

                var found = FindMuzzlePoint(child);

                if (found != null) return found;

            }

            return null;

        }



        [ServerRpc]
        private void SwitchWeaponServerRpc(int index)
        {
            if (index < 0 || index >= _availableWeapons.Count || _availableWeapons[index] == null) return;

            CancelPendingServerReload();
            // Server cập nhật slot đang cầm của người chơi để luôn chính xác khi Drop & Swap hoặc bắn
            if (!IsOwner)
            {
                if (CurrentRuntimeWeapon != null)
                {
                    CurrentRuntimeWeapon.CurrentAmmo = _currentAmmo;
                }
                _currentWeaponIndex = index;
                _currentWeapon = _availableWeapons[index];
                _currentAmmo = CurrentRuntimeWeapon != null ? CurrentRuntimeWeapon.CurrentAmmo : _currentWeapon.MagSize;
                UpdateWorldModelVisuals(_currentWeapon);
            }

            SwitchWeaponClientRpc(index);
            PublishAmmo(index, _lastServerShot);
        }

        private int FindInventorySlotByWeapon(WeaponData weapon)
        {
            if (weapon == null || _availableWeapons == null) return -1;

            for (int i = 0; i < _availableWeapons.Count; i++)
            {
                WeaponData slotWeapon = _availableWeapons[i];
                if (slotWeapon == null) continue;
                if (slotWeapon == weapon || string.Equals(slotWeapon.WeaponId, weapon.WeaponId, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        public bool HasWeapon(WeaponData weapon)
        {
            return FindInventorySlotByWeapon(weapon) >= 0;
        }

        public void AddAvailableWeapon(WeaponData weapon)
        {
            AddOrSwitchWeapon(weapon);
        }

        /// <summary>
        /// Nhặt vũ khí mới hoặc đổi vũ khí (thẩm quyền Server / Offline):
        /// - Nếu đã có: chuyển tay sang súng đó và cộng thêm đạn dự trữ.
        /// - Nếu chưa có và túi đồ < 2 súng: thêm vào slot trống và chuyển sang cầm súng mới.
        /// - Nếu đã đủ 2 súng: vứt khẩu đang cầm xuống đất kèm đạn còn lại rồi lắp khẩu mới vào slot đó.
        /// Sau khi xử lý trên Server, đồng bộ trạng thái 2 slot tới cả Owner Client lẫn Observer Clients.
        /// </summary>
        public void AddOrSwitchWeapon(WeaponData weapon, int initialAmmo = -1, int initialReserve = -1)
        {
            if (weapon == null) return;
            if (!GameModeHelper.IsServerOrOffline) return;
            // A pickup can replace the slot being reloaded before the remote timer expires.
            if (IsServer && IsSpawned) CancelPendingServerReload();
            if (_isReloading || _awaitingReload != 0) CancelReload();

            // Bảo đảm vũ khí mới cũng tồn tại trong _weaponCatalog để tra cứu ổn định
            if (_weaponCatalog != null && !_weaponCatalog.Contains(weapon))
            {
                _weaponCatalog.Add(weapon);
            }

            // Lưu số đạn của vũ khí hiện tại vào RuntimeWeapon trước khi xử lý
            if (CurrentRuntimeWeapon != null)
            {
                CurrentRuntimeWeapon.CurrentAmmo = _currentAmmo;
                if (_activeWeapon != null)
                {
                    CurrentRuntimeWeapon.ReserveAmmo = _activeWeapon.ReserveAmmo;
                }
            }

            bool isOnlineServer = !GameModeHelper.IsOffline && IsSpawned && IsServer;
            bool isLocalOwnerOrOffline = GameModeHelper.IsOffline || !IsSpawned || IsOwner;

            // 1. Trường hợp: Nhặt trùng khẩu đang có trong túi 2 slot -> Cộng thêm đạn dự trữ
            int existingIndex = FindInventorySlotByWeapon(weapon);
            if (existingIndex >= 0 && existingIndex < _runtimeWeapons.Count)
            {
                RuntimeWeapon existingRw = _runtimeWeapons[existingIndex];
                if (existingRw != null)
                {
                    int addReserve = initialReserve >= 0 ? initialReserve : (initialAmmo >= 0 ? initialAmmo : weapon.MagSize);
                    existingRw.ReserveAmmo = Mathf.Min(existingRw.BaseData.MaxReserveAmmo, existingRw.ReserveAmmo + addReserve);
                }

                if (existingIndex != _currentWeaponIndex)
                {
                    ApplyLocalSlotSwitch(existingIndex, sendServerRpc: false, forceVisualRefresh: false);
                }
                else if (isLocalOwnerOrOffline && existingRw != null)
                {
                    if (_activeWeapon != null)
                    {
                        _activeWeapon.SetAmmo(existingRw.CurrentAmmo, existingRw.ReserveAmmo);
                    }
                    NotifyWeaponUI();
                    OnWeaponSelectionChanged?.Invoke();
                }

                // Đồng bộ LAN tới cả Owner Client (cập nhật đạn/slot HUD) lẫn Observer Clients (đổi model súng trên tay)
                if (isOnlineServer && existingRw != null)
                {
                    SyncWeaponSlotClientRpc(existingIndex, existingRw.BaseData.NetworkKey, existingRw.CurrentAmmo, existingRw.ReserveAmmo, _currentWeaponIndex);
                }
                return;
            }

            // 2. Trường hợp: Túi đồ còn slot trống (< 2 slot) -> Thêm vào slot trống và cầm lên
            if (_availableWeapons.Count < MaxWeaponSlots)
            {
                var newRw = new RuntimeWeapon(weapon);
                if (initialAmmo >= 0) newRw.CurrentAmmo = Mathf.Clamp(initialAmmo, 0, Mathf.Max(weapon.MagSize, GetEffectiveMagSize(weapon)));
                if (initialReserve >= 0) newRw.ReserveAmmo = Mathf.Clamp(initialReserve, 0, weapon.MaxReserveAmmo);

                _availableWeapons.Add(weapon);
                _runtimeWeapons.Add(newRw);

                int newIndex = _availableWeapons.Count - 1;
                ApplyLocalSlotSwitch(newIndex, sendServerRpc: false, forceVisualRefresh: true);

                Debug.Log($"[WeaponController] Đã thêm vũ khí vào Slot {newIndex + 1}: {weapon.WeaponName}");

                // Đồng bộ LAN tới cả Owner Client lẫn Observer Clients
                if (isOnlineServer)
                {
                    SyncWeaponSlotClientRpc(newIndex, weapon.NetworkKey, newRw.CurrentAmmo, newRw.ReserveAmmo, _currentWeaponIndex);
                }
                return;
            }

            // 3. Trường hợp: Đã đủ 2 súng -> VỨT SÚNG ĐANG CẦM XUỐNG ĐẤT (Drop & Swap) và lắp khẩu mới vào slot hiện tại
            _currentWeaponIndex = Mathf.Clamp(_currentWeaponIndex, 0, _availableWeapons.Count - 1);
            WeaponData oldWeapon = _availableWeapons[_currentWeaponIndex];
            int dropAmmo = CurrentRuntimeWeapon != null ? CurrentRuntimeWeapon.CurrentAmmo : _currentAmmo;
            int dropReserve = CurrentReserveAmmo;

            // Sinh vật phẩm rơi ItemPickup cho súng cũ kèm lượng đạn còn lại
            DropWeaponPickup(oldWeapon, dropAmmo, dropReserve);

            // Thay thế súng mới vào đúng slot đang cầm
            _availableWeapons[_currentWeaponIndex] = weapon;
            var replacedRw = new RuntimeWeapon(weapon);
            if (initialAmmo >= 0) replacedRw.CurrentAmmo = Mathf.Clamp(initialAmmo, 0, Mathf.Max(weapon.MagSize, GetEffectiveMagSize(weapon)));
            if (initialReserve >= 0) replacedRw.ReserveAmmo = Mathf.Clamp(initialReserve, 0, weapon.MaxReserveAmmo);
            _runtimeWeapons[_currentWeaponIndex] = replacedRw;

            _currentWeapon = weapon;
            _currentAmmo = replacedRw.CurrentAmmo;
            if (_isReloading || _awaitingReload != 0) CancelReload();
            _isReloading = false;
            _hasBufferedFireInput = false;
            _recoilOffset = Vector3.zero;
            _recoilRotation = Vector3.zero;
            _nextFireTime = Time.time + 0.15f;

            if (isLocalOwnerOrOffline)
            {
                UpdateWeaponVisuals(_currentWeaponIndex);
                NotifyWeaponUI();
                OnWeaponSelectionChanged?.Invoke();
            }
            else
            {
                UpdateWorldModelVisuals(_currentWeapon);
            }

            Debug.Log($"[WeaponController] [DROP & SWAP] Đã rớt súng {oldWeapon.WeaponName} ({dropAmmo}/{dropReserve}) và trang bị súng mới {weapon.WeaponName} ({_currentAmmo}/{replacedRw.ReserveAmmo}) vào Slot {_currentWeaponIndex + 1}!");

            // Đồng bộ LAN tới cả Owner Client lẫn Observer Clients
            if (isOnlineServer)
            {
                SyncWeaponSlotClientRpc(_currentWeaponIndex, weapon.NetworkKey, replacedRw.CurrentAmmo, replacedRw.ReserveAmmo, _currentWeaponIndex);
            }
        }



        /// <summary>

        /// Tạo vật phẩm súng rơi trên sàn đấu phía trước mặt người chơi.

        /// </summary>

        public void DropWeaponPickup(WeaponData weaponToDrop, int ammoInMag, int reserveAmmo)

        {

            if (weaponToDrop == null) return;



            // Xác định tọa độ rơi: cách người chơi ~1.4m về phía trước (chặn xuyên tường)
            if (_dropRaycastMask == 0) _dropRaycastMask = ~LayerMask.GetMask("Player", "Viewmodel");

            Vector3 chestOrigin = transform.position + Vector3.up * 0.5f;
            float dropDistance = 1.4f;
            if (Physics.Raycast(chestOrigin, transform.forward, out RaycastHit wallHit, dropDistance, _dropRaycastMask, QueryTriggerInteraction.Ignore))
            {
                dropDistance = Mathf.Max(0.4f, wallHit.distance - 0.3f);
            }

            Vector3 dropPos = chestOrigin + transform.forward * dropDistance;
            if (Physics.Raycast(dropPos, Vector3.down, out RaycastHit hit, 3.0f, _dropRaycastMask, QueryTriggerInteraction.Ignore))
            {
                dropPos = hit.point + Vector3.up * 0.25f;
            }



            GameObject prefabToUse = _itemPickupPrefab;

            if (prefabToUse == null)

            {

                if (NetworkManager.Singleton != null && NetworkManager.Singleton.NetworkConfig != null && NetworkManager.Singleton.NetworkConfig.Prefabs != null)

                {

                    foreach (var netPrefab in NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs)

                    {

                        if (netPrefab.Prefab != null && netPrefab.Prefab.GetComponent<Hellfire.Items.ItemPickup>() != null)

                        {

                            prefabToUse = netPrefab.Prefab;

                            break;

                        }

                    }

                }

            }



            if (prefabToUse != null)

            {

                GameObject droppedObj = Instantiate(prefabToUse, dropPos, Quaternion.identity);

                var pickup = droppedObj.GetComponent<Hellfire.Items.ItemPickup>();

                if (pickup != null)
                {
                    pickup.InitializeWeapon(weaponToDrop, ammoInMag, reserveAmmo);
                    // Đặt độ trễ ngắn 0.6s để người chơi không vô tình nhặt lại ngay khẩu vừa vứt xuống đất
                    pickup.SetPickupCooldown(0.6f);
                }



                var netObj = droppedObj.GetComponent<NetworkObject>();

                if (!GameModeHelper.IsOffline && netObj != null && !netObj.IsSpawned && (IsServer || (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)))

                {

                    netObj.Spawn(true);

                }

            }

            else

            {

                Debug.LogWarning($"[WeaponController] Không tìm thấy ItemPickup prefab để rơi súng {weaponToDrop.WeaponName}!");

            }

        }



        /// <summary>
        /// Đồng bộ trạng thái 2 slot vũ khí từ Server tới TẤT CẢ Client (bao gồm cả Owner Client lẫn Observer Clients).
        /// - Owner Client: cập nhật inventory local, đổi model trên tay và bắn đầy đủ event HUD (GameplayHUD -> PlayerHUD).
        /// - Observer Clients: cập nhật inventory tham chiếu và model súng hiển thị góc nhìn thứ 3.
        /// </summary>
        [ClientRpc]
        private void SyncWeaponSlotClientRpc(int slotIndex, string weaponId, int currentAmmo, int reserveAmmo, int activeSlotIndex)
        {
            // Host (IsServer) đã áp dụng trực tiếp trong AddOrSwitchWeapon nên bỏ qua để tránh chạy trùng
            if (IsServer) return;

            if (slotIndex < 0 || slotIndex >= MaxWeaponSlots) return;

            WeaponData weaponData = FindWeaponDataById(weaponId);
            if (weaponData == null)
            {
                Debug.LogWarning($"[WeaponController] SyncWeaponSlotClientRpc: Không tìm thấy WeaponId '{weaponId}' trong _weaponCatalog!");
                return;
            }

            // Đảm bảo mảng inventory đủ phần tử cho slotIndex
            while (_availableWeapons.Count <= slotIndex && _availableWeapons.Count < MaxWeaponSlots)
            {
                _availableWeapons.Add(null);
            }
            while (_runtimeWeapons.Count <= slotIndex && _runtimeWeapons.Count < MaxWeaponSlots)
            {
                _runtimeWeapons.Add(null);
            }

            _availableWeapons[slotIndex] = weaponData;

            RuntimeWeapon slotRw = _runtimeWeapons[slotIndex];
            if (slotRw != null && slotRw.BaseData == weaponData)
            {
                slotRw.CurrentAmmo = currentAmmo;
                slotRw.ReserveAmmo = reserveAmmo;
            }
            else
            {
                slotRw = new RuntimeWeapon(weaponData)
                {
                    CurrentAmmo = currentAmmo,
                    ReserveAmmo = reserveAmmo
                };
                _runtimeWeapons[slotIndex] = slotRw;
            }

            int clampedActive = Mathf.Clamp(activeSlotIndex, 0, _availableWeapons.Count - 1);
            if (_availableWeapons[clampedActive] == null)
            {
                clampedActive = slotIndex;
            }

            _currentWeaponIndex = clampedActive;
            _currentWeapon = _availableWeapons[_currentWeaponIndex];
            _currentAmmo = _runtimeWeapons[_currentWeaponIndex] != null
                ? _runtimeWeapons[_currentWeaponIndex].CurrentAmmo
                : currentAmmo;

            if (IsOwner)
            {
                // Owner Client: hủy nạp đạn cũ, đổi model ViewModel + WorldModel và bắn đầy đủ event cập nhật HUD
                if (_isReloading || _awaitingReload != 0) CancelReload();
                _isReloading = false;
                _hasBufferedFireInput = false;
                _recoilOffset = Vector3.zero;
                _recoilRotation = Vector3.zero;
                _nextFireTime = Time.time + 0.15f;

                UpdateWeaponVisuals(_currentWeaponIndex);
                if (_activeWeapon != null && _runtimeWeapons[_currentWeaponIndex] != null)
                {
                    _activeWeapon.SetAmmo(_runtimeWeapons[_currentWeaponIndex].CurrentAmmo, _runtimeWeapons[_currentWeaponIndex].ReserveAmmo);
                }
                NotifyWeaponUI();
                OnWeaponSelectionChanged?.Invoke();
            }
            else
            {
                // Observer Clients: chỉ cập nhật model súng hiển thị trên tay nhân vật đó
                UpdateWorldModelVisuals(_currentWeapon);
            }
        }

        private WeaponData FindWeaponDataById(string weaponId)
        {
            if (string.IsNullOrEmpty(weaponId)) return null;
            if (WeaponData.IsVariantKey(weaponId)) return WeaponData.ResolveVariantKey(weaponId);

            // Tra cứu chính từ _weaponCatalog ổn định (không dùng Resources.LoadAll)
            if (_weaponCatalog != null)
            {
                for (int i = 0; i < _weaponCatalog.Count; i++)
                {
                    WeaponData w = _weaponCatalog[i];
                    if (w != null && string.Equals(w.WeaponId, weaponId, StringComparison.OrdinalIgnoreCase))
                    {
                        return w;
                    }
                }
            }

            if (_starterPistolData != null && string.Equals(_starterPistolData.WeaponId, weaponId, StringComparison.OrdinalIgnoreCase))
            {
                return _starterPistolData;
            }

            if (_currentWeapon != null && string.Equals(_currentWeapon.WeaponId, weaponId, StringComparison.OrdinalIgnoreCase))
            {
                return _currentWeapon;
            }

            if (_availableWeapons != null)
            {
                for (int i = 0; i < _availableWeapons.Count; i++)
                {
                    WeaponData w = _availableWeapons[i];
                    if (w != null && string.Equals(w.WeaponId, weaponId, StringComparison.OrdinalIgnoreCase))
                    {
                        return w;
                    }
                }
            }

            return null;
        }

        [ClientRpc]
        private void SwitchWeaponClientRpc(int index)
        {
            // Owner Client và Server đã tự đổi slot nên chỉ đồng bộ model cho Observer Clients
            if (IsOwner || IsServer) return;

            if (index >= 0 && index < _availableWeapons.Count && _availableWeapons[index] != null)
            {
                _currentWeaponIndex = index;
                _currentWeapon = _availableWeapons[index];
                _currentAmmo = CurrentRuntimeWeapon != null ? CurrentRuntimeWeapon.CurrentAmmo : _currentWeapon.MagSize;
                UpdateWorldModelVisuals(_currentWeapon);
            }
        }



        // ================= NẠP ĐẠN LIÊN TỤC KHÔNG GIỚI HẠN (INFINITE RELOAD) =================



        private void HandleReloading()

        {

            // Bấm R để nạp đạn khi không bị chặn input UI (tránh xung đột phím R đổi thẻ trong Modal)

            if (_isReloading && _activeWeapon != null && !_activeWeapon.IsReloading)
                HandleActiveWeaponReloadCompleted();
            if (_reloadRequestUntil >= Time.unscaledTime && !IsAttackInputBlocked() && !_isReloading && _currentWeapon != null)

            {

                _reloadRequestUntil = -1f;
                if (_currentAmmo < CurrentMagSize)

                {

                    StartReload();

                }

            }



            if (_isReloading)

            {

                _reloadTimer -= Time.deltaTime;

                if (_activeWeapon == null && _reloadTimer <= 0f)

                {

                    CompleteReload();

                }

            }

        }



        private void StartReload()

        {
            if (_awaitingReload != 0) return;
            if (_activeWeapon != null)
            {
                _activeWeapon.StartReload();
                return;
            }

            if (_isReloading || _currentWeapon == null) return;

            int effectiveMag = CurrentMagSize;

            if (_currentAmmo >= effectiveMag) return;
            if (CurrentReserveAmmo <= 0 && (OfflineManager.Instance == null || !OfflineManager.Instance.InfiniteAmmo)) return;

            _isReloading = true;

            _reloadTimer = EffectiveReloadTime;

            OnReloadStateChanged?.Invoke(true);



            if (_audioSource != null && _currentWeapon.ReloadSound != null)
            {
                _audioSource.pitch = 1f;
                _audioSource.PlayOneShot(_currentWeapon.ReloadSound);
            }

            NotifyRemoteReloadAudio(true);

        }



        private void CompleteReload()

        {

            _isReloading = false;

            int effectiveMag = CurrentMagSize;



            if (CurrentRuntimeWeapon != null)

            {

                if (OfflineManager.Instance != null && OfflineManager.Instance.InfiniteAmmo)
                    CurrentRuntimeWeapon.CurrentAmmo = effectiveMag;
                else
                    CurrentRuntimeWeapon.Reload(effectiveMag);
            }

            _currentAmmo = CurrentRuntimeWeapon != null ? CurrentRuntimeWeapon.CurrentAmmo : effectiveMag;
            if (IsSpawned && IsServer && IsOwner) PublishAmmo(_currentWeaponIndex, _lastServerShot);

            OnReloadStateChanged?.Invoke(false);

            TriggerAmmoChanged();



            // Cơ chế giữ bắn liên tục (Hold to fire): Nếu người chơi vẫn đang giữ chuột trái và không mở UI thì bắn tiếp theo nhịp
            if (!IsAttackInputBlocked() && _currentWeapon != null && _currentWeapon.AllowHoldToFire
                && Mouse.current != null && Mouse.current.leftButton.isPressed && _currentAmmo > 0)
            {
                _nextFireTime = Time.time + 0.05f;
            }

        }



        public void CancelReload()
        {
            bool wasReloading = _isReloading || _awaitingReload != 0 || (_activeWeapon != null && _activeWeapon.IsReloading);

            if (_activeWeapon != null)
            {
                _activeWeapon.CancelReload();
            }

            _isReloading = false;

            OnReloadStateChanged?.Invoke(false);

            if (wasReloading)
            {
                NotifyRemoteReloadAudio(false);
            }
        }



        // ================= BẮN SÚNG TẦM XA (RANGED HITSCAN) =================



        private bool _requireFireRelease;

        private void HandleAttackInput()
        {
            if (_currentWeapon == null || _playerCamera == null) return;

            // Chặn bắn khi đang mở UI hoặc con trỏ chuột chưa khóa.
            if (IsAttackInputBlocked())
            {
                _hasBufferedFireInput = false;
                _requireFireRelease = Mouse.current?.leftButton.isPressed == true;
                return;
            }

            if (Mouse.current == null) return;
            if (_requireFireRelease)
            {
                if (Mouse.current.leftButton.isPressed) return;
                _requireFireRelease = false;
            }

            bool wasPressedThisFrame = Mouse.current.leftButton.wasPressedThisFrame;
            bool isHeld = Mouse.current.leftButton.isPressed;

            // Hỗ trợ giữ chuột trái bắn liên tục theo cờ AllowHoldToFire trên từng WeaponData
            bool triggerPressed = _currentWeapon.AllowHoldToFire ? isHeld : wasPressedThisFrame;

            if (wasPressedThisFrame)
            {
                // Input buffering: lưu lệnh bấm nếu nhấp sớm hơn thời gian hồi nòng tối đa 0.15s
                if (_awaitingReload != 0 || (Time.time < _nextFireTime && (_nextFireTime - Time.time) <= 0.15f))
                {
                    _hasBufferedFireInput = true;
                }
            }

            // Tuân thủ chặt _nextFireTime và !IsReloading để tránh spam FireServerRpc mỗi frame và giữ Zero-GC
            bool canFireNow = Time.time >= _nextFireTime && !_isReloading && _awaitingReload == 0;
            bool shouldFire = triggerPressed || (_hasBufferedFireInput && canFireNow);
            if (!shouldFire || !canFireNow) return;

            _hasBufferedFireInput = false;

            if (_activeWeapon != null)
            {
                Vector3 cameraPos = _playerCamera.transform.position;
                Vector3 cameraForward = _playerCamera.transform.forward;

                int seed = UnityEngine.Random.Range(0, 100000);
                float aim = _currentAdsFactor;
                bool fired = _activeWeapon.TryFire(cameraPos, cameraForward, seed, aim);
                _nextFireTime = Mathf.Max(_nextFireTime, _activeWeapon.NextFireTime);
                if (fired)
                {
                    OnWeaponFired?.Invoke();
                    SubmitShot(cameraPos, cameraForward, seed, aim);
                    // A reliable fire request must precede the automatic reload request for the last round.
                    if (_currentAmmo <= 0 && (OfflineManager.Instance == null || !OfflineManager.Instance.InfiniteAmmo))
                        StartReload();
                }
            }
            else
            {
                // Fallback nếu chưa khởi tạo WeaponBase
                if (_currentAmmo <= 0)
                {
                    if (_audioSource != null && _currentWeapon.EmptySound != null)
                    {
                        _audioSource.pitch = 1f;
                        _audioSource.PlayOneShot(_currentWeapon.EmptySound);
                    }
                    StartReload();
                    _nextFireTime = Time.time + 0.25f;
                    return;
                }

                ExecuteRangedFire();
            }
        }



        private void ExecuteRangedFire()

        {

            if (OfflineManager.Instance == null || !OfflineManager.Instance.InfiniteAmmo)

            {

                if (CurrentRuntimeWeapon != null)

                {

                    CurrentRuntimeWeapon.ConsumeAmmo(1);

                    _currentAmmo = CurrentRuntimeWeapon.CurrentAmmo;

                }

                else

                {

                    _currentAmmo = Mathf.Max(0, _currentAmmo - 1);

                }

            }

            TriggerAmmoChanged();



            // Tính toán tốc độ ra đòn kết hợp hệ số tốc bắn toàn cục

            float finalAps = _currentWeapon.AttackRateAPS * GlobalAttackSpeedMultiplier;

            _nextFireTime = Time.time + (1.0f / Mathf.Max(0.1f, finalAps));



            if (_audioSource != null)
            {
                AudioClip fallbackFireClip = _currentWeapon.GetRandomFireSound();
                if (fallbackFireClip != null)
                {
                    _audioSource.pitch = _currentWeapon.GetRandomPitch();
                    _audioSource.PlayOneShot(fallbackFireClip, _currentWeapon.FireVolume);
                }
            }



            Vector3 cameraPos = _playerCamera.transform.position;

            Vector3 cameraForward = _playerCamera.transform.forward;
            Vector3 cameraRight = _playerCamera.transform.right;
            Vector3 cameraUp = _playerCamera.transform.up;

            int seed = UnityEngine.Random.Range(0, 100000);



            Vector3 muzzlePos = GetMuzzlePosition();



            PredictShot(_currentWeapon, cameraPos, cameraForward, seed, _currentAdsFactor);

            SpawnMuzzleFlash(muzzlePos);

            // Đã xóa hoàn toàn cơ chế giật lùi khi bắn (ViewModel kickback, Camera recoil, Player pushback)

            // Văng vỏ đạn (Shell Casing Ejection)
            if (_currentWeapon != null && _currentWeapon.EnableJuiceEffects && _currentWeapon.EnableShellEjection)
            {
                Transform ejectSocket = FindEjectionSocket(_currentViewmodelInstance != null ? _currentViewmodelInstance.transform : null);
                Vector3 ejectPos = ejectSocket != null
                    ? ejectSocket.position
                    : (muzzlePos - cameraForward * 0.22f + cameraRight * 0.14f + cameraUp * 0.05f);

                WeaponFxPool.GetOrCreate().EjectShell(
                    ejectPos,
                    cameraForward,
                    cameraRight,
                    cameraUp,
                    _currentWeapon.ShellEjectionVelocity,
                    _currentWeapon.ShellPrefab
                );
            }







            // Gửi ServerRpc yêu cầu Server xác thực độc lập hoặc chạy cục bộ khi Offline

            Vector3 clientOrigin = cameraPos;

            Vector3 baseDirection = cameraForward;

            OnWeaponFired?.Invoke();
            SubmitShot(clientOrigin, baseDirection, seed, _currentAdsFactor);

            // Khi đạn hiện tại về 0: Tự động bắt đầu nạp đạn ngay lập tức (nếu không phải infinite ammo)

            if (_currentAmmo <= 0 && (OfflineManager.Instance == null || !OfflineManager.Instance.InfiniteAmmo))

            {

                StartReload();

            }

        }



        /// <summary>

        /// Xử lý Offline: Thực thi raycast trừ máu quái trực tiếp tại máy cục bộ (không RPC).

        /// </summary>

        public void ExecuteOfflineHitscan(Vector3 clientOrigin, Vector3 baseDirection, int seed, int weaponIndex)
        {
            ExecuteHitscanFireLogic(clientOrigin, baseDirection, seed, weaponIndex, _currentAdsFactor);
        }

        private void SubmitShot(Vector3 origin, Vector3 direction, int seed, float aimFactor)
        {
            if (GameModeHelper.IsOffline || !IsSpawned)
                ExecuteHitscanFireLogic(origin, direction, seed, _currentWeaponIndex, aimFactor);
            else
            {
                uint sequence = ++_shotSequence;
                _lastRequestedShot[_currentWeaponIndex] = sequence;
                FireServerRpc(origin, direction, seed, _currentWeaponIndex, aimFactor, sequence);
            }
        }

        [ServerRpc]
        private void FireServerRpc(Vector3 clientOrigin, Vector3 baseDirection, int seed, int weaponIndex, float aimFactor, uint sequence)
        {
            if (!IsSpawned || !IsServer || sequence <= _lastServerShot) return;
            _lastServerShot = sequence;
            double networkJitterCredit = IsOwner ? 0.0 : System.Math.Min(.1, 2.0 / Mathf.Max(1f, NetworkManager.NetworkConfig.TickRate));
            CompleteServerReloadIfReady();
            var weapon = GetRuntimeWeaponByIndex(weaponIndex);
            bool valid = weapon != null && weaponIndex == _currentWeaponIndex &&
                (_playerHealth == null || (!_playerHealth.IsDowned.Value && !_playerHealth.IsDead.Value)) &&
                (GameManager.Instance == null || GameManager.Instance.CanPlayerMove()) &&
                IsFiniteVector(clientOrigin) && IsFiniteVector(baseDirection) &&
                baseDirection.sqrMagnitude > .9f && baseDirection.sqrMagnitude < 1.1f &&
                (clientOrigin - (transform.position + Vector3.up * 1.6f)).sqrMagnitude <= 6.25f &&
                !float.IsNaN(aimFactor) && !float.IsInfinity(aimFactor);
            double now = Time.unscaledTimeAsDouble;
            if (!IsOwner)
            {
                // Reliable RPCs can arrive grouped by network ticks. Keep a bounded time credit
                // for jitter while charging every accepted shot at its authoritative weapon rate.
                bool rateAllowed = now + networkJitterCredit >= _serverNextFireAt;
                valid = valid && _serverReloadSlot < 0 && rateAllowed && weapon.CurrentAmmo > 0;
                if (valid)
                {
                    weapon.ConsumeAmmo();
                    _currentAmmo = weapon.CurrentAmmo;
                    double interval = 1.0 / Mathf.Max(.1f, weapon.BaseData.AttackRateAPS * GlobalAttackSpeedMultiplier);
                    _serverNextFireAt = System.Math.Max(now - networkJitterCredit, _serverNextFireAt) + interval;
                }
#if HELLFIRE_TEAM_RELEASE_SMOKE
                else if (System.Environment.GetEnvironmentVariable("HF_TRACE_SHOTS") == "1")
                    Debug.Log($"[SHOT QA] reject owner={OwnerClientId} seed={seed} rate={rateAllowed} deadlineDelta={_serverNextFireAt-now:F4} reload={_serverReloadSlot} reloadDelta={_serverReloadReadyAt-now:F4} ammo={weapon?.CurrentAmmo} slot={weaponIndex}/{_currentWeaponIndex} originDistance={Vector3.Distance(clientOrigin, transform.position + Vector3.up * 1.6f):F3}");
#endif
            }
            if (valid)
            {
                ExecuteHitscanFireLogic(clientOrigin, baseDirection.normalized, seed, weaponIndex, Mathf.Clamp01(aimFactor));
                PlayRemoteFireAudioClientRpc(weaponIndex);
            }
            if (weapon != null) PublishAmmo(weaponIndex, sequence);
        }

#if HELLFIRE_TEAM_RELEASE_SMOKE
        private void TraceCampaignShot(string side, int seed, Vector3 direction, float spread)
        {
            if (System.Environment.GetEnvironmentVariable("HF_TRACE_SHOTS") != "1") return;
            Debug.Log($"[SHOT QA] {side} owner={OwnerClientId} seed={seed} spread={spread:F6} ray={direction.x:F6},{direction.y:F6},{direction.z:F6}");
        }
#endif

        private static bool IsFiniteVector(Vector3 value) =>
            !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
            !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
            !float.IsNaN(value.z) && !float.IsInfinity(value.z);

        private uint _shotSequence, _lastServerShot;
        private uint _reloadSequence, _serverReloadSequence, _awaitingReload;
        private readonly Dictionary<int, uint> _lastRequestedShot = new Dictionary<int, uint>();
        private int _serverReloadSlot = -1;
        private double _serverNextFireAt, _serverReloadReadyAt;

        private void ResetServerCombatState()
        {
            _serverReloadSlot = -1;
            _awaitingReload = 0;
            _serverNextFireAt = 0;
            _lastRequestedShot.Clear();
        }

        private void PublishAmmo(int slot, uint sequence, uint reloadConfirmation = 0)
        {
            var weapon = GetRuntimeWeaponByIndex(slot);
            if (weapon != null || reloadConfirmation != 0)
                AmmoStateClientRpc(slot, sequence, weapon?.CurrentAmmo ?? 0, weapon?.ReserveAmmo ?? 0, reloadConfirmation);
        }

        [ClientRpc]
        private void AmmoStateClientRpc(int slot, uint sequence, int ammo, int reserve, uint reloadConfirmation)
        {
            if (IsServer) return;
            if (IsOwner)
            {
                if (reloadConfirmation != 0)
                {
                    // Only the matching server result can release the predicted local reload.
                    if (_awaitingReload != reloadConfirmation) return;
                    _awaitingReload = 0;
                }
                else if (slot == _currentWeaponIndex && (_isReloading || _awaitingReload != 0)) return;
                if (_lastRequestedShot.TryGetValue(slot, out var latest) && latest > sequence) return;
            }
            var weapon = GetRuntimeWeaponByIndex(slot);
            if (weapon == null) return;
            weapon.CurrentAmmo = ammo;
            weapon.ReserveAmmo = reserve;
            if (slot != _currentWeaponIndex) return;
            _currentAmmo = ammo;
            if (IsOwner)
            {
                if (_activeWeapon != null) _activeWeapon.SetAmmo(ammo, reserve);
                else TriggerAmmoChanged();
            }
        }

        private void CancelPendingServerReload()
        {
            CompleteServerReloadIfReady();
            if (_serverReloadSlot < 0) return;
            int slot = _serverReloadSlot;
            _serverReloadSlot = -1;
            PlayRemoteReloadAudioClientRpc(false, slot);
        }

        private void CompleteServerReloadIfReady()
        {
            if (_serverReloadSlot < 0) return;
            int slot = _serverReloadSlot;
            if (_playerHealth != null && (_playerHealth.IsDead.Value || _playerHealth.IsDowned.Value))
            {
                _serverReloadSlot = -1;
                if (!IsOwner) PublishAmmo(slot, _lastServerShot, _serverReloadSequence);
                PlayRemoteReloadAudioClientRpc(false, slot);
                return;
            }
            if (Time.unscaledTimeAsDouble < _serverReloadReadyAt) return;
            _serverReloadSlot = -1;
            var weapon = GetRuntimeWeaponByIndex(slot);
            if (weapon != null && !IsOwner)
            {
                weapon.Reload(GetEffectiveMagSize(weapon.BaseData));
                if (slot == _currentWeaponIndex) _currentAmmo = weapon.CurrentAmmo;
                PublishAmmo(slot, _lastServerShot, _serverReloadSequence);
            }
            PlayRemoteReloadAudioClientRpc(false, slot);
        }

        private float ShotSpread(WeaponData weapon, float aimFactor) =>
            weapon.Spread * Mathf.Lerp(1f, weapon.AdsSpreadMultiplier, Mathf.Clamp01(aimFactor)) *
            Mathf.Clamp(1f - GlobalAccuracyBonus, .35f, 1f);

        internal void PredictShot(WeaponData weapon, Vector3 origin, Vector3 direction, int seed, float aimFactor)
        {
            float spread = ShotSpread(weapon, aimFactor);
            Vector3 muzzle = GetMuzzlePosition();
            for (int pellet = 0; pellet < weapon.PelletCount; pellet++)
            {
                Vector3 ray = CalculateSpreadDirection(direction, spread, seed + pellet);
#if HELLFIRE_TEAM_RELEASE_SMOKE
                if (pellet == 0) TraceCampaignShot("predict", seed, ray, spread);
#endif
                Vector3 end = PerformRaycastFiltered(origin, ray, weapon.Range, out var hit)
                    ? hit.point : origin + ray * weapon.Range;
                SpawnCosmeticBullet(muzzle, end);
            }
        }

        // Khởi tạo AudioSource 3D tách biệt trên child object cho âm thanh LAN của đồng đội
        private void EnsureRemoteAudioSource()
        {
            if (_remoteAudioSource == null)
            {
                Transform remoteChild = transform.Find("RemoteWeaponAudio");
                if (remoteChild == null)
                {
                    var remoteObj = new GameObject("RemoteWeaponAudio");
                    remoteObj.transform.SetParent(transform, false);
                    remoteObj.transform.localPosition = new Vector3(0f, 1.4f, 0.25f);
                    remoteChild = remoteObj.transform;
                }

                _remoteAudioSource = remoteChild.GetComponent<AudioSource>();
                if (_remoteAudioSource == null)
                {
                    _remoteAudioSource = remoteChild.gameObject.AddComponent<AudioSource>();
                }
            }

            _remoteAudioSource.playOnAwake = false;
            _remoteAudioSource.loop = false;
            _remoteAudioSource.spatialBlend = 1f;
            _remoteAudioSource.rolloffMode = AudioRolloffMode.Logarithmic;
            _remoteAudioSource.minDistance = 2f;
            _remoteAudioSource.maxDistance = 35f;
        }

        private WeaponData GetWeaponDataForRemoteAudio(int weaponIndex)
        {
            if (_availableWeapons != null && weaponIndex >= 0 && weaponIndex < _availableWeapons.Count && _availableWeapons[weaponIndex] != null)
            {
                return _availableWeapons[weaponIndex];
            }
            return _currentWeapon;
        }

        // Đồng bộ phát tiếng bắn 3D tới các máy không phải Owner để tránh phát đúp trên máy người bắn
        [ClientRpc]
        private void PlayRemoteFireAudioClientRpc(int weaponIndex)
        {
            if (IsOwner) return;

            WeaponData weaponData = GetWeaponDataForRemoteAudio(weaponIndex);
            if (weaponData == null) return;

            AudioClip clip = weaponData.GetRandomFireSound();
            if (clip == null) return;

            EnsureRemoteAudioSource();
            if (_remoteAudioSource != null)
            {
                _remoteAudioSource.pitch = weaponData.GetRandomPitch();
                _remoteAudioSource.PlayOneShot(clip, weaponData.FireVolume);
            }
        }

        private void NotifyRemoteReloadAudio(bool isStarting)
        {
            if (GameModeHelper.IsOffline || !IsSpawned || !IsOwner) return;
            if (isStarting) ++_reloadSequence;
            _awaitingReload = isStarting && !IsServer ? _reloadSequence : 0;
            RequestReloadServerRpc(isStarting, _currentWeaponIndex, _reloadSequence);
        }

        [ServerRpc]
        private void RequestReloadServerRpc(bool isStarting, int weaponIndex, uint reloadSequence)
        {
            if (!IsSpawned || !IsServer) return;
            CompleteServerReloadIfReady();
            if (!isStarting)
            {
                if (_serverReloadSlot == weaponIndex && _serverReloadSequence == reloadSequence)
                    CancelPendingServerReload();
                return;
            }
            var weapon = GetRuntimeWeaponByIndex(weaponIndex);
            if (weapon == null || weaponIndex != _currentWeaponIndex || _serverReloadSlot >= 0 ||
                (!IsOwner && (weapon.CurrentAmmo >= GetEffectiveMagSize(weapon.BaseData) || weapon.ReserveAmmo <= 0)))
            {
                if (!IsOwner) PublishAmmo(weaponIndex, _lastServerShot, reloadSequence);
                return;
            }
            _serverReloadSlot = weaponIndex;
            _serverReloadSequence = reloadSequence;
            _serverReloadReadyAt = Time.unscaledTimeAsDouble + EffectiveReloadTime;
            PlayRemoteReloadAudioClientRpc(true, weaponIndex);
        }

        // Phát hoặc ngắt tiếng nạp đạn 3D trên máy đồng đội (!IsOwner)
        [ClientRpc]
        private void PlayRemoteReloadAudioClientRpc(bool isStarting, int weaponIndex)
        {
            if (IsOwner) return;
            if (!isStarting)
            {
                if (_remoteReloadAudioSource) _remoteReloadAudioSource.Stop();
                return;
            }
            WeaponData weaponData = GetWeaponDataForRemoteAudio(weaponIndex);
            if (!weaponData || !weaponData.ReloadSound) return;
            EnsureRemoteAudioSource();
            if (!_remoteReloadAudioSource)
            {
                _remoteReloadAudioSource = _remoteAudioSource.gameObject.AddComponent<AudioSource>();
                _remoteReloadAudioSource.playOnAwake = false;
                _remoteReloadAudioSource.spatialBlend = 1f;
                _remoteReloadAudioSource.rolloffMode = AudioRolloffMode.Logarithmic;
                _remoteReloadAudioSource.minDistance = 2f;
                _remoteReloadAudioSource.maxDistance = 35f;
            }
            _remoteReloadAudioSource.pitch = 1f;
            _remoteReloadAudioSource.clip = weaponData.ReloadSound;
            _remoteReloadAudioSource.Play();
        }

        public void ExecuteHitscanFireLogic(Vector3 clientOrigin, Vector3 baseDirection, int seed, int weaponIndex, float aimFactor = 0f)

        {

            RuntimeWeapon rw = GetRuntimeWeaponByIndex(weaponIndex);

            if (rw == null) return;



            WeaponData weaponToUse = rw.BaseData;



            if (_playerHealth != null)

            {

                bool isDownedOrDead = _playerHealth.IsSpawned

                    ? (_playerHealth.IsDowned.Value || _playerHealth.IsDead.Value)

                    : (_playerHealth.IsDownedValue || _playerHealth.IsDeadValue);



                if (isDownedOrDead) return;

            }



            // Tính sát thương kết hợp Nâng Cấp Toàn Cục và Bùa Cuồng Nộ nếu có

            float armorPen = weaponToUse.ArmorPenetration + GlobalArmorPenetration;

            int pellets = weaponToUse.PelletCount;

            float range = weaponToUse.Range;
            float spread = ShotSpread(weaponToUse, aimFactor);

            for (int i = 0; i < pellets; i++)

            {

                Vector3 shootDir = CalculateSpreadDirection(baseDirection, spread, seed + i);
#if HELLFIRE_TEAM_RELEASE_SMOKE
                if (i == 0) TraceCampaignShot("authority", seed, shootDir, spread);
#endif



                bool hasHit = PerformRaycastFiltered(clientOrigin, shootDir, range, out var hit);
                if (IsSpawned && IsServer && i == 0)
                    RemoteShotVisualClientRpc(weaponIndex, hasHit ? hit.point : clientOrigin + shootDir * range);
                if (hasHit)
                {
                    // 1. Kiểm tra Friendly Fire (đồng đội)

                    if (hit.collider.CompareTag("Player") || hit.collider.GetComponentInParent<PlayerMovement>() != null)

                    {

                        var hitHealth = hit.collider.GetComponentInParent<Health>();

                        if (hitHealth != null && hitHealth == _playerHealth)

                        {

                            continue; // Bỏ qua chính bản thân

                        }



                        if (hitHealth != null && hitHealth.NetworkObjectId != NetworkObjectId)

                        {

                            if (GameModeHelper.IsOffline || !IsSpawned)

                                SpawnImpactEffectInternal(hit.point, hit.normal, true);

                            else

                                SpawnImpactEffectClientRpc(hit.point, hit.normal, true);

                            continue;

                        }

                    }



                    // 2. Tính sát thương (kết hợp Global Stats và Modifier toàn cục)

                    float attackDamage = rw.CalculateAttackDamage(

                        GlobalDamageMultiplier * OperatorPower,

                        GlobalAttackSpeedMultiplier,

                        GlobalArmorPenetration,

                        GlobalCritChanceBonus,

                        GlobalCritMultiplierBonus,

                        _globalModifiers,

                        out bool isCrit

                    );



                    // 3. Nhân hệ số bùa Cuồng nộ (BerserkerCharm +30%) nếu có

                    if (_buffManager != null)

                    {

                        attackDamage *= _buffManager.DamageMultiplier;

                    }



                    // 4. Đóng gói DamagePayload gửi sang mục tiêu

                    var hitbox = hit.collider.GetComponent<HitboxIdentifier>();

                    if (hitbox != null)

                    {

                        var targetDamageable = hitbox.Damageable;
                        bool wasDeadBefore = targetDamageable != null && targetDamageable.IsDead;

                        var payload = new DamagePayload(attackDamage, armorPen, hitbox.Type, OwnerClientId);

                        hitbox.ForwardDamage(payload);



                        rw.NotifyHit(payload, targetDamageable, _globalModifiers);

                        bool isKill = !wasDeadBefore && (targetDamageable != null && targetDamageable.IsDead);
                        if (isKill)
                        {
                            HandleLethalShotJuice(weaponToUse, shootDir, hit.collider.gameObject);
                        }



                        if (GameModeHelper.IsOffline || !IsSpawned)

                        {

                            OnHitTargetConfirmed?.Invoke(hitbox.Type == HitboxType.Head);

                            SpawnImpactEffectInternal(hit.point, hit.normal, true);

                        }

                        else

                        {

                            NotifyHitConfirmClientRpc(hitbox.Type == HitboxType.Head);

                            SpawnImpactEffectClientRpc(hit.point, hit.normal, true);

                        }

                    }

                    else

                    {

                        var damageable = hit.collider.GetComponentInParent<IDamageable>();

                        if (damageable != null && !damageable.IsPlayerTarget)

                        {

                            bool wasDeadBefore = damageable.IsDead;

                            var mineHitbox = hit.collider.GetComponent<ExcavationGame.Combat.HitboxIdentifier>();
                            HitboxType type = mineHitbox ? (HitboxType)mineHitbox.Type : HitboxType.Torso;
                            var payload = new DamagePayload(attackDamage, armorPen, type, OwnerClientId);

                            damageable.TakeDamage(payload);



                            rw.NotifyHit(payload, damageable, _globalModifiers);

                            bool isKill = !wasDeadBefore && damageable.IsDead;
                            if (isKill)
                            {
                                HandleLethalShotJuice(weaponToUse, shootDir, hit.collider.gameObject);
                            }



                            if (GameModeHelper.IsOffline || !IsSpawned)

                            {

                                OnHitTargetConfirmed?.Invoke(type == HitboxType.Head);

                                SpawnImpactEffectInternal(hit.point, hit.normal, true);

                            }

                            else

                            {

                                NotifyHitConfirmClientRpc(type == HitboxType.Head);

                                SpawnImpactEffectClientRpc(hit.point, hit.normal, true);

                            }

                        }

                        else

                        {

                            if (GameModeHelper.IsOffline || !IsSpawned)

                                SpawnImpactEffectInternal(hit.point, hit.normal, false, hit.collider != null ? hit.collider.transform : null);

                            else

                                SpawnImpactEffectClientRpc(hit.point, hit.normal, false);

                        }

                    }

                }

            }

        }



        [ClientRpc]
        private void RemoteShotVisualClientRpc(int weaponIndex, Vector3 end)
        {
            if (IsOwner || !WorldVisual) return;
            var data = GetRuntimeWeaponByIndex(weaponIndex)?.BaseData;
            if (!data) return;
            var muzzle = FindMuzzlePoint(WorldVisual);
            if (!muzzle) return;
            var pool = WeaponFxPool.GetOrCreate();
            if (data.UseMuzzleFlash)
                pool.PlayMuzzleFlash(muzzle, data.MuzzleFlashPrefab, data.FlashDuration);
            pool.PlayShortTracer(muzzle.position, end, 220f, data.TracerLength, data.TracerSpeedJitter);
        }

        private RuntimeWeapon GetRuntimeWeaponByIndex(int index)

        {

            if (_runtimeWeapons != null && index >= 0 && index < _runtimeWeapons.Count)

            {

                return _runtimeWeapons[index];

            }

            return null;

        }



        // ================= NÂNG CẤP VŨ KHÍ TOÀN CỤC (GLOBAL WEAPON UPGRADES) =================



        /// <summary>

        /// Nâng cấp chỉ số toàn cục cho mọi vũ khí (Server-Authoritative). Khi đổi súng vẫn giữ nguyên!

        /// Hỗ trợ đầy đủ Max Caps để tránh vượt ngưỡng cân bằng game.

        /// </summary>

        public void ApplyGlobalWeaponUpgradeServer(

            float bonusDamagePercent = 0f,

            float bonusApsPercent = 0f,

            float bonusArmorPen = 0f,

            float bonusCritChance = 0f,

            float bonusCritMultiplier = 0f,

            float bonusReloadSpeedPercent = 0f,

            float bonusAccuracyPercent = 0f,

            float bonusMagPercent = 0f,

            float bonusRecoilReduction = 0f

        )

        {

            if (!GameModeHelper.IsServerOrOffline)

            {

                Debug.LogWarning("[WeaponController] Chỉ Server hoặc Offline mới có quyền nâng cấp vũ khí!");

                return;

            }



            if (IsSpawned)

            {

                GlobalDamageMultiplierNet.Value = Mathf.Min(MAX_DAMAGE_MULTIPLIER, GlobalDamageMultiplierNet.Value + bonusDamagePercent);

                GlobalAttackSpeedMultiplierNet.Value = Mathf.Min(MAX_APS_MULTIPLIER, GlobalAttackSpeedMultiplierNet.Value + bonusApsPercent);

                GlobalArmorPenetrationNet.Value = Mathf.Min(MAX_ARMOR_PENETRATION, GlobalArmorPenetrationNet.Value + bonusArmorPen);

                GlobalCritChanceBonusNet.Value = Mathf.Clamp(GlobalCritChanceBonusNet.Value + bonusCritChance, 0f, MAX_CRIT_CHANCE);

                GlobalCritMultiplierBonusNet.Value = Mathf.Min(MAX_CRIT_MULTIPLIER, GlobalCritMultiplierBonusNet.Value + bonusCritMultiplier);

                GlobalReloadSpeedMultiplierNet.Value = Mathf.Min(MAX_RELOAD_SPEED_MULTIPLIER, GlobalReloadSpeedMultiplierNet.Value + bonusReloadSpeedPercent);

                GlobalAccuracyBonusNet.Value = Mathf.Clamp(GlobalAccuracyBonusNet.Value + bonusAccuracyPercent, 0f, MAX_ACCURACY_BONUS);

                GlobalBonusMagPercentNet.Value = Mathf.Clamp(GlobalBonusMagPercentNet.Value + bonusMagPercent, 0f, MAX_BONUS_MAG_PERCENT);

                GlobalRecoilReductionNet.Value = Mathf.Clamp(GlobalRecoilReductionNet.Value + bonusRecoilReduction, 0f, MAX_RECOIL_REDUCTION);

                GlobalUpgradeLevelNet.Value += 1;

            }



            _rawGlobalDamageMultiplier = Mathf.Min(MAX_DAMAGE_MULTIPLIER, _rawGlobalDamageMultiplier + bonusDamagePercent);

            _rawGlobalAttackSpeedMultiplier = Mathf.Min(MAX_APS_MULTIPLIER, _rawGlobalAttackSpeedMultiplier + bonusApsPercent);

            _rawGlobalArmorPenetration = Mathf.Min(MAX_ARMOR_PENETRATION, _rawGlobalArmorPenetration + bonusArmorPen);

            _rawGlobalCritChanceBonus = Mathf.Clamp(_rawGlobalCritChanceBonus + bonusCritChance, 0f, MAX_CRIT_CHANCE);

            _rawGlobalCritMultiplierBonus = Mathf.Min(MAX_CRIT_MULTIPLIER, _rawGlobalCritMultiplierBonus + bonusCritMultiplier);

            _rawGlobalReloadSpeedMultiplier = Mathf.Min(MAX_RELOAD_SPEED_MULTIPLIER, _rawGlobalReloadSpeedMultiplier + bonusReloadSpeedPercent);

            _rawGlobalAccuracyBonus = Mathf.Clamp(_rawGlobalAccuracyBonus + bonusAccuracyPercent, 0f, MAX_ACCURACY_BONUS);

            _rawGlobalBonusMagPercent = Mathf.Clamp(_rawGlobalBonusMagPercent + bonusMagPercent, 0f, MAX_BONUS_MAG_PERCENT);

            _rawGlobalRecoilReduction = Mathf.Clamp(_rawGlobalRecoilReduction + bonusRecoilReduction, 0f, MAX_RECOIL_REDUCTION);

            _rawGlobalUpgradeLevel += 1;



            if (GameModeHelper.IsOffline || !IsSpawned)

            {

                NotifyWeaponUI();

                OnWeaponUpgraded?.Invoke(GlobalUpgradeLevel);

            }



            TriggerAmmoChanged();



            Debug.Log($"[WeaponController] Nâng cấp Vũ khí Toàn Cục lên Level {GlobalUpgradeLevel} " +

                      $"(Dame: {Mathf.RoundToInt(GlobalDamageMultiplier * 100)}%, APS: {Mathf.RoundToInt(GlobalAttackSpeedMultiplier * 100)}%, Reload: {Mathf.RoundToInt(GlobalReloadSpeedMultiplier * 100)}%, RecoilReduc: {Mathf.RoundToInt(GlobalRecoilReduction * 100)}%, Mag: +{Mathf.RoundToInt(GlobalBonusMagPercent * 100)}%)");

        }



        /// <summary>

        /// Gắn thêm 1 modifier toàn cục có hiệu lực trên mọi khẩu súng.

        /// </summary>

        public void AddGlobalModifierServer(IWeaponModifier modifier)

        {

            if (!GameModeHelper.IsServerOrOffline || modifier == null) return;

            if (!_globalModifiers.Contains(modifier))

            {

                _globalModifiers.Add(modifier);

                Debug.Log($"[WeaponController] Client {OwnerClientId} đã gắn Global Modifier: {modifier.DisplayName}");

            }

        }



        /// <summary>

        /// Tương thích ngược với lời gọi cũ từ Tế Đàn: Tự động nâng cấp toàn cục cho tất cả vũ khí!

        /// </summary>

        public void UpgradeCurrentWeaponServer(int levels = 1)

        {

            if (!GameModeHelper.IsServerOrOffline) return;

            for (int i = 0; i < levels; i++)

            {

                ApplyGlobalWeaponUpgradeServer(0.20f, 0.08f, 5f, 0.04f, 0.15f);

            }

        }



        private static int _dropRaycastMask = 0;

        private static int _cachedRaycastMask = 0;



        /// <summary>

        /// Bắn tia Raycast NonAlloc tối ưu hóa tuyệt đối (0 bytes GC Allocation), loại bỏ collider chính mình.

        /// </summary>

        private bool PerformRaycastFiltered(Vector3 origin, Vector3 direction, float maxRange, out RaycastHit hitResult)

        {

            hitResult = default;

            if (_cachedRaycastMask == 0)

            {

                _cachedRaycastMask = ~LayerMask.GetMask("Viewmodel", "PlayerBody");

            }



            int hitCount = Physics.RaycastNonAlloc(origin, direction, ZeroGcHitscanBuffer.HitBuffer, maxRange, _cachedRaycastMask, QueryTriggerInteraction.Ignore);

            if (hitCount <= 0) return false;



            Transform playerRoot = transform.root;

            float closestDist = float.MaxValue;

            bool foundValid = false;



            for (int i = 0; i < hitCount; i++)

            {

                var h = ZeroGcHitscanBuffer.HitBuffer[i];

                if (h.collider == null) continue;



                // Bỏ qua tất cả các collider thuộc về chính nhân vật người chơi (CharacterController, Head Hitbox, v.v.)

                Transform colRoot = h.collider.transform.root;

                if (colRoot == playerRoot)

                {

                    continue;

                }



                if (h.distance < closestDist)

                {

                    closestDist = h.distance;

                    hitResult = h;

                    foundValid = true;

                }

            }



            return foundValid;

        }



        private Vector3 GetMuzzlePosition()

        {

            Vector3 candidatePos = Vector3.zero;

            bool hasValidSocket = false;



            // 1. Lấy từ Socket Muzzle của ViewModel đang cầm trên tay

            if (_weaponMuzzlePoint != null && _weaponMuzzlePoint.gameObject.activeInHierarchy)

            {

                candidatePos = _weaponMuzzlePoint.position;

                hasValidSocket = true;

            }

            // 2. Tự động tìm lại Socket Muzzle trong ViewModel hiện tại nếu bị mất liên kết

            else if (_currentViewmodelInstance != null)

            {

                var mz = FindMuzzlePoint(_currentViewmodelInstance.transform);

                if (mz != null)

                {

                    _weaponMuzzlePoint = mz;

                    candidatePos = mz.position;

                    hasValidSocket = true;

                }

            }



            // Xác thực Socket: đảm bảo nòng súng thực sự nằm phía trước Camera (tránh trường hợp model bị xoay ngược vào mặt)

            if (hasValidSocket && _playerCamera != null)

            {

                float forwardDist = Vector3.Dot(candidatePos - _playerCamera.transform.position, _playerCamera.transform.forward);

                if (forwardDist >= 0.12f)

                {

                    return candidatePos;

                }

            }

            else if (hasValidSocket)

            {

                return candidatePos;

            }



            // 3. Fallback chuẩn xác vị trí cầm súng (phía trước dưới bên phải camera)

            if (_playerCamera != null)

            {

                return _playerCamera.transform.position 

                       + _playerCamera.transform.forward * 0.55f 

                       + _playerCamera.transform.right * 0.22f 

                       - _playerCamera.transform.up * 0.16f;

            }



            return transform.position + Vector3.up * 1.5f;

        }



        private Vector3 CalculateSpreadDirection(Vector3 baseDirection, float spread, int seed)

        {

            if (spread <= 0.001f) return baseDirection.normalized;



            var prng = new System.Random(seed);

            float angle = (float)(prng.NextDouble() * Math.PI * 2);

            float radius = (float)(prng.NextDouble() * spread);



            Vector3 right = Vector3.Cross(baseDirection, Vector3.up).normalized;

            if (right == Vector3.zero) right = Vector3.right;

            Vector3 up = Vector3.Cross(right, baseDirection).normalized;



            Vector3 offset = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * radius;

            return (baseDirection + offset).normalized;

        }



        private void SpawnCosmeticBullet(Vector3 start, Vector3 end)
        {
            var pool = WeaponFxPool.GetOrCreate();
            if (pool != null)
            {
                if (_currentWeapon != null && _currentWeapon.EnableJuiceEffects)
                {
                    float speed = GetBulletSpeedForCurrentWeapon();
                    pool.PlayShortTracer(start, end, speed, _currentWeapon.TracerLength, _currentWeapon.TracerSpeedJitter);
                }
                else
                {
                    pool.PlayTracer(start, end, _tracerDuration > 0.001f ? _tracerDuration : 0.045f);
                }
            }
        }

        private void SpawnMuzzleFlash(Vector3 muzzlePos)
        {
            var pool = WeaponFxPool.GetOrCreate();
            if (pool != null && _weaponMuzzlePoint != null)
            {
                float duration = _currentWeapon != null ? _currentWeapon.FlashDuration : 0.04f;
                GameObject customPrefab = _currentWeapon != null ? _currentWeapon.MuzzleFlashPrefab : null;
                pool.PlayMuzzleFlash(_weaponMuzzlePoint, customPrefab, duration);
            }
        }



        private float GetBulletSpeedForCurrentWeapon()

        {

            if (_currentWeapon == null) return 220f;

            switch (_currentWeapon.WeaponId.ToLower())

            {

                case "shotgun": return 175f;

                case "rifle":   return 280f;

                case "smg":     return 220f;

                default:        return 200f; // Pistol

            }

        }



        [ClientRpc]

        private void NotifyHitConfirmClientRpc(bool isHeadshot)

        {

            if (IsOwner)

            {

                OnHitTargetConfirmed?.Invoke(isHeadshot);

            }

        }



        private void SpawnImpactEffectInternal(Vector3 hitPoint, Vector3 hitNormal, bool isFlesh, Transform hitTransform = null)
        {
            var pool = WeaponFxPool.GetOrCreate();
            if (pool != null)
            {
                var data = _currentWeapon;
                pool.PlayImpact(hitPoint, hitNormal, isFlesh, data ? (isFlesh ? data.FleshImpactVfx : data.SurfaceImpactVfx) : null);
                if (data != null)
                {
                    var clips = isFlesh ? data.FleshHitSounds : data.SurfaceImpactSounds;
                    if (clips != null && clips.Length > 0)
                        pool.PlayImpactAudio(clips[UnityEngine.Random.Range(0, clips.Length)], hitPoint, .7f);
                    if (!isFlesh && data.EnableDecals)
                        pool.SpawnBulletDecal(hitPoint, hitNormal, hitTransform, data.BulletHoleDecal);
                }
            }
        }

        private void HandleLethalShotJuice(WeaponData weapon, Vector3 shootDir, GameObject hitObject)
        {
            if (weapon == null || !weapon.EnableJuiceEffects) return;

            // 1. Slow-Motion Hit Stop trên máy người bắn
            if (weapon.EnableKillSlowMo)
            {
                if (GameModeHelper.IsOffline || !IsSpawned || IsOwner)
                {
                    Hellfire.Core.TimeDilationManager.TriggerSlowMo(weapon.KillSlowMoScale, weapon.KillSlowMoDuration);
                }
                else
                {
                    TriggerKillSlowMoClientRpc(weapon.KillSlowMoScale, weapon.KillSlowMoDuration);
                }
            }

            // 2. Lực văng quái vật (Death Impulse)
            if (weapon.EnemyDeathImpulse > 0.01f && hitObject != null)
            {
                var enemyFsm = hitObject.GetComponentInParent<Hellfire.AI.EnemyStateMachine>();
                if (enemyFsm != null)
                {
                    enemyFsm.ApplyDeathImpulse(shootDir, weapon.EnemyDeathImpulse);
                }
            }
        }

        [ClientRpc]
        private void TriggerKillSlowMoClientRpc(float scale, float duration)
        {
            if (IsOwner)
            {
                Hellfire.Core.TimeDilationManager.TriggerSlowMo(scale, duration);
            }
        }

        private static Transform FindEjectionSocket(Transform root)
        {
            if (root == null) return null;
            if (root.name.Equals("EjectionPort", System.StringComparison.OrdinalIgnoreCase) ||
                root.name.Equals("ShellEject", System.StringComparison.OrdinalIgnoreCase) ||
                root.name.Equals("Socket_Shell", System.StringComparison.OrdinalIgnoreCase) ||
                root.name.Equals("Eject", System.StringComparison.OrdinalIgnoreCase))
            {
                return root;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindEjectionSocket(root.GetChild(i));
                if (found != null) return found;
            }
            return null;
        }



        [ClientRpc]

        private void SpawnImpactEffectClientRpc(Vector3 hitPoint, Vector3 hitNormal, bool isFlesh)

        {

            SpawnImpactEffectInternal(hitPoint, hitNormal, isFlesh);

        }



        private static Material GetOrCreateFxMaterial()

        {

            if (_cachedFxMaterial == null)

            {

                var s = Shader.Find("Universal Render Pipeline/Unlit");

                if (s == null) s = Shader.Find("Sprites/Default");

                if (s != null)

                {

                    _cachedFxMaterial = new Material(s);

                    _cachedFxMaterial.color = new Color(1f, 0.9f, 0.4f, 1f);

                }

            }

            return _cachedFxMaterial;

        }



        private void NotifyWeaponUI()

        {

            if (_currentWeapon != null)

            {

                string displayName = _currentWeapon.WeaponName;

                int lvl = GlobalUpgradeLevel;

                if (lvl > 0)

                {

                    displayName += $" +{lvl}";

                }



                OnWeaponChanged?.Invoke(displayName);

                OnWeaponSwitched?.Invoke(displayName);

                TriggerAmmoChanged();

            }

        }

    
        // ================= OOP WEAPON ARCHITECTURE EVENT HANDLERS =================

        private void HandleActiveWeaponAmmoChanged(int currentAmmo, int maxAmmo)
        {
            _currentAmmo = currentAmmo;
            if (CurrentRuntimeWeapon != null)
            {
                CurrentRuntimeWeapon.CurrentAmmo = currentAmmo;
                if (_activeWeapon != null)
                {
                    CurrentRuntimeWeapon.ReserveAmmo = _activeWeapon.ReserveAmmo;
                }
            }
            TriggerAmmoChanged();
        }

        private void HandleActiveWeaponReloadStarted()
        {
            _reloadTimer = EffectiveReloadTime;
            _isReloading = true;
            OnReloadStateChanged?.Invoke(true);
            NotifyRemoteReloadAudio(true);
        }

        private void HandleActiveWeaponReloadCompleted()
        {
            _isReloading = false;
            if (_activeWeapon != null)
            {
                _currentAmmo = _activeWeapon.CurrentAmmo;
                if (CurrentRuntimeWeapon != null)
                {
                    CurrentRuntimeWeapon.CurrentAmmo = _activeWeapon.CurrentAmmo;
                    CurrentRuntimeWeapon.ReserveAmmo = _activeWeapon.ReserveAmmo;
                }
            }
            OnReloadStateChanged?.Invoke(false);
            TriggerAmmoChanged();
            if (IsSpawned && IsServer && IsOwner) PublishAmmo(_currentWeaponIndex, _lastServerShot);
        }

        public void ApplyRecoilKick(WeaponData data, Vector3 shootDirection)
        {
            float recoilFactor = Mathf.Clamp(1.0f - GlobalRecoilReduction, 0.30f, 1.0f);

            // 1. Độ giật súng trên tay (ViewModel Kickback)
            float kickForce = (data != null && data.KickbackForce > 0.001f ? data.KickbackForce : 0.04f) * recoilFactor;
            float kickAngle = (data != null && data.KickbackAngle > 0.001f ? data.KickbackAngle : 2.5f) * recoilFactor;

            _recoilOffset += new Vector3(0f, 0.005f * recoilFactor, -kickForce);
            _recoilOffset.y = Mathf.Clamp(_recoilOffset.y, -0.05f, 0.08f);
            _recoilOffset.z = Mathf.Clamp(_recoilOffset.z, -0.25f, 0.05f);

            _recoilRotation += new Vector3(-kickAngle, UnityEngine.Random.Range(-0.8f, 0.8f) * recoilFactor, UnityEngine.Random.Range(-1f, 1f) * recoilFactor);
            _recoilRotation.x = Mathf.Clamp(_recoilRotation.x, -25f, 10f);
            _recoilRotation.y = Mathf.Clamp(_recoilRotation.y, -10f, 10f);
            _recoilRotation.z = Mathf.Clamp(_recoilRotation.z, -12f, 12f);

            // 2. Độ giật Camera hất lên (Camera Kick)
            if (_playerMovement != null && data != null)
            {
                float pitchKick = data.CameraRecoilPitch * recoilFactor;
                float yawKick = UnityEngine.Random.Range(-data.CameraRecoilYaw, data.CameraRecoilYaw) * recoilFactor;
                _playerMovement.AddCameraRecoil(pitchKick, yawKick);

                // 3. Lực đẩy giật lùi nhân vật (Player Pushback) - tách riêng qua cờ _enableFirePushback
                if (_enableFirePushback && data.EnableJuiceEffects && data.PlayerPushbackForce > 0.01f)
                {
                    float pushbackForce = data.PlayerPushbackForce * recoilFactor;
                    _playerMovement.AddPushback(-shootDirection * pushbackForce);
                }
            }
        }

        public void OnWeaponHitTarget(RaycastHit hit, Vector3 shootDir, WeaponData data)
        {
            bool isEnemy = hit.collider.CompareTag("Enemy") ||
                           hit.collider.GetComponentInParent<EnemyStateMachine>() != null ||
                           hit.collider.GetComponentInParent<Health>() != null;

            if (isEnemy)
            {
                var hitbox = hit.collider.GetComponent<HitboxIdentifier>();
                bool isHead = hitbox != null && hitbox.Type == HitboxType.Head;
                OnHitTargetConfirmed?.Invoke(isHead);
            }
        }

#pragma warning disable CS0067
        public event Action OnWeaponFired;
        public event Action OnKillConfirmed;
#pragma warning restore CS0067

        public float ActiveReloadDuration => EffectiveReloadTime;
        public bool IsAimingDownSights { get => _isAiming; set => _isAiming = value; }
        internal AudioSource PresentationAudioSource => _audioSource;

        [ClientRpc]
        public void NotifyKillConfirmedClientRpc()
        {
            if (IsOwner)
            {
                OnKillConfirmed?.Invoke();
            }
        }
    }
}
