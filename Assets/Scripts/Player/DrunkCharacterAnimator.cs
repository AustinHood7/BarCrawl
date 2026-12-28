using UnityEngine;

/// <summary>
/// Drives a rigged humanoid (Mixamo etc.) for the player.
///
/// 1. Animator: a "Locomotion" blend tree blends sober ↔ drunk clips by intoxication ("Drunk")
///    and idle → walk → run by "Speed" in real m/s. The tree's thresholds sit at each clip's
///    measured native speed (time-scaled copies cover the faster end), so the feet match the body.
/// 2. Fall / get-up: plays "Fall" when DrunkPhysics knocks you over, then "GetUp" (a fall clip
///    played backwards, until a real get-up clip is added).
/// 3. Procedural drunk layer, applied on top of the animation every frame:
///      • whole body tilts from the feet with balance; spine adds more lean + a constant drunk rock
///      • head lolls on a spring (lags, bobbles) and droops when drunk
///      • arms reach out for balance as you lean, and flail when staggering
///
/// The character model is a child of the Player; its Animator must have Apply Root Motion OFF
/// (the PlayerController moves the body).
/// </summary>
/// <summary>One-shot animations that are triggered by gameplay and replicated to other players.</summary>
public enum CharacterAction : byte { Jump, RunJump, Jab, Haymaker, HitLight, HitHeavy }

[RequireComponent(typeof(PlayerController))]
public class DrunkCharacterAnimator : MonoBehaviour
{
    [SerializeField] private Animator animator;

    [Header("Jump (base layer; timings measured by BarCrawl > Setup Character Animations)")]
    [SerializeField] private string jumpState = "Jump";
    [SerializeField] private string runJumpState = "RunJump";
    [Tooltip("Normalized times the feet leave the ground (x) and touch down (y) in the standing jump clip.")]
    [SerializeField] private Vector2 jumpAirWindow = new Vector2(0.3f, 0.75f);
    [SerializeField] private float jumpClipLength = 1.5f;
    [SerializeField] private Vector2 runJumpAirWindow = new Vector2(0.25f, 0.75f);
    [SerializeField] private float runJumpClipLength = 1.5f;
    [Tooltip("Use the separate running-jump clip for jumps at speed. Off: every jump uses the standing Jump clip.")]
    [SerializeField] private bool useRunningJumpClip = false;
    [Tooltip("Seconds of landing (knee bend) played after touchdown when standing still / when moving.")]
    [SerializeField] private float landingHoldStanding = 0.35f;
    [SerializeField] private float landingHoldMoving = 0.12f;

    [Header("Actions (upper-body layer)")]
    [SerializeField] private int actionLayer = 1;
    [SerializeField] private string actionEmptyState = "Empty";

    /// <summary>Raised when an action is played locally (NetworkPlayer replicates it).</summary>
    public event System.Action<CharacterAction> ActionPlayed;

    /// <summary>True while a punch / hit reaction is playing on the upper body.</summary>
    public bool IsInAction { get; private set; }

    /// <summary>Hit-stop: the animation freezes for a moment when a punch lands (attacker and victim, local).</summary>
    public void HitStop(float seconds) => _hitStopUntil = Mathf.Max(_hitStopUntil, Time.time + seconds);
    public bool HitStopped => Time.time < _hitStopUntil;
    private float _hitStopUntil;
    private bool _wasHitStopped;

    [Header("Locomotion")]
    [Tooltip("Blend in the Drunk Walk clip as drunkenness rises. Off = always use the normal walk " +
             "(the procedural drunk layer still adds lean, head loll and balance arms).")]
    [SerializeField] private bool useDrunkWalkClip = false;
    [Tooltip("Seconds to smooth stride tempo changes, so the steps keep a steady rhythm.")]
    [SerializeField] private float tempoSmoothTime = 0.15f;
    [Tooltip("Tempo only drops below the intended pace once real forward speed is under this fraction of it.")]
    [SerializeField, Range(0.2f, 1f)] private float blockedProgressFraction = 0.55f;
    [Tooltip("Drunk Walk's own pace over one cycle (x = normalized time, y = relative speed, mean 1), " +
             "measured from the planted foot. Body speed follows it so steps and movement stay in sync.")]
    [SerializeField] private AnimationCurve drunkPaceCurve = AnimationCurve.Constant(0f, 1f, 1f);
    [SerializeField, Range(0f, 1f)] private float paceCurveStrength = 1f;

    [Header("Falls")]
    [SerializeField] private string[] fallStates = { "Fall", "FallTrip" };
    [SerializeField] private string getUpState = "GetUp";

    [Header("Procedural Drunk Layer")]
    [Tooltip("Whole-body tilt (deg) from the feet at full lean: the lean is what moves you, so it has to read.")]
    [SerializeField] private float simpleBodyLean = 26f;
    [Tooltip("Forward lean (deg) at top run-up speed: the faster past a normal sprint, the more you lean into it.")]
    [SerializeField] private float runUpLean = 12f;
    [Tooltip("The head tilts back toward level by this share of the body + spine lean (fighting to stay up).")]
    [SerializeField, Range(0f, 1f)] private float headCounterTilt = 0.55f;
    [Tooltip("Extra raise (deg) of the arm on the side you're falling toward, at full lean.")]
    [SerializeField] private float fallSideArm = 35f;
    [Tooltip("Extra spine lean (deg) at full balance lean, split over the spine bones.")]
    [SerializeField] private float spineLean = 26f;
    [Tooltip("Constant side-to-side spine rock (deg) at full drunk, synced to the sway rhythm.")]
    [SerializeField] private float drunkRock = 7f;
    [SerializeField] private float headDroop = 12f;
    [SerializeField] private float maxHeadLoll = 30f;
    [SerializeField] private float soberHeadStiffness = 220f;
    [SerializeField] private float wastedHeadStiffness = 55f;
    [SerializeField, Range(0.05f, 1f)] private float wastedHeadDamping = 0.25f;
    [Tooltip("Arms raise outward (deg) at full lean to catch balance.")]
    [SerializeField] private float balanceArms = 55f;
    [SerializeField] private float staggerArmFlail = 45f;

    private PlayerController _pc;
    private NetworkPlayer _fighter;
    private Vector3 _hookPose;
    private DrunkPhysics _drunk;
    private PaintedOutfit _eyes;
    private Rigidbody _rb;
    private Transform _model;
    private Transform _spine, _chest, _upperChest, _neck, _head, _lArm, _rArm;

    private static readonly int SpeedId = Animator.StringToHash("Speed");
    private static readonly int DrunkId = Animator.StringToHash("Drunk");
    private static readonly int AnimSpeedId = Animator.StringToHash("AnimSpeed");

    private bool _wasFallen, _wasGettingUp, _standing;
    private CharacterRagdoll _ragdoll;
    bool Ragdolled => _ragdoll != null && _ragdoll.enabled && _ragdoll.Active;
    /// <summary>Set by GrabHandIK while the hands hold a prop: the procedural balance arms stand down.</summary>
    public bool ArmsBusy { get; set; }
    float _personality;
    float _guardFocus;

    // A slow nod, a startled correction and a small rebound. Keep the endpoints flat
    // so the beat loops without a pop. The intervening quiet time lets the gait read.
    static readonly AnimationCurve Rally = new AnimationCurve(
        new Keyframe(0f, 0f), new Keyframe(0.31f, 0f),
        new Keyframe(0.53f, 0.4f, 4f, 4f), new Keyframe(0.61f, 1f),
        new Keyframe(0.65f, 0.94f), new Keyframe(0.7f, -0.38f),
        new Keyframe(0.77f, 0.15f), new Keyframe(0.87f, 0f), new Keyframe(1f, 0f));

    void AddCharacter(float d, float speed, float w, float dt)
    {
        bool fighting = _fighter != null && _fighter.FistUp;
        _guardFocus = Mathf.MoveTowards(_guardFocus, fighting ? 1f : 0f, 9f * dt);
        float free = _pc.IsGrounded && !_inJump && !_pc.IsFallen ? 1f : 0f;
        _personality = Mathf.MoveTowards(_personality, free, 6f * dt);
        float weight = _personality * w * (1f - _actionFade) * (1f - _guardFocus)
            * (1f - _staggerWeight) * (1f - Mathf.InverseLerp(3f, 7f, speed));
        if (weight < 0.001f) return;

        // Standing still is never frozen. The owner's torso stays put: their first-person view rides on it.
        float rest = 1f - Mathf.InverseLerp(0.1f, 0.8f, speed);
        float breath = Mathf.Sin(Time.time * 1.55f + 0.7f * (_fighter != null ? _fighter.OwnerClientId % 17 : 0));
        if (_fighter == null || !_fighter.IsOwner) Rotate(_chest != null ? _chest : _spine, 1.2f * breath * rest, 0f, 0f);
        if (!ArmsBusy)
        {
            Rotate(_rArm, 1.6f * Mathf.Sin(Time.time * 0.8f) * rest, 0f, (0.8f + 0.9f * breath) * rest);
            Rotate(_lArm, 1.6f * Mathf.Sin(Time.time * 0.8f + 2f) * rest, 0f, -(0.8f + 0.9f * breath) * rest);
        }
        if (d <= 0.04f) return;

        // Tipsy bravado gives way to a lopsided slump. Use the same phase as the
        // existing rock, with the shoulders leading and the chin following.
        float phase = _drunk.SwayPhase;
        float strut = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.32f, d))
            * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.36f, 0.73f, d)));
        float slump = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.92f, d));
        float wasted = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 0.98f, d));
        double clock = _fighter != null && _fighter.IsSpawned
            ? _fighter.NetworkManager.ServerTime.Time + (_fighter.OwnerClientId % 17) * 1.37
            : Time.timeAsDouble;
        float beat = Rally.Evaluate((float)(clock % 7.4 / 7.4)) * wasted
            * Mathf.Lerp(1f, 0.35f, Mathf.InverseLerp(0.4f, 2.8f, speed));
        float swing = Mathf.Sin(phase + 0.65f);
        float glance = Mathf.Sin(phase - 0.38f);
        float pitch = -6f * strut + 8f * slump + 9f * beat;
        float twist = strut * (5f + 7f * swing) + slump * (9f * swing - 4f);
        float tilt = strut * (3f + 3f * swing) + slump * (6f - 3f * glance) + 5f * beat;
        Rotate(_chest != null ? _chest : _spine, pitch, twist, tilt);
        Rotate(_head, -5f * strut - 5f * slump + 13f * beat,
            -0.65f * twist + 7f * glance * strut, -0.65f * tilt + 4f * slump * glance);

        if (!ArmsBusy)
        {
            // The right elbow swings wide when showing off. Later the left arm
            // drifts out for balance, then both arms fly out on the catch.
            float catchOut = Mathf.Max(0f, -beat) * 46f;
            Rotate(_rArm, strut * (8f + 7f * swing) + pitch, 0f,
                strut * (14f + 5f * swing) + 5f * slump + catchOut);
            Rotate(_lArm, -strut * 6f + pitch - 8f * slump, 0f,
                -5f * strut - slump * (16f + 8f * glance) - catchOut);
        }

        void Rotate(Transform bone, float x, float y, float z)
        {
            if (bone == null) return;
            var basis = transform.rotation;
            bone.rotation = basis * Quaternion.Euler(x * weight, y * weight, z * weight)
                * Quaternion.Inverse(basis) * bone.rotation;
        }
    }
    private float _layerWeight = 1f;
    private Vector2 _lean;
    private float _runPitch;
    private Vector3 _headPoint, _headVel;
    private float _armOut, _staggerWeight, _turnBank;
    private Vector3 _lastForward;
    private Transform[] _spineChain;
    private float _tempoSpeed, _tempoVel, _forwardSpeed;
    private static readonly int JumpSpeedId = Animator.StringToHash("JumpSpeed");
    private bool _inJump;
    private float _jumpTime;
    private Vector2 _jumpWindow;
    private bool _landing;
    private FootPlacement _feet;
    private CapsuleCollider _capsule;
    private Transform _lFoot, _rFoot;
    private Vector3 _modelBasePos;
    private Transform _hips;
    private float _lift, _liftVel, _ankleHeight = 0.09f, _standHip = -1f, _jumpWeight;
    private float _groundedFor, _landTimer, _landDuration, _jumpClipLen;
    private string _jumpStateName;
    private float _actionFade; // 0 = procedural arms/spine fully on, 1 = off (a punch owns the arms)

    /// <summary>
    /// Play a one-shot. <paramref name="broadcast"/> = false when it came from the network
    /// (so it isn't sent back out).
    /// </summary>
    public void PlayAction(CharacterAction action, bool broadcast = true)
    {
        if (animator == null) return;
        switch (action)
        {
            case CharacterAction.Jump:
            case CharacterAction.RunJump:
                if (_pc.IsFallen) return;
                bool run = useRunningJumpClip && action == CharacterAction.RunJump && HasState(0, runJumpState);
                string state = run ? runJumpState : jumpState;
                if (!HasState(0, state)) break;
                _jumpWindow = run ? runJumpAirWindow : jumpAirWindow;
                float clipLen = run ? runJumpClipLength : jumpClipLength;
                // Stretch the airborne part of the clip over the physics jump's air time.
                float airClip = Mathf.Max(0.05f, (_jumpWindow.y - _jumpWindow.x) * clipLen);
                animator.SetFloat(JumpSpeedId, Mathf.Clamp(airClip / Mathf.Max(0.2f, _pc.ExpectedAirTime), 0.4f, 2f));
                animator.CrossFadeInFixedTime(state, 0.08f, 0, _jumpWindow.x * clipLen);
                _inJump = true;
                _landing = false;
                _jumpTime = 0f;
                _groundedFor = 0f;
                _jumpStateName = state;
                _jumpClipLen = clipLen;
                break;

            default:
                string name = action.ToString();
                if (actionLayer < animator.layerCount && HasState(actionLayer, name))
                    animator.CrossFadeInFixedTime(name, 0.06f, actionLayer, 0f);
                break;
        }
        if (broadcast) ActionPlayed?.Invoke(action);

        // Sounds + sparks on every copy (CombatFX dedupes the attacker's own instant hit effect).
        if (action == CharacterAction.Jab || action == CharacterAction.Haymaker)
            CombatFX.Whoosh(transform.position + Vector3.up * 0.5f, action == CharacterAction.Haymaker);
        else if (action == CharacterAction.HitLight || action == CharacterAction.HitHeavy)
        {
            Vector3 at = _head != null ? Vector3.Lerp(_head.position, _chest != null ? _chest.position : _head.position, 0.4f)
                                       : transform.position + Vector3.up * 0.6f;
            bool heavy = action == CharacterAction.HitHeavy;
            CombatFX.Hit(transform, at, heavy ? 1f : 0.5f, heavy, echo: true);
        }
    }

    bool HasState(int layer, string state) =>
        layer < animator.layerCount && animator.HasState(layer, Animator.StringToHash(state));

    void UpdateJump(float dt, bool fallen)
    {
        if (!_inJump) return;
        _jumpTime += dt;
        var st = animator.GetCurrentAnimatorStateInfo(0);
        bool inJumpState = st.IsName(jumpState) || st.IsName(runJumpState);

        if (fallen) { _inJump = false; _landing = false; animator.SetFloat(JumpSpeedId, 1f); return; }

        // Debounced ground contact: grazing a box edge on the way up shouldn't count as landing.
        bool grounded = _pc.IsGrounded && _pc.Velocity.y < 0.5f;
        _groundedFor = grounded ? _groundedFor + dt : 0f;
        float planar = new Vector2(_pc.Velocity.x, _pc.Velocity.z).magnitude;

        if (!_landing)
        {
            if ((_jumpTime > 0.15f && _groundedFor >= 0.04f) || _jumpTime > 4f)
            {
                // Touchdown. If we landed early (onto something higher), skip straight to the
                // clip's landing instead of snapping out of a mid-air tuck.
                if (inJumpState && st.normalizedTime < _jumpWindow.y - 0.04f)
                    animator.CrossFadeInFixedTime(_jumpStateName, 0.1f, 0, _jumpWindow.y * _jumpClipLen);
                animator.SetFloat(JumpSpeedId, planar > 1.5f ? 1.4f : 1f);
                _landing = true;
                _landTimer = 0f;
                // Moving: barely absorb, get back into the stride. Standing: show the knee bend.
                _landDuration = Mathf.Lerp(landingHoldStanding, landingHoldMoving, Mathf.InverseLerp(0.5f, 2.5f, planar));
                return;
            }
            // Still airborne at the clip's touchdown frame: hang there until we actually land.
            if (inJumpState && st.normalizedTime >= _jumpWindow.y - 0.02f) animator.SetFloat(JumpSpeedId, 0f);
            return;
        }

        _landTimer += dt;
        bool walkedOff = _groundedFor <= 0f && _landTimer > 0.1f;
        if (_landTimer >= _landDuration || walkedOff || (inJumpState && st.normalizedTime >= 0.97f) || !inJumpState && _landTimer > 0.2f)
        {
            _inJump = false;
            _landing = false;
            animator.SetFloat(JumpSpeedId, 1f);
            animator.CrossFadeInFixedTime("Locomotion", 0.2f);
        }
    }

    void UpdateActionLayer(float dt)
    {
        bool acting = false;
        if (actionLayer < animator.layerCount)
        {
            var ast = animator.GetCurrentAnimatorStateInfo(actionLayer);
            acting = !ast.IsName(actionEmptyState) || animator.IsInTransition(actionLayer);
        }
        IsInAction = acting;
        _actionFade = Mathf.MoveTowards(_actionFade, acting ? 1f : (_inJump ? 0.5f : 0f), dt * 8f);
    }

    void Awake()
    {
        _pc = GetComponent<PlayerController>();
        _fighter = GetComponent<NetworkPlayer>();
        _drunk = GetComponent<DrunkPhysics>();
        _rb = GetComponent<Rigidbody>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator == null) { Debug.LogWarning("DrunkCharacterAnimator: no Animator found.", this); enabled = false; return; }

        animator.applyRootMotion = false;
        _model = animator.transform;
        _modelBasePos = _model.localPosition;
        _capsule = GetComponent<CapsuleCollider>();
        _lFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        _rFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        _feet = animator.GetComponent<FootPlacement>();
        if (_feet == null) _feet = animator.gameObject.AddComponent<FootPlacement>();
        // Built from the bind pose, so add it before the Animator has posed anything.
        _ragdoll = animator.GetComponent<CharacterRagdoll>();
        if (_ragdoll == null) _ragdoll = animator.gameObject.AddComponent<CharacterRagdoll>();
        if (animator.GetComponent<GrabHandIK>() == null) animator.gameObject.AddComponent<GrabHandIK>();   // hands on held props
        _spine      = animator.GetBoneTransform(HumanBodyBones.Spine);
        _chest      = animator.GetBoneTransform(HumanBodyBones.Chest);
        _upperChest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
        _neck       = animator.GetBoneTransform(HumanBodyBones.Neck);
        _head       = animator.GetBoneTransform(HumanBodyBones.Head);
        _lArm       = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        _rArm       = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);

        // The old procedural bean body is replaced by this character.
        _spineChain = new[] { _spine, _chest, _upperChest };
        var bean = GetComponent<DrunkBodyAnimator>();
        if (bean != null) bean.enabled = false;
        Transform beanRoot = transform.Find("DrunkBody");
        if (beanRoot != null) beanRoot.gameObject.SetActive(false);
    }

    void OnEnable()  { if (_pc != null) _pc.OnJumped += HandleJumped; }
    void OnDisable() { if (_pc != null) _pc.OnJumped -= HandleJumped; }
    void HandleJumped(bool running) => PlayAction(running ? CharacterAction.RunJump : CharacterAction.Jump);

    void Update()
    {
        float dt = Time.deltaTime;
        bool stopped = HitStopped;
        if (stopped != _wasHitStopped) { animator.speed = stopped ? 0.03f : 1f; _wasHitStopped = stopped; }
        float d = _drunk.Drunk;
        if (_eyes == null) _eyes = animator.GetComponent<PaintedOutfit>();
        if (_eyes != null) _eyes.Droop = _pc.IsFallen && !_pc.IsGettingUp ? 1f : 0.55f * Mathf.InverseLerp(0.3f, 1f, d);
        bool fallen = _pc.IsFallen;
        bool gettingUp = _pc.IsGettingUp;

        // Stride tempo follows the steady *intended* pace (input + walk/sprint), smoothed, not the
        // rigidbody speed: lean and drift surges would otherwise make the steps pulse faster/slower.
        // Sideways stumbling reads through the procedural lean instead.
        float intended = fallen ? 0f : _pc.IntendedSpeed;
        // ...but don't moonwalk into a wall: if real forward progress falls well below the intended
        // pace (blocked, shoved backward), let the tempo come down with it. Normal lean wobble
        // stays above the cutoff and doesn't touch the rhythm.
        // Guard faces the camera even while backpedaling or stepping sideways.
        bool fighting = _fighter != null && _fighter.FistUp;
        float forward = fighting ? Vector3.ProjectOnPlane(_pc.Velocity, Vector3.up).magnitude
            : Mathf.Max(0f, Vector3.Dot(_pc.Velocity, transform.forward));
        _forwardSpeed = Mathf.Lerp(_forwardSpeed, forward, 1f - Mathf.Exp(-8f * dt));
        intended = Mathf.Min(intended, _forwardSpeed / blockedProgressFraction);
        _tempoSpeed = Mathf.SmoothDamp(_tempoSpeed, intended, ref _tempoVel, tempoSmoothTime, Mathf.Infinity, dt);

        // Blend toward the "Drunk" sub-tree (drunk run; drunk walk only if useDrunkWalkClip was on
        // when the controller was built). The procedural layer below adds the drunk body on top.
        float clipDrunk = d;

        // Speed in m/s straight into the blend tree (thresholds = clip native speeds).
        animator.SetFloat(SpeedId, _tempoSpeed);
        animator.SetFloat(DrunkId, clipDrunk, 0.3f, dt);
        animator.SetFloat(AnimSpeedId, 1f);

        // The drunk clip lurches (long slow step, quick catch step). Make the body do the same,
        // so the planted foot doesn't skate during the slow part of the cycle.
        float pace = 1f;
        var st = animator.GetCurrentAnimatorStateInfo(0);
        if (!fallen && !gettingUp && !animator.IsInTransition(0) && st.IsName("Locomotion"))
        {
            float phase = st.normalizedTime - Mathf.Floor(st.normalizedTime);
            // Lurch only while actually on the drunk walk (fades out into the run).
            float walkWeight = Mathf.Clamp01(_tempoSpeed / 0.78f) * Mathf.Clamp01((3f - _tempoSpeed) / 1.7f);
            float weight = (useDrunkWalkClip ? clipDrunk : 0f) * walkWeight * paceCurveStrength;
            pace = Mathf.Lerp(1f, drunkPaceCurve.Evaluate(phase), weight);
        }
        _pc.StridePaceMultiplier = pace;

        // Falls / get-up are driven directly (no transition spaghetti in the controller).
        if (fallen && !_wasFallen) _standing = false;
        if (fallen && !_wasFallen && !Ragdolled)
        {
            string state = fallStates[Random.Range(0, fallStates.Length)];
            animator.CrossFadeInFixedTime(state, 0.12f);
        }
        // CharacterRagdoll works the body up from wherever it's lying (GetUpMotion); the clips only have to be standing by then.
        bool rising = _ragdoll != null && _ragdoll.Rising;
        if (gettingUp && !_wasGettingUp)
        {
            if (rising) animator.CrossFadeInFixedTime("Locomotion", 0.1f);
            else animator.CrossFade(getUpState, 0.2f, 0, 1f);   // negative speed: start at the end and play backwards
            _standing = rising;
        }
        if (!fallen && _wasFallen && !_standing)
        {
            animator.CrossFadeInFixedTime("Locomotion", 0.25f);
        }
        _wasFallen = fallen;
        _wasGettingUp = gettingUp;

        UpdateJump(dt, fallen);
        // Foot IK only when standing or landing: mid-stride it fights the run cycle (visible hitch).
        if (_feet != null) _feet.Active = !_pc.Dashing && !_pc.SlideKicking && !fallen && !_pc.IsGettingUp &&
            (_inJump || new Vector2(_pc.Velocity.x, _pc.Velocity.z).magnitude < 0.8f);
        UpdateActionLayer(dt);

        _layerWeight = Mathf.MoveTowards(_layerWeight, fallen ? 0f : 1f, dt * 4f);
    }

    /// <summary>
    /// Vertical placement of the model relative to the physics capsule.
    /// 1. Jump clips keep their real vertical motion (so feet stay planted through the crouch and
    ///    the landing knee bend); while a jump plays, the clip's own RISE (hips above standing
    ///    height) is removed, because physics provides the actual height.
    /// 2. Safety net: soles never below the capsule bottom (smoothly, no snapping).
    /// </summary>
    void PlaceModel(float dt)
    {
        if (_capsule == null || _lFoot == null || _rFoot == null || _hips == null) return;

        // Measure the raw animated pose.
        _model.localPosition = _modelBasePos;
        float scaleY = Mathf.Max(0.0001f, transform.lossyScale.y);
        float hipRel = _hips.position.y - _model.position.y;
        float bottom = transform.TransformPoint(_capsule.center).y - _capsule.height * 0.5f * scaleY;
        float ankle = Mathf.Min(_lFoot.position.y, _rFoot.position.y);
        bool down = _pc.IsFallen || _pc.IsGettingUp;

        var st = animator.GetCurrentAnimatorStateInfo(0);
        bool inJumpClip = !down && (st.IsName(jumpState) || st.IsName(runJumpState));

        // Learn standing hip height and ankle height (ankle above sole) while idle on the ground.
        bool idle = !down && !inJumpClip && _pc.IsGrounded &&
                    new Vector2(_pc.Velocity.x, _pc.Velocity.z).magnitude < 0.2f;
        if (idle)
        {
            float k = _standHip < 0f ? 1f : 1f - Mathf.Exp(-2f * dt);
            _standHip = Mathf.Lerp(_standHip < 0f ? hipRel : _standHip, hipRel, k);
            _ankleHeight = Mathf.Lerp(_ankleHeight, Mathf.Clamp(ankle - bottom, 0.03f, 0.2f), k);
        }

        // 1. Remove the clip's own jump height.
        _jumpWeight = Mathf.MoveTowards(_jumpWeight, inJumpClip ? 1f : 0f, dt * 5f);
        float comp = _standHip > 0f ? _jumpWeight * Mathf.Max(0f, hipRel - _standHip) : 0f;

        // 2. Safety net, smoothed both ways.
        float target = 0f;
        if (!down)
        {
            float sole = ankle - comp - _ankleHeight;
            target = Mathf.Max(0f, bottom - sole);
            if (target < 0.02f) target = 0f;
        }
        _lift = Mathf.SmoothDamp(_lift, target, ref _liftVel, target > _lift ? 0.05f : 0.2f);

        _model.localPosition = _modelBasePos + Vector3.up * ((_lift - comp) / scaleY);
    }

    Transform _lThigh, _rThigh, _lShin, _rShin;

    // Slide kick: down on one hip, leaning back, right leg out in front.
    void PoseSlide(Vector3 up, Vector3 right, Vector3 fwd)
    {
        float p = _pc.SlidePhase;
        if (p <= 0f || _hips == null) return;
        if (_lThigh == null)
        {
            _lThigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg); _rThigh = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            _lShin = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg); _rShin = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        }
        float k = Mathf.SmoothStep(0f, 1f, p / 0.16f) * Mathf.SmoothStep(0f, 1f, (1f - p) / 0.25f);
        _hips.position -= up * (0.62f * k);
        _hips.rotation = Quaternion.AngleAxis(-38f * k, right) * _hips.rotation;
        Aim(_rThigh, _rShin, (fwd + up * 0.12f).normalized, k);
        Aim(_rShin, _rFoot, (fwd + up * 0.05f).normalized, k);
        Aim(_lThigh, _lShin, (fwd * 0.75f + up * 0.55f - right * 0.35f).normalized, k);
        Aim(_lShin, _lFoot, (fwd * 0.15f - up).normalized, k);
    }

    static void Aim(Transform bone, Transform end, Vector3 way, float k)
    {
        if (bone == null || end == null) return;
        bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(end.position - bone.position, way), k) * bone.rotation;
    }

    void ResetPoseMotion()
    {
        _headPoint = _headVel = _lastForward = Vector3.zero;
        _turnBank = _staggerWeight = _armOut = 0f;
        _hookPose = Vector3.zero;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (Ragdolled) { _layerWeight = 0f; ResetPoseMotion(); return; }   // physics owns the bones
        float d = _drunk.Drunk;
        float w = _layerWeight;

        Vector3 up = transform.up, right = transform.right, fwd = transform.forward;
        Vector3 leanLocal = transform.InverseTransformDirection(_drunk.LeanWorld);
        _lean = Vector2.Lerp(_lean, new Vector2(leanLocal.z, leanLocal.x), 1f - Mathf.Exp(-12f * dt));
        float rock = Mathf.Sin(_drunk.SwayPhase) * (drunkRock * d + 9f * _drunk.Wasted + 8f * _drunk.Trip);

        // ── Whole body tilts from the feet ──
        // Past hammered everything gets bigger: the tilt, the rock, the loll.
        float gone = _drunk.Wasted;
        float bl = simpleBodyLean + 12f * gone;
        // Run-up: lean into it past a normal sprint (from real speed, so remote copies show it too).
        float planarSpeed = new Vector2(_pc.Velocity.x, _pc.Velocity.z).magnitude;
        float runTarget = Mathf.Clamp01((planarSpeed - _pc.SprintSpeed) / (_pc.SprintSpeed * 0.6f)) * runUpLean;
        _runPitch = Mathf.Lerp(_runPitch, _pc.IsGrounded ? runTarget : 0f, 1f - Mathf.Exp(-4f * dt));
        _model.localRotation = Quaternion.Euler((_lean.x * bl + _runPitch) * w, 0f, -_lean.y * bl * w);
        PlaceModel(dt);
        if (_pc.Dashing && _hips)
        {
            // Lean into travel while keeping the running pose and the camera upright.
            float drive = Mathf.Sin(_pc.DashPhase * Mathf.PI);
            Vector3 axis = Vector3.Cross(up,_pc.DashDirection);
            _hips.rotation = Quaternion.AngleAxis(12f*drive,axis)*_hips.rotation;
            _hips.position -= up*(.065f*drive);
        }

        PoseSlide(up, right, fwd);
        if (w <= 0.001f) { ResetPoseMotion(); return; }

        // ── Spine: extra lean + drunk rock, split across the spine chain ──
        // Bank into turns only while travelling. Ignore snaps from respawns and corrections.
        float yaw = _lastForward == Vector3.zero ? 0f : Vector3.SignedAngle(_lastForward, fwd, up);
        _lastForward = fwd;
        float bank = _pc.IsGrounded && !_inJump && Mathf.Abs(yaw) < 45f
            ? Mathf.Clamp(yaw / dt / 150f, -1f, 1f) * Mathf.InverseLerp(0.6f, 4f, planarSpeed) * 7f : 0f;
        _turnBank = Mathf.Lerp(_turnBank, bank, 1f - Mathf.Exp(-7f * dt));
        float breath = Mathf.Sin(Time.time * 2.4f + GetInstanceID() % 31)
            * (1f - Mathf.InverseLerp(0f, 1.2f, planarSpeed)) * (_pc.IsGrounded ? 1.1f : 0f);
        Vector3 hook = _fighter != null && _fighter.FistUp && !_pc.IsFallen ? _fighter.HookPose : Vector3.zero;
        _hookPose = Vector3.Lerp(_hookPose, hook, 1f - Mathf.Exp(-24f * dt));
        var chain = _spineChain;
        int count = 0;
        foreach (var b in chain) if (b != null) count++;
        if (count > 0)
        {
            float sw = w * (1f - 0.6f * _actionFade); // let punches own most of the torso
            float pitch = (_lean.x * spineLean + breath + _hookPose.x) * sw / count;
            float roll  = (-_lean.y * spineLean - rock - _turnBank + _hookPose.z) * sw / count;
            foreach (var b in chain)
            {
                if (b == null) continue;
                b.rotation = Quaternion.AngleAxis(_hookPose.y * sw / count, up)
                    * Quaternion.AngleAxis(pitch, right) * Quaternion.AngleAxis(roll, fwd) * b.rotation;
            }
        }

        // ── Head loll: a virtual point springs toward "above the neck"; the head turns toward it ──
        if (_head != null && _neck != null)
        {
            float hk = Mathf.Lerp(soberHeadStiffness, wastedHeadStiffness, d);
            float hw = Mathf.Sqrt(hk);
            float hz = Mathf.Lerp(0.8f, wastedHeadDamping, d);
            // Spring the direction only. Translation at constant speed should never tip the head.
            Vector3 target = _head.up * 0.3f;
            if (_headPoint == Vector3.zero || dt > 0.2f)
            {
                _headPoint = target;
                _headVel = Vector3.zero;
            }
            for (float r = dt; r > 0f; r -= 1f / 240f)
            {
                float h = Mathf.Min(r, 1f / 240f);
                _headVel += (hk * (target - _headPoint) - 2f * hz * hw * _headVel) * h;
                _headPoint += _headVel * h;
            }
            _headPoint = target + Vector3.ClampMagnitude(_headPoint - target, 0.25f);

            Quaternion loll = Quaternion.FromToRotation(_head.up, _headPoint.normalized);
            loll = Quaternion.RotateTowards(Quaternion.identity, loll, Mathf.Lerp(5f, maxHeadLoll, d) + 14f * gone);
            // On Spark Dust the head never sits still. Everybody can see who's on what.
            float jitter = _drunk.Dust * 5f;
            loll = Quaternion.Euler((Mathf.PerlinNoise(Time.time * 9f, 1.7f) - 0.5f) * jitter, (Mathf.PerlinNoise(2.3f, Time.time * 7f) - 0.5f) * 3f * jitter, 0f) * loll;
            Quaternion droop = Quaternion.AngleAxis(headDroop * d + 9f * gone + Mathf.Sin(_drunk.SwayPhase + 0.7f) * 6f * d, right);
            // Fighting to stay up: the head pulls back toward level against the body's lean.
            float counterDeg = (bl + spineLean) * headCounterTilt;
            Quaternion counter = Quaternion.AngleAxis(-_lean.x * counterDeg, right) * Quaternion.AngleAxis(_lean.y * counterDeg, fwd);
            _head.rotation = Quaternion.Slerp(Quaternion.identity, counter * loll * droop, w) * _head.rotation;
        }

        // ── Arms reach out for balance, flail when staggering ──
        _staggerWeight = Mathf.MoveTowards(_staggerWeight, _drunk.IsStaggering ? 1f : 0f, dt * 7f);
        float target01 = _drunk.LeanAmount * (balanceArms + 35f * gone) + _staggerWeight * staggerArmFlail;
        _armOut = Mathf.Lerp(_armOut, target01, 1f - Mathf.Exp(-10f * dt));
        float flail = _staggerWeight * Mathf.Sin(Time.time * 14f) * 22f;
        float aw = w * (1f - _actionFade) * (ArmsBusy ? 0f : 1f); // punches / jumps / held props own the arms
        // The arm on the side you're falling toward reaches out to catch you.
        float lOut = _armOut + Mathf.Max(0f, -_lean.y) * fallSideArm;
        float rOut = _armOut + Mathf.Max(0f,  _lean.y) * fallSideArm;
        if (_lArm != null)
            _lArm.rotation = Quaternion.AngleAxis(-Mathf.Clamp(lOut + flail, 0f, 98f) * aw, fwd) * _lArm.rotation;
        if (_rArm != null)
            _rArm.rotation = Quaternion.AngleAxis(Mathf.Clamp(rOut - flail, 0f, 98f) * aw, fwd) * _rArm.rotation;
        AddCharacter(d, planarSpeed, w, dt);
    }
}
