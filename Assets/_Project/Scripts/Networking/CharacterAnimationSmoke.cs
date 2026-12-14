#if HELLFIRE_PHASE1_SMOKE
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Hellfire.Player;
using Hellfire.Presentation;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Hellfire.Networking
{
    internal sealed partial class PhaseOneLoopbackSmoke
    {
        private IEnumerator CheckCharacterAnimationRig()
        {
            var fixture = Resources.Load<GameObject>("HellfireCharacterRigSmoke");
            if (fixture == null) { Fail("Character rig smoke build is missing its fixture"); yield break; }

            var local = NetworkManager.Singleton.LocalClient.PlayerObject;
            var playerCamera = local.GetComponent<PlayerMovement>().PlayerCamera;
            var originalViewmodel = playerCamera.transform.Find("WeaponViewmodel")?.gameObject;
            bool restoreViewmodel = originalViewmodel != null && originalViewmodel.activeSelf;
            var stage = new GameObject("QA skinned Saiga rig");
            stage.transform.SetParent(playerCamera.transform, false);
            stage.transform.localPosition = new Vector3(0f, -.14f, 1.05f);
            stage.transform.localRotation = Quaternion.Euler(0f, 145f, 0f);
            var instance = Instantiate(fixture, stage.transform, false);
            var rig = instance.GetComponent<Animator>();
            var skins = instance.GetComponentsInChildren<SkinnedMeshRenderer>();
            var presentation = local.gameObject.AddComponent<CharacterAnimationPresentation>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var keyLight = new GameObject("QA rig key light");
            keyLight.transform.SetParent(stage.transform, false);
            var light = keyLight.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 3f;
            light.intensity = 2f;
            try
            {
                if (restoreViewmodel) originalViewmodel.SetActive(false);
                if (skins.Length == 0) { Fail("Character rig fixture has no skin"); yield break; }
                var bones = skins.SelectMany(skin => skin.bones).Where(bone => bone != null).Distinct().ToArray();
                if (bones.Length < 5) { Fail("Character rig fixture has no usable bone hierarchy"); yield break; }

                // Centre the imported arms at a reproducible scale for the gameplay-camera capture.
                foreach (var skin in skins) skin.updateWhenOffscreen = true;
                Bounds bounds = skins[0].bounds;
                foreach (var skin in skins) bounds.Encapsulate(skin.bounds);
                float size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                if (size < .001f) { Fail("Character rig fixture has empty bounds"); yield break; }
                Vector3 localCenter = stage.transform.InverseTransformPoint(bounds.center);
                stage.transform.localScale = Vector3.one * (.83f / size);
                instance.transform.localPosition -= localCenter;
                keyLight.transform.position = playerCamera.transform.TransformPoint(new Vector3(-.23f, .28f, .25f));

                presentation.BindSmokeRig(rig);
                if (!presentation.HasBoundRig || rig.applyRootMotion)
                { Fail("Character rig binding or root motion guard"); yield break; }
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                yield return new WaitForSecondsRealtime(.25f);

                string capture = Environment.GetEnvironmentVariable("HELLFIRE_QA_CHARACTER_RIG_FRAMES");
                if (!string.IsNullOrEmpty(capture)) Directory.CreateDirectory(capture);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return WaitFor(() => rig.GetCurrentAnimatorStateInfo(0).IsName("Run"), "replicated-motion adapter drives rig locomotion", 4f);
                if (_finished) yield break;
                float runDegrees = 0f;
                yield return SampleSkinMotion(bones, capture, 0, 13, degrees => runDegrees = degrees);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                presentation.PlayAttack();
                yield return WaitFor(() => rig.GetCurrentAnimatorStateInfo(0).IsName("Fire"), "attack signal drives existing FBX rig clip", 3f);
                if (_finished) yield break;
                float fireDegrees = 0f;
                yield return SampleSkinMotion(bones, capture, 13, 15, degrees => fireDegrees = degrees);
                if (runDegrees < .3f || fireDegrees < 3f)
                { Fail($"Skin bone rotations below threshold: Run={runDegrees:F2}°, Fire={fireDegrees:F2}°"); yield break; }
                Debug.Log($"{Tag} CHARACTER_RIG_SMOKE PASS asset=SaigaFPSArms bones={bones.Length} runLocalAngle={runDegrees:F2} fireLocalAngle={fireDegrees:F2} inputLocomotion=true attackSignal=true rootMotion={rig.applyRootMotion}");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                if (restoreViewmodel && originalViewmodel != null) originalViewmodel.SetActive(true);
                Destroy(presentation);
                Destroy(stage);
            }
        }

        private static IEnumerator SampleSkinMotion(Transform[] bones, string capture, int firstFrame, int count, Action<float> report)
        {
            var reference = bones.Select(bone => bone.localRotation).ToArray();
            float peak = 0f;
            for (int index = 0; index < count; index++)
            {
                yield return new WaitForSecondsRealtime(.04f);
                yield return new WaitForEndOfFrame();
                for (int bone = 0; bone < bones.Length; bone++)
                    peak = Mathf.Max(peak, Quaternion.Angle(reference[bone], bones[bone].localRotation));
                if (!string.IsNullOrEmpty(capture)) SaveRigFrame(capture, firstFrame + index);
            }
            report(peak);
        }

        private static void SaveRigFrame(string directory, int number)
        {
            var frame = ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                File.WriteAllBytes(Path.Combine(directory, $"Saiga-{number:00}.jpg"), frame.EncodeToJPG(88));
            }
            finally
            {
                Destroy(frame);
            }
        }
    }
}
#endif
