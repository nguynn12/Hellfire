using static ExcavationGame.Combat.FloorHud;
using System;
using System.Linq;
using ExcavationGame.AI;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace ExcavationGame.Combat
{
    public sealed class ExcavationRunController : MonoBehaviour
    {
        public GameObject[] EnemyPrefabs;
        public Transform PlayerRoot;
        public Health PlayerHealth;
        public GameObject HallGate, PumpExitGate, FinalGate;
        public EnemyStateMachine[] HallEnemies = Array.Empty<EnemyStateMachine>();
        public EnemyStateMachine[] PumpEnemies = Array.Empty<EnemyStateMachine>();
        public EnemyStateMachine Boss;
        public bool CombatStarted, HallCleared, PumpStarted, PumpCleared, BossAwakened, BossDefeated, Completed;

        public EnemyStateMachine[] Gallery = Array.Empty<EnemyStateMachine>();
        public EnemyStateMachine[] Crypt = Array.Empty<EnemyStateMachine>();
        public EnemyStateMachine[] Guards = Array.Empty<EnemyStateMachine>();
        public EnemyStateMachine Warden;
        public GameObject GalleryGate, CryptGate, LiftGate;
        public bool GalleryCleared, CryptCleared, WardenDefeated;
        private bool galleryStarted, cryptStarted, wardenStarted, guardsStarted;
        private bool pumpFlanksCalled;
        private Health wardenHealth;
        private Health bossHealth;
        private WeaponController playerWeapon;
        private bool ready;
        private ExcavationShop shop;

        private void Awake()
        {
            SetActive(Gallery, false);
            SetActive(Crypt, false);
            SetActive(Guards, false);
            foreach (var actor in Gallery.Concat(Crypt).Concat(Guards))
                actor.GetComponent<Health>().IsInvulnerable = true;
            if (Warden != null)
            {
                Warden.enabled = false;
                wardenHealth = Warden.GetComponent<Health>();
                wardenHealth.IsInvulnerable = true;
                var glow = new GameObject("Warden lantern").AddComponent<Light>();
                glow.transform.SetParent(Warden.transform, false);
                glow.transform.localPosition = new Vector3(0, 2.9f, 2.3f);
                glow.color = new Color(.65f, .9f, 1f);
                glow.intensity = 7;
                glow.range = 6;
            }
            SetActive(HallEnemies, false);
            SetActive(PumpEnemies, false);
            if (Boss != null)
            {
                Boss.enabled = false;
                bossHealth = Boss.GetComponent<Health>();
                bossHealth.IsInvulnerable = true;
            }
        }

        public bool Coop;
        public Vector3 CoopSpawn;
        private Hellfire.Networking.GameManager party;
        private GameObject[] gates;

        private void Start()
        {
            if (Coop)
            {
                gates = new[] { HallGate, PumpExitGate, FinalGate, GalleryGate, CryptGate, LiftGate };
                StartCoroutine(JoinParty());
                return;
            }
            var manager = GetComponent<NetworkManager>();
            foreach (var prefab in EnemyPrefabs) manager.AddNetworkPrefab(prefab);
            ushort port;
            using (var probe = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0)))
                port = (ushort)((System.Net.IPEndPoint)probe.Client.LocalEndPoint).Port;
            manager.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", port, "127.0.0.1");
            if (!manager.StartHost())
            {
                Debug.LogError("[Excavation] Local host failed");
                return;
            }
            ConfigureWaves(1);
            var player = PlayerRoot.GetComponent<NetworkObject>();
            if (player.IsSpawned) player.Despawn(false);
            player.SpawnAsPlayerObject(manager.LocalClientId);
            playerWeapon = PlayerRoot.GetComponent<WeaponController>();
            shop = gameObject.AddComponent<ExcavationShop>();
            shop.Initialize(this);
            ready = true;
        }

        private System.Collections.IEnumerator JoinParty()
        {
            while (!Hellfire.Networking.GameManager.Instance || !Hellfire.Player.PlayerMovement.LocalInstance)
                yield return null;
            party = Hellfire.Networking.GameManager.Instance;
            while (!party.IsSpawned || party.CurrentState.Value == Hellfire.Networking.GameState.Lobby)
                yield return null;
            ConfigureWaves(party.LockedPlayerCount.Value);
            var me = Hellfire.Player.PlayerMovement.LocalInstance;
            var slot = me.GetComponent<Hellfire.Player.PlayerIdentity>().ColorIndex.Value;
            me.Teleport(CoopSpawn + new Vector3((slot % 2 == 0 ? -.62f : .62f), .12f, -(slot / 2)));
            me.transform.rotation = Quaternion.identity;
            if (party.IsServer)
            {
                party.MineGates.Value = 0;
                party.SetState(Hellfire.Networking.GameState.Playing);
            }
            ready = true;
        }

        private void ConfigureWaves(int players)
        {
            // Scene objects have the same serialized order on every peer. Keep the same
            // subset for the whole run, including when a teammate disconnects.
            int Count(int solo, int pair, int full) => players == 1 ? solo : players == 2 ? pair : full;
            HallEnemies = SelectWave(HallEnemies, Count(3,5,6));
            PumpEnemies = SelectWave(PumpEnemies, Count(6,8,11));
            Gallery = SelectWave(Gallery, Count(4,6,8));
            Crypt = SelectWave(Crypt, Count(4,6,8));
            Guards = SelectWave(Guards, Count(1,2,3));
            Debug.Log($"[MineWaves] players={players} waves={HallEnemies.Length}/{PumpEnemies.Length}/{Gallery.Length}/{Crypt.Length}/{Guards.Length}");
        }

        private static EnemyStateMachine[] SelectWave(EnemyStateMachine[] placed, int count)
        {
            if (placed.Length <= count) return placed;
            // Even sampling preserves the mix of runners, archers and brutes.
            var selected = new EnemyStateMachine[count];
            int next = 0;
            for (int i=0; i<placed.Length; i++)
            {
                if (next < count && i == (2 * next + 1) * placed.Length / (2 * count))
                    selected[next++] = placed[i];
                else if (placed[i]) placed[i].gameObject.SetActive(false);
            }
            return selected;
        }

        private void LateParty()
        {
            if (!ready || !party || !party.IsSpawned) return;
            if (party.IsServer)
            {
                int flags = 0;
                for (int i=0; i<gates.Length; i++)
                    if (gates[i] && !gates[i].activeSelf) flags |= 1 << i;
                party.MineGates.Value = flags;
                if (Completed && party.CanPlayerMove()) party.TriggerVictory();
            }
            else
                for (int i=0; i<gates.Length; i++)
                    if (gates[i] && (party.MineGates.Value & (1 << i)) != 0) gates[i].SetActive(false);
        }

        private bool Result => !Coop && ready && (Completed || PlayerHealth.IsDead.Value || PlayerHealth.IsDowned.Value);
        private bool leaving;

        private void LateUpdate()
        {
            if (Coop) { LateParty(); return; }
            if (!Result || leaving) return;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            var keys = UnityEngine.InputSystem.Keyboard.current;
            if (keys == null) return;
            if (keys.escapeKey.wasPressedThisFrame) ExitMine(false);
            else if (keys.enterKey.wasPressedThisFrame) ExitMine(Completed);
        }

        private void ExitMine(bool next)
        {
            leaving = true;
            ready = false;
            Hellfire.Expedition.LeaveMine(next);
        }

        private void Update()
        {
            if (Coop)
            {
                if (!ready || !party || !party.IsServer || !party.CanPlayerMove()) return;
                PlayerRoot = null;
                foreach (var id in Hellfire.Player.PlayerIdentity.All)
                {
                    if (!id || !id.IsSpawned) continue;
                    var hp = id.GetComponent<Hellfire.Combat.Health>();
                    if (!hp || hp.IsDeadValue || hp.IsDownedValue) continue;
                    if (!PlayerRoot || id.transform.position.z > PlayerRoot.position.z) PlayerRoot = id.transform;
                }
                if (!PlayerRoot) return;
            }
            else if (!ready || PlayerRoot == null || PlayerHealth.IsDead.Value) return;
            float z = PlayerRoot.position.z;
            if (!CombatStarted && z > -12)
            {
                CombatStarted = true;
                SetActive(HallEnemies, true);
            }
            if (CombatStarted && !HallCleared && HallEnemies.All(Dead))
            {
                HallCleared = true;
                HallGate.SetActive(false);
            }
            if (HallCleared && !PumpStarted && z > 48)
            {
                PumpStarted = true;
                SetActive(PumpEnemies, true);
                HealParty();
            }
            // Bring the two side-room runners into the fight once the first pack thins out.
            if (PumpStarted && !pumpFlanksCalled && PumpEnemies.Count(Dead) >= Mathf.Max(1, PumpEnemies.Length / 2))
            {
                pumpFlanksCalled = true;
                foreach (var enemy in PumpEnemies)
                {
                    if (Dead(enemy) || Mathf.Abs(enemy.transform.position.x) < 21f) continue;
                    var agent = enemy.GetComponent<UnityEngine.AI.NavMeshAgent>();
                    if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh) continue;
                    agent.isStopped = false;
                    agent.SetDestination(new Vector3(Mathf.Sign(enemy.transform.position.x) * 3f, 0f, 55f));
                }
            }
            if (PumpStarted && !PumpCleared && PumpEnemies.All(Dead))
            {
                PumpCleared = true;
                PumpExitGate.SetActive(false);
            }
            if (PumpCleared && !BossAwakened && z > 116 && Boss != null)
            {
                BossAwakened = true;
                bossHealth.IsInvulnerable = false;
                Boss.enabled = true;
                HealParty();
            }
            if (BossAwakened && !BossDefeated && Dead(Boss))
            {
                BossDefeated = true;
                FinalGate.SetActive(false);
            }
            if (!BossDefeated) return;
            if (LiftGate == null)
            {
                Completed = z > 150;
                return;
            }
            if (!galleryStarted && z > 155)
            {
                galleryStarted = true;
                BeginWave(Gallery);
            }
            if (galleryStarted && !GalleryCleared && Gallery.All(Dead))
            {
                GalleryCleared = true;
                GalleryGate.SetActive(false);
            }
            if (GalleryCleared && !cryptStarted && z > 211)
            {
                cryptStarted = true;
                // A second damage purchase still lets players one-shot Gallery runners.
                foreach (var enemy in Crypt)
                    if (enemy != null && enemy.Type == EnemyType.Imp)
                    {
                        var health = enemy.GetComponent<Health>();
                        if (health.MaxHealth < 55f) health.SetMaxHealth(55f);
                    }
                BeginWave(Crypt);
                // Runners investigate the entry noise once, even behind cover.
                // Normal sight checks still decide when to chase or attack.
                foreach (var enemy in Crypt)
                {
                    if (!enemy || enemy.Type != EnemyType.Imp || !enemy.IsServer ||
                        !enemy.TryGetComponent<UnityEngine.AI.NavMeshAgent>(out var agent) ||
                        !agent.isActiveAndEnabled || !agent.isOnNavMesh) continue;
                    if (agent.SetDestination(PlayerRoot.position)) agent.isStopped = false;
                }
            }
            if (cryptStarted && !CryptCleared && Crypt.All(Dead))
            {
                CryptCleared = true;
                CryptGate.SetActive(false);
            }
            if (CryptCleared && !wardenStarted && z > 259)
            {
                wardenStarted = true;
                HealParty();
                wardenHealth.SetMaxHealth(1100f);
                wardenHealth.IsInvulnerable = false;
                Warden.enabled = true;
            }
            if (wardenStarted && !guardsStarted && (Dead(Warden) || wardenHealth.CurrentHealth.Value <= wardenHealth.MaxHealth * .5f))
            {
                guardsStarted = true;
                BeginWave(Guards, false);
            }
            if (guardsStarted && !WardenDefeated && Dead(Warden) && Guards.All(Dead))
            {
                WardenDefeated = true;
                LiftGate.SetActive(false);
            }
            if (WardenDefeated && z > 300) Completed = true;
        }

        private void HealParty()
        {
            if (!Coop) { PlayerHealth.IncreaseMaxHealthAndHeal(0); return; }
            foreach (var id in Hellfire.Player.PlayerIdentity.All)
                if (id && id.IsSpawned && id.TryGetComponent<Hellfire.Combat.Health>(out var hp) &&
                    !hp.IsDeadValue && !hp.IsDownedValue) hp.IncreaseMaxHealthAndHeal(0);
        }

        private void BeginWave(EnemyStateMachine[] enemies, bool heal = true)
        {
            if (heal) HealParty();
            foreach (var enemy in enemies)
                if (enemy != null) enemy.GetComponent<Health>().IsInvulnerable = false;
            SetActive(enemies, true);
        }

        private static void SetActive(EnemyStateMachine[] enemies, bool active)
        {
            foreach (var enemy in enemies)
                if (enemy != null) enemy.enabled = active;
        }

        private static bool Dead(EnemyStateMachine enemy) =>
            enemy == null || enemy.GetComponent<Health>().IsDead.Value;

        private string Objective()
        {
            if (Completed) return "Đã hoàn thành tầng 01";
            if (!CombatStarted) return "Rời thang máy, tiến vào đại sảnh";
            if (!HallCleared) return "Dọn sạch đại sảnh";
            if (!PumpStarted) return "Qua trạm tiếp tế tới phòng bơm";
            if (!PumpCleared) return "Dọn sạch phòng bơm";
            if (!BossAwakened) return "Tiến vào lò luyện";
            if (!BossDefeated) return "Hạ " + Boss.name;
            if (LiftGate != null)
            {
                if (!GalleryCleared) return galleryStarted ? "Dọn sạch hành lang ngập nước" : "Vào hành lang ngập nước";
                if (!CryptCleared) return cryptStarted ? "Dọn sạch hầm mộ" : "Theo đèn vàng tới hầm mộ";
                if (!wardenStarted) return "Tiến vào vực sâu";
                if (!Dead(Warden)) return "Hạ Abyss Warden";
                if (!WardenDefeated) return "Hạ đội hộ vệ";
            }
            return "Tới thang máy xuống tầng dưới";
        }

        private void OnGUI()
        {
            if (Coop)
            {
                var me = Hellfire.Player.PlayerMovement.LocalInstance;
                if (!ready || !me || !party || !party.CanPlayerMove()) return;
                var weapon = me.GetComponent<Hellfire.Combat.WeaponController>();
                var partyHealth = me.GetComponent<Hellfire.Combat.Health>();
                int opened = party.MineGates.Value;
                string next = opened < 1 ? "Đại sảnh" : opened < 3 ? "Trạm bơm" : opened < 7 ? "Hạ trùm" :
                    opened < 15 ? "Phòng trưng bày" : opened < 31 ? "Hầm mộ" : opened < 63 ? "Cai ngục" : "Thang máy";
                Box(16,16,250,44,Glass);
                Text(new Rect(28,20,228,36),"01   /   " + next,18,Gold);
                Box(16,Screen.height-68,146,48,Glass);
                Text(new Rect(28,Screen.height-64,130,40),"+ " + Mathf.CeilToInt(partyHealth.CurrentHealthValue),22,Color.white);
                if (weapon && weapon.CurrentWeaponData)
                {
                    Box(Screen.width-226,Screen.height-68,210,48,Glass);
                    Text(new Rect(Screen.width-214,Screen.height-64,195,40),weapon.CurrentWeaponData.WeaponId.ToUpperInvariant() +
                        "    " + (weapon.IsReloading ? "..." : weapon.CurrentAmmo.ToString()),20,Color.white);
                }
                return;
            }
            if (Result)

            {
                GUI.depth = -200;
                var bg = new Rect(0,0,Screen.width,Screen.height);
                Box(0,0,bg.width,bg.height,Glass);
                float midX=bg.center.x, midY=bg.center.y;
                Text(new Rect(0,midY-94,bg.width,58),Completed ? "Đã vượt qua tầng 01" : "Bạn đã gục ngã",
                    30,Gold,TextAnchor.MiddleCenter);
                var button = new Rect(midX-154,midY,308,50);
                Box(button.x,button.y,button.width,button.height,Gold);
                Text(button,Completed ? "Enter   /   Tầng 02 · Lava Ember" : "Enter   /   Về menu",18,Color.black,TextAnchor.MiddleCenter);
                if (GUI.Button(button,GUIContent.none,GUIStyle.none)) ExitMine(Completed);
                Text(new Rect(0,midY+60,bg.width,32),"Esc   /   Về menu",16,Pale,TextAnchor.MiddleCenter);
                return;
            }
            if (!ready || (shop != null && shop.IsOpen) || PlayerHealth.IsDead.Value) return;
            var old = GUI.matrix;
            float scale = FloorHud.Scale;
            float w = Screen.width / scale, h = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            int sector = wardenStarted ? 6 : cryptStarted ? 5 : galleryStarted ? 4 : BossAwakened ? 3 : PumpStarted ? 2 : 1;
            Box(22,22,318,60,Glass);
            Box(22,22,3,60,Gold);
            Text(new Rect(39,27,270,21), $"TẦNG  01     /     KHU  0{sector}",13,Gold);
            Text(new Rect(39,47,296,28),Objective(),17,Color.white);
            if (playerWeapon != null && playerWeapon.CurrentWeaponData is WeaponData equipped)
            {
                float x = w-210, y = h-94;
                Box(x,y,188,72,Glass);
                var title = equipped.WeaponName;
                int suffix = title.IndexOf(" (", StringComparison.Ordinal);
                if (suffix > 0) title = title.Substring(0, suffix);
                Text(new Rect(x+14,y+5,95,26),title,15,Pale);
                Text(new Rect(x+12,y+27,112,33),playerWeapon.IsReloading ? "Đang nạp" : "1 / 2   Đổi",14,Gold);
                Text(new Rect(x+98,y,52,60),playerWeapon.CurrentAmmo.ToString("00"),34,
                    playerWeapon.CurrentAmmo <= 2 ? Red : Color.white,TextAnchor.MiddleRight,true);
                Text(new Rect(x+151,y+12,34,40),"/ "+equipped.MagSize,14,Pale);
                Meter(x+14,y+59,160,5,(float)playerWeapon.CurrentAmmo/equipped.MagSize,Gold,equipped.MagSize);
            }
            var hp = wardenStarted ? wardenHealth : bossHealth;
            var boss = wardenStarted ? Warden : Boss;
            if (BossAwakened && boss != null && !Dead(boss))
            {
                float x = w/2-214;
                Box(x,94,428,48,Glass);
                Text(new Rect(x+14,96,266,30),boss.name.ToUpperInvariant(),18,Color.white);
                Text(new Rect(x+268,96,146,30),$"{hp.CurrentHealth.Value:0}  /  {hp.MaxHealth:0}",15,Pale,TextAnchor.MiddleRight);
                Meter(x+14,129,400,6,hp.CurrentHealth.Value/hp.MaxHealth,hp.IsInvulnerable ? Ice : Red,10);
            }
            GUI.matrix = old;
            if (playerWeapon != null && playerWeapon.IsAimingDownSights &&
                PlayerRoot.TryGetComponent<ExcavationGame.Player.ExcavationPlayerView>(out var view) && !view.IsThirdPerson) return;
            float cx = Screen.width/2, cy = Screen.height/2;
            Box(cx-2,cy-2,4,4,Glass);
            Box(cx-1,cy-1,2,2,Color.white);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(cx+side*7-2,cy-1,4,2,Color.white);
                Box(cx-1,cy+side*7-2,2,4,Color.white);
            }
        }
    }
}
