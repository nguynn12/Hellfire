using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Hellfire.EditorTools
{
    public static class SetupDungeonTorchLighting
    {
        private const string MatFolder = "Assets/_Project/Art/Materials/CustomRooms";
        private const string TargetScenePath = "Assets/_Project/Scenes/TestMap_phuoc.unity";

        [MenuItem("Hellfire/Tools/Setup Dungeon Torch Lighting")]
        public static void RunSetup()
        {
            int matCount = UpdateBrickMaterialsSmoothness(0.32f);
            int lightCount = AddTorchLightsToCombatRooms();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorUtility.DisplayDialog(
                "Setup Dungeon Torch Lighting",
                $"Hoàn tất!\n- Đã chỉnh Smoothness = 0.32 cho {matCount} material gạch.\n- Đã thêm {lightCount} đèn Point Light cho Phòng 2, 4, 6 và lưu TestMap_phuoc.unity.",
                "OK");
        }

        private static int UpdateBrickMaterialsSmoothness(float smoothness)
        {
            int count = 0;
            string[] guids = AssetDatabase.FindAssets("Mat_DungeonWall_Brick t:Material", new[] { MatFolder });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;

                if (mat.HasProperty("_Smoothness"))
                {
                    mat.SetFloat("_Smoothness", smoothness);
                    EditorUtility.SetDirty(mat);
                    count++;
                }
            }
            return count;
        }

        private static int AddTorchLightsToCombatRooms()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.path != TargetScenePath && File.Exists(TargetScenePath))
            {
                activeScene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
            }

            string[] stages = { "Stage_02_CombatRoom_1", "Stage_04_CombatRoom_2", "Stage_06_BossArena" };
            Vector3[] localOffsets =
            {
                new Vector3(-5f, 2.8f, -5f),
                new Vector3(5f, 2.8f, -5f),
                new Vector3(-5f, 2.8f, 5f),
                new Vector3(5f, 2.8f, 5f)
            };

            int added = 0;
            foreach (string stageName in stages)
            {
                GameObject stage = GameObject.Find(stageName);
                if (stage == null) continue;

                Transform lightRoot = stage.transform.Find("AutoTorchLights");
                if (lightRoot == null)
                {
                    GameObject rootObj = new GameObject("AutoTorchLights");
                    rootObj.transform.SetParent(stage.transform, false);
                    lightRoot = rootObj.transform;
                }

                for (int i = 0; i < localOffsets.Length; i++)
                {
                    string lightName = $"AutoTorchLight_{i + 1}";
                    if (lightRoot.Find(lightName) != null) continue;

                    GameObject lObj = new GameObject(lightName);
                    lObj.transform.SetParent(lightRoot, false);
                    lObj.transform.localPosition = localOffsets[i];

                    Light light = lObj.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.color = new Color(1f, 0.62f, 0.27f, 1f);
                    light.intensity = 6.0f;
                    light.range = 9.0f;
                    added++;
                }

                EditorUtility.SetDirty(stage);
            }

            if (activeScene.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(activeScene);
                EditorSceneManager.SaveScene(activeScene);
            }

            return added;
        }
    }
}
