#if HELLFIRE_PHASE1_SMOKE
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hellfire.AI;
using Hellfire.Combat;
using Hellfire.Dungeon;
using Hellfire.Items;
using Hellfire.Player;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace Hellfire.Networking
{
    internal sealed partial class PhaseOneLoopbackSmoke
    {
        private static string QaHostAddress => Environment.GetEnvironmentVariable("HELLFIRE_QA_HOST_IP") ?? "127.0.0.1";
        private int _walkRun;
        private string LanStep(string step) => SyncFile + "." + _walkRun + "." + step;
        private void Mark(string step) => File.WriteAllText(LanStep(step), step);
        private IEnumerator WaitMark(string step) => WaitFor(() => File.Exists(LanStep(step)), step, 115f);

        private static bool SceneIs(string scene) => SceneManager.GetActiveScene().name == scene;
        private static int SpawnedPlayers() => FindObjectsByType<PlayerIdentity>(FindObjectsInactive.Include)
            .Count(player => player.IsSpawned);
        private static bool CleanMenu() => SceneIs("MainMenu") &&
            NetworkManager.Singleton != null && !NetworkManager.Singleton.IsListening &&
            !FindObjectsByType<NetworkObject>(FindObjectsInactive.Include).Any(item => item.IsSpawned) &&
            GameObject.Find("LoadingPanel") == null && GameManager.Instance == null;

        private IEnumerator CheckLanEdges()
        {
            yield return WaitFor(() => NetworkConnectManager.Instance != null, "LAN edge bootstrap");
            if (_finished) yield break;
            if (!_host)
            {
                if (!Click("JoinIpButton")) { Fail("join form missing"); yield break; }
                if (!string.IsNullOrWhiteSpace(GameObject.Find("JoinIpInput")?.GetComponent<TMP_InputField>()?.text))
                { Fail("join form prefilled an IP"); yield break; }
                if (!Fill("JoinIpInput", "not-an-ip") || !Click("JoinConnectBtn"))
                { Fail("invalid IP submission"); yield break; }
                if (NetworkManager.Singleton.IsListening ||
                    GameObject.Find("StatusText")?.GetComponent<TMP_Text>()?.text != "Enter a valid IPv4 address.")
                { Fail("invalid IP did not show validation feedback"); yield break; }
                Debug.Log(Tag + " LAN_INVALID_IP");
                if (!Fill("JoinIpInput", string.Empty) || !Click("JoinConnectBtn") || NetworkManager.Singleton.IsListening)
                { Fail("blank IP started a connection"); yield break; }
                Debug.Log(Tag + " LAN_BLANK_IP_REJECTED");
                int menuLoads = 0;
                void CountMenu(Scene scene, LoadSceneMode mode) { if (scene.name == "MainMenu") menuLoads++; }
                SceneManager.sceneLoaded += CountMenu;
                float started = Time.realtimeSinceStartup;
                if (!Fill("JoinIpInput", QaHostAddress) || !Fill("JoinPortInput", Port.ToString()) || !Click("JoinConnectBtn"))
                { Fail("start connection to unused port"); yield break; }
                yield return WaitFor(() => CleanMenu() && GameObject.Find("DisconnectModal") != null,
                    "unused port timeout and disconnect UI", 22f);
                yield return new WaitForSecondsRealtime(.30f);
                SceneManager.sceneLoaded -= CountMenu;
                if (_finished) yield break;
                var reason = GameObject.Find("DisconnectReason")?.GetComponent<TMP_Text>()?.text;
                Debug.Log($"{Tag} LAN_TIMEOUT seconds={Time.realtimeSinceStartup - started:F1} menuLoads={menuLoads} reason={reason}");
                if (menuLoads != 1 || string.IsNullOrWhiteSpace(reason))
                { Fail("timeout must return to Main Menu once with a reason"); yield break; }
                yield return Capture("NoHost-Timeout");
                if (!Click("DisconnectOkBtn")) { Fail("dismiss timeout"); yield break; }
                Mark("timeout");
            }
            else
            {
                yield return WaitMark("timeout");
                if (_finished) yield break;
                if (!OpenLanForm(true)) { Fail("first host form"); yield break; }
                yield return WaitFor(() => SceneIs("Lobby") && SpawnedPlayers() == 1, "first host lobby");
                if (_finished) yield break;
                Mark("lobby1");
            }

            if (!_host)
            {
                yield return WaitMark("lobby1");
                if (_finished) yield break;
                if (!OpenLanForm(false)) { Fail("first join form"); yield break; }
            }
            yield return WaitFor(() => SceneIs("Lobby") && SpawnedPlayers() == 2, "first synced lobby two unique players");
            if (_finished) yield break;
            if (!_host)
            {
                if (!Click("LeaveButton")) { Fail("client leave lobby button"); yield break; }
                yield return WaitFor(CleanMenu, "client clean menu after lobby leave");
                if (_finished) yield break;
                Mark("leftLobby");
            }
            else
            {
                yield return WaitMark("leftLobby");
                if (_finished) yield break;
                yield return WaitFor(() => SpawnedPlayers() == 1 && NetworkManager.Singleton.ConnectedClientsIds.Count == 1,
                    "host cleanup after client lobby leave");
                if (_finished) yield break;
                Mark("lobbyRejoin");
            }
            Debug.Log(Tag + " LAN_CLIENT_LEFT_LOBBY");

            if (!_host)
            {
                yield return WaitMark("lobbyRejoin");
                if (_finished) yield break;
                if (!OpenLanForm(false)) { Fail("client rejoin lobby form"); yield break; }
                yield return WaitFor(() => SceneIs("Lobby") && SpawnedPlayers() == 2 && Click("ReadyButton"), "rejoined lobby ready");
            }
            else
            {
                yield return WaitFor(() => SpawnedPlayers() == 2 &&
                    NetworkManager.Singleton.ConnectedClientsList.Any(client => client.ClientId != NetworkManager.ServerClientId &&
                        client.PlayerObject.GetComponent<PlayerIdentity>().IsReady.Value) && Click("StartGameButton"),
                    "host starts rejoined lobby");
            }
            if (_finished) yield break;
            yield return WaitFor(() => SceneIs("Gameplay") && SpawnedPlayers() == 2 &&
                GameManager.Instance?.CurrentState.Value == GameState.Playing && GameObject.Find("LoadingPanel") == null,
                "gameplay scene, spawn and loading clear");
            if (_finished) yield break;
            Debug.Log($"{Tag} LAN_REJOIN_DUNGEON seed={DungeonManager.Instance.DungeonSeed.Value}");
            if (_host) Mark("hostInDungeon");
            else
            {
                yield return WaitMark("hostInDungeon");
                if (_finished) yield break;
                yield return LeaveThroughPause();
                if (_finished) yield break;
                yield return WaitFor(CleanMenu, "client leaves dungeon with no orphan objects");
                if (_finished) yield break;
                Mark("leftDungeon");
            }

            if (_host)
            {
                yield return WaitMark("leftDungeon");
                if (_finished) yield break;
                yield return WaitFor(() => SpawnedPlayers() == 1 && GameManager.Instance.CurrentState.Value == GameState.Playing,
                    "host continues after client leaves dungeon");
                if (_finished) yield break;
                yield return LeaveThroughPause();
                if (_finished) yield break;
                yield return WaitFor(CleanMenu, "host clean menu after leaving dungeon");
                if (_finished) yield break;
                if (!OpenLanForm(true)) { Fail("host new session"); yield break; }
                yield return WaitFor(() => SceneIs("Lobby") && SpawnedPlayers() == 1, "new host lobby");
                if (_finished) yield break;
                Mark("lobby2");
            }
            else
            {
                yield return WaitMark("lobby2");
                if (_finished) yield break;
                if (!OpenLanForm(false)) { Fail("client joins new session"); yield break; }
            }

            Debug.Log(Tag + " LAN_CLIENT_LEFT_DUNGEON");
            yield return WaitFor(() => SceneIs("Lobby") && SpawnedPlayers() == 2 &&
                FindObjectsByType<PlayerIdentity>().Select(player => player.OwnerClientId).Distinct().Count() == 2,
                "second session with no duplicate player");
            if (_finished) yield break;
            Debug.Log(Tag + " LAN_NEW_SESSION");
            if (_host)
            {
                yield return WaitMark("clientSawLobby2");
                if (_finished) yield break;
                if (!Click("LeaveButton")) { Fail("host leaves second lobby"); yield break; }
                yield return WaitFor(CleanMenu, "host clean menu after ending session");
                if (_finished) yield break;
                yield return WaitMark("clientSawDisconnect");
            }
            else
            {
                Mark("clientSawLobby2");
                yield return WaitFor(() => CleanMenu() && GameObject.Find("DisconnectModal") != null, "host left and client notice");
                if (_finished) yield break;
                yield return Capture("HostLeft-ClientNotice");
                Mark("clientSawDisconnect");
            }
            if (_finished) yield break;
            Debug.Log(Tag + " LAN_HOST_LEFT_NO_ORPHANS");
            _finished = true;
            Application.Quit(0);
        }

        private static bool OpenLanForm(bool host) => Click(host ? "HostButton" : "JoinIpButton") &&
            Fill(host ? "HostRoomNameInput" : "JoinIpInput", host ? "Hellfire LAN QA" : QaHostAddress) &&
            Fill(host ? "HostPortInput" : "JoinPortInput", Port.ToString()) && Click(host ? "HostStartBtn" : "JoinConnectBtn");

        private IEnumerator LeaveThroughPause()
        {
            yield return WaitFor(() => GameObject.Find("Crosshair") != null, "gameplay HUD ready to pause");
            if (_finished) yield break;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                for (int attempt = 0; attempt < 4 && GameObject.Find("PauseMenuPanel") == null; attempt++)
                {
                    yield return Press(keyboard, Key.Escape);
                    yield return new WaitForSecondsRealtime(.25f);
                }
                if (!Click("LeaveGameButton")) Fail("leave gameplay through Pause UI");
            }
            finally { InputSystem.RemoveDevice(keyboard); }
        }

        private IEnumerator WalkDungeon(DungeonManager dungeon, DungeonGrid grid)
            => WalkDungeon(dungeon, grid, false);

        private IEnumerator SyncWalkStep(string step)
        {
            if (_vfxSolo) yield break;
            Mark(step + (_host ? "-Host" : "-Client"));
            yield return WaitMark(step + (_host ? "-Client" : "-Host"));
        }

        private IEnumerator WalkDungeon(DungeonManager dungeon, DungeonGrid grid, bool stopAfterLoot)
        {
            var player = NetworkManager.Singleton.LocalClient.PlayerObject;
            var movement = player.GetComponent<PlayerMovement>();
            var health = player.GetComponent<Health>();
            var weapon = player.GetComponent<WeaponController>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            bool hitHud = false;
            void Hit(bool _) { hitHud |= GameObject.Find("Hitmarker") != null; }
            weapon.OnHitTargetConfirmed += Hit;
            try
            {
                yield return WaitFor(() => SpawnedPlayers() == (_vfxSolo ? 1 : 2) &&
                    grid.SpawnRoom.Contains(player.transform.position) && GameObject.Find("LoadingPanel") == null, "valid player spawn");
                if (_finished) yield break;
                var remote = _vfxSolo ? null : FindObjectsByType<PlayerIdentity>().Single(p => p.IsSpawned && !p.IsOwner);
                var remoteStart = remote == null ? Vector3.zero : remote.transform.position;
                yield return SyncWalkStep("spawned");
                if (_finished) yield break;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(_host ? Key.D : Key.A, Key.LeftShift));
                yield return new WaitForSecondsRealtime(.35f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return WaitFor(() => movement.StaminaFraction < .995f &&
                    (_vfxSolo || Vector3.Distance(remoteStart, remote.transform.position) > .45f),
                    "sprint stamina and replicated movement", 3f);
                if (_finished) yield break;
                Debug.Log(Tag + (_vfxSolo ? " SOLO_STAMINA" : " LAN_REMOTE_MOVEMENT_AND_STAMINA"));

                var treasure = grid.Rooms.Values.First(room => room.RoomType == DungeonRoomType.Treasure);
                var route = FindRoute(grid, grid.SpawnRoom, treasure).Concat(FindRoute(grid, treasure, grid.BossRoom)).ToArray();
                var cleared = new HashSet<Vector2Int>();
                var previousRoom = grid.SpawnRoom;
                for (int i = 0; i < route.Length; i++)
                {
                    var room = route[i];
                    bool encounter = room.RoomType is DungeonRoomType.Combat or DungeonRoomType.Boss;
                    var target = DungeonEnemySpawner.GetValidSpawnPosition(room.WorldCenter, room, "LAN QA walk");
                    if (i == 0 && encounter && !_host)
                    {
                        yield return WaitMark("leadArrived");
                        if (_finished) yield break;
                        var outside = player.transform.position;
                        yield return new WaitForSecondsRealtime(1.1f);
                        if (room.Contains(player.transform.position) ||
                            (player.transform.position - outside).sqrMagnitude > .35f ||
                            dungeon.Generator.RoomGates[room.GridPosition].Any(gate => gate.IsClosed))
                        { Fail("gate closed or mobile Client moved before walking in"); yield break; }
                        Debug.Log($"{Tag} PARTY_WAIT_OPEN room={room.GridPosition} clientUnmoved");
                    }
                    if (encounter)
                    {
                        // Give each player space to pass the other player's collider in the doorway.
                        var entry = (room.WorldCenter - previousRoom.WorldCenter).normalized;
                        float halfRoom = (entry.x == 0f ? room.Size.y : room.Size.x) * .5f;
                        Vector3 lane = Vector3.Cross(Vector3.up, entry) * (_host ? -.7f : .7f);
                        Vector3 doorway = room.WorldCenter - entry * halfRoom + lane;
                        yield return WalkTo(movement, keyboard, mouse, doorway - entry * 3f, .4f);
                        if (_finished) yield break;
                        yield return WalkTo(movement, keyboard, mouse, doorway + entry * 3f, .55f);
                    }
                    else
                    {
                        yield return WalkTo(movement, keyboard, mouse, target, 1.7f,
                            () => room.Contains(player.transform.position, 3f));
                    }
                    if (_finished) yield break;
                    previousRoom = room;
                    if (i == 0 && encounter && _host && !_vfxSolo) Mark("leadArrived");
                    Debug.Log($"{Tag} LAN_ROOM_ENTERED {i + 1}/{route.Length} {room.GridPosition} {room.RoomType}");
                    yield return SyncWalkStep($"room{i}");
                    if (_finished) yield break;

                    if (room == treasure)
                    {
                        if (_host)
                        {
                            LogRuntimeMaterials(room);
                            yield return CaptureMaterialComparison(treasure, i);
                        }
                        yield return WalkLoot(movement, keyboard, mouse);
                        if (_finished) yield break;
                        if (stopAfterLoot)
                        {
                            Debug.Log($"{Tag} SECOND_RUN_COMBAT_LOOT seed={dungeon.DungeonSeed.Value}");
                            yield return Capture("Second-Run-Loot");
                            yield break;
                        }
                    }
                    if (!encounter || !cleared.Add(room.GridPosition)) continue;

                    var gates = dungeon.Generator.RoomGates[room.GridPosition];
                    yield return WaitFor(() => gates.All(gate => gate.IsClosed) && FindObjectsByType<EnemyStateMachine>()
                        .Any(enemy => enemy.IsSpawned && room.Contains(enemy.transform.position)), "replicated gates closed and enemies spawned");
                    if (_finished) yield break;
                    Debug.Log($"{Tag} LAN_GATE_CLOSED {room.GridPosition}");
                    if (_host)
                    {
                        LogRuntimeMaterials(room);
                        yield return Capture($"Room-{i:00}-{room.RoomType}");
                    }
                    if (!stopAfterLoot && (i == 0 || room == grid.BossRoom) && !string.IsNullOrEmpty(_motionDirectory))
                        StartCoroutine(CaptureMotion(room.RoomType.ToString(), 7f));
                    yield return SyncWalkStep($"gate{i}");
                    if (_finished) yield break;
                    if (room == grid.BossRoom)
                    {
                        yield return CheckBossFight(movement, keyboard, mouse, room);
                        if (_finished) yield break;
                        break;
                    }
                    yield return Press(keyboard, Key.Digit2);
                    hitHud = false;
                    yield return FightThroughInput(movement, keyboard, mouse, room, () => gates.All(gate => !gate.IsClosed), 100f);
                    if (_finished) yield break;
                    Debug.Log($"{Tag} LAN_GATE_OPEN {room.GridPosition}");
                    if (hitHud) Debug.Log(Tag + " LAN_HITMARKER");
                    var ally = remote == null ? null : remote.GetComponent<Health>();
                    if (ally != null && ally.IsDowned.Value && !health.IsDowned.Value)
                    {
                        yield return WalkTo(movement, keyboard, mouse, remote.transform.position, 1.7f);
                        if (_finished) yield break;
                        yield return AimInteraction(movement, mouse, remote.transform.position + Vector3.up * .8f, ally);
                        if (_finished) yield break;
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                        yield return WaitFor(() => !ally.IsDowned.Value && !ally.IsDead.Value, "revive after combat clearance", 8f);
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                        if (_finished) yield break;
                        Debug.Log(Tag + " LAN_NATURAL_REVIVE");
                    }
                    if (health.IsDowned.Value)
                        yield return WaitFor(() => !health.IsDowned.Value && !health.IsDead.Value, "replicated revive before continuing", 12f);
                    if (_finished) yield break;
                    if (health.IsDead.Value) { Fail("player died before clearing route"); yield break; }
                    yield return SyncWalkStep($"clear{i}");
                    if (_finished) yield break;
                }
                Debug.Log($"{Tag} LAN_WALK_COMPLETE transitions={route.Length} input=keyboard/mouse qaTeleports=0");
                yield return Capture("Walk-Victory");
            }
            finally
            {
                weapon.OnHitTargetConfirmed -= Hit;
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
            }
        }

        private IEnumerator CheckSecondRun(DungeonManager oldDungeon, DungeonGrid oldGrid)
        {
            ulong owner = NetworkManager.Singleton.LocalClientId;
            yield return WaitFor(() => oldDungeon == null && DungeonManager.Instance == null &&
                BossStateMachine.ActiveBoss == null && !FindObjectsByType<EnemyStateMachine>().Any(enemy => enemy.IsSpawned) &&
                !FindObjectsByType<ItemPickup>().Any(item => item.IsSpawned) &&
                !FindObjectsByType<LootChest>().Any(chest => chest.IsSpawned) && SpawnedPlayers() == 2,
                "Victory Lobby cleanup and exactly two players");
            if (_finished) yield break;
            var lobbyPlayer = NetworkManager.Singleton.LocalClient.PlayerObject;
            var lobbyHealth = lobbyPlayer.GetComponent<Health>();
            var lobbyWeapon = lobbyPlayer.GetComponent<WeaponController>();
            if (lobbyHealth.IsDead.Value || lobbyHealth.IsDowned.Value ||
                !Mathf.Approximately(lobbyHealth.CurrentHealth.Value, lobbyHealth.MaxHealth) ||
                lobbyWeapon.CurrentAmmo != lobbyWeapon.CurrentWeaponData.MagSize || lobbyPlayer.GetComponent<PlayerWallet>().Souls.Value != 0)
            { Fail($"Lobby retained previous run state hp={lobbyHealth.CurrentHealth.Value}/{lobbyHealth.MaxHealth}"); yield break; }
            Debug.Log($"{Tag} POST_VICTORY_LOBBY hp={lobbyHealth.CurrentHealth.Value}/{lobbyHealth.MaxHealth} downed={lobbyHealth.IsDowned.Value}");
            yield return Capture("Victory-Returned-Lobby");
            if (_host)
            {
                var seed = Environment.GetEnvironmentVariable("HELLFIRE_QA_SECOND_SEED");
                if (!string.IsNullOrEmpty(seed)) Environment.SetEnvironmentVariable("HELLFIRE_QA_DUNGEON_SEED", seed);
                yield return WaitFor(() => NetworkManager.Singleton.ConnectedClientsList.Where(client =>
                    client.ClientId != NetworkManager.ServerClientId).All(client => client.PlayerObject != null &&
                        client.PlayerObject.GetComponent<PlayerIdentity>().IsReady.Value) && Click("StartGameButton"), "start second run from same Lobby");
            }
            else
            {
                var identity = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<PlayerIdentity>();
                if (!identity.IsReady.Value) yield return WaitFor(() => Click("ReadyButton"), "ready again after Victory");
            }
            if (_finished) yield break;
            yield return WaitFor(() => SceneIs("Gameplay") && GameManager.Instance?.CurrentState.Value == GameState.Playing &&
                DungeonManager.Instance?.Generator?.ActiveGrid != null && GameObject.Find("LoadingPanel") == null &&
                SpawnedPlayers() == 2, "second dungeon synchronized");
            if (_finished) yield break;
            var second = DungeonManager.Instance;
            var grid = second.Generator.ActiveGrid;
            var local = NetworkManager.Singleton.LocalClient.PlayerObject;
            var health = local.GetComponent<Health>();
            var weapon = local.GetComponent<WeaponController>();
            var movement = local.GetComponent<PlayerMovement>();
            if (local.OwnerClientId != owner || grid == oldGrid || SpawnedPlayers() != 2 ||
                health.IsDead.Value || health.IsDowned.Value || !Mathf.Approximately(health.CurrentHealth.Value, health.MaxHealth) ||
                weapon.CurrentAmmo != weapon.CurrentWeaponData.MagSize || !movement.PlayerCamera.isActiveAndEnabled ||
                GameObject.Find("AmmoText") == null || DungeonManager.ClearedRoomsClient.Count != 0)
            { Fail($"second run did not reset state hp={health.CurrentHealth.Value}/{health.MaxHealth} ammo={weapon.CurrentAmmo}/{weapon.CurrentWeaponData.MagSize} downed={health.IsDowned.Value}"); yield break; }
            Debug.Log($"{Tag} SECOND_RUN_READY seed={second.DungeonSeed.Value} rooms={grid.Rooms.Count} players={SpawnedPlayers()}");
            _walkRun++;
            yield return WalkDungeon(second, grid, true);
        }

        private static IEnumerable<DungeonRoomNode> FindRoute(DungeonGrid grid, DungeonRoomNode start, DungeonRoomNode end)
        {
            var pending = new Queue<DungeonRoomNode>();
            var previous = new Dictionary<DungeonRoomNode, DungeonRoomNode> { [start] = null };
            pending.Enqueue(start);
            while (pending.Count > 0)
            {
                var room = pending.Dequeue();
                if (room == end)
                {
                    var path = new Stack<DungeonRoomNode>();
                    for (var current = end; current != start; current = previous[current]) path.Push(current);
                    return path;
                }
                foreach (var adjacent in room.ConnectedNeighbors.Select(pos => grid.Rooms[pos]))
                    if (previous.TryAdd(adjacent, room)) pending.Enqueue(adjacent);
            }
            throw new InvalidOperationException("Dungeon QA could not find a connected path.");
        }

        private IEnumerator WalkTo(PlayerMovement movement, Keyboard keyboard, Mouse mouse, Vector3 target, float tolerance, Func<bool> stop = null)
        {
            var path = new NavMeshPath();
            var position = movement.transform;
            float gain = .1f * Mathf.Max(.1f, PlayerPrefs.GetFloat("MouseSensitivity", 2f));
            float deadline = Time.realtimeSinceStartup + 30f;
            Vector3[] corners = Array.Empty<Vector3>();
            int corner = 0;
            while (position != null && Time.realtimeSinceStartup < deadline && (stop == null || !stop()) && PlanarDistance(position.position, target) > tolerance)
            {
                if (corner >= corners.Length)
                {
                    if (!NavMesh.SamplePosition(position.position, out var from, 2.5f, NavMesh.AllAreas) ||
                        !NavMesh.SamplePosition(target, out var to, 2.5f, NavMesh.AllAreas) ||
                        !NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path) ||
                        path.status != NavMeshPathStatus.PathComplete)
                    {
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                        yield return new WaitForSecondsRealtime(.2f);
                        continue;
                    }
                    corners = path.corners;
                    corner = 1;
                    if (corners.Length < 2) break;
                }
                var delta = corners[corner] - position.position;
                delta.y = 0f;
                float cornerTolerance = corner == corners.Length - 1 ? Mathf.Min(.55f, tolerance) : .55f;
                if (delta.magnitude < cornerTolerance) { corner++; continue; }
                var direction = delta.normalized;
                var camera = movement.PlayerCamera;
                float directionError = Vector3.Angle(Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up), direction);
                InputSystem.QueueDeltaStateEvent(mouse.delta, AimDelta(camera, direction, gain));
                InputSystem.QueueStateEvent(keyboard, directionError < 20f ? new KeyboardState(Key.W) : new KeyboardState());
                yield return null;
            }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            if (position == null) { Fail("session ended while walking"); yield break; }
            if ((stop == null || !stop()) && PlanarDistance(position.position, target) > tolerance)
                Fail($"walking to {target:F2} stalled at {position.position:F2}; state={GameManager.Instance?.CurrentState.Value} " +
                    $"downed={movement.GetComponent<Health>().IsDowned.Value} corner={corner}/{corners.Length}");
        }

        private static float PlanarDistance(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;

        private static void LogRuntimeMaterials(DungeonRoomNode room)
        {
            var renderers = FindObjectsByType<MeshRenderer>().Where(renderer => room.Contains(renderer.bounds.center));
            foreach (var renderer in renderers)
                foreach (var material in renderer.sharedMaterials)
                    if (material == null || material.shader == null || !material.shader.isSupported ||
                        material.shader.name is "Standard" or "Hidden/InternalErrorShader")
                        Debug.LogWarning($"{Tag} MATERIAL_ERROR {renderer.transform.root.name}/{renderer.name} material={material?.name} shader={material?.shader?.name}");
            foreach (var enemy in FindObjectsByType<EnemyStateMachine>().Where(item => room.Contains(item.transform.position)))
                foreach (var renderer in enemy.GetComponentsInChildren<Renderer>().Where(renderer => renderer.enabled))
                    Debug.Log($"{Tag} MATERIAL_ENEMY {enemy.name}/{renderer.name} {renderer.sharedMaterial?.name} {renderer.sharedMaterial?.shader?.name}");
        }

        private void VerifySpecialRoomMaterials()
        {
            string[] nodes = { "ChestBase", "LidMesh", "AltarBase", "FlameVisual", "ShopCounterBase", "SpinningCoin" };
            var renderers = FindObjectsByType<MeshRenderer>().Where(renderer => nodes.Contains(renderer.name)).ToArray();
            foreach (string node in nodes)
            {
                if (!renderers.Any(renderer => renderer.name == node))
                { Fail("material audit missing " + node); return; }
            }
            foreach (var renderer in renderers)
            {
                var material = renderer.sharedMaterial;
                if (material == null || material.shader == null || !material.shader.isSupported ||
                    material.shader.name != "Universal Render Pipeline/Lit")
                { Fail("invalid runtime URP material on " + renderer.name); return; }
                Debug.Log($"{Tag} MATERIAL_URP {renderer.transform.root.name}/{renderer.name} {material.name}");
            }
        }

        private IEnumerator CaptureMaterialComparison(DungeonRoomNode room, int step)
        {
            if (Environment.GetEnvironmentVariable("HELLFIRE_QA_MATERIAL_COMPARE") != "1") yield break;
            var chest = FindObjectsByType<LootChest>().FirstOrDefault(item => !item.IsBossChest && room.Contains(item.transform.position));
            if (chest == null) yield break;
            var renderers = chest.GetComponentsInChildren<MeshRenderer>().Where(renderer => renderer.name is "ChestBase" or "LidMesh").ToArray();
            var materials = renderers.Select(renderer => renderer.sharedMaterial).ToArray();
            for (int i = 0; i < renderers.Length; i++) renderers[i].sharedMaterial = null;
            try { yield return Capture($"Room-{step:00}-Chest-FormerEmptySlots"); }
            finally
            {
                for (int i = 0; i < renderers.Length; i++)
                    if (renderers[i] != null) renderers[i].sharedMaterial = materials[i];
            }
            yield return Capture($"Room-{step:00}-Chest-URP");
        }

        private IEnumerator WalkLoot(PlayerMovement movement, Keyboard keyboard, Mouse mouse)
        {
            var chest = FindObjectsByType<LootChest>().FirstOrDefault(item => item.IsSpawned && !item.IsBossChest);
            if (chest == null) { Fail("walk route treasure chest missing"); yield break; }
            if (_host)
            {
                var approach = chest.transform.position - chest.transform.forward * 2.15f;
                yield return WalkTo(movement, keyboard, mouse, approach, .85f);
                if (_finished) yield break;
                yield return OpenChestThroughInput(movement, keyboard, mouse, chest);
                if (_finished) yield break;
                if (!_vfxSolo)
                {
                    yield return WaitMark("walkLoot");
                    if (_finished) yield break;
                    if (FindObjectsByType<ItemPickup>().Any(item => item.IsSpawned && PlanarDistance(item.transform.position, chest.transform.position) < 6f))
                        Fail("picked-up treasure remained on server");
                    yield break;
                }
            }

            ItemPickup loot = null;
            yield return WaitFor(() => (loot = FindObjectsByType<ItemPickup>().FirstOrDefault(item => item.IsSpawned &&
                (item.Weapon != null || item.PowerUp != null) && PlanarDistance(item.transform.position, chest.transform.position) < 6f)) != null,
                "walk route replicated loot");
            if (_finished) yield break;
            var buff = movement.GetComponent<PlayerBuffManager>();
            var weapon = movement.GetComponent<WeaponController>();
            var expected = loot.Weapon;
            if (expected != null && expected == weapon.CurrentWeaponData) yield return Press(keyboard, Key.Digit1);
            if (expected != null && expected == weapon.CurrentWeaponData) yield return Press(keyboard, Key.Digit2);
            int rewards = 0;
            void Buff(PowerUpType _, float amount) => rewards++;
            void Swap(string _) { if (weapon.CurrentWeaponData == expected) rewards++; }
            buff.OnPowerUpApplied += Buff;
            weapon.OnWeaponChanged += Swap;
            try
            {
                yield return WalkTo(movement, keyboard, mouse, loot.transform.position, .35f, () => loot == null || !loot.IsSpawned);
                if (_finished) yield break;
                yield return WaitFor(() => (loot == null || !loot.IsSpawned) && rewards > 0, "walk route pickup rewards");
                if (_finished) yield break;
                yield return new WaitForSecondsRealtime(.25f);
                if (rewards != 1) { Fail($"walk loot rewards={rewards}"); yield break; }
                Debug.Log(Tag + " LAN_LOOT_ONCE");
                if (!_vfxSolo) Mark("walkLoot");
            }
            finally
            {
                buff.OnPowerUpApplied -= Buff;
                weapon.OnWeaponChanged -= Swap;
            }
        }
    }
}
#endif
