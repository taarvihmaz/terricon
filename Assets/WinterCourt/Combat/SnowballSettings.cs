using UnityEngine;

namespace WinterCourtCombat
{
    [CreateAssetMenu(fileName = "OrdinarySnowball", menuName = "WinterCourt/Snowball Settings")]
    public sealed class SnowballSettings : ScriptableObject
    {
        [Header("Ordinary Snowball")]
        [Min(0f)] public float damage = 20f;
        [Min(0.01f)] public float flightSpeed = 12f;
        [Min(0.01f)] public float projectileScale = 0.64f;
        [Min(0f)] public float preparationDuration = 0.50f;
        [Min(0f)] public float minimumThrowInterval = 0.18f;
        [Min(0.01f)] public float maximumDistance = 13f;
        [Min(0.01f)] public float maximumLifetime = 1.4f;
        [Min(0.01f)] public float collisionRadius = 0.16f;

        [Header("Held Charge")]
        [Min(0.1f)] public float chargeDuration = 1f;
        [Range(1f, 2.5f)] public float maxChargeMultiplier = 2f;

        [Header("Optional Throw Modifiers")]
        [Min(0f)] public float splashRadius;
        [Range(1, 12)] public int projectileCount = 1;
        [Range(0f, 45f)] public float spreadDegrees = 8f;
        [Min(0)] public int pierceCount;
        [Range(0f, 1f)] public float criticalChance;
        [Min(1f)] public float criticalMultiplier = 1.5f;
        public GameObject additionalImpactPrefab;

        internal float throwRecoverySpeed = 1f;
        internal float splitDamageScale;
        internal float barrageDamageScale;
        internal float slowFraction;
        internal float slowDuration;
        internal float chilledDamageBonus;
        internal float frostRadius;
        internal float blastRadius;
        internal float blastDamageScale;
        internal int arcTargets;
        internal float arcDamageScale;
        internal float pullRadius;
        internal float pullStrength;
        internal WinterCourtRun.RunUpgradeVisuals specialVisuals;
    }
}
