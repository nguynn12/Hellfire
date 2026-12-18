using ExcavationGame.Combat;
using UnityEngine;
using UnityEngine.AI;

namespace ExcavationGame.AI
{
    // Used only by the extra zombie variants with no existing visual bridge.
    [RequireComponent(typeof(Health))]
    public sealed class CodexZombieAnimationBridge : MonoBehaviour
    {
        private Animator animator;
        private Health health;
        private NavMeshAgent agent;
        private EnemyStateMachine ai;
        private EnemyState previousState;
        private bool dead;
        private void Awake()
        {
            animator = GetComponentInChildren<Animator>();
            health = GetComponent<Health>();
            agent = GetComponent<NavMeshAgent>();
            ai = GetComponent<EnemyStateMachine>();
        }
        private void OnEnable() { health.OnDamageTaken += Hit; health.OnDied += Die; }
        private void OnDisable() { health.OnDamageTaken -= Hit; health.OnDied -= Die; }
        private void Update()
        {
            if (dead || animator == null) return;
            animator.SetFloat("Speed", agent != null && agent.enabled && agent.isOnNavMesh ? agent.velocity.magnitude : 0);
            if (ai != null)
            {
                if (ai.CurrentState == EnemyState.Attack && previousState != EnemyState.Attack) animator.SetTrigger("Attack");
                previousState = ai.CurrentState;
            }
        }
        private void Hit(float amount, HitboxType hitbox, ulong attacker) { if (!dead && animator != null) animator.SetTrigger("Hit"); }
        private void Die(ulong attacker) { dead = true; if (animator != null) animator.SetTrigger("Die"); }
    }
}
