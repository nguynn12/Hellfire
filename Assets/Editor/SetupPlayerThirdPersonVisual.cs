using Hellfire.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Hellfire.EditorTools
{
    public static class SetupPlayerThirdPersonVisual
    {
        private const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        private const string TargetScenePath = "Assets/_Project/Scenes/TestMap_phuoc.unity";
        private const string ExplorerFbxPath = "Assets/_Project/Art/Characters/Player/Explorer/Explorer.fbx";
        private const string ExplorerControllerPath = "Assets/_Project/Art/Characters/Player/Explorer/AC_Explorer.controller";
        private const string ModelChildName = "CharacterModel_ThirdPerson";
        private const string WeaponSocketName = "WeaponSocket";
        private const string LocalPlayerBodyLayerName = "LocalPlayerBody";

        [MenuItem("Hellfire/Tools/Setup Player ThirdPerson Visual")]
        public static void RunSetup()
        {
            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ExplorerFbxPath);
            RuntimeAnimatorController controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ExplorerControllerPath);

            if (modelAsset == null)
            {
                EditorUtility.DisplayDialog("Lỗi", $"Không tìm thấy model: {ExplorerFbxPath}", "OK");
                return;
            }

            bool prefabUpdated = SetupPlayerPrefab(modelAsset, controller);
            bool offlineUpdated = SetupOfflinePlayerInScene(modelAsset, controller);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorUtility.DisplayDialog(
                "Setup Player ThirdPerson Visual",
                $"Hoàn tất!\n- Player.prefab: {(prefabUpdated ? "Đã cập nhật" : "Không tìm thấy / bỏ qua")}\n- Player_Offline (TestMap_phuoc): {(offlineUpdated ? "Đã cập nhật & lưu Scene" : "Không tìm thấy trong Scene")}",
                "OK");
        }

        private static bool SetupPlayerPrefab(GameObject modelAsset, RuntimeAnimatorController controller)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root == null) return false;

            try
            {
                ApplyVisualToPlayerRoot(root, modelAsset, controller);
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool SetupOfflinePlayerInScene(GameObject modelAsset, RuntimeAnimatorController controller)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.path != TargetScenePath)
            {
                activeScene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
            }

            GameObject offlinePlayer = GameObject.Find("Player_Offline");
            if (offlinePlayer == null) return false;

            ApplyVisualToPlayerRoot(offlinePlayer, modelAsset, controller);
            EditorUtility.SetDirty(offlinePlayer);
            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorSceneManager.SaveScene(activeScene);
            return true;
        }

        private static void ApplyVisualToPlayerRoot(GameObject root, GameObject modelAsset, RuntimeAnimatorController controller)
        {
            // 1. Ẩn MeshRenderer placeholder (Capsule) trên root nếu có
            MeshRenderer rootRenderer = root.GetComponent<MeshRenderer>();
            if (rootRenderer != null) rootRenderer.enabled = false;

            // 2. Tạo hoặc lấy CharacterModel_ThirdPerson
            Transform modelTransform = root.transform.Find(ModelChildName);
            if (modelTransform == null)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root.transform);
                instance.name = ModelChildName;
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale = Vector3.one;
                modelTransform = instance.transform;
            }
            else
            {
                modelTransform.localPosition = Vector3.zero;
            }

            // 3. Gắn Animator + Controller
            Animator anim = modelTransform.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = modelTransform.gameObject.AddComponent<Animator>();
            if (controller != null) anim.runtimeAnimatorController = controller;

            // 4. Tìm xương bàn tay phải & tạo WeaponSocket
            Transform rightHand = FindRightHandBone(anim, modelTransform);
            if (rightHand != null && rightHand.Find(WeaponSocketName) == null)
            {
                GameObject socket = new GameObject(WeaponSocketName);
                socket.transform.SetParent(rightHand, false);
                socket.transform.localPosition = Vector3.zero;
                socket.transform.localRotation = Quaternion.identity;
            }

            // 5. Cấu hình Camera cullingMask loại bỏ LocalPlayerBody
            int localBodyLayer = LayerMask.NameToLayer(LocalPlayerBodyLayerName);
            Camera cam = root.GetComponentInChildren<Camera>(true);
            if (cam != null && localBodyLayer >= 0)
            {
                cam.cullingMask &= ~(1 << localBodyLayer);
            }

            // 6. Gắn PlayerVisualAnimator
            if (root.GetComponent<PlayerVisualAnimator>() == null)
            {
                root.AddComponent<PlayerVisualAnimator>();
            }
        }

        private static Transform FindRightHandBone(Animator anim, Transform modelRoot)
        {
            if (anim != null && anim.isHuman)
            {
                Transform humanHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
                if (humanHand != null) return humanHand;
            }

            string[] candidateNames = { "RightHand", "Hand_R", "R_Hand", "hand_r", "mixamorig:RightHand" };
            foreach (Transform t in modelRoot.GetComponentsInChildren<Transform>(true))
            {
                for (int i = 0; i < candidateNames.Length; i++)
                {
                    if (t.name.Contains(candidateNames[i])) return t;
                }
            }
            return modelRoot;
        }
    }
}
