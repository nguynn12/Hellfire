// Script: DungeonGenerator.cs
// Mục đích: Thuật toán sinh bản đồ Room-and-Corridor tất định bằng System.Random(seed) (Mục 4.1 đặc tả kỹ thuật).
// Môi trường thực thi: Cả hai (Server và mọi Client cùng chạy cục bộ từ cùng seed, kết quả hình học đồng nhất 100%).

using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Profiling;
using Hellfire.Combat;
using Hellfire.Vfx;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Hellfire.Dungeon
{
    [DisallowMultipleComponent]
    public class DungeonGenerator : MonoBehaviour
    {
        [Header("Grid & Room Settings")]
        [SerializeField] private float _gridCellSize = 36f;
        [SerializeField] private Vector2 _combatWidthRange = new Vector2(16f, 22f);
        [SerializeField] private Vector2 _combatDepthRange = new Vector2(12f, 18f);
        [SerializeField] private Vector2 _bossWidthRange = new Vector2(22f, 26f);
        [SerializeField] private Vector2 _bossDepthRange = new Vector2(18f, 22f);
        [SerializeField] private Vector2 _safeWidthRange = new Vector2(12f, 14f);
        [SerializeField] private Vector2 _safeDepthRange = new Vector2(12f, 14f);

        [Tooltip("Chiều cao tường phòng")]
        [SerializeField] private float _wallHeight = 4.5f;

        [Tooltip("Chiều rộng hành lang")]
        [SerializeField] private float _corridorWidth = 4f;

        [Header("Room Count Limits (Mục 4.1: 8–14 phòng)")]
        [SerializeField] private int _minRoomCount = 8;
        [SerializeField] private int _maxRoomCount = 14;

        [Header("Prefabs / Materials")]
        [SerializeField] private Material _floorMaterial;
        [SerializeField] private Material _wallMaterial;
        [SerializeField] private Material _spawnFloorMaterial;
        [SerializeField] private Material _bossFloorMaterial;

        [Header("Door Frame & Corridor Visuals (Mục 17.2)")]
        [Tooltip("Vật liệu riêng cho sàn hành lang (tối hơn sàn phòng)")]
        [SerializeField] private Material _corridorFloorMaterial;
        [Tooltip("Vật liệu khung cửa phòng")]
        [SerializeField] private Material _doorFrameMaterial;
        [SerializeField] private float _doorFramePostWidth = 0.35f;
        [SerializeField] private float _doorFramePostDepth = 1.2f;
        [SerializeField] private float _doorFrameLintelHeight = 0.4f;

        [Header("Gate Settings (Mục 17.4)")]
        [Tooltip("Vật liệu sắt tối cho cổng phòng Combat và Boss")]
        [SerializeField] private Material _gateMaterial;

        [Header("Room Themes (Mục 20.3)")]
        [SerializeField] private RoomThemeData[] _roomThemes = Array.Empty<RoomThemeData>();

        [Header("Biome art")]
        [SerializeField] private DungeonArtSet _lavaArt;
        [SerializeField] private DungeonArtSet _iceArt;
        private readonly Dictionary<Vector2Int, DungeonArtSet> _roomArt = new();

        [Header("Hierarchy Root")]
        [SerializeField] private Transform _dungeonRoot;

        private DungeonGrid _activeGrid;
        private readonly Dictionary<Vector2Int, List<RoomGate>> _roomGates = new Dictionary<Vector2Int, List<RoomGate>>();

        public Transform GeometryRoot => _dungeonRoot;
        public DungeonGrid ActiveGrid => _activeGrid;
        internal DungeonEnvironmentVfx EnvironmentVfx { get; private set; }
        public IReadOnlyDictionary<Vector2Int, List<RoomGate>> RoomGates => _roomGates;
        public float GridCellSize => _gridCellSize;
        public float CorridorWidth => _corridorWidth;

#if HELLFIRE_PHASE1_SMOKE
        internal string QaBiome(DungeonRoomNode room) => _roomArt.TryGetValue(room.GridPosition, out var art) &&
            art == _lavaArt ? "Lava" : "Ice";
#endif

        private static readonly ProfilerMarker GenerateMarker = new("Hellfire.Dungeon.Generate");
        private const double GeometryBudgetSeconds = .006;
        public event Action<DungeonGrid> OnDungeonGenerated;

        /// <summary>
        /// Sinh sơ đồ logic 2D và dựng hình học thế giới thực từ seed (Mục 4.1).
        /// TUYỆT ĐỐI dùng System.Random, không dùng UnityEngine.Random cho logic.
        /// </summary>
        public DungeonGrid GenerateDungeon(int dungeonSeed)
        {
            if (ReadSavedRooms(dungeonSeed)) return _activeGrid;
            GenerateLayout(dungeonSeed);
            foreach (var build in GeometryWork(dungeonSeed))
                build();
            OnDungeonGenerated?.Invoke(_activeGrid);
            return _activeGrid;
        }

        public IEnumerator GenerateDungeonOverFrames(int dungeonSeed)
        {
            if (ReadSavedRooms(dungeonSeed)) yield break;
            using (GenerateMarker.Auto())
                GenerateLayout(dungeonSeed);
            yield return null;

            double sliceStart = Time.realtimeSinceStartupAsDouble;
            foreach (var build in GeometryWork(dungeonSeed))
            {
                using (GenerateMarker.Auto())
                    build();
                if (Time.realtimeSinceStartupAsDouble - sliceStart < GeometryBudgetSeconds) continue;
                yield return null;
                sliceStart = Time.realtimeSinceStartupAsDouble;
            }
            OnDungeonGenerated?.Invoke(_activeGrid);
        }

        [SerializeField] private bool _useSavedRooms;
        private bool ReadSavedRooms(int seed)
        {
            if (!_useSavedRooms) return false;
            if (!_dungeonRoot) throw new InvalidOperationException("Missing floor geometry root.");
            var rooms = _dungeonRoot.GetComponentsInChildren<FloorRoom>();
            Physics.SyncTransforms();
            _activeGrid = new DungeonGrid();
            _roomArt.Clear();
            _roomGates.Clear();
            FloorRoom spawn = null, boss = null;
            foreach (var room in rooms)
            {
                if (!room.Floor || _activeGrid.ContainsRoom(room.Cell))
                    throw new InvalidOperationException($"Invalid floor or duplicate cell on {room.name}");
                var node = room.Read();
                _activeGrid.AddRoom(node);
                _roomArt.Add(room.Cell, BiomeArt(node, seed));
                _roomGates[room.Cell] = new List<RoomGate>(room.GetComponentsInChildren<RoomGate>(true));
                if (room.Kind == DungeonRoomType.Spawn) spawn = room;
                if (room.Kind == DungeonRoomType.Boss) boss = room;
            }
            if (!spawn || !boss) throw new InvalidOperationException("Each floor needs a spawn and a boss room.");
            _activeGrid.SetSpawnRoom(spawn.Cell);
            _activeGrid.SetAuthoredBoss(boss.Cell);
            foreach (var room in rooms)
            foreach (var exit in room.Exits)
            {
                var node = _activeGrid.Rooms[room.Cell];
                if (!exit || !_activeGrid.ContainsRoom(exit.Cell) || node.HasConnection(exit.Cell)) continue;
                _activeGrid.ConnectRooms(room.Cell, exit.Cell, node.WorldCenter, _activeGrid.Rooms[exit.Cell].WorldCenter);
            }
            var ambient = new GameObject("Dungeon Ambient VFX");
            ambient.transform.SetParent(_dungeonRoot,false);
            EnvironmentVfx = ambient.AddComponent<DungeonEnvironmentVfx>();
            foreach (var room in _activeGrid.Rooms.Values)
            {
                room.DistanceFromSpawn = _activeGrid.FindShortestPath(spawn.Cell,room.GridPosition).Count - 1;
                var art = _roomArt[room.GridPosition];
                EnvironmentVfx.AddRoom(room,art != null ? art.AmbientVfx : null,seed);
            }
            OnDungeonGenerated?.Invoke(_activeGrid);
            return true;
        }

        private void GenerateLayout(int dungeonSeed)
        {
            float largest = Mathf.Max(_combatWidthRange.y, _combatDepthRange.y, _bossWidthRange.y,
                _bossDepthRange.y, _safeWidthRange.y, _safeDepthRange.y);
            if (_gridCellSize < largest + 10f)
            {
                Debug.LogError($"[DungeonParameters] grid={_gridCellSize} < max room {largest}+10; raising grid.");
                _gridCellSize = largest + 10f;
            }
            Debug.Log($"[DungeonParameters] seed={dungeonSeed}, grid={_gridCellSize}m, Combat X={_combatWidthRange} Z={_combatDepthRange}, Boss X={_bossWidthRange} Z={_bossDepthRange}, Safe X={_safeWidthRange} Z={_safeDepthRange}, {GetComponent<DungeonEnemySpawner>()?.EffectiveSpawnParameters}");
            ClearPreviousDungeon();

            // 1. Khởi tạo bộ sinh số ngẫu nhiên System.Random với seed đầu vào
            var rng = new System.Random(dungeonSeed);

            // 2. Xác định số lượng phòng trong khoảng [minRoomCount, maxRoomCount]
            int targetRoomCount = rng.Next(_minRoomCount, _maxRoomCount + 1);

            _activeGrid = new DungeonGrid();

            // 3. Đặt phòng Spawn tại gốc tọa độ (0, 0)
            Vector2Int spawnCoord = Vector2Int.zero;
            Vector3 spawnWorldPos = GridToWorld(spawnCoord);
            var spawnRoom = new DungeonRoomNode(spawnCoord, spawnWorldPos, DungeonRoomType.Spawn);
            _activeGrid.AddRoom(spawnRoom);
            _activeGrid.SetSpawnRoom(spawnCoord);

            var placedRoomCoords = new List<Vector2Int> { spawnCoord };

            // 4. Lặp đặt phòng liền kề cho đến khi đủ số lượng phòng
            while (placedRoomCoords.Count < targetRoomCount)
            {
                // Chọn ngẫu nhiên 1 phòng đã đặt
                int chosenIndex = rng.Next(placedRoomCoords.Count);
                Vector2Int fromCoord = placedRoomCoords[chosenIndex];

                // Thử 4 hướng ngẫu nhiên
                var shuffledDirs = GetShuffledDirections(rng);
                bool added = false;

                foreach (var dir in shuffledDirs)
                {
                    Vector2Int candidateCoord = fromCoord + dir;

                    if (!_activeGrid.ContainsRoom(candidateCoord))
                    {
                        Vector3 candWorldPos = GridToWorld(candidateCoord);
                        var newRoom = new DungeonRoomNode(candidateCoord, candWorldPos, DungeonRoomType.Combat);

                        _activeGrid.AddRoom(newRoom);
                        _activeGrid.ConnectRooms(fromCoord, candidateCoord, GridToWorld(fromCoord), candWorldPos);

                        placedRoomCoords.Add(candidateCoord);
                        added = true;
                        break;
                    }
                }

                // Nếu phòng được chọn bị bao vây cả 4 hướng, tiếp tục vòng lặp để chọn phòng khác
                if (!added && placedRoomCoords.Count > 1)
                {
                    continue;
                }
            }

            // 5. Tính toán khoảng cách bằng BFS và chọn phòng xa nhất làm Boss Room (Mục 4.1 bước 6)
            _activeGrid.CalculateDistancesAndDesignateBossRoom();

            // Phân bổ loại phòng tất định theo Mục 17.1 (Spawn, Combat, Upgrade, Treasure, Shop, Boss)
            _activeGrid.AllocateRoomTypes(dungeonSeed);
            foreach (var room in _activeGrid.Rooms.Values)
            {
                var sizeRng = new System.Random(DungeonRoomNode.Seed(dungeonSeed, room.GridPosition, 0x202));
                Vector2 width = room.RoomType == DungeonRoomType.Combat ? _combatWidthRange : room.RoomType == DungeonRoomType.Boss ? _bossWidthRange : _safeWidthRange;
                Vector2 depth = room.RoomType == DungeonRoomType.Combat ? _combatDepthRange : room.RoomType == DungeonRoomType.Boss ? _bossDepthRange : _safeDepthRange;
                room.Size = new Vector2(Mathf.Lerp(width.x, width.y, (float)sizeRng.NextDouble()),
                    Mathf.Lerp(depth.x, depth.y, (float)sizeRng.NextDouble()));
                if (room.RoomType == DungeonRoomType.Combat && _roomThemes.Length > 0)
                {
                    var themeRng = new System.Random(DungeonRoomNode.Seed(dungeonSeed, room.GridPosition, 0x203A));
                    room.Theme = _roomThemes[themeRng.Next(_roomThemes.Length)];
                }
                Debug.Log($"[DungeonRoom] {room.GridPosition} {room.RoomType} Size={room.Size.x:F2}x{room.Size.y:F2}m");
            }
        }

        private Vector2Int[] GetShuffledDirections(System.Random rng)
        {
            var dirs = (Vector2Int[])DungeonGrid.CardinalDirections.Clone();
            for (int i = dirs.Length - 1; i > 0; i--)
            {
                int swapIdx = rng.Next(i + 1);
                var temp = dirs[i];
                dirs[i] = dirs[swapIdx];
                dirs[swapIdx] = temp;
            }
            return dirs;
        }

        public Vector3 GridToWorld(Vector2Int gridCoord)
        {
            return new Vector3(gridCoord.x * _gridCellSize, 0f, gridCoord.y * _gridCellSize);
        }

        public void ClearPreviousDungeon()
        {
            if (_useSavedRooms) return;
            if (_dungeonRoot == null)
            {
                var existingRoot = GameObject.Find("DungeonGeometryRoot");
                if (existingRoot != null)
                {
                    _dungeonRoot = existingRoot.transform;
                }
                else
                {
                    var newRoot = new GameObject("DungeonGeometryRoot");
                    _dungeonRoot = newRoot.transform;
                }
            }

            // Xóa sạch các child geometry cũ
            for (int i = _dungeonRoot.childCount - 1; i >= 0; i--)
            {
                DestroyImmediate(_dungeonRoot.GetChild(i).gameObject);
            }

            _roomGates.Clear();
            EnvironmentVfx = null;
        }

        public void SetRoomGates(Vector2Int roomCoord, bool closed)
        {
            if (_roomGates.TryGetValue(roomCoord, out var gates))
            {
                foreach (var gate in gates)
                {
                    if (gate != null)
                    {
                        gate.SetClosed(closed);
                    }
                }
            }
        }

        private IEnumerable<Action> GeometryWork(int dungeonSeed)
        {
            _roomGates.Clear();
            if (_dungeonRoot == null)
            {
                var newRoot = new GameObject("DungeonGeometryRoot");
                _dungeonRoot = newRoot.transform;
            }

            var grid = _activeGrid;
            _roomArt.Clear();
            foreach (var room in grid.Rooms.Values)
                _roomArt.Add(room.GridPosition, BiomeArt(room, dungeonSeed));

            var vfxRoot = new GameObject("Dungeon Ambient VFX");
            vfxRoot.transform.SetParent(_dungeonRoot, false);
            EnvironmentVfx = vfxRoot.AddComponent<DungeonEnvironmentVfx>();

            foreach (var room in grid.Rooms.Values)
                yield return () => BuildRoomGeometry(room, dungeonSeed);
            foreach (var corridor in grid.Corridors)
                yield return () => BuildCorridorGeometry(corridor);
        }

        private DungeonArtSet BiomeArt(DungeonRoomNode room, int seed)
        {
            if (gameObject.scene.name == Expedition.Lava) return _lavaArt;
            if (gameObject.scene.name == Expedition.Ice) return _iceArt;
            if (Expedition.Stage == 2) return _lavaArt;
            if (Expedition.Stage == 3) return _iceArt;
            // A seed selects the entry biome. Other rooms alternate every two steps from spawn.
            int entry = (DungeonRoomNode.Seed(seed, Vector2Int.zero, 0x4C41) & 1);
            return ((room.DistanceFromSpawn / 2 + entry) & 1) == 0 ? _lavaArt : _iceArt;
        }

        private void BuildRoomGeometry(DungeonRoomNode room, int dungeonSeed)
        {
            var roomObj = new GameObject($"Room_{room.GridPosition.x}_{room.GridPosition.y}_{room.RoomType}");
            roomObj.transform.SetParent(_dungeonRoot);
            roomObj.transform.position = room.WorldCenter;

            // 1. Sàn phòng (Floor)
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(roomObj.transform);
            floor.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(room.Size.x, 1f, room.Size.y);

            var renderer = floor.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                if (room.RoomType == DungeonRoomType.Spawn && _spawnFloorMaterial != null)
                    renderer.sharedMaterial = _spawnFloorMaterial;
                else if (room.RoomType == DungeonRoomType.Boss && _bossFloorMaterial != null)
                    renderer.sharedMaterial = _bossFloorMaterial;
                else if (_floorMaterial != null)
                    renderer.sharedMaterial = _floorMaterial;
            }

            // 2. Bốn bức tường xung quanh phòng (Bắc, Nam, Đông, Tây)
            // Nếu có kết nối hành lang theo hướng đó thì tạo cửa mở (doorway) kèm khung cửa (Mục 17.2)
            var art = _roomArt[room.GridPosition];
            if (art != null && art == _iceArt) roomObj.AddComponent<CombatSurface>();
            var entry = EntranceDirection(room);
            if (art != null)
            {
                BuildDressedFloor(room, roomObj.transform, floor.transform, art, entry);
                DungeonMasonry.Vault(roomObj.transform, Vector3.zero, room.Size, _wallHeight, art.Ceiling, false);
                LightRoom(roomObj.transform, room, art, entry);
            }
            Vector2 halfRoom = room.Size * 0.5f;
            float wallThickness = 1f;

            // Hướng Bắc (+Z)
            BuildRoomWall(roomObj.transform, room, new Vector2Int(0, 1),
                new Vector3(0f, _wallHeight * 0.5f, halfRoom.y),
                new Vector3(room.Size.x, _wallHeight, wallThickness));

            // Hướng Nam (-Z)
            BuildRoomWall(roomObj.transform, room, new Vector2Int(0, -1),
                new Vector3(0f, _wallHeight * 0.5f, -halfRoom.y),
                new Vector3(room.Size.x, _wallHeight, wallThickness));

            // Hướng Đông (+X)
            BuildRoomWall(roomObj.transform, room, new Vector2Int(1, 0),
                new Vector3(halfRoom.x, _wallHeight * 0.5f, 0f),
                new Vector3(wallThickness, _wallHeight, room.Size.y));

            // Hướng Tây (-X)
            BuildRoomWall(roomObj.transform, room, new Vector2Int(-1, 0),
                new Vector3(-halfRoom.x, _wallHeight * 0.5f, 0f),
                new Vector3(wallThickness, _wallHeight, room.Size.y));

            // 3. Cột trong phòng Combat (Mục 17.3: 0–4 cột ở 4 ô góc ±4, 0, ±4 dựng trước khi bake NavMesh)
            if (room.RoomType == DungeonRoomType.Combat)
            {
                if (art != null)
                    BuildCombatPillars(room, roomObj.transform, art);
                else
                    RoomThemeBuilder.Build(room, roomObj.transform, dungeonSeed, _wallMaterial);
                if (room.Theme != null && art == null)
                {
                    RoomThemeBuilder.Tint(floor.GetComponent<Renderer>(), room.Theme.FloorColor);
                    foreach (var wallRenderer in roomObj.GetComponentsInChildren<Renderer>())
                        if (wallRenderer.name.StartsWith("Wall_")) RoomThemeBuilder.Tint(wallRenderer, room.Theme.WallColor);
                }
            }
            if (art != null && art.Dressing != null)
                art.Dressing.Dress(room, roomObj.transform, dungeonSeed, entry);
            if (Application.isPlaying) EnvironmentVfx.AddRoom(room, art != null ? art.AmbientVfx : null, dungeonSeed);
        }

        private Vector3 EntranceDirection(DungeonRoomNode room)
        {
            int nearest = int.MaxValue;
            Vector2Int chosen = room.GridPosition + Vector2Int.up;
            foreach (var neighbor in room.ConnectedNeighbors)
            {
                int distance = _activeGrid.Rooms[neighbor].DistanceFromSpawn;
                if (distance > nearest || (distance == nearest &&
                    (neighbor.x > chosen.x || (neighbor.x == chosen.x && neighbor.y >= chosen.y)))) continue;
                nearest = distance;
                chosen = neighbor;
            }
            var d = chosen - room.GridPosition;
            return new Vector3(d.x, 0f, d.y);
        }

        private static void BuildDressedFloor(DungeonRoomNode room, Transform roomRoot, Transform floor,
            DungeonArtSet art, Vector3 entry)
        {
            bool alongX = entry.x != 0f;
            float half = (alongX ? room.Size.x : room.Size.y) * .5f;
            var band = room.RoomType switch
            {
                DungeonRoomType.Spawn => new Vector2(1.65f, half * .76f),
                DungeonRoomType.Treasure => new Vector2(3.55f, 2.0f),
                DungeonRoomType.Shop => new Vector2(2.7f, 1.75f),
                DungeonRoomType.Upgrade => new Vector2(1.6f, 2.7f),
                DungeonRoomType.Boss => new Vector2(3.6f, half * .81f),
                _ => Vector2.zero
            };
            if (band == Vector2.zero)
            {
                DungeonMasonry.Floor(roomRoot, floor, art.Floor);
                return;
            }

            Vector2 accentHalf = alongX ? new Vector2(band.y, band.x) : band;
            DungeonMasonry.FocalFloor(roomRoot, floor, art.Ceiling, art.Floor, accentHalf, alongX);
        }

        private void LightRoom(Transform parent, DungeonRoomNode room, DungeonArtSet art, Vector3 entry)
        {
            var center = room.WorldCenter;
            var side = Vector3.Cross(Vector3.up, entry);
            float sideSpan = (entry.x == 0f ? room.Size.x : room.Size.y) * .5f;
            float depth = (entry.x == 0f ? room.Size.y : room.Size.x) * .5f;
            bool boss = room.RoomType == DungeonRoomType.Boss;
            bool encounter = room.RoomType == DungeonRoomType.Combat || boss;
            bool ice = art == _iceArt;
            var neutral = ice ? new Color(.78f, .86f, .94f) : new Color(.94f, .82f, .68f);
            var palette = art.CorridorLight;
            var (keyName, aimDepth, sideShift, intensity, angle, warmth) = room.RoomType switch
            {
                DungeonRoomType.Spawn => ("Departure", .47f, .22f, 11.8f, 87f, .20f),
                DungeonRoomType.Treasure => ("Treasure Pool", -.04f, .31f, 15.5f, 73f, .67f),
                DungeonRoomType.Shop => ("Exchange Pool", -.08f, -.36f, 13.7f, 84f, .78f),
                DungeonRoomType.Upgrade => ("Shrine Pool", -.10f, .25f, 13.4f, 67f, .26f),
                DungeonRoomType.Boss => ("Arena Key", -.15f, .42f, 17f, 106f, .30f),
                _ => ("Combat Vault", -.08f, .51f, 12.5f, 104f, .27f)
            };
            Color keyColor = Color.Lerp(palette, neutral, warmth);
            if (room.RoomType == DungeonRoomType.Shop)
                keyColor = Color.Lerp(keyColor, new Color(1f, .77f, .48f), ice ? .20f : .42f);
            if (room.RoomType == DungeonRoomType.Upgrade)
                keyColor = Color.Lerp(keyColor, new Color(.83f, .67f, .95f), .24f);
            var key = center + entry * (depth * (boss ? -.46f : .38f)) + side * (sideSpan * sideShift)
                + Vector3.up * (_wallHeight - .40f);
            var focus = center + entry * (aimDepth * depth) + Vector3.up * (boss ? 1.2f : .66f);
            CreateLight(parent, key, keyName, keyColor, boss ? 22f : 17f, intensity, focus, encounter, angle);
            var bounce = center - entry * (depth * .52f) - side * (sideSpan * .43f) + Vector3.up * 2.72f;
            CreateLight(parent, bounce, "MasonryBounce", neutral, boss ? 18f : 13f, boss ? 8f : (encounter ? 5.7f : 4.1f));
        }

        private void BuildCombatPillars(DungeonRoomNode room, Transform parent, DungeonArtSet art)
        {
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                var bottom = new Vector3(x * room.Size.x * .27f, 0f, z * room.Size.y * .27f);
                var bounds = new Bounds(room.WorldCenter + bottom + Vector3.up * art.PillarSize.y * .5f, art.PillarSize);
                if (!RoomThemeBuilder.Allowed(room, bounds)) continue;
                var pillar = art.Place(art.Pillar, parent, bottom, Quaternion.identity);
                var shaft = pillar.GetComponent<MeshFilter>().transform;
                float top = DungeonMasonry.VaultHeight(_wallHeight, room.Size, bottom.x, bottom.z, false);
                shaft.localScale = new Vector3(1f, top / art.PillarSize.y, 1f);
                var collider = pillar.AddComponent<BoxCollider>();
                collider.center = Vector3.up * art.PillarSize.y * .5f / shaft.localScale.y;
                collider.size = new Vector3(art.PillarSize.x, art.PillarSize.y / shaft.localScale.y, art.PillarSize.z);
                room.ObstacleBounds.Add(bounds);
            }
        }

        private void BuildRoomWall(Transform parent, DungeonRoomNode room, Vector2Int dir, Vector3 wallPos, Vector3 wallScale)
        {
            var art = _roomArt[room.GridPosition];
            var axis = dir.y != 0 ? Vector3.right : Vector3.forward;
            bool alongX = dir.y != 0;
            if (!room.HasConnection(room.GridPosition + dir))
            {
                BuildWallSegment(parent, "Wall_" + dir, wallPos, wallScale, alongX, art, dir);
                return;
            }

            float length = alongX ? wallScale.x : wallScale.z;
            float side = (length - _corridorWidth) * .5f;
            Vector3 sideSize = alongX ? new Vector3(side, wallScale.y, wallScale.z) : new Vector3(wallScale.x, wallScale.y, side);
            Vector3 offset = axis * ((_corridorWidth + side) * .5f);
            BuildWallSegment(parent, $"Wall_{dir}_Left", wallPos - offset, sideSize, alongX, art, dir);
            BuildWallSegment(parent, $"Wall_{dir}_Right", wallPos + offset, sideSize, alongX, art, dir);
            BuildDoorFrame(parent, dir, wallPos, art);
            if (room.RoomType == DungeonRoomType.Combat || room.RoomType == DungeonRoomType.Boss)
                BuildRoomGate(parent, room, dir, wallPos, art);
        }

        private void BuildWallSegment(Transform parent, string label, Vector3 centre, Vector3 size, bool alongX,
            DungeonArtSet art, Vector2Int outside)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = label;
            wall.transform.SetParent(parent, false);
            wall.transform.localPosition = centre;
            wall.transform.localScale = size;
            ApplyWallMaterial(wall);
            if (art == null) return;

            var facing = Quaternion.LookRotation(new Vector3(outside.x, 0f, outside.y), Vector3.up);
            art.TileWall(wall.transform, alongX ? size.x : size.z, size.y, alongX ? size.z : size.x, facing);
        }

        private void BuildDoorFrame(Transform parent, Vector2Int dir, Vector3 wallPos, DungeonArtSet art)
        {
            if (art != null)
            {
                wallPos.y = 0f;
                var facing = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y), Vector3.up);
                float scale = (_corridorWidth + 1.15f) / art.DoorSize.x;
                var door = art.Place(art.Door, parent, wallPos, facing, scale);
                // Recessed warm/cold spill is attached to existing masonry at the passage.
                Vector3 recess = parent.TransformPoint(wallPos + facing * new Vector3(0f, Mathf.Min(2.65f, art.DoorSize.y * scale - .60f), .65f));
                CreateLight(parent, recess, "DoorwaySpill", art.CorridorLight, 6.6f, 2.45f);
                // Preserve a 3.2 m clear lane and keep the sides aligned to the original 4 m opening.
                for (int side = -1; side <= 1; side += 2)
                {
                    var rim = new GameObject("DoorSideCollider").transform;
                    rim.SetParent(door.transform, false);
                    rim.localScale = Vector3.one / door.transform.localScale.x;
                    rim.localPosition = new Vector3(side * 1.8f, 1.25f, 0f) / door.transform.localScale.x;
                    var collider = rim.gameObject.AddComponent<BoxCollider>();
                    collider.size = new Vector3(.4f, 2.5f, .8f);
                }
                return;
            }

            var frameObj = new GameObject($"DoorFrame_{dir}");
            frameObj.transform.SetParent(parent, false);

            bool isZAxisWall = (dir.y != 0);

            if (isZAxisWall)
            {
                float halfCorridor = _corridorWidth * 0.5f;
                float postCenterOffset = halfCorridor - (_doorFramePostWidth * 0.5f);

                // Trụ trái (-X)
                var leftPost = GameObject.CreatePrimitive(PrimitiveType.Cube);
                leftPost.name = "Post_Left";
                leftPost.transform.SetParent(frameObj.transform);
                leftPost.transform.localPosition = new Vector3(-postCenterOffset, _wallHeight * 0.5f, wallPos.z);
                leftPost.transform.localScale = new Vector3(_doorFramePostWidth, _wallHeight, _doorFramePostDepth);
                ApplyDoorFrameMaterial(leftPost);

                // Trụ phải (+X)
                var rightPost = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rightPost.name = "Post_Right";
                rightPost.transform.SetParent(frameObj.transform);
                rightPost.transform.localPosition = new Vector3(postCenterOffset, _wallHeight * 0.5f, wallPos.z);
                rightPost.transform.localScale = new Vector3(_doorFramePostWidth, _wallHeight, _doorFramePostDepth);
                ApplyDoorFrameMaterial(rightPost);

                // Dầm trên (Lintel)
                var lintel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                lintel.name = "Lintel";
                lintel.transform.SetParent(frameObj.transform);
                lintel.transform.localPosition = new Vector3(0f, _wallHeight - (_doorFrameLintelHeight * 0.5f), wallPos.z);
                lintel.transform.localScale = new Vector3(_corridorWidth, _doorFrameLintelHeight, _doorFramePostDepth);
                ApplyDoorFrameMaterial(lintel);
            }
            else
            {
                float halfCorridor = _corridorWidth * 0.5f;
                float postCenterOffset = halfCorridor - (_doorFramePostWidth * 0.5f);

                // Trụ trên (+Z)
                var topPost = GameObject.CreatePrimitive(PrimitiveType.Cube);
                topPost.name = "Post_Top";
                topPost.transform.SetParent(frameObj.transform);
                topPost.transform.localPosition = new Vector3(wallPos.x, _wallHeight * 0.5f, postCenterOffset);
                topPost.transform.localScale = new Vector3(_doorFramePostDepth, _wallHeight, _doorFramePostWidth);
                ApplyDoorFrameMaterial(topPost);

                // Trụ dưới (-Z)
                var bottomPost = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bottomPost.name = "Post_Bottom";
                bottomPost.transform.SetParent(frameObj.transform);
                bottomPost.transform.localPosition = new Vector3(wallPos.x, _wallHeight * 0.5f, -postCenterOffset);
                bottomPost.transform.localScale = new Vector3(_doorFramePostDepth, _wallHeight, _doorFramePostWidth);
                ApplyDoorFrameMaterial(bottomPost);

                // Dầm trên (Lintel)
                var lintel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                lintel.name = "Lintel";
                lintel.transform.SetParent(frameObj.transform);
                lintel.transform.localPosition = new Vector3(wallPos.x, _wallHeight - (_doorFrameLintelHeight * 0.5f), 0f);
                lintel.transform.localScale = new Vector3(_doorFramePostDepth, _doorFrameLintelHeight, _corridorWidth);
                ApplyDoorFrameMaterial(lintel);
            }
        }

        private void ApplyDoorFrameMaterial(GameObject obj)
        {
            var renderer = obj.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                if (_doorFrameMaterial != null)
                {
                    renderer.sharedMaterial = _doorFrameMaterial;
                }
                else if (_wallMaterial != null)
                {
                    renderer.sharedMaterial = _wallMaterial;
                }
            }
        }

        private void BuildRoomGate(Transform parent, DungeonRoomNode room, Vector2Int dir, Vector3 wallPos, DungeonArtSet art)
        {
            var gateObj = new GameObject($"Gate_{dir}");
            gateObj.transform.SetParent(parent);
            gateObj.transform.localPosition = new Vector3(wallPos.x, 0f, wallPos.z);

            var roomGate = gateObj.AddComponent<RoomGate>();

            var visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(gateObj.transform);
            visualRoot.transform.localPosition = Vector3.zero;

            bool isZAxisWall = (dir.y != 0);

            if (art != null)
            {
                var facing = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y), Vector3.up);
                Vector3 outward = new Vector3(dir.x, 0f, dir.y) * -.24f;
                art.Place(art.Gate, visualRoot.transform, outward, facing, _corridorWidth / art.GateSize.x);
                var size = isZAxisWall ? new Vector3(_corridorWidth, _wallHeight, .4f) :
                    new Vector3(.4f, _wallHeight, _corridorWidth);
                var box = gateObj.AddComponent<BoxCollider>();
                box.center = Vector3.up * _wallHeight * .5f;
                box.size = size;
                var obstacle = gateObj.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                obstacle.center = box.center;
                obstacle.size = size;
                roomGate.Initialize(visualRoot.transform, box, obstacle, _wallHeight);
            }
            else if (isZAxisWall)
            {
                // Song sắt đứng dọc theo trục X (cách nhau khoảng 0.4m)
                for (float x = -_corridorWidth * 0.5f + 0.2f; x <= _corridorWidth * 0.5f - 0.19f; x += 0.4f)
                {
                    var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    bar.name = $"Bar_{x:F1}";
                    bar.transform.SetParent(visualRoot.transform);
                    bar.transform.localPosition = new Vector3(x, _wallHeight * 0.5f, 0f);
                    bar.transform.localScale = new Vector3(0.15f, _wallHeight, 0.15f);
                    ApplyGateMaterial(bar);
                    var col = bar.GetComponent<Collider>();
                    if (col != null) DestroyImmediate(col);
                }

                // Thanh ngang trên
                var topBar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                topBar.name = "Bar_Top";
                topBar.transform.SetParent(visualRoot.transform);
                topBar.transform.localPosition = new Vector3(0f, _wallHeight - 0.08f, 0f);
                topBar.transform.localScale = new Vector3(_corridorWidth, 0.15f, 0.15f);
                ApplyGateMaterial(topBar);
                var topCol = topBar.GetComponent<Collider>();
                if (topCol != null) DestroyImmediate(topCol);

                // Thanh ngang dưới
                var btmBar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                btmBar.name = "Bar_Bottom";
                btmBar.transform.SetParent(visualRoot.transform);
                btmBar.transform.localPosition = new Vector3(0f, 0.08f, 0f);
                btmBar.transform.localScale = new Vector3(_corridorWidth, 0.15f, 0.15f);
                ApplyGateMaterial(btmBar);
                var btmCol = btmBar.GetComponent<Collider>();
                if (btmCol != null) DestroyImmediate(btmCol);

                // BoxCollider phủ toàn bộ cửa
                var boxCol = gateObj.AddComponent<BoxCollider>();
                boxCol.center = new Vector3(0f, _wallHeight * 0.5f, 0f);
                boxCol.size = new Vector3(_corridorWidth, _wallHeight, 0.4f);

                // NavMeshObstacle carve khi đóng
                var navObs = gateObj.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                navObs.center = new Vector3(0f, _wallHeight * 0.5f, 0f);
                navObs.size = new Vector3(_corridorWidth, _wallHeight, 0.4f);
                navObs.carving = true;

                roomGate.Initialize(visualRoot.transform, boxCol, navObs, _wallHeight);
            }
            else
            {
                // Song sắt đứng dọc theo trục Z (cách nhau khoảng 0.4m)
                for (float z = -_corridorWidth * 0.5f + 0.2f; z <= _corridorWidth * 0.5f - 0.19f; z += 0.4f)
                {
                    var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    bar.name = $"Bar_{z:F1}";
                    bar.transform.SetParent(visualRoot.transform);
                    bar.transform.localPosition = new Vector3(0f, _wallHeight * 0.5f, z);
                    bar.transform.localScale = new Vector3(0.15f, _wallHeight, 0.15f);
                    ApplyGateMaterial(bar);
                    var col = bar.GetComponent<Collider>();
                    if (col != null) DestroyImmediate(col);
                }

                // Thanh ngang trên
                var topBar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                topBar.name = "Bar_Top";
                topBar.transform.SetParent(visualRoot.transform);
                topBar.transform.localPosition = new Vector3(0f, _wallHeight - 0.08f, 0f);
                topBar.transform.localScale = new Vector3(0.15f, 0.15f, _corridorWidth);
                ApplyGateMaterial(topBar);
                var topCol = topBar.GetComponent<Collider>();
                if (topCol != null) DestroyImmediate(topCol);

                // Thanh ngang dưới
                var btmBar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                btmBar.name = "Bar_Bottom";
                btmBar.transform.SetParent(visualRoot.transform);
                btmBar.transform.localPosition = new Vector3(0f, 0.08f, 0f);
                btmBar.transform.localScale = new Vector3(0.15f, 0.15f, _corridorWidth);
                ApplyGateMaterial(btmBar);
                var btmCol = btmBar.GetComponent<Collider>();
                if (btmCol != null) DestroyImmediate(btmCol);

                // BoxCollider phủ toàn bộ cửa
                var boxCol = gateObj.AddComponent<BoxCollider>();
                boxCol.center = new Vector3(0f, _wallHeight * 0.5f, 0f);
                boxCol.size = new Vector3(0.4f, _wallHeight, _corridorWidth);

                // NavMeshObstacle carve khi đóng
                var navObs = gateObj.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                navObs.center = new Vector3(0f, _wallHeight * 0.5f, 0f);
                navObs.size = new Vector3(0.4f, _wallHeight, _corridorWidth);
                navObs.carving = true;

                roomGate.Initialize(visualRoot.transform, boxCol, navObs, _wallHeight);
            }

            if (!_roomGates.ContainsKey(room.GridPosition))
            {
                _roomGates[room.GridPosition] = new List<RoomGate>();
            }
            _roomGates[room.GridPosition].Add(roomGate);
        }

        private void ApplyGateMaterial(GameObject obj)
        {
            var renderer = obj.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                if (_gateMaterial != null)
                {
                    renderer.sharedMaterial = _gateMaterial;
                }
                else if (_wallMaterial != null)
                {
                    renderer.sharedMaterial = _wallMaterial;
                }
            }
        }

        private void BuildCorridorGeometry(DungeonCorridorEdge corridor)
        {
            var corridorObj = new GameObject($"Corridor_{corridor.RoomA}_to_{corridor.RoomB}");
            corridorObj.transform.SetParent(_dungeonRoot);

            Vector3 diff = corridor.WorldEnd - corridor.WorldStart;
            bool isHorizontal = Mathf.Abs(diff.x) > Mathf.Abs(diff.z);
            var a = _activeGrid.Rooms[corridor.RoomA];
            var b = _activeGrid.Rooms[corridor.RoomB];
            float halfA = (isHorizontal ? a.Size.x : a.Size.y) * 0.5f;
            float halfB = (isHorizontal ? b.Size.x : b.Size.y) * 0.5f;
            Vector3 start = a.WorldCenter + diff.normalized * halfA;
            Vector3 end = b.WorldCenter - diff.normalized * halfB;
            Vector3 midPoint = (start + end) * 0.5f;
            float length = Vector3.Distance(start, end);
            var art = _roomArt[a.DistanceFromSpawn <= b.DistanceFromSpawn ? a.GridPosition : b.GridPosition];
            if (art != null && art == _iceArt) corridorObj.AddComponent<CombatSurface>();
            Debug.Log($"[DungeonCorridor] {corridor.RoomA}->{corridor.RoomB} length={length:F2}m");

            // Sàn hành lang
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "CorridorFloor";
            floor.transform.SetParent(corridorObj.transform);
            floor.transform.position = new Vector3(midPoint.x, -0.5f, midPoint.z);

            if (isHorizontal)
            {
                floor.transform.localScale = new Vector3(length, 1f, _corridorWidth);

                // 2 tường 2 bên hành lang
                BuildCorridorWall(corridorObj.transform,
                    new Vector3(midPoint.x, _wallHeight * 0.5f, midPoint.z + _corridorWidth * 0.5f),
                    new Vector3(length, _wallHeight, 1f), art, Vector2Int.up);

                BuildCorridorWall(corridorObj.transform,
                    new Vector3(midPoint.x, _wallHeight * 0.5f, midPoint.z - _corridorWidth * 0.5f),
                    new Vector3(length, _wallHeight, 1f), art, Vector2Int.down);
            }
            else
            {
                floor.transform.localScale = new Vector3(_corridorWidth, 1f, length);

                // 2 tường 2 bên hành lang
                BuildCorridorWall(corridorObj.transform,
                    new Vector3(midPoint.x + _corridorWidth * 0.5f, _wallHeight * 0.5f, midPoint.z),
                    new Vector3(1f, _wallHeight, length), art, Vector2Int.right);

                BuildCorridorWall(corridorObj.transform,
                    new Vector3(midPoint.x - _corridorWidth * 0.5f, _wallHeight * 0.5f, midPoint.z),
                    new Vector3(1f, _wallHeight, length), art, Vector2Int.left);
            }

            var renderer = floor.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                if (art != null)
                    DungeonMasonry.Floor(corridorObj.transform, floor.transform, art.Floor);
                else if (_corridorFloorMaterial != null)
                {
                    renderer.sharedMaterial = _corridorFloorMaterial;
                }
                else if (_floorMaterial != null)
                {
                    renderer.sharedMaterial = _floorMaterial;
                }
            }

            if (art != null)
            {
                var span = isHorizontal ? new Vector2(length + .3f, _corridorWidth + .25f) :
                    new Vector2(_corridorWidth + .25f, length + .3f);
                DungeonMasonry.Vault(corridorObj.transform, corridorObj.transform.InverseTransformPoint(midPoint),
                    span, _wallHeight, art.Ceiling, true);
            }
            if (b.DistanceFromSpawn < a.DistanceFromSpawn)
                (start, end) = (end, start);
            var along = (end - start).normalized;
            var side = Vector3.Cross(Vector3.up, along);
            var overhead = Vector3.up * (_wallHeight - 1.14f);
            Color accent = art != null ? art.CorridorLight : new Color(1f, .72f, .45f);
            if (art == null)
            {
                CreateLight(corridorObj.transform, Vector3.Lerp(start, end, 1f / 3f) + overhead,
                    "CorridorLight_1", accent, 9f, 1.2f, flicker: true);
                CreateLight(corridorObj.transform, Vector3.Lerp(start, end, 2f / 3f) + overhead,
                    "CorridorLight_2", accent, 9f, 1.2f, flicker: true);
                return;
            }

            // Keep two lights per corridor. One grazes the masonry and the other picks out the far arch.
            var near = Vector3.Lerp(start, end, .24f) + side * .92f + overhead;
            var far = Vector3.Lerp(start, end, .62f) - side * .74f + overhead;
            CreateLight(corridorObj.transform, near, "CorridorLight_1",
                Color.Lerp(accent, new Color(.87f, .86f, .82f), .58f), 10f, 3.4f);
            CreateLight(corridorObj.transform, far, "CorridorLight_2", accent,
                13f, 10.5f, end + Vector3.up * 1.53f, spotAngle: 72f, flicker: art == _lavaArt);
        }

        private static void CreateLight(Transform parent, Vector3 worldPos, string name, Color color,
            float range, float intensity, Vector3? focus = null, bool castShadows = false,
            float spotAngle = 103f, bool flicker = false)
        {
            var lightObj = new GameObject(name);
            lightObj.transform.SetParent(parent);
            lightObj.transform.position = worldPos;

            var light = lightObj.AddComponent<Light>();
            light.type = focus.HasValue ? LightType.Spot : LightType.Point;
            light.range = range;
            light.color = color;
            light.intensity = intensity;
            if (focus.HasValue)
            {
                light.transform.LookAt(focus.Value);
                light.spotAngle = spotAngle;
                light.innerSpotAngle = spotAngle * .64f;
            }

            if (castShadows)
            {
                light.shadows = LightShadows.Soft;
                light.shadowStrength = .58f;
                if (Application.isPlaying)
                {
                    var shadow = light.GetUniversalAdditionalLightData();
                    shadow.additionalLightsShadowResolutionTier =
                        UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
                    shadow.softShadowQuality = SoftShadowQuality.Low;
                }
            }

            if (flicker)
                lightObj.AddComponent<CorridorLightFlicker>();
        }

        private void BuildCorridorWall(Transform parent, Vector3 pos, Vector3 scale, DungeonArtSet art, Vector2Int outside)
        {
            BuildWallSegment(parent, "CorridorWall", parent.InverseTransformPoint(pos), scale, outside.y != 0, art, outside);
        }

        private void ApplyWallMaterial(GameObject obj)
        {
            if (_wallMaterial != null)
            {
                var renderer = obj.GetComponent<MeshRenderer>();
                if (renderer != null)
                {
                    renderer.sharedMaterial = _wallMaterial;
                }
            }
        }
    }
}
