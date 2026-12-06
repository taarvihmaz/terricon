using UnityEngine;

namespace WinterCourtCombat
{
    [CreateAssetMenu(fileName = "EnemySettings", menuName = "WinterCourt/Enemy Settings")]
    public sealed class EnemySettings : ScriptableObject
    {
        [Min(1f)] public float maxHealth = 60f;
        [Min(0f)] public float moveSpeed = 1.5f;
        [Min(0.1f)] public float detectionRadius = 8f;
        [Min(0.1f)] public float attackRange = 1.32f;
        [Min(0f)] public float damage = 10f;
        [Min(0.1f)] public float attackInterval = 1.5f;
        [Min(0f)] public float recoveryDuration = 0.30f;
        [Range(0f, 1f)] public float knockbackResistance = 0.25f;
        [Min(0f)] public float hitReactionInterval = 0.65f;
        public bool interruptAttackOnHit;
        public bool startsInactive = true;

        [Header("Hand-thrown snowballs")]
        public SnowballProjectile thrownSnowball;
        public SnowballSettings throwSettings;
        [Min(0f)] public float thrownDamage = 9f;
    }
}
