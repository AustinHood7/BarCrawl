using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Over-the-shoulder follow camera for BarCrawl.
///
/// Lives on its own GameObject (never parented to the player: the player ragdolls).
/// Owns look input: the mouse orbits the camera, and the PlayerController moves relative to
/// <see cref="Yaw"/>. Drunkenness makes the orbit spring laggy/overshooting and adds a slight
/// lean-follow, roll and gaze wander. Kept deliberately milder than first-person, because in
/// third person the visible body carries the drunk feel and too much camera motion makes people sick.
///
/// Multiplayer: each client has one camera, bound to its local player via <see cref="SetTarget"/>.
/// </summary>
[RequireComponent(typeof(Camera))]
public class ThirdPersonCamera : MonoBehaviour
{
    [Header("Target")]
    [SerializeField] private Transform target;

    [Header("Framing")]
    [Tooltip("Orbit pivot height above the target's origin.")]
    [SerializeField] private float pivotHeight = 0.6f;
    [Tooltip("Sideways offset; positive = over the right shoulder.")]
    [SerializeField] private float shoulderOffset = 0.45f;
    [SerializeField] private float distance = 3.5f;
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
    public Quaternion YawRotation => Quaternion.Euler(0f, _yaw, 0f);
    public DrunkPhysics TargetDrunk => _drunk;

    private Camera _cam;
    private PlayerController _player;
    private DrunkPhysics _drunk;
    private Rigidbody _targetRb;

    private float _targetYaw, _yaw, _yawVel;
    private float _targetPitch = 15f, _pitch = 15f, _pitchVel;
    private Vector3 _pivot;
    private float _currentDistance;
    private float _roll;
    private float _shake;
    private float _gazeT;
    private float _baseFov;

    private readonly RaycastHit[] _hits = new RaycastHit[16];

    void Awake()
    {
        _cam = GetComponent<Camera>();
        _baseFov = _cam.fieldOfView;
        _currentDistance = distance;
        if (target != null) SetTarget(target);
    }

    /// <summary>Bind to a player. Call for the local player when it spawns.</summary>
    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
        _player = target != null ? target.GetComponent<PlayerController>() : null;
        _drunk = target != null ? target.GetComponent<DrunkPhysics>() : null;
        _targetRb = target != null ? target.GetComponent<Rigidbody>() : null;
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
        _currentDistance = distance;
        _roll = 0f;
    }

    public void AddShake(float amount) => _shake = Mathf.Min(_shake + amount, maxShake);

    void LateUpdate()
    {
        if (target == null) return;
        float dt = Time.deltaTime;
        float d = _drunk != null ? _drunk.Drunk : 0f;
        bool fallen = _player != null && _player.IsFallen;

        // ── Orbit input (ignored while the cursor is free for UI) ──
        if (Cursor.lockState == CursorLockMode.Locked && Mouse.current != null)
        {
            Vector2 md = Mouse.current.delta.ReadValue() * lookSensitivity;
            _targetYaw += md.x;
            _targetPitch = Mathf.Clamp(_targetPitch - md.y, minPitch, maxPitch);
        }

        float w = Mathf.Lerp(soberLookResponse, wastedLookResponse, d);
        float z = Mathf.Lerp(1f, wastedLookDampingRatio, d);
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

        // ── Pivot follows the body (and a little of its lean) ──
        Vector3 lean = (_drunk != null && !fallen) ? _drunk.LeanWorld : Vector3.zero;
        Vector3 desiredPivot = target.position + Vector3.up * pivotHeight + lean * leanFollow;
        float follow = Mathf.Lerp(soberFollow, wastedFollow, d);
        _pivot = Vector3.Lerp(_pivot, desiredPivot, 1f - Mathf.Exp(-follow * dt));

        // ── Orientation: orbit + gaze wander ──
        float m = motionScale * d;
        float swayPhase = _drunk != null ? _drunk.SwayPhase : 0f;
        _gazeT += dt * 0.25f;
        float wanderYaw   = (Mathf.PerlinNoise(_gazeT, 11.3f) * 2f - 1f) * gazeWander * m;
        float wanderPitch = (Mathf.PerlinNoise(47.7f, _gazeT) * 2f - 1f) * gazeWander * 0.6f * m;
        Quaternion orbit = Quaternion.Euler(_pitch + wanderPitch, _yaw + wanderYaw, 0f);
        // ── Distance + collision ──
        float wantDistance = fallen ? fallenDistance : distance;
        _currentDistance = Mathf.Lerp(_currentDistance, wantDistance, 1f - Mathf.Exp(-distanceSmoothing * dt));

        Vector3 shoulder = orbit * Vector3.right * (shoulderOffset + Mathf.Sin(swayPhase) * swayOffset * m);
        Vector3 origin = _pivot + ShoulderClearance(_pivot, shoulder);
        Vector3 back = orbit * Vector3.back;
        float camDist = CastDistance(origin, back, _currentDistance);
        Vector3 camPos = origin + back * camDist;

        // ── Roll from lean (relative to the view) ──
        float lateral = Vector3.Dot(lean, orbit * Vector3.right);
        float targetRoll = (-lateral * maxRoll + Mathf.Sin(swayPhase + 0.8f) * swayRoll * d) * motionScale;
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
        float targetFov = _baseFov + sprint01 * sprintFovKick + (staggering ? staggerFovKick : 0f) + breath;
        _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, targetFov, 1f - Mathf.Exp(-fovSmoothing * dt));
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
