using System;
using Hellfire.Combat;
using Hellfire.Player;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Hellfire.UI
{
    /// <summary>Tham chiếu cố định cho một thẻ đồng đội trong prefab.</summary>
    [Serializable] public struct TeammateCardRefs
    {
        public CanvasGroup group;
        public Image avatarImage;
        public TMP_Text nameText;
        public Image hpFillImage;
        public TMP_Text hpArmorText;
        public TMP_Text statusText;
        public TMP_Text emptyText;
    }

    /// <summary>Tham chiếu nhãn và giá trị của một hàng chỉ số.</summary>
    [Serializable] public struct StatRowRefs { public TMP_Text labelText; public TMP_Text valueText; }

    /// <summary>Tham chiếu các phần tử của một ô vũ khí.</summary>
    [Serializable] public struct WeaponSlotRefs
    {
        public Button button;
        public Image slotFrameImage;
        public Outline highlightOutline;
        public Image weaponIconImage;
        public TMP_Text slotNumberText;
        public TMP_Text shortNameText;
    }

    /// <summary>Bảng trạng thái Tab sử dụng cây UI đã lưu trong prefab.</summary>
    [DisallowMultipleComponent]
    public sealed class TabStatusHUD : MonoBehaviour
    {
        public static TabStatusHUD Instance { get; private set; }
        public static bool IsOpen { get; private set; }
        private static int _escapeConsumedFrame = -1;
        public static bool ConsumedEscapeThisFrame => _escapeConsumedFrame == Time.frameCount;

        [Header("Gốc và lớp phủ")]
        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField] private CanvasGroup _playerHudGroup;
        [SerializeField] private Image _backdropImage;
        [SerializeField] private Image _windowFrame;
        [SerializeField] private TMP_Text _titleText;

        [Header("Đồng đội")]
        [SerializeField] private TeammateCardRefs[] _teammateCards = new TeammateCardRefs[3];
        [SerializeField] private TMP_Text _soloNoticeText;

        [Header("Nhân vật")]
        [SerializeField] private Image _characterPortraitImage;
        [SerializeField] private TMP_Text _levelText;
        [SerializeField] private StatRowRefs[] _characterRows = new StatRowRefs[5];

        [Header("Vũ khí")]
        [SerializeField] private WeaponSlotRefs[] _weaponSlots = new WeaponSlotRefs[2];
        [SerializeField] private TMP_Text _weaponNameText;
        [SerializeField] private TMP_Text[] _weaponStatValues = new TMP_Text[6];

        private Health _health;
        private PlayerStats _stats;
        private PlayerStamina _stamina;
        private WeaponController _weapons;
        private float _playerHudInitialAlpha = 1f;
        private bool _playerHudInitialInteractable;
        private bool _playerHudInitialBlocksRaycasts;
        private bool _hasPlayerHudCanvasGroup;
        private float _refreshTimer;
        private int _inspectSlot;
        private static readonly Color Gold = new Color32(245, 215, 142, 255);

        private void Awake()
        {
            Instance = this;
            SetVisible(false, false);
            BindLocalPlayer();
        }

        /// <summary>Gắn CanvasGroup của PlayerHUD (được UIHudRoot truyền hoặc nối sẵn trong prefab).</summary>
        public void SetPlayerHudCanvasGroup(CanvasGroup group)
        {
            if (group == null) return;
            _playerHudGroup = group;
            if (!_hasPlayerHudCanvasGroup)
            {
                _playerHudInitialAlpha = _playerHudGroup.alpha;
                _playerHudInitialInteractable = _playerHudGroup.interactable;
                _playerHudInitialBlocksRaycasts = _playerHudGroup.blocksRaycasts;
                _hasPlayerHudCanvasGroup = true;
            }
        }

        private void Start()
        {
            // Ưu tiên CanvasGroup đã nối sẵn trong UI_HUD.prefab hoặc qua UIHudRoot, tránh quét scene lặp lại
            if (_playerHudGroup == null && UIHudRoot.Instance != null)
            {
                _playerHudGroup = UIHudRoot.Instance.PlayerHudCanvasGroup;
            }
            if (_playerHudGroup == null)
            {
                var playerHud = FindAnyObjectByType<PlayerHUD>();
                _playerHudGroup = playerHud != null ? playerHud.GetComponent<CanvasGroup>() : null;
            }
            if (_playerHudGroup != null)
            {
                SetPlayerHudCanvasGroup(_playerHudGroup);
            }
        }

        private void OnEnable() => BindLocalPlayer();
        private void OnDisable() { if (IsOpen) SetVisible(false, false); }
        private void OnDestroy()
        {
            RestorePlayerHud();
            if (Instance == this) Instance = null;
            if (IsOpen) IsOpen = false;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.tabKey.wasPressedThisFrame)
            {
                bool canOpen = UIHudRoot.Instance != null
                    ? UIHudRoot.Instance.CanOpenTabStatus()
                    : !((ShrineChoiceModalUI.Instance != null && ShrineChoiceModalUI.Instance.IsOpen) ||
                        (GameplayHUD.Instance != null && GameplayHUD.Instance.IsPaused));
                if (IsOpen) SetVisible(false, true);
                else if (canOpen) SetVisible(true, true);
            }
            else if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && IsOpen)
            {
                _escapeConsumedFrame = Time.frameCount;
                SetVisible(false, true);
            }
            if (!IsOpen) return;

            _refreshTimer -= Time.unscaledDeltaTime;
            if (_refreshTimer <= 0f)
            {
                _refreshTimer = .2f;
                BindLocalPlayer();
                RefreshCharacter();
                RefreshSquad();
                RefreshWeapon();
            }
        }

        private void SetVisible(bool visible, bool updateCursor)
        {
            IsOpen = visible;
            if (UIHudRoot.Instance != null)
            {
                UIHudRoot.Instance.RefreshPlayerHudVisibility();
            }
            else if (_playerHudGroup != null)
            {
                if (visible)
                {
                    _playerHudGroup.alpha = 0f;
                    _playerHudGroup.interactable = false;
                    _playerHudGroup.blocksRaycasts = false;
                }
                else
                {
                    RestorePlayerHud();
                }
            }

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = visible ? 1f : 0f;
                _canvasGroup.interactable = visible;
                _canvasGroup.blocksRaycasts = visible;
            }

            if (!updateCursor) return;
            if (visible)
            {
                if (PlayerMovement.LocalInstance != null)
                {
                    PlayerMovement.LocalInstance.SetCursorLock(false);
                }
                else
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
            }
            else
            {
                if (UIHudRoot.Instance != null)
                {
                    UIHudRoot.Instance.OnModalClosed(true);
                }
                else if (!UIHudRoot.IsAnyModalOpen)
                {
                    if (PlayerMovement.LocalInstance != null)
                    {
                        PlayerMovement.LocalInstance.SetCursorLock(true);
                        PlayerMovement.LocalInstance.RequestDeferredCursorRelock(3);
                    }
                    else
                    {
                        Cursor.lockState = CursorLockMode.Locked;
                        Cursor.visible = false;
                    }
                }
            }

            if (visible)
            {
                _refreshTimer = 0f;
                BindLocalPlayer();
                RefreshCharacter();
                RefreshSquad();
                RefreshWeapon();
            }
        }

        private void RestorePlayerHud()
        {
            if (_playerHudGroup == null || !_hasPlayerHudCanvasGroup) return;
            _playerHudGroup.alpha = _playerHudInitialAlpha;
            _playerHudGroup.interactable = _playerHudInitialInteractable;
            _playerHudGroup.blocksRaycasts = _playerHudInitialBlocksRaycasts;
        }

        /// <summary>Đồng bộ component của người chơi cục bộ, kể cả khi spawn trễ.</summary>
        private void BindLocalPlayer()
        {
            if (_health != null && _health.isActiveAndEnabled)
            {
                _stats = _health.GetComponent<PlayerStats>();
                _stamina = _health.GetComponent<PlayerStamina>();
                _weapons = _health.GetComponent<WeaponController>();
                return;
            }

            var manager = NetworkManager.Singleton;
            var player = manager != null && manager.IsListening && manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
            if (player != null) _health = player.GetComponent<Health>();
            else if (PlayerMovement.LocalInstance != null) _health = PlayerMovement.LocalInstance.GetComponent<Health>();
            else
            {
                var players = FindObjectsByType<Health>();
                for (int i = 0; i < players.Length; i++)
                    if (players[i] != null && players[i].gameObject.CompareTag("Player")) { _health = players[i]; break; }
            }

            if (_health == null) return;
            _stats = _health.GetComponent<PlayerStats>();
            _stamina = _health.GetComponent<PlayerStamina>();
            _weapons = _health.GetComponent<WeaponController>();
        }

        /// <summary>Cập nhật năm hàng chỉ số từ dữ liệu thật của nhân vật.</summary>
        private void RefreshCharacter()
        {
            if (_characterPortraitImage != null) _characterPortraitImage.enabled = _characterPortraitImage.sprite != null;
            if (_health == null) return;
            float hp = _health.CurrentHealthValue, maxHp = _health.MaxHealthValue;
            float stamina = _stamina != null ? _stamina.CurrentStamina : 0f;
            float maxStamina = _stamina != null ? _stamina.MaxStamina : 0f;
            SetRow(0, "{0:0} / {1:0}", hp, maxHp);
            SetRow(1, "{0:0} / {1:0}", stamina, maxStamina);
            SetRow(2, "{0:0}", _stats != null ? _stats.CurrentArmor : 0f);
            SetRow(3, "{0:0}%", (_stats != null ? _stats.CurrentMoveSpeedMultiplier : 1f) * 100f);
            SetRow(4, "Đỏ {0}   Xanh {1}", _stats != null ? _stats.CurrentRedCrystals : 0, _stats != null ? _stats.CurrentGreenCrystals : 0);
            if (_levelText != null && string.IsNullOrEmpty(_levelText.text)) _levelText.text = "Chiến binh";
        }

        private void SetRow(int index, string format, float first, float second = 0f)
        {
            if (_characterRows == null || index >= _characterRows.Length || _characterRows[index].valueText == null) return;
            _characterRows[index].valueText.SetText(format, first, second);
        }

        private void SetRow(int index, string format, int first, int second)
        {
            if (_characterRows == null || index >= _characterRows.Length || _characterRows[index].valueText == null) return;
            _characterRows[index].valueText.SetText(format, first, second);
        }

        /// <summary>Đọc roster NGO; chế độ offline hiển thị trạng thái chơi đơn.</summary>
        private void RefreshSquad()
        {
            int shown = 0;
            var manager = NetworkManager.Singleton;
            if (manager != null && manager.IsListening && manager.SpawnManager != null)
            {
                foreach (var entry in manager.SpawnManager.SpawnedObjects)
                {
                    if (shown >= _teammateCards.Length) break;
                    var networkObject = entry.Value;
                    var teammate = networkObject != null ? networkObject.GetComponent<Health>() : null;
                    if (teammate == null || teammate == _health || !teammate.CompareTag("Player")) continue;
                    UpdateTeammate(_teammateCards[shown++], teammate);
                }
            }

            for (int i = shown; i < _teammateCards.Length; i++)
            {
                var card = _teammateCards[i];
                if (card.group != null) card.group.alpha = .55f;
                if (card.avatarImage != null) card.avatarImage.enabled = false;
                if (card.nameText != null) card.nameText.gameObject.SetActive(false);
                if (card.hpArmorText != null) card.hpArmorText.SetText("");
                if (card.hpArmorText != null) card.hpArmorText.gameObject.SetActive(false);
                if (card.statusText != null) { card.statusText.SetText(""); card.statusText.gameObject.SetActive(false); }
                if (card.hpFillImage != null) { card.hpFillImage.fillAmount = 0f; card.hpFillImage.enabled = false; }
                if (card.emptyText != null) { card.emptyText.SetText("Trống"); card.emptyText.gameObject.SetActive(true); }
            }

            if (_soloNoticeText != null) _soloNoticeText.gameObject.SetActive(false);
        }

        private static void UpdateTeammate(TeammateCardRefs card, Health teammate)
        {
            if (card.group != null) card.group.alpha = 1f;
            if (card.avatarImage != null) card.avatarImage.enabled = card.avatarImage.sprite != null;
            if (card.nameText != null) card.nameText.gameObject.SetActive(true);
            if (card.hpArmorText != null) card.hpArmorText.gameObject.SetActive(true);
            if (card.statusText != null) card.statusText.gameObject.SetActive(true);
            if (card.hpFillImage != null) card.hpFillImage.enabled = true;
            if (card.emptyText != null) card.emptyText.gameObject.SetActive(false);
            if (card.nameText != null && card.nameText.text != teammate.name) card.nameText.text = teammate.name;
            var stats = teammate.GetComponent<PlayerStats>();
            if (card.hpArmorText != null) card.hpArmorText.SetText("{0:0}/{1:0}   Giáp {2:0}", teammate.CurrentHealthValue, teammate.MaxHealthValue, stats != null ? stats.CurrentArmor : 0f);
            string state = teammate.IsDeadValue ? "Tử trận" : teammate.IsDownedValue ? "Gục" : "● Sống";
            if (card.statusText != null && card.statusText.text != state) card.statusText.text = state;
            if (card.statusText != null) card.statusText.color = state == "Sống" ? new Color32(74, 222, 128, 255) : new Color32(248, 113, 113, 255);
            if (card.hpFillImage != null) card.hpFillImage.fillAmount = teammate.MaxHealthValue > 0f ? teammate.CurrentHealthValue / teammate.MaxHealthValue : 0f;
        }

        /// <summary>Hiển thị số liệu slot đang xem, gồm chỉ số nâng cấp runtime.</summary>
        private void RefreshWeapon()
        {
            if (_weaponSlots == null || _weaponSlots.Length < 2) return;
            for (int i = 0; i < 2; i++)
            {
                if (_weaponSlots[i].highlightOutline != null) _weaponSlots[i].highlightOutline.enabled = i == _inspectSlot;
                if (_weaponSlots[i].slotFrameImage != null) _weaponSlots[i].slotFrameImage.color = i == _inspectSlot ? Color.white : new Color(.72f, .72f, .72f, 1f);
                var slotData = _weapons != null && i < _weapons.AvailableWeapons.Count ? _weapons.AvailableWeapons[i] : null;
                if (_weaponSlots[i].shortNameText != null)
                {
                    string slotName = GetEnglishWeaponName(slotData);
                    if (_weaponSlots[i].shortNameText.text != slotName) _weaponSlots[i].shortNameText.text = slotName;
                }
                // Ô icon được giữ trống theo yêu cầu.
                if (_weaponSlots[i].weaponIconImage != null) _weaponSlots[i].weaponIconImage.enabled = false;
            }

            var data = _weapons != null && _inspectSlot < _weapons.AvailableWeapons.Count ? _weapons.AvailableWeapons[_inspectSlot] : null;
            var runtime = _weapons != null && _inspectSlot < _weapons.RuntimeWeapons.Count ? _weapons.RuntimeWeapons[_inspectSlot] : null;
            if (runtime != null) data = runtime.BaseData;
            if (data == null)
            {
                if (_weaponNameText != null) _weaponNameText.SetText("Chưa trang bị");
                for (int i = 0; i < _weaponStatValues.Length; i++) if (_weaponStatValues[i] != null) _weaponStatValues[i].SetText("—");
                return;
            }

            string englishName = GetEnglishWeaponName(data);
            if (_weaponNameText != null && _weaponNameText.text != englishName) _weaponNameText.text = englishName;
            float damage = data.BaseDamage, aps = data.AttackRateAPS;
            float crit = WeaponController.BaseCritChance;
            float critDamage = WeaponController.BaseCritDamageMultiplier;
            if (runtime != null && _weapons != null)
                runtime.EvaluateFinalStats(_weapons.GlobalDamageMultiplier, _weapons.GlobalAttackSpeedMultiplier,
                    _weapons.GlobalArmorPenetration, _weapons.GlobalCritChanceBonus, _weapons.GlobalCritMultiplierBonus,
                    _weapons.GlobalModifiers, out damage, out aps, out _, out crit, out critDamage);
            else if (_weapons != null)
            {
                damage *= _weapons.GlobalDamageMultiplier;
                aps *= _weapons.GlobalAttackSpeedMultiplier;
                crit = _weapons.FinalCritChance;
                critDamage = _weapons.FinalCritDamageMultiplier;
            }
            SetWeaponStat(0, damage, data.BaseDamage);
            SetWeaponStat(1, aps, data.AttackRateAPS);
            SetWeaponStat(2, _weapons != null ? _weapons.GetEffectiveMagSize(data) : data.MagSize, data.MagSize);
            float reload = _weapons != null ? data.ReloadTime / Mathf.Max(.01f, _weapons.GlobalReloadSpeedMultiplier) : data.ReloadTime;
            SetWeaponStat(3, reload, data.ReloadTime);
            SetWeaponStat(4, crit * 100f, WeaponController.BaseCritChance * 100f);
            SetWeaponStat(5, critDamage * 100f, WeaponController.BaseCritDamageMultiplier * 100f);
        }

        private static string GetEnglishWeaponName(WeaponData data)
        {
            if (data == null) return string.Empty;

            string rawName = data.WeaponName;
            if (!string.IsNullOrWhiteSpace(rawName))
            {
                // Tách phần tên tiếng Anh trong ngoặc (vd: "Súng lục (Pistol)" -> "Pistol")
                int openParen = rawName.IndexOf('(');
                int closeParen = openParen >= 0 ? rawName.IndexOf(')', openParen + 1) : -1;
                if (openParen >= 0 && closeParen > openParen + 1)
                {
                    return rawName.Substring(openParen + 1, closeParen - openParen - 1).Trim();
                }

                return rawName.Trim();
            }

            return !string.IsNullOrWhiteSpace(data.WeaponId) ? data.WeaponId.Trim() : string.Empty;
        }

        private void SetWeaponStat(int index, float total, float baseValue)
        {
            if (_weaponStatValues == null || index >= _weaponStatValues.Length || _weaponStatValues[index] == null) return;

            bool isWhole = Mathf.Abs(total - Mathf.Round(total)) < 0.05f && Mathf.Abs(baseValue - Mathf.Round(baseValue)) < 0.05f;
            if (Mathf.Abs(total - baseValue) > .01f)
            {
                string fmt = isWhole
                    ? "{0:0} (<color=#4ADE80>{1:0} + {2:0}</color>)"
                    : "{0:1} (<color=#4ADE80>{1:1} + {2:1}</color>)";
                _weaponStatValues[index].SetText(fmt, total, baseValue, total - baseValue);
            }
            else
            {
                _weaponStatValues[index].SetText(isWhole ? "{0:0}" : "{0:1}", total);
            }
        }

        public void InspectWeaponSlot1() { _inspectSlot = 0; RefreshWeapon(); }
        public void InspectWeaponSlot2() { _inspectSlot = 1; RefreshWeapon(); }
    }
}
