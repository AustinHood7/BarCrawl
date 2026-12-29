using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Coming home, and moving house. The host writes one row per player when the night ends, everybody reads them, and a few
/// seconds later the next night begins with the crew in the living room. Whoever joins after that sees no card; whoever left has no row.
/// Going online, joining somebody or losing the host restarts the session: what the crew had is kept in memory
/// (<see cref="ServerKeep"/>) and is there again the next time this machine hosts its own house.
/// </summary>
public partial class NightManager
{
    public struct NightResult : INetworkSerializeByMemcpy, IEquatable<NightResult>
    {
        public ulong Client;
        public FixedString32Bytes Name;
        public int Stops, Banked, Lost;
        public sbyte Tier;   // Sloshed.Tier, -1 = never made it
        public bool Home, Hauled;
        public bool Equals(NightResult o) => Client == o.Client && Name.Equals(o.Name) && Stops == o.Stops && Banked == o.Banked && Lost == o.Lost && Tier == o.Tier && Home == o.Home && Hauled == o.Hauled;
    }

    NetworkList<NightResult> _results;
    /// <summary>The last night, one row per player who was there at the end.</summary>
    public NetworkList<NightResult> Results => _results;

    /// <summary>In the game the night turns into the next one by itself; a test does it step by step.</summary>
    bool MorningComes => HasHouse && !PlayTest.Running;
    const float MorningAfter = 4f;
    float _morningAt;

    // Host: the night just ended and everything that got home is banked.
    void ServerWriteResults()
    {
        _results.Clear();
        foreach (var player in ServerPlayers())
        {
            ulong id = player.OwnerClientId;
            int banked = Earnings(id, securedOnly: true);
            _results.Add(new NightResult
            {
                Client = id, Name = player.DisplayName, Stops = DrinksFor(id), Banked = banked, Lost = Earnings(id) - banked,
                Tier = (sbyte)player.HomeTier, Home = IsHome(id), Hauled = player.HauledHome,
            });
        }
        _morningAt = Time.time + MorningAfter;
    }

    void TickMorning()
    {
        if (_phase.Value != NightPhase.Home || !MorningComes || Time.time < _morningAt) return;
        ServerSetPhase(NightPhase.Score);
        ServerSetPhase(Core ? NightPhase.Briefing : NightPhase.House);
    }

#if UNITY_EDITOR || BARCRAWL_SPAWN_CHECK
    internal void SetFund(int dollars) { var h = _house.Value; h.Fund = dollars; SetHouse(h, false); }
    internal void TestEarn(ulong client, int dollars) => _drinks.Add(new DrinkRecord { Client = client, Bar = 900 + _drinks.Count, Reward = dollars });
#endif

    // ── from one session to the next (this machine, this sitting) ──

    static (bool any, HouseState house, int number, int theme, bool core, int bank, bool gun) _kept;
    internal static int KeptBank => StartInHouse && _kept.any ? _kept.bank : 0;
    internal static bool KeptGun => StartInHouse && _kept.any && _kept.gun;

    /// <summary>Host: the session is about to stop. Remember the crew's money, shelf and night. A night left halfway counts for nothing.</summary>
    internal void ServerKeep()
    {
        if (!IsSpawned || !IsServer || !HasHouse) return;
        if (InHouse) ServerPutAway();
        var me = ServerPlayer(NetworkManager.ServerClientId);
        bool over = _phase.Value is NightPhase.Home or NightPhase.Score;
        _kept = (true, _house.Value, Night.Number + (over ? 1 : 0), Night.Theme, Core, me != null ? me.Bank : 0, me != null && me.OwnsPlunger);
    }
}
