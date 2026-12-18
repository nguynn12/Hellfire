// Script: GameplayHUD.cs

// Mục đích: Quản lý toàn bộ giao diện HUD chiến đấu, Menu Pause, Khiên bảo vệ, Màn hình Kết quả (Chiến thắng / Thất bại) bằng uGUI Canvas (Mục 3, 6, 7, 10.1 & 10.2).

// Môi trường thực thi: Client-only.

using System.Collections;

using Hellfire.Combat;

using Hellfire.Items;

using Hellfire.Networking;

using Hellfire.Player;

using TMPro;

using Unity.Netcode;

using UnityEngine;

using UnityEngine.UI;

namespace Hellfire.UI

{

    [DisallowMultipleComponent]

    public class GameplayHUD : MonoBehaviour

    {

        public static bool BlocksGameplayInput =>
            UIHudRoot.IsAnyModalOpen || ShopModalUI.Instance?.IsOpen == true || DungeonMapUI.Instance?.IsMapOpen == true;
        internal static bool BlocksPauseOrMapInput => Instance?.IsPaused == true ||
            DungeonMapUI.Instance?.IsMapOpen == true ||
            (UnityEngine.InputSystem.Keyboard.current is { } keys &&
                (HandlesPause && keys.escapeKey.wasPressedThisFrame ||
                 DungeonMapUI.Instance != null && keys.tabKey.wasPressedThisFrame));
        internal static bool BlocksGameplayInputThisFrame => BlocksGameplayInput || BlocksPauseOrMapInput;

        internal static void RefreshOverlayCursor()
        {
            var player = PlayerMovement.LocalInstance;
            if (player == null || !player.CanReadLocalInput) return;
            bool locked = !BlocksGameplayInput && GameManager.Instance?.CanPlayerMove() != false;
            player.SetCursorLock(locked);
        }
        public static bool HandlesPause => Instance != null;
        public static Canvas InteractionCanvas => Instance != null ? Instance.GetComponentInParent<Canvas>() : null;

        [Header("Teammate Roster")]
        [SerializeField] private PlayerHUD _playerHud;

        [Header("Crosshair & Hitmarker")]

        [SerializeField] private GameObject _crosshairObject;

        [SerializeField] private Image _crosshairImage;

        [SerializeField] private Image _hitmarkerImage;

        public GameObject CrosshairObject => _crosshairObject;

        [Header("Health & Status UI")]

        [SerializeField] private Slider _healthSlider;

        [SerializeField] private Slider _armorSlider;

        [SerializeField] private TextMeshProUGUI _healthText;

        [SerializeField] private TextMeshProUGUI _armorText;

        [SerializeField] private GameObject _downedOverlayPanel;

        [SerializeField] private TextMeshProUGUI _downedTimerText;

        [Header("Guardian Shield & Buffs (Mục 6.2)")]

        [SerializeField] private GameObject _shieldIndicatorPanel;

        [SerializeField] private TextMeshProUGUI _shieldTimerText;

        [SerializeField] private TextMeshProUGUI _buffToastText;

        [Header("Weapon & Ammo UI")]

        [SerializeField] private TextMeshProUGUI _weaponNameText;

        [SerializeField] private TextMeshProUGUI _ammoText;

        [SerializeField] private TextMeshProUGUI _reloadPromptText;

        [Header("Enhanced Vitals & Mana UI (Modern Glassmorphism)")]

        [SerializeField] private Slider _manaSlider;

        [SerializeField] private TextMeshProUGUI _manaText;

        [SerializeField] private GameObject _manaBarContainer;

        [SerializeField] private float _vitalLerpSpeed = 10f;

        [Header("Enhanced Weapon Hub (Hierarchical Layout)")]


        [SerializeField] private TextMeshProUGUI _currentAmmoText;

        [SerializeField] private TextMeshProUGUI _reserveAmmoText;

        [SerializeField] private TextMeshProUGUI _fireModeText;

        [SerializeField] private Image _slot1Badge;

        [SerializeField] private Image _slot2Badge;

        [SerializeField] private TextMeshProUGUI _slot1Text;

        [SerializeField] private TextMeshProUGUI _slot2Text;

        [SerializeField] private Slider _reloadProgressSlider;

        [Header("Revive Interaction UI")]

        [SerializeField] private GameObject _revivePromptPanel;

        [SerializeField] private TextMeshProUGUI _revivePromptText;

        [SerializeField] private Slider _reviveProgressBar;

        [Header("Pause Menu (Mục 7)")]

        [SerializeField] private GameObject _pauseMenuPanel;

        [SerializeField] private Button _resumeButton;

        [SerializeField] private Button _leaveGameButton;

        [SerializeField] private TextMeshProUGUI _playerInfoText;

        [Header("Result Screens: Victory & Game Over (Mục 10.1 & 10.2)")]

        [SerializeField] private GameObject _victoryOverlayPanel;

        [SerializeField] private Button _victoryReturnButton;

        [SerializeField] private TextMeshProUGUI _victoryWaitingText;

        [SerializeField] private GameObject _gameOverOverlayPanel;

        [SerializeField] private Button _gameOverReturnButton;

        [SerializeField] private TextMeshProUGUI _gameOverWaitingText;

        private bool _isPaused;

        private Health _localPlayerHealth;

        private WeaponController _localWeaponController;

        private GameObject _boundLocalPlayer;

        private PlayerRevive _localPlayerRevive;

        private PlayerBuffManager _localBuffManager;

        private PlayerStats _localPlayerStats;

        private PlayerStamina _localPlayerStamina;

        private Coroutine _hitmarkerCoroutine;

        private Coroutine _buffToastCoroutine;

        // Smooth Lerp & Zero GC Caching
        private float _targetHealth = 100f;
        private float _targetMaxHealth = 100f;
        private float _targetArmor = 0f;
        private float _targetMaxArmor = 60f;
        private int _lastCachedDownedSeconds = -1;
        private float _localBindRetryTimer = 0f;

        public static GameplayHUD Instance { get; private set; }
        public bool IsPaused => _isPaused;

        private void Awake()

        {

            if (Instance == null) Instance = this;
            AutoResolveReferences();
            SubscribeToDebugHealthPreview();

        }

        private void OnEnable()
        {
            PlayerRosterIdentity.OnRosterChanged -= TryBindLocalPlayer;
            PlayerRosterIdentity.OnRosterChanged += TryBindLocalPlayer;
            SubscribeToDebugHealthPreview();
            TryBindLocalPlayer();
        }

        private void OnDisable()
        {
            PlayerRosterIdentity.OnRosterChanged -= TryBindLocalPlayer;
            if (_playerHud != null)
                _playerHud.DebugHealthPreviewModeChanged -= HandleDebugHealthPreviewModeChanged;

            UnbindLocalPlayerEvents();
        }

        private void Start()

        {

            AutoResolveReferences();
            if (gameObject.scene.name == "Gameplay")
            {
                var canvas = GetComponentInParent<Canvas>();
                if (canvas)
                {
                    InfernalTheme.Paint(InfernalTheme.Find(canvas.transform, "HealthPanel"), "Panel", InfernalTheme.FramedPanel);
                    InfernalTheme.Paint(InfernalTheme.Find(canvas.transform, "AmmoPanel"), "Panel", InfernalTheme.FramedPanel);
                }
                InfernalTheme.Meter(_healthSlider, InfernalTheme.Blood);
                if (_healthText) InfernalTheme.Type(_healthText, _healthText.fontSize, InfernalTheme.Bone, true);
                if (_ammoText) InfernalTheme.Type(_ammoText, _ammoText.fontSize, InfernalTheme.Bone, true);
            }
            SubscribeToDebugHealthPreview();

            // Bind ở Start để nhận snapshot dù Player khởi tạo trước hay sau HUD.
            TryBindLocalPlayer();

            RegisterButtonListeners();

            if (_pauseMenuPanel != null) _pauseMenuPanel.SetActive(false);

            if (_hitmarkerImage != null) _hitmarkerImage.gameObject.SetActive(false);

            if (_downedOverlayPanel != null) _downedOverlayPanel.SetActive(false);

            if (_revivePromptPanel != null) _revivePromptPanel.SetActive(false);

            if (_reloadPromptText != null) _reloadPromptText.gameObject.SetActive(false);

            if (_shieldIndicatorPanel != null) _shieldIndicatorPanel.SetActive(false);

            if (_buffToastText != null) _buffToastText.gameObject.SetActive(false);

            if (_victoryOverlayPanel != null) _victoryOverlayPanel.SetActive(false);

            if (_gameOverOverlayPanel != null) _gameOverOverlayPanel.SetActive(false);


            if (_reloadProgressSlider != null) _reloadProgressSlider.gameObject.SetActive(false);

            UpdatePlayerInfo();

            if (GameManager.Instance != null)

            {

                GameManager.Instance.OnGameStateChanged += HandleGameStateChanged;

                HandleGameStateChanged(GameState.Lobby, GameManager.Instance.CurrentState.Value);

            }

        }

        private void AutoResolveReferences()

        {

            var canvas = GetComponentInParent<Canvas>();

            Transform root = canvas != null ? canvas.transform : transform.root;

            if (_playerHud == null) _playerHud = root.GetComponentInChildren<PlayerHUD>(true);

            // Crosshair

            if (_crosshairObject == null) _crosshairObject = FindInHierarchy(root, "Crosshair") ?? FindInHierarchy(root, "CenterCrosshair");

            if (_crosshairImage == null && _crosshairObject != null) _crosshairImage = _crosshairObject.GetComponent<Image>();

            if (_hitmarkerImage == null) _hitmarkerImage = FindComponentInHierarchy<Image>(root, "Hitmarker");

            // Health & Armor

            if (_healthSlider == null) _healthSlider = FindComponentInHierarchy<Slider>(root, "HealthSlider");

            if (_armorSlider == null) _armorSlider = FindComponentInHierarchy<Slider>(root, "ArmorSlider");

            if (_healthText == null) _healthText = FindComponentInHierarchy<TextMeshProUGUI>(root, "HealthText");

            if (_armorText == null) _armorText = FindComponentInHierarchy<TextMeshProUGUI>(root, "ArmorText");

            if (_downedOverlayPanel == null) _downedOverlayPanel = FindInHierarchy(root, "DownedOverlayPanel");

            if (_downedTimerText == null) _downedTimerText = FindComponentInHierarchy<TextMeshProUGUI>(root, "DownedTimerText");

            // Shield & Buffs

            if (_shieldIndicatorPanel == null) _shieldIndicatorPanel = FindInHierarchy(root, "ShieldIndicatorPanel");

            if (_shieldTimerText == null) _shieldTimerText = FindComponentInHierarchy<TextMeshProUGUI>(root, "ShieldTimerText");

            if (_buffToastText == null) _buffToastText = FindComponentInHierarchy<TextMeshProUGUI>(root, "BuffToastText");

            // Weapon & Ammo

            if (_weaponNameText == null) _weaponNameText = FindComponentInHierarchy<TextMeshProUGUI>(root, "WeaponNameText") ?? FindComponentInHierarchy<TextMeshProUGUI>(root, "WeaponName");

            if (_ammoText == null) _ammoText = FindComponentInHierarchy<TextMeshProUGUI>(root, "AmmoText") ?? FindComponentInHierarchy<TextMeshProUGUI>(root, "AmmoCountText");

            if (_reloadPromptText == null) _reloadPromptText = FindComponentInHierarchy<TextMeshProUGUI>(root, "ReloadPromptText") ?? FindComponentInHierarchy<TextMeshProUGUI>(root, "ReloadPrompt");

            // Enhanced Vitals & Mana
            if (_manaSlider == null) _manaSlider = FindComponentInHierarchy<Slider>(root, "ManaSlider");
            if (_manaText == null) _manaText = FindComponentInHierarchy<TextMeshProUGUI>(root, "ManaValueText") ?? FindComponentInHierarchy<TextMeshProUGUI>(root, "ManaText");
            if (_manaBarContainer == null) _manaBarContainer = FindInHierarchy(root, "ManaBarContainer");

            // Enhanced Weapon Hub
            if (_currentAmmoText == null) _currentAmmoText = FindComponentInHierarchy<TextMeshProUGUI>(root, "CurrentAmmoText");
            if (_reserveAmmoText == null) _reserveAmmoText = FindComponentInHierarchy<TextMeshProUGUI>(root, "ReserveAmmoText");
            if (_fireModeText == null) _fireModeText = FindComponentInHierarchy<TextMeshProUGUI>(root, "FireModeText") ?? FindComponentInHierarchy<TextMeshProUGUI>(root, "FireModeBadge");
            if (_slot1Badge == null) _slot1Badge = FindComponentInHierarchy<Image>(root, "Slot_1");
            if (_slot2Badge == null) _slot2Badge = FindComponentInHierarchy<Image>(root, "Slot_2");
            if (_slot1Text == null && _slot1Badge != null) _slot1Text = _slot1Badge.GetComponentInChildren<TextMeshProUGUI>();
            if (_slot2Text == null && _slot2Badge != null) _slot2Text = _slot2Badge.GetComponentInChildren<TextMeshProUGUI>();
            if (_reloadProgressSlider == null) _reloadProgressSlider = FindComponentInHierarchy<Slider>(root, "ReloadProgressSlider") ?? FindComponentInHierarchy<Slider>(root, "ReloadProgressBar");

            // Triệt tiêu hoàn toàn hiện tượng vẽ đè nhiều lớp số đạn & chống ngắt dòng
            if (_currentAmmoText != null)
            {
                _currentAmmoText.textWrappingMode = TextWrappingModes.NoWrap;
                if (_ammoText != null && _ammoText.gameObject != _currentAmmoText.gameObject)
                {
                    _ammoText.gameObject.SetActive(false);
                }
            }
            if (_reserveAmmoText != null)
            {
                _reserveAmmoText.textWrappingMode = TextWrappingModes.NoWrap;
                var rt = _reserveAmmoText.rectTransform;
                if (rt != null && rt.sizeDelta.x < 130f)
                {
                    rt.sizeDelta = new Vector2(140f, Mathf.Max(32f, rt.sizeDelta.y));
                }
            }
            var slashSep = FindComponentInHierarchy<TextMeshProUGUI>(root, "SlashSeparator");
            if (slashSep != null)
            {
                // Tắt SlashSeparator độc lập để _reserveAmmoText tự định dạng "/ {mag} ({reserve})" chuẩn chỉ, không bao giờ bị lặp hai dấu gạch chéo '//'
                slashSep.gameObject.SetActive(false);
            }

            // Revive

            if (_revivePromptPanel == null) _revivePromptPanel = FindInHierarchy(root, "RevivePromptPanel");

            if (_revivePromptText == null) _revivePromptText = FindComponentInHierarchy<TextMeshProUGUI>(root, "RevivePromptText");

            if (_reviveProgressBar == null) _reviveProgressBar = FindComponentInHierarchy<Slider>(root, "ReviveProgressBar");

            // Pause Menu

            if (_pauseMenuPanel == null) _pauseMenuPanel = FindInHierarchy(root, "PauseMenuPanel");

            if (_resumeButton == null) _resumeButton = FindComponentInHierarchy<Button>(root, "ResumeButton");

            if (_leaveGameButton == null) _leaveGameButton = FindComponentInHierarchy<Button>(root, "LeaveGameButton");

            if (_playerInfoText == null) _playerInfoText = FindComponentInHierarchy<TextMeshProUGUI>(root, "PlayerInfoText");

            // Victory & GameOver Overlays

            if (_victoryOverlayPanel == null) _victoryOverlayPanel = FindInHierarchy(root, "VictoryOverlayPanel");

            if (_victoryReturnButton == null) _victoryReturnButton = FindComponentInHierarchy<Button>(root, "VictoryReturnButton");

            if (_victoryWaitingText == null) _victoryWaitingText = FindComponentInHierarchy<TextMeshProUGUI>(root, "VictoryWaitingText");

            if (_gameOverOverlayPanel == null) _gameOverOverlayPanel = FindInHierarchy(root, "GameOverOverlayPanel");

            if (_gameOverReturnButton == null) _gameOverReturnButton = FindComponentInHierarchy<Button>(root, "GameOverReturnButton");

            if (_gameOverWaitingText == null) _gameOverWaitingText = FindComponentInHierarchy<TextMeshProUGUI>(root, "GameOverWaitingText");

        }

        private void SubscribeToDebugHealthPreview()
        {
            if (_playerHud == null) AutoResolveReferences();
            if (_playerHud == null) return;
            _playerHud.DebugHealthPreviewModeChanged -= HandleDebugHealthPreviewModeChanged;
            _playerHud.DebugHealthPreviewModeChanged += HandleDebugHealthPreviewModeChanged;
        }

        private void HandleDebugHealthPreviewModeChanged()
        {
            if (_playerHud != null && _playerHud.IsDebugHealthPreviewActive) return;
            TryBindLocalPlayer();
            if (_localPlayerHealth != null)
                HandleHealthChanged(_localPlayerHealth.CurrentHealthValue, _localPlayerHealth.MaxHealthValue);
        }

        /// <summary>Forwards teammate roster visibility to the PlayerHUD widget owner.</summary>
        public void SetTeammatesActiveCount(int count)
        {
            if (_playerHud == null) AutoResolveReferences();
            if (_playerHud != null) _playerHud.SetTeammatesActiveCount(count);
        }

        /// <summary>Forwards teammate state updates to the PlayerHUD widget owner.</summary>
        public void UpdateTeammate(int index, string name, float hp, float maxHp, bool isDowned = false, float downedTimeRemaining = 0f)
        {
            if (_playerHud == null) AutoResolveReferences();
            if (_playerHud != null) _playerHud.UpdateTeammate(index, name, hp, maxHp, isDowned, downedTimeRemaining);
        }

        public void SetTeammateAvatar(int index, Sprite avatar)
        {
            if (_playerHud == null) AutoResolveReferences();
            if (_playerHud != null) _playerHud.SetTeammateAvatar(index, avatar);
        }

        private void RegisterButtonListeners()

        {

            if (_resumeButton != null)

            {

                _resumeButton.onClick.RemoveAllListeners();

                _resumeButton.onClick.AddListener(ResumeGame);

            }

            if (_leaveGameButton != null)

            {

                _leaveGameButton.onClick.RemoveAllListeners();

                _leaveGameButton.onClick.AddListener(LeaveGame);

            }

            if (_victoryReturnButton != null)

            {

                _victoryReturnButton.onClick.RemoveAllListeners();

                _victoryReturnButton.onClick.AddListener(ReturnToLobbyFromHUD);

            }

            if (_gameOverReturnButton != null)

            {

                _gameOverReturnButton.onClick.RemoveAllListeners();

                _gameOverReturnButton.onClick.AddListener(ReturnToLobbyFromHUD);

            }

        }

        private void Update()

        {
            // Tự động bind lại Local Player nếu Player spawn sau UI_HUD hoặc vừa hồi sinh (Zero-GC)
            if (_boundLocalPlayer == null || !_boundLocalPlayer.activeInHierarchy)
            {
                _localBindRetryTimer -= Time.unscaledDeltaTime;
                if (_localBindRetryTimer <= 0f)
                {
                    _localBindRetryTimer = 0.25f;
                    TryBindLocalPlayer();
                }
            }

            // 1. Smooth Lerp cho Thanh Máu & Thanh Giáp (Mathf.Lerp)
            if (_healthSlider != null)
            {
                _healthSlider.maxValue = _targetMaxHealth;
                _healthSlider.value = Mathf.Lerp(_healthSlider.value, _targetHealth, Time.deltaTime * _vitalLerpSpeed);
            }

            if (_armorSlider != null && _armorSlider.gameObject.activeSelf)
            {
                _armorSlider.maxValue = _targetMaxArmor;
                _armorSlider.value = Mathf.Lerp(_armorSlider.value, _targetArmor, Time.deltaTime * _vitalLerpSpeed);
            }

            // 2. Cập nhật thanh tiến trình nạp đạn (Reload Progress Slider)
            if (_localWeaponController != null && _localWeaponController.IsReloading)
            {
                if (_reloadProgressSlider != null)
                {
                    if (!_reloadProgressSlider.gameObject.activeSelf) _reloadProgressSlider.gameObject.SetActive(true);
                    _reloadProgressSlider.value = _localWeaponController.ReloadProgress;
                }
            }
            else
            {
                if (_reloadProgressSlider != null && _reloadProgressSlider.gameObject.activeSelf)
                {
                    _reloadProgressSlider.gameObject.SetActive(false);
                }
            }

            // Cập nhật bộ đếm thời gian gục (Downed) - Zero GC SetText

            if (_localPlayerHealth != null && _localPlayerHealth.IsDowned.Value)

            {

                if (_downedOverlayPanel != null && !_downedOverlayPanel.activeSelf)

                {

                    _downedOverlayPanel.SetActive(true);

                }

                if (_downedTimerText != null)

                {

                    int secondsLeft = Mathf.CeilToInt(_localPlayerHealth.DownedTimer.Value);

                    if (secondsLeft != _lastCachedDownedSeconds)
                    {
                        _lastCachedDownedSeconds = secondsLeft;
                        _downedTimerText.SetText("DOWNED. WAIT FOR REVIVE... ({0}s)", secondsLeft);
                    }

                }

            }

            else

            {

                if (_downedOverlayPanel != null && _downedOverlayPanel.activeSelf)

                {

                    _downedOverlayPanel.SetActive(false);

                }

            }

            // Cập nhật Khiên tạm thời (Guardian Shield - 8s)

            if (_localBuffManager != null && _localBuffManager.HasGuardianShield)

            {

                if (_shieldIndicatorPanel != null && !_shieldIndicatorPanel.activeSelf)

                {

                    _shieldIndicatorPanel.SetActive(true);

                }

                if (_shieldTimerText != null)

                {

                    _shieldTimerText.text = $"[GUARDIAN SHIELD] {_localBuffManager.ShieldTimeRemaining:F1}s";

                }

            }

            else

            {

                if (_shieldIndicatorPanel != null && _shieldIndicatorPanel.activeSelf)

                {

                    _shieldIndicatorPanel.SetActive(false);

                }

            }

            // Phím ESC mở Pause Menu (Mục 7)

            if (UnityEngine.InputSystem.Keyboard.current != null &&

                UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame &&
                !Hellfire.Player.PlayerWallet.BlocksInput && !TabStatusHUD.IsOpen && !TabStatusHUD.ConsumedEscapeThisFrame &&
                !ShrineChoiceModalUI.ConsumedEscapeThisFrame && !ShopModalUI.ConsumedEscapeThisFrame &&
                ShopModalUI.Instance?.IsOpen != true &&
                (ShrineChoiceModalUI.Instance == null || !ShrineChoiceModalUI.Instance.IsOpen) &&
                (UIHudRoot.Instance == null || !UIHudRoot.Instance.IsAnyChoiceModalOpen))

            {

                // Chỉ cho phép mở pause menu nếu không ở màn hình kết quả

                if ((_victoryOverlayPanel == null || !_victoryOverlayPanel.activeSelf) &&

                    (_gameOverOverlayPanel == null || !_gameOverOverlayPanel.activeSelf))

                {

                    TogglePauseMenu();

                }

            }

        }

        private void TryBindLocalPlayer()

        {

            GameObject localPlayer = null;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && NetworkManager.Singleton.LocalClient != null)

            {

                var owned = NetworkManager.Singleton.LocalClient.PlayerObject;
                if (owned && owned.IsSpawned && owned.IsOwner) localPlayer = owned.gameObject;

            }

            if (localPlayer == null && GameModeHelper.IsOffline && PlayerMovement.LocalInstance?.CanReadLocalInput == true)
                localPlayer = PlayerMovement.LocalInstance.gameObject;

            if (localPlayer == null)
            {
                UnbindLocalPlayerEvents();
                if (_playerHud != null)
                {
                    _playerHud.UpdateWeaponName("---");
                    _playerHud.UpdateWeaponIcon(null);
                    _playerHud.UpdateWeaponAmmoText(0, 0, 0, false);
                    _playerHud.SetActiveWeaponSlot(0);
                    _playerHud.SetWeaponSlotAvailability(false);
                    _playerHud.UpdateStamina(0f, 100f, false);
                }
                return;
            }

            NetworkManager networkManager = NetworkManager.Singleton;
            if (networkManager != null && networkManager.IsListening)
            {
                WeaponController candidateController = localPlayer.GetComponent<WeaponController>();
                if (candidateController != null && !candidateController.IsOwner) return;
            }

            if (_boundLocalPlayer != localPlayer)
            {
                UnbindLocalPlayerEvents();
                _boundLocalPlayer = localPlayer;
            }

            if (_localPlayerHealth == null)

            {

                _localPlayerHealth = localPlayer.GetComponent<Health>();

                if (_localPlayerHealth != null)

                {

                    _localPlayerHealth.OnHealthChanged += HandleHealthChanged;

                    _localPlayerHealth.OnDownedStateChanged += HandleDownedChanged;

                    _localPlayerHealth.OnDamageTaken += HandleDamageTaken;

                    HandleHealthChanged(_localPlayerHealth.CurrentHealthValue, _localPlayerHealth.MaxHealthValue);

                }

            }

            if (_localWeaponController == null)

            {

                _localWeaponController = localPlayer.GetComponent<WeaponController>();

                if (_localWeaponController != null)

                {

                    _localWeaponController.OnAmmoDetailsChanged += HandleAmmoDetailsChanged;

                    _localWeaponController.OnWeaponSelectionChanged += HandleWeaponSelectionChanged;

                    _localWeaponController.OnReloadStateChanged += HandleReloadStateChanged;

                    _localWeaponController.OnHitTargetConfirmed += ShowHitmarker;

                    // Lấy snapshot ngay, kể cả khi vũ khí đã khởi tạo trước HUD.
                    RefreshWeaponHudSnapshot();

                }

            }

            if (_localPlayerRevive == null)

            {

                _localPlayerRevive = localPlayer.GetComponent<PlayerRevive>();

                if (_localPlayerRevive != null)

                {

                    _localPlayerRevive.OnRevivePromptChanged += HandleRevivePromptChanged;

                    _localPlayerRevive.OnReviveProgressChanged += HandleReviveProgressChanged;

                }

            }

            if (_localBuffManager == null)

            {

                _localBuffManager = localPlayer.GetComponent<PlayerBuffManager>();

                if (_localBuffManager != null)

                {

                    _localBuffManager.OnPowerUpApplied += HandlePowerUpApplied;

                }

            }

            if (_localPlayerStats == null)

            {

                _localPlayerStats = localPlayer.GetComponent<PlayerStats>();

                if (_localPlayerStats != null)

                {

                    _localPlayerStats.OnStatsChanged += HandlePlayerStatsChanged;

                    HandlePlayerStatsChanged(_localPlayerStats.BonusMaxHealth.Value, _localPlayerStats.Armor.Value, _localPlayerStats.MoveSpeedMultiplier.Value);

                }

            }

            if (_localPlayerStamina == null)
            {
                _localPlayerStamina = localPlayer.GetComponent<PlayerStamina>();
                if (_localPlayerStamina != null)
                {
                    _localPlayerStamina.OnStaminaChanged += HandleStaminaChanged;
                    HandleStaminaChanged(_localPlayerStamina.CurrentStamina, _localPlayerStamina.MaxStamina, _localPlayerStamina.IsExhausted);
                }
            }

        }

        private void HandlePowerUpApplied(PowerUpType type, float value)

        {

            string msg = string.Empty;

            switch (type)

            {

                case PowerUpType.MaxHealthUp:

                    msg = $"<color=#00FF88>+ {value} MAX HEALTH AND FULL HEAL</color>";

                    break;

                case PowerUpType.SwiftBoots:

                    msg = $"<color=#00FFFF>+ {(value * 100):0}% MOVE SPEED</color>";

                    break;

                case PowerUpType.BerserkerCharm:

                    msg = $"<color=#FF4444>+ {(value * 100):0}% WEAPON DAMAGE</color>";

                    break;

                case PowerUpType.GuardianShield:

                    msg = "<color=#FFFF00>GUARDIAN SHIELD ACTIVE (8s)</color>";

                    break;

            }

            ShowBuffToast(msg);

        }

        public void ShowFloatingToast(string message, Color textColor)
        {
            if (_buffToastText == null) return;

            if (_buffToastCoroutine != null)
            {
                StopCoroutine(_buffToastCoroutine);
            }
            _buffToastCoroutine = StartCoroutine(ShowToastRoutine(message, textColor));
        }

        private IEnumerator ShowToastRoutine(string message, Color textColor)
        {
            if (_buffToastText == null) yield break;

            _buffToastText.gameObject.SetActive(true);
            _buffToastText.text = message;
            _buffToastText.color = new Color(textColor.r, textColor.g, textColor.b, 1f);

            yield return new WaitForSeconds(2.0f);

            float fadeDuration = 0.5f;
            float elapsed = 0f;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.deltaTime;
                float alpha = Mathf.Lerp(1f, 0f, elapsed / fadeDuration);
                _buffToastText.color = new Color(textColor.r, textColor.g, textColor.b, alpha);
                yield return null;
            }

            _buffToastText.gameObject.SetActive(false);
        }

        public void ShowBuffToast(string message)

        {

            if (_buffToastText == null) return;

            if (_buffToastCoroutine != null)

            {

                StopCoroutine(_buffToastCoroutine);

            }

            _buffToastCoroutine = StartCoroutine(BuffToastRoutine(message));

        }

        private IEnumerator BuffToastRoutine(string message)

        {

            _buffToastText.gameObject.SetActive(true);

            _buffToastText.text = message;

            yield return new WaitForSeconds(3.0f);

            _buffToastText.gameObject.SetActive(false);

        }

        private void HandleGameStateChanged(GameState prev, GameState next)

        {

            bool isHost = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

            if (next == GameState.Victory)

            {

                if (_victoryOverlayPanel != null) _victoryOverlayPanel.SetActive(true);

                if (_gameOverOverlayPanel != null) _gameOverOverlayPanel.SetActive(false);


            if (_reloadProgressSlider != null) _reloadProgressSlider.gameObject.SetActive(false);

                if (_victoryReturnButton != null)
                {
                    _victoryReturnButton.gameObject.SetActive(isHost);
                    if (Expedition.Stage >= 2 && _victoryReturnButton.GetComponentInChildren<TMP_Text>(true) is { } label)
                        label.text = Expedition.Stage == 2 ? "CONTINUE   /   CITADEL" : "MAIN MENU";
                }

                if (_victoryWaitingText != null) _victoryWaitingText.gameObject.SetActive(!isHost);

                Cursor.lockState = CursorLockMode.None;

                Cursor.visible = true;

            }

            else if (next == GameState.GameOver)

            {

                if (_gameOverOverlayPanel != null) _gameOverOverlayPanel.SetActive(true);

                if (_victoryOverlayPanel != null) _victoryOverlayPanel.SetActive(false);

                if (_gameOverReturnButton != null) _gameOverReturnButton.gameObject.SetActive(isHost);

                if (_gameOverWaitingText != null) _gameOverWaitingText.gameObject.SetActive(!isHost);

                Cursor.lockState = CursorLockMode.None;

                Cursor.visible = true;

            }

            else

            {

                if (_victoryOverlayPanel != null) _victoryOverlayPanel.SetActive(false);

                if (_gameOverOverlayPanel != null) _gameOverOverlayPanel.SetActive(false);


            if (_reloadProgressSlider != null) _reloadProgressSlider.gameObject.SetActive(false);

            }

        }

        private void ReturnToLobbyFromHUD()

        {

            if (GameManager.Instance != null)

            {

                GameManager.Instance.ReturnToLobby();

            }

        }

        // Gỡ toàn bộ listener local trước khi HUD bị tắt hoặc hủy.
        private void UnbindLocalPlayerEvents()
        {
            if (_localPlayerHealth != null)
            {
                _localPlayerHealth.OnHealthChanged -= HandleHealthChanged;
                _localPlayerHealth.OnDownedStateChanged -= HandleDownedChanged;
                _localPlayerHealth.OnDamageTaken -= HandleDamageTaken;
            }

            if (_localWeaponController != null)
            {
                _localWeaponController.OnAmmoChanged -= HandleAmmoChanged;
                _localWeaponController.OnAmmoDetailsChanged -= HandleAmmoDetailsChanged;
                _localWeaponController.OnWeaponSelectionChanged -= HandleWeaponSelectionChanged;
                _localWeaponController.OnReloadStateChanged -= HandleReloadStateChanged;
                _localWeaponController.OnHitTargetConfirmed -= ShowHitmarker;
            }

            if (_localPlayerRevive != null)
            {
                _localPlayerRevive.OnRevivePromptChanged -= HandleRevivePromptChanged;
                _localPlayerRevive.OnReviveProgressChanged -= HandleReviveProgressChanged;
            }
            if (_localBuffManager != null)
                _localBuffManager.OnPowerUpApplied -= HandlePowerUpApplied;
            if (_localPlayerStats != null)
                _localPlayerStats.OnStatsChanged -= HandlePlayerStatsChanged;
            if (_localPlayerStamina != null)
                _localPlayerStamina.OnStaminaChanged -= HandleStaminaChanged;

            _localPlayerHealth = null;
            _localWeaponController = null;
            _localPlayerRevive = null;
            _localBuffManager = null;
            _localPlayerStats = null;
            _localPlayerStamina = null;
            _boundLocalPlayer = null;
        }

        private void OnDestroy()

        {
            if (Instance == this) Instance = null;

            if (_playerHud != null)
                _playerHud.DebugHealthPreviewModeChanged -= HandleDebugHealthPreviewModeChanged;

            UnbindLocalPlayerEvents();

            if (_localPlayerHealth != null)

            {

                _localPlayerHealth.OnHealthChanged -= HandleHealthChanged;

                _localPlayerHealth.OnDownedStateChanged -= HandleDownedChanged;

                _localPlayerHealth.OnDamageTaken -= HandleDamageTaken;

            }

            if (_localWeaponController != null)

            {

                _localWeaponController.OnAmmoChanged -= HandleAmmoChanged;

                _localWeaponController.OnAmmoDetailsChanged -= HandleAmmoDetailsChanged;

                _localWeaponController.OnWeaponSelectionChanged -= HandleWeaponSelectionChanged;

                _localWeaponController.OnReloadStateChanged -= HandleReloadStateChanged;

                _localWeaponController.OnHitTargetConfirmed -= ShowHitmarker;

            }

            if (_localPlayerRevive != null)

            {

                _localPlayerRevive.OnRevivePromptChanged -= HandleRevivePromptChanged;

                _localPlayerRevive.OnReviveProgressChanged -= HandleReviveProgressChanged;

            }

            if (_localBuffManager != null)

            {

                _localBuffManager.OnPowerUpApplied -= HandlePowerUpApplied;

            }

            if (_localPlayerStats != null)

            {

                _localPlayerStats.OnStatsChanged -= HandlePlayerStatsChanged;

            }

            if (_localPlayerStamina != null)
            {
                _localPlayerStamina.OnStaminaChanged -= HandleStaminaChanged;
            }

            if (GameManager.Instance != null)

            {

                GameManager.Instance.OnGameStateChanged -= HandleGameStateChanged;

            }

        }

        private void HandlePlayerStatsChanged(float bonusHealth, float armor, float speedMultiplier)

        {

            _targetArmor = armor;

            _targetMaxArmor = PlayerStats.MaxArmorCap;

            bool hasArmor = armor > 0.01f;

            if (_armorSlider != null)

            {

                _armorSlider.maxValue = PlayerStats.MaxArmorCap;

                _armorSlider.gameObject.SetActive(hasArmor);

            }

            if (_armorText != null)

            {

                if (!_armorText.gameObject.activeSelf)

                {

                    _armorText.gameObject.SetActive(true);

                }

                _armorText.SetText("{0}", Mathf.Max(0, Mathf.RoundToInt(armor)));

            }

        }

        private void HandleStaminaChanged(float current, float max, bool isExhausted)
        {
            if (_playerHud != null)
            {
                _playerHud.UpdateStamina(current, max, isExhausted);
            }
        }

        private void HandleHealthChanged(float current, float max)

        {

            if (_playerHud != null && _playerHud.IsDebugHealthPreviewActive) return;

            var playerHud = GetComponent<PlayerHUD>();

            if (playerHud != null) playerHud.UpdateHealthFill(current, max);

            _targetHealth = current;

            _targetMaxHealth = max;

            if (_healthSlider != null)

            {

                _healthSlider.maxValue = max;

            }

            if (_healthText != null)

            {

                _healthText.SetText("{0} / {1}", Mathf.RoundToInt(current), Mathf.RoundToInt(max));

            }

        }

        private void HandleDamageTaken(float damage, HitboxType hitbox, ulong attackerId)

        {

            int roundedDamage = Mathf.RoundToInt(damage);

            // Sát thương luôn được làm tròn thành số nguyên (Mục I.3 & II.5)

            Debug.Log($"[GameplayHUD] Nhận {roundedDamage} sát thương vào {hitbox}.");

        }

        private void HandleDownedChanged(bool isDowned)

        {

            if (_downedOverlayPanel != null)

            {

                _downedOverlayPanel.SetActive(isDowned);

            }

        }

        private void HandleAmmoChanged(int currentAmmo, int magSize)
        {
            if (_playerHud != null)
                _playerHud.UpdateWeaponAmmoText(currentAmmo, magSize,
                    _localWeaponController != null ? _localWeaponController.CurrentReserveAmmo : 0,
                    _localWeaponController != null && _localWeaponController.IsReloading);
        }

        private void HandleAmmoDetailsChanged(int currentAmmo, int magSize, int reserveAmmo)
        {
            if (!_playerHud) RefreshCompactWeaponHud();
            if (_playerHud != null)
                _playerHud.UpdateWeaponAmmoText(currentAmmo, magSize, reserveAmmo,
                    _localWeaponController != null && _localWeaponController.IsReloading);
        }

        private void HandleWeaponSelectionChanged()
        {
            RefreshWeaponHudSnapshot();
        }

        // The authored floor uses two TMP labels without the optional PlayerHUD prefab.
        private void RefreshCompactWeaponHud()
        {
            var controller = _localWeaponController;
            var data = controller ? controller.CurrentWeaponData : null;
            if (_weaponNameText) _weaponNameText.SetText(data ? data.WeaponName : "---");
            if (!_ammoText) return;
            if (!data) _ammoText.SetText("0 / 0");
            else if (controller.IsReloading) _ammoText.SetText("RELOAD");
            else _ammoText.SetText("{0} / {1}", controller.CurrentAmmo, controller.CurrentMagSize);
        }

        private void RefreshWeaponHudSnapshot()
        {
            if (_playerHud == null) AutoResolveReferences();
            if (!_playerHud)
            {
                RefreshCompactWeaponHud();
                return;
            }
            if (!_localWeaponController) return;

            var weaponData = _localWeaponController.CurrentWeaponData;
            int slotIndex = _localWeaponController.CurrentWeaponIndex;
            int slotCount = _localWeaponController.AvailableWeapons != null
                ? _localWeaponController.AvailableWeapons.Count
                : 0;

            _playerHud.SetActiveWeaponSlot(slotIndex);
            _playerHud.SetWeaponSlotAvailability(slotCount > 1);

            if (weaponData == null)
            {
                _playerHud.UpdateWeaponName("---");
                _playerHud.UpdateWeaponIcon(null);
                _playerHud.UpdateWeaponAmmoText(0, 0, 0, _localWeaponController.IsReloading);
                if (_fireModeText != null) _fireModeText.SetText("---");
                return;
            }

            _playerHud.UpdateWeaponName(weaponData.WeaponName);
            _playerHud.UpdateWeaponIcon(weaponData.WeaponIcon);
            _playerHud.UpdateWeaponAmmoText(_localWeaponController.CurrentAmmo,
                _localWeaponController.CurrentMagSize, _localWeaponController.CurrentReserveAmmo,
                _localWeaponController.IsReloading);

            if (_fireModeText != null)
            {
                if (weaponData.IsAutomatic) _fireModeText.SetText("<color=#FF9A26>AUTO</color>");
                else _fireModeText.SetText("<color=#38BDF8>SEMI</color>");
            }
        }

        private void UpdateSlotBadges()

        {

            if (_localWeaponController == null) return;

            int currentSlot = _localWeaponController.CurrentWeaponIndex;

            if (_playerHud != null)

            {

                _playerHud.SetActiveWeaponSlot(currentSlot);
                _playerHud.SetWeaponSlotAvailability(_localWeaponController.AvailableWeapons.Count > 1);

            }

            else

            {

            Color activeBadgeCol = new Color(0.12f, 0.45f, 0.75f, 0.95f);

            Color dimBadgeCol = new Color(0.10f, 0.12f, 0.18f, 0.85f);

            if (_slot1Badge != null) _slot1Badge.color = (currentSlot == 0) ? activeBadgeCol : dimBadgeCol;

            if (_slot2Badge != null) _slot2Badge.color = (currentSlot == 1) ? activeBadgeCol : dimBadgeCol;

            if (_slot1Text != null) _slot1Text.color = (currentSlot == 0) ? Color.white : new Color(0.6f, 0.65f, 0.75f);

            if (_slot2Text != null) _slot2Text.color = (currentSlot == 1) ? Color.white : new Color(0.6f, 0.65f, 0.75f);

            }

            if (_fireModeText != null)

            {

                if (_localWeaponController.CurrentWeaponData != null && _localWeaponController.CurrentWeaponData.IsAutomatic)

                {

                    _fireModeText.SetText("<color=#FF9A26>AUTO</color>");

                }

                else

                {

                    _fireModeText.SetText("<color=#38BDF8>SEMI</color>");

                }

            }

        }

        private void HandleReloadStateChanged(bool isReloading)
        {
            if (!_playerHud) RefreshCompactWeaponHud();

            if (_localWeaponController != null && _playerHud != null)
            {
                _playerHud.UpdateWeaponAmmoText(_localWeaponController.CurrentAmmo,
                    _localWeaponController.CurrentMagSize, _localWeaponController.CurrentReserveAmmo,
                    isReloading);
            }

            if (_reloadPromptText != null)

            {

                _reloadPromptText.gameObject.SetActive(isReloading);

                if (isReloading)

                {

                    _reloadPromptText.text = "RELOADING...";

                }

            }

        }

        public void ShowHitmarker(bool isHeadshot)

        {

            if (_hitmarkerCoroutine != null)

            {

                StopCoroutine(_hitmarkerCoroutine);

            }

            _hitmarkerCoroutine = StartCoroutine(HitmarkerRoutine(isHeadshot));

        }

        private IEnumerator HitmarkerRoutine(bool isHeadshot)

        {

            if (_hitmarkerImage != null)

            {

                _hitmarkerImage.gameObject.SetActive(true);

                _hitmarkerImage.color = isHeadshot ? Color.red : Color.white;

            }

            if (_crosshairImage != null)

            {

                _crosshairImage.color = isHeadshot ? Color.red : Color.yellow;

            }

            yield return new WaitForSeconds(0.1f);

            if (_hitmarkerImage != null)

            {

                _hitmarkerImage.gameObject.SetActive(false);

            }

            if (_crosshairImage != null)

            {

                _crosshairImage.color = new Color(1f, 1f, 1f, 0.85f);

            }

        }

        private void HandleRevivePromptChanged(string prompt)

        {

            if (_revivePromptPanel != null)

            {

                _revivePromptPanel.SetActive(!string.IsNullOrEmpty(prompt));

            }

            if (_revivePromptText != null && !string.IsNullOrEmpty(prompt))

            {

                _revivePromptText.text = prompt;

            }

        }

        private void HandleReviveProgressChanged(float current, float max)

        {

            if (_reviveProgressBar != null)

            {

                _reviveProgressBar.gameObject.SetActive(current > 0.05f);

                _reviveProgressBar.maxValue = max;

                _reviveProgressBar.value = current;

            }

        }

        public void TogglePauseMenu()

        {

            // Tránh rơi vào trạng thái Pause vô hình khi Prefab chưa gắn PauseMenuPanel
            if (!_isPaused && _pauseMenuPanel == null)
            {
                return;
            }

            _isPaused = !_isPaused;

            if (_pauseMenuPanel != null)

            {

                _pauseMenuPanel.SetActive(_isPaused);

            }

            if (UIHudRoot.Instance != null)
            {
                if (!_isPaused)
                {
                    UIHudRoot.Instance.OnModalClosed(true);
                }
                else
                {
                    UIHudRoot.Instance.RefreshPlayerHudVisibility();
                }
            }

            if (_isPaused)
            {
                if (PlayerMovement.LocalInstance != null)
                {
                    PlayerMovement.LocalInstance.SetCursorLock(false);
                }
                else
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
            }
            else if (UIHudRoot.Instance == null)
            {
                if (PlayerMovement.LocalInstance != null)
                {
                    PlayerMovement.LocalInstance.SetCursorLock(true);
                }
                else
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }

        }

        public void ResumeGame()

        {

            _isPaused = false;

            if (_pauseMenuPanel != null)

            {

                _pauseMenuPanel.SetActive(false);

            }

            if (UIHudRoot.Instance != null)
            {
                UIHudRoot.Instance.OnModalClosed(true);
            }
            else if (PlayerMovement.LocalInstance != null)
            {
                PlayerMovement.LocalInstance.SetCursorLock(true);
            }
            else
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

        }

        public void LeaveGame()

        {

            Cursor.lockState = CursorLockMode.None;

            Cursor.visible = true;

            if (NetworkConnectManager.Instance != null)

            {

                NetworkConnectManager.Instance.Disconnect();

            }

        }

        private void UpdatePlayerInfo()

        {

            if (_playerInfoText != null && NetworkManager.Singleton != null)

            {

                ulong localId = NetworkManager.Singleton.LocalClientId;

                bool isHost = NetworkManager.Singleton.IsServer;

                _playerInfoText.text = $"ID: #{localId} {(isHost ? "[Host]" : "[Client]")}";

            }

        }

        private GameObject FindInHierarchy(Transform parent, string targetName)

        {

            if (parent == null) return null;

            if (parent.name == targetName) return parent.gameObject;

            for (int i = 0; i < parent.childCount; i++)

            {

                var result = FindInHierarchy(parent.GetChild(i), targetName);

                if (result != null) return result;

            }

            return null;

        }

        private T FindComponentInHierarchy<T>(Transform parent, string targetName) where T : Component

        {

            var obj = FindInHierarchy(parent, targetName);

            return obj != null ? obj.GetComponent<T>() : null;

        }

    }

}

