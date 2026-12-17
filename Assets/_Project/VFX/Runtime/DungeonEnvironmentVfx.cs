using System.Collections.Generic;
using Hellfire.Dungeon;
using Hellfire.Player;
using UnityEngine;

namespace Hellfire.Vfx
{
    // Each peer derives the same placements from dungeon data. Only the local camera drives playback.
    internal sealed class DungeonEnvironmentVfx : MonoBehaviour
    {
        public const int ActiveLimit = 2;
        private const float Range = 29f;
        private const float RefreshInterval = .16f;
        private const float HazeStartFade = 8f;
        private const float HazeEndFade = 15f;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly Vector2[] Corners = { new(-1, -1), new(1, -1), new(1, 1), new(-1, 1) };
        private readonly List<Emitter> _emitters = new();
        private readonly List<Emitter> _mountedEmitters = new();
        private readonly Emitter[] _nearest = new Emitter[ActiveLimit];
        private readonly float[] _distances = new float[ActiveLimit];
        private MaterialPropertyBlock _properties;
        private float _nextRefresh;
#if HELLFIRE_PHASE1_SMOKE
        internal EnvironmentVfxQuality? QualityOverride;
        internal bool ControlledPlayback;
#endif
        private EnvironmentVfxQuality _appliedQuality = EnvironmentVfxQuality.Off;

        internal sealed class Emitter
        {
            public Vector2Int Room;
            public GameObject Instance;
            public Vector3 Position;
            public ParticleSystem[] Systems;
            public LayerBudget[] Budgets;
            public ParticleSystemRenderer[] HazeRenderers;
            public Color[] HazeColors;
            public float HazeFade = -1f;
        }

        public IReadOnlyList<Emitter> Emitters => _emitters;
        internal IReadOnlyList<Emitter> MountedEmitters => _mountedEmitters;
        internal readonly struct LayerBudget
        {
            public readonly float Rate, Width, Height;
            public readonly bool Haze, Ash;

            public LayerBudget(ParticleSystem system, bool haze, bool ash)
            {
                Rate = system.emission.rateOverTimeMultiplier;
                Width = system.main.startSizeXMultiplier;
                Height = system.main.startSizeYMultiplier;
                Haze = haze;
                Ash = ash;
            }
        }

        private void Awake() => _properties = new MaterialPropertyBlock();

        public void AddRoom(DungeonRoomNode room, GameObject prefab, int dungeonSeed)
        {
            if (prefab == null || room.RoomType != DungeonRoomType.Combat) return;

            int seed = DungeonRoomNode.Seed(dungeonSeed, room.GridPosition, 0x64A7);
            var random = new System.Random(seed);
            int start = random.Next(Corners.Length);
            float scale = Mathf.Clamp(Mathf.Min(room.Size.x, room.Size.y) / 17f, .65f, .93f);
            // Keep the authored wind direction toward the corner along its wall.
            for (int index = 0; index < Corners.Length; index++)
            {
                var corner = Corners[(start + index) % Corners.Length];
                var position = room.WorldCenter + new Vector3(corner.x * room.Size.x * .30f, 0f, corner.y * room.Size.y * .26f);
                var yaw = corner.x > 0f ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
                // Covers the box emitters and the visible part of the wisps without reaching the central lane.
                var footprint = new Bounds(position, new Vector3(6.1f * scale, 2f, 3.7f * scale));
                if (!AwayFromDoors(room, footprint)) continue;
                if (room.ObstacleBounds.Exists(obstacle => obstacle.Contains(new Vector3(position.x, obstacle.center.y, position.z))))
                    continue;

                var instance = Instantiate(prefab, position, yaw, transform);
                instance.name = prefab.name;
                instance.transform.localScale = Vector3.one * scale;
                var systems = instance.GetComponentsInChildren<ParticleSystem>();
                var budgets = new LayerBudget[systems.Length];
                var hazeRenderers = new List<ParticleSystemRenderer>(2);
                var hazeColors = new List<Color>(2);
                for (int layer = 0; layer < systems.Length; layer++)
                {
                    var system = systems[layer];
                    system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    system.randomSeed = unchecked((uint)(seed + layer * 47)) | 1u;
                    var main = system.main;
                    main.playOnAwake = false;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    var renderer = system.GetComponent<ParticleSystemRenderer>();
                    bool haze = system.GetComponent<EnvironmentParticleDepth>() != null;
                    bool detailHaze = haze && prefab.name == "FrozenMist" && hazeRenderers.Count > 0;
                    var emission = system.emission;
                    emission.rateOverTimeMultiplier *= .60f;
                    if (haze) ScaleHaze(system, detailHaze);
                    budgets[layer] = new LayerBudget(system, haze, prefab.name == "LavaEmber" && layer == 1);
                    if (haze)
                    {
                        hazeRenderers.Add(renderer);
                        hazeColors.Add(renderer.sharedMaterial.GetColor(BaseColor));
                    }
                }
                instance.SetActive(false);
                _emitters.Add(new Emitter
                {
                    Room = room.GridPosition, Instance = instance, Position = position, Systems = systems,
                    Budgets = budgets,
                    HazeRenderers = hazeRenderers.ToArray(), HazeColors = hazeColors.ToArray()
                });
                return;
            }
        }

        private static void ScaleHaze(ParticleSystem system, bool detail)
        {
            var main = system.main;
            main.startSizeXMultiplier *= detail ? .70f : .82f;
            main.startSizeYMultiplier *= detail ? .66f : .78f;
            main.startLifetimeMultiplier *= detail ? .67f : .82f;
            var emission = system.emission;
            emission.rateOverTimeMultiplier *= detail ? .72f : .88f;
            var shape = system.shape;
            shape.scale = Vector3.Scale(shape.scale, new Vector3(.85f, 1f, .86f));
            var velocity = system.velocityOverLifetime;
            velocity.xMultiplier *= .74f;
        }

        public void AddMounted(DungeonRoomNode room, GameObject prefab, Transform socket, int dungeonSeed, int entry)
        {
            var instance = Instantiate(prefab, socket.position, socket.rotation, transform);
            instance.name = prefab.name;
            var systems = instance.GetComponentsInChildren<ParticleSystem>();
            var budgets = new LayerBudget[systems.Length];
            int seed = DungeonRoomNode.Seed(dungeonSeed, room.GridPosition, 0x6269 + entry);
            for (int i = 0; i < systems.Length; i++)
            {
                var system = systems[i];
                system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                system.randomSeed = unchecked((uint)(seed + i * 47)) | 1u;
                budgets[i] = new LayerBudget(system, false, false);
            }
            instance.SetActive(false);
            _mountedEmitters.Add(new Emitter
            {
                Room = room.GridPosition, Instance = instance, Position = socket.position,
                Systems = systems, Budgets = budgets, HazeRenderers = System.Array.Empty<ParticleSystemRenderer>(),
                HazeColors = System.Array.Empty<Color>()
            });
        }

        private void ApplyQuality(EnvironmentVfxQuality quality)
        {
            ApplyLayerQuality(_emitters, quality);
            ApplyLayerQuality(_mountedEmitters, quality);
            _appliedQuality = quality;
        }

        private static void ApplyLayerQuality(List<Emitter> emitters, EnvironmentVfxQuality quality)
        {
            bool low = quality == EnvironmentVfxQuality.Low;
            foreach (var emitter in emitters)
            {
                if (emitter.Instance.activeSelf) Stop(emitter);
                emitter.HazeFade = -1f;
                for (int i = 0; i < emitter.Systems.Length; i++)
                {
                    var system = emitter.Systems[i];
                    var budget = emitter.Budgets[i];
                    // Low keeps glowing motes and a few ash flecks. Soft translucent quads are High only.
                    system.gameObject.SetActive(!low || !budget.Haze);
                    var emission = system.emission;
                    emission.rateOverTimeMultiplier = budget.Rate * (low ? (budget.Ash ? .40f : .75f) : 1f);
                    var main = system.main;
                    main.startSizeXMultiplier = budget.Width * (low ? .8f : 1f);
                    main.startSizeYMultiplier = budget.Height * (low ? .8f : 1f);
                }
            }
        }

        private static void Stop(Emitter emitter)
        {
            foreach (var system in emitter.Systems)
                if (system.gameObject.activeSelf)
                    system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            emitter.Instance.SetActive(false);
        }

        private void UpdateHaze(Emitter emitter, Vector3 observer)
        {
            float distance = Vector3.Distance(observer, emitter.Position);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(HazeStartFade, HazeEndFade, distance));
            if (Mathf.Approximately(fade, emitter.HazeFade)) return;
            emitter.HazeFade = fade;
            for (int i = 0; i < emitter.HazeRenderers.Length; i++)
            {
                var renderer = emitter.HazeRenderers[i];
                renderer.enabled = fade > .035f;
                if (!renderer.enabled) continue;
                var tint = emitter.HazeColors[i];
                tint.a *= fade;
                _properties.SetColor(BaseColor, tint);
                renderer.SetPropertyBlock(_properties);
            }
        }

        private static bool AwayFromDoors(DungeonRoomNode room, Bounds footprint)
        {
            foreach (var neighbor in room.ConnectedNeighbors)
            {
                Vector2Int dir = neighbor - room.GridPosition;
                var offset = new Vector3(dir.x * (room.Size.x * .5f - 2.75f), 0f, dir.y * (room.Size.y * .5f - 2.75f));
                var doorway = new Bounds(room.WorldCenter + offset,
                    dir.x == 0 ? new Vector3(5f, 2f, 5.5f) : new Vector3(5.5f, 2f, 5f));
                if (footprint.Intersects(doorway)) return false;
            }
            return true;
        }

        private void LateUpdate()
        {
#if HELLFIRE_PHASE1_SMOKE
            if (ControlledPlayback) return;
#endif
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + RefreshInterval;
            var camera = PlayerMovement.LocalInstance?.PlayerCamera;
            Refresh(camera != null && camera.isActiveAndEnabled ? camera.transform.position : (Vector3?)null);
        }

        internal void Refresh(Vector3? observer)
        {
            var quality = GameSettings.EnvironmentVfx;
#if HELLFIRE_PHASE1_SMOKE
            quality = QualityOverride ?? quality;
#endif
            if (quality != _appliedQuality) ApplyQuality(quality);
            bool low = quality == EnvironmentVfxQuality.Low;
            int limit = low ? 1 : ActiveLimit;
            float range = low ? 16f : Range;
            bool enabled = quality != EnvironmentVfxQuality.Off;
            RefreshEmitters(_emitters, observer, enabled, low, limit, range);
            RefreshEmitters(_mountedEmitters, observer, enabled, low, limit, low ? 12f : 18f);
        }

        private void RefreshEmitters(List<Emitter> emitters, Vector3? observer, bool enabled, bool low, int limit, float range)
        {
            for (int i = 0; i < ActiveLimit; i++)
            {
                _nearest[i] = null;
                _distances[i] = range * range;
            }

            if (enabled && observer.HasValue)
            {
                foreach (var candidate in emitters)
                {
                    float distance = (observer.Value - candidate.Position).sqrMagnitude;
                    if (candidate.Instance.activeSelf) distance *= .86f; // Hysteresis near the boundary.
                    for (int slot = 0; slot < limit; slot++)
                    {
                        if (distance >= _distances[slot]) continue;
                        for (int shift = limit - 1; shift > slot; shift--)
                        {
                            _nearest[shift] = _nearest[shift - 1];
                            _distances[shift] = _distances[shift - 1];
                        }
                        _nearest[slot] = candidate;
                        _distances[slot] = distance;
                        break;
                    }
                }
            }

            foreach (var emitter in emitters)
            {
                bool active = System.Array.IndexOf(_nearest, emitter) >= 0;
                if (active && !low && emitter.HazeRenderers.Length != 0) UpdateHaze(emitter, observer.Value);
                if (active == emitter.Instance.activeSelf) continue;
                if (active)
                {
                    emitter.Instance.SetActive(true);
                    foreach (var system in emitter.Systems)
                    {
                        if (!system.gameObject.activeSelf) continue;
                        system.Simulate(2.75f, false, true);
                        system.Play(false);
                    }
                }
                else Stop(emitter);
            }
        }
    }
}
