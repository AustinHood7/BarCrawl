using UnityEngine;

/// <summary>
/// Stylised "jelly bean" drunk character (Gang Beasts-like), built from primitives at runtime.
///
/// Style rules:
///   • One soft bean-shaped body with the face on the front: no neck, no separate head.
///     Stubby legs, floppy noodle arms, big googly eyes, beanie.
///   • Movement is a WADDLE: short quick steps, the body rolls over the stance foot, the swinging
///     leg shortens so the foot lifts. Sprinting = cartoon "arms swept back" run with a hard lean.
///   • The body is JELLY: it squashes/stretches with every step and landing, and tilts/wobbles
///     against acceleration (lags behind starts, overshoots stops and turns).
///   • Drunk: whole body tilts from the feet with balance, constant rock, droopy eyelids, red nose,
///     arms rise to balance, windmill when staggering, flail in the air, splat when falling.
///
/// Purely visual: reads PlayerController + DrunkPhysics, never touches physics.
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class DrunkBodyAnimator : MonoBehaviour
{
    [Header("Colours")]
    [SerializeField] private Color bodyColor  = new Color(0.98f, 0.45f, 0.2f);
    [SerializeField] private Color skinColor  = new Color(1f, 0.8f, 0.64f);
    [SerializeField] private Color pantsColor = new Color(0.22f, 0.3f, 0.6f);
    [SerializeField] private Color shoeColor  = new Color(0.15f, 0.12f, 0.12f);
    [SerializeField] private Color hatColor   = new Color(0.2f, 0.7f, 0.45f);
    [SerializeField] private Color drunkNoseColor = new Color(0.95f, 0.2f, 0.25f);

    [Header("Proportions")]
    [Tooltip("Distance from the collider centre down to the feet.")]
    [SerializeField] private float feetOffset = 1f;
    [SerializeField] private float legLength = 0.42f;
    [SerializeField] private float bodyHeight = 1.36f;
    [SerializeField] private float bodyWidth = 0.82f;
    [SerializeField] private float bodyDepth = 0.68f;

    [Header("Waddle (walk)")]
    [Tooltip("Distance per full step cycle (two steps). Short = quick little steps.")]
    [SerializeField] private float walkStride = 1.3f;
    [SerializeField] private float walkLegSwing = 38f;
    [Tooltip("Body roll (deg) over the stance foot.")]
    [SerializeField] private float waddle = 10f;
    [SerializeField] private float walkBounce = 0.07f;
    [SerializeField] private float walkArmSwing = 30f;
    [Tooltip("How much the swinging leg shortens (foot lift).")]
    [SerializeField, Range(0f, 0.5f)] private float footLift = 0.25f;

    [Header("Cartoon Sprint")]
    [SerializeField] private float sprintStride = 2.2f;
    [SerializeField] private float sprintLegSwing = 62f;
    [SerializeField] private float sprintWaddle = 4f;
    [SerializeField] private float sprintBounce = 0.12f;
    [Tooltip("Body forward lean (deg) at full sprint.")]
    [SerializeField] private float sprintLean = 28f;
    [Tooltip("Arms swept back (deg) at full sprint.")]
    [SerializeField] private float sprintArmSweep = 80f;
    [Tooltip("Extra arm flailing (deg) when sprinting drunk.")]
    [SerializeField] private float drunkSprintFlail = 45f;

    [Header("Jelly")]
    [SerializeField] private float soberJellyStiffness = 220f;
    [SerializeField] private float wastedJellyStiffness = 110f;
    [SerializeField, Range(0.05f, 1f)] private float jellyDamping = 0.22f;
    [Tooltip("Body tilt (deg) per m/s² of acceleration (lags starts, overshoots stops).")]
    [SerializeField] private float accelTilt = 2.2f;
    [SerializeField] private float squashPerStep = 0.07f;
    [SerializeField] private float stretchPerVerticalSpeed = 0.035f;

    [Header("Drunk Exaggeration")]
    [SerializeField] private float maxBodyLean = 40f;
    [SerializeField] private float visualSway = 8f;
    [SerializeField] private float balanceArms = 75f;
    [SerializeField] private float windmillSpeed = 1000f;
    [SerializeField, Range(0f, 1f)] private float limp = 0.35f;

    [Header("Limb Floppiness")]
    [SerializeField] private float soberArmStiffness = 260f;
    [SerializeField] private float wastedArmStiffness = 90f;
    [Tooltip("Elbows are deliberately loose so arms flop like noodles.")]
    [SerializeField] private float elbowStiffness = 60f;
    [SerializeField] private float legStiffness = 600f;

    // ── refs ──
    private PlayerController _pc;
    private DrunkPhysics _drunk;
    private Rigidbody _rb;

    // ── rig ──
    private Transform _root, _hips, _body, _legL, _legR, _armL, _armR, _foreL, _foreR;
    private Transform _pupilL, _pupilR, _lidL, _lidR, _mouth;
    private Vector3 _pupilRestL, _pupilRestR, _lidRestL, _lidRestR;
    private Material _noseMat;

    // ── state ──
    private float _phase, _moveBlend, _runBlend, _windmill, _flailTimer;
    private float _blinkTimer = 2f, _blink, _mouthOpen, _prevVy;
    private bool _wasGrounded = true, _wasFallen;
    private Vector2 _lean;
    private Vector3 _prevVel, _accelSmoothed;
    private Spring2 _jellyTilt, _armLS, _armRS;
    private Spring1 _jellyScale, _elbowL, _elbowR;
    private Spring2 _legLS, _legRS;

    struct Spring1 { public float x, v; }
    struct Spring2 { public Vector2 x, v; }

    void Awake()
    {
        _pc = GetComponent<PlayerController>();
        _drunk = GetComponent<DrunkPhysics>();
        _rb = GetComponent<Rigidbody>();

        Transform oldBody = transform.Find("Capsule");
        if (oldBody != null) oldBody.gameObject.SetActive(false);

        BuildRig();
        _jellyScale.x = 1f;
    }

    // ─────────────────────────────────────────────
    //  RIG
    // ─────────────────────────────────────────────

    void BuildRig()
    {
        Material body  = MakeMat(bodyColor);
        Material skin  = MakeMat(skinColor);
        Material pants = MakeMat(pantsColor);
        Material shoe  = MakeMat(shoeColor);
        Material hat   = MakeMat(hatColor);
        Material white = MakeMat(Color.white);
        Material black = MakeMat(new Color(0.04f, 0.04f, 0.04f));
        Material mouth = MakeMat(new Color(0.3f, 0.05f, 0.08f));
        _noseMat = MakeMat(skinColor);

        float H = bodyHeight, W = bodyWidth, D = bodyDepth, L = legLength;

        _root = Node("DrunkBody", transform, Vector3.down * feetOffset);
        _hips = Node("Hips", _root, new Vector3(0f, L, 0f));

        // Stubby legs + chunky shoes (children of hips so the waddle roll lifts the feet).
        _legL = Node("LegL", _hips, new Vector3(-0.17f, 0.04f, 0f));
        _legR = Node("LegR", _hips, new Vector3( 0.17f, 0.04f, 0f));
        foreach (var leg in new[] { _legL, _legR })
        {
            Part(PrimitiveType.Capsule, leg, new Vector3(0f, -L * 0.5f, 0f), new Vector3(0.24f, L * 0.5f, 0.24f), pants);
            Part(PrimitiveType.Sphere,  leg, new Vector3(0f, -L + 0.02f, 0.07f), new Vector3(0.27f, 0.17f, 0.36f), shoe);
        }

        // The bean: body + head in one blob. Pivot at its base so squash/stretch keeps feet planted.
        _body = Node("Body", _hips, Vector3.zero);
        Part(PrimitiveType.Capsule, _body, new Vector3(0f, H * 0.5f - 0.05f, 0f), new Vector3(W, H * 0.5f, D), body);
        Part(PrimitiveType.Capsule, _body, new Vector3(0f, 0.16f, 0f), new Vector3(W + 0.04f, 0.27f, D + 0.04f), pants); // shorts

        // Face window + features
        Vector3 fc = new Vector3(0f, H * 0.68f, D * 0.5f - 0.07f);
        Part(PrimitiveType.Sphere, _body, fc, new Vector3(0.6f, 0.52f, 0.22f), skin);
        Vector3 eyeL = fc + new Vector3(-0.125f, 0.05f, 0.06f);
        Vector3 eyeR = fc + new Vector3( 0.125f, 0.05f, 0.06f);
        Part(PrimitiveType.Sphere, _body, eyeL, Vector3.one * 0.2f, white);
        Part(PrimitiveType.Sphere, _body, eyeR, Vector3.one * 0.2f, white);
        _pupilL = Part(PrimitiveType.Sphere, _body, eyeL + new Vector3(0f, 0f, 0.085f), Vector3.one * 0.09f, black);
        _pupilR = Part(PrimitiveType.Sphere, _body, eyeR + new Vector3(0f, 0f, 0.085f), Vector3.one * 0.09f, black);
        _pupilRestL = _pupilL.localPosition;
        _pupilRestR = _pupilR.localPosition;
        _lidL = Part(PrimitiveType.Sphere, _body, eyeL + new Vector3(0f, 0.085f, 0.01f), new Vector3(0.215f, 0.11f, 0.215f), skin);
        _lidR = Part(PrimitiveType.Sphere, _body, eyeR + new Vector3(0f, 0.085f, 0.01f), new Vector3(0.215f, 0.11f, 0.215f), skin);
        _lidRestL = _lidL.localPosition;
        _lidRestR = _lidR.localPosition;
        Part(PrimitiveType.Sphere, _body, fc + new Vector3(0f, -0.07f, 0.13f), new Vector3(0.12f, 0.11f, 0.11f), _noseMat);
        _mouth = Part(PrimitiveType.Sphere, _body, fc + new Vector3(0f, -0.18f, 0.08f), new Vector3(0.2f, 0.04f, 0.07f), mouth);

        // Beanie + pom-pom
        Part(PrimitiveType.Sphere, _body, new Vector3(0f, H - 0.14f, -0.01f), new Vector3(W * 0.93f, 0.4f, D * 0.93f), hat);
        Part(PrimitiveType.Sphere, _body, new Vector3(0f, H + 0.08f, -0.03f), Vector3.one * 0.15f, hat);

        // Noodle arms: sleeve + loose forearm + mitten hand.
        _armL = Node("ArmL", _body, new Vector3(-(W * 0.5f - 0.03f), H * 0.5f, 0f));
        _armR = Node("ArmR", _body, new Vector3(  W * 0.5f - 0.03f,  H * 0.5f, 0f));
        _foreL = BuildArm(_armL, body, skin);
        _foreR = BuildArm(_armR, body, skin);
    }

    Transform BuildArm(Transform shoulder, Material sleeve, Material skin)
    {
        Part(PrimitiveType.Capsule, shoulder, new Vector3(0f, -0.16f, 0f), new Vector3(0.18f, 0.19f, 0.18f), sleeve);
        Transform fore = Node("Forearm", shoulder, new Vector3(0f, -0.3f, 0f));
        Part(PrimitiveType.Capsule, fore, new Vector3(0f, -0.13f, 0f), new Vector3(0.15f, 0.16f, 0.15f), skin);
        Part(PrimitiveType.Sphere,  fore, new Vector3(0f, -0.3f, 0f), Vector3.one * 0.21f, skin);
        return fore;
    }

    static Transform Node(string name, Transform parent, Vector3 localPos)
    {
        Transform t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;
        return t;
    }

    static Transform Part(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        DestroyImmediate(go.GetComponent<Collider>()); // visual only; must not touch physics even for a frame
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go.transform;
    }

    static Material MakeMat(Color c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", 0.35f); // soft toy/gummy sheen
        return m;
    }

    // ─────────────────────────────────────────────
    //  ANIMATION
    // ─────────────────────────────────────────────

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        float d = _drunk.Drunk;
        bool fallen = _pc.IsFallen;
        bool grounded = _pc.IsGrounded;
        bool staggering = _drunk.IsStaggering && !fallen;
        Vector3 vel = _rb.linearVelocity;
        Vector3 hVel = new Vector3(vel.x, 0f, vel.z);
        float speed = hVel.magnitude;
        float t = Time.time;

        if (fallen && !_wasFallen) _flailTimer = 1.2f;
        _wasFallen = fallen;
        _flailTimer -= dt;

        // ── Blends + gait phase (distance driven: feet don't skate) ──
        bool walking = grounded && !fallen;
        _moveBlend = Mathf.Lerp(_moveBlend, walking ? Mathf.Clamp01(speed / 2.5f) : 0f, 1f - Mathf.Exp(-10f * dt));
        _runBlend  = Mathf.Lerp(_runBlend,  walking ? _pc.Sprint01(speed) : 0f,     1f - Mathf.Exp(-8f * dt));
        float move = _moveBlend, run = _runBlend;

        float stride = Mathf.Lerp(walkStride, sprintStride, run);
        if (walking) _phase += speed * dt / stride * Mathf.PI * 2f;
        float g = _phase + limp * d * Mathf.Sin(_phase * 0.5f);
        float sinG = Mathf.Sin(g), cosG = Mathf.Cos(g);

        // ── Whole-body lean from the feet (balance + drunk rock) ──
        Vector3 leanLocal = transform.InverseTransformDirection(_drunk.LeanWorld);
        float rock = Mathf.Sin(_drunk.SwayPhase) * visualSway * d;
        Vector2 leanTarget = fallen ? Vector2.zero
            : new Vector2(leanLocal.z * maxBodyLean, leanLocal.x * maxBodyLean + rock);
        _lean = Vector2.Lerp(_lean, leanTarget, 1f - Mathf.Exp(-14f * dt));
        _root.localRotation = Quaternion.Euler(_lean.x, 0f, -_lean.y);

        // ── Hips: waddle roll over the stance foot, bounce, twist ──
        float waddleAmt = Mathf.Lerp(waddle, sprintWaddle, run) * (1f + d * 0.6f) * move;
        float bounce = Mathf.Lerp(walkBounce, sprintBounce, run) * move;
        _hips.localPosition = new Vector3(0f, legLength + bounce * Mathf.Abs(cosG), 0f);
        _hips.localRotation = Quaternion.Euler(0f, sinG * 10f * move, -cosG * waddleAmt);

        // ── Jelly body: tilts against acceleration, squashes on steps, stretches with vertical speed ──
        Vector3 accel = (hVel - _prevVel) / dt;
        _prevVel = hVel;
        _accelSmoothed = Vector3.Lerp(_accelSmoothed, Vector3.ClampMagnitude(accel, 40f), 1f - Mathf.Exp(-20f * dt));
        Vector3 accelLocal = transform.InverseTransformDirection(_accelSmoothed);

        float jk = Mathf.Lerp(soberJellyStiffness, wastedJellyStiffness, d);
        Vector2 tiltTarget = new Vector2(
            Mathf.Clamp(-accelLocal.z * accelTilt, -25f, 25f) + Mathf.Lerp(4f, sprintLean, run) * move,
            Mathf.Clamp( accelLocal.x * accelTilt, -25f, 25f));
        if (fallen) tiltTarget = Vector2.zero;
        Step(ref _jellyTilt, tiltTarget, jk, jellyDamping, dt);

        if (grounded && !_wasGrounded && _prevVy < -2f) _jellyScale.v -= Mathf.Min(6f, -_prevVy * 0.9f); // splat
        _wasGrounded = grounded;
        _prevVy = vel.y;
        float stepSquash = squashPerStep * move * (1f - Mathf.Abs(cosG)); // squash at each footfall
        float stretch = grounded ? 0f : Mathf.Clamp(vel.y * stretchPerVerticalSpeed, -0.12f, 0.2f);
        Step(ref _jellyScale, 1f - stepSquash + stretch, jk * 1.5f, jellyDamping, dt);
        float sy = Mathf.Clamp(_jellyScale.x, 0.6f, 1.4f);
        float sxz = 1f / Mathf.Sqrt(sy); // keep volume
        _body.localScale = new Vector3(sxz, sy, sxz);
        _body.localRotation = Quaternion.Euler(_jellyTilt.x.x, 0f, -_jellyTilt.x.y);

        // ── Legs ──
        Vector2 legLT, legRT;
        float liftL = 0f, liftR = 0f;
        if (fallen)
        {
            float kick = _flailTimer > 0f ? Mathf.Sin(t * 20f) * 40f : 0f;
            legLT = new Vector2(-40f + kick, -30f);
            legRT = new Vector2(-20f - kick,  30f);
        }
        else if (!grounded)
        {
            float pedal = Mathf.Sin(t * 16f) * 35f; // cartoon air-pedal
            legLT = new Vector2(-20f + pedal, -10f);
            legRT = new Vector2(-20f - pedal,  10f);
            liftL = liftR = 0.15f;
        }
        else
        {
            float swing = Mathf.Lerp(walkLegSwing, sprintLegSwing, run) * move;
            float splay = 3f + d * 7f;
            float cross = -leanLocal.x * 25f;
            legLT = new Vector2(-sinG * swing, -splay + cross);
            legRT = new Vector2( sinG * swing,  splay + cross);
            liftL = footLift * move * Mathf.Max(0f,  cosG); // shorten the leg that's swinging through
            liftR = footLift * move * Mathf.Max(0f, -cosG);
        }
        Step(ref _legLS, legLT, legStiffness, 0.7f, dt);
        Step(ref _legRS, legRT, legStiffness, 0.7f, dt);
        _legL.localRotation = Quaternion.Euler(_legLS.x.x, 0f, _legLS.x.y);
        _legR.localRotation = Quaternion.Euler(_legRS.x.x, 0f, _legRS.x.y);
        _legL.localScale = new Vector3(1f, 1f - liftL, 1f);
        _legR.localScale = new Vector3(1f, 1f - liftR, 1f);

        // ── Arms ──  (pitch +ve = back, out +ve = away from body)
        Vector2 armLT, armRT;
        float elbowLT, elbowRT;
        float flop = d * 12f;
        if (fallen)
        {
            float flail = _flailTimer > 0f ? Mathf.Sin(t * 18f) * 50f : 0f;
            armLT = new Vector2(-30f + flail, 110f);
            armRT = new Vector2(-60f - flail, 100f);
            elbowLT = 20f; elbowRT = 50f;
        }
        else if (!grounded)
        {
            float flap = Mathf.Sin(t * 14f) * 30f; // flapping like a bird
            armLT = new Vector2(-20f, 120f + flap);
            armRT = new Vector2(-20f, 120f - flap);
            elbowLT = elbowRT = 25f;
        }
        else
        {
            float walkSwing = sinG * walkArmSwing * move;
            float armOut = 12f + d * 8f + _drunk.LeanAmount * balanceArms;
            float flail = drunkSprintFlail * d * run;
            float pitchL = Mathf.Lerp( walkSwing, sprintArmSweep + Mathf.Sin(g * 2f) * 10f + Mathf.Sin(g * 1.5f) * flail, run);
            float pitchR = Mathf.Lerp(-walkSwing, sprintArmSweep + Mathf.Sin(g * 2f + 1f) * 10f + Mathf.Sin(g * 1.3f + 2f) * flail, run);
            float outSprint = 20f + Mathf.Abs(Mathf.Sin(g * 1.7f)) * flail * 0.6f;
            armLT = new Vector2(pitchL + Mathf.Sin(t * 2.3f) * flop, Mathf.Lerp(armOut, outSprint, run));
            armRT = new Vector2(pitchR + Mathf.Sin(t * 2.1f + 1f) * flop, Mathf.Lerp(armOut, outSprint, run));
            elbowLT = Mathf.Lerp(12f, 6f, run);
            elbowRT = elbowLT;
        }

        float ak = Mathf.Lerp(soberArmStiffness, wastedArmStiffness, d) * Mathf.Lerp(1f, 1.8f, run);
        float az = Mathf.Lerp(0.75f, 0.35f, d);
        if (staggering)
        {
            _windmill += windmillSpeed * dt;
            _armLS.x = new Vector2(_windmill, 45f);
            _armRS.x = new Vector2(_windmill + 180f, 45f);
            _armLS.v = _armRS.v = Vector2.zero;
        }
        else
        {
            _armLS.x.x = Mathf.DeltaAngle(0f, _armLS.x.x);
            _armRS.x.x = Mathf.DeltaAngle(0f, _armRS.x.x);
            Step(ref _armLS, armLT, ak, az, dt);
            Step(ref _armRS, armRT, ak, az, dt);
        }
        Step(ref _elbowL, elbowLT, elbowStiffness, 0.3f, dt);
        Step(ref _elbowR, elbowRT, elbowStiffness, 0.3f, dt);

        _armL.localRotation = Quaternion.Euler(_armLS.x.x, 0f, -_armLS.x.y);
        _armR.localRotation = Quaternion.Euler(_armRS.x.x, 0f,  _armRS.x.y);
        _foreL.localRotation = Quaternion.Euler(-Mathf.Clamp(_elbowL.x, -10f, 120f), 0f, 0f);
        _foreR.localRotation = Quaternion.Euler(-Mathf.Clamp(_elbowR.x, -10f, 120f), 0f, 0f);

        AnimateFace(d, dt, t, staggering, fallen, run, grounded);
    }

    void AnimateFace(float d, float dt, float t, bool staggering, bool fallen, float run, bool grounded)
    {
        // Googly eyes: wander + cross when drunk; look up when airborne.
        Vector3 wander = new Vector3(Mathf.PerlinNoise(t * 1.7f, 3.1f) - 0.5f,
                                     Mathf.PerlinNoise(5.3f, t * 1.3f) - 0.5f, 0f) * (0.06f * d);
        Vector3 crossEyed = new Vector3(0.022f * d, 0f, 0f);
        Vector3 up = grounded ? Vector3.zero : new Vector3(0f, 0.03f, 0f);
        _pupilL.localPosition = _pupilRestL + wander + crossEyed + up;
        _pupilR.localPosition = _pupilRestR + new Vector3(-wander.x, wander.y, 0f) - crossEyed + up;

        // Eyelids: droop with drunkenness, blink, shut when knocked out.
        _blinkTimer -= dt;
        if (_blinkTimer <= 0f) { _blink = 1f; _blinkTimer = Random.Range(2f, 5f) * Mathf.Lerp(1f, 0.6f, d); }
        _blink = Mathf.MoveTowards(_blink, 0f, dt * 7f);
        float droop = (staggering || !grounded) ? 0f : Mathf.Lerp(0f, 0.05f, d);
        float closed = fallen ? 0.09f : Mathf.Max(droop, _blink * 0.09f);
        _lidL.localPosition = _lidRestL + Vector3.down * closed;
        _lidR.localPosition = _lidRestR + Vector3.down * closed;

        // Mouth: gasp when staggering/falling/airborne, pant when sprinting.
        float target = (staggering || fallen || !grounded) ? 1f : run * (0.5f + 0.5f * Mathf.Sin(t * 12f));
        _mouthOpen = Mathf.Lerp(_mouthOpen, target, 1f - Mathf.Exp(-12f * dt));
        _mouth.localScale = new Vector3(0.2f - 0.07f * _mouthOpen, 0.04f + 0.11f * _mouthOpen, 0.07f);

        _noseMat.SetColor("_BaseColor", Color.Lerp(skinColor, drunkNoseColor, d));
    }

    static void Step(ref Spring1 s, float target, float k, float zeta, float dt)
    {
        float w = Mathf.Sqrt(k);
        for (float r = dt; r > 0f; r -= 1f / 240f)
        {
            float h = Mathf.Min(r, 1f / 240f);
            s.v += (k * (target - s.x) - 2f * zeta * w * s.v) * h;
            s.x += s.v * h;
        }
    }

    static void Step(ref Spring2 s, Vector2 target, float k, float zeta, float dt)
    {
        float w = Mathf.Sqrt(k);
        for (float r = dt; r > 0f; r -= 1f / 240f)
        {
            float h = Mathf.Min(r, 1f / 240f);
            s.v += (k * (target - s.x) - 2f * zeta * w * s.v) * h;
            s.x += s.v * h;
        }
    }
}
