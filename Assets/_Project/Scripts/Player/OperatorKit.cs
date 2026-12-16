using Hellfire.Combat;
using Hellfire.Networking;
using UnityEngine;
using Unity.Netcode;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

namespace Hellfire.Player
{
    internal sealed class OperatorKit
    {
        internal readonly string Name, Role, Skill, Description;
        internal readonly int Hp, Armor, Duration, Cooldown;
        internal readonly float Pace;
        internal readonly WeaponData Primary, Secondary;
        internal readonly string Avatar;
        internal readonly Color Accent;

        OperatorKit(string key, string avatar, string name, string role, string skill, string description,
            int hp, int armor, float pace, int duration, int cooldown, Color accent)
        {
            Name=name; Role=role; Skill=skill; Description=description;
            Hp=hp; Armor=armor; Pace=pace; Duration=duration; Cooldown=cooldown; Accent=accent;
            Avatar=avatar;
            Primary=Resources.Load<WeaponData>("OperatorKits/"+key+"1");
            Secondary=Resources.Load<WeaponData>("OperatorKits/"+key+"2");
        }

        static readonly OperatorKit[] Kits = {
            new("Winter","RedArmor","Winter Soldier","ASSAULT","Fury","+40% damage for 8 seconds.",110,15,1f,8,30,new Color(1,.39f,.25f)),
            new("Tactical","MineSoldier","Tactical","SUPPORT","Field aid","Restore 35 HP to yourself and allies within 8 m.",100,25,1.12f,2,25,new Color(.42f,.9f,.68f)),
            new("Swat","Swat","S.W.A.T.","VANGUARD","Bulwark","Take 60% less damage for 10 seconds.",150,50,.89f,10,35,new Color(.43f,.77f,1))
        };
        // Feature branches may install any subset of the three kits.
        internal static bool Installed(PlayerIdentity.Operator id)
        {
            var kit = For(id);
            return kit.Primary && kit.Secondary && Resources.Load<GameObject>(kit.Avatar);
        }
        internal static PlayerIdentity.Operator Default => Installed(PlayerIdentity.Operator.RedArmor)
            ? PlayerIdentity.Operator.RedArmor : Installed(PlayerIdentity.Operator.Tactical)
            ? PlayerIdentity.Operator.Tactical : PlayerIdentity.Operator.Swat;
        internal static OperatorKit For(PlayerIdentity.Operator op) => Kits[(int)op];
    }

    public partial class PlayerIdentity
    {
        readonly NetworkVariable<double> skillReadyAt = new();
        Scene kitScene;
        Health kitHealth;
        WeaponController kitController;
        UI.AbilityIndicator indicator;
        internal OperatorKit Kit => OperatorKit.For(SelectedOperator.Value);
        internal float Remaining => (float)System.Math.Max(0,skillReadyAt.Value-NetworkManager.ServerTime.Time);
        internal bool SkillActive => kitScene.IsValid() && IsSpawned && Remaining > Kit.Cooldown-Kit.Duration;
        internal bool Shielded => SelectedOperator.Value == Operator.Swat && SkillActive;
        internal bool Enraged => SelectedOperator.Value == Operator.RedArmor && SkillActive;

        bool Playing => GameManager.Instance && (GameManager.Instance.CurrentState.Value == GameState.Playing || GameManager.Instance.CurrentState.Value == GameState.BossFight);
        void Update()
        {
            if (!IsSpawned) return;
            var scene=SceneManager.GetActiveScene();
            if (Expedition.Stage!=0 || (scene.name!=Expedition.CoopMine && scene.name!=Expedition.Lava))
            {
                if (indicator) Destroy(indicator.gameObject);
                kitScene=default;
                return;
            }
            if (!Playing) return;
            if (kitScene!=scene)
            {
                kitHealth=GetComponent<Health>();
                kitController=GetComponent<WeaponController>();
                var stats=GetComponent<PlayerStats>();
                if (!kitController || !kitHealth || !stats || !kitController.IsSpawned || !stats.IsSpawned || !kitHealth.IsSpawned) return;
                kitScene=scene;
                kitController.ApplyKit(this);
                if (IsServer)
                {
                    skillReadyAt.Value=0;
                    kitHealth.SetMaxHealth(Kit.Hp);
                    stats.Armor.Value=Kit.Armor;
                    stats.MoveSpeedMultiplier.Value=Kit.Pace;
                }
                if (IsOwner) indicator=UI.AbilityIndicator.Create(this);
            }
            if (IsOwner && Keyboard.current!=null && Keyboard.current.qKey.wasPressedThisFrame &&
                Remaining<=0 && !kitController.SkillBlocked && Time.timeScale>0) UseSkillServerRpc();
        }

        [ServerRpc]
        void UseSkillServerRpc()
        {
            if (!Playing || kitScene!=SceneManager.GetActiveScene() || Remaining>0 ||
                !kitHealth || kitHealth.IsDownedValue || kitHealth.IsDeadValue) return;
            skillReadyAt.Value=NetworkManager.ServerTime.Time+Kit.Cooldown;
            if (SelectedOperator.Value!=Operator.Tactical) return;
            foreach (var ally in All)
            {
                if (!ally || !ally.IsSpawned || (ally.transform.position-transform.position).sqrMagnitude>64f) continue;
                if (ally.TryGetComponent<Health>(out var hp) && !hp.IsDeadValue && !hp.IsDownedValue) hp.Heal(35);
            }
        }
    }
}

namespace Hellfire.Combat
{
    public partial class WeaponController
    {
        Player.PlayerIdentity operatorOwner;
        float OperatorPower => operatorOwner && operatorOwner.Enraged ? 1.4f : 1f;
        internal bool SkillBlocked => IsAttackInputBlocked();
        internal static void AlignOperatorModel(GameObject instance, string id)
        {
            if ((id=="shotgun" || id=="smg") && instance.transform.Find("Model_Mesh") is Transform model)
                model.localRotation=Quaternion.Euler(0,id=="smg"?90:0,0);
        }

        internal void ApplyKit(Player.PlayerIdentity owner)
        {
            operatorOwner=owner;
            _availableWeapons.Clear();
            _runtimeWeapons.Clear();
            foreach (var data in new[]{owner.Kit.Primary,owner.Kit.Secondary})
            {
                _availableWeapons.Add(data);
                _runtimeWeapons.Add(new RuntimeWeapon(data){CurrentAmmo=data.MagSize,ReserveAmmo=data.MaxReserveAmmo});
            }
            _currentWeaponIndex=0;
            _currentWeapon=_availableWeapons[0];
            _currentAmmo=_currentWeapon.MagSize;
            _isReloading=false;
            if (IsOwner)
            {
                UpdateWeaponVisuals(0);
                NotifyWeaponUI();
                OnWeaponSelectionChanged?.Invoke();
            }
            else UpdateWorldModelVisuals(_currentWeapon);
        }
    }
}


