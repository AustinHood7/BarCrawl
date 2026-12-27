using UnityEngine;

/// <summary>
/// Physics grabbing (R.E.P.O.-style), owner only. Look at a loose prop (<see cref="GrabbableProp"/>) and
/// hold Grab (R / X): the prop hangs on a spring at the point you grabbed it, held out in front of you
/// along the camera's aim. Turn the camera to whip it around: it lags, swings and hits as hard as it's
/// actually moving. Let go of Grab to drop it; either punch button while holding throws it.
///
/// Drunk: the hold point wobbles and your grip gets weaker, and swinging heavy things pulls on your balance
/// (small impulses, below the impact window: it can throw you about, never knock you over by itself).
///
/// Ownership: grabbing asks the host for the prop (<see cref="GrabbableProp.RequestGrabRpc"/>); the spring
/// only runs once this machine owns it. Added to the player at runtime by <see cref="NetworkPlayer"/>.
/// </summary>
public class PlayerGrab : MonoBehaviour
{
    [Header("Reach")]
    [SerializeField] private float grabRange = 3f;
    [SerializeField] private float aimRadius = 0.12f;
    [Tooltip("How far in front of the chest the grab point is held (m): nearest / farthest (set by where you grabbed it).")]
    [SerializeField] private Vector2 holdDistance = new Vector2(0.9f, 2.6f);
    [SerializeField] private float chestHeight = 0.45f;

    [Header("Spring")]
    [SerializeField] private float stiffness = 180f;
    [SerializeField] private float damping = 18f;
    [Tooltip("Strongest pull you can put on a prop (N), sober. Heavy props lag more.")]
    [SerializeField] private float strength = 520f;
    [Tooltip("Grip strength lost at full drunk.")]
    [SerializeField, Range(0f, 1f)] private float drunkWeakness = 0.3f;
    [Tooltip("How far (m) the hold point wobbles at full drunk.")]
    [SerializeField] private float drunkWobble = 0.18f;
    [Tooltip("Lets go if the prop gets snagged this far from where you're holding it.")]
    [SerializeField] private float breakDistance = 2.5f;

    [Header("Throw & weight")]
    [SerializeField] private float throwSpeed = 9f;
    [Tooltip("Balance pushback per newton-second of pull (keep small: below the impact window).")]
    [SerializeField] private float reaction = 0.0025f;
    [Tooltip("Walking speed while holding the heaviest props.")]
    [SerializeField, Range(0.2f, 1f)] private float heavySlow = 0.6f;

    PlayerController _pc;
    DrunkPhysics _drunk;
    PlayerInputReader _input;
    NetworkPlayer _net;
    Collider[] _own;

    GrabbableProp _pending, _held;
    Vector3 _grabLocal;
    float _hold, _pendingTime, _restoreTime = -1f;
    GrabbableProp _lastHeld;
    float _savedAngularDamping;

    /// <summary>The prop under the crosshair you could grab (null if none). Local player only.</summary>
    PlayerCombat _combat;
    public GrabbableProp Target { get; private set; }
    public GrabbableProp Held => _held;
    public bool IsHolding => _held != null || _pending != null;

    void Awake()
    {
        _combat = GetComponent<PlayerCombat>();
        _pc = GetComponent<PlayerController>();
        _drunk = GetComponent<DrunkPhysics>();
        _input = GetComponent<PlayerInputReader>();
        _net = GetComponent<NetworkPlayer>();
        _own = GetComponents<Collider>();
    }

    bool IsLocal => _net == null || (_net.IsSpawned && _net.IsOwner);
    ulong MyId => _net != null ? _net.OwnerClientId : 0;

    void Update()
    {
        if (!IsLocal || _pc == null || !_pc.enabled) { Target = null; return; }
        RestoreCollisionsIfDue();

        bool canAct = (!_net || !_net.Armed) && !_pc.IsFallen && !_pc.Dashing && !_pc.InputBlocked && Cursor.lockState == CursorLockMode.Locked;
        if (!IsHolding)
        {
            Vector3 hit = default;
            bool clinch = _combat != null && (_combat.PhysicalFists || _input.PunchHeld || _input.RightPunchHeld);
            Target = canAct && !clinch ? FindTarget(out hit) : null;
            if (Target != null && _input.GrabPressed) BeginGrab(Target, hit);
            return;
        }
        Target = null;

        // Waiting for the host to hand it over.
        if (_pending != null)
        {
            if (_pending == null || !_pending.IsSpawned || _pending.Broken || Time.time - _pendingTime > 1f) { _pending = null; return; }
            if (_pending.IsOwner && _pending.HolderId == MyId) StartHolding(_pending);
            if (!_input.GrabHeld) { var p = _pending; _pending = null; if (p != null && p.IsSpawned) p.ReleaseRpc(); }
            return;
        }

        if (_held == null || !_held.IsSpawned || _held.Broken || !_held.IsOwner || _held.HolderId != MyId) { Drop(false); return; }
        if (!canAct || !_input.GrabHeld) { Drop(false); return; }
        if (_input.PunchPressed) { Drop(true); return; }
    }

    GrabbableProp FindTarget(out Vector3 point)
    {
        point = default;
        var cam = Camera.main;
        if (cam == null) return null;
        Vector3 chest = transform.position + Vector3.up * chestHeight;
        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        float camToChest = Vector3.Distance(cam.transform.position, chest);
        var hits = Physics.SphereCastAll(ray, aimRadius, camToChest + grabRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        GrabbableProp best = null;
        float bestDist = float.MaxValue;
        foreach (var h in hits)
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            var prop = h.collider.GetComponentInParent<GrabbableProp>();
            Vector3 p = h.point == Vector3.zero ? h.collider.ClosestPoint(ray.origin) : h.point;
            if (prop == null)
            {
                // Something solid in front: stop looking past it.
                if (h.distance < bestDist && !h.collider.isTrigger) bestDist = Mathf.Min(bestDist, h.distance);
                continue;
            }
            if (prop.Broken || (prop.IsHeld && prop.HolderId != MyId)) continue;
            if (Vector3.Distance(chest, p) > grabRange) continue;
            if (h.distance < bestDist) { best = prop; bestDist = h.distance; point = p; }
        }
        return best;
    }

    void BeginGrab(GrabbableProp prop, Vector3 hitPoint)
    {
        _pending = prop;
        _pendingTime = Time.time;
        _grabLocal = prop.transform.InverseTransformPoint(hitPoint);
        Vector3 chest = transform.position + Vector3.up * chestHeight;
        _hold = Mathf.Clamp(Vector3.Distance(chest, hitPoint), holdDistance.x, holdDistance.y);
        prop.RequestGrabRpc();
        if (prop.IsOwner && prop.HolderId == MyId) StartHolding(prop);   // host grabbing its own prop
    }

    void StartHolding(GrabbableProp prop)
    {
        _pending = null;
        _held = prop;
        prop.SetGrabPoint(_grabLocal);
        _savedAngularDamping = prop.Body.angularDamping;
        prop.Body.angularDamping = 2.5f;
        prop.Body.WakeUp();
        IgnoreOwn(prop, true);
        _restoreTime = -1f;
        _pc.ActionSpeedMultiplier = Mathf.Lerp(1f, heavySlow, Mathf.InverseLerp(1f, 6f, prop.Mass));
    }

    void Drop(bool toss)
    {
        var prop = _held;
        _held = null;
        _pending = null;
        _pc.ActionSpeedMultiplier = 1f;
        if (prop == null || !prop.IsSpawned) return;
        prop.Body.angularDamping = _savedAngularDamping;
        if (toss && prop.IsOwner)
        {
            var cam = Camera.main;
            Vector3 dir = _drunk.SwayAim(cam != null ? cam.transform.forward : transform.forward, 12f);
            float speed = throwSpeed * (1f + .32f * _drunk.Level(Trait.Rowdy)) / Mathf.Sqrt(Mathf.Max(1f, prop.Mass)) * Mathf.Lerp(1f, 0.7f, _drunk.Impaired);
            prop.Body.linearVelocity += (dir + Vector3.up * 0.15f).normalized * speed;
            prop.MarkHeld();
            if (_drunk.Drunk > 0.05f) _drunk.ApplyImpulse(dir * (0.25f * prop.Mass * _drunk.Drunk), false);   // put your weight into it
        }
        prop.ReleaseRpc();
        _lastHeld = prop;
        _restoreTime = Time.time + 0.6f;   // don't trip over what you just dropped / threw
    }

    void FixedUpdate()
    {
        if (_held == null || !_held.IsOwner) return;
        var body = _held.Body;
        var cam = Camera.main;
        float dt = Time.fixedDeltaTime;
        float d = _drunk.Impaired;

        Vector3 chest = transform.position + Vector3.up * chestHeight;
        Vector3 aim = cam != null ? cam.transform.forward : transform.forward;
        Vector3 anchor = chest + aim * _hold;
        if (d > 0f)
        {
            float t = Time.time * 0.9f;
            Vector3 wob = new Vector3(Mathf.PerlinNoise(t, 3.1f) - 0.5f, Mathf.PerlinNoise(7.7f, t) - 0.5f, Mathf.PerlinNoise(t, 9.2f) - 0.5f);
            anchor += wob * (2f * drunkWobble * d) + _drunk.LeanWorld * (0.3f * d);
        }

        Vector3 grip = body.transform.TransformPoint(_grabLocal);
        if (Vector3.Distance(grip, anchor) > breakDistance) { Drop(false); return; }
        Vector3 pointVel = body.GetPointVelocity(grip);
        Vector3 accel = (anchor - grip) * stiffness - (pointVel - _pc.Velocity) * damping;
        Vector3 force = accel * body.mass - Physics.gravity * body.mass;   // hold it up, then steer it
        float max = strength * (1f - drunkWeakness * d);
        force = Vector3.ClampMagnitude(force, max);
        body.AddForceAtPosition(force, grip, ForceMode.Force);
        _held.MarkHeld();

        // Whipping something heavy around pulls you with it.
        Vector3 pull = force + Physics.gravity * body.mass; pull.y = 0f;
        _drunk.ApplyImpulse(-pull * (reaction * dt), false);
    }

    void IgnoreOwn(GrabbableProp prop, bool ignore)
    {
        foreach (var a in prop.Colliders)
            foreach (var b in _own)
                if (a != null && b != null) Physics.IgnoreCollision(a, b, ignore);
    }

    void RestoreCollisionsIfDue()
    {
        if (_restoreTime < 0f || Time.time < _restoreTime) return;
        _restoreTime = -1f;
        if (_lastHeld != null && _lastHeld != _held) IgnoreOwn(_lastHeld, false);
        _lastHeld = null;
    }

    void OnDisable()
    {
        if (_held != null) Drop(false);
    }
}
