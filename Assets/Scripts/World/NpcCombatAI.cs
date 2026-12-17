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
    public float chaseSpeed = 3.6f;
    public float strikeDistance = 1.2f;
    public float reach = 1.6f;
    public float punchForce = 3.8f;
    public float recoverySeconds = 0.85f;
    public float resolve = 12f;
    public float retreatSeconds = 12f;
    public bool dodgeHeavySwings = true;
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

    public NpcCombatAI(NpcCombatProfile profile) => Profile = profile;

    public bool Scared(float now) => now < _scaredUntil;

    public void Provoke(ulong target, float force, float now)
    {
        if (Scared(now)) return;
        if (now >= _recover) _damage = 0f;
        _damage += force;
        _recover = now + Profile.pursuitSeconds;
        if (_damage >= Profile.resolve)
        {
            Engaged = false;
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

    public void Rest(float now) => _ready = now + Profile.recoverySeconds;
    public bool Ready(float now) => now >= _ready && !Scared(now);

    public bool Continue(float now, float distance, bool standing)
    {
        if (!standing || now >= _until || distance > Profile.pursuitRange) Engaged = false;
        return Engaged;
    }
}
