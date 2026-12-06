using System.Collections.Generic;
using UnityEngine;

namespace WinterCourtCombat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
    public sealed class EnemyMotor : MonoBehaviour
    {
        const float Skin = 0.025f;
        const float WaypointTolerance = 0.07f;
        const float GoalRefreshDistance = 0.55f;
        const float StuckReplanSeconds = 0.35f;
        const float KnockbackDecay = 12f;
        static readonly float[] DetourAngles = { 35f, -35f, 65f, -65f, 90f, -90f };
        static readonly float[] ApproachAngles = { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f };
        static int nextGroup;

        readonly List<Vector2> path = new List<Vector2>(12);
        EnemyNavigation navigation;
        Rigidbody2D body;
        CircleCollider2D footprint;
        Vector2 destination;
        Vector2 plannedDestination;
        Vector2 knockback;
        Vector2 reservedTarget;
        Vector2 reservedApproach;
        float requestedSpeed;
        float slowScale = 1f;
        double slowUntil;
        float timeStuck;
        float searchInterval;
        Vector2 footprintOffset;
        double nextSearch;
        double reservationExpires;
        double nextApproachChoice;
        int waypoint;
        int preferredSide;
        bool movingRequested;
        bool straightMove;

        public Vector2 Position => body != null ? body.position + footprintOffset : (Vector2)transform.position;
        public Vector2 Velocity { get; private set; }
        public bool IsSlowed => slowScale < 1f && Time.timeAsDouble < slowUntil;
        public bool IsMovingStraight => straightMove;
        public IReadOnlyList<Vector2> Path => path;
        public float WorldRadius { get; private set; } = 0.3f;
        float SweepRadius => Mathf.Max(0.05f, WorldRadius) + Skin;
        bool HasFootprint => footprint != null && footprint.enabled && isActiveAndEnabled;

        void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            footprint = GetComponent<CircleCollider2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0;
            body.constraints = RigidbodyConstraints2D.FreezeRotation;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            footprint.isTrigger = true;
            CacheFootprint();

            int group = nextGroup++ & 15;
            searchInterval = 0.22f + group * 0.008f;
            preferredSide = group % 2 == 0 ? 1 : -1;
        }

        void OnEnable()
        {
            navigation = EnemyNavigation.For(gameObject.scene);
            navigation.Register(this);
        }

        void OnDisable()
        {
            Stop();
            knockback = Vector2.zero;
            Velocity = Vector2.zero;
            slowScale = 1f;
            slowUntil = 0;
            navigation?.Unregister(this);
        }

        public void MoveToward(Vector2 point, float speed)
        {
            if (!float.IsFinite(point.x) || !float.IsFinite(point.y) || !float.IsFinite(speed) || speed <= 0)
            {
                Stop();
                return;
            }
            destination = point;
            requestedSpeed = speed;
            movingRequested = true;
            straightMove = false;
        }

        public float ClearStraightDistance(Vector2 heading, float limit)
        {
            if (navigation == null || heading.sqrMagnitude < 0.001f || limit <= 0f) return 0f;
            Vector2 from = Position;
            if (navigation.CanTraverse(from, from + heading * limit, SweepRadius)) return limit;

            float clear = 0f;
            float blocked = limit;
            for (int i = 0; i < 8; i++)
            {
                float middle = (clear + blocked) * .5f;
                if (navigation.CanTraverse(from, from + heading * middle, SweepRadius)) clear = middle;
                else blocked = middle;
            }
            return Mathf.Max(0f, clear - Skin);
        }

        public void MoveStraight(Vector2 point, float speed)
        {
            Stop();
            if (speed <= 0f || (point - Position).sqrMagnitude <= WaypointTolerance * WaypointTolerance) return;
            destination = point;
            requestedSpeed = speed;
            knockback = Vector2.zero;
            straightMove = true;
        }

        public void Stop()
        {
            movingRequested = false;
            straightMove = false;
            requestedSpeed = 0;
            timeStuck = 0;
            waypoint = 0;
            if (path.Count > 0) path.Clear();
            nextSearch = 0;
            Velocity = Vector2.zero;
            reservationExpires = nextApproachChoice = 0;
        }

        internal void ApplySlow(float fraction, float duration)
        {
            if (fraction <= 0f || duration <= 0f || !float.IsFinite(fraction) || !float.IsFinite(duration))
                return;

            float scale = Mathf.Clamp(1f - fraction, 0.2f, 1f);
            double expires = Time.timeAsDouble + Mathf.Min(duration, 4f);
            if (IsSlowed)
            {
                slowScale = Mathf.Min(slowScale, scale);
                slowUntil = System.Math.Max(slowUntil, expires);
            }
            else
            {
                slowScale = scale;
                slowUntil = expires;
            }
        }

        public void ApplyKnockback(Vector2 velocity)
        {
            if (float.IsFinite(velocity.x) && float.IsFinite(velocity.y))
                knockback = Vector2.ClampMagnitude(velocity, 8f);
        }

        public bool HasLineOfSight(Vector2 point) => HasLineOfSight(Position, point);
        public bool HasLineOfSight(Vector2 from, Vector2 point) =>
            EnemyNavigation.For(gameObject.scene).ClearSight(from, point);

        public bool IsWalkable(Vector2 point) => EnemyNavigation.For(gameObject.scene).CanStand(point, SweepRadius);
        public bool CanStepTo(Vector2 point) => navigation != null && navigation.CanTraverse(Position, point, SweepRadius);

        public bool TryFlank(Vector2 toward, float sideways, float retreat, out Vector2 point)
        {
            if (toward.sqrMagnitude < .001f)
            {
                point = Position;
                return false;
            }

            Vector2 right = new Vector2(toward.y, -toward.x) * (sideways * preferredSide);
            Vector2 behind = Position - toward * retreat;
            point = behind + right;
            if (CanStepTo(point)) return true;
            point = behind - right;
            return CanStepTo(point);
        }

        public Vector2 GetApproachPoint(Vector2 target, float radius)
        {
            if (!float.IsFinite(radius) || radius <= 0 || navigation == null) return target;
            double now = Time.timeAsDouble;
            if (now < nextApproachChoice && (target - reservedTarget).sqrMagnitude < 0.09f)
                return reservedApproach;

            Vector2 radial = (Position - target).normalized;
            if (radial == Vector2.zero) radial = preferredSide * Vector2.right;
            reservedTarget = target;
            nextApproachChoice = now + searchInterval;
            reservedApproach = target;
            reservationExpires = 0;

            // Reserve outer slots when the inner ring is full.
            for (int ring = 0; ring < 2; ring++)
            foreach (float angle in ApproachAngles)
            {
                float radians = angle * preferredSide * Mathf.Deg2Rad;
                float sin = Mathf.Sin(radians);
                float cos = Mathf.Cos(radians);
                Vector2 side = new Vector2(radial.x * cos - radial.y * sin, radial.x * sin + radial.y * cos);
                Vector2 candidate = target + side * (radius + ring * (WorldRadius * 2f + 0.2f));
                if (!ApproachUnoccupied(candidate, now) || !navigation.CanStand(candidate, SweepRadius)) continue;
                reservedApproach = candidate;
                reservationExpires = now + searchInterval + 0.2;
                return reservedApproach;
            }

            return target;
        }

        bool ApproachUnoccupied(Vector2 candidate, double now)
        {
            var neighbors = navigation.Motors;
            for (int i = 0; i < neighbors.Count; i++)
            {
                EnemyMotor other = neighbors[i];
                if (other == this || !other.HasFootprint) continue;
                float gap = WorldRadius + other.WorldRadius + 0.08f;
                float gapSquared = gap * gap;
                if ((candidate - other.Position).sqrMagnitude < gapSquared ||
                    now < other.reservationExpires && (candidate - other.reservedApproach).sqrMagnitude < gapSquared)
                    return false;
            }
            return true;
        }

        public void RefreshNavigation()
        {
            EnemyNavigation.For(gameObject.scene).Invalidate(immediate: true);
            waypoint = 0;
            path.Clear();
            nextSearch = 0;
        }

        void FixedUpdate()
        {
            Velocity = Vector2.zero;
            if (body.linearVelocity != Vector2.zero) body.linearVelocity = Vector2.zero;
            if (!HasFootprint || navigation == null) return;
            CacheFootprint();
            float deltaTime = Time.fixedDeltaTime;
            Vector2 position = Position;
            if (straightMove)
            {
                Vector2 next = Vector2.MoveTowards(position, destination, requestedSpeed * deltaTime);
                if (!navigation.CanTraverse(position, next, SweepRadius))
                {
                    straightMove = false;
                    return;
                }

                body.MovePosition(body.position + next - position);
                Velocity = (next - position) / deltaTime;
                straightMove = next != destination;
                return;
            }
            Vector2 walking = movingRequested ? WalkingStep(position, deltaTime) : Vector2.zero;
            Vector2 displaced = knockback * deltaTime;
            knockback = Vector2.Lerp(knockback, Vector2.zero, deltaTime * KnockbackDecay);
            if (knockback.sqrMagnitude < 0.001f) knockback = Vector2.zero;
            Vector2 displacement = walking + displaced;
            if (displacement.sqrMagnitude < 0.000001f) return;

            Vector2 accepted = ChooseStep(position, displacement, walking.sqrMagnitude > 0.000001f);
            if (accepted.sqrMagnitude > 0.000001f)
            {
                body.MovePosition(body.position + accepted);
                Velocity = accepted / deltaTime;
            }

            if (walking.sqrMagnitude > 0.000001f)
            {
                if (Vector2.Dot(accepted, walking) >= walking.sqrMagnitude * 0.22f) timeStuck = 0;
                else timeStuck += deltaTime;
            }
        }

        void CacheFootprint()
        {
            Vector3 scale = transform.lossyScale;
            WorldRadius = footprint.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
            footprintOffset = transform.TransformVector(footprint.offset);
        }

        Vector2 WalkingStep(Vector2 from, float deltaTime)
        {
            if ((destination - from).sqrMagnitude <= WaypointTolerance * WaypointTolerance) return Vector2.zero;
            double now = Time.timeAsDouble;
            bool stuck = timeStuck >= StuckReplanSeconds;
            bool goalChanged = (destination - plannedDestination).sqrMagnitude > GoalRefreshDistance * GoalRefreshDistance;
            if (now >= nextSearch && (path.Count == 0 || waypoint >= path.Count || goalChanged || stuck))
            {
                if (stuck) navigation.Invalidate();
                navigation.FindRoute(from, destination, SweepRadius, path);
                waypoint = 0;
                plannedDestination = destination;
                nextSearch = now + (path.Count == 0 ? 0.5 : searchInterval);
                timeStuck = 0;
            }
            while (waypoint < path.Count && (path[waypoint] - from).sqrMagnitude <= WaypointTolerance * WaypointTolerance)
                waypoint++;
            if (waypoint == path.Count) return Vector2.zero;

            Vector2 aim = path[waypoint] - from;
            float distance = aim.magnitude;
            Vector2 heading = aim / distance;
            Vector2 separation = Separation(from);
            if (separation.sqrMagnitude > 0.0001f)
                heading = (heading + Vector2.ClampMagnitude(separation, 1f) * 0.8f).normalized;
            float speed = IsSlowed ? requestedSpeed * slowScale : requestedSpeed;
            return heading * Mathf.Min(distance, speed * deltaTime);
        }

        Vector2 Separation(Vector2 from)
        {
            Vector2 push = Vector2.zero;
            var player = navigation.PlayerFootprint();
            if (player != null && player.enabled)
            {
                Vector2 person = player.transform.TransformPoint(player.offset);
                Vector3 scale = player.transform.lossyScale;
                float radius = player.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
                push += Repulsion(from, person, radius) * 1.4f;
            }

            var neighbors = navigation.Motors;
            for (int i = 0; i < neighbors.Count; i++)
            {
                EnemyMotor neighbor = neighbors[i];
                if (neighbor == this || !neighbor.HasFootprint) continue;
                push += Repulsion(from, neighbor.Position, neighbor.WorldRadius);
            }
            return push;
        }

        Vector2 Repulsion(Vector2 from, Vector2 other, float otherRadius)
        {
            Vector2 delta = from - other;
            float gap = WorldRadius + otherRadius + 0.18f;
            float squared = delta.sqrMagnitude;
            if (squared >= gap * gap) return Vector2.zero;
            if (squared < 0.00001f) return preferredSide * Vector2.right;
            float distance = Mathf.Sqrt(squared);
            return delta * ((gap - distance) / (distance * 0.18f));
        }

        Vector2 ChooseStep(Vector2 from, Vector2 requested, bool allowDetour)
        {
            if (CanMove(from, requested)) return requested;
            if (!allowDetour) return Vector2.zero;
            foreach (float detour in DetourAngles)
            {
                float angle = detour * preferredSide * Mathf.Deg2Rad;
                float sin = Mathf.Sin(angle);
                float cos = Mathf.Cos(angle);
                Vector2 side = new Vector2(requested.x * cos - requested.y * sin, requested.x * sin + requested.y * cos);
                if (CanMove(from, side)) return side;
            }
            return Vector2.zero;
        }

        bool CanMove(Vector2 from, Vector2 step)
        {
            Vector2 to = from + step;
            if (!navigation.CanTraverse(from, to, SweepRadius)) return false;
            var player = navigation.PlayerFootprint();
            if (player != null && player.enabled)
            {
                Vector2 position = player.transform.TransformPoint(player.offset);
                Vector3 scale = player.transform.lossyScale;
                float radius = player.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
                if (Crowds(from, to, position, radius)) return false;
            }
            var neighbors = navigation.Motors;
            for (int i = 0; i < neighbors.Count; i++)
            {
                EnemyMotor neighbor = neighbors[i];
                if (neighbor == this || !neighbor.HasFootprint) continue;
                if (Crowds(from, to, neighbor.Position, neighbor.WorldRadius)) return false;
            }
            return true;
        }

        bool Crowds(Vector2 from, Vector2 to, Vector2 other, float radius)
        {
            float gap = WorldRadius + radius;
            float next = (to - other).sqrMagnitude;
            return next < gap * gap && next < (from - other).sqrMagnitude;
        }
    }
}
