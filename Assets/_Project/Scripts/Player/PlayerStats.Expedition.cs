using System;
using System.Collections.Generic;
using Hellfire.Combat;
using Hellfire.Networking;
using Hellfire.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Supply = ExcavationGame.Combat.ExcavationShop;

namespace Hellfire.Player
{
    public partial class PlayerStats
    {
        private enum Upgrade : byte { Health, Armor, Speed, Damage, FireRate, Reload, Accuracy, Magazine, Recoil, Penetration, CritChance, CritDamage }
        private readonly struct Card
        {
            internal readonly Upgrade Kind;
            internal readonly string Name;
            internal readonly float Value;
            internal readonly bool Percent;

            internal Card(Upgrade kind, string name, float value, bool percent = false)
            {
                Kind = kind;
                Name = name;
                Value = value;
                Percent = percent;
            }
        }
        private static readonly Card[] Altar =
        {
            new(Upgrade.Health, "Undying Vitality", 30f), new(Upgrade.Armor, "Black Iron", 15f),
            new(Upgrade.Health, "Blood Essence", 40f), new(Upgrade.Armor, "Iron Ward", 20f),
            new(Upgrade.Speed, "Ghost Step", .12f, true)
        };
        private static readonly Card[] Workbench =
        {
            new(Upgrade.Damage, "Fury", .20f, true), new(Upgrade.FireRate, "Rapid Fire", .15f, true),
            new(Upgrade.Reload, "Quick Reload", .25f, true), new(Upgrade.Accuracy, "Precision", .20f, true),
            new(Upgrade.Magazine, "Extended Magazine", .25f, true), new(Upgrade.Recoil, "Stable Grip", .25f, true),
            new(Upgrade.Penetration, "Armor Piercing", 15f), new(Upgrade.CritDamage, "Deathblow", .30f, true),
            new(Upgrade.CritChance, "Keen Eye", .50f, true)
        };
        private static readonly string[] SupplyNames = { "Field Kit", "Armor Plate", "Damage", "Reload Speed", "Fire Rate", "Maximum Health" };
        public readonly NetworkVariable<int> RedCrystals = new(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<int> GreenCrystals = new(0, NetworkVariableReadPermission.Owner);
        private readonly NetworkVariable<int> _supplyKits = new(0, NetworkVariableReadPermission.Owner);
        private readonly NetworkVariable<int> _supplyArmor = new(0, NetworkVariableReadPermission.Owner);
        private readonly int[] _supplyLevels = new int[6];
        private readonly bool[] _bountyClaimed = new bool[3];
        private readonly int[] _seeds = new int[3];
        private GameObject _facility;
        private int _openedStation;
        private int _openFrame;

        public static bool IsFacilityOpen { get; private set; }
        private bool CanTrade => IsSpawned && GameManager.Instance is { } game && game.CanPlayerMove() &&
            TryGetComponent<Health>(out var life) && !life.IsDead.Value && !life.IsDowned.Value;

        private void OnRedCrystalChanged(int previous, int value) => CrystalToast(previous, value, "RED");
        private void OnGreenCrystalChanged(int previous, int value) => CrystalToast(previous, value, "GREEN");

        private void CrystalToast(int previous, int value, string color)
        {
            if (IsOwner && value > previous && TryGetComponent<PlayerMovement>(out var player) && player == PlayerMovement.LocalInstance)
                FindAnyObjectByType<GameplayHUD>()?.ShowBuffToast($"+{value - previous} {color} CRYSTALS");
        }

        public static void GrantCitadelCrystals(int red, int green)
        {
            var game = GameManager.Instance;
            if (!game || !game.IsServer || game.SelectedMap.Value != ExpeditionMap.Citadel) return;
            foreach (var id in PlayerIdentity.All)
            {
                if (!id || !id.IsSpawned || !id.TryGetComponent<PlayerStats>(out var stats) || !stats.CanTrade) continue;
                stats.RedCrystals.Value += red;
                stats.GreenCrystals.Value += green;
            }
        }

        internal int NearbyFacility()
        {
            if (!CanTrade) return 0;
            string scene = SceneManager.GetActiveScene().name;
            if (scene == GameManager.MineScene && Supply.MineStation(transform.position, GameManager.Instance.MineGates.Value) > 0)
                return 3;
            if (scene != GameManager.CitadelScene) return 0;

            for (int station = 1; station <= 2; station++)
            {
                string stageName = station == 1 ? "Stage_03_StatsAltarHub" : "Stage_05_WeaponWorkbenchHub";
                var stage = GameObject.Find(stageName);
                if (!stage) continue;
                var point = stage.transform.Find("FacilityPoint");
                if (point && (point.position - transform.position).sqrMagnitude <= 9f) return station;
            }
            return 0;
        }

        private void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            var keys = Keyboard.current;
            if (_facility)
            {
                if (!CanTrade || (_openedStation > 0 && NearbyFacility() != _openedStation) ||
                    (Time.frameCount != _openFrame && (keys?.escapeKey.wasPressedThisFrame == true ||
                        (_openedStation == 0 && (keys?.bKey.wasPressedThisFrame == true || keys?.tabKey.wasPressedThisFrame == true)))))
                    CloseFacility();
                return;
            }
            if (!CanTrade || keys == null || GameplayHUD.BlocksGameplayInput || ExpeditionStory.IsOpen) return;
            if (keys.hKey.wasPressedThisFrame && SceneManager.GetActiveScene().name == GameManager.MineScene) UseKitServerRpc();
            if ((keys.bKey.wasPressedThisFrame || keys.tabKey.wasPressedThisFrame) && SceneManager.GetActiveScene().name == GameManager.CitadelScene)
                ShowStatus();
            if (keys.eKey.wasPressedThisFrame && NearbyFacility() is int station && station > 0)
                OpenFacilityServerRpc(station);
        }

        [ServerRpc]
        private void OpenFacilityServerRpc(int station, ServerRpcParams payload = default)
        {
            if (station < 1 || station > 3 || NearbyFacility() != station) return;
            if (station < 3 && !_bountyClaimed[station])
            {
                _bountyClaimed[station] = true;
                Currency(station).Value += 2;
            }
            RefreshFacility(station, false, payload.Receive.SenderClientId);
        }

        private NetworkVariable<int> Currency(int station) => station == 1 ? RedCrystals : GreenCrystals;

        private Card[] Roll(int station, int seed)
        {
            var rng = new System.Random(seed);
            var source = station == 1 ? Altar : Workbench;
            var pool = new List<Card>(source);
            if (CurrentMoveSpeedMultiplier >= MaxSpeedMultiplierCap)
                pool.RemoveAll(card => card.Kind == Upgrade.Speed);
            if (GetComponent<WeaponController>().GlobalCritChanceBonusNet.Value >= 1f)
                pool.RemoveAll(card => card.Kind == Upgrade.CritChance);
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            var picks = new Card[3];
            for (int i = 0; i < picks.Length; i++)
            {
                int roll = rng.Next(100);
                int stars = roll >= 90 ? 3 : roll >= 60 ? 2 : 1;
                var card = pool[i];
                picks[i] = new Card(card.Kind, card.Name + (stars == 3 ? " III" : stars == 2 ? " II" : " I"),
                    card.Value * (1f + .5f * (stars - 1)), card.Percent);
            }
            return picks;
        }

        private void RefreshFacility(int station, bool reroll, ulong player)
        {
            if (station < 3 && (_seeds[station] == 0 || reroll))
                _seeds[station] = UnityEngine.Random.Range(1, int.MaxValue);
            var target = new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { player } } };
            int balance = station == 3 ? GetComponent<PlayerWallet>().Souls.Value : Currency(station).Value;
            if (station == 3)
            {
                var labels = new string[SupplyNames.Length];
                for (int i = 0; i < labels.Length; i++) labels[i] = $"{SupplyNames[i]}  /  {Supply.Price(i, _supplyLevels)}";
                ShowFacilityClientRpc(station, balance, string.Join("\n", labels), target);
            }
            else
            {
                var cards = Roll(station, _seeds[station]);
                var labels = new string[cards.Length];
                for (int i = 0; i < labels.Length; i++)
                    labels[i] = cards[i].Percent ? $"{cards[i].Name}  /  +{cards[i].Value:P0}" : $"{cards[i].Name}  /  +{cards[i].Value:0}";
                ShowFacilityClientRpc(station, balance, string.Join("\n", labels), target);
            }
        }

        [ServerRpc]
        private void ChooseUpgradeServerRpc(int station, int choice, ServerRpcParams payload = default)
        {
            if (station < 1 || station > 3 || NearbyFacility() != station) return;
            ulong player = payload.Receive.SenderClientId;
            if (station == 3)
            {
                if (choice >= 0 && choice < _supplyLevels.Length) PurchaseSupply(choice);
                RefreshFacility(station, false, player);
                return;
            }

            int cost = choice == -1 ? 1 : 2;
            var balance = Currency(station);
            if ((_seeds[station] != 0 && choice >= -1 && choice < 3) && balance.Value >= cost)
            {
                if (choice >= 0) ApplyCard(Roll(station, _seeds[station])[choice]);
                balance.Value -= cost;
                RefreshFacility(station, true, player);
            }
            else RefreshFacility(station, false, player);
        }

        private void ApplyCard(Card card)
        {
            var weapon = GetComponent<WeaponController>();
            switch (card.Kind)
            {
                case Upgrade.Health: BonusMaxHealth.Value += card.Value; GetComponent<Health>().IncreaseMaxHealthServer(card.Value); break;
                case Upgrade.Armor: Armor.Value += card.Value; break;
                case Upgrade.Speed: MoveSpeedMultiplier.Value = Mathf.Min(MaxSpeedMultiplierCap, MoveSpeedMultiplier.Value + card.Value); break;
                case Upgrade.Damage: weapon.ApplyGlobalWeaponUpgradeServer(card.Value, 0f, 0f, 0f, 0f); break;
                case Upgrade.FireRate: weapon.ApplyGlobalWeaponUpgradeServer(0f, card.Value, 0f, 0f, 0f); break;
                case Upgrade.Penetration: weapon.ApplyGlobalWeaponUpgradeServer(0f, 0f, card.Value, 0f, 0f); break;
                case Upgrade.CritChance: weapon.ApplyGlobalWeaponUpgradeServer(0f, 0f, 0f, card.Value, 0f); break;
                case Upgrade.CritDamage: weapon.ApplyGlobalWeaponUpgradeServer(0f, 0f, 0f, 0f, card.Value); break;
                case Upgrade.Reload: weapon.ReloadSpeedBonus.Value += card.Value; break;
                case Upgrade.Accuracy: weapon.AccuracyBonus.Value += card.Value; break;
                case Upgrade.Magazine: weapon.MagazineBonus.Value += card.Value; break;
                case Upgrade.Recoil: weapon.RecoilBonus.Value += card.Value; break;
            }
        }

        public int AbsorbSupplyDamage(int amount)
        {
            if (!IsServer || SceneManager.GetActiveScene().name != GameManager.MineScene) return amount;
            int absorbed = Mathf.Min(_supplyArmor.Value, amount);
            _supplyArmor.Value -= absorbed;
            return amount - absorbed;
        }

        private void PurchaseSupply(int item)
        {
            if (Supply.Full(item, _supplyKits.Value, _supplyArmor.Value, _supplyLevels) ||
                !GetComponent<PlayerWallet>().TrySpendSouls(Supply.Price(item, _supplyLevels))) return;
            var weapon = GetComponent<WeaponController>();
            switch (item)
            {
                case 0: _supplyKits.Value++; break;
                case 1: _supplyArmor.Value = Mathf.Min(80, _supplyArmor.Value + 40); break;
                case 2: weapon.ApplyGlobalWeaponUpgradeServer(.20f, 0f, 0f, 0f, 0f); break;
                case 3: weapon.ReloadSpeedBonus.Value += .20f; break;
                case 4: weapon.ApplyGlobalWeaponUpgradeServer(0f, .15f, 0f, 0f, 0f); break;
                case 5: GetComponent<Health>().IncreaseMaxHealthAndHeal(25f); break;
            }
            if (item >= 2) _supplyLevels[item]++;
        }

        [ServerRpc]
        private void UseKitServerRpc()
        {
            var health = GetComponent<Health>();
            if (!CanTrade || SceneManager.GetActiveScene().name != GameManager.MineScene ||
                _supplyKits.Value == 0 || health.CurrentHealth.Value >= health.MaxHealth) return;
            _supplyKits.Value--;
            health.Heal(45f);
        }

        [ClientRpc]
        private void ShowFacilityClientRpc(int station, int balance, string choices, ClientRpcParams _ = default)
        {
            if (!IsOwner || !CanTrade || !GameplayHUD.InteractionCanvas) return;
            if (!_facility && GameplayHUD.BlocksGameplayInput) return;
            string title = station == 1 ? "STATS ALTAR" : station == 2 ? "WEAPON WORKBENCH" : "SUPPLY STATION";
            var view = OpenPanel(title, station);
            string funds = station == 1 ? "RED CRYSTALS" : station == 2 ? "GREEN CRYSTALS" : "SOULS";
            InfernalTheme.Label(view, "Currency", $"{funds}  {balance}" + (station == 3 ? $"    ·    KITS {_supplyKits.Value}    ·    ARMOR {_supplyArmor.Value}" : "    ·    UPGRADE 2    ·    REROLL 1"), 0, 211, 820, 39, 22);
            var labels = choices.Split('\n');
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                var button = InfernalTheme.ActionButton(view, "Upgrade" + i, labels[i], 0, 148 - i * 63, 630, 54);
                button.onClick.AddListener(() => ChooseUpgradeServerRpc(station, index));
            }
            if (station < 3)
                InfernalTheme.ActionButton(view, "Reroll", "REROLL  /  1", 0, -113, 318, 54).onClick.AddListener(() => ChooseUpgradeServerRpc(station, -1));
        }

        private void ShowStatus()
        {
            if (!GameplayHUD.InteractionCanvas) return;
            var gun = GetComponent<WeaponController>();
            var life = GetComponent<Health>();
            var view = OpenPanel("PLAYER STATUS", 0);
            string text = $"HEALTH {life.CurrentHealth.Value:0} / {life.MaxHealth:0}\nARMOR {Armor.Value:0}    ·    SPEED {MoveSpeedMultiplier.Value:P0}\nRED CRYSTALS {RedCrystals.Value}    ·    GREEN CRYSTALS {GreenCrystals.Value}\n";
            if (gun.CurrentWeaponData is { } data)
            {
                text += $"\n{data.WeaponName}\nCRIT CHANCE {Mathf.Clamp01(data.CritChance + gun.GlobalCritChanceBonusNet.Value):P0}\n" +
                    $"CRIT DAMAGE {data.CritDamageMultiplier + gun.GlobalCritMultiplierBonusNet.Value:0.00}x\nAMMO {gun.CurrentAmmo} / {gun.CurrentMagSize}";
            }
            InfernalTheme.Label(view, "PlayerStats", text, 0, 35, 740, 355, 27);
        }

        private Transform OpenPanel(string title, int station)
        {
            if (_facility)
            {
                _facility.SetActive(false);
                Destroy(_facility);
            }
            var view = InfernalTheme.Modal(GameplayHUD.InteractionCanvas.transform, "ExpeditionFacility", 950, 650);
            _facility = view.gameObject;
            _openedStation = station;
            _openFrame = Time.frameCount;
            IsFacilityOpen = true;
            InfernalTheme.Label(view, "FacilityTitle", title, 0, 272, 860, 60, 42);
            var close = InfernalTheme.ActionButton(view, "FacilityBack", "BACK", 0, -271, 280, 53);
            close.onClick.AddListener(CloseFacility);
            InfernalTheme.Focus(close);
            GameplayHUD.RefreshOverlayCursor();
            return view;
        }

        private void CloseFacility()
        {
            if (!_facility) return;
            _facility.SetActive(false);
            Destroy(_facility);
            _facility = null;
            IsFacilityOpen = false;
            GameplayHUD.RefreshOverlayCursor();
        }
    }
}
