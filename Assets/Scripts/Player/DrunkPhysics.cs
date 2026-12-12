using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// DrunkPhysics — the balance model at the heart of BarCrawl.
///
/// The player's centre of mass is simulated as a 2D inverted pendulum ("lean", world XZ,
/// normalised so 1 = fall over). Everything drunk comes out of that one value:
///
///   • Sway        — a gait-coupled rhythm + noise keeps nudging your balance. The rhythm is
///                   the "sway is the rhythm game" pillar: ride it and you're fast, fight it and
///                   you wobble.
///   • Momentum    — your body lags your feet. Sprinting into a hard turn or stopping dead
///                   throws your balance (inertia), so speed is power AND risk (cop chases).
///   • Catch-step  — steering INTO your lean pulls you back under yourself. This is the save.
///   • Tipping     — past a point of no return the pendulum runs away from you → Stagger.
///                   Staggering: you lurch hard in the lean direction with reduced control.
///                   Steer into it to recover; fail and you fall.
///   • Impulses    — hits, collisions and hard landings kick your balance (combat hook).
///
/// The PlayerController reads Lean / IsStaggering to drive movement drift, speed and camera.
/// Sober = stiff, well-damped pendulum (barely moves). Wasted = soft, under-damped, tippy.
/// </summary>
public class DrunkPhysics : MonoBehaviour
{
    [Header("Intoxication (0 = wasted, 1 = sober)")]
    [SerializeField, Range(0f, 1f)] private float sobriety = 0.2f;

    [Header("Balance — inverted pendulum")]
    [Tooltip("Spring pulling your balance back to centre when sober.")]
    [SerializeField] private float rightingStrength = 14f;
    [Tooltip("Fraction of the righting spring left when fully wasted.")]
    [SerializeField, Range(0f, 1f)] private float wastedRightingFraction = 0.35f;
    [Tooltip("Force that tips you further once you lean past Tip Start. Scales with drunkenness. " +
             "When it beats the righting spring you are past the point of no return.")]
    [SerializeField] private float tipStrength = 10f;
    [SerializeField, Range(0f, 1f)] private float tipStart = 0.5f;
    [Tooltip("Damping when sober (high = no wobble).")]
    [SerializeField] private float soberDamping = 6f;
    [Tooltip("Damping when wasted (low = overshooting wobble).")]
    [SerializeField] private float wastedDamping = 2.5f;

    [Header("Sway — the rhythm")]
    [SerializeField] private float swayStrength = 1.5f;
    [Tooltip("Sway cycles per second while standing still.")]
    [SerializeField] private float swayFrequency = 0.35f;
    [Tooltip("How much faster the sway cycles while moving (locks to your gait).")]
    [SerializeField] private float gaitCoupling = 0.5f;
    [Tooltip("0 = pure side-to-side rhythm, 1 = pure random wander.")]
    [SerializeField, Range(0f, 1f)] private float swayNoise = 0.45f;
    [SerializeField] private float noiseFrequency = 0.3f;

    [Header("Momentum")]
    [Tooltip("How much your body's acceleration throws your balance (turns, stops, starts).")]
    [SerializeField] private float inertiaScale = 0.22f;
    [Tooltip("Fraction of inertia felt when sober.")]
    [SerializeField, Range(0f, 1f)] private float soberInertiaFraction = 0.15f;
    [SerializeField] private float maxInertiaAccel = 30f;
    [Tooltip("Recovery from steering into your lean (the catch-step).")]
    [SerializeField] private float catchStrength = 8f;
    [Tooltip("Reference speed for gait coupling.")]
    [SerializeField] private float referenceSpeed = 4f;

    [Header("Impulses (hits, collisions, landings)")]
    [SerializeField] private float impulseScale = 0.6f;

    [Header("Stagger & Fall")]
    [SerializeField, Range(0f, 1f)] private float staggerThreshold = 0.7f;
    [SerializeField, Range(0f, 1f)] private float staggerRecoverThreshold = 0.45f;
    [Tooltip("Seconds after getting up during which you can't fall again.")]
    [SerializeField] private float fallGracePeriod = 1.5f;

    [Header("Debug")]
    [SerializeField] private bool showDebugHud = true;
    [Tooltip("[ and ] change sobriety at runtime.")]
    [SerializeField] private bool debugSobrietyKeys = true;

    // ── Public read-outs ──────────────────────────────────────
    public float Sobriety => sobriety;
    public float Drunk => 1f - sobriety;
    /// <summary>World-space balance offset (XZ). Magnitude 0..1, 1 = falling over.</summary>
    public Vector3 LeanWorld => new Vector3(_lean.x, 0f, _lean.y);
    public float LeanAmount => _lean.magnitude;
    /// <summary>1 = perfectly balanced, 0 = about to fall. Good for a HUD meter.</summary>
    public float Balance01 => 1f - Mathf.Clamp01(_lean.magnitude);
    public bool IsStaggering { get; private set; }
    public float SwayPhase => _phase;

    public event Action OnStaggerStart;
    public event Action OnStaggerRecover;
    /// <summary>Fired once when balance is lost. Arg = world fall direction.</summary>
    public event Action<Vector3> OnFall;

    // ── State ─────────────────────────────────────────────────
    private Vector2 _lean;
    private Vector2 _leanVel;
    private float _phase;
    private float _noiseT;
    private float _seed;
    private float _graceTimer;
    private Vector2 _lastRight = Vector2.right;

    void Awake()
    {
        _seed = UnityEngine.Random.Range(0f, 100f);
        _phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f); // players out of sync
    }

    void Update()
    {
        if (!debugSobrietyKeys || Keyboard.current == null) return;
        if (Keyboard.current.leftBracketKey.wasPressedThisFrame)  SetSobriety(sobriety - 0.1f);
        if (Keyboard.current.rightBracketKey.wasPressedThisFrame) SetSobriety(sobriety + 0.1f);
    }

    /// <summary>
    /// Advance the balance simulation. Called by PlayerController from FixedUpdate.
    /// </summary>
    /// <param name="bodyAccel">World acceleration of the player's controlled movement (m/s²).</param>
    /// <param name="moveIntent">World direction the player is steering, magnitude 0..1.</param>
    /// <param name="speed">Current horizontal speed (m/s).</param>
    /// <param name="facingRight">Player's right vector (sway rhythm is side-to-side).</param>
    public void Step(Vector3 bodyAccel, Vector3 moveIntent, float speed, Vector3 facingRight, float dt)
    {
        float d = Drunk;

        // Sway: side-to-side rhythm locked loosely to gait, blended with a wandering noise.
        _phase  += dt * Mathf.PI * 2f * swayFrequency * (1f + gaitCoupling * Mathf.Min(speed / referenceSpeed, 2f));
        _noiseT += dt * noiseFrequency;
        Vector2 right = new Vector2(facingRight.x, facingRight.z);
        if (right.sqrMagnitude > 0.0001f) _lastRight = right.normalized;
        Vector2 rhythm = _lastRight * Mathf.Sin(_phase);
        Vector2 noise  = new Vector2(Mathf.PerlinNoise(_noiseT, _seed) * 2f - 1f,
                                     Mathf.PerlinNoise(_seed + 37.1f, _noiseT) * 2f - 1f);
        Vector2 force  = Vector2.Lerp(rhythm, noise, swayNoise) * (swayStrength * d);

        // Righting spring vs. tipping (only past tipStart).
        float leanMag  = _lean.magnitude;
        Vector2 leanDir = leanMag > 0.0001f ? _lean / leanMag : Vector2.zero;
        float righting = rightingStrength * Mathf.Lerp(1f, wastedRightingFraction, d);
        force -= _lean * righting;
        force += leanDir * (tipStrength * d * Mathf.Max(0f, leanMag - tipStart));

        // Momentum: body lags feet. Accelerate forward → lean back, brake → pitch forward.
        Vector2 accel = Vector2.ClampMagnitude(new Vector2(bodyAccel.x, bodyAccel.z), maxInertiaAccel);
        force -= accel * (inertiaScale * Mathf.Lerp(soberInertiaFraction, 1f, d));

        // Catch-step: steering into the lean puts your feet back under you.
        Vector2 intent = new Vector2(moveIntent.x, moveIntent.z);
        if (leanMag > 0.0001f && intent.sqrMagnitude > 0.0001f)
        {
            float align = Mathf.Clamp01(Vector2.Dot(intent, leanDir));
            force -= _lean * (catchStrength * align);
        }

        force -= _leanVel * Mathf.Lerp(soberDamping, wastedDamping, d);

        // Semi-implicit Euler.
        _leanVel += force * dt;
        _lean    += _leanVel * dt;

        if (_graceTimer > 0f)
        {
            _graceTimer -= dt;
            _lean = Vector2.ClampMagnitude(_lean, 0.95f);
        }
        _lean = Vector2.ClampMagnitude(_lean, 1.05f);

        UpdateState();
    }

    void UpdateState()
    {
        float amt = _lean.magnitude;

        if (!IsStaggering && amt >= staggerThreshold)
        {
            IsStaggering = true;
            OnStaggerStart?.Invoke();
        }
        else if (IsStaggering && amt <= staggerRecoverThreshold)
        {
            IsStaggering = false;
            OnStaggerRecover?.Invoke();
        }

        if (amt >= 1f && _graceTimer <= 0f)
        {
            Vector3 dir = LeanWorld.normalized;
            ResetBalance();
            _graceTimer = fallGracePeriod;
            OnFall?.Invoke(dir);
        }
    }

    // ── Public API ────────────────────────────────────────────

    /// <summary>Kick the player's balance. World-space force; scales up the drunker you are.
    /// Use for punches, shoves, cop tackles, collisions, explosions.</summary>
    public void ApplyImpulse(Vector3 worldForce)
    {
        _leanVel += new Vector2(worldForce.x, worldForce.z) * (impulseScale * Mathf.Lerp(0.5f, 1.5f, Drunk));
    }

    public void SetSobriety(float value) => sobriety = Mathf.Clamp01(value);

    public void ResetBalance()
    {
        _lean = Vector2.zero;
        _leanVel = Vector2.zero;
        if (IsStaggering)
        {
            IsStaggering = false;
            OnStaggerRecover?.Invoke();
        }
    }

    // ── Debug HUD (balance meter — candidate for the real HUD) ──

    void OnGUI()
    {
        if (!showDebugHud) return;

        const float size = 120f;
        Rect panel = new Rect(16f, Screen.height - size - 56f, size + 140f, size + 40f);
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(panel, Texture2D.whiteTexture);

        // Lean plot in the player's local frame (up = forward).
        Rect plot = new Rect(panel.x + 10f, panel.y + 10f, size, size);
        Vector2 c = plot.center;
        GUI.color = new Color(1f, 1f, 1f, 0.15f);
        GUI.DrawTexture(plot, Texture2D.whiteTexture);
        float r = size * 0.5f;
        DrawRing(c, r * staggerThreshold, new Color(1f, 0.6f, 0f, 0.6f));
        DrawRing(c, r, new Color(1f, 0.2f, 0.2f, 0.8f));

        Vector2 fwd = new Vector2(-_lastRight.y, _lastRight.x);
        Vector2 local = new Vector2(Vector2.Dot(_lean, _lastRight), Vector2.Dot(_lean, fwd));
        Vector2 dot = c + new Vector2(local.x, -local.y) * r;
        GUI.color = IsStaggering ? Color.red : Color.green;
        GUI.DrawTexture(new Rect(dot.x - 5f, dot.y - 5f, 10f, 10f), Texture2D.whiteTexture);

        GUI.color = Color.white;
        float tx = plot.xMax + 10f;
        GUI.Label(new Rect(tx, plot.y,       130f, 20f), $"Sobriety  {sobriety:0.00}");
        GUI.Label(new Rect(tx, plot.y + 20f, 130f, 20f), $"Balance   {Balance01 * 100f:0}%");
        GUI.Label(new Rect(tx, plot.y + 40f, 130f, 20f), IsStaggering ? "STAGGERING!" : "");
        if (debugSobrietyKeys)
            GUI.Label(new Rect(tx, plot.y + 80f, 130f, 40f), "[ / ]  drunker /\nsoberer");
    }

    static void DrawRing(Vector2 c, float radius, Color col)
    {
        GUI.color = col;
        const int segments = 32;
        for (int i = 0; i < segments; i++)
        {
            float a = i / (float)segments * Mathf.PI * 2f;
            Vector2 p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
            GUI.DrawTexture(new Rect(p.x - 1f, p.y - 1f, 2f, 2f), Texture2D.whiteTexture);
        }
    }
}
