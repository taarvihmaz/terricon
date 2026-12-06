using System;
using System.Collections.Generic;
using UnityEngine;
using WinterCourtAnimation;

namespace WinterCourtCombat
{
    [DisallowMultipleComponent]
    public sealed class OrbiSnowballThrower : MonoBehaviour
    {
        [Serializable]
        public sealed class ReleaseAnchors
        {
            public Vector2 N;
            public Vector2 NE;
            public Vector2 E;
            public Vector2 SE;
            public Vector2 S;
            public Vector2 SW;
            public Vector2 W;
            public Vector2 NW;

            public Vector2 Get(Direction8 facing) => facing switch
            {
                Direction8.N => N,
                Direction8.NE => NE,
                Direction8.E => E,
                Direction8.SE => SE,
                Direction8.S => S,
                Direction8.SW => SW,
                Direction8.W => W,
                Direction8.NW => NW,
                _ => S
            };
        }

        public OrbiAnimationDriver driver;
        public SnowballSettings settings;
        public SnowballProjectile projectilePrefab;
        public GameObject launchEffectPrefab;
        [Min(0.01f)] public float launchEffectLifetime = 0.50f;
        [Min(0.01f)] public float launchEffectScale = 0.32f;

        [Tooltip("Standing release points in the animated sprite's local space.")]
        public ReleaseAnchors standingAnchors = new ReleaseAnchors
        {
            N = new Vector2(0.88f, 1.34f),
            NE = new Vector2(0.87f, 1.05f),
            E = new Vector2(0.70f, 1.47f),
            SE = new Vector2(0.86f, 1.04f),
            S = new Vector2(-0.65f, 0.79f),
            SW = new Vector2(-0.69f, 0.98f),
            W = new Vector2(-0.27f, 1.06f),
            NW = new Vector2(0.71f, 1.16f)
        };

        [Tooltip("Walking release points in the animated sprite's local space.")]
        public ReleaseAnchors walkingAnchors = new ReleaseAnchors
        {
            N = new Vector2(0.60f, 1.43f),
            NE = new Vector2(0.61f, 1.17f),
            E = new Vector2(0.70f, 1.02f),
            SE = new Vector2(-0.57f, 1.42f),
            S = new Vector2(-0.56f, 1.37f),
            SW = new Vector2(-0.57f, 1.36f),
            W = new Vector2(0.28f, 0.64f),
            NW = new Vector2(0.82f, 1.20f)
        };

        const int ProjectilePoolLimit = 24;
        readonly Stack<SnowballProjectile> projectilePool = new Stack<SnowballProjectile>();
        Health health;

        public event Action<SnowballProjectile> ProjectileSpawned;

        void Awake()
        {
            if (driver == null)
                driver = GetComponentInChildren<OrbiAnimationDriver>();
            health = GetComponent<Health>();
        }

        void OnEnable()
        {
            if (driver == null)
                return;

            ApplySettings();
            driver.ProjectileReleased += SpawnProjectile;
        }

        void OnDisable()
        {
            if (driver != null)
                driver.ProjectileReleased -= SpawnProjectile;
        }

        public void ApplySettings()
        {
            if (driver == null || settings == null)
                return;

            driver.PreparationDuration = settings.preparationDuration;
            driver.MinimumThrowInterval = settings.minimumThrowInterval;
            driver.ThrowRecoverySpeed = settings.throwRecoverySpeed;
            driver.ChargeDuration = Mathf.Clamp(settings.chargeDuration, 0.1f, 5f);
            driver.RockChance = Mathf.Clamp01(settings.criticalChance);
        }

        public Vector3 GetReleasePosition(Direction8 facing, bool moving)
        {
            ReleaseAnchors anchors = moving ? walkingAnchors : standingAnchors;
            Vector2 local = anchors.Get(facing);
            return (driver != null ? driver.transform : transform).TransformPoint(local);
        }

        void SpawnProjectile(Vector2 aim)
        {
            if (settings == null || projectilePrefab == null || driver.actor == null || (health != null && health.IsDead))
                return;

            bool moving = driver.CurrentAction == "Snowball_Walk_Throw";
            var origin = GetReleasePosition(driver.actor.Facing, moving);
            if (driver.ReleaseTarget is Vector2 target)
            {
                Vector2 toTarget = target - (Vector2)origin;
                if (toTarget.sqrMagnitude > 0.0025f)
                    aim = toTarget.normalized;
            }

            float charge = Mathf.Clamp01(driver.ReleasedCharge);
            float chargedDamage = settings.damage * Mathf.Lerp(1f, Mathf.Clamp(settings.maxChargeMultiplier, 1f, 2.5f), charge);
            if (launchEffectPrefab != null)
                SnowballProjectile.SpawnEffect(launchEffectPrefab, origin, launchEffectScale * (1f + charge * 0.22f),
                    launchEffectLifetime, driver.actor.artwork);

            int count = Mathf.Clamp(settings.projectileCount, 1, 12);
            for (int i = 0; i < count; i++)
            {
                float angle = (i - (count - 1) * 0.5f) * settings.spreadDegrees;
                Vector2 heading = Quaternion.Euler(0f, 0f, angle) * aim;
                SpawnProjectileAt(origin, heading, chargedDamage, charge, i == count / 2 && driver.ReleasedHasRock);
            }

            float offset = Mathf.Max(8f, settings.spreadDegrees);
            if (settings.splitDamageScale > 0f)
                SpawnProjectileAt(origin, Quaternion.Euler(0f, 0f, offset) * aim, chargedDamage * settings.splitDamageScale,
                    charge, false, applySpecialEffects: false);
            if (settings.barrageDamageScale > 0f)
                SpawnProjectileAt(origin, Quaternion.Euler(0f, 0f, -offset) * aim, chargedDamage * settings.barrageDamageScale,
                    charge, false, applySpecialEffects: false);
        }

        void SpawnProjectileAt(Vector3 origin, Vector2 heading, float damage, float charge, bool critical,
            bool applySpecialEffects = true)
        {
            SnowballProjectile projectile = null;
            while (projectilePool.TryPop(out var stored))
            {
                if (stored == null) continue;
                if (stored.PoolSource == projectilePrefab)
                {
                    projectile = stored;
                    projectile.transform.SetPositionAndRotation(origin, Quaternion.identity);
                    projectile.gameObject.SetActive(true);
                    break;
                }
                Destroy(stored.gameObject);
            }
            if (projectile == null)
            {
                projectile = Instantiate(projectilePrefab, origin, Quaternion.identity);
                projectile.BindPool(this, projectilePrefab);
            }
            projectile.Launch(transform, heading, settings, driver.actor, damageOverride: damage,
                applySpecialEffects: applySpecialEffects, critical: critical, charge: charge);
            ProjectileSpawned?.Invoke(projectile);
        }

        internal bool RecoverProjectile(SnowballProjectile projectile)
        {
            if (!isActiveAndEnabled || projectile.PoolSource != projectilePrefab || projectilePool.Count >= ProjectilePoolLimit)
                return false;
            projectile.gameObject.SetActive(false);
            projectilePool.Push(projectile);
            return true;
        }

        void OnDestroy()
        {
            while (projectilePool.TryPop(out var projectile))
                if (projectile != null) Destroy(projectile.gameObject);
        }
    }
}
