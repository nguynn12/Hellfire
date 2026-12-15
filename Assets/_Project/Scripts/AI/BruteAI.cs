// Script: BruteAI.cs
// Mục đích: Quỷ khổng lồ (Brute) - Tank cận chiến 120 HP, đòn đánh 25 DMG gây choáng ngắn (Mục 5.1 & 6.2 đặc tả kỹ thuật).
// Môi trường thực thi: CHỈ TRÊN SERVER.

using Hellfire.Combat;
using UnityEngine;

namespace Hellfire.AI
{
    [DisallowMultipleComponent]
    public class BruteAI : EnemyStateMachine
    {
        [Header("Brute Settings (Mục 6.2: 120 HP, 25 DMG, 2.5 m/s)")]
        [SerializeField] private float _staggerDuration = 0.5f;

        public float StaggerDuration => _staggerDuration;

        protected override void Awake()
        {
            base.Awake();
            _enemyType = EnemyType.Brute;
            _moveSpeed = 2.5f;
            _attackDamage = 25f;
            _attackRange = 2.8f;
            _attackCooldown = 2.0f;
            _detectionRange = 16f;
            _soulsReward = 15;
            _crystalDropChance = 0.45f;
            _crystalDropAmount = 1;
            _crystalRewardSource = Hellfire.Player.CrystalRewardSource.Brute;
        }

        protected override void ApplyMeleeDamage(Health target)
        {
            var payload = new DamagePayload(_attackDamage, 15f, HitboxType.Torso, NetworkObjectId);
            target.TakeDamage(payload);
        }
    }
}
