// Script: PlayerStats.cs
// Mục đích: Quản lý các chỉ số sinh tồn và cơ động của người chơi (Máu cộng thêm, Giáp, Hệ số tốc chạy), có trần cứng (Max Caps).
//           Ghi nhớ lịch sử các Tế đàn (Shrine) đã tương tác (Server-Authoritative).
//           Hỗ trợ đầy đủ chế độ Offline Test thông qua biến dự phòng khi chưa spawn mạng.
// Môi trường thực thi: Cả hai (Server tính toán & ghi nhận, Client đọc qua NetworkVariable).

using System;
using System.Collections.Generic;
using Hellfire.Combat;
using Hellfire.Items;
using Hellfire.Networking;
using Unity.Netcode;
using UnityEngine;

namespace Hellfire.Player
{
    public enum CrystalRewardSource : byte
    {
        None = 0,
        Enemy = 1,
        Brute = 2,
        Chest = 3,
        BossChest = 4,
        Boss = 5
    }

    /// <summary>
    /// Quản lý chỉ số thân thể (Body Stats) của người chơi theo nguyên tắc phân tách trách nhiệm.
    /// Nhân vật không sở hữu chỉ số tấn công (chỉ số tấn công do WeaponData và RuntimeWeapon quản lý).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public class PlayerStats : NetworkBehaviour
    {
        // ================= GIỚI HẠN TRẦN CHỈ SỐ (CHỈ GIỮ TRẦN TỐC ĐỘ CHẠY) =================
        public const float MaxSpeedMultiplierCap = 1.8f;     // Tốc độ chạy tối đa 180% (tăng tối đa +80%)
        public const float MinSpeedMultiplier = 1.0f;        // Tốc độ cơ bản ban đầu là 1.0 (100%)

        public bool IsMoveSpeedMaxed => CurrentMoveSpeedMultiplier >= MaxSpeedMultiplierCap - 0.0001f;

        // Biến nội bộ dự phòng khi chạy Offline (chưa spawn mạng)
        private float _rawBonusMaxHealth = 0f;
        private float _rawArmor = 0f;
        private float _rawMoveSpeedMultiplier = MinSpeedMultiplier;
        private float _rawBonusMaxStamina = 0f;
        private int _rawRedCrystals = 0;
        private int _rawGreenCrystals = 0;

        // ================= NETWORK VARIABLES (SERVER-AUTHORITATIVE) =================
        /// <summary>
        /// Lượng máu tối đa cộng thêm từ tế đàn hoặc bùa hộ mệnh (0 đến 150).
        /// </summary>
        public NetworkVariable<float> BonusMaxHealth { get; } = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        /// <summary>
        /// Chỉ số giáp hiện tại của người chơi (0 đến 60).
        /// </summary>
        public NetworkVariable<float> Armor { get; } = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        /// <summary>
        /// Hệ số nhân tốc độ di chuyển (1.0 đến 1.8).
        /// </summary>
        public NetworkVariable<float> MoveSpeedMultiplier { get; } = new NetworkVariable<float>(
            MinSpeedMultiplier,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        /// <summary>
        /// Lượng thể lực tối đa cộng thêm từ tế đàn hoặc bùa (0 đến 100).
        /// </summary>
        public NetworkVariable<float> BonusMaxStamina { get; } = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        /// <summary>
        /// Pha Lê Đỏ (Dùng cho Tế Đàn Thân Thể / StatsAltar).
        /// </summary>
        public NetworkVariable<int> RedCrystals { get; } = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        /// <summary>
        /// Pha Lê Xanh (Dùng cho Bàn Cường Hóa Vũ Khí / WeaponWorkbench).
        /// </summary>
        public NetworkVariable<int> GreenCrystals { get; } = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        /// <summary>
        /// Thuộc tính truy cập nhanh chỉ số hiện tại (hoạt động đồng thời Online và Offline).
        /// </summary>
        public float CurrentBonusMaxHealth => IsSpawned ? BonusMaxHealth.Value : _rawBonusMaxHealth;
        public float CurrentArmor => IsSpawned ? Armor.Value : _rawArmor;
        public float CurrentMoveSpeedMultiplier => IsSpawned ? MoveSpeedMultiplier.Value : _rawMoveSpeedMultiplier;
        public float CurrentBonusMaxStamina => IsSpawned ? BonusMaxStamina.Value : _rawBonusMaxStamina;
        public int CurrentRedCrystals => IsSpawned ? RedCrystals.Value : _rawRedCrystals;
        public int CurrentGreenCrystals => IsSpawned ? GreenCrystals.Value : _rawGreenCrystals;

        public event Action<int, int> OnCrystalsChanged; // redCrystals, greenCrystals
        public static event Action<int, int, CrystalRewardSource> OnLocalCrystalRewardReceived;
        public event Action<float> OnMaxStaminaChanged;  // bonusMaxStamina

        /// <summary>
        /// Trả về hệ số tốc độ cơ bản/hiện tại cho PlayerMovement khi chưa spawn hoặc offline.
        /// </summary>
        public float GetBaseSpeedMultiplier() => CurrentMoveSpeedMultiplier;

        // ================= LỊCH SỬ TẾ ĐÀN (SERVER-SIDE TRACKING) =================
        // Lưu trữ các ID tế đàn mà riêng người chơi này đã kích hoạt (chỉ chạy trên Server hoặc Offline)
        private readonly HashSet<int> _usedShrineIds = new HashSet<int>();

        // Sự kiện cục bộ để UI hoặc các hệ thống khác lắng nghe khi chỉ số thay đổi
        public event Action<float, float, float> OnStatsChanged; // bonusHealth, armor, speedMultiplier

        private Health _healthComponent;

        private void Awake()
        {
            _healthComponent = GetComponent<Health>();
        }

        private void Start()
        {
            if (GameModeHelper.IsOffline && !IsSpawned)
            {
                NotifyStatsChanged();
                OnMaxStaminaChanged?.Invoke(CurrentBonusMaxStamina);
            }
        }

        public override void OnNetworkSpawn()
        {
            _rawBonusMaxHealth = BonusMaxHealth.Value;
            _rawArmor = Armor.Value;
            _rawMoveSpeedMultiplier = MoveSpeedMultiplier.Value;
            _rawBonusMaxStamina = BonusMaxStamina.Value;
            _rawRedCrystals = RedCrystals.Value;
            _rawGreenCrystals = GreenCrystals.Value;

            BonusMaxHealth.OnValueChanged += HandleBonusHealthChanged;
            Armor.OnValueChanged += HandleArmorChanged;
            MoveSpeedMultiplier.OnValueChanged += HandleSpeedChanged;
            BonusMaxStamina.OnValueChanged += HandleBonusStaminaChanged;
            RedCrystals.OnValueChanged += HandleRedCrystalsChanged;
            GreenCrystals.OnValueChanged += HandleGreenCrystalsChanged;

            // Kích hoạt event ban đầu cho UI
            NotifyStatsChanged();
            OnMaxStaminaChanged?.Invoke(CurrentBonusMaxStamina);
            NotifyCrystalsChanged();
        }

        /// <summary>
        /// Phân phối Pha Lê (Xanh/Đỏ) đồng đều cho toàn bộ người chơi trong phòng (Offline & Co-op LAN, Zero-GC).
        /// </summary>
        public static void GrantTeamCrystals(int greenAmount, int redAmount, CrystalRewardSource source)
        {
            if (!GameModeHelper.IsServerOrOffline) return;
            if (greenAmount <= 0 && redAmount <= 0) return;

            var players = PlayerIdentity.All;
            if (players.Count > 0)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    var identity = players[i];
                    if (identity == null) continue;
                    var stats = identity.CachedPlayerStats;
                    if (stats != null)
                    {
                        stats.GrantCrystalRewardInternal(greenAmount, redAmount, source);
                    }
                }
                return;
            }

            // Fallback khi chạy scene test Offline chưa spawn PlayerIdentity vào danh sách All
            if (PlayerMovement.LocalInstance != null)
            {
                var localStats = PlayerMovement.LocalInstance.GetComponent<PlayerStats>();
                if (localStats != null)
                {
                    localStats.GrantCrystalRewardInternal(greenAmount, redAmount, source);
                }
            }
        }

        private void GrantCrystalRewardInternal(int greenAmount, int redAmount, CrystalRewardSource source)
        {
            if (greenAmount > 0) AddCrystals(ShrineType.WeaponModifierShrine, greenAmount);
            if (redAmount > 0) AddCrystals(ShrineType.BodyShrine, redAmount);

            if (GameModeHelper.IsOffline || !IsSpawned || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            {
                OnLocalCrystalRewardReceived?.Invoke(greenAmount, redAmount, source);
            }
            else
            {
                NotifyCrystalRewardClientRpc(greenAmount, redAmount, source);
            }
        }

        [ClientRpc]
        private void NotifyCrystalRewardClientRpc(int greenAmount, int redAmount, CrystalRewardSource source)
        {
            if (!IsOwner) return;
            OnLocalCrystalRewardReceived?.Invoke(greenAmount, redAmount, source);
        }

        public override void OnNetworkDespawn()
        {
            BonusMaxHealth.OnValueChanged -= HandleBonusHealthChanged;
            Armor.OnValueChanged -= HandleArmorChanged;
            MoveSpeedMultiplier.OnValueChanged -= HandleSpeedChanged;
            BonusMaxStamina.OnValueChanged -= HandleBonusStaminaChanged;
            RedCrystals.OnValueChanged -= HandleRedCrystalsChanged;
            GreenCrystals.OnValueChanged -= HandleGreenCrystalsChanged;

            if (IsServer)
            {
                _usedShrineIds.Clear();
            }
        }

        private void HandleBonusHealthChanged(float prev, float curr)
        {
            _rawBonusMaxHealth = curr;
            NotifyStatsChanged();
        }

        private void HandleArmorChanged(float prev, float curr)
        {
            _rawArmor = curr;
            NotifyStatsChanged();
        }

        private void HandleSpeedChanged(float prev, float curr)
        {
            _rawMoveSpeedMultiplier = curr;
            NotifyStatsChanged();
        }

        private void HandleBonusStaminaChanged(float prev, float curr)
        {
            _rawBonusMaxStamina = curr;
            OnMaxStaminaChanged?.Invoke(curr);
            NotifyStatsChanged();
        }

        private void HandleRedCrystalsChanged(int prev, int curr)
        {
            _rawRedCrystals = curr;
            NotifyCrystalsChanged();
        }

        private void HandleGreenCrystalsChanged(int prev, int curr)
        {
            _rawGreenCrystals = curr;
            NotifyCrystalsChanged();
        }

        private void NotifyStatsChanged()
        {
            OnStatsChanged?.Invoke(CurrentBonusMaxHealth, CurrentArmor, CurrentMoveSpeedMultiplier);
        }

        public void NotifyCrystalsChanged()
        {
            OnCrystalsChanged?.Invoke(CurrentRedCrystals, CurrentGreenCrystals);
        }

        // ================= QUẢN LÝ TIÊU HAO PHA LÊ (CRYSTAL SYSTEM) =================
        public int GetCrystals(ShrineType shrineType)
        {
            return shrineType == ShrineType.BodyShrine ? CurrentRedCrystals : CurrentGreenCrystals;
        }

        public bool CanAfford(ShrineType shrineType, int cost)
        {
            if (cost < 0) return false;
            return GetCrystals(shrineType) >= cost;
        }

        public bool TrySpendCrystals(ShrineType shrineType, int cost)
        {
            if (cost <= 0) return false;
            if (!GameModeHelper.IsServerOrOffline) return false;
            if (!CanAfford(shrineType, cost)) return false;

            if (shrineType == ShrineType.BodyShrine)
            {
                int next = CurrentRedCrystals - cost;
                _rawRedCrystals = next;
                if (IsSpawned) RedCrystals.Value = next;
            }
            else
            {
                int next = CurrentGreenCrystals - cost;
                _rawGreenCrystals = next;
                if (IsSpawned) GreenCrystals.Value = next;
            }

            NotifyCrystalsChanged();
            return true;
        }

        public void AddCrystals(ShrineType shrineType, int amount)
        {
            if (amount <= 0) return;
            if (!GameModeHelper.IsServerOrOffline) return;
            if (shrineType == ShrineType.BodyShrine)
            {
                int next = CurrentRedCrystals + amount;
                _rawRedCrystals = next;
                if (IsSpawned) RedCrystals.Value = next;
            }
            else
            {
                int next = CurrentGreenCrystals + amount;
                _rawGreenCrystals = next;
                if (IsSpawned) GreenCrystals.Value = next;
            }
            NotifyCrystalsChanged();
        }

        // ================= QUẢN LÝ LỊCH SỬ TẾ ĐÀN & THƯỞNG MỞ LẦN ĐẦU =================
        private readonly System.Collections.Generic.HashSet<int> _claimedFirstOpenShrineIds = new System.Collections.Generic.HashSet<int>();

        /// <summary>
        /// Kiểm tra xem người chơi này đã từng nhận quà mở bàn/tế đàn lần đầu chưa.
        /// </summary>
        public bool HasClaimedFirstOpen(int shrineId)
        {
            return _claimedFirstOpenShrineIds.Contains(shrineId);
        }

        /// <summary>
        /// Xác nhận trao thưởng đá cường hóa lần đầu mở công trình (Chỉ chạy trên Server hoặc Offline).
        /// </summary>
        public bool TryClaimFirstOpenReward(int shrineId, ShrineType type, int amount = 2)
        {
            if (amount <= 0) return false;
            if (!GameModeHelper.IsServerOrOffline) return false;
            if (_claimedFirstOpenShrineIds.Contains(shrineId)) return false;

            _claimedFirstOpenShrineIds.Add(shrineId);

            if (type == ShrineType.WeaponModifierShrine)
            {
                AddCrystals(ShrineType.WeaponModifierShrine, amount);
            }
            else if (type == ShrineType.BodyShrine)
            {
                AddCrystals(ShrineType.BodyShrine, amount);
            }
            else
            {
                int red = amount / 2;
                int green = amount - red;
                if (red > 0) AddCrystals(ShrineType.BodyShrine, red);
                if (green > 0) AddCrystals(ShrineType.WeaponModifierShrine, green);
            }

            Debug.Log($"<color=#00FF88>[PlayerStats] Người chơi {NetworkObjectId} nhận thưởng lần đầu mở {type} #{shrineId}: +{amount} đá.</color>");
            return true;
        }

        /// <summary>
        /// Đã bỏ cơ chế khóa 1 lần theo yêu cầu: Người chơi có thể dùng lặp lại nhiều lần miễn còn đủ Pha Lê.
        /// </summary>
        public bool HasUsedShrine(int shrineId)
        {
            return false;
        }

        /// <summary>
        /// Ghi nhận tế đàn đã được tiêu thụ bởi người chơi này.
        /// </summary>
        public void RecordShrineUsed(int shrineId)
        {
            if (!GameModeHelper.IsServerOrOffline)
            {
                return;
            }

            _usedShrineIds.Add(shrineId);
            Debug.Log($"[PlayerStats] Người chơi {NetworkObjectId} đã dùng Tế đàn #{shrineId}.");
        }

        // ================= NÂNG CẤP CHỈ SỐ CƠ THỂ (BODY BUFF) =================

        /// <summary>
        /// Kiểm tra xem người chơi có còn khả năng nhận thêm buff chỉ số nào không (chưa chạm trần).
        /// </summary>
        /// <summary>
        /// Tăng trần thể lực tối đa cho người chơi (Server-Authoritative hoặc Offline).
        /// </summary>
        public bool TryAddBonusStamina(float addStamina)
        {
            if (!GameModeHelper.IsServerOrOffline || addStamina <= 0f) return false;

            float newBonus = Mathf.Max(0f, CurrentBonusMaxStamina + addStamina);
            if (IsSpawned)
            {
                BonusMaxStamina.Value = newBonus;
            }
            _rawBonusMaxStamina = newBonus;
            OnMaxStaminaChanged?.Invoke(newBonus);
            NotifyStatsChanged();
            return true;
        }

        public bool CanReceiveBodyBuff(float addHealth, float addArmor, float addSpeed)
        {
            bool canAddHp = addHealth > 0f;
            bool canAddArmor = addArmor > 0f;
            bool canAddSpeed = addSpeed > 0f && !IsMoveSpeedMaxed;

            return canAddHp || canAddArmor || canAddSpeed;
        }

        /// <summary>
        /// Thực thi cộng chỉ số cơ thể lên người chơi (Server-Authoritative hoặc Offline).
        /// Máu và Giáp không giới hạn trần; Tốc độ chạy được clamp xuống MaxSpeedMultiplierCap nếu vượt lố.
        /// </summary>
        /// <returns>True nếu có ít nhất 1 chỉ số được tăng, False nếu không có chỉ số nào hợp lệ.</returns>
        public bool TryApplyBodyBuff(float addHealth, float addArmor, float addSpeed)
        {
            if (!GameModeHelper.IsServerOrOffline)
            {
                Debug.LogWarning("[PlayerStats] Chỉ Server hoặc Offline mới có quyền tăng chỉ số PlayerStats!");
                return false;
            }

            if (!CanReceiveBodyBuff(addHealth, addArmor, addSpeed))
            {
                return false;
            }

            bool statModified = false;

            // 1. Tăng máu tối đa (không giới hạn trần, chỉ đảm bảo >= 0f)
            if (addHealth > 0f)
            {
                float newBonus = Mathf.Max(0f, CurrentBonusMaxHealth + addHealth);
                float actualAdd = newBonus - CurrentBonusMaxHealth;

                if (IsSpawned)
                {
                    BonusMaxHealth.Value = newBonus;
                }
                _rawBonusMaxHealth = newBonus;

                if (_healthComponent != null)
                {
                    _healthComponent.IncreaseMaxHealthServer(actualAdd);
                }
                statModified = true;
            }

            // 2. Tăng Giáp (không giới hạn trần, chỉ đảm bảo >= 0f)
            if (addArmor > 0f)
            {
                float newArmor = Mathf.Max(0f, CurrentArmor + addArmor);
                if (IsSpawned)
                {
                    Armor.Value = newArmor;
                }
                _rawArmor = newArmor;
                statModified = true;
            }

            // 3. Tăng Tốc độ chạy (giữ trần MaxSpeedMultiplierCap, vượt lố sẽ clamp xuống đúng Max)
            if (addSpeed > 0f && !IsMoveSpeedMaxed)
            {
                float newSpeed = Mathf.Min(MaxSpeedMultiplierCap, CurrentMoveSpeedMultiplier + addSpeed);
                if (IsSpawned)
                {
                    MoveSpeedMultiplier.Value = newSpeed;
                }
                _rawMoveSpeedMultiplier = newSpeed;
                statModified = true;
            }

            if (statModified)
            {
                NotifyStatsChanged();
                Debug.Log($"[PlayerStats] Đã nâng cấp chỉ số cho Client {OwnerClientId}: +HP={CurrentBonusMaxHealth}, Armor={CurrentArmor}, Speed={CurrentMoveSpeedMultiplier:F2}x/{MaxSpeedMultiplierCap:F2}x");
            }

            return statModified;
        }
    }
}
