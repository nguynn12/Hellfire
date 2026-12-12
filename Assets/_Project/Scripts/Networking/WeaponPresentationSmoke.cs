#if HELLFIRE_PHASE1_SMOKE
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hellfire.Combat;
using Hellfire.Dungeon;
using Hellfire.Player;
using Hellfire.WeaponDevelopment;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Hellfire.Networking
{
    internal sealed partial class PhaseOneLoopbackSmoke
    {
        private IEnumerator CheckWeaponPresentation(DungeonRoomNode spawn)
        {
            var local = NetworkManager.Singleton.LocalClient.PlayerObject;
            var movement = local.GetComponent<PlayerMovement>();
            var weapon = local.GetComponent<WeaponController>();
            var socket = movement.PlayerCamera.transform.Find("WeaponViewmodel");
            var presenter = socket.GetComponent<WeaponViewmodelPresenter>();
            var aim = socket.GetComponent<WeaponAimDownSights>();
            var ritual = socket.GetComponent<HellsWhisperReloadPresenter>();
            var camera = movement.PlayerCamera;
            var keys = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            var fireSound = weapon.PresentationAudioSource;
            var ammoText = GameObject.Find("AmmoText")?.GetComponent<TMP_Text>();
            bool captureAudio = Environment.GetEnvironmentVariable("HELLFIRE_QA_WEAPON_AUDIO") == "1";
            WeaponAudioCapture recording = null;
            if (captureAudio && !string.IsNullOrEmpty(_captureDirectory))
            {
                recording = camera.GetComponent<AudioListener>().gameObject.AddComponent<WeaponAudioCapture>();
                recording.Begin();
                yield return new WaitForSecondsRealtime(.12f);
            }
            string[] names = { "HellsWhisper", "IronShredder", "Bonecrusher", "ObsidianFang" };
            int shots = 0, reloads = 0;
            void OnFire() => shots++;
            void OnReload(bool active) { if (active) reloads++; }
            weapon.OnWeaponFired += OnFire;
            weapon.OnReloadStateChanged += OnReload;
            try
            {
                for (int index = 0; index < names.Length; index++)
                {
                    var data = weapon.AvailableWeapons[index];
                    int alternate = (index + 1) % names.Length;
                    Key select = (Key)((int)Key.Digit1 + index);
                    string id = names[index];
                    var forward = spawn.ConnectedNeighbors[0] - spawn.GridPosition;
                    Vector3 direction = new Vector3(forward.x, 0, forward.y);
                    var safeSpawn = DungeonEnemySpawner.GetValidSpawnPosition(spawn.WorldCenter - direction * 2f, spawn, "Viewmodel QA");
                    movement.TeleportOwnerClientRpc(safeSpawn, Quaternion.LookRotation(direction));
                    yield return Press(keys, select);
                    yield return WaitFor(() => presenter.PresentedWeapon == data && presenter.DrawWeight > .99f, id + " draw settles");
                    if (_finished) yield break;
                    yield return new WaitForSecondsRealtime(.22f);
                    yield return Capture(id + "-Idle");
                    var arms = camera.transform.Find("Explorer FPS Arms");
                    var skin = arms == null ? null : arms.GetComponentInChildren<SkinnedMeshRenderer>();
                    if (skin == null || !skin.isVisible || skin.bones.Length != 10 || presenter.ArmsAnchor == null)
                    { Fail(id + " requires the visible Explorer FPS skin"); yield break; }
                    var rightWrist = arms.Find("upper_arm.R/forearm.R/hand.R");
                    var leftWrist = arms.Find("upper_arm.L/forearm.L/hand.L");
                    var rightAtGrip = presenter.ArmsAnchor.InverseTransformPoint(rightWrist.position);
                    var leftAtGrip = presenter.ArmsAnchor.InverseTransformPoint(leftWrist.position);
                    Vector3 idleStart = presenter.CurrentPose.Position;
                    float idleTravel = 0f;
                    for (int sample = 0; sample < 5; sample++)
                    {
                        yield return new WaitForSecondsRealtime(.09f);
                        idleTravel = Mathf.Max(idleTravel, Vector3.Distance(idleStart, presenter.CurrentPose.Position));
                    }
                    if (!presenter.CanShow || idleTravel < .00015f)
                    { Fail(id + " idle progression"); yield break; }

                    int beforeReloads = reloads;
                    int beforeReloadAudio = presenter.Audio?.ReloadPlays ?? 0;
                    yield return Press(keys, Key.R);
                    if (weapon.IsReloading || reloads != beforeReloads || (presenter.Audio?.ReloadPlays ?? 0) != beforeReloadAudio)
                    { Fail(id + " rejected reload at full ammo"); yield break; }

                    InputSystem.QueueStateEvent(keys, new KeyboardState(Key.D));
                    yield return WaitFor(() => presenter.TravelWeight > .28f, id + " locomotion motion");
                    if (_finished) yield break;
                    yield return Capture(id + "-Walk");
                    InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W, Key.LeftShift));
                    yield return WaitFor(() => movement.IsSprinting && presenter.SprintWeight > .55f, id + " sprint carry");
                    if (_finished) yield break;
                    yield return Capture(id + "-Sprint");
                    InputSystem.QueueStateEvent(keys, new KeyboardState());
                    InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
                    yield return WaitFor(() => weapon.IsAimingDownSights && aim.AimProgress > .99f && camera.fieldOfView < 72f &&
                        presenter.SprintWeight < .10f, id + " ADS settles");
                    if (_finished) yield break;
                    yield return Capture(id + "-Tuned-ADS");
                    InputSystem.QueueStateEvent(mouse, new MouseState());
                    yield return WaitFor(() => !weapon.IsAimingDownSights, id + " release ADS");
                    if (_finished) yield break;

                    int beforeAmmo = weapon.CurrentAmmo;
                    int beforeShots = shots;
                    int beforeFireAudio = presenter.Audio?.FirePlays ?? 0;
                    InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                    yield return null;
                    InputSystem.QueueStateEvent(mouse, new MouseState());
                    yield return WaitFor(() => weapon.CurrentAmmo == beforeAmmo - 1 && shots == beforeShots + 1,
                        id + " accepted shot and ammo");
                    if (_finished) yield break;
                    var audio = presenter.Audio;
                    bool recoil = presenter.FireResponse > 0f;
                    bool sound = audio != null && audio.FirePlays == beforeFireAudio + 1 && fireSound.clip == data.FireSound && fireSound.isPlaying;
                    if (!recoil || !sound || ammoText?.text != $"{beforeAmmo - 1} / {data.MagSize}")
                    { Fail(id + " fire animation, audio or ammo HUD"); yield break; }
                    yield return Capture(id + "-Fire");

                    int unequippedAmmo = weapon.CurrentAmmo;
                    int beforeEquipAudio = audio.EquipPlays;
                    yield return Press(keys, (Key)((int)Key.Digit1 + alternate));
                    if (weapon.CurrentWeaponData == data) { Fail(id + " switch did not register"); yield break; }
                    yield return WaitFor(() => presenter.PresentedWeapon == weapon.CurrentWeaponData && presenter.DrawWeight < .85f,
                        id + " outgoing model lowers and incoming starts drawn pose");
                    if (_finished) yield break;
                    if (audio.EquipPlays != beforeEquipAudio + 1 || audio.HandlingSource.clip != weapon.CurrentWeaponData.EquipSound)
                    { Fail(id + " wrong equip cue after switch"); yield break; }
                    yield return Capture(id + "-Switch");
                    yield return Press(keys, select);
                    yield return WaitFor(() => presenter.PresentedWeapon == data && presenter.DrawWeight > .99f, id + " re-equip");
                    if (_finished) yield break;
                    if (weapon.CurrentAmmo != unequippedAmmo || audio.EquipPlays != beforeEquipAudio + 2 ||
                        audio.HandlingSource.clip != data.EquipSound)
                    { Fail(id + " magazine persisted after switch"); yield break; }

                    var frames = new List<Texture2D>(7);
                    float previousMaxDelta = Time.maximumDeltaTime;
                    bool captureReload = !string.IsNullOrEmpty(_captureDirectory);
                    try
                    {
                        // Keep GPU readback stalls from jumping past the next sample. Encode after gameplay has completed the reload.
                        if (captureReload) Time.maximumDeltaTime = Mathf.Min(previousMaxDelta, .05f);
                        yield return Press(keys, Key.R);
                        yield return WaitFor(() => weapon.IsReloading && reloads == beforeReloads + 1, id + " accepted reload");
                        if (_finished) yield break;
                        if (audio.ReloadPlays != beforeReloadAudio + 1 || audio.HandlingSource.clip != data.ReloadSound ||
                            !audio.HandlingSource.isPlaying)
                        { Fail(id + " accepted reload cue"); yield break; }
                        yield return Press(keys, (Key)((int)Key.Digit1 + alternate));
                        InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                        yield return null;
                        InputSystem.QueueStateEvent(mouse, new MouseState());
                        if (weapon.CurrentWeaponData != data || audio.EquipPlays != beforeEquipAudio + 2 ||
                            audio.FirePlays != beforeFireAudio + 1 || weapon.CurrentAmmo != unequippedAmmo)
                        { Fail(id + " fire or switch during reload"); yield break; }
                        float peak = 0f, mainDrift = 0f, supportTravel = 0f;
                        for (int frame = 0; frame < 7; frame++)
                        {
                            float sample = .08f + .125f * frame;
                            yield return WaitFor(() => weapon.IsReloading && weapon.ReloadProgress >= sample, id + " reload progress");
                            if (_finished) yield break;
                            peak = Mathf.Max(peak, index == 0 && ritual.IsPresenting ? ritual.SampledProgress :
                                presenter.ReloadPose.Position.magnitude);
                            var space = presenter.ArmsAnchor;
                            mainDrift = Mathf.Max(mainDrift, Vector3.Distance(rightWrist.position, space.TransformPoint(rightAtGrip)));
                            supportTravel = Mathf.Max(supportTravel, Vector3.Distance(leftWrist.position, space.TransformPoint(leftAtGrip)));
                            if (!captureReload) continue;
                            yield return new WaitForEndOfFrame();
                            var snapshot = ScreenCapture.CaptureScreenshotAsTexture();
                            if (snapshot == null) { Fail(id + " reload screenshot"); yield break; }
                            frames.Add(snapshot);
                        }
                        yield return WaitFor(() => !weapon.IsReloading && weapon.CurrentAmmo == data.MagSize, id + " reload completion");
                        if (_finished) yield break;
                        if (peak < .025f || reloads != beforeReloads + 1 || audio.ReloadPlays != beforeReloadAudio + 1 ||
                            audio.HandlingSource.isPlaying || ammoText?.text != $"{data.MagSize} / {data.MagSize}")
                        { Fail(id + " reload presentation peak"); yield break; }
                        if (mainDrift > .012f || supportTravel < .06f)
                        { Fail($"{id} grip main drift={mainDrift:F4} support motion={supportTravel:F4}"); yield break; }
                        Debug.Log($"{Tag} FPS_SKELETAL {id} bones={skin.bones.Length} mainDrift={mainDrift:F4}m supportTravel={supportTravel:F4}m");
                        for (int frame = 0; frame < frames.Count; frame++)
                            SaveScreenshot($"{id}-Reload-{frame:00}", frames[frame]);
                    }
                    finally
                    {
                        if (captureReload) Time.maximumDeltaTime = previousMaxDelta;
                        foreach (var frame in frames) Destroy(frame);
                    }
                    yield return Capture(id + "-Reload-07");
                    Debug.Log($"{Tag} WEAPON_PRESENTATION {id} idle/walk/sprint/ADS/fire/switch/reload PASS " +
                        $"startAmmo={beforeAmmo} preservedAmmo={unequippedAmmo} refill={weapon.CurrentAmmo} " +
                        $"fire={data.FireSound.name} reload={data.ReloadSound.name} equip={data.EquipSound.name}");
                    if (data.WeaponId == "smg")
                    {
                        yield return CheckAutomaticAudio(weapon, audio, mouse, keys, () => shots);
                        if (_finished) yield break;
                    }
                }
                yield return Press(keys, Key.Digit1);
                yield return WaitFor(() => presenter.PresentedWeapon == weapon.CurrentWeaponData && presenter.DrawWeight > .99f,
                    "restore pistol after presentation suite");
                if (_finished) yield break;
                if (recording != null)
                {
                    yield return new WaitForSecondsRealtime(.35f);
                    var path = Path.Combine(_captureDirectory, "Weapon-Audio-Host.wav");
                    if (!recording.Save(path, out float peak, out int samples))
                    { Fail($"Live weapon audio recording peak={peak:F3} samples={samples}"); yield break; }
                    Debug.Log($"{Tag} AUDIO_RECORDING peak={peak:F3} samples={samples} {path}");
                }
            }
            finally
            {
                weapon.OnWeaponFired -= OnFire;
                weapon.OnReloadStateChanged -= OnReload;
                InputSystem.RemoveDevice(keys);
                InputSystem.RemoveDevice(mouse);
                if (recording != null) Destroy(recording);
            }
        }

        private IEnumerator CheckAutomaticAudio(WeaponController weapon, WeaponPresentationAudio audio,
            Mouse mouse, Keyboard keys, Func<int> countAccepted)
        {
            int ammo = weapon.CurrentAmmo;
            int plays = audio.FirePlays;
            int shots = countAccepted();
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
            yield return WaitFor(() => weapon.IsAimingDownSights, "SMG burst ADS");
            if (_finished) yield break;
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left).WithButton(MouseButton.Right));
            yield return WaitFor(() => countAccepted() >= shots + 4, "SMG burst accepted four shots");
            InputSystem.QueueStateEvent(mouse, new MouseState());
            if (_finished) yield break;
            yield return new WaitForSecondsRealtime(.3f);
            int accepted = countAccepted() - shots;
            if (accepted < 4 || accepted != ammo - weapon.CurrentAmmo || accepted != audio.FirePlays - plays ||
                !Mathf.Approximately(weapon.PresentationAudioSource.volume, .46f) || weapon.PresentationAudioSource.isPlaying)
            { Fail("SMG burst audio duplicates or lingering voice"); yield break; }
            Debug.Log($"{Tag} AUDIO_BURST accepted={accepted} plays={audio.FirePlays - plays} gain={weapon.PresentationAudioSource.volume:F2}");
            yield return Press(keys, Key.R);
            yield return WaitFor(() => !weapon.IsReloading && weapon.CurrentAmmo == ammo, "refill SMG after audio burst");
        }
    }
}
#endif
