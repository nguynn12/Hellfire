#if HELLFIRE_TEAM_RELEASE_SMOKE
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Hellfire.Combat;
using Hellfire.Dungeon;
using Hellfire.Items;
using Hellfire.Player;
using Hellfire.UI;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Hellfire.Networking
{
    internal sealed class TeamReleaseSmoke : MonoBehaviour
    {
        private string _folder;
        private bool _client, _pair;
        private int _selection;

        [RuntimeInitializeOnLoadMethod]
        private static void StartSmoke()
        {
            var args = Environment.GetCommandLineArgs();
            if (!args.Contains("-hfTeamSmoke")) return;
            var smoke = new GameObject("Team release smoke").AddComponent<TeamReleaseSmoke>();
            DontDestroyOnLoad(smoke);
            Application.runInBackground = true;
            smoke._client = args.Contains("-hfTeamClient");
            smoke._pair = args.Contains("-hfTeamPair");
            smoke._folder = Environment.GetEnvironmentVariable("HF_TEAM_SHOTS");
            smoke._selection = int.Parse(Environment.GetEnvironmentVariable("HF_TEAM_MAP") ?? "4");
            smoke.StartCoroutine(smoke.Run());
        }

        private IEnumerator Run()
        {
            yield return Wait(() => GameObject.Find("HostButton") && GameObject.Find("AboutButton"), "main menu");
            var port = Environment.GetEnvironmentVariable("HF_TEAM_PORT") ?? "49952";
            if (!_client)
            {
                Click("AboutButton");
                yield return Wait(() => GameObject.Find("AboutPanel"), "About opens");
                var labels = GameObject.Find("AboutPanel").GetComponentsInChildren<TMP_Text>();
                var expected = new[] { "2312704 — Tạ Nhật Nguyên", "2312687 — Võ Hùng Mạnh", "2312719 — Trần Ngọc Bảo Phước",
                    "ThS. Thái Duy Quý", "DALAT UNIVERSITY", "FACULTY OF INFORMATION TECHNOLOGY" };
                if (expected.Any(value => !labels.Any(label => label.text == value &&
                    value.All(character => label.font.HasCharacter(character, true, true)))))
                { Fail("About content or glyphs"); yield break; }
                yield return Shot("About");
                Click("AboutBackButton");
                Click("HostButton");
                Field("HostRoomNameInput", "Group 09 QA");
                Field("HostPortInput", port);
                Click("HostStartBtn");
            }
            else
            {
                yield return Wait(() => File.Exists(Path.Combine(_folder, "HostReady")), "host lobby");
                Click("JoinIpButton");
                Field("JoinIpInput", "127.0.0.1");
                Field("JoinPortInput", port);
                Click("JoinConnectBtn");
            }
            yield return Wait(() => GameManager.Instance && GameManager.Instance.IsSpawned &&
                GameObject.Find("SelectFloor") && PlayerIdentity.LocalIdentity, "lobby spawned");
            var game = GameManager.Instance;
            if (!_client)
            {
                string[] expected = { Expedition.CoopMine, Expedition.Lava, Expedition.Fortress };
                for (int floor = 1; floor <= expected.Length; floor++)
                {
                    if (game.SelectedFloor.Value != floor || game.GameplaySceneName != expected[floor - 1])
                    { Fail("campaign/independent routing"); yield break; }
                    Click("SelectFloor");
                }
                if (_selection == GameManager.IndependentProcedural)
                    game.SelectedFloor.Value = _selection; // QA-only entry to the preserved procedural scene.
                else for (int floor = 1; floor < _selection; floor++) Click("SelectFloor");
                Debug.Log("[TEAM SMOKE] PASS visible campaign route Mine / Floor02 / Floor4");
                Click("Operator1");
                yield return Wait(() => GameObject.Find("ConfirmOperator"), "operator selection");
                yield return Shot("Operator");
                Click("ConfirmOperator");
                File.WriteAllText(Path.Combine(_folder, "HostReady"), game.GameplaySceneName);
            }
            yield return Wait(() => game.SelectedFloor.Value == _selection, "replicated map");
            var selectedScene = game.GameplaySceneName;
            yield return Shot("Lobby");
            if (_client) Click("ReadyButton");
            else
            {
                if (_pair)
                    yield return Wait(() => NetworkManager.Singleton.ConnectedClientsList.Count == 2 &&
                        NetworkManager.Singleton.ConnectedClientsList.Any(peer => peer.ClientId != 0 &&
                        peer.PlayerObject && peer.PlayerObject.GetComponent<PlayerIdentity>().IsReady.Value), "ready client");
                Click("StartGameButton");
            }
            if (_selection != 4)
            {
                yield return Wait(() => GameObject.Find("SkipIntro"), "story intro opens");
                yield return new WaitForSecondsRealtime(1f);
                yield return Shot("Story");
                Click("SkipIntro");
            }
            yield return Wait(() => SceneManager.GetActiveScene().name == selectedScene &&
                game.CurrentState.Value == GameState.Playing && PlayerMovement.LocalInstance &&
                PlayerMovement.LocalInstance.PlayerCamera && GameObject.Find("LoadingPanel") == null, "playable loaded scene", 90);
            var local = PlayerMovement.LocalInstance;
            var gun = local.GetComponent<WeaponController>();
            var position = local.transform.position;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return new WaitForSecondsRealtime(.7f);
            InputSystem.QueueStateEvent(keyboard, default(KeyboardState));
            if (Vector3.Distance(position, local.transform.position) < .2f)
            { Fail("real movement"); yield break; }
            yield return Wait(() => gun.CurrentWeaponData && gun.CurrentAmmo > 0, "armed");
            int ammo = gun.CurrentAmmo;
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return Wait(() => gun.CurrentAmmo < ammo, "fired through input");
            InputSystem.QueueStateEvent(mouse, default(MouseState));
            yield return new WaitForSecondsRealtime(.3f);
            yield return Shot(selectedScene);
            Debug.Log($"[TEAM SMOKE] PASS load, movement and fire {selectedScene} role={(_client ? "Client" : "Host")}");

            if (!_client && !_pair && _selection == 4)
            {
                var chestPrefab = NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs.Select(entry => entry.Prefab)
                    .FirstOrDefault(prefab => prefab && prefab.name == "BossLootChest");
                if (!chestPrefab) { Fail("Boss Chest prefab not registered"); yield break; }
                var instance = Instantiate(chestPrefab, local.transform.position + local.transform.forward, Quaternion.identity);
                instance.GetComponent<NetworkObject>().Spawn(true);
                var chest = instance.GetComponent<LootChest>();
                ((IWorldInteraction)chest).Interact(local);
                yield return Wait(() => chest.Opened && GameObject.Find("UltimateRelicPresentation"), "Boss Chest and Ultimate Relic fixture");
                yield return Shot("Relic-Fixture");
                Debug.Log("[TEAM SMOKE] PASS Boss Chest server open and Relic presentation from controlled position");
            }

            if (!_client && !_pair && _selection == 3)
            {
                var stats = local.GetComponent<PlayerStats>();
                foreach (var stationCase in new[]
                {
                    (Name: "Altar", Type: ShrineType.BodyShrine),
                    (Name: "Workbench", Type: ShrineType.WeaponModifierShrine)
                })
                {
                    var station = FindObjectsByType<InteractiveShrine>().FirstOrDefault(shrine => shrine.name.Contains(stationCase.Name));
                    if (!station) { Fail($"Citadel {stationCase.Name} missing"); yield break; }
                    var point = station.transform.position - station.transform.forward * 1.5f;
                    if (!UnityEngine.AI.NavMesh.SamplePosition(point, out var ground, 3f, UnityEngine.AI.NavMesh.AllAreas))
                    { Fail($"Citadel {stationCase.Name} has no walkable test position"); yield break; }
                    local.TeleportOwnerClientRpc(ground.position, Quaternion.LookRotation(station.transform.position - point));
                    yield return new WaitForSecondsRealtime(.45f);
                    station.Interact(local.gameObject);
                    yield return Wait(() => ShrineChoiceModalUI.Instance?.CurrentShrine == station, $"Citadel {stationCase.Name} opens");
                    var modal = ShrineChoiceModalUI.Instance;
                    var labels = modal.GetComponentsInChildren<TMP_Text>();
                    if (Enumerable.Range(1, 3).Any(index => !labels.Any(label => label.text == $"[{index}] SELECT")))
                    { Fail($"Citadel {stationCase.Name} select labels"); yield break; }
                    yield return Wait(() => stats.GetCrystals(stationCase.Type) >= 2, $"Citadel {stationCase.Name} first-open reward");
                    yield return Shot("Citadel-" + stationCase.Name);
                    var before = stats.GetCrystals(stationCase.Type);
                    modal.TrySelectChoice(0);
                    yield return Wait(() => stats.GetCrystals(stationCase.Type) == before - 2, $"Citadel {stationCase.Name} upgrade costs two Crystals");
                    modal.CloseModal();
                    Debug.Log($"[TEAM SMOKE] PASS Citadel {stationCase.Name} modal, first-open reward and upgrade cost from controlled position");
                }
            }
            var self = _client ? "Client" : "Host";
            File.WriteAllText(Path.Combine(_folder, self + ".passed"), selectedScene);
            if (_pair) yield return Wait(() => File.Exists(Path.Combine(_folder, (_client ? "Host" : "Client") + ".passed")), "peer finished");
            yield return new WaitForSecondsRealtime(.5f);
            Application.Quit(0);
        }

        private IEnumerator Shot(string label)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_folder, label + (_client ? "-Client.png" : "-Host.png")));
            yield return null;
        }

        private IEnumerator Wait(Func<bool> check, string label, float seconds = 25)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!check())
            {
                if (Time.realtimeSinceStartup > deadline) { Fail(label); yield break; }
                yield return null;
            }
        }
        private void Fail(string label)
        {
            Debug.LogError("[TEAM SMOKE] FAIL " + label);
            StopAllCoroutines();
            Application.Quit(1);
        }
        private static void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
        private static void Field(string name, string value) => GameObject.Find(name).GetComponent<TMP_InputField>().text = value;
    }
}
#endif
