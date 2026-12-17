using UnityEngine;

/// <summary>
/// Rubber arms for holding props (on <c>Character</c>, auto-added by DrunkCharacterAnimator). Runs on every
/// machine: the holder comes from <see cref="GrabbableProp.HolderId"/> and the grip from
/// <see cref="GrabbableProp.GrabLocal"/>, both synced.
///
///   1. OnAnimatorIK reaches the hand toward the grip (bends the elbow naturally when it's close).
///   2. LateUpdate, after every other layer (the procedural drunk lean moves the shoulders): aims the arm
///      at the grip and, if it's out of reach, straightens and STRETCHES the arm along its length, a long
///      wobbly noodle arm, so you can hold things well out in front of you. Heavy props get both arms.
/// Bone scale is reset every frame it isn't needed (humanoid animation never writes scale).
/// While an arm is busy the procedural balance arms stand down (<see cref="DrunkCharacterAnimator.ArmsBusy"/>).
/// Also the fist: while a player's fist is up or swinging (<see cref="NetworkPlayer.FistUp"/>, synced), that arm reaches
/// to <see cref="NetworkPlayer.FistWorld"/> on every machine (no stretch beyond a little give). In first person,
/// FirstPersonBody then re-poses the local arms for the eyes.
/// </summary>
[RequireComponent(typeof(Animator))]
[DefaultExecutionOrder(100)]   // after DrunkCharacterAnimator's LateUpdate
public class GrabHandIK : MonoBehaviour
{
    [SerializeField] private float blendSpeed = 8f;
    [SerializeField] private float twoHandedMass = 3.5f;
    [Tooltip("Longest the arms stretch (× their normal length).")]
    [SerializeField] private float maxStretch = 3.2f;
    [Tooltip("Arms thin out as they stretch (0 = keep their thickness).")]
    [SerializeField, Range(0f, 1f)] private float thinning = 0.45f;
    [Tooltip("Springy lag on the stretch (higher = snappier).")]
    [SerializeField] private float stretchResponse = 18f;

    class Arm
    {
        public Transform upper, lower, hand;
        public float upperLen, lowerLen;
        public Vector3 upperAxis, handAxis;   // bone-local axis along the arm
        public Vector3 upperScale, handScale; // bind scales (restored / multiplied)
        public float stretch = 1f, stretchVel;
    }

    Animator _anim;
    NetworkPlayer _net;
    DrunkCharacterAnimator _drunkAnim;
    GrabbableProp _prop;
    Arm _right, _left;
    float _w, _wLeft;
    bool _fist, _fistRight;
    BoxingHands _hands;
    float _grip;
    internal FirstPersonBody ViewArms { get; set; }
    /// <summary>The arm is reaching for a held fist (not a prop).</summary>
    public bool FistMode => _fist;

    void Awake()
    {
        _anim = GetComponent<Animator>();
        _net = GetComponentInParent<NetworkPlayer>();
        _drunkAnim = GetComponentInParent<DrunkCharacterAnimator>();
        if (_anim.isHuman)
        {
            _hands = new BoxingHands(_anim);
            _right = MakeArm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            _left = MakeArm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
        }
    }

    Arm MakeArm(HumanBodyBones u, HumanBodyBones l, HumanBodyBones h)
    {
        var a = new Arm { upper = _anim.GetBoneTransform(u), lower = _anim.GetBoneTransform(l), hand = _anim.GetBoneTransform(h) };
        if (a.upper == null || a.lower == null || a.hand == null) return null;
        a.upperLen = Vector3.Distance(a.upper.position, a.lower.position);
        a.lowerLen = Vector3.Distance(a.lower.position, a.hand.position);
        a.upperAxis = Axis(a.upper.InverseTransformDirection(a.lower.position - a.upper.position));
        a.handAxis = Axis(a.hand.InverseTransformDirection(a.hand.position - a.lower.position));
        a.upperScale = a.upper.localScale;
        a.handScale = a.hand.localScale;
        return a;
    }

    static Vector3 Axis(Vector3 v)
    {
        Vector3 a = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        return a.x >= a.y && a.x >= a.z ? Vector3.right : a.y >= a.z ? Vector3.up : Vector3.forward;
    }

    void Update()
    {
        _prop = null;
        if (_net != null && _net.IsSpawned)
            foreach (var p in GrabbableProp.All)
                if (p != null && p.IsHeld && p.HolderId == _net.OwnerClientId && !p.Broken) { _prop = p; break; }
        _fist = _prop == null && _net != null && _net.IsSpawned && _net.FistUp;
        _fistRight = _fist && _net.FistRightHand;
        float fistBlend = blendSpeed * 2.5f;   // fists snap up
        _w = Mathf.MoveTowards(_w, _prop != null || (_fist && (_fistRight || _net.BothFistsUp)) ? 1f : 0f, (_fist ? fistBlend : blendSpeed) * Time.deltaTime);
        _wLeft = Mathf.MoveTowards(_wLeft, (_prop != null && _prop.Mass >= twoHandedMass) || (_fist && (!_fistRight || _net.BothFistsUp)) ? 1f : 0f, (_fist ? fistBlend : blendSpeed) * Time.deltaTime);
        if (_drunkAnim != null) _drunkAnim.ArmsBusy = _w > 0.01f || _wLeft > 0.01f;
    }

    Vector3 RightGrip => _fist ? (_fistRight ? _net.FistWorld : _net.OffHandGuard) : _prop.transform.TransformPoint(_prop.GrabLocal);
    bool HasTarget => _prop != null || _fist;

    Vector3 LeftGrip
    {
        get
        {
            if (_fist) return _fistRight ? _net.OffHandGuard : _net.FistWorld;
            Vector3 grip = RightGrip;
            Vector3 toCentre = _prop.Body.worldCenterOfMass - grip;
            return grip + Vector3.ClampMagnitude(toCentre, 0.25f) - transform.right * 0.12f;
        }
    }

    void OnAnimatorIK(int layer)
    {
        if (layer != 0 || !HasTarget) return;
        if (_w > 0f)
        {
            _anim.SetIKPositionWeight(AvatarIKGoal.RightHand, _w);
            _anim.SetIKPosition(AvatarIKGoal.RightHand, RightGrip);
        }
        if (_wLeft > 0f)
        {
            _anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, _wLeft);
            _anim.SetIKPosition(AvatarIKGoal.LeftHand, LeftGrip);
        }
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        // The local camera keeps both hands up briefly after a punch. Other views
        // follow the replicated fist flags. Props and physics always own their poses.
        float guard = ViewArms != null && ViewArms.Active ? ViewArms.Raised : 0f;
        if (_prop != null || !_anim.enabled || (_net != null && _net.Controller != null && _net.Controller.IsFallen))
            _grip = 0f;
        else
            _grip = Mathf.MoveTowards(_grip, _fist ? 1f : guard, dt * (_fist ? 16f : 8f));
        if (_grip > 0f)
        {
            float cover = _grip * 0.9f;
            _hands?.Apply(_fist && !_fistRight ? _grip : cover, _fist && _fistRight ? _grip : cover);
        }
        if (_right != null) Reach(_right, _prop != null || (_fist && (_fistRight || _net.BothFistsUp)) ? RightGrip : (Vector3?)null, _w, dt, !_fist);
        if (_left != null) Reach(_left, (_prop != null && _wLeft > 0f) || (_fist && (!_fistRight || _net.BothFistsUp)) ? LeftGrip : (Vector3?)null, _wLeft, dt, !_fist);
    }

    void Reach(Arm a, Vector3? target, float w, float dt, bool canStretch = true)
    {
        float wantStretch = 1f;
        if (target.HasValue && w > 0f)
        {
            Vector3 s = a.upper.position, t = target.Value;
            Vector3 toT = t - s;
            float dist = toT.magnitude;
            float len = a.upperLen + a.lowerLen;
            if (dist > 0.001f)
            {
                if (dist >= len * 0.97f)
                {
                    // Out of reach: straight arm pointing at it, stretched to fit.
                    a.upper.rotation = Quaternion.Slerp(a.upper.rotation, Quaternion.FromToRotation(a.lower.position - s, toT) * a.upper.rotation, w);
                    a.lower.rotation = Quaternion.Slerp(a.lower.rotation, Quaternion.FromToRotation(a.hand.position - a.lower.position, toT) * a.lower.rotation, w);
                    wantStretch = Mathf.Lerp(1f, Mathf.Min(dist / len, canStretch ? maxStretch : 1.15f), w);
                }
                else
                {
                    // In reach: keep the IK's elbow, just make sure the hand lands on the grip after the drunk lean.
                    a.upper.rotation = Quaternion.Slerp(a.upper.rotation, Quaternion.FromToRotation(a.hand.position - s, toT) * a.upper.rotation, w);
                }
            }
        }

        // Springy stretch (a little overshoot = rubbery).
        float k = stretchResponse;
        a.stretchVel += ((wantStretch - a.stretch) * k * k - a.stretchVel * 1.2f * k) * dt;
        a.stretch = Mathf.Max(1f, a.stretch + a.stretchVel * dt);
        if (a.stretch <= 1.001f && wantStretch <= 1f) { a.stretch = 1f; a.stretchVel = 0f; }

        float st = a.stretch;
        float thin = Mathf.Lerp(1f, 1f / Mathf.Sqrt(st), thinning);
        a.upper.localScale = Vector3.Scale(a.upperScale, Vector3.Scale(Vector3.one * thin, Vector3.one - a.upperAxis) + a.upperAxis * st);
        // The hand inherits the stretch: undo it so the hand stays hand-sized.
        Vector3 inv = Vector3.Scale(Vector3.one / thin, Vector3.one - a.handAxis) + a.handAxis / st;
        a.hand.localScale = st > 1.001f ? Vector3.Scale(a.handScale, inv) : a.handScale;
    }
}
