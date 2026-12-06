using UnityEngine;

namespace WinterCourtCombat
{
    public sealed class SnowmanBrain : EnemyBrain
    {
        [SerializeField] SpriteRenderer hiddenArtwork;
        [SerializeField, Tooltip("Approved disguise sprites in N, NE, E, SE, S, SW, W, NW order.")]
        Sprite[] hiddenSprites = new Sprite[8];
        [SerializeField, Min(0f)] float movingAttackTravel = 0.42f;
        [SerializeField, Min(0f), Tooltip("Seconds without a target before hiding again. Zero disables rehiding.")]
        float hideDelay = 4f;
        [SerializeField, Min(.1f)] float throwWindup = .52f;
        [SerializeField, Min(1f)] float throwRange = 4.8f;

        float lostTargetAt = -1;
        float nextThrow;
        bool movingAttack;
        bool throwing;
        Vector2 lungeDestination;
        Vector2 throwOrigin;
        Vector2 throwHeading;

        protected override EnemyState DormantState => EnemyState.Hidden;
        protected override string LocomotionClip => "Move";

        protected override void Think()
        {
            if (State == EnemyState.Hiding)
                return;

            if (State == EnemyState.Attack)
            {
                if (!throwing) PushPlatformThroughWindup();
                return;
            }

            if (State == EnemyState.PrepareAttack)
            {
                if (!HasTarget || StateAge >= throwWindup && !BeginAttack("Attack", throwHeading))
                    Enter(EnemyState.Idle, "Idle");
                return;
            }

            if (!HasTarget)
            {
                WaitWithoutTarget();
                return;
            }

            lostTargetAt = -1;
            if (CanAttack && TryPrepareThrow()) return;

            bool approaching = Vector2.Dot(Motor.Velocity, HeadingToTarget) > 0.15f;
            float movingReach = Settings.attackRange + movingAttackTravel * 0.65f;
            bool inReach = TargetDistance <= Settings.attackRange;
            bool useMovingAttack = movingAttackTravel > 0 && approaching && TargetDistance <= movingReach;
            if (TargetVisible && CanAttack && (inReach || useMovingAttack) &&
                BeginAttack(useMovingAttack ? "MoveAttack" : "Attack"))
            {
                movingAttack = useMovingAttack;
                float travel = Mathf.Clamp(TargetDistance - Settings.attackRange * 0.5f, 0f, movingAttackTravel);
                lungeDestination = Position + LockedForward * travel;
                PushPlatformThroughWindup();
                return;
            }

            if (TargetVisible && inReach)
            {
                StopMoving();
                Enter(EnemyState.Idle, "Idle", faceTarget: true);
            }
            else
                WalkToward(TargetPosition, LocomotionClip);
        }

        bool TryPrepareThrow()
        {
            if (!HasThrownSnowballs || !TargetVisible || Time.time < nextThrow ||
                TargetDistance < Settings.attackRange + .55f || TargetDistance > throwRange)
                return false;

            throwOrigin = SnowballOrigin();
            Vector2 point = AimPoint;
            if (!Motor.HasLineOfSight(throwOrigin, point)) return false;
            StopMoving();
            if (!Enter(EnemyState.PrepareAttack, "Idle", faceTarget: true)) return false;

            throwHeading = (point - throwOrigin).normalized;
            throwing = true;
            ShowThrowWarning(throwOrigin, throwHeading, Vector2.Distance(throwOrigin, point) + .65f, throwWindup + .75f);
            CombatEvents.Cue(this, "SnowballPrepare");
            return true;
        }

        void WaitWithoutTarget()
        {
            StopMoving();
            if (lostTargetAt < 0)
                lostTargetAt = Time.time;

            if (hideDelay > 0 && Time.time - lostTargetAt >= hideDelay)
                Enter(EnemyState.Hiding, "Hide");
            else
                Enter(EnemyState.Idle, "Idle");
        }

        void PushPlatformThroughWindup()
        {
            
            if (movingAttack && (lungeDestination - Position).sqrMagnitude > 0.015f &&
                Motor.HasLineOfSight(lungeDestination))
                Motor.MoveToward(lungeDestination, Settings.moveSpeed * 1.2f);
            else
                StopMoving();
        }

        protected override void OnSignal(string signal)
        {
            if (State != EnemyState.Attack || signal != "damage" ||
                (Actor.CurrentAction != "Attack" && Actor.CurrentAction != "MoveAttack"))
                return;

            if (throwing)
            {
                throwing = false;
                nextThrow = Time.time + 5.3f;
                ClearWarning();
                ThrowSnowball(throwOrigin, throwHeading);
                return;
            }
            movingAttack = false;
            StopMoving();
            Strike(Settings.attackRange);
        }

        protected override void OnClipFinished(string action)
        {
            if (State == EnemyState.Hiding && action == "Hide")
                Enter(EnemyState.Hidden, DormantClip);
            else
                base.OnClipFinished(action);
        }

        protected override void OnStateEntered(EnemyState previous)
        {
            if (State != EnemyState.Attack)
                movingAttack = false;
            if (State != EnemyState.Attack && State != EnemyState.PrepareAttack)
                throwing = false;

            if (State == EnemyState.Activate || State == EnemyState.Hit)
                lostTargetAt = -1;

            if (hiddenArtwork == null)
                return;

            if (State == EnemyState.Hidden)
            {
                int direction = (int)Actor.Facing;
                if (hiddenSprites != null && direction >= 0 && direction < hiddenSprites.Length && hiddenSprites[direction] != null)
                    hiddenArtwork.sprite = hiddenSprites[direction];
            }

            bool showDisguise = State == EnemyState.Hidden && hiddenArtwork.sprite != null;
            hiddenArtwork.enabled = showDisguise;
            Actor.artwork.enabled = !showDisguise;
        }
    }
}
