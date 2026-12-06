using UnityEngine;

namespace WinterCourtCombat
{
    [CreateAssetMenu(fileName = "KingBossSettings", menuName = "WinterCourt/King Boss Settings")]
    public sealed class KingBossSettings : ScriptableObject
    {
        [Header("Punch")]
        [Min(0f)] public float punchDamage = 20f;
        [Min(0.1f)] public float punchRange = 2.45f;
        [Range(1f, 180f)] public float punchHalfAngle = 50f;
        [Min(0f)] public float punchWindup = 0.24f;

        [Header("Ground slam")]
        [Min(0f)] public float slamDamage = 30f;
        [Min(0f)] public float slamMinimumRange = 1.35f;
        [Min(0.1f)] public float slamRadius = 4.25f;
        [Min(0.1f)] public float slamGrowthSpeed = 7f;
        [Min(0f)] public float slamWindup = 0.42f;
        [Min(0f)] public float slamCooldown = 5f;
        [Min(0f)] public float slamRecoveryDuration = 0.95f;
        [Min(1f)] public float recoveryDamageMultiplier = 1.35f;
        [Min(0f)] public float staggerCooldown = 4f;

        [Header("Ranged shot")]
        [Min(0f)] public float rangedDamage = 15f;
        [Min(0.1f)] public float rangedRange = 10.5f;
        [Min(0f)] public float rangedWindup = 0.38f;
        [Min(0f)] public float rangedCooldown = 3.2f;

        [Header("Fan and circular volleys")]
        [Min(0f)] public float fanDamage = 14f;
        [Min(0f)] public float ringDamage = 16f;
        [Range(3, 7)] public int fanShots = 5;
        [Range(6, 12)] public int ringShots = 10;
        [Range(9f, 26f)] public float fanStepDegrees = 17f;
        [Min(0.3f)] public float fanWindup = 0.55f;
        [Min(0.3f)] public float ringWindup = 0.64f;
        [Min(0.3f)] public float fanCooldown = 6.4f;
        [Min(0.3f)] public float ringCooldown = 7.8f;

        [Header("Ram")]
        [Min(0f)] public float ramDamage = 27f;
        [Min(0.5f)] public float ramRange = 7f;
        [Min(0.1f)] public float ramSpeed = 9f;
        [Min(0.1f)] public float ramHalfWidth = .95f;
        [Min(0.3f)] public float ramWindup = .9f;
        [Min(0.3f)] public float ramCooldown = 7.5f;

        [Header("Snow barrage")]
        [Min(0f)] public float barrageDamage = 22f;
        [Min(0.1f)] public float barrageRadius = 1.05f;
        [Min(0.5f)] public float barrageRange = 11f;
        [Min(0.3f)] public float barrageWindup = .55f;
        [Min(0.3f)] public float barrageCooldown = 8.5f;

        [Header("Second phase")]
        [Range(0.01f, 0.99f)] public float phaseHealthFraction = 0.5f;
        [Min(1f)] public float phaseAttackFrequencyMultiplier = 1.3f;
        [Range(0.1f, 1f)] public float phaseRecoveryMultiplier = 0.68f;
        [Min(0f)] public float firstReinforcementDelay = 3.5f;
        [Min(0.1f)] public float reinforcementInterval = 10.5f;
        [Min(0)] public int maxLivingReinforcements = 4;
        [Min(0)] public int maxTotalReinforcements = 6;
        [Min(0.5f)] public float reinforcementRadius = 2.75f;
    }
}
