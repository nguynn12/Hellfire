using System;
using System.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Hellfire.Dungeon
{
    internal static class GameplayShaderWarmup
    {
        private const int StatesPerBatch = 4;
        private const double BudgetSeconds = 5;
        private static GraphicsStateCollection _collection;
        private static JobHandle _pending;
        private static string _quality;

        public static IEnumerator Prepare(Action<int> progress)
        {
            if (Application.platform != RuntimePlatform.OSXPlayer ||
                SystemInfo.graphicsDeviceType != GraphicsDeviceType.Metal ||
                !SystemInfo.supportsParallelPSOCreation)
                yield break;
#if HELLFIRE_PHASE1_SMOKE
            if (Environment.GetEnvironmentVariable("HELLFIRE_QA_SKIP_GAME_WARMUP") == "1")
                yield break;
#endif
            string quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
            if (_quality == quality && _collection != null && _collection.isWarmedUp)
                yield break;

            double start = Time.realtimeSinceStartupAsDouble;
            progress(0);
            try
            {
                // Give the loading overlay a frame before beginning file and graphics work.
                yield return null;
                if (_quality != quality || _collection == null)
                {
                    // A canceled scene load can leave a batch running. Never overlap retries.
                    while (!_pending.IsCompleted)
                    {
                        if (Time.realtimeSinceStartupAsDouble - start >= BudgetSeconds) yield break;
                        yield return null;
                    }
                    _pending.Complete();

                    var request = Resources.LoadAsync<GraphicsStateCollection>($"ShaderStates/Metal-{quality}");
                    while (!request.isDone)
                    {
                        if (Time.realtimeSinceStartupAsDouble - start >= BudgetSeconds) yield break;
                        yield return null;
                    }
                    var collection = request.asset as GraphicsStateCollection;
                    if (collection == null || collection.qualityLevelName != quality ||
                        collection.runtimePlatform != Application.platform ||
                        collection.graphicsDeviceType != SystemInfo.graphicsDeviceType ||
                        collection.totalGraphicsStateCount == 0)
                    {
                        Debug.LogWarning($"[ShaderWarmup] No compatible Metal graphics states for {quality}.");
                        yield break;
                    }
                    _quality = quality;
                    _collection = collection;
                }

                while (!_collection.isWarmedUp && Time.realtimeSinceStartupAsDouble - start < BudgetSeconds)
                {
                    if (_pending.IsCompleted)
                    {
                        _pending.Complete();
                        progress(100 * _collection.completedWarmupCount / _collection.totalGraphicsStateCount);
                        _pending = _collection.WarmUpProgressively(StatesPerBatch);
                    }
                    yield return null;
                }

                if (_pending.IsCompleted) _pending.Complete();
                if (_collection.isWarmedUp) progress(100);
                Debug.Log($"[ShaderWarmup] {quality} {_collection.completedWarmupCount}/{_collection.totalGraphicsStateCount} states in " +
                    $"{Time.realtimeSinceStartupAsDouble - start:F2}s complete={_collection.isWarmedUp}");
            }
            finally
            {
                progress(-1);
            }
        }
    }
}
