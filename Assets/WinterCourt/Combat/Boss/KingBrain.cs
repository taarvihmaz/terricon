using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using WinterCourtAnimation;

namespace WinterCourtCombat
{
    [DisallowMultipleComponent]
    public sealed class KingBrain : EnemyBrain, IIncomingDamageModifier
    {
        const int ReinforcementsPerWave = 2;
        const float SpawnClearance = 0.65f;
        static readonly KingAttack[] FirstPhase =
        {
            KingAttack.Punch, KingAttack.GroundSlam, KingAttack.RangedShot, KingAttack.FanVolley, KingAttack.Ram
        };
        static readonly KingAttack[] SecondPhase =
        {
            KingAttack.RingVolley, KingAttack.Punch, KingAttack.SnowBarrage, KingAttack.FanVolley,
            KingAttack.Ram, KingAttack.GroundSlam, KingAttack.RangedShot
        };

        [SerializeField] KingBossSettings bossSettings;
        [SerializeField] GameObject reinforcementPrefab;
        [SerializeField] GameObject phaseEffectPrefab;
        [SerializeField] GameObject defeatEffectPrefab;

        readonly List<EnemyBrain> reinforcements = new List<EnemyBrain>();
        readonly Collider2D[] spawnOverlaps = new Collider2D[16];
        readonly float[] nextAttackByMove = new float[7];

        KingAttacks attacks;
        Transform reinforcementGroup;
        Vector2 committedHeading;
        float windupDuration;
        float nextStagger;
        float nextReinforcement;
        int attackCursor;
        bool hasUsedAttack;
        bool heavyRecovery;

        public KingBossSettings BossSettings => bossSettings;
        public KingAttack CurrentAttack { get; private set; }
        public int Phase { get; private set; } = 1;
        public bool IsEngaged { get; private set; }
        public bool IsDefeated { get; private set; }
        public int TotalReinforcements { get; private set; }
        public int LivingReinforcements
        {
            get
            {
                int living = 0;
                foreach (var reinforcement in reinforcements)
                    if (reinforcement != null && !reinforcement.Health.IsDead) living++;
                return living;
            }
        }

        public event Action<KingBrain> PhaseChanged;
        public event Action<KingBrain> Defeated;

        public void Reveal()
        {
            if (!IsEngaged && !Health.IsDead) Activate();
        }

        KingAttacks Attacks => attacks != null ? attacks : attacks = GetComponent<KingAttacks>();
        bool IsHeavyRecovery => State == EnemyState.Recovery && heavyRecovery;
        float PhaseFrequency => Phase == 2 ? Mathf.Max(1f, bossSettings.phaseAttackFrequencyMultiplier) : 1f;
        protected override bool ShouldActivate => bossSettings != null && base.ShouldActivate;
        protected override bool ShowDamageHealthBar => false;
        protected override float AttackInterval => base.AttackInterval / PhaseFrequency;
        protected override float RecoveryDuration
        {
            get
            {
                float duration = IsHeavyRecovery ? bossSettings.slamRecoveryDuration : base.RecoveryDuration;
                return Phase == 2 ? duration * bossSettings.phaseRecoveryMultiplier : duration;
            }
        }

        protected override void Think()
        {
            if (bossSettings == null || State == EnemyState.PhaseShift || State == EnemyState.Stagger) return;

            if (TargetHealth != null && TargetHealth.IsDead)
            {
                Attacks?.Cancel();
                StopMoving();
                Enter(EnemyState.Idle, "Idle");
                return;
            }

            if (State == EnemyState.PrepareAttack)
            {
                if (StateAge < windupDuration) return;
                if (!BeginAttack(AttackClip(CurrentAttack), committedHeading)) Recover();
                else if (CurrentAttack == KingAttack.Ram) Attacks?.HandleAnimationSignal("ram_start");
                return;
            }

            if (State == EnemyState.Attack)
            {
                if (CurrentAttack == KingAttack.Ram && (Attacks == null || Attacks.AdvanceRam())) Recover();
                if (CurrentAttack == KingAttack.RingVolley && Actor.NormalizedTime >= .54f)
                    Attacks?.HandleAnimationSignal("ring_release");
                return;
            }
            if (!HasTarget)
            {
                StopMoving();
                Enter(EnemyState.Idle, "Idle");
                return;
            }

            if (Attacks != null && Attacks.HasActiveImpact) return;
            TrySummon();
            if (TargetVisible && CanAttack && SelectAttack(out var attack))
            {
                PrepareAttack(attack);
                return;
            }

            if (TargetVisible && TargetDistance <= bossSettings.punchRange * 0.88f)
            {
                StopMoving();
                Enter(EnemyState.Idle, "Idle", faceTarget: true);
                return;
            }

            WalkToward(TargetPosition);
        }

        bool SelectAttack(out KingAttack attack)
        {
            KingAttack[] cycle = Phase == 1 ? FirstPhase : SecondPhase;
            float distance = TargetDistance;
            for (int offset = 0; offset < cycle.Length; offset++)
            {
                int index = (attackCursor + offset) % cycle.Length;
                KingAttack candidate = cycle[index];
                if ((hasUsedAttack && candidate == CurrentAttack) || Time.time < nextAttackByMove[(int)candidate] ||
                    !InMoveRange(candidate, distance)) continue;

                attackCursor = (index + 1) % cycle.Length;
                attack = candidate;
                return true;
            }

            attack = CurrentAttack;
            return Time.time >= nextAttackByMove[(int)attack] && InMoveRange(attack, distance);
        }

        bool InMoveRange(KingAttack move, float distance) => move switch
        {
            KingAttack.Punch => distance <= bossSettings.punchRange,
            KingAttack.GroundSlam => distance >= bossSettings.slamMinimumRange && distance <= bossSettings.slamRadius,
            KingAttack.RangedShot => distance <= bossSettings.rangedRange,
            KingAttack.FanVolley => distance >= 3.1f && distance <= bossSettings.rangedRange,
            KingAttack.RingVolley => distance <= bossSettings.slamRadius + 3f,
            KingAttack.Ram => distance >= 3f && distance <= bossSettings.ramRange + 1.5f &&
                Motor.ClearStraightDistance(HeadingToTarget, bossSettings.ramRange) >= 2.2f,
            _ => distance > 2.2f && distance <= bossSettings.barrageRange
        };

        static string AttackClip(KingAttack attack) => attack switch
        {
            KingAttack.FanVolley or KingAttack.SnowBarrage => "RangedShot",
            KingAttack.RingVolley => "PhaseShift",
            KingAttack.Ram => "Walk",
            _ => attack.ToString()
        };

        void PrepareAttack(KingAttack attack)
        {
            StopMoving();
            if (!Enter(EnemyState.PrepareAttack, "Idle", faceTarget: true)) return;

            CurrentAttack = attack;
            Vector2 heading = HeadingToTarget;
            committedHeading = heading.sqrMagnitude > 0f ? heading : Forward;
            (string marker, string cue, float duration, float fallbackImpact) = attack switch
            {
                KingAttack.Punch => ("damage", "punch_windup", bossSettings.punchWindup, 0.4f),
                KingAttack.GroundSlam => ("ground_slam", "slam_windup", bossSettings.slamWindup, 13f / 24f),
                KingAttack.FanVolley => ("projectile_spawn", "fan_windup", bossSettings.fanWindup, .5f),
                KingAttack.RingVolley => ("ring_release", "ring_windup", bossSettings.ringWindup, .54f),
                KingAttack.Ram => ("ram_start", "ram_windup", bossSettings.ramWindup, 0f),
                KingAttack.SnowBarrage => ("projectile_spawn", "barrage_windup", bossSettings.barrageWindup, .5f),
                _ => ("projectile_spawn", "ranged_windup", bossSettings.rangedWindup, 0.5f)
            };
            windupDuration = duration;
            AnimationClip clip = Actor.GetClip(AttackClip(attack), Actor.Facing);
            float impact = fallbackImpact;
            if (clip != null)
                foreach (AnimationEvent animationEvent in clip.events)
                    if (DirectionalActor.CanonicalSignal(animationEvent.stringParameter) == marker)
                    {
                        impact = animationEvent.time;
                        break;
                    }

            float playback = Mathf.Max(0.1f, Actor.animator.speed);
            Attacks?.BeginWindup(attack, committedHeading, TargetPosition, windupDuration + impact / playback);
            CombatEvents.Cue(this, cue);
        }

        protected override void OnSignal(string signal)
        {
            if (State == EnemyState.Attack) Attacks?.HandleAnimationSignal(signal);
        }

        protected override bool ShouldReactToHit() => State == EnemyState.Idle || State == EnemyState.Chase;

        public float ModifyDamage(float amount, Vector2? sourcePosition) => IsHeavyRecovery || State == EnemyState.Stagger
            ? amount * bossSettings.recoveryDamageMultiplier : amount;

        protected override bool HandleSpecialDamage(Health health)
        {
            if (bossSettings == null) return false;
            if (Phase == 1 && health.CurrentHealth <= health.MaxHealth * bossSettings.phaseHealthFraction)
            {
                StopMoving();
                return Enter(EnemyState.PhaseShift, "PhaseShift");
            }

            if (IsHeavyRecovery && Time.time >= nextStagger)
            {
                StopMoving();
                if (!Enter(EnemyState.Stagger, "Stagger")) return false;
                nextStagger = Time.time + bossSettings.staggerCooldown;
                return true;
            }

            return false;
        }

        protected override void OnStateEntered(EnemyState previous)
        {
            if ((previous == EnemyState.Attack || previous == EnemyState.PrepareAttack && State != EnemyState.Attack) &&
                State != EnemyState.PhaseShift && State != EnemyState.Death)
                Attacks?.EndAttack();
            heavyRecovery = State == EnemyState.Recovery && previous == EnemyState.Attack &&
                CurrentAttack is KingAttack.GroundSlam or KingAttack.Ram or KingAttack.SnowBarrage;

            switch (State)
            {
                case EnemyState.Activate:
                    Engage();
                    break;
                case EnemyState.Attack:
                    hasUsedAttack = true;
                    float cooldown = CurrentAttack switch
                    {
                        KingAttack.GroundSlam => bossSettings.slamCooldown,
                        KingAttack.RangedShot => bossSettings.rangedCooldown,
                        KingAttack.FanVolley => bossSettings.fanCooldown,
                        KingAttack.RingVolley => bossSettings.ringCooldown,
                        KingAttack.Ram => bossSettings.ramCooldown,
                        KingAttack.SnowBarrage => bossSettings.barrageCooldown,
                        _ => AttackInterval * PhaseFrequency
                    };
                    nextAttackByMove[(int)CurrentAttack] = Time.time + cooldown / PhaseFrequency;
                    break;
                case EnemyState.PhaseShift:
                    Attacks?.Cancel();
                    Engage();
                    Phase = 2;
                    attackCursor = 0;
                    if (phaseEffectPrefab != null) SpawnEffect(phaseEffectPrefab, Position, 1.2f, 1f);
                    PhaseChanged?.Invoke(this);
                    CombatEvents.ChangedBossPhase(this);
                    break;
                case EnemyState.Death:
                    Attacks?.Cancel();
                    if (reinforcementGroup != null)
                    {
                        reinforcementGroup.gameObject.SetActive(false);
                        Destroy(reinforcementGroup.gameObject);
                    }
                    break;
            }
        }

        void Engage()
        {
            if (IsEngaged) return;
            IsEngaged = true;
            CombatEvents.ActivatedBoss(this);
        }

        protected override void OnClipFinished(string action)
        {
            if (State == EnemyState.PhaseShift && action == "PhaseShift")
            {
                nextReinforcement = Time.time + bossSettings.firstReinforcementDelay;
                Enter(EnemyState.Idle, "Idle");
                return;
            }

            if (State == EnemyState.Stagger && action == "Stagger")
            {
                Enter(EnemyState.Idle, "Idle");
                return;
            }

            if (State == EnemyState.Death && action == "Death" && !IsDefeated)
            {
                IsDefeated = true;
                if (defeatEffectPrefab != null) SpawnEffect(defeatEffectPrefab, Position, 1.25f, 1f);
                if (TargetHealth != null && !TargetHealth.IsDead)
                    Target.GetComponentInChildren<OrbiAnimationDriver>()?.Perform("Victory");
                Defeated?.Invoke(this);
                CombatEvents.DefeatedBoss(this);
            }

            base.OnClipFinished(action);
        }

        void TrySummon()
        {
            if (Phase != 2 || reinforcementPrefab == null || Time.time < nextReinforcement ||
                TotalReinforcements + ReinforcementsPerWave > bossSettings.maxTotalReinforcements ||
                LivingReinforcements + ReinforcementsPerWave > bossSettings.maxLivingReinforcements)
                return;

            Vector2 toward = HeadingToTarget;
            if (toward.sqrMagnitude == 0f) toward = Forward;
            Vector2 side = new Vector2(-toward.y, toward.x);
            if (!FindSpawnPoint(side, null, out var first) || !FindSpawnPoint(-side, first, out var second))
            {
                nextReinforcement = Time.time + 1f;
                return;
            }

            if (reinforcementGroup == null)
            {
                var group = new GameObject("King Reinforcements");
                SceneManager.MoveGameObjectToScene(group, gameObject.scene);
                reinforcementGroup = group.transform;
            }

            SpawnReinforcement(first);
            SpawnReinforcement(second);
            nextReinforcement = Time.time + bossSettings.reinforcementInterval;
            CombatEvents.Cue(this, "summon");
        }

        bool FindSpawnPoint(Vector2 side, Vector2? reserved, out Vector2 point)
        {
            float startAngle = Mathf.Atan2(side.y, side.x);
            var localPhysics = gameObject.scene.GetPhysicsScene2D();
            var filter = ContactFilter2D.noFilter;
            for (int i = 0; i < 8; i++)
            {
                float angle = startAngle + i * Mathf.PI / 4f;
                point = Position + bossSettings.reinforcementRadius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                if (!Motor.IsWalkable(point) || (point - TargetPosition).sqrMagnitude < 1f ||
                    (reserved.HasValue && (point - reserved.Value).sqrMagnitude < 1f)) continue;

                int count = localPhysics.OverlapCircle(point, SpawnClearance, filter, spawnOverlaps);
                bool occupied = false;
                for (int result = 0; result < count; result++)
                {
                    var health = spawnOverlaps[result].GetComponentInParent<Health>();
                    if (health == null || health.IsDead || health.gameObject.scene != gameObject.scene) continue;
                    occupied = true;
                    break;
                }

                if (!occupied) return true;
            }

            point = default;
            return false;
        }

        void SpawnReinforcement(Vector2 point)
        {
            GameObject instance = Instantiate(reinforcementPrefab, point, Quaternion.identity, reinforcementGroup);
            reinforcements.Add(instance.GetComponent<EnemyBrain>());
            TotalReinforcements++;
        }
    }
}
