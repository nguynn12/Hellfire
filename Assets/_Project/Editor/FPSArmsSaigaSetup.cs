#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Hellfire.Combat;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Hellfire.Editor
{
    public static class FPSArmsSaigaSetup
    {
        private const string ModelPath = "Assets/_Project/Art/Characters/Player/FPSArmsSaiga/Arm_saiga_remake.fbx";
        private const string AnimationDir = "Assets/_Project/Art/Characters/Player/FPSArmsSaiga/PlayerTestAnimations";
        public const string PlayerPath = "Assets/_Project/Prefabs/Testing/Player_Saiga_Test.prefab";
        public static void Integrate()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play first");
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.path != "Assets/_Project/Scenes/TestZombieShowcase.unity" || scene.isDirty)
                throw new InvalidOperationException("Open the saved Showcase scene first");
            if (File.Exists(PlayerPath)) throw new InvalidOperationException("Saiga player already exists; refusing to overwrite");
            var player = GameObject.Find("Player_Test");
            Undo.RegisterFullObjectHierarchyUndo(player, "Integrate FPS Saiga on test player");
            var camera = player.GetComponentInChildren<Camera>(true);
            camera.transform.localPosition = Vector3.zero;camera.transform.localRotation = Quaternion.identity;camera.nearClipPlane=.025f;
            var pivot = camera.transform.Find("WeaponViewmodel");
            pivot.gameObject.SetActive(true);
            var aimSetup=new SerializedObject(pivot.GetComponent<WeaponAimDownSights>());
            aimSetup.FindProperty("_hipPosition").vector3Value=new Vector3(.16f, -.21f, .50f);
            aimSetup.FindProperty("_hipRotation").vector3Value = new Vector3(0f, -13f, 0f);
            aimSetup.FindProperty("_adsRotation").vector3Value=new Vector3(0,7.5f,0);aimSetup.ApplyModifiedPropertiesWithoutUndo();
            var oldGun = pivot.Find("RifleMesh");if(oldGun!=null)oldGun.gameObject.SetActive(false);
            var sourceClips = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>().Where(c=>!c.name.StartsWith("__")).ToArray();
            Directory.CreateDirectory(AnimationDir);AssetDatabase.Refresh();
            var controller = AnimatorController.CreateAnimatorControllerAtPath(AnimationDir+"/FPSArms_Saiga.controller");
            controller.AddParameter("ActionSpeed",AnimatorControllerParameterType.Float);
            var sm=controller.layers[0].stateMachine;
            foreach(var source in sourceClips)
            {
                var clip=Object.Instantiate(source);clip.name=source.name.Split('|').Last();
                bool loop=clip.name.Contains("Walk")||clip.name.Contains("Run")||clip.name.Contains("Idle");
                var settings=AnimationUtility.GetAnimationClipSettings(clip);settings.loopTime=loop;AnimationUtility.SetAnimationClipSettings(clip,settings);
                AssetDatabase.CreateAsset(clip,AnimationDir+"/"+clip.name+".anim");
                var state=sm.AddState(clip.name);state.motion=clip;
                if(clip.name=="Saiga_Idle")sm.defaultState=state;
                if(!loop){state.speedParameter="ActionSpeed";state.speedParameterActive=true;}
            }
            controller.parameters=new[]{new AnimatorControllerParameter{name="ActionSpeed",type=AnimatorControllerParameterType.Float,defaultFloat=1}};
            var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath),pivot);
            model.name="SaigaAnimatedModel";
            sourceClips.First(c=>c.name.EndsWith("Saiga_Idle")).SampleAnimation(model,0);
            var authoredCamera=model.GetComponentInChildren<Camera>(true);
            if(authoredCamera==null)throw new InvalidOperationException("Source FPS camera missing");
            Vector3 cameraPoint=pivot.InverseTransformPoint(authoredCamera.transform.position);
            model.transform.localPosition=-new Vector3(0,-.14f,.38f)-cameraPoint+new Vector3(-.01f,.03f,0);
            model.transform.localRotation=Quaternion.identity;model.transform.localScale=Vector3.one;
            foreach(var c in model.GetComponentsInChildren<Camera>(true))c.enabled=false;
            foreach(var light in model.GetComponentsInChildren<Light>(true))light.enabled=false;
            foreach(var listener in model.GetComponentsInChildren<AudioListener>(true))listener.enabled=false;
            int viewLayer=LayerMask.NameToLayer("Viewmodel");
            foreach(var t in model.GetComponentsInChildren<Transform>(true))if(viewLayer>=0)t.gameObject.layer=viewLayer;
            foreach(var renderer in model.GetComponentsInChildren<Renderer>(true)){renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;}
            var animator=model.GetComponent<Animator>();if(animator==null)animator=model.AddComponent<Animator>();
            animator.runtimeAnimatorController=controller;animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            var weapon=player.GetComponent<WeaponController>();
            var adapter=pivot.gameObject.AddComponent<FPSArmsSaigaAnimator>();adapter.Weapon=weapon;adapter.Character=player.GetComponent<CharacterController>();adapter.Animator=animator;
            adapter.FireClipLength=sourceClips.First(c=>c.name.EndsWith("Saiga_Fire")).length;
            adapter.FastReloadLength=sourceClips.First(c=>c.name.EndsWith("Saiga_Reload_Fast")).length;
            adapter.FullReloadLength=sourceClips.First(c=>c.name.EndsWith("Saiga_Reload_Full")).length;
            // Keep camera recoil; the authored Fire clip alone supplies the visual gun kick.
            var oldRecoil=pivot.GetComponent<WeaponRecoil>();
            if(oldRecoil!=null)
            {
                var recoilGo=new GameObject("SaigaCameraRecoil");recoilGo.transform.SetParent(camera.transform,false);
                UnityEditorInternal.ComponentUtility.CopyComponent(oldRecoil);UnityEditorInternal.ComponentUtility.PasteComponentAsNew(recoilGo);
                Object.DestroyImmediate(oldRecoil);
                Set(pivot.GetComponent<WeaponMotionCoordinator>(),"_recoilComponent",null);
            }
            var muzzle=new GameObject("Saiga_Muzzle");muzzle.transform.SetParent(model.transform,false);muzzle.transform.localPosition=new Vector3(.075f,.19f,.61f);
            var gunBone=model.transform.Find("Rig/Saiga");if(gunBone!=null)muzzle.transform.SetParent(gunBone,true);
            Set(weapon,"_weaponMuzzlePoint",muzzle.transform);Set(weapon,"_playerCamera",camera);
            var fx=player.GetComponent<WeaponVisualEffects>();if(fx==null)fx=player.AddComponent<WeaponVisualEffects>();
            Set(fx,"_weaponController",weapon);Set(fx,"_muzzlePoint",muzzle.transform);Set(fx,"_audioSource",player.GetComponent<AudioSource>());
            PrefabUtility.SaveAsPrefabAssetAndConnect(player,PlayerPath,InteractionMode.AutomatedAction);
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Debug.Log("[FPSArms] Saved separate test player and existing Showcase; source model and source player prefab unchanged");
        }
        private static void Set(Object target,string property,Object value)
        {
            var so=new SerializedObject(target);var field=so.FindProperty(property);if(field==null)throw new MissingFieldException(property);
            field.objectReferenceValue=value;so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
