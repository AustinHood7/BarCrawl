using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A physics ragdoll on the humanoid character (on <c>Character</c>, auto-added by DrunkCharacterAnimator).
/// Built once from the bind pose: 11 bodies (hips, spine, head, upper/lower arms and legs) with
/// capsule/box/sphere colliders and CharacterJoints, kinematic and collider-less until needed.
///
/// When the player falls (<see cref="PlayerController.IsFallen"/>) the Animator stops, the hips are
/// detached from the player root (so the root can chase the body without dragging it) and the body
/// goes limp with the player's velocity plus a shove in the fall direction. When getting up starts,
/// the pose is captured, the skeleton re-attached, the Animator resumes (the get-up clip) and the
/// bones blend from the ragdoll pose into it.
///
/// Runs on every machine: owners from their own fall, remote copies from the synced fallen /
/// getting-up flags. The limp body itself is local (not synced); the player root follows the
/// owner's ragdoll hips, so everyone sees the body end up in about the same place.
///
/// Without a PlayerController (pedestrians) nothing happens by itself: the owner drives it with
/// <see cref="Limp"/> and <see cref="GetUp"/>. Pedestrians add it on their first knockdown.
/// </summary>
[DefaultExecutionOrder(-50)]   // before DrunkCharacterAnimator: re-enable the Animator before it cross-fades
public class CharacterRagdoll : MonoBehaviour
{
    [SerializeField] private float totalMass = 62f;
    [SerializeField] private float fallShove = 2.2f;
    [SerializeField] private float blendTime = 0.45f;
    [Tooltip("Seconds after going limp that the legs and spine stay nearly straight, so the body topples like a plank instead of buckling at the knees.")]
    [SerializeField] private float stiffTime = 0.4f;
    [Tooltip("Joint limit (degrees) on legs / spine / neck during the stiff phase.")]
    [SerializeField] private float stiffLimit = 6f;
    [Tooltip("Initial tipping rate (rad/s) of the whole body around the feet.")]
    [SerializeField] private float toppleSpeed = 1.5f;

    class Part
    {
        public HumanBodyBones bone;
        public Transform t;
        public Rigidbody rb;
        public Collider col;
    }

    readonly List<Part> _parts = new();
    class StiffJoint { public CharacterJoint j; public SoftJointLimit low, high, s1; }
    readonly List<StiffJoint> _stiff = new();
    Transform _lFoot, _rFoot;
    float _limpTime;
    bool _stiffOn;
    Animator _animator;
    PlayerController _pc;
    Transform _hips, _hipsParent, _head;
    Vector3 _hipsLocalPos; Quaternion _hipsLocalRot;
    Transform[] _bones;                  // every transform under the hips (for capture / blend)
    Vector3[] _capPos; Quaternion[] _capRot;
    bool _built, _active, _wasFallen, _wasGettingUp;
    float _blend = -1f;

    /// <summary>True while the body is limp (physics-driven).</summary>
    public bool Active => _active;
    /// <summary>True while limp or blending back into animation (the animator layer should keep its hands off).</summary>
    public bool Busy => _active || _blend >= 0f;
    public Vector3 HipsPosition => _hips != null ? _hips.position : transform.position;
    public Vector3 HeadPosition => _head != null ? _head.position : transform.position + Vector3.up;
    public Vector3 HipsVelocity => _parts.Count > 0 && _parts[0].rb != null ? _parts[0].rb.linearVelocity : Vector3.zero;

    void Awake()
    {
        _animator = GetComponent<Animator>();
        _pc = GetComponentInParent<PlayerController>();
        if (_animator == null || !_animator.isHuman) { enabled = false; return; }
        _animator.keepAnimatorStateOnDisable = true;
        Build();
    }

    // ─────────────────────────── build ───────────────────────────

    void Build()
    {
        Transform B(HumanBodyBones b) => _animator.GetBoneTransform(b);
        _hips = B(HumanBodyBones.Hips);
        Transform spine = B(HumanBodyBones.Spine), chest = B(HumanBodyBones.Chest) ?? spine, neck = B(HumanBodyBones.Neck);
        _head = B(HumanBodyBones.Head);
        Transform lUA = B(HumanBodyBones.LeftUpperArm), lLA = B(HumanBodyBones.LeftLowerArm), lH = B(HumanBodyBones.LeftHand);
        Transform rUA = B(HumanBodyBones.RightUpperArm), rLA = B(HumanBodyBones.RightLowerArm), rH = B(HumanBodyBones.RightHand);
        Transform lUL = B(HumanBodyBones.LeftUpperLeg), lLL = B(HumanBodyBones.LeftLowerLeg), lF = B(HumanBodyBones.LeftFoot);
        Transform rUL = B(HumanBodyBones.RightUpperLeg), rLL = B(HumanBodyBones.RightLowerLeg), rF = B(HumanBodyBones.RightFoot);
        if (_hips == null || spine == null || _head == null || lUA == null || lLA == null || rUA == null || rLA == null
            || lUL == null || lLL == null || rUL == null || rLL == null || lF == null || rF == null || lH == null || rH == null)
        {
            Debug.LogWarning("CharacterRagdoll: missing humanoid bones, ragdoll disabled.", this);
            enabled = false;
            return;
        }

        Transform root = transform;
        Vector3 right = root.right, up = root.up, fwd = root.forward;
        float hipWidth = Vector3.Distance(lUL.position, rUL.position);
        float torso = Vector3.Distance(_hips.position, neck != null ? neck.position : _head.position);

        // Hips: a box from the legs to the spine.
        var hips = AddPart(HumanBodyBones.Hips, _hips, 0.2f);
        {
            var box = _hips.gameObject.AddComponent<BoxCollider>();
            Vector3 topW = spine.position, botW = (lUL.position + rUL.position) * 0.5f;
            Vector3 centerW = (topW + botW) * 0.5f;
            box.center = _hips.InverseTransformPoint(centerW);
            box.size = LocalSize(_hips, new Vector3(hipWidth * 1.6f, Mathf.Max(0.12f, (topW - botW).magnitude * 1.6f), hipWidth * 0.9f), right, up, fwd);
            hips.col = box;
        }
        // Torso: a box from the spine to the neck.
        var torsoPart = AddPart(HumanBodyBones.Spine, spine, 0.25f);
        {
            var box = spine.gameObject.AddComponent<BoxCollider>();
            Vector3 topW = neck != null ? neck.position : _head.position;
            box.center = spine.InverseTransformPoint((spine.position + topW) * 0.5f);
            box.size = LocalSize(spine, new Vector3(hipWidth * 1.9f, (topW - spine.position).magnitude, hipWidth * 1.0f), right, up, fwd);
            torsoPart.col = box;
        }
        Stiff(Joint(torsoPart, hips, right, fwd, -20f, 25f, 15f));
        // Head.
        var headPart = AddPart(HumanBodyBones.Head, _head, 0.08f);
        {
            var s = _head.gameObject.AddComponent<SphereCollider>();
            float r = Mathf.Clamp(torso * 0.22f, 0.08f, 0.2f);
            s.radius = r / Mathf.Max(0.0001f, _head.lossyScale.x);
            s.center = _head.InverseTransformPoint(_head.position + up * r * 0.8f);
            headPart.col = s;
        }
        Stiff(Joint(headPart, torsoPart, right, fwd, -40f, 25f, 25f));

        // Limbs: capsules along each bone to its child.
        foreach (var (ua, la, hand) in new[] { (lUA, lLA, lH), (rUA, rLA, rH) })
        {
            var upper = Limb(ua == lUA ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm, ua, la.position, 0.04f, 0.035f);
            Joint(upper, torsoPart, up, fwd, -70f, 10f, 50f);
            var lower = Limb(ua == lUA ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, la, hand.position + (hand.position - la.position) * 0.25f, 0.03f, 0.025f);
            Joint(lower, upper, fwd, up, -90f, 0f, 0f);
        }
        foreach (var (ul, ll, foot) in new[] { (lUL, lLL, lF), (rUL, rLL, rF) })
        {
            var upper = Limb(ul == lUL ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg, ul, ll.position, 0.1f, 0.1f);
            Stiff(Joint(upper, hips, right, fwd, -20f, 70f, 30f));
            var lower = Limb(ul == lUL ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, ll, foot.position, 0.075f, 0.06f);
            Stiff(Joint(lower, upper, right, fwd, -80f, 0f, 0f));
        }

        // Don't collide with our own player capsule / ragdoll box, and live on Ignore Raycast so
        // ground checks, punches and interaction rays don't see the limbs.
        var own = _pc != null ? _pc.GetComponents<Collider>()
                : transform.parent != null ? transform.parent.GetComponents<Collider>() : new Collider[0];
        foreach (var p in _parts)
        {
            p.t.gameObject.layer = 2;
            foreach (var c in own) if (c != null) Physics.IgnoreCollision(p.col, c);
            p.col.enabled = false;
        }

        _lFoot = lF; _rFoot = rF;
        _hipsParent = _hips.parent;
        _hipsLocalPos = _hips.localPosition;
        _hipsLocalRot = _hips.localRotation;
        _bones = _hips.GetComponentsInChildren<Transform>(true);
        _capPos = new Vector3[_bones.Length];
        _capRot = new Quaternion[_bones.Length];
        _built = true;
    }

    Part AddPart(HumanBodyBones bone, Transform t, float massShare)
    {
        var rb = t.gameObject.AddComponent<Rigidbody>();
        rb.mass = totalMass * massShare;
        rb.isKinematic = true;
        // Only while limp: on an animated bone, interpolation writes the physics pose back over it, and after
        // a teleport that pose is where the player used to stand.
        rb.interpolation = RigidbodyInterpolation.None;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        rb.linearDamping = 0.05f;
        rb.angularDamping = 1.5f;
        rb.solverIterations = 12;
        rb.solverVelocityIterations = 4;
        var p = new Part { bone = bone, t = t, rb = rb };
        _parts.Add(p);
        return p;
    }

    Part Limb(HumanBodyBones bone, Transform t, Vector3 endW, float radiusW, float massShare)
    {
        var p = AddPart(bone, t, massShare);
        var cap = t.gameObject.AddComponent<CapsuleCollider>();
        Vector3 local = t.InverseTransformPoint(endW);
        int axis = DominantAxis(local);
        float scale = Mathf.Max(0.0001f, t.lossyScale.x);
        float len = local.magnitude;
        cap.direction = axis;
        cap.center = local * 0.5f;
        cap.radius = radiusW / scale;
        cap.height = len + 2f * cap.radius * 0.5f;
        p.col = cap;
        return p;
    }

    CharacterJoint Joint(Part child, Part parent, Vector3 twistW, Vector3 swingW, float low, float high, float swing)
    {
        var j = child.t.gameObject.AddComponent<CharacterJoint>();
        j.connectedBody = parent.rb;
        j.axis = SnapAxis(child.t.InverseTransformDirection(twistW));
        j.swingAxis = SnapAxis(child.t.InverseTransformDirection(swingW));
        j.lowTwistLimit = new SoftJointLimit { limit = low };
        j.highTwistLimit = new SoftJointLimit { limit = high };
        j.swing1Limit = new SoftJointLimit { limit = swing };
        j.swing2Limit = new SoftJointLimit { limit = 0f };
        j.enableProjection = true;
        j.enablePreprocessing = false;
        return j;
    }

    void Stiff(CharacterJoint j) => _stiff.Add(new StiffJoint { j = j, low = j.lowTwistLimit, high = j.highTwistLimit, s1 = j.swing1Limit });

    void SetStiff(bool on)
    {
        _stiffOn = on;
        foreach (var s in _stiff)
        {
            if (s.j == null) continue;
            s.j.lowTwistLimit = on ? new SoftJointLimit { limit = -stiffLimit } : s.low;
            s.j.highTwistLimit = on ? new SoftJointLimit { limit = stiffLimit } : s.high;
            s.j.swing1Limit = on ? new SoftJointLimit { limit = stiffLimit } : s.s1;
        }
    }

    static int DominantAxis(Vector3 v)
    {
        Vector3 a = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        return a.x >= a.y && a.x >= a.z ? 0 : a.y >= a.z ? 1 : 2;
    }

    static Vector3 SnapAxis(Vector3 v)
    {
        int i = DominantAxis(v);
        Vector3 r = Vector3.zero;
        r[i] = Mathf.Sign(v[i]);
        return r;
    }

    /// <summary>A world-space box size (given along the character's right/up/forward) in the bone's local axes.</summary>
    static Vector3 LocalSize(Transform t, Vector3 sizeW, Vector3 right, Vector3 up, Vector3 fwd)
    {
        float s = Mathf.Max(0.0001f, t.lossyScale.x);
        Vector3 r = Vector3.zero;
        foreach (var (dirW, len) in new[] { (right, sizeW.x), (up, sizeW.y), (fwd, sizeW.z) })
            r[DominantAxis(t.InverseTransformDirection(dirW))] = len / s;
        return r;
    }

    // ─────────────────────────── run ───────────────────────────

    void Update()
    {
        if (!_built || _pc == null) return;
        bool fallen = _pc.IsFallen, gettingUp = _pc.IsGettingUp;
        if (fallen && !_wasFallen && !gettingUp && _pc.FallRagdolls) GoLimp();
        if (_active && (gettingUp && !_wasGettingUp || !fallen)) Recover();
        _wasFallen = fallen;
        _wasGettingUp = gettingUp;
    }

    void GoLimp()
    {
        Vector3 dir = _pc.FallDirection.sqrMagnitude > 0.01f ? _pc.FallDirection : _pc.transform.forward;
        Limp(_pc.Velocity, dir);
    }

    /// <summary>Go limp now, carrying <paramref name="vel"/>, toppling toward <paramref name="dir"/> (world).</summary>
    public void Limp(Vector3 vel, Vector3 dir)
    {
        if (_active || !_built) return;
        dir.y = 0f;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward;
        _active = true;
        _blend = -1f;

        _animator.enabled = false;
        _hips.SetParent(null, true);   // the player root may now move without dragging the body
        // Tip over as one piece around the feet (stiff for a moment, see FixedUpdate), plus a small
        // extra shove up top, carrying the player's own momentum.
        Vector3 pivot = (_lFoot.position + _rFoot.position) * 0.5f;
        Vector3 omega = Vector3.Cross(Vector3.up, dir).normalized * toppleSpeed;
        Vector3 carry = new Vector3(vel.x, Mathf.Min(vel.y, 0f), vel.z);
        SetStiff(true);
        _limpTime = 0f;
        foreach (var p in _parts)
        {
            // Start exactly where the bone is, not where physics last saw it.
            p.rb.position = p.t.position;
            p.rb.rotation = p.t.rotation;
            p.col.enabled = true;
            p.rb.isKinematic = false;
            p.rb.interpolation = RigidbodyInterpolation.Interpolate;
            Vector3 r = p.t.position - pivot;
            float height = Mathf.Max(0f, Vector3.Dot(p.t.position - _hips.position, Vector3.up));
            p.rb.linearVelocity = carry + Vector3.Cross(omega, r) + dir * (fallShove * 0.3f * height);
            p.rb.angularVelocity = omega;
        }
    }

    /// <summary>Roll the limp body along <paramref name="velocity"/>, turning as one piece about the hips.</summary>
    public void Roll(Vector3 velocity)
    {
        if (!_active) return;
        SetStiff(false);
        Vector3 omega = Vector3.Cross(Vector3.up, velocity.normalized) * 6f;
        foreach (var p in _parts)
        {
            p.rb.linearVelocity = velocity + Vector3.up * 0.9f + Vector3.Cross(omega, p.t.position - _hips.position);
            p.rb.angularVelocity = omega;
        }
    }

    void FixedUpdate()
    {
        if (!_active || !_stiffOn) return;
        _limpTime += Time.fixedDeltaTime;
        if (_limpTime >= stiffTime) SetStiff(false);
    }

    /// <summary>Re-attach the skeleton and blend from the limp pose into whatever the Animator plays next.</summary>
    public void GetUp() => Recover();

    void Recover()
    {
        if (!_active) return;
        _active = false;
        if (_stiffOn) SetStiff(false);
        for (int i = 0; i < _bones.Length; i++) { _capPos[i] = _bones[i].position; _capRot[i] = _bones[i].rotation; }
        foreach (var p in _parts)
        {
            p.rb.interpolation = RigidbodyInterpolation.None;
            p.rb.isKinematic = true;
            p.col.enabled = false;
        }
        _hips.SetParent(_hipsParent, false);
        _hips.localPosition = _hipsLocalPos;
        _hips.localRotation = _hipsLocalRot;
        _animator.enabled = true;
        _blend = 0f;
    }

    void LateUpdate()
    {
        if (_blend < 0f) return;
        // The Animator has posed the get-up clip; ease from the captured ragdoll pose into it.
        _blend += Time.deltaTime / Mathf.Max(0.01f, blendTime);
        float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_blend));
        for (int i = 0; i < _bones.Length; i++)
        {
            var b = _bones[i];
            if (b == null) continue;
            b.rotation = Quaternion.Slerp(_capRot[i], b.rotation, k);
            if (i == 0) b.position = Vector3.Lerp(_capPos[i], b.position, k);
        }
        if (_blend >= 1f) _blend = -1f;
    }

    void OnDestroy()
    {
        // A detached skeleton would outlive the player.
        if (_active && _hips != null && _hipsParent == null) Destroy(_hips.gameObject);
        else if (_active && _hips != null && _hips.parent == null) Destroy(_hips.gameObject);
    }
}
