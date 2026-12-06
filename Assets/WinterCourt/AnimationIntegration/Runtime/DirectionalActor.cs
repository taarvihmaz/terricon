using System;
using System.Collections.Generic;
using UnityEngine;

namespace WinterCourtAnimation
{
    public enum Direction8 { N, NE, E, SE, S, SW, W, NW }

    [DisallowMultipleComponent]
    public sealed class DirectionalActor : MonoBehaviour
    {
        public string character;
        public Animator animator;
        public SpriteRenderer artwork;
        public string[] actions = Array.Empty<string>();
        public Direction8 initialDirection = Direction8.S;
        [Range(0, 15)] public float facingHysteresis = 4;

        public bool sortByY;
        public int sortingBase;
        public float sortingReferenceY;
        [Min(0)] public float sortingUnitsPerUnit = 100;
        public Transform sortingOrigin;
        public SpriteRenderer companionRenderer;
        public int companionSortingOffset = -1;

        static readonly string[] DirectionNames = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        readonly HashSet<string> deliveredSignals = new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string, AnimationClip> clipsByName = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
        RuntimeAnimatorController indexedController;
        Direction8 direction = Direction8.S;
        bool initialized;
        bool finished;
        int stateHash;
        int stateScheduledFrame = -1;
        float scheduledPhase;
        float playbackSpeed = 1;
        float actionSpeedMultiplier = 1;

        public string CurrentAction { get; private set; }
        public Direction8 Facing => initialized ? direction : initialDirection;
        public string CurrentDirection => DirectionNames[(int)Facing];
        public string LastSignal { get; private set; }
        public int SignalCount { get; private set; }
        public int Sequence { get; private set; }
        public event Action<string> AnimationSignal;
        public event Action<string> ActionFinished;

        public float NormalizedTime
        {
            get
            {
                if (stateHash == 0 || !TryReadState(out var current) || stateScheduledFrame == Time.frameCount)
                    return scheduledPhase;
                return current.loop ? Mathf.Repeat(current.normalizedTime, 1) : Mathf.Clamp01(current.normalizedTime);
            }
        }

        void Awake() => Initialize();

        void Start()
        {
            if (stateHash == 0)
                PlayAction("Idle");
        }

        void Initialize()
        {
            if (initialized) return;
            initialized = true;
            direction = initialDirection;
            if (animator == null) animator = GetComponent<Animator>();
            if (artwork == null) artwork = GetComponentInChildren<SpriteRenderer>();
            if (animator != null)
            {
                animator.keepAnimatorStateOnDisable = true;
                playbackSpeed = animator.speed;
            }
            if (artwork != null)
            {
                artwork.flipX = false;
                artwork.flipY = false;
            }
        }

        void LateUpdate()
        {
            UpdateSorting();
            if (finished || stateHash == 0 || stateScheduledFrame == Time.frameCount ||
                !TryReadState(out var current) || current.loop || current.normalizedTime < 1)
                return;

            finished = true;
            ActionFinished?.Invoke(CurrentAction);
        }

        void UpdateSorting()
        {
            if (!sortByY || artwork == null) return;
            float y = sortingOrigin == null ? transform.position.y : sortingOrigin.position.y;
            float offset = (sortingReferenceY - y) * sortingUnitsPerUnit;
            int order = Mathf.RoundToInt(Mathf.Clamp(sortingBase + offset, short.MinValue, short.MaxValue));
            if (artwork.sortingOrder != order)
                artwork.sortingOrder = order;
            if (companionRenderer != null && companionRenderer != artwork)
            {
                int companionOrder = (int)Math.Max(short.MinValue, Math.Min(short.MaxValue, (long)order + companionSortingOffset));
                if (companionRenderer.sortingOrder != companionOrder)
                    companionRenderer.sortingOrder = companionOrder;
            }
        }

        public static Direction8 SelectDirection(Vector2 input, Direction8 last, float hysteresis = 4)
        {
            if (input.sqrMagnitude < 0.0001f || float.IsNaN(input.x) || float.IsNaN(input.y) ||
                float.IsInfinity(input.x) || float.IsInfinity(input.y))
                return last;

            // Sprite sectors use a north origin and advance clockwise.
            float angle = Mathf.Atan2(input.x, input.y) * Mathf.Rad2Deg;
            if (Mathf.Abs(Mathf.DeltaAngle((int)last * 45f, angle)) <= 22.5f + Mathf.Clamp(hysteresis, 0, 15))
                return last;
            int sector = Mathf.FloorToInt(Mathf.Repeat(angle + 22.5f, 360) / 45f);
            return (Direction8)sector;
        }

        public void SetFacing(Vector2 input)
        {
            Initialize();
            SetDirection(SelectDirection(input, direction, facingHysteresis));
        }

        public bool SetDirection(string name)
        {
            int index = Array.IndexOf(DirectionNames, name);
            return index >= 0 && SetDirection((Direction8)index);
        }

        public bool SetDirection(Direction8 next)
        {
            Initialize();
            if ((int)next < 0 || (int)next >= DirectionNames.Length) return false;
            if (next == direction) return true;
            if (stateHash != 0)
            {
                int nextHash = StateHash(CurrentAction, next);
                if (!HasState(nextHash)) return false;
                Schedule(nextHash, NormalizedTime);
            }

            direction = next;
            return true;
        }

        public bool PlayAction(string action, bool restart = false, bool preservePhase = false, bool keepSequence = false)
            => PlayActionFacing(action, Facing, restart, preservePhase, keepSequence);

        internal bool PlayActionFacing(string action, Direction8 facing, bool restart = false,
            bool preservePhase = false, bool keepSequence = false, float? phaseOverride = null)
        {
            Initialize();
            if (string.IsNullOrEmpty(action) || (int)facing < 0 || (int)facing >= DirectionNames.Length)
                return false;

            bool sameAction = stateHash != 0 && string.Equals(action, CurrentAction, StringComparison.Ordinal);
            if (sameAction && direction == facing && !restart && !phaseOverride.HasValue)
                return true;
            int nextHash = StateHash(action, facing);
            if (!HasState(nextHash)) return false;

            float phase = phaseOverride ?? ((sameAction || preservePhase) && !restart ? NormalizedTime : 0);
            bool sameSequence = !restart && stateHash != 0 && (sameAction || keepSequence);
            if (!sameSequence)
            {
                deliveredSignals.Clear();
                LastSignal = null;
                Sequence++;
            }

            direction = facing;
            CurrentAction = action;
            if (!sameAction || restart) finished = false;
            Schedule(nextHash, phase);
            return true;
        }

        public bool RestartAction(string action) => PlayAction(action, restart: true);

        internal AnimationClip GetClip(string action, Direction8 facing)
        {
            Initialize();
            var controller = animator != null ? animator.runtimeAnimatorController : null;
            if (controller == null) return null;
            if (indexedController != controller)
            {
                clipsByName.Clear();
                foreach (var clip in controller.animationClips)
                    if (clip != null) clipsByName[clip.name] = clip;
                indexedController = controller;
            }

            clipsByName.TryGetValue(action + "_" + DirectionNames[(int)facing], out var result);
            return result;
        }

        public void Seek(float normalizedTime)
        {
            if (stateHash == 0 || !HasState(stateHash) || float.IsNaN(normalizedTime)) return;
            bool fireEvents = animator.fireEvents;
            try
            {
                animator.fireEvents = false;
                float phase = Mathf.Clamp01(normalizedTime);
                // Preview seeks must not trigger completion handlers.
                if (phase == 1f && TryReadState(out var current) && !current.loop)
                    finished = true;
                Schedule(stateHash, phase);
                if (animator.isActiveAndEnabled)
                    animator.Update(0);
            }
            finally
            {
                animator.fireEvents = fireEvents;
            }
        }

        public void SetPlaybackSpeed(float speed)
        {
            Initialize();
            if (animator != null && !float.IsNaN(speed))
            {
                playbackSpeed = Mathf.Clamp(speed, 0, 8);
                animator.speed = playbackSpeed * actionSpeedMultiplier;
            }
        }

        internal void SetActionSpeedMultiplier(float multiplier)
        {
            if (actionSpeedMultiplier == multiplier) return;
            actionSpeedMultiplier = multiplier;
            if (animator != null) animator.speed = playbackSpeed * multiplier;
        }

        public void OnImportedAnimationEvent(AnimationEvent source)
        {
            if (source == null || stateHash == 0) return;
            // Ignore events from the outgoing animator state.
            if (source.isFiredByAnimator && source.animatorStateInfo.fullPathHash != stateHash) return;
            OnAnimationSignal(source.stringParameter);
        }

        public void OnAnimationSignal(string signal)
        {
            if (stateHash == 0 || string.IsNullOrWhiteSpace(signal)) return;
            signal = CanonicalSignal(signal);
            if (!deliveredSignals.Add(signal)) return;

            LastSignal = signal;
            SignalCount++;
            AnimationSignal?.Invoke(signal);
        }

        public static string CanonicalSignal(string signal)
        {
            if (string.IsNullOrWhiteSpace(signal)) return string.Empty;
            string name = signal.Trim();
            switch (name)
            {
                case "finished":
                case "action_finished": return "action_end";
                case "release_snowball":
                case "spawn_projectile": return "projectile_spawn";
                case "reload_complete":
                case "reload_end": return "reload_done";
                default: return name;
            }
        }

        static int StateHash(string action, Direction8 facing) =>
            Animator.StringToHash("Base Layer." + action + "_" + DirectionNames[(int)facing]);

        bool HasState(int hash) =>
            animator != null && animator.runtimeAnimatorController != null &&
            animator.layerCount > 0 && animator.HasState(0, hash);

        bool TryReadState(out AnimatorStateInfo current)
        {
            current = default;
            if (animator == null || !animator.isInitialized || animator.layerCount == 0) return false;
            current = animator.GetCurrentAnimatorStateInfo(0);
            return current.fullPathHash == stateHash;
        }

        void Schedule(int hash, float phase)
        {
            stateHash = hash;
            scheduledPhase = phase;
            stateScheduledFrame = Time.frameCount;
            if (artwork != null) artwork.flipX = false;
            animator.Play(hash, 0, phase);
        }
    }
}
