#if HELLFIRE_FINAL_MAP_SMOKE
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Hellfire.Combat;
using Hellfire.Player;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace Hellfire.Networking
{
    internal sealed class ExpeditionSmoke : MonoBehaviour
    {
        private bool _host;
        private bool _solo;
        private bool _campaign;
        private string _output;
        private string _port;
        private ExpeditionMap _map;

        [RuntimeInitializeOnLoadMethod]
        private static void StartWhenRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!args.Contains("-hfFinalMapSmoke")) return;
            var smoke = new GameObject("Expedition smoke").AddComponent<ExpeditionSmoke>();
            DontDestroyOnLoad(smoke);
            smoke._host = !args.Contains("-hfMapClient");
            smoke._solo = args.Contains("-hfMapSolo");
            smoke._campaign = args.Contains("-hfMapCampaign");
            smoke._output = Environment.GetEnvironmentVariable("HELLFIRE_MAP_QA_SHOTS");
            smoke._port = Environment.GetEnvironmentVariable("HELLFIRE_MAP_QA_PORT") ?? "49817";
            var map = Environment.GetEnvironmentVariable("HELLFIRE_MAP_QA_MAP") ?? "InfernalDungeon";
            if (!Enum.TryParse(map, out smoke._map)) smoke.Fail("invalid map");
            else smoke.StartCoroutine(smoke.Test());
        }

        private IEnumerator Test()
        {
            yield return Wait(() => GameObject.Find("HostButton") && GameObject.Find("AboutButton"), "MainMenu ready");
            yield return Capture("01_MainMenu");
            if (_host)
            {
                GameObject.Find("AboutButton").GetComponent<Button>().onClick.Invoke();
                yield return Wait(() => GameObject.Find("AboutPanel"), "About shown");
                var names = GameObject.Find("AboutPanel").GetComponentsInChildren<TMP_Text>().Where(t => t.name == "Name").ToArray();
                if (names.Length != 4 || !names.Any(t => t.text == "2312704 — Tạ Nhật Nguyên") ||
                    names.Any(t => t.text.Any(c => !t.font.HasCharacter(c, true, true))))
                { Fail("About copy or glyph coverage"); yield break; }
                yield return Capture("02_About");
                GameObject.Find("AboutBack").GetComponent<Button>().onClick.Invoke();
                GameObject.Find("HostButton").GetComponent<Button>().onClick.Invoke();
                Field("HostRoomNameInput", "Expedition QA");
                Field("HostPortInput", _port);
                GameObject.Find("HostStartBtn").GetComponent<Button>().onClick.Invoke();
            }
            else
            {
                yield return Wait(() => File.Exists(Path.Combine(_output, "HostLobby.ready")), "Host opened Lobby");
                GameObject.Find("JoinIpButton").GetComponent<Button>().onClick.Invoke();
                Field("JoinIpInput", "127.0.0.1");
                Field("JoinPortInput", _port);
                GameObject.Find("JoinConnectBtn").GetComponent<Button>().onClick.Invoke();
            }

            yield return Wait(() => GameObject.Find("SelectMap") && NetworkManager.Singleton?.LocalClient?.PlayerObject != null &&
                GameManager.Instance && GameManager.Instance.IsSpawned, "Lobby created");
            var game = GameManager.Instance;
            if (_host)
            {
                if (_campaign) GameObject.Find("CampaignMode").GetComponent<Button>().onClick.Invoke();
                else for (int i = 0; game.SelectedMap.Value != _map && i < 3; i++)
                    GameObject.Find("SelectMap").GetComponent<Button>().onClick.Invoke();
                GameObject.Find("ExpeditionOperator").GetComponent<Button>().onClick.Invoke();
                yield return Wait(() => GameObject.Find("OperatorDesk"), "Operator selection");
                yield return Capture("04_OperatorSelection");
                GameObject.Find("CancelOperator").GetComponent<Button>().onClick.Invoke();
                File.WriteAllText(Path.Combine(_output, "HostLobby.ready"), _map.ToString());
            }
            yield return Wait(() => game.SelectedMap.Value == _map, "Map selection replicated");
            yield return Capture("03_Lobby_MapSelection");
            if (_host)
            {
                if (!_solo)
                    yield return Wait(() => NetworkManager.Singleton.ConnectedClientsList.Count == 2 &&
                        NetworkManager.Singleton.ConnectedClientsList.Any(peer => peer.ClientId != 0 && peer.PlayerObject &&
                            peer.PlayerObject.GetComponent<PlayerIdentity>().IsReady.Value), "Client ready");
                GameObject.Find("StartGameButton").GetComponent<Button>().onClick.Invoke();
            }
            else GameObject.Find("ReadyButton").GetComponent<Button>().onClick.Invoke();

            if (_campaign)
            {
                yield return Wait(() => GameObject.Find("ExpeditionStory"), "Synchronized campaign intro");
                yield return new WaitForSecondsRealtime(3f);
                yield return Capture("Campaign_Intro");
                GameObject.Find("ChapterContinue").GetComponent<Button>().onClick.Invoke();
            }

            string scene = game.GameplaySceneName;
            yield return Wait(() => SceneManager.GetActiveScene().name == scene && game.CurrentState.Value == GameState.Playing &&
                PlayerMovement.LocalInstance && PlayerMovement.LocalInstance.PlayerCamera, "map became playable", 80);
            yield return Wait(() => FindAnyObjectByType<UI.GameplayHUD>() && FindObjectsByType<UnityEngine.EventSystems.EventSystem>().Length == 1,
                "shared gameplay HUD and one EventSystem");
            var player = PlayerMovement.LocalInstance;
            Vector3 spawn = player.transform.position;
            int enemyCount = scene == GameManager.MineScene
                ? FindObjectsByType<ExcavationGame.AI.EnemyStateMachine>(FindObjectsInactive.Include).Length
                : FindObjectsByType<AI.EnemyStateMachine>(FindObjectsInactive.Include).Length;
            if (scene != "Gameplay" && enemyCount == 0) { Fail("no enemies in authored scene"); yield break; }
            if (scene == GameManager.MineScene && (game.MineRoster.Value == 0 || Mathf.Abs(spawn.z + 20f) > 5f))
            { Fail("Mine roster or spawn"); yield break; }
            if (scene == GameManager.CitadelScene && Vector3.Distance(spawn, new Vector3(7.87f, .12f, -3.24f)) > 5f)
            { Fail("Citadel spawn"); yield break; }
            if (scene == GameManager.CitadelScene && Camera.allCameras.Any(camera => camera.gameObject.scene.name == scene &&
                camera.gameObject.name == "Main Camera" && camera != player.PlayerCamera))
            { Fail("Citadel authored preview camera is still rendering"); yield break; }
            string screenshot = scene == GameManager.MineScene ? "05_Mine_Gameplay" : scene == GameManager.CitadelScene
                ? "12_Citadel_Gameplay" : "08_Procedural_Gameplay";
            yield return new WaitForSecondsRealtime(.65f);
            yield return Capture(screenshot);
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return new WaitForSecondsRealtime(.7f);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            if (Vector3.Distance(spawn, player.transform.position) < .25f)
            { Fail("movement did not respond"); yield break; }
            if (scene == GameManager.CitadelScene)
            {
                foreach (var camera in Camera.allCameras)
                    Debug.Log($"[INTEGRATION-QA] Citadel camera {camera.gameObject.scene.name}/{camera.name} owner={camera == player.PlayerCamera} depth={camera.depth} position={camera.transform.position} target={camera.targetTexture}");
                yield return Capture("Citadel_AfterMovement");
            }
            var gun = player.GetComponent<WeaponController>();
            yield return Wait(() => gun.CurrentWeaponData && gun.CurrentAmmo > 0, "weapon available");
            var ammo = gun.CurrentAmmo;
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return Wait(() => gun.CurrentAmmo < ammo, "weapon fired through input");
            InputSystem.QueueStateEvent(mouse, new MouseState());
            if (_solo && Environment.GetCommandLineArgs().Contains("-hfMapEncounter"))
                yield return FirstEncounter(game, player, keyboard, mouse);
            if (_solo && scene == GameManager.CitadelScene)
                yield return CitadelFacilities(player, keyboard);

            Debug.Log($"[INTEGRATION-QA] PASS map={scene} role={(_host ? (_solo ? "Solo" : "Host") : "Client")} spawn={spawn} enemyObjects={enemyCount}");
            File.WriteAllText(Path.Combine(_output, (_host ? "Host" : "Client") + ".passed"), scene);
            if (!_solo)
                yield return Wait(() => File.Exists(Path.Combine(_output, (_host ? "Client" : "Host") + ".passed")), "peer result");
            if (_host)
            {
                var outcome = _campaign ? GameState.Victory : GameState.GameOver;
                game.SetState(outcome);
                string button = _campaign ? "VictoryReturnButton" : "GameOverReturnButton";
                yield return Wait(() => GameObject.Find(button), "controlled outcome panel");
                GameObject.Find(button).GetComponent<Button>().onClick.Invoke();
            }
            yield return Wait(() => SceneManager.GetActiveScene().name == "Lobby" && GameObject.Find("SelectMap") &&
                game.CurrentState.Value == GameState.Lobby && PlayerIdentity.LocalIdentity != null, "Return to Lobby");
            if (_host && !_campaign && game.SelectedMap.Value == _map)
                GameObject.Find("SelectMap").GetComponent<Button>().onClick.Invoke();
            if (_campaign)
                yield return Wait(() => game.CampaignLocked.Value && game.SelectedMap.Value == ExpeditionMap.InfernalDungeon,
                    "campaign advanced to the procedural dungeon");
            yield return Wait(() => game.SelectedMap.Value != _map, "map changed after Lobby return");
            Debug.Log(_campaign
                ? "[INTEGRATION-QA] PASS synchronized intro, controlled Victory and campaign advance to Infernal Dungeon"
                : "[INTEGRATION-QA] PASS controlled GameOver, Lobby return, and next map selection");
            File.WriteAllText(Path.Combine(_output, (_host ? "Host" : "Client") + ".lobby"), game.SelectedMap.Value.ToString());
            if (!_solo)
                yield return Wait(() => File.Exists(Path.Combine(_output, (_host ? "Client" : "Host") + ".lobby")), "peer returned");
            yield return new WaitForSecondsRealtime(.4f);
            Application.Quit(0);
        }

        private IEnumerator FirstEncounter(GameManager game, PlayerMovement player, Keyboard keyboard, Mouse mouse)
        {
            Vector3 destination;
            Func<bool> active, cleared;
            string label;
            if (game.SelectedMap.Value == ExpeditionMap.Mine)
            {
                var run = FindAnyObjectByType<ExcavationGame.Combat.ExcavationRunController>();
                if (!run) { Fail("missing Mine controller"); StopAllCoroutines(); yield break; }
                destination = run.CoopSpawn + Vector3.forward * 11f;
                active = () => run.CombatStarted;
                cleared = () => run.HallCleared && (game.MineGates.Value & 1) != 0;
                label = "06_Mine_EnemyCombat";
            }
            else
            {
                var room = GameObject.Find("RoomEncounterTrigger_01")?.GetComponent<Dungeon.RoomEncounterTrigger>();
                if (!room) { Fail("missing first Citadel trigger"); StopAllCoroutines(); yield break; }
                destination = room.GetComponent<BoxCollider>().bounds.center;
                active = () => room.CurrentState != Dungeon.RoomEncounterTrigger.RoomState.Idle;
                cleared = () => room.CurrentState == Dungeon.RoomEncounterTrigger.RoomState.Cleared;
                label = "Citadel_EnemyCombat";
            }

            var camera = player.PlayerCamera;
            float gain = .1f * Mathf.Max(.1f, PlayerPrefs.GetFloat("MouseSensitivity", 2f));
            var path = new NavMeshPath();
            if (!NavMesh.SamplePosition(player.transform.position, out var start, 2.5f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(destination, out var end, 6f, NavMesh.AllAreas) ||
                !NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path) ||
                path.status != NavMeshPathStatus.PathComplete)
            {
                Fail("could not find a path to the first encounter");
                StopAllCoroutines();
                yield break;
            }

            for (int corner = 1; corner < path.corners.Length && !active(); corner++)
            {
                Vector3 target = path.corners[corner];
                float deadline = Time.realtimeSinceStartup + 10f;
                while (!active() && Time.realtimeSinceStartup < deadline)
                {
                    Vector3 offset = Vector3.ProjectOnPlane(target - player.transform.position, Vector3.up);
                    if (offset.sqrMagnitude < .35f) break;
                    InputSystem.QueueDeltaStateEvent(mouse.delta, AimDelta(camera, offset, gain));
                    InputSystem.QueueStateEvent(keyboard,
                        Vector3.Angle(Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up), offset) < 24f
                            ? new KeyboardState(Key.W) : new KeyboardState());
                    yield return null;
                }
            }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            if (!active())
            {
                Debug.Log($"[INTEGRATION-QA] Encounter route: start={start.position}, end={end.position}, player={player.transform.position}");
                yield return Capture("Encounter_Entrance_Diagnostic");
            }
            yield return Wait(active, "real-input entrance starts the first encounter", 4);
            yield return Capture(label);
            var gun = player.GetComponent<WeaponController>();
            int hits = 0;
            void Hit(bool _) => hits++;
            gun.OnHitTargetConfirmed += Hit;
            float combatDeadline = Time.realtimeSinceStartup + 60f;
            while (!cleared() && game.CurrentState.Value != GameState.GameOver && Time.realtimeSinceStartup < combatDeadline)
            {
                Vector3 closest = default;
                float best = float.MaxValue;
                var point = camera.transform.position;
                MonoBehaviour[] enemies = game.SelectedMap.Value == ExpeditionMap.Mine
                    ? FindObjectsByType<ExcavationGame.AI.EnemyStateMachine>()
                    : FindObjectsByType<AI.EnemyStateMachine>();
                foreach (var enemy in enemies)
                {
                    if (!enemy.isActiveAndEnabled) continue;
                    var life = enemy.GetComponent<IDamageable>();
                    if (life == null || life.IsDead) continue;
                    foreach (var collider in enemy.GetComponentsInChildren<Collider>())
                    {
                        if (!collider.enabled || collider.isTrigger) continue;
                        Vector3 direction = collider.bounds.center - point;
                        float distance = direction.magnitude;
                        if (distance >= best) continue;
                        if (!Physics.Raycast(point, direction / distance, out var hit, distance + .08f, Physics.DefaultRaycastLayers,
                            QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<IDamageable>() != life) continue;
                        closest = direction;
                        best = distance;
                    }
                }

                if (best < float.MaxValue)
                {
                    if (!mouse.leftButton.isPressed && !gun.IsReloading && gun.CurrentAmmo == 0)
                    {
                        yield return KeyPress(keyboard, Key.R);
                    }
                    else
                    {
                        var state = new MouseState { delta = AimDelta(camera, closest, gain) }.WithButton(MouseButton.Right);
                        if (Vector3.Angle(camera.transform.forward, closest) < 6f &&
                            (gun.CurrentWeaponData.IsAutomatic || !mouse.leftButton.isPressed))
                            state = state.WithButton(MouseButton.Left);
                        InputSystem.QueueStateEvent(mouse, state);
                    }
                }
                else InputSystem.QueueStateEvent(mouse, new MouseState());
                yield return null;
            }
            gun.OnHitTargetConfirmed -= Hit;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            if (hits == 0 || !cleared())
            {
                Fail($"first encounter did not clear through gameplay (hits={hits}, state={game.CurrentState.Value})");
                StopAllCoroutines();
                yield break;
            }

            Debug.Log($"[INTEGRATION-QA] PASS first fight and gate cleared through input (hits={hits})");
        }

        private static Vector2 AimDelta(Camera camera, Vector3 direction, float gain)
        {
            var desired = Quaternion.LookRotation(direction).eulerAngles;
            var current = camera.transform.eulerAngles;
            return new Vector2(Mathf.DeltaAngle(current.y, desired.y) / gain,
                -Mathf.DeltaAngle(current.x, desired.x) / gain);
        }

        private IEnumerator CitadelFacilities(PlayerMovement player, Keyboard keyboard)
        {
            var stats = player.GetComponent<PlayerStats>();
            foreach (string stage in new[] { "Stage_03_StatsAltarHub", "Stage_05_WeaponWorkbenchHub" })
            {
                var anchor = GameObject.Find(stage)?.transform.Find("FacilityPoint");
                if (!anchor) { Fail($"Facility missing: {stage}"); StopAllCoroutines(); yield break; }
                bool altar = stage.Contains("Altar");
                Vector3 destination = anchor.position - anchor.forward * 1.65f;
                player.TeleportOwnerClientRpc(destination + Vector3.up * .08f, Quaternion.LookRotation(anchor.forward));
                yield return new WaitForSecondsRealtime(.35f);
                yield return KeyPress(keyboard, Key.E);
                yield return Wait(() => GameObject.Find("ExpeditionFacility"), "facility opened through E");
                yield return Capture(altar ? "13_Citadel_Altar" : "14_Citadel_Workbench");
                var wallet = altar ? stats.RedCrystals : stats.GreenCrystals;
                int balance = wallet.Value;
                if (balance < 2) { Fail("first-open crystal bounty"); StopAllCoroutines(); yield break; }
                GameObject.Find("Upgrade0").GetComponent<Button>().onClick.Invoke();
                yield return Wait(() => wallet.Value == balance - 2, "single authoritative upgrade purchase");
                yield return Capture("16_UpgradeUI_" + (altar ? "Altar" : "Workbench"));
                GameObject.Find("FacilityBack").GetComponent<Button>().onClick.Invoke();
                yield return new WaitForSecondsRealtime(.15f);
            }
            yield return KeyPress(keyboard, Key.Tab);
            yield return Wait(() => GameObject.Find("PlayerStats"), "player stats panel");
            yield return Capture("17_PlayerStatusHUD");
            GameObject.Find("FacilityBack").GetComponent<Button>().onClick.Invoke();
            Debug.Log("[INTEGRATION-QA] PASS Citadel controlled positions, E Altar/Workbench, crystal bounty, upgrade costs and status display");
        }

        private static IEnumerator KeyPress(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private static void Field(string name, string value) => GameObject.Find(name).GetComponent<TMP_InputField>().text = value;
        private IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_output, name + (_host ? "" : "_Client") + ".png"));
            yield return new WaitForSecondsRealtime(.35f);
        }
        private IEnumerator Wait(Func<bool> ready, string condition, int seconds = 18)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!ready() && Time.realtimeSinceStartup < deadline) yield return null;
            if (!ready())
            {
                Fail(condition);
                StopAllCoroutines();
            }
        }
        private void Fail(string condition)
        {
            Debug.LogError("[INTEGRATION-QA] FAIL " + condition);
            Application.Quit(1);
        }
    }
}
#endif
