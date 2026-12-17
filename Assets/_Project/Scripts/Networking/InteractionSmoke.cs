#if HELLFIRE_PHASE1_SMOKE
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Hellfire.Dungeon;
using Hellfire.Items;
using Hellfire.Player;
using Hellfire.UI;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Hellfire.Networking
{
    internal sealed partial class PhaseOneLoopbackSmoke
    {
        private bool _checkedInteractionCancel;

        private IEnumerator CheckHoldInteractionEdges(DungeonGrid grid)
        {
            yield return WaitFor(() => GameObject.Find("LoadingPanel") == null &&
                FindObjectsByType<LootChest>().Count(chest => chest.IsSpawned && !chest.IsBossChest) >= 2,
                "two replicated treasure chests and gameplay HUD");
            if (_finished) yield break;
            var chests = FindObjectsByType<LootChest>().Where(chest => chest.IsSpawned && !chest.IsBossChest)
                .OrderBy(chest => chest.NetworkObjectId).Take(2).ToArray();
            var room = grid.Rooms.Values.Single(node => node.RoomType == DungeonRoomType.Treasure);
            Vector3 midpoint = (chests[0].transform.position + chests[1].transform.position) * .5f;
            Vector3 perpendicular = Vector3.Cross(Vector3.up, chests[1].transform.position - chests[0].transform.position).normalized;
            midpoint += perpendicular * .65f;
            var first = (IWorldInteraction)chests[0];
            var second = (IWorldInteraction)chests[1];
            var local = NetworkManager.Singleton.LocalClient.PlayerObject.GetComponent<PlayerMovement>();
            if (_host)
            {
                var client = NetworkManager.Singleton.ConnectedClientsList.Single(entry => entry.ClientId != NetworkManager.ServerClientId);
                client.PlayerObject.GetComponent<PlayerMovement>().TeleportOwnerClientRpc(midpoint, Quaternion.identity);
                yield return WaitMark("holdEdgesMoveAway");
                if (_finished) yield break;
                Vector3 away = DungeonEnemySpawner.GetValidSpawnPosition(midpoint + perpendicular * 3.6f, room, "QA hold range");
                if (first.IsAvailable(away) || second.IsAvailable(away))
                { Fail("hold range QA setup stayed in range"); yield break; }
                client.PlayerObject.GetComponent<PlayerMovement>().TeleportOwnerClientRpc(away, Quaternion.identity);
                yield return WaitMark("holdEdgesReturn");
                if (_finished) yield break;
                client.PlayerObject.GetComponent<PlayerMovement>().TeleportOwnerClientRpc(midpoint, Quaternion.identity);
                yield return WaitMark("holdEdgesDisconnect");
                if (_finished) yield break;
                if (chests.Any(chest => chest.IsOpened.Value))
                { Fail("canceled interaction reached the server"); yield break; }
                NetworkConnectManager.Instance.Disconnect();
                yield return WaitMark("holdEdgesDisconnected");
                if (!_finished) Debug.Log(Tag + " HOLD_EDGES_SERVER_NO_OPEN");
                yield break;
            }

            var mouse = InputSystem.AddDevice<Mouse>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                yield return WaitFor(() => (local.transform.position - midpoint).sqrMagnitude < .35f, "hold target switch setup");
                if (_finished) yield break;
                var prompt = FindAnyObjectByType<InteractionPrompt>();
                yield return AimInteraction(local, mouse, first.InteractionPoint, chests[0]);
                if (_finished) yield break;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                yield return WaitFor(() => prompt.Progress > .12f, "hold before target switch", 2f);
                if (_finished) yield break;
                yield return AimInteraction(local, mouse, second.InteractionPoint, chests[1]);
                if (_finished) yield break;
                yield return new WaitForSecondsRealtime(first.HoldSeconds + .15f);
                if (prompt.Progress != 0f || chests.Any(chest => chest.IsOpened.Value))
                { Fail("switching targets carried the hold or opened a chest"); yield break; }
                Debug.Log(Tag + " HOLD_E_CANCEL_TARGET_SWITCH");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                yield return WaitFor(() => prompt.Progress > .12f, "hold before leaving range", 2f);
                if (_finished) yield break;
                Mark("holdEdgesMoveAway");
                yield return WaitFor(() => !second.IsAvailable(local.transform.position) && prompt.Target == null &&
                    prompt.Progress == 0f, "leaving range cancels active hold", 2f);
                if (_finished) yield break;
                Debug.Log(Tag + " HOLD_E_CANCEL_RANGE");
                Mark("holdEdgesReturn");
                yield return AimInteraction(local, mouse, first.InteractionPoint, chests[0]);
                if (_finished) yield break;
                yield return new WaitForSecondsRealtime(first.HoldSeconds + .15f);
                if (prompt.Progress != 0f || chests.Any(chest => chest.IsOpened.Value))
                { Fail("returning to range resumed a canceled hold"); yield break; }
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                yield return WaitFor(() => prompt.Progress > .1f, "hold before disconnect", 2f);
                if (_finished) yield break;
                Mark("holdEdgesDisconnect");
                yield return WaitFor(() => CleanMenu() && prompt == null && FindAnyObjectByType<InteractionPrompt>() == null,
                    "disconnect unloads the active interaction prompt", 15f);
                if (_finished) yield break;
                Debug.Log(Tag + " HOLD_E_CANCEL_DISCONNECT");
                Mark("holdEdgesDisconnected");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
            }
        }

        private IEnumerator AimInteraction(PlayerMovement player, Mouse mouse, Vector3 point, Component target)
        {
            var camera = player.PlayerCamera;
            var prompt = FindAnyObjectByType<InteractionPrompt>();
            if (prompt == null) { Fail("interaction prompt missing"); yield break; }
            float gain = .1f * Mathf.Max(.1f, PlayerPrefs.GetFloat("MouseSensitivity", 2f));
            float deadline = Time.realtimeSinceStartup + 3f;
            while (prompt.Target != target && Time.realtimeSinceStartup < deadline)
            {
                Vector3 direction = (point - camera.transform.position).normalized;
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = AimDelta(camera, direction, gain) });
                yield return null;
            }
            InputSystem.QueueStateEvent(mouse, new MouseState());
            if (prompt.Target != target)
                Fail($"interaction look/range {target.name}, player={player.transform.position}, point={point}");
        }

        private IEnumerator OpenChestThroughInput(PlayerMovement movement, Keyboard keyboard, Mouse mouse, LootChest chest)
        {
            // Let the last combat input and mouse delta clear before starting a new hold.
            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
            var action = (IWorldInteraction)chest;
            yield return AimInteraction(movement, mouse, action.InteractionPoint, chest);
            if (_finished) yield break;
            var prompt = FindAnyObjectByType<InteractionPrompt>();
            bool testCancel = Environment.GetEnvironmentVariable("HELLFIRE_QA_HOLD_E") == "1" && !_checkedInteractionCancel;
            if (testCancel)
            {
                _checkedInteractionCancel = true;
                if (!string.IsNullOrEmpty(_motionDirectory)) StartCoroutine(CaptureMotion("Chest-Cancel-HoldE", 2.0f));
                yield return new WaitForSecondsRealtime(.35f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                yield return WaitFor(() => prompt.Progress is > .15f and < .7f, "chest hold progress before release", 2f);
                if (_finished) yield break;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return WaitFor(() => prompt.Progress == 0f, "chest early release clears progress", 2f);
                if (_finished) yield break;
                yield return new WaitForSecondsRealtime(action.HoldSeconds + .15f);
                if (chest.IsOpened.Value) { Fail("early release opened chest"); yield break; }
                Debug.Log(Tag + " HOLD_E_CANCEL_RELEASE");

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                yield return WaitFor(() => prompt.Progress > .1f, "hold begins before opening Pause", 2f);
                if (_finished) yield break;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E, Key.Escape));
                yield return WaitFor(() => prompt.Target == null && prompt.Progress == 0f && GameplayHUD.BlocksGameplayInput,
                    "Pause cancels Hold E", 2f);
                if (_finished) yield break;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                yield return null;
                if (!Click("ResumeButton")) { Fail("resume after interaction cancel"); yield break; }
                yield return new WaitForSecondsRealtime(action.HoldSeconds + .15f);
                if (chest.IsOpened.Value || prompt.Progress > 0f) { Fail("held key resumed canceled interaction"); yield break; }
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                Debug.Log(Tag + " HOLD_E_CANCEL_PAUSE");

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                yield return WaitFor(() => prompt.Progress > .1f, "hold begins before looking away", 2f);
                if (_finished) yield break;
                float gain = .1f * Mathf.Max(.1f, PlayerPrefs.GetFloat("MouseSensitivity", 2f));
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(80f / gain, 0f) });
                yield return WaitFor(() => prompt.Target == null && prompt.Progress == 0f, "look away cancels Hold E", 2f);
                if (_finished) yield break;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return AimInteraction(movement, mouse, action.InteractionPoint, chest);
                if (_finished) yield break;
                Debug.Log(Tag + " HOLD_E_CANCEL_LOOK");
            }

            bool capture = testCancel && !string.IsNullOrEmpty(_captureDirectory);
            if (capture)
            {
                yield return new WaitForSecondsRealtime(.2f);
                CaptureHoldStep(0);
            }
            if (testCancel && !string.IsNullOrEmpty(_motionDirectory))
                StartCoroutine(CaptureMotion("Chest-Confirmed-HoldE", 2.3f));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
            if (capture)
            {
                for (int step = 25; step <= 100; step += 25)
                {
                    yield return WaitFor(() => prompt.Progress >= step * .01f, $"hold progress {step}%", 3f);
                    if (_finished) yield break;
                    CaptureHoldStep(step);
                }
            }
            yield return WaitFor(() => chest.IsOpened.Value, "server confirmed chest open after Hold E", 4f);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            if (_finished) yield break;
            Debug.Log(Tag + " HOLD_E_CHEST_CONFIRMED");
        }

        private IEnumerator OpenBossRewardThroughInput(PlayerMovement movement, Keyboard keyboard, Mouse mouse, DungeonRoomNode room)
        {
            LootChest chest = null;
            yield return WaitFor(() => (chest = FindObjectsByType<LootChest>().FirstOrDefault(item =>
                item.IsSpawned && item.IsBossChest)) != null, "boss reward chest replicated before results", 3f);
            if (_finished) yield break;
            if ((movement.transform.position - chest.transform.position).sqrMagnitude >= 8f)
            {
                Vector3 offset = Vector3.ProjectOnPlane(movement.transform.position - chest.transform.position, Vector3.up).normalized;
                Vector3 near = DungeonEnemySpawner.GetValidSpawnPosition(chest.transform.position + offset * 1.8f, room, "QA Boss chest");
                yield return WalkTo(movement, keyboard, mouse, near, .6f,
                    () => (movement.transform.position - chest.transform.position).sqrMagnitude < 6f);
                if (_finished) yield break;
            }
            var party = FindObjectsByType<PlayerBuffManager>();
            int collectedPowerUps = 0;
            void RecordPowerUp(PowerUpType _, float amount) => collectedPowerUps++;
            foreach (var player in party) player.OnPowerUpApplied += RecordPowerUp;
            try
            {
                yield return OpenChestThroughInput(movement, keyboard, mouse, chest);
                if (_finished) yield break;
                bool visiblePowerUp = FindObjectsByType<ItemPickup>().Any(item => item.IsSpawned &&
                    item.PowerUp != null && (item.transform.position - chest.transform.position).sqrMagnitude < 10f);
                if (!visiblePowerUp)
                    yield return WaitFor(() => collectedPowerUps > 0, "boss chest guaranteed power-up collected", 2f);
                if (_finished) yield break;
            }
            finally
            {
                foreach (var player in party)
                    if (player != null) player.OnPowerUpApplied -= RecordPowerUp;
            }
            Debug.Log(Tag + " HOLD_E_BOSS_REWARD_CONFIRMED");
            if (_host && Environment.GetEnvironmentVariable("HELLFIRE_QA_RELIC_SHOT") == "1")
            {
                var deadline = Time.realtimeSinceStartup + 2f;
                while (GameObject.Find("UltimateRelicPresentation") == null && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (GameObject.Find("UltimateRelicPresentation")) yield return Capture("Ultimate-Relic");
            }
        }

        private void CaptureHoldStep(int percent)
        {
            string path = Path.Combine(_captureDirectory, $"HoldE-{percent:000}-Host.png");
            ScreenCapture.CaptureScreenshot(path);
            Debug.Log($"{Tag} HOLD_E_CAPTURE {percent}%");
        }

        private IEnumerator CheckInteractionStations(PlayerMovement movement, Keyboard keyboard, Mouse mouse)
        {
            var shop = FindObjectsByType<ShopStation>().FirstOrDefault(item => item.IsSpawned);
            var shrine = FindObjectsByType<InteractiveShrine>().FirstOrDefault(item => item.IsSpawned);
            if (shop == null || shrine == null) { Fail("spawned shop/shrine missing"); yield break; }

            foreach (var target in new Component[] { shop, shrine })
            {
                var point = ((IWorldInteraction)target).InteractionPoint;
                Vector3 from = target.transform.position - target.transform.forward * 2.2f;
                movement.TeleportOwnerClientRpc(from, Quaternion.identity);
                yield return WaitFor(() => (movement.transform.position - from).sqrMagnitude < .5f, "station QA setup", 4f);
                if (_finished) yield break;
                yield return AimInteraction(movement, mouse, point, target);
                if (_finished) yield break;
                yield return Press(keyboard, Key.E);
                yield return WaitFor(() => target == shop ? ShopModalUI.Instance != null && ShopModalUI.Instance.IsOpen :
                    ShrineChoiceModalUI.Instance != null && ShrineChoiceModalUI.Instance.IsOpen, "station modal opened", 3f);
                if (_finished) yield break;
                var name = target == shop ? "Shop" : "Shrine";
                yield return Capture(name);
                if (target == shrine)
                {
                    yield return Press(keyboard, Key.Digit1);
                    yield return WaitFor(() => shrine.IsUsedByLocalPlayer, "shrine option server accepted", 4f);
                    if (_finished) yield break;
                }
                else
                {
                    yield return Press(keyboard, Key.Escape);
                    yield return WaitFor(() => !ShopModalUI.Instance.IsOpen, "shop modal closes", 3f);
                    if (_finished) yield break;
                    if (GameplayHUD.BlocksGameplayInput) { Fail("closing Shop also opened Pause"); yield break; }
                }
                Debug.Log($"{Tag} HOLD_E_STATION {name}");
            }
        }
    }
}
#endif
