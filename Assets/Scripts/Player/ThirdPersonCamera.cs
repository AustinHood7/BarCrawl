using UnityEngine;

/// <summary>
/// Over-the-shoulder follow camera for BarCrawl.
///
/// Lives on its own GameObject (never parented to the player: the player ragdolls).
/// Owns look: the target's Look input (mouse or right stick) orbits the camera, and the PlayerController moves relative to
/// <see cref="Yaw"/>. Drunkenness makes the orbit spring laggy/overshooting and adds a slight
/// lean-follow, roll and gaze wander. Kept deliberately milder than first-person, because in
/// third person the visible body carries the drunk feel and too much camera motion makes people sick.
///
/// First person (toggle with the ToggleView action, V / R3; remembered in PlayerPrefs): the camera sits at
/// the body's eyes (the head bone, after the drunk lean) and rolls with it. The local body is hidden (its shadow
/// stays) and only arm-only copies of it are drawn, held in view (<see cref="FirstPersonBody"/>).
/// Falls always use the third-person view so you can see what happened.
///
/// Multiplayer: each client has one camera, bound to its local player via <see cref="SetTarget"/>.
/// </summary>
[RequireComponent(typeof(Camera))]
[DefaultExecutionOrder(150)]   // after the drunk layer + grab arms (eyes follow the posed head), before FirstPersonBody (hands follow the view)
public class ThirdPersonCamera : MonoBehaviour
{
    [Header("Target")]
    [SerializeField] private Transform target;

    [Header("Framing")]
    [Tooltip("Orbit pivot height above the target's origin.")]
    [SerializeField] private float pivotHeight = 0.75f;
    [Tooltip("Sideways offset; positive = over the right shoulder.")]
    [SerializeField] private float shoulderOffset = 0.5f;
    [SerializeField] private float distance = 2.2f;
    [Tooltip("Distance while ragdolled (pull back to show the fall).")]
    [SerializeField] private float fallenDistance = 5f;
    [SerializeField] private float distanceSmoothing = 4f;
    [SerializeField] private float minPitch = -35f;
    [SerializeField] private float maxPitch = 70f;

    [Header("Look")]
    [Tooltip("Degrees per mouse count.")]
    [SerializeField] private float lookSensitivity = 0.12f;
    [Tooltip("Orbit spring stiffness, sober / wasted. Lower = laggier.")]
    [SerializeField] private float soberLookResponse = 40f;
    [SerializeField] private float wastedLookResponse = 24f;
    [Tooltip("Orbit damping ratio when wasted. <1 overshoots.")]
    [SerializeField, Range(0.1f, 1f)] private float wastedLookDampingRatio = 0.85f;

    [Header("Follow")]
    [Tooltip("Position follow sharpness, sober / wasted.")]
    [SerializeField] private float soberFollow = 18f;
    [SerializeField] private float wastedFollow = 9f;
    [Tooltip("How much the pivot follows the player's lean (m at full lean).")]
    [SerializeField] private float leanFollow = 0.15f;

    [Header("Drunk Camera")]
    [Tooltip("Accessibility: scales all drunk camera motion (roll, sway, wander, shake). 0 = steady.")]
    [SerializeField, Range(0f, 1f)] private float motionScale = 1f;
    [Tooltip("Camera roll (deg) at full lateral lean.")]
    [SerializeField] private float maxRoll = 4f;
    [Tooltip("Rocking roll (deg) at full drunk, synced to the sway rhythm.")]
    [SerializeField] private float swayRoll = 1.2f;
    [Tooltip("Side-to-side drift (m) at full drunk, synced to the sway rhythm.")]
    [SerializeField] private float swayOffset = 0.06f;
    [Tooltip("Degrees of wandering gaze at full drunk.")]
    [SerializeField] private float gazeWander = 0.8f;
    [Tooltip("FOV 'breathing' amplitude (deg) at full drunk.")]
    [SerializeField] private float fovBreath = 0f;
    [SerializeField] private float fovBreathSpeed = 0.7f;
    [SerializeField] private float sprintFovKick = 3f;
    [SerializeField] private float staggerFovKick = 0f;
    [SerializeField] private float fovSmoothing = 6f;

    [Header("Properly wasted (ramps in past DrunkPhysics' Wasted Start; Motion Scale applies)")]
    [Tooltip("Extra roll (deg) at full lean, first person. Third person gets half of all of these.")]
    [SerializeField] private float wastedLeanRoll = 13f;
    [Tooltip("Extra rocking roll (deg).")]
    [SerializeField] private float wastedRock = 7f;
    [Tooltip("The gaze slides off this far (deg), slowly. Pull it back with the mouse.")]
    [SerializeField] private float wastedGaze = 5f;
    [Tooltip("The head hangs and comes back up (deg).")]
    [SerializeField] private float wastedNod = 7f;
    [SerializeField] private float wastedFov = 9f;
    [Tooltip("Your heading itself is dragged off course, up to about this fast (deg/s). You walk where you look, so keep pulling it back.")]
    [SerializeField] private float wastedPull = 26f;
    [Tooltip("The view follows your hand later and swings past, at full drunk (fraction).")]
    [SerializeField, Range(0f, 0.8f)] private float wastedLookLag = 0.5f;

    [Header("Drugs")]
    [Tooltip("Spark Dust: your eyes jump to things that aren't there (deg), this often (s).")]
    [SerializeField] private Vector2 dart = new Vector2(4f, 10f);
    [SerializeField] private Vector2 dartEvery = new Vector2(0.8f, 2.6f);
    [Tooltip("Spark Dust: a fine shake that never stops (deg).")]
    [SerializeField] private float dustShake = 0.35f;
    [Tooltip("Jellybeans: the horizon rolls (deg), and drags your heading with it (deg/s).")]
    [SerializeField] private float tripRoll = 9f;
    [SerializeField] private float tripPull = 12f;

    [Header("First Person")]
    [SerializeField] private bool firstPerson = true;   // default view (players can switch with V; saved)
    [Tooltip("Eye height above the target's origin (the capsule centre).")]
    [SerializeField] private float eyeHeight = 0.68f;
    [Tooltip("How far the eyes move with the body's lean (m at full lean).")]
    [SerializeField] private float eyeLeanShift = 0.45f;
    [Tooltip("Camera roll (deg) at full lateral lean, first person.")]
    [SerializeField] private float fpMaxRoll = 7f;
    [SerializeField] private float fpSwayRoll = 2f;
    [SerializeField] private float fpMinPitch = -80f, fpMaxPitch = 85f;
    [SerializeField] private float fpNearClip = 0.05f;

    [Header("Collision")]
    [SerializeField] private float collisionRadius = 0.25f;
    [SerializeField] private LayerMask collisionMask = ~0;
    [SerializeField] private float minDistance = 0.6f;

    [Header("Shake")]
    [SerializeField] private float shakeDecay = 4f;
    [SerializeField] private float maxShake = 0.35f;

    // ── Public read-outs ──
    /// <summary>Camera heading in degrees: movement input is relative to this.</summary>
    public float Yaw => _yaw;
    /// <summary>Eye height above the target's origin.</summary>
    public float Eyes => eyeHeight;
    /// <summary>
    /// Wardrobe view: third person, swung round to face the character from the front with it on the left of
    /// the screen (the UI is on the right); look input ignored. Restores the previous view when cleared.
    /// </summary>
    public bool Showcase
    {
        get => _showcase;
        set
        {
            if (value == _showcase) return;
            _showcase = value;
            if (value && !_wardrobeLight)
            {
                _wardrobeLight = new GameObject("Wardrobe key").AddComponent<Light>();
                _wardrobeLight.transform.SetParent(transform,false);
                _wardrobeLight.range = 3.7f;
                _wardrobeLight.intensity = 3.15f;
                _wardrobeLight.color = new Color(1f,.85f,.71f);
            }
            if (_wardrobeLight) _wardrobeLight.enabled = value;
            if (value) { _preShowcaseYaw = _targetYaw; _preShowcasePitch = _targetPitch; }
            else { _targetYaw = _yaw + Mathf.DeltaAngle(_yaw, _preShowcaseYaw); _targetPitch = _preShowcasePitch; }
        }
    }
    private bool _showcase;
    public bool Portrait { get; set; }
    /// <summary>Degrees round the character from its front, for a look at its back.</summary>
    public float ShowcaseTurn { get; set; }
    Light _wardrobeLight;
    private float _preShowcaseYaw, _preShowcasePitch;
    public Quaternion YawRotation => Quaternion.Euler(0f, _yaw, 0f);
    public DrunkPhysics TargetDrunk => _drunk;
    public float MotionScale => motionScale;
    /// <summary>First-person view chosen (falls still show third person).</summary>
    public bool FirstPerson
    {
        get => firstPerson;
        set { firstPerson = value; PlayerPrefs.SetInt(PrefKey, value ? 1 : 0); }
    }
    const string PrefKey = "BarCrawl.FirstPersonV2"; // V2: first person became the default, so old saved choices reset once

    private Camera _cam;
    private PlayerController _player;
    private DrunkPhysics _drunk;
    private Rigidbody _targetRb;
    private PlayerInputReader _input;
    private PlayerCombat _combat;
    public Transform FocusedOpponent { get; private set; }
    readonly RaycastHit[] _focusHits = new RaycastHit[12];

    private float _targetYaw, _yaw, _yawVel;
    private float _targetPitch = 15f, _pitch = 15f, _pitchVel;
    private Vector3 _pivot;
    private float _currentDistance;
    private float _roll;
    private float _shake;
    private float _gazeT;
    private float _baseFov;
    private float _baseNear;
    private Vector3 _eye, _headOffset;
    private bool _fpActive;
    private Renderer[] _bodyRenderers;
    private UnityEngine.Rendering.ShadowCastingMode[] _bodyShadowModes;
    private FirstPersonBody _fpBody;

    private readonly RaycastHit[] _hits = new RaycastHit[16];

    void Awake()
    {
        _cam = GetComponent<Camera>();
        _baseFov = _cam.fieldOfView;
        _baseNear = _cam.nearClipPlane;
        _currentDistance = distance;
        if (PlayerPrefs.HasKey(PrefKey)) firstPerson = PlayerPrefs.GetInt(PrefKey) == 1;
        if (target != null) SetTarget(target);
    }

    /// <summary>Bind to a player. Call for the local player when it spawns.</summary>
    public void SetTarget(Transform newTarget)
    {
        ShowBody(true);
        if (_fpBody != null) _fpBody.Active = false;
        _fpBody = null;
        target = newTarget;
        _bodyRenderers = target != null
            ? System.Array.FindAll(target.GetComponentsInChildren<Renderer>(true), r => !r.name.StartsWith(FirstPersonBody.ArmsPrefix))
            : null;
        _bodyShadowModes = null;
        if (_bodyRenderers != null)
        {
            _bodyShadowModes = new UnityEngine.Rendering.ShadowCastingMode[_bodyRenderers.Length];
            for (int i = 0; i < _bodyRenderers.Length; i++) _bodyShadowModes[i] = _bodyRenderers[i].shadowCastingMode;
        }
        _fpActive = false;
        _player = target != null ? target.GetComponent<PlayerController>() : null;
        _drunk = target != null ? target.GetComponent<DrunkPhysics>() : null;
        _targetRb = target != null ? target.GetComponent<Rigidbody>() : null;
        FocusedOpponent = null;
        _combat = target != null ? target.GetComponent<PlayerCombat>() : null;
        _input = target != null ? target.GetComponent<PlayerInputReader>() : null;
        // First-person body (local player only: the camera adds it to the model it follows).
        var anim = target != null ? target.GetComponentInChildren<Animator>(true) : null;
        if (anim != null && anim.isHuman)
        {
            _fpBody = anim.GetComponent<FirstPersonBody>();
            if (_fpBody == null) _fpBody = anim.gameObject.AddComponent<FirstPersonBody>();
            if (!_fpBody.HasHead) _fpBody = null;
        }
        Snap();
    }

    /// <summary>Jump straight behind the target (spawns, teleports).</summary>
    public void Snap()
    {
        if (target == null) return;
        _targetYaw = _yaw = target.eulerAngles.y;
        _yawVel = _pitchVel = 0f;
        _pitch = _targetPitch;
        _pivot = target.position + Vector3.up * pivotHeight;
        _eye = target.position + Vector3.up * eyeHeight;
        _currentDistance = distance;
        _roll = 0f;
    }

    bool _bodyHidden, _posing;
    /// <summary>The whole local body for one picture taken from outside, then back to how it was.</summary>
    internal void PoseForPhoto(bool on)
    {
        if (target != null)
        {
            if (target.TryGetComponent<GearView>(out var gear)) gear.ForPhoto(on);
            if (target.TryGetComponent<KitView>(out var kit)) kit.ForPhoto(on);
        }
        if (on && _bodyHidden) { ShowBody(true); _posing = true; if (_fpBody != null) _fpBody.HideArms(); }
        else if (!on && _posing) { ShowBody(false); _posing = false; }
    }

    /// <summary>Hide the local body in first person (keep its shadow), restore it otherwise.</summary>
    void ShowBody(bool show)
    {
        if (_bodyRenderers == null || _bodyShadowModes == null) return;
        _bodyHidden = !show;
        for (int i = 0; i < _bodyRenderers.Length; i++)
        {
            var r = _bodyRenderers[i];
            if (r == null) continue;
            r.shadowCastingMode = show ? _bodyShadowModes[i] : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }
    }

    /// <summary>Snap the view in by this many degrees. The normal smoothing eases it back out.</summary>
    public void PunchIn(float degrees) { if (_cam != null) _cam.fieldOfView -= degrees * motionScale; }

    public void AddShake(float amount) => _shake = Mathf.Min(_shake + amount, maxShake);

    /// <summary>
    /// Jolt the view by about this many degrees (yaw right +, pitch down +); the look spring brings it back.
    /// Used when a punch lands (small) or you get hit (your head snaps away). Scaled by motionScale.
    /// </summary>
    public void Kick(float yawDeg, float pitchDeg)
    {
        float k = soberLookResponse * 2.72f * motionScale;   // velocity that peaks near the given angle
        _yawVel += yawDeg * k;
        _pitchVel += pitchDeg * k;
    }

    // Local framing only. Never turn wrist input into automatic hits.
    bool CanFocus(Transform opponent, float range, out Vector3 direction)
    {
        // Players pivot at the capsule centre. Pedestrians pivot at their feet.
        Vector3 origin = target.position + Vector3.up * eyeHeight;
        bool isPlayer = opponent.TryGetComponent(out NetworkPlayer player);
        direction = opponent.position + Vector3.up * (isPlayer ? .4f : 1.4f) - origin;
        if (!opponent.gameObject.activeInHierarchy || direction.sqrMagnitude > range * range ||
            direction.sqrMagnitude < 0.04f || Mathf.Abs(direction.y) > 1.6f) return false;
        if (isPlayer && (!player.IsSpawned || player.Controller.IsFallen)) return false;
        if (opponent.TryGetComponent(out PedestrianBody ped) && ped.Current == PedestrianBody.State.Down) return false;
        int count = Physics.RaycastNonAlloc(origin, direction.normalized, _focusHits, direction.magnitude,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; ++i)
        {
            Transform hit = _focusHits[i].transform;
            if (!hit.IsChildOf(target) && !hit.IsChildOf(opponent)) return false;
        }
        return true;
    }

    Transform FindOpponent()
    {
        Transform best = null;
        float score = float.NegativeInfinity;
        void Consider(Transform candidate)
        {
            if (candidate == target || (candidate.position - target.position).sqrMagnitude > 36f) return;
            if (!CanFocus(candidate, 6f, out Vector3 direction)) return;
            float alignment = Vector3.Dot(transform.forward, direction.normalized);
            float rank = alignment - 0.035f * direction.magnitude;
            if (alignment < 0.65f || rank <= score) return;
            best = candidate;
            score = rank;
        }
        foreach (var p in NetworkPlayer.All) if (p != null) Consider(p.transform);
        if (PedestrianSystem.Instance != null)
            foreach (var p in PedestrianSystem.Instance.Bodies) if (p != null) Consider(p.transform);
        return best;
    }

    void LateUpdate()
    {
        if (target == null) return;
        float dt = Time.deltaTime;
        float d = _drunk != null ? _drunk.Drunk : 0f;
        bool fallen = _player != null && _player.IsFallen;
        if (_input != null && _input.ToggleViewPressed) FirstPerson = !firstPerson;
        // Back behind your eyes for the last push up off your knees, so you rise with the view instead of cutting to it.
        bool nearlyUp = _player != null && _player.GetUpProgress > 0.68f;
        bool fp = (firstPerson || _player != null && _player.Hidden) && !_showcase && (!fallen || nearlyUp);
        if (fp != _fpActive)
        {
            _fpActive = fp;
            _swoop = fp && nearlyUp ? 0f : 1f;
            _swoopFrom = transform.position; _swoopLook = transform.rotation;
            if (!fp || _swoop >= 1f) ShowBody(!fp);
            _cam.nearClipPlane = fp ? fpNearClip : _baseNear;
            _eye = target.position + Vector3.up * eyeHeight;
            if (!fp) { _pivot = target.position + Vector3.up * pivotHeight; _currentDistance = Mathf.Min(_currentDistance, 0.8f); }
        }
        float pMin = fp ? fpMinPitch : minPitch, pMax = fp ? fpMaxPitch : maxPitch;

        // ── Orbit input from the target's PlayerInputReader (mouse ignored while the cursor is
        //    free for UI; the gamepad stick always works) ──
        if (_combat == null || !_combat.FistsUp || _combat.LegacyGuardDrill || fallen || _showcase || _player.InputBlocked)
            FocusedOpponent = null;
        else if (_input != null && _input.FocusPressed)
            FocusedOpponent = FocusedOpponent == null ? FindOpponent() : null;
        if (_showcase)
        {
            float front = target.eulerAngles.y + 180f + ShowcaseTurn;
            _targetYaw = _yaw + Mathf.DeltaAngle(_yaw, front);
            _targetPitch = Portrait ? 1f : 5f;
        }
        else if (_input != null && (Cursor.lockState == CursorLockMode.Locked || _input.LookFromGamepad || _input.LookDegreesOverride.HasValue))
        {
            Vector2 md = _input.ReadLookDegrees(dt, lookSensitivity);
            if (_combat != null) md = _combat.SteerFist(md, dt);
            if (FocusedOpponent == null)
            {
                _targetYaw += md.x;
                _targetPitch -= md.y;
            }
        }
        if (FocusedOpponent != null)
        {
            if (!CanFocus(FocusedOpponent, 8f, out Vector3 to)) FocusedOpponent = null;
            else
            {
                float heading = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                _targetYaw += Mathf.DeltaAngle(_targetYaw, heading) * (1f - Mathf.Exp(-dt * 15f));
                float pitch = -Mathf.Asin(to.normalized.y) * Mathf.Rad2Deg;
                _targetPitch = Mathf.Lerp(_targetPitch, pitch, 1f - Mathf.Exp(-dt * 10f));
            }
        }
        DragView(dt, fallen);
        _targetPitch = Mathf.Clamp(_targetPitch, pMin, pMax);

        float late = _drunk != null && !_showcase ? _drunk.Wasted * wastedLookLag : 0f;
        float w = Mathf.Lerp(soberLookResponse, wastedLookResponse, d) * (1f - late);
        float z = Mathf.Lerp(1f, wastedLookDampingRatio, d) * (1f - 0.6f * late);
        float remaining = dt;
        while (remaining > 0f)
        {
            float h = Mathf.Min(remaining, 1f / 240f);
            _yawVel   += (w * w * (_targetYaw - _yaw)     - 2f * z * w * _yawVel)   * h;
            _pitchVel += (w * w * (_targetPitch - _pitch) - 2f * z * w * _pitchVel) * h;
            _yaw   += _yawVel * h;
            _pitch += _pitchVel * h;
            remaining -= h;
        }

        Vector3 lean = (_drunk != null && !fallen) ? _drunk.LeanWorld : Vector3.zero;
        if (_fpBody != null) { _fpBody.Active = fp; _fpBody.View = transform; }
        if (fp) { FirstPersonView(dt, d, lean); return; }

        // ── Pivot follows the body (and a little of its lean) ──
        Vector3 desiredPivot = target.position + Vector3.up * pivotHeight + lean * leanFollow;
        if (_showcase) desiredPivot = target.position + Vector3.up * (Portrait ? .46f : -.03f);
        float follow = Mathf.Lerp(soberFollow, wastedFollow, d);
        _pivot = Vector3.Lerp(_pivot, desiredPivot, 1f - Mathf.Exp(-follow * dt));

        // ── Orientation: orbit + gaze wander ──
        float m = motionScale * d;
        float swayPhase = _drunk != null ? _drunk.SwayPhase : 0f;
        _gazeT += dt * 0.25f;
        float wanderYaw   = (Mathf.PerlinNoise(_gazeT, 11.3f) * 2f - 1f) * gazeWander * m;
        float wanderPitch = (Mathf.PerlinNoise(47.7f, _gazeT) * 2f - 1f) * gazeWander * 0.6f * m;
        Vector3 gone = fallen || _showcase ? Vector3.zero : WastedGaze(Vector3.Dot(lean, YawRotation * Vector3.right), 0.5f);
        Quaternion orbit = Quaternion.Euler(_pitch + wanderPitch + gone.x, _yaw + wanderYaw + gone.y, 0f);
        // ── Distance + collision ──
        float wantDistance = fallen ? fallenDistance : _showcase ? (Portrait ? .88f : 2.27f) : distance;
        _currentDistance = Mathf.Lerp(_currentDistance, wantDistance, 1f - Mathf.Exp(-distanceSmoothing * dt));

        if (_showcase && _wardrobeLight)
            _wardrobeLight.transform.position = target.position + orbit * new Vector3(-.6f,1.07f,-1.29f);
        Vector3 shoulder = orbit * Vector3.right * ((_showcase ? (Portrait ? .28f : .68f) : shoulderOffset) + Mathf.Sin(swayPhase) * swayOffset * m);
        Vector3 origin = _pivot + ShoulderClearance(_pivot, shoulder);
        Vector3 back = orbit * Vector3.back;
        float camDist = CastDistance(origin, back, _currentDistance);
        Vector3 camPos = origin + back * camDist;

        // ── Roll from lean (relative to the view) ──
        float lateral = Vector3.Dot(lean, orbit * Vector3.right);
        float targetRoll = (-lateral * maxRoll + Mathf.Sin(swayPhase + 0.8f) * swayRoll * d) * motionScale + gone.z;
        _roll = Mathf.Lerp(_roll, targetRoll, 1f - Mathf.Exp(-6f * dt));

        // ── Shake ──
        _shake = Mathf.MoveTowards(_shake, 0f, shakeDecay * _shake * dt + 0.01f * dt);
        if (_shake > 0.001f)
            camPos += (orbit * new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), 0f)) * (_shake * motionScale);

        transform.SetPositionAndRotation(camPos, orbit * Quaternion.Euler(0f, 0f, _roll));

        // ── FOV ──
        float speed = 0f;
        if (_targetRb != null) { Vector3 v = _targetRb.linearVelocity; v.y = 0f; speed = v.magnitude; }
        float sprint01 = _player != null ? _player.Sprint01(speed) : 0f;
        bool staggering = _drunk != null && _drunk.IsStaggering && !fallen;
        float breath = Mathf.Sin(Time.time * fovBreathSpeed * Mathf.PI * 2f) * fovBreath * m;
        float targetFov = _baseFov + sprint01 * sprintFovKick + (staggering ? staggerFovKick : 0f) + breath + (_drunk != null && !_showcase ? _drunk.Wasted * wastedFov * 0.5f * motionScale : 0f);
        _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, targetFov, 1f - Mathf.Exp(-fovSmoothing * dt));
    }

    /// <summary>
    /// Eyes on the body: they ride the lean (the body pivots at the feet), the view rolls with it and
    /// rocks with the sway rhythm. All drunk motion is scaled by <see cref="motionScale"/>.
    /// </summary>
    void FirstPersonView(float dt, float d, Vector3 lean)
    {
        float m = motionScale * d;
        float swayPhase = _drunk != null ? _drunk.SwayPhase : 0f;
        Vector3 wantEye;
        if (_fpBody != null)
        {
            // The real eyes on the posed body (lean, walk, loll); motionScale pulls them back toward the capsule.
            Vector3 still = target.position + Vector3.up * eyeHeight;
            // A thrown punch twists the torso: the view follows that slowly instead of being thrown around by it.
            bool punching = _combat != null && _combat.Punching;
            _headOffset = Vector3.Lerp(_headOffset, _fpBody.EyePoint - still, 1f - Mathf.Exp(-(punching ? 4f : 60f) * dt));
            wantEye = still + _headOffset * Mathf.Lerp(0.3f, 1f, motionScale);
        }
        else wantEye = target.position + Vector3.up * eyeHeight + lean * (eyeLeanShift * Mathf.Lerp(0.3f, 1f, motionScale));
        _eye = Vector3.Lerp(_eye, wantEye, 1f - Mathf.Exp(-30f * dt));

        _gazeT += dt * 0.25f;
        float wanderYaw = (Mathf.PerlinNoise(_gazeT, 11.3f) * 2f - 1f) * gazeWander * m;
        float wanderPitch = (Mathf.PerlinNoise(47.7f, _gazeT) * 2f - 1f) * gazeWander * 0.6f * m;
        float lateral = Vector3.Dot(lean, YawRotation * Vector3.right);
        Vector3 gone = WastedGaze(lateral, 1f);
        Quaternion look = Quaternion.Euler(Mathf.Clamp(_pitch + wanderPitch + gone.x, fpMinPitch, fpMaxPitch), _yaw + wanderYaw + gone.y, 0f);
        float targetRoll = (-lateral * fpMaxRoll + Mathf.Sin(swayPhase + 0.8f) * fpSwayRoll * d) * motionScale + gone.z;
        _roll = Mathf.Lerp(_roll, targetRoll, 1f - Mathf.Exp(-8f * dt));

        Vector3 pos = _eye;
        _shake = Mathf.MoveTowards(_shake, 0f, shakeDecay * _shake * dt + 0.01f * dt);
        if (_shake > 0.001f) pos += (look * new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), 0f)) * (_shake * 0.5f * motionScale);
        if (_swoop < 1f)
        {
            _swoop = Mathf.MoveTowards(_swoop, 1f, dt / 0.4f);
            float k = Mathf.SmoothStep(0f, 1f, _swoop);
            transform.SetPositionAndRotation(Vector3.Lerp(_swoopFrom, pos, k), Quaternion.Slerp(_swoopLook, look * Quaternion.Euler(0f, 0f, _roll), k));
            if (k > 0.6f) ShowBody(false);   // before you're inside your own head
        }
        else transform.SetPositionAndRotation(pos, look * Quaternion.Euler(0f, 0f, _roll));

        float speed = 0f;
        if (_targetRb != null) { Vector3 v = _targetRb.linearVelocity; v.y = 0f; speed = v.magnitude; }
        float sprint01 = _player != null ? _player.Sprint01(speed) : 0f;
        _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, _baseFov + sprint01 * sprintFovKick + (_drunk != null ? _drunk.Wasted * wastedFov * motionScale : 0f), 1f - Mathf.Exp(-fovSmoothing * dt));
    }

    float _swoop = 1f;   // 0..1 from the fall view back into your eyes
    Vector3 _swoopFrom;
    Quaternion _swoopLook;

    float _pullT, _dartIn = 1f;
    /// <summary>
    /// Drink and drugs take hold of the look itself, so walking straight means steering all the time. Slow when wasted
    /// or tripping (you can see it coming), sudden on Spark Dust. Comfort setting softens it, never removes it.
    /// </summary>
    void DragView(float dt, bool fallen)
    {
        if (_drunk == null || fallen || _showcase || FocusedOpponent != null || _player == null || _player.InputBlocked || _player.IsGettingUp) return;
        float wasted = _drunk.Wasted, dust = _drunk.Dust, trip = _drunk.Trip;
        if (wasted <= 0f && dust <= 0f && trip <= 0f) return;
        float hold = Mathf.Lerp(0.4f, 1f, motionScale) * Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(_player.IntendedSpeed / 2f));   // calmer standing still
        _pullT += dt;
        float lateral = Vector3.Dot(_drunk.LeanWorld, YawRotation * Vector3.right);
        float drag = ((Mathf.PerlinNoise(_pullT * 0.31f, 7.7f) * 2f - 1f) + 0.4f * lateral) * wastedPull * wasted
                   + Mathf.Sin(_pullT * 0.9f + 2f * Mathf.PerlinNoise(_pullT * 0.1f, 31.3f)) * tripPull * trip;
        _targetYaw += drag * hold * dt;
        if (dust <= 0.05f || (_dartIn -= dt) > 0f) return;
        _dartIn = Random.Range(dartEvery.x, dartEvery.y);
        _targetYaw += (Random.value < 0.5f ? -1f : 1f) * Random.Range(dart.x, dart.y) * dust * hold;
        _targetPitch += Random.Range(-0.35f, 0.35f) * dart.y * dust * hold;
    }

    /// <summary>Slow, big, smooth: where a wasted head points (pitch, yaw) and how far it tips (z), in degrees.</summary>
    Vector3 WastedGaze(float lateral, float share)
    {
        if (_drunk == null) return Vector3.zero;
        float k = _drunk.Wasted * motionScale * share, high = motionScale * share;
        Vector3 drugs = new Vector3((Mathf.PerlinNoise(Time.time * 11f, 3.1f) - 0.5f) * 2f * dustShake * _drunk.Dust,
                                    (Mathf.PerlinNoise(5.9f, Time.time * 11f) - 0.5f) * 2f * dustShake * _drunk.Dust,
                                    Mathf.Sin(Time.time * 0.8f) * tripRoll * _drunk.Trip - lateral * tripRoll * _drunk.Trip) * high;
        if (k <= 0f) return drugs;
        float t = _gazeT * 1.3f;
        // The nod: mostly up, now and then the head sinks and is pulled back.
        float nod = Mathf.Pow(Mathf.PerlinNoise(t * 0.9f, 83.1f), 3f) * 2.2f * wastedNod;
        return new Vector3((Mathf.PerlinNoise(23.9f, t) * 2f - 1f) * wastedGaze * 0.45f + nod,
                           (Mathf.PerlinNoise(t, 61.7f) * 2f - 1f) * wastedGaze,
                           -lateral * wastedLeanRoll + Mathf.Sin(_drunk.SwayPhase + 0.8f) * wastedRock) * k + drugs;
    }

    /// <summary>Shorten the shoulder offset if a wall is right beside the player.</summary>
    Vector3 ShoulderClearance(Vector3 pivot, Vector3 shoulder)
    {
        float len = shoulder.magnitude;
        if (len < 0.001f) return Vector3.zero;
        float safe = CastDistance(pivot, shoulder / len, len);
        return shoulder / len * safe;
    }

    /// <summary>Sphere-cast against static world geometry (ignores anything with a Rigidbody:
    /// players, ragdolls, props) and return how far the camera can go.</summary>
    float CastDistance(Vector3 origin, Vector3 dir, float maxDist)
    {
        int count = Physics.SphereCastNonAlloc(origin, collisionRadius, dir, _hits, maxDist,
                                               collisionMask, QueryTriggerInteraction.Ignore);
        float best = maxDist;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _hits[i];
            if (hit.rigidbody != null) continue;
            if (hit.distance <= 0f) continue; // started inside: ignore
            if (hit.distance < best) best = hit.distance;
        }
        return Mathf.Max(best, Mathf.Min(minDistance, maxDist));
    }
}
