using System;
using System.Collections.Generic;
using UnityEngine;
using WinterCourtAnimation;
using WinterCourtRun;

namespace WinterCourtCombat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class SnowballProjectile : MonoBehaviour
    {
        const string RobotCharacter = "Robot_Snowman";
        const float WallClearance = 0.02f;
        static readonly float[] TrailOffsets = { 0.18f, 0.34f, 0.49f };
        static readonly float[] TrailScales = { 0.26f, 0.18f, 0.12f };
        static readonly float[] TrailOpacity = { 0.45f, 0.33f, 0.19f };
        static Sprite rockPixel;

        public SpriteRenderer spriteRenderer;
        public LayerMask collisionLayers = -1;
        public GameObject impactPrefab;
        public GameObject robotImpactPrefab;
        [Min(0.01f)] public float impactLifetime = 0.50f;
        [Min(0.01f)] public float impactScale = 0.55f;
        public bool showTrail = true;

        readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(8);

        readonly struct SpecialHit
        {
            public readonly float slowFraction, slowDuration, chilledDamageBonus, frostRadius;
            public readonly float blastRadius, blastDamageScale, arcDamageScale, pullRadius, pullStrength;
            public readonly int arcTargets;
            public readonly RunUpgradeVisuals visuals;

            public SpecialHit(SnowballSettings source)
            {
                slowFraction = source.slowFraction;
                slowDuration = source.slowDuration;
                chilledDamageBonus = source.chilledDamageBonus;
                frostRadius = source.frostRadius;
                blastRadius = source.blastRadius;
                blastDamageScale = source.blastDamageScale;
                arcDamageScale = source.arcDamageScale;
                arcTargets = source.arcTargets;
                pullRadius = source.pullRadius;
                pullStrength = source.pullStrength;
                visuals = source.specialVisuals;
            }

            public float Radius => Mathf.Max(Mathf.Max(frostRadius, blastRadius), Mathf.Max(pullRadius, ArcRadius));
            public float ArcRadius => arcTargets > 0 ? 2.25f : 0f;
        }

        SpecialHit special;
        List<EnemyBrain> nearbyEnemies;
        List<Collider2D> splashHits;
        HashSet<Health> damaged;
        SpriteRenderer[] trail;
        SpriteRenderer rock;
        Sprite originalSprite;
        Color originalColor;
        Vector3 originalScale;
        int originalLayer;
        int originalOrder;
        OrbiSnowballThrower pool;
        ContactFilter2D hitFilter;
        DirectionalActor sortingActor;
        Health damageTarget;
        bool restrictDamageTarget;
        GameObject additionalImpactPrefab;
        float heightAboveSortingOrigin;
        float age;
        float flightSpeed;
        float damage;
        float maximumDistance;
        float maximumLifetime;
        float collisionRadius;
        float splashRadius;
        int remainingPierces;
        bool launched;
        bool finished;

        public Transform Owner { get; private set; }
        public Vector2 Direction { get; private set; }
        public float DistanceTraveled { get; private set; }
        public bool IsCritical { get; private set; }
        public float Charge { get; private set; }
        public float ImpactDamage => damage;
        internal SnowballProjectile PoolSource { get; private set; }
        public SpriteRenderer Renderer => spriteRenderer;
        public event Action<SnowballProjectile, Collider2D> Impacted;
        public static event Action<SnowballProjectile> AnyLaunched;
        public static event Action<SnowballProjectile, Collider2D, Vector3> AnyImpacted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetObservers()
        {
            AnyLaunched = null;
            AnyImpacted = null;
        }

        void Awake()
        {
            if (spriteRenderer == null)
                spriteRenderer = GetComponent<SpriteRenderer>();
            originalSprite = spriteRenderer.sprite;
            originalColor = spriteRenderer.color;
            originalScale = transform.localScale;
            originalLayer = spriteRenderer.sortingLayerID;
            originalOrder = spriteRenderer.sortingOrder;
        }

        internal void BindPool(OrbiSnowballThrower owner, SnowballProjectile source)
        {
            pool = owner;
            PoolSource = source;
        }

        public void Launch(Transform owner, Vector2 direction, SnowballSettings settings, DirectionalActor actor = null,
            Health onlyDamageTarget = null, float? damageOverride = null, bool applySpecialEffects = true,
            bool? critical = null, float charge = 0f)
        {
            if (launched || direction.sqrMagnitude < 0.000001f || settings == null)
                return;

            Owner = owner;
            Direction = direction.normalized;
            DistanceTraveled = 0f;
            age = 0f;
            finished = false;
            heightAboveSortingOrigin = 0f;
            Charge = Mathf.Clamp01(charge);
            spriteRenderer.enabled = true;
            spriteRenderer.sortingLayerID = originalLayer;
            spriteRenderer.sortingOrder = originalOrder;
            spriteRenderer.color = Color.Lerp(originalColor, new Color(0.77f, 0.91f, 1f, originalColor.a), Charge * 0.3f);
            damageTarget = onlyDamageTarget;
            restrictDamageTarget = onlyDamageTarget != null;
            damage = Mathf.Max(0f, damageOverride ?? settings.damage);
            IsCritical = critical ?? (settings.criticalChance > 0f && UnityEngine.Random.value < settings.criticalChance);
            if (IsCritical) damage *= Mathf.Max(1f, settings.criticalMultiplier);
            flightSpeed = Mathf.Max(0.01f, settings.flightSpeed);
            maximumDistance = Mathf.Max(0.01f, settings.maximumDistance);
            maximumLifetime = Mathf.Max(0.01f, settings.maximumLifetime);
            collisionRadius = Mathf.Max(0.01f, settings.collisionRadius);
            splashRadius = applySpecialEffects ? Mathf.Max(0f, settings.splashRadius) : 0f;
            remainingPierces = applySpecialEffects ? Mathf.Max(0, settings.pierceCount) : 0;
            additionalImpactPrefab = applySpecialEffects ? settings.additionalImpactPrefab : null;
            special = applySpecialEffects ? new SpecialHit(settings) : default;
            spriteRenderer.sprite = ShotStyle(special, remainingPierces > 0) ?? originalSprite;
            hitFilter.SetLayerMask(collisionLayers);
            hitFilter.useTriggers = true;
            KeepLaunchInsideWorld();
            transform.localScale = originalScale * Mathf.Max(0.01f, settings.projectileScale) * (1f + Charge * 0.18f);

            sortingActor = actor;
            if (actor != null && actor.artwork != null)
            {
                spriteRenderer.sortingLayerID = actor.artwork.sortingLayerID;
                spriteRenderer.sortingOrder = Mathf.Min(short.MaxValue, actor.artwork.sortingOrder + 1);
                Transform sortingOrigin = actor.sortingOrigin != null ? actor.sortingOrigin : actor.transform;
                heightAboveSortingOrigin = transform.position.y - sortingOrigin.position.y;
            }

            if (showTrail && spriteRenderer.sprite != null)
                BuildTrail();
            SetRockVisual(IsCritical && pool != null);
            launched = true;
            AnyLaunched?.Invoke(this);
        }

        void KeepLaunchInsideWorld()
        {
            if (Owner == null)
                return;

            // The rendered hand can extend beyond the courtyard edge while Orbi is against it.
            Vector2 from = Owner.position;
            Vector2 offset = (Vector2)transform.position - from;
            float distance = offset.magnitude;
            if (distance <= WallClearance)
                return;

            Vector2 heading = offset / distance;
            if (TryFindImpact(from, heading, distance, out var hit, out _, worldOnly: true))
            {
                Vector2 inside = from + heading * Mathf.Max(0f, hit.distance - WallClearance);
                transform.position = new Vector3(inside.x, inside.y, transform.position.z);
            }
        }

        void Update()
        {
            if (!launched || finished)
                return;

            float activeTime = Mathf.Min(Time.deltaTime, maximumLifetime - age);
            float step = Mathf.Min(flightSpeed * activeTime, maximumDistance - DistanceTraveled);
            age += activeTime;
            Advance(step);
            if (!finished && (age >= maximumLifetime - 0.0001f || DistanceTraveled >= maximumDistance - 0.0001f))
                Finish();
        }

        void Advance(float step)
        {
            while (step > 0f && !finished)
            {
                Vector2 origin = transform.position;
                if (!TryFindImpact(origin, Direction, step, out var hit, out var receiver))
                {
                    DistanceTraveled += step;
                    SetPosition(origin + Direction * step);
                    return;
                }

                DistanceTraveled += hit.distance;
                SetPosition(origin + Direction * hit.distance);
                step -= hit.distance;

                bool stop = receiver == null || remainingPierces <= 0;
                if (!stop) remainingPierces--;
                Impact(hit, receiver);
                if (stop) Finish();
            }
        }

        bool TryFindImpact(Vector2 origin, Vector2 heading, float step, out RaycastHit2D closest, out Health receiver,
            bool worldOnly = false)
        {
            int count = Physics2D.CircleCast(origin, collisionRadius, heading, hitFilter, hits, step);
            float nearest = float.PositiveInfinity;
            closest = default;
            receiver = null;
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = hits[i];
                Collider2D collider = hit.collider;
                if (collider == null || hit.distance >= nearest || IsOwned(collider.transform))
                    continue;

                var health = collider.GetComponentInParent<Health>();
                if (health == null && collider.isTrigger)
                    continue;
                if (health != null && (worldOnly || health.IsDead ||
                    (restrictDamageTarget && health != damageTarget) || (damaged != null && damaged.Contains(health))))
                    continue;

                closest = hit;
                receiver = health;
                nearest = hit.distance;
            }

            return closest.collider != null;
        }

        bool IsOwned(Transform candidate) => Owner != null && (candidate == Owner || candidate.IsChildOf(Owner));

        void SetPosition(Vector2 point)
        {
            transform.position = new Vector3(point.x, point.y, transform.position.z);
            if (sortingActor != null && sortingActor.sortByY)
            {
                float groundY = point.y - heightAboveSortingOrigin;
                float order = sortingActor.sortingBase + (sortingActor.sortingReferenceY - groundY) * sortingActor.sortingUnitsPerUnit + 1;
                spriteRenderer.sortingOrder = Mathf.RoundToInt(Mathf.Clamp(order, short.MinValue, short.MaxValue));
            }

            if (rock != null && rock.enabled)
                rock.sortingOrder = Mathf.Min(short.MaxValue, spriteRenderer.sortingOrder + 1);
            UpdateTrail();
        }

        void SetRockVisual(bool show)
        {
            if (show && rock == null)
            {
                if (rockPixel == null)
                {
                    rockPixel = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * 0.5f, 1f);
                    rockPixel.hideFlags = HideFlags.HideAndDontSave;
                }
                rock = new GameObject("Stone in snowball").AddComponent<SpriteRenderer>();
                rock.transform.SetParent(transform, false);
                rock.transform.localPosition = new Vector3(0.035f, 0.024f);
                rock.transform.localScale = new Vector3(0.062f, 0.047f, 1f);
                rock.transform.localRotation = Quaternion.Euler(0, 0, 18);
                rock.sprite = rockPixel;
                rock.color = new Color32(103, 105, 117, 223);
            }
            if (rock == null) return;
            rock.enabled = show;
            rock.sortingLayerID = spriteRenderer.sortingLayerID;
            rock.sortingOrder = Mathf.Min(short.MaxValue, spriteRenderer.sortingOrder + 1);
            rock.sharedMaterial = spriteRenderer.sharedMaterial;
        }

        void BuildTrail()
        {
            trail ??= new SpriteRenderer[TrailOffsets.Length];
            for (int i = 0; i < trail.Length; i++)
            {
                SpriteRenderer dot = trail[i];
                if (dot == null)
                {
                    dot = new GameObject("Snow Trail Dot").AddComponent<SpriteRenderer>();
                    dot.transform.SetParent(transform, false);
                    dot.transform.localScale = Vector3.one * TrailScales[i];
                    trail[i] = dot;
                }
                dot.sprite = spriteRenderer.sprite;
                dot.sharedMaterial = spriteRenderer.sharedMaterial;
                dot.sortingLayerID = spriteRenderer.sortingLayerID;
                Color tint = spriteRenderer.color;
                tint.a *= TrailOpacity[i];
                dot.color = tint;
                dot.enabled = false;
            }
        }

        void UpdateTrail()
        {
            if (trail == null)
                return;

            for (int i = 0; i < trail.Length; i++)
            {
                SpriteRenderer dot = trail[i];
                dot.enabled = DistanceTraveled >= TrailOffsets[i];
                dot.transform.position = transform.position - (Vector3)Direction * TrailOffsets[i];
                dot.sortingOrder = Mathf.Max(short.MinValue, spriteRenderer.sortingOrder - 1);
            }
        }

        void Impact(RaycastHit2D hit, Health receiver)
        {
            Vector2 point = hit.distance > 0f ? hit.point : (Vector2)transform.position;
            Vector3 position = new Vector3(point.x, point.y, transform.position.z);
            if (receiver != null)
            {
                var motor = special.slowFraction > 0f ? receiver.GetComponent<EnemyMotor>() : null;
                float dealt = motor != null && motor.IsSlowed ? damage * (1f + special.chilledDamageBonus) : damage;
                float before = receiver.CurrentHealth;
                if (Damage(receiver, dealt))
                {
                    if (motor != null) ApplyChill(motor, receiver.GetComponent<KingBrain>() != null, point);
                    if (IsCritical && pool != null)
                    {
                        int lost = Mathf.RoundToInt(before - receiver.CurrentHealth);
                        if (lost > 0)
                            RunSession.Instance?.Economy.ShowCriticalDamage(receiver.transform.position, lost);
                        RunFeedback.Play("snowball_stone_impact", position);
                        if (special.visuals != null && special.visuals.sparks != null)
                            SpawnEffect(special.visuals.sparks, position, 0.3f, 0.38f, spriteRenderer);
                    }
                }
            }
            if (splashRadius > 0f)
                DamageNearby(point);
            if (special.Radius > 0f)
                ApplyAreaEffects(point, receiver);
            if (special.visuals != null && receiver != null &&
                special.slowFraction == 0f && special.Radius == 0f && spriteRenderer.sprite == special.visuals.heavyShot)
                RunFeedback.Play("snowball_heavy_impact", position);

            if (impactPrefab != null)
                SpawnEffect(impactPrefab, position, impactScale * (1f + Charge * 0.25f), impactLifetime, spriteRenderer);
            if (robotImpactPrefab != null && receiver != null && IsRobot(receiver))
                SpawnEffect(robotImpactPrefab, position, impactScale, impactLifetime, spriteRenderer);
            if (additionalImpactPrefab != null)
                SpawnEffect(additionalImpactPrefab, position, impactScale, impactLifetime, spriteRenderer);

            Impacted?.Invoke(this, hit.collider);
            AnyImpacted?.Invoke(this, hit.collider, position);
        }

        bool Damage(Health receiver, float dealt)
        {
            damaged ??= new HashSet<Health>();
            return damaged.Add(receiver) && receiver.TryDamage(dealt, (Vector2)transform.position - Direction * 0.65f);
        }

        void DamageNearby(Vector2 point)
        {
            splashHits ??= new List<Collider2D>(8);
            int count = Physics2D.OverlapCircle(point, splashRadius, hitFilter, splashHits);
            for (int i = 0; i < count; i++)
            {
                Collider2D collider = splashHits[i];
                if (collider == null || IsOwned(collider.transform))
                    continue;

                var receiver = collider.GetComponentInParent<Health>();
                if (receiver != null && (!restrictDamageTarget || receiver == damageTarget))
                    Damage(receiver, damage);
            }
        }

        static Sprite ShotStyle(SpecialHit effects, bool pierces)
        {
            var art = effects.visuals;
            if (art == null) return null;
            if (effects.blastRadius > 0f) return art.explosiveShot;
            if (effects.arcTargets > 0) return art.arcShot;
            if (effects.pullRadius > 0f) return art.magneticShot;
            if (effects.slowFraction > 0f) return art.iceShot;
            return pierces ? art.heavyShot : null;
        }

        void ApplyChill(EnemyMotor motor, bool king, Vector2 point)
        {
            if (motor == null || special.slowFraction <= 0f || special.slowDuration <= 0f)
                return;

            bool first = !motor.IsSlowed;
            float fraction = king ? Mathf.Min(0.18f, special.slowFraction * 0.5f) : special.slowFraction;
            motor.ApplySlow(fraction, special.slowDuration);
            if (first && special.visuals != null && special.visuals.freeze != null)
                SpawnEffect(special.visuals.freeze, point, 0.53f, 0.45f, spriteRenderer);
        }

        void ApplyAreaEffects(Vector2 point, Health direct)
        {
            splashHits ??= new List<Collider2D>(8);
            nearbyEnemies ??= new List<EnemyBrain>(8);
            nearbyEnemies.Clear();
            int count = Physics2D.OverlapCircle(point, special.Radius, hitFilter, splashHits);
            for (int i = 0; i < count; i++)
            {
                Collider2D collider = splashHits[i];
                if (collider == null || IsOwned(collider.transform))
                    continue;

                var enemy = collider.GetComponentInParent<EnemyBrain>();
                if (enemy == null || enemy.Health == null || enemy.Motor == null || enemy.Health.IsDead || nearbyEnemies.Contains(enemy) ||
                    (restrictDamageTarget && enemy.Health != damageTarget))
                    continue;

                Vector2 nearest = collider.ClosestPoint(point);
                if ((nearest - point).sqrMagnitude > 0.0025f &&
                    !enemy.Motor.HasLineOfSight(point, nearest))
                    continue;

                nearbyEnemies.Add(enemy);
            }

            bool pulled = false;
            foreach (EnemyBrain enemy in nearbyEnemies)
            {
                float distance = Vector2.Distance(point, enemy.Motor.Position);
                bool inBlast = special.blastRadius > 0f && distance <= special.blastRadius;
                if (inBlast && enemy.Health != direct)
                    Damage(enemy.Health, damage * special.blastDamageScale);
                if (!enemy.Health.IsDead && (inBlast || special.frostRadius > 0f && distance <= special.frostRadius))
                    ApplyChill(enemy.Motor, enemy is KingBrain, enemy.Motor.Position);
                if (special.pullStrength > 0f && distance <= special.pullRadius && distance > 0.10f &&
                    enemy is not KingBrain && !enemy.Health.IsDead)
                {
                    enemy.Motor.ApplyKnockback((point - enemy.Motor.Position).normalized * special.pullStrength);
                    pulled = true;
                }
            }

            if (special.blastRadius > 0f)
            {
                if (special.visuals != null && special.visuals.explosion != null)
                    SpawnEffect(special.visuals.explosion, point, 0.58f, 0.58f, spriteRenderer);
                RunFeedback.Play("snowball_ice_burst", point);
            }
            if (pulled)
            {
                if (special.visuals != null && special.visuals.sparks != null)
                    SpawnEffect(special.visuals.sparks, point, 0.42f, 0.38f, spriteRenderer);
                RunFeedback.Play("snowball_magnetic_effect", point);
            }

            int emittedArcs = 0;
            while (emittedArcs < special.arcTargets)
            {
                EnemyBrain closest = null;
                float best = special.ArcRadius * special.ArcRadius;
                foreach (EnemyBrain enemy in nearbyEnemies)
                {
                    if (enemy.Health == direct || enemy.Health.IsDead || damaged != null && damaged.Contains(enemy.Health))
                        continue;

                    float squared = (enemy.Motor.Position - point).sqrMagnitude;
                    if (squared >= best)
                        continue;
                    best = squared;
                    closest = enemy;
                }
                if (closest == null)
                    break;

                emittedArcs++;
                if (Damage(closest.Health, damage * special.arcDamageScale) && special.visuals != null &&
                    special.visuals.arc != null)
                    SpawnEffect(special.visuals.arc, closest.Motor.Position, 0.48f, 0.43f, spriteRenderer);
            }
            if (emittedArcs > 0)
                RunFeedback.Play("snowball_electric_discharge", point);
        }

        static bool IsRobot(Health health)
        {
            var actor = health.GetComponentInChildren<DirectionalActor>();
            return actor != null && (actor.character == RobotCharacter ||
                actor.character?.StartsWith("Nutcracker_", StringComparison.Ordinal) == true);
        }

        internal static void SpawnEffect(GameObject prefab, Vector3 position, float scale, float lifetime, SpriteRenderer sortingSource)
        {
            GameObject effect = Instantiate(prefab, position, Quaternion.identity);
            effect.transform.localScale *= scale;
            if (sortingSource != null && effect.TryGetComponent<SpriteRenderer>(out var renderer))
            {
                renderer.sortingLayerID = sortingSource.sortingLayerID;
                renderer.sortingOrder = sortingSource.sortingOrder;
            }
            Destroy(effect, lifetime);
        }

        void Finish()
        {
            finished = true;
            spriteRenderer.enabled = false;
            if (trail != null)
            {
                foreach (SpriteRenderer dot in trail)
                    dot.enabled = false;
            }
            if (rock != null) rock.enabled = false;
            if (pool != null && pool.RecoverProjectile(this))
            {
                launched = false;
                Owner = null;
                sortingActor = null;
                damageTarget = null;
                additionalImpactPrefab = null;
                special = default;
                damaged?.Clear();
                nearbyEnemies?.Clear();
                hits.Clear();
                splashHits?.Clear();
                Impacted = null;
                return;
            }
            Destroy(gameObject);
        }
    }
}
