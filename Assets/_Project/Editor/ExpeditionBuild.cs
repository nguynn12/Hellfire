using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Hellfire.EditorTools
{
    public static class ExpeditionBuild
    {
        private static readonly string[] Scenes =
        {
            "Assets/_Project/Scenes/MainMenu.unity",
            "Assets/_Project/Scenes/Lobby.unity",
            "Assets/_Project/Scenes/Gameplay.unity",
            "Assets/_Project/Scenes/Floor01Coop.unity",
            "Assets/_Project/Scenes/Floor4.unity"
        };

        [MenuItem("Hellfire/Build/Windows Submission")]
        public static void Windows() => Build(BuildTarget.StandaloneWindows64,
            "Builds/HELLFIRE_Nhom09_Windows/Hellfire.exe", false);

        public static void MacValidation() => Build(BuildTarget.StandaloneOSX,
            "Builds/HELLFIRE_Integration_QA/Hellfire.app", true);

        public static void Verify()
        {
            string[] enabled = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (!Scenes.SequenceEqual(enabled))
                throw new BuildFailedException("The active scene list must match the five expedition scenes.");
            var networkList = AssetDatabase.LoadAssetAtPath<Unity.Netcode.NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
            if (!networkList) throw new BuildFailedException("The shared network prefabs list is missing.");
            var prefabHashes = new HashSet<uint>();
            foreach (var entry in networkList.PrefabList)
            {
                if (entry.Prefab == null || !entry.Prefab.TryGetComponent<Unity.Netcode.NetworkObject>(out var networkObject) ||
                    networkObject.PrefabIdHash == 0 || !prefabHashes.Add(networkObject.PrefabIdHash))
                    throw new BuildFailedException($"Invalid or duplicate registered prefab: {entry.Prefab?.name}");
                foreach (var child in entry.Prefab.GetComponentsInChildren<Transform>(true))
                    if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(child.gameObject) > 0)
                        throw new BuildFailedException($"Missing component on registered prefab {entry.Prefab.name}/{child.name}");
            }
            Debug.Log($"[INTEGRATION-QA] Registered network prefabs: {prefabHashes.Count}, unique and present.");
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                foreach (string path in Scenes)
                {
                    var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    int missing = 0;
                    var hashes = new HashSet<uint>();
                    foreach (var root in scene.GetRootGameObjects())
                    {
                        foreach (var item in root.GetComponentsInChildren<Transform>(true))
                            missing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(item.gameObject);
                        foreach (var item in root.GetComponentsInChildren<Unity.Netcode.NetworkObject>(true))
                            if (!hashes.Add(item.PrefabIdHash))
                                throw new BuildFailedException($"Duplicate in-scene network id in {path}: {item.name}");
                    }
                    Debug.Log($"[INTEGRATION-QA] Scene {path} missing={missing} networkObjects={hashes.Count}");
                    if (missing != 0) throw new BuildFailedException($"{path} contains {missing} missing components.");
                }
            }
            finally
            {
                if (setup.Length > 0 && setup.All(item => !string.IsNullOrEmpty(item.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
        }

        private static void Build(BuildTarget target, string fallback, bool smoke)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
                throw new BuildFailedException($"Install the matching Unity Build Support module for {target}.");
            Verify();
            string output = Environment.GetEnvironmentVariable("HELLFIRE_SUBMISSION_OUTPUT") ?? fallback;
            if (Directory.Exists(output) || File.Exists(output))
                throw new BuildFailedException($"Choose a new output path. Already exists: {output}");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            var options = new BuildPlayerOptions
            {
                target = target,
                scenes = Scenes,
                locationPathName = output,
                options = smoke ? BuildOptions.Development : BuildOptions.None,
                extraScriptingDefines = smoke ? new[] { "HELLFIRE_FINAL_MAP_SMOKE", "HELLFIRE_PHASE1_SMOKE" } : Array.Empty<string>()
            };
            var result = BuildPipeline.BuildPlayer(options).summary;
            Debug.Log($"[INTEGRATION-QA] {target}: {result.result}, errors={result.totalErrors}, warnings={result.totalWarnings}");
            if (result.totalErrors != 0 || result.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new BuildFailedException($"Build failed for {target}.");
        }
    }
}
