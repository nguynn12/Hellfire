// Script: WeaponController.cs
// Mục đích: Quản lý toàn bộ vũ khí súng tầm xa (Ranged Guns), bắn Hitscan, nạp đạn vô hạn không giới hạn số lần.
//           Hỗ trợ Nâng Cấp Vũ Khí Toàn Cục (Global Weapon Stats & Modifiers) — giữ nguyên và áp dụng cho TẤT CẢ vũ khí khi đổi súng.
// Môi trường thực thi: Cả hai (Client dự đoán & phát hiệu ứng, Server xác thực & trừ máu).

using System;
using System.Collections.Generic;
using Hellfire.Dungeon;
using Hellfire.Networking;
using Hellfire.Player;
using Hellfire.Presentation;
using Hellfire.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Hellfire.Combat
{
    [DisallowMultipleComponent]
    public class WeaponController : NetworkBehaviour
    {
        private const float AimedSpreadMultiplier = 0.5f;

        [Header("Weapon Configuration")]
        [SerializeField] private WeaponData _currentWeapon;
        [SerializeField] private List<WeaponData> _availableWeapons = new List<WeaponData>();

        [Header("References")]
        [SerializeField] private Camera _playerCamera;
        [SerializeField] private Transform _weaponMuzzlePoint;
        private WeaponViewmodelPresenter _viewmodelPresenter;
        [SerializeField] private Health _playerHealth;
        [SerializeField] private AudioSource _audioSource;

        [Header("Visual Effects (Cosmetic)")]
        [SerializeField] private float _tracerDuration = 0.05f;

        [Header("Anti-Cheat / Validation (Mục 2.1.1)")]
        [Tooltip("Khoảng cách tối đa cho phép giữa vị trí bắn từ client và vị trí người chơi trên server (m)")]
        [SerializeField] private float _maxAllowedShootOriginDistance = 3.0f;

        // ================= GLOBAL WEAPON STATS (SERVER-AUTHORITATIVE) =================
        // Áp dụng cho TOÀN BỘ vũ khí của người chơi. Khi đổi súng vẫn giữ nguyên toàn bộ nâng cấp!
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

        public NetworkVariable<int> GlobalUpgradeLevelNet { get; } = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server
        );

        // Danh sách Modifier toàn cục (gắn ngọc/phụ kiện có hiệu lực trên mọi khẩu súng)
        private readonly List<IWeaponModifier> _globalModifiers = new List<IWeaponModifier>();

        // Runtime states
        private readonly List<RuntimeWeapon> _runtimeWeapons = new List<RuntimeWeapon>();
        private readonly Dictionary<WeaponData, int> _magazineByWeapon = new Dictionary<WeaponData, int>();
        private int _currentAmmo;
        private float _nextFireTime;
        private bool _isReloading;
        private bool _requireFireRelease;
        private float _reloadTimer;
        private float _activeReloadDuration;
        private int _currentWeaponIndex = 0;

        private PlayerBuffManager _buffManager;
        private CharacterAnimationPresentation _bodyAnimation;
        private PlayerWorldPresentation _worldPresentation;

        // Events for UI HUD
        public event Action<int, int> OnAmmoChanged;              // currentAmmo, magSize
        public event Action<string> OnWeaponChanged;               // weaponName
        public event Action<bool> OnReloadStateChanged;           // isReloading
        public event Action<bool> OnHitTargetConfirmed;           // isHeadshot
        public event Action<int> OnWeaponUpgraded;                 // newLevel
        public event Action OnKillConfirmed;                      // Kill confirmation (Mục 16.7)
        public event Action OnWeaponFired;                        // Đợt 1: Kích hoạt hiệu ứng giật súng (Recoil)

        public WeaponData CurrentWeaponData => CurrentRuntimeWeapon != null ? CurrentRuntimeWeapon.BaseData : _currentWeapon;
        public RuntimeWeapon CurrentRuntimeWeapon => (_runtimeWeapons != null && _currentWeaponIndex >= 0 && _currentWeaponIndex < _runtimeWeapons.Count) ? _runtimeWeapons[_currentWeaponIndex] : null;
        public IReadOnlyList<RuntimeWeapon> RuntimeWeapons => _runtimeWeapons;
        public IReadOnlyList<WeaponData> AvailableWeapons => _availableWeapons;
        public IReadOnlyList<IWeaponModifier> GlobalModifiers => _globalModifiers;

        public int CurrentAmmo => _currentAmmo;
        public readonly NetworkVariable<float> ReloadSpeedBonus = new();
        public readonly NetworkVariable<float> AccuracyBonus = new();
        public readonly NetworkVariable<float> MagazineBonus = new();
        public readonly NetworkVariable<float> RecoilBonus = new();
        public int CurrentMagSize => MagazineSize(_currentWeapon);

        private int MagazineSize(WeaponData weapon) => weapon ? Mathf.RoundToInt(weapon.MagSize * (1f + MagazineBonus.Value)) : 0;

        public bool IsReloading => _isReloading;
        // Gameplay owns the sole reload clock. Cosmetic presenters only sample this progress.
        public float ActiveReloadDuration => _activeReloadDuration;
        public float ReloadProgress => _isReloading && _activeReloadDuration > 0f
            ? Mathf.Clamp01(1f - _reloadTimer / _activeReloadDuration) : 0f;
        public int GlobalUpgradeLevel => GlobalUpgradeLevelNet.Value;
        public bool IsAimingDownSights { get; set; }
        internal AudioSource PresentationAudioSource => _audioSource;

        private void Awake()
        {
            AutoResolveReferences();
            _bodyAnimation = GetComponent<CharacterAnimationPresentation>();
            _worldPresentation = GetComponent<PlayerWorldPresentation>();
        }

        private void AutoResolveReferences()
        {
            if (_playerCamera == null) _playerCamera = GetComponentInChildren<Camera>(true);
            if (_playerHealth == null) _playerHealth = GetComponent<Health>();
            if (_audioSource == null)
            {
                _audioSource = GetComponent<AudioSource>();
                if (_audioSource == null) _audioSource = gameObject.AddComponent<AudioSource>();
                _audioSource.spatialBlend = 0f;
            }

            _viewmodelPresenter = GetComponentInChildren<WeaponViewmodelPresenter>(true);
            if (_weaponMuzzlePoint == null)
            {
                var viewmodel = transform.Find("CameraPivot/PlayerCamera/WeaponViewmodel/GunMesh");
                if (viewmodel != null) _weaponMuzzlePoint = viewmodel;
            }

            if (_buffManager == null) _buffManager = GetComponent<PlayerBuffManager>();
        }

        public override void OnNetworkSpawn()
        {
            AutoResolveReferences();

            // Khởi tạo danh sách RuntimeWeapon từ danh sách ScriptableObject tĩnh
            _runtimeWeapons.Clear();
            _magazineByWeapon.Clear();
            for (int i = 0; i < _availableWeapons.Count; i++)
            {
                var data = _availableWeapons[i];
                // Preserve the same slot index in the catalog and the runtime list.
                _runtimeWeapons.Add(data != null ? new RuntimeWeapon(data) : null);
            }

            _currentWeaponIndex = _availableWeapons.IndexOf(_currentWeapon);
            if (_currentWeaponIndex < 0)
            {
                _currentWeaponIndex = _availableWeapons.FindIndex(weapon => weapon != null);
                _currentWeapon = _currentWeaponIndex >= 0 ? _availableWeapons[_currentWeaponIndex] : null;
            }
            _currentAmmo = _currentWeapon != null ? CurrentMagSize : 0;
            _nextFireTime = 0f;
            _requireFireRelease = false;
            IsAimingDownSights = false;

            GlobalUpgradeLevelNet.OnValueChanged += HandleGlobalUpgradeLevelChanged;

            if (IsOwner)
            {
                CombatEffects.WarmPool();
                NotifyWeaponUI();
            }
        }

        public override void OnNetworkDespawn()
        {
            if (_isReloading) CancelReload();
            GlobalUpgradeLevelNet.OnValueChanged -= HandleGlobalUpgradeLevelChanged;
        }

        private void OnDisable()
        {
            if (_isReloading) CancelReload();
        }

        private void HandleGlobalUpgradeLevelChanged(int prevVal, int newVal)
        {
            if (IsOwner)
            {
                NotifyWeaponUI();
                OnWeaponUpgraded?.Invoke(newVal);
            }
        }

        private void Update()
        {
            if (!GameModeHelper.CanLocalControl(this)) return;

            // Nếu người chơi đang gục hoặc chết -> Không cho phép bắn / nạp đạn
            if (_playerHealth != null && (_playerHealth.IsDowned.Value || _playerHealth.IsDead.Value))
            {
                if (_isReloading) CancelReload();
                return;
            }

            // Trong Generating, Lobby, GameOver, Victory: Không cho phép bắn / nạp đạn (Mục 15.1)
            if (GameManager.Instance != null && !GameManager.Instance.CanPlayerMove())
            {
                if (_isReloading) CancelReload();
                return;
            }

            if (GameplayHUD.BlocksGameplayInputThisFrame)
            {
                _requireFireRelease = Mouse.current?.leftButton.isPressed == true;
                // Existing reloads keep their gameplay clock while an overlay owns input.
                HandleReloading(allowInput: false);
                return;
            }

            HandleWeaponSwitching();
            HandleReloading(allowInput: true);
            HandleAttackInput();
        }

        private void HandleWeaponSwitching()
        {
            if (_availableWeapons == null || _availableWeapons.Count <= 1 || _isReloading) return;
            if (Keyboard.current == null) return;

            if (Keyboard.current.digit1Key.wasPressedThisFrame && _availableWeapons.Count > 0) SwitchWeapon(0);
            else if (Keyboard.current.digit2Key.wasPressedThisFrame && _availableWeapons.Count > 1) SwitchWeapon(1);
            else if (Keyboard.current.digit3Key.wasPressedThisFrame && _availableWeapons.Count > 2) SwitchWeapon(2);
            else if (Keyboard.current.digit4Key.wasPressedThisFrame && _availableWeapons.Count > 3) SwitchWeapon(3);
        }

        internal static void AlignOperatorModel(GameObject instance, string id)
        {
            if ((id == "shotgun" || id == "smg") && instance.transform.Find("Model_Mesh") is Transform model)
                model.localRotation = Quaternion.Euler(0, id == "smg" ? 90 : 0, 0);
        }

        internal void ApplyExpeditionKit(WeaponData primary, WeaponData secondary)
        {
            if (!primary || !secondary) return;
            CancelReload();
            _magazineByWeapon.Clear();
            _availableWeapons.Clear();
            _availableWeapons.Add(primary);
            _availableWeapons.Add(secondary);
            _runtimeWeapons.Clear();
            _runtimeWeapons.Add(new RuntimeWeapon(primary));
            _runtimeWeapons.Add(new RuntimeWeapon(secondary));
            _currentWeaponIndex = 0;
            _currentWeapon = primary;
            _currentAmmo = MagazineSize(primary);
            _requireFireRelease = true;
            if (IsOwner) NotifyWeaponUI();
        }

        public void SwitchWeapon(int index)
        {
            if (index < 0 || index >= _availableWeapons.Count || _availableWeapons[index] == null) return;
            if (index == _currentWeaponIndex && _currentWeapon == _availableWeapons[index]) return;

            if (_isReloading) CancelReload();
            if (_currentWeapon != null)
                _magazineByWeapon[_currentWeapon] = _currentAmmo;
            _currentWeaponIndex = index;
            _currentWeapon = _availableWeapons[index];
            _currentAmmo = _magazineByWeapon.TryGetValue(_currentWeapon, out int rounds)
                ? rounds : CurrentMagSize;
            _isReloading = false;
            _nextFireTime = Time.time + 0.15f;

            NotifyWeaponUI();
            Debug.Log($"[WeaponController] Đã đổi sang vũ khí: {_currentWeapon.WeaponName} (Kế thừa Nâng cấp Level {GlobalUpgradeLevelNet.Value})");
        }

        public bool HasWeapon(WeaponData weapon)
        {
            return weapon != null && _availableWeapons.Contains(weapon);
        }

        public void AddAvailableWeapon(WeaponData weapon)
        {
            if (weapon != null && !_availableWeapons.Contains(weapon))
            {
                _availableWeapons.Add(weapon);
                _runtimeWeapons.Add(new RuntimeWeapon(weapon));
            }
        }

        public void AddOrSwitchWeapon(WeaponData weapon)
        {
            if (weapon == null) return;
            int index = _availableWeapons.IndexOf(weapon);
            if (index == -1)
            {
                _availableWeapons.Add(weapon);
                _runtimeWeapons.Add(new RuntimeWeapon(weapon));
                index = _availableWeapons.Count - 1;
            }

            SwitchWeapon(index);

            // Đồng bộ về Client sở hữu nếu Server gọi
            if (IsServer && !IsOwner && !GameModeHelper.IsOffline)
            {
                SwitchWeaponClientRpc(index);
            }
        }

        [ClientRpc]
        private void SwitchWeaponClientRpc(int index)
        {
            if (IsOwner)
            {
                SwitchWeapon(index);
            }
        }

        // ================= NẠP ĐẠN LIÊN TỤC KHÔNG GIỚI HẠN (INFINITE RELOAD) =================

        private void HandleReloading(bool allowInput)
        {
            // Bấm R để nạp đạn bất cứ khi nào đạn chưa đầy băng
            if (allowInput && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && !_isReloading && _currentWeapon != null)
            {
                if (_currentAmmo < CurrentMagSize)
                {
                    StartReload();
                }
            }

            if (_isReloading)
            {
                _reloadTimer -= Time.deltaTime;
                if (_reloadTimer <= 0f)
                {
                    CompleteReload();
                }
            }
        }

        private void StartReload()
        {
            _isReloading = true;
            _activeReloadDuration = _currentWeapon.ReloadTime / (1f + ReloadSpeedBonus.Value);
            _reloadTimer = _activeReloadDuration;
            OnReloadStateChanged?.Invoke(true);
        }

        private void CompleteReload()
        {
            _isReloading = false;
            if (_currentWeapon != null)
            {
                _currentAmmo = CurrentMagSize; // Luôn nạp đầy băng, đạn dự trữ là vô hạn!
            }
            OnReloadStateChanged?.Invoke(false);
            OnAmmoChanged?.Invoke(_currentAmmo, _currentWeapon != null ? CurrentMagSize : 0);
        }

        public void CancelReload()
        {
            if (!_isReloading) return;
            _isReloading = false;
            OnReloadStateChanged?.Invoke(false);
        }

        // ================= BẮN SÚNG TẦM XA (RANGED HITSCAN) =================

        private void HandleAttackInput()
        {
            if (_requireFireRelease)
            {
                if (Mouse.current?.leftButton.isPressed == true) return;
                _requireFireRelease = false;
            }

            if (_currentWeapon == null || _playerCamera == null) return;

            bool triggerPressed = false;
            if (Mouse.current != null)
            {
                triggerPressed = _currentWeapon.IsAutomatic
                    ? Mouse.current.leftButton.isPressed
                    : Mouse.current.leftButton.wasPressedThisFrame;
            }

            if (!triggerPressed) return;
            if (Time.time < _nextFireTime) return;
            if (_isReloading) return;

            // Nếu hết đạn trong băng: tự động nạp đạn vô hạn
            if (_currentAmmo <= 0)
            {
                if (_audioSource != null && _currentWeapon.EmptySound != null)
                {
                    _audioSource.PlayOneShot(_currentWeapon.EmptySound);
                }
                StartReload();
                _nextFireTime = Time.time + 0.3f;
                return;
            }

            ExecuteRangedFire();
        }

        private void ExecuteRangedFire()
        {
            _currentAmmo = Mathf.Max(0, _currentAmmo - 1);
            OnAmmoChanged?.Invoke(_currentAmmo, CurrentMagSize);

            // Tính toán tốc độ ra đòn kết hợp hệ số tốc bắn toàn cục
            float finalAps = _currentWeapon.AttackRateAPS * GlobalAttackSpeedMultiplierNet.Value;
            _nextFireTime = Time.time + (1.0f / Mathf.Max(0.1f, finalAps));
            OnWeaponFired?.Invoke();

            Vector3 cameraPos = _playerCamera.transform.position;
            Vector3 cameraForward = _playerCamera.transform.forward;
            bool shotAimed = IsAimingDownSights;
            int seed = UnityEngine.Random.Range(0, 100000);

#if HELLFIRE_PHASE1_SMOKE
            if (Environment.GetEnvironmentVariable("HF_GUNPLAY_SHOT_TRACE") == "1")
            {
                float effectiveSpread = GetShotSpread(_currentWeapon, shotAimed);
                for (int i = 0; i < _currentWeapon.PelletCount; i++)
                {
                    Vector3 direction = CalculateSpreadDirection(cameraForward, effectiveSpread, seed + i);
                    TraceShot("predict", seed, i, shotAimed, effectiveSpread, cameraPos, direction);
                }
            }
#endif

            // Gửi ServerRpc yêu cầu Server xác thực độc lập hoặc chạy cục bộ khi Offline
            if (GameModeHelper.IsOffline)
            {
                ExecuteHitscanFireLogic(cameraPos, cameraForward, seed, _currentWeaponIndex, shotAimed);
            }
            else
            {
                FireServerRpc(cameraPos, cameraForward, seed, _currentWeaponIndex, shotAimed);
            }

            // Khi đạn hiện tại về 0: Tự động bắt đầu nạp đạn ngay lập tức
            if (_currentAmmo <= 0)
            {
                StartReload();
            }
        }

        [ServerRpc]
        private void FireServerRpc(Vector3 clientOrigin, Vector3 baseDirection, int seed, int weaponIndex, bool shotAimed)
        {
            if (!IsSpawned || !IsServer) return;
            ExecuteHitscanFireLogic(clientOrigin, baseDirection, seed, weaponIndex, shotAimed);
        }

        [ClientRpc(Delivery = RpcDelivery.Unreliable)]
        private void PlayBodyFireClientRpc(byte slot)
        {
            if (IsOwner) return;
            if (_worldPresentation != null && _worldPresentation.HasRig)
                _worldPresentation.PlayAcceptedShot(slot);
            else
                _bodyAnimation?.PlayAttack();
        }

        public void ExecuteHitscanFireLogic(Vector3 clientOrigin, Vector3 baseDirection, int seed, int weaponIndex,
            bool shotAimed = false)
        {
            RuntimeWeapon rw = GetRuntimeWeaponByIndex(weaponIndex);
            if (rw == null) return;

            WeaponData weaponToUse = rw.BaseData;

            if (_playerHealth != null && (_playerHealth.IsDowned.Value || _playerHealth.IsDead.Value))
            {
                return;
            }

            if (GameManager.Instance != null && !GameManager.Instance.CanPlayerMove())
            {
                return;
            }

            // Kiểm tra tính hợp lệ của clientOrigin so với vị trí người chơi trên Server (Mục 2.1.1 điểm 4)
            if (Vector3.Distance(clientOrigin, transform.position) > _maxAllowedShootOriginDistance)
            {
                Debug.LogWarning($"[WeaponController] Phát hiện phát bắn không hợp lệ từ Client {OwnerClientId}: origin cách vị trí server {Vector3.Distance(clientOrigin, transform.position):F2}m > {_maxAllowedShootOriginDistance}m. Bỏ qua phát bắn.");
                return;
            }

            if (IsServer && IsSpawned && ((_worldPresentation != null && _worldPresentation.HasRig) ||
                (_bodyAnimation != null && _bodyAnimation.HasBoundRig)))
                PlayBodyFireClientRpc(PlayerWorldPresentation.WeaponSlot(weaponToUse.WeaponId));

            // Tính sát thương kết hợp Nâng Cấp Toàn Cục và Bùa Cuồng Nộ nếu có
            float armorPen = weaponToUse.ArmorPenetration + GlobalArmorPenetrationNet.Value;
            int pellets = weaponToUse.PelletCount;
            float range = weaponToUse.Range;
            float effectiveSpread = GetShotSpread(weaponToUse, shotAimed);

            Vector3 tracerEnd = clientOrigin + baseDirection * range;
            int impactBudget = pellets > 1 ? 2 : 1;
            for (int i = 0; i < pellets; i++)
            {
                Vector3 shootDir = CalculateSpreadDirection(baseDirection, effectiveSpread, seed + i);
                bool didHit = Physics.Raycast(clientOrigin, shootDir, out var hit, range,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (i == 0)
                    tracerEnd = didHit ? hit.point : clientOrigin + shootDir * range;
#if HELLFIRE_PHASE1_SMOKE
                if (Environment.GetEnvironmentVariable("HF_GUNPLAY_SHOT_TRACE") == "1")
                    TraceShot("authority", seed, i, shotAimed, effectiveSpread, clientOrigin, shootDir);
#endif
                if (didHit)
                {
                    // 1. Kiểm tra Friendly Fire (đồng đội)
                    if (hit.collider.CompareTag("Player") || hit.collider.GetComponentInParent<PlayerMovement>() != null)
                    {
                        var hitHealth = hit.collider.GetComponentInParent<Health>();
                        if (hitHealth != null && hitHealth.NetworkObjectId != NetworkObjectId)
                        {
                            PublishImpact(hit, CombatSurface.Kind.Flesh, ref impactBudget);
                            continue;
                        }
                    }

                    // 2. Tính sát thương (kết hợp Global Stats và Modifier toàn cục)
                    float attackDamage = rw.CalculateAttackDamage(
                        GlobalDamageMultiplierNet.Value * (TryGetComponent<PlayerIdentity>(out var operatorIdentity) && operatorIdentity.Enraged ? 1.4f : 1f),
                        GlobalAttackSpeedMultiplierNet.Value,
                        GlobalArmorPenetrationNet.Value,
                        GlobalCritChanceBonusNet.Value,
                        GlobalCritMultiplierBonusNet.Value,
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
                        var payload = new DamagePayload(attackDamage, armorPen, hitbox.Type, OwnerClientId);
#if HELLFIRE_PHASE1_SMOKE
                        var audit = DamageApplicationSmoke.Begin(hitbox.Damageable as Health, OwnerClientId,
                            seed, i, weaponToUse.WeaponId);
#endif
                        hitbox.ForwardDamage(payload);

                        rw.NotifyHit(payload, hitbox.Damageable, _globalModifiers);
#if HELLFIRE_PHASE1_SMOKE
                        audit?.Record();
#endif

                        if (GameModeHelper.IsOffline) OnHitTargetConfirmed?.Invoke(hitbox.Type == HitboxType.Head);
                        else NotifyHitConfirmClientRpc(hitbox.Type == HitboxType.Head);
                        PublishImpact(hit, CombatSurface.Kind.Flesh, ref impactBudget);
                    }
                    else
                    {
                        var damageable = hit.collider.GetComponentInParent<IDamageable>();
                        if (damageable != null && !damageable.IsPlayerTarget)
                        {
                            var payload = new DamagePayload(attackDamage, armorPen, HitboxType.Torso, OwnerClientId);
#if HELLFIRE_PHASE1_SMOKE
                            var audit = DamageApplicationSmoke.Begin(damageable as Health, OwnerClientId,
                                seed, i, weaponToUse.WeaponId);
#endif
                            damageable.TakeDamage(payload);

                            rw.NotifyHit(payload, damageable, _globalModifiers);
#if HELLFIRE_PHASE1_SMOKE
                            audit?.Record();
#endif

                            if (GameModeHelper.IsOffline) OnHitTargetConfirmed?.Invoke(false);
                            else NotifyHitConfirmClientRpc(false);
                            PublishImpact(hit, CombatSurface.Kind.Flesh, ref impactBudget);
                        }
                        else
                        {
                            PublishImpact(hit, CombatSurface.Resolve(hit.collider), ref impactBudget);
                        }
                    }
                }
            }

            byte slot = PlayerWorldPresentation.WeaponSlot(weaponToUse.WeaponId);
            if (GameModeHelper.IsOffline) ShowAcceptedTracer(slot, clientOrigin, baseDirection, tracerEnd);
            else AcceptedTracerClientRpc(slot, clientOrigin, baseDirection, tracerEnd);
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
        /// </summary>
        public void ApplyGlobalWeaponUpgradeServer(
            float bonusDamagePercent = 0.15f,
            float bonusApsPercent = 0.10f,
            float bonusArmorPen = 5f,
            float bonusCritChance = 0.05f,
            float bonusCritMultiplier = 0.2f
        )
        {
            if (!GameModeHelper.IsServerOrOffline)
            {
                Debug.LogWarning("[WeaponController] Chỉ Server mới có quyền nâng cấp vũ khí!");
                return;
            }

            GlobalDamageMultiplierNet.Value += bonusDamagePercent;
            GlobalAttackSpeedMultiplierNet.Value += bonusApsPercent;
            GlobalArmorPenetrationNet.Value += bonusArmorPen;
            GlobalCritChanceBonusNet.Value = Mathf.Clamp01(GlobalCritChanceBonusNet.Value + bonusCritChance);
            GlobalCritMultiplierBonusNet.Value += bonusCritMultiplier;
            GlobalUpgradeLevelNet.Value += 1;

            Debug.Log($"[WeaponController] Client {OwnerClientId} nâng cấp Vũ khí Toàn Cục lên Level {GlobalUpgradeLevelNet.Value} " +
                      $"(Dame: +{Mathf.RoundToInt(bonusDamagePercent * 100)}%, APS: +{Mathf.RoundToInt(bonusApsPercent * 100)}%, Pen: +{bonusArmorPen})");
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

        private float GetShotSpread(WeaponData weapon, bool shotAimed) =>
            weapon.Spread * (shotAimed ? AimedSpreadMultiplier : 1f) / (1f + AccuracyBonus.Value);

        private static Vector3 CalculateSpreadDirection(Vector3 baseDirection, float spread, int seed)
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

        [ClientRpc(Delivery = RpcDelivery.Unreliable)]
        private void AcceptedTracerClientRpc(byte slot, Vector3 origin, Vector3 direction, Vector3 end)
        {
            if (IsOwner) ShowAcceptedTracer(slot, origin, direction, end);
        }

        private void ShowAcceptedTracer(byte slot, Vector3 origin, Vector3 direction, Vector3 end)
        {
            Vector3 start = origin + direction * .22f;
            if (_viewmodelPresenter == null && _weaponMuzzlePoint != null &&
                (_weaponMuzzlePoint.position - origin).sqrMagnitude < 2f)
                start = _weaponMuzzlePoint.position;
            if (_viewmodelPresenter != null && _viewmodelPresenter.TryGetMuzzle(slot, out var muzzle))
                start = muzzle;
            CombatEffects.DrawTracer(start, end, _tracerDuration, slot);
        }

#if HELLFIRE_PHASE1_SMOKE
        private static void TraceShot(string phase, int seed, int pellet, bool aimed, float spread,
            Vector3 origin, Vector3 direction)
        {
            Debug.Log(FormattableString.Invariant($"[SHOT_TRACE] {phase} seed={seed} pellet={pellet} aimed={(aimed ? 1 : 0)} spread={spread:F6} origin={origin.x:F6},{origin.y:F6},{origin.z:F6} dir={direction.x:F6},{direction.y:F6},{direction.z:F6}"));
        }
#endif

        [ClientRpc]
        private void NotifyHitConfirmClientRpc(bool isHeadshot)
        {
            if (IsOwner)
            {
                OnHitTargetConfirmed?.Invoke(isHeadshot);
            }
        }

        private void PublishImpact(RaycastHit hit, CombatSurface.Kind surface, ref int budget)
        {
            if (budget <= 0) return;
            budget--;
            if (GameModeHelper.IsOffline) CombatEffects.Impact(hit.point, hit.normal, surface);
            else SpawnImpactEffectClientRpc(hit.point, hit.normal, (byte)surface);
        }

        [ClientRpc]
        public void NotifyKillConfirmedClientRpc()
        {
            if (IsOwner)
            {
                OnKillConfirmed?.Invoke();
            }
        }

        [ClientRpc(Delivery = RpcDelivery.Unreliable)]
        private void SpawnImpactEffectClientRpc(Vector3 hitPoint, Vector3 hitNormal, byte surface) =>
            CombatEffects.Impact(hitPoint, hitNormal, (CombatSurface.Kind)surface);

        private void NotifyWeaponUI()
        {
            if (_currentWeapon != null)
            {
                string displayName = _currentWeapon.WeaponName;
                int lvl = GlobalUpgradeLevelNet.Value;
                if (lvl > 0)
                {
                    displayName += $" +{lvl}";
                }

                OnWeaponChanged?.Invoke(displayName);
                OnAmmoChanged?.Invoke(_currentAmmo, CurrentMagSize);
            }
        }
    }
}
