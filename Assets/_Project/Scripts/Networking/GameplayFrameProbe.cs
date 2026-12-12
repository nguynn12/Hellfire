#if DEVELOPMENT_BUILD || HELLFIRE_PHASE1_SMOKE
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Hellfire.AI;
using Hellfire.Items;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.SceneManagement;

namespace Hellfire.Networking
{
    // Opt-in Development Player capture. Samples stay in memory until the player quits.
    internal sealed class GameplayFrameProbe : IDisposable
    {
        private const int Capacity = 72000;
        private const int PhysicsSlots = 24;
        private static readonly double MillisecondsPerTick = 1000.0 / Stopwatch.Frequency;
        private struct Frame
        {
            public Scene Scene;
            public int Id, StartId, Fixed, Physics, Ticks, ServerTick, Packets, PacketBytes, Spawn, Despawn;
            public int EnemySpawn, EnemyDespawn, LootSpawn, LootDespawn, Deaths, Deferred;
            public double FixedDelta, MaximumDelta;
            public long Start, NextStart, End, ThreadStart, ThreadEnd, ThreadNextStart;
            public long NetworkEarly, NetworkPre, Update, PreLate, PostLate, Wait;
        }

        private struct Roster
        {
            internal bool Enemy, Loot, Dead;
        }

        private sealed class BeforeEarly { }
        private sealed class AfterEarly { }
        private sealed class BeforeFixed { }
        private sealed class BeforePhysics { }
        private sealed class AfterPhysics { }
        private sealed class BeforePreUpdate { }
        private sealed class AfterPreUpdate { }
        private sealed class BeforePresent { }
        private sealed class AfterPresent { }
        private sealed class BeforeUpdate { }
        private sealed class AfterUpdate { }
        private sealed class BeforePreLate { }
        private sealed class AfterPreLate { }
        private sealed class BeforePostLate { }
        private sealed class AfterLate { }

#if UNITY_STANDALONE_OSX
        [DllImport("/usr/lib/libSystem.B.dylib")]
        private static extern ulong clock_gettime_nsec_np(int clockId);
#endif

        private readonly Frame[] _frames = new Frame[Capacity + 1];
        private readonly float[,] _steps = new float[Capacity, PhysicsSlots];
        private readonly float[,] _stepCpu = new float[Capacity, PhysicsSlots];
        private readonly string _output;
        private readonly Dictionary<Scene, string> _scenes = new();
        private Dictionary<ulong, Roster> _previous = new(128);
        private Dictionary<ulong, Roster> _current = new(128);
        private readonly PlayerLoopSystem _original;
        private int _index = -1;
        private long _phaseStart, _physicsStart, _physicsCpuStart, _presentStart;
        private NetworkTransport _transport;
        private NetworkTickSystem _networkTicks;
        private bool _sampleCurrent;
        private int _stressFrame;
        private bool _injectRequested;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartFromCommandLine()
        {
#if HELLFIRE_PHASE1_SMOKE
            if (Environment.GetEnvironmentVariable("HF_RECOVERY_FRAME_PROBE") == "1") return;
#endif
            string[] args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "-hfFrameTrace");
            if (option < 0 || option + 1 >= args.Length || args[option + 1].StartsWith("-", StringComparison.Ordinal))
                return;
            try
            {
                string output = Path.GetFullPath(args[option + 1]);
                string trace = Path.ChangeExtension(output, ".loop.csv");
                if (File.Exists(trace))
                {
                    UnityEngine.Debug.LogWarning($"[FRAME_PROBE] Choose a new trace path. File exists: {trace}");
                    return;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(trace));
                var probe = new GameplayFrameProbe(output);
                Application.quitting += probe.Dispose;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                UnityEngine.Debug.LogWarning($"[FRAME_PROBE] Cannot open trace path: {ex.Message}");
            }
        }

        internal GameplayFrameProbe(string output, bool allowClockControl = false)
        {
            _output = Path.ChangeExtension(output, ".loop.csv");
            _injectRequested = allowClockControl && Environment.GetEnvironmentVariable("HF_RECOVERY_CLOCK_CONTROL") == "1";
            _original = PlayerLoop.GetCurrentPlayerLoop();
            var loop = _original;
            bool hooked = Wrap(ref loop, typeof(UnityEngine.PlayerLoop.EarlyUpdate), typeof(BeforeEarly), Begin, typeof(AfterEarly), EndEarly, true) &
                Wrap(ref loop, typeof(UnityEngine.PlayerLoop.FixedUpdate), typeof(BeforeFixed), FixedStep, null, null, true) &
                Wrap(ref loop, typeof(UnityEngine.PlayerLoop.FixedUpdate.PhysicsFixedUpdate), typeof(BeforePhysics), BeginPhysics, typeof(AfterPhysics), EndPhysics) &
                Wrap(ref loop, typeof(UnityEngine.PlayerLoop.PreUpdate), typeof(BeforePreUpdate), StartPhase, typeof(AfterPreUpdate), EndPreUpdate, true) &
                Wrap(ref loop, typeof(UnityEngine.PlayerLoop.Update), typeof(BeforeUpdate), StartPhase, typeof(AfterUpdate), EndUpdate, true) &
                Wrap(ref loop, typeof(UnityEngine.PlayerLoop.PreLateUpdate), typeof(BeforePreLate), StartPhase, typeof(AfterPreLate), EndPreLate, true) &
                Wrap(ref loop, typeof(UnityEngine.PlayerLoop.PostLateUpdate.PresentAfterDraw), typeof(BeforePresent), BeforeSwap, typeof(AfterPresent), AfterSwap) &
                Wrap(ref loop, typeof(UnityEngine.PlayerLoop.PostLateUpdate), typeof(BeforePostLate), StartPhase, typeof(AfterLate), End, true);
            if (!hooked) UnityEngine.Debug.LogWarning("[FRAME_PROBE] PlayerLoop layout missing at least one requested marker.");
            Application.logMessageReceived += CountDeferred;
            PlayerLoop.SetPlayerLoop(loop);
            UnityEngine.Debug.Log($"[FRAME_PROBE] loop={hooked} stopwatchHz={Stopwatch.Frequency} " +
                $"frameTimingCpuHz={FrameTimingManager.GetCpuTimerFrequency()} fixed={Time.fixedDeltaTime:F4} max={Time.maximumDeltaTime:F4}");
        }

        private static long ThreadTime()
        {
#if UNITY_STANDALONE_OSX
            return (long)clock_gettime_nsec_np(16); // Darwin CLOCK_THREAD_CPUTIME_ID
#else
            return -1;
#endif
        }

        private static bool Wrap(ref PlayerLoopSystem system, Type target, Type beforeType, PlayerLoopSystem.UpdateFunction before,
            Type afterType, PlayerLoopSystem.UpdateFunction after, bool inside = false)
        {
            var children = system.subSystemList;
            if (children == null) return false;
            if (inside && system.type == target)
            {
                var list = new List<PlayerLoopSystem>(children.Length + 2);
                if (before != null) list.Add(new PlayerLoopSystem { type = beforeType, updateDelegate = before });
                list.AddRange(children);
                if (after != null) list.Add(new PlayerLoopSystem { type = afterType, updateDelegate = after });
                system.subSystemList = list.ToArray();
                return true;
            }
            for (int i = 0; i < children.Length; i++)
            {
                if (!inside && children[i].type == target)
                {
                    var list = new List<PlayerLoopSystem>(children);
                    if (after != null) list.Insert(i + 1, new PlayerLoopSystem { type = afterType, updateDelegate = after });
                    if (before != null) list.Insert(i, new PlayerLoopSystem { type = beforeType, updateDelegate = before });
                    system.subSystemList = list.ToArray();
                    return true;
                }
                var child = children[i];
                if (!Wrap(ref child, target, beforeType, before, afterType, after, inside)) continue;
                var copy = (PlayerLoopSystem[])children.Clone();
                copy[i] = child;
                system.subSystemList = copy;
                return true;
            }
            return false;
        }

        private void Begin()
        {
            var now = Stopwatch.GetTimestamp();
            var cpu = ThreadTime();
            if (_index >= 0 && _index < Capacity)
            {
                _frames[_index].NextStart = now;
                _frames[_index].ThreadNextStart = cpu;
            }
            if (_index < Capacity) _index++;
            _sampleCurrent = _index < Capacity;
            if (!_sampleCurrent) return;
            ref var f = ref _frames[_index];
            f.Start = now;
            f.ThreadStart = cpu;
            f.StartId = Time.frameCount;
            f.FixedDelta = Time.fixedDeltaTime;
            f.MaximumDelta = Time.maximumDeltaTime;
            _phaseStart = now;
        }

        private void EndEarly() { if (_sampleCurrent) _frames[_index].NetworkEarly = Stopwatch.GetTimestamp() - _phaseStart; }
        private void FixedStep() { if (_sampleCurrent) _frames[_index].Fixed++; }
        private void BeginPhysics() { _physicsStart = Stopwatch.GetTimestamp(); _physicsCpuStart = ThreadTime(); }
        private void EndPhysics()
        {
            if (!_sampleCurrent) return;
            var now = Stopwatch.GetTimestamp();
            ref var f = ref _frames[_index];
            int index = f.Physics++;
            if (index >= PhysicsSlots) return;
            _steps[_index, index] = (float)((now - _physicsStart) * MillisecondsPerTick);
            _stepCpu[_index, index] = (float)CpuMilliseconds(_physicsCpuStart, ThreadTime());
        }

        private void StartPhase() => _phaseStart = Stopwatch.GetTimestamp();
        private void EndPreUpdate() { if (_sampleCurrent) _frames[_index].NetworkPre = Stopwatch.GetTimestamp() - _phaseStart; }
        private void EndUpdate() { if (_sampleCurrent) _frames[_index].Update = Stopwatch.GetTimestamp() - _phaseStart; }
        private void EndPreLate() { if (_sampleCurrent) _frames[_index].PreLate = Stopwatch.GetTimestamp() - _phaseStart; }
        private void BeforeSwap() => _presentStart = Stopwatch.GetTimestamp();
        private void AfterSwap() { if (_sampleCurrent) _frames[_index].Wait = Stopwatch.GetTimestamp() - _presentStart; }

        private void End()
        {
            if (!_sampleCurrent) return;
            ref var f = ref _frames[_index];
            f.PostLate = Stopwatch.GetTimestamp() - _phaseStart;
            f.Id = Time.frameCount;
            var scene = SceneManager.GetActiveScene();
            f.Scene = scene;
            if (!_scenes.ContainsKey(f.Scene)) _scenes.Add(f.Scene, scene.name);
            var nm = NetworkManager.Singleton;
            var transport = nm != null ? nm.NetworkConfig.NetworkTransport : null;
            var tick = nm != null ? nm.NetworkTickSystem : null;
            if (_transport != transport)
            {
                if (_transport != null) _transport.OnTransportEvent -= CountData;
                _transport = transport;
                if (_transport != null) _transport.OnTransportEvent += CountData;
            }
            if (_networkTicks != tick)
            {
                if (_networkTicks != null) _networkTicks.Tick -= CountTick;
                _networkTicks = tick;
                if (_networkTicks != null) _networkTicks.Tick += CountTick;
            }
            f.ServerTick = nm != null ? nm.ServerTime.Tick : -1;
            if (nm != null && nm.SpawnManager != null)
            {
                foreach (var entry in nm.SpawnManager.SpawnedObjects)
                {
                    if (entry.Value == null) continue;
                    bool has = _previous.TryGetValue(entry.Key, out var status);
                    if (!has)
                    {
                        status.Enemy = entry.Value.TryGetComponent<EnemyStateMachine>(out _);
                        status.Loot = entry.Value.TryGetComponent<ItemPickup>(out _);
                        f.Spawn++;
                        if (status.Enemy) f.EnemySpawn++;
                        if (status.Loot) f.LootSpawn++;
                    }
                    if (status.Enemy && !status.Dead && entry.Value.TryGetComponent<Hellfire.Combat.Health>(out var health) && health.IsDead.Value)
                    {
                        f.Deaths++;
                        status.Dead = true;
                    }
                    _current.Add(entry.Key, status);
                }
            }
            foreach (var entry in _previous)
            {
                if (_current.ContainsKey(entry.Key)) continue;
                f.Despawn++;
                if (entry.Value.Enemy) f.EnemyDespawn++;
                if (entry.Value.Loot) f.LootDespawn++;
            }
            (_previous, _current) = (_current, _previous);
            _current.Clear();
            if (_injectRequested && nm != null && nm.IsHost && scene.name == "Gameplay" &&
                GameManager.Instance?.CurrentState.Value == GameState.Playing)
            {
                if (++_stressFrame == 150)
                {
                    _injectRequested = false;
                    UnityEngine.Debug.Log($"[FRAME_PROBE] control sleep 240ms at frame {f.Id}");
                    System.Threading.Thread.Sleep(240);
                }
            }
            f.End = Stopwatch.GetTimestamp();
            f.ThreadEnd = ThreadTime();
        }

        private void CountTick() { if (_sampleCurrent) _frames[_index].Ticks++; }
        private void CountData(NetworkEvent action, ulong _, ArraySegment<byte> bytes, float receiveTime)
        {
            if (!_sampleCurrent || action != NetworkEvent.Data) return;
            _frames[_index].Packets++;
            _frames[_index].PacketBytes += bytes.Count;
        }

        private void CountDeferred(string condition, string stack, LogType logType)
        {
            if (_sampleCurrent && condition.Contains("Deferred OnSpawn", StringComparison.Ordinal))
                _frames[_index].Deferred++;
        }

        private static double CpuMilliseconds(long a, long b) => a < 0 || b < a ? -1 : (b - a) / 1_000_000.0;

        public void Dispose()
        {
            Application.logMessageReceived -= CountDeferred;
            if (_transport != null) _transport.OnTransportEvent -= CountData;
            if (_networkTicks != null) _networkTicks.Tick -= CountTick;
            PlayerLoop.SetPlayerLoop(_original);
            try
            {
                using var writer = new StreamWriter(new FileStream(_output, FileMode.CreateNew, FileAccess.Write));
                WriteCapture(writer);
                UnityEngine.Debug.Log($"[FRAME_PROBE] saved {_output}{(_index >= Capacity ? " (capacity reached)" : "")}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                UnityEngine.Debug.LogWarning($"[FRAME_PROBE] Could not save {_output}: {ex.Message}");
            }
        }

        private void WriteCapture(StreamWriter writer)
        {
            writer.WriteLine("Frame,EarlyFrame,Scene,ClockStartMs,WallToNextMs,LoopMs,MainThreadCpuMs,MainThreadCpuToNextMs,FixedDeltaMs,MaximumDeltaMs,FixedSteps,PhysicsSteps,EarlyUpdateMs,PreUpdateMs,UpdateMs,PreLateUpdateMs,PostLateUpdateMs,PresentAfterDrawMs,ExecutedTicks,ServerTick,TransportDataEvents,TransportDataBytes,SpawnDelta,DespawnDelta,EnemySpawn,EnemyDespawn,EnemyDeath,LootSpawn,LootDespawn,DeferredOnSpawn,PhysicsStepsMs,PhysicsStepsThreadCpuMs");
            for (int i = 0; i < Math.Min(_index, Capacity); i++)
            {
                ref var f = ref _frames[i];
                if (f.End == 0 || f.NextStart == 0) continue;
                writer.Write(FormattableString.Invariant(
                    $"{f.Id},{f.StartId},{_scenes[f.Scene]},{f.Start * MillisecondsPerTick:F4},{(f.NextStart - f.Start) * MillisecondsPerTick:F3},{(f.End - f.Start) * MillisecondsPerTick:F3},{CpuMilliseconds(f.ThreadStart, f.ThreadEnd):F3},{CpuMilliseconds(f.ThreadStart, f.ThreadNextStart):F3},{f.FixedDelta * 1000:F3},{f.MaximumDelta * 1000:F3},{f.Fixed},{f.Physics},{f.NetworkEarly * MillisecondsPerTick:F3},{f.NetworkPre * MillisecondsPerTick:F3},{f.Update * MillisecondsPerTick:F3},{f.PreLate * MillisecondsPerTick:F3},{f.PostLate * MillisecondsPerTick:F3},{f.Wait * MillisecondsPerTick:F3},{f.Ticks},{f.ServerTick},{f.Packets},{f.PacketBytes},{f.Spawn},{f.Despawn},{f.EnemySpawn},{f.EnemyDespawn},{f.Deaths},{f.LootSpawn},{f.LootDespawn},{f.Deferred},"));
                WriteSteps(writer, _steps, i, f.Physics);
                writer.Write(',');
                WriteSteps(writer, _stepCpu, i, f.Physics);
                writer.WriteLine();
            }
        }

        private static void WriteSteps(StreamWriter writer, float[,] rows, int i, int count)
        {
            for (int j = 0, limit = Math.Min(PhysicsSlots, count); j < limit; j++)
            {
                if (j > 0) writer.Write('|');
                writer.Write(rows[i, j].ToString("F3", System.Globalization.CultureInfo.InvariantCulture));
            }
        }
    }
}
#endif
