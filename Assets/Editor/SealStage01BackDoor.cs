using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Hellfire.EditorTools
{
    public static class SealStage01BackDoor
    {
        private const string TargetScenePath = "Assets/_Project/Scenes/TestMap_phuoc.unity";
        private const string SealWallName = "Stage01_BackDoor_SealWall";

        [MenuItem("Hellfire/Tools/Seal Stage 01 Back Door")]
        public static void RunSeal()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.path != TargetScenePath)
            {
                activeScene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
            }

            GameObject stage01 = GameObject.Find("Stage_01_StartCorridor");
            if (stage01 == null)
            {
                EditorUtility.DisplayDialog("Lỗi", "Không tìm thấy GameObject 'Stage_01_StartCorridor' trong TestMap_phuoc.unity.", "OK");
                return;
            }

            if (stage01.transform.Find(SealWallName) != null)
            {
                EditorUtility.DisplayDialog("Thông báo", "Ô cửa sau của Phòng 1 đã được bịt kín trước đó.", "OK");
                return;
            }

            // Tìm DoorAnchor_In nếu có để đặt tường bịt đúng vị trí cửa sau
            Transform anchorIn = stage01.transform.Find("DoorAnchor_In");
            GameObject sealWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sealWall.name = SealWallName;
            sealWall.transform.SetParent(stage01.transform, false);

            if (anchorIn != null)
            {
                sealWall.transform.localPosition = anchorIn.localPosition + new Vector3(0f, 2.0f, 0f);
                sealWall.transform.localRotation = anchorIn.localRotation;
            }
            else
            {
                sealWall.transform.localPosition = new Vector3(0f, 2.0f, -6f);
                sealWall.transform.localRotation = Quaternion.identity;
            }

            sealWall.transform.localScale = new Vector3(4.2f, 4.0f, 0.4f);

            // Gắn material đồng bộ với CustomRooms nếu tìm thấy
            Material wallMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/CustomRooms/Mat_Example_Misc.mat");
            if (wallMat == null)
                wallMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/CustomRooms/Mat_CustomRoof.mat");

            if (wallMat != null)
            {
                Renderer r = sealWall.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = wallMat;
            }

            EditorUtility.SetDirty(stage01);
            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorSceneManager.SaveScene(activeScene);

            EditorUtility.DisplayDialog(
                "Seal Stage 01 Back Door",
                "Đã tạo tường bịt kín ô cửa sau của Stage_01_StartCorridor và lưu Scene!",
                "OK");
        }
    }
}
