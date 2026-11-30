#if HELLFIRE_PHASE1_SMOKE
using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using Hellfire.Dungeon;
using Hellfire.Player;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;

namespace Hellfire.Vfx
{
    internal static class DungeonVfxSmoke
    {
        public static bool CheckPlacement(DungeonGenerator generator)
        {
            var ambient = generator.EnvironmentVfx;
            if (ambient == null) return false;
            var placements = ambient.Emitters.OrderBy(e => e.Room.x).ThenBy(e => e.Room.y).ToArray();
            if (placements.Length == 0 || placements.Select(e => e.Room).Distinct().Count() != placements.Length) return false;

            foreach (var emitter in placements)
            {
                var room = generator.ActiveGrid.Rooms[emitter.Room];
                var geometry = generator.GeometryRoot.Find($"Room_{room.GridPosition.x}_{room.GridPosition.y}_{room.RoomType}");
                string prefix = emitter.Instance.name == "LavaEmber" ? "Lava" : "Ice";
                if (room.RoomType != DungeonRoomType.Combat || !room.Contains(emitter.Position, 2f) ||
                    !geometry.GetComponentsInChildren<MeshRenderer>().Any(r => r.name == prefix + "_WallTiles") ||
                    emitter.Instance.GetComponentInChildren<Collider>(true) != null ||
                    emitter.Instance.GetComponentInChildren<Unity.Netcode.NetworkObject>(true) != null ||
                    emitter.Systems.Length != 3 || emitter.Systems.Any(system => system.useAutoRandomSeed ||
                       system.GetComponent<ParticleSystemRenderer>().sharedMaterial is not { shader: { isSupported: true } }))
                    return false;
            }

            Debug.Log("[PHASE1] VFX_LAYOUT " + string.Join(";", placements.Select(e => string.Format(CultureInfo.InvariantCulture,
                "{0},{1}:{2}:{3:F3},{4:F3}:{5}", e.Room.x, e.Room.y, e.Instance.name, e.Position.x, e.Position.z, e.Systems[0].randomSeed))));
            return placements.Any(e => e.Instance.name == "FrozenMist") && placements.Any(e => e.Instance.name == "LavaEmber");
        }

        private static readonly EnvironmentVfxQuality[] QualityOrder =
        {
            EnvironmentVfxQuality.Off, EnvironmentVfxQuality.High, EnvironmentVfxQuality.Low,
            EnvironmentVfxQuality.Off, EnvironmentVfxQuality.Low, EnvironmentVfxQuality.High, EnvironmentVfxQuality.Off
        };

        public static IEnumerator CaptureGameplay(DungeonGenerator generator, Camera camera, Func<string, IEnumerator> capture, bool solo)
        {
            var ambient = generator.EnvironmentVfx;
            var view = camera.transform;
            Vector3 originalPosition = view.localPosition;
            Quaternion originalRotation = view.localRotation;
            var cameraData = camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            Debug.Log($"[PHASE1] VFX_PROFILE {Screen.width}x{Screen.height} {SystemInfo.graphicsDeviceName}/{SystemInfo.graphicsDeviceType} " +
                $"players={(solo ? 1 : 2)} postProcessing={cameraData != null && cameraData.renderPostProcessing} default={GameSettings.DefaultEnvironmentVfx}");
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            ambient.ControlledPlayback = true;
            try
            {
                foreach (string id in new[] { "LavaEmber", "FrozenMist" })
                {
                    var emitter = ambient.Emitters.First(e => e.Instance.name == id);
                    var room = generator.ActiveGrid.Rooms[emitter.Room];
                    Vector3 inward = room.WorldCenter - emitter.Position;
                    Vector3 across = new Vector3(Mathf.Sign(inward.x), 0f, Mathf.Sign(inward.z)).normalized;
                    Vector3 position = emitter.Position + across * 5f + Vector3.up * 1.65f;
                    view.SetPositionAndRotation(position, Quaternion.LookRotation(emitter.Position + Vector3.up * .92f - position));

                    foreach (var quality in new[] { EnvironmentVfxQuality.Off, EnvironmentVfxQuality.Low, EnvironmentVfxQuality.High })
                    {
                        Apply(ambient, position, quality);
                        int active = ambient.Emitters.Count(e => e.Instance.activeSelf);
                        int particles = CountParticles(ambient);
                        bool hasHaze = ambient.Emitters.Any(e => e.Instance.activeSelf && e.HazeRenderers.Any(r => r.enabled && r.gameObject.activeInHierarchy));
                        if (quality == EnvironmentVfxQuality.Off ? active != 0 || particles != 0 :
                            !emitter.Instance.activeSelf || particles == 0 || (quality == EnvironmentVfxQuality.High ? !hasHaze : hasHaze || active != 1))
                            throw new InvalidOperationException($"VFX {id} {quality} failed: {active} clusters, {particles} particles, haze={hasHaze}");
                        Debug.Log($"[PHASE1] VFX_QUALITY {id} {quality} clusters={active} particles={particles} haze={hasHaze}");
                        yield return new WaitForSecondsRealtime(.35f);
                        yield return capture($"{id}-{quality}");
                        if (!solo) continue;
                        if (quality == EnvironmentVfxQuality.Off) continue;
                        for (int frame = 0; frame < 8; frame++)
                        {
                            yield return capture($"{id}-{quality}-Motion-{frame:00}");
                            yield return new WaitForSecondsRealtime(.18f);
                        }
                    }

                    if (solo)
                        yield return MeasureLayers(ambient, emitter, position);
                    for (int block = 0; block < QualityOrder.Length; block++)
                    {
                        var quality = QualityOrder[block];
                        Apply(ambient, position, quality);
                        yield return Measure("quality", id, quality.ToString(), block, 64, () => CountParticles(ambient));
                    }
                }
            }
            finally
            {
                view.SetLocalPositionAndRotation(originalPosition, originalRotation);
                ambient.QualityOverride = null;
                ambient.ControlledPlayback = false;
                ambient.Refresh(view.position);
            }
        }

        private static void Apply(DungeonEnvironmentVfx ambient, Vector3 position, EnvironmentVfxQuality quality)
        {
            ambient.Refresh(null);
            ambient.QualityOverride = quality;
            ambient.Refresh(position);
        }

        private static IEnumerator MeasureLayers(DungeonEnvironmentVfx ambient, DungeonEnvironmentVfx.Emitter emitter, Vector3 position)
        {
            Apply(ambient, position, EnvironmentVfxQuality.High);
            var renderers = ambient.Emitters.Where(e => e.Instance.activeSelf)
                .SelectMany(e => e.Systems).Select(system => system.GetComponent<ParticleSystemRenderer>()).ToArray();
            var enabled = renderers.Select(r => r.enabled).ToArray();
            // Use the same particle positions and camera for all groups; only the target renderer changes.
            foreach (var e in ambient.Emitters.Where(e => e.Instance.activeSelf))
                foreach (var system in e.Systems)
                {
                    system.Simulate(4f, false, true);
                    system.Pause(false);
                }

            try
            {
                foreach (var renderer in renderers) renderer.enabled = false;
                string[] layers = emitter.Instance.name == "LavaEmber" ?
                    new[] { "LavaEmber", "LavaAsh", "LavaHaze" } : new[] { "FrozenMist", "IceWisps", "IceDust" };
                for (int step = 0; step < layers.Length * 2; step++)
                {
                    int layer = step < layers.Length ? step : layers.Length * 2 - 1 - step;
                    var system = emitter.Systems[layer];
                    var renderer = system.GetComponent<ParticleSystemRenderer>();
                    bool reverse = step >= layers.Length;
                    renderer.enabled = reverse;
                    yield return Measure("layer", layers[layer], reverse ? "On" : "Off", step, 40,
                        () => renderer.enabled ? system.particleCount : 0);
                    renderer.enabled = !reverse;
                    yield return Measure("layer", layers[layer], reverse ? "Off" : "On", step, 40,
                        () => renderer.enabled ? system.particleCount : 0);
                    renderer.enabled = false;
                }
            }
            finally
            {
                for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = enabled[i];
                Apply(ambient, position, EnvironmentVfxQuality.High);
            }
        }

        private static int CountParticles(DungeonEnvironmentVfx ambient)
        {
            int particles = 0;
            foreach (var emitter in ambient.Emitters)
                if (emitter.Instance.activeSelf)
                    foreach (var system in emitter.Systems)
                        if (system.gameObject.activeSelf) particles += system.particleCount;
            return particles;
        }

        private static IEnumerator Measure(string kind, string view, string mode, int block, int frames, Func<int> countParticles)
        {
            yield return new WaitForSecondsRealtime(.45f);
            var wait = new WaitForEndOfFrame();
            var cpu = new double[frames];
            var gpu = new double[frames];
            var gc = new double[frames];
            var draws = new double[frames];
            var samples = new FrameTiming[1];
            using var gcRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            using var drawRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            int valid = 0, particles = 0;
            for (int i = 0; i < frames; i++)
            {
                FrameTimingManager.CaptureFrameTimings();
                yield return wait;
                if (FrameTimingManager.GetLatestTimings(1, samples) > 0 && samples[0].gpuFrameTime > 0)
                {
                    cpu[valid] = samples[0].cpuMainThreadFrameTime;
                    gpu[valid++] = samples[0].gpuFrameTime;
                }
                gc[i] = gcRecorder.Valid ? gcRecorder.LastValue : -1;
                draws[i] = drawRecorder.Valid ? drawRecorder.LastValue : -1;
                particles += countParticles();
            }

            Array.Sort(cpu, 0, valid);
            Array.Sort(gpu, 0, valid);
            Array.Sort(gc);
            Array.Sort(draws);
            int usable = valid >= frames * .95 ? valid : 0;
            Debug.Log($"[PHASE1] VFX_PERF kind={kind} view={view} mode={mode} block={block} frames={frames} timings={valid} " +
                $"gpu_p50={Percentile(gpu, .50f, usable)} gpu_p95={Percentile(gpu, .95f, usable)} " +
                $"cpu_p50={Percentile(cpu, .50f, usable)} cpu_p95={Percentile(cpu, .95f, usable)} " +
                $"gc={Percentile(gc, .50f, gcRecorder.Valid ? frames : 0)} draws={Percentile(draws, .50f, drawRecorder.Valid ? frames : 0)} " +
                $"particles={((double)particles / frames).ToString("F1", CultureInfo.InvariantCulture)}");
        }

        private static string Percentile(double[] sorted, float fraction, int count) =>
            count > 0 ? sorted[Mathf.CeilToInt(count * fraction) - 1].ToString("F2", CultureInfo.InvariantCulture) : "unavailable";
    }
}
#endif
