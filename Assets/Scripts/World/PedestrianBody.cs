using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

/// <summary>What the host tells a pedestrian to do (see <see cref="PedestrianNet"/>).
/// Stagger / Down: they were hit. Watch / Scatter / Film: something happened near them (bystanders).</summary>
public enum PedReaction : byte { None, Stagger, Down, Watch, Scatter, Film, Block, Counter, Dodge, Pursue, Disengage, Retreat, StopCombo, SeekWeapon, Brace,
    /// <summary>Charge / fall over by themselves / go through a knocked out player's pockets / run with the money / money back / money gone.</summary>
    Rush, Trip, Frisk, Steal, Recover, Escape,
    /// <summary>Put the boot in on somebody who's down / half beaten and furious.</summary>
    Stomp, Enrage }

/// <summary>Who a pedestrian is: decides what they do after a hit and as a bystander. Seeded from the city.</summary>
public enum PedPersonality : byte { Calm, Timid, Grumpy, Drunk, Filmer }

/// <summary>
/// One pedestrian's reactions.
///   hit:       Scenery → Stagger | Down → GettingUp → (personality follow-up) → Returning → Scenery
///   follow-up: Calm glares, Timid flees, Grumpy pursues and punches the hitter, Drunk wobbles on, Filmer films
///   bystander: Watch (turn, step back, look), Scatter (flee), Film (phone out)
///
/// Ownership: local on every machine. The host decides the reaction and broadcasts it (PedestrianNet) with
/// the culprit's client id and the incident point; personalities and every timing come from the seed and the
/// event. The host commits attacks and verifies contact. The victim resolves guard and balance.
/// While Busy, PedestrianSystem stops moving this person and only tells it
/// where it belongs (<see cref="HomeWorld"/>); Returning walks it back there, then the crowd takes over again.
/// Limp bodies are local, so after a knockdown people may stand up a little apart on different screens.
///
/// Off the loop (phase 3): fleeing, confronting and walking home follow <see cref="CityNavMesh"/> paths (straight
/// lines until it's baked). Every machine walks the same path; the host streams the positions of everyone who's
/// off their loop (PedestrianNet, 5 Hz) and clients ease toward them (<see cref="NetPose"/>).
/// </summary>
public partial class PedestrianBody : MonoBehaviour
{
    public enum State { Scenery, Stagger, Down, GettingUp, Watch, Flee, Confront, Shove, Returning, Dodge, Rush, Frisk, Stomp, Roar }

    public const ulong NoTarget = ulong.MaxValue;
    static readonly int SpeedId = Animator.StringToHash("Speed");
    const int MaxLimp = 4;            // ragdolls at once; past this, knockdowns use the animated fall
    static int _limpCount;
    public NpcCombatAI Combat { get; private set; }
    public bool Fighting => Current == State.Confront || Current == State.Shove || Dodging || Rushing || Frisking || Stomping || Roaring;
    public ulong PursuitTarget => Current == State.Confront ? _target : NoTarget;
    double _lastEvent = double.NegativeInfinity;
    bool _retreatOnRecovery;

    public bool AcceptEvent(double time)
    {
        if (time < _lastEvent) return false;
        _lastEvent = time;
        return true;
    }

    bool Host => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

    public int Id { get; private set; }
    public float Drunk { get; private set; }
    public PedPersonality Personality { get; private set; }
    public State Current { get; private set; } = State.Scenery;
    public bool Busy => Current != State.Scenery;
    /// <summary>Hit, down or getting up: bystander events leave them alone.</summary>
    public bool Hurt => Current == State.Stagger || Current == State.Down || Current == State.GettingUp;
    /// <summary>Where this person belongs right now (world); set by PedestrianSystem.</summary>
    public Vector3 HomeWorld { get; set; }
    public Quaternion HomeRotation { get; set; } = Quaternion.identity;
    /// <summary>Set when they arrive back home; PedestrianSystem clears it after re-syncing to the clock.</summary>
    public bool JustReturned { get; set; }
    /// <summary>Host only: when the last reaction started (cooldowns).</summary>
    internal float LastImpactTime = -99f;
    public float LastEventTime { get; set; } = -99f;
    /// <summary>Head look-at / phone (local, cosmetic).</summary>
    public PedestrianIK IK => _ik;
    public GuardDirection GuardSide { get; private set; }
    // Guard names are always relative to the defender. Mirror a side when facing them.
    public GuardDirection CounterSide { get; private set; }
    int _punchIndex;
    public const float PunchRelease = 0.68f, PunchContact = 0.88f, PunchEnd = 1.32f;
    public static GuardDirection MirrorSide(GuardDirection side) => side switch
    {
        GuardDirection.Left => GuardDirection.Right,
        GuardDirection.Right => GuardDirection.Left,
        _ => side
    };

    public bool Facing(Vector3 point)
    {
        Vector3 to = Flat(point - transform.position);
        return to.sqrMagnitude < 3.5f * 3.5f && Vector3.Dot(transform.forward, to.normalized) > 0.35f;
    }

    /// <summary>Would this punch land on a raised guard? Same rule the host applies.</summary>
    public bool Guards(GuardDirection incoming, Vector3 from) =>
        incoming != GuardDirection.None && (GuardSide == incoming || Walled) && Facing(from);

    float _openUntil = -99f;
    /// <summary>A bouncer with his arms up: no punch from the front gets through. A shove, a throw, something heavy or a hit from
    /// behind staggers him, and that opens him up for <see cref="OpenFor"/> seconds, on every machine.</summary>
    internal bool Walled => Combat != null && Combat.Profile.blocks && !Hurt && Time.time >= _openUntil && !Combat.Scared(Time.time) && !Exposed && !Committed && !_panic;
    internal const float OpenFor = 2.6f;

    float _bruise, _bruisedAt = -99f;
    /// <summary>Host: punishment an ordinary person has taken in this flurry. A second and a half off clears it.</summary>
    internal float Bruise(float force, float now)
    {
        if (now - _bruisedAt > 1.5f) _bruise = 0f;
        _bruisedAt = now;
        return _bruise += force;
    }

    /// <summary>Seconds a hit rocks them. The host sends it, so everyone sees the same opening.</summary>
    internal float StaggerTime(bool rocked) =>
        (Combat?.Profile.staggerSeconds ?? (Personality == PedPersonality.Drunk ? 0.8f : 0.55f)) * (rocked ? 2.3f : 1f);

    // What the host last said about their condition, for the bars over their head.
    public float ShownHealth { get; private set; } = 1f;
    public float ShownStun { get; private set; }
    public float ShownAt { get; private set; } = -99f;
    internal void ShowCondition(float health, float stun)
    {
        ShownHealth = health;
        ShownStun = stun;
        ShownAt = Time.time;
    }
    public ulong Opponent => _target;
    /// <summary>0..1 while an attack is loading (fakes too), 0 otherwise. 1 = contact.</summary>
    public float Telegraph => Stomping ? (_t < BootContact ? Mathf.Clamp(_t / BootContact, 0.01f, 1f) : 0f) : Rushing ? Mathf.Clamp(_t / (RushWind + 0.6f), 0.01f, 1f) : Current != State.Shove || _t >= PunchContact ? 0f :
        Mathf.Clamp(Feinting ? (FeintTime + _t) / PunchContact : _t / PunchContact, 0.01f, 1f);

    float _swingSeen;
    ulong _watching = NoTarget;
    GuardDirection _opening;
    float _noticedAt, _counterReady;
    bool _stepIn, _chained;
    GuardDirection _followUp, _third, _feint;
    const float FeintTime = 0.76f;
    public bool Feinting => Current == State.Shove && _t < 0f;
    public GuardDirection FeintSide => Feinting ? _feint : GuardDirection.None;

    public struct PunchPlan : INetworkSerializeByMemcpy
    {
        public GuardDirection First, Second, Third, Fake;
        public bool StepIn;
        /// <summary>A haymaker: slow, goes through a block. Fast: thrown in a rage.</summary>
        public bool Heavy, Fast;
        public int Count => Third != GuardDirection.None ? 3 : Second != GuardDirection.None ? 2 : 1;
    }

    static GuardDirection OtherHand(GuardDirection side, bool vertical)
    {
        bool right = side == GuardDirection.Left || side == GuardDirection.High;
        return right ? (vertical ? GuardDirection.Low : GuardDirection.Right)
                     : (vertical ? GuardDirection.High : GuardDirection.Left);
    }

    public static PunchPlan Plan(GuardDirection first, bool punish, int seed)
    {
        var random = new System.Random(seed);
        double roll = random.NextDouble();
        var plan = new PunchPlan { First = first, StepIn = punish };
        if (roll >= (punish ? 0.20 : 0.50))
        {
            plan.Second = OtherHand(first, random.Next(2) == 0);
            if (roll >= (punish ? 0.70 : 0.85))
                plan.Third = OtherHand(plan.Second, first == GuardDirection.Left || first == GuardDirection.Right);
        }
        if (random.NextDouble() < 0.18) plan.Fake = OtherHand(first, random.Next(2) == 0);
        return plan;
    }

    void PreparePunches(PunchPlan plan)
    {
        _comboHits = 0;
        _heavy = plan.Heavy;
        _fast = plan.Fast;
        CounterSide = plan.First;
        _followUp = plan.Second;
        _third = plan.Third;
        _feint = plan.Fake;
        _stepIn = plan.StepIn;
        _chained = false;
        _t = _feint == GuardDirection.None ? 0f : -FeintTime;
    }
    float _backOffUntil;
    float _dodgeReady, _reverseAt;
    int _orbitSign;
    Vector3 _retreat;
    GuardDirection _reply;
    public bool Dodging => Current == State.Dodge;
    float CounterRate => Combat?.Profile.attackRate ?? 1.45f;
    // The plan carries the pace, so every machine lands the same punch at the same moment.
    bool _heavy, _fast;
    static float PaceOf(bool heavy, bool fast) => (heavy ? .6f : 1f) * (fast ? 1.15f : 1f);
    float Pace => CounterRate * PaceOf(_heavy, _fast);
    /// <summary>Winding up a haymaker: about a second in which any clean punch stops it.</summary>
    public bool LoadingHeavy => Current == State.Shove && _heavy && _t < PunchContact;
    /// <summary>When somebody last hit them out of a haymaker.</summary>
    public float StoppedHeavyAt { get; private set; } = -99f;
    internal bool Committed => Current == State.Shove && _t >= (_heavy ? .7f : .24f) && _t < PunchContact;
    internal bool Exposed => Rushing || Roaring || LoadingHeavy && _t < .7f || Current == State.Shove && _t >= PunchContact || Time.time < _backOffUntil;

    GuardDirection _cover;
    double _coverUntil;
    internal void RememberPunch(GuardDirection side, double time)
    {
        _cover = side;
        _coverUntil = time + .63;
    }

    bool Covering(double now) => _cover != GuardDirection.None && now < _coverUntil;

    // Use the shared clock so a remote player's view and the host's block agree.
    GuardDirection ChooseGuard(double now)
    {
        if (Combat.Profile.blocks) return Time.time < _openUntil ? GuardDirection.None : GuardDirection.High;
        if (Covering(now)) return _cover;
        double beat = now / (1.45 + 0.75 * Hash01(Id, 7)) + Hash01(Id, 12);
        int phase = (int)beat;
        // Alternate a side guard with high / low cover. Vary the order by fighter.
        int slot = (phase + Id) & 3;
        if (slot == 0) return GuardDirection.Left;
        if (slot == 2) return GuardDirection.Right;
        return (slot == 1) == ((Id & 4) == 0) ? GuardDirection.High : GuardDirection.Low;
    }

    void UpdateGuard()
    {
        GuardSide = GuardDirection.None;
        if (SeekingWeapon) return;
        NetworkPlayer opponent = null;
        if (Combat != null && !Combat.Scared(Time.time) && !Hurt && _ik != null &&
            !Dodging && Current != State.Shove && Current != State.Flee && !Rushing && !Frisking && !Stomping && !Roaring)
        {
            float nearest = float.MaxValue;
            foreach (var player in NetworkPlayer.All)
            {
                if (player == null || !player.IsSpawned || !Facing(player.transform.position)) continue;
                if ((Current == State.Confront || Combat.Engaged) ? player.OwnerClientId != _target : !player.FistUp) continue;
                float distance = (player.transform.position - transform.position).sqrMagnitude;
                if (distance < nearest) { nearest = distance; opponent = player; }
            }
        }
        if (opponent == null)
        {
            _watching = NoTarget;
            _opening = GuardDirection.None;
            _swingSeen = 0f;
            return;
        }
        var nm = NetworkManager.Singleton;
        var choice = ChooseGuard(nm.ServerTime.Time);
        if (_ik.Guard(choice)) GuardSide = choice;
        if (!nm.IsServer) return;

        if (opponent.ReadSwing != PlayerCombat.SwingRead.BigSwing) _swingSeen = 0f;
        else if (_swingSeen == 0f) _swingSeen = Time.time;
        Vector3 to = opponent.transform.position - transform.position;
        if (Time.time < _backOffUntil || !Combat.Ready(Time.time) || Covering(nm.ServerTime.Time)) return;
        var net = PedestrianNet.Instance;
        if (net == null || opponent.Controller.IsFallen || Mathf.Abs(to.y) > 1.1f) return;
        float range = Flat(to).magnitude;
        if (Combat.Profile.dodgeHeavySwings && range <= 2.05f && Time.time >= _dodgeReady &&
            _swingSeen > 0f && Time.time - _swingSeen >= Combat.Profile.dodgeReaction && Clear(-Flat(to).normalized, 0.55f) > 0.25f &&
            ClearSight(opponent))
        {
            net.StartDodge(this, opponent);
            return;
        }
        if (Current == State.Scenery && range < 2.2f && opponent.FistUp && ClearSight(opponent))
            net.Engage(this, opponent);
        var side = opponent.ExposedSide;
        if (Time.time < _counterReady || range > 1.85f) side = GuardDirection.None;
        if (_watching != opponent.OwnerClientId || side != _opening)
        {
            _watching = opponent.OwnerClientId;
            _opening = side;
            _noticedAt = Time.time;
        }
        if (side == GuardDirection.None || Time.time - _noticedAt < 0.17f + 0.16f * Hash01(Id, 11)) return;
        // A short feint can disappear before they react. Never punch through a wall.
        if (ClearSight(opponent) && !net.TryCounter(this, opponent, side)) _noticedAt = Time.time;
    }

    internal bool CanRiposte(NetworkPlayer player) =>
        Flat(player.transform.position - transform.position).magnitude <= 1.85f && ClearSight(player);

    const float ChainSkip = .17f;
    internal float ExchangeSeconds(PunchPlan plan) =>
        (PunchEnd * plan.Count - ChainSkip * (plan.Count - 1) +
            (plan.Fake == GuardDirection.None ? 0f : FeintTime)) / (CounterRate * PaceOf(plan.Heavy, plan.Fast));

    bool ClearSight(NetworkPlayer player) =>
        !Physics.Linecast(transform.position + Vector3.up * 1.25f,
            player.transform.position + Vector3.up * 0.3f, out var hit,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
            hit.collider.GetComponentInParent<NetworkPlayer>() == player;

    // Keep facing the opponent while moving sideways. Reverse early near a wall.
    void Circle(Vector3 to, float dt, float room = 1.46f)
    {
        float distance = to.magnitude;
        Vector3 forward = to.normalized;
        if (_orbitSign == 0) _orbitSign = (Id & 1) == 0 ? 1 : -1;
        if (Time.time >= _reverseAt)
        {
            _orbitSign *= -1;
            _reverseAt = Time.time + 1.55f + 1.15f * Hash01(Id, Time.frameCount);
        }
        Vector3 tangent = Vector3.Cross(Vector3.up, forward) * _orbitSign;
        float desired = room + 0.13f * Mathf.Sin(Time.time * 2f + Id);
        float lateral = 0.82f + 0.24f * Mathf.Sin(Time.time * 3f + Id);
        Vector3 move = tangent * lateral + forward * Mathf.Clamp((distance - desired) * 3f, -1.6f, 1.6f);
        if (Clear(move.normalized, 0.3f) < 0.12f)
        {
            _orbitSign *= -1;
            _reverseAt = Time.time + 1.25f;
            move -= 2f * tangent * lateral;
        }
        move += Spread();
        MoveFlat(move, move.magnitude, dt, false);
        Face(to, dt, 12f);
    }

    void DodgeStep(float dt)
    {
        var p = TargetPlayer();
        if (p == null) { StartReturn(); return; }
        Vector3 to = Flat(p.transform.position - transform.position);
        Face(to, dt, 14f);
        if (_ik != null) _ik.Look(p.transform.position + Vector3.up * 0.6f);
        // Commit to a short retreat. A follow-up can still catch the fighter.
        if (_t < 0.24f && to.magnitude < 2.25f)
            MoveFlat(_retreat, 4.2f * (1f - 0.55f * _t / 0.24f), dt, false);
        else SetSpeed(0f);
        if (_t < 0.22f) return;
        if (NetworkManager.Singleton.IsServer && p.ReadSwing == PlayerCombat.SwingRead.Miss &&
            !p.Controller.IsFallen && to.magnitude < 2.48f && Facing(p.transform.position) &&
            ClearSight(p) && PedestrianNet.Instance.TryCounter(this, p, _reply)) return;
        if (_t > 0.84f) StartWatch(_source, _target, 3f, false);
    }

    public void StartCounter(ulong target, Vector3 point, PunchPlan plan, float late)
    {
        if (Hurt || late > 0.55f) return;
        Begin(State.Shove, point, target);
        PreparePunches(plan);
        _counterReady = Time.time + 2.6f + Hash01(Id, 17);
        _t += Mathf.Min(late * Pace, 0.24f);
        GuardSide = GuardDirection.None;
        SetSpeed(0f);
    }

    /// <summary>Raised the moment a shove lands on this machine's player (tests).</summary>
    public static System.Action<PedestrianBody> Shoved;

    Animator _anim;
    CapsuleCollider _col;
    CharacterRagdoll _rag;
    const float GetUpSeconds = 1.3f;
    PedestrianIK _ik;
    float _t, _downTime, _staggerDur, _hold, _delay;
    Vector3 _from, _to, _source;
    ulong _target = NoTarget;
    float _seed;                      // from the event: same follow-up timings on every machine
    bool _limp, _film;

    // Paths (CityNavMesh).
    NavMeshPath _navPath;
    readonly Vector3[] _corners = new Vector3[48];
    int _cornerN, _corner;
    float _repath;
    Vector3 _pathGoal;
    bool _pathDone;
    // Host corrections (clients).
    Vector3 _netPos, _netVel, _lastPos;
    float _netAt = -99f;

    /// <summary>Measured planar velocity (m/s), for the host's position stream.</summary>
    public Vector3 Velocity { get; private set; }
    /// <summary>Off the loop and moving by itself: the host streams this person's position.</summary>
    public bool SyncsPosition => Dodging || Rushing || Frisking || Stomping || Roaring || Current == State.Flee || Current == State.Confront || Current == State.Shove
                              || Current == State.Watch || Current == State.Returning;
    /// <summary>Path corners of the current flee / confront / return (tests).</summary>
    public int PathCorners => _cornerN;

    public void Init(int id, float drunk, PedPersonality personality, Animator anim, NpcCombatProfile profile = null)
    {
        Combat = profile == null ? null : new NpcCombatAI(profile);
        Id = id; Drunk = drunk; Personality = personality; _anim = anim;
        _col = GetComponent<CapsuleCollider>();
        if (_anim != null) { _ik = _anim.GetComponent<PedestrianIK>(); if (_ik == null) _ik = _anim.gameObject.AddComponent<PedestrianIK>(); }
        HomeWorld = transform.position;
        HomeRotation = transform.rotation;
    }

    /// <summary>The pedestrian a collider belongs to (null for anything else, and for a limp body's limbs).</summary>
    public static PedestrianBody From(Collider c) => c != null ? c.GetComponentInParent<PedestrianBody>() : null;

    // ─────────────────────────── events ───────────────────────────

    /// <summary>Play a reaction the host decided. <paramref name="impulse"/> = direction × force (player hit units),
    /// <paramref name="point"/> = where it came from, <paramref name="target"/> = the culprit's client id,
    /// <paramref name="duration"/> = down time (Down) or how long to watch (bystanders); <paramref name="seed"/> = the
    /// event's original duration, which seeds the follow-up so every machine plays the same one.</summary>
    public void Play(PedReaction reaction, Vector3 impulse, Vector3 point, ulong target, float duration, float seed, GuardDirection incoming = GuardDirection.None, bool thrown = false)
    {
        impulse.y = 0f;
        float force = impulse.magnitude;
        Vector3 dir = force > 0.001f ? impulse / force : -transform.forward;
        if (reaction == PedReaction.Dodge)
        {
            if (Hurt) return;
            Begin(State.Dodge, point, target);
            _dodgeReady = Time.time + 2.25f + Hash01(Id, 81);
            GuardSide = GuardDirection.None;
            _retreat = Flat(transform.position - point).normalized;
            _reply = TargetPlayer() is NetworkPlayer p && p.FistRightHand ? GuardDirection.Right : GuardDirection.Left;
            return;
        }
        if (PlayBrawl(reaction, impulse, point, target, duration)) return;
        if (reaction == PedReaction.Brace)
        {
            CombatFX.Hit(transform, transform.position + Vector3.up * 1.3f, .6f, false, echo: true);
            _ik?.Recoil(dir, Mathf.InverseLerp(2f, 8f, force) * .8f, incoming);
            return;
        }
        if (reaction == PedReaction.Block)
        {
            if (Hurt) return;
            CombatFX.Block(transform, transform.position + Vector3.up * 1.4f + transform.forward * 0.32f, echo: true);
            _ik?.Recoil(transform.position - point, 0f, GuardDirection.None);
            if (Current != State.Shove && Combat != null && !Combat.Scared(Time.time)) Pursue(point, target);
            return;
        }
        if (reaction == PedReaction.SeekWeapon)
        {
            if (Current == State.Confront)
            {
                _pickupPoint = point;
                _seekUntil = Time.time + 2f;
            }
            return;
        }
        if (reaction == PedReaction.StopCombo)
        {
            if ((Current == State.Shove || Rushing) && target == _target) FinishCombo(point);
            return;
        }
        if (reaction == PedReaction.Pursue) { Recruit(); if (!Hurt) Pursue(point, target); return; }
        if (reaction == PedReaction.Disengage)
        {
            Enraged = false;
            if (!Hurt) StartWatch(point, target, duration, false);
            return;
        }
        if (reaction == PedReaction.Retreat && Combat != null)
        {
            Enraged = false;
            if (Hurt) { _retreatOnRecovery = true; return; }
            _backOffUntil = Time.time + Combat.Profile.retreatSeconds;
            StartPanic(point, target, 6f + 2f * Hash01(Id, 41));
            return;
        }
        if (Dodging && reaction != PedReaction.Stagger && reaction != PedReaction.Down) return;
        _seed = Hash01(Id, Mathf.RoundToInt(seed * 1000f));
        if (LoadingHeavy && reaction is PedReaction.Stagger or PedReaction.Down) StoppedHeavyAt = Time.time;
        switch (reaction)
        {
            case PedReaction.Stagger:
            {
                if (Current == State.Down || Current == State.GettingUp) return;
                Begin(State.Stagger, point, target);
                if (Time.time >= _openUntil) _openUntil = Time.time + OpenFor;
                bool rocked = duration > StaggerTime(false) * 1.4f;
                _film = false;
                _delay = force > 4.5f ? 0.09f : 0.05f;   // hang on the impact before sliding back
                if (incoming != GuardDirection.None)
                    CombatFX.Hit(transform, transform.position + Vector3.up * 1.35f, Mathf.InverseLerp(2f, 12f, force), force > 7f, echo: true);
                GuardSide = GuardDirection.None;
                _ik?.Recoil(dir, Mathf.InverseLerp(2f, 8f, force), incoming, rocked ? duration : 0f);
                bool drunk = Personality == PedPersonality.Drunk;
                _staggerDur = duration;
                float dist = Mathf.Clamp(force * 0.12f, 0.3f, 0.9f) * (drunk ? 1.5f : 1f);
                _from = transform.position;
                if (Combat != null || incoming != GuardDirection.None) dist *= rocked ? .85f : .55f;   // stay in reach of the next punch
                if (thrown) dist = Mathf.Clamp(force * 0.22f, 1.1f, 2.2f);   // stumbling away from you
                _to = _from + dir * Clear(dir, dist);
                if (_anim != null && _anim.layerCount > 1)
                    _anim.CrossFadeInFixedTime(force > 4.5f ? "HitHeavy" : "HitLight", 0.06f, 1, 0f);
                break;
            }
            case PedReaction.Down:
            case PedReaction.Trip:
            {
                if (Current == State.Down || Current == State.GettingUp) return;
                Begin(State.Down, point, target);
                _film = false;
                if (incoming != GuardDirection.None)
                    CombatFX.Hit(transform, transform.position + Vector3.up * 1.35f, 1f, true, echo: true);
                if (thrown) CombatFX.Whoosh(transform.position + Vector3.up, true);
                _downTime = duration;
                if (_col != null) _col.enabled = false;
                _limp = false;
                if (Ragdoll() != null && _limpCount < MaxLimp)   // built while still upright, limp or not: it also does the getting up
                {
                    _rag.Limp(dir * (thrown ? Mathf.Clamp(force * 0.8f, 4f, 8.5f) : Mathf.Clamp(force * 0.62f, 2.6f, 7.5f)), dir);
                    _limp = _rag.Active;
                    if (_limp) _limpCount++;
                }
                if (!_limp && _anim != null)
                {
                    bool trip = reaction == PedReaction.Trip;
                    transform.rotation = Quaternion.LookRotation(trip ? dir : -dir);   // away from the hit, or flat on their face
                    _anim.CrossFadeInFixedTime(trip ? "FallTrip" : "Fall", 0.12f);
                }
                break;
            }
            case PedReaction.Watch:
            case PedReaction.Film:
                if (Hurt || Fighting || Current == State.Flee) return;
                StartWatch(point, target, duration, reaction == PedReaction.Film);
                _delay = 0.1f + 0.35f * _seed;   // not everyone turns on the same frame
                break;
            case PedReaction.Scatter:
                if (Hurt || Fighting) return;
                if (Personality == PedPersonality.Drunk) StartPanic(point, target, 3f + 2f * _seed);
                else StartFlee(point, target, 3f + 2f * _seed);
                _delay = 0.05f + 0.25f * _seed;
                break;
        }
    }

    void Begin(State s, Vector3 point, ulong target)
    {
        Current = s;
        _t = 0f;
        _delay = 0f;
        _source = point;
        _target = target;
    }

    /// <summary>What they do once they're back on their feet (or after a stagger): by personality.</summary>
    void FollowUp(bool knocked)
    {
        if (KeepRunning()) return;
        if (Combat != null)
        {
            StartWatch(_source, _target, 1.5f, false);
            if (_retreatOnRecovery)
            {
                _retreatOnRecovery = false;
                StartPanic(_source, _target, 6f);
            }
            else if (Host && Combat.Scared(Time.time))
                PedestrianNet.Instance.SendCombatAction(this, PedReaction.Retreat, _target, _source);
            return;
        }
        switch (Personality)
        {
            case PedPersonality.Timid:
                StartFlee(_source, _target, knocked ? 4.5f + 1.5f * _seed : 2.5f + _seed);
                break;
            case PedPersonality.Drunk:
                if (knocked) StartWatch(_source, _target, 0.8f, false);
                else StartReturn();
                break;
            case PedPersonality.Filmer:
                StartWatch(_source, _target, knocked ? 4f : 3f, true);
                break;
            default:   // calm: a glare, then on their way
                StartWatch(_source, _target, knocked ? 2.2f : 1.4f, false);
                break;
        }
    }

    void StartWatch(Vector3 point, ulong target, float duration, bool film)
    {
        Current = State.Watch;
        _t = 0f;
        _source = point;
        _target = target;
        _hold = duration;
        _film = film;
    }

    void StartFlee(Vector3 point, ulong target, float distance)
    {
        Current = State.Flee;
        _t = 0f;
        _source = point;
        _target = target;
        _film = false;
        Vector3 away = Flat(transform.position - point);
        if (away.sqrMagnitude < 0.01f) away = -transform.forward;
        away = Quaternion.AngleAxis((_seed - 0.5f) * 50f, Vector3.up) * away.normalized;
        _from = transform.position;
        _cornerN = 0;
        if (CityNavMesh.Ready)
        {
            // Somewhere walkable that really is farther away, preferably out of sight (around a corner, behind a
            // kiosk): fan out from straight away. Same order on every machine, so everyone picks the same spot.
            float here = Flat(transform.position - point).magnitude;
            Vector3 eye = point + Vector3.up * 1.5f;
            bool found = false;
            Vector3 best = default;
            for (int pass = 0; pass < 2; pass++)
            {
                float d = distance * (pass == 0 ? 1.4f : 2f);
                foreach (float a in FleeAngles)
                {
                    Vector3 dir = Quaternion.AngleAxis(a, Vector3.up) * away;
                    if (!CityNavMesh.Sample(transform.position + dir * d, 2.5f, out var goal)) continue;
                    if (Flat(goal - point).magnitude < here + distance * 0.6f) continue;
                    bool covered = Physics.Linecast(eye, goal + Vector3.up * 1.5f, out var block, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                                   && block.collider.attachedRigidbody == null;
                    if (!covered && found) continue;                 // already have an open-ground fallback
                    if (!SetPath(goal, maxLength: d * 2.5f)) continue;
                    best = goal;
                    found = true;
                    if (covered) { _to = goal; return; }
                }
            }
            if (found && SetPath(best, distance * 5f)) { _to = best; return; }
        }
        _to = _from + away * Clear(away, distance);
    }

    static readonly float[] FleeAngles = { 0f, 35f, -35f, 70f, -70f, 110f, -110f };

    void StartReturn()
    {
        Current = State.Returning;
        _t = 0f;
        _film = false;
        _repath = 0f;
        _cornerN = 0;
        _pathDone = false;
        if (Flat(HomeWorld - transform.position).magnitude > 1.5f) SetPath(HomeWorld, 80f);
    }

    /// <summary>Plan a NavMesh path to <paramref name="goal"/>; false (and no path) if there isn't a reasonable one.</summary>
    bool SetPath(Vector3 goal, float maxLength)
    {
        _cornerN = 0; _corner = 0; _pathDone = false;
        _pathGoal = goal;
        if (!CityNavMesh.Ready) return false;
        _navPath ??= new NavMeshPath();
        int n = CityNavMesh.Path(transform.position, goal, _navPath, _corners, out float length);
        if (n < 2 || length > maxLength) return false;
        _cornerN = n;
        _corner = 1;
        return true;
    }

    /// <summary>Walk the current path; true once at its end (or if there's none).</summary>
    bool FollowPath(float speed, float dt)
    {
        if (_cornerN == 0) return true;
        Vector3 pos = transform.position;
        while (_corner < _cornerN && Flat(_corners[_corner] - pos).magnitude < 0.2f) _corner++;
        if (_corner >= _cornerN) { _pathDone = true; return true; }
        MoveFlat(Flat(_corners[_corner] - pos), speed, dt, face: true, walls: false);
        return false;
    }

    // ─────────────────────────── update ───────────────────────────

    void Pursue(Vector3 point, ulong target)
    {
        if (Loot > 0) return;
        EndPanic();
        _seekUntil = 0f;
        Begin(State.Confront, point, target);
        _repath = 0f;
        _cornerN = 0;
        _film = false;
    }

    void UpdatePursuit()
    {
        if (Combat == null || !Combat.Engaged || !Host || Hurt || Dodging || Current == State.Shove || Rushing || Frisking || Stomping || Roaring || Loot > 0) return;
        var p = TargetPlayer();
        // Knocking you over doesn't end it. They wait for you to get up. Knocked out does.
        bool valid = p != null && p.IsSpawned && p.OwnerClientId == Combat.Target && !p.KnockedOut;
        if (valid && Floored(p)) PedestrianNet.Instance.Hold(p.OwnerClientId, 0.8f);
        float range = valid ? Vector3.Distance(transform.position, p.transform.position) : float.MaxValue;
        if (!Combat.Continue(Time.time, range, valid))
            PedestrianNet.Instance.SendCombatAction(this, PedReaction.Disengage, _target, _source);
        else if (!PedestrianNet.Calm && range < 9f && Combat.Snaps(Time.time, Hash01(Id, Mathf.RoundToInt(Time.time * 10f))))
            PedestrianNet.Instance.SendCombatAction(this, PedReaction.Enrage, _target, p.transform.position);
        else if (Current != State.Confront && (Combat.Ready(Time.time) || Prone(p) && Time.time >= _backOffUntil))
            PedestrianNet.Instance.SendCombatAction(this, PedReaction.Pursue, _target, p.transform.position);
    }

    void Update()
    {
        var holder = NetworkPlayer.HolderOf(transform);
        if (holder != null && !Hurt)
        {
            if (Current != State.Watch) StartWatch(holder.transform.position, holder.OwnerClientId, 1.2f, false);
            _t = _delay = 0f;
            _source = holder.transform.position;
            _target = holder.OwnerClientId;
            GuardSide = GuardDirection.None;
            if (Host)
            {
                Vector3 pull = holder.PullFor(transform.position);
                MoveFlat(pull, pull.magnitude, Time.deltaTime, false);
            }
            else NetCorrect(Time.deltaTime);
            Face(Flat(_source - transform.position), Time.deltaTime, 10f);
            Velocity = Flat(transform.position - _lastPos) / Mathf.Max(0.001f, Time.deltaTime);
            _lastPos = transform.position;
            return;
        }
        UpdatePursuit();
        UpdateEquipment();
        UpdateGuard();
        if (Current == State.Scenery) { TickScrap(); return; }
        float dt = Time.deltaTime;
        if (_delay > 0f) { _delay -= dt; return; }
        float phaseStep = Current == State.Shove ? dt * Pace : dt;
        _t += phaseStep;
        Step(phaseStep);
        if (Current != State.Scenery) NetCorrect(dt);
        if (dt > 0f) { Velocity = Flat(transform.position - _lastPos) / dt; }
        _lastPos = transform.position;
    }

    /// <summary>Client: the host's position for this person (while they're off their loop).</summary>
    public void NetPose(Vector3 pos, Vector3 vel, float age, ulong pursuit, double time, int loot = 0)
    {
        // Poses and events travel separately: one from the same tick may be from just before the event.
        if (time <= _lastEvent) return;
        Carry(loot);
        if (pursuit != NoTarget) Recruit();
        // Repair a missed pursuit event after joining or a locally longer ragdoll.
        if (Combat != null && !Hurt && pursuit != NoTarget &&
            (Current != State.Confront || _target != pursuit))
            Pursue(pos, pursuit);
        else if (Current == State.Confront && pursuit == NoTarget)
            StartWatch(_source, _target, 1.2f, false);
        _netPos = pos + vel * age;
        _netVel = vel;
        _netAt = Time.time;
    }

    void NetCorrect(float dt)
    {
        if (!SyncsPosition || Time.time - _netAt > 0.6f) return;
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening || nm.IsServer) return;
        Vector3 want = _netPos + _netVel * (Time.time - _netAt);
        Vector3 err = Flat(want - transform.position);
        if (err.magnitude > 4f) { transform.position = new Vector3(want.x, transform.position.y, want.z); return; }
        transform.position += err * (1f - Mathf.Exp((Fighting ? -10f : -5f) * dt));
    }

    void Step(float dt)
    {
        switch (Current)
        {
            case State.Stagger:
            {
                float k = Mathf.Clamp01(_t / _staggerDur);
                transform.position = Vector3.Lerp(_from, _to, 1f - (1f - k) * (1f - k));   // ease out
                SetSpeed(k < 1f ? 1.2f : 0f);
                if (k >= 1f) FollowUp(knocked: false);
                break;
            }
            case State.Down:
            {
                bool settled = !_limp || _rag.HipsVelocity.sqrMagnitude < 0.16f;
                if (_t < _downTime || (!settled && _t < _downTime + 3f)) break;
                bool rising = false;
                if (_rag != null && _rag.enabled)
                {
                    // Stand up where the body ended up, from the way it's lying (as players do). Pose first: the root moves under it.
                    Vector3 at = _rag.HipsPosition, f = Flat(_rag.StandDirection);
                    at.y = Ground(at, transform.position.y);
                    _rag.GetUp(GetUpSeconds, Personality == PedPersonality.Drunk ? 0.5f : 0.15f);
                    rising = _rag.Rising;
                    if (rising || _limp) transform.position = at;
                    if ((rising || _limp) && f.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(f.normalized);
                }
                if (_limp) { _limpCount = Mathf.Max(0, _limpCount - 1); _limp = false; }
                if (_anim != null && rising) { SetSpeed(0f); _anim.CrossFadeInFixedTime("Locomotion", 0.1f); }
                else if (_anim != null) _anim.CrossFade("GetUp", 0.2f, 0, 1f);   // the clip runs backwards from its end
                Current = State.GettingUp;
                _t = 0f;
                break;
            }
            case State.GettingUp:
                if (_t < GetUpSeconds) break;
                if (_anim != null && !_anim.GetCurrentAnimatorStateInfo(0).IsName("Locomotion")) _anim.CrossFadeInFixedTime("Locomotion", 0.25f);
                if (_col != null) _col.enabled = true;
                FollowUp(knocked: true);
                break;
            case State.Watch:
                Watch(dt);
                break;
            case State.Rush:
                RushStep(dt);
                break;
            case State.Frisk:
                FriskStep(dt);
                break;
            case State.Stomp:
                StompStep(dt);
                break;
            case State.Roar:
                RoarStep(dt);
                break;
            case State.Flee:
            {
                if (_panic) { PanicStep(dt); break; }
                float speed = Personality == PedPersonality.Drunk ? 2.2f : 3.2f;
                Vector3 to = Flat(_to - transform.position);
                if (to.magnitude < 0.15f || _t > 7f) { StartWatch(_source, _target, 1.2f + _seed, false); break; }
                if (_cornerN > 0) { if (FollowPath(speed, dt)) StartWatch(_source, _target, 1.2f + _seed, false); }
                else MoveFlat(to, speed, dt);
                break;
            }
            case State.Dodge:
                DodgeStep(dt);
                break;
            case State.Confront:
            {
                var p = TargetPlayer();
                Vector3 to = p != null ? Flat(p.transform.position - transform.position) : Vector3.zero;
                if (p == null || Combat == null) { StartReturn(); break; }
                if (_ik != null) _ik.Look(p.transform.position + Vector3.up * 0.6f);
                var profile = Combat.Profile;
                if (SeekWeapon(dt)) break;
                if (!Host && Time.time - _netAt < 0.5f)
                {
                    // The host decides who circles and who steps in. Follow that instead of fighting it.
                    Face(to, dt, 12f);
                    if (_netVel.sqrMagnitude > 0.04f) MoveFlat(_netVel, _netVel.magnitude, dt, false);
                    else SetSpeed(0f);
                    break;
                }
                if (Host && Floored(p) && to.magnitude < 3.2f)
                {
                    if (!TryStomp(p, to, dt)) Circle(to, dt, 1.9f);   // stand over them
                    break;
                }
                if (Host && TryRush(p, to)) break;
                if (Host && to.magnitude < 2.6f && !PedestrianNet.Instance.HasOpening(p.OwnerClientId))
                {
                    Circle(to, dt);
                    break;
                }
                if (to.magnitude <= profile.strikeDistance + WeaponStats.ExtraReach && ClearSight(p))
                {
                    Face(to, dt, 12f);
                    SetSpeed(0f);
                    if (Host && Combat.Engaged && Combat.Ready(Time.time) && !Covering(NetworkManager.Singleton.ServerTime.Time) && Facing(p.transform.position) &&
                        Mathf.Abs(p.transform.position.y - transform.position.y) <= 1.1f)
                    {
                        var side = (GuardDirection)(1 + ((Id * 3 + _punchIndex) & 3));
                        if (PedestrianNet.Instance.TryCounter(this, p, side)) _punchIndex++;
                    }
                    break;
                }
                float speed = to.magnitude > 3f ? profile.chaseSpeed : profile.closeSpeed;
                if (CityNavMesh.Ready && to.magnitude > 2f)
                {
                    if ((_repath -= dt) <= 0f) { _repath = 0.5f; SetPath(p.transform.position, 30f); }
                    if (_cornerN > 0 && !FollowPath(speed, dt)) break;
                }
                MoveFlat(to, speed, dt);
                break;
            }
            case State.Shove:
            {
                var p = TargetPlayer();
                if (p == null) { StartWatch(_source, _target, 1f, false); break; }
                if (Host && _t < .55f && Prone(p))
                {
                    // You're already down. Forget the swing, there's a better way to do this.
                    PedestrianNet.Instance.SendCombatAction(this, PedReaction.StopCombo, _target, p.transform.position);
                    break;
                }
                Vector3 to = Flat(p.transform.position - transform.position);
                if (_ik != null) _ik.Look(p.transform.position + Vector3.up * 0.6f);
                if (Feinting)
                {
                    // Load and start to extend, then pull back. Never run contact logic here.
                    float elapsed = FeintTime + _t;
                    float pose = elapsed < 0.49f ? elapsed * 1.50f :
                        Mathf.SmoothStep(0.735f, 0f, (elapsed - 0.49f) / (FeintTime - 0.49f));
                    if (_ik != null) _ik.Punch(_feint, pose, elapsed > 0.49f, true);
                    Face(to, dt, 12f);
                    SetSpeed(0f);
                    break;
                }
                if (_ik != null) _ik.Punch(CounterSide, _t, _chained || _feint != GuardDirection.None, _followUp != GuardDirection.None, _heavy);
                // Everyone hears the swing leave, a beat before it lands. Feints stay silent.
                if (_t >= PunchRelease && _t - dt < PunchRelease)
                    CombatFX.Whoosh(transform.position + Vector3.up * 1.4f + transform.forward * 0.3f, Armed || _heavy);
                // Commit to the line of attack once the hand starts forward.
                if (_t < .55f)
                {
                    Face(to, dt, 12f);
                    if (_t < (_stepIn ? 0.60f : 0.48f) && to.magnitude > 1.05f)
                        MoveFlat(to, _stepIn ? 3.25f : 1.55f, dt / Pace, false);
                    else SetSpeed(0f);
                }
                if (_t >= PunchContact && _t - dt < PunchContact)
                {
                    if (Host && Combat != null && p.IsSpawned && !p.Controller.IsFallen && !p.Controller.IsGettingUp &&
                        Mathf.Abs(p.transform.position.y - transform.position.y) <= 1.1f &&
                        to.magnitude < Combat.Profile.reach + WeaponStats.ExtraReach + (_heavy ? .15f : 0f) && ClearSight(p) &&
                        Vector3.Dot(to.normalized, transform.forward) > (Armed ? .65f : .81f))
                    {
                        Strike(p, to.normalized);
                        _comboHits++;
                        Combat?.Press(Time.time);
                        if (Current != State.Shove) break;   // that was the knockout
                    }
                    else _comboHits = 0;
                }
                if (_t > PunchEnd)
                {
                    // Cancel on every peer if the target escaped after the last punch.
                    if (Host && _followUp != GuardDirection.None && Combat != null &&
                        (_comboHits == 0 || !Combat.CanFollowUp(to.magnitude, p.IsSpawned && !p.Controller.IsFallen && !p.Controller.IsGettingUp,
                            Facing(p.transform.position), ClearSight(p))))
                    {
                        PedestrianNet.Instance.SendCombatAction(this, PedReaction.StopCombo, _target, p.transform.position);
                        break;
                    }
                    if (_followUp != GuardDirection.None)
                    {
                        CounterSide = _followUp;
                        _followUp = _third;
                        _third = GuardDirection.None;
                        _chained = true;
                        _stepIn = false;
                        _t = _t - PunchEnd + ChainSkip;
                    }
                    else FinishCombo(p.transform.position);
                }
                break;
            }
            case State.Returning:
                WalkHome(dt);
                break;
        }
    }

    bool _whiffed;
    void FinishCombo(Vector3 point)
    {
        // A haymaker that hits nothing takes them with it: off balance, wide open, and they know it.
        _whiffed = Host && Current == State.Shove && _heavy && _comboHits == 0;
        Combat?.Rest(Time.time);
        StartWatch(point, _target, 3f, false);
        _backOffUntil = Time.time + (_whiffed ? 0.95f : 0.43f);
        _reverseAt = _backOffUntil;
        _counterReady = Mathf.Max(_counterReady, _backOffUntil + 0.9f);
    }

    void Watch(float dt)
    {
        var p = TargetPlayer();
        Vector3 subject = p != null && Flat(p.transform.position - _source).magnitude < 15f ? p.transform.position : _source;
        Vector3 to = Flat(subject - transform.position);
        float dist = to.magnitude;
        if (p != null && Time.time < _backOffUntil)
        {
            Face(to, dt, 12f);
            if (_ik != null) _ik.Look(subject + Vector3.up * 1.3f);
            if (dist < 1.95f && !_whiffed) MoveFlat(-to, 2.15f, dt, false);
            else SetSpeed(0f);
            return;
        }
        // Keep a little distance from whatever's going on.
        if (Combat != null && p != null && p.FistUp && dist < 2.65f && dist > 0.01f)
        {
            Circle(to, dt);
            _hold = Mathf.Max(_hold, _t + 0.8f);
        }
        else
        {
            if (dist < 2.2f && dist > 0.01f) MoveFlat(-to, 1.1f, dt, face: false);
            else SetSpeed(0f);
            Face(to, dt, 5f);
        }
        Vector3 eye = subject + Vector3.up * 1.3f;
        if (_ik != null) { if (_film) _ik.Film(eye); else _ik.Look(eye); }
        if (_t >= _hold) StartReturn();
    }

    void WalkHome(float dt)
    {
        Vector3 flat = Flat(HomeWorld - transform.position);
        float dist = flat.magnitude;
        if (dist < 0.15f || dist > 60f || _t > 30f)
        {
            transform.position = HomeWorld;
            Arrive();
            return;
        }
        // Far behind: jog.
        float speed = Mathf.Lerp(Personality == PedPersonality.Drunk ? 1.3f : 1.6f, 3.2f, Mathf.InverseLerp(0.3f, 4f, dist));
        if (_cornerN > 0 && !_pathDone)
        {
            if (Flat(HomeWorld - _pathGoal).magnitude > 1.5f && (_repath -= dt) <= 0f) { _repath = 0.5f; SetPath(HomeWorld, 80f); }
            if (_cornerN > 0 && !FollowPath(speed, dt)) return;
        }
        Vector3 step = flat / dist * Mathf.Min(dist, speed * dt);
        Vector3 p = transform.position + step;
        p.y = Mathf.MoveTowards(p.y, HomeWorld.y, 0.6f * dt);
        transform.position = p;
        Face(flat, dt, 8f);
        SetSpeed(speed);
    }

    void Arrive()
    {
        Current = State.Scenery;
        Dismiss();
        JustReturned = true;
        transform.rotation = HomeRotation;
        SetSpeed(0f);
    }

    /// <summary>Snap straight home (e.g. far from the camera, or the city is being rebuilt).</summary>
    public void ResetNow()
    {
        _retreatOnRecovery = false;
        Loot = 0;
        EndPanic();
        ReleaseWeapon();
        LastImpactTime = _bruisedAt = ShownAt = -99f;
        _cover = GuardDirection.None;
        if (Combat != null) Combat = new NpcCombatAI(Combat.Profile);
        _counterReady = _dodgeReady = _reverseAt = _backOffUntil = 0f;
        _watching = NoTarget;
        _opening = GuardDirection.None;
        GuardSide = GuardDirection.None;
        if (_limp && _rag != null) { _rag.GetUp(); _limpCount = Mathf.Max(0, _limpCount - 1); _limp = false; }
        if (_col != null) _col.enabled = true;
        if (_anim != null) _anim.Play("Locomotion", 0, 0f);
        _film = false;
        _cornerN = 0;
        transform.position = HomeWorld;
        Arrive();
    }

    // ─────────────────────────── helpers ───────────────────────────

    NetworkPlayer TargetPlayer()
    {
        if (_target == NoTarget) return null;
        foreach (var p in NetworkPlayer.All) if (p != null && p.OwnerClientId == _target) return p;
        return null;
    }

    void MoveFlat(Vector3 dir, float speed, float dt, bool face = true, bool walls = true)
    {
        float len = dir.magnitude;
        if (len < 0.001f) { SetSpeed(0f); return; }
        dir /= len;
        float step = Mathf.Min(len, speed * dt);
        Vector3 move = dir;
        // Stop at walls, cars and the like (a NavMesh path already keeps clear of the static ones), then slip along
        // them, so nobody runs on the spot against a bin with the way round it wide open.
        if (walls && Physics.SphereCast(transform.position + Vector3.up * 0.9f, 0.25f, dir, out var hit, step + 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && hit.collider != _col && hit.collider.attachedRigidbody == null)
        {
            float want = step;
            step = Mathf.Max(0f, hit.distance - 0.3f);
            Vector3 n = Flat(hit.normal);
            if (step < want * 0.5f && n.sqrMagnitude > 0.01f)
            {
                n.Normalize();
                Vector3 along = dir - n * Vector3.Dot(dir, n);
                if (along.sqrMagnitude < 0.04f) along = Vector3.Cross(Vector3.up, n) * ((Id & 1) == 0 ? 1f : -1f);   // head on: pick a side
                move = along.normalized;
                step = Mathf.Min(want, Clear(move, want));
            }
        }
        Vector3 p = transform.position + move * step;
        p.y = Mathf.MoveTowards(transform.position.y, Ground(p, transform.position.y), 1.5f * dt);
        transform.position = p;
        if (face) Face(dir, dt, 8f);
        SetSpeed(step > 0.0001f ? speed : 0f);
    }

    void Face(Vector3 dir, float dt, float rate)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir.normalized), 1f - Mathf.Exp(-rate * dt));
    }

    /// <summary>How far they can go along dir before a wall (minus a margin).</summary>
    float Clear(Vector3 dir, float dist)
    {
        if (Physics.SphereCast(transform.position + Vector3.up * 0.9f, 0.25f, dir, out var hit, dist + 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && hit.collider != _col && hit.collider.attachedRigidbody == null)
            return Mathf.Max(0f, hit.distance - 0.3f);
        return dist;
    }

    float Ground(Vector3 at, float fallback)
    {
        if (Physics.Raycast(at + Vector3.up * 0.6f, Vector3.down, out var g, 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && From(g.collider) == null && g.collider.GetComponentInParent<NetworkPlayer>() == null)
            return g.point.y;
        return fallback;
    }

    void SetSpeed(float s) { if (_anim != null) _anim.SetFloat(SpeedId, s); }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    CharacterRagdoll Ragdoll()
    {
        if (_rag != null) return _rag;
        if (_anim == null || !_anim.isHuman) return null;
        _rag = _anim.GetComponent<CharacterRagdoll>();
        if (_rag == null) _rag = _anim.gameObject.AddComponent<CharacterRagdoll>();   // built on first use
        return _rag.enabled ? _rag : null;
    }

    static float Hash01(int a, int b)
    {
        uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663);
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return (h & 0xFFFFFF) / (float)0x1000000;
    }

    void OnDestroy()
    {
        if (_limp) _limpCount = Mathf.Max(0, _limpCount - 1);
    }
}
