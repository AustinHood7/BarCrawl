using Unity.Netcode;
using UnityEngine;

/// <summary>
/// What this player bought and has on, their upgrades and bottle caps (both modes) and their secret dare (Core Mode). The owner writes the outfit (from
/// its own <see cref="Purse"/>), so late joiners see it like everything else. The host writes the dare, pays the caps and
/// uses the outfit where it rules (pockets, muggers, who notices whom); movement and hits use it on the owner.
/// </summary>
public partial class NetworkPlayer
{
    readonly NetworkVariable<Outfit> _outfit = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<DareState> _dare = new(default, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);

    /// <summary>Owner, at the machine: something not paid for yet, only on this screen.</summary>
    public Outfit? TryOn;
    /// <summary>What to draw.</summary>
    public Outfit Shown => !IsSpawned ? default : TryOn ?? _outfit.Value;
    public bool Wears(Ware w) => IsSpawned && _outfit.Value.Has(w);
    /// <summary>The dare of the night. Only the player themself and the host know it.</summary>
    public DareState Challenge => _dare.Value;

    internal void PutOn(Outfit o) { if (IsOwner && IsSpawned) _outfit.Value = o; }
    internal void ServerSetDare(DareState d) { if (IsServer) _dare.Value = d; }

    internal void ServerCaps(int caps, CapsFor why) { if (IsServer && caps > 0) CapsRpc(caps, why); }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void CapsRpc(int caps, CapsFor why) => Purse.Earn(caps, why);

    internal void ServerMet(Foe foe, bool beaten) { if (IsServer) MetRpc(foe, beaten); }
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void MetRpc(Foe foe, bool beaten) => Purse.Met(foe, beaten);

    // ── who did this to you ──

    ulong? _blame;
    float _blameAt = -9f;
    /// <summary>Host: whoever hit, slapped, startled or pulled this player just now.</summary>
    internal ulong? ServerBlamed => Time.time - _blameAt < 2f ? _blame : null;
    internal void ServerBlame(ulong by) { _blame = by; _blameAt = Time.time; }

    /// <summary>Attacker → host: that was me.</summary>
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    internal void BlameRpc(RpcParams args = default) => ServerBlame(args.Receive.SenderClientId);

    /// <summary>Owner: a car just went through you.</summary>
    internal void TellCar() { if (IsOwner && IsSpawned && CoreMode.On) CarRpc(); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void CarRpc() { if (NightManager.Instance != null) NightManager.Instance.Dared(OwnerClientId, Dare.Car); }

    // ── every machine ──

    GearView _gearView;
    Outfit _dressed;
    bool _wasDown;

    void TickWares()
    {
        var now = Shown;
        if (!now.Equals(_dressed))
        {
            bool look = now.Hat != _dressed.Hat || now.Face != _dressed.Face || now.Colour != _dressed.Colour;
            _dressed = now;
            if (_gearView == null) _gearView = GearView.Attach(this);
            if (look) ApplyAppearance();
            if (_gearView != null) _gearView.Dress(now);
        }
        bool down = _pc.IsFallen;
        if (down && !_wasDown && now.Falls != Ware.None) FallParty.Burst(now.Falls, transform.position);
        _wasDown = down;
    }

    // What you bought decides what else fits on the same head.
    void DressFor(ref PlayerAppearance a)
    {
        var o = Shown;
        if (o.Hat != Ware.None && _kit.Value.Hat == Loot.None && o.Hat != Ware.Halo) { a.hat = 0; a.hair = 3; }
        else if (o.Hat == Ware.Halo) a.hat = 0;
        if (o.Face is Ware.EyePatch or Ware.Disguise or Ware.Snorkel) a.glasses = 0;
        if (AppearanceTarget is PaintedOutfit clothes) { clothes.Dye = WareTable.Dye(o.Colour); clothes.Gilded = o.Colour == Ware.Gold; }
        else if (AppearanceTarget is FixedOutfit own) { own.Dye = WareTable.Dye(o.Colour); own.Gilded = o.Colour == Ware.Gold; }
    }

    // ── keg pack ──

    /// <summary>Owner → everyone: it went off.</summary>
    internal void Boosted() { if (IsOwner && IsSpawned) BoostRpc(); }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Owner)]
    void BoostRpc()
    {
        CombatFX.Spray(transform.position);
        FallParty.Beer(transform.position - transform.forward * .3f + Vector3.up * .1f);
        if (IsServer && NightManager.Instance != null) NightManager.Instance.HearNoise(transform.position);
    }
}
