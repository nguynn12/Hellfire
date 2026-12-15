// Script: PlayerHUD.cs
// Mục đích: Điều khiển giao diện chính In-Game Combat HUD:
//          1. Cụm Đồng Đội (Top-Left framed portraits, mini health bars, and downed alert).
//          2. Cụm Sinh Tồn Bản Thân (Bottom-Left Vitals Hub: Chamfered panel, Dual-layer HP, Armor, Dash 360).
//          3. Cụm Vũ Khí & Đạn (Bottom-Right Weapon Hub: Chamfered panel, Silhouette, Ammo 46pt/22pt, Reload Bar).
//          4. Nút [TAB] mở giao diện thông số & Crosshair / Alerts.
// Môi trường thực thi: Client-only.

using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hellfire.UI
{
    [Serializable]
    public class TeammateHUDWidget
    {
        public GameObject root;
        public Image avatarImage;
        public Image healthRingRadial;
        public Image healthBarFill;
        public TextMeshProUGUI healthText;
        public TextMeshProUGUI nameText;
        public GameObject downedOverlay;
        public TextMeshProUGUI downedTimerText;

        public void SetActive(bool active)
        {
            if (root != null) root.SetActive(active);
        }

        public void SetAvatar(Sprite sprite)
        {
            if (avatarImage == null) return;
            avatarImage.sprite = sprite;
            avatarImage.enabled = sprite != null;
        }

        public void UpdateData(string name, float hp, float maxHp, bool isDowned, float downedTimeRemaining)
        {
            if (nameText != null && !string.IsNullOrEmpty(name) && nameText.text != name) nameText.text = name;

            float ratio = maxHp > 0f ? Mathf.Clamp01(hp / maxHp) : 0f;
            if (healthRingRadial != null)
            {
                healthRingRadial.fillAmount = ratio;
                healthRingRadial.color = isDowned ? new Color(0.55f, 0.58f, 0.62f) :
                    ratio > 0.5f ? new Color(46f / 255f, 204f / 255f, 113f / 255f) :
                    ratio >= 0.25f ? new Color(1f, 0.78f, 0.22f) : new Color(0.95f, 0.22f, 0.18f);
            }

            if (healthBarFill != null)
            {
                healthBarFill.fillAmount = ratio;
                healthBarFill.color = isDowned ? new Color(0.55f, 0.58f, 0.62f) :
                    ratio > 0.5f ? new Color(46f / 255f, 204f / 255f, 113f / 255f) :
                    ratio >= 0.25f ? new Color(1f, 0.78f, 0.22f) : new Color(0.95f, 0.22f, 0.18f);
            }

            if (healthText != null)
            {
                if (isDowned) healthText.SetText("DOWN");
                else healthText.SetText("{0}", Mathf.CeilToInt(hp));
            }

            if (downedOverlay != null)
            {
                downedOverlay.SetActive(isDowned);
            }

            if (downedTimerText != null && isDowned)
            {
                downedTimerText.SetText("{0}s", Mathf.CeilToInt(Mathf.Max(0f, downedTimeRemaining)));
            }
        }
    }

    [DisallowMultipleComponent]
    public class PlayerHUD : MonoBehaviour
    {
        [Header("Team Roster Hub (Cụm Đồng Đội - Top Left)")]
        [SerializeField] private RectTransform _teamRosterRoot;
        [SerializeField] private TeammateHUDWidget[] _teammateWidgets;

#if UNITY_EDITOR
        [Header("Debug Health Preview")]
        [SerializeField] private bool enableDebugHealthPreview = false;
        [SerializeField, Range(0f, 1f)] private float debugPlayerHealthRatio = 1f;
        [SerializeField] private float debugPlayerMaxHealth = 100f;
        [SerializeField, Range(0, 3)] private int debugTeammateCount = 0;
        [SerializeField, Range(0f, 1f)] private float debugTeammateHealthRatio = 1f;
        [SerializeField] private bool debugTeammateDowned = false;

        private bool _lastDebugPreviewState;
#endif

        [Header("HUD Scale")]
        [Range(0.75f, 1.5f)] public float hudScaleMultiplier = 1f;

        [Header("Vitals Hub (Góc dưới trái - Panel độc lập)")]
        [SerializeField] private RectTransform _vitalsHubRoot;
        [SerializeField] private Slider _healthGhostSlider;
        [SerializeField] private Slider _healthActualSlider;
        [SerializeField] private TextMeshProUGUI _healthText;
        [SerializeField] private Slider _armorSlider;
        [SerializeField] private TextMeshProUGUI _armorValueText;
        [SerializeField] private Image _armorIcon;
        [SerializeField] private TextMeshProUGUI _armorReductionText;
        [SerializeField] private Image _dashCooldownRadial;
        [SerializeField] private TextMeshProUGUI _dashCooldownText;

        [Header("Stamina Bar (Thanh thể lực)")]
        [SerializeField] private Image _staminaFillImage;
        [SerializeField] private TextMeshProUGUI _staminaText;
        [SerializeField] private Color _staminaNormalColor = Color.white;
        [SerializeField] private Color _staminaExhaustedColor = new Color(0.95f, 0.35f, 0.25f, 1f);
        private float _lastStaminaFill = -1f;
        private int _lastStaminaInt = int.MinValue;
        private int _lastMaxStaminaInt = int.MinValue;
        private bool _lastStaminaExhausted;
        private bool _hasStaminaInit;

        [Header("Swappable HUD Sprites")]
        [SerializeField] private Sprite healBarFrameSprite;
        [SerializeField] private Sprite healthFillSprite;
        [SerializeField] private Sprite shieldSprite;
        [SerializeField] private Sprite weaponsBarFrameSprite;
        [SerializeField] private Sprite slotActiveSprite;
        [SerializeField] private Sprite slotInactiveSprite;
        [SerializeField] private Image _healthFrameImage;
        [SerializeField] private Image _healthFillImage;
        [SerializeField] private Image _weaponsBarFrameImage;
        [SerializeField] private TextMeshProUGUI _weaponAmmoText;
        [SerializeField] private TextMeshProUGUI _slot1Label;
        [SerializeField] private TextMeshProUGUI _slot2Label;

        [Header("Slot Visual Tuning")]
        [SerializeField] private Color activeTextColor = Color.white;
        [SerializeField] private Color inactiveTextColor = new Color(0.58f, 0.63f, 0.72f, 0.8f);
        [SerializeField, Min(0.1f)] private float activeScale = 1.08f;
        [SerializeField, Min(0.1f)] private float inactiveScale = 1f;
        [SerializeField, Range(0, 1)] private int _activeWeaponSlot;

        [Header("Weapon Hub (Góc dưới phải - Panel độc lập)")]
        [SerializeField] private RectTransform _weaponHubRoot;
        [SerializeField] private Image _weaponSilhouetteIcon;
        [SerializeField] private Image _slot1Badge;
        [SerializeField] private Image _slot2Badge;
        [SerializeField] private TextMeshProUGUI _weaponNameText;
        [SerializeField] private TextMeshProUGUI _fireModeBadge;
        [SerializeField] private TextMeshProUGUI _magAmmoText;
        [SerializeField] private TextMeshProUGUI _slashSeparatorText;
        [SerializeField] private TextMeshProUGUI _reserveAmmoText;
        [SerializeField] private Slider _reloadProgressBar;
        private Color _defaultWeaponAmmoTint = Color.white;
        private bool _hasCachedWeaponAmmoTint;
        private bool _weaponSlot2Available;
        private int _lastWeaponAmmo = int.MinValue;
        private int _lastWeaponMagazine = int.MinValue;
        private int _lastWeaponReserve = int.MinValue;
        private bool _lastWeaponReloading;

        [Header("Center Reticle & Alerts")]
        [SerializeField] private RectTransform _crosshairRoot;
        [SerializeField] private Image _hitmarkerImage;
        [SerializeField] private CanvasGroup _hitmarkerCanvasGroup;
        [SerializeField] private TextMeshProUGUI _reloadAlertText;
        [SerializeField] private Image _lowHealthVignette;

        [Header("Interaction Prompt")]
        [SerializeField] private GameObject _interactPromptRoot;
        [SerializeField] private TextMeshProUGUI _interactPromptText;
        private bool _lastInteractPromptVisible;
        private string _lastInteractPromptText;

        public bool HasInteractPromptUI => _interactPromptText != null;

        [Header("Crystal Toast (Zero-GC)")]
        [SerializeField] private RectTransform _crystalToastRoot;
        [SerializeField] private CanvasGroup _crystalToastCanvasGroup;
        [SerializeField] private GameObject _crystalGreenGroup;
        [SerializeField] private TextMeshProUGUI _crystalGreenAmountText;
        [SerializeField] private GameObject _crystalRedGroup;
        [SerializeField] private TextMeshProUGUI _crystalRedAmountText;
        [SerializeField] private TextMeshProUGUI _crystalSourceText;
        [SerializeField] private AudioClip _crystalPickupSfx;

        private const float CrystalToastHoldSeconds = 2.5f;
        private const float CrystalToastFadeSeconds = 0.4f;
        private const float CrystalToastPopSeconds = 0.16f;
        private int _pendingGreenCrystals;
        private int _pendingRedCrystals;
        private float _toastHoldTimer;
        private float _toastFadeTimer;
        private float _toastPopTimer;
        private Hellfire.Player.CrystalRewardSource _activeToastSource;
        private AudioSource _crystalAudioSource;

        private const string SourceLabelChest = "• Mở Rương";
        private const string SourceLabelBossChest = "• Rương Boss";
        private const string SourceLabelBoss = "• Hạ Boss";

        public RectTransform TeamRosterRoot => _teamRosterRoot;
        public TeammateHUDWidget[] TeammateWidgets => _teammateWidgets;
        public event Action DebugHealthPreviewModeChanged;
        public bool IsDebugHealthPreviewActive
        {
            get
            {
#if UNITY_EDITOR
                return enableDebugHealthPreview;
#else
                return false;
#endif
            }
        }
        public RectTransform VitalsHubRoot => _vitalsHubRoot;
        public Slider HealthGhostSlider => _healthGhostSlider;
        public Slider HealthActualSlider => _healthActualSlider;
        public TextMeshProUGUI HealthText => _healthText;
        public Slider ArmorSlider => _armorSlider;
        public TextMeshProUGUI ArmorValueText => _armorValueText;
        public TextMeshProUGUI ArmorReductionText => _armorReductionText;
        public Image DashCooldownRadial => _dashCooldownRadial;
        public TextMeshProUGUI DashCooldownText => _dashCooldownText;

        public RectTransform WeaponHubRoot => _weaponHubRoot;
        public Image WeaponSilhouetteIcon => _weaponSilhouetteIcon;
        public TextMeshProUGUI WeaponNameText => _weaponNameText;
        public TextMeshProUGUI FireModeBadge => _fireModeBadge;
        public TextMeshProUGUI MagAmmoText => _magAmmoText;
        public TextMeshProUGUI SlashSeparatorText => _slashSeparatorText;
        public TextMeshProUGUI ReserveAmmoText => _reserveAmmoText;
        public Slider ReloadProgressBar => _reloadProgressBar;

        public RectTransform CrosshairRoot => _crosshairRoot;
        public Image HitmarkerImage => _hitmarkerImage;
        public CanvasGroup HitmarkerCanvasGroup => _hitmarkerCanvasGroup;
        public TextMeshProUGUI ReloadAlertText => _reloadAlertText;
        public Image LowHealthVignette => _lowHealthVignette;

        private void OnValidate()
        {
            _activeWeaponSlot = Mathf.Clamp(_activeWeaponSlot, 0, 1);
            hudScaleMultiplier = Mathf.Clamp(hudScaleMultiplier, 0.75f, 1.5f);
            ApplyHudScale();
            ApplySwappableSprites();
            ApplySlotVisuals();
#if UNITY_EDITOR
            if (enableDebugHealthPreview)
                ApplyDebugHealthPreview();

            if (_lastDebugPreviewState != enableDebugHealthPreview)
            {
                bool wasPreviewActive = _lastDebugPreviewState;
                _lastDebugPreviewState = enableDebugHealthPreview;
                if (wasPreviewActive && !enableDebugHealthPreview)
                    SetTeammatesActiveCount(0);
                DebugHealthPreviewModeChanged?.Invoke();
            }
#endif
        }

        private void ApplyHudScale()
        {
            Vector3 scale = Vector3.one * hudScaleMultiplier;
            if (_vitalsHubRoot != null) _vitalsHubRoot.localScale = scale;
            if (_weaponHubRoot != null) _weaponHubRoot.localScale = scale;
            if (_teamRosterRoot != null) _teamRosterRoot.localScale = scale;
        }

        private void ApplySwappableSprites()
        {
            if (_healthFrameImage != null && healBarFrameSprite != null) _healthFrameImage.sprite = healBarFrameSprite;
            if (_healthFillImage != null && healthFillSprite != null) _healthFillImage.sprite = healthFillSprite;
            if (_armorIcon != null && shieldSprite != null) _armorIcon.sprite = shieldSprite;
            if (_weaponsBarFrameImage != null && weaponsBarFrameSprite != null) _weaponsBarFrameImage.sprite = weaponsBarFrameSprite;
            if (_slot1Badge != null) _slot1Badge.sprite = _activeWeaponSlot == 0 ? slotActiveSprite : slotInactiveSprite;
            if (_slot2Badge != null) _slot2Badge.sprite = _activeWeaponSlot == 1 ? slotActiveSprite : slotInactiveSprite;
        }

        /// <summary>Sets the selected weapon slot. Slot 0 or 1 is always exclusively active.</summary>
        public void SetActiveWeaponSlot(int slotIndex)
        {
            int safeSlot = Mathf.Clamp(slotIndex, 0, 1);
            if (_activeWeaponSlot == safeSlot) return;
            _activeWeaponSlot = safeSlot;
            ApplySwappableSprites();
            ApplySlotVisuals();
        }

        private void ApplySlotVisuals()
        {
            bool firstActive = _activeWeaponSlot == 0;
            ApplySlotVisual(_slot1Badge, _slot1Label, firstActive, true);
            ApplySlotVisual(_slot2Badge, _slot2Label, !firstActive, _weaponSlot2Available);
        }

        private void ApplySlotVisual(Image badge, TextMeshProUGUI label, bool isActive, bool isAvailable)
        {
            if (badge != null)
            {
                badge.sprite = isActive ? slotActiveSprite : slotInactiveSprite;
                badge.color = new Color(1f, 1f, 1f, isAvailable ? 1f : 0.42f);
                badge.rectTransform.localScale = Vector3.one * (isActive ? activeScale : inactiveScale);
                badge.raycastTarget = false;
            }

            if (label != null)
            {
                label.fontStyle = isActive ? FontStyles.Bold : FontStyles.Normal;
                Color textColor = isActive ? activeTextColor : inactiveTextColor;
                if (!isAvailable) textColor.a *= 0.5f;
                label.color = textColor;
                label.rectTransform.localScale = Vector3.one * (isActive ? activeScale : inactiveScale);
                label.raycastTarget = false;
            }
        }

        /// <summary>Đánh dấu Slot 2 mờ khi người chơi chưa nhặt khẩu súng thứ hai.</summary>
        public void SetWeaponSlotAvailability(bool hasSlot2)
        {
            if (_weaponSlot2Available == hasSlot2) return;
            _weaponSlot2Available = hasSlot2;
            ApplySlotVisuals();
        }

        private Sprite _dashReadySprite;
        private Sprite _dashCooldownSprite;

        private void Awake()
        {
            if (_weaponAmmoText != null)
            {
                _defaultWeaponAmmoTint = _weaponAmmoText.color;
                _hasCachedWeaponAmmoTint = true;
            }
            else if (_magAmmoText != null)
            {
                _defaultWeaponAmmoTint = _magAmmoText.color;
                _hasCachedWeaponAmmoTint = true;
            }
            if (_weaponSilhouetteIcon != null)
                _weaponSilhouetteIcon.preserveAspect = true;
            ApplySlotVisuals();
            UpdateWeaponName("---");
            UpdateWeaponIcon(null);
            UpdateWeaponAmmoText(0, 0, false);

            // Mặc định ẩn toàn bộ cụm đồng đội khi vào phòng solo (chỉ kích hoạt khi có đồng đội thực tế)
            SetTeammatesActiveCount(0);

            _dashReadySprite = Resources.Load<Sprite>("GUI_Parts/Gui_parts/lil_roundframe_ready");
            _dashCooldownSprite = Resources.Load<Sprite>("GUI_Parts/Gui_parts/lil_roundframe");

            if (_crystalToastCanvasGroup != null)
            {
                _crystalToastCanvasGroup.alpha = 0f;
                _crystalToastCanvasGroup.interactable = false;
                _crystalToastCanvasGroup.blocksRaycasts = false;
            }
        }

        private void OnEnable()
        {
            Hellfire.Player.PlayerStats.OnLocalCrystalRewardReceived += HandleLocalCrystalRewardReceived;
        }

        private void OnDisable()
        {
            Hellfire.Player.PlayerStats.OnLocalCrystalRewardReceived -= HandleLocalCrystalRewardReceived;
        }

        private void Update()
        {
            UpdateCrystalToast(Time.unscaledDeltaTime);
        }

        private void HandleLocalCrystalRewardReceived(int greenAmount, int redAmount, Hellfire.Player.CrystalRewardSource source)
        {
            if (_crystalToastCanvasGroup == null) return;
            if (greenAmount <= 0 && redAmount <= 0) return;

            _pendingGreenCrystals += Mathf.Max(0, greenAmount);
            _pendingRedCrystals += Mathf.Max(0, redAmount);

            if (_crystalGreenGroup != null) _crystalGreenGroup.SetActive(_pendingGreenCrystals > 0);
            if (_crystalGreenAmountText != null && _pendingGreenCrystals > 0)
            {
                _crystalGreenAmountText.SetText("+{0}", _pendingGreenCrystals);
            }

            if (_crystalRedGroup != null) _crystalRedGroup.SetActive(_pendingRedCrystals > 0);
            if (_crystalRedAmountText != null && _pendingRedCrystals > 0)
            {
                _crystalRedAmountText.SetText("+{0}", _pendingRedCrystals);
            }

            // Ưu tiên giữ nhãn nguồn cao nhất khi đang cộng dồn (Boss > BossChest > Chest)
            if ((byte)source > (byte)_activeToastSource)
            {
                _activeToastSource = source;
            }

            if (_crystalSourceText != null)
            {
                string label = GetCrystalSourceLabel(_activeToastSource);
                bool hasLabel = !string.IsNullOrEmpty(label);
                if (_crystalSourceText.gameObject.activeSelf != hasLabel)
                {
                    _crystalSourceText.gameObject.SetActive(hasLabel);
                }
                if (hasLabel)
                {
                    _crystalSourceText.SetText(label);
                }
            }

            _toastHoldTimer = CrystalToastHoldSeconds;
            _toastFadeTimer = CrystalToastFadeSeconds;
            _toastPopTimer = CrystalToastPopSeconds;
            _crystalToastCanvasGroup.alpha = 1f;

            if (_crystalToastRoot != null)
            {
                _crystalToastRoot.localScale = new Vector3(1.12f, 1.12f, 1f);
            }

            if (_crystalPickupSfx != null)
            {
                if (_crystalAudioSource == null) _crystalAudioSource = GetComponentInParent<AudioSource>();
                if (_crystalAudioSource != null) _crystalAudioSource.PlayOneShot(_crystalPickupSfx, 0.85f);
            }
        }

        private void UpdateCrystalToast(float deltaTime)
        {
            if (_crystalToastCanvasGroup == null || _crystalToastCanvasGroup.alpha <= 0f) return;

            if (_toastPopTimer > 0f && _crystalToastRoot != null)
            {
                _toastPopTimer = Mathf.Max(0f, _toastPopTimer - deltaTime);
                float t = 1f - (_toastPopTimer / CrystalToastPopSeconds);
                float s = Mathf.Lerp(1.12f, 1f, t);
                _crystalToastRoot.localScale = new Vector3(s, s, 1f);
            }

            if (_toastHoldTimer > 0f)
            {
                _toastHoldTimer -= deltaTime;
                return;
            }

            _toastFadeTimer -= deltaTime;
            float alpha = CrystalToastFadeSeconds > 0f ? Mathf.Clamp01(_toastFadeTimer / CrystalToastFadeSeconds) : 0f;
            _crystalToastCanvasGroup.alpha = alpha;

            if (alpha <= 0f)
            {
                _pendingGreenCrystals = 0;
                _pendingRedCrystals = 0;
                _activeToastSource = Hellfire.Player.CrystalRewardSource.None;
            }
        }

        private static string GetCrystalSourceLabel(Hellfire.Player.CrystalRewardSource source)
        {
            switch (source)
            {
                case Hellfire.Player.CrystalRewardSource.Boss: return SourceLabelBoss;
                case Hellfire.Player.CrystalRewardSource.BossChest: return SourceLabelBossChest;
                case Hellfire.Player.CrystalRewardSource.Chest: return SourceLabelChest;
                default: return null;
            }
        }

        /// <summary>
        /// Cấu hình số lượng đồng đội hiển thị trên HUD (1-3 đồng đội).
        /// </summary>
        public void SetTeammatesActiveCount(int count)
        {
            int safeCount = Mathf.Clamp(count, 0, _teammateWidgets != null ? _teammateWidgets.Length : 0);
            if (_teamRosterRoot != null && safeCount > 0)
                _teamRosterRoot.gameObject.SetActive(true);

            if (_teammateWidgets != null)
            {
                for (int i = 0; i < _teammateWidgets.Length; i++)
                {
                    if (_teammateWidgets[i] != null)
                        _teammateWidgets[i].SetActive(i < safeCount);
                }
            }

            if (_teamRosterRoot != null && safeCount == 0)
                _teamRosterRoot.gameObject.SetActive(false);
        }

        /// <summary>
        /// Cập nhật dữ liệu cho 1 đồng đội theo index (0..2).
        /// </summary>
        public void UpdateTeammate(int index, string name, float hp, float maxHp, bool isDowned = false, float downedTimeRemaining = 0f)
        {
            if (_teammateWidgets != null && index >= 0 && index < _teammateWidgets.Length)
            {
                if (_teammateWidgets[index] != null)
                {
                    _teammateWidgets[index].SetActive(true);
                    _teammateWidgets[index].UpdateData(name, hp, maxHp, isDowned, downedTimeRemaining);
                }
            }
        }

        public void SetTeammateAvatar(int index, Sprite avatar)
        {
            if (_teammateWidgets != null && index >= 0 && index < _teammateWidgets.Length && _teammateWidgets[index] != null)
                _teammateWidgets[index].SetAvatar(avatar);
        }

#if UNITY_EDITOR
        private void ApplyDebugHealthPreview()
        {
            float maxHealth = Mathf.Max(1f, debugPlayerMaxHealth);
            float currentHealth = maxHealth * Mathf.Clamp01(debugPlayerHealthRatio);
            UpdateHealth(currentHealth, maxHealth);

            SetTeammatesActiveCount(debugTeammateCount);
            float teammateHealth = 100f * Mathf.Clamp01(debugTeammateHealthRatio);
            for (int i = 0; i < debugTeammateCount; i++)
                UpdateTeammate(i, $"P{i + 2}", teammateHealth, 100f, debugTeammateDowned,
                    debugTeammateDowned ? 60f : 0f);
        }
#endif

        /// <summary>
        /// Cập nhật thanh máu bản thân và text hiển thị.
        /// </summary>
        public void UpdateHealth(float currentHp, float maxHp)
        {
            float safeMax = Mathf.Max(1f, maxHp);
            UpdateHealthFill(currentHp, safeMax);
            if (_healthActualSlider != null)
            {
                _healthActualSlider.maxValue = safeMax;
                _healthActualSlider.value = Mathf.Clamp(currentHp, 0f, safeMax);
            }

            if (_healthText != null)
            {
                _healthText.SetText("{0} / {1}", Mathf.CeilToInt(currentHp), Mathf.CeilToInt(maxHp));
            }
        }

        public void UpdateHealthFill(float currentHp, float maxHp)
        {
            if (_healthFillImage != null)
            {
                _healthFillImage.fillAmount = maxHp > 0f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
            }
        }

        /// <summary>
        /// Cập nhật thanh thể lực và chữ số Zero-GC: chỉ ghi fillAmount khi đổi >= 0.001 và SetText khi đổi số nguyên.
        /// </summary>
        public void UpdateStamina(float current, float max, bool isExhausted = false)
        {
            float safeMax = Mathf.Max(1f, max);
            float safeCurrent = Mathf.Clamp(current, 0f, safeMax);
            float ratio = Mathf.Clamp01(safeCurrent / safeMax);

            if (_staminaFillImage != null)
            {
                if (!_hasStaminaInit || Mathf.Abs(_lastStaminaFill - ratio) >= 0.001f)
                {
                    _staminaFillImage.fillAmount = ratio;
                    _lastStaminaFill = ratio;
                }

                if (!_hasStaminaInit || _lastStaminaExhausted != isExhausted)
                {
                    _staminaFillImage.color = isExhausted ? _staminaExhaustedColor : _staminaNormalColor;
                    _lastStaminaExhausted = isExhausted;
                }
            }

            if (_staminaText != null)
            {
                int currentInt = Mathf.CeilToInt(safeCurrent);
                int maxInt = Mathf.CeilToInt(safeMax);
                if (!_hasStaminaInit || _lastStaminaInt != currentInt || _lastMaxStaminaInt != maxInt)
                {
                    _lastStaminaInt = currentInt;
                    _lastMaxStaminaInt = maxInt;
                    _staminaText.SetText("{0} / {1}", currentInt, maxInt);
                }
            }

            _hasStaminaInit = true;
        }

        public bool UpdateWeaponAmmoText(int currentAmmo, int magazineCapacity)
        {
            return UpdateWeaponAmmoText(currentAmmo, magazineCapacity, 0, false);
        }

        public bool UpdateWeaponAmmoText(int currentAmmo, int magazineCapacity, bool isReloading)
        {
            return UpdateWeaponAmmoText(currentAmmo, magazineCapacity, 0, isReloading);
        }

        public bool UpdateWeaponAmmoText(int currentAmmo, int magazineCapacity, int reserveAmmo, bool isReloading)
        {
            if (_weaponAmmoText == null && _magAmmoText == null && _reserveAmmoText == null) return false;

            bool ammoChanged = _lastWeaponAmmo != currentAmmo || _lastWeaponMagazine != magazineCapacity;
            bool reserveChanged = _lastWeaponReserve != reserveAmmo;
            bool reloadChanged = _lastWeaponReloading != isReloading;
            if (_weaponAmmoText != null && (ammoChanged || reloadChanged))
            {
                if (isReloading) _weaponAmmoText.SetText("RELOADING...");
                else _weaponAmmoText.SetText("{0} / {1}", currentAmmo, magazineCapacity);
            }

            if (_magAmmoText != null && _magAmmoText != _weaponAmmoText && (ammoChanged || reloadChanged))
            {
                if (isReloading) _magAmmoText.SetText("RELOAD");
                else _magAmmoText.SetText("{0}", currentAmmo);
            }

            if (_reserveAmmoText != null && _reserveAmmoText != _weaponAmmoText && _reserveAmmoText != _magAmmoText &&
                (reserveChanged || reloadChanged))
            {
                _reserveAmmoText.SetText("/ {0}", reserveAmmo);
            }

            TextMeshProUGUI ammoColorTarget = _weaponAmmoText != null ? _weaponAmmoText : _magAmmoText;
            if (ammoColorTarget != null)
            {
                Color desiredColor = isReloading
                    ? new Color(_defaultWeaponAmmoTint.r, _defaultWeaponAmmoTint.g, _defaultWeaponAmmoTint.b, 0.72f)
                    : currentAmmo <= 0
                        ? new Color(0.95f, 0.22f, 0.18f, 1f)
                        : magazineCapacity > 0 && currentAmmo * 4 <= magazineCapacity
                            ? new Color(1f, 0.48f, 0.16f, 1f)
                            : (_hasCachedWeaponAmmoTint ? _defaultWeaponAmmoTint : Color.white);
                if (ammoColorTarget.color != desiredColor)
                    ammoColorTarget.color = desiredColor;
            }

            _lastWeaponAmmo = currentAmmo;
            _lastWeaponMagazine = magazineCapacity;
            _lastWeaponReserve = reserveAmmo;
            _lastWeaponReloading = isReloading;
            return true;
        }

        /// <summary>
        /// Cập nhật thanh giáp và text giảm trừ sát thương.
        /// </summary>
        public void UpdateArmor(float currentArmor, float maxArmor, float reductionPercent)
        {
            float safeMax = Mathf.Max(1f, maxArmor);
            if (_armorSlider != null)
            {
                _armorSlider.maxValue = safeMax;
                _armorSlider.value = Mathf.Clamp(currentArmor, 0f, safeMax);
            }

            if (_armorValueText != null)
            {
                _armorValueText.text = $"{Mathf.CeilToInt(currentArmor)} / {Mathf.CeilToInt(maxArmor)}";
            }

            if (_armorReductionText != null)
            {
                _armorReductionText.text = $"Giáp {currentArmor:F0} [-{reductionPercent:F1}%]";
            }
        }

        public void UpdateArmor(float armor, float reductionPercent)
        {
            UpdateArmor(armor, 60f, reductionPercent);
        }

        /// <summary>
        /// Cập nhật tiến trình hồi chiêu lướt (Dash Radial 360).
        /// </summary>
        public void UpdateDashCooldown(float currentCd, float maxCd)
        {
            if (_dashCooldownRadial != null)
            {
                _dashCooldownRadial.fillAmount = maxCd > 0f ? Mathf.Clamp01(1f - (currentCd / maxCd)) : 1f;
                _dashCooldownRadial.type = Image.Type.Filled;
                _dashCooldownRadial.fillMethod = Image.FillMethod.Radial360;
                Sprite stateSprite = currentCd <= 0.05f ? _dashReadySprite : _dashCooldownSprite;
                if (stateSprite != null) _dashCooldownRadial.sprite = stateSprite;
            }

            if (_dashCooldownText != null)
            {
                if (currentCd <= 0.05f)
                {
                    _dashCooldownText.text = "READY";
                    _dashCooldownText.color = new Color(0.2f, 1f, 0.45f);
                }
                else
                {
                    _dashCooldownText.text = $"{currentCd:F1}s";
                    _dashCooldownText.color = new Color(1f, 0.8f, 0.2f);
                }
            }

        }

        public void UpdateWeaponIcon(Sprite weaponIcon)
        {
            if (_weaponSilhouetteIcon == null) return;

            bool hasIcon = weaponIcon != null;
            if (_weaponSilhouetteIcon.sprite != weaponIcon) _weaponSilhouetteIcon.sprite = weaponIcon;
            if (_weaponSilhouetteIcon.enabled != hasIcon) _weaponSilhouetteIcon.enabled = hasIcon;
            if (_weaponSilhouetteIcon.gameObject.activeSelf != hasIcon)
                _weaponSilhouetteIcon.gameObject.SetActive(hasIcon);
        }

        public void UpdateWeaponName(string weaponName)
        {
            if (_weaponNameText == null) return;
            string displayName = string.IsNullOrWhiteSpace(weaponName) ? "---" : weaponName.Trim().ToUpperInvariant();
            if (_weaponNameText.text != displayName)
                _weaponNameText.SetText(displayName);
        }

        /// <summary>
        /// Cập nhật thông số đạn, silhouette và thanh nạp đạn.
        /// </summary>
        public void UpdateAmmo(int mag, int reserve, bool isLowAmmo, bool isReloading, float reloadProgress)
        {
            if (_magAmmoText != null)
            {
                _magAmmoText.text = mag.ToString();
                _magAmmoText.color = isLowAmmo ? new Color(1f, 0.25f, 0.25f) : new Color(1f, 0.65f, 0.1f);
            }

            if (_reserveAmmoText != null)
            {
                _reserveAmmoText.text = $"/ {reserve}";
            }

            if (_reloadAlertText != null)
            {
                _reloadAlertText.gameObject.SetActive(mag <= 0);
            }

            if (_reloadProgressBar != null)
            {
                _reloadProgressBar.gameObject.SetActive(isReloading);
                if (isReloading)
                {
                    _reloadProgressBar.value = Mathf.Clamp01(reloadProgress);
                }
            }
        }
        /// <summary>
        /// Bật/tắt và cập nhật dòng gợi ý tương tác [E] trên PlayerHUD (Zero-GC: chỉ cập nhật khi trạng thái hoặc chuỗi đổi).
        /// </summary>
        public void SetInteractPrompt(bool visible, string promptText = null)
        {
            if (_interactPromptRoot == null && _interactPromptText == null) return;

            if (_lastInteractPromptVisible != visible)
            {
                _lastInteractPromptVisible = visible;
                if (_interactPromptRoot != null)
                {
                    _interactPromptRoot.SetActive(visible);
                }
                else if (_interactPromptText != null)
                {
                    _interactPromptText.gameObject.SetActive(visible);
                }
            }

            if (visible && _interactPromptText != null && !ReferenceEquals(_lastInteractPromptText, promptText) && _lastInteractPromptText != promptText)
            {
                _lastInteractPromptText = promptText;
                _interactPromptText.SetText(promptText ?? string.Empty);
            }
        }
    }
}
