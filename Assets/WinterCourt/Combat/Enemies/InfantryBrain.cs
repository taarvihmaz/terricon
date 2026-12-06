using UnityEngine;
using UnityEngine.SceneManagement;

namespace WinterCourtCombat
{
    public enum InfantryRole { Alternate, Brawler, SnowballThrower }

    public sealed class InfantryBrain : EnemyBrain
    {
        const float LungeEndPadding = 0.1f;

        [SerializeField, Min(0f)] float warningDuration = 0.12f;
        [SerializeField, Min(0f)] float lungeDistance = 0.38f;
        [SerializeField, Min(0f)] float lungeSpeed = 1.35f;
        [SerializeField, Range(1f, 180f)] float strikeHalfAngle = 55f;
        [SerializeField] InfantryRole role = InfantryRole.Alternate;
        [SerializeField, Min(1f)] float throwRange = 6.5f;
        [SerializeField, Min(.2f)] float throwWindup = .48f;

        static SceneHandle lastInfantryScene;
        static int infantryInScene;

        Vector2 lungeDestination;
        Vector2 throwOrigin;
        Vector2 throwHeading;
        Vector2 flank;
        float flankUntil;
        float nextFlank;
        int throwsFromPosition;
        bool lunging;
        bool throwing;
        float MaximumWindupDistance => Settings.attackRange + Mathf.Max(0f, lungeDistance - LungeEndPadding);
        public bool IsSnowballThrower { get; private set; }
        protected override float AttackInterval => base.AttackInterval * (IsSnowballThrower ? 1.38f : 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRoster()
        {
            lastInfantryScene = default;
            infantryInScene = 0;
        }

        protected override void OnSpawned()
        {
            if (lastInfantryScene != gameObject.scene.handle)
            {
                lastInfantryScene = gameObject.scene.handle;
                infantryInScene = 0;
            }
            IsSnowballThrower = HasThrownSnowballs && (role == InfantryRole.SnowballThrower ||
                role == InfantryRole.Alternate && infantryInScene % 3 == 1);
            infantryInScene++;
        }

        protected override void Think()
        {
            switch (State)
            {
                case EnemyState.Attack:
                    if (lunging)
                        Motor.MoveToward(lungeDestination, lungeSpeed);
                    return;
                case EnemyState.PrepareAttack:
                    if (throwing) PrepareThrow();
                    else PreparePunch();
                    return;
            }

            if (!HasTarget)
            {
                StopMoving();
                Enter(EnemyState.Idle, "Idle");
                return;
            }

            if (IsSnowballThrower && ChooseThrowPosition()) return;

            if (TargetVisible && CanAttack && TargetDistance <= MaximumWindupDistance)
            {
                StopMoving();
                Enter(EnemyState.PrepareAttack, "Idle", faceTarget: true);
                return;
            }

            if (TargetVisible && TargetDistance <= Settings.attackRange)
            {
                StopMoving();
                Enter(EnemyState.Idle, "Idle", faceTarget: true);
                FaceTarget();
                return;
            }

            Enter(EnemyState.Chase, "Walk");
            WalkToward(TargetPosition);
        }

        bool ChooseThrowPosition()
        {
            if (Time.time < flankUntil && (flank - Position).sqrMagnitude > .13f)
            {
                WalkToward(flank);
                return true;
            }

            if (TargetVisible && Time.time >= nextFlank && (throwsFromPosition >= 2 || TargetDistance < 2.45f))
            {
                nextFlank = Time.time + 1.15f;
                float retreat = TargetDistance < 2.45f ? 1.05f : .15f;
                if (Motor.TryFlank(HeadingToTarget, 1.45f, retreat, out flank))
                {
                    throwsFromPosition = 0;
                    flankUntil = Time.time + 1.15f;
                    WalkToward(flank);
                    return true;
                }
            }

            if (!TargetVisible || TargetDistance > throwRange || TargetDistance < 1.35f) return false;
            StopMoving();
            if (!CanAttack)
            {
                Enter(EnemyState.Idle, "Idle", faceTarget: true);
                FaceTarget();
                return true;
            }

            throwOrigin = SnowballOrigin();
            Vector2 point = AimPoint;
            if (!Motor.HasLineOfSight(throwOrigin, point) || !Enter(EnemyState.PrepareAttack, "Idle", faceTarget: true))
                return false;

            throwHeading = (point - throwOrigin).normalized;
            throwing = true;
            ShowThrowWarning(throwOrigin, throwHeading, Vector2.Distance(throwOrigin, point) + .7f, throwWindup + .55f);
            CombatEvents.Cue(this, "SnowballPrepare");
            return true;
        }

        void PrepareThrow()
        {
            if (!HasTarget)
            {
                Enter(EnemyState.Idle, "Idle");
                return;
            }
            if (StateAge >= throwWindup && !BeginAttack("Punch", throwHeading))
                Enter(EnemyState.Idle, "Idle");
        }

        void PreparePunch()
        {
            if (!HasTarget || !TargetVisible || TargetDistance > MaximumWindupDistance)
            {
                Enter(EnemyState.Idle, "Idle");
                return;
            }

            FaceTarget();
            if (StateAge < warningDuration)
                return;

            float advance = Mathf.Clamp(TargetDistance - Settings.attackRange + LungeEndPadding, 0f, lungeDistance);
            bool movingPunch = TargetDistance > Settings.attackRange && advance > 0f;
            Vector2 destination = Position + HeadingToTarget * advance;
            if (!BeginAttack(movingPunch ? "MovePunch" : "Punch"))
            {
                Enter(EnemyState.Idle, "Idle", faceTarget: true);
                return;
            }

            lungeDestination = destination;
            lunging = movingPunch;
        }

        protected override void OnSignal(string signal)
        {
            if (State != EnemyState.Attack || signal != "damage")
                return;

            if (throwing)
            {
                throwing = false;
                ClearWarning();
                ThrowSnowball(throwOrigin, throwHeading);
                throwsFromPosition++;
                return;
            }
            lunging = false;
            StopMoving();
            Strike(Settings.attackRange, strikeHalfAngle);
        }

        protected override void OnStateEntered(EnemyState previous)
        {
            if (State != EnemyState.Attack)
                lunging = false;
            if (State != EnemyState.Attack && State != EnemyState.PrepareAttack)
                throwing = false;
        }
    }
}
