using System;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Hellfire.EditorTools
{
    public static class PhaseOneIntegrationChecks
    {
        public static void VerifyAndBuild()
        {
            try
            {
                var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled)
                    .Select(scene => scene.path).ToArray();
                if (scenes.Length != 3 || !scenes[0].EndsWith("/MainMenu.unity"))
                    throw new InvalidOperationException("Unexpected playable scene list.");

                int missing = 0;
                foreach (string path in scenes)
                {
                    var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    foreach (var root in scene.GetRootGameObjects())
                        missing += ScanHierarchy(root, path);
                }
                string[] prefabs = AssetDatabase.FindAssets("t:Prefab", new[] {
                    "Assets/_Project/Prefabs", "Assets/_Project/Art/WeaponDevelopment", "Assets/_Project/Art/GameplayVisuals",
                    "Assets/_Project/VFX/Prefabs"
                });
                foreach (string guid in prefabs)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab != null) missing += ScanHierarchy(prefab, path);
                }

                int badMaterials = 0;
                string[] materials = AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Project" });
                foreach (string guid in materials)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (material == null || material.shader == null || material.shader.name == "Hidden/InternalErrorShader" ||
                        ShaderUtil.ShaderHasError(material.shader))
                    {
                        Debug.LogWarning("[PHASE1] Material needs review: " + path);
                        badMaterials++;
                    }
                }
                Debug.Log($"[PHASE1] ASSET_SCAN scenes={scenes.Length} prefabs={prefabs.Length} missingScripts={missing} materials={materials.Length} materialWarnings={badMaterials}");

                string output = Environment.GetEnvironmentVariable("HELLFIRE_QA_BUILD_PATH");
                if (string.IsNullOrEmpty(output)) output = "/private/tmp/hf_stabilization/HellfireStabilizationQA.app";
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));

                if (missing != 0 || badMaterials != 0)
                    throw new InvalidOperationException("Scene or prefab validation failed.");
                ValidateInfernalSprites();
                ValidateFirstPersonAssets();
                var lava = AssetDatabase.LoadAssetAtPath<Hellfire.Dungeon.DungeonArtSet>("Assets/_Project/Art/GameplayVisuals/Lava.asset");
                var ice = AssetDatabase.LoadAssetAtPath<Hellfire.Dungeon.DungeonArtSet>("Assets/_Project/Art/GameplayVisuals/Ice.asset");
                if (lava == null || ice == null || lava.AmbientVfx == null || ice.AmbientVfx == null ||
                    lava.AmbientVfx.name != "LavaEmber" || ice.AmbientVfx.name != "FrozenMist")
                    throw new InvalidOperationException("Missing or mismatched biome VFX prefab.");
                if (UnityEngine.Resources.Load<Font>("Infernal/Fonts/Cinzel") == null)
                    throw new InvalidOperationException("Missing Gothic display font.");

                bool useSmokeHarness = Environment.GetEnvironmentVariable("HELLFIRE_QA_PLAYABLE_BUILD") != "1";
                bool releaseBuild = Environment.GetEnvironmentVariable("HELLFIRE_RELEASE_BUILD") == "1";
                if (releaseBuild && useSmokeHarness)
                    throw new InvalidOperationException("Release builds require HELLFIRE_QA_PLAYABLE_BUILD=1.");
                var build = new BuildPlayerOptions
                {
                    scenes = scenes,
                    target = BuildTarget.StandaloneOSX,
                    locationPathName = output,
                    extraScriptingDefines = useSmokeHarness ? new[] { "HELLFIRE_PHASE1_SMOKE" } : Array.Empty<string>(),
                    options = releaseBuild ? BuildOptions.None : BuildOptions.Development
                };
                bool originalFrameTiming = PlayerSettings.enableFrameTimingStats;
                BuildSummary result;
                string generatedRigPath = null;
                try
                {
                    if (Environment.GetEnvironmentVariable("HELLFIRE_QA_FRAME_TIMINGS") == "1")
                        PlayerSettings.enableFrameTimingStats = true;
                    if (useSmokeHarness) CharacterAnimationSmokeAssets.Build(out generatedRigPath);
                    result = BuildPipeline.BuildPlayer(build).summary;
                }
                finally
                {
                    PlayerSettings.enableFrameTimingStats = originalFrameTiming;
                    if (generatedRigPath != null) AssetDatabase.DeleteAsset(generatedRigPath);
                }
                Debug.Log($"[PHASE1] BUILD {result.result}, errors={result.totalErrors}, warnings={result.totalWarnings}");
                EditorApplication.Exit(result.result == BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(2);
            }
        }

        private static void ValidateInfernalSprites()
        {
            foreach (string name in new[] { "Menu", "Loading", "Victory", "Defeat", "Panel", "Button",
                         "Meter", "Boss", "Sigil", "Ammo", "Health" })
            {
                var sprite = UnityEngine.Resources.Load<Sprite>("Infernal/" + name);
                if (sprite == null) throw new InvalidOperationException("Missing UI sprite " + name);
                if ((name == "Panel" || name == "Button" || name == "Meter" || name == "Boss") &&
                    sprite.border.sqrMagnitude == 0f)
                    throw new InvalidOperationException("Missing nine-slice border for " + name);
            }
            Debug.Log("[PHASE1] INFERNAL_SPRITES=11 NINE_SLICE=4");
        }

        private static void ValidateFirstPersonAssets()
        {
            const string data = "Assets/_Project/Data/Weapons/";
            const string arms = "Assets/_Project/Art/Characters/Player/FPSArmsSaiga/";
            var reload = AssetDatabase.LoadAssetAtPath<AnimationClip>(arms + "PlayerTestAnimations/Saiga_Reload_Fast.anim");
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>(arms + "Arm_saiga_remake.fbx");
            if (reload == null || rig == null)
                throw new InvalidOperationException("Missing imported first-person arms or Saiga animation.");
            string[] bindings = AnimationUtility.GetCurveBindings(reload).Select(binding => binding.path).Distinct().ToArray();
            Debug.Log($"[PHASE1] ARMS_AUDIT skinned={rig.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length} " +
                $"reloadBindings={bindings.Length} saiga={bindings.Contains("Rig/Saiga")} pmag={bindings.Contains("Rig/Pmag")} " +
                $"camera={bindings.Contains("Rig/Root/Head_Cam/Camera")}");
            foreach (string id in new[] { "Pistol", "SMG", "Shotgun", "Rifle" })
            {
                var weapon = AssetDatabase.LoadAssetAtPath<Hellfire.Combat.WeaponData>(data + id + "_Data.asset");
                var prefab = weapon != null ? weapon.ViewmodelPrefab : null;
                if (prefab == null || prefab.GetComponentsInChildren<MeshRenderer>(true).Length == 0 ||
                    prefab.GetComponentsInChildren<Renderer>(true).Any(r => r.sharedMaterials.Any(material => material == null)))
                    throw new InvalidOperationException("Incomplete first-person prefab for " + id);
                if (weapon.FireSound == null || weapon.ReloadSound == null || weapon.EquipSound == null ||
                    Mathf.Abs(weapon.ReloadSound.length - weapon.ReloadTime) > .02f)
                    throw new InvalidOperationException("Missing or mistimed first-person audio for " + id);
                Debug.Log($"[PHASE1] WEAPON_ASSET {id} rig={prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length} " +
                    $"animator={prefab.GetComponentsInChildren<Animator>(true).Length} " +
                    $"fire={weapon.FireSound.name} reload={weapon.ReloadSound.name} equip={weapon.EquipSound.name}");
            }
        }

        private static int ScanHierarchy(GameObject root, string path)
        {
            int count = 0;
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
            {
                int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject);
                if (missing == 0) continue;
                Debug.LogWarning($"[PHASE1] Missing script {path} / {transform.name}: {missing}");
                count += missing;
            }
            return count;
        }
    }
}
