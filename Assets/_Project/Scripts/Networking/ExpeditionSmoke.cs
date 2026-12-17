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
                if (!GameObject.Find("AboutPanel").GetComponentsInChildren<TMP_Text>().Any(t => t.text == "2312704 — Tạ Nhật Nguyên"))
                { Fail("About copy"); yield break; }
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
            yield return Capture("Gameplay_" + scene);
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return new WaitForSecondsRealtime(.7f);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            if (Vector3.Distance(spawn, player.transform.position) < .25f)
            { Fail("movement did not respond"); yield break; }
            var gun = player.GetComponent<WeaponController>();
            yield return Wait(() => gun.CurrentWeaponData && gun.CurrentAmmo > 0, "weapon available");
            var ammo = gun.CurrentAmmo;
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return Wait(() => gun.CurrentAmmo < ammo, "weapon fired through input");
            InputSystem.QueueStateEvent(mouse, new MouseState());
            Debug.Log($"[INTEGRATION-QA] PASS map={scene} role={(_host ? (_solo ? "Solo" : "Host") : "Client")} spawn={spawn} enemyObjects={enemyCount}");
            File.WriteAllText(Path.Combine(_output, (_host ? "Host" : "Client") + ".passed"), scene);
            if (!_solo)
                yield return Wait(() => File.Exists(Path.Combine(_output, (_host ? "Client" : "Host") + ".passed")), "peer result");
            yield return new WaitForSecondsRealtime(.4f);
            Application.Quit(0);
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
