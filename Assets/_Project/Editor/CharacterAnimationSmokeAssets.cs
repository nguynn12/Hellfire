using System;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Hellfire.EditorTools
{
    internal static class CharacterAnimationSmokeAssets
    {
        private const string Source = "Assets/_Project/Art/Characters/Player/FPSArmsSaiga";
        private const string Parent = "Assets/_Project";
        private const string Folder = "__CharacterAnimationSmokeBuild";
        private const string TestRoot = Parent + "/" + Folder;

        internal static void Build(out string generatedPath)
        {
            generatedPath = null;
            if (Environment.GetEnvironmentVariable("HELLFIRE_QA_BUILD_CHARACTER_RIG") != "1") return;
            if (System.IO.Directory.Exists(TestRoot))
                throw new InvalidOperationException("Character rig smoke fixture directory already exists.");

            AssetDatabase.CreateFolder(Parent, Folder);
            generatedPath = TestRoot;
            AssetDatabase.CreateFolder(TestRoot, "Resources");

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Source + "/Arm_saiga_remake.fbx");
            if (model == null) throw new InvalidOperationException("Missing Saiga arm source.");
            var fixture = UnityEngine.Object.Instantiate(model);
            try
            {
                foreach (var camera in fixture.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
                foreach (var listener in fixture.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
                var controller = AnimatorController.CreateAnimatorControllerAtPath(TestRoot + "/Probe.controller");
                foreach (string parameter in new[] { "MoveX", "MoveY", "MoveSpeed", "Windup" })
                    controller.AddParameter(parameter, AnimatorControllerParameterType.Float);
                foreach (string parameter in new[] { "Downed", "Dead" })
                    controller.AddParameter(parameter, AnimatorControllerParameterType.Bool);
                foreach (string parameter in new[] { "Attack", "Hit", "Revive", "Telegraph", "PhaseChange" })
                    controller.AddParameter(parameter, AnimatorControllerParameterType.Trigger);

                var stateMachine = controller.layers[0].stateMachine;
                var idle = stateMachine.AddState("Idle");
                var run = stateMachine.AddState("Run");
                var fire = stateMachine.AddState("Fire");
                idle.motion = LoadClip("Saiga_Idle");
                run.motion = LoadClip("Saiga_Run");
                fire.motion = LoadClip("Saiga_Fire");
                stateMachine.defaultState = idle;
                idle.AddTransition(run, false).AddCondition(AnimatorConditionMode.Greater, .1f, "MoveSpeed");
                run.AddTransition(idle, false).AddCondition(AnimatorConditionMode.Less, .07f, "MoveSpeed");
                var attack = stateMachine.AddAnyStateTransition(fire);
                attack.canTransitionToSelf = false;
                attack.duration = .03f;
                attack.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                fire.AddTransition(idle, true).exitTime = .85f;

                var animator = fixture.GetComponent<Animator>();
                if (animator == null) animator = fixture.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                if (animator.avatar == null || !animator.avatar.isValid)
                {
                    animator.avatar = AvatarBuilder.BuildGenericAvatar(fixture, "");
                    animator.avatar.name = "Saiga QA Generic Avatar";
                    AssetDatabase.AddObjectToAsset(animator.avatar, controller);
                }
                if (!animator.avatar.isValid || fixture.GetComponentInChildren<SkinnedMeshRenderer>() == null)
                    throw new InvalidOperationException("Saiga fixture is missing a valid Generic Avatar or skinned mesh.");

                AssetDatabase.SaveAssets();
                PrefabUtility.SaveAsPrefabAsset(fixture, TestRoot + "/Resources/HellfireCharacterRigSmoke.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(fixture);
            }
        }

        private static AnimationClip LoadClip(string name) =>
            AssetDatabase.LoadAssetAtPath<AnimationClip>(Source + "/PlayerTestAnimations/" + name + ".anim") ??
            throw new InvalidOperationException("Missing animation fixture clip " + name);
    }
}
