using Hellfire.Dungeon;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class AssignRoomGateAudio
{
    private const string AudioFolder = "Assets/_Project/Audio";
    private const string ClipName = "sectionsound-portcullis-close-143941";

    [MenuItem("Tools/Hellfire/Assign RoomGate Close Audio")]
    public static void AssignCloseAudio()
    {
        string[] guids = AssetDatabase.FindAssets(ClipName + " t:AudioClip", new[] { AudioFolder });
        if (guids == null || guids.Length == 0)
        {
            Debug.LogError($"[AssignRoomGateAudio] AudioClip '{ClipName}' not found in '{AudioFolder}'.");
            return;
        }

        string clipPath = AssetDatabase.GUIDToAssetPath(guids[0]);
        AudioClip closeClip = AssetDatabase.LoadAssetAtPath<AudioClip>(clipPath);
        if (closeClip == null)
        {
            Debug.LogError($"[AssignRoomGateAudio] Failed to load AudioClip at '{clipPath}'.");
            return;
        }

        // 1. Update RoomGate prefabs in Assets/_Project
        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project" });
        int updatedPrefabs = 0;
        foreach (string pGuid in prefabGuids)
        {
            string pPath = AssetDatabase.GUIDToAssetPath(pGuid);
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(pPath);
            if (asset == null || asset.GetComponentInChildren<NetworkedRoomGate>(true) == null) continue;

            GameObject root = PrefabUtility.LoadPrefabContents(pPath);
            try
            {
                foreach (NetworkedRoomGate gate in root.GetComponentsInChildren<NetworkedRoomGate>(true))
                {
                    AssignGateClip(gate, closeClip, false);
                }
                PrefabUtility.SaveAsPrefabAsset(root, pPath);
                updatedPrefabs++;
                Debug.Log($"[AssignRoomGateAudio] Updated Prefab: {pPath}");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // 2. Update all NetworkedRoomGate instances in the active Scene
        NetworkedRoomGate[] sceneGates = Object.FindObjectsByType<NetworkedRoomGate>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int updatedSceneGates = 0;
        foreach (NetworkedRoomGate gate in sceneGates)
        {
            AssignGateClip(gate, closeClip, true);
            updatedSceneGates++;
            Debug.Log($"[AssignRoomGateAudio] Assigned '{closeClip.name}' to Scene gate: {gate.gameObject.name}");
        }

        if (updatedSceneGates > 0)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[AssignRoomGateAudio] Done. Prefabs updated={updatedPrefabs}, Scene gates updated={updatedSceneGates}.");
    }

    private static void AssignGateClip(NetworkedRoomGate gate, AudioClip closeClip, bool recordUndo)
    {
        if (recordUndo) Undo.RecordObject(gate, "Assign RoomGate Close Audio");

        SerializedObject so = new SerializedObject(gate);
        SerializedProperty slamProp = so.FindProperty("sfxGateSlam");
        if (slamProp != null && slamProp.objectReferenceValue == null)
        {
            slamProp.objectReferenceValue = closeClip;
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        AudioSource audio = gate.GetComponent<AudioSource>();
        if (audio != null)
        {
            if (recordUndo) Undo.RecordObject(audio, "Configure RoomGate AudioSource");
            audio.playOnAwake = false;
            audio.spatialBlend = 1.0f;
            if (recordUndo && PrefabUtility.IsPartOfPrefabInstance(audio))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(audio);
            }
        }

        if (recordUndo && PrefabUtility.IsPartOfPrefabInstance(gate))
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(gate);
        }
    }
}
