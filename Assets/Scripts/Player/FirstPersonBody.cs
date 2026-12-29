using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// First-person body for the LOCAL player only (added to its <c>Character</c> by <see cref="ThirdPersonCamera"/>).
///
/// Only your arms show, and only when you use them (Schedule I style): the camera turns the whole body
/// shadows-only in first person (so your full shadow stays), and this component draws ARM-ONLY copies of the body
/// and clothing meshes (triangles skinned mostly to arm / hand / finger bones; same bones, materials and colour
/// property blocks). Built once, the first time first person is on (the character meshes are imported readable).
/// Hold either mouse button for a low guard. A fast inward turn swings that hand.
/// A hit or preset attack also brings the hands up briefly. GrabHandIK owns held props.
///   • The shoulders are moved, in view space, low and out to the bottom corners (<c>shoulder</c>), so the forearms
///     rise into view from the corners instead of pointing down the line of sight. Only the copies show this; the
///     shadow's arms move with them.
///   • Punches are SWINGS: the punching hand rides PlayerCombat's simulated fist (a weight on a spring following a
///     wind-up / arc / follow-through path in view space), so whipping the camera drags it round and it lags, then
///     whips through. The shoulder turns into the swing. Hits jolt the hands in.
///   • Two-bone IK in LateUpdate, after the drunk layer (DrunkCharacterAnimator) and the grab arms (GrabHandIK).
/// Purely local and cosmetic: other machines see the normal animated body, nothing is synced.
/// </summary>
[RequireComponent(typeof(Animator))]
[DefaultExecutionOrder(200)]   // after DrunkCharacterAnimator (0), GrabHandIK (100), ThirdPersonCamera (150)
public class FirstPersonBody : MonoBehaviour
{
    [Header("Arms (camera space, metres: x right, y up, z forward; right side, mirrored for the left)")]
    [Tooltip("Where the shoulders are put in view space: low and out, so the arms come up from the bottom corners.")]
    [SerializeField] private Vector3 shoulder = new Vector3(0.24f, -0.42f, 0.02f);
    [Tooltip("Shoulder offset at full swing (forward and in, the body turning into the punch).")]
    [SerializeField] private Vector3 shoulderTurn = new Vector3(-0.1f, 0.05f, 0.16f);
    [Tooltip("Right-hand guard (PlayerCombat's fist starts and ends its swing at its own GuardPoint; keep them alike).")]
    [SerializeField] private Vector3 guardRight = new Vector3(0.16f, -0.245f, 0.42f);
    [SerializeField] private Vector3 guardLeft = new Vector3(-0.15f, -0.235f, 0.45f);
    [Tooltip("Where the hands go when lowered (added to the guard): below the screen.")]
    [SerializeField] private Vector3 lowered = new Vector3(0.05f, -0.34f, -0.12f);
    [Tooltip("Seconds the hands stay up after a punch / hit.")]
    [SerializeField] private float guardHold = 1.8f;
    [SerializeField] private float raiseSpeed = 7f, lowerSpeed = 2.5f;
    [Tooltip("The hands follow the view's pitch only within this range, so looking far up / down they leave the view.")]
    [SerializeField] private Vector2 handPitchRange = new Vector2(-45f, 35f);
    [SerializeField] private float blendSpeed = 8f;

    [Header("Feel")]
    [Tooltip("Hands trail behind fast camera turns (m per degree), more when drunk.")]
    [SerializeField] private float turnLag = 0.0012f;
    [SerializeField] private float lagReturn = 14f;
    [SerializeField] private float walkBob = 0.014f;
    [SerializeField] private float drunkSway = 0.03f;
    [Tooltip("Hit flinch: the hands jolt this far (in toward the face, up) and spring back.")]
    [SerializeField] private Vector3 flinch = new Vector3(-0.05f, 0.07f, -0.13f);

    [Header("Arms mesh")]
    [Tooltip("A triangle is kept when each of its corners is skinned at least this much to arm / hand bones.")]
    [SerializeField, Range(0.1f, 1f)] private float armWeightThreshold = 0.5f;

    [Header("Eyes")]
    [Tooltip("Eye position relative to the head bone (m): up, and forward along the body's facing.")]
    [SerializeField] private float eyeUp = 0.07f;
    [SerializeField] private float eyeForward = 0.09f;

    /// <summary>Set by the camera every frame: first-person view is showing.</summary>
    public bool Active { get; set; }
    /// <summary>Camera transform used to place the hands (set by the camera).</summary>
    public Transform View { get; set; }
    public bool HasHead => _head != null;
    /// <summary>0 = hands down out of view, 1 = up (guard / punching).</summary>
    public float Raised => _raise;
    /// <summary>Shoulder-to-wrist length of the right arm (m).</summary>
    public float ArmReach => _r != null ? _r.upperLen + _r.lowerLen : 0f;
    /// <summary>Name prefix of the arm copies (the camera leaves them out when it hides the body).</summary>
    public const string ArmsPrefix = "FPArms_";
    /// <summary>Where the eyes are on the animated body (after the drunk lean), for the camera.</summary>
    public Vector3 EyePoint
    {
        get
        {
            Vector3 fwd = _root != null ? _root.forward : transform.forward;
            fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            return _head.position + Vector3.up * eyeUp + fwd * eyeForward;
        }
    }

    class Arm
    {
        public Transform upper, lower, hand;
        public float upperLen, lowerLen;
        public float side;   // +1 right, -1 left
        public Vector3 restLocalPos, restHandScale;
        public bool moved, mapped;
        public Quaternion palmOffset, forearmOffset;
        public float cover, strike;
    }

    Animator _anim;
    Transform _head, _root;
    readonly List<(SkinnedMeshRenderer src, SkinnedMeshRenderer copy)> _arms = new(), _legs = new();
    readonly List<Mesh> _armMeshes = new();
    bool _armsBuilt;
    MaterialPropertyBlock _mpb;
    Arm _r, _l;
    DrunkCharacterAnimator _drunkAnim;
    DrunkPhysics _drunk;
    PlayerController _pc;
    float _cornerBlend;
    float _w, _raise, _guardTimer, _flinchT = -1f;
    Vector3 _lag, _lagVel;
    Quaternion _lastFrame = Quaternion.identity;
    bool _hasLast;
    float _bobPhase;
    PlayerCombat _combat;

    void Awake()
    {
        _anim = GetComponent<Animator>();
        _drunkAnim = GetComponentInParent<DrunkCharacterAnimator>();
        if (TryGetComponent<GrabHandIK>(out var grip)) grip.ViewArms = this;
        _drunk = GetComponentInParent<DrunkPhysics>();
        _pc = GetComponentInParent<PlayerController>();
        _combat = GetComponentInParent<PlayerCombat>();
        _root = _pc != null ? _pc.transform : transform.parent;
        if (!_anim.isHuman) { enabled = false; return; }
        _head = _anim.GetBoneTransform(HumanBodyBones.Head);
        _r = MakeArm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 1f);
        _l = MakeArm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, -1f);
    }

    void OnEnable() { if (_drunkAnim != null) _drunkAnim.ActionPlayed += OnAction; }
    void OnDisable()
    {
        if (_drunkAnim != null) _drunkAnim.ActionPlayed -= OnAction;
        ShowArms(false);
        RestoreShoulders();
    }

    void OnDestroy() => ResetSleeves();

    public void ResetSleeves()
    {
        _armsBuilt = false;
        foreach (var (_, copy) in _arms)
            if (copy != null) { copy.enabled = false; Destroy(copy.gameObject); }
        foreach (var m in _armMeshes) if (m != null) Destroy(m);
        foreach (var (_, copy) in _legs) if (copy != null) Destroy(copy.gameObject);
        _arms.Clear(); _legs.Clear(); _armMeshes.Clear();
    }

    // The shoulders are moved in LateUpdate; put them back before the Animator runs (it doesn't write positions).
    void Update() => RestoreShoulders();

    void RestoreShoulders()
    {
        foreach (var a in new[] { _r, _l })
            if (a != null && a.moved) { a.upper.localPosition = a.restLocalPos; a.hand.localScale = a.restHandScale; a.moved = false; }
    }

    void OnAction(CharacterAction a)
    {
        if (a == CharacterAction.Jab || a == CharacterAction.Haymaker || a == CharacterAction.HitLight || a == CharacterAction.HitHeavy)
            _guardTimer = guardHold;
        if (a == CharacterAction.HitLight || a == CharacterAction.HitHeavy) _flinchT = 0f;
    }

    static Vector3 Mirror(Vector3 v, float side) => new Vector3(v.x * side, v.y, v.z);

    static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    Arm MakeArm(HumanBodyBones u, HumanBodyBones l, HumanBodyBones h, float side)
    {
        var a = new Arm { upper = _anim.GetBoneTransform(u), lower = _anim.GetBoneTransform(l), hand = _anim.GetBoneTransform(h), side = side };
        if (a.upper == null || a.lower == null || a.hand == null) return null;
        a.upperLen = Vector3.Distance(a.upper.position, a.lower.position);
        a.lowerLen = Vector3.Distance(a.lower.position, a.hand.position);
        a.restLocalPos = a.upper.localPosition;
        a.restHandScale = a.hand.localScale;
        // Calibrate using the knuckles, which stay fixed in the hand even while the digits curl.
        int first = (int)(side > 0 ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
        var index = _anim.GetBoneTransform((HumanBodyBones)first);
        var middle = _anim.GetBoneTransform((HumanBodyBones)(first + 3));
        var little = _anim.GetBoneTransform((HumanBodyBones)(first + 9));
        if (index && middle && little)
        {
            Vector3 along = middle.position - a.hand.position;
            Vector3 palm = Vector3.Cross(along, index.position - little.position).normalized * side;
            a.palmOffset = Quaternion.Inverse(Quaternion.LookRotation(along, palm)) * a.hand.rotation;
            a.forearmOffset = Quaternion.Inverse(Quaternion.LookRotation(a.hand.position - a.lower.position, palm)) * a.lower.rotation;
            a.mapped = true;
        }
        return a;
    }

    // ─────────────────────────── arm-only meshes ───────────────────────────

    void BuildArms()
    {
        _armsBuilt = true;
        var armBones = new HashSet<Transform>();
        foreach (var a in new[] { _r, _l })
        {
            if (a == null) continue;
            armBones.Add(a.upper); armBones.Add(a.lower);
            foreach (var t in a.hand.GetComponentsInChildren<Transform>(true)) armBones.Add(t);   // hand + fingers
        }
        BuildPart(armBones, ArmsPrefix, _arms);
        // Your legs only show in a slide kick.
        var legBones = new HashSet<Transform>();
        foreach (var hip in new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg })
            if (_anim.GetBoneTransform(hip) is Transform leg)
                foreach (var t in leg.GetComponentsInChildren<Transform>(true)) legBones.Add(t);
        BuildPart(legBones, ArmsPrefix + "Leg_", _legs);
    }

    void BuildPart(HashSet<Transform> armBones, string prefix, List<(SkinnedMeshRenderer src, SkinnedMeshRenderer copy)> parts)
    {
        int warned = 0;
        foreach (var src in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (src.name.StartsWith(ArmsPrefix) || src.sharedMesh == null) continue;
            var mesh = src.sharedMesh;
            if (!mesh.isReadable) { if (warned++ == 0) Debug.LogWarning($"FirstPersonBody: {mesh.name} isn't readable, no first-person arms for it (reimport the character).", this); continue; }
            var bones = src.bones;
            var isArm = new bool[bones.Length];
            bool any = false;
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null && armBones.Contains(bones[i])) { isArm[i] = true; any = true; }
            if (!any) continue;

            var weights = mesh.boneWeights;
            if (weights.Length != mesh.vertexCount) continue;
            var armW = new float[weights.Length];
            for (int v = 0; v < weights.Length; v++)
            {
                var w = weights[v];
                float s = 0f;
                if (w.boneIndex0 < isArm.Length && isArm[w.boneIndex0]) s += w.weight0;
                if (w.boneIndex1 < isArm.Length && isArm[w.boneIndex1]) s += w.weight1;
                if (w.boneIndex2 < isArm.Length && isArm[w.boneIndex2]) s += w.weight2;
                if (w.boneIndex3 < isArm.Length && isArm[w.boneIndex3]) s += w.weight3;
                armW[v] = s;
                // The first-person shoulders move independently of the torso.
                // Keep the sleeve seam attached only to the visible arm bones.
                if (s >= armWeightThreshold && s < 0.9999f)
                {
                    w.weight0 = isArm[w.boneIndex0] ? w.weight0 / s : 0f;
                    w.weight1 = isArm[w.boneIndex1] ? w.weight1 / s : 0f;
                    w.weight2 = isArm[w.boneIndex2] ? w.weight2 / s : 0f;
                    w.weight3 = isArm[w.boneIndex3] ? w.weight3 / s : 0f;
                    weights[v] = w;
                }
            }

            Mesh copy = null;
            int kept = 0;
            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                var tris = mesh.GetTriangles(sm);
                var keep = new List<int>(tris.Length / 4);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                    if (armW[tris[t]] >= armWeightThreshold && armW[tris[t + 1]] >= armWeightThreshold && armW[tris[t + 2]] >= armWeightThreshold)
                    { keep.Add(tris[t]); keep.Add(tris[t + 1]); keep.Add(tris[t + 2]); }
                if (keep.Count == 0 && copy == null) continue;
                if (copy == null)
                {
                    copy = Instantiate(mesh);
                    copy.name = mesh.name + "_FPArms";
                    for (int k = 0; k < sm; k++) copy.SetTriangles(System.Array.Empty<int>(), k);
                }
                copy.SetTriangles(keep, sm);
                kept += keep.Count / 3;
            }
            if (copy == null || kept == 0) { if (copy != null) Destroy(copy); continue; }
            copy.boneWeights = weights;
            copy.UploadMeshData(true);
            _armMeshes.Add(copy);

            var go = new GameObject(prefix + src.name);
            go.layer = src.gameObject.layer;
            go.transform.SetParent(src.transform.parent, false);
            go.transform.localPosition = src.transform.localPosition;
            go.transform.localRotation = src.transform.localRotation;
            go.transform.localScale = src.transform.localScale;
            var r = go.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh = copy;
            r.bones = bones;
            r.rootBone = src.rootBone;
            r.sharedMaterials = src.sharedMaterials;
            r.localBounds = src.localBounds;
            r.updateWhenOffscreen = true;
            r.shadowCastingMode = ShadowCastingMode.Off;   // the full body casts the shadow
            r.enabled = false;
            parts.Add((src, r));
        }
    }

    /// <summary>Not in this picture. They're back by the end of the frame.</summary>
    internal void HideArms() { ShowPart(_arms, false); ShowPart(_legs, false); }

    void ShowArms(bool on)
    {
        ShowPart(_arms, on);
        ShowPart(_legs, Active && View != null && _pc != null && _pc.SlideKicking);
    }

    void ShowPart(List<(SkinnedMeshRenderer src, SkinnedMeshRenderer copy)> parts, bool on)
    {
        _mpb ??= new MaterialPropertyBlock();
        foreach (var (src, copy) in parts)
        {
            if (src == null || copy == null) continue;
            bool show = on && src.gameObject.activeInHierarchy && src.enabled;
            copy.enabled = show;
            if (show && src.sharedMesh.blendShapeCount > 0)
                for (int i = 0; i < src.sharedMesh.blendShapeCount; i++)
                    copy.SetBlendShapeWeight(i, src.GetBlendShapeWeight(i));
            if (!show) continue;
            // Same colours as the worn piece (CharacterOutfit sets per-material blocks).
            int n = src.sharedMaterials.Length;
            for (int i = 0; i < n; i++)
            {
                src.GetPropertyBlock(_mpb, i);
                copy.SetPropertyBlock(_mpb, i);
            }
        }
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        bool fallen = _pc != null && (_pc.IsFallen || _pc.IsGettingUp);
        bool on = Active && View != null && !fallen;
        if (on && !_armsBuilt) BuildArms();

        bool punching = _combat != null && _combat.FistActive;   // the swinging / held fist is simulated by PlayerCombat
        bool busy = _drunkAnim != null && _drunkAnim.ArmsBusy && !punching;   // holding a prop: GrabHandIK owns the arms
        if (_flinchT >= 0f) { _flinchT += dt; if (_flinchT > 0.5f) _flinchT = -1f; }
        _guardTimer -= dt;
        bool snap = _combat != null && _combat.Jabbing;
        if (snap) _guardTimer = 0.9f;   // stay ready between taps
        bool pointing = on && !busy && _pc != null && _pc.OrderPointingAt.HasValue && !punching;
        bool up = pointing || _guardTimer > 0f || punching;
        // Keep the wide stance while lowering the hands after a button release.
        if (up) _cornerBlend = _combat != null && _combat.FistsUp ? 1f : 0f;
        _raise = Mathf.MoveTowards(_raise, up ? 1f : 0f, (up ? raiseSpeed * (snap ? 4f : _combat != null && _combat.Covering ? 2f : 1f) : lowerSpeed) * dt);
        _w = Mathf.MoveTowards(_w, on && !busy && (up || _raise > 0f) ? 1f : 0f, (up ? (snap ? 12f : 3f) : 1f) * blendSpeed * dt);   // idle: let the (shadow) arms hang
        ShowArms(on && (busy || _raise > 0.001f));
        if (!on) { _hasLast = false; return; }

        // Hand frame: the view's yaw and (clamped) pitch.
        Vector3 f = View.forward;
        float yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
        Quaternion frame = Quaternion.Euler(Mathf.Clamp(pitch, -handPitchRange.y, -handPitchRange.x), yaw, 0f);

        // Trail behind quick turns (a spring in view space), sloppier when drunk.
        float d = _drunk != null ? _drunk.Drunk : 0f;
        if (_hasLast)
        {
            Quaternion delta = Quaternion.Inverse(_lastFrame) * Quaternion.Euler(pitch, yaw, 0f);
            Vector3 e = delta.eulerAngles;
            float dYaw = Mathf.DeltaAngle(0f, e.y), dPitch = Mathf.DeltaAngle(0f, e.x);
            _lag += new Vector3(-dYaw, dPitch, 0f) * turnLag * (1f + 1.5f * d);
        }
        _lastFrame = Quaternion.Euler(pitch, yaw, 0f);
        _hasLast = true;
        float k = lagReturn * Mathf.Lerp(1f, 0.6f, d);
        _lagVel += (-_lag * k * k - _lagVel * 2f * Mathf.Lerp(1f, 0.55f, d) * k) * dt;
        _lag += _lagVel * dt;
        _lag = Vector3.ClampMagnitude(_lag, 0.09f);

        // Walk bob + drunk sway + hit flinch.
        float speed = _pc != null ? new Vector2(_pc.Velocity.x, _pc.Velocity.z).magnitude : 0f;
        _bobPhase += dt * Mathf.Lerp(0f, 9f, Mathf.Clamp01(speed / 1.2f)) * (speed > 2.5f ? 1.35f : 1f);
        float bob = Mathf.Sin(_bobPhase) * walkBob * Mathf.Clamp01(speed / 1.5f);
        float sway = _drunk != null ? Mathf.Sin(_drunk.SwayPhase) * drunkSway * d : 0f;
        float fl = _flinchT >= 0f ? Mathf.Sin(Mathf.Clamp01(_flinchT / 0.5f) * Mathf.PI) * Mathf.Exp(-_flinchT * 4f) * 1.6f : 0f;

        if (_w <= 0.001f) return;
        Vector3 eye = View.position;
        float lower = 1f - Smooth(_raise);
        Vector3 holdR = guardRight + Mirror(lowered, 1f) * lower + Mirror(flinch, 1f) * fl;
        Vector3 holdL = guardLeft + Mirror(lowered, -1f) * lower + Mirror(flinch, -1f) * fl;
        if (_cornerBlend > 0f && _combat != null)
        {
            holdR = _combat.HeldGuard + Mirror(lowered, 1f) * lower;
            holdL = Mirror(_combat.HeldGuard, -1f) + Mirror(lowered, -1f) * lower;
        }
        Vector3 jiggle = _lag + new Vector3(sway, 0f, 0f);
        Vector3 tR = eye + frame * (holdR + jiggle + Vector3.up * bob), tL = eye + frame * (holdL + jiggle - Vector3.up * bob);
        float turnR = 0f, turnL = 0f;
        if (punching)
        {
            // The fist is a weight on a spring in PlayerCombat (it lags when you whip the camera): put the hand on it.
            Vector3 fist = _combat.FistWorld + frame * new Vector3(sway, 0f, 0f);
            // Keep the cocked knuckles at the screen edge until the wrist comes forward.
            // Only the local view mesh is adjusted. Contact still uses the simulated hand.
            if (_combat.JumpPunchReady)
            {
                Vector3 local = Quaternion.Inverse(frame) * (fist - eye);
                float tuck = Mathf.InverseLerp(0.45f, 0.16f, local.z);
                Vector3 edge = new Vector3(_combat.FistRight ? 0.285f : -0.285f, 0.035f, 0.32f);
                fist = eye + frame * Vector3.Lerp(local, edge, tuck);
            }
            if (_combat.FistsUp)
            {
                fist += frame * Mirror(lowered, _combat.FistRight ? 1f : -1f) * lower;
                if (_combat.FistRight) tL = _combat.OtherFistWorld + frame * Mirror(lowered, -1f) * lower;
                else tR = _combat.OtherFistWorld + frame * Mirror(lowered, 1f) * lower;
            }
            if (_combat.FistRight) { tR = fist; turnR = _combat.FistTurn; } else { tL = fist; turnL = _combat.FistTurn; }
        }
        if (pointing)
        {
            if (_r != null)
                Pose(_r, eye, frame, eye + View.rotation * new Vector3(.16f,-.21f,.55f),0f,true);
            return;
        }
        if (_r != null) Pose(_r, eye, frame, tR, turnR);
        if (_l != null) Pose(_l, eye, frame, tL, turnL);
    }

    /// <summary>Moves the shoulder to its view-space spot, then two-bone IK to the hand target; all blended by _w.</summary>
    void Pose(Arm a, Vector3 eye, Quaternion frame, Vector3 handWorld, float turn, bool pointing = false)
    {
        bool active = _combat != null && _combat.FistActive;
        bool lead = active && (a.side > 0f) == _combat.FistRight;
        bool defending = active && _combat.Guarding;
        bool covering = defending && (lead || _combat.BothUp);
        bool striking = active && !defending && (lead || _combat.BothUp);
        a.cover = Mathf.MoveTowards(a.cover, covering ? 1f : 0f, Time.deltaTime * (covering ? 10f : 18f));
        a.strike = Mathf.MoveTowards(a.strike, striking ? 1f : 0f, Time.deltaTime * 14f);

        // Tuck the wrists inside the cheek line. Keep low cover below the eyes and
        // leave the simulated fist path untouched during wind-up, punch and follow-through.
        if (a.cover > 0f)
        {
            bool low = _combat.GuardSide == GuardDirection.Low;
            Vector3 shield = new Vector3(a.side * 0.137f, low ? -0.245f : -0.095f, 0.30f);
            shield += Mirror(lowered, a.side) * (1f - Smooth(_raise));
            handWorld = Vector3.Lerp(handWorld, eye + frame * shield, a.cover);
        }
        float viewScale = 1f;
        Vector3 sh = Mirror(shoulder, a.side) + Mirror(shoulderTurn, a.side) * turn;
        if (_combat != null && _combat.FistsUp)
        {
            float draw = _combat.ShoulderLoad(a.side > 0f);
            sh += new Vector3(a.side * 0.09f, 0.085f, -0.16f) * draw;
            // Let the shoulder follow a cross-body reach instead of pinning the
            // visible hand to the end of an arm rooted at its original corner.
            Vector3 reach = Quaternion.Inverse(frame) * (handWorld - eye) - sh;
            // Leave a slight bend in a held elbow without changing the hit position.
            float span = 0.98f;
            if (striking && !_combat.LegacyGuardDrill)
            {
                float depth = Vector3.Dot(handWorld - eye, frame * Vector3.forward);
                span = Mathf.Lerp(0.69f, 0.94f, Mathf.InverseLerp(0.415f, 0.80f, depth));
                // The first-person rig has a shorter reach than the physics rig.
                // Move the rendered wrist down the same sight ray so the shoulder
                // stays below the frustum when the arm swings over the head.
                float reachScale = Mathf.InverseLerp(0.50f, 1.00f, reach.magnitude);
                viewScale = Mathf.Lerp(1f, 0.56f, reachScale);
                handWorld = eye + (handWorld - eye) * viewScale;
                reach = Quaternion.Inverse(frame) * (handWorld - eye) - sh;
            }
            float extension = Mathf.Max(0f, reach.magnitude - (a.upperLen + a.lowerLen) * span);
            sh += reach.normalized * Mathf.Min(0.54f, extension);
            if (striking && _combat.PhysicalFists)
            {
                sh.y = Mathf.Min(sh.y, -0.295f);
                sh.z = Mathf.Min(sh.z, 0.18f);
            }
        }
        a.upper.position = Vector3.Lerp(a.upper.position, eye + frame * sh, _w);
        a.moved = true;
        // First-person presentation only. Restore before animation and prop IK.
        a.hand.localScale = a.restHandScale * Mathf.Lerp(1f, 1.16f * Mathf.Lerp(1f, viewScale, 0.6f), _w * _raise);
        Solve(a, frame, handWorld);
        if (!a.mapped) return;

        // IK constrains the wrist position but leaves twist from the locomotion clip.
        // Give the forearm and hand an absolute roll, independent of the running cycle.
        Vector3 forearm = (a.hand.position - a.lower.position).normalized;
        Vector3 upright = frame * new Vector3(-0.17f * a.side, 1f, 0.24f).normalized;
        Vector3 inward = frame * new Vector3(-0.70f * a.side, 0f, -0.72f).normalized;
        // Keep the resting hand in line with its forearm below the cheek.
        Vector3 ready = Vector3.Slerp(forearm, upright, 0.45f + 0.55f * a.cover);
        Vector3 along = Vector3.Slerp(ready, forearm, a.strike);
        Vector3 palm = Vector3.Slerp(inward, frame * new Vector3(-0.32f * a.side, -1f, 0f), a.strike);
        if (pointing)
        {
            along = (_pc.OrderPointingAt.Value - a.hand.position).normalized;
            palm = frame * new Vector3(-.4f,-1f,0f);
        }
        float lockWeight = _w * Smooth(_raise);
        if (Vector3.Cross(forearm, palm).sqrMagnitude > 0.001f)
            a.lower.rotation = Quaternion.Slerp(a.lower.rotation,
                Quaternion.LookRotation(forearm, palm) * a.forearmOffset, lockWeight);
        if (Vector3.Cross(along, palm).sqrMagnitude > 0.001f)
            a.hand.rotation = Quaternion.Slerp(a.hand.rotation,
                Quaternion.LookRotation(along, palm) * a.palmOffset, lockWeight);
    }

    /// <summary>Analytic two-bone IK: elbow out and down, hand on the target, blended by _w.</summary>
    void Solve(Arm a, Quaternion frame, Vector3 t)
    {
        Vector3 s = a.upper.position;
        Vector3 toT = t - s;
        float len = a.upperLen + a.lowerLen;
        float dist = Mathf.Clamp(toT.magnitude, 0.05f, len * 0.999f);
        Vector3 dir = toT.sqrMagnitude > 1e-6f ? toT.normalized : frame * Vector3.forward;
        t = s + dir * dist;

        float draw = _combat != null ? _combat.ShoulderLoad(a.side > 0f) : 0f;
        Vector3 hint = frame * Vector3.Lerp(new Vector3(a.side * 0.55f, -0.75f, -0.1f),
            new Vector3(a.side, -0.18f, -0.95f), draw);
        hint = Vector3.Lerp(hint, frame * new Vector3(a.side * 0.16f, -1f, 0.6f), a.cover);
        if (_combat != null && _combat.PhysicalFists && (_combat.BothUp || _combat.FistRight == (a.side > 0f)))
        {
            Vector3 simulated = _combat.ElbowWorld(a.side > 0f) - s;
            hint = Vector3.Lerp(hint, simulated.normalized, 0.60f);
        }
        Vector3 perp = Vector3.ProjectOnPlane(hint, dir);
        if (perp.sqrMagnitude < 1e-6f) perp = Vector3.ProjectOnPlane(Vector3.down, dir);
        perp.Normalize();
        float cos = Mathf.Clamp((a.upperLen * a.upperLen + dist * dist - a.lowerLen * a.lowerLen) / (2f * a.upperLen * dist), -1f, 1f);
        Vector3 elbow = s + dir * (a.upperLen * cos) + perp * (a.upperLen * Mathf.Sqrt(1f - cos * cos));

        Quaternion upperRot = Quaternion.FromToRotation(a.lower.position - s, elbow - s) * a.upper.rotation;
        a.upper.rotation = Quaternion.Slerp(a.upper.rotation, upperRot, _w);
        Vector3 e = a.lower.position;
        Quaternion lowerRot = Quaternion.FromToRotation(a.hand.position - e, t - e) * a.lower.rotation;
        a.lower.rotation = Quaternion.Slerp(a.lower.rotation, lowerRot, _w);
    }
}
