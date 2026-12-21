using System.Collections.Generic;
using UnityEngine;

// Incoming side as seen by the defender. None preserves non-directional prop impacts.
public enum GuardDirection : byte { None, Left, Right, High, Low }

/// <summary>
/// Drunken brawling, first pass (owner-side):
/// Hold either mouse button and whip the view to swing that hand.
/// Grab is separate. Punch throws a held prop.
/// The fist is a weight on a spring held out along your view: it follows a swing path (wind-up, arc, strike,
/// follow-through) in view space, so whipping the camera drags it round like a weapon you're holding close.
/// Every frame of the live part of the swing, whatever the line from your eyes through the fist sweeps through is
/// hit, harder the faster that reach point moves (plus running / leaning into it). Hits are detected on the
/// attacker's machine and sent to the victim's owner (<see cref="NetworkPlayer.ReceiveHitRpc"/>), who applies the
/// balance impulse to themselves. Remote copies just see the punch clip.
/// Being drunk makes punches swingier: random power, and whiffing pulls you off balance.
/// HP damage arrives with the Health system (M2).
/// </summary>
[RequireComponent(typeof(PlayerController), typeof(DrunkPhysics))]
public class PlayerCombat : MonoBehaviour
{
    [System.Serializable]
    public class Attack
    {
        public CharacterAction animation = CharacterAction.Jab;
        [Tooltip("Seconds from the start of the clip to the moment the fist lands (measured by the setup tool).")]
        public float impactTime = 0.25f;
        [Tooltip("Seconds before you can attack again.")]
        public float duration = 0.55f;
        [Tooltip("Balance impulse on the victim.")]
        public float knock = 3.5f;
        [Tooltip("Reach in front of the chest (m).")]
        public float reach = 0.9f;
        public float radius = 0.55f;
        [Tooltip("Movement speed multiplier while attacking.")]
        public float moveSlow = 0.6f;
        public bool heavy;
    }

    [SerializeField] private Attack jab = new Attack
    {
        animation = CharacterAction.Jab, impactTime = 0.25f, duration = 0.5f, knock = 3.5f, reach = 0.9f, moveSlow = 0.7f
    };
    [SerializeField] private Attack haymaker = new Attack
    {
        animation = CharacterAction.Haymaker, impactTime = 0.55f, duration = 1.1f, knock = 7f, reach = 1.0f,
        radius = 0.6f, moveSlow = 0.35f, heavy = true
    };

    [Header("Drunk")]
    [Tooltip("± power variation at full drunk.")]
    [SerializeField, Range(0f, 1f)] private float drunkPowerVariance = 0.45f;
    [Tooltip("Forward lurch on a whiff at full drunk (balance impulse).")]
    [SerializeField] private float whiffLurch = 2.2f;
    [Tooltip("A hit at least this strong (world force) always knocks you down limp (a plank or pipe swung hard; haymakers are 7).")]
    [SerializeField] private float knockDownForce = 9f;
    [Tooltip("Drunker punches hit harder: + this share at full drunk.")]
    [SerializeField] private float drunkPowerBonus = 0.2f;

    [Header("Momentum")]
    [Tooltip("Extra power for a punch thrown while moving along it (at sprint speed).")]
    [SerializeField] private float momentumSpeedBonus = 0.5f;
    [Tooltip("Extra power for a punch thrown with your lean (at full lean along the punch).")]
    [SerializeField] private float momentumLeanBonus = 0.4f;
    [Tooltip("A staggering victim lurches with the hit: it lands this much softer (a stagger works as a dodge).")]
    [SerializeField, Range(0f, 1f)] private float staggerDodge = 0.6f;

    [Header("Swing: the fist is a weight on a spring, held out along your view (whip the camera to swing it)")]
    [Tooltip("Path of the fist target in view space (eye origin; x right, y up, z forward; right hand, mirrored for the left).")]
    [SerializeField] private SwingPath jabPath = new SwingPath
    {
        windup = new Vector3(0.3f, -0.2f, 0.2f), arc1 = new Vector3(0.33f, -0.11f, 0.38f), arc2 = new Vector3(0.15f, -0.09f, 0.5f),
        strike = new Vector3(0.01f, -0.1f, 0.52f), follow = new Vector3(-0.08f, -0.14f, 0.46f), windupShare = 0.4f, turn = 0.6f, liveAfter = 0.12f,
    };
    [SerializeField] private SwingPath haymakerPath = new SwingPath
    {
        windup = new Vector3(0.44f, -0.16f, 0.1f), arc1 = new Vector3(0.5f, -0.09f, 0.38f), arc2 = new Vector3(0.28f, -0.07f, 0.52f),
        strike = new Vector3(-0.02f, -0.1f, 0.52f), follow = new Vector3(-0.3f, -0.17f, 0.4f), windupShare = 0.45f, turn = 1f, liveAfter = 0.18f,
    };
    [Tooltip("Where the fist rests before / after a swing (view space, right hand).")]
    [SerializeField] private Vector3 guardPoint = new Vector3(0.16f, -0.245f, 0.42f);
    [SerializeField] private float eyeHeight = 0.6f;
    [Tooltip("Spring pulling the fist to its target (1/s): lower = heavier, whippier fist that lags behind fast camera turns.")]
    [SerializeField] private float fistStiffness = 22f;
    [SerializeField, Range(0.2f, 1.5f)] private float fistDamping = 0.6f;
    [Tooltip("The fist can't get further than this from the eyes (arm length).")]
    [SerializeField] private float fistMaxReach = 0.8f;
    [Tooltip("The hit is checked along the line from the eyes through the fist and this far beyond it (your reach into a body); it moves with the fist.")]
    [SerializeField] private float reachBeyondFist = 0.55f;
    [Tooltip("Fist speed (m/s, relative to you) that counts as a normal punch (×1). Whipping the camera into it goes faster.")]
    [SerializeField] private float plainHitSpeed = 5f;
    [Tooltip("Power = (speed / plain)^this: above 1, a whipped swing pays off more than a plain one.")]
    [SerializeField] private float speedPowerCurve = 1.5f;
    [SerializeField] private float minSpeedPower = 0.5f, maxSpeedPower = 2.4f;
    [Tooltip("Below this speed (m/s) the fist doesn't hurt (it's just resting against them).")]
    [SerializeField] private float minHitSpeed = 2.5f;
    [Tooltip("A whipping fist past this speed (m/s) makes a second whoosh.")]
    [SerializeField] private float whooshSpeed = 7f;
    [Tooltip("A fast swing knocks the victim the way the fist was moving (share of the push at 2× plain speed).")]
    [SerializeField] private float swingSideways = 0.7f;

    [Header("Free hands (hold to guard, swing to attack with the same hand)")]
    [SerializeField] private Vector3 fistHoldPoint = new Vector3(0.394f, -0.274f, 0.435f);
    [Tooltip("Return time after the swing crosses the body. A held wind-up has no timeout.")]
    [SerializeField, Min(0.05f)] private float shoulderReturnTime = 0.42f;
    [Tooltip("Inward turn speed (degrees/sec) that starts unwinding a held fist.")]
    [SerializeField, Min(1f)] private float unwindSpeed = 155f;
    [Tooltip("Extra shoulder travel at the end of a broad inward swing, in degrees.")]
    [SerializeField, Range(60f, 125f)] private float maxCrossBodyAngle = 112f;
    [Tooltip("Additional shoulder reach in metres during free swings.")]
    [SerializeField, Min(0f)] float freeHandExtension = 0.18f;
    [Tooltip("Pull toward the moving grip, in inverse seconds squared.")]
    [SerializeField] private float handSpring = 100f;
    [Tooltip("Drag on hand velocity relative to the player, in inverse seconds.")]
    [SerializeField] private float handDrag = 4.6f;
    [Tooltip("Acceleration limit keeps the fist from snapping to a new aim direction.")]
    [SerializeField] private float maxHandAcceleration = 66f;
    [Tooltip("Minimum wrist speed for a held hand to connect, in metres/sec.")]
    [SerializeField] private float contactSpeed = 1.45f;
    [Tooltip("Balance knock of a held-fist hit at plain speed (jab 3.5, haymaker 7); ×(speed / plain)^curve.")]
    [SerializeField] private float fistsKnock = 5f;
    [Tooltip("Held-fist speed (m/s) that counts as a normal hit (×1); flicks go well past it.")]
    [SerializeField] private float fistsPlainSpeed = 4.7f;
    [Tooltip("Hits this strong play the heavy reaction.")]
    [SerializeField] private float fistsHeavyPower = 7f;
    [SerializeField] private float fistsRadius = 0.32f;
    [Tooltip("After connecting, the fist can't hit again for this long (s), and the same target not for fistsTargetCooldown.")]
    [SerializeField] private float fistsRecover = 0.2f, fistsTargetCooldown = 0.45f;
    [Tooltip("Movement speed while your fists are up.")]
    [SerializeField] private float fistsMoveSlow = 0.85f;

    [Header("Blocking (fists up): hits from the front land softer; raising your fists just before a hit parries it")]
    [Tooltip("A hit counts as from the front within this angle (°) of where you look.")]
    [SerializeField] private float blockAngle = 75f;
    [Tooltip("Share of a blocked hit that still gets through (light / heavy). A block pushes you but never floors you.")]
    [SerializeField, Range(0f, 1f)] private float blockTake = 0.3f, blockTakeHeavy = 0.5f;
    [Tooltip("Maximum wrist speed (m/s) for two-arm high or low cover.")]
    [SerializeField] private float blockMaxFistSpeed = 3f;
    [Tooltip("Guard is 1 when full. Each block costs this (× hit power / 5, light / heavy); a block that costs more than is left breaks your guard.")]
    [SerializeField] private float blockCost = 0.22f, blockCostHeavy = 0.45f;
    [Tooltip("Guard regained per second while open, starting this long after the last block.")]
    [SerializeField] private float guardRegen = 0.5f, guardRegenDelay = 0.8f;
    [Tooltip("A broken guard drops your fists for this long (s), and the hit that broke it lands in full.")]
    [SerializeField] private float guardBreakTime = 1.2f;
    [Tooltip("Fists raised within this long (s) before a hit parry it: nothing gets through and the attacker reels.")]
    [SerializeField] private float parryWindow = 0.2f;
    [Tooltip("A parried attacker: balance push (never floors), and no attacks for this long (s). Only within parryRange (m).")]
    [SerializeField] private float parryRecoil = 2.5f, parryLockout = 0.6f, parryRange = 2.5f;

    [System.Serializable]
    public struct SwingPath
    {
        [Tooltip("Wind-up, two arc controls, strike (reached at the attack's impact time), follow-through.")]
        public Vector3 windup, arc1, arc2, strike, follow;
        [Tooltip("Share of the time to impact spent winding up (the fist can hurt from its end).")]
        public float windupShare;
        [Tooltip("How much the shoulder turns into the swing (first-person arms).")]
        public float turn;
        [Tooltip("Seconds after the impact time that the fist can still hit (follow-through).")]
        public float liveAfter;
    }

    [Header("Feel")]
    [SerializeField] private float hitStopLight = 0.05f;
    [SerializeField] private float hitStopHeavy = 0.1f;
    [Tooltip("Extra seconds the body keeps facing the aim after the swing.")]
    [SerializeField] private float aimHoldAfter = 0.2f;

    private PlayerController _pc;
    private DrunkPhysics _drunk;
    private PlayerInputReader _input;
    private DrunkCharacterAnimator _anim;
    private NetworkPlayer _net;
    private PlayerGrab _grab;

    private Attack _current;
    private float _timer;
    private readonly Collider[] _overlap = new Collider[16];
    private readonly HashSet<NetworkPlayer> _hitThisSwing = new();
    private readonly HashSet<PedestrianBody> _pedsThisSwing = new();
    private readonly HashSet<Rigidbody> _propsThisSwing = new();

    // Only the editor's historical directional defense drills enable this.
    [System.NonSerialized] public bool LegacyGuardDrill;
    public bool IsAttacking => _current != null || Swinging;
    /// <summary>Direction the current / last punch is aimed (where the camera looked), flat.</summary>
    public Vector3 AimDirection => Quaternion.Euler(0f, _aimYaw, 0f) * Vector3.forward;
    /// <summary>Power of the last hit landed, after drunk + momentum (tests, tuning).</summary>
    public float LastHitPower { get; private set; }
    /// <summary>Power multiplier of the last swing (movement × lean × fist speed), at the hit or at its fastest.</summary>
    public float LastMomentum { get; private set; } = 1f;
    /// <summary>What the last swing connected with (tests, debugging).</summary>
    public string LastHitName { get; private set; } = "";
    /// <summary>Fist speed of the last swing (relative to you), at the hit or its fastest (m/s).</summary>
    public float LastFistSpeed { get; private set; }

    // ── the fist (owner only; FirstPersonBody draws the hand on it) ──
    /// <summary>A swing is in progress and the fist is simulated.</summary>
    public bool FistActive => _current != null || _fistsUp;
    /// <summary>At least one hand is raised.</summary>
    public bool FistsUp => _fistsUp;
    /// <summary>The hand currently driving the sweep.</summary>
    public bool FistRight => _current != null ? _current.heavy : _right;
    public bool BothUp => _current == null && _fistsUp && (_cover || (_leftFree && _rightFree));
    public Vector3 OtherFistWorld => Origin() + _otherRel;
    public Vector3 HeldGuard => fistHoldPoint;
    /// <summary>World position of the swinging fist.</summary>
    public Vector3 FistWorld => Origin() + _fistRel;
    /// <summary>How far the shoulder is turned into the swing (−: wound up, 1: through).</summary>
    public float FistTurn { get; private set; }
    /// <summary>The fist's resting point, view space, right hand (FirstPersonBody's guard matches it).</summary>
    public Vector3 GuardPoint => guardPoint;

    // ── blocking ──
    public enum BlockResult { None, Blocked, Parried, GuardBroken }
    bool _cover;
    float _committedUntil;
    static Vector3 SideCover(float side) => new Vector3(side * 0.265f, -0.065f, 0.435f);
    public bool OpenStance => BothUp && !_cover;
    public float ShoulderLoad(bool right) => !_fistsUp || _cover ? 0f :
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12f, 55f, right ? _rightDraw : _leftDraw));
    public bool Guarding
    {
        get
        {
            if (!LegacyGuardDrill)
                return false;
            if (!_fistsUp || _current != null || OpenStance || Swinging || Reeling ||
                Time.time < _guardBrokenUntil || Time.time < _committedUntil ||
                Time.time < _fistRecoverUntil || _fistSpeed >= blockMaxFistSpeed) return false;
            if (_cover) return true;
            // An arm out of position can't defend, even at the still point of a wind-up.
            if (Overhead || ShoulderLoad(_right) > 0.18f) return false;
            Vector3 shield = Frame() * SideCover(_right ? 1f : -1f);
            return (_fistRel - shield).sqrMagnitude < 0.20f * 0.20f;
        }
    }
    /// <summary>Guard left, 0–1 (blocks drain it; empty = the next block breaks it).</summary>
    public float Guard => _guard;
    /// <summary>What happened to the last hit you took (tests, HUD).</summary>
    public BlockResult LastBlock { get; private set; }
    /// <summary>Balance impulse the last hit you took actually applied (after blocking).</summary>
    public float LastTakenImpulse { get; private set; }
    /// <summary>Your attacks are locked out (you were parried).</summary>
    public bool Reeling => Time.time < _stunUntil;
    private float _guard = 1f, _guardDelayUntil, _guardBrokenUntil, _fistsUpAt = -10f, _stunUntil;

    private float _aimYaw;
    private Vector3 _swingVel;   // your speed when the swing started (the swing itself slows you)
    private Vector3 _fistRel, _fistVel, _reachPrev, _fistPrev;
    private float _peakSpeed, _fistSpeed;
    private bool _fistsUp;
    private bool _right, _leftFree, _rightFree;
    private float _fistRecoverUntil, _lastInwardTurn = -10f;
    private Vector2 _lastAim, _aimRate;
    private float _rightDraw, _leftDraw;
    private float _rightSlack, _leftSlack;
    private float _rightHigh, _leftHigh;
    private bool _rightDescending, _leftDescending;
    public bool Overhead => _fistsUp && (_right ? _rightHigh : _leftHigh) > 0f;
    // A visible wind-up, not a button press or a passing change of stance.
    public GuardDirection ExposedSide => !_fistsUp || _cover || Swinging || _current != null ||
        (!Overhead && ShoulderLoad(_right) < 0.32f) ? GuardDirection.None :
        _right ? GuardDirection.Right : GuardDirection.Left;
    public GuardDirection GuardSide => !Guarding ? GuardDirection.None :
        _cover ? (_lastAim.y < -16f ? GuardDirection.Low : GuardDirection.High) :
        _right ? GuardDirection.Right : GuardDirection.Left;

    public static GuardDirection IncomingSide(Vector3 travel, bool rightHand)
    {
        if (Mathf.Abs(travel.y) > 0.55f * travel.magnitude)
            return travel.y < 0f ? GuardDirection.High : GuardDirection.Low;
        return rightHand ? GuardDirection.Left : GuardDirection.Right;
    }

    public bool Covers(GuardDirection incoming) =>
        Guarding && (incoming == GuardDirection.None || GuardSide == incoming);
    private Vector3 _otherRel, _otherVel;

    [SerializeField, Min(0.25f)] float handRecovery = 0.45f;
    float _nextLeft, _nextRight;
    Vector2 _handDelta;
    public float RecoveryRemaining(bool right) => Mathf.Max(0f, (right ? _nextRight : _nextLeft) - Time.time);

    // Degrees of input held by the hands. The view only receives overflow.
    // Keep the grip where the player left it until they move or lower the hand.
    // Each owner gets an independent assisted profile. The lab can swap it live.
    public sealed class ArmTuning
    {
        public float mass = 0.65f, spring = 540f, damping = 28f, sensitivity = 1f;
        public float extension = 0.53f, recovery = 0.45f, rotation, assist;
    }
    public static ArmTuning Assisted() => new ArmTuning
        { mass = 0.60f, spring = 665, damping = 34, rotation = 0.85f, assist = 1 };
    public ArmTuning Tuning { get; set; } = Assisted();
    float _chainUntil;
    int _chain;
    bool _lastRight;
    Transform _lastTarget;
    public int Chain => Time.time < _chainUntil && _lastTarget ? _chain : 0;
    public HookStyle LastContact { get; private set; }
    public float WristSpeed => PhysicalFists ? _fistVel.magnitude : 0f;
    public event System.Action<string, float, float> PracticeHit;

    static readonly Vector2 handRange = new Vector2(32f, 28f);
    Vector2 _handOffset;
    // Signed turns in the hand path work even when the circle is off centre.
    // Sample by distance so tiny jitter and high frame rates don't inflate the turn.
    Vector2 spinSegment, spinHeading;
    float spinDegrees, lastSpinTurn;
    Vector2 straightAxis;
    float straightTravel, orbit, fullUntil;
    bool cocked;
    float highPoint;
    bool Diving => _armed && LastHook == HookStyle.Superman;
    public bool JumpPunchReady => cocked && _pc.CanJumpPunch;
    bool committedSpin, committedDive;
    public int SupermanMisses { get; private set; }
    Vector3 carryDirection;
    public int SpinMisses { get; private set; }
    public float SpinCharge => Mathf.InverseLerp(210f, 690f, Mathf.Abs(spinDegrees));

    void ClearSpin()
    {
        spinDegrees = straightTravel = orbit = fullUntil = 0f;
        committedSpin = false;
        cocked = false;
        straightAxis = Vector2.zero;
        spinSegment = spinHeading = Vector2.zero;
    }

    void TrackSpin(Vector2 travel, float dt)
    {
        if (BothUp || Reeling || _input.GrabHeld || (_net != null && _net.Grappling))
        {
            ClearSpin();
            return;
        }
        if (spinDegrees != 0f && Time.time - lastSpinTurn > 0.36f)
        {
            spinDegrees = Mathf.MoveTowards(spinDegrees, 0f, 780f * dt);
            if (spinDegrees == 0f) spinHeading = Vector2.zero;
        }
        // Distinguish a fast line leaving the loop from its continuously turning tangent.
        if (travel.magnitude < 105f * dt || Vector2.Dot(straightAxis, travel.normalized) < 0.96f)
        {
            straightAxis = travel.normalized;
            straightTravel = 0f;
        }
        if (travel.magnitude >= 105f * dt) straightTravel += travel.magnitude;
        spinSegment += travel;
        if (spinSegment.sqrMagnitude < 16f) return;
        Vector2 segment = spinSegment;
        spinSegment = Vector2.zero;
        float angle = Vector2.SignedAngle(spinHeading, segment);
        spinHeading = segment;
        // A straight reversal can launch a punch, but earns no rotation.
        if (Mathf.Abs(angle) > 115f || Mathf.Abs(angle) < 2f) return;
        float turn = Mathf.Min(Mathf.Abs(angle), segment.magnitude * 6f);
        spinDegrees = Mathf.Clamp(spinDegrees + Mathf.Sign(angle) * turn, -690f, 690f);
        lastSpinTurn = Time.time;
        if (SpinCharge >= 0.98f) fullUntil = Time.time + 0.75f;
    }

    public Vector2 SteerFist(Vector2 delta, float dt)
    {
        if (LegacyGuardDrill || !_fistsUp || _current != null || dt <= 0f) return delta;
        if (_input.GrabHeld) return delta;
        float gain = Tuning?.sensitivity ?? 1f;
        Vector2 next = _handOffset + delta * gain;
        next.x = Mathf.Clamp(next.x, -handRange.x, handRange.x);
        next.y = Mathf.Clamp(next.y, -handRange.y, handRange.y);
        Vector2 travel = next - _handOffset;
        _handOffset = next;
        // Only movement inside the hand range drives the arm. Overflow is look.
        _handDelta += travel;
        return delta - travel / gain;
    }

    private bool _armed;
    public enum HookStyle { Quick, Planted, StepIn, Running, Retreat, Sidestep, Jumping, Superman }
    public HookStyle LastHook { get; private set; }
    public Vector3 HookPose { get; private set; }
    private float _lateral, _forwardAtStart;

    // Stances affect the follow-through of the body and the force of contact only.
    (float pitch, float twist, float power) Profile => LastHook switch
    {
        HookStyle.Quick    => (4f, 20f, 0.60f),
        HookStyle.StepIn   => (8f, 23f, 0.98f),
        HookStyle.Running  => (16f, 35f, 1.12f),
        HookStyle.Superman => (30f, 39f, 1.24f),
        HookStyle.Jumping  => (22f, 32f, 1.14f),
        HookStyle.Retreat  => (-8f, 18f, 0.75f),
        HookStyle.Sidestep => (4f, 26f, 0.90f),
        _                  => (6f, 30f, 1f)
    };

    void CaptureStance()
    {
        Vector3 velocity = Vector3.ProjectOnPlane(_pc.Velocity, Vector3.up);
        _forwardAtStart = Vector3.Dot(velocity, AimDirection);
        _lateral = Vector3.Dot(velocity, Vector3.Cross(Vector3.up, AimDirection));
        _armed = true;
        if (!LegacyGuardDrill)
        {
            float recovery = Tuning?.recovery ?? handRecovery;
            if (_right) _nextRight = Time.time + recovery;
            else _nextLeft = Time.time + recovery;
            _fistCooldown.Clear();
        }
        _touched = false;
        _missUntil = 0f;
        if (!LegacyGuardDrill && JumpPunchReady && _aimRate.y < -85f && highPoint - _handOffset.y >= 7f)
        {
            LastHook = HookStyle.Superman;
            committedDive = true;
            carryDirection = Vector3.ProjectOnPlane(AimDirection, Vector3.up).normalized;
            _pc.DriveJumpPunch(carryDirection);
            cocked = false;
        }
        else if (!LegacyGuardDrill && !_pc.IsGrounded) LastHook = HookStyle.Jumping;
        else if (Mathf.Abs(_lateral) > Mathf.Max(0.9f, Mathf.Abs(_forwardAtStart)))
            LastHook = HookStyle.Sidestep;
        else if (_forwardAtStart < -0.65f) LastHook = HookStyle.Retreat;
        else if (_forwardAtStart >= _pc.SprintSpeed * 0.65f) LastHook = HookStyle.Running;
        else if (_forwardAtStart > 0.65f) LastHook = HookStyle.StepIn;
        else LastHook = HookStyle.Quick;
        _whooshed = false;
    }
    public enum SwingRead : byte { None, BigSwing, Miss }
    bool _bigSwing, _touched;
    float _missUntil;
    public SwingRead ReadSwing => Time.time < _missUntil ? SwingRead.Miss :
        (_bigSwing || (_current != null && _current.heavy && !_touched &&
         _timer >= WindEnd * 0.65f && _timer <= LiveEnd)) ? SwingRead.BigSwing : SwingRead.None;

    void FinishSweep()
    {
        // A committed dive survives lowering the fist. Resolve it exactly once,
        // after the physical wrist has had its full contact window.
        bool dive = committedDive;
        committedDive = false;
        if ((committedSpin || dive) && !_touched)
        {
            ClearSpin();
            _missUntil = Time.time + 0.30f;
            if (!_pc.IsFallen && !_pc.Dodging && !Reeling)
            {
                if (dive) SupermanMisses++;
                else SpinMisses++;
                _pc.Overbalance(carryDirection);
            }
        }
        if (_bigSwing && !_touched) _missUntil = Time.time + 0.30f;
        _bigSwing = false;
    }

    public bool Swinging => _fistsUp && _current == null && _armed;
    private readonly Dictionary<Object, float> _fistCooldown = new();
    private bool _connected, _whooshed, _whiffChecked;

    SwingPath Path => _current != null && _current.heavy ? haymakerPath : jabPath;
    float Side => _current != null && _current.heavy ? 1f : -1f;

    /// <summary>The eyes: the first-person camera, or the head height.</summary>
    Vector3 Origin()
    {
        var cam = _pc != null ? _pc.CameraRig : null;
        return cam != null && cam.FirstPerson ? cam.transform.position : transform.position + Vector3.up * eyeHeight;
    }

    /// <summary>The view frame the fist path lives in: aim yaw and the camera's (clamped) pitch.</summary>
    Quaternion Frame()
    {
        var cam = _pc != null ? _pc.CameraRig : null;
        float pitch = 0f;
        // A held hand tracks the whole view, including overhead and downward aim.
        if (_fistsUp && cam != null) return cam.transform.rotation;
        if (cam != null && cam.FirstPerson) pitch = -Mathf.Asin(Mathf.Clamp(cam.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        return Quaternion.Euler(Mathf.Clamp(pitch, -35f, 35f), _aimYaw, 0f);
    }

    /// <summary>Aim along the camera (local player); without one, straight ahead.</summary>
    void UpdateAim()
    {
        var cam = _pc.CameraRig;
        _aimYaw = cam != null ? cam.Yaw : transform.eulerAngles.y;
        if (_current != null) _pc.HoldFacing(_aimYaw, Mathf.Max(0f, LiveEnd - _timer) + aimHoldAfter);
    }

    float WindEnd => _current.impactTime * Mathf.Clamp(Path.windupShare, 0.1f, 0.8f);
    float LiveEnd => _current.impactTime + Path.liveAfter;

    static Vector3 Mirror(Vector3 v, float side) => new Vector3(v.x * side, v.y, v.z);
    static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    /// <summary>The fist's target along the swing at time t (view space, mirrored for the hand); turn = shoulder turn.</summary>
    Vector3 PathPoint(float t, out float turn)
    {
        SwingPath s = Path;
        float side = Side, i = _current.impactTime, dur = Mathf.Max(_current.duration, i + 0.25f);
        Vector3 G = Mirror(guardPoint, side), W = Mirror(s.windup, side), A1 = Mirror(s.arc1, side), A2 = Mirror(s.arc2, side),
                S = Mirror(s.strike, side), F = Mirror(s.follow, side);
        float windEnd = WindEnd;
        if (t < windEnd) { float p = Smooth(t / windEnd); turn = -0.35f * p * s.turn; return Vector3.Lerp(G, W, p); }
        if (t < i)
        {
            float u = (t - windEnd) / Mathf.Max(0.01f, i - windEnd);
            u = u * (0.3f + 0.7f * u);   // gets going, then whips through
            float v = 1f - u;
            turn = Mathf.Lerp(-0.35f, 1f, u) * s.turn;
            return v * v * v * W + 3f * v * v * u * A1 + 3f * v * u * u * A2 + u * u * u * S;
        }
        float ft = Mathf.Min(0.13f, (dur - i) * 0.4f);
        if (t < i + ft) { float q = (t - i) / ft; turn = s.turn; return Vector3.Lerp(S, F, 1f - (1f - q) * (1f - q)); }
        float r = Smooth((t - i - ft) / Mathf.Max(0.05f, dur - i - ft));
        turn = Mathf.Lerp(s.turn, 0f, r);
        return Vector3.Lerp(F, G, r) + Vector3.down * (0.16f * Mathf.Sin(Mathf.PI * r));
    }

    /// <summary>Impact time and duration of the attack that plays this animation.</summary>
    public bool TryGetTiming(CharacterAction action, out float impactTime, out float duration)
    {
        var a = action == jab.animation ? jab : action == haymaker.animation ? haymaker : null;
        impactTime = a != null ? a.impactTime : 0f;
        duration = a != null ? a.duration : 0f;
        return a != null;
    }

    void Awake()
    {
        _pc = GetComponent<PlayerController>();
        _drunk = GetComponent<DrunkPhysics>();
        _input = GetComponent<PlayerInputReader>();
        _anim = GetComponent<DrunkCharacterAnimator>();
        _net = GetComponent<NetworkPlayer>();
        _grab = GetComponent<PlayerGrab>();
    }

    void Update()
    {
        // Only the owner fights with this body; remote copies just play the replicated animations.
        bool isLocal = _net == null || (_net.IsSpawned && _net.IsOwner);
        if (!isLocal || !_pc.enabled) { Cancel(); LowerFists(); return; }

        if (_pc.IsFallen || _pc.Rolling)
        {
            _chainUntil = 0;
            Cancel();
            LowerFists();
            return;
        }
        if (Time.time >= _guardDelayUntil && !Guarding) _guard = Mathf.Min(1f, _guard + guardRegen * Time.deltaTime);

        if (_current == null)
        {
            bool canAct = !_pc.IsFallen && _input != null && !_pc.InputBlocked && !_pc.OrderClickConsumed && (Cursor.lockState == CursorLockMode.Locked || _input.GrabOverride.HasValue || _input.PunchOverride.HasValue || _input.CoverOverride.HasValue || _input.RightPunchOverride.HasValue);   // (tests drive Grab without a locked cursor) // no punches while clicking UI
            if (_grab == null) _grab = GetComponent<PlayerGrab>();
            bool hands = _grab != null && _grab.IsHolding;   // hands full: LMB throws instead (PlayerGrab)
            bool ready = canAct && !hands && Time.time >= _guardBrokenUntil;
            if (!LegacyGuardDrill) ready &= !Reeling;
            bool cover = ready && LegacyGuardDrill && _input.CoverOverride == true;
            bool left = ready && _input.PunchHeld;
            bool right = ready && (LegacyGuardDrill ? _input.GrabHeld : _input.RightPunchHeld);
            if (_cover != cover && _fistsUp) ResetFlick();
            _cover = cover;
            if (!LegacyGuardDrill && _fistsUp && (left != _leftFree || right != _rightFree))
            {
                // Never sweep from a lowered wrist to the newly pressed grip.
                if ((!_leftFree || !left) && (!_rightFree || !right)) ResetFlick();
                if (left && !_leftFree) ResetGrip(false);
                if (right && !_rightFree) ResetGrip(true);
            }
            _leftFree = left;
            _rightFree = right;
            if (!_cover && !_leftFree && !_rightFree) LowerFists();
            else if (!_fistsUp) RaiseFists();
            else if (!_cover && (_right ? !_rightFree : !_leftFree)) SelectHand(!_right);
            bool canShove = LegacyGuardDrill || (ready && !cover && (_net == null || !_net.Grappling) && !_input.GrabHeld && Time.time >= _fistRecoverUntil);
            if (canAct && !hands && canShove && _input.ShovePressed && !Reeling) { Begin(haymaker); return; }
            if (_fistsUp) FistsUpdate();
            return;
        }

        if (_pc.IsFallen) { Cancel(); return; }
        float dt = _anim != null && _anim.HitStopped ? 0f : Time.deltaTime;   // hit-stop freezes the swing
        _timer += dt;
        if (_timer <= LiveEnd) UpdateAim();   // the swing follows the camera: whip it round
        if (dt > 0f) StepFist(dt);
        if (_current == null) return;
        if (_timer >= _current.duration) Cancel();
    }

    void Begin(Attack attack)
    {
        LowerFists();
        _current = attack;
        _touched = false;
        _missUntil = 0f;
        _timer = 0f;
        _hitThisSwing.Clear();
        _pedsThisSwing.Clear();
        _propsThisSwing.Clear();
        _swingVel = _pc.Velocity; _swingVel.y = 0f;
        _pc.ActionSpeedMultiplier = attack.moveSlow;
        UpdateAim();
        _fistRel = Frame() * Mirror(guardPoint, Side);
        _fistVel = Vector3.zero;
        _reachPrev = ReachRel(_fistRel);
        _fistPrev = _fistRel;
        _peakSpeed = _fistSpeed = 0f;
        _connected = _whooshed = _whiffChecked = false;
        FistTurn = 0f;
        if (_anim != null) _anim.PlayAction(attack.animation);
        PedestrianNet.ReportCommotion(transform.position);   // people nearby notice (host rate-limits it)
    }

    void Cancel()
    {
        if (_current == null) return;
        _current = null;
        _pc.ActionSpeedMultiplier = _fistsUp ? fistsMoveSlow : 1f;
    }

    // ─────────────────────────── fists up ───────────────────────────

    void RaiseFists()
    {
        _fistsUp = true;
        _fistCooldown.Clear();
        _fistsUpAt = Time.time;   // a fresh guard parries
        UpdateAim();
        _right = _rightFree;
        ResetFlick();
        float side = _right ? 1f : -1f;
        _otherVel = _fistVel = Vector3.zero;
        _fistPrev = _fistRel = GripAnchor(Frame(), side);
        _otherRel = GripAnchor(Frame(), -side);
        _reachPrev = ReachRel(_fistRel);
        _fistSpeed = FistTurn = 0f;
        _swingVel = Vector3.zero;
        _whooshed = false;
        if (_current == null) _pc.ActionSpeedMultiplier = fistsMoveSlow;
    }

    PhysicalArm _leftArm, _rightArm;
    float _lastArmStep;
    public bool PhysicalFists => _fistsUp && !LegacyGuardDrill;
    public Vector3 ElbowWorld(bool right) => (right ? _rightArm : _leftArm)?.Elbow ?? Vector3.zero;

    void FixedUpdate()
    {
        if (!PhysicalFists) return;
        Vector3 eye = Origin();
        Quaternion frame = Frame();
        if (_leftArm != null && _leftArm.Active) _leftArm.Drive(eye, frame, _pc.Velocity, _drunk.Drunk);
        if (_rightArm != null && _rightArm.Active) _rightArm.Drive(eye, frame, _pc.Velocity, _drunk.Drunk);
    }

    void OnDisable() { _leftArm?.Lower(); _rightArm?.Lower(); }
    void OnDestroy() { _leftArm?.Dispose(); _rightArm?.Dispose(); }

    void SampleArm(bool right, Vector3 anchor, ref Vector3 pos, ref Vector3 vel)
    {
        PhysicalArm arm = right ? _rightArm : _leftArm;
        if (!(right ? _rightFree : _leftFree))
        {
            arm?.Lower();
            pos = anchor;
            vel = Vector3.zero;
            return;
        }
        if (arm == null)
        {
            arm = new PhysicalArm(transform, right);
            if (right) _rightArm = arm; else _leftArm = arm;
        }
        Vector3 eye = Origin();
        bool gripping = _net != null && _net.Grappling && _net.GripRight == right;
        arm.Tuning = Tuning;
        arm.Orbit = right == _right ? orbit : 0f;
        arm.Spin = right == _right ? SpinCharge : 0f;
        arm.Goal = gripping ? _net.GripPoint : eye + anchor;
        if (arm.Active && (arm.Position - eye).sqrMagnitude > 4f) arm.Lower();
        if (!arm.Active)
        {
            arm.Raise(eye, Frame(), _pc.Velocity, right ? _leftArm : _rightArm);
            if (right == _right) _fistPrev = arm.Position - eye;
        }
        pos = arm.Position - eye;
        vel = arm.Velocity - _pc.Velocity;
    }

    void LowerFists()
    {
        if (!_fistsUp) return;
        FinishSweep();
        _fistsUp = false;
        _leftArm?.Lower();
        _rightArm?.Lower();
        HookPose = Vector3.zero;
        ResetFlick();
        if (_current == null && _pc != null) _pc.ActionSpeedMultiplier = 1f;
    }

    void ResetGrip(bool right)
    {
        Vector3 grip = Frame() * Mirror(swingGrip, right ? 1f : -1f);
        if (right == _right)
        {
            _fistPrev = _fistRel = grip;
            _fistVel = Vector3.zero;
            _armed = false;
        }
        else
        {
            _otherRel = grip;
            _otherVel = Vector3.zero;
        }
    }

    void SelectHand(bool right)
    {
        FinishSweep();
        // Keep both masses moving on reversal. Never sweep across the gap between hands.
        ClearSpin();
        _right = right;
        _lastInwardTurn = -10f;
        (_fistRel, _otherRel) = (_otherRel, _fistRel);
        (_fistVel, _otherVel) = (_otherVel, _fistVel);
        _fistPrev = _fistRel;
        _reachPrev = ReachRel(_fistRel);
        _fistSpeed = _fistVel.magnitude;
        _armed = _whooshed = false;
    }

    void ResetFlick()
    {
        _lastInwardTurn = -10f;
        _bigSwing = false;
        _lastAim = GripAngles();
        _aimRate = Vector2.zero;
        ClearSpin();
        _handOffset = _handDelta = Vector2.zero;
        _rightDraw = _leftDraw = 0f;
        _rightSlack = _leftSlack = 0f;
        _rightHigh = _leftHigh = 0f;
        _rightDescending = _leftDescending = false;
        _armed = false;
    }

    Vector2 GripAngles()
    {
        var cam = _pc.CameraRig;
        if (cam == null) return Vector2.zero;
        Vector3 f = cam.transform.forward;
        return new Vector2(cam.Yaw, Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg);
    }

    // Outward travel sets the held wind-up. Track small corrections separately so
    // aiming back and forth cannot slowly ratchet the shoulder farther back.
    float UpdateDraw(float draw, ref float slack, bool held, float yaw, float dt)
    {
        if (!held) { slack = 0f; return 0f; }
        if (draw > 0f)
        {
            if (yaw < -unwindSpeed * dt)
            {
                slack = 0f;
                // Unwind in proportion to actual mouse travel, with no automatic release.
                float used = Mathf.Min(draw, -yaw * 2f);
                return Mathf.Max(-135f, draw - used + Mathf.Min(0f, yaw + used * 0.5f));
            }
            slack = Mathf.Max(-draw, slack + yaw);
            draw = Mathf.Min(55f, draw + Mathf.Max(0f, slack));
            slack = Mathf.Min(0f, slack);
            return draw;
        }
        slack = 0f;
        return Mathf.Clamp(draw * Mathf.Exp(-dt / shoulderReturnTime) + yaw, -135f, 55f);
    }

    // Store elevation separately for each wrist. Looking back to level slowly leaves
    // the hand up. The downward whip spends that stored angle as the mouse travels.
    float UpdateOverhead(float high, ref bool descending, bool held, float elevation, float delta)
    {
        if (!held) { descending = false; return 0f; }
        // A single uneven frame while re-centering shouldn't release a held wrist.
        if (high > 0f && delta < 0f && _aimRate.y < -unwindSpeed) descending = true;
        if (descending)
        {
            if (high > 0f) high = Mathf.Max(0f, high + Mathf.Min(0f, delta) * 2.6f);
            if (elevation < 20f && high <= 0f) descending = false;
        }
        else if (elevation > 30f)
        {
            high = Mathf.Max(high, Mathf.Lerp(48f, 84f, Mathf.InverseLerp(30f, 65f, elevation)));
        }
        return high;
    }

    // Aim determines which wrist leads, never the force applied to it.
    void TrackAim(float dt)
    {
        var cam = _pc.CameraRig;
        if (cam == null) return;
        Vector2 aim = GripAngles();
        Vector2 delta = aim - _lastAim;
        delta.x = Mathf.DeltaAngle(_lastAim.x, aim.x);
        _lastAim = aim;
        if (!LegacyGuardDrill)
        {
            delta = _handDelta;
            TrackSpin(delta, dt);
            // Winding rolls the arm out beside the shoulder. A straight throw exits immediately.
            float loop = straightTravel >= 10f || Time.time - lastSpinTurn > 0.15f ? 0f :
                Mathf.InverseLerp(65f, 175f, Mathf.Abs(spinDegrees));
            orbit = Mathf.MoveTowards(orbit, loop, dt * (loop > orbit ? 8f : 18f));
            _handDelta = Vector2.zero;
        }
        float response = LegacyGuardDrill ? 0.045f : 0.065f;
        _aimRate = Vector2.Lerp(_aimRate, delta / dt, 1f - Mathf.Exp(-dt / response));
        if (_cover) { _aimRate = Vector2.zero; return; }
        if (LegacyGuardDrill)
        {
            _rightHigh = UpdateOverhead(_rightHigh, ref _rightDescending, _rightFree, aim.y, delta.y);
            _leftHigh = UpdateOverhead(_leftHigh, ref _leftDescending, _leftFree, aim.y, delta.y);
            float yaw = delta.x * Mathf.Cos(aim.y * Mathf.Deg2Rad);
            _rightDraw = UpdateDraw(_rightDraw, ref _rightSlack, _rightFree, yaw, dt);
            _leftDraw = UpdateDraw(_leftDraw, ref _leftSlack, _leftFree, -yaw, dt);
        }
        float lateralThreshold = Mathf.Abs(_aimRate.y) * (LegacyGuardDrill ? 1f : 0.4f);
        if (BothUp && Mathf.Abs(_aimRate.x) > Mathf.Max(60f, lateralThreshold))
        {
            bool right = _aimRate.x < 0f;
            if (right != _right) SelectHand(right);
        }
    }

    static readonly Vector3 swingGrip = new Vector3(0.225f, -0.175f, 0.415f);

    // The same hand coordinates always choose the same resting point. Dragging
    // outward flexes the elbow, while dragging across the body opens it.
    Vector3 ManualGrip(Quaternion frame, float side)
    {
        float x = side * _handOffset.x / handRange.x;
        float y = _handOffset.y / handRange.y;
        Vector3 target = swingGrip;
        target.x += x * (x > 0f ? 0.265f : 0.59f);
        target.y += y * (y > 0f ? 0.415f : 0.36f);
        target.z -= Mathf.Max(0f, x) * 0.135f;

        // Only depth responds to momentum. The hand cannot cross the screen
        // unless the player actually moves it there. Slow placement stays put.
        if (!_input.GrabHeld && !Reeling && (side > 0f) == _right)
        {
            if (JumpPunchReady || Diving)
            {
                // The mouse drives extension and pitch, including partial and reversed swings.
                float drop = highPoint - _handOffset.y;
                float reach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 24f, drop));
                float cross = Mathf.Clamp(x, -1f, 1f);
                Vector3 loaded = new Vector3(0.49f, 0.06f, 0.065f);
                Vector3 strike = new Vector3(0.09f + 0.26f * cross, -0.33f + 0.46f * y, 0.94f);
                return Mirror(Vector3.Lerp(loaded, strike, reach), side);
            }
            // A hand pulled away from its own shoulder is being cocked.
            // A backhand that started across the chest still has room to swing.
            float lateral = side * Vector3.Dot(frame * Vector3.right, _fistRel);
            bool drawing = _aimRate.x * side > Mathf.Abs(_aimRate.y) && x > 0f && lateral > 0.20f;
            float speed = drawing ? 0f : Mathf.InverseLerp(55f, 210f, _aimRate.magnitude);
            float radial = target.x * target.x + target.y * target.y;
            float extension = Mathf.Clamp01(1.20f - 3.2f * radial);
            target.z += (Tuning?.extension ?? 0.53f) * speed * extension;
            if (_armed && LastHook == HookStyle.Jumping)
            {
                // Steer down to drive the wrist below its usual arc. No automatic strike.
                target.y -= 0.15f * Mathf.Clamp01(-_aimRate.y / 190f);
            }
            if (_armed && LastHook == HookStyle.Running) target.z += 0.085f * speed * extension;
            // Support the middle of the player's arc without advancing it in time.
            if (Tuning != null)
            {
                float cross = Mathf.Clamp01(-side * _aimRate.x / 190f);
                target.z += Tuning.assist * speed * extension * 0.11f;
                target.z += Tuning.rotation * cross * (1f - Mathf.Abs(x)) * 0.075f;
            }
        }
        if (orbit > 0f && (side > 0f) == _right)
        {
            // The tangent of the player's loop gives a radius even for off-centre circles.
            // Outward travel rolls back, upward travel lifts the entire arm overhead.
            Vector2 radius = new Vector2(spinHeading.y, -spinHeading.x).normalized * Mathf.Sign(spinDegrees);
            float back = radius.x * side;
            Vector3 wheel = new Vector3(0.43f + 0.10f * back,
                -0.225f + 0.89f * radius.y, 0.03f - 0.88f * back);
            target = Vector3.Lerp(target, wheel, orbit);
        }
        return Mirror(target, side);
    }

    Vector3 GripAnchor(Quaternion frame, float side)
    {
        if (_cover)
            return frame * new Vector3(side * 0.16f, _lastAim.y < -16f ? -0.245f : 0.015f, 0.44f);
        if (!LegacyGuardDrill)
        {
            bool raised = side > 0f ? _rightFree : _leftFree;
            if (!raised) return frame * Mirror(new Vector3(0.38f, -0.65f, 0.18f), side);
            return frame * ManualGrip(frame, side);
        }
        if (!BothUp && (side > 0f) != _right)
            return frame * new Vector3(side * 0.35f, -0.24f, 0.395f);
        float draw = side > 0f ? _rightDraw : _leftDraw;
        // Small corrections barely displace guard. Broad turns move the grip around
        // the shoulder instead of drawing a straight line through the eyes.
        float arc = draw * Mathf.Clamp01(Mathf.Abs(draw) / 58f);
        arc = Mathf.Clamp(arc * (draw > 0f ? 0.46f : 1.15f), -maxCrossBodyAngle, 25f);
        float high = side > 0f ? _rightHigh : _leftHigh;
        if (high > 0f) frame *= Quaternion.AngleAxis(-Mathf.Max(0f, high - _lastAim.y), Vector3.right);
        Vector3 grip = Mirror(fistHoldPoint, side);
        if (high <= 0f)
        {
            float load = ShoulderLoad(side > 0f);
            float travel = Mathf.Clamp01(-draw / 55f);
            // Pull the elbow back first. The wrist trails the moving shoulder and
            // extends as it crosses the chest, with no timed punch animation.
            if (!BothUp)
                grip = Vector3.Lerp(SideCover(side), grip, Mathf.Max(load, travel));
            else grip.y += 0.09f;
            grip.x += side * 0.08f * load;
            grip.z += freeHandExtension * 1.17f * travel;
        }
        grip.y += 0.15f * Mathf.Clamp01(Mathf.Abs(arc) / 65f);
        return frame * (Quaternion.AngleAxis(arc * side, Vector3.up) * grip);
    }

    // Only the moving anchor drives the hand. Keep velocity in world axes.
    void PullHand(ref Vector3 pos, ref Vector3 vel, Vector3 anchor, Vector3 forward, float dt)
    {
        float reach = fistMaxReach + freeHandExtension;
        float stiffness = LegacyGuardDrill ? handSpring : 285f;
        float drag = LegacyGuardDrill ? handDrag : 16f;
        float limit = maxHandAcceleration * (1f - 0.25f * _drunk.Drunk);
        int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 120f));
        float h = dt / steps;
        for (int i = 0; i < steps; i++)
        {
            Vector3 stretch = anchor - pos;
            // Light damping on a broad arc, firmer braking when the arm returns to rest.
            float settle = Mathf.Clamp01(1f - stretch.magnitude / 0.24f) * Mathf.Clamp01(1f - vel.magnitude / 2f);
            Vector3 accel = stretch * stiffness - vel * (drag + 4f * settle);
            vel += Vector3.ClampMagnitude(accel, limit) * h;
            pos += vel * h;
            // Stop the wrist from passing behind the eyes on a hard reversal.
            float depth = Vector3.Dot(pos, forward);
            if (depth < 0.18f)
            {
                pos += forward * (0.18f - depth);
                vel -= forward * Mathf.Min(0f, Vector3.Dot(vel, forward));
            }
            if (pos.sqrMagnitude > reach * reach)
            {
                Vector3 normal = pos.normalized;
                pos = normal * reach;
                vel -= normal * Mathf.Max(0f, Vector3.Dot(vel, normal));
            }
        }
    }

    void FistsUpdate()
    {
        float dt = _anim != null && _anim.HitStopped ? 0f : Time.deltaTime;
        UpdateAim();
        _pc.HoldFacing(_aimYaw, 0.25f);
        _pc.ActionSpeedMultiplier = fistsMoveSlow;
        if (dt <= 0f) return;

        Quaternion frame = Frame();
        TrackAim(dt);
        float side = _right ? 1f : -1f;
        if (LegacyGuardDrill || BothUp || orbit > 0f || _input.GrabHeld || Reeling ||
            (_net != null && _net.Grappling) || (!_pc.IsGrounded && !_pc.CanJumpPunch))
            cocked = false;
        else if (!_armed && _handOffset.x * side >= 12f && _handOffset.y >= 9f)
        {
            highPoint = cocked ? Mathf.Max(highPoint, _handOffset.y) : _handOffset.y;
            cocked = true;
        }
        else if (_handOffset.x * side < 2f || _handOffset.y < 0f)
        {
            if (!JumpPunchReady || _aimRate.y > -85f) cocked = false;
        }
        Vector3 anchor = GripAnchor(frame, side);
        Vector3 otherAnchor = GripAnchor(frame, -side);
        Vector3 otherPrev = _otherRel;
        if (LegacyGuardDrill)
        {
            PullHand(ref _fistRel, ref _fistVel, anchor, frame * Vector3.forward, dt);
            PullHand(ref _otherRel, ref _otherVel, otherAnchor, frame * Vector3.forward, dt);
        }
        else
        {
            SampleArm(_right, anchor, ref _fistRel, ref _fistVel);
            SampleArm(!_right, otherAnchor, ref _otherRel, ref _otherVel);
            if (_lastArmStep == Time.fixedTime) return;
            dt = Mathf.Clamp(Time.fixedTime - _lastArmStep, Time.fixedDeltaTime, 0.1f);
            _lastArmStep = Time.fixedTime;
        }

        if (!LegacyGuardDrill && (_input.GrabHeld || (_net != null && _net.Grappling)))
        {
            _armed = false;
            if (committedDive) FinishSweep();
            _fistPrev = _fistRel;
            _pc.ActionSpeedMultiplier = 0.42f;
            return;
        }
        Vector3 travel = _fistRel - _fistPrev;
        _fistPrev = _fistRel;
        float speed = LegacyGuardDrill ? travel.magnitude / dt : _fistVel.magnitude;
        _fistSpeed = Mathf.Lerp(_fistSpeed, speed, 1f - Mathf.Exp(-dt / 0.025f));

        // Recognise motion without launching a stroke. Vertical and diagonal sweeps
        // work with either hand. A purely outward horizontal turn is still a wind-up.
        bool vertical = Mathf.Abs(_aimRate.y) > Mathf.Max(12f, Mathf.Abs(_aimRate.x) * 0.55f);
        // Use tangential speed around the eyes so that the arm can arrive after
        // the mouse has stopped. The trailing turn signal rejects passive rebound.
        Vector3 tangent = Vector3.Cross(Vector3.up, _fistRel).normalized;
        float across = -side * Vector3.Dot(tangent, _fistVel);
        // Require a brisk turn to start a hook, but let a trailing wrist arrive after the turn.
        if (_aimRate.x * side < -110f) _lastInwardTurn = Time.time;
        bool deliberate = vertical
            ? _aimRate.y * _fistVel.y > 0f && !(Overhead && _aimRate.y > 0f)
            : across > 0.65f && _aimRate.x * side < -12f && Time.time - _lastInwardTurn < 0.14f;
        if (LegacyGuardDrill)
        {
            if (_armed && (speed < 0.8f || (!vertical && across < -0.4f))) _armed = false;
            if (!_cover && !_armed && deliberate && speed >= contactSpeed && !Reeling && Time.time >= _fistRecoverUntil)
                CaptureStance();
        }
        else
        {
            // Contact is a property of the moving mass, not a command to
            // launch it. Reversals and settling end the current contact window.
            Vector3 pull = frame * new Vector3(_aimRate.x, _aimRate.y, 0f);
            float along = Vector3.Dot(pull.normalized, _fistVel);
            bool drawBack = _aimRate.x * side > Mathf.Abs(_aimRate.y) && _handOffset.x * side > 0f;
            bool loading = !BothUp && _aimRate.y > 0f && _aimRate.x * side > 0f &&
                _handOffset.x * side > 0f && _handOffset.y > 0f;
            deliberate = !loading && orbit < 0.5f && !drawBack && _aimRate.magnitude > 85f && along > 0.85f;
            if (JumpPunchReady)
                deliberate = _aimRate.y < -85f && highPoint - _handOffset.y >= 7f && _fistVel.y < -0.35f;
            if (_armed && (along < 0.35f || _aimRate.magnitude < 24f || speed < 0.8f)) _armed = false;
            if (!_armed && deliberate && speed >= contactSpeed && RecoveryRemaining(_right) <= 0f &&
                !Reeling && Time.time >= _fistRecoverUntil)
                CaptureStance();
        }
        if (_armed && !LegacyGuardDrill && Time.time < fullUntil && straightTravel >= 21f &&
            speed >= contactSpeed && !committedSpin && !committedDive)
        {
            committedSpin = true;
            carryDirection = Vector3.ProjectOnPlane(AimDirection, Vector3.up).normalized;
        }
        if (!_armed) FinishSweep();
        else if (speed > 3.5f) _bigSwing = true;
        // Keep the opening through follow-through, including an immediate button swap.
        if (!_cover && (_armed || Overhead || ShoulderLoad(_right) > 0.18f || deliberate))
            _committedUntil = Time.time + 0.18f;
        if (_armed && LastHook == HookStyle.Quick && speed > 3.05f) LastHook = HookStyle.Planted;

        Vector3 local = Quaternion.Inverse(frame) * _fistRel;
        Vector3 localVel = Quaternion.Inverse(frame) * _fistVel;
        float turn = Mathf.Clamp(across / 3.4f + (fistHoldPoint.x - side * local.x) * 0.45f, -1f, 1f);
        float load = Mathf.Clamp01(speed / 4f);
        var stance = Profile;
        float bank = LastHook == HookStyle.Sidestep ? -Mathf.Sign(_lateral) * 10f : side * 4f;
        Vector3 pose = new Vector3(stance.pitch * load - Mathf.Clamp(localVel.y * 2f, -12f, 12f),
            -side * stance.twist * turn, bank * turn);
        float windup = Mathf.Clamp01((_right ? _rightDraw : _leftDraw) / 55f);
        Vector3 windPose = new Vector3(-3f, side * 24f, -side * 6f) * windup;
        if (Tuning != null)
        {
            float twist = Tuning.rotation * side * Mathf.Clamp(side * _handOffset.x / handRange.x, -1f, 1f) * 17f;
            pose.y += twist;
            windPose.y += twist;
        }
        if (JumpPunchReady) windPose = new Vector3(-12f, side * 32f, -side * 9f);
        HookPose = Vector3.Lerp(HookPose, Swinging ? pose : windPose, 1f - Mathf.Exp(-dt * 15f));
        FistTurn = Mathf.Lerp(FistTurn, turn, 1f - Mathf.Exp(-dt * 18f));

        if (Swinging && speed > 3.8f && !_whooshed)
        {
            _whooshed = true;
            CombatFX.Whoosh(FistWorld, speed > whooshSpeed);
        }
        if (!Swinging || Time.time < _fistRecoverUntil || Reeling) return;
        if (!LegacyGuardDrill && Vector3.Dot(travel, _fistVel) <= 0f) return;
        Vector3 eye = Origin();
        // Sweep the actual hand, including the top and bottom of the orbit. Do not
        // extrapolate an invisible second fist beyond the wrist.
        if (speed >= contactSpeed)
            Sweep(eye + _fistRel - travel, eye + _fistRel, travel, speed, fistsKnock, false, fistsRadius, true);
        if (LegacyGuardDrill && BothUp && _armed && (vertical || Mathf.Abs(_fistVel.y) > Mathf.Abs(across)))
        {
            Vector3 otherTravel = _otherRel - otherPrev;
            float otherSpeed = otherTravel.magnitude / dt;
            if (otherSpeed >= contactSpeed)
            {
                (_fistVel, _otherVel) = (_otherVel, _fistVel);
                Sweep(eye + otherPrev, eye + _otherRel, otherTravel, otherSpeed, fistsKnock, false, fistsRadius, true, true);
                (_fistVel, _otherVel) = (_otherVel, _fistVel);
            }
        }
    }

    /// <summary>One step of the fist's spring toward target (view-relative world vector from the eyes); the arm can't over-reach.</summary>
    void Spring(Vector3 target, float stiffness, float damping, float dt)
    {
        float k = stiffness * (1f - 0.25f * _drunk.Drunk), z = damping;
        int steps = Mathf.Max(1, Mathf.CeilToInt(dt * k / 0.2f));
        float h = dt / steps;
        for (int i = 0; i < steps; i++)
        {
            _fistVel += (k * k * (target - _fistRel) - 2f * z * k * _fistVel) * h;
            _fistRel += _fistVel * h;
            float m = _fistRel.magnitude;
            if (m > fistMaxReach)   // arm at full stretch: it swings round, it doesn't fly off
            {
                Vector3 n = _fistRel / m;
                _fistRel = n * fistMaxReach;
                float outward = Vector3.Dot(_fistVel, n);
                if (outward > 0f) _fistVel -= n * outward;
            }
        }
    }

    Vector3 ReachRel(Vector3 fistRel)
    {
        float m = fistRel.magnitude;
        return m > 1e-4f ? fistRel + fistRel / m * reachBeyondFist : Frame() * Vector3.forward * reachBeyondFist;
    }

    /// <summary>Moves the fist on its spring toward the swing path, then checks what its reach swept through.</summary>
    void StepFist(float dt)
    {
        Vector3 target = Frame() * PathPoint(_timer, out float turn);
        FistTurn = turn;
        Spring(target, fistStiffness, fistDamping, dt);

        Vector3 reach = ReachRel(_fistRel);
        // How hard it hits = how fast the fist itself is moving (relative to you; the camera whip counts), smoothed a touch.
        _fistSpeed = Mathf.Lerp(_fistSpeed, (_fistRel - _fistPrev).magnitude / dt, 1f - Mathf.Exp(-dt / 0.025f));
        _fistPrev = _fistRel;
        float speed = _fistSpeed;
        bool live = _timer >= WindEnd && _timer <= LiveEnd && !_connected;
        if (live)
        {
            _peakSpeed = Mathf.Max(_peakSpeed, speed);
            if (!_whooshed && speed > whooshSpeed) { _whooshed = true; CombatFX.Whoosh(Origin() + reach, _current.heavy); }
            if (speed >= minHitSpeed) Sweep(Origin() + _reachPrev, Origin() + reach, reach - _reachPrev, speed, _current.knock, _current.heavy, _current.radius * 0.7f, false);
        }
        _reachPrev = reach;

        // Swing over without connecting: a whiff (drunk = lurch).
        if (!_whiffChecked && _timer > LiveEnd)
        {
            _whiffChecked = true;
            if (_current.heavy && !_touched) _missUntil = Time.time + 0.30f;
            if (!_connected)
            {
                LastFistSpeed = _peakSpeed;
                LastMomentum = MovementMomentum(AimDirection) * SpeedPower(_peakSpeed);
                float d = _drunk.Drunk;
                if (d > 0.05f)
                    _drunk.ApplyImpulse(AimDirection * whiffLurch * d * (_current.heavy ? 1.6f : 1f) * Mathf.Lerp(1f, 1.6f, Mathf.InverseLerp(plainHitSpeed, plainHitSpeed * 2f, _peakSpeed)), false);   // your own momentum: never floors you
            }
        }
    }

    /// <summary>May this swing hit that (player / pedestrian / prop)? Swings: once each. Fists up: once per cooldown.</summary>
    bool Claim(Object key, bool fists)
    {
        if (!fists)
            return key is NetworkPlayer np ? _hitThisSwing.Add(np) : key is PedestrianBody pb ? _pedsThisSwing.Add(pb) : key is Rigidbody rb && _propsThisSwing.Add(rb);
        if (_fistCooldown.TryGetValue(key, out float until) && Time.time < until) return false;
        _fistCooldown[key] = Time.time + fistsTargetCooldown * (OpenStance ? 0.62f : 1f);
        return true;
    }

    float SpeedPower(float speed, float plain = -1f) => Mathf.Clamp(Mathf.Pow(speed / Mathf.Max(0.1f, plain > 0f ? plain : plainHitSpeed), speedPowerCurve), minSpeedPower, maxSpeedPower);

    /// <summary>Running along the punch / leaning into it.</summary>
    float MovementMomentum(Vector3 fwd)
    {
        Vector3 v = _pc.Velocity; v.y = 0f;
        if (_swingVel.sqrMagnitude > v.sqrMagnitude) v = _swingVel;
        float along = Mathf.Clamp01(Vector3.Dot(v, fwd) / Mathf.Max(0.1f, _pc.SprintSpeed));
        float leanAlong = Mathf.Clamp01(Vector3.Dot(_drunk.LeanWorld, fwd));
        return 1f + along * momentumSpeedBonus + leanAlong * momentumLeanBonus;
    }

    /// <summary>Everything the fist's reach swept through this frame (a capsule from where it was to where it is).</summary>
    void Sweep(Vector3 from, Vector3 to, Vector3 moved, float speed, float knock, bool heavyAttack, float radius, bool fists, bool otherHand = false)
    {
        var incoming = IncomingSide(moved, otherHand ? !FistRight : FistRight);
        if (fists && !LegacyGuardDrill)
        {
            Vector3 actual = Quaternion.Inverse(Frame()) * moved;
            if (Mathf.Abs(actual.y) > Mathf.Abs(actual.x))
                incoming = actual.y < 0f ? GuardDirection.High : GuardDirection.Low;
        }
        float d = _drunk.Drunk;
        Vector3 fwd = AimDirection;
        Vector3 flatMove = Vector3.ProjectOnPlane(moved, Vector3.up);
        flatMove = flatMove.sqrMagnitude > 1e-6f ? flatMove.normalized : fwd;
        float sideShare = swingSideways * Mathf.Clamp01(speed / (2f * plainHitSpeed));
        Vector3 push = (fwd + flatMove * sideShare).normalized;   // away from you, the way the fist was going
        float momentum;
        if (fists)
        {
            // A camera whip can turn away from the original run direction before impact.
            // Keep the committed step and cap spin speed separately from body momentum.
            float run = Mathf.Clamp01(_forwardAtStart / Mathf.Max(0.1f, _pc.SprintSpeed));
            float drive = 1f + run * momentumSpeedBonus + Mathf.Max(0f, Vector3.Dot(_drunk.LeanWorld, fwd)) * momentumLeanBonus;
            momentum = Profile.power * drive * SpeedPower(speed, fistsPlainSpeed);
            if (!LegacyGuardDrill) momentum *= 1f + 0.38f * SpinCharge;
        }
        else momentum = MovementMomentum(fwd) * SpeedPower(speed);
        float basePower = knock * (1f + d * drunkPowerBonus) * momentum;
        bool manual = fists && !LegacyGuardDrill;
        int ChainFor(Transform target) => manual && Chain > 0 && _lastRight != FistRight && target == _lastTarget
            ? Mathf.Min(_chain + 1, 3) : 1;
        float PowerFor(Transform target) => basePower * (1f + 0.08f * (ChainFor(target) - 1));
        bool heavy = heavyAttack || (fists && basePower >= fistsHeavyPower);

        Transform firstHit = null;
        Vector3 firstPoint = to;
        bool blocked = false;
        int n = Physics.OverlapCapsuleNonAlloc(from, to, radius, _overlap, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = _overlap[i];
            if (c.transform.IsChildOf(transform)) continue;
            if (fists && !LegacyGuardDrill && Physics.Linecast(Origin(), c.bounds.ClosestPoint(to), out var barrier,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && barrier.collider != c &&
                barrier.rigidbody == null && PedestrianBody.From(barrier.collider) == null) continue;

            var victim = c.GetComponentInParent<NetworkPlayer>();
            if (victim != null)
            {
                if (victim == _net || !Claim(victim, fists)) continue;
                float power = PowerFor(victim.transform) * (1f + Random.Range(-1f, 1f) * drunkPowerVariance * d);
                LastHitPower = power;
                if (firstHit == null) { firstHit = victim.transform; firstPoint = c.ClosestPoint(to); }
                var victimAnim = victim.GetComponent<DrunkCharacterAnimator>();
                if (victimAnim != null) victimAnim.HitStop(heavy ? hitStopHeavy : hitStopLight);   // their copy here
                Vector3 dir = victim.transform.position - transform.position;
                dir.y = 0f;
                dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : fwd;
                victim.ReceiveHitRpc((dir + push).normalized * power, heavy, incoming);
                blocked = true;
                continue;
            }

            // A pedestrian: the host decides how they react.
            var ped = PedestrianBody.From(c);
            if (ped != null)
            {
                if (!Claim(ped, fists)) continue;
                float power = PowerFor(ped.transform) * (1f + Random.Range(-1f, 1f) * drunkPowerVariance * d);
                LastHitPower = power;
                if (firstHit == null) { firstHit = ped.transform; firstPoint = c.ClosestPoint(to); }
                Vector3 dir = ped.transform.position - transform.position;
                dir.y = 0f;
                dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : fwd;
                PedestrianNet.ReportHit(ped.Id, (dir + push).normalized * power, PedHitKind.Punch, incoming);
                blocked = true;
                continue;
            }

            // Loose physics props get knocked the way the fist was going (local only for now; once per prop per swing).
            if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic && Claim(c.attachedRigidbody, fists))
            {
                c.attachedRigidbody.AddForceAtPosition((moved.normalized * 0.6f + push * 0.4f).normalized * PowerFor(c.attachedRigidbody.transform) * 0.8f, c.ClosestPoint(to), ForceMode.Impulse);
                if (firstHit == null) { firstHit = c.attachedRigidbody.transform; firstPoint = c.ClosestPoint(to); }
            }
        }

        if (firstHit == null) return;
        committedDive = false;
        _touched = true;
        _bigSwing = false;
        if (fists)
        {
            if (LegacyGuardDrill) _fistRecoverUntil = Time.time + (OpenStance ? 0.12f : LastHook == HookStyle.Quick ? 0.15f : fistsRecover + 0.075f);
            _armed = false;
            if (!blocked) _fistVel *= 0.76f;
        }
        float contactPower = PowerFor(firstHit);
        if (manual)
        {
            ClearSpin();
            _chain = ChainFor(firstHit);
            _lastTarget = firstHit;
            _lastRight = FistRight;
            _chainUntil = Time.time + 0.85f;
            LastContact = LastHook;
        }
        else _chainUntil = 0;
        PracticeHit?.Invoke(firstHit.name, speed, contactPower);
        LastHitName = firstHit.name;
        LastFistSpeed = speed;
        LastMomentum = momentum;
        if (blocked)
        {
            // The fist stops in them and bounces off: no more hits this swing (fists up: for a moment).
            if (!fists) _connected = true;
            _fistVel = -_fistVel * 0.25f;
            if (fists) PedestrianNet.ReportCommotion(transform.position);
        }
        // Feel: a hard stop, a jolt and a thud when it connects.
        float pause = heavy ? hitStopHeavy : hitStopLight;
        if (fists) pause *= LastHook == HookStyle.Quick ? 0.7f : 1.18f;
        if (_anim != null) _anim.HitStop(pause);
        float strength = Mathf.InverseLerp(2f, 12f, LastHitPower > 0f ? LastHitPower : basePower);
        CombatFX.Hit(firstHit, firstPoint, strength, heavy);
        var cam = _pc.CameraRig;
        if (cam != null)
        {
            float side = Vector3.Dot(flatMove, cam.YawRotation * Vector3.right);
            cam.AddShake(Mathf.Lerp(0.04f, 0.18f, strength));
            cam.Kick(-side * Mathf.Lerp(0.5f, 3f, strength), Mathf.Lerp(0.5f, 2f, strength));   // the swing jars to a stop
        }
    }

    /// <summary>Called on the victim's owner when someone lands a hit on them. blockable: false for cars and the like;
    /// attacker (if known) hears about a block / parry.</summary>
    public void TakeHit(Vector3 impulse, bool heavy, bool blockable = true, NetworkPlayer attacker = null, GuardDirection incoming = GuardDirection.None)
    {
        LastBlock = BlockResult.None;
        if (_pc.IsFallen) { _drunk.ApplyImpulse(impulse * 0.3f); LastTakenImpulse = impulse.magnitude * 0.3f; return; }
        if (blockable && Covers(incoming) && TryBlock(ref impulse, heavy, attacker)) return;
        if (_drunk.IsStaggering) impulse *= staggerDodge;   // already lurching: rolls with it
        LastTakenImpulse = impulse.magnitude;
        if (!LegacyGuardDrill) LowerFists();
        Cancel();
        // Feel (owner = the victim's own screen): head snaps away from the hit.
        var cam = _pc.CameraRig;
        if (cam != null)
        {
            float s = Mathf.Clamp01(impulse.magnitude / 9f);
            Vector3 dir = impulse.sqrMagnitude > 1e-4f ? impulse.normalized : -transform.forward;
            float side = Vector3.Dot(dir, cam.YawRotation * Vector3.right);
            cam.AddShake(Mathf.Lerp(0.06f, 0.3f, s));
            cam.Kick(side * Mathf.Lerp(3f, 9f, s), -Mathf.Lerp(1.5f, 5f, s));
        }
        if (_anim != null) _anim.HitStop(heavy ? hitStopHeavy : hitStopLight);
        _drunk.ApplyImpulse(impulse);
        if (impulse.magnitude >= knockDownForce) { _drunk.ForceFall(impulse, true); return; }   // flattened: ragdoll
        if (_anim != null) _anim.PlayAction(heavy ? CharacterAction.HitHeavy : CharacterAction.HitLight);
    }

    /// <summary>Fists up and the hit comes from the front: parry (fresh guard), block (costs guard) or guard break
    /// (returns false with the hit untouched, so it lands in full). True = handled here.</summary>
    public bool BlockShove(Vector3 impulse, GuardDirection incoming)
    {
        LastBlock = BlockResult.None;
        return Covers(incoming) && TryBlock(ref impulse, false, null);
    }

    void GuardImpact(Vector3 kick, float strength)
    {
        _fistVel += kick;
        CombatFX.Hit(transform, FistWorld, strength, false);
    }

    bool TryBlock(ref Vector3 impulse, bool heavy, NetworkPlayer attacker)
    {
        if (!Guarding || impulse.sqrMagnitude < 1e-4f) return false;
        Vector3 from = -impulse; from.y = 0f;   // the hit pushes you away from where it came from
        if (from.sqrMagnitude < 1e-4f || Vector3.Angle(from, AimDirection) > blockAngle) return false;   // from the side / behind

        float power = impulse.magnitude;
        Vector3 dir = impulse / power;
        bool canAnswer = attacker != null && attacker != _net && attacker.IsSpawned
                         && (attacker.transform.position - transform.position).sqrMagnitude <= parryRange * parryRange;
        Vector3 toAttacker = canAnswer ? Vector3.ProjectOnPlane(attacker.transform.position - transform.position, Vector3.up).normalized : -dir;
        var cam = _pc.CameraRig;
        float camSide = cam != null ? Vector3.Dot(dir, cam.YawRotation * Vector3.right) : 0f;

        if (Time.time - _fistsUpAt <= parryWindow)
        {
            // Parry: fists came up right into it. Nothing gets through, their swing is knocked away.
            LastBlock = BlockResult.Parried;
            LastTakenImpulse = 0f;
            GuardImpact(Frame() * new Vector3(_right ? -1.2f : 1.2f, 0.8f, 0.6f), 0.5f);
            if (_anim != null) _anim.HitStop(hitStopHeavy);
            if (cam != null) { cam.AddShake(0.08f); cam.Kick(camSide * 1.5f, 1f); }
            if (canAnswer) attacker.BlockedRpc(true, toAttacker);
            return true;
        }

        _guardDelayUntil = Time.time + guardRegenDelay;
        float cost = (heavy ? blockCostHeavy : blockCost) * Mathf.Clamp(power / 5f, 0.5f, 2f);
        if (cost > _guard + 1e-3f)
        {
            // Guard broken: fists knocked down, the hit lands in full (the caller carries on).
            _guard = 0f;
            _guardBrokenUntil = Time.time + guardBreakTime;
            LowerFists();
            LastBlock = BlockResult.GuardBroken;
            return false;
        }

        _guard -= cost;
        impulse *= heavy ? blockTakeHeavy : blockTake;
        LastBlock = BlockResult.Blocked;
        LastTakenImpulse = impulse.magnitude;
        _drunk.ApplyImpulse(impulse, fromImpact: false);   // pushed back, but a block never floors you
        if (_anim != null) _anim.HitStop(hitStopLight);
        float s = Mathf.Clamp01(power / 9f);
        GuardImpact(dir * Mathf.Min(power, 10f) * 0.35f, Mathf.Lerp(0.15f, 0.45f, s));
        if (cam != null) { cam.AddShake(Mathf.Lerp(0.03f, 0.12f, s)); cam.Kick(camSide * Mathf.Lerp(1f, 3f, s), -Mathf.Lerp(0.5f, 1.5f, s)); }
        if (canAnswer) attacker.BlockedRpc(false, toAttacker);
        return true;
    }

    /// <summary>On the attacker's owner: the victim blocked (your fist bounces off) or parried you (you reel, no attacks for a moment).
    /// push = from the victim toward you.</summary>
    public void OnBlocked(bool parry, Vector3 push)
    {
        ResetFlick();
        _fistVel = -_fistVel * 0.3f + push * (parry ? 3f : 1.2f);
        var cam = _pc.CameraRig;
        float side = cam != null ? Vector3.Dot(push, cam.YawRotation * Vector3.right) : 0f;
        if (!parry)
        {
            _fistRecoverUntil = Mathf.Max(_fistRecoverUntil, Time.time + fistsRecover);
            if (cam != null) cam.Kick(side * 1f, 0.5f);
            return;
        }
        if (!LegacyGuardDrill) LowerFists();
        Cancel();
        _stunUntil = Time.time + parryLockout;
        _fistRecoverUntil = Mathf.Max(_fistRecoverUntil, _stunUntil);
        _drunk.ApplyImpulse(push * parryRecoil, fromImpact: false);   // reels you back, never floors you
        if (_anim != null) _anim.PlayAction(CharacterAction.HitLight);
        if (cam != null) { cam.AddShake(0.1f); cam.Kick(side * 4f, 2f); }
    }

    void OnDrawGizmosSelected()
    {
        if (!Application.isPlaying || _current == null) return;
        Gizmos.color = _current.heavy ? new Color(1f, 0.3f, 0.2f, 0.8f) : new Color(1f, 0.9f, 0.2f, 0.8f);
        Gizmos.DrawWireSphere(FistWorld, 0.08f);
        Gizmos.DrawLine(Origin(), Origin() + ReachRel(_fistRel));
    }
}
