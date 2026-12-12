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
[RequireComponent(typeof(PlayerController))]
public class DrunkCharacterAnimator : MonoBehaviour
{
    [SerializeField] private Animator animator;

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
    [Tooltip("Whole-body tilt (deg) from the feet at full balance lean.")]
    [SerializeField] private float bodyLean = 14f;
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
    private DrunkPhysics _drunk;
    private Rigidbody _rb;
    private Transform _model;
    private Transform _spine, _chest, _upperChest, _neck, _head, _lArm, _rArm;

    private static readonly int SpeedId = Animator.StringToHash("Speed");
    private static readonly int DrunkId = Animator.StringToHash("Drunk");
    private static readonly int AnimSpeedId = Animator.StringToHash("AnimSpeed");

    private bool _wasFallen, _wasGettingUp;
    private float _layerWeight = 1f;
    private Vector2 _lean;
    private Vector3 _headPoint, _headVel;
    private float _armOut;
    private float _tempoSpeed, _tempoVel, _forwardSpeed;

    void Awake()
    {
        _pc = GetComponent<PlayerController>();
        _drunk = GetComponent<DrunkPhysics>();
        _rb = GetComponent<Rigidbody>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator == null) { Debug.LogWarning("DrunkCharacterAnimator: no Animator found.", this); enabled = false; return; }

        animator.applyRootMotion = false;
        _model = animator.transform;
        _spine      = animator.GetBoneTransform(HumanBodyBones.Spine);
        _chest      = animator.GetBoneTransform(HumanBodyBones.Chest);
        _upperChest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
        _neck       = animator.GetBoneTransform(HumanBodyBones.Neck);
        _head       = animator.GetBoneTransform(HumanBodyBones.Head);
        _lArm       = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        _rArm       = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);

        // The old procedural bean body is replaced by this character.
        var bean = GetComponent<DrunkBodyAnimator>();
        if (bean != null) bean.enabled = false;
        Transform beanRoot = transform.Find("DrunkBody");
        if (beanRoot != null) beanRoot.gameObject.SetActive(false);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        float d = _drunk.Drunk;
        bool fallen = _pc.IsFallen;
        bool gettingUp = _pc.IsGettingUp;

        // Stride tempo follows the steady *intended* pace (input + walk/sprint), smoothed, not the
        // rigidbody speed: lean and drift surges would otherwise make the steps pulse faster/slower.
        // Sideways stumbling reads through the procedural lean instead.
        float intended = fallen ? 0f : _pc.IntendedSpeed;
        // ...but don't moonwalk into a wall: if real forward progress falls well below the intended
        // pace (blocked, shoved backward), let the tempo come down with it. Normal lean wobble
        // stays above the cutoff and doesn't touch the rhythm.
        float forward = Mathf.Max(0f, Vector3.Dot(_rb.linearVelocity, transform.forward));
        _forwardSpeed = Mathf.Lerp(_forwardSpeed, forward, 1f - Mathf.Exp(-8f * dt));
        intended = Mathf.Min(intended, _forwardSpeed / blockedProgressFraction);
        _tempoSpeed = Mathf.SmoothDamp(_tempoSpeed, intended, ref _tempoVel, tempoSmoothTime, Mathf.Infinity, dt);

        // How much of the drunk walk clip to blend in (0 = always the normal walk; the procedural
        // layer below still makes it look drunk).
        float clipDrunk = useDrunkWalkClip ? d : 0f;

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
            float weight = clipDrunk * walkWeight * paceCurveStrength;
            pace = Mathf.Lerp(1f, drunkPaceCurve.Evaluate(phase), weight);
        }
        _pc.StridePaceMultiplier = pace;

        // Falls / get-up are driven directly (no transition spaghetti in the controller).
        if (fallen && !_wasFallen)
        {
            string state = fallStates[Random.Range(0, fallStates.Length)];
            animator.CrossFadeInFixedTime(state, 0.12f);
        }
        if (gettingUp && !_wasGettingUp)
        {
            // GetUp state has negative speed: start at the end and play backwards.
            animator.CrossFade(getUpState, 0.2f, 0, 1f);
        }
        if (!fallen && _wasFallen)
        {
            animator.CrossFadeInFixedTime("Locomotion", 0.25f);
        }
        _wasFallen = fallen;
        _wasGettingUp = gettingUp;

        _layerWeight = Mathf.MoveTowards(_layerWeight, fallen ? 0f : 1f, dt * 4f);
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        float d = _drunk.Drunk;
        float w = _layerWeight;

        Vector3 up = transform.up, right = transform.right, fwd = transform.forward;
        Vector3 leanLocal = transform.InverseTransformDirection(_drunk.LeanWorld);
        _lean = Vector2.Lerp(_lean, new Vector2(leanLocal.z, leanLocal.x), 1f - Mathf.Exp(-12f * dt));
        float rock = Mathf.Sin(_drunk.SwayPhase) * drunkRock * d;

        // ── Whole body tilts from the feet ──
        _model.localRotation = Quaternion.Euler(_lean.x * bodyLean * w, 0f, -_lean.y * bodyLean * w);

        if (w <= 0.001f) { _headPoint = _head != null ? _head.position + up * 0.3f : Vector3.zero; return; }

        // ── Spine: extra lean + drunk rock, split across the spine chain ──
        Transform[] chain = { _spine, _chest, _upperChest };
        int count = 0;
        foreach (var b in chain) if (b != null) count++;
        if (count > 0)
        {
            float pitch = _lean.x * spineLean * w / count;
            float roll  = (-_lean.y * spineLean - rock) * w / count;
            foreach (var b in chain)
            {
                if (b == null) continue;
                b.rotation = Quaternion.AngleAxis(pitch, right) * Quaternion.AngleAxis(roll, fwd) * b.rotation;
            }
        }

        // ── Head loll: a virtual point springs toward "above the neck"; the head turns toward it ──
        if (_head != null && _neck != null)
        {
            float hk = Mathf.Lerp(soberHeadStiffness, wastedHeadStiffness, d);
            float hw = Mathf.Sqrt(hk);
            float hz = Mathf.Lerp(0.8f, wastedHeadDamping, d);
            Vector3 target = _head.position + _head.up * 0.3f;
            for (float r = dt; r > 0f; r -= 1f / 240f)
            {
                float h = Mathf.Min(r, 1f / 240f);
                _headVel += (hk * (target - _headPoint) - 2f * hz * hw * _headVel) * h;
                _headPoint += _headVel * h;
            }
            _headPoint = target + Vector3.ClampMagnitude(_headPoint - target, 0.25f);

            Quaternion loll = Quaternion.FromToRotation(_head.up, (_headPoint - _head.position).normalized);
            loll = Quaternion.RotateTowards(Quaternion.identity, loll, maxHeadLoll);
            Quaternion droop = Quaternion.AngleAxis(headDroop * d + Mathf.Sin(_drunk.SwayPhase + 0.7f) * 6f * d, right);
            _head.rotation = Quaternion.Slerp(Quaternion.identity, loll * droop, w) * _head.rotation;
        }

        // ── Arms reach out for balance, flail when staggering ──
        float target01 = _drunk.LeanAmount * balanceArms + (_drunk.IsStaggering ? staggerArmFlail : 0f);
        _armOut = Mathf.Lerp(_armOut, target01, 1f - Mathf.Exp(-10f * dt));
        float flail = _drunk.IsStaggering ? Mathf.Sin(Time.time * 14f) * 25f : 0f;
        if (_lArm != null)
            _lArm.rotation = Quaternion.AngleAxis(-(_armOut + flail) * w, fwd) * _lArm.rotation;
        if (_rArm != null)
            _rArm.rotation = Quaternion.AngleAxis((_armOut - flail) * w, fwd) * _rArm.rotation;
    }
}
