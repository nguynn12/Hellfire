using System;
using System.Linq;
using System.IO;
using Hellfire.Combat;
using Hellfire.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Hellfire.Editor
{
    public static class ExcavationPlayerSetup
    {
        private const string Art = "Assets/_Project/Art/Characters/Player/TacticalSoldier/";
        private const string SoldierPath = Art + "Anim_Idle_MIL_R5.fbx";
        private const string SoldierClips = "Assets/SciFi_Space_Soldier/Resources/Space_Soldier/Meshes/";

        [InitializeOnLoadMethod]
        private static void RunRequestedUpdate()
        {
            const string request = "Temp/InstallExcavationPlayer.request";
            if (!File.Exists(request)) return;
            EditorApplication.update += ApplyWhenReady;

            void ApplyWhenReady()
            {
                if (EditorApplication.isCompiling) return;
                if (EditorApplication.isPlaying)
                {
                    EditorApplication.isPlaying = false;
                    return;
                }
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                EditorApplication.update -= ApplyWhenReady;
                File.Delete(request);
                InstallAndTest();
            }
        }

        [MenuItem("Hellfire/Maps/Install Excavation Player Views")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("Stop Play Mode and save the current scene first.");

            if (SceneManager.GetActiveScene().path != ExcavationMapBuilder.ScenePath)
                ExcavationMapBuilder.OpenBuilt();

            var run = Object.FindFirstObjectByType<ExcavationRunController>();
            Configure(run.PlayerRoot.gameObject);
            EditorSceneManager.SaveScene(run.gameObject.scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[ExcavationPlayer] Saved tactical soldier and matching Saiga views.");
        }

        public static void InstallAndTest()
        {
            Install();
            ExcavationExpansionQA.Run();
        }

        public static void Configure(GameObject player)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(SoldierPath);
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.SaveAndReimport();
            }

            var camera = player.GetComponentInChildren<Camera>(true);
            camera.nearClipPlane = .035f;
            camera.transform.localPosition = Vector3.zero;
            var weapon = player.GetComponent<WeaponController>();
            var viewmodel = camera.transform.Find("WeaponViewmodel");
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(FPSArmsSaigaSetup.PlayerPath)
                .GetComponentInChildren<FPSArmsSaigaAnimator>(true);
            var saiga = viewmodel.Find("SaigaAnimatedModel");
            if (saiga == null)
            {
                var copy = Object.Instantiate(source.Animator.gameObject, viewmodel);
                copy.name = "SaigaAnimatedModel";
                saiga = copy.transform;
                saiga.SetLocalPositionAndRotation(source.Animator.transform.localPosition, source.Animator.transform.localRotation);
                saiga.localScale = source.Animator.transform.localScale;
            }
            foreach (Transform child in viewmodel) child.gameObject.SetActive(child == saiga);
            if (!viewmodel.TryGetComponent<FPSArmsSaigaAnimator>(out var adapter))
                adapter = viewmodel.gameObject.AddComponent<FPSArmsSaigaAnimator>();
            EditorUtility.CopySerialized(source, adapter);
            adapter.Weapon = weapon;
            adapter.Character = player.GetComponent<CharacterController>();
            adapter.Animator = saiga.GetComponent<Animator>();
            var sleeves = AssetDatabase.LoadAssetAtPath<Mesh>(
                "Assets/_Project/Art/Characters/Player/FPSArmsSaiga/ExcavationFittedSleeves.asset");
            var arms = saiga.Find("arms");
            if (sleeves != null && arms != null && arms.TryGetComponent<SkinnedMeshRenderer>(out var armRenderer))
                armRenderer.sharedMesh = sleeves;

            var sourceAds = new SerializedObject(source.GetComponent<WeaponAimDownSights>());
            var ads = new SerializedObject(viewmodel.GetComponent<WeaponAimDownSights>());
            ads.FindProperty("_hipPosition").vector3Value = new Vector3(.15f, -.23f, .54f);
            ads.FindProperty("_hipRotation").vector3Value = new Vector3(0f, -8f, 0f);
            ads.FindProperty("_pistolHipOffset").vector3Value = new Vector3(-.04f, .065f, .065f);
            ads.CopyFromSerializedProperty(sourceAds.FindProperty("_adsRotation"));
            ads.ApplyModifiedPropertiesWithoutUndo();

            var old = player.transform.Find("PolygonR_Soldier");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var body = player.transform.Find("Tactical_Soldier")?.gameObject;
            if (body == null)
            {
                body = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPath), player.transform);
                body.name = "Tactical_Soldier";
                body.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }

            var animator = body.GetComponent<Animator>();
            if (animator == null || !animator.isHuman)
                throw new InvalidOperationException("The tactical soldier did not import as Humanoid.");
            animator.runtimeAnimatorController = GetSoldierController();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            AssignMaterials(body);
            var renderers = body.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            if (bounds.size.y > .1f)
            {
                body.transform.localScale *= 1.78f / bounds.size.y;
                bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                body.transform.position += Vector3.up * (player.transform.position.y - bounds.min.y);
            }
            foreach (var collider in body.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            var oldBody = player.transform.Find("PlayerBodyMesh");
            if (oldBody != null)
                foreach (var renderer in oldBody.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;

            var fpsMuzzle = FindChild(saiga, "Saiga_Muzzle");
            var worldGun = CreateWorldGun(player.transform, saiga, fpsMuzzle, camera.transform, out var worldMuzzle);
            if (!player.TryGetComponent<ExcavationPlayerView>(out var view))
                view = player.AddComponent<ExcavationPlayerView>();
            SetReference(view, "viewCamera", camera);
            SetReference(view, "firstPersonModel", saiga.gameObject);
            SetReference(view, "soldier", animator);
            SetReference(view, "worldGun", worldGun);
            SetReference(view, "firstPersonMuzzle", fpsMuzzle);
            SetReference(view, "worldMuzzle", worldMuzzle);
            SetReference(weapon, "_weaponMuzzlePoint", fpsMuzzle);
            if (player.TryGetComponent<WeaponVisualEffects>(out var effects))
                SetReference(effects, "_muzzlePoint", fpsMuzzle);
        }

        private static void AssignMaterials(GameObject body)
        {
            var textures = AssetDatabase.FindAssets("t:Texture2D", new[] { Art + "Textures" })
                .Select(AssetDatabase.GUIDToAssetPath).ToArray();
            var prefixes = new System.Collections.Generic.Dictionary<string, string>
            {
                ["Mil_Suit_R5"] = "Mil_Suit_R5",
                ["Mil_Suit_R5_Head"] = "Mil_Suit_R5_Head",
                ["Mil_Suit_Pads__R5"] = "Mil_Suit_Pads__R5",
                ["Mil_Suit_R5_Puches"] = "Mil_Suit_R5_Puches",
                ["Mil_Suit_R5__Plate"] = "Mil_Suit_R5__Plate",
                ["GreenCap"] = "Cap",
                ["HeadphonesT"] = "Headphones"
            };
            foreach (var renderer in body.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterials = renderer.sharedMaterials.Select(source =>
                {
                    if (source == null || !prefixes.TryGetValue(source.name, out string prefix)) return source;
                    string path = Art + source.name + ".mat";
                    var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (material != null) return material;
                    material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    var albedo = textures.FirstOrDefault(t => Path.GetFileNameWithoutExtension(t)
                        .Equals(prefix + "_albedo", StringComparison.OrdinalIgnoreCase));
                    var normal = textures.FirstOrDefault(t => Path.GetFileNameWithoutExtension(t)
                        .Equals(prefix + "_normal", StringComparison.OrdinalIgnoreCase));
                    if (albedo != null) material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(albedo));
                    if (normal != null)
                    {
                        var importer = (TextureImporter)AssetImporter.GetAtPath(normal);
                        if (importer.textureType != TextureImporterType.NormalMap)
                        {
                            importer.textureType = TextureImporterType.NormalMap;
                            importer.SaveAndReimport();
                        }
                        material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
                        material.EnableKeyword("_NORMALMAP");
                    }
                    material.SetColor("_BaseColor", prefix == "Mil_Suit_R5" ? new Color(.67f,.70f,.63f) : Color.white);
                    material.SetFloat("_Smoothness", .25f);
                    AssetDatabase.CreateAsset(material, path);
                    return material;
                }).ToArray();
            }
        }

        private static AnimatorController GetSoldierController()
        {
            const string path = Art + "TacticalRifleShoulder.controller";
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null) return existing;
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            var machine = controller.layers[0].stateMachine;
            var locomotion = machine.AddState("Rifle locomotion");
            machine.defaultState = locomotion;
            var blend = new BlendTree { name = "Rifle locomotion", blendParameter = "Speed", useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(blend, controller);
            locomotion.motion = blend;
            blend.AddChild(Clip("Anims_Inplace/Soldier@Rifle_Aiming_Idle"), 0);
            blend.AddChild(Clip("Anims_Inplace/Soldier@Rifle_Aiming_Walk_F"), 3);
            blend.AddChild(Clip("Anims_Inplace/Soldier@Rifle_Run_F"), 6);
            var upperBody = new AvatarMask { name = "Tactical rifle upper body" };
            for (int part = 0; part < (int)AvatarMaskBodyPart.LastBodyPart; part++)
                upperBody.SetHumanoidBodyPartActive((AvatarMaskBodyPart)part, false);
            foreach (var part in new[] { AvatarMaskBodyPart.Body, AvatarMaskBodyPart.LeftArm,
                         AvatarMaskBodyPart.RightArm, AvatarMaskBodyPart.LeftFingers, AvatarMaskBodyPart.RightFingers })
                upperBody.SetHumanoidBodyPartActive(part, true);
            AssetDatabase.AddObjectToAsset(upperBody, controller);

            controller.AddLayer("Weapon actions");
            var layers = controller.layers;
            var actionLayer = layers[1];
            actionLayer.avatarMask = upperBody;
            actionLayer.defaultWeight = 1;
            controller.layers = layers;
            var actionMachine = actionLayer.stateMachine;
            var neutral = actionMachine.AddState("No action");
            actionMachine.defaultState = neutral;
            AddAction("Shoot", "Anims_Partial/Soldier@Rifle_Aiming_Shoot");
            AddAction("Reload", "Anims_Partial/Soldier@Rifle_Reload");
            return controller;

            void AddAction(string name, string file)
            {
                controller.AddParameter(name, AnimatorControllerParameterType.Trigger);
                var state = actionMachine.AddState(name);
                state.motion = Clip(file);
                state.writeDefaultValues = false;
                var start = neutral.AddTransition(state);
                start.hasExitTime = false;
                start.duration = .04f;
                start.AddCondition(AnimatorConditionMode.If, 0, name);
                var finish = state.AddTransition(neutral);
                finish.hasExitTime = true;
                finish.exitTime = .95f;
                finish.duration = .08f;
            }
        }

        private static AnimationClip Clip(string file) => AssetDatabase.LoadAllAssetsAtPath(SoldierClips + file + ".FBX")
            .OfType<AnimationClip>().First(clip => !clip.name.StartsWith("__"));

        private static Transform CreateWorldGun(Transform player, Transform saiga, Transform fpsMuzzle, Transform camera, out Transform muzzle)
        {
            var existing = player.Find("World_Saiga");
            if (existing != null)
            {
                muzzle = existing.Find("Muzzle");
                return existing;
            }
            var meshRenderer = FindChild(saiga, "Box001_low").GetComponent<SkinnedMeshRenderer>();
            var grip = FindChild(saiga, "Hand_R");
            var meshPath = Art + "SaigaWorldMesh.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            Quaternion frame = Quaternion.LookRotation(camera.forward, camera.up);
            var inverse = Quaternion.Inverse(frame);
            if (mesh == null)
            {
                mesh = new Mesh { name = "Saiga world weapon" };
                meshRenderer.BakeMesh(mesh);
                var vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++)
                    vertices[i] = inverse * (meshRenderer.transform.TransformPoint(vertices[i]) - grip.position);
                mesh.vertices = vertices;
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, meshPath);
            }
            var gun = new GameObject("World_Saiga");
            gun.transform.SetParent(player, false);
            gun.AddComponent<MeshFilter>().sharedMesh = mesh;
            gun.AddComponent<MeshRenderer>().sharedMaterials = meshRenderer.sharedMaterials;
            muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(gun.transform, false);
            muzzle.localPosition = inverse * (fpsMuzzle.position - grip.position);
            gun.SetActive(false);
            return gun.transform;
        }

        private static Transform FindChild(Transform root, string name) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(child => child.name == name);

        private static void SetReference(Object target, string name, Object value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(name).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
