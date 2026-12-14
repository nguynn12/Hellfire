using ExcavationGame.Combat;
using UnityEngine;
using UnityEngine.AI;

namespace ExcavationGame.AI
{
    // Visual-only companion. Existing server AI and damage logic remain unchanged.
    public sealed class ZombieShowcaseFeedback : MonoBehaviour
    {
        public bool Ranged;
        public float AttackInterval = 1.2f;
        [SerializeField, Min(0)] private float deathGroundLift;
        private float appliedDeathLift;
        public int HitsReceived { get; private set; }
        public bool DeathObserved { get; private set; }
        private Health health;
        private Animator animator;
        private EnemyStateMachine ai;
        private NavMeshAgent agent;
        private float nextAttack;
        private void Awake()
        {
            health = GetComponent<Health>(); animator = GetComponentInChildren<Animator>();
            ai = GetComponent<EnemyStateMachine>(); agent = GetComponent<NavMeshAgent>();
        }
        private void OnEnable() { health.OnDamageTaken += Hit; health.OnDied += Die; }
        private void OnDisable() { health.OnDamageTaken -= Hit; health.OnDied -= Die; }
        private void Update()
        {
            if (DeathObserved || animator == null) return;
            animator.SetFloat("Speed", agent != null && agent.enabled && agent.isOnNavMesh ? agent.velocity.magnitude : 0);
            if (!Ranged && ai != null && ai.enabled && ai.CurrentState == EnemyState.Attack && Time.time >= nextAttack)
            {
                animator.SetTrigger("Attack"); nextAttack = Time.time + AttackInterval;
            }
        }
        private void LateUpdate()
        {
            if (!DeathObserved || animator == null || deathGroundLift <= 0 ||
                appliedDeathLift >= deathGroundLift) return;

            var state = animator.GetCurrentAnimatorStateInfo(0);
            if (!state.IsName("Death")) return;

            // Retargeted bodies have different thickness. Offset only the visual
            // during contact so the animated fall and networked root stay intact.
            float contact = Mathf.InverseLerp(.27f, .63f, state.normalizedTime);
            float lift = Mathf.SmoothStep(0, deathGroundLift, contact);
            animator.transform.position += Vector3.up * (lift - appliedDeathLift);
            appliedDeathLift = lift;
        }

        private void Hit(float damage, HitboxType hitbox, ulong attacker)
        {
            HitsReceived++;
            if (!DeathObserved && animator != null) animator.SetTrigger("Hit");
        }
        private void Die(ulong attacker)
        {
            DeathObserved = true;
            if (animator != null) { animator.ResetTrigger("Hit"); animator.SetTrigger("Die"); }
        }
    }
}
