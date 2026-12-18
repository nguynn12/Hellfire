// Script: PlayerWallet.cs
// Mục đích: Quản lý tiền tệ "Linh hồn" (Souls) của người chơi trong từng lượt chơi (Mục 17.7).
//           Chỉ Server có quyền ghi, chỉ chủ nhân đọc (NetworkVariableReadPermission.Owner).
//           Tự động reset về 0 khi bắt đầu lượt mới.
// Môi trường thực thi: Cả hai (Server quản lý giao dịch, Client đọc hiển thị HUD).

using System;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Hellfire.Networking;
using Hellfire.Dungeon;
using Hellfire.UI;
using Supply = ExcavationGame.Combat.ExcavationShop;
using static ExcavationGame.Combat.FloorHud;
using Hellfire.Combat;
using Unity.Netcode;
using UnityEngine;

namespace Hellfire.Player
{
    [DisallowMultipleComponent]
    public class PlayerWallet : NetworkBehaviour
    {
        // NetworkVariable Souls: chỉ Server ghi, chỉ Owner đọc (Mục 17.7)
        public NetworkVariable<int> Souls { get; } = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Owner,
            NetworkVariableWritePermission.Server
        );

        public event Action<int> OnSoulsChanged;

        private readonly NetworkVariable<int> armor = new();
        private readonly NetworkVariable<int> kits = new();
        private readonly NetworkVariable<int> damageLevel = new();
        private readonly NetworkVariable<int> reloadLevel = new();
        private readonly NetworkVariable<int> fireLevel = new();
        private readonly NetworkVariable<int> hpLevel = new();
        private readonly int[] levels = new int[6];
        private int selected;
        private int openedFrame;
        private bool open;
        private string notice;
        private float noticeUntil;
        private Health health;
        private PlayerStats stats;
        private WeaponController gun;
        private float hitUntil;
        private bool headHit;
        private int crystalProgress;
        private PlayerMovement movement;
        private string hudScene;
        private RoomEncounterTrigger[] rooms;
        private Transform[] counters;
        private bool nearCounter;

        private static Vector3 CounterPosition(RoomEncounterTrigger room)
        {
            var point = room.transform.position + Vector3.right * 4f;
            point.y = 0;
            return UnityEngine.AI.NavMesh.SamplePosition(point, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas)
                ? hit.position : point;
        }

        private static RoomEncounterTrigger[] OrderedRooms()
        {
            var ordered = FindObjectsByType<RoomEncounterTrigger>(FindObjectsSortMode.None);
            System.Array.Sort(ordered, (a,b) => a.transform.position.z.CompareTo(b.transform.position.z));
            return ordered;
        }

        private bool AtCounter()
        {
            var scene = SceneManager.GetActiveScene().name;
            if (scene == Expedition.CoopMine)
                return Supply.MineStation(transform.position,GameManager.Instance.MineGates.Value) != 0;
            if (scene == Expedition.Lava)
                return Hellfire.Items.ShopStation.NearSupply(transform.position);
            if (scene != Expedition.Fortress) return false;
            // Remote owners have no HUD on the server. Validate against the cleared
            // rooms on this machine, never a position or flag supplied by a client.
            var ordered = rooms ?? OrderedRooms();
            for (int i = 0; i + 1 < ordered.Length; i++)
            {
                var room = ordered[i];
                if (!room || room.CurrentState != RoomEncounterTrigger.RoomState.Cleared) continue;
                var point = counters != null && counters[i] ? counters[i].position : CounterPosition(room);
                if ((transform.position - point).sqrMagnitude <= 9f) return true;
            }
            return false;
        }

        private void UpdateCounters()
        {
            for (int i = 0; i < counters.Length; i++)
            {
                if (counters[i] || !rooms[i] || rooms[i].CurrentState != RoomEncounterTrigger.RoomState.Cleared) continue;
                counters[i] = Supply.PlaceCounter(CounterPosition(rooms[i]), 3);
                counters[i].rotation = Quaternion.Euler(0, 90, 0);
            }
            nearCounter = AtCounter();
        }
        private static PlayerWallet active;
        private static int closedFrame = -1;
        internal static bool BlocksInput => active != null || closedFrame == Time.frameCount;
        internal static bool UsesSupply
        {
            get
            {
                string scene = SceneManager.GetActiveScene().name;
                return scene == Expedition.CoopMine || scene == Expedition.Lava || scene == Expedition.Fortress;
            }
        }

        private bool Playing => IsSpawned && UsesSupply && health && !health.IsDeadValue && !health.IsDownedValue &&
            GameManager.Instance && (GameManager.Instance.CurrentState.Value == GameState.Playing ||
            GameManager.Instance.CurrentState.Value == GameState.BossFight);

        internal int Absorb(int amount)
        {
            if (!IsServer || !IsSpawned || armor.Value == 0) return amount;
            int absorbed = Mathf.Min(armor.Value, amount);
            armor.Value -= absorbed;
            return amount - absorbed;
        }

        private void ReadLevels()
        {
            levels[2] = damageLevel.Value;
            levels[3] = reloadLevel.Value;
            levels[4] = fireLevel.Value;
            levels[5] = hpLevel.Value;
        }

        [ServerRpc]
        internal void BuySupplyServerRpc(int item)
        {
            if (!Playing || item < 0 || item >= levels.Length || !gun || !AtCounter()) return;
            ReadLevels();
            if (Supply.Full(item, kits.Value, armor.Value, levels)) return;
            int cost = Supply.Price(item, levels);
            if (!TrySpendSouls(cost)) return;
            switch (item)
            {
                case 0: kits.Value++; break;
                case 1: armor.Value = Mathf.Min(80, armor.Value + 40); break;
                case 2: gun.ApplyGlobalWeaponUpgradeServer(bonusDamagePercent: .2f); damageLevel.Value++; break;
                case 3: gun.ApplyGlobalWeaponUpgradeServer(bonusReloadSpeedPercent: .2f); reloadLevel.Value++; break;
                case 4: gun.ApplyGlobalWeaponUpgradeServer(bonusApsPercent: .15f); fireLevel.Value++; break;
                case 5: health.IncreaseMaxHealthAndHeal(25); hpLevel.Value++; break;
            }
        }

        [ServerRpc]
        internal void UseKitServerRpc()
        {
            if (!Playing || kits.Value <= 0 || health.CurrentHealthValue >= health.MaxHealthValue) return;
            kits.Value--;
            health.Heal(45);
        }

        private void Notify(string message)
        {
            notice = message;
            noticeUntil = Time.unscaledTime + 2;
        }

        private void Buy(int item)
        {
            selected = item;
            ReadLevels();
            int missing = Supply.Price(item, levels) - Souls.Value;
            if (Supply.Full(item, kits.Value, armor.Value, levels)) Notify("Đã đầy");
            else if (missing > 0) Notify($"Cần thêm {missing} CR");
            else BuySupplyServerRpc(item);
        }

        internal void OpenSupply()
        {
            if (!IsOwner || !Playing || UIHudRoot.IsAnyModalOpen || StoryIntro.IsOpen || gun.IsReloading || !AtCounter()) return;
            active = this;
            open = true;
            openedFrame = Time.frameCount;
            movement.SetCursorLock(false);
        }

        private void CloseSupply()
        {
            if (!open) return;
            open = false;
            active = null;
            closedFrame = Time.frameCount;
            if (movement && Playing) movement.SetCursorLock(true);
        }

        private void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            if (!Playing || StoryIntro.IsOpen)
            {
                CloseSupply();
                if (!UsesSupply) hudScene = null;
                return;
            }
            string scene = SceneManager.GetActiveScene().name;
            if (hudScene != scene)
            {
                hudScene = scene;
                rooms = OrderedRooms();
                counters = new Transform[scene == Expedition.Fortress ? Mathf.Max(0, rooms.Length - 1) : 0];
                foreach (var rect in FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (rect.gameObject.scene.name != scene) continue;
                    switch (rect.name)
                    {
                        case "HealthPanel": case "AmmoPanel": case "RunStatus":
                        case "PlayerInfoText": case "SoulsText": case "FloorText":
                        case "Crosshair": case "Hitmarker":
                            var group = rect.GetComponent<CanvasGroup>() ?? rect.gameObject.AddComponent<CanvasGroup>();
                            group.alpha = 0;
                            group.blocksRaycasts = false;
                            break;
                    }
                }
            }
            UpdateCounters();
            if (open && !nearCounter) { CloseSupply(); return; }
            var k = Keyboard.current;
            if (k == null) return;
            if (open)
            {
                if (openedFrame == Time.frameCount) return;
                if (k.escapeKey.wasPressedThisFrame || k.eKey.wasPressedThisFrame)
                    CloseSupply();
                else if (k.upArrowKey.wasPressedThisFrame) selected = (selected + 5) % 6;
                else if (k.downArrowKey.wasPressedThisFrame) selected = (selected + 1) % 6;
                else if (k.enterKey.wasPressedThisFrame) Buy(selected);
                return;
            }
            if (UIHudRoot.IsAnyModalOpen) return;
            // Floor02 already registers its shop with the shared Hold E controller.
            // Preserve the authored counter interaction in Mine and Citadel.
            if (nearCounter && k.eKey.wasPressedThisFrame &&
                (scene != Expedition.Lava || !CampaignMinimap.HasInteractionPrompt) &&
                !CampaignMinimap.HasInteractionTarget) OpenSupply();
            else if (k.hKey.wasPressedThisFrame && kits.Value > 0) UseKitServerRpc();
        }

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner || !Playing || hudScene == null || StoryIntro.IsOpen ||
                (!open && UIHudRoot.IsAnyModalOpen)) return;
            var old = GUI.matrix;
            int depth = GUI.depth;
            GUI.depth = -50;
            float scale = Scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            float w = Screen.width / scale, h = Screen.height / scale;
            int floor = hudScene == Expedition.CoopMine ? 1 : hudScene == Expedition.Lava ? 2 : 3;
            int station = floor == 1 ? Supply.MineStation(transform.position,GameManager.Instance.MineGates.Value) : nearCounter ? floor : 0;
            ReadLevels();
            if (!open) CampaignMinimap.Show(transform);
            int purchase = Supply.DrawSupply(w,h,health.CurrentHealthValue,health.MaxHealthValue,armor.Value,
                Souls.Value,kits.Value,station,levels,ref selected,open,notice,noticeUntil,
                stats ? stats.CurrentArmor : (float?)null,
                stats ? stats.CurrentRedCrystals : -1, stats ? stats.CurrentGreenCrystals : -1,
                floor != 2 || !CampaignMinimap.HasInteractionPrompt);
            if (purchase >= 0) Buy(purchase);
            if (!open && gun && Cursor.lockState == CursorLockMode.Locked && Event.current.type == EventType.Repaint)
            {
                var color = GUI.color;
                void Mark(float x,float y,float width,float height,Color tint)
                {
                    GUI.color=tint;
                    GUI.DrawTexture(new Rect(w*.5f+x,h*.5f+y,width,height),Texture2D.whiteTexture);
                }
                if (!CampaignMinimap.HasInteractionTarget)
                {
                    Mark(-2,-2,4,4,Color.black);
                    Mark(-1,-1,2,2,Color.white);
                    if (!gun.IsAiming)
                    {
                        foreach (int dir in new[]{-1,1})
                        {
                            float offset = dir<0?-10:5;
                            Mark(offset-1,-1.5f,7,3,Color.black);
                            Mark(-1.5f,offset-1,3,7,Color.black);
                            Mark(offset,-.5f,5,1,Color.white);
                            Mark(-.5f,offset,1,5,Color.white);
                        }
                    }
                }
                if (Time.unscaledTime < hitUntil)
                {
                    GUI.color = headHit ? Color.red : Color.white;
                    var matrix = GUI.matrix;
                    Vector2 centre = new Vector2(w*.5f,h*.5f);
                    for (int i = 0; i < 4; i++)
                    {
                        float angle = 45f + i*90f;
                        Vector2 start = centre + new Vector2(Mathf.Cos(angle*Mathf.Deg2Rad),Mathf.Sin(angle*Mathf.Deg2Rad))*7f;
                        GUI.matrix = matrix * Matrix4x4.TRS(start, Quaternion.Euler(0f,0f,angle), Vector3.one);
                        GUI.DrawTexture(new Rect(0f,-.75f,8f,1.5f),Texture2D.whiteTexture);
                    }
                    GUI.matrix = matrix;
                }
                GUI.color=color;
                if (!gun.IsReloading && gun.CurrentReserveAmmo == 0 && gun.CurrentAmmo < gun.CurrentMagSize)
                    GUI.Label(new Rect(w-205,h-130,200,28),"Hết đạn dự trữ");
            }
            if (!open)
            {
                if (floor == 2)
                {
                    int cleared = DungeonManager.ClearedRoomsClient.Count;
                    string task = GameManager.Instance.CurrentState.Value == GameState.BossFight
                        ? (cleared < 9 ? "Hạ trùm khu lửa" : "Hạ trùm khu băng")
                        : cleared < 9 ? "Dọn sạch các phòng khu lửa" : "Vượt qua các phòng khu băng";
                    Mission(2,Mathf.Min(14,cleared+1),task);
                }
                else if (floor == 3)
                {
                    int cleared = 0;
                    foreach (var room in rooms)
                        if (room && room.CurrentState == RoomEncounterTrigger.RoomState.Cleared) cleared++;
                    Mission(3,Mathf.Min(3,cleared+1),cleared >= 2 ? "Hạ chúa quỷ thành trì" :
                        cleared == 1 ? "Dọn sạch phòng thứ hai" : "Tiến vào thành trì");
                }
                if (gun && gun.CurrentWeaponData)
                    Ammunition(w,h,gun.CurrentWeaponData.WeaponName,gun.CurrentAmmo,gun.CurrentMagSize,gun.IsReloading,gun.CurrentReserveAmmo);
            }
            GUI.matrix = old;
            GUI.depth = depth;
        }

        public override void OnNetworkSpawn()
        {
            health = GetComponent<Health>();
            stats = GetComponent<PlayerStats>();
            movement = GetComponent<PlayerMovement>();
            gun = GetComponent<WeaponController>();
            if (IsServer)
            {
                // Bắt đầu mỗi lượt chơi = 0 (không giữ giữa các lượt - Mục 17.7)
                Souls.Value = 0;
                crystalProgress = 0;
                kits.Value = armor.Value = 0;
                damageLevel.Value = reloadLevel.Value = fireLevel.Value = hpLevel.Value = 0;
            }

            if (IsOwner)
            {
                Souls.OnValueChanged += HandleSoulsValueChanged;
                if (gun) gun.OnHitTargetConfirmed += OnConfirmedHit;
                OnSoulsChanged?.Invoke(Souls.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            CloseSupply();
            hudScene = null;
            if (counters != null)
                foreach (var counter in counters)
                    if (counter) Destroy(counter.gameObject);
            if (IsOwner)
            {
                Souls.OnValueChanged -= HandleSoulsValueChanged;
                if (gun) gun.OnHitTargetConfirmed -= OnConfirmedHit;
            }
        }

        private void OnConfirmedHit(bool isHeadshot)
        {
            if (!UsesSupply) return;
            headHit = isHeadshot;
            hitUntil = Time.unscaledTime + .2f;
        }

        private void HandleSoulsValueChanged(int previousValue, int newValue)
        {
            int change = newValue - previousValue;
            if (change != 0) Notify($"{change:+0;-0} CR");
            OnSoulsChanged?.Invoke(newValue);
        }

        /// <summary>
        /// Cộng thêm Linh hồn cho người chơi này (Chỉ Server được gọi).
        /// </summary>
        public void AddSouls(int amount)
        {
            if (!IsServer || amount <= 0) return;
            Souls.Value += amount;
            var scene = SceneManager.GetActiveScene().name;
            if ((scene == Expedition.CoopMine || scene == Expedition.Lava) && TryGetComponent<PlayerStats>(out var stats))
            {
                crystalProgress += amount;
                int earned = crystalProgress / 60;
                crystalProgress %= 60;
                if (earned > 0)
                {
                    stats.AddCrystals(Hellfire.Items.ShrineType.BodyShrine, earned);
                    stats.AddCrystals(Hellfire.Items.ShrineType.WeaponModifierShrine, earned);
                }
            }
            Debug.Log($"[PlayerWallet] Client {OwnerClientId} nhận +{amount} CR. Tổng: {Souls.Value}");
        }

        /// <summary>
        /// Trừ Linh hồn khi mua sắm tại Shop (Chỉ Server được gọi).
        /// Trả về true nếu trừ thành công, false nếu không đủ tiền.
        /// </summary>
        public bool TrySpendSouls(int amount)
        {
            if (!IsServer || amount <= 0) return false;
            if (Souls.Value < amount) return false;

            Souls.Value -= amount;
            Debug.Log($"[PlayerWallet] Client {OwnerClientId} đã tiêu {amount} CR. Còn lại: {Souls.Value}");
            return true;
        }

        /// <summary>
        /// Thưởng chia sẻ Linh hồn cho tất cả người chơi còn sống (không Dead) trong đội (Mục 17.7).
        /// Được gọi khi quái chết hoặc phòng Combat Cleared (+20).
        /// </summary>
        public static void DistributeSoulsToLivingPlayers(int amount)
        {
            if (amount <= 0 || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
            {
                return;
            }

            foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;

                var health = client.PlayerObject.GetComponent<Health>();
                // Người chơi còn sống (không Dead) - người gục (Downed) chưa chết vẫn được nhận (Mục 17.7)
                if (health != null && health.IsDead.Value) continue;

                var wallet = client.PlayerObject.GetComponent<PlayerWallet>();
                if (wallet != null)
                {
                    wallet.AddSouls(amount);
                }
            }
        }
    }
}
