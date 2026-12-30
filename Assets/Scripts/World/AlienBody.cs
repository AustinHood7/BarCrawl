using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How an alien moves. No clips: every frame the pose is worked out from where the body is going, so the feet never
/// slide and it fits under whatever is above it. Purely local and visual. Whoever owns the creature moves this
/// transform (a path, an eased network position); the body reads its own speed off that and does the rest:
/// feet that step and stay planted (<see cref="Stepped"/>), hips that sink when the legs can't reach, a hunch that
/// deepens under a low ceiling (<see cref="Tall"/>, capped by the room above), a head that follows <see cref="Look"/>
/// with sudden tilts, long arms that hang and swing or go for <see cref="Grab"/> (<see cref="Reach"/>), and
/// <see cref="Unfold"/>: rising out of a curl the size of a person.
/// The skeleton is its own (ArtSource/Alien/build.py): the leg stands on the ball of the foot, so "Foot" is the long
/// bone up to the raised heel. All lengths are measured from the rig, in the root's own space.
/// </summary>
[DefaultExecutionOrder(120)]
public sealed class AlienBody : MonoBehaviour
{
    [Header("Stance: curled / crawling / stalking / full height")]
    [SerializeField] Vector4 hipHeight = new(.62f, .78f, 1.36f, 1.58f);
    [SerializeField] Vector4 hunch = new(98f, 84f, 36f, 6f);
    [Tooltip("Degrees the neck bends back against the hunch, so it keeps looking ahead.")]
    [SerializeField] Vector4 neckBack = new(-20f, 44f, 28f, 4f);
    [Tooltip("How tall it stands at each of the four, measured by the Alien Review.")]
    [SerializeField] Vector4 topAt = new(1.61f, 2.17f, 3.3f, 3.62f);
    [Header("Gait")]
    [Tooltip("Half the distance between the feet, standing and at a run.")]
    [SerializeField] Vector2 track = new(.34f, .2f);
    [Tooltip("Metres a full cycle covers: this, plus this for every m/s.")]
    [SerializeField] Vector2 strideAt = new(1.1f, .5f);
    [Tooltip("Share of the cycle a foot is in the air, walking and running.")]
    [SerializeField] Vector2 airShare = new(.38f, .6f);
    [SerializeField] Vector2 stepHeight = new(.2f, .34f);
    [SerializeField] float runSpeed = 5.5f;
    [SerializeField] float toeOut = 11f;
    [Header("Upper body")]
    [SerializeField] float headTurn = 115f;
    [SerializeField] float armSwing = .32f;
    [SerializeField] LayerMask ground = Physics.DefaultRaycastLayers;

    /// <summary>World point the head follows (null = the way it's going).</summary>
    public Vector3? Look;
    /// <summary>World point the hands go for while <see cref="Reach"/> is up.</summary>
    public Vector3? Grab;
    /// <summary>0 curled up inside a skin, .5 crawling under a doorway, .8 stalking, 1 drawn up to its full 3.5 m.</summary>
    public float Tall = .8f;
    /// <summary>0..1: arms out for <see cref="Grab"/>.</summary>
    public float Reach;
    /// <summary>Degrees the head is laid on one side (null = now and then, by itself).</summary>
    public float? Cock;
    /// <summary>It has somebody by a limb: the right hand stays low beside it, closed (<see cref="Hand"/> is where).</summary>
    public bool Hauling;
    /// <summary>A foot came down: where, and how hard (0..1).</summary>
    public event Action<Vector3, float> Stepped;

    public float Speed => _vel.magnitude;
    /// <summary>Top of its head, metres above its feet.</summary>
    public float Height => (_headEnd.position.y - transform.position.y) / Mathf.Max(.01f, transform.lossyScale.y);
    public Vector3 Eyes => _head.T.position + _head.T.rotation * Quaternion.Inverse(_head.Rest) * new Vector3(0f, .17f, .2f) * transform.lossyScale.y;
    public Vector3 Hand(bool right) => (right ? _arms[0] : _arms[1]).Hand.T.position;
    public bool Unfolding => _unfold < 1f;
    /// <summary>Is that foot on the ground, and where is the ball of it (world).</summary>
    public bool Standing(bool right) => !(right ? _legs[0] : _legs[1]).Air;
    public Vector3 Ball(bool right) => (right ? _legs[0] : _legs[1]).Toes.T.position;
    /// <summary>Furthest a foot has been from the ground it stands on, and the worst overstretch of a leg, since the last call.</summary>
    public (float slip, float stretch) Faults() { var f = (_slip, _stretch); _slip = _stretch = 0f; return f; }

    sealed class Joint
    {
        public Transform T; public Quaternion Local, Rest, Parent; public Vector3 At;
        public Joint(Transform t, Transform root)
        {
            T = t; Local = t.localRotation;
            Rest = Quaternion.Inverse(root.rotation) * t.rotation;
            Parent = Quaternion.Inverse(root.rotation) * t.parent.rotation;
            At = root.InverseTransformPoint(t.position);
        }
        /// <summary>Turned by q, given in the body's axes, from how it sits on its parent at rest.</summary>
        public void Turn(Quaternion q) => T.localRotation = Quaternion.Inverse(Parent) * q * Parent * Local;
        /// <summary>Its rest pose turned by q in the body's axes, whatever its parent does.</summary>
        public void Set(Quaternion root, Quaternion q) => T.rotation = root * q * Rest;
    }

    sealed class Leg
    {
        public float Side, Start, A, B, Pad;
        public Joint Upper, Lower, Foot, Toes;
        public Vector3 Meta, FromHips;
        public Quaternion UpperInv, LowerInv;
        public Vector3 Planted, From, Now; public float Yaw, FromYaw, YawNow, S, Heel;
        public bool Air;
    }

    sealed class Arm
    {
        public float Side, A, B;
        public Joint Shoulder, Upper, Lower, Hand;
        public Quaternion UpperInv, LowerInv;
        public Joint[][] Fingers; public Vector3[] Curl;
        public Vector3 At, Vel; public bool Placed;
        public float[] Twitch = new float[3];
    }

    readonly List<Joint> _all = new();
    readonly Leg[] _legs = new Leg[2];
    readonly Arm[] _arms = new Arm[2];
    readonly RaycastHit[] _hits = new RaycastHit[12];
    readonly System.Random _dice = new(7411);
    readonly Vector3[] _ball = new Vector3[2], _hock = new Vector3[2];
    readonly Quaternion[] _footRot = new Quaternion[2];
    readonly Joint[] _necks = new Joint[3];
    static readonly float[] NeckShare = { .3f, .5f, 1f };
    static readonly Vector4 HeelAt = new(-38f, -26f, 0f, 14f);
    Joint _hips, _spine, _chest, _upper, _neck, _neck1, _head;
    Transform _headEnd;
    Vector3 _lastPos, _vel, _gaze;
    float _haul;
    float _phase, _tall = .8f, _tallVel, _hipY, _hipVel, _room = 1f, _nextRoom, _unfold = 1f, _unfoldTime = 1f, _scale = 1f;
    float _tilt, _tiltNow, _nextTilt, _breath, _slip, _stretch, _time, _lean, _leanVel;
    bool _wasMoving, _bound;

    void Awake() => Bind();

    void Bind()
    {
        if (_bound) return;
        _bound = true;
        _scale = transform.localScale.x;
        var map = new Dictionary<string, Transform>();
        foreach (var t in GetComponentsInChildren<Transform>(true)) map[t.name] = t;
        Joint J(string name)
        {
            if (!map.TryGetValue(name, out var t)) throw new MissingReferenceException("AlienBody: no bone " + name);
            var j = new Joint(t, transform); _all.Add(j); return j;
        }
        _hips = J("Hips"); _spine = J("Spine"); _chest = J("Chest"); _upper = J("UpperChest");
        _neck = J("Neck"); _neck1 = J("Neck1"); _head = J("Head"); _headEnd = map["HeadEnd"];
        _necks[0] = _neck; _necks[1] = _neck1; _necks[2] = _head;
        for (int i = 0; i < 2; i++)
        {
            string s = i == 0 ? "Right" : "Left";
            var l = _legs[i] = new Leg { Side = i == 0 ? 1f : -1f, Start = i * .5f, Upper = J(s + "UpperLeg"), Lower = J(s + "LowerLeg"), Foot = J(s + "Foot"), Toes = J(s + "Toes") };
            Vector3 up = l.Lower.At - l.Upper.At, low = l.Foot.At - l.Lower.At;
            l.A = up.magnitude; l.B = low.magnitude;
            Vector3 plane = Vector3.Cross(up, low).normalized;
            l.UpperInv = Quaternion.Inverse(Quaternion.LookRotation(up, plane)); l.LowerInv = Quaternion.Inverse(Quaternion.LookRotation(low, plane));
            l.Meta = l.Foot.At - l.Toes.At; l.Pad = l.Toes.At.y; l.FromHips = l.Upper.At - _hips.At;

            var a = _arms[i] = new Arm { Side = l.Side, Shoulder = J(s + "Shoulder"), Upper = J(s + "UpperArm"), Lower = J(s + "LowerArm"), Hand = J(s + "Hand") };
            up = a.Lower.At - a.Upper.At; low = a.Hand.At - a.Lower.At;
            a.A = up.magnitude; a.B = low.magnitude;
            plane = Vector3.Cross(up, low).normalized;
            a.UpperInv = Quaternion.Inverse(Quaternion.LookRotation(up, plane)); a.LowerInv = Quaternion.Inverse(Quaternion.LookRotation(low, plane));
            string[] f = { "In", "Mid", "Out" };
            a.Fingers = new Joint[3][]; a.Curl = new Vector3[3];
            for (int k = 0; k < 3; k++)
            {
                a.Fingers[k] = new[] { J($"{s}Finger{f[k]}1"), J($"{s}Finger{f[k]}2"), J($"{s}Finger{f[k]}3") };
                Vector3 tip = transform.InverseTransformPoint(map[$"{s}Finger{f[k]}Tip"].position);
                // A finger closes the way its claw already curves.
                a.Curl[k] = Vector3.Cross(a.Fingers[k][2].At - a.Fingers[k][1].At, tip - a.Fingers[k][2].At).normalized;
            }
        }
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            r.rootBone = _hips.T; r.updateWhenOffscreen = false;
            r.localBounds = new Bounds(Vector3.zero, Vector3.one * 6f);     // it reaches a long way from its hips
        }
        _hipY = hipHeight.z;
        Replant();
    }

    /// <summary>Put it somewhere at once, feet under it.</summary>
    public void Place(Vector3 position, float yaw)
    {
        Bind();
        transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        Replant();
    }

    void Replant()
    {
        _lastPos = transform.position; _vel = Vector3.zero; _gaze = transform.forward;
        float yaw = transform.eulerAngles.y;
        foreach (var l in _legs)
        {
            l.Planted = l.Now = Ground(transform.TransformPoint(new Vector3(l.Side * track.x, 0f, 0f)));
            l.Yaw = l.YawNow = yaw + l.Side * toeOut; l.Air = false; l.Heel = 0f;
        }
        foreach (var a in _arms) a.Placed = false;
    }

    /// <summary>Curl up as small as a person and rise out of it over this many seconds.</summary>
    public void Unfold(float seconds = 2.6f)
    {
        Bind();
        _unfold = 0f; _unfoldTime = Mathf.Max(.2f, seconds); _tall = 0f; _tallVel = 0f; _hipY = hipHeight.x;
        foreach (var a in _arms) a.Placed = false;
        Pose(0f);
    }

    static float Key(float h, Vector4 k) => h < .5f ? Mathf.Lerp(k.x, k.y, h / .5f) : h < .8f ? Mathf.Lerp(k.y, k.z, (h - .5f) / .3f) : Mathf.Lerp(k.z, k.w, (h - .8f) / .2f);

    /// <summary>How tall it may stand (0..1) to stay under this many metres.</summary>
    float TallFor(float metres)
    {
        if (metres >= topAt.w) return 1f;
        if (metres >= topAt.z) return Mathf.Lerp(.8f, 1f, Mathf.InverseLerp(topAt.z, topAt.w, metres));
        if (metres >= topAt.y) return Mathf.Lerp(.5f, .8f, Mathf.InverseLerp(topAt.y, topAt.z, metres));
        return Mathf.Lerp(0f, .5f, Mathf.InverseLerp(topAt.x, topAt.y, metres));
    }

    Vector3 Ground(Vector3 p)
    {
        float s = transform.lossyScale.y;
        int n = Physics.RaycastNonAlloc(p + Vector3.up * 1.1f * s, Vector3.down, _hits, 2.4f * s, ground, QueryTriggerInteraction.Ignore);
        float best = float.MinValue;
        for (int i = 0; i < n; i++)
            if (_hits[i].collider.attachedRigidbody == null && _hits[i].point.y > best) best = _hits[i].point.y;
        p.y = best > float.MinValue ? best : transform.position.y;
        return p;
    }

    void Room()
    {
        // What's overhead: an awning, a doorway, a ceiling. It folds itself under.
        float s = transform.lossyScale.y;
        float top = float.MaxValue;
        // Over its head, and where its head will be in a moment: it has to be down before it gets there.
        for (int k = 0; k < 3; k++)
        {
            Vector3 from = transform.position + transform.forward * ((.1f + k * (.45f + Speed * .4f)) * s) + Vector3.up * (.9f * s);
            int n = Physics.SphereCastNonAlloc(from, .22f * s, Vector3.up, _hits, 3.2f * s, ground, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (_hits[i].collider.attachedRigidbody == null && _hits[i].distance > 0f) top = Mathf.Min(top, .9f + (_hits[i].distance + .22f * s) / s);
        }
        _room = top == float.MaxValue ? 1f : TallFor(top - .15f);
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt > 0f) Pose(dt);
    }

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    void Pose(float dt)
    {
        _time += dt;
        Quaternion rootRot = transform.rotation;
        float yaw = transform.eulerAngles.y;

        // ── how it's moving ──
        Vector3 pos = transform.position;
        if (dt > 0f)
        {
            Vector3 raw = (pos - _lastPos) / dt; raw.y = 0f;
            if (raw.sqrMagnitude > 900f) { Replant(); raw = Vector3.zero; }
            _vel = Vector3.Lerp(_vel, raw, 1f - Mathf.Exp(-10f * dt));
        }
        _lastPos = pos;
        float speed = _vel.magnitude, run = Mathf.InverseLerp(1.2f, runSpeed, speed);
        bool moving = speed > .18f;

        // ── how tall ──
        if (Time.time >= _nextRoom) { _nextRoom = Time.time + .15f; Room(); }
        float want = Mathf.Min(Mathf.Min(Tall, _room), Mathf.Lerp(1f, .74f, run));
        float fold = 0f, spread = 0f, shudder = 0f;
        if (_unfold < 1f)
        {
            _unfold = Mathf.Min(1f, _unfold + dt / _unfoldTime);
            float u = _unfold;
            // Up out of the curl, past where it will settle, arms flung wide on the way.
            want = Mathf.Min(_room, u < .62f ? Mathf.Lerp(0f, .62f, Smooth(u / .62f)) : Mathf.Lerp(.62f, 1f, Smooth((u - .62f) / .22f)));
            fold = 1f - Smooth((u - .3f) / .28f);
            spread = Smooth((u - .42f) / .2f) * (1f - Smooth((u - .78f) / .22f));
            shudder = 1f - Smooth((u - .5f) / .5f);
            transform.localScale = Vector3.one * (_scale * Mathf.Lerp(.6f, 1f, Smooth(u / .55f)));
            _tall = Mathf.MoveTowards(_tall, want, dt * 3f);
        }
        else _tall = Mathf.SmoothDamp(_tall, want, ref _tallVel, .28f, 10f, dt > 0f ? dt : .016f);
        float tall = _tall;

        foreach (var j in _all) j.T.localRotation = j.Local;

        // ── feet ──
        float stride = strideAt.x + strideAt.y * speed;
        float cycle = Mathf.Min(stride / Mathf.Max(speed, .05f), 1.9f);
        float air = Mathf.Lerp(airShare.x, airShare.y, run);
        float half = Mathf.Lerp(track.x, track.y, Mathf.Max(run, moving ? .45f : 0f)) * Mathf.Lerp(.8f, 1f, tall);
        bool anyAir = _legs[0].Air || _legs[1].Air, advance = true;
        Vector3 Home(Leg l, float ahead) => transform.TransformPoint(new Vector3(l.Side * half, 0f, 0f)) + _vel * ahead;
        if (!moving && !anyAir)
        {
            // Standing: only step to get a foot back under itself.
            float worst = 0f; Leg who = null;
            foreach (var l in _legs)
            {
                Vector3 off = l.Planted - Home(l, 0f); off.y = 0f;
                float e = Mathf.Max(off.magnitude / (.26f * transform.lossyScale.y), Mathf.Abs(Mathf.DeltaAngle(l.Yaw, yaw + l.Side * toeOut)) / 40f);
                if (e > worst) { worst = e; who = l; }
            }
            if (worst > 1f) _phase = who.Start; else advance = false;
        }
        else if (moving && !_wasMoving && !anyAir)
        {
            // Setting off: the foot that is furthest behind goes first.
            Vector3 way = _vel.normalized;
            _phase = Vector3.Dot(_legs[0].Planted - pos, way) < Vector3.Dot(_legs[1].Planted - pos, way) ? _legs[0].Start : _legs[1].Start;
        }
        _wasMoving = moving;
        if (!moving) { cycle = 1.05f; air = .4f; }
        float before = _phase;
        if (advance && dt > 0f) _phase = Mathf.Repeat(_phase + dt / cycle, 1f);
        foreach (var l in _legs)
        {
            float s = Mathf.Repeat(_phase - l.Start, 1f) / air;
            bool up = advance && s < 1f;
            if (up && !l.Air)
            {
                // Only leave the ground at the start of the window, never halfway through it.
                if (Mathf.Repeat(before - l.Start, 1f) / air < 1f && dt > 0f && before != _phase && s > .25f) up = false;
                else { l.Air = true; l.From = l.Planted; l.FromYaw = l.Yaw; }
            }
            if (l.Air)
            {
                float left = Mathf.Max(0f, 1f - s) * air * cycle;
                Vector3 to = Ground(Home(l, left + (moving ? (1f - air) * cycle * .5f : 0f)));
                float toYaw = yaw + l.Side * toeOut;
                if (!up || s >= 1f)
                {
                    l.Air = false; l.Planted = l.Now = to; l.Yaw = l.YawNow = toYaw; l.S = 1f;
                    Stepped?.Invoke(to, Mathf.Lerp(.35f, 1f, run));
                }
                else
                {
                    float e = Smooth(s);
                    Vector3 p = Vector3.Lerp(l.From, to, e);
                    p.y = Mathf.Lerp(l.From.y, to.y, e) + Mathf.Lerp(stepHeight.x, stepHeight.y, run) * transform.lossyScale.y * Mathf.Sin(Mathf.PI * s);
                    l.Now = p; l.YawNow = Mathf.LerpAngle(l.FromYaw, toYaw, e); l.S = s;
                }
            }
            else { l.Now = l.Planted; l.YawNow = l.Yaw; l.S = 1f; }
        }

        // ── hips ──
        float upright = Key(tall, hunch) + run * 10f, pitch = upright + _lean;
        Vector3[] ball = _ball, hock = _hock;
        Quaternion[] footRot = _footRot;
        float ahead = 0f;
        for (int i = 0; i < 2; i++)
        {
            var l = _legs[i];
            ball[i] = transform.InverseTransformPoint(l.Now) + Vector3.up * l.Pad;
            ahead += ball[i].z * l.Side;
        }
        float sway = 0f;
        if (_legs[0].Air != _legs[1].Air) sway = (_legs[0].Air ? -1f : 1f) * .08f * Mathf.Sin(Mathf.PI * (_legs[0].Air ? _legs[0].S : _legs[1].S)) * (1f - run * .6f);
        float twist = -9f * Mathf.Clamp(ahead / 1.2f, -1f, 1f);
        Quaternion pelvis = Quaternion.Euler(pitch * .22f, twist, -sway * 30f);
        Vector3 hips = new(_hips.At.x + sway, Key(tall, hipHeight), _hips.At.z - Mathf.Sin(upright * Mathf.Deg2Rad) * .24f + run * .1f + _lean * .004f);
        float low = hips.y;
        for (int i = 0; i < 2; i++)
        {
            var l = _legs[i];
            float behind = (hips.z + l.FromHips.z) - ball[i].z;
            float heel = Mathf.Lerp(2f, 58f, Mathf.InverseLerp(-.25f, .95f, behind)) + Key(tall, HeelAt);
            if (l.Air) heel += 24f * Mathf.Sin(Mathf.PI * l.S);
            l.Heel = dt > 0f ? Mathf.Lerp(l.Heel, heel, 1f - Mathf.Exp(-22f * dt)) : heel;
            footRot[i] = Quaternion.Euler(0f, Mathf.DeltaAngle(yaw, l.YawNow), 0f) * Quaternion.AngleAxis(l.Heel, Vector3.right);
            hock[i] = ball[i] + footRot[i] * l.Meta;
            // The hips come down as far as the shorter leg needs.
            Vector3 joint = hips + pelvis * l.FromHips;
            float flat = new Vector2(joint.x - hock[i].x, joint.z - hock[i].z).magnitude, reach = (l.A + l.B) * .985f;
            float top = hock[i].y + Mathf.Sqrt(Mathf.Max(.03f, reach * reach - flat * flat));
            if (!l.Air || l.S > .7f) low = Mathf.Min(low, top - (joint.y - hips.y));
        }
        _hipY = dt > 0f ? Mathf.SmoothDamp(_hipY, low, ref _hipVel, .06f, 20f, dt) : low;
        hips.y = Mathf.Min(_hipY, low);
        if (shudder > 0f) hips += new Vector3(Mathf.PerlinNoise(_time * 23f, 1f) - .5f, 0f, Mathf.PerlinNoise(_time * 19f, 7f) - .5f) * (.07f * shudder);
        _hips.T.position = transform.TransformPoint(hips);
        _hips.Set(rootRot, pelvis);

        // ── spine ──
        _breath += dt * (1.7f + run * 5f);
        float breath = Mathf.Sin(_breath);
        float rest = pitch * .78f, counter = -twist * 1.5f;
        float quake = shudder * (Mathf.PerlinNoise(_time * 31f, 3f) - .5f) * 16f;
        _spine.Turn(Quaternion.Euler(rest * .36f + quake, counter * .3f, sway * 12f));
        _chest.Turn(Quaternion.Euler(rest * .38f + breath * 1.4f - quake, counter * .4f, sway * 10f));
        _upper.Turn(Quaternion.Euler(rest * .26f + breath * 1.1f, counter * .3f, 0f));
        float back = Key(tall, neckBack);
        _neck.Turn(Quaternion.Euler(-back * .45f, 0f, 0f));
        _neck1.Turn(Quaternion.Euler(-back * .35f, 0f, 0f));
        _head.Turn(Quaternion.Euler(-back * .2f, 0f, 0f));

        // ── head ──
        Vector3 eye = _head.T.position;
        Vector3 wish = Look.HasValue && fold < .5f ? (Look.Value - eye).normalized : (transform.forward + Vector3.down * .12f).normalized;
        _gaze = dt > 0f ? Vector3.Slerp(_gaze, wish, 1f - Mathf.Exp(-9f * dt)).normalized : wish;
        if (_time >= _nextTilt)
        {
            // Now and then the head drops onto one shoulder, all at once.
            _nextTilt = _time + Mathf.Lerp(.5f, 3.6f, (float)_dice.NextDouble());
            _tilt = _dice.NextDouble() < .45 ? 0f : Mathf.Lerp(12f, 30f, (float)_dice.NextDouble()) * (_dice.Next(2) * 2 - 1);
        }
        _tiltNow = dt > 0f ? Mathf.Lerp(_tiltNow, Cock ?? _tilt, 1f - Mathf.Exp(-26f * dt)) : _tilt;
        float[] share = NeckShare;
        Joint[] necks = _necks;
        for (int i = 0; i < 3; i++)
        {
            Vector3 facing = _head.T.rotation * Quaternion.Inverse(_head.Rest) * Vector3.forward;
            Vector3 body = rootRot * Vector3.forward;
            // Never further round than the neck goes.
            Vector3 aim = Vector3.RotateTowards(body, _gaze, headTurn * Mathf.Deg2Rad, 0f);
            necks[i].T.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(facing, aim), share[i]) * necks[i].T.rotation;
        }
        _head.T.rotation = Quaternion.AngleAxis(_tiltNow * (1f - fold), _head.T.rotation * Quaternion.Inverse(_head.Rest) * Vector3.forward) * _head.T.rotation;

        // ── legs ──
        for (int i = 0; i < 2; i++)
        {
            var l = _legs[i];
            Vector3 a = transform.InverseTransformPoint(l.Upper.T.position);
            Vector3 pole = Quaternion.Euler(0f, Mathf.DeltaAngle(yaw, l.YawNow), 0f) * new Vector3(l.Side * .5f, .1f, 1f);
            Vector3 knee = Bend(a, hock[i], l.A, l.B, pole, out Vector3 end, out Vector3 plane, out float over);
            if (!l.Air) _stretch = Mathf.Max(_stretch, over);
            l.Upper.Set(rootRot, Quaternion.LookRotation(knee - a, plane) * l.UpperInv);
            l.Lower.Set(rootRot, Quaternion.LookRotation(end - knee, plane) * l.LowerInv);
            l.Foot.Set(rootRot, footRot[i]);
            float droop = l.Air ? 30f * Mathf.Sin(Mathf.PI * l.S) : 0f;
            l.Toes.Set(rootRot, Quaternion.Euler(0f, Mathf.DeltaAngle(yaw, l.YawNow), 0f) * Quaternion.AngleAxis(droop, Vector3.right));
            if (!l.Air) _slip = Mathf.Max(_slip, (transform.InverseTransformPoint(l.Toes.T.position) - ball[i]).magnitude);
        }

        // ── arms ──
        float reachNow = Reach * (1f - fold);
        _haul = Mathf.MoveTowards(_haul, Hauling ? 1f : 0f, 3f * dt);
        float cyc = Mathf.Cos(2f * Mathf.PI * (_phase - airShare.x));     // +1 as the right foot comes down in front
        float short_ = 0f;
        for (int i = 0; i < 2; i++)
        {
            var a = _arms[i];
            a.Shoulder.Turn(Quaternion.Euler(0f, -a.Side * (reachNow * 22f + fold * 30f), a.Side * (breath * 1.5f + spread * 14f)));
            Vector3 sh = transform.InverseTransformPoint(a.Upper.T.position);
            float len = a.A + a.B;
            // Hanging: almost straight down from the shoulder, swinging against the legs, never through the floor.
            float swing = moving ? -a.Side * cyc * armSwing * Mathf.Lerp(.5f, 1.25f, run) : Mathf.Sin(_time * .7f + i * 2.1f) * .04f;
            Vector3 hang = sh + new Vector3(a.Side * .2f, -len * .93f, .16f + swing);
            float floor = .5f + .1f * Mathf.Abs(swing);
            float scrape = Mathf.Clamp01((floor - hang.y) / .5f);
            hang.y = Mathf.Max(hang.y, floor);
            hang.z += scrape * .3f;
            Vector3 target = hang;
            if (fold > 0f) target = Vector3.Lerp(target, transform.InverseTransformPoint(_upper.T.position) + new Vector3(a.Side * .1f, -.25f, .34f), fold);
            if (spread > 0f) target = Vector3.Lerp(target, sh + new Vector3(a.Side * len * .8f, len * .25f, .25f), spread);
            if (reachNow > 0f && Grab.HasValue)
            {
                // One hand for each shoulder, so they close round you instead of meeting in front of your face.
                // The wrist stops a hand's length short, so it is the claws that arrive.
                Vector3 g = transform.InverseTransformPoint(Grab.Value) + new Vector3(a.Side * .4f, a.Side > 0f ? .12f : -.06f, 0f);
                g -= (g - sh).normalized * .5f;
                Vector3 off = g - sh;
                short_ = Mathf.Max(short_, off.magnitude - len * .9f);
                if (off.magnitude > len * .96f) g = sh + off.normalized * (len * .96f);
                target = Vector3.Lerp(target, g, Smooth(reachNow));
            }
            if (i == 0 && _haul > 0f)
            {
                Vector3 g = new Vector3(Mathf.Sign(sh.x) * .5f, .6f, -.2f), off = g - sh;
                if (off.magnitude > len * .96f) g = sh + off.normalized * (len * .96f);
                target = Vector3.Lerp(target, g, Smooth(_haul));
            }
            if (!a.Placed || dt <= 0f) { a.At = target; a.Vel = Vector3.zero; a.Placed = true; }
            else a.At = Vector3.SmoothDamp(a.At, target, ref a.Vel, .11f, 30f, dt);
            Vector3 pole = Vector3.Lerp(new Vector3(a.Side * .6f, -.2f, -1f), new Vector3(a.Side * .9f, -.8f, -.25f), Mathf.Max(reachNow, spread));
            pole = Vector3.Lerp(pole, new Vector3(a.Side * 1f, -.6f, -.2f), fold);
            Vector3 elbow = Bend(sh, a.At, a.A, a.B, pole, out Vector3 wrist, out Vector3 plane, out _);
            a.Upper.Set(rootRot, Quaternion.LookRotation(elbow - sh, plane) * a.UpperInv);
            a.Lower.Set(rootRot, Quaternion.LookRotation(wrist - elbow, plane) * a.LowerInv);
            // Claws trail when the hand is near the ground, open when it goes for somebody, curl up inside the skin.
            a.Hand.Turn(Quaternion.Euler(scrape * 35f - reachNow * 18f, 0f, 0f));
            for (int k = 0; k < 3; k++)
            {
                a.Twitch[k] = Mathf.PerlinNoise(_time * (.9f + k * .37f) + i * 11f, k * 5.3f + 2f);
                float curl = Mathf.Lerp(14f + 26f * a.Twitch[k], -6f + 10f * a.Twitch[k], reachNow) + scrape * 28f + fold * 55f - spread * 22f;
                if (i == 0) curl = Mathf.Lerp(curl, 62f, _haul);
                Quaternion q = Quaternion.AngleAxis(curl, a.Curl[k]);
                a.Fingers[k][0].Turn(q); a.Fingers[k][1].Turn(Quaternion.AngleAxis(curl * .8f, a.Curl[k])); a.Fingers[k][2].Turn(Quaternion.AngleAxis(curl * .25f, a.Curl[k]));
            }
        }
        // Too far to reach standing up: it bends down over you.
        float bend = reachNow > 0f && Grab.HasValue ? Mathf.Clamp(_lean + short_ * 45f, 0f, 58f) * Smooth(reachNow) : 0f;
        _lean = dt > 0f ? Mathf.SmoothDamp(_lean, bend, ref _leanVel, .3f, 200f, dt) : _lean;
    }

    // (the lean toward whatever it reaches for is worked out at the end of Pose and used the frame after)

    /// <summary>The middle joint of a two-bone limb from a to c with its bend toward the pole; c is pulled in if it is out
    /// of reach (over = by how much). plane is the normal of the limb's plane, the same way round as a rest pose gives it.</summary>
    static Vector3 Bend(Vector3 a, Vector3 c, float la, float lb, Vector3 pole, out Vector3 end, out Vector3 plane, out float over)
    {
        Vector3 ac = c - a;
        float far = ac.magnitude, d = Mathf.Clamp(far, Mathf.Abs(la - lb) + .01f, (la + lb) * .999f);
        over = Mathf.Max(0f, far - (la + lb));
        Vector3 dir = far > 1e-5f ? ac / far : Vector3.down;
        end = a + dir * d;
        float x = (la * la - lb * lb + d * d) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(1e-6f, la * la - x * x));
        Vector3 side = Vector3.ProjectOnPlane(pole, dir);
        side = side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.Cross(dir, Vector3.right).normalized;
        plane = -Vector3.Cross(dir, side).normalized;
        return a + dir * x + side * h;
    }
}
