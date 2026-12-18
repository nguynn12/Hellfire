// Script: LobbyUI.cs
// Mục đích: Quản lý giao diện phòng chờ Lobby, hiển thị danh sách người chơi kèm chip màu/số/tên, hệ thống Ready-up, và hiển thị IP LAN kèm nút Sao chép (Mục 16.1 & 16.10 đặc tả kỹ thuật).
// Môi trường thực thi: Cả hai (Hiển thị cho mọi client, Host có thêm quyền Start game).

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using Hellfire.Networking;
using Hellfire.Player;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Hellfire.UI
{
    [DisallowMultipleComponent]
    public class LobbyUI : MonoBehaviour
    {
        [Header("Room Info")]
        [SerializeField] private TextMeshProUGUI _roomTitleText;
        [SerializeField] private TextMeshProUGUI _playerCountText;
        [SerializeField] private TextMeshProUGUI _connectionInfoText;
        [SerializeField] private Button _copyIpButton;
        [SerializeField] private TextMeshProUGUI _copyFeedbackText;

        [Header("Player Slots (Max 4 - Mục 16.1)")]
        [SerializeField] private List<TextMeshProUGUI> _playerSlotTexts = new List<TextMeshProUGUI>();

        [Header("Controls (Mục 16.10)")]
        [SerializeField] private Button _startGameButton;
        [SerializeField] private TextMeshProUGUI _startGameButtonText;
        [SerializeField] private Button _readyButton;
        [SerializeField] private TextMeshProUGUI _readyButtonText;
        [SerializeField] private Button _leaveRoomButton;
        [SerializeField] private TextMeshProUGUI _waitingHostText;

        [Header("Scenes")]
        [SerializeField] private string _gameplaySceneName = "Gameplay";

        private string _primaryHostIp = "127.0.0.1";
        private bool _playerSlotsDirty;
        private GameManager _lobbyState;
        private NetworkManager _lobbyNetwork;

        private void Awake()
        {
            AutoResolveReferences();
        }

        private void OnEnable() => StartCoroutine(Expedition.EnterDungeon(this));

        private static void ReleaseLobbyCursor()
        {
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused) ReleaseLobbyCursor();
        }

        private void Start()
        {
            ReleaseLobbyCursor();
            AutoResolveReferences();
            RegisterButtonListeners();
            UpdateUI();
            InfernalLayouts.Lobby(GetComponentInParent<Canvas>().transform);
            if (Expedition.Stage == 0 && _copyIpButton)
            {
                for (int i=0; i<3; i++)
                {
                    var choice = (PlayerIdentity.Operator)i;
                    _operators[i] = Choice("Operator" + i, 44 + 176*i, -106, 168,
                        () => OperatorDesk.Open(this, choice));
                }
                _mapChoice = Choice("SelectFloor", -304, -94, 322, ChooseNextFloor);
            }
            InfernalTheme.Focus(NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer ? _startGameButton : _readyButton);
            AttachButtonFeedbacks();

            _lobbyNetwork = NetworkManager.Singleton;
            if (_lobbyNetwork != null)
            {
                _lobbyNetwork.OnClientConnectedCallback += HandleClientListChanged;
                _lobbyNetwork.OnClientDisconnectCallback += HandleClientListChanged;
            }

            PlayerIdentity.OnAnyPlayerIdentityChanged += HandleIdentityChanged;
            BindLobbyState();
        }

        private void AutoResolveReferences()
        {
            var canvas = GetComponentInParent<Canvas>();
            Transform root = canvas != null ? canvas.transform : transform.root;

            if (_roomTitleText == null) _roomTitleText = FindComponentInHierarchy<TextMeshProUGUI>(root, "LobbyTitle");
            if (_connectionInfoText == null) _connectionInfoText = FindComponentInHierarchy<TextMeshProUGUI>(root, "ConnectionInfo");
            if (_playerCountText == null) _playerCountText = FindComponentInHierarchy<TextMeshProUGUI>(root, "PlayerCount");
            if (_waitingHostText == null) _waitingHostText = FindComponentInHierarchy<TextMeshProUGUI>(root, "WaitingHostText");
            if (_startGameButton == null) _startGameButton = FindComponentInHierarchy<Button>(root, "StartGameButton");
            if (_leaveRoomButton == null) _leaveRoomButton = FindComponentInHierarchy<Button>(root, "LeaveButton");

            if (_startGameButton != null && _startGameButtonText == null)
            {
                _startGameButtonText = _startGameButton.GetComponentInChildren<TextMeshProUGUI>();
            }

            // Tự động tìm hoặc tạo nút Sẵn sàng (Ready) cho Client (Mục 16.10)
            if (_readyButton == null) _readyButton = FindComponentInHierarchy<Button>(root, "ReadyButton");
            if (_readyButton == null && _leaveRoomButton != null)
            {
                var readyObj = Instantiate(_leaveRoomButton.gameObject, _leaveRoomButton.transform.parent);
                readyObj.name = "ReadyButton";
                _readyButton = readyObj.GetComponent<Button>();
                _readyButtonText = readyObj.GetComponentInChildren<TextMeshProUGUI>();

                var rRect = readyObj.GetComponent<RectTransform>();
                var lRect = _leaveRoomButton.GetComponent<RectTransform>();
                if (rRect != null && lRect != null)
                {
                    rRect.anchoredPosition = lRect.anchoredPosition + new Vector2(0f, 55f);
                }

                var img = readyObj.GetComponent<Image>();
                if (img != null)
                {
                    img.color = new Color(0.1f, 0.45f, 0.2f, 1f);
                }
            }
            else if (_readyButton != null && _readyButtonText == null)
            {
                _readyButtonText = _readyButton.GetComponentInChildren<TextMeshProUGUI>();
            }

            // Tự động tìm hoặc tạo nút Copy Address (Mục 16.10)
            if (_copyIpButton == null) _copyIpButton = FindComponentInHierarchy<Button>(root, "CopyIpButton");
            if (_copyIpButton == null && _connectionInfoText != null)
            {
                var copyObj = new GameObject("CopyIpButton", typeof(RectTransform), typeof(Image), typeof(Button));
                copyObj.transform.SetParent(_connectionInfoText.transform.parent, false);

                var cRect = copyObj.GetComponent<RectTransform>();
                cRect.anchorMin = new Vector2(0.5f, 1f);
                cRect.anchorMax = new Vector2(0.5f, 1f);
                cRect.pivot = new Vector2(0.5f, 1f);
                cRect.anchoredPosition = new Vector2(210f, -85f);
                cRect.sizeDelta = new Vector2(100f, 28f);

                var img = copyObj.GetComponent<Image>();
                img.color = new Color(0.2f, 0.35f, 0.5f, 0.95f);

                _copyIpButton = copyObj.GetComponent<Button>();
                _copyIpButton.targetGraphic = img;

                var textObj = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
                textObj.transform.SetParent(copyObj.transform, false);
                var tmp = textObj.GetComponent<TextMeshProUGUI>();
                tmp.text = "Copy Address";
                tmp.fontSize = 12;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                var tRect = textObj.GetComponent<RectTransform>();
                tRect.anchorMin = Vector2.zero;
                tRect.anchorMax = Vector2.one;
                tRect.offsetMin = Vector2.zero;
                tRect.offsetMax = Vector2.zero;
            }

            if (_playerSlotTexts == null || _playerSlotTexts.Count == 0)
            {
                _playerSlotTexts = new List<TextMeshProUGUI>();
                for (int i = 1; i <= 4; i++)
                {
                    var slot = FindComponentInHierarchy<TextMeshProUGUI>(root, $"PlayerSlot_{i}");
                    if (slot != null) _playerSlotTexts.Add(slot);
                }
            }
        }

        private void RegisterButtonListeners()
        {
            if (_startGameButton != null)
            {
                _startGameButton.onClick.RemoveAllListeners();
                _startGameButton.onClick.AddListener(OnClickStartGame);
            }

            if (_readyButton != null)
            {
                _readyButton.onClick.RemoveAllListeners();
                _readyButton.onClick.AddListener(OnClickToggleReady);
            }

            if (_leaveRoomButton != null)
            {
                _leaveRoomButton.onClick.RemoveAllListeners();
                _leaveRoomButton.onClick.AddListener(OnClickLeaveRoom);
            }

            if (_copyIpButton != null)
            {
                _copyIpButton.onClick.RemoveAllListeners();
                _copyIpButton.onClick.AddListener(OnClickCopyIp);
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

        private void OnDestroy()
        {
            if (_lobbyNetwork != null)
            {
                _lobbyNetwork.OnClientConnectedCallback -= HandleClientListChanged;
                _lobbyNetwork.OnClientDisconnectCallback -= HandleClientListChanged;
            }

            PlayerIdentity.OnAnyPlayerIdentityChanged -= HandleIdentityChanged;
            UnbindLobbyState();
        }

        private readonly Button[] _operators = new Button[3];
        private static readonly string[] OperatorNames = { "WINTER", "TACTICAL", "S.W.A.T." };
        private Button _mapChoice;
        private int _lastPick = -1;
        private int _lastMap = -1;
        private Button Choice(string id, float x, float y, float width, UnityEngine.Events.UnityAction callback)
        {
            var button = Instantiate(_copyIpButton, _copyIpButton.transform.parent);
            button.name = id;
            InfernalTheme.CardButton(button);
            var rect = (RectTransform)button.transform;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width,50);
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(callback);
            button.gameObject.SetActive(true);
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.enableAutoSizing = true;
            label.fontSizeMin = 13;
            label.fontSizeMax = 21;
            return button;
        }

        public void ChooseNextFloor()
        {
            var game = GameManager.Instance;
            if (game && game.IsServer && !Expedition.PrivateCampaign && !game.BetweenChapters && !game.IntroRunning && game.CurrentState.Value == GameState.Lobby)
            {
                game.SelectedFloor.Value = game.SelectedFloor.Value % 3 + 1;
                foreach (var client in game.NetworkManager.ConnectedClientsList)
                {
                    if (client.ClientId == Unity.Netcode.NetworkManager.ServerClientId || !client.PlayerObject) continue;
                    if (client.PlayerObject.TryGetComponent<PlayerIdentity>(out var identity)) identity.IsReady.Value = false;
                }
            }
        }

        private void LateUpdate()
        {
            ReleaseLobbyCursor();
            BindLobbyState();
            if (GameManager.Instance && GameManager.Instance.BetweenChapters) return;
            if (_mapChoice && PlayerIdentity.LocalIdentity && GameManager.Instance)
            {
                var game = GameManager.Instance;
                int pick = (int)PlayerIdentity.LocalIdentity.SelectedOperator.Value;
                if (pick != _lastPick)
                {
                    _lastPick = pick;
                    for (int i=0; i<3; i++)
                    {
                        var label = _operators[i].GetComponentInChildren<TMP_Text>(true);
                        label.text = i == pick ? "[ " + OperatorNames[i] + " ]" : OperatorNames[i];
                        label.color = i == pick ? new Color(1f,.76f,.39f) : Color.white;
                    }
                }
                int map = game.SelectedFloor.Value;
                if (_lastMap != map)
                {
                    _lastMap = map;
                    _mapChoice.interactable = game.IsServer && !Expedition.PrivateCampaign;
                    string floor = map switch
                    {
                        1 => "01-03  /  CAMPAIGN",
                        3 => "03   /   CITADEL",
                        GameManager.IndependentProcedural => "INFERNAL DUNGEON",
                        _ => "02   /   FIRE + ICE"
                    };
                    _mapChoice.GetComponentInChildren<TMP_Text>(true).text = game.IsServer && !Expedition.PrivateCampaign ? (map == 1 ? floor : "MAP    " + floor) + "   >" : floor;
                }
            }
            if (!_playerSlotsDirty) return;
            _playerSlotsDirty = false;
            UpdatePlayerSlots();
            UpdateHostStartButtonState();
            UpdateClientReadyButtonState();
        }

        private void BindLobbyState()
        {
            var state = GameManager.Instance;
            if (_lobbyState == state) return;
            UnbindLobbyState();
            _lobbyState = state;
            _playerSlotsDirty = true;
            if (state == null) return;
            state.RoomDisplayName.OnValueChanged += HandleRoomNameChanged;
            state.OnGameStateChanged += HandleLobbyStateChanged;
            HandleRoomNameChanged(default, state.RoomDisplayName.Value);
        }

        private void UnbindLobbyState()
        {
            if (ReferenceEquals(_lobbyState, null)) return;
            _lobbyState.RoomDisplayName.OnValueChanged -= HandleRoomNameChanged;
            _lobbyState.OnGameStateChanged -= HandleLobbyStateChanged;
            _lobbyState = null;
        }

        private void HandleLobbyStateChanged(GameState previous, GameState current) => _playerSlotsDirty = true;

        private static bool CanUseLobbyControls(NetworkManager network)
        {
            var player = network?.LocalClient?.PlayerObject;
            return GameManager.Instance?.CurrentState.Value == GameState.Lobby &&
                player != null && player.IsSpawned && player.IsOwner;
        }

        private void HandleClientListChanged(ulong clientId)
        {
            _playerSlotsDirty = true;
        }

        private void HandleRoomNameChanged(Unity.Collections.FixedString128Bytes previous, Unity.Collections.FixedString128Bytes current)
        {
            if (_roomTitleText != null)
            {
                _roomTitleText.richText = false;
                _roomTitleText.text = current.Length == 0 ? "Expedition Lobby" : InfernalTheme.DisplayName(current.ToString());
            }
        }

        private void HandleIdentityChanged()
        {
            _playerSlotsDirty = true;
        }

        private void UpdateUI()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;

            bool isHost = nm.IsServer;

            if (_roomTitleText != null)
            {
                string title = GameManager.Instance?.RoomDisplayName.Value.ToString();
                _roomTitleText.richText = false;
                _roomTitleText.text = string.IsNullOrEmpty(title) ? "Expedition Lobby" : InfernalTheme.DisplayName(title);
            }

            // Hiển thị IP LAN của Host kèm nút sao chép (Mục 16.10)
            if (isHost)
            {
                var ipList = GetLocalLanIPv4Addresses();
                _primaryHostIp = ipList.Count > 0 ? ipList[0] : "127.0.0.1";
                ushort port = NetworkConnectManager.Instance != null ? NetworkConnectManager.Instance.CurrentPort : (ushort)7777;

                string ipDisplay = $"IP LAN: {_primaryHostIp}:{port}";
                if (ipList.Count > 1)
                {
                    ipDisplay += $" (also {string.Join(", ", ipList.GetRange(1, Mathf.Min(2, ipList.Count - 1)))})";
                }

                if (_connectionInfoText != null)
                {
                    _connectionInfoText.text = ipDisplay;
                }

                if (_copyIpButton != null)
                {
                    _copyIpButton.gameObject.SetActive(true);
                }
            }
            else
            {
                if (_connectionInfoText != null)
                {
                    _connectionInfoText.text = "Connected to Host";
                }

                if (_copyIpButton != null)
                {
                    _copyIpButton.gameObject.SetActive(false);
                }
            }

            // Nút Bắt đầu chỉ hiển thị cho Host (Mục 10.1 & 16.10)
            if (_startGameButton != null)
            {
                _startGameButton.gameObject.SetActive(isHost);
            }

            // Nút Sẵn sàng chỉ hiển thị cho Client (Mục 16.10: "Host mặc định coi như sẵn sàng")
            if (_readyButton != null)
            {
                _readyButton.gameObject.SetActive(!isHost);
            }

            if (_waitingHostText != null)
            {
                _waitingHostText.gameObject.SetActive(!isHost);
            }

            UpdatePlayerSlots();
            UpdateHostStartButtonState();
            UpdateClientReadyButtonState();
        }

        /// <summary>
        /// Host chỉ bấm được Bắt đầu khi mọi người chơi khác đã sẵn sàng (Mục 16.10).
        /// Cho phép bắt đầu khi chỉ có một mình Host (số người = 1).
        /// </summary>
        private void UpdateHostStartButtonState()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || _startGameButton == null) return;
            if (!CanUseLobbyControls(nm))
            {
                _startGameButton.interactable = false;
                return;
            }

            int connectedCount = nm.ConnectedClientsIds.Count;

            // Nếu chỉ có 1 mình Host -> Cho phép bắt đầu ngay
            if (connectedCount <= 1)
            {
                _startGameButton.interactable = true;
                if (_startGameButtonText != null)
                {
                    _startGameButtonText.text = "Start Solo Game";
                }
                return;
            }

            // Kiểm tra xem mọi client khác đã sẵn sàng chưa
            bool allOthersReady = true;
            foreach (ulong clientId in nm.ConnectedClientsIds)
            {
                if (clientId == NetworkManager.ServerClientId) continue;

                var identity = PlayerIdentity.GetByClientId(clientId);
                if (identity == null || !identity.IsReady.Value)
                {
                    allOthersReady = false;
                    break;
                }
            }

            _startGameButton.interactable = allOthersReady;
            if (_startGameButtonText != null)
            {
                _startGameButtonText.text = allOthersReady
                    ? "Start Game"
                    : "Waiting for Players";
            }
        }

        /// <summary>
        /// Cập nhật hiển thị nút Sẵn sàng của Client.
        /// </summary>
        private void UpdateClientReadyButtonState()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.IsServer || _readyButton == null) return;

            var localIdentity = PlayerIdentity.LocalIdentity;
            _readyButton.interactable = CanUseLobbyControls(nm);
            bool isReady = localIdentity != null && localIdentity.IsReady.Value;

            if (_readyButtonText != null)
            {
                _readyButtonText.text = isReady ? "Cancel Ready" : "Ready";
            }

            var btnImg = _readyButton.GetComponent<Image>();
            if (btnImg != null)
            {
                btnImg.color = isReady ? InfernalTheme.Gold : Color.white;
            }
        }

        /// <summary>
        /// Cập nhật danh sách slot người chơi hiển thị chip màu + số + tên + dấu sẵn sàng (Mục 16.1 & 16.10).
        /// </summary>
        private void UpdatePlayerSlots()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;

            var clientIds = nm.ConnectedClientsIds;
            int connectedCount = clientIds.Count;
            int maxPlayers = NetworkConnectManager.Instance != null ? NetworkConnectManager.Instance.MaxPlayers : 4;

            if (_playerCountText != null)
            {
                _playerCountText.text = $"Players {connectedCount}/{maxPlayers}";
            }

            for (int i = 0; i < _playerSlotTexts.Count; i++)
            {
                if (_playerSlotTexts[i] == null) continue;
                if (i >= maxPlayers) { _playerSlotTexts[i].gameObject.SetActive(false); continue; }

                if (i < connectedCount)
                {
                    ulong id = clientIds[i];
                    bool isSlotHost = id == NetworkManager.ServerClientId;
                    bool isLocal = id == nm.LocalClientId;

                    var identity = PlayerIdentity.GetByClientId(id);
                    if (identity != null)
                    {
                        int colorIndex = identity.ColorIndex.Value;
                        int number = PlayerPalette.GetPlayerNumber(colorIndex);
                        string hex = PlayerPalette.GetColorHex(colorIndex);
                        string playerName = InfernalTheme.DisplayName(identity.PlayerName.Value.ToString());
                        bool isReady = identity.IsReady.Value;

                        string statusTag = isSlotHost
                            ? "<color=#CBB183>[Host]</color>"
                            : (isReady ? "<color=#CBB183>[Ready]</color>" : "<color=#E59659>[Not Ready]</color>");

                        string youTag = isLocal ? " (You)" : "";

                        // Format chuẩn: Slot N: [Số] Tên [Trạng thái] (Mục 16.1)
                        _playerSlotTexts[i].text = $"<color={hex}>[{number}]</color>   <b>{playerName}</b>   {statusTag}{youTag}  {OperatorNames[(int)identity.SelectedOperator.Value]}";
                        _playerSlotTexts[i].color = Color.white;
                    }
                    else
                    {
                        string roleTag = isSlotHost ? " [Host]" : "";
                        string youTag = isLocal ? " (You)" : "";
                        _playerSlotTexts[i].text = $"{i + 1:00}   Player #{id}{roleTag}{youTag} <color=#E59659>[Connecting]</color>";
                        _playerSlotTexts[i].color = isLocal ? Color.green : Color.white;
                    }
                }
                else
                {
                    _playerSlotTexts[i].text = $"{i + 1:00}   Open Slot";
                    _playerSlotTexts[i].color = InfernalTheme.Muted;
                }
            }
        }

        public void OnClickToggleReady()
        {
            var localIdentity = PlayerIdentity.LocalIdentity;
            if (localIdentity != null && CanUseLobbyControls(NetworkManager.Singleton))
            {
                bool currentReady = localIdentity.IsReady.Value;
                localIdentity.SetReadyServerRpc(!currentReady);
            }
        }

        public void OnClickCopyIp()
        {
            ushort port = NetworkConnectManager.Instance != null ? NetworkConnectManager.Instance.CurrentPort : (ushort)7777;
            string fullIp = $"{_primaryHostIp}:{port}";
            GUIUtility.systemCopyBuffer = fullIp;

            if (_connectionInfoText != null)
            {
                _connectionInfoText.text = $"<color=#CBB183>Copied {fullIp}</color>";
            }
        }

        public void OnClickStartGame()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer)
            {
                Debug.LogWarning("[LobbyUI] Chỉ Host mới có quyền bắt đầu game!");
                return;
            }
            if (!CanUseLobbyControls(nm)) return;

            // Kiểm tra lại tính sẵn sàng trước khi cho phép load scene
            int connectedCount = nm.ConnectedClientsIds.Count;
            if (connectedCount > 1)
            {
                foreach (ulong clientId in nm.ConnectedClientsIds)
                {
                    if (clientId == NetworkManager.ServerClientId) continue;
                    var identity = PlayerIdentity.GetByClientId(clientId);
                    if (identity == null || !identity.IsReady.Value)
                    {
                        Debug.LogWarning("[LobbyUI] Vẫn còn người chơi chưa sẵn sàng!");
                        return;
                    }
                }
            }

            if (nm.SceneManager == null)
            {
                Debug.LogError("[LobbyUI] NetworkSceneManager không khả dụng!");
                return;
            }

            if (GameManager.Instance)
            {
                GameManager.Instance.BeginIntro(LoadSelectedMap);
                return;
            }
            LoadSelectedMap();
        }

        internal void LoadSelectedMap()
        {
            var nm=NetworkManager.Singleton;
            if (!nm || !nm.IsServer || nm.SceneManager==null) return;
            var playScene = GameManager.Instance ? GameManager.Instance.GameplaySceneName : Expedition.PlayScene(_gameplaySceneName);
            var status = nm.SceneManager.LoadScene(playScene, LoadSceneMode.Single);
            if (status != SceneEventProgressStatus.Started)
            {
                if (GameManager.Instance) GameManager.Instance.LanCampaign.Value = false;
                Debug.LogWarning($"[LobbyUI] Chưa thể tải {playScene} ({status}). Host có thể thử lại.");
                return;
            }

            GameManager.Instance?.StartGameFromLobby();
            Debug.Log($"[LobbyUI] Host bắt đầu chuyển scene sang {playScene} qua NetworkSceneManager.");
        }

        public void OnClickLeaveRoom()
        {
            if (NetworkConnectManager.Instance != null)
            {
                NetworkConnectManager.Instance.Disconnect();
            }
        }

        /// <summary>
        /// Lấy tối đa 3 địa chỉ IPv4 LAN thuộc dải riêng (192.168.x.x, 10.x.x.x, 172.16-31.x.x) theo mục 16.10.
        /// </summary>
        public static List<string> GetLocalLanIPv4Addresses()
        {
            var results = new List<string>();
            try
            {
                var host = Dns.GetHostEntry(Dns.GetHostName());
                foreach (var ip in host.AddressList)
                {
                    if (ip.AddressFamily == AddressFamily.InterNetwork)
                    {
                        byte[] b = ip.GetAddressBytes();
                        // 10.x.x.x
                        if (b[0] == 10)
                        {
                            results.Add(ip.ToString());
                        }
                        // 172.16.x.x - 172.31.x.x
                        else if (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                        {
                            results.Add(ip.ToString());
                        }
                        // 192.168.x.x
                        else if (b[0] == 192 && b[1] == 168)
                        {
                            results.Add(ip.ToString());
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LobbyUI] Không thể đọc danh sách IP LAN: {ex.Message}");
            }

            if (results.Count == 0)
            {
                results.Add("127.0.0.1");
            }

            if (results.Count > 3)
            {
                results = results.GetRange(0, 3);
            }

            return results;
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
    }
}
