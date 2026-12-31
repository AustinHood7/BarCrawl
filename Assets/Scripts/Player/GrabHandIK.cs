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
    PlayerCombat _combat;
    DrunkCharacterAnimator _drunkAnim;
    GrabbableProp _prop;
    Arm _right, _left;
    float _w, _wLeft;
    bool _fist, _fistRight;
    Vector3? _tow;   // the wrist or ankle of a friend being dragged
    BoxingHands _hands;
    float _grip, _leftCurl, _rightCurl;
    internal FirstPersonBody ViewArms { get; set; }
    /// <summary>The arm is reaching for a held fist (not a prop).</summary>
    public bool FistMode => _fist;

    void Awake()
    {
        _anim = GetComponent<Animator>();
        _net = GetComponentInParent<NetworkPlayer>();
        _combat = GetComponentInParent<PlayerCombat>();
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
        _tow = _prop == null && _net != null ? _net.DragPoint : null;
        _fist = _prop == null && !_tow.HasValue && _net != null && _net.IsSpawned && _net.FistUp;
        _fistRight = _fist && _net.FistRightHand;
        float fistBlend = blendSpeed * 2.5f;   // fists snap up
        _w = Mathf.MoveTowards(_w, Equipped || PointAt.HasValue || _prop != null || _tow.HasValue || (_fist && (_fistRight || _net.BothFistsUp)) ? 1f : 0f, (_fist ? fistBlend : blendSpeed) * Time.deltaTime);
        _wLeft = Mathf.MoveTowards(_wLeft, (_prop != null && _prop.Mass >= twoHandedMass) || _tow.HasValue || (_fist && (!_fistRight || _net.BothFistsUp)) ? 1f : 0f, (_fist ? fistBlend : blendSpeed) * Time.deltaTime);
        if (Equipped) _wLeft = WeaponModel.Window(_net.ReloadProgress(_net.Gear),0,.19f,.82f,1);
        if (_drunkAnim != null) _drunkAnim.ArmsBusy = (!PointAt.HasValue && _w > 0.01f) || _wLeft > 0.01f;
    }

    bool Equipped => _net && _net.Armed && !_net.Controller.IsFallen && !PointAt.HasValue;
    Vector3? PointAt => _net && _net.IsOwner && _net.Controller && _prop == null && !_fist && !_tow.HasValue
        ? _net.Controller.OrderPointingAt : _net && _prop == null && !_fist && !_tow.HasValue ? _net.PlungerAim : null;

    Vector3 RightGrip => Equipped ? _net.WeaponPose(_net.Gear).position : PointAt is Vector3 point && _right != null
        ? _right.upper.position + (point - _right.upper.position).normalized * ((_right.upperLen + _right.lowerLen) * .89f)
        : _tow ?? (_fist ? (_fistRight ? _net.FistWorld : _net.OffHandGuard) : _prop.transform.TransformPoint(_prop.GrabLocal));
    bool HasTarget => Equipped || _prop != null || _tow.HasValue || _fist || PointAt.HasValue;

    Vector3 LeftGrip
    {
        get
        {
            if (Equipped) return WeaponModel.SupportGrip(_net.WeaponPose(_net.Gear),_net.ReloadProgress(_net.Gear)).position;
            if (_tow is Vector3 limb) return limb + Vector3.up * 0.05f - transform.right * 0.09f;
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
        if (_wLeft > 0f && !PointAt.HasValue)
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
            _grip = Mathf.MoveTowards(_grip, Equipped || _fist ? 1f : guard, dt * (_fist ? 16f : 8f));
        bool close = _fist && (!_net.IsOwner || (_combat != null && !_combat.Guarding));
        bool gripping = _fist && _net.Grappling;
        _leftCurl = Mathf.MoveTowards(_leftCurl, gripping && !_net.GripRight ? -1f : close && (!_fistRight || _net.BothFistsUp) ? 1f : 0f, dt * 16f);
        if (Equipped) _leftCurl = .2f*WeaponModel.Window(_net.ReloadProgress(_net.Gear),.11f,.22f,.79f,.9f);
        _rightCurl = Mathf.MoveTowards(_rightCurl, gripping && _net.GripRight ? -1f : Equipped || close && (_fistRight || _net.BothFistsUp) ? 1f : 0f, dt * 16f);
        if (!PointAt.HasValue && _grip > 0f) _hands?.Apply(_grip, _leftCurl, _rightCurl);
        if (_fist && _net.IsOwner && _combat != null && _combat.PhysicalFists)
        {
            if (_fistRight || _net.BothFistsUp) AimElbow(_right, true, _w);
            if (!_fistRight || _net.BothFistsUp) AimElbow(_left, false, _wLeft);
        }
        if (_right != null) Reach(_right, Equipped || PointAt.HasValue || _prop != null || _tow.HasValue || (_fist && (_fistRight || _net.BothFistsUp)) ? RightGrip : (Vector3?)null, _w, dt, !_fist);
        if (_right != null && PointAt is Vector3 target) _hands?.PointRight(_right.hand,target);
        if (_left != null) Reach(_left, ((_prop != null || _tow.HasValue || Equipped) && _wLeft > 0f) || (_fist && (!_fistRight || _net.BothFistsUp)) ? LeftGrip : (Vector3?)null, _wLeft, dt, !_fist);
        if (Equipped && _net.Gear.ReloadUntil != 0)
        {
            var gear = _net.Gear;
            float t = _net.ReloadProgress(gear);
            Pose gun = _net.WeaponPose(gear);
            AlignGrip(_left,WeaponModel.SupportGrip(gun,t),_wLeft,false);
            AlignGrip(_right,new Pose(gun.position,gun.rotation*Quaternion.Euler(14,0,0)),_wLeft,true);
        }
    }

    // Correct the wrist after the animator's IK pass. The magazine moves fast enough
    // that the normal spring lag for carried props would leave the hand behind.
    void AlignGrip(Arm arm,Pose target,float weight,bool right)
    {
        if (arm == null || weight <= 0) return;
        Vector3 shoulder = arm.upper.position;
        Vector3 reach = target.position-shoulder;
        Vector3 dir = reach.normalized;
        float a = Vector3.Distance(shoulder,arm.lower.position);
        float b = Vector3.Distance(arm.lower.position,arm.hand.position);
        float distance = Mathf.Clamp(reach.magnitude,Mathf.Abs(a-b)+.001f,a+b);
        float along = (a*a-b*b+distance*distance)/(2*distance);
        Vector3 bend = Vector3.ProjectOnPlane(Vector3.down+transform.right*(right ? .55f : -.55f),dir).normalized;
        Vector3 elbow = dir*along + bend*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
        arm.upper.rotation = Quaternion.Slerp(Quaternion.identity,
            Quaternion.FromToRotation(arm.lower.position-shoulder,elbow),weight)*arm.upper.rotation;
        arm.lower.rotation = Quaternion.Slerp(Quaternion.identity,
            Quaternion.FromToRotation(arm.hand.position-arm.lower.position,target.position-arm.lower.position),weight)*arm.lower.rotation;

        Transform index = _anim.GetBoneTransform(right ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
        Transform little = _anim.GetBoneTransform(right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
        if (!index || !little) return;
        Quaternion palm = Quaternion.LookRotation((index.position+little.position)*.5f-arm.hand.position,index.position-little.position);
        arm.hand.rotation = Quaternion.Slerp(Quaternion.identity,target.rotation*Quaternion.Inverse(palm),weight)*arm.hand.rotation;
    }

    void AimElbow(Arm a, bool right, float weight)
    {
        if (a == null || weight <= 0f) return;
        Quaternion turn = Quaternion.FromToRotation(a.lower.position - a.upper.position,
            _combat.ElbowWorld(right) - a.upper.position);
        a.upper.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * a.upper.rotation;
        Vector3 grip = right ? RightGrip : LeftGrip;
        a.lower.rotation = Quaternion.FromToRotation(a.hand.position - a.lower.position, grip - a.lower.position) * a.lower.rotation;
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

        // First-person IK already moves the shoulders to reach the target. Inheriting
        // non-uniform stretch here would shear the wrist as the elbow rotates.
        if (_fist && ViewArms != null && ViewArms.Active)
        {
            a.upper.localScale = a.upperScale;
            a.hand.localScale = a.handScale;
            a.stretch = 1f;
            a.stretchVel = 0f;
            return;
        }
        // Substep the elastic prop response so a long frame cannot amplify it.
        float k = stretchResponse;
        for (float remaining = dt; remaining > 0f; remaining -= 1f / 120f)
        {
            float step = Mathf.Min(remaining, 1f / 120f);
            a.stretchVel += ((wantStretch - a.stretch) * k * k - a.stretchVel * 1.2f * k) * step;
            a.stretch = Mathf.Clamp(a.stretch + a.stretchVel * step, 1f, canStretch ? maxStretch : 1.15f);
        }
        if (a.stretch <= 1.001f && wantStretch <= 1f) { a.stretch = 1f; a.stretchVel = 0f; }

        float st = a.stretch;
        float thin = Mathf.Lerp(1f, 1f / Mathf.Sqrt(st), thinning);
        a.upper.localScale = Vector3.Scale(a.upperScale, Vector3.Scale(Vector3.one * thin, Vector3.one - a.upperAxis) + a.upperAxis * st);
        // The hand inherits the stretch: undo it so the hand stays hand-sized.
        Vector3 inv = Vector3.Scale(Vector3.one / thin, Vector3.one - a.handAxis) + a.handAxis / st;
        a.hand.localScale = st > 1.001f ? Vector3.Scale(a.handScale, inv) : a.handScale;
    }
}
