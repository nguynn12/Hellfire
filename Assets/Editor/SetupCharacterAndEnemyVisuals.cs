using System.IO;
using UnityEditor;
using UnityEngine;

namespace Hellfire.EditorTools
{
    public static class SetupCharacterAndEnemyVisuals
    {
        private struct VisualMapping
        {
            public string PrefabPath;
            public string ModelFbxPath;
            public string ControllerPath;
            public string VisualChildName;
            public Vector3 LocalPosition;
            public Vector3 LocalEuler;
            public Vector3 LocalScale;
        }

        private static readonly VisualMapping[] Mappings = new[]
        {
            new VisualMapping
            {
                PrefabPath = "Assets/_Project/Prefabs/Player.prefab",
                ModelFbxPath = "Assets/_Project/Art/Characters/Player/Explorer/Explorer.fbx",
                ControllerPath = "Assets/_Project/Art/Characters/Player/Explorer/AC_Explorer.controller",
                VisualChildName = "Visual_Explorer",
                LocalPosition = Vector3.zero,
                LocalEuler = Vector3.zero,
                LocalScale = Vector3.one
            },
            new VisualMapping
            {
                PrefabPath = "Assets/_Project/Prefabs/EnemyImp.prefab",
                ModelFbxPath = "Assets/_Project/Art/Characters/Enemies/Imp/Imp.fbx",
                ControllerPath = "Assets/_Project/Art/Characters/Enemies/Imp/AC_Imp.controller",
                VisualChildName = "Visual_Imp",
                LocalPosition = Vector3.zero,
                LocalEuler = Vector3.zero,
                LocalScale = Vector3.one
            },
            new VisualMapping
            {
                PrefabPath = "Assets/_Project/Prefabs/EnemyArcher.prefab",
                ModelFbxPath = "Assets/_Project/Art/Characters/Enemies/Archer/Archer.fbx",
                ControllerPath = "Assets/_Project/Art/Characters/Enemies/Archer/AC_Archer.controller",
                VisualChildName = "Visual_Archer",
                LocalPosition = Vector3.zero,
                LocalEuler = Vector3.zero,
                LocalScale = Vector3.one
            },
            new VisualMapping
            {
                PrefabPath = "Assets/_Project/Prefabs/EnemyBrute.prefab",
                ModelFbxPath = "Assets/_Project/Art/Characters/Enemies/Brute/Brute.fbx",
                ControllerPath = "Assets/_Project/Art/Characters/Enemies/Brute/AC_Brute.controller",
                VisualChildName = "Visual_Brute",
                LocalPosition = Vector3.zero,
                LocalEuler = Vector3.zero,
                LocalScale = Vector3.one
            },
            new VisualMapping
            {
                PrefabPath = "Assets/_Project/Prefabs/EnemyBossHellfireLord.prefab",
                ModelFbxPath = "Assets/_Project/Art/Characters/Enemies/HellfireLord/HellfireLord.fbx",
                ControllerPath = "Assets/_Project/Art/Characters/Enemies/HellfireLord/AC_HellfireLord.controller",
                VisualChildName = "Visual_HellfireLord",
                LocalPosition = Vector3.zero,
                LocalEuler = Vector3.zero,
                LocalScale = Vector3.one
            }
        };

        [MenuItem("Hellfire/Tools/Setup Character & Enemy Visuals")]
        public static void RunSetup()
        {
            int updatedCount = 0;

            foreach (var map in Mappings)
            {
                if (!File.Exists(map.PrefabPath))
                {
                    Debug.LogWarning($"[SetupVisuals] Không tìm thấy Prefab: {map.PrefabPath}");
                    continue;
                }

                GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(map.ModelFbxPath);
                RuntimeAnimatorController controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(map.ControllerPath);

                if (modelAsset == null)
                {
                    Debug.LogWarning($"[SetupVisuals] Không tìm thấy Model FBX: {map.ModelFbxPath}");
                    continue;
                }

                GameObject root = PrefabUtility.LoadPrefabContents(map.PrefabPath);
                bool modified = false;

                try
                {
                    // Ẩn MeshRenderer placeholder (ví dụ Capsule) trên root nếu có
                    MeshRenderer rootRenderer = root.GetComponent<MeshRenderer>();
                    if (rootRenderer != null && rootRenderer.enabled)
                    {
                        rootRenderer.enabled = false;
                        modified = true;
                    }

                    // Kiểm tra xem đã có child visual chưa
                    Transform visualTransform = root.transform.Find(map.VisualChildName);
                    if (visualTransform == null)
                    {
                        // Kiểm tra xem đã có Animator nào ở con chưa để tránh tạo trùng
                        Animator existingChildAnim = root.GetComponentInChildren<Animator>(true);
                        if (existingChildAnim != null && existingChildAnim.gameObject != root)
                        {
                            visualTransform = existingChildAnim.transform;
                        }
                        else
                        {
                            GameObject visualInstance = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root.transform);
                            visualInstance.name = map.VisualChildName;
                            visualInstance.transform.localPosition = map.LocalPosition;
                            visualInstance.transform.localRotation = Quaternion.Euler(map.LocalEuler);
                            visualInstance.transform.localScale = map.LocalScale;
                            visualTransform = visualInstance.transform;
                            modified = true;
                        }
                    }

                    // Gắn hoặc cập nhật Animator + Controller
                    if (visualTransform != null && controller != null)
                    {
                        Animator anim = visualTransform.GetComponent<Animator>();
                        if (anim == null)
                        {
                            anim = visualTransform.gameObject.AddComponent<Animator>();
                            modified = true;
                        }

                        if (anim.runtimeAnimatorController != controller)
                        {
                            anim.runtimeAnimatorController = controller;
                            modified = true;
                        }
                    }

                    if (modified)
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, map.PrefabPath);
                        updatedCount++;
                        Debug.Log($"[SetupVisuals] Đã cập nhật: {map.PrefabPath}");
                    }
                    else
                    {
                        Debug.Log($"[SetupVisuals] Đã đầy đủ sẵn, bỏ qua: {map.PrefabPath}");
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorUtility.DisplayDialog(
                "Setup Character & Enemy Visuals",
                $"Hoàn tất! Đã cập nhật {updatedCount} prefab.",
                "OK");
        }
    }
}
