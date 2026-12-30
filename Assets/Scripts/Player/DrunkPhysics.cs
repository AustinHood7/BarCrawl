using System;
using UnityEngine;

/// <summary>
/// DrunkPhysics — the balance model at the heart of BarCrawl.
///
/// One rule: the lean is momentum you didn't choose. The lean (world XZ, 1 = falling over) is the only
/// thing that moves you on its own; PlayerController turns it into drift (you go where you lean).
///
///   • Nudges      — smooth random noise pushes the lean; stronger the drunker you are.
///   • Momentum    — stop / turn hard → you pitch the way you were going. (PlayerController strips speeding up
///                   along your path, so a straight run builds speed instead of leaning you back.)
///   • Growth      — while moving, a lean past a small dead zone feeds itself, like falling. Ignore it and it
///                   runs away (up to Free Lean Limit, never a fall by itself).
///   • Correction  — steer against the lean to right yourself: the share of the stick pointing against it
///                   counts (straight against = full, diagonal = partial, sideways = none).
///   • Standing still — no move input for a moment: you sway and shuffle around the spot you stopped on
///                   (PlayerController feeds IdleOffset and caps the drift radius).
///   • Hits        — impulses (punches, cars, props, walls) push the lean and open the impact window; only
///                   then can you stagger (past 0.7) or fall (1.0). Staggers wear off.
///
/// Every drunk effect shows on the body (DrunkCharacterAnimator leans the model by the lean) before it moves
/// you, and every one can be corrected with the stick. Sobriety 0–1 (0 = wasted); Drunk = 1 − sobriety.
/// Owner-only randomness is fine: the result is synced through the lean.
/// </summary>
public class DrunkPhysics : MonoBehaviour
{
    [Header("Intoxication (0 = wasted, 1 = sober)")]
    [SerializeField, Range(0f, 1f)] private float sobriety = 0.2f;

    [Header("Balance — the lean is momentum")]
    [Tooltip("Smooth random push on your lean at full drunk (slow wandering noise).")]
    [SerializeField] private float nudgeStrength = 3f;
    [Tooltip("How quickly the nudge direction wanders.")]
    [SerializeField] private float nudgeFrequency = 0.3f;
    [Tooltip("Extra nudge when wasted (fraction, ramps in past Wasted Start).")]
    [SerializeField] private float nudgeWastedBoost = 0f;
    [Tooltip("Spring back to upright: sober / wasted.")]
    [SerializeField] private float settleSober = 14f;
    [SerializeField] private float settleWasted = 3.5f;
    [Tooltip("While moving, a lean past the dead zone feeds itself (you're falling that way). At full drunk.")]
    [SerializeField] private float leanGrowth = 3.5f;
    [SerializeField, Range(0f, 0.5f)] private float leanDeadZone = 0.12f;
    [Tooltip("Drunkenness where leans start to feed themselves.")]
    [SerializeField, Range(0f, 1f)] private float growthMinDrunk = 0.25f;
    [Tooltip("Righting from steering against the lean (straight against = full, diagonal = partial, sideways = none).")]
    [SerializeField] private float correctStrength = 9f;
    [Tooltip("Fraction of the correction lost when wasted.")]
    [SerializeField, Range(0f, 0.8f)] private float correctWastedLoss = 0.25f;
    [Tooltip("Lean damping: sober / wasted.")]
    [SerializeField] private float simpleDampingSober = 7f;
    [SerializeField] private float simpleDampingWasted = 3.5f;
    [Tooltip("Drunkenness where the wasted extras (bigger nudges, weaker correction) start to ramp in.")]
    [SerializeField, Range(0f, 1f)] private float wastedStart = 0.4f;

    [Header("Properly wasted (all ramp in past Wasted Start)")]
    [Tooltip("Extra nudge at full drunk (fraction).")]
    [SerializeField] private float wastedNudge = 1f;
    [Tooltip("Lurches: every few seconds the ground tips under a wasted player. A smooth shove on the lean, so you see it coming and can steer against it.")]
    [SerializeField] private float lurchForce = 7f;
    [SerializeField] private Vector2 lurchEvery = new Vector2(2.2f, 4.5f);
    [SerializeField] private float lurchTime = 0.7f;
    [Tooltip("Largest lean while idle, wasted.")]
    [SerializeField, Range(0f, 0.6f)] private float idleLeanWasted = 0.46f;

    [Header("Drugs (the mixers; felt sober, worse with drink)")]
    [Tooltip("Seconds until it's all the way up.")]
    [SerializeField] private float comeUp = 6f;
    [Tooltip("After that it rolls in waves this long (s).")]
    [SerializeField] private float waveTime = 24f;
    [Tooltip("Added to Impaired while you're on something: walking, punching, blocking and every weapon.")]
    [SerializeField, Range(0f, 0.5f)] private float drugImpairment = 0.18f;
    [Tooltip("Spark Dust: how hard your muscles twitch (lean speed), and how often (s).")]
    [SerializeField] private float twitch = 1.5f;
    [SerializeField] private Vector2 twitchEvery = new Vector2(0.45f, 1.3f);
    [Tooltip("Jellybeans: the street rolls like a deck. How far it leans you, and how long one roll takes (s).")]
    [SerializeField, Range(0f, 0.6f)] private float rollLean = 0.34f;
    [SerializeField] private float rollTime = 5.5f;

    [Header("Momentum")]
    [Tooltip("How much your body's acceleration throws your balance (turns, stops, starts).")]
    [SerializeField] private float inertiaScale = 0.22f;
    [Tooltip("Fraction of inertia felt when sober.")]
    [SerializeField, Range(0f, 1f)] private float soberInertiaFraction = 0.15f;
    [SerializeField] private float maxInertiaAccel = 30f;

    [Header("Standing still")]
    [Tooltip("No move input for this long = idle: you sway and shuffle in place instead of drifting off.")]
    [SerializeField] private float idleDelay = 0.35f;
    [Tooltip("Largest lean while idle (drift speed is lean × Lean Drift Speed, so this bounds the shuffle).")]
    [SerializeField, Range(0f, 0.6f)] private float idleLeanMax = 0.28f;
    [Tooltip("Nudge strength while idle (fraction).")]
    [SerializeField, Range(0f, 1f)] private float idleNudgeScale = 0.7f;
    [Tooltip("The lean steers you back toward where you stopped: lean per metre away.")]
    [SerializeField] private float idleTetherGain = 0.6f;
    [SerializeField] private float idleTetherStiffness = 8f;

    [Header("Sway rhythm (visual only: the animator's spine rock)")]
    [Tooltip("Sway cycles per second while standing still.")]
    [SerializeField] private float swayFrequency = 0.35f;
    [Tooltip("How much faster the sway cycles while moving (locks to your gait).")]
    [SerializeField] private float gaitCoupling = 0.5f;
    [Tooltip("Reference speed for gait coupling.")]
    [SerializeField] private float referenceSpeed = 4f;

    [Header("Impulses (hits, collisions, landings)")]
    [SerializeField] private float impulseScale = 0.6f;
    [Tooltip("A hit at least this strong (world force) opens the impact window: for a moment your balance can tip into a stagger or a fall.")]
    [SerializeField] private float impactWindowForce = 2f;
    [Tooltip("Seconds the impact window stays open after a hit.")]
    [SerializeField] private float impactWindow = 1f;
    [Tooltip("Force that tips you further once a hit pushes you past Tip Start. Scales with drunkenness.")]
    [SerializeField] private float tipStrength = 8f;
    [Tooltip("Lean where tipping starts during an impact: sober / wasted.")]
    [SerializeField, Range(0f, 1f)] private float tipStartSober = 0.75f;
    [SerializeField, Range(0f, 1f)] private float tipStartWasted = 0.65f;

    [Header("On your feet (no impact = no stagger / fall)")]
    [Tooltip("Without an impact your lean is softly held inside this (stagger starts at Stagger Threshold).")]
    [SerializeField, Range(0.3f, 0.95f)] private float freeLeanLimit = 0.62f;
    [Tooltip("Stiffness of the soft wall at Free Lean Limit.")]
    [SerializeField] private float freeLeanWall = 60f;
    [Tooltip("A hit at least this strong (world force: jab 3.5, haymaker 7, cars more) is a hard hit: a fall soon after it ragdolls.")]
    [SerializeField] private float hardHitForce = 5f;
    [Tooltip("Seconds after a hard hit during which a fall counts as hard (ragdoll).")]
    [SerializeField] private float hardHitWindow = 0.8f;

    [Header("Stagger & Fall")]
    [SerializeField, Range(0f, 1f)] private float staggerThreshold = 0.7f;
    [SerializeField, Range(0f, 1f)] private float staggerRecoverThreshold = 0.45f;
    [Tooltip("Settle spring left while staggering (from Stagger Min Drunk): you're off your feet, only steps save you.")]
    [SerializeField, Range(0f, 1f)] private float staggerRighting = 0.3f;
    [Tooltip("Momentum pushing a stagger outward (per drunkenness).")]
    [SerializeField] private float staggerPush = 0.8f;
    [Tooltip("How long an impact stagger lasts at most (it wears off): tipsy / fully wasted.")]
    [SerializeField] private float staggerTimeSober = 1.2f;
    [SerializeField] private float staggerTimeWasted = 2f;
    [Tooltip("Below this drunkenness staggers don't weaken your settle spring.")]
    [SerializeField, Range(0f, 1f)] private float staggerMinDrunk = 0.45f;
    [Tooltip("Seconds after getting up during which you can't fall again.")]
    [SerializeField] private float fallGracePeriod = 1.5f;

    [Header("Debug")]
    [SerializeField] private bool showDebugHud = true;
    [Tooltip("[ and ] change sobriety at runtime.")]
    [SerializeField] private bool debugSobrietyKeys = true;

    // ── Public read-outs ──────────────────────────────────────
    public float Sobriety => sobriety;
    public float Drunk => 1f - sobriety;
    /// <summary>0..1: how much worse you are at everything (walking, punching, every weapon). Nothing from the taxi,
    /// then it comes on early: about 0.4 after two drinks, 0.6 at half drunk, 1 wasted. Synced through sobriety.</summary>
    public float Impaired => Mathf.Min(1f, Mathf.Pow(Mathf.InverseLerp(0.1f, 1f, Drunk), 0.6f) + (Mix.Additive == Mixer.Plain ? 0f : drugImpairment));
    /// <summary>0..1: how hard Spark Dust is hitting right now (jumpy eyes and muscles, no brakes). Comes up, then rolls in
    /// waves, stronger the more you've drunk. Each machine counts its own waves: only the owner's move anything.</summary>
    public float Dust { get; private set; }
    /// <summary>0..1: how hard Jellybeans are hitting right now (the street rolls, the colours swim).</summary>
    public float Trip { get; private set; }
    Mixer _on;
    float _doseT, _twitchIn;
    void FeelDrugs(float dt)
    {
        var on = Mix.Additive;
        if (on != _on) { _on = on; _doseT = 0f; }
        _doseT += dt;
        float wave = 0.5f - 0.5f * Mathf.Cos(_doseT / waveTime * Mathf.PI * 2f);
        float want = Mathf.Lerp(0.6f, 1f, wave) * Mathf.Lerp(0.8f, 1f, Drunk), rate = dt / Mathf.Max(0.1f, comeUp);
        Dust = Mathf.MoveTowards(Dust, on == Mixer.SparkDust ? want : 0f, rate);
        Trip = Mathf.MoveTowards(Trip, on == Mixer.Jellybeans ? want : 0f, rate);
    }
    /// <summary>Where a drunk hand really points when you aim along <paramref name="aim"/>: a slow sway you can see
    /// on the weapon and time, up to <paramref name="degrees"/> to the side. Same on every machine (synced phase).</summary>
    public Vector3 SwayAim(Vector3 aim, float degrees = 9f) => aim.sqrMagnitude < 1e-6f ? aim : SwayTurn(aim, degrees) * aim;
    public Quaternion SwayTurn(Vector3 aim, float degrees = 9f)
    {
        float a = degrees * Impaired;
        Vector3 right = Vector3.Cross(Vector3.up, aim);
        if (a <= 0f || right.sqrMagnitude < 1e-4f) return Quaternion.identity;
        return Quaternion.AngleAxis(Mathf.Sin(_phase) * a, Vector3.up)
            * Quaternion.AngleAxis(Mathf.Sin(_phase * 1.7f + 1f) * a * 0.5f, right.normalized);
    }
    NetworkPlayer _player;
    public DrinkMix Mix => _player && _player.IsSpawned ? _player.Mix : default;
    /// <summary>Is this move yours right now: the last bottle, or a house power you've collected?</summary>
    public bool Can(DrinkMove move) => Mix.Can(move);
    /// <summary>What Dodge does in the air. A bottle move comes first. With both house powers, steering flies you and letting go drops you.</summary>
    public DrinkMove AirDodge(bool steering)
    {
        var mix = Mix;
        if (mix.Move is DrinkMove.Dash or DrinkMove.HeavyDrop) return mix.Move;
        bool slam = mix.Can(DrinkMove.Eruption), fly = mix.Can(DrinkMove.FlyingPress);
        return fly && (steering || !slam) ? DrinkMove.FlyingPress : slam ? DrinkMove.Eruption : DrinkMove.None;
    }
    public bool Wears(BarGood good) => _player && _player.IsSpawned && _player.Has(good);
    public bool Wears(Ware ware) => _player && _player.Wears(ware);
    public int Level(Perk perk) => _player ? _player.Level(perk) : 0;
    public float Level(Trait trait) => Mix[trait] * (.1f + .15f * Drunk);
    public bool Combo(Trait a, Trait b) => Drunk >= DrinkMix.Threshold && Mix.Pair(a,b);
    public bool Liability => Drunk >= DrinkMix.Threshold && Mix.Liability;
    public float CrewBalance { get; private set; }
    public bool CrewGuard { get; private set; }
    public bool CrewPower { get; private set; }

    // Strongest nearby social influence wins. No stacking from overlapping auras.
    void SampleCrew()
    {
        CrewBalance = Level(Trait.Social);
        CrewGuard = Combo(Trait.Social,Trait.Fearless);
        CrewPower = Combo(Trait.Social,Trait.Rowdy);
        if (!_player || !_player.IsSpawned) return;
        foreach (var friend in NetworkPlayer.All)
        {
            if (!friend || friend == _player || !friend.IsSpawned ||
                (friend.transform.position - transform.position).sqrMagnitude > 25f) continue;
            var ally = friend.Controller.Drunkness;
            CrewBalance = Mathf.Max(CrewBalance,ally.Level(Trait.Social));
            CrewGuard |= ally.Combo(Trait.Social,Trait.Fearless);
            CrewPower |= ally.Combo(Trait.Social,Trait.Rowdy);
        }
    }

    /// <summary>World-space balance offset (XZ). Magnitude 0..1, 1 = falling over.</summary>
    public Vector3 LeanWorld => new Vector3(_lean.x, 0f, _lean.y);
    public float LeanAmount => _lean.magnitude;
    /// <summary>1 = perfectly balanced, 0 = about to fall. Good for a HUD meter.</summary>
    public float Balance01 => 1f - Mathf.Clamp01(_lean.magnitude);
    public bool IsStaggering { get; private set; }
    public float SwayPhase => _phase;
    /// <summary>How hard this stagger lurches (randomised per stagger, ≈0.9–1.15).</summary>
    public float StaggerIntensity { get; private set; } = 1f;
    /// <summary>0 below Wasted Start, ramps to 1 at full drunk.</summary>
    public float Wasted => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(wastedStart, 1f, Drunk));
    /// <summary>0..1 how much of the stagger timer is used up (0 when not staggering). For HUD / camera.</summary>
    public float StaggerDanger => IsStaggering && _staggerLimit > 0f ? Mathf.Clamp01(_staggerTime / _staggerLimit) : 0f;
    /// <summary>No move input for a moment and nothing hit you: you sway in place. Owner only.</summary>
    public bool IsIdle { get; private set; }
    /// <summary>Owner only: world offset of the body from where it went idle (PlayerController sets it).</summary>
    public Vector3 IdleOffset { get; set; }
    /// <summary>True for a moment after a hit / impact: your balance can stagger or fall.</summary>
    public bool InImpact => _impactTimer > 0f;
    /// <summary>True for a moment after getting up, when you can't fall.</summary>
    public bool InGrace => _graceTimer > 0f;

    public event Action OnStaggerStart;
    public event Action OnStaggerRecover;
    /// <summary>Fired once when balance is lost. Arg = world fall direction.</summary>
    public event Action<Vector3> OnFall;
    /// <summary>True if the last fall came from a hard hit (ragdoll); false = lost your balance (animated fall).</summary>
    public bool LastFallHard { get; private set; }

    // ── State ─────────────────────────────────────────────────
    private Vector2 _lean;
    private Vector2 _leanVel;
    private float _phase;
    private float _noiseT;
    private float _seed;
    private float _graceTimer;
    private Vector2 _lastRight = Vector2.right;
    private float _idleTimer, _idleBlend;
    private float _staggerTime, _staggerLimit;
    private float _hardHitTimer, _impactTimer;
    private float _lurchIn = 2f, _lurchLeft;
    private Vector2 _lurchDir;
    private PlayerInputReader _input;

    void Awake()
    {
        _player = GetComponent<NetworkPlayer>();
        _seed = UnityEngine.Random.Range(0f, 100f);
        _phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f); // players out of sync
    }

    void Update()
    {
        FeelDrugs(Time.deltaTime);
        if (!debugSobrietyKeys) return;
        if (_input == null) _input = GetComponent<PlayerInputReader>();
        if (_input == null) return;
        if (_input.SoberDownPressed) SetSobriety(sobriety - 0.1f);
        if (_input.SoberUpPressed)   SetSobriety(sobriety + 0.1f);
    }

    /// <summary>
    /// Advance the balance simulation. Called by PlayerController from FixedUpdate.
    /// </summary>
    /// <param name="bodyAccel">World acceleration of the player's controlled movement (m/s²).</param>
    /// <param name="moveIntent">World direction the player is steering, magnitude 0..1.</param>
    /// <param name="speed">Current horizontal speed (m/s).</param>
    /// <param name="facingRight">Player's right vector.</param>
    public void Step(Vector3 bodyAccel, Vector3 moveIntent, float speed, Vector3 facingRight, float dt)
    {
        float d = Drunk;
        float wasted = Wasted;

        SampleCrew();
        // Visual rhythm only (the animator's spine rock reads SwayPhase).
        _phase  += dt * Mathf.PI * 2f * swayFrequency * (1f + gaitCoupling * Mathf.Min(speed / referenceSpeed, 2f));
        _noiseT += dt * nudgeFrequency * (1f + 0.6f * wasted + Level(Trait.Wired));
        Vector2 right = new Vector2(facingRight.x, facingRight.z);
        if (right.sqrMagnitude > 0.0001f) _lastRight = right.normalized;

        Vector2 intent = new Vector2(moveIntent.x, moveIntent.z);
        float inMag = Mathf.Min(1f, intent.magnitude);
        bool moving = inMag > 0.05f;
        bool hit = _impactTimer > 0f || IsStaggering;
        _idleTimer = moving ? 0f : _idleTimer + dt;
        IsIdle = !moving && _idleTimer >= idleDelay && !hit;
        _idleBlend = Mathf.MoveTowards(_idleBlend, IsIdle ? 1f : 0f, dt / 0.5f);

        float leanMag = _lean.magnitude;
        Vector2 leanDir = leanMag > 0.0001f ? _lean / leanMag : Vector2.zero;

        // 1. Drunk nudges: two octaves of smooth noise, so it drifts and occasionally lurches, never snaps.
        Vector2 n1 = new Vector2(Mathf.PerlinNoise(_noiseT, _seed) * 2f - 1f,
                                 Mathf.PerlinNoise(_seed + 37.1f, _noiseT) * 2f - 1f);
        Vector2 n2 = new Vector2(Mathf.PerlinNoise(_noiseT * 2.7f, _seed + 19.3f) * 2f - 1f,
                                 Mathf.PerlinNoise(_seed + 53.7f, _noiseT * 2.7f) * 2f - 1f);
        Vector2 force = (n1 + 0.5f * n2) * (nudgeStrength * (1f + .5f * Level(Trait.Social) + (Liability ? .6f : 0f)) * Impaired * (1f + (nudgeWastedBoost + wastedNudge) * wasted)
                                            * Mathf.Lerp(1f, idleNudgeScale, _idleBlend));

        // Lurches: one long heave across your path, never a snap.
        if (wasted > 0.05f && !hit && _graceTimer <= 0f)
        {
            _lurchIn -= dt;
            if (_lurchIn <= 0f)
            {
                _lurchIn = Mathf.Lerp(lurchEvery.y, lurchEvery.x, wasted) * UnityEngine.Random.Range(0.8f, 1.3f);
                _lurchLeft = lurchTime;
                Vector2 across = moving ? new Vector2(-intent.y, intent.x).normalized : UnityEngine.Random.insideUnitCircle.normalized;
                _lurchDir = (UnityEngine.Random.value < 0.5f ? -across : across) + UnityEngine.Random.insideUnitCircle * 0.35f;
            }
        }
        if (_lurchLeft > 0f)
        {
            force += _lurchDir * (lurchForce * wasted * Mathf.Sin(Mathf.Clamp01(_lurchLeft / lurchTime) * Mathf.PI));
            _lurchLeft -= dt;
        }

        // Spark Dust: muscles that won't sit still. Small jerks, never enough to put you over.
        if (Dust > 0.05f && !hit && _graceTimer <= 0f && (_twitchIn -= dt) <= 0f)
        {
            _twitchIn = UnityEngine.Random.Range(twitchEvery.x, twitchEvery.y);
            _leanVel += UnityEngine.Random.insideUnitCircle.normalized * (twitch * Dust);
        }
        // Jellybeans: one long roll from side to side, slowly turning. You can feel the next one coming.
        if (Trip > 0.01f)
        {
            float heading = _doseT * 0.13f;
            Vector2 axis = new Vector2(Mathf.Cos(heading), Mathf.Sin(heading));
            if (moving) axis = new Vector2(-intent.y, intent.x).normalized;
            force += axis * (Mathf.Sin(_doseT / rollTime * Mathf.PI * 2f) * rollLean * Trip * Mathf.Max(Settle(d), 5f));
        }

        // 2. Settle back upright (weak when drunk); off your feet only steps save you.
        float settle = Settle(d);
        if (IsStaggering && d >= staggerMinDrunk) settle *= staggerRighting;
        force -= _lean * settle;

        // 3. Moving: a lean past the dead zone feeds itself, like falling. Ignore it and it runs away.
        float grow = leanGrowth * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(growthMinDrunk, 1f, d)) * (1f - _idleBlend);
        force += leanDir * (grow * Mathf.Max(0f, leanMag - leanDeadZone));

        // 4. Push against the lean to right yourself: the share of the stick pointing against it counts.
        if (moving && leanMag > 0.0001f)
        {
            float against = Mathf.Clamp01(-Vector2.Dot(intent / intent.magnitude, leanDir)) * inMag;
            force -= _lean * (correctStrength * (1f + .55f * CrewBalance) * (1f - correctWastedLoss * wasted) * against);
        }

        // 5. Your own momentum: stop hard / turn hard → pitch the way you were going.
        Vector2 accel = Vector2.ClampMagnitude(new Vector2(bodyAccel.x, bodyAccel.z), maxInertiaAccel);
        force -= accel * (inertiaScale * Mathf.Lerp(soberInertiaFraction, 1f, d));

        // 6. Standing still: the lean steers you back toward the spot you stopped on.
        if (_idleBlend > 0f)
        {
            Vector2 off = new Vector2(IdleOffset.x, IdleOffset.z);
            Vector2 want = Vector2.ClampMagnitude(-off * idleTetherGain, idleLeanMax * 0.8f);
            force += (want - _lean) * (idleTetherStiffness * _idleBlend * (1f - 0.65f * wasted));
        }

        // 7. Hits: only an impact can tip you past the point of no return.
        float tipStart = Mathf.Lerp(tipStartSober, tipStartWasted, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 1f, d)));
        if (hit) force += leanDir * (tipStrength * d * Mathf.Max(0f, leanMag - tipStart));
        else if (leanMag > freeLeanLimit)
        {
            // On your feet: a soft wall instead of a cliff. You lurch, you don't go over.
            force -= leanDir * ((leanMag - freeLeanLimit) * freeLeanWall);
            float outward = Vector2.Dot(_leanVel, leanDir);
            if (outward > 0f) force -= leanDir * (outward * 8f);
        }
        if (IsStaggering && leanMag > 0.0001f)
            force += leanDir * (staggerPush * d * StaggerIntensity);   // momentum carries you on

        force -= _leanVel * Damping(d);

        // Semi-implicit Euler.
        _leanVel += force * dt;
        _lean    += _leanVel * dt;

        if (_graceTimer > 0f)
        {
            _graceTimer -= dt;
            _lean = Vector2.ClampMagnitude(_lean, 0.6f);   // just got up: a moment to find your feet
        }
        if (IsStaggering) _staggerTime += dt;
        if (_hardHitTimer > 0f) _hardHitTimer -= dt;
        if (_impactTimer > 0f) _impactTimer -= dt;

        // Idle: a hard cap (eased in by the idle blend) so the shuffle stays a shuffle.
        float cap = hit ? 1.05f : Mathf.Lerp(freeLeanLimit + 0.15f, Mathf.Lerp(idleLeanMax, idleLeanWasted, wasted), _idleBlend);
        if (_lean.magnitude > cap)
        {
            Vector2 dir = _lean.normalized;
            _lean = dir * cap;
            float outward = Vector2.Dot(_leanVel, dir);
            if (outward > 0f) _leanVel -= dir * outward;
        }

        UpdateState();
    }

    float Settle(float d) => Mathf.Lerp(settleSober, settleWasted, Impaired);
    float Damping(float d) => Mathf.Lerp(simpleDampingSober, simpleDampingWasted, d);

    void UpdateState()
    {
        float amt = _lean.magnitude;

        if (!IsStaggering && amt >= staggerThreshold && _impactTimer > 0f)
        {
            IsStaggering = true;
            _staggerTime = 0f;
            _staggerLimit = Mathf.Lerp(staggerTimeSober, staggerTimeWasted, Mathf.InverseLerp(0.3f, 1f, Drunk));
            StaggerIntensity = UnityEngine.Random.Range(0.9f, 1.15f);
            OnStaggerStart?.Invoke();
        }
        else if (IsStaggering && (amt <= staggerRecoverThreshold || (_staggerLimit > 0f && _staggerTime >= _staggerLimit)))
        {
            IsStaggering = false;
            OnStaggerRecover?.Invoke();
        }

        // Only an impact can take you down: a hit / slam pushing the lean all the way over.
        if (amt >= 1f && (_impactTimer > 0f || IsStaggering) && _graceTimer <= 0f) Fall(LeanWorld, false);
    }

    void Fall(Vector3 dir, bool hard)
    {
        LastFallHard = hard || _hardHitTimer > 0f;
        _hardHitTimer = 0f;
        dir.y = 0f;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : new Vector3(-_lastRight.y, 0f, _lastRight.x);
        ResetBalance();
        _graceTimer = fallGracePeriod;
        OnFall?.Invoke(dir);
    }

    // ── Public API ────────────────────────────────────────────

    /// <summary>Knock the player over right now (unless they just got up). World direction.
    /// hard = slammed into something (ragdoll); otherwise an animated fall (trips).</summary>
    public void KnockOut(Vector3 worldDir) { _graceTimer = 0f; Fall(worldDir, true); }

    public void ForceFall(Vector3 worldDir, bool hard = false)
    {
        if (_graceTimer > 0f) return;
        Fall(worldDir, hard);
    }

    /// <summary>
    /// You hit something big: open the impact window and throw your balance away from it, sized to peak
    /// at <paramref name="peak"/> (0.7 = stagger, 1 = fall). World direction (away from what you hit).
    /// </summary>
    public void ImpactStagger(Vector3 worldDir, float peak)
    {
        if (_graceTimer > 0f) return;
        Vector2 dir = new Vector2(worldDir.x, worldDir.z);
        if (dir.sqrMagnitude < 0.0001f) return;
        dir.Normalize();
        _impactTimer = Mathf.Max(_impactTimer, impactWindow);
        // Initial speed that makes the damped settle spring (from the current lean) peak at the target.
        float d = Drunk;
        float w = Mathf.Sqrt(Mathf.Max(Settle(d), 0.5f));
        float c = Damping(d);
        float z = Mathf.Min(0.95f, c / (2f * w)), q = Mathf.Sqrt(1f - z * z);
        float need = Mathf.Max(0f, peak - Vector2.Dot(_lean, dir));
        _leanVel = _leanVel - dir * Vector2.Dot(_leanVel, dir) + dir * (need * w * Mathf.Exp(z / q * Mathf.Atan2(q, z)));
    }

    /// <summary>Kick the player's balance. World-space force; scales up the drunker you are.
    /// Use for punches, shoves, cop tackles, collisions, explosions.</summary>
    /// <param name="fromImpact">false for your own moves (whiffs, swinging a prop): they push your balance
    /// around but never open the impact window, so they can't stagger or floor you.</param>
    public void ApplyImpulse(Vector3 worldForce, bool fromImpact = true)
    {
        if (!fromImpact) worldForce *= 1f + Level(Trait.Rowdy) * .35f;
        float f = worldForce.magnitude;
        if (fromImpact && f >= hardHitForce) _hardHitTimer = hardHitWindow;
        if (fromImpact && f >= impactWindowForce) _impactTimer = Mathf.Max(_impactTimer, impactWindow);
        _leanVel += new Vector2(worldForce.x, worldForce.z) * (impulseScale * Mathf.Lerp(0.5f, 1.5f, Drunk));
    }

    public void SetSobriety(float value) => sobriety = Mathf.Clamp01(value);

    /// <summary>Show the on-screen balance HUD (local player only).</summary>
    public bool ShowDebugHud { get => showDebugHud; set => showDebugHud = value; }

    /// <summary>
    /// Multiplayer: for players simulated on another machine. Overwrites the read-outs so the
    /// animator and camera see the owner's balance state. <see cref="Step"/> is never called on them.
    /// </summary>
    public void ApplyRemoteState(Vector3 leanWorld, float remoteSobriety, bool staggering, float swayPhase)
    {
        _lean = new Vector2(leanWorld.x, leanWorld.z);
        sobriety = Mathf.Clamp01(remoteSobriety);
        IsStaggering = staggering;
        _phase = swayPhase;
    }

    public void ResetBalance()
    {
        _lean = Vector2.zero;
        _leanVel = Vector2.zero;
        _lurchLeft = 0f;
        _staggerTime = 0f;
        if (IsStaggering)
        {
            IsStaggering = false;
            OnStaggerRecover?.Invoke();
        }
    }

    // ── Debug HUD (balance meter — candidate for the real HUD) ──

    void OnGUI()
    {
        if (!showDebugHud || (TryGetComponent<PlayerController>(out var pc) && pc.CameraRig != null && pc.CameraRig.Showcase)) return;

        const float size = 120f;
        Rect panel = new Rect(16f, Screen.height * .86f - size - 56f, size + 140f, size + 40f);
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(panel, Texture2D.whiteTexture);

        // Lean plot in the player's local frame (up = forward).
        Rect plot = new Rect(panel.x + 10f, panel.y + 10f, size, size);
        Vector2 c = plot.center;
        GUI.color = new Color(1f, 1f, 1f, 0.15f);
        GUI.DrawTexture(plot, Texture2D.whiteTexture);
        float r = size * 0.5f;
        DrawRing(c, r * freeLeanLimit, new Color(1f, 1f, 1f, 0.35f));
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
        GUI.Label(new Rect(tx, plot.y + 40f, 130f, 20f), IsStaggering ? $"STAGGERING! {StaggerDanger * 100f:0}%" : InImpact ? "impact" : "");
        GUI.Label(new Rect(tx, plot.y + 60f, 130f, 20f), IsIdle ? "idle (swaying in place)" : "");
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
