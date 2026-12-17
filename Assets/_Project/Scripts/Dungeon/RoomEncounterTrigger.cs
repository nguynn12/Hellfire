using System.Collections.Generic;
using Hellfire.Combat;
using Unity.Netcode;
using UnityEngine;

namespace Hellfire.Dungeon
{
    /// <summary>
    /// Trigger chặn phòng quái/Boss hỗ trợ Co-op Gather, tự động đếm quái/Boss và chừa sẵn slot SFX trên Inspector.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class RoomEncounterTrigger : NetworkBehaviour
    {
        public enum RoomState
        {
            Idle = 0,
            InCombat = 1,
            Cleared = 2
        }

        [Header("Gates & Co-op Gather")]
        [SerializeField] private List<NetworkedRoomGate> gatesToLock = new List<NetworkedRoomGate>();
        [SerializeField] private List<NetworkedRoomGate> gatesToOpenOnClear = new List<NetworkedRoomGate>();
        [SerializeField] private Transform coOpGatherPoint;
        [SerializeField] private float gatherDelaySeconds = 1.5f;
        [SerializeField] private float gatherDistanceThreshold = 6f;

        [Header("Encounter Enemies (Auto-Track)")]
        [SerializeField] private List<GameObject> encounterEnemies = new List<GameObject>();

        [Header("Audio Slots - Drag SFX Here")]
        [SerializeField] private AudioClip sfxEncounterStart;
        [SerializeField] private AudioClip sfxRoomCleared;
        [SerializeField] private AudioSource roomAudioSource;

        private readonly NetworkVariable<RoomState> roomState = new(RoomState.Idle);
        private RoomState offlineState;
        private RoomState _state
        {
            get => IsSpawned ? roomState.Value : offlineState;
            set
            {
                if (IsSpawned) roomState.Value = value;
                else offlineState = value;
            }
        }
        private float _gatherTimer;
        private bool _waitingToLock;
        private int _aliveEnemyCount;
        private BoxCollider _entrance;
        private readonly HashSet<GameObject> _trackedEnemies = new HashSet<GameObject>();

        public RoomState CurrentState => _state;

        private bool IsServerOrOffline =>
            NetworkManager.Singleton == null ||
            !NetworkManager.Singleton.IsListening ||
            IsServer;

        private void Awake()
        {
            _entrance = GetComponent<BoxCollider>();
            _entrance.isTrigger = true;
            if (roomAudioSource == null) roomAudioSource = GetComponent<AudioSource>();
        }

        public override void OnDestroy()
        {
            UnsubscribeAllEnemies();
            base.OnDestroy();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsServerOrOffline) return;
            var player = other.GetComponentInParent<Hellfire.Player.PlayerMovement>();
            if (player != null) BeginEncounter(player.name);
        }

        private void BeginEncounter(string playerName)
        {
            if (_state != RoomState.Idle) return;
            var game = Networking.GameManager.Instance;
            if (IsSpawned && (!game || game.CurrentState.Value != Networking.GameState.Playing)) return;

            Debug.Log($"[RoomEncounterTrigger] {name} triggered by {playerName}, gatesToLock={gatesToLock.Count}, enemies={encounterEnemies.Count}");

            _state = RoomState.InCombat;
            _waitingToLock = true;
            _gatherTimer = gatherDelaySeconds;

            foreach (var enemy in encounterEnemies)
            {
                if (!enemy || !enemy.TryGetComponent<Hellfire.AI.BossStateMachine>(out var boss)) continue;
                boss.EnterArena();
                if (game && game.CurrentState.Value == Networking.GameState.Playing)
                    game.SetState(Networking.GameState.BossFight);
            }
            InitializeEnemyTracking();

            if (IsSpawned) PlayEncounterAudioClientRpc(true);
            else if (roomAudioSource != null && sfxEncounterStart != null) roomAudioSource.PlayOneShot(sfxEncounterStart);
        }

        private void Update()
        {
            if (!IsServerOrOffline) return;
            if (IsSpawned && _state == RoomState.Idle && _entrance.enabled)
            {
                // Remote owner movement can cross the entrance without a server-side physics callback.
                foreach (var client in NetworkManager.ConnectedClientsList)
                {
                    if (!client.PlayerObject || !client.PlayerObject.TryGetComponent<CharacterController>(out var controller)) continue;
                    var center = controller.transform.TransformPoint(controller.center);
                    var local = _entrance.transform.InverseTransformPoint(center) - _entrance.center;
                    var half = _entrance.size * 0.5f;
                    if (Mathf.Abs(local.x) > half.x || Mathf.Abs(local.y) > half.y || Mathf.Abs(local.z) > half.z) continue;
                    BeginEncounter(client.PlayerObject.name);
                    break;
                }
            }
            if (!_waitingToLock) return;

            _gatherTimer -= Time.deltaTime;
            if (_gatherTimer <= 0f)
            {
                _waitingToLock = false;
                GatherCoopPlayers();
                LockAllGates();
            }
        }

        /// <summary>
        /// Cho phép DungeonEnemySpawner hoặc script ngoài đăng ký thêm quái mới sinh vào phòng.
        /// </summary>
        public void RegisterEnemy(GameObject enemy)
        {
            if (enemy == null || !IsServerOrOffline) return;
            if (!encounterEnemies.Contains(enemy))
            {
                encounterEnemies.Add(enemy);
            }

            if (_state == RoomState.InCombat)
            {
                SubscribeEnemy(enemy);
            }
        }

        private void InitializeEnemyTracking()
        {
            _aliveEnemyCount = 0;
            _trackedEnemies.Clear();

            for (int i = 0; i < encounterEnemies.Count; i++)
            {
                SubscribeEnemy(encounterEnemies[i]);
            }

            // Nếu phòng không có quái nào còn sống ngay từ đầu, không tự mở trừ khi có quái được gán
            if (encounterEnemies.Count > 0 && _aliveEnemyCount <= 0)
            {
                NotifyRoomCleared();
            }
        }

        private void SubscribeEnemy(GameObject enemy)
        {
            if (enemy == null || _trackedEnemies.Contains(enemy)) return;

            Health netHealth = enemy.GetComponentInChildren<Health>(true);
            if (netHealth != null)
            {
                if (netHealth.IsDead.Value) return;
                _trackedEnemies.Add(enemy);
                _aliveEnemyCount++;
                netHealth.OnDied += HandleEnemyDied;
            }
        }

        private void UnsubscribeAllEnemies()
        {
            foreach (GameObject enemy in _trackedEnemies)
            {
                if (enemy == null) continue;
                Health netHealth = enemy.GetComponentInChildren<Health>(true);
                if (netHealth != null) netHealth.OnDied -= HandleEnemyDied;
            }
            _trackedEnemies.Clear();
        }

        private void HandleEnemyDied(ulong attackerClientId)
        {
            if (_state != RoomState.InCombat) return;
            if (!IsServerOrOffline) return;

            _aliveEnemyCount = Mathf.Max(0, _aliveEnemyCount - 1);
            Debug.Log($"[RoomEncounterTrigger] {gameObject.name} enemy died. Remaining: {_aliveEnemyCount}");

            if (_aliveEnemyCount <= 0)
            {
                NotifyRoomCleared();
            }
        }

        private bool NeedsGather(Vector3 position)
        {
            // Citadel runs along +Z. Only bring teammates who are behind the entrance.
            if (gameObject.scene.name == Networking.GameManager.CitadelScene)
            {
                float entry = float.PositiveInfinity;
                foreach (var gate in gatesToLock)
                    if (gate) entry = Mathf.Min(entry, gate.transform.position.z);
                if (!float.IsPositiveInfinity(entry)) return position.z < entry + 0.65f;
            }
            return Vector3.Distance(position, coOpGatherPoint.position) > gatherDistanceThreshold;
        }

        private void GatherCoopPlayers()
        {
            if (coOpGatherPoint == null) return;

            Vector3 roomCenter = GetComponent<BoxCollider>() != null
                ? transform.TransformPoint(GetComponent<BoxCollider>().center)
                : coOpGatherPoint.position + coOpGatherPoint.forward * 3f;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && IsServer)
            {
                var clientsToTeleport = new List<ulong>();
                var clients = NetworkManager.Singleton.ConnectedClientsList;
                for (int i = 0; i < clients.Count; i++)
                {
                    NetworkObject playerObj = clients[i].PlayerObject;
                    if (playerObj == null) continue;

                    if (NeedsGather(playerObj.transform.position))
                    {
                        clientsToTeleport.Add(clients[i].ClientId);
                    }
                }

                if (clientsToTeleport.Count > 0)
                {
                    TeleportPlayersClientRpc(clientsToTeleport.ToArray(), coOpGatherPoint.position, roomCenter);
                }
            }
            else
            {
                // Chế độ Offline: tìm Player local
                var playerMovement = FindAnyObjectByType<Hellfire.Player.PlayerMovement>();
                if (playerMovement != null)
                {
                    if (NeedsGather(playerMovement.transform.position))
                    {
                        TeleportTransform(playerMovement.transform, coOpGatherPoint.position, roomCenter);
                    }
                }
            }
        }

        [ClientRpc]
        private void TeleportPlayersClientRpc(ulong[] targetClientIds, Vector3 gatherPos, Vector3 lookTarget)
        {
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClient == null) return;

            ulong localId = NetworkManager.Singleton.LocalClientId;
            bool shouldTeleport = false;
            for (int i = 0; i < targetClientIds.Length; i++)
            {
                if (targetClientIds[i] == localId)
                {
                    shouldTeleport = true;
                    break;
                }
            }

            if (!shouldTeleport) return;

            NetworkObject localPlayer = NetworkManager.Singleton.LocalClient.PlayerObject;
            if (localPlayer == null) return;

            Vector3 offset = new Vector3(((int)(localId % 3) - 1) * 1.1f, 0f, 0f);
            TeleportTransform(localPlayer.transform, gatherPos + offset, lookTarget);
        }

        private static void TeleportTransform(Transform playerTransform, Vector3 targetPos, Vector3 lookTarget)
        {
            if (playerTransform == null) return;

            CharacterController cc = playerTransform.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            targetPos.y += 0.1f;
            playerTransform.position = targetPos;

            Vector3 lookDir = lookTarget - targetPos;
            lookDir.y = 0f;
            if (lookDir.sqrMagnitude > 0.001f)
            {
                playerTransform.rotation = Quaternion.LookRotation(lookDir.normalized);
            }

            if (cc != null) cc.enabled = true;
        }

        private void LockAllGates()
        {
            for (int i = 0; i < gatesToLock.Count; i++)
            {
                if (gatesToLock[i] != null) gatesToLock[i].SetLockedServer(true);
            }
        }

        public void NotifyRoomCleared()
        {
            if (_state == RoomState.Cleared) return;
            if (!IsServerOrOffline) return;

            _state = RoomState.Cleared;
            _waitingToLock = false;
            UnsubscribeAllEnemies();

            if (IsSpawned) PlayEncounterAudioClientRpc(false);
            else if (roomAudioSource != null && sfxRoomCleared != null) roomAudioSource.PlayOneShot(sfxRoomCleared);

            for (int i = 0; i < gatesToOpenOnClear.Count; i++)
            {
                if (gatesToOpenOnClear[i] != null) gatesToOpenOnClear[i].SetLockedServer(false);
            }
        }

        [ClientRpc]
        private void PlayEncounterAudioClientRpc(bool isStart)
        {
            if (roomAudioSource == null) return;
            AudioClip clip = isStart ? sfxEncounterStart : sfxRoomCleared;
            if (clip != null) roomAudioSource.PlayOneShot(clip);
        }
    }
}

