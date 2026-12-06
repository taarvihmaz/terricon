using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using WinterCourtAnimation;

namespace WinterCourtCombat
{
    public enum EnemyState
    {
        Inactive, Hidden, Activate, Idle, Chase, PrepareAttack, Attack, Recovery, Hit, Death,
        GuardEnter, GuardHold, GuardWalk, GuardExit, Aim, Reload, Hiding, PhaseShift, Stagger
    }

    [DisallowMultipleComponent, RequireComponent(typeof(Health), typeof(EnemyMotor), typeof(DirectionalActor))]
    public abstract class EnemyBrain : MonoBehaviour
    {
        const float SightInterval = 0.12f;
        const float TargetMemory = 5f;
        const int SimultaneousAttacks = 3;

        static readonly Dictionary<SceneHandle, OrbiWalker> Players = new Dictionary<SceneHandle, OrbiWalker>();
        static readonly HashSet<EnemyBrain> Attacking = new HashSet<EnemyBrain>();

        [SerializeField] EnemySettings settings;
        [SerializeField, Min(0f), Tooltip("Seconds to keep the body after Death finishes. Zero keeps it for the scene.")]
        float corpseLifetime;
        [SerializeField] Collider2D[] hitColliders;

        EnemyFeedback feedback;
        bool stateInitialized;
        bool spentStrike;
        float stateSince;
        float lastSeen = float.NegativeInfinity;
        float nextSight;
        float nextLocate;
        float nextAttack;
        float nextHitReaction;

        public EnemySettings Settings => settings;
        public EnemyState State { get; private set; }
        public Health Health { get; private set; }
        public EnemyMotor Motor { get; private set; }
        public DirectionalActor Actor { get; private set; }
        public Transform Target { get; private set; }
        public Health TargetHealth { get; private set; }
        Collider2D targetFootprint;
        public Vector2 Position => Motor.Position;
        public Vector2 TargetPosition => Target != null ? (Vector2)Target.position : Position;
        public Vector2 HeadingToTarget => (TargetPosition - Position).normalized;
        public float TargetDistance => Target != null ? Vector2.Distance(Position, TargetPosition) : float.PositiveInfinity;
        public Vector2 Forward => DirectionVector(Actor.Facing);
        public Vector2 LockedForward { get; private set; }
        public bool TargetVisible { get; private set; }
        public bool HasTarget => TargetHealth != null && !TargetHealth.IsDead && Time.time - lastSeen <= TargetMemory;
        public float StateAge => Time.time - stateSince;
        public bool CanAttack => State != EnemyState.Death && Time.time >= nextAttack;

        protected virtual string DormantClip => "Idle";
        protected virtual EnemyState DormantState => EnemyState.Inactive;
        protected virtual string LocomotionClip => "Walk";
        protected virtual float AwarenessDistance => Settings.detectionRadius;
        protected virtual float ActivationDistance => AwarenessDistance;
        protected virtual bool ShouldActivate => HasTarget && TargetVisible && TargetDistance <= ActivationDistance;
        protected virtual float AttackInterval => Settings.attackInterval;
        protected virtual float RecoveryDuration => Settings.recoveryDuration;
        protected virtual bool ShowDamageHealthBar => true;
        protected bool HasThrownSnowballs => Settings.thrownSnowball != null && Settings.throwSettings != null;
        protected Vector2 AimPoint => targetFootprint != null && targetFootprint.enabled
            ? (Vector2)targetFootprint.bounds.center : TargetPosition;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistries()
        {
            Players.Clear();
            Attacking.Clear();
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        static void OnSceneUnloaded(Scene unloaded) => Players.Remove(unloaded.handle);

        void Awake()
        {
            Health = GetComponent<Health>();
            Motor = GetComponent<EnemyMotor>();
            Actor = GetComponent<DirectionalActor>();
            feedback = GetComponent<EnemyFeedback>();
            if (settings != null)
                Health.ApplyMaxHealth(settings.maxHealth);

            if (hitColliders == null || hitColliders.Length == 0)
                hitColliders = GetComponentsInChildren<Collider2D>();
        }

        void OnEnable()
        {
            Health.Damaged += HandleDamage;
            Health.Died += HandleDeath;
            Actor.AnimationSignal += HandleSignal;
            Actor.ActionFinished += HandleClipFinished;
        }

        void OnDisable()
        {
            Health.Damaged -= HandleDamage;
            Health.Died -= HandleDeath;
            Actor.AnimationSignal -= HandleSignal;
            Actor.ActionFinished -= HandleClipFinished;
            Motor.Stop();
            Attacking.Remove(this);
        }

        void Start()
        {
            if (Settings == null)
            {
                Debug.LogError("Enemy Settings are missing.", this);
                enabled = false;
                return;
            }

            if (Health.IsDead) return;
            nextAttack = Time.time + unchecked((uint)GetEntityId().GetHashCode()) % 10 * 0.035f;
            OnSpawned();
            if (!stateInitialized)
                Enter(Settings.startsInactive ? DormantState : EnemyState.Idle, Settings.startsInactive ? DormantClip : "Idle");
            CombatEvents.Spawned(this);
        }

        void Update()
        {
            if (!stateInitialized || State == EnemyState.Death || Time.timeScale == 0) return;

            ObserveTarget();
            if (State == DormantState)
            {
                if (ShouldActivate) Activate();
                return;
            }

            switch (State)
            {
                case EnemyState.Activate:
                case EnemyState.Hit:
                    return;
                case EnemyState.Recovery:
                    if (StateAge >= RecoveryDuration) Enter(EnemyState.Idle, "Idle");
                    return;
                default:
                    Think();
                    return;
            }
        }

        void ObserveTarget()
        {
            if (Target == null && Time.time >= nextLocate)
            {
                nextLocate = Time.time + 0.5f;
                SceneHandle scene = gameObject.scene.handle;
                if (!Players.TryGetValue(scene, out var player) || player == null)
                {
                    foreach (var candidate in FindObjectsByType<OrbiWalker>())
                        if (candidate.gameObject.scene == gameObject.scene && candidate.GetComponent<Health>() != null)
                        {
                            player = candidate;
                            Players[scene] = player;
                            break;
                        }
                }

                if (player != null)
                {
                    Target = player.transform;
                    TargetHealth = player.GetComponent<Health>();
                    targetFootprint = player.GetComponent<Collider2D>();
                }
            }

            if (TargetHealth == null || TargetHealth.IsDead || TargetDistance > AwarenessDistance + 3f)
            {
                TargetVisible = false;
                lastSeen = float.NegativeInfinity;
                return;
            }

            if (Time.time < nextSight) return;
            nextSight = Time.time + SightInterval;
            TargetVisible = (HasTarget || TargetDistance <= AwarenessDistance) && Motor.HasLineOfSight(TargetPosition);
            if (TargetVisible) lastSeen = Time.time;
        }

        protected abstract void Think();

        protected virtual void OnSpawned() { }
        protected virtual void OnSignal(string signal) { }
        protected virtual void OnStateEntered(EnemyState previous) { }
        protected virtual bool ShouldReactToHit() => true;
        protected virtual bool HandleSpecialDamage(Health health) => false;

        protected virtual void OnClipFinished(string action)
        {
            switch (State)
            {
                case EnemyState.Activate:
                case EnemyState.Hit:
                    Enter(EnemyState.Idle, "Idle");
                    break;
                case EnemyState.Attack:
                    Recover();
                    break;
                case EnemyState.Death:
                    if (corpseLifetime > 0f) Destroy(gameObject, corpseLifetime);
                    break;
            }
        }

        protected bool Enter(EnemyState state, string clip, bool faceTarget = false, Direction8? lockedFacing = null)
        {
            if (stateInitialized && State == EnemyState.Death) return false;

            Direction8 direction = lockedFacing ?? (faceTarget && Target != null
                ? DirectionalActor.SelectDirection(HeadingToTarget, Actor.Facing, Actor.facingHysteresis) : Actor.Facing);
            bool changed = !stateInitialized || State != state;
            // Base the chase pose on actual velocity so blocked enemies stop walking.
            if ((!changed && state == EnemyState.Chase) || Actor.PlayActionFacing(clip, direction, restart: changed && state == EnemyState.Hit))
            {
                if (!changed) return true;

                EnemyState previous = State;
                State = state;
                stateInitialized = true;
                stateSince = Time.time;
                if (previous == EnemyState.Attack && State != EnemyState.Attack)
                    Attacking.Remove(this);
                if (State != EnemyState.Attack && State != EnemyState.PrepareAttack)
                    ClearWarning();
                OnStateEntered(previous);
                CombatEvents.Cue(this, state.ToString());
                return true;
            }

            return false;
        }

        protected void FaceTarget()
        {
            if (Target != null && State != EnemyState.Attack && State != EnemyState.Death)
                Actor.SetFacing(HeadingToTarget);
        }

        protected void WalkToward(Vector2 goal, string clip = "Walk", bool faceTarget = false)
        {
            if (State == EnemyState.Idle)
                Enter(EnemyState.Chase, LocomotionClip);

            if (Target != null && this is not ShooterBrain && (goal - TargetPosition).sqrMagnitude < 0.0001f)
                goal = Motor.GetApproachPoint(goal, Mathf.Max(0.68f, Settings.attackRange * 0.82f));
            Motor.MoveToward(goal, Settings.moveSpeed);
            Vector2 velocity = Motor.Velocity;
            bool moving = velocity.sqrMagnitude > 0.005f;
            Vector2 heading = faceTarget ? HeadingToTarget : velocity;
            Direction8 facing = DirectionalActor.SelectDirection(heading, Actor.Facing, Actor.facingHysteresis);
            string movingClip = clip == "Walk" ? LocomotionClip : clip;
            string pose = moving ? movingClip : movingClip switch
            {
                "GuardWalk" => "GuardHold",
                "AimWalk" => "Aim",
                "MoveReload" => "Reload",
                _ => "Idle"
            };
            Actor.PlayActionFacing(pose, facing, preservePhase: moving && Actor.CurrentAction != "Idle");
        }

        protected void StopMoving() => Motor.Stop();

        protected bool BeginAttack(string clip, Vector2? lockedHeading = null)
        {
            if (!CanAttack || !HasTarget || State == EnemyState.Attack) return false;
            int otherAttackers = 0;
            foreach (var attacker in Attacking)
                if (attacker != null && attacker != this && attacker.gameObject.scene == gameObject.scene)
                    otherAttackers++;
            if (otherAttackers >= SimultaneousAttacks) return false;

            Vector2 heading = lockedHeading ?? HeadingToTarget;
            LockedForward = heading.sqrMagnitude > 0.001f ? heading : Forward;
            Direction8? lockedFacing = lockedHeading.HasValue
                ? DirectionalActor.SelectDirection(LockedForward, Actor.Facing, Actor.facingHysteresis) : null;
            StopMoving();
            if (!Enter(EnemyState.Attack, clip, faceTarget: true, lockedFacing: lockedFacing)) return false;

            Attacking.Add(this);
            spentStrike = false;
            nextAttack = Time.time + AttackInterval;
            return true;
        }

        protected bool Strike(float range, float halfAngle = 55f)
        {
            if (State != EnemyState.Attack || spentStrike) return false;
            spentStrike = true;
            if (TargetHealth == null || TargetHealth.IsDead || TargetDistance > range ||
                (halfAngle < 180f && Vector2.Dot(LockedForward, HeadingToTarget) < Mathf.Cos(halfAngle * Mathf.Deg2Rad)) ||
                !Motor.HasLineOfSight(TargetPosition))
                return false;

            return TargetHealth.TryDamage(Settings.damage, Position);
        }

        protected void Recover()
        {
            StopMoving();
            Enter(EnemyState.Recovery, "Idle");
        }

        protected void Activate()
        {
            StopMoving();
            if (!Enter(EnemyState.Activate, "Activate", faceTarget: true))
                Enter(EnemyState.Idle, "Idle", faceTarget: true);
        }

        void HandleSignal(string signal)
        {
            CombatEvents.Cue(this, signal);
            OnSignal(signal);
        }

        void HandleClipFinished(string action) => OnClipFinished(action);

        void HandleDamage(Health health)
        {
            if (ShowDamageHealthBar) feedback?.ShowHealth();
            CombatEvents.Damaged(this);
            if (health.IsDead) return;
            if (HandleSpecialDamage(health)) return;
            if (stateInitialized && State == DormantState)
            {
                Activate();
                return;
            }

            if (!ShouldReactToHit() || State == EnemyState.Activate || State == EnemyState.Hit ||
                (State == EnemyState.Attack && !Settings.interruptAttackOnHit) || Time.time < nextHitReaction)
                return;

            StopMoving();
            Enter(EnemyState.Hit, "Hit");
            nextHitReaction = Time.time + Settings.hitReactionInterval;
            if (health.LastDamageOrigin is Vector2 origin)
                Motor.ApplyKnockback((Position - origin).normalized * (1.8f * (1f - Settings.knockbackResistance)));
        }

        void HandleDeath(Health _)
        {
            StopMoving();
            Motor.enabled = false;
            foreach (var collider in hitColliders)
                if (collider != null) collider.enabled = false;

            feedback?.Dismiss();
            Enter(EnemyState.Death, "Death");
            CombatEvents.Killed(this);
        }

        protected void ShowWarning(float range, float duration) => feedback?.ShowWarning(range, duration);
        protected void ShowSectorWarning(float range, float halfAngle, float duration)
            => feedback?.ShowSector(LockedForward, range, halfAngle, duration);
        protected void ShowThrowWarning(Vector2 source, Vector2 heading, float range, float duration)
            => feedback?.ShowThrow(source, heading, range, duration);
        protected void ClearWarning() => feedback?.ClearWarning();

        protected Vector2 SnowballOrigin() => Position + Vector2.up * .95f + HeadingToTarget * .26f;

        protected void ThrowSnowball(Vector2 source, Vector2 heading)
        {
            if (!HasThrownSnowballs || TargetHealth == null || TargetHealth.IsDead || heading.sqrMagnitude < .001f)
                return;
            float angle = Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg;
            var projectile = Instantiate(Settings.thrownSnowball, source, Quaternion.Euler(0f, 0f, angle));
            if (projectile.gameObject.scene != gameObject.scene)
                SceneManager.MoveGameObjectToScene(projectile.gameObject, gameObject.scene);
            projectile.Launch(transform, heading, Settings.throwSettings, Actor, onlyDamageTarget: TargetHealth,
                damageOverride: Settings.thrownDamage, applySpecialEffects: false);
            CombatEvents.Cue(this, "SnowballRelease");
        }
        protected void FlashBlock()
        {
            feedback?.FlashBlock();
            CombatEvents.Cue(this, "block");
        }

        protected void SpawnEffect(GameObject prefab, Vector2 position, float scale = 0.55f, float duration = 0.5f) =>
            SnowballProjectile.SpawnEffect(prefab, position, scale, duration, Actor.artwork);

        public static Vector2 DirectionVector(Direction8 direction)
        {
            float angle = (int)direction * Mathf.PI / 4f;
            return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
        }
    }
}
