// Script: DungeonEnemySpawner.cs
// Mục đích: Quản lý việc sinh quái vật và Boss theo phòng khi phòng bị khóa (Mục 17.4 & 17.5 đặc tả kỹ thuật).
// Môi trường thực thi: CHỈ TRÊN SERVER (Server-Authoritative spawn).

using System.Collections;
using System.Collections.Generic;
using Hellfire.Combat;
using Hellfire.Networking;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace Hellfire.Dungeon
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DungeonManager))]
    public class DungeonEnemySpawner : NetworkBehaviour
    {
        public static DungeonEnemySpawner Instance { get; private set; }

        [Header("Enemy Prefabs (Mục 6.2 & 19.4)")]
        [SerializeField] private GameObject _impPrefab;
        [SerializeField] private GameObject _archerPrefab;
        [SerializeField] private GameObject _rangedZombiePrefab;
        [SerializeField] private GameObject _brutePrefab;

        [Header("Enemy Spawn Weights (Mục 19.4: Tổng 100)")]
        [SerializeField] private int _impWeight = 40;
        [SerializeField] private int _archerWeight = 25;
        [SerializeField] private int _rangedZombieWeight = 15;
        [SerializeField] private int _bruteWeight = 20;

        [Header("Boss Prefab (Mục 5.2)")]
        [SerializeField] private GameObject _bossPrefab;

        [Header("Spawn Balancing (Mục 6.2 & 17.5)")]
        [SerializeField] private int _baseMin = 5;
        [SerializeField] private int _baseMax = 7;
        [SerializeField] private int _enemiesPerFloorStep = 2;
        [SerializeField] private int _maxEnemiesPerRoom = 14;
        [SerializeField] private float _spawnWallInset = 2f;
        [SerializeField] private float _spawnObstacleClearance = 1.5f;
        [SerializeField] private float _spawnPlayerClearance = 5f;
        [SerializeField] private int _spawnPositionAttempts = 60;
        [SerializeField] private float _spawnRetryDelay = 0.2f;

        [Header("Spawn Validation (Mục 15.2 & 17.5)")]
        [Tooltip("Khoảng cách tìm kiếm tối đa trên NavMesh khi spawn đối tượng (m)")]
        [SerializeField] private float _maxNavMeshSampleDistance = 3.0f;

        [Header("Difficulty Scaling (Mục 15.3)")]
        [Tooltip("Cấu hình cân bằng số lượng quái và máu Boss theo số người chơi")]
        [SerializeField] private DifficultyScalingData _scalingData;

        private DungeonManager _dungeonManager;
        private readonly Dictionary<Vector2Int, HashSet<GameObject>> _roomAliveEnemies = new Dictionary<Vector2Int, HashSet<GameObject>>();

        public bool CanSpawnEncounterEnemies => IsServer && GameManager.Instance != null &&
            (GameManager.Instance.CurrentState.Value == GameState.Playing || GameManager.Instance.CurrentState.Value == GameState.BossFight);
        public float SpawnRetryDelay => _spawnRetryDelay;
        public string EffectiveSpawnParameters => $"baseEnemies={_baseMin}..{_baseMax}, floorStep={_enemiesPerFloorStep}, cap={_maxEnemiesPerRoom}, floor={GameManager.Instance?.CurrentFloor.Value ?? 1}, sample={_maxNavMeshSampleDistance}m";

        public void GetBaseEnemyRange(int floor, out int min, out int max)
        {
            int step = Mathf.Max(0, floor - 1) * _enemiesPerFloorStep;
            min = _baseMin + step;
            max = _baseMax + step;
        }

        public int ScaleEnemyCount(int rolled, int playerCount)
        {
            if (gameObject.scene.name == Expedition.Lava)
                return Mathf.Clamp(2 + 2 * Mathf.Clamp(playerCount,1,3), 1, _maxEnemiesPerRoom);
            float multiplier = _scalingData != null ? _scalingData.GetEnemyCountMultiplier(playerCount) : GetDefaultEnemyCountMultiplier(playerCount);
            return Mathf.Clamp(Mathf.RoundToInt(rolled * multiplier), 1, _maxEnemiesPerRoom);
        }

        private static readonly Unity.Profiling.ProfilerMarker SpawnEncounterEnemyMarker = new("Hellfire.Enemy.Spawn");
        private static readonly Unity.Profiling.ProfilerMarker InstantiateEnemyMarker = new("Hellfire.Enemy.Instantiate");
        private static readonly Unity.Profiling.ProfilerMarker NetworkSpawnEnemyMarker = new("Hellfire.Enemy.NetworkSpawn");
        private float _containmentTimer;
        private void Update()
        {
            if (!IsServer || _dungeonManager?.Generator?.ActiveGrid == null) return;
            _containmentTimer += Time.deltaTime;
            if (_containmentTimer < 1f) return;
            _containmentTimer = 0f;
            foreach (var entry in _roomAliveEnemies)
            {
                if (!_dungeonManager.IsRoomLocked(entry.Key)) continue;
                var room = _dungeonManager.Generator.ActiveGrid.Rooms[entry.Key];
                foreach (var enemy in entry.Value)
                {
                    if (enemy == null || enemy.transform.position.y < -10f || room.Contains(enemy.transform.position, -1f)) continue;
                    var health = enemy.GetComponent<Health>();
                    if (health != null && health.IsDead.Value) continue;
                    if (!TryGetNavMeshPositionInRoom(room.WorldCenter, room, _maxNavMeshSampleDistance, out var target))
                        continue;
                    var agent = enemy.GetComponent<NavMeshAgent>();
                    if (agent == null || !agent.enabled || !agent.Warp(target)) continue;
                    var netTransform = enemy.GetComponent<Unity.Netcode.Components.NetworkTransform>();
                    if (netTransform != null && netTransform.IsSpawned)
                        netTransform.Teleport(enemy.transform.position, enemy.transform.rotation, enemy.transform.localScale);
                }
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _dungeonManager = GetComponent<DungeonManager>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                _roomAliveEnemies.Clear();
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                _roomAliveEnemies.Clear();
            }
        }

        /// <summary>
        /// Sinh quái vật cho phòng Combat khi phòng chuyển sang Locked (Mục 17.4 & 17.5).
        /// </summary>
        public IEnumerator SpawnEnemiesForRoom(DungeonRoomNode room)
        {
            if (!CanSpawnEncounterEnemies || room == null || room.RoomType != DungeonRoomType.Combat) yield break;

            int seed = _dungeonManager != null ? _dungeonManager.DungeonSeed.Value : 12345;
            int roomRngSeed = seed ^ (room.GridPosition.x * 73856093) ^ (room.GridPosition.y * 19349663) ^ 0x175;
            var rng = new System.Random(roomRngSeed);

            int floor = GameManager.Instance.CurrentFloor.Value;
            GetBaseEnemyRange(floor, out int minCount, out int maxCount);
            int rolledCount = rng.Next(minCount, maxCount + 1);

            // Cân bằng số lượng quái theo số người chơi chốt khi vào Generating (Mục 15.3 & 17.5)
            int playerCount = (GameManager.Instance != null)
                ? GameManager.Instance.LockedPlayerCount.Value
                : 1;
            int enemyCount = ScaleEnemyCount(rolledCount, playerCount);
            float enemyMultiplier = enemyCount / (float)Mathf.Max(1,rolledCount);
            Debug.Log($"[DungeonEnemySpawner] floor={floor} room={room.GridPosition} baseRange={minCount}..{maxCount} rolled={rolledCount} players={playerCount} multiplier={enemyMultiplier:F2} final={enemyCount} cap={_maxEnemiesPerRoom}");

            if (!_roomAliveEnemies.ContainsKey(room.GridPosition))
            {
                _roomAliveEnemies[room.GridPosition] = new HashSet<GameObject>();
            }

            for (int i = 0; i < enemyCount; i++)
            {
                // Chọn loại quái theo trọng số [SerializeField] int: Imp 40, Archer 25, Zombie tầm xa 15, Brute 20 (Mục 19.4)
                int totalWeight = _impWeight + _archerWeight + _rangedZombieWeight + _bruteWeight;
                if (totalWeight <= 0) totalWeight = 100;
                int roll = rng.Next(totalWeight);
                GameObject prefabToSpawn = _impPrefab;

                if (roll < _impWeight)
                {
                    prefabToSpawn = _impPrefab;
                }
                else if (roll < _impWeight + _archerWeight)
                {
                    prefabToSpawn = _archerPrefab;
                }
                else if (roll < _impWeight + _archerWeight + _rangedZombieWeight)
                {
                    prefabToSpawn = _rangedZombiePrefab != null ? _rangedZombiePrefab : _archerPrefab;
                }
                else
                {
                    prefabToSpawn = _brutePrefab != null ? _brutePrefab : _impPrefab;
                }

                if (prefabToSpawn == null) prefabToSpawn = _impPrefab;
                if (prefabToSpawn == null) continue;

                // Mục 20.6: validate wall >=2m, obstacle >=1.5m and every player >=5m after sampling.
                Vector3 spawnPos;
                bool warned = false;
                while (!TryFindCombatSpawnPosition(room, rng, GetAllPlayerPositions(), out spawnPos))
                {
                    if (!IsServer || GameManager.Instance == null ||
                        (GameManager.Instance.CurrentState.Value != GameState.Playing && GameManager.Instance.CurrentState.Value != GameState.BossFight)) yield break;
                    if (!warned)
                    {
                        Debug.LogWarning($"[SpawnValidation] Deferring enemy {i + 1}/{enemyCount} in {room.GridPosition}: no point meets wall/obstacle/player clearances.");
                        warned = true;
                    }
                    yield return new WaitForSeconds(_spawnRetryDelay);
                }

                using (SpawnEncounterEnemyMarker.Auto())
                {
                    GameObject enemyObj;
                    using (InstantiateEnemyMarker.Auto())
                        enemyObj = Instantiate(prefabToSpawn, spawnPos, Quaternion.Euler(0f, rng.Next(360), 0f));
                    var netObj = enemyObj.GetComponent<NetworkObject>();
                    if (netObj != null)
                    {
                        using (NetworkSpawnEnemyMarker.Auto())
                            netObj.Spawn(true);
                        _roomAliveEnemies[room.GridPosition].Add(enemyObj);
                    }
                }
            }

            Debug.Log($"[DungeonEnemySpawner] Đã spawn {enemyCount} quái tại phòng Combat {room.GridPosition} (Hệ số: x{enemyMultiplier:F2}).");
        }

        /// <summary>
        /// Sinh Boss tại phòng Boss khi phòng Boss chuyển sang Locked (Mục 17.4, 17.5, 15.2, 15.3).
        /// </summary>
        public IEnumerator SpawnBossForRoom(DungeonRoomNode bossRoom)
        {
            if (!IsServer || bossRoom == null || _bossPrefab == null) yield break;

            if (!_roomAliveEnemies.ContainsKey(bossRoom.GridPosition))
            {
                _roomAliveEnemies[bossRoom.GridPosition] = new HashSet<GameObject>();
            }

            Vector3 bossSpawnPos;
            var rng = new System.Random(DungeonRoomNode.Seed(_dungeonManager.DungeonSeed.Value, bossRoom.GridPosition, 0xB055));
            while (!TryFindCombatSpawnPosition(bossRoom, rng, GetAllPlayerPositions(), out bossSpawnPos))
            {
                if (!IsServer || GameManager.Instance == null || GameManager.Instance.CurrentState.Value != GameState.BossFight) yield break;
                yield return new WaitForSeconds(_spawnRetryDelay);
            }
            var bossObj = Instantiate(_bossPrefab, bossSpawnPos, Quaternion.identity);

            // Tính máu tối đa của Boss theo hệ số độ khó (Mục 15.3: 800 * hệ số)
            int playerCount = (GameManager.Instance != null)
                ? GameManager.Instance.LockedPlayerCount.Value
                : 1;
            float bossHpMultiplier = _scalingData != null
                ? _scalingData.GetBossHealthMultiplier(playerCount)
                : GetDefaultBossHpMultiplier(playerCount);
            float scaledBossMaxHp = Mathf.Round(800f * bossHpMultiplier);

            var bossHealth = bossObj.GetComponent<Health>();
            if (bossHealth != null)
            {
                bossHealth.SetMaxHealth(scaledBossMaxHp);
            }

            var netObj = bossObj.GetComponent<NetworkObject>();
            if (netObj != null)
            {
                netObj.Spawn(true);
                _roomAliveEnemies[bossRoom.GridPosition].Add(bossObj);
            }

            if (bossHealth != null)
            {
                bossHealth.SetMaxHealth(scaledBossMaxHp);
            }

            Debug.Log($"[DungeonEnemySpawner] Đã spawn Boss tại {bossSpawnPos} với {scaledBossMaxHp} HP (Số người: {playerCount}, hệ số x{bossHpMultiplier:F2}).");
        }

        /// <summary>
        /// Đăng ký quái vật do Boss triệu hồi vào danh sách quái sống của phòng Boss (Mục 17.4).
        /// </summary>
        public void RegisterBossSummon(GameObject minion)
        {
            if (!IsServer || minion == null) return;

            var grid = _dungeonManager != null && _dungeonManager.Generator != null
                ? _dungeonManager.Generator.ActiveGrid
                : null;
            if (grid == null || grid.BossRoom == null) return;

            Vector2Int bossPos = _dungeonManager.EncounterBoss.GridPosition;
            if (!_roomAliveEnemies.ContainsKey(bossPos))
            {
                _roomAliveEnemies[bossPos] = new HashSet<GameObject>();
            }
            _roomAliveEnemies[bossPos].Add(minion);
        }

        /// <summary>
        /// Đếm số quái còn sống trong phòng, đồng thời loại bỏ quái chết, quái rơi ra ngoài bản đồ y < -10 (Mục 17.5).
        /// </summary>
        public int GetAliveEnemyCountInRoom(Vector2Int roomCoord)
        {
            if (!_roomAliveEnemies.TryGetValue(roomCoord, out var enemies)) return 0;

            var deadOrDespawned = new List<GameObject>();

            foreach (var enemy in enemies)
            {
                if (enemy == null)
                {
                    deadOrDespawned.Add(enemy);
                    continue;
                }

                var health = enemy.GetComponent<Health>();
                if (health != null && health.IsDead.Value)
                {
                    deadOrDespawned.Add(enemy);
                    continue;
                }

                // Quái rơi ra ngoài bản đồ (y < -10) coi như đã chết để phòng không bị kẹt khóa (Mục 17.5)
                if (enemy.transform.position.y < -10f)
                {
                    deadOrDespawned.Add(enemy);
                    var netObj = enemy.GetComponent<NetworkObject>();
                    if (netObj != null && netObj.IsSpawned)
                    {
                        netObj.Despawn(true);
                    }
                    else
                    {
                        Destroy(enemy);
                    }
                }
            }

            foreach (var rem in deadOrDespawned)
            {
                enemies.Remove(rem);
            }

            return enemies.Count;
        }

        /// <summary>
        /// Hạ và dọn sạch mọi quái vật còn sống trong phòng (dùng khi Boss chết theo Mục 17.4).
        /// </summary>
        public void ClearAllEnemiesInRoom(Vector2Int roomCoord, GameObject finishingDeath = null)
        {
            if (!_roomAliveEnemies.TryGetValue(roomCoord, out var enemies)) return;

            foreach (var enemy in enemies)
            {
                // The defeated Boss uses the normal enemy death animation and despawn timer.
                if (enemy != null && enemy != finishingDeath)
                {
                    var netObj = enemy.GetComponent<NetworkObject>();
                    if (netObj != null && netObj.IsSpawned)
                    {
                        netObj.Despawn(true);
                    }
                    else
                    {
                        Destroy(enemy);
                    }
                }
            }

            enemies.Clear();
        }

        public bool TryGetBossSummonPosition(out Vector3 position)
        {
            position = default;
            if (!CanSpawnEncounterEnemies || _dungeonManager?.Generator?.ActiveGrid?.BossRoom == null) return false;
            var room = _dungeonManager.EncounterBoss;
            if (!_dungeonManager.IsRoomLocked(room.GridPosition)) return false;
            var rng = new System.Random(DungeonRoomNode.Seed(_dungeonManager.DungeonSeed.Value, room.GridPosition,
                0xB056 + GetAliveEnemyCountInRoom(room.GridPosition)));
            return TryFindCombatSpawnPosition(room, rng, GetAllPlayerPositions(), out position);
        }

        private bool TryFindCombatSpawnPosition(DungeonRoomNode room, System.Random rng, List<Vector3> players, out Vector3 result)
        {
            // Existing walls are 1m thick, centered on the nominal room boundary.
            Vector2 half = room.Size * .5f - Vector2.one * Mathf.Max(1.5f, _spawnWallInset + .5f);
            for (int attempt = 0; attempt < _spawnPositionAttempts; attempt++)
            {
                Vector3 proposed = room.WorldCenter + new Vector3((float)(rng.NextDouble() * 2 - 1) * half.x, 0, (float)(rng.NextDouble() * 2 - 1) * half.y);
                if (TryCombatSample(room, proposed, players, out result)) return true;
            }
            // A deterministic lattice finds free corners without weakening any clearance in a fallback.
            for (float x = -half.x; x <= half.x; x += 1f)
                for (float z = -half.y; z <= half.y; z += 1f)
                    if (TryCombatSample(room, room.WorldCenter + new Vector3(x, 0, z), players, out result)) return true;
            result = default;
            return false;
        }

        private bool TryCombatSample(DungeonRoomNode room, Vector3 proposed, List<Vector3> players, out Vector3 result)
        {
            result = default;
            if (!NavMesh.SamplePosition(proposed, out var hit, _maxNavMeshSampleDistance, NavMesh.AllAreas)
                || !room.Contains(hit.position, Mathf.Max(1.5f, _spawnWallInset + .5f))
                || Mathf.Abs(hit.position.y - room.WorldCenter.y) > .5f) return false;
            foreach (var bounds in room.ObstacleBounds)
                if (RoomThemeBuilder.DistanceXZ(bounds, new Bounds(hit.position, Vector3.zero)) < _spawnObstacleClearance) return false;
            foreach (var position in players)
            {
                Vector3 flat = position - hit.position; flat.y = 0;
                if (flat.sqrMagnitude < _spawnPlayerClearance * _spawnPlayerClearance) return false;
            }
            if (_roomAliveEnemies.TryGetValue(room.GridPosition, out var enemies))
                foreach (var enemy in enemies)
                    if (enemy != null && Vector3.Distance(enemy.transform.position, hit.position) < 1f) return false;
            result = hit.position;
            return true;
        }

        private List<Vector3> GetAllPlayerPositions()
        {
            var positions = new List<Vector3>();
            if (NetworkManager.Singleton != null)
                foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
                    if (client.PlayerObject != null) positions.Add(client.PlayerObject.transform.position);
            return positions;
        }

        /// <summary>
        /// Xác thực vị trí spawn hợp lệ qua NavMesh.SamplePosition, có fallback về tâm phòng (Mục 15.2).
        /// </summary>
        public static Vector3 GetValidSpawnPosition(Vector3 proposedPos, Vector3 roomCenter, string roomName, float maxDistance = 3.0f)
        {
            // Resolve legacy boss callers to their actual rectangle as well.
            var grid = DungeonManager.Instance?.Generator?.ActiveGrid;
            if (grid != null)
                foreach (var room in grid.Rooms.Values)
                    if ((room.WorldCenter - roomCenter).sqrMagnitude < 1f)
                        return GetValidSpawnPosition(proposedPos, room, roomName, maxDistance);
            // 1. Thử sample vị trí đề xuất trên NavMesh
            if (NavMesh.SamplePosition(proposedPos, out var hit, maxDistance, NavMesh.AllAreas))
            {
                return hit.position;
            }

            // 2. Thất bại: thử sample tại tâm phòng
            if (NavMesh.SamplePosition(roomCenter, out var centerHit, maxDistance, NavMesh.AllAreas))
            {
                return centerHit.position;
            }

            // 3. Tâm phòng cũng thất bại: cảnh báo và fallback về tâm phòng (không được bỏ qua)
            Debug.LogWarning($"[SpawnValidation] Không thể tìm vị trí NavMesh hợp lệ tại '{roomName}' (đề xuất: {proposedPos}, tâm: {roomCenter}). Dùng tâm phòng làm fallback.");
            return roomCenter;
        }

        public static Vector3 GetValidSpawnPosition(Vector3 proposedPos, DungeonRoomNode room, string roomName, float maxDistance = 3f)
        {
            if (TryGetNavMeshPositionInRoom(room.ClampInside(proposedPos), room, maxDistance, out var result) ||
                TryGetNavMeshPositionInRoom(room.WorldCenter, room, maxDistance, out result))
                return result;
            Debug.LogWarning($"[SpawnValidation] No NavMesh point within room {roomName} {room.GridPosition}; using center.");
            return room.WorldCenter;
        }

        private static bool TryGetNavMeshPositionInRoom(Vector3 proposed, DungeonRoomNode room, float maxDistance, out Vector3 position)
        {
            if (NavMesh.SamplePosition(proposed, out var hit, maxDistance, NavMesh.AllAreas) && room.Contains(hit.position, 2f))
            {
                position = hit.position;
                return true;
            }

            position = default;
            return false;
        }

        private float GetDefaultEnemyCountMultiplier(int playerCount)
        {
            switch (playerCount)
            {
                case 1: return 0.7f;
                case 2: return 1.0f;
                case 3: return 1.4f;
                case 4: return 1.8f;
                default: return 1.0f;
            }
        }

        internal static float GetDefaultBossHpMultiplier(int playerCount)
        {
            switch (playerCount)
            {
                case 1: return 0.6f;
                case 2: return 1.0f;
                case 3: return 1.5f;
                case 4: return 2.0f;
                default: return 1.0f;
            }
        }
    }
}
