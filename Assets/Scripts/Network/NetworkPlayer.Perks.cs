using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Upgrades at work. The owner reports its own levels (<see cref="Purse.Perks"/>, trusted co-op), everybody reads them, late joiners too.
/// The host hands out what a night starts with as soon as it knows the levels, so buying at home and joining halfway both work, and
/// never twice in a night. Health, prices and muggers are the host's, getting up and dragging the owner's.
/// Leaving takes your levels along. The house's own upgrades stay with the host (<see cref="NightManager.HouseLevel"/>).
/// </summary>
public partial class NetworkPlayer
{
    readonly NetworkVariable<PerkSet> _perks = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public int Level(Perk p) => IsSpawned ? _perks.Value[p] : 0;
    internal void Report(PerkSet perks) { if (IsOwner && IsSpawned) _perks.Value = perks; }

    public static NetworkPlayer Of(ulong client) => FindByClient(client);

    /// <summary>Full health for this player.</summary>
    public float HealthMax => MaxHealth + PerkTable.SkinHealth * Level(Perk.Skin);
    static int HouseLevel(Perk p) => NightManager.Instance != null && NightManager.Instance.IsSpawned ? NightManager.Instance.HouseLevel(p) : 0;
    /// <summary>What you come round with.</summary>
    float HealthOnWaking => WakeHealth + PerkTable.AidHealth * HouseLevel(Perk.FirstAid);

    // Host, tonight.
    int _perkCash;
    bool _perkNight, _perkSalts;
    float _fullWas = MaxHealth;

    internal void ServerNewPerkNight() { _perkNight = true; _perkCash = 0; _perkSalts = false; }

    void TickPerks()
    {
        if (!IsServer || !_perkNight) return;
        int cash = PerkTable.PocketCash * Level(Perk.Pockets) + PerkTable.KittyCash * HouseLevel(Perk.Kitty);
        if (cash > _perkCash) { Cash += cash - _perkCash; _perkCash = cash; }
        if (!_perkSalts && Level(Perk.Salts) > 0) { _perkSalts = true; ServerGiveGood(BarGood.Salts); }
        if (HealthMax != _fullWas)
        {
            if (!KnockedOut) _health.Value = Mathf.Clamp(_health.Value + HealthMax - _fullWas, 1f, HealthMax);
            _fullWas = HealthMax;
        }
    }

    // ── the silly ones ──

    float _burpAt = -1f;
    // Owner: a moment after it went down.
    void TickBurp()
    {
        if (!IsOwner || _burpAt < 0f || Time.time < _burpAt) return;
        _burpAt = -1f;
        BurpRpc();
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Owner)]
    void BurpRpc()
    {
        CombatFX.Burp(transform.position + Vector3.up * .6f, _pc.Drunkness.Drunk);
        if (IsServer && NightManager.Instance != null) NightManager.Instance.HearNoise(transform.position);
    }

    /// <summary>Host: this player put somebody on the floor.</summary>
    internal void ServerFloored(Vector3 at) { if (IsServer && Level(Perk.Party) > 0) FlooredRpc(at); }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void FlooredRpc(Vector3 at) => FallParty.Burst(Ware.Confetti, at + Vector3.up * .4f);
}
