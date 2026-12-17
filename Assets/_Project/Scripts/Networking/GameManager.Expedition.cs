using System;
using System.Collections.Generic;
using Hellfire.AI;
using Hellfire.Combat;
using Hellfire.Player;
using Hellfire.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Hellfire.Networking
{
    public enum ExpeditionMap : byte
    {
        Mine,
        InfernalDungeon,
        Citadel
    }

    public partial class GameManager
    {
        public const string MineScene = "Floor01Coop";
        public const string CitadelScene = "Floor4";

        public readonly NetworkVariable<ExpeditionMap> SelectedMap = new(ExpeditionMap.InfernalDungeon);
        public readonly NetworkVariable<bool> Campaign = new();
        public readonly NetworkVariable<bool> CampaignLocked = new();
        public readonly NetworkVariable<bool> IntroPlaying = new();
        public readonly NetworkVariable<bool> CampaignCompleted = new();
        public readonly NetworkVariable<int> MinePhase = new();
        public readonly NetworkVariable<int> MineGates = new();
        public readonly NetworkVariable<ulong> MineRoster = new();
        public readonly NetworkVariable<ulong> MineTarget = new(ulong.MaxValue);

        public bool NextChapter => Campaign.Value && CurrentState.Value == GameState.Victory &&
            SelectedMap.Value != ExpeditionMap.Citadel;

        private readonly HashSet<ulong> _pendingIntro = new();
        private NetworkSceneManager _loadingScenes;
        private float _introDeadline;
        private int _introId;
        private float _mineTargetUntil;

        public static string DisplayMap(ExpeditionMap map) => map switch
        {
            ExpeditionMap.Mine => "01  INFECTED EXCAVATION",
            ExpeditionMap.Citadel => "03  CITADEL",
            _ => "02  INFERNAL DUNGEON"
        };

        public void SelectNextMap()
        {
            if (!CanChangeExpedition() || Campaign.Value) return;
            SelectedMap.Value = (ExpeditionMap)(((int)SelectedMap.Value + 1) % 3);
            ClearClientReadiness();
        }

        public void ToggleCampaign()
        {
            if (!CanChangeExpedition()) return;
            Campaign.Value = !Campaign.Value;
            CampaignCompleted.Value = false;
            SelectedMap.Value = Campaign.Value ? ExpeditionMap.Mine : ExpeditionMap.InfernalDungeon;
            ClearClientReadiness();
        }

        private bool CanChangeExpedition() => IsServer && IsSpawned && CurrentState.Value == GameState.Lobby &&
            !IntroPlaying.Value && !CampaignLocked.Value && _loadingScenes == null;

        private void ClearClientReadiness()
        {
            foreach (var peer in NetworkManager.ConnectedClientsList)
                if (peer.ClientId != Unity.Netcode.NetworkManager.ServerClientId &&
                    peer.PlayerObject && peer.PlayerObject.TryGetComponent<PlayerIdentity>(out var identity))
                    identity.IsReady.Value = false;
        }

        public void LaunchExpedition()
        {
            if (!IsServer || CurrentState.Value != GameState.Lobby || _loadingScenes != null || IntroPlaying.Value) return;
            if (!Campaign.Value)
            {
                LoadExpedition();
                return;
            }

            _pendingIntro.Clear();
            foreach (ulong peer in NetworkManager.ConnectedClientsIds) _pendingIntro.Add(peer);
            _introDeadline = Time.realtimeSinceStartup + 105f;
            IntroPlaying.Value = true;
            StartChapterClientRpc(++_introId, (int)SelectedMap.Value + 1);
        }

        [ClientRpc]
        private void StartChapterClientRpc(int intro, int chapter) =>
            ExpeditionStory.Play(chapter, () =>
            {
                if (IsSpawned) FinishChapterServerRpc(intro);
            });

        [ServerRpc(RequireOwnership = false)]
        private void FinishChapterServerRpc(int intro, ServerRpcParams request = default)
        {
            if (IntroPlaying.Value && intro == _introId)
                _pendingIntro.Remove(request.Receive.SenderClientId);
        }

        [ClientRpc]
        private void CloseChapterClientRpc() => ExpeditionStory.Close();

        private void TickExpedition()
        {
            if (!IntroPlaying.Value) return;
            _pendingIntro.RemoveWhere(id => !NetworkManager.ConnectedClients.ContainsKey(id));
            if (_pendingIntro.Count != 0 && Time.realtimeSinceStartup < _introDeadline) return;
            IntroPlaying.Value = false;
            CloseChapterClientRpc();
            if (CurrentState.Value == GameState.Lobby) LoadExpedition();
        }

        private void LoadExpedition()
        {
            var scenes = NetworkManager.SceneManager;
            if (scenes == null) return;
            string destination = GameplaySceneName;
            _loadingScenes = scenes;
            scenes.OnLoadEventCompleted += CompleteExpeditionLoad;
            if (scenes.LoadScene(destination, LoadSceneMode.Single) != SceneEventProgressStatus.Started)
            {
                StopExpeditionLoad();
                return;
            }

            if (Campaign.Value) CampaignLocked.Value = true;
            MineRoster.Value = 0;
            MinePhase.Value = 0;
            MineGates.Value = 0;
            MineTarget.Value = ulong.MaxValue;
            StartGameFromLobby();
        }

        private void CompleteExpeditionLoad(string scene, LoadSceneMode mode, List<ulong> loaded, List<ulong> timedOut)
        {
            if (mode != LoadSceneMode.Single || scene != GameplaySceneName) return;
            StopExpeditionLoad();
            if (!IsServer || CurrentState.Value != GameState.Generating || scene != CitadelScene) return;

            int index = 0;
            foreach (var peer in NetworkManager.ConnectedClientsList)
            {
                if (!loaded.Contains(peer.ClientId) || !peer.PlayerObject ||
                    !peer.PlayerObject.TryGetComponent<PlayerMovement>(out var movement)) continue;

                var position = new Vector3(7.87f + (index % 2) * 1.15f, .12f, -3.24f + index / 2 * 1.25f);
                movement.TeleportOwnerClientRpc(position, Quaternion.identity, new ClientRpcParams
                {
                    Send = new ClientRpcSendParams { TargetClientIds = new[] { peer.ClientId } }
                });
                index++;
            }

            foreach (var enemy in FindObjectsByType<EnemyStateMachine>(FindObjectsSortMode.None))
            {
                if (enemy.gameObject.scene.name != scene) continue;
                if (enemy.TryGetComponent<NavMeshAgent>(out var agent)) agent.enabled = true;
                if (!enemy.TryGetComponent<Health>(out var health)) continue;
                if (enemy is BossStateMachine)
                    health.SetMaxHealth(800f * Dungeon.DungeonEnemySpawner.GetDefaultBossHpMultiplier(LockedPlayerCount.Value));
                else if (health.MaxHealth <= 1f)
                    health.SetMaxHealth(enemy is RangedZombieAI ? 25f : 60f);
            }

            SetState(GameState.Playing);
            Debug.Log($"[Expedition] Citadel ready; spawned {index} player(s).");
        }

        private void StopExpeditionLoad()
        {
            if (_loadingScenes != null) _loadingScenes.OnLoadEventCompleted -= CompleteExpeditionLoad;
            _loadingScenes = null;
        }

        private void AdvanceExpedition(bool everyoneReturned)
        {
            if (!Campaign.Value) return;
            if (everyoneReturned && NextChapter)
            {
                SelectedMap.Value = (ExpeditionMap)((int)SelectedMap.Value + 1);
                return;
            }

            CampaignCompleted.Value = everyoneReturned && CurrentState.Value == GameState.Victory;
            Campaign.Value = false;
            CampaignLocked.Value = false;
        }

        public void MarkMineTarget(ulong id)
        {
            if (!IsServer || SelectedMap.Value != ExpeditionMap.Mine) return;
            _mineTargetUntil = Time.time + 3f;
            MineTarget.Value = id;
        }

        public void ClearExpiredTarget()
        {
            if (IsServer && MineTarget.Value != ulong.MaxValue && Time.time >= _mineTargetUntil)
                MineTarget.Value = ulong.MaxValue;
        }
    }
}
