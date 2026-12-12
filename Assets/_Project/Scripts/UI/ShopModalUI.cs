// Script: ShopModalUI.cs
// Mục đích: Quản lý giao diện Cửa Hàng (Shop Modal UI) hiển thị 5 món hàng bày chung, mua riêng từng người (Mục 17.8).
//           Hỗ trợ click chuột hoặc phím tắt nhanh [1], [2], [3], [4], [5], [ESC]. Không làm pause game.
// Môi trường thực thi: Client (UI hiển thị cục bộ cho người chơi tương tác).

using System;
using System.Collections;
using System.Collections.Generic;
using Hellfire.Combat;
using Hellfire.Items;
using Hellfire.Player;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Hellfire.UI
{
    [DisallowMultipleComponent]
    public class ShopModalUI : MonoBehaviour
    {
        public static ShopModalUI Instance { get; private set; }

        [Header("UI Panel Elements")]
        [SerializeField] private GameObject _panelRoot;
        [SerializeField] private TextMeshProUGUI _headerTitleText;
        [SerializeField] private TextMeshProUGUI _headerSubtitleText;
        [SerializeField] private TextMeshProUGUI _soulsBalanceText;
        [SerializeField] private TextMeshProUGUI _toastNotificationText;
        [SerializeField] private Button _closeButton;

        [Header("Offer Cards (5 Slots)")]
        [SerializeField] private GameObject[] _cardContainers = new GameObject[5];
        [SerializeField] private TextMeshProUGUI[] _cardBadges = new TextMeshProUGUI[5];
        [SerializeField] private TextMeshProUGUI[] _cardTitles = new TextMeshProUGUI[5];
        [SerializeField] private TextMeshProUGUI[] _cardDescriptions = new TextMeshProUGUI[5];
        [SerializeField] private TextMeshProUGUI[] _cardPrices = new TextMeshProUGUI[5];
        [SerializeField] private Button[] _cardButtons = new Button[5];
        [SerializeField] private TextMeshProUGUI[] _cardButtonTexts = new TextMeshProUGUI[5];

        private ShopStation _currentStation;
        private bool _isOpen = false;
        private Coroutine _toastCoroutine;
        private PlayerWallet _localWallet;

        public bool IsOpen => _isOpen;
        public ShopStation CurrentStation => _currentStation;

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
            if (_localWallet != null)
            {
                _localWallet.OnSoulsChanged -= HandleSoulsChanged;
            }
        }

        private void Update()
        {
            if (!_isOpen) return;

            // Bắt phím tắt nhanh 1, 2, 3, 4, 5 để mua đồ
            if (Keyboard.current != null)
            {
                if (Keyboard.current.digit1Key.wasPressedThisFrame || Keyboard.current.numpad1Key.wasPressedThisFrame)
                {
                    TryBuyOffer(0);
                }
                else if (Keyboard.current.digit2Key.wasPressedThisFrame || Keyboard.current.numpad2Key.wasPressedThisFrame)
                {
                    TryBuyOffer(1);
                }
                else if (Keyboard.current.digit3Key.wasPressedThisFrame || Keyboard.current.numpad3Key.wasPressedThisFrame)
                {
                    TryBuyOffer(2);
                }
                else if (Keyboard.current.digit4Key.wasPressedThisFrame || Keyboard.current.numpad4Key.wasPressedThisFrame)
                {
                    TryBuyOffer(3);
                }
                else if (Keyboard.current.digit5Key.wasPressedThisFrame || Keyboard.current.numpad5Key.wasPressedThisFrame)
                {
                    TryBuyOffer(4);
                }
                else if (!GameplayHUD.HandlesPause && Keyboard.current.escapeKey.wasPressedThisFrame)
                {
                    CloseModal();
                }
            }
        }

        /// <summary>
        /// Mở modal Shop với trạm ShopStation tương ứng.
        /// </summary>
        public void Open(ShopStation station)
        {
            EnsureUIHierarchy();

            _currentStation = station;
            _isOpen = true;

            HookLocalWallet();
            RefreshAllCards();

            if (_panelRoot != null)
            {
                _panelRoot.SetActive(true);
            }

            // Mở khóa chuột để người chơi bấm nút (Mục 17.8)
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // Tắt tạm xoay camera nhìn
            SetPlayerMovementLookEnabled(false);
        }

        public void CloseModal()
        {
            if (!_isOpen) return;

            _isOpen = false;
            if (_panelRoot != null)
            {
                _panelRoot.SetActive(false);
            }

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            SetPlayerMovementLookEnabled(true);

            _currentStation = null;
        }

        private void HookLocalWallet()
        {
            if (_localWallet != null)
            {
                _localWallet.OnSoulsChanged -= HandleSoulsChanged;
            }

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClient != null)
            {
                var playerObj = NetworkManager.Singleton.LocalClient.PlayerObject;
                if (playerObj != null)
                {
                    _localWallet = playerObj.GetComponent<PlayerWallet>();
                    if (_localWallet != null)
                    {
                        _localWallet.OnSoulsChanged += HandleSoulsChanged;
                    }
                }
            }
        }

        private void HandleSoulsChanged(int newSouls)
        {
            if (_isOpen)
            {
                RefreshAllCards();
            }
        }

        /// <summary>
        /// Làm mới toàn bộ 5 thẻ theo trạng thái của người chơi cục bộ.
        /// </summary>
        public void RefreshAllCards()
        {
            if (_currentStation == null || _currentStation.OfferIds == null) return;

            int currentSouls = (_localWallet != null) ? _localWallet.Souls.Value : 0;
            if (_soulsBalanceText != null)
            {
                _soulsBalanceText.text = $"Souls <color=#FFD700><b>{currentSouls}</b></color>";
            }

            WeaponController localWeaponController = null;
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClient != null && NetworkManager.Singleton.LocalClient.PlayerObject != null)
            {
                localWeaponController = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<WeaponController>();
            }

            for (int i = 0; i < 5; i++)
            {
                if (i < _currentStation.OfferIds.Count)
                {
                    int itemId = _currentStation.OfferIds[i];
                    var itemInfo = _currentStation.GetItemInfo(itemId);

                    if (_cardContainers[i] != null) _cardContainers[i].SetActive(true);
                    if (_cardBadges[i] != null)
                    {
                        _cardBadges[i].text = itemInfo.Category;
                        _cardBadges[i].color = itemInfo.ThemeColor;
                    }
                    if (_cardTitles[i] != null) _cardTitles[i].text = itemInfo.Name;
                    if (_cardDescriptions[i] != null)
                        _cardDescriptions[i].text = itemInfo.WeaponData is { } weapon
                            ? $"{itemInfo.Description}\n{weapon.BaseDamage:g} DMG  |  {weapon.MagSize} MAG"
                            : itemInfo.Description;
                    if (_cardPrices[i] != null)
                    {
                        _cardPrices[i].text = $"{itemInfo.Price} Souls";
                    }

                    int offerIndex = i;
                    bool alreadyPurchased = _currentStation.IsPurchasedLocally(offerIndex);
                    bool alreadyOwnsWeapon = itemInfo.IsWeapon && itemInfo.WeaponData != null && ShopStation.HasWeapon(localWeaponController, itemInfo.WeaponData);
                    bool canAfford = currentSouls >= itemInfo.Price;

                    if (_cardButtons[i] != null && _cardButtonTexts[i] != null)
                    {
                        _cardButtons[i].onClick.RemoveAllListeners();

                        if (alreadyPurchased)
                        {
                            _cardButtons[i].interactable = false;
                            _cardButtonTexts[i].text = "Purchased";
                            _cardButtonTexts[i].color = InfernalTheme.Muted;
                        }
                        else if (alreadyOwnsWeapon)
                        {
                            _cardButtons[i].interactable = false;
                            _cardButtonTexts[i].text = "Owned";
                            _cardButtonTexts[i].color = new Color(0.7f, 0.5f, 0.3f);
                        }
                        else if (!canAfford)
                        {
                            _cardButtons[i].interactable = false;
                            _cardButtonTexts[i].text = "Insufficient Souls";
                            _cardButtonTexts[i].color = InfernalTheme.DangerText;
                        }
                        else
                        {
                            _cardButtons[i].interactable = true;
                            _cardButtonTexts[i].text = $"Buy [{offerIndex + 1}]";
                            _cardButtonTexts[i].color = Color.white;
                            _cardButtons[i].onClick.AddListener(() => TryBuyOffer(offerIndex));
                        }
                    }
                }
                else
                {
                    if (_cardContainers[i] != null) _cardContainers[i].SetActive(false);
                }
            }
        }

        public void TryBuyOffer(int offerIndex)
        {
            if (!_isOpen || _currentStation == null) return;
            if (offerIndex < 0 || offerIndex >= _currentStation.OfferIds.Count) return;

            if (_currentStation.IsPurchasedLocally(offerIndex))
            {
                ShowToast("You already purchased this item.", new Color(0.9f, 0.4f, 0.4f));
                return;
            }

            int itemId = _currentStation.OfferIds[offerIndex];
            var info = _currentStation.GetItemInfo(itemId);

            int currentSouls = (_localWallet != null) ? _localWallet.Souls.Value : 0;
            if (currentSouls < info.Price)
            {
                ShowToast("You need more souls.", new Color(0.9f, 0.3f, 0.3f));
                return;
            }

            // Gửi ServerRpc yêu cầu mua
            _currentStation.BuyOfferServerRpc(offerIndex);
        }

        public void OnPurchaseResult(int offerIndex, bool success, string message)
        {
            if (success)
            {
                ShowToast(message, new Color(0.3f, 0.9f, 0.4f));
            }
            else
            {
                ShowToast(message, new Color(0.95f, 0.35f, 0.35f));
            }

            RefreshAllCards();
        }

        private void ShowToast(string message, Color color)
        {
            if (_toastNotificationText == null) return;

            if (_toastCoroutine != null)
            {
                StopCoroutine(_toastCoroutine);
            }
            _toastCoroutine = StartCoroutine(ToastRoutine(message, color));
        }

        private IEnumerator ToastRoutine(string message, Color color)
        {
            _toastNotificationText.text = message;
            _toastNotificationText.color = color;
            _toastNotificationText.gameObject.SetActive(true);

            yield return new WaitForSeconds(2.5f);

            _toastNotificationText.gameObject.SetActive(false);
            _toastCoroutine = null;
        }

        private void SetPlayerMovementLookEnabled(bool enabled)
        {
            var playerMove = FindObjectOfType<PlayerMovement>();
            if (playerMove != null)
            {
                playerMove.SetCursorLock(enabled);
            }
        }

        /// <summary>
        /// Tự động sinh giao diện 5 thẻ Shop nếu Scene chưa cấu hình thủ công.
        /// </summary>
        private void EnsureUIHierarchy()
        {
            if (_panelRoot != null) return;

            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null)
            {
                canvas = FindObjectOfType<Canvas>();
                if (canvas != null)
                {
                    transform.SetParent(canvas.transform, false);
                }
            }

            if (canvas == null) return;

            var panel = InfernalTheme.Modal(canvas.transform, "ShopModalPanel", 1520, 710);
            _panelRoot = panel.gameObject;
            _headerTitleText = (TextMeshProUGUI)InfernalTheme.Label(panel, "ShopHeaderTitle", "Shop",
                -460, 252, 432, 84, 58);
            InfernalTheme.Display(_headerTitleText);
            _headerTitleText.alignment = TextAlignmentOptions.MidlineLeft;
            _headerSubtitleText = (TextMeshProUGUI)InfernalTheme.Label(panel, "ShopHeaderSubtitle",
                "Spend souls on weapons and power-ups", -307, 192, 738, 46, 25);
            _headerSubtitleText.alignment = TextAlignmentOptions.MidlineLeft;
            _headerSubtitleText.color = InfernalTheme.Muted;
            _soulsBalanceText = (TextMeshProUGUI)InfernalTheme.Label(panel, "ShopSoulsBalance",
                "Souls 0", 391, 211, 320, 47, 25);
            InfernalTheme.Type(_soulsBalanceText, 25, InfernalTheme.Gold, true);
            _closeButton = InfernalTheme.ActionButton(panel, "ShopCloseButton", "Close [Esc]", 568, 262, 222, 53);
            _closeButton.onClick.AddListener(CloseModal);
            InfernalTheme.Rule(panel, 0, 151, 1356);

            const float cardWidth = 252;
            const float step = 276;
            for (int i = 0; i < _cardContainers.Length; i++)
            {
                var card = InfernalTheme.Ornament(panel, "Panel", new Vector2(.5f, .5f),
                    (i - 2) * step, -51, cardWidth, 350);
                card.name = $"OfferCard_{i + 1}";
                card.preserveAspect = false;
                InfernalTheme.Paint(card.transform, "Panel", InfernalTheme.FramedPanel);
                card.pixelsPerUnitMultiplier = 2.8f;
                _cardContainers[i] = card.gameObject;
                _cardBadges[i] = (TextMeshProUGUI)InfernalTheme.Label(card.transform, "CategoryBadge",
                    "", 0, 137, 216, 28, 18);
                _cardTitles[i] = (TextMeshProUGUI)InfernalTheme.Label(card.transform, "Title",
                    "", 0, 79, 214, 70, 25);
                InfernalTheme.Type(_cardTitles[i], 25, InfernalTheme.Bone, true);
                InfernalTheme.Rule(card.transform, 0, 32, 198);
                _cardDescriptions[i] = (TextMeshProUGUI)InfernalTheme.Label(card.transform, "Description",
                    "", 0, -25, 211, 100, 21);
                _cardDescriptions[i].color = InfernalTheme.Muted;
                _cardPrices[i] = (TextMeshProUGUI)InfernalTheme.Label(card.transform, "Price",
                    "", 0, -91, 220, 38, 23);
                _cardPrices[i].color = InfernalTheme.Gold;
                var buy = InfernalTheme.ActionButton(card.transform, "BuyButton", $"Buy [{i + 1}]",
                    0, -136, 223, 50, true);
                _cardButtons[i] = buy;
                _cardButtonTexts[i] = buy.GetComponentInChildren<TextMeshProUGUI>();
                InfernalTheme.Type(_cardButtonTexts[i], 18, InfernalTheme.Bone, true);
            }

            _toastNotificationText = (TextMeshProUGUI)InfernalTheme.Label(panel, "ShopToastText",
                "", 0, -271, 1000, 44, 24);
            _toastNotificationText.gameObject.SetActive(false);
            _panelRoot.SetActive(false);
        }
    }
}
