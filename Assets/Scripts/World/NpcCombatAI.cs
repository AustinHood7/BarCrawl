[System.Flags]
public enum NpcWeapon { None = 0, Bottle = 1, Pipe = 2, Plank = 4 }

public readonly struct NpcWeaponStats
{
    public readonly float ExtraReach, ForceScale, Wear;

    NpcWeaponStats(float reach, float force, float wear)
    {
        ExtraReach = reach;
        ForceScale = force;
        Wear = wear;
    }

    public static NpcWeaponStats For(NpcWeapon kind) => kind switch
    {
        NpcWeapon.Bottle => new(0.18f, 1.35f, 4f),
        NpcWeapon.Pipe => new(0.70f, 1.85f, 1f),
        NpcWeapon.Plank => new(0.80f, 1.60f, 5f),
        _ => new(0f, 1f, 0f)
    };
}

/// <summary>Shared tuning. Assign a profile when spawning a fighter, regardless of faction.</summary>
[System.Serializable]
public sealed class NpcCombatProfile
{
    public float pursuitSeconds = 10f;
    public float pursuitRange = 12f;
    public float chaseSpeed = 4.5f;
    public float closeSpeed = 3.5f;      // the last three metres
    public float rushForce = 9.6f;       // a tackle. 9 takes a player off their feet
    public float rushRest = 6f;          // seconds before the same person charges again
    public float panic = .4f;            // how easily they run when somebody beside them goes down
    public float heavy = .16f;           // chance an attack is a haymaker: slow, beats a block, floors you
    public float heavyForce = 9.8f;
    public float rage = .3f;             // chance they snap instead of fading once they're half beaten
    public float strikeDistance = 1.55f;
    public float reach = 1.6f;
    public float punchForce = 4.6f;
    public float recoverySeconds = 0.85f;
    // A clean sober punch lands at about 7.5. Poise is the number of those it takes to floor somebody:
    // about 3 here, 4 for a rival, 5 or 6 for an enforcer. No single punch may reach it.
    public float resolve = 42f;
    public float poise = 20f;
    // For this long after a stagger they stand through the next hit. Zero = every punch rocks them.
    public float braceSeconds = 0f;
    public float poiseRecoveryDelay = 1.8f;
    public float poisePerSecond = 5f;
    public float staggerSeconds = .28f;
    public float downSeconds = 1.65f;
    public float attackRate = 1.45f;
    public float finisherScale = 1.22f;
    public float bonusPerSetupHit = 1.85f;

    public float FistForce(int consecutiveHits, bool final) => final && consecutiveHits > 0
        ? punchForce * finisherScale + consecutiveHits * bonusPerSetupHit
        : punchForce;
    public bool pressesAfterBlock = true;

    public static NpcCombatProfile Rival(bool enforcer) => new()
    {
        resolve = enforcer ? 88f : 64f,
        poise = enforcer ? 38f : 28f,
        braceSeconds = enforcer ? .95f : .58f,
        pursuitSeconds = 16f, pursuitRange = 17f,
        chaseSpeed = enforcer ? 4.8f : 5.1f, closeSpeed = 4f, strikeDistance = 1.72f,
        rushForce = enforcer ? 11f : 9.8f, rushRest = 4.5f, panic = enforcer ? 0f : .3f,
        heavy = enforcer ? .34f : .22f, heavyForce = enforcer ? 12f : 10.6f, rage = enforcer ? 1f : .45f,
        punchForce = enforcer ? 6f : 5.1f,
        recoverySeconds = enforcer ? .55f : .7f,
        attackRate = enforcer ? 1.65f : 1.55f,
        downSeconds = 1.25f, staggerSeconds = .22f,
        weaponForceScale = .9f
    };
    /// <summary>Somebody's friend who steps in: keen, sloppy and quick to change their mind.</summary>
    public static NpcCombatProfile Mate() => new()
    {
        resolve = 30f, poise = 17f, punchForce = 4.1f, attackRate = 1.3f, recoverySeconds = 1f,
        pursuitSeconds = 12f, pursuitRange = 14f, chaseSpeed = 4.3f,
        rushForce = 8.4f, rushRest = 9f, panic = .55f, heavy = .08f, heavyForce = 9.2f, rage = 0f, dodgeHeavySwings = false
    };
    public bool blocks;    // takes every punch from the front on his arms until something opens him up
    public bool mugs;      // runs you down for your money and is off with it
    public bool carries;   // stands there with something in his hand already
    public float retreatSeconds = 12f;
    public bool dodgeHeavySwings = true;
    // They have to see the swing first. A tight hook beats this, a wide or missed one does not.
    public float dodgeReaction = .1f;
    public NpcWeapon allowedWeapons = NpcWeapon.Bottle | NpcWeapon.Pipe | NpcWeapon.Plank;
    public float weaponSearchRadius = 4f;
    public float weaponForceScale = 1f;

    public bool CanPickUp(NpcWeapon kind, float distance, bool occupied, bool broken)
        => !occupied && !broken && distance <= weaponSearchRadius && (allowedWeapons & kind) != 0;
}

/// <summary>Host-only encounter memory. Times are supplied by the caller, including in tests.</summary>
public sealed class NpcCombatAI
{
    public readonly NpcCombatProfile Profile;
    public ulong Target { get; private set; }
    public bool Engaged { get; private set; }
    float _until, _ready, _damage, _recover, _scaredUntil;

    float _strain, _lastImpact, _braceUntil;
    /// <summary>One good punch from going down. Shown as a long, loose stagger.</summary>
    /// <summary>For the bars over their head: fight left in them, and how close they are to going down (0..1).</summary>
    public float Health(float now) => Scared(now) ? 0f : System.Math.Max(0f, 1f - _damage / Profile.resolve);
    public float Stun => System.Math.Min(1f, _strain / Profile.poise);
    public float LastPressure { get; private set; }
    /// <summary>Their swing was knocked away: everything lands harder until this time.</summary>
    public float OpenUntil;
    public bool Rocked => _strain >= Profile.poise * .62f;
    /// <summary>What a punch does to somebody's footing. Past a solid hit the extra counts for less, so a violent
    /// flick or a full windup saves a punch but never skips the fight.</summary>
    public static float PunchPressure(float force) =>
        force <= 8f ? force : System.Math.Min(8f + (force - 8f) * .4f, 12f);

    // Only accepted hits reach here. Different from resolve, footing recovers between exchanges.
    public PedReaction Impact(ulong attacker, float force, float now, bool weapon, bool committed, bool exposed)
    {
        float gap = now - _lastImpact;
        if (gap > Profile.poiseRecoveryDelay)
            _strain = System.Math.Max(0f, _strain - (gap - Profile.poiseRecoveryDelay) * Profile.poisePerSecond);
        _lastImpact = now;
        float pressure = weapon ? System.Math.Min(force, 14f) * 1.6f : PunchPressure(force);
        exposed |= now < OpenUntil;
        if (exposed) pressure *= 1.5f;
        LastPressure = pressure;
        bool wasRocked = Rocked;
        _strain += pressure;
        // A graze still hurts, but can't keep restarting hit stun. Crossing into
        // rocked interrupts even a committed punch and creates one clear opening.
        bool opensGuard = !wasRocked && Rocked;
        bool brace = Engaged && !weapon && !exposed && !opensGuard &&
            (force < 4f || committed || now < _braceUntil) && _strain < Profile.poise;
        Provoke(brace ? Target : attacker, pressure, now);
        if (_strain >= Profile.poise || Scared(now))
        {
            _strain = 0f;
            _braceUntil = 0f;
            return PedReaction.Down;
        }
        if (brace) return PedReaction.Brace;
        _braceUntil = now + Profile.braceSeconds;
        return PedReaction.Stagger;
    }

    public NpcCombatAI(NpcCombatProfile profile) => Profile = profile;

    /// <summary>Tripped or thrown while worn down: on the ground, and the footing starts over.</summary>
    public void Floor() => _strain = _braceUntil = 0f;

    public bool Scared(float now) => now < _scaredUntil;

    bool _rageTried;
    /// <summary>Hurt and furious: attacks faster, rests less, swings bigger.</summary>
    public bool Raged { get; private set; }
    /// <summary>Half beaten. Once per fight they either snap or they don't.</summary>
    public bool Snaps(float now, float roll)
    {
        if (_rageTried || !Engaged || Health(now) > .5f) return false;
        _rageTried = true;
        return Raged = roll < Profile.rage;
    }

    /// <summary>Lost their nerve, whatever is left in them.</summary>
    public void Break(float now)
    {
        Engaged = Raged = false;
        _scaredUntil = now + Profile.retreatSeconds;
        _damage = _strain = 0f;
    }

    public void Disengage() => Engaged = Raged = false;
    /// <summary>They're winning: no reason to let go yet.</summary>
    public void Press(float now) { if (Engaged) _until = System.Math.Max(_until, now + Profile.pursuitSeconds * .6f); }

    public void Provoke(ulong target, float force, float now)
    {
        if (Scared(now)) return;
        if (now >= _recover) { _damage = 0f; _rageTried = Raged = false; }
        _damage += force;
        _recover = now + Profile.pursuitSeconds;
        if (_damage >= Profile.resolve)
        {
            Engaged = Raged = false;
            _scaredUntil = now + Profile.retreatSeconds;
            _damage = 0f;
            return;
        }
        Target = target;
        Engaged = true;
        _until = _recover;
    }

    public bool CanFollowUp(float distance, bool standing, bool facing, bool clear)
        => standing && facing && clear && distance < Profile.reach + 0.32f;

    public void Rest(float now) => _ready = now + Profile.recoverySeconds * (Raged ? .6f : 1f);
    public bool Ready(float now) => now >= _ready && !Scared(now);

    public bool Continue(float now, float distance, bool standing)
    {
        if (!standing || now >= _until || distance > Profile.pursuitRange) Engaged = false;
        return Engaged;
    }
}
