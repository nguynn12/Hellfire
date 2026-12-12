// Script: ShrineChoiceModalUI.cs
// Mục đích: Quản lý giao diện hiển thị 3 Thẻ Lựa Chọn Nâng Cấp khi người chơi tương tác với Tế đàn / Bàn Modifier.
//           Hỗ trợ click chuột hoặc phím tắt nhanh [1], [2], [3], [ESC]. Tự động khởi tạo UI runtime nếu chưa có sẵn trong Scene.
// Môi trường thực thi: Client (UI hiển thị cục bộ cho người chơi đang tương tác).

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

        [Header("UI Panel Elements")]
        [SerializeField] private GameObject _panelRoot;
        [SerializeField] private TextMeshProUGUI _headerTitleText;
        [SerializeField] private TextMeshProUGUI _headerSubtitleText;

        [Header("Choice Cards (3 Slots)")]
        [SerializeField] private GameObject[] _cardContainers = new GameObject[3];
        [SerializeField] private TextMeshProUGUI[] _cardBadges = new TextMeshProUGUI[3];
        [SerializeField] private TextMeshProUGUI[] _cardTitles = new TextMeshProUGUI[3];
        [SerializeField] private TextMeshProUGUI[] _cardDescriptions = new TextMeshProUGUI[3];
        [SerializeField] private Button[] _cardButtons = new Button[3];

        private Action<int> _onChoiceSelectedCallback;
        private bool _isOpen = false;
        private List<UpgradeOptionData> _currentOptions = new List<UpgradeOptionData>();

        public bool IsOpen => _isOpen;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            EnsureUIHierarchy();
            if (_panelRoot != null) InfernalTheme.UseBodyFonts(_panelRoot.transform);
            InfernalTheme.Display(_headerTitleText);
        }

        private void Start()
        {
            if (!_isOpen && _panelRoot != null)
            {
                _panelRoot.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!_isOpen) return;

            // Bắt phím tắt nhanh 1, 2, 3 để chọn thẻ
            if (Keyboard.current != null)
            {
                if (Keyboard.current.digit1Key.wasPressedThisFrame || Keyboard.current.numpad1Key.wasPressedThisFrame)
                {
                    SelectChoice(0);
                }
                else if (Keyboard.current.digit2Key.wasPressedThisFrame || Keyboard.current.numpad2Key.wasPressedThisFrame)
                {
                    SelectChoice(1);
                }
                else if (Keyboard.current.digit3Key.wasPressedThisFrame || Keyboard.current.numpad3Key.wasPressedThisFrame)
                {
                    SelectChoice(2);
                }
                else if (!GameplayHUD.HandlesPause && Keyboard.current.escapeKey.wasPressedThisFrame)
                {
                    CloseModal();
                }
            }
        }

        /// <summary>
        /// Mở modal hiển thị 3 lựa chọn nâng cấp chỉ số.
        /// </summary>
        public void Open(string title, string subtitle, List<UpgradeOptionData> options, Action<int> onSelected)
        {
            EnsureUIHierarchy();

            _currentOptions = options ?? new List<UpgradeOptionData>();
            _onChoiceSelectedCallback = onSelected;

            if (_headerTitleText != null) _headerTitleText.text = title;
            if (_headerSubtitleText != null) _headerSubtitleText.text = subtitle;

            for (int i = 0; i < 3; i++)
            {
                if (i < _currentOptions.Count)
                {
                    var opt = _currentOptions[i];
                    if (_cardContainers[i] != null) _cardContainers[i].SetActive(true);
                    if (_cardBadges[i] != null) _cardBadges[i].text = opt.BadgeText;
                    if (_cardTitles[i] != null) _cardTitles[i].text = opt.Title;
                    if (_cardDescriptions[i] != null) _cardDescriptions[i].text = opt.Description;

                    int index = i;
                    if (_cardButtons[i] != null)
                    {
                        _cardButtons[i].onClick.RemoveAllListeners();
                        _cardButtons[i].onClick.AddListener(() => SelectChoice(index));
                    }
                }
                else
                {
                    if (_cardContainers[i] != null) _cardContainers[i].SetActive(false);
                }
            }

            _isOpen = true;
            if (_panelRoot != null) _panelRoot.SetActive(true);

            // Mở khóa chuột để người chơi bấm nút
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // Tắt tạm thời việc xoay camera trên PlayerMovement cục bộ
            SetPlayerMovementLookEnabled(false);
        }

        public void SelectChoice(int index)
        {
            if (!_isOpen) return;

            _isOpen = false;
            if (_panelRoot != null) _panelRoot.SetActive(false);

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            SetPlayerMovementLookEnabled(true);

            _onChoiceSelectedCallback?.Invoke(index);
            _onChoiceSelectedCallback = null;
        }

        public void CloseModal()
        {
            if (!_isOpen) return;

            _isOpen = false;
            if (_panelRoot != null) _panelRoot.SetActive(false);

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            SetPlayerMovementLookEnabled(true);

            _onChoiceSelectedCallback = null;
        }

        private void SetPlayerMovementLookEnabled(bool enabled)
        {
            var playerMove = PlayerMovement.LocalInstance != null ? PlayerMovement.LocalInstance : FindAnyObjectByType<PlayerMovement>();
            if (playerMove != null)
            {
                playerMove.SetCursorLock(enabled);
            }
        }

        /// <summary>
        /// Tự động sinh giao diện 3 thẻ nâng cấp nếu Scene chưa cấu hình thủ công.
        /// </summary>
        private void EnsureUIHierarchy()
        {
            if (_panelRoot != null) return;

            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null)
            {
                canvas = FindAnyObjectByType<Canvas>();
                if (canvas != null)
                {
                    transform.SetParent(canvas.transform, false);
                }
            }

            if (canvas == null) return;

            var panel = InfernalTheme.Modal(canvas.transform, "ShrineChoiceModalPanel", 1216, 655);
            _panelRoot = panel.gameObject;
            InfernalTheme.Ornament(panel, "Sigil", new Vector2(.5f, .5f), 0, 256, 42, 42);
            _headerTitleText = (TextMeshProUGUI)InfernalTheme.Label(panel, "HeaderTitle", "", 0, 186, 970, 76, 55);
            InfernalTheme.Display(_headerTitleText);
            _headerSubtitleText = (TextMeshProUGUI)InfernalTheme.Label(panel, "HeaderSubtitle", "", 0, 121, 946, 47, 24);
            _headerSubtitleText.color = InfernalTheme.Muted;
            InfernalTheme.Rule(panel, 0, 88, 1032);

            for (int i = 0; i < _cardContainers.Length; i++)
            {
                var card = InfernalTheme.Surface(panel, $"ChoiceCard_{i + 1}", Color.white);
                InfernalTheme.Place(card.transform, new Vector2(.5f, .5f), (i - 1) * 354, -91, 328, 302);
                card.raycastTarget = true;
                var button = card.gameObject.AddComponent<Button>();
                button.targetGraphic = card;
                InfernalTheme.CardButton(button);
                card.pixelsPerUnitMultiplier = 2.4f;
                _cardContainers[i] = card.gameObject;
                _cardButtons[i] = button;
                _cardBadges[i] = (TextMeshProUGUI)InfernalTheme.Label(card.transform, "Badge",
                    "", 0, 112, 284, 30, 19);
                _cardBadges[i].color = InfernalTheme.Gold;
                _cardTitles[i] = (TextMeshProUGUI)InfernalTheme.Label(card.transform, "Title",
                    "", 0, 58, 268, 69, 27);
                InfernalTheme.Type(_cardTitles[i], 27, InfernalTheme.Bone, true);
                InfernalTheme.Rule(card.transform, 0, 12, 240);
                _cardDescriptions[i] = (TextMeshProUGUI)InfernalTheme.Label(card.transform, "Description",
                    "", 0, -38, 266, 89, 21);
                _cardDescriptions[i].color = InfernalTheme.Muted;
                var prompt = InfernalTheme.Label(card.transform, "KeyPrompt",
                    $"Choose [{i + 1}]", 0, -111, 240, 40, 22);
                InfernalTheme.Type(prompt, 22, InfernalTheme.Gold, true);
            }

            var close = InfernalTheme.ActionButton(panel, "ShrineCloseButton", "Close [Esc]", 0, -278, 232, 48);
            close.onClick.AddListener(CloseModal);
            _panelRoot.SetActive(false);
        }
    }
}
