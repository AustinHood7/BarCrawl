using Unity.Netcode;
using UnityEngine;

/// <summary>
/// HP: damage that lasts, separate from balance (which decides staggers and falls in the moment).
/// The host owns the number. The victim's owner resolves guard and balance, then reports what got through.
/// At zero you are knocked out for <see cref="KnockoutSeconds"/> and wake up with <see cref="WakeHealth"/>.
/// A knockout lasts longer when a friend is near enough to pull you up (hold Interact beside them, <see cref="HelpRpc"/>).
/// From the second knockout of a night you are out cold (<see cref="OutCold"/>): nobody can wake you, so a friend has to
/// drag you out of trouble or all the way home (NetworkPlayer.Drag.cs). With nobody around it's an ordinary knockout.
/// <see cref="Grit"/> is the part of a beating you can still win back by hitting the people who gave it to you.
/// Late joiners read the current value. Friends knock each other over but never cost each other HP.
/// </summary>
public partial class NetworkPlayer
{
    public const float MaxHealth = 100f, WakeHealth = 50f, KnockoutSeconds = 6f, CrewKnockoutSeconds = 10f, ColdSeconds = 25f;
    public const float HelpSeconds = 1.4f, HelpRange = 2.4f;
    const float GritShare = 0.6f, GritSeconds = 4.5f, GritPerDamage = 0.6f;

    readonly NetworkVariable<float> _health = new(MaxHealth);
    readonly NetworkVariable<bool> _knockedOut = new();
    readonly NetworkVariable<bool> _cold = new();
    float _wakeAt, _wakeHealth = WakeHealth, _outAt;   // host
    int _knockouts;   // host, tonight

    public float Health => _health.Value;
    public bool KnockedOut => _knockedOut.Value;
    /// <summary>Knocked out, and past being helped up.</summary>
    public bool OutCold => _knockedOut.Value && _cold.Value;
    /// <summary>How long this knockout lasts if nobody helps (owner and host).</summary>
    public float KnockoutLength { get; private set; } = KnockoutSeconds;

    readonly NetworkVariable<float> _grit = new();
    float _gritUntil;   // host
    /// <summary>Health you can still win back.</summary>
    public float Grit => _grit.Value;

    /// <summary>Host: this player landed a clean one.</summary>
    internal void ServerGrit(float damage)
    {
        if (!IsServer || _knockedOut.Value || _grit.Value <= 0f) return;
        float back = Mathf.Min(_grit.Value, damage * GritPerDamage);
        _grit.Value -= back;
        _gritUntil = Mathf.Max(_gritUntil, Time.time + 2f);
        ServerHeal(back);
    }

    /// <summary>Owner: this much damage got through.</summary>
    public void TakeDamage(float amount)
    {
        if (IsSpawned && IsOwner && amount > 0f) DamageRpc(amount);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void DamageRpc(float amount)
    {
        if (!float.IsFinite(amount) || amount <= 0f || _knockedOut.Value) return;
        float dealt = Mathf.Min(amount, 60f);
        _health.Value = Mathf.Max(0f, _health.Value - dealt);
        _grit.Value = _health.Value > 0f ? Mathf.Min(35f, _grit.Value + dealt * GritShare) : 0f;
        _gritUntil = Time.time + GritSeconds;
        if (_health.Value <= 0f) ServerGoDown();
    }

    /// <summary>Host: the lights go out. False if an extra life took it instead.</summary>
    internal bool ServerGoDown()
    {
        ServerUnhide();
        _health.Value = 0f;
        _grit.Value = 0f;
        if (Mix.Can(DrinkMove.ExtraLife))
        {
            // The one knockout that doesn't count. The power is spent, the rest of the mix stays.
            ServerSetMix(Mix.Without(DrinkMove.ExtraLife));
            _health.Value = HealthOnWaking;
            SecondWindRpc();
            return false;
        }
        bool salts = ServerUseGood(BarGood.Salts);
        _wakeHealth = salts ? HealthMax : HealthOnWaking;
        bool friend = FriendNear(), cold = ++_knockouts > 1 && friend && !salts;
        float down = salts ? 2.2f : cold ? ColdSeconds : friend ? CrewKnockoutSeconds : KnockoutSeconds;
        // A goose that lives with you has opinions about you lying in the street.
        if (NightManager.Instance != null && NightManager.Instance.Core && NightManager.Instance.HouseNow.Has(Trophy.Goose)) down = Mathf.Max(2f, down - NightManager.GooseSeconds);
        _cold.Value = cold;
        _outAt = Time.time;
        KnockoutLength = down;
        _knockedOut.Value = true;
        _wakeAt = Time.time + down;
        KnockOutRpc(down);
        ServerSpillKit();
        if (PedestrianNet.Instance != null) PedestrianNet.Instance.KnockedOut(this);
        return true;
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void KnockOutRpc(float seconds)
    {
        Tuck(-1);
        KnockoutLength = seconds;
        _outSince = Time.time;
        _pc.HeldDown = true;      // until the host says otherwise (TickDrag follows KnockedOut)
        _pc.StayDown(Mathf.Min(seconds, 1f));
        if (!_pc.IsFallen) _drunk.KnockOut(-transform.forward);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void SecondWindRpc()
    {
        if (NightManager.Instance != null) NightManager.Instance.Tell("EXTRA LIFE!");
    }

    internal void ServerHeal(float amount)
    {
        if (IsServer && !_knockedOut.Value) _health.Value = Mathf.Min(HealthMax, _health.Value + amount);
    }

    public void ServerResetHealth()
    {
        if (!IsServer) return;
        _health.Value = HealthMax;
        _fullWas = HealthMax;
        _grit.Value = 0f;
        _knockedOut.Value = false;
        _knockouts = 0;
    }

    // ── helping each other up ──

    // Host: is there anybody on their feet who could get here? Otherwise waiting longer is just waiting.
    bool FriendNear()
    {
        if (PedestrianNet.Calm) return false;
        var night = NightManager.Instance;
        foreach (var p in All)
            if (p != null && p != this && p.IsSpawned && !p.KnockedOut && (night == null || !night.IsHome(p.OwnerClientId)) &&
                (p.transform.position - transform.position).sqrMagnitude < 45f * 45f) return true;
        return false;
    }

    float _helping;
    /// <summary>Owner: the knocked out friend within reach, and how far along you are (0..1).</summary>
    public NetworkPlayer HelpTarget { get; private set; }
    public float HelpProgress => Mathf.Clamp01(_helping / HelpSeconds);

    void TickHelp()
    {
        NetworkPlayer friend = null;
        float best = HelpRange * HelpRange;
        if (!KnockedOut && !_pc.IsFallen)
            foreach (var p in All)
            {
                if (p == null || p == this || !p.IsSpawned || !p.KnockedOut) continue;
                float d = (p.transform.position - transform.position).sqrMagnitude;
                if (d < best) { best = d; friend = p; }
            }
        if (friend == null || friend != HelpTarget || friend.OutCold || _drunk.IsStaggering || _input == null || !_input.InteractHeld) _helping = 0f;
        HelpTarget = friend;
        if (friend == null || friend.OutCold || _input == null || !_input.InteractHeld || _drunk.IsStaggering) return;
        bool done = _helping >= HelpSeconds;
        _helping += Time.deltaTime;
        if (!done && _helping >= HelpSeconds) HelpRpc(friend.OwnerClientId);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void HelpRpc(ulong friend)
    {
        var p = FindByClient(friend);
        if (p == null || p == this || !p._knockedOut.Value || p._cold.Value || _knockedOut.Value || _pc.IsFallen ||
            (p.transform.position - transform.position).sqrMagnitude > (HelpRange + 1f) * (HelpRange + 1f)) return;
        p._wakeAt = 0f;
        p.HelpedUpRpc();
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void HelpedUpRpc() => _pc.HelpUp();

    /// <summary>Host → victim: a boot came down on you. You may already have rolled away.</summary>
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    internal void BootRpc(Vector3 push)
    {
        if (_combat != null && _pc.IsFallen && !_pc.IsGettingUp && !_pc.Rolling && !KnockedOut) _combat.TakeBoot(push);
    }

    /// <summary>Somebody close by is after you.</summary>
    public bool Threatened
    {
        get
        {
            var crowd = PedestrianSystem.Instance;
            if (crowd != null)
                foreach (var b in crowd.Bodies)
                    if (b != null && b.Fighting && b.Opponent == OwnerClientId && (b.transform.position - transform.position).sqrMagnitude < 49f) return true;
            return false;
        }
    }

    /// <summary>Away from whoever is closest (sideways if they're right on top of you).</summary>
    internal Vector3 AwayFromTrouble()
    {
        Vector3 way = transform.right;
        float best = float.MaxValue;
        foreach (var b in PedestrianSystem.Instance.Bodies)
        {
            if (b == null || !b.Fighting || b.Opponent != OwnerClientId) continue;
            Vector3 d = Vector3.ProjectOnPlane(transform.position - b.transform.position, Vector3.up);
            if (d.sqrMagnitude < best && d.sqrMagnitude > 0.01f) { best = d.sqrMagnitude; way = d.normalized; }
        }
        return way;
    }

    void TickHealth()
    {
        if (IsOwner) TickHelp();
        if (!IsServer) return;
        if (_grit.Value > 0f && Time.time >= _gritUntil) _grit.Value = Mathf.Max(0f, _grit.Value - 14f * Time.deltaTime);
        if (!_knockedOut.Value) return;
        bool taken = NightManager.Instance != null && NightManager.Instance.Taken(this);
        if (taken) { _wakeAt = Mathf.Max(_wakeAt, Time.time + 3f); _outAt = Mathf.Max(_outAt, Time.time - KnockoutSeconds + 3f); }   // stone hands and claws don't let go because you woke up
        else if (_wakeAt > 0f && DraggedBy != null) _wakeAt = Mathf.Max(_wakeAt, Time.time + 1.5f);   // you don't wake up in somebody's grip
        // Out cold and everybody left, went home or went down too: lying there longer is just waiting.
        else if (_cold.Value && Time.time >= _outAt + KnockoutSeconds && !FriendNear()) _wakeAt = 0f;
        if (Time.time < _wakeAt) return;
        _health.Value = _wakeHealth;
        _knockedOut.Value = false;
    }
}
