// Script: MainMenuUI.cs
// Mục đích: Quản lý giao diện Main Menu (uGUI Canvas), bao gồm Tạo phòng (Host), Vào phòng (Join IP / Quét LAN), và Cài đặt (Mục 7 & 10.1).
// Môi trường thực thi: Client-only.

using System.Collections.Generic;
using Hellfire.Networking;
using Hellfire.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hellfire.UI
{
    [DisallowMultipleComponent]
    public class MainMenuUI : MonoBehaviour
    {
        [Header("Main Panel Buttons")]
        [SerializeField] private Button _mainHostButton;
        [SerializeField] private Button _mainJoinIpButton;
        [SerializeField] private Button _mainScanLanButton;
        [SerializeField] private Button _mainSettingsButton;
        [SerializeField] private Button _mainQuitButton;

        [Header("Panels")]
        [SerializeField] private GameObject _mainPanel;
        [SerializeField] private GameObject _hostPanel;
        [SerializeField] private GameObject _joinIpPanel;
        [SerializeField] private GameObject _lanScanPanel;
        [SerializeField] private GameObject _settingsPanel;
        [SerializeField] private GameObject _disconnectModal;

        [Header("Host Panel Inputs & Buttons")]
        [SerializeField] private TMP_InputField _hostRoomNameInput;
        [SerializeField] private TMP_InputField _hostPortInput;
        [SerializeField] private Button _hostStartButton;
        [SerializeField] private Button _hostBackButton;

        [Header("Join IP Panel Inputs & Buttons")]
        [SerializeField] private TMP_InputField _joinIpInput;
        [SerializeField] private TMP_InputField _joinPortInput;
        [SerializeField] private Button _joinConnectButton;
        [SerializeField] private Button _joinIpBackButton;

        [Header("LAN Scan Panel")]
        [SerializeField] private Transform _roomListContent;
        [SerializeField] private GameObject _roomItemPrefab;
        [SerializeField] private Button _scanRefreshButton;
        [SerializeField] private Button _scanBackButton;
        [SerializeField] private TextMeshProUGUI _scanStatusText;

        [Header("Settings Panel (Mục 16.9)")]
        [SerializeField] private Slider _mouseSensitivitySlider;
        [SerializeField] private TextMeshProUGUI _mouseSensitivityValueText;
        [SerializeField] private Slider _fovSlider;
        [SerializeField] private TextMeshProUGUI _fovValueText;
        [SerializeField] private Slider _masterVolumeSlider;
        [SerializeField] private TextMeshProUGUI _masterVolumeValueText;
        [SerializeField] private Toggle _reduceScreenShakeToggle;
        private TMP_Text _environmentVfxText;
        private TMP_Text _graphicsProfileText;
        private TMP_Text _shakeStateText;
        [SerializeField] private Button _settingsBackButton;

        [Header("Disconnect Modal")]
        [SerializeField] private TextMeshProUGUI _disconnectReasonText;
        [SerializeField] private Button _disconnectModalOkButton;

        [Header("Status Feedback")]
        [SerializeField] private TextMeshProUGUI _statusMessageText;

        [Header("Player Identity (Mục 16.1)")]
        [SerializeField] private TMP_InputField _playerNameInput;

        private void Awake()
        {
            AutoResolveReferences();
        }

        private void Start()
        {
            AutoResolveReferences();
            EnsureSettingsControls();
            InfernalLayouts.MainMenu(GetComponentInParent<Canvas>().transform);
            RegisterButtonListeners();
            ShowMainPanel();
            CheckForDisconnectNotice();
            LoadSettings();
            LoadPlayerName();
            if (_hostRoomNameInput != null)
            {
                _hostRoomNameInput.characterLimit = 30;
                _hostRoomNameInput.onValidateInput = (_, _, value) => InfernalTheme.SupportedNameCharacter(value);
            }
            var solo = Instantiate(_mainHostButton, _mainPanel.transform);
            solo.name = "CampaignButton";
            solo.onClick = new Button.ButtonClickedEvent();
            solo.onClick.AddListener(() => { SavePlayerName(); StoryIntro.Play(Expedition.StartSolo); });
            solo.GetComponentInChildren<TMP_Text>(true).text = "SOLO CAMPAIGN";
            InfernalTheme.Place(solo.transform, new Vector2(.5f,.5f), -526, -13, 476, 62);
            InfernalTheme.Place(_mainHostButton.transform, new Vector2(.5f,.5f), -526, -86, 476, 60);
            var nav = _mainHostButton.navigation;
            nav.selectOnUp = solo;
            _mainHostButton.navigation = nav;
            nav = solo.navigation;
            nav.selectOnDown = _mainHostButton;
            solo.navigation = nav;
            BuildAbout();
            if (Expedition.CreditsPending)
            {
                Expedition.CreditsPending = false;
                ShowTeam(true);
            }
            else InfernalTheme.Focus(solo);
            AttachButtonFeedbacks();
            StartCoroutine(Expedition.Resume(this));

            if (LanDiscovery.Instance != null)
            {
                LanDiscovery.Instance.OnRoomListUpdated += UpdateLanRoomList;
            }
        }

        private void AutoResolveReferences()
        {
            var canvas = GetComponentInParent<Canvas>();
            Transform root = canvas != null ? canvas.transform : transform.root;

            // Panels
            if (_mainPanel == null) _mainPanel = FindInHierarchy(root, "MainPanel");
            if (_hostPanel == null) _hostPanel = FindInHierarchy(root, "HostPanel");
            if (_joinIpPanel == null) _joinIpPanel = FindInHierarchy(root, "JoinIpPanel");
            if (_lanScanPanel == null) _lanScanPanel = FindInHierarchy(root, "LanScanPanel");
            if (_settingsPanel == null) _settingsPanel = FindInHierarchy(root, "SettingsPanel");
            if (_disconnectModal == null) _disconnectModal = FindInHierarchy(root, "DisconnectModal");

            // Main Buttons
            if (_mainHostButton == null) _mainHostButton = FindComponentInHierarchy<Button>(root, "HostButton");
            if (_mainJoinIpButton == null) _mainJoinIpButton = FindComponentInHierarchy<Button>(root, "JoinIpButton");
            if (_mainScanLanButton == null) _mainScanLanButton = FindComponentInHierarchy<Button>(root, "ScanLanButton");
            if (_mainSettingsButton == null) _mainSettingsButton = FindComponentInHierarchy<Button>(root, "SettingsButton");
            if (_mainQuitButton == null) _mainQuitButton = FindComponentInHierarchy<Button>(root, "QuitButton");

            // Host Panel
            if (_hostStartButton == null) _hostStartButton = FindComponentInHierarchy<Button>(root, "HostStartBtn");
            if (_hostBackButton == null) _hostBackButton = FindComponentInHierarchy<Button>(root, "HostBackBtn");
            if (_hostRoomNameInput == null) _hostRoomNameInput = FindComponentInHierarchy<TMP_InputField>(root, "HostRoomNameInput");
            if (_hostPortInput == null) _hostPortInput = FindComponentInHierarchy<TMP_InputField>(root, "HostPortInput");

            // Join IP Panel
            if (_joinConnectButton == null) _joinConnectButton = FindComponentInHierarchy<Button>(root, "JoinConnectBtn");
            if (_joinIpBackButton == null) _joinIpBackButton = FindComponentInHierarchy<Button>(root, "JoinIpBackBtn");
            if (_joinIpInput == null) _joinIpInput = FindComponentInHierarchy<TMP_InputField>(root, "JoinIpInput");
            if (_joinPortInput == null) _joinPortInput = FindComponentInHierarchy<TMP_InputField>(root, "JoinPortInput");

            // LAN Scan Panel
            if (_scanRefreshButton == null) _scanRefreshButton = FindComponentInHierarchy<Button>(root, "ScanRefreshBtn");
            if (_scanBackButton == null) _scanBackButton = FindComponentInHierarchy<Button>(root, "ScanBackBtn");
            if (_scanStatusText == null) _scanStatusText = FindComponentInHierarchy<TextMeshProUGUI>(root, "ScanStatus");
            if (_roomListContent == null) _roomListContent = FindInHierarchy(root, "RoomScrollContent")?.transform;

            // Settings & Modals
            if (_settingsBackButton == null) _settingsBackButton = FindComponentInHierarchy<Button>(root, "SettingsBackBtn");
            if (_mouseSensitivitySlider == null) _mouseSensitivitySlider = FindComponentInHierarchy<Slider>(root, "SensitivitySlider");
            if (_mouseSensitivityValueText == null) _mouseSensitivityValueText = FindComponentInHierarchy<TextMeshProUGUI>(root, "SensitivityValue");
            if (_fovSlider == null) _fovSlider = FindComponentInHierarchy<Slider>(root, "FovSlider");
            if (_fovValueText == null) _fovValueText = FindComponentInHierarchy<TextMeshProUGUI>(root, "FovValue");
            if (_masterVolumeSlider == null) _masterVolumeSlider = FindComponentInHierarchy<Slider>(root, "VolumeSlider");
            if (_masterVolumeValueText == null) _masterVolumeValueText = FindComponentInHierarchy<TextMeshProUGUI>(root, "VolumeValue");
            if (_reduceScreenShakeToggle == null) _reduceScreenShakeToggle = FindComponentInHierarchy<Toggle>(root, "ScreenShakeToggle");
            if (_disconnectReasonText == null) _disconnectReasonText = FindComponentInHierarchy<TextMeshProUGUI>(root, "DisconnectReason");
            if (_disconnectModalOkButton == null) _disconnectModalOkButton = FindComponentInHierarchy<Button>(root, "DisconnectOkBtn");

            // Status
            if (_statusMessageText == null) _statusMessageText = FindComponentInHierarchy<TextMeshProUGUI>(root, "StatusText");

            // Player Identity (Mục 16.1)
            if (_playerNameInput == null) _playerNameInput = FindComponentInHierarchy<TMP_InputField>(root, "PlayerNameInput");
            if (_playerNameInput == null && _hostRoomNameInput != null && _mainPanel != null)
            {
                // Tự động tạo PlayerNameInput dựa trên style của input field có sẵn
                var nameObj = Instantiate(_hostRoomNameInput.gameObject, _mainPanel.transform);
                nameObj.name = "PlayerNameInput";
                _playerNameInput = nameObj.GetComponent<TMP_InputField>();
                if (_playerNameInput != null)
                {
                    _playerNameInput.characterLimit = PlayerIdentity.MaxNameLength;
                    var rect = nameObj.GetComponent<RectTransform>();
                    if (rect != null)
                    {
                        rect.anchoredPosition = new Vector2(0f, 150f);
                        rect.sizeDelta = new Vector2(280f, 40f);
                    }
                    if (_playerNameInput.placeholder is TextMeshProUGUI placeholder)
                    {
                        placeholder.text = "Player name (16 characters)";
                    }
                }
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

        private void RegisterButtonListeners()
        {
            // Main Panel
            if (_mainHostButton != null)
            {
                _mainHostButton.onClick.RemoveAllListeners();
                _mainHostButton.onClick.AddListener(ShowHostPanel);
            }
            if (_mainJoinIpButton != null)
            {
                _mainJoinIpButton.onClick.RemoveAllListeners();
                _mainJoinIpButton.onClick.AddListener(ShowJoinIpPanel);
            }
            if (_mainScanLanButton != null)
            {
                _mainScanLanButton.onClick.RemoveAllListeners();
                _mainScanLanButton.onClick.AddListener(ShowLanScanPanel);
            }
            if (_mainSettingsButton != null)
            {
                _mainSettingsButton.onClick.RemoveAllListeners();
                _mainSettingsButton.onClick.AddListener(ShowSettingsPanel);
            }
            if (_mainQuitButton != null)
            {
                _mainQuitButton.onClick.RemoveAllListeners();
                _mainQuitButton.onClick.AddListener(OnClickQuit);
            }

            // Host Panel
            if (_hostStartButton != null)
            {
                _hostStartButton.onClick.RemoveAllListeners();
                _hostStartButton.onClick.AddListener(OnClickHost);
            }
            if (_hostBackButton != null)
            {
                _hostBackButton.onClick.RemoveAllListeners();
                _hostBackButton.onClick.AddListener(ShowMainPanel);
            }

            // Join IP Panel
            if (_joinConnectButton != null)
            {
                _joinConnectButton.onClick.RemoveAllListeners();
                _joinConnectButton.onClick.AddListener(OnClickJoinDirectIp);
            }
            if (_joinIpBackButton != null)
            {
                _joinIpBackButton.onClick.RemoveAllListeners();
                _joinIpBackButton.onClick.AddListener(ShowMainPanel);
            }

            // LAN Scan Panel
            if (_scanRefreshButton != null)
            {
                _scanRefreshButton.onClick.RemoveAllListeners();
                _scanRefreshButton.onClick.AddListener(RefreshLanScan);
            }
            if (_scanBackButton != null)
            {
                _scanBackButton.onClick.RemoveAllListeners();
                _scanBackButton.onClick.AddListener(ShowMainPanel);
            }

            // Settings Panel
            if (_settingsBackButton != null)
            {
                _settingsBackButton.onClick.RemoveAllListeners();
                _settingsBackButton.onClick.AddListener(ShowMainPanel);
            }
            if (_mouseSensitivitySlider != null)
            {
                _mouseSensitivitySlider.onValueChanged.RemoveAllListeners();
                _mouseSensitivitySlider.onValueChanged.AddListener(OnMouseSensitivityChanged);
            }

            // Disconnect Modal
            if (_disconnectModalOkButton != null)
            {
                _disconnectModalOkButton.onClick.RemoveAllListeners();
                _disconnectModalOkButton.onClick.AddListener(CloseDisconnectModal);
            }
        }

        private void OnDestroy()
        {
            if (LanDiscovery.Instance != null)
            {
                LanDiscovery.Instance.OnRoomListUpdated -= UpdateLanRoomList;
                LanDiscovery.Instance.StopListening();
            }
        }

        private GameObject _aboutPanel;
        private Button _aboutButton, _teamBack;
        private GameObject _advisor;
        private Text _teamHeading;

        private void ShowTeam(bool ending)
        {
            _advisor.SetActive(ending);
            _teamHeading.text = ending ? "SINH VIÊN THỰC HIỆN" : "THÀNH VIÊN NHÓM";
            InfernalTheme.Place(_aboutPanel.transform, new Vector2(.5f,.5f), 0, 0, 780, ending ? 720 : 570);
            InfernalTheme.Place(_teamBack.transform, new Vector2(.5f,.5f), 0, ending ? -292 : -200, 230, 50);
            SetPanelActive(_aboutPanel);
            InfernalTheme.Focus(_teamBack);
        }

        private void BuildAbout()
        {
            var center = new Vector2(.5f, .5f);
            Button ActionButton(Transform parent, string id, string caption, float x, float y, float width)
            {
                var button = Instantiate(_mainSettingsButton, parent);
                button.name = id;
                button.onClick = new Button.ButtonClickedEvent();
                button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
                button.GetComponentInChildren<TMP_Text>(true).text = caption;
                InfernalTheme.Place(button.transform, center, x, y, width, 50);
                return button;
            }

            _aboutButton = ActionButton(_mainPanel.transform, "AboutButton", "ABOUT", -526, -317, 462);
            _aboutPanel = new GameObject("AboutPanel", typeof(RectTransform), typeof(Image));
            var panel = _aboutPanel.transform;
            panel.SetParent(_mainPanel.transform.parent, false);
            InfernalTheme.Place(panel, center, 0, 0, 780, 570);
            InfernalTheme.Paint(panel, "Panel", Color.white);
            InfernalTheme.Ornament(panel, "Sigil", center, 0, 220, 52, 52);
            var title = InfernalTheme.Label(panel, "Title", "HELLFIRE", 0, 158, 640, 72, 56);
            InfernalTheme.Display(title);
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Noto Sans", "Arial", "DejaVu Sans" }, 30);
            Text Caption(Transform parent, string id, string value, float x, float y, float width, int size, Color color)
            {
                var label = new GameObject(id, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                label.transform.SetParent(parent, false);
                InfernalTheme.Place(label.transform, center, x, y, width, 52);
                label.font = font;
                label.fontSize = size;
                label.color = color;
                label.alignment = TextAnchor.MiddleCenter;
                label.raycastTarget = false;
                label.text = value;
                return label;
            }

            _teamHeading = Caption(panel, "Team", "", 0, 98, 600, 24, InfernalTheme.Gold);
            InfernalTheme.Rule(panel, 0, 66, 558);
            void Member(string number, string fullName, float y)
            {
                Caption(panel, "ID" + number, number, -195, y, 160, 28, InfernalTheme.Ember).alignment = TextAnchor.MiddleLeft;
                Caption(panel, "Name" + number, fullName, 98, y, 390, 29, InfernalTheme.Bone).alignment = TextAnchor.MiddleLeft;
            }
            Member("2312704", "Tạ Nhật Nguyên", 28);
            Member("2312687", "Võ Hùng Mạnh", -35);
            Member("2312719", "Trần Ngọc Bảo Phước", -98);
            InfernalTheme.Rule(panel, 0, -138, 558);
            _advisor = new GameObject("EndingCredits", typeof(RectTransform));
            _advisor.transform.SetParent(panel, false);
            InfernalTheme.Place(_advisor.transform, center, 0, 0, 700, 650);
            Caption(_advisor.transform, "Complete", "HOÀN THÀNH CHIẾN DỊCH", 0, 288, 620, 24, InfernalTheme.Ember);
            Caption(_advisor.transform, "AdvisorRole", "Giảng viên hướng dẫn", 0, -174, 600, 24, InfernalTheme.Gold);
            Caption(_advisor.transform, "Advisor", "ThS. Thái Duy Quý", 0, -219, 600, 32, InfernalTheme.Bone);
            _teamBack = ActionButton(panel, "AboutBackButton", "BACK", 0, -200, 230);
            _teamBack.onClick.AddListener(CloseAbout);
            _aboutButton.onClick.AddListener(() => ShowTeam(false));
            _aboutPanel.SetActive(false);
        }

        private void CloseAbout()
        {
            ShowMainPanel();
            InfernalTheme.Focus(_aboutButton);
        }

        private void Update()
        {
            if (_aboutPanel && _aboutPanel.activeInHierarchy &&
                UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                CloseAbout();
        }

        public void ShowMainPanel()
        {
            SetPanelActive(_mainPanel);
            if (LanDiscovery.Instance != null)
            {
                LanDiscovery.Instance.StopListening();
            }
        }

        public void ShowHostPanel()
        {
            SetPanelActive(_hostPanel);
            if (_hostRoomNameInput != null && string.IsNullOrEmpty(_hostRoomNameInput.text))
            {
                _hostRoomNameInput.text = "Hellfire LAN Match";
            }
            if (_hostPortInput != null && string.IsNullOrEmpty(_hostPortInput.text))
            {
                _hostPortInput.text = "7777";
            }
        }

        public void ShowJoinIpPanel()
        {
            SetPanelActive(_joinIpPanel);
            if (_joinPortInput != null && string.IsNullOrEmpty(_joinPortInput.text))
            {
                _joinPortInput.text = "7777";
            }
        }

        public void ShowLanScanPanel()
        {
            SetPanelActive(_lanScanPanel);
            RefreshLanScan();
        }

        public void ShowSettingsPanel()
        {
            SetPanelActive(_settingsPanel);
        }

        private void SetPanelActive(GameObject targetPanel)
        {
            SetStatus(string.Empty);
            if (_aboutPanel != null) _aboutPanel.SetActive(_aboutPanel == targetPanel);
            if (_mainPanel != null) _mainPanel.SetActive(_mainPanel == targetPanel);
            if (_hostPanel != null) _hostPanel.SetActive(_hostPanel == targetPanel);
            if (_joinIpPanel != null) _joinIpPanel.SetActive(_joinIpPanel == targetPanel);
            if (_lanScanPanel != null) _lanScanPanel.SetActive(_lanScanPanel == targetPanel);
            if (_settingsPanel != null) _settingsPanel.SetActive(_settingsPanel == targetPanel);
            if (targetPanel == _mainPanel) InfernalTheme.Focus(_mainHostButton);
            else if (targetPanel == _hostPanel) InfernalTheme.Focus(_hostRoomNameInput);
            else if (targetPanel == _joinIpPanel) InfernalTheme.Focus(_joinIpInput);
            else if (targetPanel == _settingsPanel) InfernalTheme.Focus(_mouseSensitivitySlider);
            else if (targetPanel == _lanScanPanel) InfernalTheme.Focus(_scanRefreshButton);
        }

        public void OnClickHost()
        {
            SavePlayerName();
            string roomName = _hostRoomNameInput != null ? _hostRoomNameInput.text : "Hellfire LAN Match";
            if (!ReadPort(_hostPortInput, out ushort port)) return;

            SetStatus("Starting the host...");
            if (NetworkConnectManager.Instance != null)
            {
                bool ok = NetworkConnectManager.Instance.StartHost(roomName, port);
                if (!ok)
                {
                    SetStatus("Could not host the game. Check the port and try again.");
                }
            }
            else
            {
                Debug.LogError("[MainMenuUI] NetworkConnectManager.Instance is null!");
            }
        }

        public void OnClickJoinDirectIp()
        {
            SavePlayerName();
            if (!System.Net.IPAddress.TryParse(_joinIpInput?.text.Trim(), out var ip))
            {
                SetStatus("Enter a valid IPv4 address.");
                InfernalTheme.Focus(_joinIpInput);
                return;
            }
            if (!ReadPort(_joinPortInput, out ushort port)) return;

            SetStatus($"Connecting to {ip}:{port}...");
            if (NetworkConnectManager.Instance != null)
            {
                bool ok = NetworkConnectManager.Instance.StartClient(ip.ToString(), port);
                if (!ok)
                {
                    SetStatus("Could not connect to the host.");
                }
            }
        }

        private bool ReadPort(TMP_InputField field, out ushort port)
        {
            port = 7777;
            if (field == null || (ushort.TryParse(field.text, out port) && port > 0)) return true;
            SetStatus("Enter a port from 1 to 65535.");
            InfernalTheme.Focus(field);
            return false;
        }

        public void RefreshLanScan()
        {
            if (LanDiscovery.Instance != null)
            {
                SetScanStatus("Looking for games on your network...");
                ClearRoomList();
                LanDiscovery.Instance.StartListening();
            }
        }

        private void UpdateLanRoomList(IReadOnlyList<LanRoomInfo> rooms)
        {
            ClearRoomList();

            if (rooms == null || rooms.Count == 0)
            {
                SetScanStatus("No local games found.");
                return;
            }

            SetScanStatus($"{rooms.Count} local games found");

            foreach (var room in rooms)
            {
                if (_roomListContent == null) continue;

                var roomItemObj = new GameObject($"Room_{room.HostIp}_{room.Port}");
                roomItemObj.transform.SetParent(_roomListContent, false);

                var img = roomItemObj.AddComponent<Image>();
                img.color = new Color(0.18f, 0.12f, 0.15f, 0.9f);

                var btn = roomItemObj.AddComponent<Button>();
                var colors = btn.colors;
                colors.highlightedColor = new Color(0.4f, 0.2f, 0.2f, 1f);
                colors.pressedColor = new Color(0.6f, 0.1f, 0.1f, 1f);
                btn.colors = colors;

                var rect = roomItemObj.GetComponent<RectTransform>();
                rect.sizeDelta = new Vector2(500f, 45f);

                var txtObj = new GameObject("Text");
                txtObj.transform.SetParent(roomItemObj.transform, false);
                var tmp = txtObj.AddComponent<TextMeshProUGUI>();
                tmp.text = $"{InfernalTheme.DisplayName(room.RoomName)} ({room.HostIp}:{room.Port}) [{room.CurrentPlayers}/{room.MaxPlayers}]";
                tmp.fontSize = 16;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;

                var txtRect = txtObj.GetComponent<RectTransform>();
                txtRect.anchorMin = Vector2.zero;
                txtRect.anchorMax = Vector2.one;
                txtRect.offsetMin = Vector2.zero;
                txtRect.offsetMax = Vector2.zero;

                InfernalTheme.Button(btn);
                roomItemObj.AddComponent<UIButtonFeedback>();

                var capturedRoom = room;
                btn.onClick.AddListener(() =>
                {
                    SavePlayerName();
                    SetStatus($"Joining {InfernalTheme.DisplayName(capturedRoom.RoomName)}...");
                    if (NetworkConnectManager.Instance != null)
                    {
                        NetworkConnectManager.Instance.StartClient(capturedRoom.HostIp, capturedRoom.Port);
                    }
                });
            }
        }

        private void ClearRoomList()
        {
            if (_roomListContent == null) return;
            foreach (Transform child in _roomListContent)
            {
                Destroy(child.gameObject);
            }
        }

        public void OnMouseSensitivityChanged(float value)
        {
            GameSettings.SetMouseSensitivity(value);
            if (_mouseSensitivityValueText != null)
            {
                _mouseSensitivityValueText.text = value.ToString("F1");
            }
        }

        public void OnFovChanged(float value)
        {
            GameSettings.SetFOV(value);
            if (_fovValueText != null)
            {
                _fovValueText.text = $"{Mathf.RoundToInt(value)}°";
            }
        }

        public void OnMasterVolumeChanged(float value)
        {
            GameSettings.SetMasterVolume(value);
            if (_masterVolumeValueText != null)
            {
                _masterVolumeValueText.text = $"{Mathf.RoundToInt(value * 100)}%";
            }
        }

        public void OnReduceScreenShakeChanged(bool value)
        {
            GameSettings.SetReduceScreenShake(value);
            UpdateShakeState(value);
        }

        private void EnsureSettingsControls()
        {
            if (_settingsPanel == null || _mouseSensitivitySlider == null) return;
            var panel = _settingsPanel.transform;
            if (_fovSlider == null)
                _fovSlider = CreateSettingSlider(panel, "Fov", "Field of View", out _fovValueText);
            if (_masterVolumeSlider == null)
                _masterVolumeSlider = CreateSettingSlider(panel, "Volume", "Master Volume", out _masterVolumeValueText);
            if (_reduceScreenShakeToggle == null)
            {
                var row = new GameObject("ScreenShakeToggle", typeof(RectTransform), typeof(Image), typeof(Toggle));
                row.transform.SetParent(panel, false);
                var toggle = row.GetComponent<Toggle>();
                toggle.targetGraphic = row.GetComponent<Image>();
                var centre = new Vector2(.5f, .5f);
                var box = new GameObject("Checkbox", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                box.transform.SetParent(row.transform, false);
                InfernalTheme.Place(box.transform, centre, 149, 0, 40, 40);
                InfernalTheme.Paint(box.transform, "Panel", Color.white);
                box.pixelsPerUnitMultiplier = 5f;
                box.raycastTarget = false;
                toggle.graphic = InfernalTheme.Ornament(box.transform, "Sigil", centre, 0, 0, 25, 25);
                var label = InfernalTheme.Label(row.transform, "Label", "Reduce Screen Shake", -101, 0, 305, 44, 24);
                label.alignment = TextAlignmentOptions.MidlineLeft;
                _shakeStateText = InfernalTheme.Label(row.transform, "ShakeStateText", "", 208, 0, 65, 44, 21);
                _reduceScreenShakeToggle = toggle;
            }
            if (_environmentVfxText == null)
            {
                var row = new GameObject("EnvironmentVfxButton", typeof(RectTransform), typeof(Image), typeof(Button));
                row.transform.SetParent(panel, false);
                bool hasGraphicsProfile = GameSettings.CanSwitchGraphicsProfile;
                InfernalTheme.Place(row.transform, new Vector2(.5f, .5f), hasGraphicsProfile ? -151 : 0, -160,
                    hasGraphicsProfile ? 322 : 555, 48);
                var button = row.GetComponent<Button>();
                button.targetGraphic = row.GetComponent<Image>();
                InfernalTheme.Button(button);
                _environmentVfxText = InfernalTheme.Label(row.transform, "EnvironmentVfxValue", "", 0, 0,
                    hasGraphicsProfile ? 240 : 490, 42, 22);
                _environmentVfxText.raycastTarget = false;
                button.onClick.AddListener(() =>
                {
                    GameSettings.SetEnvironmentVfx((EnvironmentVfxQuality)(((int)GameSettings.EnvironmentVfx + 1) % 3));
                    UpdateEnvironmentVfxLabel();
                });
            }

            if (_graphicsProfileText == null && GameSettings.CanSwitchGraphicsProfile)
            {
                var row = new GameObject("GraphicsProfileButton", typeof(RectTransform), typeof(Image), typeof(Button));
                row.transform.SetParent(panel, false);
                InfernalTheme.Place(row.transform, new Vector2(.5f, .5f), 177, -160, 308, 48);
                var button = row.GetComponent<Button>();
                button.targetGraphic = row.GetComponent<Image>();
                InfernalTheme.Button(button);
                _graphicsProfileText = InfernalTheme.Label(row.transform, "GraphicsProfileValue", "", 0, 0, 276, 42, 20);
                _graphicsProfileText.enableAutoSizing = true;
                _graphicsProfileText.fontSizeMin = 16f;
                _graphicsProfileText.fontSizeMax = 20f;
                _graphicsProfileText.raycastTarget = false;
                button.onClick.AddListener(() =>
                {
                    GameSettings.SetPerformanceProfile(!GameSettings.UsesPerformanceProfile);
                    UpdateGraphicsProfileLabel();
                });
            }
        }

        private void UpdateGraphicsProfileLabel()
        {
            if (_graphicsProfileText != null)
                _graphicsProfileText.text = InfernalSettingsPanel.GraphicsCaption;
        }

        private void UpdateEnvironmentVfxLabel()
        {
            if (_environmentVfxText == null) return;
            _environmentVfxText.text = InfernalSettingsPanel.VfxCaption;
        }

        private void UpdateShakeState(bool on)
        {
            if (_shakeStateText == null) return;
            _shakeStateText.text = on ? "On" : "Off";
            _shakeStateText.color = on ? InfernalTheme.Gold : InfernalTheme.Bone;
        }

        private Slider CreateSettingSlider(Transform panel, string key, string label, out TextMeshProUGUI value)
        {
            var slider = Instantiate(_mouseSensitivitySlider, panel);
            slider.name = key + "Slider";
            slider.onValueChanged = new Slider.SliderEvent();
            InfernalTheme.Label(panel, key + "Label", label, 0, 0, 260, 40, 23);
            value = (TextMeshProUGUI)InfernalTheme.Label(panel, key + "Value", "", 0, 0, 85, 40, 23);
            return slider;
        }

        private void LoadSettings()
        {
            GameSettings.EnsureInitialized();
            UpdateEnvironmentVfxLabel();
            UpdateGraphicsProfileLabel();

            float sensitivity = GameSettings.MouseSensitivity;
            if (_mouseSensitivitySlider != null)
            {
                _mouseSensitivitySlider.onValueChanged.RemoveAllListeners();
                _mouseSensitivitySlider.value = sensitivity;
                _mouseSensitivitySlider.onValueChanged.AddListener(OnMouseSensitivityChanged);
            }
            if (_mouseSensitivityValueText != null)
            {
                _mouseSensitivityValueText.text = sensitivity.ToString("F1");
            }

            float fov = GameSettings.FieldOfView;
            if (_fovSlider != null)
            {
                _fovSlider.minValue = GameSettings.MinFOV;
                _fovSlider.maxValue = GameSettings.MaxFOV;
                _fovSlider.onValueChanged.RemoveAllListeners();
                _fovSlider.value = fov;
                _fovSlider.onValueChanged.AddListener(OnFovChanged);
            }
            if (_fovValueText != null)
            {
                _fovValueText.text = $"{Mathf.RoundToInt(fov)}°";
            }

            float volume = GameSettings.MasterVolume;
            if (_masterVolumeSlider != null)
            {
                _masterVolumeSlider.minValue = 0f;
                _masterVolumeSlider.maxValue = 1f;
                _masterVolumeSlider.onValueChanged.RemoveAllListeners();
                _masterVolumeSlider.value = volume;
                _masterVolumeSlider.onValueChanged.AddListener(OnMasterVolumeChanged);
            }
            if (_masterVolumeValueText != null)
            {
                _masterVolumeValueText.text = $"{Mathf.RoundToInt(volume * 100)}%";
            }

            bool reduceShake = GameSettings.ReduceScreenShake;
            if (_reduceScreenShakeToggle != null)
            {
                _reduceScreenShakeToggle.onValueChanged.RemoveAllListeners();
                _reduceScreenShakeToggle.isOn = reduceShake;
                UpdateShakeState(reduceShake);
                _reduceScreenShakeToggle.onValueChanged.AddListener(OnReduceScreenShakeChanged);
            }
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

        private void LoadPlayerName()
        {
            string savedName = PlayerPrefs.GetString(PlayerIdentity.PlayerNamePrefKey, "Player");
            if (_playerNameInput != null)
            {
                _playerNameInput.SetTextWithoutNotify(InfernalTheme.DisplayName(savedName));
                _playerNameInput.characterLimit = PlayerIdentity.MaxNameLength;
                _playerNameInput.onValidateInput = (_, _, value) => InfernalTheme.SupportedNameCharacter(value);
                _playerNameInput.onValueChanged.RemoveAllListeners();
                _playerNameInput.onValueChanged.AddListener((val) => SavePlayerName(val));
            }
        }

        public void SavePlayerName(string explicitName = null)
        {
            string nameToSave = explicitName != null ? explicitName : (_playerNameInput != null ? _playerNameInput.text : string.Empty);
            nameToSave = nameToSave.Trim();
            if (nameToSave.Length > PlayerIdentity.MaxNameLength)
            {
                nameToSave = nameToSave.Substring(0, PlayerIdentity.MaxNameLength).Trim();
            }
            if (string.IsNullOrEmpty(nameToSave))
            {
                nameToSave = "Player";
            }

            PlayerPrefs.SetString(PlayerIdentity.PlayerNamePrefKey, nameToSave);
            PlayerPrefs.Save();
        }

        private void CheckForDisconnectNotice()
        {
            if (NetworkConnectManager.Instance != null && !string.IsNullOrEmpty(NetworkConnectManager.Instance.DisconnectReason))
            {
                ShowDisconnectModal(NetworkConnectManager.Instance.DisconnectReason);
            }
        }

        public void ShowDisconnectModal(string reason)
        {
            if (_disconnectModal != null)
            {
                _disconnectModal.SetActive(true);
                if (_disconnectReasonText != null)
                {
                    _disconnectReasonText.text = reason;
                }
            }
        }

        public void CloseDisconnectModal()
        {
            if (_disconnectModal != null)
            {
                _disconnectModal.SetActive(false);
            }
        }

        private void SetStatus(string message)
        {
            if (_statusMessageText != null)
            {
                _statusMessageText.text = message;
            }
        }

        private void SetScanStatus(string message)
        {
            if (_scanStatusText != null)
            {
                _scanStatusText.text = message;
            }
        }

        public void OnClickQuit()
        {
            Application.Quit();
        }
    }
}
