using System.Collections.Generic;
using UnityEngine;

namespace Hellfire.Dungeon
{
    // A room and its exits are stored in the scene. The grid is only an index for gameplay.
    [DisallowMultipleComponent]
    public sealed class FloorRoom : MonoBehaviour
    {
        public Vector2Int Cell;
        public DungeonRoomType Kind;
        public bool Frozen;
        public bool IntermediateBoss;
        public BoxCollider Floor;
        public List<FloorRoom> Exits = new();
        public RoomThemeData Theme;

        internal DungeonRoomNode Read()
        {
            var b = Floor.bounds;
            var room = new DungeonRoomNode(Cell, new Vector3(b.center.x,b.max.y,b.center.z),Kind)
            {
                Size = new Vector2(b.size.x,b.size.z),
                Theme = Theme
            };
            foreach (var obstacle in GetComponentsInChildren<Collider>())
            {
                if (obstacle == Floor || !obstacle.enabled || obstacle.isTrigger ||
                    obstacle.GetComponentInParent<RoomGate>()) continue;
                var bounds = obstacle.bounds;
                if (bounds.min.y < b.max.y + 1.8f && bounds.max.y > b.max.y + .1f &&
                    room.Contains(bounds.center,.1f))
                    room.ObstacleBounds.Add(bounds);
            }
            return room;
        }
    }
}
