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
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Hellfire.UI
{
    [DisallowMultipleComponent]
    public class GameplayHUD : MonoBehaviour
    {
        [Header("Crosshair & Hitmarker (Mục 16.7)")]
        [SerializeField] private GameObject _crosshairObject;
        [SerializeField] private Image _crosshairImage;
        [SerializeField] private Image _hitmarkerImage;
        [SerializeField] private TextMeshProUGUI _killConfirmText;

        [Header("Combat Feedback: Damage Vignette & Direction (Mục 16.7)")]
        [SerializeField] private Image _damageVignetteImage;
        [SerializeField] private RectTransform _damageIndicatorArrow;
        private Sprite _damageVignetteSprite;
        private Texture2D _damageVignetteMask;

        [Header("Combat Feedback Audio (Mục 16.7)")]
        [SerializeField] private AudioSource _combatAudioSource;
        [SerializeField] private AudioClip _hitSound;
        [SerializeField] private AudioClip _headshotSound;
        [SerializeField] private AudioClip _killSound;
        [SerializeField] private AudioClip _heartbeatSound;

        [Header("Health & Status UI")]
        [SerializeField] private Slider _healthSlider;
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

        [Header("Revive Interaction UI")]
        [SerializeField] private GameObject _revivePromptPanel;

        [Header("Teammate HUD & Markers (Mục 16.2 & 16.3)")]
        [SerializeField] private TeammateHUDPanel _teammatePanel;
        [SerializeField] private TeammateMarkerManager _teammateMarkerManager;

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

        [Header("Souls (Mục 17.7)")]
        [SerializeField] private TextMeshProUGUI _soulsText;

        [SerializeField] private TextMeshProUGUI _floorText;
        private GameManager _floorGameManager;
        private TextMeshProUGUI _staminaText;
        private RectTransform _staminaFill;
        private int _lastStaminaPercent = -1;
        private int _lastDownedSeconds = -1;
        private int _lastShieldTenths = -1;

        [Header("Dungeon Map (Mục 16.8)")]
        [SerializeField] private DungeonMapUI _dungeonMapUI;

        [Header("Match Summary Stats (Mục 16.11)")]
        [SerializeField] private TextMeshProUGUI _victoryStatsText;
        [SerializeField] private TextMeshProUGUI _gameOverStatsText;

        private bool _isPaused;
        private bool _showingOutcome;
        private GameObject _pauseBox;
        private GameObject _pauseSettings;
        private Button _pauseSettingsButton;
        private static GameplayHUD _activeHud;
        private static int _overlayInputFrame = -1;
        internal static Canvas InteractionCanvas => _activeHud == null ? null : _activeHud.GetComponentInParent<Canvas>();
        public static bool HandlesPause => _activeHud != null;
        internal static bool BlocksPauseOrMapInput => _activeHud != null &&
            (_activeHud._isPaused || _activeHud._showingOutcome ||
                (_activeHud._dungeonMapUI != null ? _activeHud._dungeonMapUI.IsMapOpen : DungeonMapUI.Instance?.IsMapOpen == true));
        public static bool BlocksGameplayInput => BlocksPauseOrMapInput || PlayerStats.IsFacilityOpen ||
            (ShopModalUI.Instance != null && ShopModalUI.Instance.IsOpen) ||
            (ShrineChoiceModalUI.Instance != null && ShrineChoiceModalUI.Instance.IsOpen);

        internal static bool BlocksGameplayInputThisFrame
        {
            get
            {
                if (BlocksGameplayInput || _overlayInputFrame == Time.frameCount) return true;
                var keyboard = Keyboard.current;
                return keyboard != null &&
                    ((HandlesPause && keyboard.escapeKey.wasPressedThisFrame) ||
                     (DungeonMapUI.Instance != null && keyboard.tabKey.wasPressedThisFrame));
            }
        }

        internal static void RefreshOverlayCursor()
        {
            // A click or hotkey that dismisses a panel still belongs to the UI for this frame.
            _overlayInputFrame = Time.frameCount;
            var player = PlayerMovement.LocalInstance;
            bool locked = player != null && !BlocksGameplayInput && GameManager.Instance?.CanPlayerMove() != false;
            if (player != null)
            {
                player.SetCursorLock(locked);
            }
            else
            {
                Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
                Cursor.visible = !locked;
            }
        }
        private Health _localPlayerHealth;
        private NetworkObject _boundPlayer;
        private PlayerIdentity _localIdentity;
        private PlayerMovement _localMovement;
        private WeaponController _localWeaponController;
        private PlayerBuffManager _localBuffManager;
        private PlayerStats _localPlayerStats;
        private PlayerWallet _localPlayerWallet;
        private Coroutine _hitmarkerCoroutine;
        private Coroutine _buffToastCoroutine;
        private float _lastHeartbeatTime = 0f;

        private void UpdateSprintStamina()
        {
            if (_staminaText == null || _staminaFill == null) return;
            var movement = _localMovement;
            if (movement == null && GameModeHelper.IsOffline && PlayerMovement.LocalInstance is { } offline &&
                offline != null && offline.CanReadLocalInput)
                movement = offline;
            int percent = movement == null ? 100 : Mathf.RoundToInt(movement.StaminaFraction * 100f);
            bool visible = movement != null && !_isPaused && !_showingOutcome &&
                (_localPlayerHealth == null || (!_localPlayerHealth.IsDowned.Value && !_localPlayerHealth.IsDead.Value));
            if (_staminaText.gameObject.activeSelf != visible)
            {
                _staminaText.gameObject.SetActive(visible);
                _staminaFill.parent.gameObject.SetActive(visible);
            }
            if (!visible || percent == _lastStaminaPercent) return;
            _lastStaminaPercent = percent;
            _staminaFill.anchorMax = new Vector2(Mathf.Lerp(.09f, 1f, percent / 100f), .5f);
            _staminaText.SetText("Stamina {0:0}%", percent);
        }

        private void BuildStatusLabels(Transform root)
        {
            var left = new Vector2(0f, 0f);
            if (_armorText == null)
            {
                _armorText = (TextMeshProUGUI)InfernalTheme.Label(root, "ArmorText", "", 0, 0, 200, 32, 22);
                InfernalTheme.Place(_armorText.transform, left, 194, 164, 290, 30);
                _armorText.gameObject.SetActive(false);
            }

            if (_shieldIndicatorPanel == null)
            {
                _shieldTimerText = (TextMeshProUGUI)InfernalTheme.Label(root, "ShieldTimerText", "", 0, 0, 240, 32, 22);
                InfernalTheme.Place(_shieldTimerText.transform, left, 194, 197, 314, 31);
                _shieldIndicatorPanel = _shieldTimerText.gameObject;
            }

            if (_buffToastText == null)
                _buffToastText = (TextMeshProUGUI)InfernalTheme.Label(root, "BuffToastText", "", 0, -245, 960, 64, 26);
        }

        private void BuildStaminaMeter()
        {
            var health = InfernalTheme.Find(GetComponentInParent<Canvas>().transform, "HealthPanel");
            if (health == null || _staminaText == null) return;
            var centre = new Vector2(.5f, .5f);
            _staminaText.transform.SetParent(health, false);
            InfernalTheme.Place(_staminaText.transform, centre, 0, -19, 224, 29);
            InfernalTheme.Type(_staminaText, 19, InfernalTheme.Gold);
            var track = InfernalTheme.Ornament(health, "Meter", centre, 0, -41, 254, 15);
            track.preserveAspect = false;
            InfernalTheme.Paint(track.transform, "Meter", Color.white);
            var fill = new GameObject("StaminaFill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            _staminaFill = fill.rectTransform;
            _staminaFill.SetParent(track.transform, false);
            _staminaFill.anchorMin = new Vector2(0f, .5f);
            _staminaFill.anchorMax = new Vector2(1f, .5f);
            _staminaFill.offsetMin = new Vector2(12f, -3f);
            _staminaFill.offsetMax = new Vector2(-12f, 3f);
            fill.color = InfernalTheme.Gold;
            fill.raycastTarget = false;
        }

        private void Awake()
        {
            AutoResolveReferences();
        }

        private void Start()
        {
            if (_activeHud != null && _activeHud != this)
            {
                enabled = false;
                return;
            }
            _activeHud = this;
            AutoResolveReferences();
            var root = GetComponentInParent<Canvas>().transform;
            BuildStatusLabels(root);
            InfernalLayouts.Gameplay(root);
            BuildStaminaMeter();
            _pauseBox = InfernalTheme.Find(root, "PauseBox")?.gameObject;
            if (_pauseBox != null)
            {
                _pauseSettingsButton = InfernalTheme.ActionButton(_pauseBox.transform, "PauseSettingsButton",
                    "Settings", 0, -58, 352, 54);
                _pauseSettingsButton.onClick.AddListener(OpenPauseSettings);
            }
            RegisterButtonListeners();
            AttachButtonFeedbacks();

            if (_pauseMenuPanel != null) _pauseMenuPanel.SetActive(false);
            if (_hitmarkerImage != null) _hitmarkerImage.gameObject.SetActive(false);
            if (_killConfirmText != null) _killConfirmText.gameObject.SetActive(false);
            PrepareDamageVignette();
            if (_damageIndicatorArrow != null) _damageIndicatorArrow.gameObject.SetActive(false);
            if (_downedOverlayPanel != null) _downedOverlayPanel.SetActive(false);
            if (_revivePromptPanel != null) _revivePromptPanel.SetActive(false);
            var prompt = new GameObject("InteractionPrompt", typeof(RectTransform), typeof(InteractionPrompt));
            prompt.transform.SetParent(root, false);
            InfernalTheme.Place(prompt.transform, new Vector2(.5f, .5f), 0, -124, 256, 144);
            prompt.GetComponent<InteractionPrompt>().Initialize();
            if (_reloadPromptText != null) _reloadPromptText.gameObject.SetActive(false);
            if (_shieldIndicatorPanel != null) _shieldIndicatorPanel.SetActive(false);
            if (_buffToastText != null) _buffToastText.gameObject.SetActive(false);
            if (_victoryOverlayPanel != null) _victoryOverlayPanel.SetActive(false);
            if (_gameOverOverlayPanel != null) _gameOverOverlayPanel.SetActive(false);

            TryBindLocalPlayer();

            MatchSummaryManager.OnMatchSummaryReceived += HandleMatchSummaryReceived;
            BindGameManager();
        }

        private void AutoResolveReferences()
        {
            var canvas = GetComponentInParent<Canvas>();
            Transform root = canvas != null ? canvas.transform : transform.root;

            // Crosshair
            if (_crosshairObject == null) _crosshairObject = FindInHierarchy(root, "Crosshair");
            if (_crosshairImage == null && _crosshairObject != null) _crosshairImage = _crosshairObject.GetComponent<Image>();
            if (_hitmarkerImage == null) _hitmarkerImage = FindComponentInHierarchy<Image>(root, "Hitmarker");

            // Health & Armor
            if (_healthSlider == null) _healthSlider = FindComponentInHierarchy<Slider>(root, "HealthSlider");
            if (_healthText == null) _healthText = FindComponentInHierarchy<TextMeshProUGUI>(root, "HealthText");
            if (_armorText == null) _armorText = FindComponentInHierarchy<TextMeshProUGUI>(root, "ArmorText");
            if (_downedOverlayPanel == null) _downedOverlayPanel = FindInHierarchy(root, "DownedOverlayPanel");
            if (_downedTimerText == null) _downedTimerText = FindComponentInHierarchy<TextMeshProUGUI>(root, "DownedTimerText");

            // Shield & Buffs
            if (_shieldIndicatorPanel == null) _shieldIndicatorPanel = FindInHierarchy(root, "ShieldIndicatorPanel");
            if (_shieldTimerText == null) _shieldTimerText = FindComponentInHierarchy<TextMeshProUGUI>(root, "ShieldTimerText");
            if (_buffToastText == null) _buffToastText = FindComponentInHierarchy<TextMeshProUGUI>(root, "BuffToastText");

            // Weapon & Ammo
            if (_weaponNameText == null) _weaponNameText = FindComponentInHierarchy<TextMeshProUGUI>(root, "WeaponNameText");
            if (_ammoText == null) _ammoText = FindComponentInHierarchy<TextMeshProUGUI>(root, "AmmoText");
            if (_reloadPromptText == null) _reloadPromptText = FindComponentInHierarchy<TextMeshProUGUI>(root, "ReloadPromptText");

            // Revive
            if (_revivePromptPanel == null) _revivePromptPanel = FindInHierarchy(root, "RevivePromptPanel");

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

            if (canvas != null)
            {
                if (_victoryOverlayPanel == null)
                    _victoryOverlayPanel = CreateOutcomePanel(root, "Victory", "Victory",
                        out _victoryReturnButton, out _victoryWaitingText);
                if (_gameOverOverlayPanel == null)
                    _gameOverOverlayPanel = CreateOutcomePanel(root, "GameOver", "Game Over",
                        out _gameOverReturnButton, out _gameOverWaitingText);
            }

            // Souls Counter (Mục 17.7)
            if (_soulsText == null) _soulsText = FindComponentInHierarchy<TextMeshProUGUI>(root, "SoulsText");
            if (_soulsText == null && canvas != null)
            {
                _soulsText = CreateSoulsText(canvas.transform);
            }

            if (_floorText == null && canvas != null)
            {
                var floorObj = new GameObject("FloorText", typeof(RectTransform), typeof(TextMeshProUGUI));
                floorObj.transform.SetParent(canvas.transform, false);
                _floorText = floorObj.GetComponent<TextMeshProUGUI>();
                _floorText.fontSize = 22f; _floorText.color = new Color(.85f, .85f, .85f);
                _floorText.raycastTarget = false;
                var rect = floorObj.GetComponent<RectTransform>();
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 1);
                rect.anchoredPosition = new Vector2(-25, -60); rect.sizeDelta = new Vector2(150, 35);
                _floorText.alignment = TextAlignmentOptions.TopRight;
            }

            if (_staminaText == null && canvas != null)
            {
                var label = new GameObject("StaminaText", typeof(RectTransform), typeof(TextMeshProUGUI));
                label.transform.SetParent(canvas.transform, false);
                _staminaText = label.GetComponent<TextMeshProUGUI>();
                _staminaText.fontSize = 19f;
                _staminaText.color = new Color(.88f, .83f, .64f);
                _staminaText.raycastTarget = false;
                _staminaText.alignment = TextAlignmentOptions.Bottom;
                var rect = _staminaText.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 0f);
                rect.anchoredPosition = new Vector2(0f, 24f);
                rect.sizeDelta = new Vector2(180f, 29f);
                label.SetActive(false);
            }

            // Teammate Panel (Mục 16.2)
            if (_teammatePanel == null)
            {
                _teammatePanel = FindComponentInHierarchy<TeammateHUDPanel>(root, "TeammatePanel");
                if (_teammatePanel == null)
                {
                    var panelObj = new GameObject("TeammatePanel", typeof(RectTransform), typeof(TeammateHUDPanel));
                    panelObj.transform.SetParent(root, false);
                    var pRect = panelObj.GetComponent<RectTransform>();
                    pRect.anchorMin = pRect.anchorMax = Vector2.up;
                    pRect.pivot = Vector2.up;
                    pRect.anchoredPosition = new Vector2(36f, -85f);
                    pRect.sizeDelta = new Vector2(222f, 174f);

                    var vlg = panelObj.AddComponent<VerticalLayoutGroup>();
                    vlg.spacing = 7f;
                    vlg.childControlWidth = true;
                    vlg.childControlHeight = false;
                    vlg.childForceExpandWidth = true;
                    vlg.childForceExpandHeight = false;

                    _teammatePanel = panelObj.GetComponent<TeammateHUDPanel>();
                }
            }

            // Teammate Markers (Mục 16.3)
            if (_teammateMarkerManager == null)
            {
                _teammateMarkerManager = FindComponentInHierarchy<TeammateMarkerManager>(root, "TeammateMarkerManager");
                if (_teammateMarkerManager == null)
                {
                    var markerObj = new GameObject("TeammateMarkerManager", typeof(RectTransform), typeof(TeammateMarkerManager));
                    markerObj.transform.SetParent(root, false);
                    var mRect = markerObj.GetComponent<RectTransform>();
                    mRect.anchorMin = Vector2.zero;
                    mRect.anchorMax = Vector2.one;
                    mRect.offsetMin = Vector2.zero;
                    mRect.offsetMax = Vector2.zero;

                    _teammateMarkerManager = markerObj.GetComponent<TeammateMarkerManager>();
                }
            }

            // Damage Vignette & Indicator (Mục 16.7)
            if (_damageVignetteImage == null)
            {
                var vigObj = new GameObject("DamageVignette", typeof(RectTransform), typeof(Image));
                vigObj.transform.SetParent(root, false);
                vigObj.transform.SetAsFirstSibling(); // Đặt sau cùng trong Canvas để không che UI khác
                var vRect = vigObj.GetComponent<RectTransform>();
                vRect.anchorMin = Vector2.zero;
                vRect.anchorMax = Vector2.one;
                vRect.offsetMin = Vector2.zero;
                vRect.offsetMax = Vector2.zero;
                _damageVignetteImage = vigObj.GetComponent<Image>();
                _damageVignetteImage.color = new Color(1f, 0f, 0f, 0f);
                _damageVignetteImage.raycastTarget = false;
            }

            if (_damageIndicatorArrow == null)
            {
                var arrowObj = new GameObject("DamageIndicatorArrow", typeof(RectTransform), typeof(Image));
                arrowObj.transform.SetParent(root, false);
                _damageIndicatorArrow = arrowObj.GetComponent<RectTransform>();
                _damageIndicatorArrow.sizeDelta = new Vector2(32f, 32f);
                _damageIndicatorArrow.anchoredPosition = new Vector2(0f, 120f);
                var arrowImg = arrowObj.GetComponent<Image>();
                arrowImg.color = new Color(1f, 0.1f, 0.1f, 0.9f);
                arrowImg.raycastTarget = false;
                arrowObj.SetActive(false);
            }

            // Boss Health Bar UI (Mục 16.6)
            var bossUI = root.GetComponentInChildren<BossHealthBarUI>(true);
            if (bossUI == null)
            {
                var bObj = new GameObject("BossHealthBarUI", typeof(RectTransform), typeof(BossHealthBarUI));
                bObj.transform.SetParent(root, false);
            }

            // Dungeon Map UI (Mục 16.8)
            if (_dungeonMapUI == null)
            {
                _dungeonMapUI = GetComponentInChildren<DungeonMapUI>(true);
                if (_dungeonMapUI == null)
                {
                    var mapObj = new GameObject("DungeonMapUI", typeof(RectTransform), typeof(DungeonMapUI));
                    mapObj.transform.SetParent(root, false);
                    _dungeonMapUI = mapObj.GetComponent<DungeonMapUI>();
                }
            }

            // Match Summary Stats Text (Mục 16.11)
            if (_victoryStatsText == null && _victoryOverlayPanel != null)
            {
                _victoryStatsText = FindComponentInHierarchy<TextMeshProUGUI>(_victoryOverlayPanel.transform, "VictoryStatsText");
                if (_victoryStatsText == null)
                {
                    var sObj = new GameObject("VictoryStatsText", typeof(RectTransform), typeof(TextMeshProUGUI));
                    sObj.transform.SetParent(_victoryOverlayPanel.transform, false);
                    var sRect = sObj.GetComponent<RectTransform>();
                    sRect.anchorMin = new Vector2(0.5f, 0.45f);
                    sRect.anchorMax = new Vector2(0.5f, 0.45f);
                    sRect.sizeDelta = new Vector2(850f, 220f);
                    _victoryStatsText = sObj.GetComponent<TextMeshProUGUI>();
                    _victoryStatsText.fontSize = 17;
                    _victoryStatsText.alignment = TextAlignmentOptions.Center;
                }
            }

            if (_gameOverStatsText == null && _gameOverOverlayPanel != null)
            {
                _gameOverStatsText = FindComponentInHierarchy<TextMeshProUGUI>(_gameOverOverlayPanel.transform, "GameOverStatsText");
                if (_gameOverStatsText == null)
                {
                    var sObj = new GameObject("GameOverStatsText", typeof(RectTransform), typeof(TextMeshProUGUI));
                    sObj.transform.SetParent(_gameOverOverlayPanel.transform, false);
                    var sRect = sObj.GetComponent<RectTransform>();
                    sRect.anchorMin = new Vector2(0.5f, 0.45f);
                    sRect.anchorMax = new Vector2(0.5f, 0.45f);
                    sRect.sizeDelta = new Vector2(850f, 220f);
                    _gameOverStatsText = sObj.GetComponent<TextMeshProUGUI>();
                    _gameOverStatsText.fontSize = 17;
                    _gameOverStatsText.alignment = TextAlignmentOptions.Center;
                }
            }

            // AudioSource cho phản hồi chiến đấu (Mục 16.7)
            if (_combatAudioSource == null)
            {
                _combatAudioSource = GetComponent<AudioSource>();
                if (_combatAudioSource == null)
                {
                    _combatAudioSource = gameObject.AddComponent<AudioSource>();
                    _combatAudioSource.playOnAwake = false;
                    _combatAudioSource.spatialBlend = 0f;
                }
            }
            InitProceduralAudioClips();
        }

        private static GameObject CreateOutcomePanel(Transform root, string prefix, string title,
            out Button returnButton, out TextMeshProUGUI waitingText)
        {
            var panel = new GameObject(prefix + "OverlayPanel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);
            var panelRect = (RectTransform)panel.transform;
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = panelRect.offsetMax = Vector2.zero;
            panel.GetComponent<Image>().color = new Color(.035f, .03f, .035f, .94f);
            AddOutcomeLabel(panel.transform, prefix + "Title", title, new Vector2(.5f, .72f),
                new Vector2(360f, 62f), 40f);
            var buttonObject = new GameObject(prefix + "ReturnButton", typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(panel.transform, false);
            AnchorOutcomeElement((RectTransform)buttonObject.transform, new Vector2(.5f, .19f), new Vector2(260f, 54f));
            var buttonImage = buttonObject.GetComponent<Image>();
            buttonImage.color = new Color(.53f, .25f, .12f);
            returnButton = buttonObject.GetComponent<Button>();
            returnButton.targetGraphic = buttonImage;
            AddOutcomeLabel(buttonObject.transform, "Label", "Return to Lobby", new Vector2(.5f, .5f), new Vector2(250f, 50f), 25f);
            waitingText = AddOutcomeLabel(panel.transform, prefix + "WaitingText", "Waiting for the host",
                new Vector2(.5f, .19f), new Vector2(360f, 50f), 22f);
            panel.SetActive(false);
            return panel;
        }

        private static TextMeshProUGUI AddOutcomeLabel(Transform parent, string name, string value,
            Vector2 anchor, Vector2 size, float fontSize)
        {
            var label = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            label.transform.SetParent(parent, false);
            var text = label.GetComponent<TextMeshProUGUI>();
            AnchorOutcomeElement(text.rectTransform, anchor, size);
            text.text = value;
            text.fontSize = fontSize;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }

        private static void AnchorOutcomeElement(RectTransform rect, Vector2 anchor, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
        }

        private TextMeshProUGUI CreateSoulsText(Transform root)
        {
            var obj = new GameObject("SoulsText");
            obj.transform.SetParent(root, false);
            var rect = obj.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-30f, -30f);
            rect.sizeDelta = new Vector2(250f, 40f);

            var tmp = obj.AddComponent<TextMeshProUGUI>();
            tmp.text = "Souls 0";
            tmp.fontSize = 22f;
            tmp.color = new Color(0.4f, 0.9f, 1f);
            tmp.alignment = TextAlignmentOptions.TopRight;
            tmp.fontStyle = FontStyles.Bold;
            return tmp;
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
            BindGameManager();
            TryBindLocalPlayer();
            UpdateSprintStamina();
            UpdateLowHealthPulse();

            // Cập nhật bộ đếm thời gian gục (Downed)
            if (_localPlayerHealth != null && _localPlayerHealth.IsDowned.Value &&
                GameManager.Instance?.CanPlayerMove() != false && !_showingOutcome)
            {
                if (_downedOverlayPanel != null && !_downedOverlayPanel.activeSelf)
                {
                    _downedOverlayPanel.SetActive(true);
                }
                if (_downedTimerText != null)
                {
                    int secondsLeft = Mathf.CeilToInt(_localPlayerHealth.DownedTimer.Value);
                    if (secondsLeft != _lastDownedSeconds)
                    {
                        _lastDownedSeconds = secondsLeft;
                        _downedTimerText.SetText("Downed | {0:0}s to revive", secondsLeft);
                    }
                }
            }
            else
            {
                if (_downedOverlayPanel != null && _downedOverlayPanel.activeSelf)
                {
                    _downedOverlayPanel.SetActive(false);
                }
                _lastDownedSeconds = -1;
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
                    int tenths = Mathf.RoundToInt(_localBuffManager.ShieldTimeRemaining * 10f);
                    if (tenths != _lastShieldTenths)
                    {
                        _lastShieldTenths = tenths;
                        _shieldTimerText.SetText("Shield {0:1}s", tenths * .1f);
                    }
                }
            }
            else
            {
                if (_shieldIndicatorPanel != null && _shieldIndicatorPanel.activeSelf)
                {
                    _shieldIndicatorPanel.SetActive(false);
                }
                _lastShieldTenths = -1;
            }

            // Phím ESC mở Pause Menu (Mục 7)
            if (!PlayerStats.IsFacilityOpen && UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (_isPaused && _pauseSettings != null && _pauseSettings.activeSelf)
                {
                    ClosePauseSettings();
                    return;
                }
                if (ShopModalUI.Instance != null && ShopModalUI.Instance.IsOpen)
                {
                    ShopModalUI.Instance.CloseModal();
                    return;
                }
                if (ShrineChoiceModalUI.Instance != null && ShrineChoiceModalUI.Instance.IsOpen)
                {
                    ShrineChoiceModalUI.Instance.CloseModal();
                    return;
                }
                if (DungeonMapUI.Instance?.IsMapOpen == true)
                {
                    DungeonMapUI.Instance.CloseMap();
                    return;
                }
                if (!_showingOutcome && GameManager.Instance?.CanPlayerMove() != false)
                {
                    TogglePauseMenu();
                }
            }
        }

        private void TryBindLocalPlayer()
        {
            var localPlayer = NetworkManager.Singleton?.LocalClient?.PlayerObject;
            if (localPlayer == null || !localPlayer.IsSpawned || !localPlayer.IsOwner) localPlayer = null;
            if (ReferenceEquals(_boundPlayer, localPlayer)) return;
            if (!ReferenceEquals(_boundPlayer, null))
            {
                ShopModalUI.Instance?.CloseModal();
                ShrineChoiceModalUI.Instance?.CloseModal();
            }
            UnbindLocalPlayer();
            _boundPlayer = localPlayer;
            ResetLocalPresentation();
            if (localPlayer == null) return;

            _localMovement = localPlayer.GetComponent<PlayerMovement>();
            _localIdentity = localPlayer.GetComponent<PlayerIdentity>();
            if (_localIdentity != null)
            {
                _localIdentity.PlayerName.OnValueChanged += HandleLocalNameChanged;
                UpdatePlayerInfo();
            }

            if (_localPlayerHealth == null)
            {
                _localPlayerHealth = localPlayer.GetComponent<Health>();
                if (_localPlayerHealth != null)
                {
                    _localPlayerHealth.OnHealthChanged += HandleHealthChanged;
                    _localPlayerHealth.OnDownedStateChanged += HandleDownedChanged;
                    _localPlayerHealth.OnPlayerAttackedBy += HandlePlayerAttacked;
                    HandleHealthChanged(_localPlayerHealth.CurrentHealth.Value, _localPlayerHealth.MaxHealth);
                    HandleDownedChanged(_localPlayerHealth.IsDowned.Value);
                }
            }

            if (_localWeaponController == null)
            {
                _localWeaponController = localPlayer.GetComponent<WeaponController>();
                if (_localWeaponController != null)
                {
                    _localWeaponController.OnAmmoChanged += HandleAmmoChanged;
                    _localWeaponController.OnWeaponChanged += HandleWeaponChanged;
                    _localWeaponController.OnReloadStateChanged += HandleReloadStateChanged;
                    _localWeaponController.OnHitTargetConfirmed += ShowHitmarker;
                    _localWeaponController.OnKillConfirmed += ShowKillConfirmation;

                    if (_localWeaponController.CurrentWeaponData != null)
                    {
                        HandleWeaponChanged(_localWeaponController.CurrentWeaponData.WeaponName);
                        HandleAmmoChanged(_localWeaponController.CurrentAmmo, _localWeaponController.CurrentWeaponData.MagSize);
                    }
                    HandleReloadStateChanged(_localWeaponController.IsReloading);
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

            if (_localPlayerWallet == null)
            {
                _localPlayerWallet = localPlayer.GetComponent<PlayerWallet>();
                if (_localPlayerWallet != null)
                {
                    _localPlayerWallet.OnSoulsChanged += HandleSoulsChanged;
                    HandleSoulsChanged(_localPlayerWallet.Souls.Value);
                }
            }
        }

        private void HandleSoulsChanged(int currentSouls)
        {
            if (_soulsText != null)
            {
                _soulsText.text = $"Souls {currentSouls}";
            }
        }

        private void HandlePowerUpApplied(PowerUpType type, float value)
        {
            string msg = string.Empty;
            switch (type)
            {
                case PowerUpType.MaxHealthUp:
                    msg = $"<color=#00FF88>+{value} Max Health and full heal</color>";
                    break;
                case PowerUpType.SwiftBoots:
                    msg = $"<color=#00FFFF>+{(value * 100):0}% Move Speed</color>";
                    break;
                case PowerUpType.BerserkerCharm:
                    msg = $"<color=#FF4444>+{(value * 100):0}% Weapon Damage</color>";
                    break;
                case PowerUpType.GuardianShield:
                    msg = "<color=#FFFF00>Guardian Shield: 8s of immunity</color>";
                    break;
            }

            ShowBuffToast(msg);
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
            bool outcome = next is GameState.Victory or GameState.GameOver;
            bool wasShowingOutcome = _showingOutcome;
            _showingOutcome = outcome;
            if (outcome || next is GameState.Lobby or GameState.Generating)
            {
                ClosePauseSettings();
                _isPaused = false;
                if (_pauseMenuPanel != null) _pauseMenuPanel.SetActive(false);
                ShopModalUI.Instance?.CloseModal();
                ShrineChoiceModalUI.Instance?.CloseModal();
                DungeonMapUI.Instance?.CloseMap();
            }

            if (next == GameState.Victory)
            {
                ShowOutcomePanel(_victoryOverlayPanel);
                if (_gameOverOverlayPanel != null) _gameOverOverlayPanel.SetActive(false);

                if (_victoryReturnButton != null)
                {
                    _victoryReturnButton.gameObject.SetActive(isHost);
                    if (_victoryReturnButton.GetComponentInChildren<TMP_Text>(true) is { } label)
                        label.text = GameManager.Instance?.NextChapter == true ? "Continue Campaign" : "Return to Lobby";
                }
                if (_victoryWaitingText != null) _victoryWaitingText.gameObject.SetActive(!isHost);
                if (isHost) InfernalTheme.Focus(_victoryReturnButton);
            }
            else if (next == GameState.GameOver)
            {
                ShowOutcomePanel(_gameOverOverlayPanel);
                if (_victoryOverlayPanel != null) _victoryOverlayPanel.SetActive(false);

                if (_gameOverReturnButton != null) _gameOverReturnButton.gameObject.SetActive(isHost);
                if (_gameOverWaitingText != null) _gameOverWaitingText.gameObject.SetActive(!isHost);
                if (isHost) InfernalTheme.Focus(_gameOverReturnButton);
            }
            else
            {
                if (_victoryOverlayPanel != null) _victoryOverlayPanel.SetActive(false);
                if (_gameOverOverlayPanel != null) _gameOverOverlayPanel.SetActive(false);
            }
            if (outcome || wasShowingOutcome || next is GameState.Lobby or GameState.Generating ||
                prev == GameState.Generating)
                RefreshOverlayCursor();
        }

        private void ShowOutcomePanel(GameObject panel)
        {
            if (_pauseMenuPanel != null) _pauseMenuPanel.SetActive(false);
            _isPaused = false;
            if (panel == null) return;
            panel.transform.SetAsLastSibling();
            panel.SetActive(true);
        }

        private void ReturnToLobbyFromHUD()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.ReturnToLobby();
            }
        }

        private void BindGameManager()
        {
            var manager = GameManager.Instance;
            if (_floorGameManager == manager) return;
            if (_floorGameManager != null)
            {
                _floorGameManager.CurrentFloor.OnValueChanged -= UpdateFloorLabel;
                _floorGameManager.OnGameStateChanged -= HandleGameStateChanged;
            }
            _floorGameManager = manager;
            if (_floorGameManager != null)
            {
                _floorGameManager.CurrentFloor.OnValueChanged += UpdateFloorLabel;
                _floorGameManager.OnGameStateChanged += HandleGameStateChanged;
                UpdateFloorLabel(0, _floorGameManager.CurrentFloor.Value);
                HandleGameStateChanged(GameState.Lobby, _floorGameManager.CurrentState.Value);
            }
        }

        private void UpdateFloorLabel(int previous, int current)
        {
            if (_floorText != null) _floorText.text = $"Floor {current}";
        }

        private void OnDestroy()
        {
            if (_damageVignetteSprite != null) Destroy(_damageVignetteSprite);
            if (_damageVignetteMask != null) Destroy(_damageVignetteMask);
            if (_activeHud == this) _activeHud = null;
            if (_floorGameManager != null)
            {
                _floorGameManager.CurrentFloor.OnValueChanged -= UpdateFloorLabel;
                _floorGameManager.OnGameStateChanged -= HandleGameStateChanged;
            }
            UnbindLocalPlayer();
            MatchSummaryManager.OnMatchSummaryReceived -= HandleMatchSummaryReceived;
        }

        private void UnbindLocalPlayer()
        {
            if (!ReferenceEquals(_localIdentity, null))
                _localIdentity.PlayerName.OnValueChanged -= HandleLocalNameChanged;
            if (!ReferenceEquals(_localPlayerHealth, null))
            {
                _localPlayerHealth.OnHealthChanged -= HandleHealthChanged;
                _localPlayerHealth.OnDownedStateChanged -= HandleDownedChanged;
                _localPlayerHealth.OnPlayerAttackedBy -= HandlePlayerAttacked;
            }

            if (!ReferenceEquals(_localWeaponController, null))
            {
                _localWeaponController.OnAmmoChanged -= HandleAmmoChanged;
                _localWeaponController.OnWeaponChanged -= HandleWeaponChanged;
                _localWeaponController.OnReloadStateChanged -= HandleReloadStateChanged;
                _localWeaponController.OnHitTargetConfirmed -= ShowHitmarker;
                _localWeaponController.OnKillConfirmed -= ShowKillConfirmation;
            }

            if (!ReferenceEquals(_localBuffManager, null))
            {
                _localBuffManager.OnPowerUpApplied -= HandlePowerUpApplied;
            }

            if (!ReferenceEquals(_localPlayerStats, null))
            {
                _localPlayerStats.OnStatsChanged -= HandlePlayerStatsChanged;
            }

            if (!ReferenceEquals(_localPlayerWallet, null))
            {
                _localPlayerWallet.OnSoulsChanged -= HandleSoulsChanged;
            }

            _boundPlayer = null;
            _localIdentity = null;
            _localMovement = null;
            _localPlayerHealth = null;
            _localWeaponController = null;
            _localBuffManager = null;
            _localPlayerStats = null;
            _localPlayerWallet = null;
        }

        private void ResetLocalPresentation()
        {
            HandleHealthChanged(0, 0);
            HandlePlayerStatsChanged(0, 0, 1);
            HandleSoulsChanged(0);
            HandleWeaponChanged(string.Empty);
            HandleAmmoChanged(0, 0);
            HandleReloadStateChanged(false);
            HandleDownedChanged(false);
            if (_playerInfoText != null) _playerInfoText.text = string.Empty;
            if (_hitmarkerCoroutine != null) StopCoroutine(_hitmarkerCoroutine);
            if (_buffToastCoroutine != null) StopCoroutine(_buffToastCoroutine);
            if (_damageVignetteCoroutine != null) StopCoroutine(_damageVignetteCoroutine);
            _hitmarkerCoroutine = _buffToastCoroutine = _damageVignetteCoroutine = null;
            if (_hitmarkerImage != null) _hitmarkerImage.gameObject.SetActive(false);
            if (_killConfirmText != null) _killConfirmText.gameObject.SetActive(false);
            if (_buffToastText != null) _buffToastText.gameObject.SetActive(false);
            if (_damageIndicatorArrow != null) _damageIndicatorArrow.gameObject.SetActive(false);
            SetDamageVignette(0f);
            _lastStaminaPercent = _lastShieldTenths = _lastDownedSeconds = -1;
            _lastHeartbeatTime = 0f;
        }

        private void HandleMatchSummaryReceived(PlayerMatchStats[] stats, float duration)
        {
            int mins = Mathf.FloorToInt(duration / 60f);
            int secs = Mathf.FloorToInt(duration % 60f);
            UpdateOutcomeStats(_victoryStatsText, stats, mins, secs);
            UpdateOutcomeStats(_gameOverStatsText, stats, mins, secs);
        }

        private static void UpdateOutcomeStats(TextMeshProUGUI duration, PlayerMatchStats[] stats, int mins, int secs)
        {
            if (duration == null) return;
            duration.text = $"Time {mins:00}:{secs:00}";

            var panel = duration.transform.parent;
            if (InfernalTheme.Find(panel, "ResultHeading0") != null) return;
            string[] headings = { "Player", "Kills", "Damage", "Revives", "Downs" };
            float[] x = { -293f, -100f, 64f, 218f, 347f };
            float[] w = { 260f, 110f, 150f, 90f, 130f };
            for (int column = 0; column < headings.Length; column++)
            {
                var heading = InfernalTheme.Label(panel, "ResultHeading" + column, headings[column], x[column], 26, w[column], 34, 20);
                InfernalTheme.Type(heading, 20, InfernalTheme.Gold, true);
            }

            for (int row = 0; row < stats.Length; row++)
            {
                var player = stats[row];
                float y = -14 - row * 34f;
                var stripe = new GameObject("ResultRow" + row, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                stripe.transform.SetParent(panel, false);
                InfernalTheme.Place(stripe.transform, new Vector2(.5f, .5f), 0, y, 864, 32);
                stripe.color = new Color(.87f, .74f, .58f, row % 2 == 0 ? .09f : .045f);
                stripe.raycastTarget = false;
                string[] cells = { $"[P{player.ColorIndex + 1}] {InfernalTheme.DisplayName(player.PlayerName.ToString())}", player.Kills.ToString(),
                    Mathf.RoundToInt(player.DamageDealt).ToString(), player.Revives.ToString(), player.TimesDowned.ToString() };
                for (int column = 0; column < cells.Length; column++)
                {
                    var cell = InfernalTheme.Label(panel, $"ResultCell{row}_{column}", cells[column],
                        x[column], y, w[column], 32, 22);
                    cell.richText = false;
                    cell.overflowMode = TextOverflowModes.Ellipsis;
                }
            }
        }

        private void HandlePlayerStatsChanged(float bonusHealth, float armor, float speedMultiplier)
        {
            if (_armorText != null)
            {
                _armorText.text = $"Armor {Mathf.RoundToInt(armor)} / {Mathf.RoundToInt(PlayerStats.MaxArmorCap)}";
                _armorText.gameObject.SetActive(armor > 0f);
            }
        }

        private void HandleHealthChanged(float current, float max)
        {
            if (_healthSlider != null)
            {
                _healthSlider.maxValue = max;
                _healthSlider.value = current;
            }

            if (_healthText != null)
            {
                _healthText.text = $"HP: {Mathf.RoundToInt(current)} / {Mathf.RoundToInt(max)}";
            }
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
            if (_ammoText != null)
            {
                _ammoText.text = $"{currentAmmo} / {magSize}";
            }
        }

        private void HandleWeaponChanged(string weaponName)
        {
            if (_weaponNameText != null)
            {
                _weaponNameText.text = weaponName;
            }
        }

        private void HandleReloadStateChanged(bool isReloading)
        {
            if (_reloadPromptText != null)
            {
                _reloadPromptText.gameObject.SetActive(isReloading);
                if (isReloading)
                {
                    _reloadPromptText.text = "Reloading...";
                }
            }
        }

        public void ShowHitmarker(bool isHeadshot)
        {
            if (_hitmarkerCoroutine != null)
            {
                StopCoroutine(_hitmarkerCoroutine);
            }
            _hitmarkerCoroutine = StartCoroutine(HitmarkerRoutine(isHeadshot, false));
        }

        public void ShowKillConfirmation()
        {
            if (_hitmarkerCoroutine != null)
            {
                StopCoroutine(_hitmarkerCoroutine);
            }
            _hitmarkerCoroutine = StartCoroutine(HitmarkerRoutine(false, true));
        }

        private IEnumerator HitmarkerRoutine(bool isHeadshot, bool isKill)
        {
            if (_hitmarkerImage != null)
            {
                _hitmarkerImage.gameObject.SetActive(true);
                if (isKill)
                {
                    _hitmarkerImage.color = Color.red;
                    _hitmarkerImage.transform.localScale = Vector3.one * 1.5f;
                    PlayCombatSound(_killSound, 0.9f);
                }
                else if (isHeadshot)
                {
                    _hitmarkerImage.color = new Color(1f, 0.45f, 0f, 1f); // Màu cam rực
                    _hitmarkerImage.transform.localScale = Vector3.one * 1.25f;
                    PlayCombatSound(_headshotSound, 0.8f);
                }
                else
                {
                    _hitmarkerImage.color = Color.white;
                    _hitmarkerImage.transform.localScale = Vector3.one;
                    PlayCombatSound(_hitSound, 0.55f);
                }
            }

            if (_crosshairImage != null)
            {
                _crosshairImage.color = isKill ? Color.red : (isHeadshot ? new Color(1f, 0.45f, 0f, 1f) : Color.yellow);
            }

            if (isKill && _killConfirmText != null)
            {
                _killConfirmText.gameObject.SetActive(true);
            }

            // Thời lượng hitmarker trong khoảng 50-100ms theo mục 16.7
            yield return new WaitForSeconds(0.08f);

            if (_hitmarkerImage != null)
            {
                _hitmarkerImage.gameObject.SetActive(false);
                _hitmarkerImage.transform.localScale = Vector3.one;
            }

            if (_crosshairImage != null)
            {
                _crosshairImage.color = new Color(1f, 1f, 1f, 0.85f);
            }

            if (_killConfirmText != null)
            {
                _killConfirmText.gameObject.SetActive(false);
            }
        }

        private Coroutine _damageVignetteCoroutine;

        private void PrepareDamageVignette()
        {
            if (_damageVignetteImage == null) return;
            const int size = 64;
            _damageVignetteMask = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { name = "Damage edge mask", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = Mathf.Abs(2f * x / (size - 1) - 1f);
                float v = Mathf.Abs(2f * y / (size - 1) - 1f);
                float edge = Mathf.InverseLerp(.60f, 1f, Mathf.Max(u, v));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * edge * edge));
            }
            _damageVignetteMask.SetPixels32(pixels);
            _damageVignetteMask.Apply(false, true);
            _damageVignetteSprite = Sprite.Create(_damageVignetteMask, new Rect(0, 0, size, size), Vector2.one * .5f);
            _damageVignetteImage.sprite = _damageVignetteSprite;
            _damageVignetteImage.type = Image.Type.Simple;
            _damageVignetteImage.preserveAspect = false;
            _damageVignetteImage.raycastTarget = false;
            SetDamageVignette(0f);
        }

        private void SetDamageVignette(float alpha)
        {
            if (_damageVignetteImage == null) return;
            _damageVignetteImage.enabled = alpha > 0f;
            if (alpha > 0f)
                _damageVignetteImage.color = new Color(.8f, .085f, .035f, alpha);
        }

        private void HandlePlayerAttacked(float damage, Vector3 attackerPos)
        {
            if (_damageVignetteCoroutine != null)
            {
                StopCoroutine(_damageVignetteCoroutine);
            }
            _damageVignetteCoroutine = StartCoroutine(DamageVignetteRoutine(damage, attackerPos));
        }

        private IEnumerator DamageVignetteRoutine(float damage, Vector3 attackerPos)
        {
            float maxAlpha = Mathf.Clamp(damage / 65f, .13f, .48f);

            // Mũi tên chỉ hướng kẻ tấn công (Mục 16.7)
            if (_damageIndicatorArrow != null && attackerPos != Vector3.zero)
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    Vector3 toAttacker = attackerPos - cam.transform.position;
                    toAttacker.y = 0f;
                    Vector3 fwd = cam.transform.forward;
                    fwd.y = 0f;
                    float angle = Vector3.SignedAngle(fwd, toAttacker, Vector3.up);
                    _damageIndicatorArrow.rotation = Quaternion.Euler(0f, 0f, -angle);
                    _damageIndicatorArrow.gameObject.SetActive(true);
                }
            }

            float duration = 0.4f; // Mờ dần ~0.4 giây theo mục 16.7
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float alpha = Mathf.Lerp(maxAlpha, 0f, elapsed / duration);
                SetDamageVignette(alpha);
                yield return null;
            }

            SetDamageVignette(0f);

            if (_damageIndicatorArrow != null)
            {
                _damageIndicatorArrow.gameObject.SetActive(false);
            }

            _damageVignetteCoroutine = null;
        }

        private void UpdateLowHealthPulse()
        {
            if (_localPlayerHealth == null || _damageVignetteCoroutine != null) return;

            // Nhịp máu thấp < 30% (~1.2 lần/giây) theo mục 16.7; tắt khi gục hoặc chết
            if (_localPlayerHealth.IsDowned.Value || _localPlayerHealth.IsDead.Value)
            {
                SetDamageVignette(0f);
                return;
            }

            float maxHp = _localPlayerHealth.MaxHealth > 0 ? _localPlayerHealth.MaxHealth : 100f;
            float ratio = _localPlayerHealth.CurrentHealth.Value / maxHp;

            if (ratio < 0.3f && ratio > 0f)
            {
                float pulse = Mathf.PingPong(Time.time * .34f, .14f) + .06f;
                SetDamageVignette(pulse);

                // Phát âm thanh tim đập ~1.2 lần/giây (Mục 16.7)
                if (Time.time - _lastHeartbeatTime >= 0.833f)
                {
                    _lastHeartbeatTime = Time.time;
                    PlayCombatSound(_heartbeatSound, 0.45f);
                }
            }
            else SetDamageVignette(0f);
        }

        private void AttachButtonFeedbacks()
        {
            var buttons = GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] != null && buttons[i].GetComponent<UIButtonFeedback>() == null)
                {
                    buttons[i].gameObject.AddComponent<UIButtonFeedback>();
                }
            }
        }

        public void TogglePauseMenu()
        {
            if (!_isPaused && (BlocksGameplayInput || GameManager.Instance?.CanPlayerMove() == false)) return;
            _isPaused = !_isPaused;

            if (_pauseMenuPanel != null)
            {
                _pauseMenuPanel.SetActive(_isPaused);
                if (_isPaused)
                {
                    _pauseMenuPanel.transform.SetAsLastSibling();
                    InfernalTheme.Focus(_resumeButton);
                }
            }

            RefreshOverlayCursor();
        }

        public void ResumeGame()
        {
            _isPaused = false;
            if (_pauseMenuPanel != null)
            {
                _pauseMenuPanel.SetActive(false);
            }

            RefreshOverlayCursor();
        }

        private void OpenPauseSettings()
        {
            if (!_isPaused || _pauseBox == null || _pauseMenuPanel == null) return;
            if (_pauseSettings == null)
                _pauseSettings = InfernalSettingsPanel.Create(_pauseMenuPanel.transform, ClosePauseSettings);
            _pauseBox.SetActive(false);
            _pauseSettings.SetActive(true);
            InfernalTheme.Focus(InfernalTheme.Find(_pauseSettings.transform, "SettingsBackBtn")?.GetComponent<Button>());
        }

        private void ClosePauseSettings()
        {
            if (_pauseSettings == null) return;
            _pauseSettings.SetActive(false);
            _pauseBox.SetActive(true);
            InfernalTheme.Focus(_pauseSettingsButton);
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

        private void HandleLocalNameChanged(Unity.Collections.FixedString32Bytes _, Unity.Collections.FixedString32Bytes __)
            => UpdatePlayerInfo();

        private void UpdatePlayerInfo()
        {
            if (_localIdentity == null || _playerInfoText == null) return;
            var name = InfernalTheme.DisplayName(_localIdentity.PlayerName.Value.ToString());
            _playerInfoText.text = name + (_localIdentity.IsServer ? "  |  Host" : "");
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

        private void PlayCombatSound(AudioClip clip, float volume = 0.7f)
        {
            if (_combatAudioSource != null && clip != null)
            {
                _combatAudioSource.PlayOneShot(clip, volume);
            }
        }

        private void InitProceduralAudioClips()
        {
            if (_hitSound == null) _hitSound = CreateToneClip("Proc_Hit", 900f, 0.05f, 30f);
            if (_headshotSound == null) _headshotSound = CreateToneClip("Proc_Headshot", 1600f, 0.09f, 15f);
            if (_killSound == null) _killSound = CreateToneClip("Proc_Kill", 380f, 0.15f, 12f);
            if (_heartbeatSound == null) _heartbeatSound = CreateHeartbeatClip("Proc_Heartbeat");
        }

        private static AudioClip CreateToneClip(string name, float freq, float duration, float decay)
        {
            int sampleRate = 44100;
            int samples = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Exp(-decay * t);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.45f;
            }
            AudioClip clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateHeartbeatClip(string name)
        {
            int sampleRate = 44100;
            float duration = 0.25f;
            int samples = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sampleRate;
                float thump1 = (t < 0.1f) ? Mathf.Sin(2f * Mathf.PI * 75f * t) * Mathf.Exp(-20f * t) : 0f;
                float thump2 = (t >= 0.1f) ? Mathf.Sin(2f * Mathf.PI * 65f * (t - 0.1f)) * Mathf.Exp(-22f * (t - 0.1f)) : 0f;
                data[i] = (thump1 * 0.5f + thump2 * 0.4f);
            }
            AudioClip clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
