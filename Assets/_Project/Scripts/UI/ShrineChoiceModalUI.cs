// Script: ShrineChoiceModalUI.cs
// Má»¥c Ä‘Ã­ch: Quáº£n lÃ½ giao diá»‡n hiá»ƒn thá»‹ 3 Tháº» Lá»±a Chá»n NÃ¢ng Cáº¥p khi ngÆ°á»i chÆ¡i tÆ°Æ¡ng tÃ¡c vá»›i Táº¿ Ä‘Ã n / BÃ n Modifier.
//           Há»— trá»£ click chuá»™t hoáº·c phÃ­m táº¯t nhanh [1], [2], [3], [ESC]. Tá»± Ä‘á»™ng khá»Ÿi táº¡o UI runtime náº¿u chÆ°a cÃ³ sáºµn trong Scene.
// MÃ´i trÆ°á»ng thá»±c thi: Client (UI hiá»ƒn thá»‹ cá»¥c bá»™ cho ngÆ°á»i chÆ¡i Ä‘ang tÆ°Æ¡ng tÃ¡c).

using System;
using System.Collections.Generic;
using Hellfire.Items;
using Hellfire.Player;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Hellfire.UI
{
    [DisallowMultipleComponent]
    public class ShrineChoiceModalUI : MonoBehaviour
    {
        public static ShrineChoiceModalUI Instance { get; private set; }
        private static int _escapeConsumedFrame = -1;
        private static int _interactConsumedFrame = -1;
        public static bool ConsumedEscapeThisFrame => _escapeConsumedFrame == Time.frameCount;
        public static bool ConsumedInteractThisFrame => _interactConsumedFrame == Time.frameCount;

        [Header("UI Panel Elements")]
        [SerializeField] private GameObject _panelRoot;
        [SerializeField] private TextMeshProUGUI _headerTitleText;
        [SerializeField] private TextMeshProUGUI _headerSubtitleText;
        [SerializeField] private TMP_Text _gemCountText;
        [SerializeField] private Image _gemIconImage;
        [SerializeField] private Button _rerollButton;
        [SerializeField] private TMP_Text _rerollButtonText;
        [SerializeField] private Button _backdropButton;

        [Header("Choice Cards (3 Slots)")]
        [SerializeField] private GameObject[] _cardContainers = new GameObject[3];
        [SerializeField] private Image[] _cardBgImages = new Image[3];
        [SerializeField] private TextMeshProUGUI[] _cardBadges = new TextMeshProUGUI[3];
        [SerializeField] private TextMeshProUGUI[] _cardStarTexts = new TextMeshProUGUI[3];
        [SerializeField] private Image[] _cardStarImages = new Image[9];
        [SerializeField] private TextMeshProUGUI[] _cardTitles = new TextMeshProUGUI[3];
        [SerializeField] private TextMeshProUGUI[] _cardDescriptions = new TextMeshProUGUI[3];
        [SerializeField] private Button[] _cardButtons = new Button[3];

        private static readonly Color StarLitColor = new Color32(245, 215, 142, 255);      // #F5D78E
        private static readonly Color StarEmptyColor = new Color(0.278f, 0.333f, 0.412f, 0.45f); // #475569 @ 45%
        private static readonly Color BadgeLabelColor = new Color32(248, 250, 252, 255);   // #F8FAFC
        private static readonly Color CardBgDefaultColor = new Color(0.078f, 0.098f, 0.137f, 0.90f); // #141923 @ 90%
        private static readonly Color CardBgRareColor = new Color(0.063f, 0.106f, 0.165f, 0.90f);
        private static readonly Color CardBgLegendaryColor = new Color(0.118f, 0.102f, 0.063f, 0.92f);
        private static readonly Color GemEnoughColor = new Color32(56, 189, 248, 255);     // #38BDF8
        private static readonly Color GemInsufficientColor = new Color32(248, 113, 113, 255); // #F87171

        private Action<int> _onChoiceSelectedCallback;
        private Action _onRerollCallback;
        private Action _onCloseCallback;
        private bool _isOpen = false;
        private bool _managedByHudRoot = false;
        private bool _buttonsBound = false;
        private int _openedFrame = -1;
        private List<UpgradeOptionData> _currentOptions = new List<UpgradeOptionData>();

        private ShrineType _shrineType = ShrineType.BodyShrine;
        private int _upgradeCost = 2;
        private int _rerollCost = 1;

        private Texture2D _redCrystalTex;
        private Texture2D _greenCrystalTex;
        private Texture2D _bigBgTex;
        private Texture2D _frameMidTex;
        private Texture2D _buttonTex;
        private PlayerStats _cachedPlayerStats;
        private string _fallbackCrystalCountText;
        private string _fallbackSubtitleText;
        private string _fallbackUpgradeButtonText;
        private string _fallbackRerollText;
        private GUIContent _fallbackUpgradeButtonContent;
        private GUIContent _fallbackRerollContent;

        private bool _stylesInit = false;
        private GUIStyle _fallbackTitleStyle;
        private GUIStyle _fallbackBadgeNumStyle;
        private GUIStyle _fallbackSubStyle;
        private GUIStyle _fallbackCardBadgeStyle;
        private GUIStyle _fallbackCardTitleStyle;
        private GUIStyle _fallbackCardDescStyle;
        private GUIStyle _fallbackStarStyle;
        private GUIStyle _fallbackBtnLabelStyle;
        private GUIStyle _fallbackDisabledStyle;
        private GUIStyle _fallbackRerollStyle;
        private GUIStyle _fallbackHintStyle;
        private GUIStyle _fallbackCloseStyle;

        public bool IsOpen => _isOpen;

        /// <summary>
        /// ÄÃ¡nh dáº¥u modal do UIHudRoot quáº£n lÃ½ Ä‘á»ƒ ShrineChoiceModal vÃ  WeaponChoiceModal cÃ³ thá»ƒ cÃ¹ng tá»“n táº¡i trong UI_HUD.
        /// </summary>
        public void SetManagedByHudRoot(bool managed)
        {
            _managedByHudRoot = managed;
        }

        private void Awake()
        {
            bool managed = _managedByHudRoot || GetComponentInParent<UIHudRoot>() != null;
            _managedByHudRoot = managed;

            if (!managed && Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            if (Instance == null)
            {
                Instance = this;
            }

            _redCrystalTex = Resources.Load<Texture2D>("GUI_Parts/RedCrystal");
            _greenCrystalTex = Resources.Load<Texture2D>("GUI_Parts/GreenCrystal");
            _bigBgTex = Resources.Load<Texture2D>("GUI_Parts/Gui_parts/big_background") ?? Resources.Load<Texture2D>("GUI_Parts/Gui_parts/Frame_big");
            _frameMidTex = Resources.Load<Texture2D>("GUI_Parts/Gui_parts/Frame_mid");
            _buttonTex = Resources.Load<Texture2D>("GUI_Parts/Gui_parts/button");

            EnsureUIHierarchy();
            BindModalButtons();
            if (_panelRoot != null)
            {
                _panelRoot.SetActive(false);
            }
        }

        private void Start()
        {
            if (_panelRoot != null)
            {
                _panelRoot.SetActive(false);
            }
        }

        private void OnDisable()
        {
            CleanupModalState();
        }

        private void OnDestroy()
        {
            CleanupModalState();
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!_isOpen) return;

            // Báº¯t phÃ­m táº¯t nhanh 1, 2, 3 Ä‘á»ƒ chá»n tháº», R Ä‘á»ƒ Ä‘á»•i tháº», ESC / E Ä‘á»ƒ Ä‘Ã³ng
            if (Keyboard.current != null)
            {
                if (Keyboard.current.digit1Key.wasPressedThisFrame || Keyboard.current.numpad1Key.wasPressedThisFrame)
                {
                    TrySelectChoice(0);
                }
                else if (Keyboard.current.digit2Key.wasPressedThisFrame || Keyboard.current.numpad2Key.wasPressedThisFrame)
                {
                    TrySelectChoice(1);
                }
                else if (Keyboard.current.digit3Key.wasPressedThisFrame || Keyboard.current.numpad3Key.wasPressedThisFrame)
                {
                    TrySelectChoice(2);
                }
                else if (Keyboard.current.rKey.wasPressedThisFrame)
                {
                    TryReroll();
                }
                else if (Keyboard.current.escapeKey.wasPressedThisFrame)
                {
                    _escapeConsumedFrame = Time.frameCount;
                    Close(false);
                }
                else if (Time.frameCount != _openedFrame && Keyboard.current.eKey.wasPressedThisFrame)
                {
                    _interactConsumedFrame = Time.frameCount;
                    Close(true);
                }
            }
        }

        /// <summary>
        /// Má»Ÿ modal hiá»ƒn thá»‹ 3 lá»±a chá»n nÃ¢ng cáº¥p chá»‰ sá»‘ kÃ¨m chi phÃ­ Pha LÃª.
        /// </summary>
        public void Open(
            string title, 
            string subtitle, 
            List<UpgradeOptionData> options, 
            Action<int> onSelected,
            ShrineType shrineType = ShrineType.BodyShrine,
            int upgradeCost = 2,
            int rerollCost = 1,
            Action onReroll = null,
            Action onClose = null)
        {
            if (UIHudRoot.Instance != null && !UIHudRoot.Instance.CanOpenChoiceModal())
            {
                return;
            }

            Instance = this;
            EnsureUIHierarchy();
            BindModalButtons();

            _shrineType = shrineType;
            _upgradeCost = upgradeCost;
            _rerollCost = rerollCost;
            _currentOptions = options ?? new List<UpgradeOptionData>();
            _onChoiceSelectedCallback = onSelected;
            _onRerollCallback = onReroll;
            _onCloseCallback = onClose;

            if (_cachedPlayerStats != null)
            {
                _cachedPlayerStats.OnCrystalsChanged -= HandleCrystalsChanged;
            }

            _cachedPlayerStats = PlayerMovement.LocalInstance != null 
                ? PlayerMovement.LocalInstance.GetComponent<PlayerStats>() 
                : FindAnyObjectByType<PlayerStats>();

            if (_cachedPlayerStats != null)
            {
                _cachedPlayerStats.OnCrystalsChanged -= HandleCrystalsChanged;
                _cachedPlayerStats.OnCrystalsChanged += HandleCrystalsChanged;
            }

            RefreshFallbackTextCache();

            if (_headerTitleText != null) _headerTitleText.text = title;
            if (_headerSubtitleText != null) _headerSubtitleText.text = subtitle;

            if (GetComponent<Canvas>() == null)
            {
                var rt = GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchorMin = Vector2.zero;
                    rt.anchorMax = Vector2.one;
                    rt.offsetMin = Vector2.zero;
                    rt.offsetMax = Vector2.zero;
                    rt.localScale = Vector3.one;
                }
            }

            if (_panelRoot != null)
            {
                var prt = _panelRoot.GetComponent<RectTransform>();
                if (prt != null)
                {
                    prt.anchorMin = Vector2.zero;
                    prt.anchorMax = Vector2.one;
                    prt.offsetMin = Vector2.zero;
                    prt.offsetMax = Vector2.zero;
                    prt.localScale = Vector3.one;
                }
            }

            UpdateCardVisuals();
            UpdateGemDisplay();

            bool hasValidUGUI = (_panelRoot != null && _cardContainers != null && _cardContainers.Length >= 3 && _cardContainers[0] != null);
            if (hasValidUGUI)
            {
                _isOpen = true;
                _openedFrame = Time.frameCount;
                _panelRoot.SetActive(true);
                if (UIHudRoot.Instance != null)
                {
                    UIHudRoot.Instance.RefreshPlayerHudVisibility();
                }
            }
            else
            {
                CleanupModalState();
                return;
            }

            // Má»Ÿ khÃ³a chuá»™t Ä‘á»ƒ ngÆ°á»i chÆ¡i báº¥m nÃºt
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // Táº¯t táº¡m thá»i viá»‡c xoay camera trÃªn PlayerMovement cá»¥c bá»™
            SetPlayerMovementLookEnabled(false);
        }

        public void RefreshOptions(List<UpgradeOptionData> newOptions)
        {
            _currentOptions = newOptions ?? new List<UpgradeOptionData>();
            UpdateCardVisuals();
            UpdateGemDisplay();
            RefreshFallbackTextCache();
        }

        private void UpdateGemDisplay()
        {
            if (_cachedPlayerStats == null)
            {
                _cachedPlayerStats = PlayerMovement.LocalInstance != null
                    ? PlayerMovement.LocalInstance.GetComponent<PlayerStats>()
                    : FindAnyObjectByType<PlayerStats>();
            }

            int crystals = _cachedPlayerStats != null ? _cachedPlayerStats.GetCrystals(_shrineType) : 0;

            if (_gemCountText != null)
            {
                _gemCountText.SetText("{0}", crystals);
                _gemCountText.color = crystals >= _upgradeCost ? GemEnoughColor : GemInsufficientColor;
            }

            if (_rerollButton != null)
            {
                bool canAffordReroll = crystals >= _rerollCost;
                _rerollButton.interactable = canAffordReroll;

                if (_rerollButtonText == null)
                {
                    _rerollButtonText = _rerollButton.GetComponentInChildren<TMP_Text>(true);
                }

                if (_rerollButtonText != null)
                {
                    _rerollButtonText.color = canAffordReroll ? BadgeLabelColor : GemInsufficientColor;
                }
            }
        }

        private void BindModalButtons()
        {
            if (_buttonsBound) return;
            _buttonsBound = true;

            if (_rerollButton != null)
            {
                _rerollButton.onClick.RemoveListener(HandleRerollButtonClicked);
                _rerollButton.onClick.AddListener(HandleRerollButtonClicked);
                if (_rerollButtonText == null)
                {
                    _rerollButtonText = _rerollButton.GetComponentInChildren<TMP_Text>(true);
                }
            }

            if (_backdropButton != null)
            {
                _backdropButton.onClick.RemoveListener(HandleBackdropClicked);
                _backdropButton.onClick.AddListener(HandleBackdropClicked);
            }
        }

        private void HandleRerollButtonClicked()
        {
            TryReroll();
        }

        private void HandleBackdropClicked()
        {
            Close(true);
        }

        private void UpdateCardVisuals()
        {
            var playerStats = PlayerMovement.LocalInstance != null ? PlayerMovement.LocalInstance.GetComponent<PlayerStats>() : FindAnyObjectByType<PlayerStats>();
            bool canAfford = playerStats != null && playerStats.CanAfford(_shrineType, _upgradeCost);

            for (int i = 0; i < 3; i++)
            {
                if (i < _currentOptions.Count)
                {
                    var opt = _currentOptions[i];
                    if (_cardContainers[i] != null) _cardContainers[i].SetActive(true);
                    if (_cardBadges[i] != null) _cardBadges[i].text = opt.BadgeText;
                    if (_cardTitles[i] != null) _cardTitles[i].text = opt.Title;
                    if (_cardDescriptions[i] != null) _cardDescriptions[i].text = opt.Description;

                    // Cáº­p nháº­t 3 ngÃ´i sao Image sáº¯c nÃ©t (Zero-GC, khÃ´ng bao giá» lá»—i thiáº¿u glyph â–¡)
                    bool hasStarImages = _cardStarImages != null && _cardStarImages.Length >= (i * 3 + 3) && _cardStarImages[i * 3] != null;
                    if (hasStarImages)
                    {
                        for (int s = 0; s < 3; s++)
                        {
                            Image starImg = _cardStarImages[i * 3 + s];
                            if (starImg != null)
                            {
                                starImg.color = s < opt.Stars ? StarLitColor : StarEmptyColor;
                            }
                        }

                        if (_cardStarTexts != null && i < _cardStarTexts.Length && _cardStarTexts[i] != null)
                        {
                            _cardStarTexts[i].gameObject.SetActive(false);
                        }
                    }
                    else if (_cardStarTexts != null && i < _cardStarTexts.Length && _cardStarTexts[i] != null)
                    {
                        _cardStarTexts[i].text = opt.GetStarIcons();
                        _cardStarTexts[i].color = StarLitColor;
                    }

                    if (_cardBadges[i] != null)
                    {
                        _cardBadges[i].color = BadgeLabelColor;
                    }

                    // Chá»‰ tÃ´ mÃ u ná»n tá»‘i lÃªn lá»›p CardBg (sprite == null); tuyá»‡t Ä‘á»‘i giá»¯ nguyÃªn mÃ u tráº¯ng gá»‘c cho sprite viá»n Frame_mid
                    if (_cardBgImages[i] != null)
                    {
                        if (_cardBgImages[i].sprite != null)
                        {
                            _cardBgImages[i].color = Color.white;
                        }
                        else
                        {
                            _cardBgImages[i].color = opt.Stars == 3
                                ? CardBgLegendaryColor
                                : (opt.Stars == 2 ? CardBgRareColor : CardBgDefaultColor);
                        }
                    }

                    int index = i;
                    if (_cardButtons[i] != null)
                    {
                        _cardButtons[i].onClick.RemoveAllListeners();
                        _cardButtons[i].onClick.AddListener(() => TrySelectChoice(index));
                        _cardButtons[i].interactable = canAfford;
                    }
                }
                else
                {
                    if (_cardContainers[i] != null) _cardContainers[i].SetActive(false);
                }
            }
        }

        public void TrySelectChoice(int index)
        {
            if (!_isOpen) return;

            var playerStats = PlayerMovement.LocalInstance != null ? PlayerMovement.LocalInstance.GetComponent<PlayerStats>() : FindAnyObjectByType<PlayerStats>();
            if (playerStats != null && !playerStats.CanAfford(_shrineType, _upgradeCost))
            {
                Debug.LogWarning($"[ShrineChoiceModalUI] KhÃ´ng Ä‘á»§ {_upgradeCost} Pha LÃª Ä‘á»ƒ nÃ¢ng cáº¥p!");
                return;
            }

            _onChoiceSelectedCallback?.Invoke(index);
        }

        public void TryReroll()
        {
            if (!_isOpen) return;

            var playerStats = PlayerMovement.LocalInstance != null ? PlayerMovement.LocalInstance.GetComponent<PlayerStats>() : FindAnyObjectByType<PlayerStats>();
            if (playerStats != null && !playerStats.CanAfford(_shrineType, _rerollCost))
            {
                Debug.LogWarning($"[ShrineChoiceModalUI] KhÃ´ng Ä‘á»§ {_rerollCost} Pha LÃª Ä‘á»ƒ Ä‘á»•i tháº»!");
                return;
            }

            _onRerollCallback?.Invoke();
            UpdateGemDisplay();
        }

        public void CloseModal()
        {
            Close(true);
        }

        public void Close(bool lockCursorAfterClose = true)
        {
            if (!_isOpen) return;
            Action onClose = _onCloseCallback;
            CleanupModalState(lockCursorAfterClose);
            onClose?.Invoke();
        }

        private void CleanupModalState(bool lockCursorAfterClose = true)
        {
            bool wasOpen = _isOpen;
            if (_cachedPlayerStats != null)
            {
                _cachedPlayerStats.OnCrystalsChanged -= HandleCrystalsChanged;
                _cachedPlayerStats = null;
            }

            _isOpen = false;
            if (_panelRoot != null && _panelRoot.activeSelf) _panelRoot.SetActive(false);
            _onChoiceSelectedCallback = null;
            _onRerollCallback = null;
            _onCloseCallback = null;

            if (wasOpen)
            {
                if (UIHudRoot.Instance != null)
                {
                    UIHudRoot.Instance.OnModalClosed(lockCursorAfterClose);
                }
                else if (lockCursorAfterClose)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                    SetPlayerMovementLookEnabled(true);
                    var pm = PlayerMovement.LocalInstance != null
                        ? PlayerMovement.LocalInstance
                        : FindAnyObjectByType<PlayerMovement>();
                    if (pm != null) pm.RequestDeferredCursorRelock(3);
                }
                else
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    SetPlayerMovementLookEnabled(false);
                }
            }
        }

        private void HandleCrystalsChanged(int red, int green)
        {
            if (_isOpen)
            {
                RefreshFallbackTextCache();
                UpdateCardVisuals();
                UpdateGemDisplay();
            }
        }

        private void RefreshFallbackTextCache()
        {
            int crystals = _cachedPlayerStats != null ? _cachedPlayerStats.GetCrystals(_shrineType) : 0;
            _fallbackCrystalCountText = $"x{crystals}";
            _fallbackSubtitleText = _shrineType == ShrineType.WeaponModifierShrine
                ? $"Má»—i láº§n nÃ¢ng cáº¥p tá»‘n {_upgradeCost} Pha LÃª  â€¢  LÃ m má»›i tá»‘n {_rerollCost} Pha LÃª"
                : $"Má»—i láº§n ban phÆ°á»›c tá»‘n {_upgradeCost} Pha LÃª  â€¢  LÃ m má»›i tá»‘n {_rerollCost} Pha LÃª";
            _fallbackUpgradeButtonText = $"NÃ¢ng Cáº¥p  (-{_upgradeCost})";
            _fallbackRerollText = $"LÃ m Má»›i  (-{_rerollCost})";
            _fallbackUpgradeButtonContent = new GUIContent(_fallbackUpgradeButtonText);
            _fallbackRerollContent = new GUIContent(_fallbackRerollText);
        }

        private void SetPlayerMovementLookEnabled(bool enabled)
        {
            var playerMove = PlayerMovement.LocalInstance != null
                ? PlayerMovement.LocalInstance
                : FindAnyObjectByType<PlayerMovement>();
            if (playerMove != null)
            {
                playerMove.SetCursorLock(enabled);
            }
        }

        /// <summary>
        /// Tá»± Ä‘á»™ng sinh giao diá»‡n 3 tháº» nÃ¢ng cáº¥p náº¿u Scene chÆ°a cáº¥u hÃ¬nh thá»§ cÃ´ng hoáº·c Prefab chÆ°a load.
        /// </summary>
        private void EnsureUIHierarchy()
        {
            if (_panelRoot != null) return;
            Debug.LogError($"[ShrineChoiceModalUI] Thiếu _panelRoot trên {name}. Vui lòng dùng prefab từ Assets/_Project/Prefabs/UI/TE_DAN/ thay vì tự sinh UI bằng code.");
        }


        private void OnGUI()
        {
            if (!_isOpen || _currentOptions == null || _currentOptions.Count < 3) return;

            // Náº¿u uGUI panel Ä‘ang hiá»ƒn thá»‹ há»£p lá»‡ thÃ¬ KHÃ”NG váº½ OnGUI Ä‘á»ƒ trÃ¡nh váº½ Ä‘Ã¨ 2 láº§n lÃ m má» chá»¯
            if (_panelRoot != null && _panelRoot.activeInHierarchy && _cardContainers != null && _cardContainers.Length >= 3 && _cardContainers[0] != null && _cardContainers[0].activeInHierarchy)
            {
                return;
            }

            DrawFallbackModalGUI();
        }

        /// <summary>
        /// Váº½ nhÃ£n vÄƒn báº£n cÃ³ bÃ³ng Ä‘á»• nháº¹ 1px giÃºp chá»¯ ná»•i khá»‘i vÃ  sáº¯c nÃ©t, khÃ´ng bá»‹ ngháº¹t nÃ©t chá»¯ tiáº¿ng Viá»‡t cÃ³ dáº¥u.
        /// </summary>
        private void DrawShadowLabel(Rect rect, string text, GUIStyle style, Color textColor, Color? shadowColor = null)
        {
            Color sc = shadowColor ?? new Color(0f, 0f, 0f, 0.90f);
            Color origColor = style.normal.textColor;

            style.normal.textColor = sc;
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, style);

            style.normal.textColor = textColor;
            GUI.Label(rect, text, style);
            style.normal.textColor = origColor;
        }

        private void DrawRect(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = prev;
        }

        private void DrawBorder(Rect rect, float thickness, Color color)
        {
            DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
            DrawRect(new Rect(rect.x, rect.y + rect.height - thickness, rect.width, thickness), color);
            DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
            DrawRect(new Rect(rect.x + rect.width - thickness, rect.y, thickness, rect.height), color);
        }

        private void InitFallbackStyles()
        {
            if (_stylesInit) return;

            _fallbackTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.0f, 0.98f, 1.0f) }
            };

            _fallbackBadgeNumStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 17,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };

            _fallbackSubStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.9f, 0.95f, 1.0f) }
            };

            _fallbackCardBadgeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.35f, 0.88f, 1f) }
            };

            _fallbackCardTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                normal = { textColor = Color.white }
            };

            _fallbackCardDescStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                normal = { textColor = new Color(0.95f, 0.98f, 1f) }
            };

            _fallbackStarStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 21,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };

            _fallbackBtnLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = Color.white }
            };

            _fallbackDisabledStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(1f, 0.45f, 0.45f) }
            };

            _fallbackRerollStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold
            };

            _fallbackHintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.8f, 0.88f, 0.98f) }
            };

            _fallbackCloseStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };

            _stylesInit = true;
        }

        private void DrawFallbackModalGUI()
        {
            InitFallbackStyles();

            float panelW = Mathf.Min(1020f, Screen.width * 0.90f);
            float panelH = Mathf.Min(560f, Screen.height * 0.80f);
            float panelX = (Screen.width - panelW) * 0.5f;
            float panelY = (Screen.height - panelH) * 0.5f;

            // 1. Váº½ ná»n tá»‘i toÃ n mÃ n hÃ¬nh
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);

            // 2. Váº½ khung chÃ­nh sá»­ dá»¥ng _bigBgTex Ä‘Ã£ cache
            GUI.color = Color.white;
            if (_bigBgTex != null)
            {
                GUI.DrawTexture(new Rect(panelX, panelY, panelW, panelH), _bigBgTex);
            }
            else
            {
                GUI.Box(new Rect(panelX, panelY, panelW, panelH), GUIContent.none);
            }

            // 3. Váº½ TiÃªu Ä‘á» vá»›i Khung hÃ¬nh chá»¯ nháº­t trang nhÃ£
            float barW = Mathf.Min(460f, panelW * 0.50f);
            float barH = 48f;
            float barX = panelX + (panelW - barW) * 0.5f;
            float barY = panelY + 16f;
            Rect titleRect = new Rect(barX, barY, barW, barH);

            Color titleBg = _shrineType == ShrineType.WeaponModifierShrine
                ? new Color(0.12f, 0.03f, 0.03f, 0.95f)
                : new Color(0.03f, 0.08f, 0.14f, 0.95f);
            DrawRect(titleRect, titleBg);

            Color titleBorder = _shrineType == ShrineType.WeaponModifierShrine
                ? new Color(0.85f, 0.35f, 0.15f, 0.95f)
                : new Color(0.0f, 0.85f, 1.0f, 0.95f);
            DrawBorder(titleRect, 2f, titleBorder);
            DrawBorder(new Rect(titleRect.x + 3f, titleRect.y + 3f, titleRect.width - 6f, titleRect.height - 6f), 1f, new Color(titleBorder.r, titleBorder.g, titleBorder.b, 0.35f));

            string titleStr = _shrineType == ShrineType.WeaponModifierShrine ? "BÃ€N CÆ¯á»œNG HÃ“A VÅ¨ KHÃ" : "BAN PHÆ¯á»šC Táº¾ ÄÃ€N";
            DrawShadowLabel(titleRect, titleStr, _fallbackTitleStyle, new Color(0.0f, 0.98f, 1.0f));

            // 3b. Váº¼ BADGE Sá» LÆ¯á»¢NG PHA LÃŠ (GÃ“C TRÃŠN BÃŠN PHáº¢I: CHá»ˆ Äá»‚ áº¢NH VÃ€ Sá» LÆ¯á»¢NG)
            var playerStats = _cachedPlayerStats != null ? _cachedPlayerStats : (PlayerMovement.LocalInstance != null ? PlayerMovement.LocalInstance.GetComponent<PlayerStats>() : null);
            Texture2D curCrystalTex = _shrineType == ShrineType.WeaponModifierShrine ? _greenCrystalTex : _redCrystalTex;
            Color crystalColor = _shrineType == ShrineType.WeaponModifierShrine ? new Color(0.25f, 1f, 0.45f) : new Color(1f, 0.35f, 0.35f);

            float badgeW = 85f;
            float badgeH = 38f;
            Rect crystalBadgeRect = new Rect(panelX + panelW - badgeW - 25f, barY + 5f, badgeW, badgeH);
            DrawRect(crystalBadgeRect, new Color(0.04f, 0.08f, 0.14f, 0.92f));
            DrawBorder(crystalBadgeRect, 1.2f, crystalColor);

            if (curCrystalTex != null)
            {
                GUI.DrawTexture(new Rect(crystalBadgeRect.x + 8f, crystalBadgeRect.y + (badgeH - 26f) * 0.5f, 20f, 26f), curCrystalTex, ScaleMode.ScaleToFit);
            }
            _fallbackBadgeNumStyle.normal.textColor = crystalColor;
            DrawShadowLabel(new Rect(crystalBadgeRect.x + 34f, crystalBadgeRect.y, badgeW - 36f, badgeH), _fallbackCrystalCountText, _fallbackBadgeNumStyle, crystalColor);

            // Subtitle tá»± nhiÃªn
            DrawShadowLabel(new Rect(panelX, barY + 54f, panelW, 26f), _fallbackSubtitleText, _fallbackSubStyle, new Color(0.9f, 0.95f, 1.0f));

            // 4. Váº½ 3 Tháº» lá»±a chá»n dÃ¹ng _frameMidTex & _buttonTex Ä‘Ã£ cache
            float cardW = (panelW - 80f) / 3f;
            float cardH = panelH * 0.64f;
            float startX = panelX + 25f;
            float cardY = panelY + panelH * 0.20f;

            bool canAffordUpgrade = playerStats != null && playerStats.CanAfford(_shrineType, _upgradeCost);

            for (int i = 0; i < 3 && i < _currentOptions.Count; i++)
            {
                var opt = _currentOptions[i];
                Rect cardRect = new Rect(startX + i * (cardW + 15f), cardY, cardW, cardH);
                bool isCardHovered = cardRect.Contains(Event.current.mousePosition);

                // 1. Váº½ ná»n tháº» báº±ng _frameMidTex
                if (_frameMidTex != null)
                {
                    GUI.DrawTexture(cardRect, _frameMidTex);
                }
                else
                {
                    GUI.Box(cardRect, GUIContent.none);
                }

                // 2. Highlight viá»n khi trá» chuá»™t vÃ o:
                if (isCardHovered)
                {
                    Color highlightBorder = opt.Stars == 3 ? new Color(1f, 0.88f, 0.2f, 1f) : new Color(0.1f, 0.95f, 1f, 1f);
                    DrawBorder(cardRect, 3f, highlightBorder);
                    DrawBorder(new Rect(cardRect.x + 3f, cardRect.y + 3f, cardW - 6f, cardH - 6f), 1f, new Color(highlightBorder.r, highlightBorder.g, highlightBorder.b, 0.45f));
                }
                else
                {
                    DrawBorder(cardRect, 1f, new Color(0.35f, 0.45f, 0.55f, 0.45f));
                }

                // 3. Váº½ Badge Bar (HÃ¬nh chá»¯ nháº­t trang nhÃ£)
                float cBarW = cardW * 0.65f;
                float cBarH = 26f;
                float cBarX = cardRect.x + (cardW - cBarW) * 0.5f;
                float cBarY = cardRect.y + 14f;
                Rect cBarRect = new Rect(cBarX, cBarY, cBarW, cBarH);
                DrawRect(cBarRect, new Color(0.04f, 0.08f, 0.12f, 0.88f));
                DrawBorder(cBarRect, 1.2f, new Color(0.2f, 0.7f, 0.9f, 0.75f));
                DrawShadowLabel(cBarRect, opt.BadgeText, _fallbackCardBadgeStyle, new Color(0.35f, 0.88f, 1f));

                // 4. HÃ ng Sao pháº©m cháº¥t: â˜…â˜…â˜… / â˜…â˜…â˜† / â˜…â˜†â˜†
                Color starColor = opt.Stars == 3 ? new Color(1f, 0.88f, 0.2f) : (opt.Stars == 2 ? new Color(0.35f, 0.85f, 1f) : new Color(0.9f, 0.95f, 1f));
                _fallbackStarStyle.normal.textColor = starColor;
                DrawShadowLabel(new Rect(cardRect.x + 10f, cardRect.y + 46f, cardW - 20f, 28f), opt.GetStarIcons(), _fallbackStarStyle, starColor);

                // 5. TiÃªu Ä‘á»
                DrawShadowLabel(new Rect(cardRect.x + 10f, cardRect.y + 76f, cardW - 20f, 44f), opt.Title, _fallbackCardTitleStyle, Color.white);

                // 6. MÃ´ táº£ chá»‰ sá»‘
                DrawShadowLabel(new Rect(cardRect.x + 15f, cardRect.y + 124f, cardW - 30f, 110f), opt.Description, _fallbackCardDescStyle, new Color(0.95f, 0.98f, 1f));

                // 7. NÃºt NÃ¢ng Cáº¥p kÃ¨m icon Pha LÃª tháº­t
                float btnW = cardW * 0.82f;
                float btnH = 42f;
                float btnX = cardRect.x + (cardW - btnW) * 0.5f;
                float btnY = cardRect.y + cardH - btnH - 16f;
                Rect btnRect = new Rect(btnX, btnY, btnW, btnH);

                if (canAffordUpgrade)
                {
                    if (_buttonTex != null)
                    {
                        GUI.DrawTexture(btnRect, _buttonTex);
                    }
                    else
                    {
                        DrawRect(btnRect, new Color(0.18f, 0.08f, 0.05f, 0.9f));
                    }

                    bool isBtnHovered = btnRect.Contains(Event.current.mousePosition);
                    if (isBtnHovered)
                    {
                        DrawBorder(btnRect, 2f, new Color(1f, 0.9f, 0.3f, 1f));
                    }

                    Vector2 textSize = _fallbackBtnLabelStyle.CalcSize(_fallbackUpgradeButtonContent);
                    float iconSize = 22f;
                    float totalContentW = textSize.x + 4f + iconSize;
                    float contentStartX = btnRect.x + (btnRect.width - totalContentW) * 0.5f;

                    DrawShadowLabel(new Rect(contentStartX, btnRect.y, textSize.x, btnRect.height), _fallbackUpgradeButtonText, _fallbackBtnLabelStyle, Color.white);
                    if (curCrystalTex != null)
                    {
                        GUI.DrawTexture(new Rect(contentStartX + textSize.x + 4f, btnRect.y + (btnRect.height - iconSize) * 0.5f, iconSize, iconSize), curCrystalTex, ScaleMode.ScaleToFit);
                    }
                }
                else
                {
                    // KhÃ´ng Ä‘á»§ pha lÃª
                    DrawRect(btnRect, new Color(0.2f, 0.05f, 0.05f, 0.8f));
                    DrawBorder(btnRect, 1.5f, new Color(0.8f, 0.2f, 0.2f, 0.8f));
                    DrawShadowLabel(btnRect, "ChÆ°a Äá»§ Pha LÃª", _fallbackDisabledStyle, new Color(1f, 0.45f, 0.45f));
                }

                // Xá»­ lÃ½ Click trÃªn tháº» hoáº·c nÃºt
                if (Event.current.type == EventType.MouseDown && cardRect.Contains(Event.current.mousePosition))
                {
                    if (canAffordUpgrade)
                    {
                        TrySelectChoice(i);
                    }
                    Event.current.Use();
                }
            }

            // ================= 5. THANH ÄIá»€U KHIá»‚N DÆ¯á»šI (BOTTOM BAR: LÃ€M Má»šI & ÄÃ“NG) =================
            float bottomY = panelY + panelH - 46f;

            // NÃºt LÃ m Má»›i (Reroll)
            float rerollW = 200f;
            float rerollH = 36f;
            Rect rerollRect = new Rect(startX, bottomY, rerollW, rerollH);
            bool canReroll = playerStats != null && playerStats.CanAfford(_shrineType, _rerollCost);

            DrawRect(rerollRect, canReroll ? new Color(0.06f, 0.12f, 0.18f, 0.92f) : new Color(0.12f, 0.06f, 0.06f, 0.85f));
            DrawBorder(rerollRect, 1.5f, canReroll ? new Color(0.0f, 0.85f, 1.0f, 0.9f) : new Color(0.7f, 0.2f, 0.2f, 0.6f));

            if (rerollRect.Contains(Event.current.mousePosition) && canReroll)
            {
                DrawBorder(rerollRect, 2.5f, new Color(1f, 0.88f, 0.2f, 1f));
            }

            _fallbackRerollStyle.alignment = canReroll ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            _fallbackRerollStyle.normal.textColor = canReroll ? new Color(0.0f, 0.98f, 1.0f) : new Color(0.85f, 0.4f, 0.4f);

            if (canReroll)
            {
                Vector2 rSize = _fallbackRerollStyle.CalcSize(_fallbackRerollContent);
                float iconSize = 20f;
                float totalContentW = rSize.x + 4f + iconSize;
                float startRerollX = rerollRect.x + (rerollRect.width - totalContentW) * 0.5f;

                DrawShadowLabel(new Rect(startRerollX, rerollRect.y, rSize.x, rerollRect.height), _fallbackRerollText, _fallbackRerollStyle, _fallbackRerollStyle.normal.textColor);
                if (curCrystalTex != null)
                {
                    GUI.DrawTexture(new Rect(startRerollX + rSize.x + 4f, rerollRect.y + (rerollRect.height - iconSize) * 0.5f, iconSize, iconSize), curCrystalTex, ScaleMode.ScaleToFit);
                }
            }
            else
            {
                DrawShadowLabel(rerollRect, "ChÆ°a Äá»§ Pha LÃª LÃ m Má»›i", _fallbackRerollStyle, _fallbackRerollStyle.normal.textColor);
            }

            if (Event.current.type == EventType.MouseDown && rerollRect.Contains(Event.current.mousePosition))
            {
                if (canReroll)
                {
                    TryReroll();
                }
                Event.current.Use();
            }

            // DÃ²ng hÆ°á»›ng dáº«n phÃ­m á»Ÿ giá»¯a
            DrawShadowLabel(new Rect(startX + rerollW + 10f, bottomY + 6f, panelW - rerollW - 150f, 24f), 
                "PhÃ­m táº¯t: 1, 2, 3 NÃ¢ng cáº¥p â€¢ R LÃ m má»›i â€¢ ESC ÄÃ³ng", _fallbackHintStyle, new Color(0.8f, 0.88f, 0.98f));

            // NÃºt ÄÃ³ng (Close)
            float closeW = 100f;
            float closeH = 36f;
            Rect closeRect = new Rect(panelX + panelW - closeW - 25f, bottomY, closeW, closeH);
            DrawRect(closeRect, new Color(0.12f, 0.08f, 0.1f, 0.92f));
            DrawBorder(closeRect, 1.2f, new Color(0.85f, 0.45f, 0.45f, 0.8f));

            if (closeRect.Contains(Event.current.mousePosition))
            {
                DrawBorder(closeRect, 2f, new Color(1f, 0.35f, 0.35f, 1f));
            }

            DrawShadowLabel(closeRect, "ÄÃ³ng", _fallbackCloseStyle, Color.white);

            if (Event.current.type == EventType.MouseDown && closeRect.Contains(Event.current.mousePosition))
            {
                CloseModal();
                Event.current.Use();
            }
        }
    }
}
