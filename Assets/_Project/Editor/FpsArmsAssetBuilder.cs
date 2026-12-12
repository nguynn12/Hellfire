using System;
using System.Collections.Generic;
using System.Linq;
using Hellfire.Combat;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Hellfire.EditorTools
{
    // Derives a small first-person skin from the imported Explorer. The FBX importer and remote rig stay intact.
    internal static class FpsArmsAssetBuilder
    {
        private const string Explorer = "Assets/_Project/Art/Characters/Player/Explorer";
        private const string Player = "Assets/_Project/Prefabs/Player.prefab";
        private const string MeshPath = Explorer + "/ExplorerFpsArmsMesh.asset";
        private const string RigPath = Explorer + "/ExplorerFpsArms.prefab";
        private static readonly string[] Chain = { "upper_arm", "forearm", "hand", "fingers", "thumb" };

        [MenuItem("HELLFIRE/Build Explorer FPS Arms")]
        public static void Build()
        {
            var source = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Explorer + "/Explorer.fbx"));
            var rig = new GameObject("ExplorerFpsArms");
            try
            {
                var skin = source.GetComponentInChildren<SkinnedMeshRenderer>();
                var mesh = CreateArms(skin, rig.transform, out var bones);
                var savedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
                if (savedMesh == null)
                {
                    AssetDatabase.CreateAsset(mesh, MeshPath);
                    savedMesh = mesh;
                }
                else
                {
                    EditorUtility.CopySerialized(mesh, savedMesh);
                    Object.DestroyImmediate(mesh);
                }

                var renderer = new GameObject("Explorer Gloves and Sleeves").AddComponent<SkinnedMeshRenderer>();
                renderer.transform.SetParent(rig.transform, false);
                renderer.sharedMesh = savedMesh;
                renderer.bones = bones;
                renderer.rootBone = rig.transform;
                renderer.quality = SkinQuality.Bone4;
                renderer.localBounds = new Bounds(new Vector3(0f, -.40f, .30f), new Vector3(2.25f, 1.85f, 2.15f));
                renderer.sharedMaterials = new[]
                {
                    AssetDatabase.LoadAssetAtPath<Material>(Explorer + "/M_Explorer_Surface.mat"),
                    AssetDatabase.LoadAssetAtPath<Material>(Explorer + "/M_Explorer_Armband.mat")
                };
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                rig.transform.localScale = Vector3.one * .83f;
                var savedRig = PrefabUtility.SaveAsPrefabAsset(rig, RigPath);
                InstallOnPlayer(savedRig);
                AssetDatabase.SaveAssets();
                Debug.Log($"[FPS_ARMS] {bones.Length} bones, {savedMesh.vertexCount} vertices, " +
                    $"{Enumerable.Range(0, savedMesh.subMeshCount).Sum(i => (long)savedMesh.GetIndexCount(i)) / 3} triangles. Explorer materials and UVs retained.");
            }
            finally
            {
                Object.DestroyImmediate(rig);
                Object.DestroyImmediate(source);
            }
        }

        private static Mesh CreateArms(SkinnedMeshRenderer skin, Transform rig, out Transform[] bones)
        {
            Mesh source = skin.sharedMesh;
            var oldBones = skin.bones;
            var bind = source.bindposes;
            var oldToNew = Enumerable.Repeat(-1, oldBones.Length).ToArray();
            var joints = new List<Transform>(10);
            Matrix4x4 meshSpace = skin.transform.localToWorldMatrix;
            foreach (string side in new[] { "R", "L" })
            {
                Transform parent = rig;
                Transform wrist = null;
                foreach (string segment in Chain)
                {
                    string boneName = segment + "." + side;
                    int index = Array.FindIndex(oldBones, bone => bone.name == boneName);
                    if (index < 0) throw new InvalidOperationException($"Explorer is missing {boneName}.");
                    Matrix4x4 rest = meshSpace * bind[index].inverse;
                    var bone = new GameObject(boneName).transform;
                    bone.SetParent(segment == "thumb" ? wrist : parent, false);
                    bone.SetPositionAndRotation(rest.GetColumn(3), rest.rotation);
                    if (segment == "hand") wrist = bone;
                    parent = bone;
                    oldToNew[index] = joints.Count;
                    joints.Add(bone);
                }
            }
            bones = joints.ToArray();

            Vector3[] oldVertices = source.vertices;
            Vector3[] oldNormals = source.normals;
            Vector4[] oldTangents = source.tangents;
            Vector2[] oldUv = source.uv;
            BoneWeight[] oldWeights = source.boneWeights;
            if (oldWeights.Length != oldVertices.Length || oldUv.Length != oldVertices.Length || source.subMeshCount != 2)
                throw new InvalidOperationException("Explorer's skin or material layout changed.");
            var weights = new BoneWeight?[oldVertices.Length];
            float lowestArmJoint = bones.Min(bone => bone.position.y);
            for (int i = 0; i < oldVertices.Length; i++)
            {
                // The full-body skin includes coat hem faces with finger influences in the imported bind pose.
                // Their disconnected island is below either glove's longest possible fingertip.
                if (meshSpace.MultiplyPoint3x4(oldVertices[i]).y < lowestArmJoint - .15f) continue;
                var w = oldWeights[i];
                var influences = new[] { (w.boneIndex0, w.weight0), (w.boneIndex1, w.weight1),
                    (w.boneIndex2, w.weight2), (w.boneIndex3, w.weight3) };
                var selected = influences.Where(x => x.Item2 > 0f && oldToNew[x.Item1] >= 0).ToArray();
                float contribution = selected.Sum(x => x.Item2);
                if (contribution >= .46f) weights[i] = Remap(selected, oldToNew, contribution);
            }

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var uv = new List<Vector2>();
            var finalWeights = new List<BoneWeight>();
            var mapped = Enumerable.Repeat(-1, oldVertices.Length).ToArray();
            var result = new Mesh { name = "ExplorerFpsArms", subMeshCount = source.subMeshCount };
            Matrix4x4 normalSpace = meshSpace.inverse.transpose;
            float handedness = Mathf.Sign(meshSpace.determinant);
            int Vertex(int old)
            {
                if (mapped[old] >= 0) return mapped[old];
                mapped[old] = vertices.Count;
                vertices.Add(meshSpace.MultiplyPoint3x4(oldVertices[old]));
                normals.Add(normalSpace.MultiplyVector(oldNormals[old]).normalized);
                if (oldTangents.Length == oldVertices.Length)
                {
                    Vector4 tangent = oldTangents[old];
                    Vector3 direction = meshSpace.MultiplyVector(tangent).normalized;
                    tangents.Add(new Vector4(direction.x, direction.y, direction.z, tangent.w * handedness));
                }
                uv.Add(oldUv[old]);
                finalWeights.Add(weights[old].Value);
                return mapped[old];
            }

            var sections = new List<int>[source.subMeshCount];
            for (int material = 0; material < sections.Length; material++)
            {
                var old = source.GetTriangles(material);
                var triangles = sections[material] = new List<int>();
                for (int index = 0; index < old.Length; index += 3)
                {
                    int a = old[index], b = old[index + 1], c = old[index + 2];
                    if (weights[a] == null || weights[b] == null || weights[c] == null) continue;
                    triangles.Add(Vertex(a));
                    triangles.Add(Vertex(b));
                    triangles.Add(Vertex(c));
                }
            }
            if (vertices.Count == 0) throw new InvalidOperationException("No Explorer sleeve or glove faces were retained.");
            result.SetVertices(vertices);
            result.SetNormals(normals);
            if (tangents.Count == vertices.Count) result.SetTangents(tangents);
            result.SetUVs(0, uv);
            result.bindposes = bones.Select(bone => bone.worldToLocalMatrix).ToArray();
            result.boneWeights = finalWeights.ToArray();
            for (int i = 0; i < sections.Length; i++) result.SetTriangles(sections[i], i, false);
            result.RecalculateBounds();
            return result;
        }

        private static BoneWeight Remap((int index, float weight)[] i, int[] map, float total)
        {
            var result = new BoneWeight { boneIndex0 = map[i[0].index], weight0 = i[0].weight / total };
            if (i.Length > 1) { result.boneIndex1 = map[i[1].index]; result.weight1 = i[1].weight / total; }
            if (i.Length > 2) { result.boneIndex2 = map[i[2].index]; result.weight2 = i[2].weight / total; }
            if (i.Length > 3) { result.boneIndex3 = map[i[3].index]; result.weight3 = i[3].weight / total; }
            return result;
        }

        private static void InstallOnPlayer(GameObject rig)
        {
            var root = PrefabUtility.LoadPrefabContents(Player);
            try
            {
                var view = root.GetComponentInChildren<WeaponViewmodelPresenter>(true);
                var presenter = view.GetComponent<FpsArmsPresenter>() ?? view.gameObject.AddComponent<FpsArmsPresenter>();
                var serialized = new SerializedObject(presenter);
                serialized.FindProperty("_armsPrefab").objectReferenceValue = rig;
                var grips = serialized.FindProperty("_grips");
                grips.arraySize = 4;

                SetGrip(grips.GetArrayElementAtIndex(0), new Vector3(.29f, .48f, -.69f),
                    new Vector3(-.34f, .61f, -.53f), new Vector3(-.20f, .095f, .055f),
                    new Vector3(-40f, 32f, 24f), 69f, 50f, new Vector3(.55f, .28f, .6f), 0f,
                    Curve((.01f, 0f), (.27f, .92f), (.50f, .38f), (.68f, 1f), (.96f, 0f)));
                SetGrip(grips.GetArrayElementAtIndex(1), new Vector3(.044f, -.236f, -.112f),
                    new Vector3(-.055f, -.285f, .228f), new Vector3(-.065f, -.035f, -.13f),
                    new Vector3(22f, -26f, 19f), 70f, 47f, new Vector3(.55f, .12f, .75f), .066f,
                    Curve((.10f, 0f), (.34f, 1f), (.64f, .76f), (.90f, 0f)));
                SetGrip(grips.GetArrayElementAtIndex(2), new Vector3(.054f, -.278f, -.117f),
                    new Vector3(-.073f, -.383f, .182f), new Vector3(-.118f, .035f, -.105f),
                    new Vector3(18f, -24f, 22f), 72f, 50f, new Vector3(.64f, .14f, .62f), .119f,
                    Curve((.11f, 0f), (.40f, 1f), (.57f, .83f), (.94f, 0f)));
                SetGrip(grips.GetArrayElementAtIndex(3), new Vector3(.044f, -.221f, -.103f),
                    new Vector3(-.038f, -.232f, .212f), new Vector3(-.073f, -.016f, -.13f),
                    new Vector3(29f, -21f, 18f), 72f, 48f, new Vector3(.58f, .10f, .75f), .073f,
                    Curve((.15f, 0f), (.39f, 1f), (.60f, .74f), (.91f, 0f)));
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, Player);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static AnimationCurve Curve(params (float time, float value)[] points) =>
            new(points.Select(p => new Keyframe(p.time, p.value, 0f, 0f)).ToArray());

        private static void SetGrip(SerializedProperty profile, Vector3 wrist, Vector3 support, Vector3 offset,
            Vector3 turn, float mainCurl, float supportCurl, Vector3 supportDirection, float hipLift, AnimationCurve curve)
        {
            profile.FindPropertyRelative("MainWrist").vector3Value = wrist;
            profile.FindPropertyRelative("MainFingerDirection").vector3Value = new Vector3(-.13f, .20f, 1f);
            profile.FindPropertyRelative("MainPalmBack").vector3Value = new Vector3(1f, .12f, -.1f);
            profile.FindPropertyRelative("SupportWrist").vector3Value = support;
            profile.FindPropertyRelative("SupportFingerDirection").vector3Value = supportDirection;
            profile.FindPropertyRelative("SupportPalmBack").vector3Value = new Vector3(-.3f, -1f, .18f);
            profile.FindPropertyRelative("ReleaseOffset").vector3Value = offset;
            profile.FindPropertyRelative("ReleaseRotation").vector3Value = turn;
            profile.FindPropertyRelative("MainCurl").floatValue = mainCurl;
            profile.FindPropertyRelative("SupportCurl").floatValue = supportCurl;
            profile.FindPropertyRelative("HipLift").floatValue = hipLift;
            profile.FindPropertyRelative("Release").animationCurveValue = curve;
        }
    }
}
