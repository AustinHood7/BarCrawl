using UnityEngine;

/// <summary>
/// Getting back on your feet, worked out from the pose the body really came to rest in (no clip fits a ragdoll).
/// Face down: hands under the shoulders, push up onto hands and knees, one foot forward, hands on knees, stand.
/// On your back: knees up, sit up on your hands, swing forward into a squat, stand.
///
/// The key poses are body targets (hips, chest, head, hands, feet) in metres measured from this character, so any rig
/// works. Hands and feet are solved with two-bone IK and stay where they're put on the real ground. The first key blends
/// out of the captured pose and the last into whatever the Animator plays, so there's no pop at either end.
/// Drunk, it wobbles, and the first try drops back down before the second one makes it.
///
/// Local and cosmetic: every machine works it out for its own copy of the body. Driven by <see cref="CharacterRagdoll"/>.
/// </summary>
public class GetUpMotion
{
    // One key: every number the pose is made of, so they all go through the same curve.
    const int HipX = 0, HipY = 1, HipZ = 2, HipPitch = 3, ChestPitch = 4, HeadPitch = 5,
        HandL = 6, HandR = 9, FootL = 12, FootR = 15, PlantL = 18, PlantR = 19, HeelL = 20, HeelR = 21,
        KneeL = 22, KneeR = 25, ElbowL = 28, ElbowR = 31, Channels = 34;

    class Bone { public Transform t; public Quaternion rest, captured, twist, to; }
    class Limb
    {
        public Bone upper, lower, end;
        public float a, b;                  // bone lengths
        public Quaternion restUpper, restLower;
        public Vector3 from, fromPole;      // captured (world)
        public Vector3 restBend;
    }

    readonly Bone _hips, _spine, _chest, _upperChest, _neck, _head, _lShoulder, _rShoulder, _lToes, _rToes;
    readonly Bone[] _torso, _all;
    readonly Limb _lArm, _rArm, _lLeg, _rLeg;
    readonly Quaternion _restPalmL, _restPalmR;
    readonly Transform _root;
    readonly Transform[] _loose;            // fingers and the like: they only ease from limp to animated
    readonly Quaternion[] _looseFrom;
    readonly float _thigh, _shin, _ankle, _ball, _torsoLength, _hipWide, _shoulderWide, _standing;
    readonly RaycastHit[] _hits = new RaycastHit[8];

    float[][] _keys; float[] _times;
    readonly float[] _pose = new float[Channels];
    bool _faceUp, _first;
    Vector3 _spot, _hipsFrom, _rootWas;
    float _yaw, _t, _seconds, _drunk, _seed, _ground;

    public bool Playing { get; private set; }
    /// <summary>0..1 through the get-up.</summary>
    public float Progress => Playing ? Mathf.Clamp01(_t / _seconds) : 1f;
    public bool Ready { get; }
    /// <summary>The way this get-up ends facing.</summary>
    public Vector3 Direction => Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;

    public GetUpMotion(Animator anim)
    {
        _root = anim.transform;
        // The avatar's own T-pose tells which way every bone points. (The body may be mid-animation right now.)
        var tpose = new System.Collections.Generic.Dictionary<string, SkeletonBone>();
        var skeleton = anim.avatar != null ? anim.avatar.humanDescription.skeleton : null;
        if (skeleton != null) foreach (var s in skeleton) tpose[s.name] = s;
        Matrix4x4 Rest(Transform t)
        {
            if (t == null || t == _root) return Matrix4x4.identity;
            bool known = tpose.TryGetValue(t.name, out var s);
            return Rest(t.parent) * (known ? Matrix4x4.TRS(s.position, s.rotation, s.scale) : Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale));
        }
        Bone B(HumanBodyBones id)
        {
            var t = anim.GetBoneTransform(id);
            return t == null ? null : new Bone { t = t, rest = Rest(t).rotation, twist = Quaternion.identity };
        }
        float size = _root.lossyScale.y;
        Vector3 At(Bone b) => (Vector3)Rest(b.t).GetColumn(3) * size;

        _hips = B(HumanBodyBones.Hips); _spine = B(HumanBodyBones.Spine); _chest = B(HumanBodyBones.Chest); _upperChest = B(HumanBodyBones.UpperChest);
        _neck = B(HumanBodyBones.Neck); _head = B(HumanBodyBones.Head);
        _lShoulder = B(HumanBodyBones.LeftShoulder); _rShoulder = B(HumanBodyBones.RightShoulder);
        _lToes = B(HumanBodyBones.LeftToes); _rToes = B(HumanBodyBones.RightToes);
        Limb L(HumanBodyBones u, HumanBodyBones l, HumanBodyBones e, Vector3 bend)
        {
            var m = new Limb { upper = B(u), lower = B(l), end = B(e), restBend = bend };
            if (m.upper == null || m.lower == null || m.end == null) return null;
            Vector3 p0 = At(m.upper), p1 = At(m.lower), p2 = At(m.end);
            m.a = Vector3.Distance(p0, p1); m.b = Vector3.Distance(p1, p2);
            m.restUpper = Quaternion.LookRotation(p1 - p0, bend); m.restLower = Quaternion.LookRotation(p2 - p1, bend);
            return m;
        }
        _lArm = L(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, Vector3.back);
        _rArm = L(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, Vector3.back);
        _lLeg = L(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, Vector3.forward);
        _rLeg = L(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, Vector3.forward);
        if (_hips == null || _spine == null || _head == null || _lArm == null || _rArm == null || _lLeg == null || _rLeg == null) return;

        Quaternion Palm(Limb arm, HumanBodyBones finger)
        {
            var f = B(finger);
            Vector3 way = f != null ? At(f) - At(arm.end) : At(arm.end) - At(arm.lower);
            return Quaternion.LookRotation(way, Vector3.up);
        }
        _restPalmL = Palm(_lArm, HumanBodyBones.LeftMiddleProximal);
        _restPalmR = Palm(_rArm, HumanBodyBones.RightMiddleProximal);

        _thigh = _lLeg.a; _shin = _lLeg.b;
        _ankle = Mathf.Clamp(anim.leftFeetBottomHeight * size, 0.04f, 0.16f);
        Vector3 foot = At(_lLeg.end);
        _ball = _lToes != null ? Mathf.Clamp(Vector3.ProjectOnPlane(At(_lToes) - foot, Vector3.up).magnitude, 0.06f, 0.2f) : 0.13f;
        Vector3 hips = At(_hips), shoulders = (At(_lArm.upper) + At(_rArm.upper)) * 0.5f;
        _torsoLength = Vector3.Distance(hips, shoulders);
        _hipWide = Mathf.Max(0.08f, Mathf.Abs(At(_lLeg.upper).x - At(_rLeg.upper).x) * 0.5f);
        _shoulderWide = Mathf.Abs(At(_lArm.upper).x - At(_rArm.upper).x) * 0.5f;
        _standing = _ankle + _shin + _thigh + Mathf.Abs(hips.y - At(_lLeg.upper).y);

        _torso = System.Array.FindAll(new[] { _spine, _chest, _upperChest }, b => b != null);
        _all = System.Array.FindAll(new[] { _hips, _spine, _chest, _upperChest, _neck, _head, _lShoulder, _rShoulder, _lToes, _rToes,
            _lArm.upper, _lArm.lower, _lArm.end, _rArm.upper, _rArm.lower, _rArm.end, _lLeg.upper, _lLeg.lower, _lLeg.end, _rLeg.upper, _rLeg.lower, _rLeg.end }, b => b != null);
        _loose = System.Array.FindAll(_hips.t.GetComponentsInChildren<Transform>(true), t => !System.Array.Exists(_all, b => b.t == t));
        _looseFrom = new Quaternion[_loose.Length];
        Ready = true;
    }

    // ─────────────────────────── where am I lying? ───────────────────────────

    /// <summary>Lying on the back (or closer to that than to face down).</summary>
    public bool FaceUp => (Turn(_hips) * Vector3.forward + Turn(_torso[^1]) * Vector3.forward).y > 0f;

    /// <summary>The way you'll face when you stand up from how you're lying: past your head, or past your feet from your back.</summary>
    public Vector3 StandDirection
    {
        get
        {
            Vector3 along = Vector3.ProjectOnPlane(_head.t.position - _hips.t.position, Vector3.up);
            if (along.sqrMagnitude < 0.01f) return Vector3.ProjectOnPlane(_root.forward, Vector3.up).normalized;
            return (FaceUp ? -along : along).normalized;
        }
    }

    static Quaternion Turn(Bone b) => b.t.rotation * Quaternion.Inverse(b.rest);

    /// <summary>Start from the pose the bones are in now. False if the body is already upright (nothing to do).</summary>
    public bool Begin(float seconds, float drunk)
    {
        Playing = false;
        if (!Ready) return false;
        _ground = Ground(_hips.t.position, _root.position.y, 1.2f);
        if (_hips.t.position.y - _ground > _standing * 0.75f) return false;
        _faceUp = FaceUp;
        Vector3 way = StandDirection;
        _yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
        _hipsFrom = _hips.t.position;
        _spot = new Vector3(_hipsFrom.x, _ground, _hipsFrom.z);
        foreach (var b in _all) { b.captured = b.t.rotation; b.twist = Quaternion.identity; }
        for (int i = 0; i < _loose.Length; i++) _looseFrom[i] = _loose[i].localRotation;
        foreach (var m in new[] { _lArm, _rArm, _lLeg, _rLeg })
        {
            m.from = m.end.t.position;
            Vector3 root = m.upper.t.position, bend = Vector3.ProjectOnPlane(m.lower.t.position - root, m.from - root);
            m.fromPole = bend.magnitude > 0.03f ? bend.normalized : Turn(m.upper) * m.restBend;
        }
        _seconds = Mathf.Max(0.3f, seconds); _drunk = drunk; _seed = Random.value * 50f;
        _t = 0f; _first = true;
        WriteKeys();
        return Playing = true;
    }

    public void Stop() => Playing = false;

    // ─────────────────────────── the poses ───────────────────────────

    void WriteKeys()
    {
        float r = _thigh + _shin, w = _hipWide + 0.03f, s = _shoulderWide, knee = _ankle + _shin, h = _standing;
        float[] Key(Vector3 hip, float hipPitch, float chest, float head, Vector3 handL, Vector3 handR, float plantL, float plantR,
            Vector3 footL, Vector3 footR, float heelL, float heelR, Vector3 kneeWay, Vector3 elbowWay)
        {
            var k = new float[Channels];
            void V(int at, Vector3 v) { k[at] = v.x; k[at + 1] = v.y; k[at + 2] = v.z; }
            V(HipX, hip); k[HipPitch] = hipPitch; k[ChestPitch] = chest; k[HeadPitch] = head;
            V(HandL, handL); V(HandR, handR); k[PlantL] = plantL; k[PlantR] = plantR;
            V(FootL, footL); V(FootR, footR); k[HeelL] = heelL; k[HeelR] = heelR;   // foot height = clearance; the heel's own is added later
            V(KneeL, new Vector3(-kneeWay.x, kneeWay.y, kneeWay.z)); V(KneeR, kneeWay);
            V(ElbowL, new Vector3(-elbowWay.x, elbowWay.y, elbowWay.z)); V(ElbowR, elbowWay);
            return k;
        }
        Vector3 P(float x, float y, float z) => new(x, y, z);

        if (_faceUp)
        {
            _times = new[] { 0.17f, 0.36f, 0.52f, 0.67f, 0.85f };
            _keys = new[]
            {
                // knees up, head off the floor, hands beside the hips
                Key(P(0, .12f, 0), -82, -66, -32, P(-s - .14f, 0, -.14f), P(s + .14f, 0, -.14f), 1, 1, P(-w - .03f, 0, r * .74f), P(w + .03f, 0, r * .7f), 0, 0, P(.15f, 1, .2f), P(.7f, -.2f, -.8f)),
                // sitting, propped on both hands behind
                Key(P(0, .12f, 0), -36, -26, 0, P(-s - .1f, 0, -.32f), P(s + .1f, 0, -.32f), 1, 1, P(-w - .03f, 0, r * .6f), P(w + .03f, 0, r * .56f), 0, 0, P(.2f, 1, .2f), P(.4f, .1f, -1)),
                // feet in, arms swing forward for momentum
                Key(P(0, .17f, .04f), 12, 34, 8, P(-s - .04f, .5f, .5f), P(s + .02f, .42f, .52f), 0, 0, P(-w - .02f, 0, r * .42f), P(w + .02f, 0, r * .34f), 0, 0, P(.3f, 1, .5f), P(.7f, -.6f, -.3f)),
                // squat
                Key(P(0, h * .42f, -.03f), 38, 52, 14, P(-s - .08f, .4f, .46f), P(s + .06f, .36f, .44f), 0, 0, P(-w, 0, .18f), P(w, 0, .1f), 10, 16, P(.3f, .2f, 1), P(.8f, -.4f, -.4f)),
                // hands on knees
                Key(P(0, h * .77f, -.08f), 40, 46, 16, P(-w - .03f, knee + .1f, .24f), P(w + .03f, knee + .1f, .2f), 0, 0, P(-w, 0, .12f), P(w, 0, .06f), 0, 0, P(.15f, 0, 1), P(.9f, 0, -.5f)),
            };
        }
        else
        {
            float reach = _torsoLength * 0.84f, back = -.26f;
            _times = new[] { 0.15f, 0.34f, 0.51f, 0.65f, 0.85f };
            _keys = new[]
            {
                // hands under the shoulders, toes tucked, head up
                Key(P(0, .13f, 0), 88, 80, 38, P(-s - .1f, 0, reach), P(s + .1f, 0, reach), 1, 1, P(-w, 0, -r * .96f), P(w, 0, -r * .96f), 74, 74, P(.2f, -1, .1f), P(.7f, .7f, -.5f)),
                // hands and knees
                Key(P(0, _thigh + .07f, back), 84, 80, 34, P(-s - .07f, 0, reach), P(s + .07f, 0, reach), 1, 1, P(-w, 0, back - _shin * .93f), P(w, 0, back - _shin * .93f), 72, 72, P(.05f, -.3f, 1), P(.6f, .1f, -1)),
                // right foot comes through, left hand still down
                Key(P(-.03f, _thigh + .08f, back - .02f), 74, 76, 22, P(-s - .05f, 0, reach - .04f), P(w + .06f, knee * .8f, .1f), 1, 0, P(-w, 0, back - _shin * .93f), P(w + .04f, .07f, back + _thigh * .5f), 72, 24, P(.2f, .1f, 1), P(.7f, 0, -.7f)),
                // down on one knee
                Key(P(0, _thigh + .1f, back - .02f), 24, 36, 12, P(-s - .16f, h * .52f, .06f), P(w + .04f, knee + .08f, back + _thigh * .85f), 0, 0, P(-w, 0, back - _shin * .9f), P(w + .02f, 0, back + _thigh * .92f), 68, 0, P(.12f, 0, 1), P(.9f, -.1f, -.5f)),
                // both feet under you, hands on knees
                Key(P(0, h * .77f, -.12f), 40, 46, 16, P(-w - .03f, knee + .1f, .1f), P(w + .03f, knee + .1f, .22f), 0, 0, P(-w, 0, -.04f), P(w + .01f, 0, back + _thigh * .9f), 0, 0, P(.15f, 0, 1), P(.9f, 0, -.5f)),
            };
        }
    }

    // How far along the poses you are. Drunk, you get to one knee, sag, and try again.
    float Along(float p)
    {
        float fumble = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 0.85f, _drunk));
        if (fumble <= 0f) return p;
        float try1 = p < 0.42f ? Hermite(p / 0.42f, 0f, 0.6f, 0.6f, 0f)
                   : p < 0.62f ? Hermite((p - 0.42f) / 0.2f, 0.6f, 0.42f, 0f, 0f)
                   : Hermite((p - 0.62f) / 0.38f, 0.42f, 1f, 0f, 0.5f);
        return Mathf.Lerp(p, try1, fumble);
    }

    static float Hermite(float x, float a, float b, float ma, float mb)
    {
        float x2 = x * x, x3 = x2 * x;
        return (2f * x3 - 3f * x2 + 1f) * a + (x3 - 2f * x2 + x) * ma + (-2f * x3 + 3f * x2) * b + (x3 - x2) * mb;
    }

    // Monotone curve through the keys: no stop at each one, and what's planted stays exactly where it is.
    void Sample(float u)
    {
        int n = _times.Length, i = 0;
        while (i < n - 2 && u > _times[i + 1]) i++;
        float span = _times[i + 1] - _times[i], x = Mathf.Clamp01((u - _times[i]) / span);
        for (int c = 0; c < Channels; c++)
        {
            float Slope(int k) => k < 0 || k >= n - 1 ? 0f : (_keys[k + 1][c] - _keys[k][c]) / (_times[k + 1] - _times[k]);
            float Tangent(int k) { float a = Slope(k - 1), b = Slope(k); return a * b <= 0f ? 0f : 2f * a * b / (a + b); }
            _pose[c] = Hermite(x, _keys[i][c], _keys[i + 1][c], Tangent(i) * span, Tangent(i + 1) * span);
        }
        // A foot that moves is picked up, not slid.
        for (int foot = FootL; foot <= FootR; foot += 3)
        {
            float dx = _keys[i + 1][foot] - _keys[i][foot], dz = _keys[i + 1][foot + 2] - _keys[i][foot + 2];
            _pose[foot + 1] += Mathf.Sin(x * Mathf.PI) * Mathf.Min(0.07f, 0.18f * Mathf.Sqrt(dx * dx + dz * dz));
        }
    }

    Vector3 V(int at) => new(_pose[at], _pose[at + 1], _pose[at + 2]);

    // ─────────────────────────── every frame, after the Animator ───────────────────────────

    /// <param name="hurry">The player is already up (a late packet): finish quickly.</param>
    public void Step(float dt, bool hurry)
    {
        if (!Playing) return;
        // Taken somewhere else halfway (a new city, a new night, sent home): just be standing there. A jump, not a
        // distance: a trip clip can leave the body metres from the root, which then walks over to it.
        if (!_first && (_root.position - _rootWas).sqrMagnitude > 2.25f) { Playing = false; return; }
        _rootWas = _root.position;
        if (!_first) _t += hurry ? Mathf.Max(dt, _seconds * dt / 0.3f) : dt;
        float p = Mathf.Clamp01(_t / _seconds), u = Along(p);
        Sample(u);
        float start = Mathf.SmoothStep(0f, 1f, p / 0.22f);              // out of the limp pose
        float end = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.78f, 1f, p));   // into the Animator's

        // What the Animator wants, before we write over it.
        Vector3 hipsTo = _hips.t.position, lhTo = _lArm.end.t.position, rhTo = _rArm.end.t.position, lfTo = _lLeg.end.t.position, rfTo = _rLeg.end.t.position;
        foreach (var b in _all) b.to = b.t.rotation;

        // The body works where it fell; by the time it stands it has met the player root, wherever that is.
        float meet = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.95f, p));
        Quaternion frame = Quaternion.Euler(0f, Mathf.LerpAngle(_yaw, _root.eulerAngles.y, meet), 0f);
        Vector3 origin = Vector3.Lerp(_spot, new Vector3(_root.position.x, _ground, _root.position.z), meet);

        float sway = _drunk * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.5f, u)) * (1f - end);
        float roll = Noise(1.1f, 0f) * 16f * sway, pitch = Noise(0.9f, 9f) * 9f * sway;
        Vector3 hip = V(HipX) + new Vector3(Noise(0.8f, 21f) * 0.12f, 0f, Noise(0.7f, 33f) * 0.06f) * sway;
        Quaternion Q(float x, float z) => frame * Quaternion.Euler(x, 0f, z);

        // ── hips and spine ──
        Quaternion hipTurn = Blend(_hips, Q(_pose[HipPitch] + pitch * 0.5f, roll * 0.6f), start, end);
        Quaternion chestTurn = Blend(_torso[^1], Q(_pose[ChestPitch] + pitch, roll), start, end);
        Quaternion headTurn = Blend(_head, Q(_pose[HeadPitch] + _drunk * 14f * (1f - end) + pitch * 1.6f, roll * 1.7f), start, end);
        _hips.t.position = Vector3.Lerp(Vector3.Lerp(_hipsFrom, origin + frame * hip, start), hipsTo, end);
        Put(_hips, hipTurn * _hips.rest, start, end);
        for (int i = 0; i < _torso.Length; i++)
            Put(_torso[i], Quaternion.Slerp(hipTurn, chestTurn, (i + 1f) / _torso.Length) * _torso[i].rest, start, end);
        if (_lShoulder != null) Put(_lShoulder, chestTurn * _lShoulder.rest, start, end);
        if (_rShoulder != null) Put(_rShoulder, chestTurn * _rShoulder.rest, start, end);
        if (_neck != null) Put(_neck, Quaternion.Slerp(chestTurn, headTurn, 0.5f) * _neck.rest, start, end);
        Put(_head, headTurn * _head.rest, start, end);

        // ── hands and feet ──
        Vector3 World(Vector3 v, float lift)
        {
            Vector3 at = origin + frame * v;
            at.y = Mathf.Lerp(at.y, Ground(at, _ground, 0.6f) + v.y, Mathf.Clamp01(1f - v.y * 4f)) + lift;
            return at;
        }
        const float wrist = 0.045f;
        Hand(_lArm, World(V(HandL), wrist * _pose[PlantL]), frame * V(ElbowL), _pose[PlantL], _restPalmL, -1f, lhTo);
        Hand(_rArm, World(V(HandR), wrist * _pose[PlantR]), frame * V(ElbowR), _pose[PlantR], _restPalmR, 1f, rhTo);
        Foot(_lLeg, _lToes, V(FootL), _pose[HeelL], frame * V(KneeL), -1f, lfTo);
        Foot(_rLeg, _rToes, V(FootR), _pose[HeelR], frame * V(KneeR), 1f, rfTo);

        void Hand(Limb arm, Vector3 target, Vector3 pole, float plant, Quaternion restPalm, float side, Vector3 to)
        {
            Reach(arm, target, pole, to, start, end);
            Quaternion loose = arm.lower.t.rotation * Quaternion.Inverse(arm.lower.rest) * arm.end.rest;
            Vector3 fingers = frame * (_faceUp ? new Vector3(side, 0f, -0.35f) : new Vector3(side * 0.3f, 0f, 1f));
            Quaternion flat = Quaternion.LookRotation(fingers, Vector3.up) * Quaternion.Inverse(restPalm) * arm.end.rest;
            arm.end.t.rotation = Quaternion.Slerp(Quaternion.Slerp(arm.end.captured, Quaternion.Slerp(loose, flat, plant), start), arm.end.to, end);
        }

        void Foot(Limb leg, Bone toes, Vector3 at, float heel, Vector3 pole, float side, Vector3 to)
        {
            float up = _ankle * Mathf.Cos(heel * Mathf.Deg2Rad) + _ball * Mathf.Sin(heel * Mathf.Deg2Rad);
            Vector3 step = Vector3.up * (0.25f * Mathf.Min(0.3f, Vector3.ProjectOnPlane(to - (origin + frame * at), Vector3.up).magnitude) * Mathf.Sin(end * Mathf.PI));
            Reach(leg, World(at, up) + step, pole, to, start, end);
            KneeOffFloor(leg, start);
            Quaternion turn = frame * Quaternion.Euler(heel, side * 9f, 0f), bent = frame * Quaternion.Euler(heel * 0.25f, side * 9f, 0f);
            leg.end.t.rotation = Quaternion.Slerp(Quaternion.Slerp(leg.end.captured, turn * leg.end.rest, start), leg.end.to, end);
            if (toes != null) toes.t.rotation = Quaternion.Slerp(Quaternion.Slerp(toes.captured, bent * toes.rest, start), toes.to, end);
        }

        for (int i = 0; i < _loose.Length; i++)
            if (_loose[i] != null) _loose[i].localRotation = Quaternion.Slerp(_looseFrom[i], _loose[i].localRotation, start);
        _first = false;
        if (p >= 1f) Playing = false;
    }

    float Noise(float speed, float row) => Mathf.PerlinNoise(_seed + _t * speed * 1.6f, row + _seed) * 2f - 1f;

    // A torso bone's turn away from the T-pose, between limp, authored and animated.
    static Quaternion Blend(Bone b, Quaternion authored, float start, float end) =>
        Quaternion.Slerp(Quaternion.Slerp(b.captured * Quaternion.Inverse(b.rest), authored, start), b.to * Quaternion.Inverse(b.rest), end);

    // On the first frame, remember what the solved pose misses of the real one (twist mostly) and let that fade.
    void Put(Bone b, Quaternion solved, float start, float end)
    {
        if (_first) b.twist = Quaternion.Inverse(solved) * b.captured;
        b.t.rotation = Quaternion.Slerp(solved * Quaternion.Slerp(b.twist, Quaternion.identity, start), b.to, Mathf.InverseLerp(0.5f, 1f, end));
    }

    void Reach(Limb m, Vector3 target, Vector3 pole, Vector3 to, float start, float end)
    {
        Vector3 root = m.upper.t.position;
        target = Vector3.Lerp(Vector3.Lerp(m.from, target, start), to, end);
        pole = Vector3.Slerp(m.fromPole, pole.normalized, start);
        if (end > 0f) pole = Vector3.Slerp(pole, m.upper.to * Quaternion.Inverse(m.upper.rest) * m.restBend, end);
        Vector3 line = target - root;
        float d = Mathf.Clamp(line.magnitude, Mathf.Abs(m.a - m.b) + 0.02f, (m.a + m.b) * 0.998f);
        Vector3 way = line.sqrMagnitude > 1e-6f ? line.normalized : Vector3.down;
        Vector3 bend = Vector3.ProjectOnPlane(pole, way);
        if (bend.sqrMagnitude < 1e-4f) bend = Vector3.ProjectOnPlane(m.upper.t.rotation * Quaternion.Inverse(m.upper.rest) * m.restBend, way);
        bend.Normalize();
        float along = (m.a * m.a - m.b * m.b + d * d) / (2f * d);
        Vector3 joint = way * along + bend * Mathf.Sqrt(Mathf.Max(0f, m.a * m.a - along * along));
        Vector3 hinge = Vector3.Cross(bend, way), lower = way * d - joint;
        Put(m.upper, Quaternion.LookRotation(joint, Vector3.Cross(joint, hinge)) * Quaternion.Inverse(m.restUpper) * m.upper.rest, start, end);
        Put(m.lower, Quaternion.LookRotation(lower, Vector3.Cross(lower, hinge)) * Quaternion.Inverse(m.restLower) * m.lower.rest, start, end);
    }

    // Between the pose somebody lies in and the first key a knee can swing through the floor, more so on long legs.
    // Near the ground the knee is slowed down instead of stopped (so nothing kinks), the thigh lifts by that much and
    // the shin is aimed back at where the ankle was. Eased in with the pose: a body lying with a knee in the ground doesn't jump.
    void KneeOffFloor(Limb leg, float start)
    {
        const float sink = 0.02f, band = 0.07f;
        Vector3 hip = leg.upper.t.position, knee = leg.lower.t.position, ankle = leg.end.t.position;
        float low = Ground(knee, _ground, 0.6f) - sink;
        if (knee.y >= low + band) return;
        Vector3 thigh = knee - hip;
        float length = thigh.magnitude;
        if (length < 1e-4f) return;
        float height = low + band * Mathf.Exp((knee.y - low) / band - 1f);
        float now = Mathf.Acos(Mathf.Clamp(thigh.y / length, -1f, 1f)), want = Mathf.Acos(Mathf.Clamp((height - hip.y) / length, -1f, 1f));
        Vector3 axis = Vector3.Cross(thigh, Vector3.up);
        if (now <= want || axis.sqrMagnitude < 1e-8f) return;
        leg.upper.t.rotation = Quaternion.AngleAxis((now - want) * Mathf.Rad2Deg * Mathf.SmoothStep(0f, 1f, start), axis.normalized) * leg.upper.t.rotation;
        knee = leg.lower.t.position;
        leg.lower.t.rotation = Quaternion.FromToRotation(leg.end.t.position - knee, ankle - knee) * leg.lower.t.rotation;
    }

    // The solid ground under a point (never a person or a loose prop), or the fallback if there's a drop or a wall there.
    float Ground(Vector3 at, float fallback, float range)
    {
        float top = Mathf.Max(at.y, fallback) + 0.35f, best = float.MinValue;
        int n = Physics.RaycastNonAlloc(new Vector3(at.x, top, at.z), Vector3.down, _hits, range + 0.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (_hits[i].rigidbody == null && _hits[i].normal.y > 0.6f) best = Mathf.Max(best, _hits[i].point.y);
        return Mathf.Abs(best - fallback) < 0.35f || range > 1f && best > float.MinValue ? best : fallback;
    }
}
