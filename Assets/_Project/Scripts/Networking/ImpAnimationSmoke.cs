#if HELLFIRE_PHASE1_SMOKE
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hellfire.AI;
using Hellfire.Combat;
using Hellfire.Dungeon;
using Hellfire.Player;
using Hellfire.Presentation;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Hellfire.Networking
{
    internal sealed partial class PhaseOneLoopbackSmoke
    {
        private IEnumerator MeasureImpAnimation(DungeonRoomNode room)
        {
            var manager = NetworkManager.Singleton;
            var player = manager.LocalClient.PlayerObject.GetComponent<PlayerMovement>();
            var camera = player.PlayerCamera;
            var prefab = manager.NetworkConfig.Prefabs.Prefabs.Select(entry => entry.Prefab)
                .FirstOrDefault(asset => asset != null && asset.name == "EnemyImp");
            if (prefab == null) { Fail("registered Imp prefab for profiling"); yield break; }

            var actors = new GameObject[12];
            var center = room.WorldCenter + Vector3.forward * .45f;
            var rotation = Quaternion.LookRotation(Vector3.back);
            camera.transform.SetPositionAndRotation(center + new Vector3(0f, 2.3f, -7f),
                Quaternion.LookRotation(new Vector3(0f, -.20f, 1f)));
            for (int i = 0; i < actors.Length; i++)
            {
                var position = center + new Vector3((i % 4 - 1.5f) * 1.25f, .04f, (i / 4 - 1) * 1.16f);
                actors[i] = Instantiate(prefab, position, rotation);
                actors[i].GetComponent<EnemyStateMachine>().enabled = false;
                actors[i].GetComponent<NavMeshAgent>().enabled = false;
                actors[i].GetComponent<CharacterAnimationPresentation>().enabled = false;
            }
            yield return null;

            for (int repeat = 0; repeat < 4; repeat++)
            {
                bool skinEnabled = repeat % 2 != 0;
                int expected = skinEnabled ? actors.Length : 0;
                int visible = 0;
                foreach (var actor in actors)
                {
                    var skin = actor.GetComponentInChildren<SkinnedMeshRenderer>();
                    var animator = actor.GetComponentInChildren<Animator>();
                    actor.transform.Find("Model").GetComponent<MeshRenderer>().enabled = !skinEnabled;
                    skin.enabled = skinEnabled;
                    animator.enabled = skinEnabled;
                    if (skinEnabled)
                    {
                        animator.SetFloat("MoveSpeed", 1f);
                        animator.Play("Move", 0, actor.transform.position.x * .13f + .3f);
                        var viewport = camera.WorldToViewportPoint(skin.bounds.center);
                        if (viewport.z > 0 && viewport.x is > 0 and < 1 && viewport.y is > 0 and < 1) visible++;
                    }
                }
                if (visible != expected) { Fail($"Imp profiling visible {visible}/{expected}"); yield break; }
                string label = $"ImpStress{(skinEnabled ? "Skinned" : "Capsule")}{repeat / 2 + 1}";
                Debug.Log($"{Tag} IMP_PERF {label} onScreen={visible} renderers={actors.Length} {Screen.width}x{Screen.height}");
                yield return _performance.Measure(label);
            }
            foreach (var actor in actors) Destroy(actor);
        }

        private IEnumerator CheckImpAnimation(DungeonRoomNode room)
        {
            var manager = NetworkManager.Singleton;
            var player = manager.LocalClient.PlayerObject.GetComponent<PlayerMovement>();
            var spawn = room.WorldCenter;
            string idFile = SyncFile + ".imp";
            string role = _host ? "Host" : "Client";
            string peer = _host ? "Client" : "Host";
            string ready = SyncFile + ".imp-ready-" + role;

            if (_host)
            {
                var players = manager.ConnectedClientsList.OrderBy(client => client.ClientId).ToArray();
                for (int i = 0; i < players.Length; i++)
                {
                    var candidate = spawn + new Vector3(i == 0 ? -.45f : 2.2f, 0f, -3.5f);
                    var valid = DungeonEnemySpawner.GetValidSpawnPosition(candidate, room, "Imp QA player");
                    players[i].PlayerObject.GetComponent<PlayerMovement>()
                        .TeleportOwnerClientRpc(valid, Quaternion.LookRotation(Vector3.forward));
                }
            }

            yield return WaitFor(() => Vector3.Distance(player.transform.position, spawn + Vector3.back * 3.5f) < 3f,
                "Imp QA player entered fixture lane");
            if (_finished) yield break;
            File.WriteAllText(ready, role);
            yield return WaitFor(() => File.Exists(SyncFile + ".imp-ready-" + peer), "Imp QA peer in position");
            if (_finished) yield break;

            if (_host)
            {
                var prefab = manager.NetworkConfig.Prefabs.Prefabs.Select(entry => entry.Prefab)
                    .FirstOrDefault(asset => asset != null && asset.name == "EnemyImp");
                if (prefab == null) { Fail("registered Imp prefab"); yield break; }
                var valid = DungeonEnemySpawner.GetValidSpawnPosition(spawn + Vector3.forward * 3.4f, room, "Imp QA enemy");
                var instance = Instantiate(prefab, valid, Quaternion.LookRotation(Vector3.back));
                var net = instance.GetComponent<NetworkObject>();
                net.Spawn(true);
                if (!instance.GetComponent<NavMeshAgent>().isOnNavMesh)
                { Fail("Imp on NavMesh"); yield break; }
                File.WriteAllText(idFile, net.NetworkObjectId.ToString());
            }

            NetworkObject victim = null;
            yield return WaitFor(() => File.Exists(idFile) && ulong.TryParse(File.ReadAllText(idFile), out var id)
                && manager.SpawnManager.SpawnedObjects.TryGetValue(id, out victim), "Imp replicated to " + role);
            if (_finished) yield break;
            var animator = victim.GetComponentInChildren<Animator>();
            var skin = victim.GetComponentInChildren<SkinnedMeshRenderer>();
            var health = victim.GetComponent<Health>();
            var hostPlayer = manager.SpawnManager.SpawnedObjects.Values.FirstOrDefault(
                item => item.IsPlayerObject && item.OwnerClientId == NetworkManager.ServerClientId);
            if (hostPlayer == null) { Fail("replicated Host player on " + role); yield break; }
            var playerHealth = hostPlayer.GetComponent<Health>();
            if (animator == null || skin == null || animator.applyRootMotion || animator.avatar == null ||
                !animator.avatar.isValid || skin.bones.Length != 30 ||
                skin.sharedMaterial?.shader?.name != "Universal Render Pipeline/Lit")
            { Fail("Imp rig or material invalid on " + role); yield break; }

            var mouse = InputSystem.AddDevice<Mouse>();
            var camera = player.PlayerCamera;
            float gain = .1f * Mathf.Max(.1f, PlayerPrefs.GetFloat("MouseSensitivity", 2f));
            float elapsed = 0;
            float lastShot = -5;
            float lastHit = -5;
            float firstLoss = 0;
            bool doubled = false;
            int hits = 0;
            int priorPhase = 0;
            int sequence = 0;
            bool hasAttack = false;
            bool released = true;
            bool fired = false;
            string[] states = { "Idle", "Move", "Attack", "Hit", "Death" };
            var stateFrames = new HashSet<string>();
            void TakeDamage(float before, float after)
            {
                if (after >= before) return;
                if (hits == 0) firstLoss = before - after;
                if (hits > 0 && elapsed - lastHit < .83f) doubled = true;
                hits++;
                lastHit = elapsed;
            }

            playerHealth.CurrentHealth.OnValueChanged += TakeDamage;
            string dest = string.IsNullOrEmpty(_motionDirectory) ? null : Path.Combine(_motionDirectory, "Imp-" + role);
            if (dest != null) Directory.CreateDirectory(dest);
            float start = Time.realtimeSinceStartup;
            float nextCapture = 0;
            int captures = 0;
            try
            {
                while (victim != null && elapsed < 17f)
                {
                    elapsed = Time.realtimeSinceStartup - start;
                    var state = animator.GetCurrentAnimatorStateInfo(0);
                    var slot = Array.FindIndex(states, key => state.IsName(key));
                    if (slot >= 0 && stateFrames.Add(states[slot]))
                        Debug.Log($"{Tag} IMP_STATE role={role} id={victim.NetworkObjectId} state={states[slot]} t={elapsed:F3}");
                    if (slot == 0 && priorPhase == 0) priorPhase = 1;
                    if (slot == 1 && priorPhase == 1) priorPhase = 2;
                    if (slot == 2)
                    {
                        hasAttack = true;
                        if (priorPhase == 2) priorPhase = 3;
                    }
                    if (slot == 0 && priorPhase == 3) sequence = ++priorPhase;
                    Vector3 aim = victim.transform.position + Vector3.up * .65f - camera.transform.position;
                    var input = new MouseState { delta = AimDelta(camera, aim.normalized, gain) };
                    bool press = _host && released && hasAttack && sequence == 4 && hits > 0 && !health.IsDead.Value &&
                        elapsed > lastShot + (fired ? .72f : .35f) && Vector3.Angle(camera.transform.forward, aim) < 2f;
                    if (press)
                    {
                        input = input.WithButton(MouseButton.Left).WithButton(MouseButton.Right);
                        lastShot = elapsed;
                        fired = true;
                    }
                    released = !press;
                    InputSystem.QueueStateEvent(mouse, input);
                    if (dest != null && elapsed >= nextCapture && slot >= 0)
                    {
                        nextCapture = elapsed + .071f;
                        yield return new WaitForEndOfFrame();
                        var frame = ScreenCapture.CaptureScreenshotAsTexture();
                        if (frame != null)
                        {
                            File.WriteAllBytes(Path.Combine(dest, $"{captures++:0000}-{states[slot]}.jpg"), frame.EncodeToJPG(83));
                            Destroy(frame);
                        }
                    }
                    yield return null;
                }
            }
            finally
            {
                playerHealth.CurrentHealth.OnValueChanged -= TakeDamage;
                InputSystem.RemoveDevice(mouse);
            }
            if (stateFrames.Count != states.Length || sequence != 4 || doubled || hits == 0 ||
                (_host && (firstLoss <= 0f || firstLoss > 10.01f || !fired)))
            { Fail($"Imp states={string.Join(",", stateFrames)} role={role} transition={sequence} hits={hits} firstLoss={firstLoss:F2} doubled={doubled}"); yield break; }
            Debug.Log($"{Tag} IMP_ANIMATION_PASS role={role} states={string.Join(",", stateFrames)} transition=Idle>Move>Attack>Idle " +
                $"healthEvents={hits} firstHpLoss={firstLoss:F2} duplicate={doubled} frames={captures}");
            File.WriteAllText(SyncFile + ".imp-pass-" + role, role);
            yield return WaitFor(() => File.Exists(SyncFile + ".imp-pass-" + peer), "Imp QA peer passed");
            if (_host && !_finished) yield return new WaitForSecondsRealtime(.4f);
        }
    }
}
#endif
