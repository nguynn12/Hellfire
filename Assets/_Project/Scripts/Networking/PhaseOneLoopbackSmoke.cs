#if HELLFIRE_PHASE1_SMOKE
using System;
using System.IO;
using System.Linq;
using System.Collections;
using Hellfire.AI;
using Hellfire.Combat;
using Hellfire.Dungeon;
using Hellfire.Items;
using Hellfire.Player;
using Hellfire.UI;
using Hellfire.Vfx;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.AI;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

namespace Hellfire.Networking
{
    // Compiled only into the QA build. Both players use the real scene and Netcode APIs.
    internal sealed partial class PhaseOneLoopbackSmoke : MonoBehaviour
    {
        private static ushort Port => ushort.TryParse(Environment.GetEnvironmentVariable("HELLFIRE_QA_PORT"), out ushort port)
            && port > 0 ? port : (ushort)17781;
        private const string Tag = "[PHASE1]";
        private static string SyncFile => Path.Combine(Path.GetTempPath(), "hellfire-qa-" + Port + "-lobby");
        private bool _host;
        private bool _testGameOver;
        private bool _finished;
        private string _captureDirectory;
        private bool _vfxProfile;
        private bool _vfxSolo;
        private bool _walkDungeon;
        private bool _profileViews;
        private bool _profileSettings;
        private GameplayPerformanceSmoke _performance;
        private string _motionDirectory;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void SetUp()
        {
            var args = Environment.GetCommandLineArgs();
            if (!args.Contains("-hfPhase1Host") && !args.Contains("-hfPhase1Client")) return;
            Application.runInBackground = true;
            var root = new GameObject("Phase one QA");
            DontDestroyOnLoad(root);
            var smoke = root.AddComponent<PhaseOneLoopbackSmoke>();
            smoke._host = args.Contains("-hfPhase1Host");
            smoke._testGameOver = args.Contains("-hfPhase1GameOver");
            smoke._vfxProfile = args.Contains("-hfVfxProfile");
            smoke._vfxSolo = args.Contains("-hfVfxSolo");
            smoke._walkDungeon = args.Contains("-hfLanWalk");
            smoke._captureDirectory = Environment.GetEnvironmentVariable("HELLFIRE_QA_CAPTURE_DIR");
            smoke._profileViews = args.Contains("-hfPerfViews");
            smoke._profileSettings = args.Contains("-hfPerfSettings");
            smoke._motionDirectory = Environment.GetEnvironmentVariable("HELLFIRE_QA_MOTION_DIR");
            string perfOutput = Environment.GetEnvironmentVariable("HELLFIRE_QA_PERF_DIR");
            if (!string.IsNullOrEmpty(perfOutput))
                smoke._performance = GameplayPerformanceSmoke.Start(root, Path.Combine(perfOutput, smoke._host ? "Host-frames.csv" : "Client-frames.csv"));
            smoke.StartCoroutine(args.Contains("-hfLanEdges") ? smoke.CheckLanEdges() : smoke.Run());
        }

        private IEnumerator Run()
        {
            yield return WaitFor(() => NetworkConnectManager.Instance != null, "MainMenu network bootstrap");
            if (_finished) yield break;
            Debug.Log(Tag + " MAIN_MENU " + SceneManager.GetActiveScene().name);
            if (_performance != null)
            {
                yield return new WaitForSecondsRealtime(5f);
                yield return _performance.WarmPipelineStates();
            }
            if (_profileSettings)
            {
                yield return CheckGraphicsProfileSettings();
                if (!_finished) Application.Quit(0);
                yield break;
            }
            if (_host && !string.IsNullOrEmpty(_captureDirectory))
            {
                yield return new WaitForSecondsRealtime(.4f);
                yield return Capture("MainMenu");
                var selected = EventSystem.current?.currentSelectedGameObject?.GetComponent<Button>();
                if (selected == null || selected.name != "HostButton")
                { Fail("MainMenu keyboard focus"); yield break; }
                var move = new AxisEventData(EventSystem.current) { moveDir = MoveDirection.Down };
                ExecuteEvents.Execute(selected.gameObject, move, ExecuteEvents.moveHandler);
                if (EventSystem.current.currentSelectedGameObject?.name != "JoinIpButton")
                { Fail("MainMenu keyboard navigation"); yield break; }
                if (!Click("SettingsButton")) { Fail("Settings button"); yield break; }
                yield return Capture("Settings");
                if (!CheckSettings()) { Fail("Settings backends"); yield break; }
                var shake = GameObject.Find("ScreenShakeToggle").GetComponent<Toggle>();
                bool originalShake = shake.isOn;
                shake.isOn = true;
                yield return new WaitForSecondsRealtime(.18f);
                yield return Capture("Settings-Enabled");
                shake.isOn = false;
                yield return new WaitForSecondsRealtime(.18f);
                yield return Capture("Settings-Disabled");
                shake.isOn = originalShake;
                if (!Click("SettingsBackBtn")) { Fail("Settings back"); yield break; }
            }

            if (!_host)
                yield return WaitFor(() => File.Exists(SyncFile), "host readiness");
            if (_finished) yield break;
            string entry = _host ? "HostButton" : "JoinIpButton";
            if (!Click(entry)) { Fail("MainMenu action missing: " + entry); yield break; }
            string addressField = _host ? "HostRoomNameInput" : "JoinIpInput";
            string portField = _host ? "HostPortInput" : "JoinPortInput";
            if (!Fill(addressField, _host ? "Phase1QA" : QaHostAddress) || !Fill(portField, Port.ToString()) ||
                !Click(_host ? "HostStartBtn" : "JoinConnectBtn"))
            { Fail("MainMenu connection form"); yield break; }

            yield return WaitFor(() => SceneManager.GetActiveScene().name == "Lobby" &&
                NetworkManager.Singleton?.LocalClient?.PlayerObject != null, "Lobby and local player");
            if (_finished) yield break;
            Debug.Log(Tag + " LOBBY " + (_host ? "Host" : "Client"));
            if (!string.IsNullOrEmpty(_captureDirectory))
            {
                yield return WaitFor(() => GameObject.Find("LobbyTitle")?.GetComponent<TMP_Text>()?.text == "Phase1QA",
                    "replicated room name");
                if (_finished) yield break;
            }

            if (_host)
            {
                File.WriteAllText(SyncFile, "Lobby");
                if (!_vfxProfile && !string.IsNullOrEmpty(_captureDirectory))
                {
                    yield return WaitFor(() => NetworkManager.Singleton.ConnectedClientsIds.Count == 2, "two Lobby players");
                    if (_finished) yield break;
                    var copy = GameObject.Find("CopyIpButton")?.GetComponent<Button>();
                    var pointer = PointerAt(copy?.transform as RectTransform, Vector2.zero);
                    if (pointer == null || copy.targetGraphic is not Image copyImage || copyImage.sprite == null)
                    { Fail("Lobby Copy IP graphic or hitbox"); yield break; }
                    ExecuteEvents.Execute(copy.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
                    yield return new WaitForSecondsRealtime(.15f);
                    Color hover = copyImage.canvasRenderer.GetColor();
                    ExecuteEvents.Execute(copy.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                    yield return new WaitForSecondsRealtime(.15f);
                    if (copyImage.canvasRenderer.GetColor() == hover)
                    { Fail("Lobby Copy IP pressed feedback"); yield break; }
                    ExecuteEvents.Execute(copy.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                    ExecuteEvents.Execute(copy.gameObject, pointer, ExecuteEvents.pointerExitHandler);
                    yield return new WaitForSecondsRealtime(.15f);
                    Debug.Log(Tag + " COPY_IP_POINTER_STATES");
                    yield return Capture("Lobby");
                    StartCoroutine(CaptureLoading());
                }
                yield return WaitFor(() => NetworkManager.Singleton.ConnectedClientsList.Count == (_vfxSolo ? 1 : 2) &&
                    NetworkManager.Singleton.ConnectedClientsList.All(client => client.PlayerObject != null) &&
                    NetworkManager.Singleton.ConnectedClientsList.Where(client => client.ClientId != NetworkManager.ServerClientId)
                        .All(client => client.PlayerObject.GetComponent<PlayerIdentity>()?.IsReady.Value == true), "both players ready");
                if (_finished) yield break;
                if (_performance != null) yield return new WaitForSecondsRealtime(5f);
                yield return WaitFor(() => Click("StartGameButton"), "Lobby Start Game button");
            }
            else
                yield return WaitFor(() => Click("ReadyButton"), "Lobby Ready button");
            if (_finished) yield break;

            yield return WaitFor(() => SceneManager.GetActiveScene().name == "Gameplay" &&
                GameManager.Instance?.CurrentState.Value == GameState.Playing &&
                DungeonManager.Instance?.Generator?.ActiveGrid != null, "Gameplay generating and ready");
            if (_finished) yield break;
            var dungeon = DungeonManager.Instance;
            var grid = dungeon.Generator.ActiveGrid;
            bool captureDungeonVfx = Environment.GetEnvironmentVariable("HELLFIRE_QA_VFX") == "1";
            bool checkWeaponMotion = Environment.GetEnvironmentVariable("HELLFIRE_QA_WEAPON_MOTION") == "1";
            string signature = string.Join(";", grid.Rooms.Values
                .OrderBy(room => room.GridPosition.x).ThenBy(room => room.GridPosition.y)
                .Select(room => $"{room.GridPosition}:{room.RoomType}:{room.Theme?.name}:{room.Size}:{room.ObstacleBounds.Count}"));
            Debug.Log($"{Tag} PLAYING seed={dungeon.DungeonSeed.Value} rooms={grid.Rooms.Count} signature={signature}");
            if (Environment.GetEnvironmentVariable("HELLFIRE_QA_BIOME_SHOTS") == "1")
            {
                if (_host) yield return CaptureBiomes(dungeon.Generator, grid);
                else yield return new WaitForSecondsRealtime(6f);
                if (!_finished) Application.Quit(0);
                yield break;
            }
            if (Environment.GetEnvironmentVariable("HELLFIRE_QA_HOLD_EDGES") == "1")
            {
                yield return CheckHoldInteractionEdges(grid);
                if (!_finished) Application.Quit(0);
                yield break;
            }
            if (_vfxSolo && _performance != null && Environment.GetEnvironmentVariable("HELLFIRE_QA_IMP_STRESS") == "1")
            {
                yield return WaitFor(() => GameObject.Find("LoadingPanel") == null, "Imp profile after loading overlay");
                if (_finished) yield break;
                yield return MeasureImpAnimation(grid.SpawnRoom);
                if (!_finished) Application.Quit(0);
                yield break;
            }
            if (!_vfxSolo && Environment.GetEnvironmentVariable("HELLFIRE_QA_IMP_ANIMATION") == "1")
            {
                yield return WaitFor(() => GameObject.Find("LoadingPanel") == null, "Imp QA after loading overlay");
                if (_finished) yield break;
                yield return CheckImpAnimation(grid.SpawnRoom);
                if (!_finished) Application.Quit(0);
                yield break;
            }
            if (_host && _vfxSolo && Environment.GetEnvironmentVariable("HELLFIRE_QA_CHARACTER_RIG") == "1")
            {
                yield return WaitFor(() => GameObject.Find("LoadingPanel") == null, "rig capture after loading overlay");
                if (_finished) yield break;
                yield return CheckCharacterAnimationRig();
                if (!_finished) Application.Quit(0);
                yield break;
            }
            if (captureDungeonVfx || _vfxProfile)
                if (!DungeonVfxSmoke.CheckPlacement(dungeon.Generator)) { Fail("Dungeon VFX placement"); yield break; }
            if (_profileViews && _performance != null)
            {
                yield return WaitFor(() => GameObject.Find("LoadingPanel") == null, "profiling after loading overlay");
                if (_finished) yield break;
                var camera = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<PlayerMovement>().PlayerCamera;
                yield return _performance.SampleViews(dungeon.Generator, camera);
                if (!_vfxSolo)
                {
                    string own = SyncFile + (_host ? ".perf-host" : ".perf-client");
                    string peer = SyncFile + (_host ? ".perf-client" : ".perf-host");
                    File.WriteAllText(own, "Complete");
                    yield return WaitFor(() => File.Exists(peer), "peer completed performance views", 60f);
                    if (_finished) yield break;
                    if (_host) yield return new WaitForSecondsRealtime(.75f);
                }
                _finished = true;
                Application.Quit(0);
                yield break;
            }
            if (_vfxProfile)
            {
                string done = Path.Combine(_captureDirectory, "profile.complete");
                if (_host)
                {
                    yield return WaitFor(() => GameObject.Find("LoadingPanel") == null, "profiling after loading overlay");
                    if (_finished) yield break;
                    var camera = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<PlayerMovement>().PlayerCamera;
                    yield return DungeonVfxSmoke.CaptureGameplay(dungeon.Generator, camera, Capture, _vfxSolo);
                    File.WriteAllText(done, "Profile complete");
                    yield return new WaitForSecondsRealtime(2f);
                }
                else
                    yield return WaitFor(() => File.Exists(done), "Host completed VFX profiling", 480f);
                if (!_finished)
                {
                    Debug.Log(Tag + " VFX_PROFILE_COMPLETE");
                    Application.Quit(0);
                }
                yield break;
            }
            if (Environment.GetEnvironmentVariable("HELLFIRE_QA_VISUALS") == "1")
            {
                if (!CheckDungeonArt(dungeon.Generator, grid)) { Fail("Dungeon art or open gates/NavMesh"); yield break; }
                if (_host)
                {
                    if (!_walkDungeon)
                    {
                        yield return CheckViewmodels(grid.SpawnRoom);
                        if (_finished) yield break;
                        yield return CaptureBiomes(dungeon.Generator, grid);
                        if (_finished) yield break;
                    }
                }
            }
            if (_host && checkWeaponMotion)
            {
                yield return CheckWeaponPresentation(grid.SpawnRoom);
                if (_finished) yield break;
            }
            if (_host && !string.IsNullOrEmpty(_captureDirectory))
            {
                yield return new WaitForSecondsRealtime(.65f);
                var health = GameObject.Find("HealthText")?.GetComponent<TMP_Text>();
                var stamina = GameObject.Find("StaminaText")?.GetComponent<TMP_Text>();
                if (health == null || string.IsNullOrEmpty(health.text) || stamina == null ||
                    !stamina.text.Contains("%") || GameObject.Find("FloorText") == null || GameObject.Find("DungeonMinimap") == null)
                { Fail("Health, stamina or floor HUD not displaying gameplay data"); yield break; }
                yield return Capture("Gameplay");
                var menuKeyboard = InputSystem.AddDevice<Keyboard>();
                yield return Press(menuKeyboard, Key.Escape);
                if (GameObject.Find("PauseMenuPanel") == null)
                { Fail("Pause overlay through Escape"); yield break; }
                yield return Capture("Pause");
                var pausedPlayer = NetworkManager.Singleton.LocalClient.PlayerObject;
                var pausedWeapon = pausedPlayer.GetComponent<WeaponController>();
                int ammoWhilePaused = pausedWeapon.CurrentAmmo;
                var menuMouse = InputSystem.AddDevice<Mouse>();
                InputSystem.QueueStateEvent(menuMouse, new MouseState().WithButton(MouseButton.Left));
                yield return new WaitForSecondsRealtime(.15f);
                InputSystem.RemoveDevice(menuMouse);
                if (pausedWeapon.CurrentAmmo != ammoWhilePaused)
                { Fail("Pause mouse click fired the weapon"); yield break; }
                if (!Click("ResumeButton")) { Fail("Pause resume"); yield break; }
                yield return Press(menuKeyboard, Key.Tab);
                if (GameObject.Find("DungeonMapPanel") != null)
                {
                    yield return Capture("Map");
                    yield return Press(menuKeyboard, Key.Tab);
                }
                InputSystem.RemoveDevice(menuKeyboard);
            }

            if (_walkDungeon)
            {
                VerifySpecialRoomMaterials();
                if (_finished) yield break;
                yield return WalkDungeon(dungeon, grid);
                if (_finished) yield break;
            }
            else if (_host)
            {
                var manager = NetworkManager.Singleton;
                var local = manager.LocalClient.PlayerObject;
                var keyboard = InputSystem.AddDevice<Keyboard>();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
                yield return new WaitForSecondsRealtime(.4f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                if (local.GetComponent<PlayerMovement>().StaminaFraction >= .995f)
                { Fail("Sprint did not consume stamina"); yield break; }
                Debug.Log(Tag + " STAMINA_CONSUMED");

                if (_testGameOver)
                {
                    if (Environment.GetEnvironmentVariable("HELLFIRE_QA_HOLD_E") == "1")
                    {
                        var stationMouse = InputSystem.AddDevice<Mouse>();
                        yield return CheckInteractionStations(local.GetComponent<PlayerMovement>(), keyboard, stationMouse);
                        InputSystem.RemoveDevice(stationMouse);
                        if (_finished) yield break;
                    }
                    yield return CheckReviveAndGameOver(local, grid.SpawnRoom, keyboard);
                    if (_finished) yield break;
                }
                else
                {
                    yield return CheckVictoryRoute(dungeon, grid, local, keyboard, InputSystem.AddDevice<Mouse>());
                    if (_finished) yield break;
                }
            }

            if (!_walkDungeon && !_host && !_testGameOver)
            {
                yield return CheckClientLoot(captureDungeonVfx || checkWeaponMotion);
                if (_finished) yield break;
                var movement = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<PlayerMovement>();
                var keyboard = Keyboard.current;
                var mouse = InputSystem.AddDevice<Mouse>();
                var combat = grid.Rooms.Values.First(room => room.RoomType == DungeonRoomType.Combat);
                var gates = dungeon.Generator.RoomGates[combat.GridPosition];
                yield return WaitFor(() => combat.Contains(movement.transform.position) && gates.All(gate => gate.IsClosed),
                    "Client combat smoke room");
                if (_finished) yield break;
                yield return Press(keyboard, Key.Digit2);
                yield return FightThroughInput(movement, keyboard, mouse, combat, () => gates.All(gate => !gate.IsClosed), 90f);
                if (_finished) yield break;
                yield return CheckBossFight(movement, keyboard, mouse, grid.BossRoom);
                if (_finished) yield break;
            }

            if (!_host && _testGameOver && Environment.GetEnvironmentVariable("HELLFIRE_QA_CLIENT_REVIVE") == "1")
            {
                yield return CheckClientRevivesHost();
                if (_finished) yield break;
            }

            if (!_host && _testGameOver && checkWeaponMotion)
            {
                var player = NetworkManager.Singleton.LocalClient.PlayerObject;
                var health = player.GetComponent<Health>();
                var viewmodel = player.GetComponentInChildren<WeaponViewmodelPresenter>(true);
                yield return WaitFor(() => health.IsDowned.Value && viewmodel != null && !viewmodel.CanShow,
                    "downed hides local weapon viewmodel", 140f);
                if (_finished) yield break;
                Debug.Log(Tag + " WEAPON_PRESENTATION_DOWNED_HIDDEN");
            }

            GameState expected = _testGameOver ? GameState.GameOver : GameState.Victory;
            yield return WaitFor(() => GameManager.Instance?.CurrentState.Value == expected, $"replicated {expected}",
                (captureDungeonVfx || checkWeaponMotion) && !_host && _testGameOver ? 140f : 45f);
            if (_finished) yield break;
            if (checkWeaponMotion)
            {
                var local = NetworkManager.Singleton.LocalClient.PlayerObject;
                var viewmodel = local.GetComponentInChildren<WeaponViewmodelPresenter>(true);
                yield return WaitFor(() => viewmodel != null && !viewmodel.CanShow, "result hides local weapon viewmodel");
                if (_finished) yield break;
                var remote = FindObjectsByType<WeaponController>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(player => player.IsSpawned && !player.IsOwner).ToArray();
                if (remote.Length == 0 || remote.Any(player =>
                    player.GetComponentInChildren<WeaponViewmodelPresenter>(true)?.Audio != null ||
                    player.PresentationAudioSource != null && player.PresentationAudioSource.isPlaying) ||
                    viewmodel.Audio != null && viewmodel.Audio.HandlingSource.isPlaying ||
                    local.GetComponent<WeaponController>().PresentationAudioSource.isPlaying)
                { Fail("remote or completed match played local weapon audio"); yield break; }
                Debug.Log($"{Tag} AUDIO_OWNER_ONLY remote={remote.Length}");
                Debug.Log(Tag + " WEAPON_PRESENTATION_RESULT_HIDDEN");
            }
            Debug.Log(Tag + " " + expected.ToString().ToUpperInvariant() + " " + (_host ? "Host" : "Client"));
            if (_walkDungeon && expected == GameState.Victory)
            {
                yield return WaitFor(() => FindObjectsByType<LootChest>().Any(chest => chest.IsSpawned && chest.IsBossChest),
                    "boss reward chest replicated");
                if (_finished) yield break;
                VerifySpecialRoomMaterials();
                if (_finished) yield break;
            }
            string prefix = _testGameOver ? "GameOver" : "Victory";
            yield return WaitFor(() => GameObject.Find(prefix + "OverlayPanel") != null, "visible result panel");
            if (_finished) yield break;
            if (_host)
            {
                yield return new WaitForSecondsRealtime(.5f);
                yield return Capture(prefix);
                yield return new WaitForSecondsRealtime(1f);
                var button = GameObject.Find(prefix + "ReturnButton")?.GetComponent<Button>();
                if (button == null || !button.IsInteractable())
                { Fail("Host result button missing"); yield break; }
                button.onClick.Invoke();
            }
            else
            {
                if (GameObject.Find(prefix + "WaitingText") == null || GameObject.Find(prefix + "ReturnButton") != null)
                { Fail("Client result view"); yield break; }
                yield return Capture(prefix);
            }

            yield return WaitFor(() => SceneManager.GetActiveScene().name == "Lobby" &&
                GameManager.Instance?.CurrentState.Value == GameState.Lobby, "return to Lobby for both players");
            if (_finished) yield break;
            Debug.Log(Tag + " RETURN_LOBBY " + (_host ? "Host" : "Client"));
            if (Environment.GetEnvironmentVariable("HELLFIRE_QA_SECOND_RUN") == "1")
            {
                yield return CheckSecondRun(dungeon, grid);
                if (_finished) yield break;
            }
            if (_host) yield return new WaitForSecondsRealtime(1.5f);
            _finished = true;
            Application.Quit(0);
        }

        private static bool CheckDungeonArt(DungeonGenerator generator, DungeonGrid grid)
        {
            var root = generator.GeometryRoot;
            var art = root.GetComponentsInChildren<MeshRenderer>()
                .Where(renderer => renderer.name.Contains("_WallTiles") || renderer.name.StartsWith("Lava") || renderer.name.StartsWith("Ice"))
                .GroupBy(renderer => renderer.name, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => $"{group.Key}={group.Count()}").ToArray();
            foreach (string biome in new[] { "Lava", "Ice" })
            foreach (string kind in new[] { "_WallTiles", "DoorWay", "Gate", "Pillar" })
                if (!art.Any(item => item.StartsWith(biome + kind, StringComparison.Ordinal))) return false;
            foreach (string surface in new[] { "MasonryFloor", "MasonryVault" })
            {
                var renderers = root.GetComponentsInChildren<MeshRenderer>().Where(renderer => renderer.name == surface).ToArray();
                if (renderers.Length != grid.Rooms.Count + grid.Corridors.Count ||
                    renderers.Any(renderer => renderer.GetComponent<Collider>() != null ||
                        renderer.sharedMaterial.GetTexture("_BaseMap") == null ||
                        renderer.sharedMaterial.GetTexture("_BumpMap") == null))
                    return false;
            }

            foreach (var gates in generator.RoomGates.Values)
            foreach (var gate in gates)
                if (gate.IsClosed || gate.GetComponent<BoxCollider>().enabled) return false;

            var path = new NavMeshPath();
            foreach (var corridor in grid.Corridors)
            {
                Vector3 a = grid.Rooms[corridor.RoomA].WorldCenter;
                Vector3 b = grid.Rooms[corridor.RoomB].WorldCenter;
                if (!NavMesh.SamplePosition(a, out var start, 2.5f, NavMesh.AllAreas) ||
                    !NavMesh.SamplePosition(b, out var end, 2.5f, NavMesh.AllAreas) ||
                    !NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path) ||
                    path.status != NavMeshPathStatus.PathComplete) return false;
            }
            Debug.Log($"{Tag} VISUAL_NAVMESH edges={grid.Corridors.Count}, " + string.Join(";", art));
            return true;
        }

        private IEnumerator CheckViewmodels(DungeonRoomNode spawn)
        {
            var local = NetworkManager.Singleton.LocalClient.PlayerObject;
            var movement = local.GetComponent<PlayerMovement>();
            var weapon = local.GetComponent<WeaponController>();
            var camera = movement.PlayerCamera;
            var keys = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            var socket = camera.transform.Find("WeaponViewmodel");
            if (socket == null) { Fail("FPS viewmodel mount"); yield break; }

            Vector2Int exit = spawn.ConnectedNeighbors[0] - spawn.GridPosition;
            InputSystem.QueueDeltaStateEvent(mouse.delta, AimDelta(camera, new Vector3(exit.x, -.035f, exit.y),
                .1f * Mathf.Max(.1f, PlayerPrefs.GetFloat("MouseSensitivity", 2f))));
            yield return new WaitForSecondsRealtime(.30f);
            string[] models = { "HellsWhisper_Approved_Task13_Runtime", "EquippedViewmodel_smg",
                "EquippedViewmodel_shotgun", "EquippedViewmodel_rifle" };
            string[] captions = { "HellsWhisper", "IronShredder", "Bonecrusher", "ObsidianFang" };
            for (int i = 0; i < models.Length; i++)
            {
                yield return Press(keys, (Key)((int)Key.Digit1 + i));
                var model = socket.Find(models[i]);
                yield return WaitFor(() => (model = socket.Find(models[i])) != null && model.gameObject.activeInHierarchy,
                    "visible viewmodel " + captions[i]);
                if (_finished) yield break;
                if (weapon.CurrentWeaponData.ViewmodelPrefab == null || model.GetComponentsInChildren<MeshRenderer>().Length == 0 ||
                    model.GetComponentsInChildren<Collider>().Any(collider => collider.enabled))
                { Fail("viewmodel references or collider " + captions[i]); yield break; }
                yield return Capture(captions[i] + "-Hip");
                var strafe = i % 2 == 0 ? Key.D : Key.A;
                Vector3 start = movement.transform.position;
                InputSystem.QueueStateEvent(keys, new KeyboardState(strafe));
                yield return new WaitForSecondsRealtime(.25f);
                yield return Capture(captions[i] + "-Moving");
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                if (Vector3.Distance(start, movement.transform.position) < .05f || !model.gameObject.activeInHierarchy)
                { Fail("viewmodel during strafe " + captions[i]); yield break; }
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
                yield return WaitFor(() => weapon.IsAimingDownSights && camera.fieldOfView < 72f, "ADS " + captions[i]);
                if (_finished) yield break;
                yield return new WaitForSecondsRealtime(.22f);
                yield return Capture(captions[i] + "-ADS");
                InputSystem.QueueStateEvent(mouse, new MouseState());
                yield return WaitFor(() => !weapon.IsAimingDownSights, "release ADS " + captions[i]);
                if (_finished) yield break;
                Debug.Log($"{Tag} VIEWMODEL_ADS {captions[i]}");
            }
            yield return Press(keys, Key.Digit1);
            InputSystem.RemoveDevice(keys);
            InputSystem.RemoveDevice(mouse);
        }

        private IEnumerator CaptureBiomes(DungeonGenerator generator, DungeonGrid grid)
        {
            if (string.IsNullOrEmpty(_captureDirectory)) yield break;
            yield return WaitFor(() => GameObject.Find("LoadingPanel") == null, "dungeon preview without loading overlay");
            if (_finished) yield break;
            yield return new WaitForSecondsRealtime(.40f);
            var camera = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<PlayerMovement>().PlayerCamera.transform;
            Vector3 originalPosition = camera.localPosition;
            Quaternion originalRotation = camera.localRotation;
            try
            {
                foreach (string biome in new[] { "Lava", "Ice" })
                {
                    var room = grid.Rooms.Values.FirstOrDefault(candidate => candidate.RoomType == DungeonRoomType.Combat &&
                        candidate.ObstacleBounds.Count > 0 && generator.GeometryRoot
                            .Find($"Room_{candidate.GridPosition.x}_{candidate.GridPosition.y}_{candidate.RoomType}")
                            ?.Find(biome + "Pillar(Clone)") != null);
                    if (room == null)
                    {
                        Debug.Log($"{Tag} No {biome} combat room with a pillar at this seed");
                        continue;
                    }
                    Vector2Int exit = room.ConnectedNeighbors[0] - room.GridPosition;
                    Vector3 forward = new Vector3(exit.x, 0f, exit.y);
                    Vector3 right = Vector3.Cross(Vector3.up, forward);
                    camera.SetPositionAndRotation(room.WorldCenter - forward * 4f - right * 2.25f + Vector3.up * 1.65f,
                        Quaternion.LookRotation(forward + right * .24f + Vector3.down * .06f));
                    yield return null;
                    yield return Capture(biome + "-CombatRoom");
                }
            }
            finally
            {
                camera.SetLocalPositionAndRotation(originalPosition, originalRotation);
            }
        }

        private IEnumerator CaptureLoading()
        {
            yield return WaitFor(() => GameObject.Find("LoadingPanel") != null, "loading overlay");
            if (!_finished) yield return Capture("Loading");
        }

        private IEnumerator CaptureMotion(string moment, float duration)
        {
            if (string.IsNullOrEmpty(_motionDirectory)) yield break;
            string role = _host ? "Host" : "Client";
            string folder = Path.Combine(_motionDirectory, moment + "-" + role);
            Directory.CreateDirectory(folder);
            double start = Time.realtimeSinceStartupAsDouble;
            var endOfFrame = new WaitForEndOfFrame();
            var pause = new WaitForSecondsRealtime(.12f);
            while (Time.realtimeSinceStartupAsDouble - start < duration)
            {
                yield return endOfFrame;
                int milliseconds = Mathf.RoundToInt((float)(Time.realtimeSinceStartupAsDouble - start) * 1000f);
                var snapshot = ScreenCapture.CaptureScreenshotAsTexture();
                if (snapshot == null) yield break;
                File.WriteAllBytes(Path.Combine(folder, $"{milliseconds:00000}.jpg"), snapshot.EncodeToJPG(76));
                Destroy(snapshot);
                yield return pause;
            }
        }

        private IEnumerator Capture(string screen)
        {
            if (string.IsNullOrEmpty(_captureDirectory)) yield break;
            yield return new WaitForEndOfFrame();
            var snapshot = ScreenCapture.CaptureScreenshotAsTexture();
            if (snapshot == null) { Fail("Screenshot " + screen); yield break; }
            SaveScreenshot(screen, snapshot);
            Destroy(snapshot);
        }

        private void SaveScreenshot(string screen, Texture2D snapshot)
        {
            Directory.CreateDirectory(_captureDirectory);
            string role = _host ? "Host" : "Client";
            File.WriteAllBytes(Path.Combine(_captureDirectory, screen + "-" + role + ".png"), snapshot.EncodeToPNG());
            Debug.Log($"{Tag} CAPTURE {screen} {role} {snapshot.width}x{snapshot.height}");
        }

        private static PointerEventData PointerAt(RectTransform target, Vector2 localOffset)
        {
            if (target == null || EventSystem.current == null) return null;
            Canvas.ForceUpdateCanvases();
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(localOffset)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            return hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(target) ? pointer : null;
        }

        private IEnumerator CheckGraphicsProfileSettings()
        {
            if (!Click("SettingsButton")) { Fail("Settings button"); yield break; }
            yield return new WaitForSecondsRealtime(.5f);
            yield return Capture("Graphics-BeforeSwitch");
            var button = GameObject.Find("GraphicsProfileButton")?.GetComponent<Button>();
            var label = GameObject.Find("GraphicsProfileValue")?.GetComponent<TMP_Text>();
            if (button == null || label == null)
            { Fail("graphics profile control; profiles=" + string.Join(",", QualitySettings.names)); yield break; }
            var pointer = PointerAt(button.transform as RectTransform, Vector2.zero);
            if (pointer == null)
            { Fail("graphics profile hitbox"); yield break; }
            var vfx = GameObject.Find("EnvironmentVfxValue")?.GetComponent<TMP_Text>();
            if (vfx == null) { Fail("environment effects label missing"); yield break; }
            vfx.ForceMeshUpdate();
            if (vfx.isTextTruncated) { Fail("environment effects label truncated"); yield break; }

            string saved = PlayerPrefs.GetString("GraphicsProfile", "");
            bool original = GameSettings.UsesPerformanceProfile;
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                    bool expected = i == 0 ? !original : original;
                    string profile = expected ? "Mobile" : "PC";
                    if (GameSettings.UsesPerformanceProfile != expected || PlayerPrefs.GetString("GraphicsProfile") != profile ||
                        label.text.Contains("Performance") != expected)
                    { Fail("graphics profile switch and persistence"); yield break; }
                    yield return new WaitForSecondsRealtime(.25f);
                    label.ForceMeshUpdate();
                    if (label.isTextTruncated) { Fail("graphics profile label truncated"); yield break; }
                    yield return Capture("Graphics-" + profile);
                    Debug.Log($"{Tag} GRAPHICS_SETTINGS {profile} {Screen.width}x{Screen.height}");
                }
            }
            finally
            {
                GameSettings.SetPerformanceProfile(original);
                if (string.IsNullOrEmpty(saved)) PlayerPrefs.DeleteKey("GraphicsProfile");
                else PlayerPrefs.SetString("GraphicsProfile", saved);
                PlayerPrefs.Save();
            }
        }

        private static bool CheckSettings()
        {
            var fov = GameObject.Find("FovSlider")?.GetComponent<Slider>();
            var volume = GameObject.Find("VolumeSlider")?.GetComponent<Slider>();
            var shake = GameObject.Find("ScreenShakeToggle")?.GetComponent<Toggle>();
            var vfx = GameObject.Find("EnvironmentVfxButton")?.GetComponent<Button>();
            var vfxText = GameObject.Find("EnvironmentVfxValue")?.GetComponent<TMP_Text>();
            if (fov == null || volume == null || shake == null || vfx == null || vfxText == null) return false;
            var originalVfx = GameSettings.EnvironmentVfx;
            bool vfxConnected = true;
            for (int i = 0; i < 3; i++)
            {
                vfx.onClick.Invoke();
                var expected = (EnvironmentVfxQuality)(((int)originalVfx + i + 1) % 3);
                string label = expected.ToString();
                vfxConnected &= GameSettings.EnvironmentVfx == expected && PlayerPrefs.GetInt("EnvironmentVfxQuality") == (int)expected &&
                    vfxText.text.EndsWith(label, StringComparison.Ordinal);
            }
            float originalFov = fov.value;
            float originalVolume = volume.value;
            bool originalShake = shake.isOn;
            fov.value = originalFov < 100f ? 105f : 80f;
            volume.value = originalVolume < .5f ? .8f : .35f;
            var pointer = PointerAt(shake.transform as RectTransform, new Vector2(-190f, 0f));
            if (pointer != null) ExecuteEvents.Execute(shake.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            var state = GameObject.Find("ShakeStateText")?.GetComponent<TMP_Text>();
            bool connected = vfxConnected && Mathf.Approximately(GameSettings.FieldOfView, fov.value) &&
                Mathf.Approximately(AudioListener.volume, volume.value) &&
                GameSettings.ReduceScreenShake == shake.isOn && shake.isOn != originalShake &&
                state?.text == (shake.isOn ? "On" : "Off");
            fov.value = originalFov;
            volume.value = originalVolume;
            shake.isOn = originalShake;
            if (connected) Debug.Log(Tag + " SETTINGS_CHANGE_AND_RESTORE");
            return connected;
        }

        private IEnumerator CheckReviveAndGameOver(NetworkObject hostPlayer, DungeonRoomNode spawn, Keyboard keyboard)
        {
            var players = NetworkManager.Singleton.ConnectedClientsList;
            var client = players.First(player => player.ClientId != NetworkManager.ServerClientId).PlayerObject;
            Vector3 origin = DungeonEnemySpawner.GetValidSpawnPosition(spawn.WorldCenter, spawn, "Phase 1 QA revive");
            hostPlayer.GetComponent<PlayerMovement>().TeleportOwnerClientRpc(origin, Quaternion.identity);
            client.GetComponent<PlayerMovement>().TeleportOwnerClientRpc(origin + Vector3.right, Quaternion.identity);
            yield return WaitFor(() => Vector3.Distance(hostPlayer.transform.position, client.transform.position) < 1.7f, "revive distance");
            if (_finished) yield break;
            bool clientRescues = Environment.GetEnvironmentVariable("HELLFIRE_QA_CLIENT_REVIVE") == "1";
            var health = (clientRescues ? hostPlayer : client).GetComponent<Health>();
            health.TakeDamage(10000f, HitboxType.Torso, ulong.MaxValue);
            yield return WaitFor(() => health.IsDowned.Value, "teammate downed");
            if (_finished) yield break;
            if (clientRescues)
            {
                yield return WaitFor(() => !health.IsDowned.Value && health.CurrentHealth.Value > 0f, "host revived by Client");
                if (_finished) yield break;
                yield return WaitMark("clientRevivedHost");
                if (_finished) yield break;
            }
            else
            {
                yield return ReviveTeammateThroughInput(hostPlayer.GetComponent<PlayerMovement>(), keyboard, health);
                if (_finished) yield break;
            }
            foreach (var player in players)
                player.PlayerObject.GetComponent<Health>().TakeDamage(10000f, HitboxType.Torso, ulong.MaxValue);
        }

        private IEnumerator CheckClientRevivesHost()
        {
            var movement = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<PlayerMovement>();
            Health host = null;
            yield return WaitFor(() => (host = PlayerIdentity.All.FirstOrDefault(p => p != null && !p.IsOwner)?.GetComponent<Health>()) != null &&
                host.IsDowned.Value, "client sees downed Host");
            if (_finished) yield break;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            yield return ReviveTeammateThroughInput(movement, keyboard, host);
            InputSystem.RemoveDevice(keyboard);
            if (!_finished) Mark("clientRevivedHost");
        }

        private IEnumerator ReviveTeammateThroughInput(PlayerMovement movement, Keyboard keyboard, Health health)
        {
            if (!string.IsNullOrEmpty(_captureDirectory))
            {
                yield return WaitFor(() => GameObject.Find("DownedOverlay")?.GetComponentInChildren<TMP_Text>()?.text.StartsWith("Downed") == true,
                    "teammate downed HUD");
                if (_finished) yield break;
                yield return Capture("TeammateDowned");
            }
            var mouse = InputSystem.AddDevice<Mouse>();
            yield return AimInteraction(movement, mouse, health.transform.position + Vector3.up * .8f, health);
            if (_finished) yield break;
            if (!string.IsNullOrEmpty(_motionDirectory)) StartCoroutine(CaptureMotion("Revive-HoldE", 4.2f));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
            yield return WaitFor(() => !health.IsDowned.Value && health.CurrentHealth.Value > 0f, "revive completed by player input");
            if (_finished) yield break;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.RemoveDevice(mouse);
            Debug.Log(Tag + (_host ? " REVIVE_CLIENT" : " REVIVE_HOST"));
            if (!string.IsNullOrEmpty(_captureDirectory))
            {
                var teammate = GameObject.Find("TeammateSlot")?.transform;
                var healthFill = teammate?.Find("HealthBar/Fill") as RectTransform;
                if (healthFill == null ||
                    !Mathf.Approximately(healthFill.anchorMax.x, health.CurrentHealth.Value / health.MaxHealth))
                { Fail("teammate HUD health fill after revive"); yield break; }
                Debug.Log(Tag + " TEAMMATE_HUD_HEALTH");
            }
        }

        private IEnumerator CheckVictoryRoute(DungeonManager dungeon, DungeonGrid grid, NetworkObject local,
            Keyboard keyboard, Mouse mouse)
        {
            var movement = local.GetComponent<PlayerMovement>();
            var weapon = local.GetComponent<WeaponController>();
            if (weapon.AvailableWeapons.Count < 4 || weapon.AvailableWeapons.Any(data => data == null))
            { Fail("Player loadout references"); yield break; }

            int initial = weapon.CurrentAmmo;
            var pistol = weapon.CurrentWeaponData;
            if (pistol.FireSound == null) { Fail("Pistol fire clip missing"); yield break; }
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return WaitFor(() => weapon.CurrentAmmo == initial - 1, "Pistol input and ammo");
            if (_finished) yield break;
            InputSystem.QueueStateEvent(mouse, new MouseState());

            yield return Press(keyboard, Key.Digit4);
            yield return WaitFor(() => weapon.CurrentWeaponData != pistol, "Rifle selection");
            if (_finished) yield break;
            var rifle = weapon.CurrentWeaponData;
            if (rifle.FireSound == null) { Fail("Rifle fire clip missing"); yield break; }
            yield return Press(keyboard, Key.Digit1);
            if (weapon.CurrentWeaponData != pistol || weapon.CurrentAmmo != initial - 1)
            { Fail("Pistol magazine did not survive weapon switch"); yield break; }

            yield return Press(keyboard, Key.R);
            yield return WaitFor(() => weapon.IsReloading, "reload starts via R");
            if (_finished) yield break;
            yield return WaitFor(() => !weapon.IsReloading && weapon.CurrentAmmo == initial, "reload fills magazine");
            if (_finished) yield break;
            var ammoText = GameObject.Find("AmmoText")?.GetComponent<TextMeshProUGUI>();
            if (ammoText == null || ammoText.text != $"{initial} / {pistol.MagSize}")
            { Fail("Ammo HUD did not reflect reload"); yield break; }

            yield return Press(keyboard, Key.Digit4);
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
            yield return WaitFor(() => weapon.IsAimingDownSights && movement.PlayerCamera.fieldOfView < 75f, "ADS input and FOV");
            if (_finished) yield break;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return WaitFor(() => !weapon.IsAimingDownSights, "ADS release");
            if (_finished) yield break;
            Debug.Log(Tag + " LOADOUT_PISTOL_RIFLE_RELOAD_ADS");

            var chest = FindObjectsByType<LootChest>().FirstOrDefault(item => item.IsSpawned && !item.IsBossChest);
            if (chest == null) { Fail("spawned treasure chest missing"); yield break; }
            var awayFromDrop = chest.transform.position - chest.transform.forward * 2.35f;
            movement.TeleportOwnerClientRpc(awayFromDrop, Quaternion.identity);
            yield return new WaitForSecondsRealtime(.25f);
            yield return OpenChestThroughInput(movement, keyboard, mouse, chest);
            if (_finished) yield break;

            ItemPickup loot = FindObjectsByType<ItemPickup>().FirstOrDefault(item => item.IsSpawned);
            if (loot == null)
            {
                yield return WaitFor(() => (loot = FindObjectsByType<ItemPickup>().FirstOrDefault(item => item.IsSpawned)) != null, "chest item spawn");
                if (_finished) yield break;
            }
            var remote = NetworkManager.Singleton.ConnectedClientsList.First(client => client.ClientId != NetworkManager.ServerClientId).PlayerObject;
            var lootPoint = loot.transform.position;
            Vector3 approach = lootPoint + chest.transform.right * 1.75f;
            approach.y = chest.transform.position.y;
            Vector3 toward = lootPoint - approach;
            toward.y = 0f;
            Debug.Log($"{Tag} SEND_PICKUP_APPROACH player={remote.OwnerClientId} item={loot.NetworkObjectId} point={lootPoint} approach={approach}");
            remote.GetComponent<PlayerMovement>().TeleportOwnerClientRpc(approach, Quaternion.LookRotation(toward),
                new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { remote.OwnerClientId } } });
            yield return WaitFor(() => loot == null || !loot.IsSpawned, "loot consumed on server");
            if (_finished) yield break;
            Debug.Log(Tag + " HOST_OBSERVED_LOOT_DESPAWN");

            var combat = grid.Rooms.Values.First(room => room.RoomType == DungeonRoomType.Combat);
            Teleport(local, combat);
            Teleport(remote, combat, Vector3.right * 2f);
            yield return WaitFor(() => dungeon.IsRoomLocked(combat.GridPosition) &&
                dungeon.EnemySpawner.GetAliveEnemyCountInRoom(combat.GridPosition) > 0, "combat gate and enemy spawn");
            if (_finished) yield break;
            if (!NetworkManager.Singleton.ConnectedClientsList.All(client => combat.Contains(client.PlayerObject.transform.position)))
            { Fail("Party not inside the locked combat room"); yield break; }
            if (Environment.GetEnvironmentVariable("HELLFIRE_QA_VISUALS") == "1" &&
                (!dungeon.Generator.RoomGates.TryGetValue(combat.GridPosition, out var gates) ||
                 gates.Any(gate => !gate.IsClosed || !gate.GetComponent<BoxCollider>().enabled ||
                     !gate.GetComponent<NavMeshObstacle>().enabled)))
            { Fail("closed gate collider and nav obstacle"); yield break; }
            Debug.Log(Tag + " COMBAT_ROOM_LOCKED");
            if (Environment.GetEnvironmentVariable("HELLFIRE_QA_VFX") == "1")
                yield return Capture("VFX-Combat-Readability");

            int hits = 0;
            void CountHit(bool _) => hits++;
            weapon.OnHitTargetConfirmed += CountHit;
            try
            {
                yield return FightThroughInput(movement, keyboard, mouse, combat,
                    () => !dungeon.IsRoomLocked(combat.GridPosition), 90f);
                if (_finished) yield break;
                if (hits == 0) { Fail("No hits confirmed through real input"); yield break; }
                Debug.Log($"{Tag} COMBAT_CLEARED_WITH_INPUT hits={hits}");

                var boss = grid.Rooms.Values.First(room => room.RoomType == DungeonRoomType.Boss);
                Teleport(local, boss);
                Teleport(remote, boss, Vector3.right * 3f);
                yield return CheckBossFight(movement, keyboard, mouse, boss);
            }
            finally
            {
                weapon.OnHitTargetConfirmed -= CountHit;
            }
        }

        private IEnumerator CheckBossFight(PlayerMovement movement, Keyboard keyboard, Mouse mouse, DungeonRoomNode room)
        {
            var weapon = movement.GetComponent<WeaponController>();
            yield return WaitFor(() => !weapon.IsReloading, "ready to switch loadout for Boss");
            if (_finished) yield break;
            int loadout = _walkDungeon && _host ? 3 : 1;
            yield return Press(keyboard, loadout == 3 ? Key.Digit4 : Key.Digit2);
            if (weapon.CurrentWeaponData != weapon.AvailableWeapons[loadout])
            { Fail("Boss loadout switch did not register"); yield break; }
            yield return WaitFor(() => BossStateMachine.ActiveBoss != null &&
                GameManager.Instance.CurrentState.Value == GameState.BossFight && room.Contains(movement.transform.position),
                "boss and local player in the encounter");
            if (_finished) yield break;
            var boss = BossStateMachine.ActiveBoss.GetComponent<Health>();
            var presenter = movement.GetComponentInChildren<WeaponViewmodelPresenter>(true);
            int beforeAudio = presenter?.Audio?.FirePlays ?? 0;
            if (GameObject.Find("BossHealthBarRoot") == null)
            { Fail("Boss health HUD missing during encounter"); yield break; }
            if (_host) yield return Capture("Boss");
            if (_host && !string.IsNullOrEmpty(_motionDirectory))
                StartCoroutine(CaptureMotion("Boss-Combat", 5f));
            float startingHealth = boss.CurrentHealth.Value;
            int hits = 0;
            void CountHit(bool _) => hits++;
            weapon.OnHitTargetConfirmed += CountHit;
            try
            {
                Debug.Log($"{Tag} BOSS_INPUT role={(_host ? "Host" : "Client")} weapon={weapon.CurrentWeaponData.name} startingBossHealth={startingHealth}");
                yield return FightThroughInput(movement, keyboard, mouse, room,
                    () => boss == null || boss.IsDead.Value || GameManager.Instance.CurrentState.Value == GameState.Victory, 150f);
                if (_finished) yield break;
                if (_host && (hits == 0 || startingHealth <= 0f || (boss != null && boss.CurrentHealth.Value > 0f)))
                { Fail("Boss defeat did not follow confirmed input hits"); yield break; }
                if (Environment.GetEnvironmentVariable("HELLFIRE_QA_WEAPON_AUDIO") == "1" &&
                    (presenter?.Audio?.FirePlays ?? 0) <= beforeAudio)
                { Fail("local weapon audio missing during real-input boss fight"); yield break; }
                Debug.Log($"{Tag} BOSS_DEFEATED_WITH_INPUT role={(_host ? "Host" : "Client")} hits={hits}");
            }
            finally
            {
                weapon.OnHitTargetConfirmed -= CountHit;
            }
            if (_walkDungeon)
            {
                // The player who can still move claims the reward. The other player waits for Victory.
                var health = movement.GetComponent<Health>();
                if (health.IsDowned.Value || health.IsDead.Value) yield break;
                if (!_host)
                {
                    var host = PlayerIdentity.All.FirstOrDefault(p => p != null &&
                        p.OwnerClientId == NetworkManager.ServerClientId)?.GetComponent<Health>();
                    if (host == null || (!host.IsDowned.Value && !host.IsDead.Value)) yield break;
                }
                yield return OpenBossRewardThroughInput(movement, keyboard, mouse, room);
            }
        }

        private IEnumerator CheckClientLoot(bool captureDungeonVfx)
        {
            ItemPickup loot = null;
            yield return WaitFor(() => (loot = FindObjectsByType<ItemPickup>().FirstOrDefault(item =>
                item.IsSpawned && (item.Weapon != null || item.PowerUp != null))) != null,
                "client received item identity", captureDungeonVfx ? 140f : 45f);
            if (_finished) yield break;
            var local = NetworkManager.Singleton.LocalClient.PlayerObject;
            Debug.Log($"{Tag} CLIENT_SAW_PICKUP item={loot.NetworkObjectId} point={loot.transform.position} player={local.transform.position}");
            var buff = local.GetComponent<PlayerBuffManager>();
            var weapon = local.GetComponent<WeaponController>();
            var expectedWeapon = loot.Weapon;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            if (expectedWeapon != null && weapon.CurrentWeaponData == expectedWeapon)
                yield return Press(keyboard, Key.Digit2);
            int rewards = 0;
            void BuffApplied(PowerUpType _, float value) => rewards++;
            void WeaponChanged(string name)
            {
                if (expectedWeapon != null && weapon.CurrentWeaponData == expectedWeapon) rewards++;
            }
            buff.OnPowerUpApplied += BuffApplied;
            weapon.OnWeaponChanged += WeaponChanged;
            try
            {
                yield return WaitFor(() => loot != null &&
                    Vector3.ProjectOnPlane(local.transform.position - loot.transform.position, Vector3.up).magnitude <= 2.25f,
                    "client approaches drop");
                if (_finished) yield break;
                Debug.Log($"{Tag} CLIENT_WALKS_TO_PICKUP point={loot.transform.position} player={local.transform.position}");
                var start = local.transform.position;
                var facing = local.transform.forward;
                float startTime = Time.realtimeSinceStartup;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return WaitFor(() => (loot == null || !loot.IsSpawned) && rewards > 0 || Time.realtimeSinceStartup - startTime > 43f,
                    "client receives one loot reward");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                if (_finished) yield break;
                Debug.Log($"{Tag} LOOT_TRACE start={start:F3} facing={facing:F3} end={local.transform.position:F3} " +
                    $"spawned={loot != null && loot.IsSpawned} rewards={rewards} seconds={Time.realtimeSinceStartup - startTime:F2}");
                if (loot != null && loot.IsSpawned || rewards == 0)
                { Fail("client receives one loot reward"); yield break; }
                yield return new WaitForSecondsRealtime(.25f);
                if (rewards != 1) { Fail("Loot reward duplicated"); yield break; }
                Debug.Log(Tag + " CLIENT_PICKUP_ONCE " + (expectedWeapon == null ? "POWERUP" : "WEAPON"));
            }
            finally
            {
                buff.OnPowerUpApplied -= BuffApplied;
                weapon.OnWeaponChanged -= WeaponChanged;
            }
        }

        private IEnumerator FightThroughInput(PlayerMovement movement, Keyboard keyboard, Mouse mouse,
            DungeonRoomNode room, Func<bool> completed, float timeout)
        {
            var health = movement.GetComponent<Health>();
            var camera = movement.PlayerCamera;
            bool bossRoom = room.RoomType == DungeonRoomType.Boss;
            var weapon = movement.GetComponent<WeaponController>();
            float deadline = Time.realtimeSinceStartup + timeout;
            float mouseGain = .1f * Mathf.Max(.1f, PlayerPrefs.GetFloat("MouseSensitivity", 2f));
            while (movement != null && camera != null && GameManager.Instance != null && !completed() &&
                   Time.realtimeSinceStartup < deadline && GameManager.Instance.CurrentState.Value != GameState.GameOver)
            {
                if (health.IsDowned.Value || health.IsDead.Value)
                {
                    if (!bossRoom && !_walkDungeon) break;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    InputSystem.QueueStateEvent(mouse, new MouseState());
                    yield return new WaitForSecondsRealtime(.2f);
                    continue;
                }
                var origin = camera.transform.position;
                if (bossRoom && BossStateMachine.ActiveBoss is { } boss &&
                    Vector3.Distance(boss.transform.position, origin) < 5.8f &&
                    TryChooseEscapeDirection(room, origin, boss.transform.position, out var escape))
                {
                    InputSystem.QueueStateEvent(mouse, new MouseState { delta = AimDelta(camera, escape, mouseGain) });
                    InputSystem.QueueStateEvent(keyboard, Vector3.Angle(Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up), escape) < 24f
                        ? new KeyboardState(Key.W, Key.LeftShift) : new KeyboardState());
                }
                else if (TryFindVisibleTarget(room, origin, out Vector3 point))
                {
                    Vector3 direction = (point - origin).normalized;
                    Vector2 aimDelta = AimDelta(camera, direction, mouseGain);
                    if (bossRoom || _walkDungeon)
                    {
                        Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;
                        Vector3 strafe = _host ? -right : right;
                        bool Clear(Vector3 step) => room.Contains(origin + step * 2f, 1f) &&
                            !Physics.Raycast(origin, step, 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                        if (!Clear(strafe)) strafe = Clear(-strafe) ? -strafe : Vector3.zero;
                        var keys = strafe == Vector3.zero ? new KeyboardState() : new KeyboardState(Vector3.Dot(strafe, right) > 0f ? Key.D : Key.A);
                        InputSystem.QueueStateEvent(keyboard, keys);
                    }
                    else if (Vector3.Distance(point, origin) < 5f)
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.S));
                    else
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    if (bossRoom || _walkDungeon)
                    {
                        var state = new MouseState { delta = aimDelta }.WithButton(MouseButton.Right);
                        bool trigger = weapon.CurrentWeaponData.IsAutomatic || !mouse.leftButton.isPressed;
                        if (trigger && (!bossRoom || Vector3.Angle(camera.transform.forward, direction) <= 4.5f))
                            state = state.WithButton(MouseButton.Left);
                        InputSystem.QueueStateEvent(mouse, state);
                    }
                    else
                    {
                        InputSystem.QueueDeltaStateEvent(mouse.delta, aimDelta);
                        yield return null;
                        InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                        yield return new WaitForSecondsRealtime(.12f);
                        InputSystem.QueueStateEvent(mouse, new MouseState());
                    }
                }
                else
                {
                    InputSystem.QueueStateEvent(mouse, new MouseState());
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
                    yield return new WaitForSecondsRealtime(.10f);
                }
                yield return null;
            }
            InputSystem.QueueStateEvent(mouse, new MouseState());
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            if (movement == null || GameManager.Instance == null) Fail($"session ended during {room.RoomType}");
            else if (!completed()) Fail($"real-input fight did not finish in {room.RoomType}; playerHealth={health.CurrentHealth.Value}, " +
                $"bossHealth={BossStateMachine.ActiveBoss?.GetComponent<Health>().CurrentHealth.Value}");
        }

        private static Vector2 AimDelta(Camera camera, Vector3 direction, float mouseGain)
        {
            Vector3 desired = Quaternion.LookRotation(direction).eulerAngles;
            Vector3 current = camera.transform.rotation.eulerAngles;
            return new Vector2(
                Mathf.DeltaAngle(current.y, desired.y) / mouseGain,
                -Mathf.DeltaAngle(current.x, desired.x) / mouseGain);
        }

        private static bool TryChooseEscapeDirection(DungeonRoomNode room, Vector3 origin, Vector3 threat, out Vector3 direction)
        {
            direction = default;
            float bestDistance = 0f;
            for (int i = 0; i < 8; i++)
            {
                var step = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                Vector3 destination = origin + step * 3f;
                if (!room.Contains(destination, .75f) ||
                    Physics.Raycast(origin, step, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                float distance = (destination - threat).sqrMagnitude;
                if (distance <= bestDistance) continue;
                direction = step;
                bestDistance = distance;
            }
            return bestDistance > 0f;
        }

        private static bool TryFindVisibleTarget(DungeonRoomNode room, Vector3 origin, out Vector3 point)
        {
            point = default;
            float bestDistance = float.PositiveInfinity;
            foreach (var enemy in FindObjectsByType<EnemyStateMachine>())
            {
                if (!enemy.IsSpawned || !room.Contains(enemy.transform.position)) continue;
                var health = enemy.GetComponent<Health>();
                if (health == null || health.IsDead.Value) continue;
                foreach (var body in enemy.GetComponentsInChildren<Collider>())
                {
                    if (!body.enabled || body.isTrigger) continue;
                    Vector3 delta = body.bounds.center - origin;
                    float distance = delta.magnitude;
                    if (distance <= .01f) continue;
                    if (Physics.Raycast(origin, delta / distance, out var impact, distance + .05f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                        impact.collider.GetComponentInParent<Health>() == health)
                    {
                        float score = distance;
                        if (enemy is BossStateMachine)
                            score -= impact.collider.GetComponent<HitboxIdentifier>()?.Type == HitboxType.Head ? 200f : 100f;
                        if (score >= bestDistance) continue;
                        bestDistance = score;
                        point = body.bounds.center;
                    }
                }
            }
            return !float.IsInfinity(bestDistance);
        }

        private static IEnumerator Press(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private static bool Click(string name)
        {
            var button = GameObject.Find(name)?.GetComponent<Button>();
            if (button == null || !button.IsInteractable()) return false;
            button.onClick.Invoke();
            return true;
        }

        private static bool Fill(string name, string value)
        {
            var input = GameObject.Find(name)?.GetComponent<TMP_InputField>();
            if (input == null) return false;
            input.text = value;
            return true;
        }

        private static void Teleport(NetworkObject player, DungeonRoomNode room, Vector3 offset = default)
        {
            Vector3 target = DungeonEnemySpawner.GetValidSpawnPosition(room.WorldCenter + offset, room, "Phase 1 QA entrant");
            player.GetComponent<PlayerMovement>().TeleportOwnerClientRpc(target, Quaternion.identity);
        }

        private IEnumerator WaitFor(Func<bool> ready, string step, float timeout = 45f)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (!ready())
            {
                if (Time.realtimeSinceStartup >= deadline) { Fail(step); yield break; }
                yield return null;
            }
        }

        private void Fail(string step)
        {
            _finished = true;
            Debug.LogError(Tag + " FAIL " + step);
            Application.Quit(1);
        }
    }
}
#endif
