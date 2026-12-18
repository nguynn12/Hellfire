using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;
using Hellfire.Networking;
using Hellfire.UI;
using ExcavationGame.Combat;

namespace Hellfire
{
    // A solo campaign uses a private host. Zero leaves the original LAN flow untouched.
    public sealed class Expedition : MonoBehaviour
    {
        public const string CoopMine = "Floor01Coop";
        public const string Fortress = "Floor4";
        public const string Lava = "Floor02";
        public const string Ice = "Floor03";
        public static string PlayScene(string fallback) => Stage == 2 ? Lava : Stage == 3 ? Fortress : fallback;
        public const string Mine = "Hellfire_Infected_Excavation_Floor01";
        public static int Stage { get; private set; }
        internal static bool PrivateCampaign { get; private set; }
        static Expedition runner;
        static bool loading;
        internal static bool CreditsPending;
        internal static bool CampaignStarted { get; private set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession() { Stage = 0; runner = null; loading = false; CreditsPending = CampaignStarted = PrivateCampaign = false; }

#if UNITY_EDITOR
        // Opening a floor directly in the Editor also needs the private player/network bootstrap.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void PreviewFloor()
        {
            var scene = SceneManager.GetActiveScene().name;
            if (Stage != 0 || (scene != Lava && scene != Fortress)) return;
            Stage = scene == Lava ? 2 : 3;
            SwitchScene("MainMenu");
        }
#endif

        public static void StartSolo(MainMenuUI menu)
        {
            if (loading || (NetworkManager.Singleton && NetworkManager.Singleton.IsListening)) return;
            ushort port;
            using (var socket = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0)))
                port = (ushort)((System.Net.IPEndPoint)socket.Client.LocalEndPoint).Port;
            PrivateCampaign = true;
            CampaignStarted = true;
            Stage = 0;
            if (NetworkConnectManager.Instance == null || !NetworkConnectManager.Instance.StartHost("Expedition", port))
            {
                End();
                menu.ShowDisconnectModal("Unable to start the local dungeon.");
            }
        }

        public static void LeaveMine(bool cleared)
        {
            if (loading) return;
            if (!cleared) CampaignStarted = false;
            Stage = cleared ? 2 : 0;
            SwitchScene("MainMenu");
        }

        static void SwitchScene(string scene)
        {
            if (!runner)
            {
                runner = new GameObject("Expedition").AddComponent<Expedition>();
                DontDestroyOnLoad(runner.gameObject);
            }
            loading = true;
            runner.StartCoroutine(runner.Switch(scene));
        }

        IEnumerator Switch(string scene)
        {
            var manager = NetworkManager.Singleton;
            if (manager != null)
            {
                if (manager.IsListening) manager.Shutdown();
                while (manager != null && manager.ShutdownInProgress) yield return null;
                if (manager != null) Destroy(manager.gameObject);
            }
            yield return null;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            yield return SceneManager.LoadSceneAsync(scene);
            loading = false;
        }

        public static IEnumerator Resume(MainMenuUI menu)
        {
            if (Stage < 2) yield break;
            while (loading) yield return null;
            // The LAN manager subscribes to OnServerStarted in Start.
            yield return null;
            ushort port;
            using (var socket = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback,0)))
                port = (ushort)((System.Net.IPEndPoint)socket.Client.LocalEndPoint).Port;
            if (NetworkConnectManager.Instance == null ||
                !NetworkConnectManager.Instance.StartHost("Expedition",port))
            {
                Stage = 0;
                menu.ShowDisconnectModal("Unable to start the local dungeon.");
            }
        }

        public static IEnumerator EnterDungeon(LobbyUI lobby)
        {
            if (Stage < 2) yield break;
            for (int attempt=0; attempt<100; attempt++)
            {
                yield return new WaitForSecondsRealtime(.15f);
                var game = GameManager.Instance;
                if (game == null || !game.IsSpawned || !game.IsServer) continue;
                if (game.CurrentState.Value == GameState.Generating) yield break;
                if (game.CurrentState.Value == GameState.Lobby)
                {
                    lobby.OnClickStartGame();
                    if (game.IntroRunning) yield break;
                }
            }
            // Never leave the loading art over an unusable lobby.
            if (NetworkConnectManager.Instance) NetworkConnectManager.Instance.Disconnect();
            else LeaveMine(false);
        }


        internal static void EnterFortress() => Stage = 3;

        public static void End() { CampaignStarted = PrivateCampaign = false; Stage = 0; }

        Texture2D loadingArt;
        void OnGUI()
        {
            if (StoryIntro.IsOpen || Stage < 2 || SceneManager.GetActiveScene().name == PlayScene("Gameplay")) return;
            GUI.depth = -999;
            var area = new Rect(0,0,Screen.width,Screen.height);
            if (!loadingArt) loadingArt = Resources.Load<Texture2D>("HellfireUI/Gate");
            if (loadingArt) GUI.DrawTexture(area,loadingArt,ScaleMode.ScaleAndCrop);
            FloorHud.Text(new Rect(Screen.width*.07f,Screen.height*.44f,Screen.width*.7f,80),
                Stage == 2 ? "02   /   LAVA EMBER + FROZEN MIST" : "03   /   CITADEL", Mathf.RoundToInt(Screen.height*.055f),FloorHud.Gold);
        }
    }
}
