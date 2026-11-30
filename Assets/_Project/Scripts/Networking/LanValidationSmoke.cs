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
        private static string LanStep(string step) => SyncFile + "." + step;
        private static void Mark(string step) => File.WriteAllText(LanStep(step), step);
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
                    GameObject.Find("StatusText")?.GetComponent<TMP_Text>()?.text != "Địa chỉ IP không hợp lệ.")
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
                yield return WaitFor(() => SpawnedPlayers() == 2 && grid.SpawnRoom.Contains(player.transform.position) && GameObject.Find("LoadingPanel") == null, "both at valid spawn");
                if (_finished) yield break;
                var remote = FindObjectsByType<PlayerIdentity>().Single(p => p.IsSpawned && !p.IsOwner);
                var remoteStart = remote.transform.position;
                Mark(_host ? "hostSpawned" : "clientSpawned");
                yield return WaitMark(_host ? "clientSpawned" : "hostSpawned");
                if (_finished) yield break;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(_host ? Key.D : Key.A, Key.LeftShift));
                yield return new WaitForSecondsRealtime(.35f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return WaitFor(() => movement.StaminaFraction < .995f && Vector3.Distance(remoteStart, remote.transform.position) > .45f,
                    "sprint stamina and replicated movement", 3f);
                if (_finished) yield break;
                Debug.Log(Tag + " LAN_REMOTE_MOVEMENT_AND_STAMINA");

                var treasure = grid.Rooms.Values.First(room => room.RoomType == DungeonRoomType.Treasure);
                var route = FindRoute(grid, grid.SpawnRoom, treasure).Concat(FindRoute(grid, treasure, grid.BossRoom)).ToArray();
                var cleared = new HashSet<Vector2Int>();
                var previousRoom = grid.SpawnRoom;
                for (int i = 0; i < route.Length; i++)
                {
                    var room = route[i];
                    bool encounter = room.RoomType is DungeonRoomType.Combat or DungeonRoomType.Boss;
                    var target = DungeonEnemySpawner.GetValidSpawnPosition(room.WorldCenter, room, "LAN QA walk");
                    if (encounter && !cleared.Contains(room.GridPosition))
                    {
                        Vector3 axis = (previousRoom.WorldCenter - room.WorldCenter).normalized;
                        float halfWidth = Mathf.Abs(axis.x) > .5f ? room.Size.x * .5f : room.Size.y * .5f;
                        float side = _host ? .58f : -.58f;
                        var doorway = room.WorldCenter + axis * (halfWidth - .92f) + Vector3.Cross(Vector3.up, axis) * side;
                        yield return WalkTo(movement, keyboard, mouse, doorway, .23f);
                        if (_finished) yield break;
                        Mark($"door{i}-{(_host ? "Host" : "Client")}");
                        yield return WaitMark($"door{i}-{(_host ? "Client" : "Host")}");
                        if (_finished) yield break;
                        // Both clients cross the core boundary together, before the host gathers anyone outside the room.
                        string entryFile = LanStep($"door-clock{i}");
                        if (_host) File.WriteAllText(entryFile, DateTime.UtcNow.AddMilliseconds(650).Ticks.ToString());
                        long enterAt = 0;
                        yield return WaitFor(() => File.Exists(entryFile) && long.TryParse(File.ReadAllText(entryFile), out enterAt),
                            "synchronized doorway entry", 5f);
                        if (_finished) yield break;
                        yield return CrossDoorway(movement, keyboard, mouse, room, -axis, enterAt);
                        if (_finished) yield break;
                    }
                    yield return WalkTo(movement, keyboard, mouse, target, 1.7f, () => room.Contains(player.transform.position, encounter ? 2.0f : 3.0f));
                    if (_finished) yield break;
                    previousRoom = room;
                    Debug.Log($"{Tag} LAN_ROOM_ENTERED {i + 1}/{route.Length} {room.GridPosition} {room.RoomType}");
                    if (_host) yield return Capture($"Route-{i + 1:00}-{room.RoomType}");
                    Mark($"room{i}-{(_host ? "Host" : "Client")}");
                    yield return WaitMark($"room{i}-{(_host ? "Client" : "Host")}");
                    if (_finished) yield break;

                    if (room == treasure)
                    {
                        yield return WalkLoot(movement, keyboard, mouse);
                        if (_finished) yield break;
                        if (!_host) yield return Capture("Treasure-Picked-Up");
                    }
                    if (!encounter || !cleared.Add(room.GridPosition)) continue;

                    var gates = dungeon.Generator.RoomGates[room.GridPosition];
                    yield return WaitFor(() => gates.All(gate => gate.IsClosed) && FindObjectsByType<EnemyStateMachine>()
                        .Any(enemy => enemy.IsSpawned && room.Contains(enemy.transform.position)), "replicated gates closed and enemies spawned");
                    if (_finished) yield break;
                    Debug.Log($"{Tag} LAN_GATE_CLOSED {room.GridPosition}");
                    Mark($"gate{i}-{(_host ? "Host" : "Client")}");
                    yield return WaitMark($"gate{i}-{(_host ? "Client" : "Host")}");
                    if (_finished) yield break;
                    if (room == grid.BossRoom)
                    {
                        yield return CheckBossFight(movement, keyboard, mouse, room);
                        if (_finished) yield break;
                        break;
                    }
                    yield return Press(keyboard, Key.Digit2);
                    hitHud = false;
                    yield return FightThroughInput(movement, keyboard, mouse, room, () => gates.All(gate => !gate.IsClosed), 70f);
                    if (_finished) yield break;
                    Debug.Log($"{Tag} LAN_GATE_OPEN {room.GridPosition}");
                    if (_host) yield return Capture($"Route-{i + 1:00}-Cleared");
                    if (hitHud) Debug.Log(Tag + " LAN_HITMARKER");
                    var ally = remote.GetComponent<Health>();
                    if (ally.IsDowned.Value && !health.IsDowned.Value)
                    {
                        yield return WalkTo(movement, keyboard, mouse, remote.transform.position, 1.7f);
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
                    Mark($"clear{i}-{(_host ? "Host" : "Client")}");
                    yield return WaitMark($"clear{i}-{(_host ? "Client" : "Host")}");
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
            while (Time.realtimeSinceStartup < deadline && (stop == null || !stop()) && PlanarDistance(position.position, target) > tolerance)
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
            if ((stop == null || !stop()) && PlanarDistance(position.position, target) > tolerance)
                Fail($"walking to {target:F2} stalled at {position.position:F2}");
        }

        private static float PlanarDistance(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;

        private IEnumerator CrossDoorway(PlayerMovement movement, Keyboard keyboard, Mouse mouse,
            DungeonRoomNode room, Vector3 forward, long enterAt)
        {
            var camera = movement.PlayerCamera;
            float gain = .1f * Mathf.Max(.1f, PlayerPrefs.GetFloat("MouseSensitivity", 2f));
            // The server already has the host pose. Lead with the client to allow its owner transform to replicate.
            if (_host) enterAt += TimeSpan.FromMilliseconds(160).Ticks;
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!room.Contains(movement.transform.position, 2f) && Time.realtimeSinceStartup < deadline)
            {
                InputSystem.QueueDeltaStateEvent(mouse.delta, AimDelta(camera, forward, gain));
                bool advance = DateTime.UtcNow.Ticks >= enterAt && Vector3.Angle(camera.transform.forward, forward) < 6f;
                InputSystem.QueueStateEvent(keyboard, advance ? new KeyboardState(Key.W) : new KeyboardState());
                yield return null;
            }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            if (!room.Contains(movement.transform.position, 2f))
                Fail($"doorway entry stalled for room {room.GridPosition} at {movement.transform.position:F2}");
        }

        private IEnumerator FightWalkEncounter(PlayerMovement movement, Keyboard keyboard, Mouse mouse,
            DungeonRoomNode room, Func<bool> completed, float timeout)
        {
            var camera = movement.PlayerCamera;
            var health = movement.GetComponent<Health>();
            var weapon = movement.GetComponent<WeaponController>();
            var ally = FindObjectsByType<PlayerIdentity>().Single(player => player.IsSpawned && !player.IsOwner).GetComponent<Health>();
            var controller = movement.GetComponent<CharacterController>();
            float gain = .1f * Mathf.Max(.1f, PlayerPrefs.GetFloat("MouseSensitivity", 2f));
            float deadline = Time.realtimeSinceStartup + timeout;
            float nextScan = 0f, nextReport = 0f;
            int shots = 0, hits = 0;
            EnemyStateMachine[] enemies = Array.Empty<EnemyStateMachine>();
            void Fired() => shots++;
            void Hit(bool _) => hits++;
            weapon.OnWeaponFired += Fired;
            weapon.OnHitTargetConfirmed += Hit;
            try
            {
                while (movement != null && camera != null && health != null && ally != null && GameManager.Instance != null &&
                    !completed() && Time.realtimeSinceStartup < deadline && GameManager.Instance.CurrentState.Value != GameState.GameOver)
                {
                    float now = Time.realtimeSinceStartup;
                    if (now >= nextScan)
                    {
                        enemies = FindObjectsByType<EnemyStateMachine>().Where(enemy => enemy.IsSpawned &&
                            !enemy.GetComponent<Health>().IsDead.Value && room.Contains(enemy.transform.position, -1f)).ToArray();
                        nextScan = now + .17f;
                    }
                    if (now >= nextReport)
                    {
                        var hp = enemies.Where(enemy => enemy != null).Select(enemy =>
                            $"{enemy.GetType().Name}={enemy.GetComponent<Health>().CurrentHealth.Value:F0}");
                        Debug.Log($"{Tag} ENCOUNTER {room.GridPosition} hp={health.CurrentHealth.Value:F0}/{ally.CurrentHealth.Value:F0} shots={shots} hits={hits} enemies=[{string.Join(",", hp)}]");
                        nextReport = now + 5f;
                    }
                    if (health.IsDead.Value || health.IsDowned.Value)
                    {
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                        InputSystem.QueueStateEvent(mouse, new MouseState());
                        yield return new WaitForSecondsRealtime(.12f);
                        continue;
                    }

                    Vector3 position = movement.transform.position;
                    var nearest = enemies.Where(enemy => enemy != null).OrderBy(enemy => (enemy.transform.position - position).sqrMagnitude).FirstOrDefault();
                    float nearestRange = nearest == null ? 50f : PlanarDistance(nearest.transform.position, position);
                    bool canRescue = ally.IsDowned.Value && !ally.IsDead.Value && nearestRange > 5.5f;
                    if (canRescue && PlanarDistance(ally.transform.position, position) < 2.25f)
                    {
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                        InputSystem.QueueStateEvent(mouse, new MouseState());
                        yield return null;
                        continue;
                    }

                    bool visible = TryFindVisibleTarget(room, camera.transform.position, out Vector3 target);
                    float retreat = nearest is BossStateMachine ? 5.8f : 3.3f;
                    Vector3 stride = Vector3.zero;
                    if (nearestRange < retreat)
                        TryEncounterStep(room, position, nearest.transform.position, true, out stride);
                    else if (canRescue)
                        TryEncounterStep(room, position, ally.transform.position, false, out stride);
                    else if (!visible && nearest != null)
                        TryEncounterStep(room, position, nearest.transform.position, false, out stride);

                    bool sprintAway = stride != Vector3.zero && nearest is BossStateMachine && nearestRange < retreat;
                    Vector3 direction = visible && !sprintAway ? (target - camera.transform.position).normalized : stride;
                    var input = new MouseState();
                    if (direction.sqrMagnitude > .01f)
                    {
                        input.delta = AimDelta(camera, direction, gain);
                        bool fire = visible && !sprintAway && Vector3.Angle(camera.transform.forward, direction) < 3.0f;
                        if (fire) input = input.WithButton(MouseButton.Left);
                        if (visible && stride == Vector3.zero) input = input.WithButton(MouseButton.Right);
                    }
                    InputSystem.QueueStateEvent(mouse, input);
                    InputSystem.QueueStateEvent(keyboard, MovementKeys(movement.transform, stride,
                        nearestRange < retreat && movement.StaminaFraction > .25f, weapon.CurrentAmmo < 4 && !weapon.IsReloading));
                    if (stride != Vector3.zero && controller.velocity.sqrMagnitude < .05f)
                        nextScan = Mathf.Min(nextScan, now + .04f);
                    yield return null;
                }
                if (GameManager.Instance == null || movement == null || ally == null)
                    Fail($"walk encounter {room.GridPosition}/{room.RoomType} interrupted by session shutdown; sent={shots} hits={hits}");
                else if (!completed())
                    Fail($"walk encounter {room.GridPosition}/{room.RoomType} ended state={GameManager.Instance.CurrentState.Value} " +
                        $"hp={health.CurrentHealth.Value:F0}/{ally.CurrentHealth.Value:F0} sent={shots} hits={hits}");
            }
            finally
            {
                weapon.OnWeaponFired -= Fired;
                weapon.OnHitTargetConfirmed -= Hit;
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            }
        }

        private static KeyboardState MovementKeys(Transform player, Vector3 stride, bool sprint, bool reload)
        {
            var keys = new List<Key>(4);
            float forward = Vector3.Dot(player.forward, stride), side = Vector3.Dot(player.right, stride);
            if (forward > .33f) keys.Add(Key.W);
            else if (forward < -.33f) keys.Add(Key.S);
            if (side > .33f) keys.Add(Key.D);
            else if (side < -.33f) keys.Add(Key.A);
            if (sprint) keys.Add(Key.LeftShift);
            if (reload) keys.Add(Key.R);
            return new KeyboardState(keys.ToArray());
        }

        private static bool TryEncounterStep(DungeonRoomNode room, Vector3 position, Vector3 target, bool retreat, out Vector3 stride)
        {
            stride = Vector3.zero;
            if (!NavMesh.SamplePosition(position, out var from, 1f, NavMesh.AllAreas)) return false;
            if (!retreat && NavMesh.SamplePosition(target, out var to, 1.3f, NavMesh.AllAreas))
            {
                var path = new NavMeshPath();
                if (NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path) && path.corners.Length > 1)
                {
                    stride = Vector3.ProjectOnPlane(path.corners[1] - position, Vector3.up).normalized;
                    return true;
                }
            }
            float best = float.NegativeInfinity;
            for (int i = 0; i < 8; i++)
            {
                var candidate = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                var point = from.position + candidate * 2.7f;
                if (!room.Contains(point, .8f) || NavMesh.Raycast(from.position, point, out _, NavMesh.AllAreas)) continue;
                float score = PlanarDistance(point, target) * (retreat ? 1f : -1f);
                if (score <= best) continue;
                best = score;
                stride = candidate;
            }
            return stride != Vector3.zero;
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
                yield return Press(keyboard, Key.E);
                yield return WaitFor(() => chest.IsOpened.Value, "walk route treasure chest opened");
                if (_finished) yield break;
                yield return WaitMark("walkLoot");
                if (_finished) yield break;
                if (FindObjectsByType<ItemPickup>().Any(item => item.IsSpawned && PlanarDistance(item.transform.position, chest.transform.position) < 6f))
                    Fail("picked-up treasure remained on server");
                yield break;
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
                Mark("walkLoot");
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
