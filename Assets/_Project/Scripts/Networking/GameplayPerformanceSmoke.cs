#if HELLFIRE_PHASE1_SMOKE
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using Hellfire.Dungeon;
using Unity.Netcode;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.Universal;

namespace Hellfire.Networking
{
    // Opt-in Development Player capture. No disk writes or managed sample allocation during gameplay.
    internal sealed class GameplayPerformanceSmoke : MonoBehaviour
    {
        private const int Capacity = 72000;
        private struct Sample
        {
            public int Frame, Region;
            public ulong TimingTimestamp;
            public double Wall, Cpu, Main, Render, Gpu, MainPresentWait;
            public float X, Z;
        }

        private readonly string[] _names = { "GC Allocated In Frame", "Total Used Memory", "Draw Calls Count",
            "SetPass Calls Count", "Hellfire.Dungeon.Generate", "Hellfire.NavMesh.Submit",
            "Physics.Simulate", "Canvas.BuildBatch", "Animator.Update", "PreLateUpdate.AIUpdatePostScript",
            "NetworkEarlyUpdate", "ParticleSystem.Update", "Camera.Render", "GC.Collect", "Hellfire.Enemy.Spawn",
            "Shader.CreateGPUProgram", "Shader.Parse", "RenderPipelineManager.DoRenderLoop_Internal",
            "Gfx.WaitForPresentOnGfxThread", "Gfx.PresentFrame", "LoadSceneOperation", "Loading.UpdatePreloading",
            "Hellfire.Enemy.Instantiate", "Hellfire.Enemy.NetworkSpawn", "Animators Count", "Animation.Update",
            "AnimatorController.Update", "UpdateAllSkinnedMeshes", "SkinnedMeshRenderer.UpdateSkinning",
            "PreLateUpdate.DirectorUpdateAnimationBegin", "PreLateUpdate.DirectorUpdateAnimationEnd",
            "Active Dynamic Bodies", "Active Kinematic Bodies", "Static Colliders", "Rigidbodies", "Contacts",
            "Trigger Overlaps", "Physics Queries", "Broadphase Adds", "Broadphase Removes" };
        private readonly ProfilerCategory[] _categories = { ProfilerCategory.Memory, ProfilerCategory.Memory,
            ProfilerCategory.Render, ProfilerCategory.Render, ProfilerCategory.Scripts, ProfilerCategory.Scripts,
            ProfilerCategory.Physics, ProfilerCategory.Render, ProfilerCategory.Animation, ProfilerCategory.Scripts,
            ProfilerCategory.Scripts, ProfilerCategory.Particles, ProfilerCategory.Render, ProfilerCategory.Memory, ProfilerCategory.Scripts,
            ProfilerCategory.Render, ProfilerCategory.Render, ProfilerCategory.Render, ProfilerCategory.Render, ProfilerCategory.Render,
            ProfilerCategory.Loading, ProfilerCategory.Loading, ProfilerCategory.Scripts, ProfilerCategory.Scripts,
            ProfilerCategory.Animation, ProfilerCategory.Animation, ProfilerCategory.Animation, ProfilerCategory.Render,
            ProfilerCategory.Render, ProfilerCategory.Scripts, ProfilerCategory.Scripts,
            ProfilerCategory.Physics, ProfilerCategory.Physics, ProfilerCategory.Physics, ProfilerCategory.Physics,
            ProfilerCategory.Physics, ProfilerCategory.Physics, ProfilerCategory.Physics, ProfilerCategory.Physics, ProfilerCategory.Physics };
        private readonly Sample[] _samples = new Sample[Capacity];
        private readonly FrameTiming[] _timing = new FrameTiming[1];
        private string _output;
        private string _phase;
        private readonly System.Collections.Generic.List<string> _regions = new();
        private ProfilerRecorder[] _counters;
        private long[,] _values;
        private int _count;
        private ulong _lastTiming;
        private float _experimentalScale;
        private bool _measureRenderPasses;
        private int _droppedSamples;
        private GraphicsStateCollection _graphicsStates;
        private string _traceOutput;
        private GameplayFrameProbe _loopProbe;

        public static GameplayPerformanceSmoke Start(GameObject root, string output)
        {
            var probe = root.AddComponent<GameplayPerformanceSmoke>();
            probe._output = output;
            string quality = Environment.GetEnvironmentVariable("HELLFIRE_QA_QUALITY");
            if (!string.IsNullOrEmpty(quality))
            {
                int preset = Array.IndexOf(QualitySettings.names, quality);
                if (preset >= 0) QualitySettings.SetQualityLevel(preset);
                Hellfire.Player.GameSettings.ApplyPlatformRenderScale();
                Debug.Log($"[PHASE1] PERFORMANCE_QUALITY requested={quality} active={QualitySettings.names[QualitySettings.GetQualityLevel()]}");
            }
            if (Environment.GetEnvironmentVariable("HELLFIRE_QA_TRACE_PSO") == "1")
            {
                probe._graphicsStates = new GraphicsStateCollection();
                if (probe._graphicsStates.BeginTrace())
                    probe._traceOutput = Path.ChangeExtension(output, ".graphicsstate");
                Debug.Log($"[PHASE1] PSO_TRACE started={probe._traceOutput != null} api={SystemInfo.graphicsDeviceType}");
            }
            if (int.TryParse(Environment.GetEnvironmentVariable("HELLFIRE_QA_FRAME_CAP"), out int cap) && cap > 0)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = cap;
            }
            float.TryParse(Environment.GetEnvironmentVariable("HELLFIRE_QA_RENDER_SCALE"), NumberStyles.Float,
                CultureInfo.InvariantCulture, out probe._experimentalScale);
            probe._measureRenderPasses = Environment.GetEnvironmentVariable("HELLFIRE_QA_RENDER_PASSES") == "1";
            probe._counters = new ProfilerRecorder[probe._names.Length];
            probe._values = new long[Capacity, probe._names.Length];
            var handles = new System.Collections.Generic.List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            for (int i = 0; i < probe._names.Length; i++)
            {
                var category = probe._categories[i];
                foreach (var handle in handles)
                {
                    var info = ProfilerRecorderHandle.GetDescription(handle);
                    if (info.Name != probe._names[i]) continue;
                    category = info.Category;
                    break;
                }
                probe._counters[i] = ProfilerRecorder.StartNew(category, probe._names[i], 1);
            }
            if (Environment.GetEnvironmentVariable("HF_RECOVERY_FRAME_PROBE") == "1")
                probe._loopProbe = new GameplayFrameProbe(output, allowClockControl: true);
            return probe;
        }

        public IEnumerator WarmPipelineStates()
        {
            string file = Environment.GetEnvironmentVariable("HELLFIRE_QA_WARM_PSO");
            if (string.IsNullOrEmpty(file)) yield break;
            var states = new GraphicsStateCollection();
            string quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
            if (!states.LoadFromFile(file) || states.graphicsDeviceType != SystemInfo.graphicsDeviceType ||
                states.runtimePlatform != Application.platform || states.qualityLevelName != quality)
            {
                Debug.LogError($"[PHASE1] PSO_WARMUP cannot use collection for {Application.platform}/{SystemInfo.graphicsDeviceType}/{quality}");
                Destroy(states);
                yield break;
            }

            double start = Time.realtimeSinceStartupAsDouble;
            int stateCount = states.totalGraphicsStateCount;
            while (!states.isWarmedUp)
            {
                var step = states.WarmUpProgressively(8);
                while (!step.IsCompleted) yield return null;
                step.Complete();
                if (Time.realtimeSinceStartupAsDouble - start > 45) break;
                yield return null;
            }
            Debug.Log($"[PHASE1] PSO_WARMUP completed={states.completedWarmupCount}/{stateCount} seconds={Time.realtimeSinceStartupAsDouble - start:F2} ready={states.isWarmedUp}");
            Destroy(states);
        }

        private void LateUpdate()
        {
            if (_output == null) return;
            if (_count == Capacity) { _droppedSamples++; return; }
            var player = NetworkManager.Singleton?.LocalClient?.PlayerObject;
            var point = player == null ? Vector3.zero : player.transform.position;
            string region = _phase ?? Classify(point);
            int regionId = _regions.IndexOf(region);
            if (regionId < 0) { regionId = _regions.Count; _regions.Add(region); }
            ref var sample = ref _samples[_count];
            sample = new Sample { Frame = Time.frameCount, Region = regionId, Wall = Time.unscaledDeltaTime * 1000.0,
                Cpu = -1, Main = -1, Render = -1, Gpu = -1, MainPresentWait = -1, X = point.x, Z = point.z };
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timing) != 0 && _timing[0].frameStartTimestamp != _lastTiming)
            {
                var timing = _timing[0];
                _lastTiming = timing.frameStartTimestamp;
                sample.TimingTimestamp = timing.frameStartTimestamp;
                sample.Cpu = timing.cpuFrameTime;
                sample.Main = timing.cpuMainThreadFrameTime;
                sample.Render = timing.cpuRenderThreadFrameTime;
                sample.Gpu = timing.gpuFrameTime > 0 ? timing.gpuFrameTime : -1;
                sample.MainPresentWait = timing.cpuMainThreadPresentWaitTime;
            }
            for (int i = 0; i < _counters.Length; i++)
                _values[_count, i] = _counters[i].Valid ? _counters[i].LastValue : -1;
            _count++;
        }

        private static string Classify(Vector3 point)
        {
            var scene = SceneManager.GetActiveScene().name;
            if (scene != "Gameplay") return scene;
            var dungeon = DungeonManager.Instance;
            var generator = dungeon?.Generator;
            var grid = generator?.ActiveGrid;
            if (dungeon != null && dungeon.ShaderWarmupPercent >= 0) return "ShaderWarmup";
            if (grid == null || !dungeon.IsDungeonReady) return "DungeonLoad";
            foreach (var room in grid.Rooms.Values)
            {
                if (!room.Contains(point)) continue;
                return room.RoomType switch
                {
                    DungeonRoomType.Combat => generator.QaBiome(room) == "Lava" ? "LavaCombat" : "IceCombat",
                    DungeonRoomType.Boss => "Boss",
                    DungeonRoomType.Treasure => "Loot",
                    _ => "DungeonOther"
                };
            }
            return "RoomTransition";
        }

        public IEnumerator SampleViews(DungeonGenerator generator, Camera camera)
        {
            var grid = generator.ActiveGrid;
            var view = camera.transform;
            var position = view.localPosition;
            var rotation = view.localRotation;
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float originalScale = pipeline == null ? 1f : pipeline.renderScale;
            var cameraData = camera.GetUniversalAdditionalCameraData();
            var ao = _measureRenderPasses ? FindAmbientOcclusion(pipeline) : null;
            bool aoEnabled = ao != null && ao.isActive;
            bool shadows = cameraData.renderShadows;
            bool post = cameraData.renderPostProcessing;
            try
            {
                foreach (string biome in new[] { "Lava", "Ice" })
                {
                    var room = grid.Rooms.Values.FirstOrDefault(candidate => candidate.RoomType == DungeonRoomType.Combat &&
                        generator.QaBiome(candidate) == biome);
                    if (view == null) yield break;
                    if (room == null) continue;
                    Vector2Int direction = room.ConnectedNeighbors[0] - room.GridPosition;
                    var forward = new Vector3(direction.x, 0, direction.y);
                    view.SetPositionAndRotation(room.WorldCenter - forward * 3f + Vector3.up * 1.65f,
                        Quaternion.LookRotation(forward + Vector3.down * .06f));
                    yield return Measure(biome + "CombatView");
                    if (pipeline != null && _experimentalScale >= .5f && _experimentalScale < originalScale)
                    {
                        pipeline.renderScale = _experimentalScale;
                        yield return Measure(biome + "CombatViewScale");
                        pipeline.renderScale = originalScale;
                        yield return Measure(biome + "CombatViewRepeat");
                    }

                    if (_measureRenderPasses)
                    {
                        if (aoEnabled)
                        {
                            ao.SetActive(false);
                            yield return Measure(biome + "WithoutSSAO");
                            ao.SetActive(true);
                        }
                        if (shadows)
                        {
                            cameraData.renderShadows = false;
                            yield return Measure(biome + "WithoutShadows");
                            cameraData.renderShadows = true;
                        }
                        if (post)
                        {
                            cameraData.renderPostProcessing = false;
                            yield return Measure(biome + "WithoutPost");
                            cameraData.renderPostProcessing = true;
                        }
                        yield return Measure(biome + "RenderPassesRestored");
                    }

                    var corridor = grid.Corridors.FirstOrDefault(edge => generator.QaBiome(CorridorSource(grid, edge)) == biome);
                    if (view == null) yield break;
                    if (corridor == null) continue;
                    var a = grid.Rooms[corridor.RoomA];
                    var b = grid.Rooms[corridor.RoomB];
                    Vector3 along = (b.WorldCenter - a.WorldCenter).normalized;
                    float aRadius = (along.x == 0 ? a.Size.y : a.Size.x) * .5f;
                    float bRadius = (along.x == 0 ? b.Size.y : b.Size.x) * .5f;
                    var midpoint = (a.WorldCenter + along * aRadius + b.WorldCenter - along * bRadius) * .5f;
                    view.SetPositionAndRotation(midpoint + Vector3.up * 1.65f, Quaternion.LookRotation(along));
                    yield return Measure(biome + "CorridorView");
                }
                if (view == null) yield break;
                var boss = grid.BossRoom;
                Vector2Int exit = boss.ConnectedNeighbors[0] - boss.GridPosition;
                var facing = new Vector3(exit.x, 0, exit.y);
                view.SetPositionAndRotation(boss.WorldCenter + facing * 5f + Vector3.up * 1.65f, Quaternion.LookRotation(-facing));
                yield return Measure("BossView");
            }
            finally
            {
                if (pipeline != null && pipeline.renderScale != originalScale)
                    pipeline.renderScale = originalScale;
                if (ao != null) ao.SetActive(aoEnabled);
                if (cameraData != null)
                {
                    cameraData.renderShadows = shadows;
                    cameraData.renderPostProcessing = post;
                }
                if (view != null) view.SetLocalPositionAndRotation(position, rotation);
                _phase = null;
            }
        }

        private static ScriptableRendererFeature FindAmbientOcclusion(UniversalRenderPipelineAsset pipeline)
        {
            if (pipeline == null) return null;
            foreach (var data in pipeline.rendererDataList)
            {
                if (data == null) continue;
                foreach (var feature in data.rendererFeatures)
                    if (feature != null && feature.GetType().Name == "ScreenSpaceAmbientOcclusion")
                        return feature;
            }
            return null;
        }

        private static DungeonRoomNode CorridorSource(DungeonGrid grid, DungeonCorridorEdge corridor)
        {
            var a = grid.Rooms[corridor.RoomA];
            var b = grid.Rooms[corridor.RoomB];
            return a.DistanceFromSpawn <= b.DistanceFromSpawn ? a : b;
        }

        internal IEnumerator Measure(string view)
        {
            _phase = "ViewWarmup";
            yield return new WaitForSecondsRealtime(2f);
            _phase = view;
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Debug.Log($"[PHASE1] PERFORMANCE_VIEW {view} {Screen.width}x{Screen.height} scale={pipeline?.renderScale:F2}");
            yield return new WaitForSecondsRealtime(6f);
        }

        private void OnApplicationQuit()
        {
            if (string.IsNullOrEmpty(_output)) return;
            _loopProbe?.Dispose();
            _loopProbe = null;
            if (_traceOutput != null)
            {
                _graphicsStates.EndTrace();
                bool saved = _graphicsStates.SaveToFile(_traceOutput);
                Debug.Log($"[PHASE1] PSO_TRACE saved={saved} states={_graphicsStates.totalGraphicsStateCount}");
            }
            if (_droppedSamples > 0)
                Debug.LogWarning($"[PHASE1] Performance capture reached capacity, dropped {_droppedSamples} frames.");
            using var writer = new StreamWriter(_output);
            writer.WriteLine("Frame,Area,WallMs,CpuMs,MainMs,RenderMs,GpuMs,X,Z,TimingTimestamp,MainPresentWaitMs," + string.Join(",", _names));
            for (int n = 0; n < _count; n++)
            {
                var row = _samples[n];
                writer.Write(FormattableString.Invariant($"{row.Frame},{_regions[row.Region]},{row.Wall:F3},{row.Cpu:F3},{row.Main:F3},{row.Render:F3},{row.Gpu:F3},{row.X:F2},{row.Z:F2},{row.TimingTimestamp},{row.MainPresentWait:F3}"));
                for (int i = 0; i < _names.Length; i++)
                {
                    writer.Write(',');
                    writer.Write(_values[n, i].ToString(CultureInfo.InvariantCulture));
                }
                writer.WriteLine();
            }
        }

        private void OnDestroy()
        {
            if (_graphicsStates != null) Destroy(_graphicsStates);
            if (_counters == null) return;
            foreach (var counter in _counters) counter.Dispose();
        }
    }
}
#endif
