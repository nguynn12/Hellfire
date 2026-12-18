using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Hellfire.EditorTools
{
    public static class TeamReleaseBuild
    {
        private const string ScenesRoot = "Assets/_Project/Scenes/";

        [MenuItem("Hellfire/Build/Windows Team Release")]
        public static void Windows()
        {
            Build(BuildTarget.StandaloneWindows64, "Builds/HELLFIRE_Nhom09_Windows/Hellfire.exe", false);
        }

        public static void MacSmoke()
        {
            Build(BuildTarget.StandaloneOSX, "Builds/TeamReleaseQA/Hellfire.app", true);
        }

        public static void Verify()
        {
            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            foreach (var name in new[] { "MainMenu", "Lobby", "Gameplay", "Floor01Coop", "Floor02", "Floor03", "Floor4" })
            {
                if (!scenes.Contains(ScenesRoot + name + ".unity"))
                    throw new BuildFailedException("Missing enabled scene: " + name);
            }

            var network = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
            if (!network) throw new BuildFailedException("Missing network prefab registry.");
            var ids = new HashSet<uint>();
            foreach (var entry in network.PrefabList)
            {
                if (!entry.Prefab || !entry.Prefab.TryGetComponent<NetworkObject>(out var prefab) ||
                    prefab.PrefabIdHash == 0 || !ids.Add(prefab.PrefabIdHash))
                    throw new BuildFailedException("Missing or duplicate network prefab: " + entry.Prefab);
            }
            Debug.Log($"[TEAM RELEASE] {ids.Count} valid and unique registered network prefabs");

            var setup = EditorSceneManager.GetSceneManagerSetup();
            int missing = 0;
            try
            {
                foreach (var path in scenes)
                {
                    var scene = EditorSceneManager.OpenScene(path);
                    var entries = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true));
                    int sceneMissing = entries.Sum(item => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(item.gameObject));
                    missing += sceneMissing;
                    Debug.Log($"[TEAM RELEASE] {path} missing scripts={sceneMissing}");
                }
            }
            finally
            {
                if (setup.Length > 0 && setup.All(item => !string.IsNullOrEmpty(item.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
            if (missing != 0) throw new BuildFailedException($"{missing} missing scene scripts.");

            var chest = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/BossLootChest.prefab");
            var loot = chest ? chest.GetComponent<Items.LootChest>() : null;
            if (!loot || new SerializedObject(loot).FindProperty("_bossRelicPresentation")?.objectReferenceValue == null)
                throw new BuildFailedException("Boss Chest is missing its Ultimate Relic presentation.");

            Debug.Log("[TEAM RELEASE] Boss Chest references Ultimate Relic. Windows target supported=" +
                BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64));
        }

        private static void Build(BuildTarget target, string defaultPath, bool smoke)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
                throw new BuildFailedException($"Install the Unity 6000.5.6f1 module for {target}.");
            Verify();
            var path = Environment.GetEnvironmentVariable("HELLFIRE_SUBMISSION_OUTPUT") ?? defaultPath;
            if (Directory.Exists(path) || File.Exists(path))
                throw new BuildFailedException($"Choose a new build path. File already exists: {path}");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                target = target,
                locationPathName = path,
                options = smoke ? BuildOptions.Development : BuildOptions.None,
                extraScriptingDefines = smoke ? new[] { "HELLFIRE_TEAM_RELEASE_SMOKE" } : Array.Empty<string>()
            }).summary;
            Debug.Log($"[TEAM RELEASE] {target} {result.result}, errors={result.totalErrors}, warnings={result.totalWarnings}");
            if (result.result != UnityEditor.Build.Reporting.BuildResult.Succeeded || result.totalErrors != 0)
                throw new BuildFailedException($"Player build failed: {target}");
        }
    }
}
