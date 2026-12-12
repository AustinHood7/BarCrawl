using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// BarCrawl PlayerController (third person)
///
/// Clean locomotion with drunkenness layered on top via <see cref="DrunkPhysics"/>.
/// The player always has agency; alcohol makes that agency carry momentum and wobble.
///
///   • Movement      — WASD is relative to the <see cref="ThirdPersonCamera"/>. Drives a
///                     "control velocity"; drunk = lower acceleration/braking, so you carry momentum.
///   • Facing        — the body turns toward where you're steering. Drunk turns lag and overshoot,
///                     and your path partly follows the way you're facing, so overshoot = you swerve.
///   • Lean drift    — you stumble toward wherever your balance is leaning. Moving WITH your lean
///                     is faster; against it is slower.
///   • Stagger       — balance goes critical → hard lurch with reduced control. Steer into the
///                     lean to save it, or fall (ragdoll + get-up).
///   • Visible body  — the body pivots at the feet to show lean. In third person this is the
///                     main drunk read, so it's exaggerated.
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider), typeof(DrunkPhysics))]
public class PlayerController : MonoBehaviour
{
    // ─────────────────────────────────────────────
    //  INSPECTOR SETTINGS
    // ─────────────────────────────────────────────

    [Header("Camera")]
    [Tooltip("Follow camera. If empty, the first ThirdPersonCamera in the scene is bound to this player.")]
    [SerializeField] private ThirdPersonCamera cameraRig;

    [Header("Movement")]
    [SerializeField] private float walkSpeed = 5f;
    [SerializeField] private float sprintSpeed = 9f;
    [SerializeField] private float sprintTransitionSpeed = 10f;
    [Tooltip("m/s² when steering, sober / wasted. Lower = more momentum.")]
    [SerializeField] private float soberAcceleration = 30f;
    [SerializeField] private float wastedAcceleration = 14f;
    [Tooltip("m/s² when braking with no input, sober / wasted. Low wasted braking = you slide " +
             "and pitch forward when you stop.")]
    [SerializeField] private float soberDeceleration = 30f;
    [SerializeField] private float wastedDeceleration = 8f;
    [SerializeField, Range(0f, 1f)] private float airControl = 0.3f;
    [Tooltip("Drunk input smearing (0 = crisp).")]
    [SerializeField, Range(0f, 1f)] private float inputSlop = 0.35f;

    [Header("Facing")]
    [Tooltip("Body turn spring stiffness, sober / wasted. Lower = slower turns.")]
    [SerializeField] private float soberTurnResponse = 22f;
    [SerializeField] private float wastedTurnResponse = 9f;
    [Tooltip("Turn damping ratio when wasted. <1 overshoots.")]
    [SerializeField, Range(0.1f, 1f)] private float wastedTurnDampingRatio = 0.45f;
    [Tooltip("At full drunk, how much you move the way you FACE rather than the way you steer.")]
    [SerializeField, Range(0f, 1f)] private float facingCommitment = 0.5f;

    [Header("Drunk Steering")]
    [Tooltip("Speed bonus/penalty for moving with/against your lean (at full lean & full drunk).")]
    [SerializeField] private float leanSpeedInfluence = 0.6f;
    [Tooltip("How fast you stumble toward your lean (m/s per unit lean, full drunk).")]
    [SerializeField] private float leanDriftSpeed = 4f;
    [SerializeField] private float driftResponse = 10f;
    [Tooltip("Lurch multiplier while staggering.")]
    [SerializeField] private float staggerDriftMultiplier = 2.2f;
    [Tooltip("How much steering you keep while staggering.")]
    [SerializeField, Range(0f, 1f)] private float staggerControl = 0.35f;

    [Header("Jump & Landing")]
    [SerializeField] private float jumpForce = 6f;
    [SerializeField] private float groundCheckDistance = 0.15f;
    [SerializeField] private float fallGravityMultiplier = 2.5f;
    [SerializeField] private float lowJumpGravityMultiplier = 2f;
    [Tooltip("Downward speed above which landing kicks your balance.")]
    [SerializeField] private float hardLandingSpeed = 6f;
    [SerializeField] private float landingImpulse = 0.5f;

    [Header("Collisions")]
    [Tooltip("Impact speed below which bumping into things doesn't affect balance.")]
    [SerializeField] private float collisionSpeedThreshold = 2f;
    [SerializeField] private float collisionImpulse = 0.4f;

    [Header("Fall / Ragdoll")]
    [Tooltip("ON: the whole capsule tumbles over (no character animation). OFF: the capsule stays " +
             "upright and slides to a stop while an animated character plays fall / get-up clips.")]
    [SerializeField] private bool tumbleOnFall = true;
    [Tooltip("How quickly you slide to a stop after falling (animated falls).")]
    [SerializeField] private float fallSlideDrag = 3f;
    [SerializeField] private float fallTorqueForce = 25f;
    [SerializeField] private float fallPushForce = 4f;
    [SerializeField] private float ragdollAngularDrag = 2f;
    [SerializeField] private float ragdollSettleTime = 2.5f;
    [SerializeField] private float getUpDuration = 1.2f;
    [Tooltip("Camera shake per m/s of impact while ragdolled.")]
    [SerializeField] private float cameraShakeIntensity = 0.06f;

    // ─────────────────────────────────────────────
    //  PRIVATE STATE
    // ─────────────────────────────────────────────

    private Rigidbody _rb;
    private CapsuleCollider _capsule;
    private DrunkPhysics _drunk;

    private bool _isGrounded;
    private bool _wasGrounded;
    private float _lastVerticalSpeed;
    private Vector3 _collisionNormal;
    private bool _jumpQueued;

    // Movement
    private Vector2 _smoothedInput;
    private float _currentSpeed;
    private Vector3 _controlVel;      // input-driven horizontal velocity
    private Vector3 _driftVel;        // lean-driven stumble velocity
    private Vector3 _lastControlVel;

    // Facing spring
    private float _facingYaw, _facingTarget, _facingVel;

    // Fall/ragdoll
    private bool _isFallen;
    private bool _isGettingUp;
    private float _fallTimer;
    private float _savedAngularDrag;
    private float _savedDrag;
    private Quaternion _getUpStartRot;
    private BoxCollider _ragdollBox;

    // ─────────────────────────────────────────────
    //  INIT
    // ─────────────────────────────────────────────

    void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _rb.freezeRotation = true;
        _rb.interpolation = RigidbodyInterpolation.Interpolate; // smooth follow-cam
        _capsule = GetComponent<CapsuleCollider>();
        _drunk = GetComponent<DrunkPhysics>();
        if (_drunk == null) _drunk = gameObject.AddComponent<DrunkPhysics>();

        _capsule.material = new PhysicsMaterial("PlayerFrictionless")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum
        };

        // Visuals (body, limbs, head) are handled by DrunkBodyAnimator.

        // Multiplayer: only the local player should do this (gate on ownership later).
        if (cameraRig == null) cameraRig = FindFirstObjectByType<ThirdPersonCamera>();
        if (cameraRig != null) cameraRig.SetTarget(transform);
        else Debug.LogWarning("PlayerController: no ThirdPersonCamera in the scene.");

        _currentSpeed = walkSpeed;
    }

    void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void OnEnable()
    {
        // NightManager teleports + re-enables us at run start: resync everything.
        _facingYaw = _facingTarget = transform.eulerAngles.y;
        _facingVel = 0f;
        _controlVel = _driftVel = _lastControlVel = Vector3.zero;
        _drunk.ResetBalance();
        _drunk.OnFall += TriggerFall;
        if (cameraRig != null) cameraRig.Snap();
    }

    void OnDisable()
    {
        _drunk.OnFall -= TriggerFall;
    }

    // ─────────────────────────────────────────────
    //  UPDATE / FIXED UPDATE
    // ─────────────────────────────────────────────

    void Update()
    {
        if (_isFallen) return;
        if (Keyboard.current.spaceKey.wasPressedThisFrame) _jumpQueued = true;
    }

    void FixedUpdate()
    {
        CheckGrounded();
        if (_isFallen)
        {
            FixedUpdateFallen();
            return;
        }

        HandleLanding();
        ApplyMovement();
        HandleJump();
    }

    float Drunk => _drunk.Drunk;

    // ─────────────────────────────────────────────
    //  MOVEMENT
    // ─────────────────────────────────────────────

    void ApplyMovement()
    {
        float dt = Time.fixedDeltaTime;
        float d = Drunk;
        bool staggering = _drunk.IsStaggering;

        // --- Input (camera-relative) ---
        Vector2 raw = Vector2.zero;
        if (Keyboard.current.wKey.isPressed) raw.y += 1f;
        if (Keyboard.current.sKey.isPressed) raw.y -= 1f;
        if (Keyboard.current.aKey.isPressed) raw.x -= 1f;
        if (Keyboard.current.dKey.isPressed) raw.x += 1f;
        if (raw.sqrMagnitude > 1f) raw.Normalize();
        bool hasInput = raw.sqrMagnitude > 0.01f;

        float slopRate = Mathf.Lerp(25f, 5f, d * inputSlop);
        _smoothedInput = Vector2.Lerp(_smoothedInput, raw, 1f - Mathf.Exp(-slopRate * dt));

        Quaternion basis = cameraRig != null ? cameraRig.YawRotation : Quaternion.Euler(0f, _facingYaw, 0f);
        Vector3 intent   = basis * new Vector3(raw.x, 0f, raw.y);
        Vector3 inputDir = basis * new Vector3(_smoothedInput.x, 0f, _smoothedInput.y);

        // --- Facing: turn toward steering direction (drunk = lag + overshoot) ---
        if (hasInput) _facingTarget = Mathf.Atan2(intent.x, intent.z) * Mathf.Rad2Deg;
        float w = Mathf.Lerp(soberTurnResponse, wastedTurnResponse, d);
        float z = Mathf.Lerp(1f, wastedTurnDampingRatio, d);
        _facingVel += (w * w * Mathf.DeltaAngle(_facingYaw, _facingTarget) - 2f * z * w * _facingVel) * dt;
        _facingYaw += _facingVel * dt;
        Quaternion facingRot = Quaternion.Euler(0f, _facingYaw, 0f);
        _rb.MoveRotation(facingRot);
        Vector3 facing = facingRot * Vector3.forward;

        // Drunk: your path partly follows where your body faces, so turn overshoot = swerve.
        Vector3 moveDir = inputDir;
        float inputMag = inputDir.magnitude;
        if (inputMag > 0.001f)
            moveDir = Vector3.Slerp(inputDir / inputMag, facing, facingCommitment * d) * inputMag;

        bool sprinting = Keyboard.current.leftShiftKey.isPressed && hasInput;
        _currentSpeed = Mathf.MoveTowards(_currentSpeed, sprinting ? sprintSpeed : walkSpeed, sprintTransitionSpeed * dt);

        // --- Recover the control velocity physics left us with (removes last frame's drift) ---
        Vector3 rbHoriz = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);
        _controlVel = rbHoriz - _driftVel;

        // --- Lean shapes speed: with the lean = faster, against = slower ---
        Vector3 lean = _drunk.LeanWorld;
        float leanMag = lean.magnitude;
        float speedMul = 1f;
        if (moveDir.sqrMagnitude > 0.0001f && leanMag > 0.001f)
        {
            float along = Vector3.Dot(moveDir.normalized, lean / leanMag) * leanMag;
            speedMul = Mathf.Clamp(1f + along * leanSpeedInfluence * d, 0.5f, 1.6f);
        }

        // Steady walking pace the animation keys its stride tempo off (no lean/drift wobble).
        IntendedSpeed = _currentSpeed * Mathf.Clamp01(inputMag) * (staggering ? staggerControl : 1f);

        Vector3 targetControl = moveDir * (_currentSpeed * speedMul * StridePaceMultiplier * (staggering ? staggerControl : 1f));

        float accel = hasInput
            ? Mathf.Lerp(soberAcceleration, wastedAcceleration, d)
            : Mathf.Lerp(soberDeceleration, wastedDeceleration, d);
        if (!_isGrounded) accel *= airControl;

        _controlVel = Vector3.MoveTowards(_controlVel, targetControl, accel * dt);

        // --- Balance sim: feed it our controlled acceleration + steering intent ---
        Vector3 controlAccel = (_controlVel - _lastControlVel) / dt;
        _lastControlVel = _controlVel;
        _drunk.Step(controlAccel, intent, _controlVel.magnitude, facingRot * Vector3.right, dt);
        if (_isFallen) return; // Step may have triggered a fall

        // --- Stumble toward the lean ---
        Vector3 targetDrift = _drunk.LeanWorld * (leanDriftSpeed * d * (_drunk.IsStaggering ? staggerDriftMultiplier : 1f));
        _driftVel = Vector3.Lerp(_driftVel, targetDrift, 1f - Mathf.Exp(-driftResponse * dt));

        Vector3 total = _controlVel + _driftVel;

        // --- Don't push into walls (slide along them) ---
        if (_collisionNormal.sqrMagnitude > 0.01f)
        {
            Vector3 n = new Vector3(_collisionNormal.x, 0f, _collisionNormal.z).normalized;
            float into = Vector3.Dot(total, n);
            if (into < 0f) total -= n * into;
            float driftInto = Vector3.Dot(_driftVel, n);
            if (driftInto < 0f) _driftVel -= n * driftInto;
            _collisionNormal = Vector3.zero;
        }

        _rb.linearVelocity = new Vector3(total.x, _rb.linearVelocity.y, total.z);
    }

    // ─────────────────────────────────────────────
    //  JUMP & LANDING
    // ─────────────────────────────────────────────

    void HandleJump()
    {
        if (_jumpQueued && _isGrounded)
        {
            Vector3 v = _rb.linearVelocity;
            v.y = jumpForce;
            _rb.linearVelocity = v;
            // Drunk jump takeoff wobbles your balance a bit.
            Vector2 rnd = Random.insideUnitCircle;
            _drunk.ApplyImpulse(new Vector3(rnd.x, 0f, rnd.y) * Drunk);
        }
        _jumpQueued = false;

        if (!_isGrounded)
        {
            float extraG = _rb.linearVelocity.y < 0f ? fallGravityMultiplier - 1f
                         : !Keyboard.current.spaceKey.isPressed ? lowJumpGravityMultiplier - 1f
                         : 0f;
            if (extraG > 0f)
                _rb.linearVelocity += Vector3.up * Physics.gravity.y * extraG * Time.fixedDeltaTime;
        }
    }

    void HandleLanding()
    {
        if (_isGrounded && !_wasGrounded && -_lastVerticalSpeed > hardLandingSpeed)
        {
            float excess = -_lastVerticalSpeed - hardLandingSpeed;
            Vector2 rnd = Random.insideUnitCircle.normalized;
            Vector3 dir = (transform.forward + new Vector3(rnd.x, 0f, rnd.y)).normalized;
            _drunk.ApplyImpulse(dir * (excess * landingImpulse));
        }
        _wasGrounded = _isGrounded;
        _lastVerticalSpeed = _rb.linearVelocity.y;
    }

    void CheckGrounded()
    {
        float radius = _capsule.radius;
        float halfHeight = _capsule.height * 0.5f;
        Vector3 origin = transform.position + _capsule.center;
        _isGrounded = Physics.SphereCast(origin, radius * 0.9f, Vector3.down, out _,
                        halfHeight - radius + groundCheckDistance, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore);
    }

    // ─────────────────────────────────────────────
    //  FALL / RAGDOLL
    // ─────────────────────────────────────────────

    void TriggerFall(Vector3 direction)
    {
        if (_isFallen) return;

        _isFallen = true;
        _isGettingUp = false;
        _fallTimer = 0f;
        FallDirection = direction.sqrMagnitude > 0.01f ? direction.normalized : transform.forward;
        if (cameraRig != null) cameraRig.AddShake(0.15f);

        if (!tumbleOnFall)
        {
            // Animated fall: face the way we're falling so the fall clip goes the right way.
            _facingYaw = _facingTarget = Mathf.Atan2(FallDirection.x, FallDirection.z) * Mathf.Rad2Deg;
            _facingVel = 0f;
            _rb.MoveRotation(Quaternion.Euler(0f, _facingYaw, 0f));
            _controlVel = _driftVel = _lastControlVel = Vector3.zero;
            return;
        }

        _savedAngularDrag = _rb.angularDamping;
        _savedDrag = _rb.linearDamping;
        _rb.freezeRotation = false;
        _rb.angularDamping = ragdollAngularDrag;
        _rb.linearDamping = 1f;

        _capsule.enabled = false;
        _ragdollBox = gameObject.AddComponent<BoxCollider>();
        _ragdollBox.center = _capsule.center;
        _ragdollBox.size = new Vector3(_capsule.radius * 2f, _capsule.height, _capsule.radius * 2f);
        _ragdollBox.material = _capsule.material;

        _rb.centerOfMass = _capsule.center + Vector3.up * (_capsule.height * 0.3f);

        Vector3 pushDir = direction.sqrMagnitude > 0.01f ? direction.normalized : transform.forward;
        Vector3 topOfBody = transform.position + Vector3.up * (_capsule.height * 0.4f);
        _rb.AddForceAtPosition(pushDir * fallPushForce, topOfBody, ForceMode.Impulse);
        _rb.AddTorque(Vector3.Cross(Vector3.up, pushDir) * fallTorqueForce, ForceMode.Impulse);
    }

    void FixedUpdateFallen()
    {
        _fallTimer += Time.fixedDeltaTime;

        if (!tumbleOnFall)
        {
            // Slide to a stop on the ground while the fall / get-up clips play.
            Vector3 v = _rb.linearVelocity;
            Vector3 h = Vector3.Lerp(new Vector3(v.x, 0f, v.z), Vector3.zero, 1f - Mathf.Exp(-fallSlideDrag * Time.fixedDeltaTime));
            _rb.linearVelocity = new Vector3(h.x, v.y, h.z);

            if (!_isGettingUp)
            {
                if (_fallTimer >= ragdollSettleTime) { _isGettingUp = true; _fallTimer = 0f; }
            }
            else if (_fallTimer >= getUpDuration)
            {
                FinishGetUp();
            }
            return;
        }

        if (!_isGettingUp)
        {
            bool settled = _rb.angularVelocity.magnitude < 0.5f && _fallTimer > 1f;
            if (settled || _fallTimer >= ragdollSettleTime)
                BeginGetUp();
            return;
        }

        float progress = Mathf.Clamp01(_fallTimer / getUpDuration);
        float smooth = progress * progress * (3f - 2f * progress);
        _rb.MoveRotation(Quaternion.Slerp(_getUpStartRot,
            Quaternion.Euler(0f, _getUpStartRot.eulerAngles.y, 0f), smooth));

        if (progress >= 1f) FinishGetUp();
    }

    void BeginGetUp()
    {
        _isGettingUp = true;
        _fallTimer = 0f;

        _rb.freezeRotation = true;
        _rb.angularVelocity = Vector3.zero;
        _rb.linearVelocity = new Vector3(0f, _rb.linearVelocity.y, 0f);
        _getUpStartRot = _rb.rotation;

        // Swap back to the capsule now so the upright body doesn't clip into the floor.
        if (_ragdollBox != null) { Destroy(_ragdollBox); _ragdollBox = null; }
        _capsule.enabled = true;
    }

    void FinishGetUp()
    {
        bool wasTumbling = tumbleOnFall;
        _isFallen = false;
        _isGettingUp = false;

        if (wasTumbling)
        {
            _rb.angularDamping = _savedAngularDrag;
            _rb.linearDamping = _savedDrag;
            _rb.ResetCenterOfMass();
        }

        float yaw = _rb.rotation.eulerAngles.y;
        _rb.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
        _facingYaw = _facingTarget = yaw;
        _facingVel = 0f;

        _controlVel = _driftVel = _lastControlVel = Vector3.zero;
        _drunk.ResetBalance();
    }

    // ─────────────────────────────────────────────
    //  COLLISIONS
    // ─────────────────────────────────────────────

    void OnCollisionStay(Collision collision)
    {
        foreach (ContactPoint contact in collision.contacts)
        {
            if (contact.normal.y < 0.5f)
            {
                _collisionNormal = contact.normal;
                return;
            }
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        if (_isFallen)
        {
            float speed = collision.relativeVelocity.magnitude;
            if (!_isGettingUp && speed > 1f && cameraRig != null)
                cameraRig.AddShake(speed * cameraShakeIntensity);
            return;
        }

        foreach (ContactPoint contact in collision.contacts)
        {
            if (contact.normal.y >= 0.5f) continue; // ground
            float impact = collision.relativeVelocity.magnitude;
            if (impact < collisionSpeedThreshold) return;

            // Bonk: bounce your balance away from what you hit.
            Vector3 n = new Vector3(contact.normal.x, 0f, contact.normal.z).normalized;
            _drunk.ApplyImpulse(n * ((impact - collisionSpeedThreshold) * collisionImpulse));
            return;
        }
    }

    // ─────────────────────────────────────────────
    //  PUBLIC API
    // ─────────────────────────────────────────────

    public void SetSobriety(float value) => _drunk.SetSobriety(value);
    /// <summary>Kick balance in local space (x = right, y = forward).</summary>
    public void AddStumble(Vector2 force) => _drunk.ApplyImpulse(transform.right * force.x + transform.forward * force.y);
    /// <summary>Kick balance with a world-space force (punches, tackles, shoves).</summary>
    public void ApplyHit(Vector3 worldForce) => _drunk.ApplyImpulse(worldForce);
    public float GetDrunkFactor() => _drunk.Drunk;
    public float GetDriftPhase() => _drunk.SwayPhase;
    public bool IsFallen => _isFallen;
    /// <summary>Walking pace from input + walk/sprint, without lean or drift surges (m/s).</summary>
    public float IntendedSpeed { get; private set; }
    /// <summary>Set by the character animator so the body speeds up / hesitates with the clip's steps.</summary>
    public float StridePaceMultiplier { get; set; } = 1f;
    public bool IsGettingUp => _isGettingUp;
    public Vector3 FallDirection { get; private set; }
    public float WalkSpeed => walkSpeed;
    public float SprintSpeed => sprintSpeed;
    public float GetUpDuration => getUpDuration;
    public bool IsGrounded => _isGrounded;
    public DrunkPhysics Drunkness => _drunk;
    /// <summary>0 at walk speed, 1 at full sprint.</summary>
    public float Sprint01(float speed) => Mathf.Clamp01((speed - walkSpeed) / Mathf.Max(0.01f, sprintSpeed - walkSpeed));
}
