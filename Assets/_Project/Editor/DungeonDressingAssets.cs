using System;
using Hellfire.Dungeon;
using Hellfire.Items;
using Hellfire.Player;
using UnityEditor;
using UnityEngine;

namespace Hellfire.EditorTools
{
    internal static class DungeonDressingAssets
    {
        private const string Art = "Assets/_Project/Art/GameplayVisuals/";
        private const string Pickup = "Assets/_Project/Prefabs/ItemPickup.prefab";

        [MenuItem("HELLFIRE/Configure Dungeon Dressing Assets")]
        public static void Configure()
        {
            foreach (string biome in new[] { "Lava", "Ice" })
            {
                var set = AssetDatabase.LoadAssetAtPath<DungeonArtSet>(Art + biome + ".asset");
                string path = Art + biome + "_Dressing.asset";
                var profile = AssetDatabase.LoadAssetAtPath<DungeonDressingProfile>(path);
                if (profile == null)
                {
                    profile = ScriptableObject.CreateInstance<DungeonDressingProfile>();
                    AssetDatabase.CreateAsset(profile, path);
                }
                set.Dressing = profile;
                EditorUtility.SetDirty(set);
            }
            BindWeaponDisplays();
            AssetDatabase.SaveAssets();
        }

        private static void BindWeaponDisplays()
        {
            var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player.prefab");
            var world = new SerializedObject(player.GetComponent<PlayerWorldPresentation>());
            var sources = world.FindProperty("_weapons");
            var root = PrefabUtility.LoadPrefabContents(Pickup);
            try
            {
                var pickup = new SerializedObject(root.GetComponent<ItemPickup>());
                var displays = pickup.FindProperty("_weaponDisplays");
                displays.arraySize = sources.arraySize;
                for (int i = 0; i < sources.arraySize; i++)
                {
                    var source = sources.GetArrayElementAtIndex(i);
                    var target = displays.GetArrayElementAtIndex(i);
                    var model = (GameObject)source.FindPropertyRelative("Model").objectReferenceValue;
                    var filter = model.GetComponentInChildren<MeshFilter>(true);
                    if (filter == null || filter.sharedMesh == null || filter.sharedMesh.subMeshCount != 1)
                        throw new InvalidOperationException($"Expected a single reduced pickup mesh for {model.name}.");
                    target.FindPropertyRelative("Weapon").objectReferenceValue = source.FindPropertyRelative("Data").objectReferenceValue;
                    target.FindPropertyRelative("Mesh").objectReferenceValue = filter.sharedMesh;
                    target.FindPropertyRelative("Material").objectReferenceValue = filter.GetComponent<MeshRenderer>().sharedMaterial;
                    var mount = model.transform.parent;
                    target.FindPropertyRelative("Rotation").quaternionValue = Quaternion.Inverse(mount.rotation) * filter.transform.rotation;
                    Debug.Log($"[DRESS_ASSET] {model.name} mesh={filter.sharedMesh.name} vertices={filter.sharedMesh.vertexCount}");
                }
                pickup.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, Pickup);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
