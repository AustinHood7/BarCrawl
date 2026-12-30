using UnityEngine;

/// <summary>
/// BarCrawl PlayerController (third person)
///
/// Clean locomotion with drunkenness layered on top via <see cref="DrunkPhysics"/>.
/// The player always has agency; alcohol makes that agency carry momentum and wobble.
///
///   • Movement      — Move input (via <see cref="PlayerInputReader"/>) is relative to the <see cref="ThirdPersonCamera"/>. Drives a
///                     "control velocity"; drunk = lower acceleration/braking, so you carry momentum.
///   • Facing        — the body turns toward where you're steering. Drunk turns lag and overshoot,
///                     and your path partly follows the way you're facing, so overshoot = you swerve.
///   • Lean drift    — you stumble toward wherever your balance is leaning. Moving WITH your lean
///                     is faster; against it is slower.
///   • Stagger       — balance goes critical → hard lurch with reduced control. Counter-steer
///                     against the lean to save it, or fall (ragdoll + get-up).
///   • Visible body  — the body pivots at the feet to show lean. In third person this is the
///                     main drunk read, so it's exaggerated.
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider), typeof(DrunkPhysics))]
[RequireComponent(typeof(PlayerInputReader))]
public class PlayerController : MonoBehaviour
{
    // ─────────────────────────────────────────────
    //  INSPECTOR SETTINGS
    // ─────────────────────────────────────────────

    [Header("Camera")]
    [Tooltip("Follow camera. If empty, the first ThirdPersonCamera in the scene is bound to this player.")]
    [SerializeField] private ThirdPersonCamera cameraRig;

    [Header("Movement")]
    [Tooltip("Default pace (m/s). 3 = a jog: the run clip plays at its native speed.")]
    [SerializeField] private float walkSpeed = 3f;
    [SerializeField] private float sprintSpeed = 6f;
    [SerializeField] private float sprintTransitionSpeed = 10f;
    [Tooltip("m/s² when steering, sober / wasted. Lower = more momentum.")]
    [SerializeField] private float soberAcceleration = 30f;
    [SerializeField] private float wastedAcceleration = 14f;
    [Tooltip("m/s² when braking with no input, sober / wasted. Low wasted braking = you slide " +
             "and pitch forward when you stop.")]
    [SerializeField] private float soberDeceleration = 30f;
    [SerializeField] private float wastedDeceleration = 8f;
    [SerializeField, Range(0f, 1f)] private float airControl = 0.3f;

    [Header("Run-up (momentum builds on a straight run)")]
    [Tooltip("Sprinting in a steady direction builds speed: extra top speed at full run-up, sober / wasted (fraction of sprint speed).")]
    [SerializeField] private float runUpBonusSober = 0.3f;
    [SerializeField] private float runUpBonusWasted = 0.5f;
    [Tooltip("Seconds of steady sprinting to reach full run-up.")]
    [SerializeField] private float runUpTime = 3.5f;
    [Tooltip("How closely you must keep steering along your path for it to build (cosine; 0.85 ≈ within 30°).")]
    [SerializeField, Range(0f, 1f)] private float runUpAlign = 0.85f;
    [Tooltip("Run-up lost per second when you stop sprinting, let go or steer off your path (scaled by how far off).")]
    [SerializeField] private float runUpDecay = 0.6f;
    [Tooltip("Grip left at full run-up: acceleration and braking are multiplied by this, so stopping and turning " +
             "at speed takes room. Pulling back on the stick stops you faster than letting go.")]
    [SerializeField, Range(0.1f, 1f)] private float runUpGrip = 0.55f;
    [Tooltip("Path bend multiplier at full run-up: at speed, sway carries you further off line.")]
    [SerializeField] private float runUpDrift = 1.25f;
    [Tooltip("Drunk input smearing (0 = crisp).")]
    [SerializeField, Range(0f, 1f)] private float inputSlop = 0.35f;

    [Header("Facing")]
    [Tooltip("Body turn spring stiffness, sober / wasted. Lower = slower turns.")]
    [SerializeField] private float soberTurnResponse = 22f;
    [SerializeField] private float wastedTurnResponse = 9f;
    [Tooltip("Turn damping ratio when wasted. <1 overshoots.")]
    [SerializeField, Range(0.1f, 1f)] private float wastedTurnDampingRatio = 0.45f;
    [Tooltip("At full drunk, how much you move the way you FACE rather than the way you steer. Keep it low: " +
             "the steering stays honest, the lean does the drunk.")]
    [SerializeField, Range(0f, 1f)] private float simpleFacingCommitment = 0.15f;
    [Tooltip("Turn speed multiplier while a punch holds the facing toward the aim.")]
    [SerializeField] private float aimTurnBoost = 2f;

    [Header("Standing Still")]
    [Tooltip("Idle: lean drift can't carry you further than this (m) from where you stopped.")]
    [SerializeField] private float idleRadius = 0.9f;

    [Header("Drunk Steering")]
    [Tooltip("While moving you always go where you steer, bent by the lean: degrees your path curves toward the " +
             "side you lean at full lean and full drunk. Steer a little against it to go straight.")]
    [SerializeField] private float leanBend = 65f;
    [Tooltip("Slowest you go steering straight against your lean (fraction of your pace): never a stall.")]
    [SerializeField, Range(0.3f, 1f)] private float leanMinSpeed = 0.7f;
    [Tooltip("Fastest you go with your lean behind you (fraction of your pace).")]
    [SerializeField, Range(1f, 2f)] private float leanMaxSpeed = 1.2f;
    [Tooltip("Share of the free lean drift left while you're steering (full when standing still or staggering), " +
             "so the lean shapes your movement instead of fighting it.")]
    [SerializeField, Range(0f, 1f)] private float movingDriftFraction = 0.25f;
    [Tooltip("Speed bonus/penalty for moving with/against your lean (at full lean & full drunk).")]
    [SerializeField] private float leanSpeedInfluence = 0.6f;
    [Tooltip("How fast you stumble toward your lean (m/s per unit lean, full drunk).")]
    [SerializeField] private float leanDriftSpeed = 4f;
    [SerializeField] private float driftResponse = 10f;
    [Tooltip("Lurch multiplier while staggering.")]
    [SerializeField] private float staggerDriftMultiplier = 2.2f;
    [Tooltip("How much steering you keep while staggering.")]
    [SerializeField, Range(0f, 1f)] private float staggerControl = 0.35f;

    [Header("Properly wasted (ramps in past DrunkPhysics' Wasted Start)")]
    [Tooltip("Extra path bend from the lean at full drunk (fraction).")]
    [SerializeField] private float wastedBend = 0.45f;
    [Tooltip("Extra stumble speed toward the lean at full drunk (fraction).")]
    [SerializeField] private float wastedDrift = 0.4f;
    [Tooltip("Grip lost at full drunk (fraction): longer slides, wider turns.")]
    [SerializeField, Range(0f, 0.8f)] private float wastedGripLoss = 0.3f;
    [Tooltip("How far you shuffle about while standing still, wasted (m).")]
    [SerializeField] private float idleRadiusWasted = 1.4f;
    [Tooltip("Share of the trip chance when you run into something low without staggering first.")]
    [SerializeField, Range(0f, 1f)] private float wastedTrip = 0.6f;
    [Tooltip("How much later your legs answer the stick at full drunk (fraction).")]
    [SerializeField, Range(0f, 0.8f)] private float wastedLag = 0.5f;

    [Header("Jump & Landing")]
    [SerializeField] private float jumpForce = 5.2f;
    [Tooltip("Above this ground speed (m/s) a jump uses the running-jump animation.")]
    [SerializeField] private float runningJumpSpeed = 2.2f;
    [SerializeField] private float groundCheckDistance = 0.15f;
    [Tooltip("Gravity multiplier while rising with jump held. >1 = snappier, less floaty.")]
    [SerializeField] private float riseGravityMultiplier = 1.8f;
    [SerializeField] private float fallGravityMultiplier = 2.5f;
    [SerializeField] private float lowJumpGravityMultiplier = 3.5f;
    [Tooltip("Downward speed above which landing kicks your balance.")]
    [SerializeField] private float hardLandingSpeed = 7f;
    [SerializeField] private float landingImpulse = 0.5f;

    [Header("Collisions")]
    [Tooltip("Impact speed below which bumping into things doesn't affect balance.")]
    [SerializeField] private float collisionSpeedThreshold = 2f;
    [SerializeField] private float collisionImpulse = 0.4f;
    [Tooltip("Slamming into something this fast (m/s) knocks you down as a ragdoll: barely drunk / fully wasted. Sober never.")]
    [SerializeField] private float hardImpactSpeedTipsy = 6.5f;
    [SerializeField] private float hardImpactSpeedWasted = 4.5f;
    [SerializeField, Range(0f, 1f)] private float hardImpactMinDrunk = 0.3f;
    [Tooltip("A ragdoll also needs a square hit: head-on share of your speed (cosine; 0.75 ≈ within 40° of straight on).")]
    [SerializeField, Range(0f, 1f)] private float hardImpactSquareness = 0.75f;
    [Tooltip("Hitting something big (wall, car, person: taller than ~1 m, at body height) this fast head-on staggers you: barely drunk / fully wasted (m/s).")]
    [SerializeField] private float staggerImpactSpeedTipsy = 4.5f;
    [SerializeField] private float staggerImpactSpeedWasted = 2.8f;
    [Tooltip("How far an impact stagger throws your balance: at the stagger speed / at the ragdoll speed (0.7 = stagger, 1 = fall).")]
    [SerializeField] private Vector2 staggerImpactPeak = new Vector2(0.78f, 0.95f);
    [Tooltip("Bounce off what you hit: fraction of the head-on speed thrown back.")]
    [SerializeField, Range(0f, 1f)] private float collisionBounce = 0.3f;
    [Tooltip("Running into a pedestrian: hit force per m/s of head-on speed (pedestrians stagger at 2.5, go down at 7). " +
             "People absorb the hit: they never stagger or floor you like a wall would.")]
    [SerializeField] private float pedestrianHitScale = 1.6f;
    [Tooltip("Getting turned along what you clipped: degrees/s of spin per m/s of impact (more when drunk).")]
    [SerializeField] private float collisionSpin = 45f;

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
    [Tooltip("With a CharacterRagdoll: get up once the body has been still this long (and at least Min Down Time down).")]
    [SerializeField] private float ragdollStillTime = 1f;
    [Tooltip("Minimum time on the ground at the lowest drunkenness that can fall (seconds).")]
    [SerializeField] private float ragdollMinDownTime = 2.5f;
    [Tooltip("Minimum time on the ground when fully wasted (seconds).")]
    [SerializeField] private float ragdollMinDownTimeWasted = 4.5f;

    [Header("Trips")]
    [Tooltip("Bumping into something while staggering can trip you: chance per bump at full drunk.")]
    [SerializeField, Range(0f, 1f)] private float tripChance = 0.6f;
    [Tooltip("Below this drunkenness you never trip.")]
    [SerializeField, Range(0f, 1f)] private float tripMinDrunk = 0.4f;
    [Tooltip("Speed (m/s) at which a bump becomes a likely trip.")]
    [SerializeField] private float tripSpeed = 3f;

    // ─────────────────────────────────────────────
    //  PRIVATE STATE
    // ─────────────────────────────────────────────

    private Rigidbody _rb;
    private CapsuleCollider _capsule;
    private DrunkPhysics _drunk;
    private PlayerInputReader _input;

    private bool _isGrounded;
    private bool _wasGrounded;
    private float _lastVerticalSpeed;
    private Vector3 _collisionNormal;
    private bool _jumpQueued, _dodgeQueued;
    private Vector3 _dodgeDirection;
    private float _dodgeRemaining, _nextDodge;
    const float DodgeDuration = 0.18f, DodgeCooldown = 0.52f, DodgeDistance = 1.35f;
    float _stepBufferUntil;
    const float DashDuration = .24f, DashDistance = 1.8f;
    // Dodge at a sprint: a slide on your back, feet first. PlayerCombat does the kicking.
    const float KickDuration = .6f, KickDistance = 3.2f;
    bool _slideKick;
    /// <summary>0..1 through a slide kick, 0 otherwise. Synced, so everyone sees the pose.</summary>
    public float SlidePhase { get; private set; }
    public bool SlideKicking => SlidePhase > 0f;
    public Vector3 SlideDirection => _dodgeDirection;
    bool _wasSprinting, _dashQueued, _groundDash;
    Vector2 _dashInput;
    float _firstTap = -1f;
    public Vector3 DashDirection => _dodgeDirection;
    public float DashPhase { get; private set; }
    public bool Dashing => DashPhase > 0;
    public bool Dodging => _dodgeRemaining > 0f;

    // Movement
    private Vector2 _smoothedInput;
    private float _currentSpeed;
    private Vector3 _controlVel;      // input-driven horizontal velocity
    private Vector3 _driftVel;        // lean-driven stumble velocity
    private Vector3 _lastControlVel;

    // Facing spring
    private float _facingYaw, _facingTarget, _facingVel;
    // Aim hold (punches face where the camera looks)
    private float _aimYaw, _aimHold;

    /// <summary>The camera bound to this player (local player only).</summary>
    public ThirdPersonCamera CameraRig => cameraRig;

    /// <summary>
    /// Face <paramref name="yaw"/> for the next <paramref name="seconds"/>, overriding the steering direction, with a
    /// quicker turn (still the drunk spring, so a wasted swing can overshoot). PlayerCombat aims punches with it.
    /// </summary>
    public void HoldFacing(float yaw, float seconds)
    {
        _aimYaw = yaw;
        _aimHold = Mathf.Max(_aimHold, seconds);
    }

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
        // Jump landings arrive at ~8 m/s (16 cm per physics step): discrete detection lets the
        // capsule sink into a box for a frame and pop back out.
        _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; // also valid when remote copies go kinematic
        _capsule = GetComponent<CapsuleCollider>();
        _drunk = GetComponent<DrunkPhysics>();
        if (_drunk == null) _drunk = gameObject.AddComponent<DrunkPhysics>();
        _input = GetComponent<PlayerInputReader>();

        _capsule.material = new PhysicsMaterial("PlayerFrictionless")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum
        };

        // Visuals (body, limbs, head) are handled by DrunkBodyAnimator.

        // Networked players bind the camera from NetworkPlayer, for the local owner only.
        if (GetComponent<Unity.Netcode.NetworkObject>() == null) BindCamera(cameraRig);

        _currentSpeed = walkSpeed;
    }

    void OnEnable()
    {
        // NightManager teleports + re-enables us at run start: resync everything.
        _facingYaw = _facingTarget = transform.eulerAngles.y;
        _facingVel = 0f;
        jumpDrive = false;
        _airMoveReady = false;
        _rebound = _erupting = _pressing = false;
        _controlVel = _driftVel = _lastControlVel = Vector3.zero; RunUp = 0f; _wasIdle = false;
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
        if (_isRemote) return;
        // Detect edges on the bound sprint action, without delaying normal sprint.
        bool sprint = _input.SprintHeld;
        bool pressed = _input.SprintPressed || (sprint && !_wasSprinting);
        _wasSprinting = sprint;
        if (_isFallen || _isGettingUp || InputBlocked || Dodging || !_isGrounded || _drunk.IsStaggering)
            _firstTap = -1f;
        else if (pressed)
        {
            float now = Time.unscaledTime;
            _dashQueued = now - _firstTap <= 0.30f;
            if (_dashQueued) _dashInput = _input.Move;
            _firstTap = _dashQueued ? -1f : now;
        }
        if (_isFallen)
        {
            if (_input.DodgePressed && !InputBlocked && CanRoll) Roll();
            return;
        }
        if (_input.DodgePressed && !InputBlocked)
        {
            _dodgeQueued = true;
            _stepBufferUntil = Time.time + .09f;
        }
        if (_input.JumpPressed && !InputBlocked && !Dodging) _jumpQueued = true;
    }

    void FixedUpdate()
    {
        if (Hidden && !_isFallen) return;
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


    CharacterRagdoll _ragdoll;
    bool _ragdollSearched;
    float _stillTimer;
    float _staggerBlend;
    Vector3 _preStepVel;
    Vector3 _idleAnchor;
    bool _wasIdle;
    CharacterRagdoll Ragdoll
    {
        get
        {
            if (!_ragdollSearched || _ragdoll == null) { _ragdoll = GetComponentInChildren<CharacterRagdoll>(); _ragdollSearched = true; }
            return _ragdoll != null && _ragdoll.enabled ? _ragdoll : null;
        }
    }

    // ─────────────────────────────────────────────
    //  MOVEMENT
    // ─────────────────────────────────────────────

    void ApplyMovement()
    {
        float dt = Time.fixedDeltaTime;
        float d = Drunk;
        bool staggering = _drunk.IsStaggering;
        // Ease in and out of a stagger so speed and lurch don't jump in one frame.
        _staggerBlend = Mathf.MoveTowards(_staggerBlend, staggering ? 1f : 0f, dt / 0.35f);
        float staggerSpeed = Mathf.Lerp(1f, staggerControl, _staggerBlend);

        // --- Input (camera-relative) ---
        Vector2 raw = InputBlocked ? Vector2.zero : _input.Move; // WASD / arrows / left stick (analog: partial tilt = slower)
        if (raw.sqrMagnitude > 1f) raw.Normalize();
        bool hasInput = raw.sqrMagnitude > 0.01f;

        float slopRate = Mathf.Lerp(25f, 5f, d * inputSlop) * (1f - wastedLag * _drunk.Wasted);
        _smoothedInput = Vector2.Lerp(_smoothedInput, raw, 1f - Mathf.Exp(-slopRate * dt));

        Quaternion basis = cameraRig != null ? cameraRig.YawRotation : Quaternion.Euler(0f, _facingYaw, 0f);
        Vector3 intent   = basis * new Vector3(raw.x, 0f, raw.y);
        Vector3 inputDir = basis * new Vector3(_smoothedInput.x, 0f, _smoothedInput.y);

        // --- Facing: turn toward steering direction (drunk = lag + overshoot) ---
        if (hasInput) _facingTarget = Mathf.Atan2(intent.x, intent.z) * Mathf.Rad2Deg;
        float w = Mathf.Lerp(soberTurnResponse, wastedTurnResponse, d);
        float z = Mathf.Lerp(1f, wastedTurnDampingRatio, d);
        if (_aimHold > 0f) { _aimHold -= dt; _facingTarget = _aimYaw; w *= aimTurnBoost; }
        // Sub-stepped: a stiff spring (aim turns) in one 50 Hz step overshoots and spins.
        int sub = Mathf.Max(1, Mathf.CeilToInt(w * dt / 0.25f));
        float h = dt / sub;
        for (int i = 0; i < sub; i++)
        {
            _facingVel += (w * w * Mathf.DeltaAngle(_facingYaw, _facingTarget) - 2f * z * w * _facingVel) * h;
            _facingYaw += _facingVel * h;
        }
        Quaternion facingRot = Quaternion.Euler(0f, _facingYaw, 0f);
        _rb.MoveRotation(facingRot);
        Vector3 facing = facingRot * Vector3.forward;

        // Drunk: your path partly follows where your body faces, so turn overshoot = swerve.
        Vector3 moveDir = inputDir;
        float inputMag = inputDir.magnitude;
        if (inputMag > 0.001f)
            moveDir = Vector3.Slerp(inputDir / inputMag, facing,
                                    simpleFacingCommitment * d) * inputMag;

        bool sprinting = _input.SprintHeld && hasInput && !InputBlocked;
        bool shoes = _drunk.Wears(BarGood.Shoes), skates = _drunk.Wears(Ware.Skates);
        float soles = skates ? WareTable.SkateSpeed : _drunk.Wears(Ware.Slippers) ? WareTable.SlipperSpeed : 1f;
        _currentSpeed = Mathf.MoveTowards(_currentSpeed, sprinting ? sprintSpeed * (shoes ? 1.12f : 1f) * (1f + _drunk.Level(Trait.Wired) * .28f + (_drunk.Liability ? .18f : 0f)) * soles : walkSpeed * soles, sprintTransitionSpeed * dt);

        // --- Recover the control velocity physics left us with (removes last frame's drift) ---
        Vector3 rbHoriz = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);
        _controlVel = rbHoriz - _driftVel;
        if (_stepVel != Vector3.zero)
        {
            // The punch step is on top of your own walking. Take back what is left of it, or it feeds itself.
            Vector3 way = _stepVel.normalized;
            _controlVel -= way * Mathf.Clamp(Vector3.Dot(_controlVel, way), 0f, _stepVel.magnitude);
            _stepVel = Vector3.zero;
        }

        // --- The lean distorts where you go, it never cancels it: the sideways part bends your path toward
        //     the side you lean, the forward/back part speeds you up or slows you (never to a stall) ---
        Vector3 lean = _drunk.LeanWorld;
        float speedMul = 1f;
        float momentumNow = RunUp * Mathf.Clamp01(_controlVel.magnitude / Mathf.Max(0.1f, sprintSpeed));
        if (inputMag > 0.001f && lean.sqrMagnitude > 0.000001f)
        {
            Vector3 dir = moveDir / inputMag;
            Vector3 side = Vector3.Cross(Vector3.up, dir);   // right of the path
            float along = Vector3.Dot(lean, dir);
            float sideways = Vector3.Dot(lean, side);
            float bend = Mathf.Clamp(sideways * leanBend * Mathf.Max(_drunk.Impaired, 0.65f * _drunk.Trip) * Mathf.Lerp(1f, runUpDrift, momentumNow) * (1f + wastedBend * _drunk.Wasted), -60f - 15f * _drunk.Wasted, 60f + 15f * _drunk.Wasted);
            moveDir = Quaternion.Euler(0f, bend, 0f) * moveDir;
            speedMul = Mathf.Clamp(1f + along * leanSpeedInfluence * d, leanMinSpeed, leanMaxSpeed);
        }

        // --- Run-up: a straight sprint keeps getting faster; steering off your path or letting go bleeds it ---
        float ctrlSpeed = _controlVel.magnitude;
        float align = ctrlSpeed > 0.5f && inputMag > 0.1f ? Vector3.Dot(_controlVel / ctrlSpeed, moveDir / inputMag) : -1f;
        bool building = sprinting && _isGrounded && staggerSpeed > 0.99f && align >= runUpAlign && ctrlSpeed >= sprintSpeed * 0.8f;
        if (building) RunUp = Mathf.MoveTowards(RunUp, 1f, dt / Mathf.Max(0.1f, runUpTime));
        else if (_isGrounded) RunUp = Mathf.MoveTowards(RunUp, 0f, runUpDecay * dt * (1f + 2f * Mathf.Clamp01((runUpAlign - align) * 2f)));
        float runBonus = 1f + Mathf.Lerp(runUpBonusSober, runUpBonusWasted, d) * Mathf.SmoothStep(0f, 1f, RunUp);

        // Steady walking pace the animation keys its stride tempo off (no lean/drift wobble).
        IntendedSpeed = _currentSpeed * runBonus * Mathf.Clamp01(inputMag) * staggerSpeed;

        Vector3 targetControl = moveDir * (_currentSpeed * runBonus * speedMul * StridePaceMultiplier * ActionSpeedMultiplier * Burden
                                           * staggerSpeed);

        float accel = hasInput
            ? Mathf.Lerp(soberAcceleration, wastedAcceleration, d)
            : Mathf.Lerp(soberDeceleration, wastedDeceleration, d);
        // Momentum: the faster you're going, the less grip you have to brake or turn. Hold the run-up only
        // while it's real speed, so a crawl never feels slippery.
        float momentum = RunUp * Mathf.Clamp01(ctrlSpeed / Mathf.Max(0.1f, sprintSpeed));
        accel *= Mathf.Lerp(1f, runUpGrip, momentum);
        accel *= 1f - wastedGripLoss * _drunk.Wasted;
        if (Twists.Slippery) accel *= Twists.StormGrip;
        if (shoes) accel *= 1.5f;
        if (skates) accel *= WareTable.SkateGrip;
        if (!hasInput) accel *= 1f - .46f * _drunk.Level(Trait.Loose);
        else if (ctrlSpeed > .5f && align < .8f) accel *= 1f - .35f * _drunk.Level(Trait.Fearless);
        if (_drunk.Combo(Trait.Fearless,Trait.Wired))
        {
            if (sprinting) targetControl *= 1f + .18f * RunUp;
            if (!hasInput || align < .5f) accel *= .65f;
        }
        if (_drunk.Mix.Additive == Mixer.SparkDust)
        {
            if (sprinting) targetControl *= 1.32f;
            if (!hasInput || align < .5f) accel *= .35f;
        }
        if (_isGrounded && _rb.linearVelocity.y <= 0f) _diving = false;
        if (!_isGrounded) accel *= _diving ? 0.05f : airControl;

        _controlVel = Vector3.MoveTowards(_controlVel, targetControl, accel * dt);

        // --- Balance sim: feed it our controlled acceleration + steering intent ---
        Vector3 controlAccel = (_controlVel - _lastControlVel) / dt;
        _lastControlVel = _controlVel;
        // Speeding up along your path never leans you back (a run builds, it doesn't pull you over backwards);
        // braking and turning still throw your balance.
        float pathSpeed = _controlVel.magnitude;
        if (pathSpeed > 0.1f)
        {
            Vector3 pathDir = _controlVel / pathSpeed;
            float along = Vector3.Dot(controlAccel, pathDir);
            if (along > 0f) controlAccel -= pathDir * along;
        }
        // Standing still: remember where, so the lean sways you around that spot instead of off into a wall.
        bool idle = _drunk.IsIdle;
        if (idle && !_wasIdle) _idleAnchor = transform.position;
        _wasIdle = idle;
        Vector3 idleOffset = idle ? transform.position - _idleAnchor : Vector3.zero;
        idleOffset.y = 0f;
        _drunk.IdleOffset = idleOffset;
        _drunk.Step(controlAccel, intent, _controlVel.magnitude, facingRot * Vector3.right, dt);
        if (_isFallen) return; // Step may have triggered a fall

        // --- Stumble toward the lean ---
        // Free drift: full when standing still (the shuffle) or staggering (a hit carries you); while you steer,
        // only a little is left, because the lean already bends your path.
        float driftShare = Mathf.Lerp(Mathf.Lerp(1f, movingDriftFraction, Mathf.Clamp01(inputMag)), 1f, _staggerBlend);
        Vector3 targetDrift = _drunk.LeanWorld * (leanDriftSpeed * (1f + wastedDrift * _drunk.Wasted) * Mathf.Max(d, 0.5f * _drunk.Trip) * driftShare
                                                  * Mathf.Lerp(1f, staggerDriftMultiplier * _drunk.StaggerIntensity, _staggerBlend));
        targetDrift *= 1f + .6f * _drunk.Level(Trait.Wobbly) + (_drunk.Combo(Trait.Loose,Trait.Wobbly) ? .25f : 0f);
        targetDrift *= Mathf.Lerp(0.35f, 1f, Burden);   // dead weight holds your lurches back too
        _driftVel = Vector3.Lerp(_driftVel, targetDrift, 1f - Mathf.Exp(-driftResponse * dt));

        // Idle: never let the drift carry you past the radius (only the outward part is removed).
        if (idle && idleOffset.magnitude > Mathf.Lerp(idleRadius, idleRadiusWasted, _drunk.Wasted))
        {
            Vector3 outDir = idleOffset.normalized;
            float outward = Vector3.Dot(_driftVel, outDir);
            if (outward > 0f) _driftVel -= outDir * outward;
        }
        Vector3 total = _controlVel + _driftVel;
        // Commit once in camera space. Move through the same collision path as walking.
        var airDodge = _drunk.AirDodge(hasInput);
        if (!_isGrounded && _airMoveReady && airDodge == DrinkMove.HeavyDrop &&
            _dodgeQueued && !InputBlocked && !_drunk.IsStaggering)
        {
            _airMoveReady = false;
            _rb.linearVelocity = Vector3.down * 13f;
            total = Vector3.zero;
        }
        if (!_isGrounded && _airMoveReady && airDodge == DrinkMove.Eruption && _dodgeQueued && !InputBlocked && !_drunk.IsStaggering)
        {
            _airMoveReady = _dodgeQueued = false;
            _erupting = true;
            _rb.linearVelocity = Vector3.down * 15f;
            total = Vector3.zero;
        }
        bool dash = !_isGrounded && _airMoveReady && airDodge is DrinkMove.Dash or DrinkMove.FlyingPress && _dodgeQueued;
        if (dash && !_isGrounded && _airMoveReady) _pressing = airDodge == DrinkMove.FlyingPress;
        if ((_dodgeQueued || _dashQueued) && !InputBlocked && (_isGrounded || dash) && !_jumpQueued &&
            !_drunk.IsStaggering && Time.time >= _nextDodge)
        {
            _airDash = dash;
            if (dash)
            {
                _airMoveReady = false;
                var velocity = _rb.linearVelocity;
                velocity.y = Mathf.Max(0f, velocity.y);
                _rb.linearVelocity = velocity;
            }
            _groundDash = !dash && _dashQueued;
            Vector3 direction = _groundDash ? basis * new Vector3(_dashInput.x,0,_dashInput.y) : intent;
            _dodgeDirection = direction.sqrMagnitude > .01f ? direction.normalized :
                basis * (_groundDash || dash ? Vector3.forward : Vector3.back);
            if (_groundDash) _dodgeDirection = _drunk.SwayAim(_dodgeDirection, 20f).normalized;   // drunk: you dash where you sway
            _sliding = !_groundDash && !dash && _drunk.Mix.Move == DrinkMove.IceSlide;
            _slideKick = !CoreMode.On && !_groundDash && !dash && sprinting && ctrlSpeed > sprintSpeed * .55f &&
                Vector3.Dot(_controlVel / ctrlSpeed, _dodgeDirection) > .6f;
            if (_slideKick) _dodgeDirection = _drunk.SwayAim(_dodgeDirection, 18f).normalized;
            _dodgeRemaining = _sliding ? SlideDuration : _slideKick ? KickDuration : _groundDash ? DashDuration : DodgeDuration;
            _nextDodge = Time.time + (_slideKick ? 1f : _groundDash || _airDash || _sliding ? .7f : _drunk.Can(DrinkMove.Footwork) ? .24f : DodgeCooldown);
            _dodgeQueued = false;
        }
        _dashQueued = false;
        // A step pressed just before recovery comes out on the first eligible tick.
        _dodgeQueued &= _isGrounded && !InputBlocked && !_drunk.IsStaggering && !_jumpQueued &&
            _nextDodge <= _stepBufferUntil && Time.time < _stepBufferUntil;
        DashPhase = SlidePhase = 0;
        if (InputBlocked || _drunk.IsStaggering) _dodgeRemaining = 0f;
        if (Dodging)
        {
            float duration = _sliding ? SlideDuration : _slideKick ? KickDuration : _groundDash ? DashDuration : DodgeDuration;
            float before = _dodgeRemaining / duration;
            _dodgeRemaining = Mathf.Max(0f, _dodgeRemaining - dt);
            float after = _dodgeRemaining / duration;
            if (_groundDash && Dodging) DashPhase = 1f - after;
            float step = Mathf.SmoothStep(0f, 1f, before) - Mathf.SmoothStep(0f, 1f, after);
            if (_slideKick)
            {
                if (Dodging) SlidePhase = 1f - after;
                step = Mathf.Pow(before, 1.5f) - Mathf.Pow(after, 1.5f);   // off at sprint speed, then friction
                HoldFacing(Mathf.Atan2(_dodgeDirection.x, _dodgeDirection.z) * Mathf.Rad2Deg, 0.05f);
            }
            float reach = 1f + .38f * _drunk.Level(Trait.Loose);
            if (_drunk.Mix.Additive == Mixer.SparkDust && (_airDash || _sliding)) reach *= 2f;
            if (_drunk.Can(DrinkMove.Footwork)) reach += .3f;
            if (_groundDash && _drunk.Combo(Trait.Fearless,Trait.Wobbly)) reach += .35f;
            total = _dodgeDirection * ((_sliding ? 4.6f : _slideKick ? KickDistance : _airDash ? 3.2f : _groundDash ? DashDistance : DodgeDistance) * reach * step / dt) + _driftVel;
        }

        if (_stepLeft > 0f)
        {
            float share = Mathf.Min(1f, _stepLeft / dt);   // the last tick only covers what is left
            _stepLeft -= dt;
            if (!Dodging && _isGrounded) { _stepVel = _stepIn * share; total += _stepVel; _wasIdle = false; }
        }

        var holder = NetworkPlayer.HolderOf(transform);
        if (holder != null && !Dodging) total = total * 0.25f + holder.PullFor(transform.position);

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
        _preStepVel = new Vector3(total.x, 0f, total.z);   // for collisions: the speed we had going in
    }

    // ─────────────────────────────────────────────
    //  JUMP & LANDING
    // ─────────────────────────────────────────────

    // Owner only. A real takeoff grants one burst, shared by both hands.
    bool jumpDrive, _airMoveReady, _airDash, _extraShot, _sliding;
    float _wingTime;
    bool _diving;
    bool _erupting, _pressing;   // house specials: Volcano Bowl, El Luchador
    bool _rebound;
    const float SlideDuration = .62f;
    internal bool CanJumpPunch => jumpDrive && !_isGrounded && !_isFallen && !Dodging && !InputBlocked;
    /// <param name="cover">Metres to cover before you land (click punch); 0 = the fixed push of the free-hand dive.</param>
    internal void DriveJumpPunch(Vector3 aim, float cover = 0f)
    {
        if (!CanJumpPunch) return;
        jumpDrive = false;
        Vector3 forward = Vector3.ProjectOnPlane(aim, Vector3.up).normalized;
        Vector3 v = _rb.linearVelocity;
        float room = sprintSpeed + 1.5f - Vector3.Dot(v, forward);
        if (cover > 0f)
        {
            // Straight at them, and the air doesn't brake it.
            v = forward * Mathf.Clamp(cover / 0.24f, 3.8f, sprintSpeed + 2f) * (1f - 0.35f * _drunk.Impaired) + Vector3.up * v.y;
            _diving = true;
        }
        else v += forward * Mathf.Clamp(room, 0f, 3.8f);
        v.y = cover > 0f ? 1.2f : Mathf.Min(v.y, 0.6f);
        _rb.linearVelocity = v;
    }

    float TakeoffSpeed => jumpForce * (_drunk.Wears(Ware.MoonBoots) ? WareTable.MoonJump : 1f) * (1f + (_drunk.Combo(Trait.Loose,Trait.Wired) ? .22f : 0f));

    float _boostAt = -99f;
    /// <summary>Seconds until the keg pack has pressure again.</summary>
    public float BoostWait => Mathf.Max(0f, _boostAt + WareTable.BoostWait - Time.time);

    /// <summary>Keg pack: up, and on the way you were going (or facing).</summary>
    void Boost()
    {
        _boostAt = Time.time;
        Vector3 v = _rb.linearVelocity, way = Vector3.ProjectOnPlane(v, Vector3.up);
        way = way.sqrMagnitude > 1f ? way.normalized : transform.forward;
        _rb.linearVelocity = new Vector3(v.x, WareTable.BoostUp, v.z) + way * WareTable.BoostAhead;
        _drunk.ApplyImpulse(-way * (1.2f + 1.6f * _drunk.Impaired));
        if (CameraRig != null) CameraRig.AddShake(.25f);
        OnJumped?.Invoke(true);
        if (TryGetComponent<NetworkPlayer>(out var net)) net.Boosted();
    }

    void HandleJump()
    {
        // The ground probe can overlap the floor for another tick on ascent.
        if (_isGrounded && _rb.linearVelocity.y <= 0f) jumpDrive = _airMoveReady = false;
        bool second = !_isGrounded && _airMoveReady && (_drunk.Mix.Move == DrinkMove.DoubleJump || _drunk.Mix.Move == DrinkMove.DoubleShot);
        bool bounce = _drunk.Mix.Move == DrinkMove.Hops && _isGrounded && _rb.linearVelocity.y <= 0f &&
                      _input.JumpHeld && !Dodging && !_drunk.IsStaggering;
        if ((_jumpQueued || bounce) && !InputBlocked && (second || (_isGrounded && !_airMoveReady)))
        {
            Vector3 v = _rb.linearVelocity;
            float planar = new Vector2(v.x, v.z).magnitude;
            if (!second) _rebound = _drunk.Mix.Additive == Mixer.Jellybeans;
            v.y = TakeoffSpeed * (_rebound && _drunk.Mix.Move == DrinkMove.Hops ? 1.45f : 1f);
            if (_drunk.Mix.Move == DrinkMove.LongJump && _input.SprintHeld && planar > runningJumpSpeed)
            {
                float boost = Mathf.Min(1.6f, 13f / planar);
                v.x *= Mathf.Max(1f,boost);
                v.z *= Mathf.Max(1f,boost);
            }
            _wingTime = _drunk.Mix.Move == DrinkMove.Wings ? .42f : 0f;
            _rb.linearVelocity = v;
            _airMoveReady = !second || (_extraShot && _drunk.Mix.Move == DrinkMove.DoubleShot);
            _extraShot = !second && _drunk.Mix.Move == DrinkMove.DoubleShot;
            if (!second) jumpDrive = true;
            OnJumped?.Invoke(planar > runningJumpSpeed);
            // Drunk jump takeoff wobbles your balance a bit.
            Vector2 rnd = Random.insideUnitCircle;
            _drunk.ApplyImpulse(new Vector3(rnd.x, 0f, rnd.y) * Drunk);
        }
        else if (_jumpQueued && !InputBlocked && !_isGrounded && !Dodging && BoostWait <= 0f && _drunk.Wears(Ware.KegPack)) Boost();
        _jumpQueued = false;

        if (!_isGrounded)
        {
            if (_wingTime > 0f && _airMoveReady && !InputBlocked && _drunk.Mix.Move == DrinkMove.Wings && _input.JumpHeld)
            {
                _wingTime -= Time.fixedDeltaTime;
                var v = _rb.linearVelocity;
                v.y = Mathf.Max(v.y, 3.6f);
                _rb.linearVelocity = v;
                return;
            }
            if (!InputBlocked && _drunk.Mix.Move == DrinkMove.Glide && _input.JumpHeld && _rb.linearVelocity.y < -1.6f)
            {
                var v = _rb.linearVelocity;
                v.y = -1.6f;
                _rb.linearVelocity = v;
                return;
            }
            if (_diving) return;   // hang in the air on the way over
            if (_drunk.Can(DrinkMove.LowGravity))
            {
                // Moon Juice: a bit under half of normal gravity all the way.
                _rb.linearVelocity -= Vector3.up * Physics.gravity.y * .56f * Time.fixedDeltaTime;
                return;
            }
            float extraG = _rb.linearVelocity.y < 0f ? fallGravityMultiplier - 1f
                         : !_input.JumpHeld ? lowJumpGravityMultiplier - 1f
                         : riseGravityMultiplier - 1f;
            if (extraG > 0f)
                _rb.linearVelocity += Vector3.up * Physics.gravity.y * extraG * Time.fixedDeltaTime;
        }
    }

    void HandleLanding()
    {
        if (_isGrounded && !_wasGrounded)
        {
            if (_erupting) Erupt();
            _erupting = _pressing = false;
        }
        if (_isGrounded && !_wasGrounded && _rebound)
        {
            _rebound = _erupting = _pressing = false;
            if (!InputBlocked && _drunk.Mix.Additive == Mixer.Jellybeans && _drunk.Mix.Move != DrinkMove.Hops)
            {
                var velocity = _rb.linearVelocity;
                velocity.y = _drunk.Mix.Move == DrinkMove.HeavyDrop ? 8f : 4.5f;
                _rb.linearVelocity = velocity;
                _airMoveReady = jumpDrive = false;
            }
        }
        if (_isGrounded && !_wasGrounded && -_lastVerticalSpeed > hardLandingSpeed)
        {
            float excess = -_lastVerticalSpeed - hardLandingSpeed;
            Vector2 rnd = Random.insideUnitCircle.normalized;
            Vector3 dir = (transform.forward + new Vector3(rnd.x, 0f, rnd.y)).normalized;
            _drunk.ApplyImpulse(dir * (excess * landingImpulse * (_drunk.Combo(Trait.Loose,Trait.Wired) ? 1.45f : 1f)));
        }
        // Springs under your feet: they give it all back, somewhere.
        if (_isGrounded && !_wasGrounded && -_lastVerticalSpeed > 3f && _drunk.Wears(Ware.MoonBoots))
        {
            Vector2 way = Random.insideUnitCircle.normalized;
            _drunk.ApplyImpulse(new Vector3(way.x, 0f, way.y) * (WareTable.MoonLanding * Mathf.Lerp(.35f, 1f, _drunk.Impaired)));
        }
        _wasGrounded = _isGrounded;
        _lastVerticalSpeed = _rb.linearVelocity.y;
    }

    /// <summary>Volcano Bowl: everybody within three metres gets thrown off their feet. The host rules on each of them.</summary>
    void Erupt()
    {
        const float reach = 3f;
        var people = PedestrianSystem.Instance;
        if (people != null)
            foreach (var b in people.Bodies)
            {
                if (b == null || b.Hurt) continue;
                Vector3 to = b.transform.position - transform.position;
                if (Mathf.Abs(to.y) > 1.6f) continue;
                to.y = 0f;
                if (to.magnitude > reach) continue;
                to = to.sqrMagnitude > .01f ? to.normalized : transform.forward;
                PedestrianNet.ReportHit(b.Id, to * 10f, PedHitKind.Kick);
            }
        CombatFX.Hit(transform, transform.position + Vector3.down * .8f, 12f, true);
        if (cameraRig != null) cameraRig.AddShake(.5f);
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

        jumpDrive = false;
        _airMoveReady = false;
        _rebound = _erupting = _pressing = false;
        _dodgeRemaining = 0f;
        _dashQueued = _dodgeQueued = false;
        _firstTap = -1f;
        DashPhase = SlidePhase = 0;
        _isFallen = true;
        _isGettingUp = _rolled = false;
        _fallTimer = 0f;
        FallDirection = direction.sqrMagnitude > 0.01f ? direction.normalized : transform.forward;
        // Ragdoll only for hard hits (cars, haymakers, slamming into things); losing your balance plays the fall clip.
        FallRagdolls = _drunk.LastFallHard;
        if (cameraRig != null) cameraRig.AddShake(FallRagdolls ? 0.25f : 0.1f);

        if (!tumbleOnFall)
        {
            // Animated fall: face the way we're falling so the fall clip goes the right way. A ragdoll goes over
            // from how it stands: hit in the face, you land on your back.
            if (!FallRagdolls)
            {
                _facingYaw = _facingTarget = Mathf.Atan2(FallDirection.x, FallDirection.z) * Mathf.Rad2Deg;
                _rb.MoveRotation(Quaternion.Euler(0f, _facingYaw, 0f));
            }
            _facingVel = 0f;
            _controlVel = _driftVel = _lastControlVel = Vector3.zero; RunUp = 0f; _wasIdle = false;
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

    float _stayDownUntil, _stepLeft;
    Vector3 _stepIn, _stepVel;

    /// <summary>Knocked out: no getting up before this many seconds have passed.</summary>
    internal void StayDown(float seconds)
    {
        _stayDownUntil = Time.time + seconds;
        if (!_isFallen || tumbleOnFall) return;
        // Already on the floor, or halfway up: go limp from there.
        _isGettingUp = _rolled = false;
        _fallTimer = _stillTimer = 0f;
        FallRagdolls = true;
    }
    /// <summary>Owner: knocked out. Nothing gets you up until the host says so.</summary>
    internal bool HeldDown { get; set; }

    // ── on the floor in a fight ──
    bool _rolled;
    float _rollUntil;
    bool RolledOut => _rolled && Time.time >= _rollUntil;
    /// <summary>Owner: mid-roll. A boot misses you even if a wall stopped you short.</summary>
    public bool Rolling => _rolled && Time.time < _rollUntil + 0.15f;

    /// <summary>Down, awake and in a fight: Dodge rolls you out from under them and gets you up sooner.</summary>
    public bool CanRoll => _isFallen && !_isGettingUp && !_rolled && !tumbleOnFall && !HeldDown && Time.time >= _stayDownUntil &&
        _fallTimer >= 0.3f + 0.45f * _drunk.Impaired && NetworkPlayer.Local != null && NetworkPlayer.Local.Controller == this && NetworkPlayer.Local.Threatened;

    void Roll()
    {
        Vector2 stick = _input.Move;
        Quaternion view = cameraRig != null ? cameraRig.YawRotation : Quaternion.Euler(0f, _facingYaw, 0f);
        Vector3 way = stick.sqrMagnitude > 0.04f ? view * new Vector3(stick.x, 0f, stick.y) : NetworkPlayer.Local.AwayFromTrouble();
        way = _drunk.SwayAim(way.normalized, 25f).normalized;
        _rolled = true;
        _rollUntil = Time.time + 0.5f;
        var rag = Ragdoll;
        if (rag != null && FallRagdolls) rag.Roll(way * 5.2f);
        else _rb.linearVelocity = way * 5.2f + Vector3.up * _rb.linearVelocity.y;
    }

    /// <summary>Somebody pulled you to your feet.</summary>
    internal void HelpUp()
    {
        _stayDownUntil = 0f;
        _rolled = true;
        _rollUntil = Time.time;
    }

    /// <summary>A short committed step (a punch closing the gap), through normal collisions.</summary>
    internal void StepIn(Vector3 direction, float distance, float seconds)
    {
        _stepIn = direction * (distance / seconds);
        _stepLeft = seconds;
    }

    void FixedUpdateFallen()
    {
        // Out cold: hold the clock that starts the get-up.
        bool outCold = HeldDown || Time.time < _stayDownUntil;
        if (_isGettingUp || !outCold) _fallTimer += Time.fixedDeltaTime;

        var rag = Ragdoll;
        if (!tumbleOnFall && rag != null && FallRagdolls)
        {
            if (!_isGettingUp)
            {
                // The body is limp: the (upright, invisible) root follows the hips so the camera and the
                // network position go where the body goes.
                Vector3 to = rag.HipsPosition - _rb.position; to.y = 0f;
                Vector3 v = _rb.linearVelocity;
                Vector3 h = Vector3.ClampMagnitude(to * 8f, 10f);
                // Dragged round a corner or over a kerb the upright capsule got stuck on: put it back over the body.
                if (outCold && to.magnitude > 1.6f && Physics.Raycast(rag.HipsPosition + Vector3.up * 0.4f, Vector3.down, out var under, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    _rb.position = under.point + Vector3.up * (_capsule.height * 0.5f - _capsule.center.y + 0.03f);
                    h = Vector3.zero;
                }
                _rb.linearVelocity = new Vector3(h.x, v.y, h.z);
                _stillTimer = rag.HipsVelocity.magnitude < 0.35f ? _stillTimer + Time.fixedDeltaTime : 0f;
                float minDown = Mathf.Lerp(ragdollMinDownTime, ragdollMinDownTimeWasted, Mathf.InverseLerp(0.4f, 1f, Drunk));
                if (!outCold && (RolledOut || (_stillTimer >= ragdollStillTime && _fallTimer >= minDown) || _fallTimer >= minDown + 3f))
                {
                    // Keep the collision-resolved capsule position. Snapping to the hips can put
                    // the capsule inside a wall and eject it on the far side during get-up.
                    _lying = rag.HipsPosition; _turned = false;
                    _rb.linearVelocity = new Vector3(0f, v.y, 0f);
                    _isGettingUp = true; _fallTimer = 0f; _stillTimer = 0f;
                }
            }
            else
            {
                Vector3 v = _rb.linearVelocity;
                _rb.linearVelocity = new Vector3(0f, v.y, 0f);
                FaceWayUp(rag);
                if (_fallTimer >= GetUpTime) FinishGetUp();
            }
            return;
        }

        if (!tumbleOnFall)
        {
            // Slide to a stop on the ground while the fall / get-up clips play.
            Vector3 v = _rb.linearVelocity;
            Vector3 h = Vector3.Lerp(new Vector3(v.x, 0f, v.z), Vector3.zero, 1f - Mathf.Exp(-fallSlideDrag * Time.fixedDeltaTime));
            _rb.linearVelocity = new Vector3(h.x, v.y, h.z);

            if (!_isGettingUp)
            {
                if (!outCold && (RolledOut || _fallTimer >= ragdollSettleTime))
                {
                    _isGettingUp = true; _fallTimer = 0f;
                    _turned = false;
                    if (rag != null) _lying = rag.HipsPosition;
                }
            }
            else
            {
                // The fall clip left the body lying away from the root: stand up over there, not back here.
                if (rag != null)
                {
                    Vector3 to = _lying - _rb.position; to.y = 0f;
                    Vector3 go = Vector3.ClampMagnitude(to * 6f, 3f);
                    _rb.linearVelocity = new Vector3(go.x, v.y, go.z);
                    FaceWayUp(rag);
                }
                if (_fallTimer >= GetUpTime) FinishGetUp();
            }
            return;
        }

        if (!_isGettingUp)
        {
            bool settled = _rb.angularVelocity.magnitude < 0.5f && _fallTimer > 1f;
            float delay = _drunk.Combo(Trait.Fearless,Trait.Wobbly) ? .55f : 0f;
            if ((settled && _fallTimer > 1f + delay) || _fallTimer >= ragdollSettleTime + delay)
                BeginGetUp();
            return;
        }

        float progress = Mathf.Clamp01(_fallTimer / getUpDuration);
        float smooth = progress * progress * (3f - 2f * progress);
        _rb.MoveRotation(Quaternion.Slerp(_getUpStartRot,
            Quaternion.Euler(0f, _getUpStartRot.eulerAngles.y, 0f), smooth));

        if (progress >= 1f) FinishGetUp();
    }

    Vector3 _lying;
    bool _turned;

    // Face down you stand up facing past your head, from your back facing past your feet. Only once the ragdoll has
    // taken the body over: before that, turning the root would swing the body on the floor round with it.
    void FaceWayUp(CharacterRagdoll rag)
    {
        if (_turned || !rag.Rising) return;
        _turned = true;
        Vector3 way = rag.RiseDirection;
        _facingYaw = _facingTarget = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
        _facingVel = 0f;
        _rb.rotation = Quaternion.Euler(0f, _facingYaw, 0f);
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

        jumpDrive = false;
        _airMoveReady = false;
        _rebound = _erupting = _pressing = false;
        _controlVel = _driftVel = _lastControlVel = Vector3.zero; RunUp = 0f; _wasIdle = false;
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
            float hit = collision.relativeVelocity.magnitude;
            if (!_isGettingUp && hit > 1f && cameraRig != null)
                cameraRig.AddShake(hit * cameraShakeIntensity);
            return;
        }

        // Player-vs-player bumps are handled by NetworkPlayer (it knows the other player's real velocity).
        if (collision.rigidbody != null && collision.rigidbody.GetComponent<PlayerController>() != null) return;


        // Average the side contacts: clipping a corner gives a slanted normal, so only the head-on part
        // of your speed counts. Brushing past = nothing; clipping = deflect + spin + wobble; square = down.
        Vector3 n = Vector3.zero;
        foreach (ContactPoint c in collision.contacts)
            if (c.normal.y < 0.5f) n += new Vector3(c.normal.x, 0f, c.normal.z);
        if (n.sqrMagnitude < 0.0001f) return;   // ground only
        n.Normalize();

        Vector3 v = _preStepVel;
        if (collision.rigidbody != null) { Vector3 o = collision.rigidbody.linearVelocity; v -= new Vector3(o.x, 0f, o.z); }
        float speed = v.magnitude;
        float approach = -Vector3.Dot(v, n);              // m/s straight into the surface
        if (approach < collisionSpeedThreshold) return;   // a brush: physics slides you along it
        float square = approach / Mathf.Max(speed, 0.01f);
        float d = Drunk;

        // A pedestrian: they take the hit (the host decides how they react); you just bounce off them.
        var ped = PedestrianBody.From(collision.collider);
        if (ped != null && !_isRemote && _slideKick && Dodging) return;   // the kick already dealt with them
        // A quick sidestep is for evasion. Don't turn its peak speed into a
        // tackle or consume the target's hit window just before our counter.
        if (ped != null && !_isRemote && !(Dodging && !_groundDash && !_sliding && !_airDash))
        {
            // El Luchador's flying press and Road Rash's run-up land like a tackle, not a bump.
            bool tackle = _pressing && !_isGrounded || _drunk.Can(DrinkMove.Freight) && RunUp > .55f;
            PedestrianNet.ReportHit(ped.Id, -n * (tackle ? Mathf.Max(9f, approach * pedestrianHitScale) : approach * pedestrianHitScale), tackle ? PedHitKind.Kick : PedHitKind.Body);
        }

        // Only big things at body height can stagger or floor you; bins, hydrants and curbs just bounce you.
        bool big = ped == null && IsBig(collision);
        float k = Mathf.InverseLerp(hardImpactMinDrunk, 1f, d);
        float hardSpeed = Mathf.Lerp(hardImpactSpeedTipsy, hardImpactSpeedWasted, k);
        if (big && d >= hardImpactMinDrunk && !_drunk.InGrace)
        {
            // Slammed squarely into it: down you go, limp. Hitting it again mid-stagger takes less.
            if (square >= hardImpactSquareness && approach >= hardSpeed * (_drunk.IsStaggering ? 0.75f : 1f))
            {
                _drunk.ForceFall(n, true);
                return;
            }
            // Hard enough: knocked off your feet into a stagger (counter-steer to stay up).
            float stagSpeed = Mathf.Lerp(staggerImpactSpeedTipsy, staggerImpactSpeedWasted, k);
            if (approach * (0.6f + 0.4f * square) >= stagSpeed)
            {
                float t = Mathf.InverseLerp(stagSpeed, hardSpeed, approach);
                _drunk.ImpactStagger(Vector3.Lerp(n, (n + (v - n * Vector3.Dot(v, n)).normalized * 0.5f), 1f - square).normalized,
                                     Mathf.Lerp(staggerImpactPeak.x, staggerImpactPeak.y, t));
                _rb.linearVelocity += n * (approach * collisionBounce);
                if (cameraRig != null) cameraRig.AddShake(0.1f + 0.03f * approach);
                return;
            }
        }

        // Trips: bumping into things mid-stagger can take your legs out (animated fall).
        if (TryTrip(collision, v)) return;

        float over = approach - collisionSpeedThreshold;
        // Bounce back off it a little.
        _rb.linearVelocity += n * (approach * collisionBounce);
        // Get turned the way you glance off (a square hit barely turns you, a clip spins you).
        Vector3 tangent = v + n * approach;
        if (tangent.sqrMagnitude > 0.01f)
        {
            Vector3 facing = transform.forward; facing.y = 0f;
            float side = Mathf.Sign(Vector3.SignedAngle(facing, tangent, Vector3.up));
            _facingVel += side * approach * collisionSpin * (1f - 0.6f * square) * (0.4f + d);
        }
        // Lose some balance: knocked back from the surface, and a bit along it.
        Vector3 kick = n * (over * collisionImpulse * (0.5f + 0.5f * square));
        if (tangent.sqrMagnitude > 0.01f) kick += tangent.normalized * (over * collisionImpulse * 0.3f);
        _drunk.ApplyImpulse(kick);
        // Stepping into somebody with a punch is part of the punch, not a crash.
        bool punched = ped != null && TryGetComponent<PlayerCombat>(out var fists) && fists.Punching;
        if (cameraRig != null && !punched) cameraRig.AddShake(0.03f + 0.02f * approach);
    }

    /// <summary>Something you can really slam into: taller than ~1 m (walls, cars, people), hit at body height,
    /// and not a light loose prop.</summary>
    bool IsBig(Collision collision)
    {
        var col = collision.collider;
        if (col == null) return false;
        var body = collision.rigidbody;
        if (body != null && !body.isKinematic && body.mass < 40f) return false;
        if (col.bounds.size.y < 1f) return false;
        float feet = _capsule.bounds.min.y;
        foreach (ContactPoint c in collision.contacts)
            if (c.normal.y < 0.5f && c.point.y - feet > 0.35f) return true;
        return false;
    }

    bool TryTrip(Collision collision, Vector3 vel)
    {
        float d = Drunk;
        // Only when already off balance, or too wasted to see it coming at a run: walking up curbs never trips you.
        bool blind = !_drunk.IsStaggering && _drunk.Wasted > 0.5f;
        if (d < tripMinDrunk || _drunk.InGrace || !_isGrounded || !_drunk.IsStaggering && !blind) return false;
        float speed = vel.magnitude;
        if (speed < (blind ? walkSpeed + 0.8f : 1.2f)) return false;
        float feet = _capsule.bounds.min.y;
        foreach (ContactPoint c in collision.contacts)
        {
            if (c.normal.y >= 0.5f) continue;                      // ground
            if (c.point.y - feet < 0.08f) continue;                // mesh seams / ground edges
            Vector3 n = new Vector3(c.normal.x, 0f, c.normal.z);
            if (n.sqrMagnitude < 0.01f || Vector3.Dot(vel, -n.normalized) < speed * 0.4f) continue;   // glancing
            bool low = c.point.y - feet < 0.6f;                    // a curb, bench, bin, someone's legs
            if (blind && !low) return false;                       // walls have their own rules
            float chance = (blind ? wastedTrip * _drunk.Wasted : 1f) * tripChance * Mathf.InverseLerp(tripMinDrunk, 1f, d)
                         * Mathf.Clamp01(speed / tripSpeed) * (low ? 1.3f : 0.6f);
            if (Random.value >= chance) return false;
            Vector3 dir = vel / speed;
            _drunk.ForceFall(low ? dir : Vector3.Lerp(dir, n.normalized, 0.5f));
            return true;
        }
        return false;
    }

    // ─────────────────────────────────────────────
    //  PUBLIC API
    // ─────────────────────────────────────────────

    public void SetSobriety(float value) => _drunk.SetSobriety(value);
    // Owner only. Keep the body and its drift component in sync between physics ticks.
    internal void Overbalance(Vector3 forward)
    {
        float d = _drunk.Drunk;
        Vector3 kick = forward * (2.6f + 1.6f * d) * (1f + .45f * _drunk.Level(Trait.Rowdy));
        _rb.linearVelocity += kick;
        _driftVel += kick;
        if (d >= 0.85f) _drunk.ForceFall(forward, true);
        else _drunk.ImpactStagger(forward, Mathf.Min(0.94f, 0.42f + 0.78f * d));
    }

    /// <summary>Kick balance in local space (x = right, y = forward).</summary>
    public void AddStumble(Vector2 force) => _drunk.ApplyImpulse(transform.right * force.x + transform.forward * force.y);
    /// <summary>Kick balance with a world-space force (punches, tackles, shoves).</summary>
    public void ApplyHit(Vector3 worldForce) => _drunk.ApplyImpulse(worldForce);
    public float GetDrunkFactor() => _drunk.Drunk;
    public float GetDriftPhase() => _drunk.SwayPhase;
    public bool IsFallen => _isFallen;
    /// <summary>Walking pace from input + walk/sprint, without lean or drift surges (m/s).</summary>
    public float IntendedSpeed { get; private set; }
    /// <summary>0..1 how built-up a straight sprint is (owner only; remote copies read speed instead).</summary>
    public float RunUp { get; private set; }
    /// <summary>Set by the character animator so the body speeds up / hesitates with the clip's steps.</summary>
    public float StridePaceMultiplier { get; set; } = 1f;
    public bool IsGettingUp => _isGettingUp;
    /// <summary>World velocity of the body (the owner's synced velocity for remote players).</summary>
    public Vector3 Velocity => _isRemote ? _remoteVelocity : _rb.linearVelocity;

    /// <summary>Bind the follow camera to this player. Called for the local player only.</summary>
    public void BindCamera(ThirdPersonCamera rig)
    {
        cameraRig = rig != null ? rig : FindFirstObjectByType<ThirdPersonCamera>();
        if (cameraRig != null) cameraRig.SetTarget(transform);
        else Debug.LogWarning("PlayerController: no ThirdPersonCamera in the scene.");
    }

    /// <summary>
    /// Multiplayer: this player is simulated on another machine. Keep the component disabled and
    /// feed it the owner's state so the animator reads it like a local player.
    /// </summary>
    public void ApplyRemoteState(bool fallen, bool gettingUp, float intendedSpeed, Vector3 velocity, bool grounded, bool ragdoll = false, float dashPhase = 0, Vector3 direction = default, float slidePhase = 0)
    {
        _isRemote = true;
        DashPhase = fallen ? 0 : dashPhase;
        SlidePhase = fallen ? 0 : slidePhase;
        _dodgeDirection = direction;
        if (fallen) FallRagdolls = ragdoll;   // a knockout can turn a clip fall limp
        _isFallen = fallen;
        _isGettingUp = gettingUp;
        IntendedSpeed = intendedSpeed;
        _remoteVelocity = velocity;
        _isGrounded = grounded;
    }

    /// <summary>Raised on takeoff (owner only). true = running jump.</summary>
    public event System.Action<bool> OnJumped;

    /// <summary>True while a menu has the controls (ordering a drink): no moving or jumping. Balance still runs.</summary>
    public bool InputBlocked { get => _inputBlocked || Hidden; set => _inputBlocked = value; }
    bool _inputBlocked;
    /// <summary>Inside something (NetworkPlayer.Hide.cs): the body rests where it was put until this clears.</summary>
    public bool Hidden { get; set; }
    internal Vector3? OrderPointingAt { get; set; }
    internal bool OrderClickConsumed { get; set; }

    /// <summary>Set by actions (punching) to slow you down while they play.</summary>
    public float ActionSpeedMultiplier { get; set; } = 1f;
    /// <summary>What dragging somebody leaves of your speed (1 = nothing in tow).</summary>
    public float Burden { get; set; } = 1f;

    /// <summary>Rough time in the air for a full jump, for matching the jump animation.</summary>
    public float ExpectedAirTime
    {
        get
        {
            float g = Mathf.Abs(Physics.gravity.y);
            float gUp = g * riseGravityMultiplier;
            float up = TakeoffSpeed / gUp;                                 // rise (jump held)
            float h = TakeoffSpeed * TakeoffSpeed / (2f * gUp);
            float down = Mathf.Sqrt(2f * h / (g * fallGravityMultiplier)); // heavier fall
            return up + down;
        }
    }

    /// <summary>Owner-side teleport (spawn points, run start).</summary>
    /// <summary>Owner: on your feet this instant, wherever the body lies (a new night, or carried into the house).</summary>
    internal void StandUp()
    {
        HeldDown = false;
        if (!_isFallen) return;
        if (Ragdoll != null) Ragdoll.Snap();
        FinishGetUp();
    }

    public void Teleport(Vector3 position, Quaternion rotation)
    {
        _firstTap = -1f;
        _stayDownUntil = _stepLeft = 0f;
        _stepVel = Vector3.zero;
        _dashQueued = false;
        DashPhase = SlidePhase = 0;
        _dodgeRemaining = _nextDodge = 0f;
        _dodgeQueued = false;
        _rb.position = position;
        _rb.rotation = rotation;
        transform.SetPositionAndRotation(position, rotation);
        _rb.linearVelocity = Vector3.zero;
        _lastVerticalSpeed = 0f; // a spawn correction isn't a hard landing
        _facingYaw = _facingTarget = rotation.eulerAngles.y;
        _facingVel = 0f;
        jumpDrive = false;
        _airMoveReady = false;
        _rebound = _erupting = _pressing = false;
        _controlVel = _driftVel = _lastControlVel = Vector3.zero; RunUp = 0f; _wasIdle = false;
        _drunk.ResetBalance();
        if (cameraRig != null) cameraRig.Snap();
    }

    private bool _isRemote;
    private Vector3 _remoteVelocity;
    public Vector3 FallDirection { get; private set; }
    /// <summary>True while this fall is a ragdoll (hard hit); false = animated fall. Synced to remote copies.</summary>
    public bool FallRagdolls { get; private set; }
    public float WalkSpeed => walkSpeed;
    public float SprintSpeed => sprintSpeed;
    /// <summary>Seconds from the floor to standing: quick sober, two tries when wasted. The same on every machine.</summary>
    public float GetUpTime => getUpDuration * Mathf.Lerp(1f, 1.6f, _drunk.Impaired) * (1f - PerkTable.RiserTime * _drunk.Level(Perk.Riser));
    /// <summary>Owner: 0..1 through getting up (0 while lying there).</summary>
    public float GetUpProgress => _isGettingUp ? Mathf.Clamp01(_fallTimer / GetUpTime) : 0f;
    public bool IsGrounded => _isGrounded;
    public DrunkPhysics Drunkness => _drunk;
    /// <summary>0 at walk speed, 1 at full sprint.</summary>
    public float Sprint01(float speed) => Mathf.Clamp01((speed - walkSpeed) / Mathf.Max(0.01f, sprintSpeed - walkSpeed));
}
