using UnityEngine;
using WinterCourtAnimation;
using WinterCourtCombat;
using WinterCourtRun;

[RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
public class OrbiWalker : MonoBehaviour
{
    static readonly int Walking = Animator.StringToHash("Walking");
    const int BlockedStepsToIdle = 2;
    const float DashSkin = 0.015f;

    internal struct MotionBonuses
    {
        internal float SprintSpeed, SprintEconomy, DashCooldown, DashDistance, DashEconomy;
        internal float StaminaCapacity, StaminaRegen, StaminaDelay;
    }

    public float speed = 3.55f;
    public SpriteRenderer artwork;
    public Animator animator;

    [SerializeField] bool mouseAnimationInput;

    [Header("Sprint and stamina")]
    [SerializeField, Min(1f)] float staminaCapacity = 100f;
    [SerializeField, Min(1f)] float sprintSpeedMultiplier = 1.5f;
    [SerializeField, Min(0.1f)] float sprintCostPerSecond = 18f;
    [SerializeField, Min(0.1f)] float staminaRegenPerSecond = 25f;
    [SerializeField, Min(0f)] float staminaRegenDelay = 0.8f;
    [SerializeField, Min(1f)] float sprintRestartStamina = 15f;

    [Header("Dash")]
    [SerializeField, Min(0.1f)] float dashCost = 25f;
    [SerializeField, Min(0.1f)] float dashCooldown = 2f;
    [SerializeField, Range(0.2f, 0.3f)] float dashDuration = 0.24f;
    [SerializeField, Min(0.1f)] float dashDistance = 2.6f;
    [SerializeField, Min(0f)] float dashProtection = 0.16f;

    readonly RaycastHit2D[] dashHits = new RaycastHit2D[16];
    Rigidbody2D body;
    CircleCollider2D feet;
    Health health;
    MotionBonuses bonuses;
    ParticleSystem motionSnow;
    OrbiAnimationDriver animationDriver;
    Camera worldCamera;
    Vector2 move;
    Vector2 lastMove;
    Vector2 dashDirection;
    Vector2 aim;
    Vector2? mouseTarget;
    Vector2 lastPosition;
    Vector2 lastAppliedMove;
    int blockedSteps;
    bool preparingWithMouse;
    bool keyboardMouseInput = true;
    bool sprintRequested;
    bool sprintExhausted;
    float restoreStaminaAt;
    float dashReadyAt;
    float dashTimeRemaining;
    float dashSpeed;
    float staminaWarningUntil;
    float nextMotionSnow;

    public float Stamina { get; private set; }
    public float MaxStamina => Mathf.Max(1f, staminaCapacity + bonuses.StaminaCapacity);
    public float Stamina01 => Stamina / MaxStamina;
    public bool IsSprinting { get; private set; }
    public bool IsDashing => dashTimeRemaining > 0f;
    public float DashCooldownRemaining => Mathf.Max(0f, dashReadyAt - Time.time);
    public float DashCooldownDuration => Mathf.Max(0.55f, dashCooldown * (1f - bonuses.DashCooldown));
    public bool DashReady => !IsDashing && DashCooldownRemaining <= 0f && Stamina >= DashEnergyCost;
    public bool StaminaWarning => Time.unscaledTime < staminaWarningUntil;
    public float SprintSpeed => speed * Mathf.Clamp(sprintSpeedMultiplier * (1f + bonuses.SprintSpeed), 1f, 2.1f);
    public float SprintCostPerSecond => Mathf.Max(1f, sprintCostPerSecond * (1f - bonuses.SprintEconomy));
    public float StaminaRegenRate => Mathf.Max(0.1f, staminaRegenPerSecond * (1f + bonuses.StaminaRegen));
    public float StaminaRegenDelay => Mathf.Max(0f, staminaRegenDelay * (1f - bonuses.StaminaDelay));
    public float DashEnergyCost => Mathf.Max(4f, dashCost * (1f - bonuses.DashEconomy));
    public float DashDistance => Mathf.Clamp(dashDistance * (1f + bonuses.DashDistance), 0.1f, 5f);

    public bool MouseAnimationInput
    {
        get => mouseAnimationInput;
        set
        {
            if (mouseAnimationInput && !value && preparingWithMouse) animationDriver?.CancelAction();
            mouseAnimationInput = value;
            if (!value) preparingWithMouse = false;
        }
    }

    public bool KeyboardMouseInput
    {
        get => keyboardMouseInput;
        set
        {
            if (keyboardMouseInput == value) return;
            keyboardMouseInput = value;
            ReleaseControls();
        }
    }

    public static Vector2 NormalizedMovement(Vector2 input) => input.normalized;

    public void SetMovement(Vector2 input)
    {
        StoreMovement(input);
        SyncAnimation();
    }

    public void SetSprint(bool requested)
    {
        sprintRequested = requested;
        if (!requested) IsSprinting = false;
    }

    public bool TryDash()
    {
        if (!isActiveAndEnabled || body == null || IsDashing || DashCooldownRemaining > 0f || !CanMove()) return false;
        if (Stamina < DashEnergyCost)
        {
            WarnStamina();
            return false;
        }

        Vector2 heading = move != Vector2.zero ? move : lastMove;
        if (heading == Vector2.zero)
            heading = animationDriver != null ? animationDriver.FacingVector : Vector2.down;
        float duration = Mathf.Clamp(dashDuration, 0.2f, 0.3f);
        if (animationDriver != null && !animationDriver.TryBeginDash(heading, duration)) return false;

        SpendStamina(DashEnergyCost);
        IsSprinting = false;
        dashDirection = heading;
        dashSpeed = DashDistance / duration;
        dashTimeRemaining = duration;
        dashReadyAt = Time.time + DashCooldownDuration;
        health?.ProtectFor(Mathf.Min(dashProtection, duration));
        EmitMotionSnow(heading, 8, dash: true);
        return true;
    }

    internal void ApplyMotionBonuses(MotionBonuses value, float? restoredStamina = null)
    {
        float oldMax = MaxStamina;
        bonuses = value;
        Stamina = Mathf.Clamp(restoredStamina ?? Stamina + Mathf.Max(0f, MaxStamina - oldMax), 0f, MaxStamina);
    }

    public void SetAim(Vector2 heading)
    {
        aim = heading;
        mouseTarget = null;
        SyncAnimation();
    }

    void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        feet = GetComponent<CircleCollider2D>();
        health = GetComponent<Health>();
        lastPosition = body.position;
        Stamina = MaxStamina;
        if (animator != null)
            animationDriver = animator.GetComponent<OrbiAnimationDriver>();
    }

    void Update()
    {
        bool canUseMouse = false;
        if (keyboardMouseInput)
        {
            Vector2 input = Vector2.zero;
            if (Input.GetKey(KeyCode.W)) input.y += 1;
            if (Input.GetKey(KeyCode.S)) input.y -= 1;
            if (Input.GetKey(KeyCode.A)) input.x -= 1;
            if (Input.GetKey(KeyCode.D)) input.x += 1;
            StoreMovement(input);
            SetSprint(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
            if (Input.GetKeyDown(KeyCode.Space)) TryDash();

            canUseMouse = animationDriver != null && mouseAnimationInput && ReadPointer();
            if (!canUseMouse && !preparingWithMouse)
            {
                aim = Vector2.zero;
                mouseTarget = null;
            }
        }

        SyncAnimation();
        if (keyboardMouseInput && mouseAnimationInput && animationDriver != null)
            ReadSnowballButtons(canUseMouse);
    }

    void StoreMovement(Vector2 input)
    {
        Vector2 normalized = NormalizedMovement(input);
        if (normalized != move) blockedSteps = 0;
        move = normalized;
        if (move != Vector2.zero) lastMove = move;
    }

    bool ReadPointer()
    {
        if (worldCamera == null) worldCamera = Camera.main;
        Vector3 pointer = Input.mousePosition;
        if (worldCamera == null || !worldCamera.pixelRect.Contains(pointer)) return false;

        pointer.z = Vector3.Dot(transform.position - worldCamera.transform.position, worldCamera.transform.forward);
        mouseTarget = worldCamera.ScreenToWorldPoint(pointer);
        aim = mouseTarget.Value - (Vector2)transform.position;
        return true;
    }

    void ReadSnowballButtons(bool pointerInView)
    {
        if (preparingWithMouse && !animationDriver.CanReleasePreparedSnowball)
            preparingWithMouse = false;

        if (pointerInView && !RunUi.IsPointerOverUi && Input.GetMouseButtonDown(0))
        {
            preparingWithMouse = animationDriver.BeginPrepare() || animationDriver.CanReleasePreparedSnowball;
            if (preparingWithMouse) animationDriver.ContinueCharging();
        }

        if (!preparingWithMouse) return;
        if (Input.GetMouseButtonUp(0))
        {
            preparingWithMouse = false;
            if (!pointerInView || RunUi.IsPointerOverUi)
                animationDriver.CancelAction();
            else
                animationDriver.RequestThrow();
        }
        else if (!Input.GetMouseButton(0))
        {
            preparingWithMouse = false;
            animationDriver.CancelAction();
        }
    }

    void SyncAnimation()
    {
        Vector2 input = MovementInput();
        bool walking = input != Vector2.zero && speed > 0 && blockedSteps < BlockedStepsToIdle;
        if (animationDriver != null)
        {
            animationDriver.SetInput(input, walking, aim, mouseTarget, IsSprinting);
            return;
        }

        // Legacy prefab controllers use the Walking parameter.
        if (artwork != null && input.x != 0)
            artwork.flipX = input.x < 0;
        if (animator != null && animator.runtimeAnimatorController != null)
            animator.SetBool(Walking, walking);
    }

    bool CanMove() => (health == null || !health.IsDead) &&
        (animationDriver == null || animationDriver.MovementAllowed) && !(RunSession.Instance?.GameplayBlocked ?? false);

    Vector2 MovementInput() => CanMove() ? move : Vector2.zero;

    void FixedUpdate()
    {
        if (IsDashing)
        {
            if (!CanMove() || (animationDriver != null && !animationDriver.Dashing))
            {
                EndDash();
                body.linearVelocity = Vector2.zero;
                return;
            }
            TickDash();
            return;
        }

        Vector2 input = MovementInput();
        Vector2 displacement = body.position - lastPosition;
        lastPosition = body.position;

        // Ignore single-tick obstructions to avoid pose flicker.
        if (input != Vector2.zero && lastAppliedMove == input && speed > 0)
        {
            float minimumProgress = Mathf.Min(0.002f, speed * Time.fixedDeltaTime * 0.1f);
            bool advanced = Vector2.Dot(displacement, input) >= minimumProgress;
            blockedSteps = advanced ? 0 : Mathf.Min(blockedSteps + 1, BlockedStepsToIdle);
        }
        else
        {
            blockedSteps = 0;
        }

        lastAppliedMove = input;
        UpdateStamina(input != Vector2.zero && blockedSteps < BlockedStepsToIdle);
        body.linearVelocity = input * (IsSprinting ? SprintSpeed : speed);
        if (IsSprinting && Time.time >= nextMotionSnow)
        {
            nextMotionSnow = Time.time + 0.105f;
            EmitMotionSnow(input, 2, dash: false);
        }
    }

    void UpdateStamina(bool moving)
    {
        if (sprintExhausted && Stamina >= Mathf.Min(MaxStamina, sprintRestartStamina))
            sprintExhausted = false;

        float cost = SprintCostPerSecond * Time.fixedDeltaTime;
        bool wantsSprint = moving && sprintRequested && speed > 0;
        IsSprinting = wantsSprint && !sprintExhausted && Stamina >= cost;
        if (IsSprinting)
        {
            SpendStamina(cost);
            return;
        }

        if (wantsSprint && !sprintExhausted && Stamina < cost)
        {
            sprintExhausted = true;
            WarnStamina();
        }
        if (CanMove() && Time.time >= restoreStaminaAt)
            Stamina = Mathf.Min(MaxStamina, Stamina + StaminaRegenRate * Time.fixedDeltaTime);
    }

    void SpendStamina(float cost)
    {
        Stamina = Mathf.Max(0f, Stamina - cost);
        restoreStaminaAt = Time.time + StaminaRegenDelay;
    }

    void WarnStamina()
    {
        if (StaminaWarning) return;
        staminaWarningUntil = Time.unscaledTime + 0.5f;
        RunFeedback.Play("orbi_stamina_low", transform.position);
    }

    void TickDash()
    {
        float stepTime = Mathf.Min(Time.fixedDeltaTime, dashTimeRemaining);
        float distance = dashSpeed * stepTime;
        ContactFilter2D solids = new ContactFilter2D { useTriggers = false };
        solids.SetLayerMask(Physics2D.GetLayerCollisionMask(gameObject.layer));
        int count = feet.Cast(dashDirection, solids, dashHits, distance + DashSkin);
        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = dashHits[i];
            if (hit.collider == null) continue;
            Vector2 center = feet.bounds.center;
            if (hit.distance <= 0.001f &&
                Vector2.Dot(center - hit.collider.ClosestPoint(center), dashDirection) > 0.001f)
                continue;
            if (Vector2.Dot(hit.normal, dashDirection) < -0.01f)
                distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - DashSkin));
        }
        body.linearVelocity = dashDirection * (distance / Time.fixedDeltaTime);
        dashTimeRemaining -= stepTime;
        if (distance <= DashSkin || dashTimeRemaining <= 0.0001f)
            EndDash();
    }

    void EndDash()
    {
        if (dashTimeRemaining <= 0f && (animationDriver == null || !animationDriver.Dashing)) return;
        dashTimeRemaining = 0f;
        animationDriver?.EndDash();
        lastAppliedMove = Vector2.zero;
    }

    void EmitMotionSnow(Vector2 direction, int count, bool dash)
    {
        if (artwork == null) return;
        if (motionSnow == null)
        {
            var emitter = new GameObject("Orbi Snow Trail");
            emitter.transform.SetParent(transform, false);
            motionSnow = emitter.AddComponent<ParticleSystem>();
            motionSnow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = motionSnow.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 38;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.34f);
            var emission = motionSnow.emission;
            emission.enabled = false;
            var shape = motionSnow.shape;
            shape.enabled = false;
            var renderer = emitter.GetComponent<ParticleSystemRenderer>();
            renderer.sortingLayerID = artwork.sortingLayerID;
            renderer.sharedMaterial = artwork.sharedMaterial;
        }
        motionSnow.GetComponent<ParticleSystemRenderer>().sortingOrder = Mathf.Max(short.MinValue, artwork.sortingOrder - 1);
        Vector2 side = new Vector2(-direction.y, direction.x);
        Vector3 feetPosition = feet.bounds.center;
        for (int i = 0; i < count; i++)
        {
            float spread = Mathf.Lerp(-0.24f, 0.24f, (i + 0.5f) / count);
            var snow = new ParticleSystem.EmitParams
            {
                position = feetPosition + (Vector3)(side * spread - direction * 0.16f),
                velocity = (Vector3)(side * (spread * 2f) - direction * (dash ? 2.7f : 0.8f)),
                startSize = dash ? 0.085f : 0.055f,
                startColor = new Color32(218, 242, 251, 184)
            };
            motionSnow.Emit(snow, 1);
        }
    }

    void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus && keyboardMouseInput) ReleaseControls();
    }

    void OnDisable() => ReleaseControls();

    void ReleaseControls()
    {
        EndDash();
        animationDriver?.CancelAction();
        SetSprint(false);
        move = Vector2.zero;
        aim = Vector2.zero;
        mouseTarget = null;
        lastAppliedMove = Vector2.zero;
        blockedSteps = 0;
        preparingWithMouse = false;
        if (body == null) return;
        lastPosition = body.position;
        body.linearVelocity = Vector2.zero;
    }
}
