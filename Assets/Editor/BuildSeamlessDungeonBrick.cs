using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Hellfire.EditorTools
{
    public static class BuildSeamlessDungeonBrick
    {
        private const string TexFolder = "Assets/_Project/Art/Textures/CustomRooms";
        private const string MatFolder = "Assets/_Project/Art/Materials/CustomRooms";
        private const string CleanTexPath = TexFolder + "/Tex_DungeonWall_Brick_Clean.png";
        private const string NormalTexPath = TexFolder + "/Tex_DungeonWall_Brick_Normal.png";
        private const string StandardMatPath = MatFolder + "/Mat_DungeonWall_Brick_Standard.mat";
        private const string TargetScenePath = "Assets/_Project/Scenes/TestMap_phuoc.unity";

        private static readonly string[] RoomPrefabs =
        {
            "Assets/_Project/Prefabs/Map/CustomRooms/Room_Combat_Rect.prefab",
            "Assets/_Project/Prefabs/Map/CustomRooms/Room_Boss_Square.prefab",
            "Assets/_Project/Prefabs/Map/CustomRooms/Connector_Doorway_4m.prefab"
        };

        [MenuItem("Hellfire/Tools/Build Seamless Dungeon Brick")]
        public static void RunBuild()
        {
            EnsureFolder(TexFolder);
            EnsureFolder(MatFolder);

            GenerateSeamlessTextures(out Texture2D albedoTex, out Texture2D normalTex);
            Material baseMat = CreateOrUpdateBaseMaterial(albedoTex, normalTex);

            var tiledMats = new Dictionary<string, Material>();
            ApplyToPrefabs(baseMat, tiledMats);
            ApplyToScene(baseMat, tiledMats);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorUtility.DisplayDialog(
                "Build Seamless Dungeon Brick",
                "Đã tạo cặp Texture gạch Seamless 512x512, cập nhật Mat_DungeonWall_Brick_Standard.mat, áp dụng chống kéo giãn lên các Prefab phòng và lưu TestMap_phuoc.unity!",
                "OK");
        }

        private static void GenerateSeamlessTextures(out Texture2D albedoTex, out Texture2D normalTex)
        {
            const int size = 512;
            const int rows = 8;
            const int cols = 4;
            const int mortarPx = 5;

            Color brickBase = new Color32(0x24, 0x28, 0x30, 0xFF);
            Color mortarColor = new Color32(0x4A, 0x53, 0x60, 0xFF);

            float[,] heightMap = new float[size, size];
            Color[] albedoPixels = new Color[size * size];

            float rowH = (float)size / rows;
            float colW = (float)size / cols;

            for (int y = 0; y < size; y++)
            {
                int row = Mathf.FloorToInt(y / rowH);
                float localY = y - row * rowH;
                bool isMortarY = localY < mortarPx * 0.5f || localY > rowH - mortarPx * 0.5f;
                float xOffset = (row % 2 == 1) ? colW * 0.5f : 0f;

                for (int x = 0; x < size; x++)
                {
                    float shiftedX = Mathf.Repeat(x + xOffset, size);
                    int col = Mathf.FloorToInt(shiftedX / colW);
                    float localX = shiftedX - col * colW;
                    bool isMortarX = localX < mortarPx * 0.5f || localX > colW - mortarPx * 0.5f;

                    int idx = y * size + x;
                    if (isMortarX || isMortarY)
                    {
                        albedoPixels[idx] = mortarColor;
                        heightMap[x, y] = 0.15f;
                    }
                    else
                    {
                        // Vân đá nhẹ theo từng viên gạch (tính tuần hoàn seamless)
                        float n1 = Mathf.PerlinNoise((x / (float)size) * 16f + (row * 3.1f), (y / (float)size) * 16f + (col * 5.7f));
                        float n2 = Mathf.PerlinNoise((x / (float)size) * 48f, (y / (float)size) * 48f);
                        float shade = (n1 * 0.65f + n2 * 0.35f - 0.5f) * 0.08f;

                        albedoPixels[idx] = new Color(
                            Mathf.Clamp01(brickBase.r + shade),
                            Mathf.Clamp01(brickBase.g + shade),
                            Mathf.Clamp01(brickBase.b + shade),
                            1f);
                        heightMap[x, y] = 0.85f + shade;
                    }
                }
            }

            Texture2D albedo = new Texture2D(size, size, TextureFormat.RGBA32, false);
            albedo.SetPixels(albedoPixels);
            albedo.Apply();
            File.WriteAllBytes(CleanTexPath, albedo.EncodeToPNG());
            Object.DestroyImmediate(albedo);

            // Tạo Normal Map từ heightMap
            Color[] normalPixels = new Color[size * size];
            const float strength = 3.0f;
            for (int y = 0; y < size; y++)
            {
                int yPrev = (y - 1 + size) % size;
                int yNext = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xPrev = (x - 1 + size) % size;
                    int xNext = (x + 1) % size;

                    float dX = (heightMap[xNext, y] - heightMap[xPrev, y]) * strength;
                    float dY = (heightMap[x, yNext] - heightMap[x, yPrev]) * strength;
                    Vector3 n = new Vector3(-dX, -dY, 1f).normalized;
                    normalPixels[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }

            Texture2D normal = new Texture2D(size, size, TextureFormat.RGBA32, false);
            normal.SetPixels(normalPixels);
            normal.Apply();
            File.WriteAllBytes(NormalTexPath, normal.EncodeToPNG());
            Object.DestroyImmediate(normal);

            AssetDatabase.ImportAsset(CleanTexPath, ImportAssetOptions.ForceUpdate);
            TextureImporter cleanImp = AssetImporter.GetAtPath(CleanTexPath) as TextureImporter;
            if (cleanImp != null)
            {
                cleanImp.wrapMode = TextureWrapMode.Repeat;
                cleanImp.SaveAndReimport();
            }

            AssetDatabase.ImportAsset(NormalTexPath, ImportAssetOptions.ForceUpdate);
            TextureImporter normImp = AssetImporter.GetAtPath(NormalTexPath) as TextureImporter;
            if (normImp != null)
            {
                normImp.textureType = TextureImporterType.NormalMap;
                normImp.wrapMode = TextureWrapMode.Repeat;
                normImp.SaveAndReimport();
            }

            albedoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(CleanTexPath);
            normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalTexPath);
        }

        private static Material CreateOrUpdateBaseMaterial(Texture2D albedoTex, Texture2D normalTex)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(StandardMatPath);
            if (mat == null)
            {
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                mat = new Material(urpLit != null ? urpLit : Shader.Find("Standard"));
                AssetDatabase.CreateAsset(mat, StandardMatPath);
            }

            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedoTex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", albedoTex);
            if (mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", normalTex);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.32f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void ApplyToPrefabs(Material baseMat, Dictionary<string, Material> tiledMats)
        {
            foreach (string prefabPath in RoomPrefabs)
            {
                if (!File.Exists(prefabPath)) continue;
                GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
                if (root == null) continue;

                try
                {
                    ApplyWallMaterialsRecursive(root.transform, baseMat, tiledMats);
                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
        }

        private static void ApplyToScene(Material baseMat, Dictionary<string, Material> tiledMats)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.path != TargetScenePath && File.Exists(TargetScenePath))
            {
                activeScene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
            }

            string[] stageNames =
            {
                "Stage_02_CombatRoom_1",
                "Stage_04_CombatRoom_2",
                "Stage_06_BossArena",
                "Connector_01", "Connector_02", "Connector_03", "Connector_04", "Connector_05"
            };

            foreach (string sName in stageNames)
            {
                GameObject obj = GameObject.Find(sName);
                if (obj != null)
                {
                    ApplyWallMaterialsRecursive(obj.transform, baseMat, tiledMats);
                    EditorUtility.SetDirty(obj);
                }
            }

            if (activeScene.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(activeScene);
                EditorSceneManager.SaveScene(activeScene);
            }
        }

        private static void ApplyWallMaterialsRecursive(Transform root, Material baseMat, Dictionary<string, Material> tiledMats)
        {
            foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = mr.gameObject.name;
                if (n.Contains("Floor") || n.Contains("Roof")) continue;
                if (!(n.StartsWith("Wall_") || n.Contains("Lintel") || n.Contains("Pillar") || n.Contains("Doorway_Blocker")))
                    continue;

                Vector3 s = mr.transform.lossyScale;
                float width = Mathf.Max(s.x, s.z);
                float height = s.y;

                float tileX = Mathf.Max(1f, Mathf.Round((width / 2.5f) * 2f) * 0.5f);
                float tileY = Mathf.Max(0.5f, Mathf.Round((height / 2.5f) * 2f) * 0.5f);

                string key = $"{tileX:F1}x{tileY:F1}";
                if (!tiledMats.TryGetValue(key, out Material matForSize))
                {
                    if (Mathf.Approximately(tileX, 1f) && Mathf.Approximately(tileY, 1f))
                    {
                        matForSize = baseMat;
                    }
                    else
                    {
                        string variantPath = $"{MatFolder}/Mat_DungeonWall_Brick_{key}.mat";
                        matForSize = AssetDatabase.LoadAssetAtPath<Material>(variantPath);
                        if (matForSize == null)
                        {
                            matForSize = new Material(baseMat);
                            AssetDatabase.CreateAsset(matForSize, variantPath);
                        }
                        if (matForSize.HasProperty("_BaseMap")) matForSize.SetTextureScale("_BaseMap", new Vector2(tileX, tileY));
                        matForSize.mainTextureScale = new Vector2(tileX, tileY);
                        EditorUtility.SetDirty(matForSize);
                    }
                    tiledMats[key] = matForSize;
                }

                mr.sharedMaterial = matForSize;
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string[] parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}
