using System;
using System.Collections.Generic;
using Hellfire.Vfx;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hellfire.Dungeon
{
    [CreateAssetMenu(menuName = "Hellfire/Dungeon dressing profile")]
    public sealed class DungeonDressingProfile : ScriptableObject
    {
        public enum Mount { Wall, Corner, PillarSide, DoorShoulder, FocalWall }

        [Serializable]
        private struct Entry
        {
            public DungeonRoomType Room;
            public Mount Anchor;
            public GameObject Prefab;
            public GameObject SocketVfx;
        }

        [SerializeField] private Entry[] _entries = Array.Empty<Entry>();
        private const int MaxInRoom = 2;

        internal void Dress(DungeonRoomNode room, Transform parent, int seed, Vector3 entry,
            DungeonEnvironmentVfx vfx)
        {
            if (_entries.Length == 0) return;
            int start = (int)((uint)DungeonRoomNode.Seed(seed, room.GridPosition, 0x593) % (uint)_entries.Length);
            var occupied = new List<Bounds>(MaxInRoom);
            for (int i = 0; i < _entries.Length && occupied.Count < MaxInRoom; i++)
            {
                Entry item = _entries[(i + start) % _entries.Length];
                if (item.Room != room.RoomType || item.Prefab == null) continue;
                bool onGround = item.Anchor is Mount.Corner or Mount.PillarSide;
                if (onGround && room.RoomType != DungeonRoomType.Combat) continue;
                int triangleLimit = item.Anchor == Mount.FocalWall ? 7500 : 3000;
                if (!GetStaticBounds(item.Prefab, triangleLimit, out Bounds model)) continue;
                float maxDepth = onGround ? .75f : .42f;
                if (model.size.x > 1.2f || model.size.y > (onGround ? .48f : .84f) || model.size.z > maxDepth)
                    continue;

                for (int attempt = 0; attempt < 4; attempt++)
                {
                    int sideIndex = (attempt + (int)((uint)seed % 4)) % 4;
                    var side = DungeonGrid.CardinalDirections[sideIndex];
                    Vector3 outward = new(side.x, 0f, side.y);
                    Vector3 right = Vector3.Cross(Vector3.up, outward);
                    float half = side.x == 0 ? room.Size.y * .5f : room.Size.x * .5f;
                    float width = side.x == 0 ? room.Size.x * .5f : room.Size.y * .5f;
                    bool doorway = room.HasConnection(room.GridPosition + side);

                    if (item.Anchor == Mount.DoorShoulder ? !doorway : doorway) continue;
                    if (item.Anchor == Mount.FocalWall && Vector3.Dot(entry, outward) > -.9f) continue;

                    float along = item.Anchor switch
                    {
                        Mount.DoorShoulder => Mathf.Min(width - 1.25f, 3.25f),
                        Mount.Corner => width - 1.45f,
                        Mount.FocalWall => 0f,
                        _ => width * .35f
                    };
                    // Room wall colliders are one metre deep. Seat the rear of reliefs just
                    // inside the uneven inner course to keep the mounting plate in contact.
                    float inset = onGround ? 1.42f : .48f + model.extents.z;
                    float height = onGround ? .012f : item.SocketVfx != null ? 1.72f : 1.55f;
                    Vector3 center = room.WorldCenter + outward * (half - inset)
                        + right * along + Vector3.up * (height + model.extents.y);
                    if (item.Anchor == Mount.PillarSide)
                    {
                        if (room.ObstacleBounds.Count == 0) continue;
                        var pillar = room.ObstacleBounds[sideIndex % room.ObstacleBounds.Count];
                        center = new Vector3(pillar.center.x, room.WorldCenter.y + model.extents.y, pillar.center.z)
                            + outward * (pillar.extents.x + pillar.extents.z + model.extents.z + .25f);
                    }

                    Quaternion face = Quaternion.LookRotation(-outward);
                    var space = new Bounds(center, side.x == 0 ? model.size : new Vector3(model.size.z, model.size.y, model.size.x));
                    if (!Fits(room, space, occupied, item.Anchor)) continue;

                    var instance = Instantiate(item.Prefab, parent);
                    instance.name = $"Dressing_{item.Anchor}_{item.Prefab.name}";
                    instance.transform.SetPositionAndRotation(center - face * model.center, face);
                    instance.transform.localScale = Vector3.one;
                    foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>())
                    {
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                    }
                    occupied.Add(space);
                    if (item.SocketVfx != null && vfx != null)
                    {
                        var socket = instance.transform.Find("FlameSocket");
                        if (socket != null) vfx.AddMounted(room, item.SocketVfx, socket, seed, i);
                    }
                    break;
                }
            }
        }

        private static bool Fits(DungeonRoomNode room, Bounds bounds, List<Bounds> occupied, Mount mount)
        {
            float margin = mount is Mount.Corner or Mount.PillarSide ? .74f : .42f;
            if (!room.Contains(bounds.min, margin) || !room.Contains(bounds.max, margin) ||
                RoomThemeBuilder.DistanceXZ(bounds, new Bounds(room.WorldCenter, Vector3.zero)) < 3.9f)
                return false;

            if (mount is Mount.Corner or Mount.PillarSide)
                foreach (var side in DungeonGrid.CardinalDirections)
                {
                    if (!room.HasConnection(room.GridPosition + side)) continue;
                    float half = side.x == 0 ? room.Size.y * .5f : room.Size.x * .5f;
                    var reserved = room.WorldCenter + new Vector3(side.x, 0f, side.y) * (half - 2.6f);
                    var access = new Bounds(reserved, side.x == 0 ? new Vector3(5.6f, 8f, 5.5f) : new Vector3(5.5f, 8f, 5.6f));
                    if (RoomThemeBuilder.DistanceXZ(bounds, access) < .18f) return false;
                }

            foreach (var obstacle in room.ObstacleBounds)
                if (RoomThemeBuilder.DistanceXZ(bounds, obstacle) < .32f) return false;
            foreach (var placed in occupied)
                if (RoomThemeBuilder.DistanceXZ(bounds, placed) < .5f) return false;
            return true;
        }

        private static bool GetStaticBounds(GameObject prefab, int triangleLimit, out Bounds total)
        {
            total = default;
            // Imported wrapper should contain only static, opaque mesh visuals.
            foreach (var component in prefab.GetComponentsInChildren<Component>(true))
                if (component is not (Transform or MeshFilter or MeshRenderer)) return false;

            var inverse = prefab.transform.worldToLocalMatrix;
            bool any = false;
            long triangles = 0;
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null || !filter.TryGetComponent<MeshRenderer>(out var renderer)) return false;
                var materials = renderer.sharedMaterials;
                if (materials.Length == 0 || materials.Length != filter.sharedMesh.subMeshCount) return false;
                for (int submesh = 0; submesh < materials.Length; submesh++)
                {
                    if (filter.sharedMesh.GetTopology(submesh) != MeshTopology.Triangles) return false;
                    triangles += filter.sharedMesh.GetIndexCount(submesh) / 3;
                }
                if (triangles > triangleLimit) return false;
                foreach (var material in materials)
                    if (material == null || material.renderQueue > 2500) return false;
                var local = filter.sharedMesh.bounds;
                var matrix = inverse * filter.transform.localToWorldMatrix;
                for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    var point = matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, new Vector3(x, y, z)));
                    if (any) total.Encapsulate(point);
                    else { total = new Bounds(point, Vector3.zero); any = true; }
                }
            }
            return any;
        }
    }
}
