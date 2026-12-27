using UnityEngine;

/// <summary>
/// The scary half of a street fight: charging, friends stepping in, the boot when you're down, snapping, losing their
/// nerve and going through your pockets.
///
/// Ownership: the host starts every one of these (PedestrianNet) and decides where it ends: contact, a miss, a trip,
/// the money. Everybody plays the same event and follows the host's positions. A charge is resolved by the victim's
/// owner like any punch, so it can be blocked. <see cref="Loot"/> also travels in the position stream, which is how
/// late joiners learn who is running with whose money.
/// </summary>
public partial class PedestrianBody
{
    const float RushWind = 0.6f, RushSpeed = 6.6f, RushSeconds = 1.25f, RushReach = 0.95f;
    public const float FriskSeconds = 2.4f, LootSeconds = 38f;
    static readonly int DrunkId = Animator.StringToHash("Drunk");
    public const float BootContact = 0.75f, BootDamage = 9f;
    const float BootEnd = 1.25f, RoarSeconds = 0.85f;

    public bool Stomping => Current == State.Stomp;
    public bool Roaring => Current == State.Roar;
    /// <summary>They snapped (see <see cref="NpcCombatAI.Snaps"/>). Shown on every machine.</summary>
    public bool Enraged { get; private set; }
    /// <summary>Host: how much of the loot is bar earnings, and which bar paid them.</summary>
    internal int LootHaul, LootBar;

    public bool Rushing => Current == State.Rush;
    public bool Frisking => Current == State.Frisk;
    /// <summary>Dollars in their hand that belong to a player.</summary>
    public int Loot { get; private set; }
    /// <summary>Host: whose it is.</summary>
    internal ulong LootOwner { get; private set; } = NoTarget;
    /// <summary>Running for it, badly.</summary>
    public bool Panicking => _panic && Current == State.Flee;

    Vector3 _rushDir;
    bool _panic, _recruit;
    float _rushReady, _runUntil, _tripAt;
    DivePatron _patron;
    bool _patronKnown;

    /// <summary>Flat on the floor, and fair game.</summary>
    static bool Prone(NetworkPlayer p) => !PedestrianNet.Calm && p.Controller.IsFallen && !p.Controller.IsGettingUp && !p.KnockedOut;
    static bool Floored(NetworkPlayer p) => p.Controller.IsFallen || p.Controller.IsGettingUp;

    /// <summary>Host: could this person walk over and get involved?</summary>
    public bool CanJoin
    {
        get
        {
            if (!_patronKnown) { _patron = GetComponent<DivePatron>(); _patronKnown = true; }
            return _patron == null && !_panic && Loot == 0 && Current is State.Scenery or State.Returning or State.Watch;
        }
    }

    /// <summary>An ordinary person becomes a fighter until they're back where they came from.</summary>
    internal void Recruit()
    {
        if (Combat != null) return;
        Combat = new NpcCombatAI(NpcCombatProfile.Mate());
        _recruit = true;
    }

    void Dismiss()
    {
        EndPanic();
        Enraged = false;
        if (!_recruit) return;
        ReleaseWeapon();
        _recruit = false;
        Combat = null;
    }

    /// <summary>Events only a brawl uses. True = handled.</summary>
    bool PlayBrawl(PedReaction reaction, Vector3 impulse, Vector3 point, ulong target, float amount)
    {
        switch (reaction)
        {
            case PedReaction.Rush:
                if (Hurt) return true;
                Begin(State.Rush, point, target);
                _rushDir = Flat(point - transform.position).normalized;
                GuardSide = GuardDirection.None;
                return true;
            case PedReaction.Stomp:
                if (Hurt) return true;
                Begin(State.Stomp, point, target);
                GuardSide = GuardDirection.None;
                return true;
            case PedReaction.Enrage:
                Enraged = true;
                if (Hurt) return true;
                Begin(State.Roar, point, target);
                GuardSide = GuardDirection.None;
                return true;
            case PedReaction.Frisk:
                if (Hurt) return true;
                Begin(State.Frisk, point, target);
                GuardSide = GuardDirection.None;
                return true;
            case PedReaction.Steal:
                if (Hurt) return true;
                Loot = Mathf.RoundToInt(amount);
                LootOwner = target;
                StartPanic(point, target, LootSeconds);
                return true;
            case PedReaction.Recover:
                Loot = 0;
                EndPanic();
                return true;
            case PedReaction.Escape:
                Loot = 0;
                EndPanic();
                if (!Hurt) StartReturn();
                return true;
            default:
                return false;
        }
    }

    /// <summary>Client: what the host says they're holding.</summary>
    void Carry(int loot)
    {
        if (loot == Loot) return;
        Loot = loot;
        if (loot > 0 && !Hurt && !_panic) StartPanic(_source, _target, LootSeconds);
        else if (loot == 0) EndPanic();
    }

    // ─────────────────────────── charge ───────────────────────────

    /// <summary>Host: far enough away for a run-up, nothing in between, and it's their moment.</summary>
    bool TryRush(NetworkPlayer p, Vector3 to)
    {
        float distance = to.magnitude;
        var net = PedestrianNet.Instance;
        if (distance < 2.9f || distance > 7.5f || Armed || !Combat.Engaged || Time.time < _rushReady || !Combat.Ready(Time.time) ||
            Mathf.Abs(p.transform.position.y - 1f - transform.position.y) > 0.7f || Floored(p) ||
            Vector3.Dot(transform.forward, to / distance) < 0.6f || !net.CanRush(p.OwnerClientId) || !ClearSight(p) ||
            Clear(to / distance, distance - 0.6f) < distance - 0.65f) return false;
        _rushReady = Time.time + Combat.Profile.rushRest * (1f + 0.6f * Hash01(Id, Time.frameCount));
        net.StartRush(this, p, RushWind + distance / RushSpeed + 0.35f);
        return true;
    }

    void RushStep(float dt)
    {
        var p = TargetPlayer();
        if (p == null || Combat == null) { StartWatch(_source, _target, 1f, false); return; }
        Vector3 to = Flat(p.transform.position - transform.position);
        _ik?.Look(p.transform.position + Vector3.up * 0.4f);
        if (_t < RushWind)
        {
            // Plant and shout. This is your warning.
            Face(to, dt, 10f);
            SetSpeed(0f);
            if (to.sqrMagnitude > 0.01f) _rushDir = to.normalized;
            _ik?.Charge(_t / RushWind, 0f);
            return;
        }
        float run = _t - RushWind;
        _ik?.Charge(1f - Mathf.Clamp01(run * 6f), Mathf.Clamp01(run * 5f));
        if (!Host && Time.time - _netAt < 0.4f && _netVel.sqrMagnitude > 4f) _rushDir = _netVel.normalized;
        else if (to.magnitude > 2f) _rushDir = Vector3.RotateTowards(_rushDir, to.normalized, 40f * Mathf.Deg2Rad * dt, 0f);   // they can't turn
        bool wall = Clear(_rushDir, 0.3f) < 0.1f;
        if (!wall) MoveFlat(_rushDir * 2f, RushSpeed * Mathf.Min(1f, 0.45f + run * 2.2f), dt);
        if (!Host)
        {
            if (run > RushSeconds + 0.8f) FinishCombo(p.transform.position);
            return;
        }
        float height = Mathf.Abs(p.transform.position.y - 1f - transform.position.y);
        float ahead = Vector3.Dot(to, _rushDir);
        if (to.magnitude < RushReach && ahead > 0.2f && height < 0.9f && !Floored(p) && ClearSight(p))
        {
            p.NpcStrikeRpc(Id, _rushDir * Combat.Profile.rushForce, GuardDirection.None, true, false);
            Combat.Press(Time.time);
            PedestrianNet.Instance.RushOver(this, p, hit: true, trip: false, _rushDir);
        }
        else if (wall || run > RushSeconds || ahead < -0.7f)
        {
            // Nobody there. A wall always wins, and the drink usually does.
            bool trip = wall || Hash01(Id, Time.frameCount) < 0.45f + 0.4f * Drunk;
            PedestrianNet.Instance.RushOver(this, p, hit: false, trip, _rushDir);
        }
    }

    /// <summary>Keep out of each other's way, which also puts them on every side of you.</summary>
    Vector3 Spread()
    {
        Vector3 push = Vector3.zero;
        var crowd = PedestrianSystem.Instance;
        if (crowd == null) return push;
        foreach (var other in crowd.Bodies)
        {
            if (other == null || other == this || !other.Fighting || other._target != _target) continue;
            Vector3 gap = Flat(transform.position - other.transform.position);
            float d = gap.magnitude;
            if (d > 0.01f && d < 1.7f) push += gap / d * ((1.7f - d) * 1.6f);
        }
        return Vector3.ClampMagnitude(push, 1.6f);
    }

    // ─────────────────────────── the boot, and snapping ───────────────────────────

    /// <summary>Host: you're down and it's their turn. Close in, then lift a foot.</summary>
    bool TryStomp(NetworkPlayer p, Vector3 to, float dt)
    {
        if (!Combat.Engaged || !PedestrianNet.Instance.CanStomp(p, this) || !ClearSight(p)) return false;
        if (to.magnitude > 1.1f) MoveFlat(to, Combat.Profile.closeSpeed, dt);
        else PedestrianNet.Instance.StartStomp(this, p);
        return true;
    }

    void StompStep(float dt)
    {
        var p = TargetPlayer();
        if (p == null) { StartWatch(_source, _target, 1f, false); return; }
        Vector3 to = Flat(p.transform.position - transform.position);
        _ik?.Look(p.transform.position - Vector3.up * 0.7f);
        _ik?.Boot(_t / BootContact, Mathf.InverseLerp(BootContact + 0.1f, BootEnd, _t));
        if (_t < BootContact * 0.6f) Face(to, dt, 10f);   // then it comes down where you were
        SetSpeed(0f);
        if (_t >= BootContact && _t - dt < BootContact)
        {
            bool there = p.Controller.IsFallen && !p.Controller.IsGettingUp && !p.Controller.Rolling && to.magnitude < 1.35f &&
                (to.magnitude < 0.45f || Vector3.Dot(to.normalized, transform.forward) > 0.3f);
            Vector3 sole = transform.position + transform.forward * 0.55f + Vector3.up * 0.1f;
            if (there) CombatFX.Hit(p.transform, sole, 0.5f, true);
            else CombatFX.Block(transform, sole);   // pavement
            if (Host && there && !p.KnockedOut)
            {
                p.BootRpc(to.normalized);
                Combat?.Press(Time.time);
            }
        }
        if (_t < BootEnd) return;
        Combat?.Rest(Time.time);
        StartWatch(_source, _target, 3f, false);
    }

    void RoarStep(float dt)
    {
        var p = TargetPlayer();
        if (p == null || Combat == null) { StartWatch(_source, _target, 1f, false); return; }
        Face(Flat(p.transform.position - transform.position), dt, 10f);
        SetSpeed(0f);
        _ik?.Look(p.transform.position + Vector3.up * 0.4f);
        _ik?.Charge(Mathf.Clamp01(_t * 5f), 0f);
        if (_t < RoarSeconds) return;
        _rushReady = 0f;
        Pursue(p.transform.position, _target);
    }

    // ─────────────────────────── pockets ───────────────────────────

    void FriskStep(float dt)
    {
        var p = TargetPlayer();
        if (p == null || Host && !p.KnockedOut)
        {
            // They woke up, or they left.
            if (Host && p != null && Combat != null)
            {
                Combat.Provoke(_target, 0f, Time.time);
                PedestrianNet.Instance.SendCombatAction(this, PedReaction.Pursue, _target, p.transform.position);
            }
            else StartWatch(_source, _target, 1f, false);
            return;
        }
        Vector3 to = Flat(p.transform.position - transform.position);
        Vector3 pocket = p.transform.position;
        pocket.y = transform.position.y + 0.22f;
        _ik?.Look(pocket);
        if (to.magnitude > 0.95f)
        {
            _t = 0f;
            MoveFlat(to, 4.2f, dt);
            return;
        }
        Face(to, dt, 12f);
        SetSpeed(0f);
        // Rummaging: down fast, then the hand keeps moving.
        pocket += transform.right * (0.12f * Mathf.Sin(_t * 9f));
        _ik?.ReachDown(pocket, Mathf.Clamp01(_t / 0.35f));
        if (Host && _t >= FriskSeconds) PedestrianNet.Instance.Steal(this, p);
    }

    // ─────────────────────────── running away ───────────────────────────

    void StartPanic(Vector3 point, ulong target, float seconds)
    {
        _panic = true;
        _runUntil = Time.time + seconds;
        // A thief falls over now and then, which is how you catch one. The rest usually manage it once.
        _tripAt = Loot > 0 ? Time.time + 3.5f + 2.5f * Hash01(Id, 53) :
            Hash01(Id, Mathf.RoundToInt(Time.time)) < 0.65f ? Time.time + 1.1f + 1.6f * Hash01(Id, 54) : float.PositiveInfinity;
        if (_anim != null) _anim.SetFloat(DrunkId, Mathf.Max(Drunk, 0.8f));
        StartFlee(point, target, 11f);
    }

    void EndPanic()
    {
        if (!_panic) return;
        _panic = false;
        if (_anim != null) _anim.SetFloat(DrunkId, Drunk);
    }

    /// <summary>Back on their feet with somewhere to be.</summary>
    bool KeepRunning()
    {
        if (_panic && (Loot > 0 || Time.time < _runUntil)) { StartFlee(Threat(), _target, 11f); return true; }
        EndPanic();
        return false;
    }

    // Thieves run from whoever is closest, everyone else from whoever scared them.
    Vector3 Threat()
    {
        Vector3 from = _source;
        float best = float.MaxValue;
        foreach (var p in NetworkPlayer.All)
        {
            if (p == null || !p.IsSpawned || Loot == 0 && p.OwnerClientId != _target) continue;
            float d = (p.transform.position - transform.position).sqrMagnitude;
            if (d < best && d < 900f) { best = d; from = p.transform.position; }
        }
        return from;
    }

    void PanicStep(float dt)
    {
        _ik?.Flail(_t + Id);
        float speed = (Loot > 0 ? 4.2f : 4.7f) * (0.88f + 0.14f * Mathf.Sin(Time.time * 2.3f + Id));
        if (!Host && Time.time - _netAt < 0.5f)
        {
            if (_netVel.sqrMagnitude > 0.04f) MoveFlat(_netVel, _netVel.magnitude, dt);
            else SetSpeed(0f);
            return;
        }
        if (Host && Time.time >= _tripAt)
        {
            _tripAt = Loot > 0 ? Time.time + 7f + 4f * Hash01(Id, Time.frameCount) : float.PositiveInfinity;
            PedestrianNet.Instance.Trip(this, _target, transform.forward);
            return;
        }
        if (Time.time >= _runUntil)
        {
            if (Loot > 0)
            {
                if (Host) PedestrianNet.Instance.Escaped(this);
                return;
            }
            EndPanic();
            StartWatch(_source, _target, 1.2f + _seed, false);
            return;
        }
        bool path = _cornerN > 0 && _corner < _cornerN;
        Vector3 to = Flat((path ? _corners[_corner] : _to) - transform.position);
        float left = to.magnitude;
        if (path && left < 0.6f) { _corner++; if (_corner < _cornerN) return; left = 0f; }
        if (left < 0.6f || _t > 6f) { StartFlee(Threat(), _target, 11f); return; }
        // Weave, but not into the corner they're about to turn.
        float weave = Mathf.Sin(Time.time * 3.1f + Id) * 30f * Mathf.InverseLerp(0.8f, 2.5f, left);
        MoveFlat(Quaternion.AngleAxis(weave, Vector3.up) * to, speed, dt);
    }
}
