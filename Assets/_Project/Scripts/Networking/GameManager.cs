// Script: GameManager.cs
// Mục đích: Quản lý trạng thái vòng lặp game (GameState) và đồng bộ giữa Server và Client qua NGO (Mục 10.1 & 10.2).
// Môi trường thực thi: Cả hai (Server-authoritative cập nhật state, Client quan sát).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Hellfire.Combat;
using Hellfire.Items;
using Hellfire.UI;
using Unity.Netcode;
using Unity.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Hellfire.Networking
{
    /// <summary>
    /// Các trạng thái vòng lặp trò chơi theo mục 10.2 đặc tả kỹ thuật.
    /// Thứ tự chuyển trạng thái một chiều: Lobby -> Generating -> Playing -> BossFight -> Victory/GameOver -> Lobby.
    /// </summary>
    public enum GameState
    {
        Lobby,
        Generating,
        Playing,
        BossFight,
        Victory,
        GameOver
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public partial class GameManager : NetworkBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Game State")]
        [SerializeField] private GameState _initialState = GameState.Lobby;
        [SerializeField] private string _lobbySceneName = "Lobby";
        [SerializeField] private string _gameplaySceneName = "Gameplay";

        public string LobbySceneName => _lobbySceneName;
        public string GameplaySceneName => SelectedMap.Value switch
        {
            ExpeditionMap.Mine => MineScene,
            ExpeditionMap.Citadel => CitadelScene,
            _ => _gameplaySceneName
        };

        public NetworkVariable<FixedString128Bytes> RoomDisplayName { get; } = new();

        public NetworkVariable<GameState> CurrentState { get; } = new NetworkVariable<GameState>(
            GameState.Lobby,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        /// <summary>
        /// Số lượng người chơi được chốt một lần khi vào trạng thái Generating (Mục 15.3).
        /// </summary>
        public NetworkVariable<int> LockedPlayerCount { get; } = new NetworkVariable<int>(
            1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        public NetworkVariable<int> CurrentFloor { get; } = new NetworkVariable<int>(
            1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public event Action<GameState, GameState> OnGameStateChanged;

        private float _checkGameOverTimer = 0f;
        private Coroutine _bossRewardWindow;
        internal bool IsBossRewardOpen => _bossRewardWindow != null;
        private NetworkSceneManager _returnSceneManager;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (GetComponent<MatchSummaryManager>() == null)
            {
                gameObject.AddComponent<MatchSummaryManager>();
            }
        }

        public override void OnNetworkSpawn()
        {
            CurrentState.OnValueChanged += HandleStateChanged;

            if (IsServer)
            {
                CurrentState.Value = _initialState;
                string room = NetworkConnectManager.Instance?.CurrentRoomName ?? "Hellfire";
                RoomDisplayName.Value = new FixedString128Bytes(room.Length > 30 ? room.Substring(0, 30) : room);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (_bossRewardWindow != null)
            {
                StopCoroutine(_bossRewardWindow);
                _bossRewardWindow = null;
            }
            CurrentState.OnValueChanged -= HandleStateChanged;
            StopWaitingForLobby();
            StopExpeditionLoad();
            ExpeditionStory.Close();
        }

        private void HandleStateChanged(GameState previousState, GameState newState)
        {
            Debug.Log($"[GameManager] Chuyển trạng thái game: {previousState} -> {newState}");
            OnGameStateChanged?.Invoke(previousState, newState);
        }

        private void Update()
        {
            if (!IsServer || _bossRewardWindow != null) return;
            TickExpedition();

            // Kiểm tra điều kiện thất bại (GameOver) định kỳ mỗi 0.5s (Mục 3.3 & 10.2)
            if (CurrentState.Value == GameState.Playing || CurrentState.Value == GameState.BossFight)
            {
                _checkGameOverTimer += Time.deltaTime;
                if (_checkGameOverTimer >= 0.5f)
                {
                    _checkGameOverTimer = 0f;
                    CheckGameOverCondition();
                }
            }
        }

        private void CheckGameOverCondition()
        {
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.ConnectedClients.Count == 0)
            {
                return;
            }

            int totalPlayers = 0;
            int defeatedPlayers = 0;

            foreach (var kvp in NetworkManager.Singleton.ConnectedClients)
            {
                var client = kvp.Value;
                if (client != null && client.PlayerObject != null)
                {
                    totalPlayers++;
                    var health = client.PlayerObject.GetComponent<Health>();
                    if (health != null)
                    {
                        if (health.IsDead.Value || health.IsDowned.Value)
                        {
                            defeatedPlayers++;
                        }
                    }
                }
            }

            // Toàn bộ người chơi trong phòng cùng gục hoặc chết -> Game Over (Mục 3.3)
            if (totalPlayers > 0 && defeatedPlayers == totalPlayers)
            {
                Debug.Log("[GameManager] Toàn bộ người chơi đã gục ngã! Kích hoạt GameOver.");
                SetState(GameState.GameOver);
            }
        }

        /// <summary>
        /// Chỉ Server hoặc Offline mới có quyền thay đổi trạng thái Game.
        /// </summary>
        public void SetState(GameState newState)
        {
            if (!GameModeHelper.IsServerOrOffline)
            {
                Debug.LogWarning("[GameManager] Chỉ Server mới có quyền thay đổi GameState!");
                return;
            }

            if (CurrentState.Value == newState)
            {
                return;
            }

            // Chốt số người chơi một lần khi vào Generating (Mục 15.3)
            if (newState == GameState.Generating)
            {
                if (IsServer) CurrentFloor.Value = 1; // New run only; no floor transition in section 20.8.
                int count = NetworkManager.Singleton != null ? NetworkManager.Singleton.ConnectedClients.Count : 1;
                LockedPlayerCount.Value = Mathf.Clamp(count, 1, 4);
                Debug.Log($"[GameManager] Chốt số người chơi khi vào Generating: {LockedPlayerCount.Value} người.");
            }

            GameState oldState = CurrentState.Value;
            CurrentState.Value = newState;

            if (GameModeHelper.IsOffline)
            {
                OnGameStateChanged?.Invoke(oldState, newState);
            }
        }

        /// <summary>
        /// Kích hoạt khi Boss bị tiêu diệt (Mục 5.2 & 10.2).
        /// </summary>
        public void TriggerVictory(LootChest bossReward = null)
        {
            if (!GameModeHelper.IsServerOrOffline) return;
            if (_bossRewardWindow != null || CurrentState.Value == GameState.Victory) return;
            if (bossReward != null && !bossReward.Opened && CurrentState.Value == GameState.BossFight)
            {
                _bossRewardWindow = StartCoroutine(WaitForBossReward(bossReward));
                return;
            }
            Debug.Log("[GameManager] Chúa quỷ đã bị hạ gục! Kích hoạt Chiến Thắng (Victory).");
            SetState(GameState.Victory);
        }

        private IEnumerator WaitForBossReward(LootChest reward)
        {
            const float openWindowSeconds = 10f;
            double deadline = Time.realtimeSinceStartupAsDouble + openWindowSeconds;
            while (CurrentState.Value == GameState.BossFight && reward != null && !reward.Opened &&
                Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            if (CurrentState.Value == GameState.BossFight && reward != null && reward.Opened)
                yield return new WaitForSecondsRealtime(2.5f);
            _bossRewardWindow = null;
            if (CurrentState.Value == GameState.BossFight) TriggerVictory();
        }

        /// <summary>
        /// Bắt đầu lượt chơi từ Lobby sang Generating (Mục 15.1 & 16.4).
        /// </summary>
        public void StartGameFromLobby()
        {
            if (!IsServer)
            {
                Debug.LogWarning("[GameManager] Chỉ Host mới có quyền bắt đầu game!");
                return;
            }

            SetState(GameState.Generating);
        }

        /// <summary>
        /// Quay về Sảnh Lobby cho lượt chơi mới (Mục 2.3 & 10.2).
        /// </summary>
        public void ReturnToLobby()
        {
            if (!IsServer || (CurrentState.Value != GameState.Victory && CurrentState.Value != GameState.GameOver))
                return;

            if (_returnSceneManager != null) return;
            var sceneManager = NetworkManager.Singleton?.SceneManager;
            if (sceneManager != null)
            {
                Debug.Log($"[GameManager] Host đang chuyển tất cả người chơi về Sảnh ({_lobbySceneName})...");
                _returnSceneManager = sceneManager;
                sceneManager.OnLoadEventCompleted += FinishReturnToLobby;
                var status = sceneManager.LoadScene(_lobbySceneName, LoadSceneMode.Single);
                if (status != SceneEventProgressStatus.Started)
                {
                    StopWaitingForLobby();
                    Debug.LogWarning($"[GameManager] Không mở được sảnh: {status}");
                }
            }
            else
            {
                SetState(GameState.Lobby);
                SceneManager.LoadScene(_lobbySceneName);
            }
        }

        private void StopWaitingForLobby()
        {
            if (_returnSceneManager == null) return;
            _returnSceneManager.OnLoadEventCompleted -= FinishReturnToLobby;
            _returnSceneManager = null;
        }

        private void FinishReturnToLobby(string sceneName, LoadSceneMode mode, List<ulong> completed, List<ulong> timedOut)
        {
            if (sceneName != _lobbySceneName || mode != LoadSceneMode.Single) return;
            StopWaitingForLobby();
            AdvanceExpedition(timedOut.Count == 0);
            var network = NetworkManager.Singleton;
            var prefab = network.NetworkConfig.PlayerPrefab?.GetComponent<NetworkObject>();
            if (prefab != null)
            {
                // Connection-owned players survive a Single scene load. Recreate their per-run state in the new lobby.
                var players = network.ConnectedClientsList.Where(client => client.PlayerObject != null)
                    .OrderBy(client => client.ClientId).Select(client => (client.ClientId, client.PlayerObject,
                        client.PlayerObject.GetComponent<Player.PlayerIdentity>().SelectedOperator.Value)).ToArray();
                foreach (var (_, player, _) in players) player.Despawn(true);
                foreach (var (clientId, _, selection) in players)
                    if (network.ConnectedClients.ContainsKey(clientId))
                    {
                        var player = Instantiate(prefab);
                        player.GetComponent<Player.PlayerIdentity>().SelectedOperator.Value = selection;
                        player.SpawnAsPlayerObject(clientId, false);
                    }
                Debug.Log($"[GameManager] Lobby player reset completed for {players.Length} connection(s).");
            }
            else
            {
                Debug.LogError("[GameManager] Cannot reset players after the match: missing player prefab.");
            }
            SetState(GameState.Lobby);
        }

        public bool CanPlayerMove()
        {
            // Nếu đang test offline (không có NetworkManager hoặc chưa bật mạng), luôn cho phép di chuyển
            if (GameModeHelper.IsOffline)
            {
                return true;
            }

            return CurrentState.Value == GameState.Playing || CurrentState.Value == GameState.BossFight;
        }
    }
}
