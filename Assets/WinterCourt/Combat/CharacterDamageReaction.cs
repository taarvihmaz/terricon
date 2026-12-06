using UnityEngine;
using WinterCourtAnimation;

namespace WinterCourtCombat
{
    [DisallowMultipleComponent, RequireComponent(typeof(Health))]
    public sealed class CharacterDamageReaction : MonoBehaviour
    {
        [SerializeField, Tooltip("Combat hitbox to disable on death. Leave unassigned to retain world collisions.")]
        Collider2D hitCollider = null;

        Health health;
        DirectionalActor actor;
        OrbiAnimationDriver playerDriver;
        OrbiWalker playerInput;

        void Awake()
        {
            health = GetComponent<Health>();
            actor = GetComponentInChildren<DirectionalActor>(true);
            playerDriver = GetComponentInChildren<OrbiAnimationDriver>(true);
            playerInput = GetComponentInChildren<OrbiWalker>(true);
        }

        void OnEnable()
        {
            health.Damaged += HandleDamage;
            health.Died += HandleDeath;
            if (playerDriver == null && actor != null)
                actor.ActionFinished += HandleEnemyActionFinished;
        }

        void OnDisable()
        {
            health.Damaged -= HandleDamage;
            health.Died -= HandleDeath;
            if (playerDriver == null && actor != null)
                actor.ActionFinished -= HandleEnemyActionFinished;
        }

        void HandleDamage(Health damagedHealth)
        {
            if (playerDriver != null)
                CombatEvents.DamagedPlayer(damagedHealth);

            if (damagedHealth.IsDead)
                return;

            if (playerDriver != null)
                playerDriver.Perform("Hit");
            else if (actor != null)
                actor.RestartAction("Hit");
        }

        void HandleDeath(Health _)
        {
            if (playerDriver != null)
            {
                playerDriver.Perform("Death");
                CombatEvents.KilledPlayer(health);
            }
            else if (actor != null)
                actor.RestartAction("Death");

            if (playerInput != null)
                playerInput.enabled = false;
            if (hitCollider != null)
                hitCollider.enabled = false;
        }

        void HandleEnemyActionFinished(string action)
        {
            if (action == "Hit" && !health.IsDead)
                actor.PlayAction("Idle");
        }
    }
}
