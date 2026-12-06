using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using WinterCourtAnimation;

namespace WinterCourtCombat
{
    public enum KingAttack { Punch, GroundSlam, RangedShot, FanVolley, RingVolley, Ram, SnowBarrage }

    [DisallowMultipleComponent]
    public sealed partial class KingAttacks : MonoBehaviour
    {
        // Chest cannon anchors measured on frame 13 of each 288 px sheet, from the top-left corner.
        static readonly Vector2[] MuzzlePixels =
        {
            new(144, 180), new(201, 182), new(228, 169), new(177, 169),
            new(141, 171), new(107, 172), new(66, 169), new(98, 181)
        };

        [SerializeField] SnowballProjectile projectilePrefab;
        [SerializeField] SnowballSettings projectileSettings;
        [SerializeField] GameObject shockwavePrefab;
        [SerializeField, Min(0.01f)] float shockwaveEffectScale = 0.85f;

        readonly List<Shockwave> waves = new();
        readonly List<SnowballProjectile> projectiles = new();
        KingBrain brain;
        KingAttackOutline warning;
        KingAttack attack;
        Health target;
        Vector2 origin;
        Vector2 heading;
        Vector3 muzzle;
        Vector2 shotHeading;
        float warningStarted;
        float warningDuration;
        Color warningColor;
        bool armed;

        public bool HasTelegraph => armed || barrageActive;
        public bool HasActiveImpact => barrageActive || ramActive || waves.Count > 0;
        public event Action<KingAttack> AttackResolved;
        public event Action<SnowballProjectile> ProjectileFired;

        sealed class Shockwave
        {
            public KingAttackOutline outline;
            public GameObject impact;
            public Health target;
            public Vector2 origin;
            public Vector2 previousTargetPosition;
            public float radius;
            public float range;
            public float growthSpeed;
            public float damage;
            public bool hit;
        }

        void Awake() => brain = GetComponent<KingBrain>();

        public void BeginWindup(KingAttack kind, Vector2 lockedHeading, Vector2 lockedTarget, float seconds)
        {
            EndAttack();
            attack = kind;
            target = brain.TargetHealth;
            origin = brain.Position;
            heading = lockedHeading.sqrMagnitude > 0.0001f ? lockedHeading.normalized : brain.Forward;
            warningStarted = Time.time;
            warningDuration = Mathf.Max(0.01f, seconds);
            armed = true;

            var settings = brain.BossSettings;
            warning ??= new KingAttackOutline(transform, brain.Actor.artwork, "King Attack Warning");
            warning.SetSorting(brain.Actor.artwork);
            switch (attack)
            {
                case KingAttack.Punch:
                    warningColor = new Color(1f, 0.48f, 0.15f);
                    warning.Sector(origin, heading, settings.punchRange, settings.punchHalfAngle);
                    break;
                case KingAttack.GroundSlam:
                    warningColor = new Color(1f, 0.24f, 0.20f);
                    warning.Circle(origin, settings.slamRadius);
                    break;
                case KingAttack.RangedShot:
                    warningColor = new Color(0.35f, 0.84f, 1f);
                    LockShot(lockedTarget);
                    float length = projectileSettings != null
                        ? Mathf.Min(projectileSettings.maximumDistance, projectileSettings.flightSpeed * projectileSettings.maximumLifetime)
                        : settings.rangedRange;
                    float radius = projectileSettings != null ? projectileSettings.collisionRadius : 0.2f;
                    warning.Lane(muzzle, shotHeading, length, radius);
                    break;
                default:
                    PrepareSpecial(lockedTarget);
                    break;
            }
            ShowWarning();
        }

        public bool HandleAnimationSignal(string signal)
        {
            if (!armed || signal != ContactSignal(attack)) return false;
            armed = false;
            warning.Hide();
            KingAttack resolved = attack;
            if (target == null || target.IsDead) return false;

            switch (resolved)
            {
                case KingAttack.Punch:
                    Punch();
                    CombatEvents.Cue(brain, "KingPunchImpact");
                    break;
                case KingAttack.GroundSlam:
                    StartShockwave();
                    CombatEvents.Cue(brain, "KingGroundImpact");
                    CombatEvents.Cue(brain, "KingShockwave");
                    break;
                case KingAttack.RangedShot:
                    Fire();
                    CombatEvents.Cue(brain, "KingRangedRelease");
                    break;
                default:
                    ResolveSpecial();
                    return true;
            }

            AttackResolved?.Invoke(resolved);
            return true;
        }

        public void EndAttack()
        {
            armed = false;
            warning?.Hide();
            if (!barrageActive) HidePatterns();
        }

        public void Cancel()
        {
            EndAttack();
            CancelSpecial();
            foreach (var wave in waves)
            {
                wave.outline.Remove();
                if (wave.impact != null) Destroy(wave.impact);
            }
            waves.Clear();
            foreach (var projectile in projectiles)
            {
                if (projectile == null) continue;
                projectile.gameObject.SetActive(false);
                Destroy(projectile.gameObject);
            }
            projectiles.Clear();
        }

        void OnDisable() => Cancel();

        void Update()
        {
            if (armed) ShowWarning();
            if (barrageActive && Time.deltaTime > 0f) AdvanceBarrage();
            for (int i = projectiles.Count - 1; i >= 0; i--)
                if (projectiles[i] == null) projectiles.RemoveAt(i);

            for (int i = waves.Count - 1; i >= 0 && i < waves.Count; i--)
                AdvanceShockwave(i);
        }

        void ShowWarning()
        {
            float progress = Mathf.Clamp01((Time.time - warningStarted) / warningDuration);
            Color color = warningColor;
            color.a = Mathf.Lerp(0.6f, 1f, progress);
            if (patternCount > 0) ShowPatterns(color, Mathf.Lerp(.047f, .088f, progress));
            else warning.Show(color, Mathf.Lerp(0.07f, 0.12f, progress));
        }

        void Punch()
        {
            var settings = brain.BossSettings;
            Vector2 point = target.transform.position;
            Vector2 offset = point - origin;
            if (offset.sqrMagnitude > settings.punchRange * settings.punchRange) return;
            float cone = Mathf.Cos(settings.punchHalfAngle * Mathf.Deg2Rad);
            if (offset.sqrMagnitude > 0.0001f && Vector2.Dot(heading, offset.normalized) < cone) return;
            if (brain.Motor.HasLineOfSight(origin, point))
                target.TryDamage(settings.punchDamage, origin);
        }

        void LockShot(Vector2 lockedTarget)
        {
            var actor = brain.Actor;
            var renderer = actor.artwork;
            var sprite = renderer != null ? renderer.sprite : null;
            if (sprite != null)
            {
                var facing = DirectionalActor.SelectDirection(heading, actor.Facing, actor.facingHysteresis);
                Vector2 anchor = MuzzlePixels[(int)facing];
                muzzle = renderer.transform.TransformPoint(
                    (anchor.x - sprite.pivot.x) / sprite.pixelsPerUnit,
                    (sprite.rect.height - anchor.y - sprite.pivot.y) / sprite.pixelsPerUnit, 0f);
            }
            else
                muzzle = transform.position + Vector3.up * 2.2f;

            if (target != null && target.TryGetComponent(out Collider2D collider) && collider.enabled)
                lockedTarget += (Vector2)(collider.bounds.center - target.transform.position);

            Vector2 aim = lockedTarget - (Vector2)muzzle;
            shotHeading = aim.sqrMagnitude > 0.0001f ? aim.normalized : heading;
        }

        void Fire()
            => FireBall(muzzle, shotHeading, brain.BossSettings.rangedDamage);

        void FireBall(Vector3 position, Vector2 direction, float damage)
        {
            if (projectilePrefab == null || projectileSettings == null) return;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            var projectile = Instantiate(projectilePrefab, position, Quaternion.Euler(0f, 0f, angle));
            if (projectile.gameObject.scene != gameObject.scene)
                SceneManager.MoveGameObjectToScene(projectile.gameObject, gameObject.scene);
            projectile.Launch(transform, direction, projectileSettings, brain.Actor,
                onlyDamageTarget: target, damageOverride: damage);
            projectiles.Add(projectile);
            ProjectileFired?.Invoke(projectile);
        }

        void StartShockwave()
        {
            var settings = brain.BossSettings;
            var wave = new Shockwave
            {
                outline = new KingAttackOutline(transform, brain.Actor.artwork, "King Shockwave"),
                target = target,
                origin = origin,
                previousTargetPosition = target.transform.position,
                range = settings.slamRadius,
                growthSpeed = settings.slamGrowthSpeed,
                damage = settings.slamDamage
            };

            if (shockwavePrefab != null)
            {
                var position = new Vector3(origin.x, origin.y, transform.position.z);
                wave.impact = Instantiate(shockwavePrefab, position, Quaternion.identity);
                if (wave.impact.scene != gameObject.scene)
                    SceneManager.MoveGameObjectToScene(wave.impact, gameObject.scene);
                wave.impact.transform.localScale *= shockwaveEffectScale;
                if (wave.impact.TryGetComponent(out SpriteRenderer effectRenderer) && brain.Actor.artwork != null)
                {
                    effectRenderer.sortingLayerID = brain.Actor.artwork.sortingLayerID;
                    effectRenderer.sortingOrder = brain.Actor.artwork.sortingOrder + 1;
                }
                Destroy(wave.impact, 0.5f);
            }

            waves.Add(wave);
        }

        void AdvanceShockwave(int index)
        {
            var wave = waves[index];
            float previousRadius = wave.radius;
            float step = wave.growthSpeed * Time.deltaTime;
            wave.radius = Mathf.Min(wave.range, previousRadius + step);
            wave.outline.Circle(wave.origin, wave.radius);
            Color waveColor = new Color(0.75f, 0.91f, 1f, Mathf.Lerp(1f, 0.45f, wave.radius / wave.range));
            wave.outline.Show(waveColor, 0.14f);

            bool hit = false;
            if (!wave.hit && wave.target != null && !wave.target.IsDead && step > 0f)
            {
                Vector2 point = wave.target.transform.position;
                Vector2 previous = wave.previousTargetPosition;
                Vector2 current = Vector2.Lerp(previous, point, (wave.radius - previousRadius) / step);
                if (TryCrossWave(previous - wave.origin, current - wave.origin, previousRadius, wave.radius, out float fraction))
                {
                    Vector2 contact = Vector2.Lerp(previous, current, fraction);
                    hit = brain.Motor.HasLineOfSight(wave.origin, contact);
                }
                wave.previousTargetPosition = point;
                wave.hit = hit;
            }

            if (wave.radius >= wave.range)
            {
                wave.outline.Remove();
                waves.RemoveAt(index);
            }

            // Record the hit before damage callbacks can reenter.
            if (hit) wave.target.TryDamage(wave.damage, wave.origin);
        }

        static bool TryCrossWave(Vector2 start, Vector2 end, float startRadius, float endRadius, out float fraction)
        {
            // Solve the moving target’s intersection with the expanding ring.
            Vector2 movement = end - start;
            float growth = endRadius - startRadius;
            float a = movement.sqrMagnitude - growth * growth;
            float b = 2f * (Vector2.Dot(start, movement) - startRadius * growth);
            float c = start.sqrMagnitude - startRadius * startRadius;
            const float epsilon = 0.00001f;

            fraction = 0f;
            if (Mathf.Abs(c) < epsilon) return true;
            if (Mathf.Abs(a) < epsilon)
            {
                if (Mathf.Abs(b) < epsilon) return false;
                fraction = -c / b;
                return fraction >= 0f && fraction <= 1f;
            }

            float discriminant = b * b - 4f * a * c;
            if (discriminant < 0f) return false;
            float root = Mathf.Sqrt(discriminant);
            float first = (-b - root) / (2f * a);
            float second = (-b + root) / (2f * a);
            fraction = Mathf.Min(first, second);
            if (fraction < 0f) fraction = Mathf.Max(first, second);
            return fraction >= 0f && fraction <= 1f;
        }

        static string ContactSignal(KingAttack kind) => kind switch
        {
            KingAttack.Punch => "damage",
            KingAttack.GroundSlam => "ground_slam",
            KingAttack.RangedShot or KingAttack.FanVolley or KingAttack.SnowBarrage => "projectile_spawn",
            KingAttack.RingVolley => "ring_release",
            KingAttack.Ram => "ram_start",
            _ => string.Empty
        };
    }
}
