using System;
using UnityEngine;
using WinterCourtRun;

namespace WinterCourtAnimation
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DirectionalActor))]
    public sealed class OrbiAnimationDriver : MonoBehaviour
    {
        const string ProjectileSignal = "projectile_spawn";

        public DirectionalActor actor;

        enum Mode { Locomotion, Preparing, Holding, Throwing, Dashing, Special, Locked }

        Mode mode;
        Vector2 movement;
        Vector2 aim;
        Vector2? aimTarget;
        Vector2 committedAim;
        Direction8 committedFacing;
        bool moving;
        bool sprinting;
        bool aimWhileIdle;
        bool holdsToCharge;
        bool hasRock;
        bool chargeStartSignaled;
        bool fullChargeSignaled;
        float chargeStoredSeconds;
        float chargeSince = -1f;
        float committedCharge;
        float activeDashDuration;
        bool throwQueued;
        bool throwReleased;
        int activeSequence;
        float releasePhase = float.PositiveInfinity;
        float nextThrowTime;
        float preparationDuration;

        public bool HasSnowball { get; private set; }
        public bool PreparingSnowball => mode == Mode.Preparing;
        public bool Dashing => mode == Mode.Dashing;
        public float Preparation01 => PreparingSnowball && actor != null ? Mathf.Clamp01(actor.NormalizedTime) : HasSnowball ? 1f : 0f;
        public float Charge01 => !HasSnowball ? 0f : mode == Mode.Throwing || throwQueued
            ? committedCharge : Mathf.Clamp01(ChargedSeconds / ChargeDuration);
        public bool SnowballHasRock => (PreparingSnowball || HasSnowball) && hasRock;
        public float ReleasedCharge { get; private set; }
        public bool ReleasedHasRock { get; private set; }
        public Vector2 FacingVector
        {
            get
            {
                float angle = (int)(actor != null ? actor.Facing : Direction8.S) * 45f * Mathf.Deg2Rad;
                return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            }
        }

        float ChargedSeconds => chargeStoredSeconds + (chargeSince >= 0 ? Time.time - chargeSince : 0f);
        public bool MovementAllowed => mode != Mode.Locked;
        public bool CanInteract => mode == Mode.Locomotion;
        internal bool CanReleasePreparedSnowball => mode == Mode.Preparing || mode == Mode.Holding || mode == Mode.Dashing && HasSnowball;
        public string CurrentAction => actor != null ? actor.CurrentAction : null;
        public Vector2? ReleaseTarget { get; private set; }

        public float PreparationDuration
        {
            get => preparationDuration;
            set
            {
                preparationDuration = ValidDuration(value);
                if (mode == Mode.Preparing) UpdatePlaybackRate();
            }
        }

        public float MinimumThrowInterval { get; set; }
        internal float ThrowRecoverySpeed { get; set; } = 1f;
        internal float ChargeDuration { get; set; } = 1f;
        internal float RockChance { get; set; } = 0.1f;
        public event Action<Vector2> ProjectileReleased;

        void OnEnable()
        {
            if (actor == null) actor = GetComponent<DirectionalActor>();
            actor.ActionFinished += HandleActionFinished;
            actor.AnimationSignal += HandleAnimationSignal;
        }

        void OnDisable()
        {
            if (actor == null) return;
            CancelAction();
            actor.ActionFinished -= HandleActionFinished;
            actor.AnimationSignal -= HandleAnimationSignal;
        }

        void LateUpdate()
        {
            TryReleaseAtMarker();
            if (mode == Mode.Holding && holdsToCharge)
            {
                float charge = Charge01;
                if (!chargeStartSignaled && charge >= 0.15f)
                {
                    chargeStartSignaled = true;
                    RunFeedback.Play("snowball_charge_begin", transform.position);
                }
                if (!fullChargeSignaled && charge >= 1f)
                {
                    fullChargeSignaled = true;
                    RunFeedback.Play("snowball_charge_full", transform.position);
                }
            }
            if (mode == Mode.Holding && throwQueued && Time.time >= nextThrowTime)
                StartThrow(Variant(Mode.Throwing));
        }

        public void SetMotion(Vector2 input, bool isMoving)
        {
            StoreMotion(input, isMoving, false);
            RefreshPose();
        }

        public void SetAim(Vector2 towardTarget, bool steerWhenFree = false, Vector2? worldTarget = null)
        {
            StoreAim(towardTarget, steerWhenFree, worldTarget);
            RefreshPose();
        }

        public void ClearAim() => SetAim(Vector2.zero);

        internal void SetInput(Vector2 input, bool isMoving, Vector2 towardTarget, Vector2? worldTarget, bool runs = false)
        {
            StoreMotion(input, isMoving, runs);
            StoreAim(towardTarget, false, worldTarget);
            RefreshPose();
        }

        void StoreMotion(Vector2 input, bool isMoving, bool runs)
        {
            movement = input;
            moving = isMoving && input.sqrMagnitude >= 0.0001f;
            sprinting = moving && runs;
        }

        void StoreAim(Vector2 towardTarget, bool steerWhenFree, Vector2? worldTarget)
        {
            aim = towardTarget;
            aimTarget = worldTarget;
            aimWhileIdle = steerWhenFree;
        }

        public bool BeginPrepare()
        {
            if (mode != Mode.Locomotion || !Enter(Mode.Preparing, Variant(Mode.Preparing)))
                return false;
            BeginCraftingSnowball();
            return true;
        }

        internal void ContinueCharging()
        {
            if (!CanReleasePreparedSnowball || throwQueued) return;
            holdsToCharge = true;
            if (mode == Mode.Holding && chargeSince < 0) chargeSince = Time.time;
        }

        public bool RequestThrow()
        {
            if (!CanReleasePreparedSnowball && !BeginPrepare()) return false;
            if (throwQueued) return false;

            CommitAim();
            committedCharge = Charge01;
            StopCharging();
            throwQueued = true;
            if (mode is Mode.Preparing or Mode.Dashing || Time.time < nextThrowTime)
            {
                RefreshPose();
                return true;
            }
            return StartThrow(Variant(Mode.Throwing));
        }

        internal bool TryBeginDash(Vector2 heading, float duration)
        {
            if (mode is Mode.Locked or Mode.Special or Mode.Dashing) return false;
            bool keepSnowball = HasSnowball && !throwReleased;
            float charge = Charge01;
            bool rock = hasRock;
            bool wasCharging = holdsToCharge;
            bool playedStartCue = chargeStartSignaled;
            bool playedFullCue = fullChargeSignaled;
            Direction8 facing = DirectionalActor.SelectDirection(heading, actor.Facing, 0);
            if (!actor.PlayActionFacing("Dash", facing, restart: true)) return false;

            mode = Mode.Dashing;
            activeSequence = actor.Sequence;
            activeDashDuration = duration;
            ClearSnowball();
            HasSnowball = keepSnowball;
            hasRock = keepSnowball && rock;
            holdsToCharge = keepSnowball && wasCharging;
            chargeStartSignaled = keepSnowball && playedStartCue;
            fullChargeSignaled = keepSnowball && playedFullCue;
            chargeStoredSeconds = keepSnowball ? charge * ChargeDuration : 0f;
            UpdatePlaybackRate();
            return true;
        }

        internal void EndDash()
        {
            if (mode != Mode.Dashing) return;
            Mode next = HasSnowball ? Mode.Holding : Mode.Locomotion;
            if (!Enter(next, Variant(next)))
            {
                ResetToLocomotion();
                return;
            }
            if (next == Mode.Holding && holdsToCharge && !throwQueued)
                chargeSince = Time.time;
        }

        public bool Perform(string action)
        {
            if (mode == Mode.Locked && (actor.CurrentAction == "Death" || action != "Death"))
                return false;

            switch (action)
            {
                case "Idle":
                case "Walk":
                case "Run":
                    if (!Enter(Mode.Locomotion, action)) return false;
                    ClearSnowball();
                    return true;
                case "Snowball_Prepare":
                case "Snowball_Walk_Prepare":
                    if (!Enter(Mode.Preparing, action)) return false;
                    BeginCraftingSnowball();
                    return true;
                case "Snowball_Hold":
                case "Snowball_Walk":
                case "Snowball_Run":
                    if (!Enter(Mode.Holding, action)) return false;
                    BeginCraftingSnowball();
                    HasSnowball = true;
                    chargeSince = Time.time;
                    return true;
                case "Snowball_Throw":
                case "Snowball_Walk_Throw":
                    if (mode is Mode.Throwing or Mode.Dashing) return false;
                    CommitAim();
                    committedCharge = Charge01;
                    StopCharging();
                    return StartThrow(action);
                case "Hit":
                case "Dash":
                case "Interact":
                    bool keepHeldSnowball = mode == Mode.Holding && action != "Hit";
                    if (!Enter(Mode.Special, action)) return false;
                    if (!keepHeldSnowball) ClearSnowball();
                    else StopCharging();
                    return true;
                case "Death":
                case "Victory":
                case "Freeze":
                    if (!Enter(Mode.Locked, action)) return false;
                    ClearSnowball();
                    return true;
                default:
                    return false;
            }
        }

        public void CancelAction()
        {
            if (mode is Mode.Preparing or Mode.Holding or Mode.Throwing)
                ResetToLocomotion();
            else if (mode == Mode.Dashing)
                ClearSnowball();
        }

        public void ResetToLocomotion()
        {
            if (!Enter(Mode.Locomotion, Variant(Mode.Locomotion))) return;
            ClearSnowball();
        }

        bool Enter(Mode next, string action)
        {
            if (!actor.PlayActionFacing(action, FacingFor(next), restart: true))
                return false;
            mode = next;
            activeSequence = actor.Sequence;
            UpdatePlaybackRate();
            return true;
        }

        void BeginCraftingSnowball()
        {
            ClearSnowball();
            holdsToCharge = true;
            float chance = Mathf.Clamp01(RockChance);
            hasRock = chance >= 1f || chance > 0f && UnityEngine.Random.value < chance;
        }

        void StopCharging()
        {
            chargeStoredSeconds = Mathf.Clamp(ChargedSeconds, 0f, ChargeDuration);
            chargeSince = -1f;
            holdsToCharge = false;
        }

        void ClearSnowball()
        {
            HasSnowball = false;
            hasRock = false;
            holdsToCharge = false;
            chargeStartSignaled = false;
            fullChargeSignaled = false;
            chargeSince = -1f;
            chargeStoredSeconds = 0f;
            committedCharge = 0f;
            throwReleased = false;
            throwQueued = false;
            ReleaseTarget = null;
            releasePhase = float.PositiveInfinity;
        }

        bool StartThrow(string action)
        {
            if (!Enter(Mode.Throwing, action)) return false;
            throwQueued = false;
            throwReleased = false;
            HasSnowball = true;
            releasePhase = FindReleasePhase(action);
            return true;
        }

        void CommitAim()
        {
            committedAim = aim.sqrMagnitude >= 0.0001f ? aim.normalized : Vector2.zero;
            ReleaseTarget = committedAim != Vector2.zero ? aimTarget : null;
            if (committedAim == Vector2.zero) committedAim = movement.normalized;
            if (committedAim == Vector2.zero) committedAim = FacingVector;
            committedFacing = DirectionalActor.SelectDirection(committedAim, actor.Facing, 0);
        }

        void RefreshPose()
        {
            if (mode is Mode.Special or Mode.Locked or Mode.Dashing ||
                (mode != Mode.Locomotion && activeSequence != actor.Sequence)) return;
            TryReleaseAtMarker();
            if (mode is Mode.Special or Mode.Locked or Mode.Dashing) return;

            string action = Variant(mode);
            Direction8 facing = FacingFor(mode);
            if (action == actor.CurrentAction && facing == actor.Facing) return;

            bool sameSequence = mode != Mode.Locomotion;
            float? phaseOverride = null;
            float nextReleasePhase = releasePhase;
            if (mode == Mode.Throwing)
            {
                nextReleasePhase = FindReleasePhase(action);
                if (float.IsInfinity(releasePhase) || float.IsInfinity(nextReleasePhase)) return;
                phaseOverride = MapThrowPhase(actor.NormalizedTime, nextReleasePhase);
            }

            if (actor.PlayActionFacing(action, facing, preservePhase: sameSequence,
                keepSequence: sameSequence, phaseOverride: phaseOverride))
            {
                releasePhase = nextReleasePhase;
                UpdatePlaybackRate();
            }
        }

        Direction8 FacingFor(Mode next)
        {
            if (next == Mode.Throwing || (throwQueued && (next == Mode.Preparing || next == Mode.Holding)))
                return committedFacing;
            if (next == Mode.Special || next == Mode.Locked)
                return actor.Facing;

            bool useAim = aim.sqrMagnitude >= 0.0001f &&
                (next == Mode.Preparing || next == Mode.Holding || aimWhileIdle);
            Vector2 heading = useAim ? aim : movement;
            return DirectionalActor.SelectDirection(heading, actor.Facing, actor.facingHysteresis);
        }

        string Variant(Mode target)
        {
            switch (target)
            {
                case Mode.Preparing: return moving ? "Snowball_Walk_Prepare" : "Snowball_Prepare";
                case Mode.Holding:
                    if (!moving) return "Snowball_Hold";
                    return sprinting && actor.GetClip("Snowball_Run", FacingFor(target)) != null ? "Snowball_Run" : "Snowball_Walk";
                case Mode.Throwing: return moving ? "Snowball_Walk_Throw" : "Snowball_Throw";
                default:
                    if (!moving) return "Idle";
                    return sprinting && actor.GetClip("Run", FacingFor(Mode.Locomotion)) != null ? "Run" : "Walk";
            }
        }

        void UpdatePlaybackRate()
        {
            var clip = mode == Mode.Preparing && preparationDuration > 0
                ? actor.GetClip(actor.CurrentAction, actor.Facing)
                : null;
            float rate = clip == null ? 1f : clip.length / preparationDuration;
            if (mode == Mode.Dashing)
            {
                AnimationClip dash = actor.GetClip("Dash", actor.Facing);
                if (dash != null) rate = dash.length / activeDashDuration;
            }
            if (mode == Mode.Throwing && throwReleased)
                rate = Mathf.Clamp(ThrowRecoverySpeed, 1f, 1.5f);
            actor.SetActionSpeedMultiplier(rate);
        }

        float FindReleasePhase(string action)
        {
            var clip = actor.GetClip(action, committedFacing);
            if (clip != null && clip.length > 0)
                foreach (var marker in clip.events)
                    if (marker.functionName == "OnImportedAnimationEvent" &&
                        DirectionalActor.CanonicalSignal(marker.stringParameter) == ProjectileSignal)
                        return Mathf.Clamp01(marker.time / clip.length);
            return float.PositiveInfinity;
        }

        float MapThrowPhase(float phase, float nextRelease)
        {
            // A clip switch must not cross the projectile release marker.
            if (throwReleased)
                return Mathf.Lerp(nextRelease, 1, Mathf.InverseLerp(releasePhase, 1, phase));
            return Mathf.Lerp(0, nextRelease, Mathf.InverseLerp(0, releasePhase, phase));
        }

        void TryReleaseAtMarker()
        {
            if (mode == Mode.Throwing && activeSequence == actor.Sequence &&
                !throwReleased && actor.NormalizedTime >= releasePhase)
                actor.OnAnimationSignal(ProjectileSignal);
        }

        void HandleAnimationSignal(string signal)
        {
            if (mode != Mode.Throwing || activeSequence != actor.Sequence ||
                throwReleased || !HasSnowball || signal != ProjectileSignal)
                return;

            throwReleased = true;
            HasSnowball = false;
            ReleasedCharge = committedCharge;
            ReleasedHasRock = hasRock;
            nextThrowTime = Time.time + ValidDuration(MinimumThrowInterval);
            if (ThrowRecoverySpeed > 1f) UpdatePlaybackRate();
            ProjectileReleased?.Invoke(committedAim);
        }

        void HandleActionFinished(string action)
        {
            if (activeSequence != actor.Sequence) return;
            switch (mode)
            {
                case Mode.Preparing:
                    if (!Enter(Mode.Holding, Variant(Mode.Holding))) return;
                    HasSnowball = true;
                    if (holdsToCharge && !throwQueued) chargeSince = Time.time;
                    if (throwQueued && Time.time >= nextThrowTime)
                        StartThrow(Variant(Mode.Throwing));
                    break;
                case Mode.Throwing:
                    TryReleaseAtMarker();
                    if (mode == Mode.Throwing) ResetToLocomotion();
                    break;
                case Mode.Special:
                    Mode next = HasSnowball ? Mode.Holding : Mode.Locomotion;
                    Enter(next, Variant(next));
                    break;
            }
        }

        static float ValidDuration(float value) => value >= 0 && !float.IsInfinity(value) ? value : 0;
    }
}
