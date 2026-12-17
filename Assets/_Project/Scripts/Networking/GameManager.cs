// Script: GameManager.cs
// Mục đích: Quản lý trạng thái vòng lặp game (GameState) và đồng bộ giữa Server và Client qua NGO (Mục 10.1 & 10.2).
// Môi trường thực thi: Cả hai (Server-authoritative cập nhật state, Client quan sát).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Hellfire.Combat;
using Hellfire.Items;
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
    public class GameManager : NetworkBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Game State")]
        [SerializeField] private GameState _initialState = GameState.Lobby;
        [SerializeField] private string _lobbySceneName = "Lobby";
        [SerializeField] private string _gameplaySceneName = "Gameplay";

        public string LobbySceneName => _lobbySceneName;
        public const int IndependentProcedural = 4;
        public NetworkVariable<int> SelectedFloor = new NetworkVariable<int>(1);
        public readonly NetworkVariable<bool> LanCampaign = new();
        public bool NextChapter => LanCampaign.Value && CurrentState.Value == GameState.Victory && SelectedFloor.Value < 3;
        public bool BetweenChapters => LanCampaign.Value && SceneManager.GetActiveScene().name == _lobbySceneName;
        private readonly Dictionary<ulong, Player.PlayerIdentity.Operator> partyPicks = new();
        public readonly NetworkVariable<int> MinePhase = new();
        public readonly NetworkVariable<ulong> MineRoster = new();
        public readonly NetworkVariable<ulong> MineTarget = new(ulong.MaxValue);
        private float targetUntil;

        public void MarkMineTarget(ulong id)
        {
            if (!IsServer) return;
            targetUntil = Time.time + 3f;
            MineTarget.Value = id;
        }

        public void ClearExpiredTarget()
        {
            if (IsServer && Time.time >= targetUntil && MineTarget.Value != ulong.MaxValue)
                MineTarget.Value = ulong.MaxValue;
        }
        public NetworkVariable<int> MineGates = new NetworkVariable<int>();
        public string GameplaySceneName => Expedition.PlayScene(SelectedFloor.Value switch
        {
            1 => Expedition.CoopMine,
            3 => Expedition.Fortress,
            IndependentProcedural => _gameplaySceneName,
            _ => Expedition.Lava
        });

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
            gameObject.AddComponent<ExpeditionResult>();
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
                SelectedFloor.Value = 1;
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
            StopWaitingForCitadel();
            afterIntro=null;
            introPending.Clear();
            UI.StoryIntro.Close();
            CurrentState.OnValueChanged -= HandleStateChanged;
            StopWaitingForLobby();
        }

        private void HandleStateChanged(GameState previousState, GameState newState)
        {
            Debug.Log($"[GameManager] Chuyển trạng thái game: {previousState} -> {newState}");
            OnGameStateChanged?.Invoke(previousState, newState);
        }

        readonly HashSet<ulong> introPending = new();
        Action afterIntro;
        float introTimeout;
        int introId;
        public bool IntroRunning => afterIntro!=null;

        public void BeginIntro(Action loadMap)
        {
            if (!IsServer || !IsSpawned || IntroRunning || CurrentState.Value!=GameState.Lobby) return;
            if (Expedition.Stage == 0 && SelectedFloor.Value == IndependentProcedural)
            {
                loadMap();
                return;
            }
            afterIntro=loadMap;
            introPending.Clear();
            foreach (var id in NetworkManager.ConnectedClientsIds) introPending.Add(id);
            introTimeout=Time.realtimeSinceStartup+105;
            PlayIntroClientRpc(++introId, Expedition.Stage >= 2 ? Expedition.Stage : SelectedFloor.Value);
        }

        [ClientRpc]
        void PlayIntroClientRpc(int id, int chapter)
        {
            UI.StoryIntro.Play(()=>{
                if (this && IsSpawned) IntroDoneServerRpc(id);
            },true,chapter);
        }

        [ServerRpc(RequireOwnership=false)]
        void IntroDoneServerRpc(int id,ServerRpcParams rpc=default)
        {
            if (IntroRunning && id==introId) introPending.Remove(rpc.Receive.SenderClientId);
        }

        [ClientRpc]
        void CloseIntroClientRpc() => UI.StoryIntro.Close();

        void CheckIntro()
        {
            if(!IntroRunning) return;
            introPending.RemoveWhere(id=>!NetworkManager.ConnectedClients.ContainsKey(id));
            if(introPending.Count>0 && Time.realtimeSinceStartup<introTimeout) return;
            var load=afterIntro;
            afterIntro=null;
            introPending.Clear();
            CloseIntroClientRpc();
            if(CurrentState.Value==GameState.Lobby) load();
        }

        private void Update()
        {
            if (!IsServer || _bossRewardWindow != null) return;
            CheckIntro();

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

        private void PlaceUpgradeStations()
        {
            var mine = GameplaySceneName == Expedition.CoopMine;
            if (!mine && GameplaySceneName != Expedition.Lava) return;
            if (!mine && !Dungeon.DungeonManager.Instance) return;
            var center = new Vector3(0,0,125);
            Dungeon.DungeonRoomNode room = null;
            if (!mine)
            {
                var grid = Dungeon.DungeonManager.Instance.Generator.ActiveGrid;
                var path = grid.FindShortestPath(grid.SpawnRoom.GridPosition, grid.BossRoom.GridPosition);
                if (path.Count < 3) return;
                room = grid.Rooms[path[path.Count / 2]];
                center = room.WorldCenter;
            }
            foreach (var name in new[] { "StatsAltar", "WeaponWorkbench" })
            {
                var prefab = NetworkManager.NetworkConfig.Prefabs.Prefabs.Select(e => e.Prefab)
                    .FirstOrDefault(p => p && p.name == name && p.GetComponent<InteractiveShrine>());
                if (!prefab)
                {
                    Debug.LogError($"Missing network upgrade station: {name}");
                    continue;
                }
                float side = name == "StatsAltar" ? -1 : 1;
                var position = center + Vector3.right * side * (mine ? 4f : 3.5f);
                if (room != null)
                {
                    for (int i=0;i<8;i++)
                    {
                        var candidate = room.ClampInside(position + Vector3.forward * (i%2==0?1:-1) * ((i+1)/2)*1.3f,1.7f);
                        var footprint = new Bounds(candidate+Vector3.up,new Vector3(3.2f,2,3.2f));
                        if (room.ObstacleBounds.Any(b=>b.Intersects(footprint))) continue;
                        position=candidate;
                        break;
                    }
                }
                var rotation = Quaternion.Euler(0f, side * 90f, 0f) * prefab.transform.rotation;
                var station = Instantiate(prefab, position, rotation);
                var box = station.GetComponent<BoxCollider>();
                if (box) station.transform.position -= station.transform.TransformVector(new Vector3(box.center.x,0,box.center.z));
                station.GetComponent<NetworkObject>().Spawn(true);
                Debug.Log($"[Upgrades] {name} {position} in {GameplaySceneName}");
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
                if (IsServer) CurrentFloor.Value = LanCampaign.Value ? SelectedFloor.Value : Mathf.Max(1, Expedition.Stage);
                int count = NetworkManager.Singleton != null ? NetworkManager.Singleton.ConnectedClients.Count : 1;
                MineRoster.Value = 0;
                MineTarget.Value = ulong.MaxValue;
                LockedPlayerCount.Value = Mathf.Clamp(count, 1, 4);
                Debug.Log($"[GameManager] Chốt số người chơi khi vào Generating: {LockedPlayerCount.Value} người.");
            }

            GameState oldState = CurrentState.Value;
            CurrentState.Value = newState;
            if (IsServer && oldState == GameState.Generating && newState == GameState.Playing)
                PlaceUpgradeStations();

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

            if (Expedition.Stage == 0 && SelectedFloor.Value == 1) LanCampaign.Value = true;
            if (GameplaySceneName == Expedition.Fortress)
            {
                _citadelLoader = NetworkManager.SceneManager;
                _citadelLoader.OnLoadEventCompleted += EnterCitadel;
            }
            SetState(GameState.Generating);
        }

        // This hand-built map has no procedural DungeonManager to start the party.
        private NetworkSceneManager _citadelLoader;
        private void StopWaitingForCitadel()
        {
            if (_citadelLoader == null) return;
            _citadelLoader.OnLoadEventCompleted -= EnterCitadel;
            _citadelLoader = null;
        }

        private void EnterCitadel(string scene, LoadSceneMode mode, List<ulong> loaded, List<ulong> timedOut)
        {
            if (scene != Expedition.Fortress) return;
            StopWaitingForCitadel();
            if (!IsServer || CurrentState.Value != GameState.Generating) return;
            var marker = SceneManager.GetSceneByName(scene).GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == "PlayerSpawnPoint");
            var origin = marker ? marker.position : new Vector3(7.87f, .12f, -3.24f);
            int index = 0;
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                if (!client.PlayerObject || !loaded.Contains(client.ClientId)) continue;
                var movement = client.PlayerObject.GetComponent<Hellfire.Player.PlayerMovement>();
                if (!movement) continue;
                var position = origin + new Vector3((index % 2) * 1.15f, 0f, index / 2 * 1.25f);
                movement.TeleportOwnerClientRpc(position, Quaternion.identity, new ClientRpcParams {
                    Send = new ClientRpcSendParams { TargetClientIds = new[] { client.ClientId } }
                });
                index++;
            }
            // The baked navigation surface is available only after the scene loads.
            foreach (var mob in FindObjectsByType<Hellfire.AI.EnemyStateMachine>(FindObjectsSortMode.None))
            {
                if (mob.gameObject.scene.name != scene) continue;
                if (mob.TryGetComponent<UnityEngine.AI.NavMeshAgent>(out var agent)) agent.enabled = true;
                // Give the archer a clear view along the inside of the pillar row.
                if (mob is Hellfire.AI.HellspawnArcherAI && agent && agent.isOnNavMesh)
                    agent.Warp(new Vector3(4.4f, mob.transform.position.y, 94f));
                if (!mob.TryGetComponent<Health>(out var health)) continue;
                if (mob is Hellfire.AI.BossStateMachine)
                    health.SetMaxHealth(800f * Dungeon.DungeonEnemySpawner.GetDefaultBossHpMultiplier(LockedPlayerCount.Value));
                else if (health.MaxHealthValue <= 1f) // Original offline test wave had 1 HP.
                    health.SetMaxHealth(mob is Hellfire.AI.RangedZombieAI ? 25f : 60f);
            }
            CurrentFloor.Value = 3;
            SetState(GameState.Playing);
        }

        /// <summary>
        /// Quay về Sảnh Lobby cho lượt chơi mới (Mục 2.3 & 10.2).
        /// </summary>
        public void ReturnToLobby()
        {
            if (!IsServer || (CurrentState.Value != GameState.Victory && CurrentState.Value != GameState.GameOver))
                return;

            if (_returnSceneManager != null) return;
            if (Expedition.CampaignStarted && Expedition.Stage == 3 && CurrentState.Value == GameState.Victory)
                Expedition.CreditsPending = true;
            if (Expedition.Stage >= 2 && !(Expedition.Stage == 2 && CurrentState.Value == GameState.Victory))
            {
                NetworkConnectManager.Instance.Disconnect();
                return;
            }
            partyPicks.Clear();
            if (LanCampaign.Value)
            {
                foreach (var client in NetworkManager.ConnectedClientsList)
                    if (client.PlayerObject && client.PlayerObject.TryGetComponent<Player.PlayerIdentity>(out var identity))
                        partyPicks[client.ClientId] = identity.SelectedOperator.Value;
            }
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
            bool advance = NextChapter && timedOut.Count == 0;
            if (LanCampaign.Value)
            {
                if (advance) SelectedFloor.Value++;
                else
                {
                    if (CurrentState.Value == GameState.Victory) SelectedFloor.Value = 1;
                    LanCampaign.Value = false;
                }
            }
            if (Expedition.Stage == 2 && CurrentState.Value == GameState.Victory) Expedition.EnterFortress();
            var network = NetworkManager.Singleton;
            var prefab = network.NetworkConfig.PlayerPrefab?.GetComponent<NetworkObject>();
            if (prefab != null)
            {
                // Connection-owned players survive a Single scene load. Recreate their per-run state in the new lobby.
                var players = network.ConnectedClientsList.Where(client => client.PlayerObject != null)
                    .OrderBy(client => client.ClientId).Select(client => (client.ClientId, client.PlayerObject)).ToArray();
                foreach (var (_, player) in players) player.Despawn(true);
                foreach (var (clientId, _) in players)
                    if (network.ConnectedClients.ContainsKey(clientId))
                    {
                        var replacement = Instantiate(prefab);
                        if (partyPicks.TryGetValue(clientId, out var pick))
                            replacement.GetComponent<Player.PlayerIdentity>().SelectedOperator.Value = pick;
                        replacement.SpawnAsPlayerObject(clientId, false);
                    }
                Debug.Log($"[GameManager] Lobby player reset completed for {players.Length} connection(s).");
            }
            else
            {
                Debug.LogError("[GameManager] Cannot reset players after the match: missing player prefab.");
            }
            partyPicks.Clear();
            SetState(GameState.Lobby);
            if (advance) StartCoroutine(ContinueParty());
        }

        private IEnumerator ContinueParty()
        {
            // Wait for the lobby load callback to finish before issuing the next network scene event.
            yield return null;
            if (!IsServer || !IsSpawned || !BetweenChapters) yield break;
            var lobby = FindAnyObjectByType<UI.LobbyUI>();
            if (!lobby || NetworkManager.ConnectedClientsList.Any(c => !c.PlayerObject))
            {
                LanCampaign.Value = false;
                yield break;
            }
            BeginIntro(lobby.LoadSelectedMap);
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
