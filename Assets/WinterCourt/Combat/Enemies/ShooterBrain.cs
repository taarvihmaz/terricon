using System;
using UnityEngine;
using WinterCourtAnimation;

namespace WinterCourtCombat
{
    public sealed class ShooterBrain : EnemyBrain
    {
        const float MovingActionSpeed = 0.52f;
        const float MovementThreshold = 0.06f;
        const float TacticRefresh = 0.25f;
        const float AdvanceAngleDot = 0.82f;

        [Header("Snow cannon")]
        public SnowballProjectile projectilePrefab;
        public SnowballSettings projectileSettings;
        [Min(0.25f)] public float minimumRange = 2.3f;
        [Min(0.5f)] public float preferredRange = 4f;
        [Min(0.15f)] public float aimSeconds = 0.48f;

        // Muzzle anchors are taken from release frame 9.
        [SerializeField, Tooltip("Muzzle pixels from top left: N, NE, E, SE, S, SW, W, NW.")]
        Vector2[] stationaryMuzzles =
        {
            new Vector2(92, 60), new Vector2(104, 62), new Vector2(104, 65), new Vector2(105, 77),
            new Vector2(43, 74), new Vector2(32, 63), new Vector2(35, 74), new Vector2(31, 59)
        };

        [SerializeField, Tooltip("Moving muzzle pixels from top left: N, NE, E, SE, S, SW, W, NW.")]
        Vector2[] movingMuzzles =
        {
            new Vector2(91, 66), new Vector2(106, 77), new Vector2(101, 66), new Vector2(103, 76),
            new Vector2(57, 69), new Vector2(42, 80), new Vector2(47, 72), new Vector2(34, 64)
        };

        Vector2 moveGoal;
        Vector2 retreatGoal;
        Vector2 firingLaneGoal;
        Vector2 shotTarget;
        Vector2 lateralGoal;
        float nextRetreatCheck;
        float nextFiringLaneCheck;
        float nextShotTime;
        float lateralUntil;
        int shotsAtPosition;
        bool canRetreat;
        bool hasFiringLane;
        bool movingAim;
        bool shotMarkerConsumed;

        public bool IsLoaded { get; private set; } = true;
        public event Action<SnowballProjectile> ProjectileFired;
        public event Action<ShooterBrain> Reloaded;

        protected override void Think()
        {
            switch (State)
            {
                case EnemyState.Aim:
                    AimAtTarget();
                    return;
                case EnemyState.Attack:
                    return;
                case EnemyState.Reload:
                    ContinueMovingAction("MoveReload", "Reload");
                    return;
                default:
                    ChoosePosition();
                    return;
            }
        }

        void ChoosePosition()
        {
            if (!IsLoaded)
            {
                StartReload();
                return;
            }

            if (!HasTarget)
            {
                StandBy();
                return;
            }

            if (Time.time < lateralUntil && (lateralGoal - Position).sqrMagnitude > .16f)
            {
                WalkToward(lateralGoal);
                return;
            }

            if (TargetVisible && shotsAtPosition >= 2)
            {
                shotsAtPosition = 0;
                if (Motor.TryFlank(HeadingToTarget, 1.7f, .17f, out lateralGoal))
                {
                    lateralUntil = Time.time + 1.35f;
                    WalkToward(lateralGoal);
                    return;
                }
            }

            if (TargetDistance < Mathf.Min(minimumRange, Settings.attackRange) && TryRetreat())
                return;

            if (!TargetVisible || TargetDistance > Settings.attackRange)
            {
                Enter(EnemyState.Chase, "Walk");
                WalkToward(TargetPosition);
                return;
            }

            if (!CanAttack || Time.time < nextShotTime)
            {
                StandBy();
                return;
            }

            if (!CanReachTargetFromMuzzle(false))
            {
                if (!TryClearFiringLane()) StandBy();
                return;
            }

            movingAim = TargetDistance > preferredRange + 0.55f && CanStepTowardTarget();
            Enter(EnemyState.Aim, movingAim ? "AimWalk" : "Aim", faceTarget: true);
            if (!movingAim) StopMoving();
        }

        void StandBy()
        {
            StopMoving();
            Enter(EnemyState.Idle, "Idle", faceTarget: HasTarget);
        }

        bool TryRetreat()
        {
            if (Time.time >= nextRetreatCheck)
            {
                nextRetreatCheck = Time.time + TacticRefresh;
                Vector2 away = -HeadingToTarget;
                if (away.sqrMagnitude < 0.001f) away = -Forward;
                Vector2 side = new Vector2(away.y, -away.x);
                canRetreat = SetRetreatGoal((away + side).normalized) ||
                    SetRetreatGoal((away - side).normalized) || SetRetreatGoal(away);
            }

            if (!canRetreat) return false;
            Enter(EnemyState.Chase, "Walk");
            WalkToward(retreatGoal);
            return true;
        }

        bool SetRetreatGoal(Vector2 away)
        {
            Vector2 goal = Position + away * 1.25f;
            if (!Motor.IsWalkable(goal) || !Motor.HasLineOfSight(goal)) return false;
            retreatGoal = goal;
            return true;
        }

        bool TryClearFiringLane()
        {
            if (Time.time >= nextFiringLaneCheck)
            {
                nextFiringLaneCheck = Time.time + TacticRefresh;
                Vector2 heading = HeadingToTarget;
                var sideStep = new Vector2(heading.y, -heading.x) * 0.95f;
                hasFiringLane = SetFiringLaneGoal(Position + sideStep) || SetFiringLaneGoal(Position - sideStep);
            }

            if (!hasFiringLane) return false;
            Enter(EnemyState.Chase, "Walk");
            WalkToward(firingLaneGoal);
            return true;
        }

        bool SetFiringLaneGoal(Vector2 goal)
        {
            if (!Motor.IsWalkable(goal) || !Motor.HasLineOfSight(goal)) return false;
            var heading = DirectionalActor.SelectDirection(TargetPosition - goal, Actor.Facing, Actor.facingHysteresis);
            Vector2 muzzle = (Vector2)MuzzlePosition(heading, false) + goal - Position;
            if (!Motor.HasLineOfSight(muzzle, AimPoint)) return false;
            firingLaneGoal = goal;
            return true;
        }

        void AimAtTarget()
        {
            if (!HasTarget || !TargetVisible || TargetDistance > Settings.attackRange + 0.1f ||
                (TargetDistance < minimumRange && TryRetreat()))
            {
                if (State == EnemyState.Aim) StandBy();
                return;
            }

            if (movingAim && TargetDistance > preferredRange && CanStepTowardTarget())
            {
                Motor.MoveToward(Position + HeadingToTarget, Settings.moveSpeed * MovingActionSpeed);
                FaceTarget();
                if (StateAge > 0.18f && !IsMovingForward(HeadingToTarget))
                    UseStationaryAim();
            }
            else if (movingAim)
            {
                UseStationaryAim();
            }
            else
            {
                FaceTarget();
                StopMoving();
            }

            if (StateAge < aimSeconds || !CanAttack || Time.time < nextShotTime) return;

            if (movingAim)
            {
                UseStationaryAim();
                return;
            }
            if (!CanReachTargetFromMuzzle(false))
            {
                StandBy();
                return;
            }

            shotTarget = AimPoint;
            shotMarkerConsumed = false;
            BeginAttack("Fire");
        }

        void UseStationaryAim()
        {
            movingAim = false;
            StopMoving();
            Actor.PlayAction("Aim", preservePhase: true, keepSequence: true);
        }

        bool CanStepTowardTarget()
        {
            Vector2 next = Position + HeadingToTarget * 0.8f;
            return Motor.IsWalkable(next) && Motor.HasLineOfSight(next);
        }

        bool IsMovingForward(Vector2 heading) => Vector2.Dot(Motor.Velocity, heading) > MovementThreshold;

        bool CanReachTargetFromMuzzle(bool moving)
        {
            var direction = DirectionalActor.SelectDirection(HeadingToTarget, Actor.Facing, Actor.facingHysteresis);
            return Motor.HasLineOfSight(MuzzlePosition(direction, moving), AimPoint);
        }

        void ContinueMovingAction(string movingClip, string stationaryClip)
        {
            if (Actor.CurrentAction != movingClip) return;

            if (StateAge > 0.14f && Vector2.Dot(Motor.Velocity, Forward) <= MovementThreshold)
            {
                StopMoving();
                Actor.PlayAction(stationaryClip, preservePhase: true, keepSequence: true);
                return;
            }

            Motor.MoveToward(moveGoal, Settings.moveSpeed * MovingActionSpeed);
        }

        void StartReload()
        {
            bool moving = HasTarget && TargetVisible && TargetDistance > preferredRange + 0.45f &&
                Vector2.Dot(HeadingToTarget, Forward) > AdvanceAngleDot && CanStepTowardTarget();
            moveGoal = Position + Forward;
            Enter(EnemyState.Reload, moving ? "MoveReload" : "Reload");
            if (moving) Motor.MoveToward(moveGoal, Settings.moveSpeed * MovingActionSpeed);
            else StopMoving();
        }

        protected override void OnSignal(string signal)
        {
            if (State == EnemyState.Attack && signal == "projectile_spawn")
                FireProjectile();
            else if (State == EnemyState.Reload && signal == "reload_done" && !IsLoaded)
            {
                IsLoaded = true;
                Reloaded?.Invoke(this);
            }
        }

        void FireProjectile()
        {
            if (shotMarkerConsumed || !IsLoaded) return;
            shotMarkerConsumed = true;
            if (Health.IsDead || !HasTarget || projectilePrefab == null || projectileSettings == null) return;

            Vector3 muzzle = MuzzlePosition(Actor.Facing, Actor.CurrentAction == "MoveFire");
            Vector2 heading = shotTarget - (Vector2)muzzle;
            if (heading.sqrMagnitude < 0.001f || !Motor.HasLineOfSight(muzzle, shotTarget)) return;

            IsLoaded = false;
            shotsAtPosition++;
            nextShotTime = Time.time + Settings.attackInterval;
            SnowballProjectile projectile = Instantiate(projectilePrefab, muzzle, Quaternion.identity);
            projectile.Launch(transform, heading, projectileSettings, Actor, onlyDamageTarget: TargetHealth,
                damageOverride: Settings.damage);
            ProjectileFired?.Invoke(projectile);
        }

        protected override void OnClipFinished(string action)
        {
            if (State == EnemyState.Attack)
            {
                if (IsLoaded) Recover();
                else StartReload();
            }
            else if (State == EnemyState.Reload)
            {
                Recover();
            }
            else
            {
                base.OnClipFinished(action);
            }
        }

        public Vector3 MuzzlePosition(Direction8 direction, bool moving)
        {
            Vector2[] anchors = moving ? movingMuzzles : stationaryMuzzles;
            int index = (int)direction;
            Vector2 pixel = anchors != null && index >= 0 && index < anchors.Length ? anchors[index] : new Vector2(72, 70);
            SpriteRenderer renderer = Actor.artwork;
            Sprite sprite = renderer != null ? renderer.sprite : null;
            if (sprite == null) return transform.TransformPoint(new Vector3(0f, 1.55f));

            var origin = new Vector2(sprite.pivot.x, sprite.rect.height - sprite.pivot.y);
            var offset = (pixel - origin) / sprite.pixelsPerUnit;
            return renderer.transform.TransformPoint(new Vector3(offset.x, -offset.y));
        }
    }
}
