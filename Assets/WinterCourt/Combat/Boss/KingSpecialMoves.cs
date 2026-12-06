using UnityEngine;

namespace WinterCourtCombat
{
    public sealed partial class KingAttacks
    {
        const int MaxVolleyRays = 12;
        const int MaxBarrageZones = 3;
        const float FallTime = .38f;
        const float LandingInterval = .12f;

        readonly KingAttackOutline[] pattern = new KingAttackOutline[MaxVolleyRays];
        readonly Vector2[] volleyHeadings = new Vector2[MaxVolleyRays];
        readonly Vector3[] volleyOrigins = new Vector3[MaxVolleyRays];
        readonly Vector2[] barrageZones = new Vector2[MaxBarrageZones];
        readonly SpriteRenderer[] fallingSnow = new SpriteRenderer[MaxBarrageZones];
        int patternCount;
        float ramDistance;
        Vector2 lastRamPosition;
        bool ramActive;
        bool ramHit;
        bool barrageActive;
        bool barrageHit;
        float barrageStarted;
        int landed;

        void PrepareSpecial(Vector2 lockedTarget)
        {
            var settings = brain.BossSettings;
            switch (attack)
            {
                case KingAttack.FanVolley:
                    warningColor = new Color(.37f, .81f, 1f);
                    LockShot(lockedTarget);
                    PrepareVolley(muzzle, shotHeading, settings.fanShots, settings.fanStepDegrees, false);
                    break;
                case KingAttack.RingVolley:
                    warningColor = new Color(.62f, .72f, 1f);
                    PrepareVolley(origin, heading, settings.ringShots, 360f / Mathf.Max(1, settings.ringShots), true);
                    break;
                case KingAttack.Ram:
                    warningColor = new Color(1f, .48f, .20f);
                    ramDistance = brain.Motor.ClearStraightDistance(heading, settings.ramRange);
                    warning.Lane(origin, heading, ramDistance, settings.ramHalfWidth);
                    break;
                case KingAttack.SnowBarrage:
                    warningColor = new Color(.50f, .88f, 1f);
                    PrepareBarrage(lockedTarget);
                    break;
            }
        }

        void PrepareVolley(Vector3 source, Vector2 forward, int count, float step, bool radial)
        {
            var settings = brain.BossSettings;
            patternCount = Mathf.Clamp(count, 1, pattern.Length);
            float distance = projectileSettings != null
                ? Mathf.Min(projectileSettings.maximumDistance, projectileSettings.flightSpeed * projectileSettings.maximumLifetime)
                : settings.rangedRange;
            float width = projectileSettings != null ? projectileSettings.collisionRadius : .16f;
            float first = radial ? step * .5f : -(patternCount - 1) * step * .5f;
            for (int i = 0; i < patternCount; i++)
            {
                Vector2 ray = Rotate(forward, first + step * i);
                Vector3 from = source + (radial ? (Vector3)(ray * .6f) : Vector3.zero);
                volleyOrigins[i] = from;
                volleyHeadings[i] = ray;
                PatternAt(i).Lane(from, ray, ClearLane(from, ray, distance), width);
            }
        }

        float ClearLane(Vector2 from, Vector2 ray, float distance)
        {
            if (brain.Motor.HasLineOfSight(from, from + ray * distance)) return distance;
            float clear = 0f;
            for (int i = 0; i < 5; i++)
            {
                float middle = (clear + distance) * .5f;
                if (brain.Motor.HasLineOfSight(from, from + ray * middle)) clear = middle;
                else distance = middle;
            }
            return clear;
        }

        void PrepareBarrage(Vector2 point)
        {
            Vector2 side = new Vector2(-heading.y, heading.x);
            float spacing = brain.BossSettings.barrageRadius * 2.2f;
            AddBarrageZone(point, spacing);
            AddBarrageZone(point + side * spacing, spacing);
            AddBarrageZone(point - side * spacing, spacing);
            AddBarrageZone(point - heading * spacing, spacing);
            AddBarrageZone(point + heading * spacing, spacing);
            if (patternCount == 0) AddBarrageZone(origin, spacing);
        }

        void AddBarrageZone(Vector2 point, float spacing)
        {
            if (patternCount >= MaxBarrageZones || !brain.Motor.IsWalkable(point)) return;
            for (int i = 0; i < patternCount; i++)
                if ((barrageZones[i] - point).sqrMagnitude < spacing * spacing * .95f) return;

            barrageZones[patternCount] = point;
            PatternAt(patternCount).Circle(point, brain.BossSettings.barrageRadius);
            patternCount++;
        }

        KingAttackOutline PatternAt(int index)
        {
            pattern[index] ??= new KingAttackOutline(transform, brain.Actor.artwork, "King Attack Pattern");
            pattern[index].SetSorting(brain.Actor.artwork);
            return pattern[index];
        }

        void ShowPatterns(Color color, float width)
        {
            for (int i = landed; i < patternCount; i++) pattern[i].Show(color, width);
        }

        void HidePatterns()
        {
            for (int i = 0; i < patternCount; i++) pattern[i].Hide();
            patternCount = 0;
            landed = 0;
        }

        void ResolveSpecial()
        {
            var settings = brain.BossSettings;
            switch (attack)
            {
                case KingAttack.FanVolley:
                case KingAttack.RingVolley:
                    float damage = attack == KingAttack.FanVolley ? settings.fanDamage : settings.ringDamage;
                    for (int i = 0; i < patternCount; i++) FireBall(volleyOrigins[i], volleyHeadings[i], damage);
                    HidePatterns();
                    CombatEvents.Cue(brain, attack == KingAttack.FanVolley ? "KingFanRelease" : "KingRingRelease");
                    break;
                case KingAttack.Ram:
                    lastRamPosition = brain.Position;
                    ramActive = true;
                    ramHit = false;
                    brain.Motor.MoveStraight(origin + heading * ramDistance, settings.ramSpeed);
                    warning.Show(new Color(1f, .48f, .2f, .58f), .09f);
                    CombatEvents.Cue(brain, "KingRamStart");
                    return;
                case KingAttack.SnowBarrage:
                    barrageActive = patternCount > 0;
                    barrageHit = false;
                    barrageStarted = Time.time;
                    landed = 0;
                    CombatEvents.Cue(brain, "KingBarrageRelease");
                    break;
            }
            AttackResolved?.Invoke(attack);
        }

        public bool AdvanceRam()
        {
            if (!ramActive) return true;

            Vector2 movedTo = brain.Position;
            if (!ramHit && target != null && !target.IsDead)
            {
                Vector2 point = target.transform.position;
                Vector2 travel = movedTo - lastRamPosition;
                float progress = travel.sqrMagnitude > .0001f
                    ? Mathf.Clamp01(Vector2.Dot(point - lastRamPosition, travel) / travel.sqrMagnitude) : 0f;
                Vector2 closest = lastRamPosition + travel * progress;
                float radius = brain.BossSettings.ramHalfWidth;
                if ((closest - point).sqrMagnitude <= radius * radius && brain.Motor.HasLineOfSight(closest, point))
                {
                    ramHit = true;
                    target.TryDamage(brain.BossSettings.ramDamage, closest);
                }
            }
            lastRamPosition = movedTo;
            if (brain.Motor.IsMovingStraight) return false;

            ramActive = false;
            warning.Hide();
            CombatEvents.Cue(brain, "KingRamEnd");
            AttackResolved?.Invoke(KingAttack.Ram);
            return true;
        }

        void AdvanceBarrage()
        {
            var settings = brain.BossSettings;
            float age = Time.time - barrageStarted;
            for (int i = landed; i < patternCount; i++)
            {
                float progress = (age - i * LandingInterval) / FallTime;
                if (progress < 0f) continue;
                if (progress < 1f)
                {
                    SpriteRenderer snow = FallingSprite(i);
                    if (snow != null)
                    {
                        float height = (1f - progress * progress) * 3.5f;
                        snow.transform.position = barrageZones[i] + Vector2.up * height;
                        snow.enabled = true;
                    }
                    continue;
                }

                if (fallingSnow[i] != null) fallingSnow[i].enabled = false;
                pattern[i].Hide();
                landed++;
                if (shockwavePrefab != null)
                    SnowballProjectile.SpawnEffect(shockwavePrefab, barrageZones[i], .58f, .46f, brain.Actor.artwork);
                if (!barrageHit && target != null && !target.IsDead &&
                    ((Vector2)target.transform.position - barrageZones[i]).sqrMagnitude <= settings.barrageRadius * settings.barrageRadius)
                {
                    barrageHit = true;
                    target.TryDamage(settings.barrageDamage, barrageZones[i]);
                }
            }

            if (landed < patternCount) return;
            barrageActive = false;
            HidePatterns();
        }

        SpriteRenderer FallingSprite(int index)
        {
            if (fallingSnow[index] != null) return fallingSnow[index];
            SpriteRenderer source = projectilePrefab != null ? projectilePrefab.Renderer : null;
            if (source == null || source.sprite == null) return null;

            var renderer = new GameObject("Descending Snowball").AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(transform);
            renderer.transform.localScale = Vector3.one * .48f;
            renderer.sprite = source.sprite;
            renderer.sharedMaterial = source.sharedMaterial;
            renderer.color = new Color(.67f, .9f, 1f);
            renderer.sortingLayerID = brain.Actor.artwork.sortingLayerID;
            renderer.sortingOrder = 2800;
            fallingSnow[index] = renderer;
            return renderer;
        }

        void CancelSpecial()
        {
            if (ramActive) brain.Motor.Stop();
            ramActive = false;
            barrageActive = false;
            HidePatterns();
            foreach (var snow in fallingSnow)
                if (snow != null) snow.enabled = false;
        }

        static Vector2 Rotate(Vector2 heading, float degrees)
        {
            float angle = degrees * Mathf.Deg2Rad;
            float sin = Mathf.Sin(angle);
            float cos = Mathf.Cos(angle);
            return new Vector2(cos * heading.x - sin * heading.y, sin * heading.x + cos * heading.y);
        }
    }
}
