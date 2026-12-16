using System.Collections.Generic;
using Hellfire.Combat;
using Hellfire.Dungeon;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Hellfire.EditorTools
{
    public static class SetupDungeonTriggersAndGates
    {
        private const string GatePrefabPath = "Assets/_Project/Prefabs/Map/CustomRooms/RoomGate_4m.prefab";
        private const string TargetScenePath = "Assets/_Project/Scenes/TestMap_phuoc.unity";

        [MenuItem("Hellfire/Tools/Setup Dungeon Triggers & Gates")]
        public static void RunSetup()
        {
            bool gateUpdated = UpdateRoomGatePrefab();
            int linkedTriggers = LinkEnemiesInTestMapScene();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorUtility.DisplayDialog(
                "Setup Dungeon Triggers & Gates",
                $"Hoàn tất!\n- RoomGate_4m.prefab: {(gateUpdated ? "Đã thêm Trigger Collider" : "Đã có sẵn / bỏ qua")}\n- Số Trigger đã liên kết quái/Boss trên TestMap_phuoc: {linkedTriggers}",
                "OK");
        }

        private static bool UpdateRoomGatePrefab()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(GatePrefabPath);
            if (root == null)
            {
                Debug.LogWarning($"[SetupDungeon] Không tìm thấy {GatePrefabPath}");
                return false;
            }

            try
            {
                BoxCollider[] colliders = root.GetComponents<BoxCollider>();
                bool hasTrigger = false;
                for (int i = 0; i < colliders.Length; i++)
                {
                    if (colliders[i].isTrigger)
                    {
                        hasTrigger = true;
                        break;
                    }
                }

                if (!hasTrigger)
                {
                    BoxCollider triggerCol = root.AddComponent<BoxCollider>();
                    triggerCol.isTrigger = true;
                    triggerCol.center = new Vector3(0f, 1.9f, 0f);
                    // Nhô nhẹ 0.2m ở hai mặt trước/sau cánh cổng
                    triggerCol.size = new Vector3(4.0f, 3.8f, 0.6f);

                    PrefabUtility.SaveAsPrefabAsset(root, GatePrefabPath);
                    Debug.Log($"[SetupDungeon] Đã thêm BoxCollider (IsTrigger=true) cho {GatePrefabPath}");
                    return true;
                }

                return false;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static int LinkEnemiesInTestMapScene()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.path != TargetScenePath)
            {
                activeScene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
            }

            int linkedCount = 0;
            RoomEncounterTrigger[] triggers = Object.FindObjectsByType<RoomEncounterTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (RoomEncounterTrigger trigger in triggers)
            {
                Transform stageRoot = FindStageRoot(trigger.transform);
                if (stageRoot == null) continue;

                List<GameObject> enemies = CollectEnemiesUnder(stageRoot);
                if (enemies.Count == 0) continue;

                SerializedObject so = new SerializedObject(trigger);
                SerializedProperty listProp = so.FindProperty("encounterEnemies");
                if (listProp != null)
                {
                    listProp.ClearArray();
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        listProp.InsertArrayElementAtIndex(i);
                        listProp.GetArrayElementAtIndex(i).objectReferenceValue = enemies[i];
                    }
                    so.ApplyModifiedProperties();
                    EditorUtility.SetDirty(trigger);
                    linkedCount++;
                    Debug.Log($"[SetupDungeon] Đã gán {enemies.Count} quái/Boss vào {trigger.name} ({stageRoot.name}).");
                }
            }

            if (linkedCount > 0)
            {
                EditorSceneManager.MarkSceneDirty(activeScene);
                EditorSceneManager.SaveScene(activeScene);
            }

            return linkedCount;
        }

        private static Transform FindStageRoot(Transform t)
        {
            Transform cur = t;
            while (cur != null)
            {
                if (cur.name.StartsWith("Stage_")) return cur;
                cur = cur.parent;
            }
            return t.parent != null ? t.parent : t;
        }

        private static List<GameObject> CollectEnemiesUnder(Transform stageRoot)
        {
            var result = new List<GameObject>();
            var seen = new HashSet<GameObject>();

            Health[] netHealths = stageRoot.GetComponentsInChildren<Health>(true);
            foreach (Health h in netHealths)
            {
                if (h.CompareTag("Player") || h.GetComponentInParent<Hellfire.Player.PlayerMovement>() != null) continue;
                if (seen.Add(h.gameObject)) result.Add(h.gameObject);
            }

            OfflineDummyHealth[] offlineHealths = stageRoot.GetComponentsInChildren<OfflineDummyHealth>(true);
            foreach (OfflineDummyHealth h in offlineHealths)
            {
                if (h.CompareTag("Player") || h.GetComponentInParent<Hellfire.Player.PlayerMovement>() != null) continue;
                if (seen.Add(h.gameObject)) result.Add(h.gameObject);
            }

            return result;
        }
    }
}
