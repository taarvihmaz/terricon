using UnityEngine;

namespace WinterCourtCombat
{
    public sealed class GuardBrain : EnemyBrain, IIncomingDamageModifier
    {
        const float ClosedForearmsPhase = 8f / 12f;

        [Header("Front guard")]
        [SerializeField, Range(0f, 1f)] float frontalReduction = 0.70f;
        [SerializeField, Range(1f, 89f)] float blockHalfAngle = 55f;
        [SerializeField, Min(0.1f)] float guardDuration = 1.75f;
        [SerializeField, Min(0.1f)] float guardInterval = 4.5f;
        [SerializeField, Min(0f)] float guardRange = 3.5f;

        [Header("Heavy slam")]
        [SerializeField, Min(0f)] float warningDuration = 0.16f;
        [SerializeField, Range(35f, 100f)] float slamHalfAngle = 68f;
        public GameObject impactEffect;

        double nextGuardTime;
        double guardExpires;
        float nextCoverCheck;
        Vector2 coverPosition;
        bool hasCoverPosition;
        bool blockedHit;

        public bool IsBlocking => State switch
        {
            EnemyState.GuardEnter => Actor.NormalizedTime >= ClosedForearmsPhase,
            EnemyState.GuardHold or EnemyState.GuardWalk => Time.timeAsDouble < guardExpires,
            _ => false
        };

        protected override void Think()
        {
            switch (State)
            {
                case EnemyState.GuardEnter:
                case EnemyState.GuardExit:
                case EnemyState.Attack:
                    return;
                case EnemyState.GuardHold:
                case EnemyState.GuardWalk:
                    HoldGuard();
                    return;
                case EnemyState.PrepareAttack:
                    PrepareSlam();
                    return;
            }

            if (!HasTarget)
            {
                StopMoving();
                Enter(EnemyState.Idle, "Idle");
                return;
            }

            bool inAttackRange = TargetVisible && TargetDistance <= Settings.attackRange;
            bool covering = !inAttackRange && TargetVisible && FindCoverPosition();
            bool nearCover = covering && (coverPosition - Position).sqrMagnitude < .35f;
            if (TargetVisible && (TargetDistance <= guardRange || nearCover) && Time.timeAsDouble >= nextGuardTime &&
                (!inAttackRange || !CanAttack))
            {
                StopMoving();
                Enter(EnemyState.GuardEnter, "GuardEnter", faceTarget: true);
                nextGuardTime = Time.timeAsDouble + guardInterval;
                return;
            }

            if (inAttackRange)
            {
                StopMoving();
                Enter(CanAttack ? EnemyState.PrepareAttack : EnemyState.Idle, "Idle", faceTarget: true);
                FaceTarget();
                return;
            }

            if (nearCover)
            {
                StopMoving();
                Enter(EnemyState.Idle, "Idle", faceTarget: true);
                FaceTarget();
            }
            else WalkToward(covering ? coverPosition : TargetPosition);
        }

        bool FindCoverPosition()
        {
            if (Time.time < nextCoverCheck) return hasCoverPosition;
            nextCoverCheck = Time.time + .55f;
            hasCoverPosition = false;
            float closest = 36f;
            var allies = EnemyNavigation.For(gameObject.scene).Motors;
            for (int i = 0; i < allies.Count; i++)
            {
                EnemyMotor ally = allies[i];
                if (ally == Motor || !ally.TryGetComponent(out EnemyBrain guardTarget) || guardTarget.Health.IsDead ||
                    !(guardTarget is ShooterBrain || guardTarget is InfantryBrain { IsSnowballThrower: true }))
                    continue;

                float distance = (ally.Position - Position).sqrMagnitude;
                Vector2 toward = TargetPosition - ally.Position;
                if (distance >= closest || toward.sqrMagnitude < 2.75f * 2.75f) continue;
                Vector2 point = ally.Position + toward.normalized * 1.7f;
                if (!Motor.CanStepTo(point)) continue;

                coverPosition = point;
                closest = distance;
                hasCoverPosition = true;
            }
            return hasCoverPosition;
        }

        void HoldGuard()
        {
            if (!HasTarget || Time.timeAsDouble >= guardExpires)
            {
                StopMoving();
                Enter(EnemyState.GuardExit, "GuardExit");
                return;
            }

            bool covering = FindCoverPosition();
            bool toCover = covering && (coverPosition - Position).sqrMagnitude > .35f;
            if (toCover || !covering && TargetDistance > Settings.attackRange + 0.12f)
            {
                if (State != EnemyState.GuardWalk)
                    Enter(EnemyState.GuardWalk, "GuardHold", faceTarget: true);
                WalkToward(toCover ? coverPosition : TargetPosition, "GuardWalk", faceTarget: true);
                return;
            }

            StopMoving();
            Enter(EnemyState.GuardHold, "GuardHold", faceTarget: true);
            FaceTarget();
        }

        void PrepareSlam()
        {
            if (!HasTarget || !TargetVisible || TargetDistance > Settings.attackRange)
            {
                Enter(EnemyState.Idle, "Idle");
                return;
            }

            FaceTarget();
            if (StateAge < warningDuration)
                return;

            if (BeginAttack("HeavySlam"))
                ShowSectorWarning(Settings.attackRange, slamHalfAngle, 1f);
            else
                Enter(EnemyState.Idle, "Idle", faceTarget: true);
        }

        protected override void OnClipFinished(string action)
        {
            if (State == EnemyState.GuardEnter && action == "GuardEnter")
            {
                guardExpires = Time.timeAsDouble + guardDuration;
                Enter(EnemyState.GuardHold, "GuardHold");
                return;
            }
            if (State == EnemyState.GuardExit && action == "GuardExit")
            {
                Enter(EnemyState.Idle, "Idle");
                return;
            }

            base.OnClipFinished(action);
        }

        protected override void OnSignal(string signal)
        {
            if (State != EnemyState.Attack || signal != "damage")
                return;

            ClearWarning();
            Strike(Settings.attackRange, slamHalfAngle);
            if (impactEffect != null)
            {
                Vector2 contact = Position + LockedForward * Mathf.Min(0.85f, Settings.attackRange * 0.6f);
                SpawnEffect(impactEffect, contact, 0.55f, 0.5f);
            }
        }

        public float ModifyDamage(float amount, Vector2? sourcePosition)
        {
            blockedHit = false;
            if (!IsBlocking || !sourcePosition.HasValue)
                return amount;

            Vector2 incoming = sourcePosition.Value - Position;
            float minimumDot = Mathf.Cos(blockHalfAngle * Mathf.Deg2Rad);
            if (incoming.sqrMagnitude < 0.0001f || Vector2.Dot(Forward, incoming.normalized) < minimumDot)
                return amount;

            blockedHit = true;
            FlashBlock();
            return amount * (1f - frontalReduction);
        }

        protected override bool ShouldReactToHit()
        {
            bool react = !blockedHit;
            blockedHit = false;
            return react;
        }
    }
}
