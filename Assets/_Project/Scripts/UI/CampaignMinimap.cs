using System.Collections.Generic;
using Hellfire.Dungeon;
using Hellfire.Player;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Hellfire.UI
{
    // Main's minimap with an ordered route for the two hand-authored levels.
    public sealed class CampaignMinimap : MonoBehaviour
    {
        static CampaignMinimap active;
        static readonly float[] Mine = {-20,0,39,48,107,116,155,211,251,259,300};
        static readonly float[] Castle = {-3,15,53,76,114,136};
        static readonly string[] MineCodes = {"01","02","C","03","C","B","05","06","C","B","E"};
        static readonly string[] CastleCodes = {"01","02","T","04","T","B"};
        int lastDraw;
        Transform target;
        Canvas canvas;
        InteractionPrompt interaction;
        internal static bool HasInteractionPrompt => active && active.interaction;
        internal static bool HasInteractionTarget => HasInteractionPrompt && active.interaction.Target != null;
        bool _revealBossRoom = true;
        bool _isMapOpen => UIHudRoot.IsAnyModalOpen || StoryIntro.IsOpen;
        public static void Show(Transform player)
        {
            if (!player || Event.current.type != EventType.Repaint) return;
            if (!active)
            {
                var go = new GameObject("Campaign navigation", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                var c = go.GetComponent<Canvas>();
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.sortingOrder = 5;
                var scaler = go.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1600,950);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
                active = go.AddComponent<CampaignMinimap>();
                active.canvas = c;
                active.BuildMinimap();
                if (PlayerWallet.UsesSupply) active.BuildCampaignHud();
            }
            active.lastDraw = Time.frameCount;
            active.target = player;
        }

        private void BuildCampaignHud()
        {
            if (FindAnyObjectByType<TeammateHUDPanel>() == null)
            {
                var team = new GameObject("Campaign teammates", typeof(RectTransform), typeof(VerticalLayoutGroup));
                team.transform.SetParent(transform, false);
                var rect = (RectTransform)team.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(0f,1f);
                rect.pivot = new Vector2(0f,1f);
                rect.anchoredPosition = new Vector2(30f,-145f);
                rect.sizeDelta = new Vector2(232f,180f);
                var layout = team.GetComponent<VerticalLayoutGroup>();
                layout.spacing = 5f;
                layout.childControlWidth = layout.childControlHeight = false;
                layout.childForceExpandWidth = layout.childForceExpandHeight = false;
                team.AddComponent<TeammateHUDPanel>();
            }
            interaction = FindAnyObjectByType<InteractionPrompt>();
            if (interaction == null)
            {
                var view = new GameObject("Campaign interaction", typeof(RectTransform), typeof(InteractionPrompt));
                view.transform.SetParent(transform, false);
                var rect = (RectTransform)view.transform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                interaction = view.GetComponent<InteractionPrompt>();
                interaction.Initialize();
            }
        }
        void LateUpdate()
        {
            canvas.enabled = target && lastDraw >= Time.frameCount-1 && !_isMapOpen;
            if (!canvas.enabled) return;
            if (GetActiveGrid()!=null)
            {
                UpdatePlayerVisitations();
                UpdateMinimap();
                return;
            }
            bool castle = gameObject.scene.name == Expedition.Fortress;
            var points = castle ? Castle : Mine;
            var codes = castle ? CastleCodes : MineCodes;
            int room=0;
            while (room+1<points.Length && target.position.z>=points[room+1]) room++;
            _minimap.SetActive(true);
            for(int i=0;i<9;i++)
            {
                int n=room+i/3-1;
                bool show=i%3==1 && n>=0 && n<points.Length;
                _miniRooms[i].gameObject.SetActive(show);
                _miniEast[i].enabled=false;
                _miniNorth[i].enabled=show && i<6 && n+1<points.Length;
                if(!show)continue;
                _miniRooms[i].color=i==4?InfernalTheme.Gold:new Color32(65,54,46,255);
                _miniLabels[i].color=i==4?InfernalTheme.Obsidian:InfernalTheme.Bone;
                _miniLabels[i].text=i==4?"•":codes[n];
            }
        }
        private readonly HashSet<Vector2Int> _visitedRooms = new HashSet<Vector2Int>();
        private readonly HashSet<Vector2Int> _revealedRooms = new HashSet<Vector2Int>();

        private GameObject _minimap;
        private readonly Image[] _miniRooms = new Image[9];
        private readonly TMP_Text[] _miniLabels = new TMP_Text[9];
        private readonly Image[] _miniEast = new Image[9];
        private readonly Image[] _miniNorth = new Image[9];
        private Vector2Int _lastLocalRoom;
        private DungeonGrid _discoveredGrid;

        private void BuildMinimap()
        {
            _minimap = new GameObject("DungeonMinimap", typeof(RectTransform), typeof(Image));
            _minimap.transform.SetParent(transform, false);
            InfernalTheme.Place(_minimap.transform, Vector2.one, -149, -201, 230, 210);
            InfernalTheme.Paint(_minimap.transform, "Panel", Color.white);
            _minimap.GetComponent<Image>().raycastTarget = false;
            InfernalTheme.Label(_minimap.transform, "MapNorth", "N", 0, 80, 170, 22, 16);
            InfernalTheme.Label(_minimap.transform, "MapHint", "MINIMAP", 0, -75, 190, 26, 18);
            var centre = new Vector2(.5f, .5f);
            for (int i = 0; i < 9; i++)
            {
                float x = (i % 3 - 1) * 50f;
                float y = (i / 3 - 1) * 39f + 7f;
                _miniEast[i] = MiniImage("East", centre, x + 25f, y, 50f, 3f, InfernalTheme.Gold);
                _miniNorth[i] = MiniImage("North", centre, x, y + 19.5f, 3f, 39f, InfernalTheme.Gold);
                _miniRooms[i] = MiniImage("Room", centre, x, y, 34f, 25f, InfernalTheme.Obsidian);
                _miniLabels[i] = InfernalTheme.Label(_miniRooms[i].transform, "RoomType", "", 0, 0, 34, 25, 18);
            }
            for (int i = 0; i < 9; i++) _miniRooms[i].transform.SetAsLastSibling();
            _minimap.SetActive(false);
        }

        private Image MiniImage(string name, Vector2 anchor, float x, float y, float w, float h, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(_minimap.transform, false);
            InfernalTheme.Place(image.transform, anchor, x, y, w, h);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private void UpdateMinimap()
        {
            if (_minimap == null) return;
            var grid = GetActiveGrid();
            var local = PlayerMovement.LocalInstance;
            bool visible = grid != null && local != null && !_isMapOpen &&
                (Hellfire.Networking.GameManager.Instance?.CanPlayerMove() ?? true);
            _minimap.SetActive(visible);
            if (!visible) return;

            for (int i = 0; i < 9; i++)
            {
                Vector2Int cell = _lastLocalRoom + new Vector2Int(i % 3 - 1, i / 3 - 1);
                bool shown = grid.Rooms.TryGetValue(cell, out var room) && IsDiscovered(cell);
                _miniRooms[i].gameObject.SetActive(shown);
                _miniEast[i].enabled = shown && i % 3 != 2 && room.HasConnection(cell + Vector2Int.right) &&
                    IsDiscovered(cell + Vector2Int.right);
                _miniNorth[i].enabled = shown && i / 3 != 2 && room.HasConnection(cell + Vector2Int.up) &&
                    IsDiscovered(cell + Vector2Int.up);
                if (!shown) continue;
                Color roomColor = _visitedRooms.Contains(cell) ? new Color32(85, 64, 49, 255) : new Color32(58, 53, 50, 255);
                _miniRooms[i].color = i == 4 ? InfernalTheme.Gold : roomColor;
                _miniLabels[i].color = i == 4 ? InfernalTheme.Obsidian : InfernalTheme.Bone;
                _miniLabels[i].text = i == 4 ? "•" : room.RoomType switch
                {
                    DungeonRoomType.Boss => "B",
                    DungeonRoomType.Upgrade => "T",
                    DungeonRoomType.Treasure => "R",
                    DungeonRoomType.Shop => "C",
                    _ => ""
                };
            }
        }

        private bool IsDiscovered(Vector2Int cell) => _visitedRooms.Contains(cell) || _revealedRooms.Contains(cell);

        private DungeonGrid GetActiveGrid()
        {
            // Hand-authored maps keep their ordered route, even if a previous scene's generator is still unloading.
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != Expedition.Lava) return null;
            if (DungeonManager.Instance != null && DungeonManager.Instance.GetComponent<DungeonGenerator>() != null)
            {
                return DungeonManager.Instance.GetComponent<DungeonGenerator>().ActiveGrid;
            }
            return null;
        }

        private void UpdatePlayerVisitations()
        {
            var grid = GetActiveGrid();
            if (grid == null) return;

            if (_discoveredGrid != grid)
            {
                _discoveredGrid = grid;
                _lastLocalRoom = grid.SpawnPosition;
                _visitedRooms.Clear();
            }
            if (PlayerMovement.LocalInstance is { } local)
            {
                foreach (var room in grid.Rooms.Values)
                {
                    if (!room.Contains(local.transform.position)) continue;
                    _lastLocalRoom = room.GridPosition;
                    _visitedRooms.Add(room.GridPosition);
                    break;
                }
            }

            // Luôn mở phòng Spawn
            _visitedRooms.Add(grid.SpawnPosition);

            // Duyệt vị trí của mọi người chơi đang có trong phòng (Mục 16.8: mỗi client tự tính từ vị trí người chơi)
            foreach (var teammate in PlayerIdentity.All)
            {
                if (!teammate || !teammate.IsSpawned) continue;
                foreach (var room in grid.Rooms.Values)
                    if (room.Contains(teammate.transform.position)) _visitedRooms.Add(room.GridPosition);
            }

            // Tính các phòng liền kề phòng đã đi qua (Revealed)
            _revealedRooms.Clear();
            foreach (var visitedCoord in _visitedRooms)
            {
                if (grid.Rooms.TryGetValue(visitedCoord, out var roomNode))
                {
                    foreach (var neighbor in roomNode.ConnectedNeighbors)
                    {
                        if (!_visitedRooms.Contains(neighbor))
                        {
                            _revealedRooms.Add(neighbor);
                        }
                    }
                }
            }

            // Phòng Boss luôn hiện nếu revealBossRoom bật (Mục 16.8)
            if (_revealBossRoom && grid.BossRoom != null)
            {
                _revealedRooms.Add(grid.BossPosition);
            }
        }

    }
}
