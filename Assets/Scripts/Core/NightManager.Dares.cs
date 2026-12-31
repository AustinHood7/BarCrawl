using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Core Mode: one secret dare per player and night, bottle caps, and last orders. The host deals the dares when the run
/// starts (and to whoever joins later), watches for them and pays. The player's own machine only reports being hit by a
/// car, which nobody else sees for certain. A dare is paid the moment it's done and never lost. Leaving forgets it.
/// </summary>
public partial class NightManager
{
    /// <summary>Seconds before last call in which every first drink pays double.</summary>
    public const float LastOrdersSeconds = 60f;
    public bool LastOrders => Core && _phase.Value == NightPhase.Run && RunSeconds < CrawlSeconds && RunSeconds >= CrawlSeconds - LastOrdersSeconds;

    /// <summary>Raised on every machine: somebody did their dare. (client, what it was)</summary>
    public event Action<ulong, string> DareDone;

    readonly Dictionary<ulong, bool> _down = new();
    readonly Dictionary<ulong, Dare> _lastDare = new();
    bool _watchingFights;

    // ── host ──

    /// <summary>Host, tests: everybody gets this one.</summary>
    internal Dare? DareOverride;

    void ServerDealDares()
    {
        _down.Clear();
        foreach (var player in ServerPlayers()) ServerDeal(player);
    }

    void ServerDeal(NetworkPlayer player)
    {
        if (!Core || _phase.Value != NightPhase.Run) return;
        var pool = new List<Dare> { Dare.Car, Dare.Falls, Dare.Floor, Dare.Special, Dare.Bars, Dare.Search, Dare.Souvenir, Dare.Hammered };
        if (Crew > 1) pool.AddRange(new[] { Dare.Friend, Dare.Friend, Dare.Last, Dare.Drag });
        if (TrophyOut) pool.Add(Dare.Trophy);
        if (LootTable.IsVillage(Theme)) pool.Add(Dare.Statue);
        if (_lastDare.TryGetValue(player.OwnerClientId, out var last)) pool.RemoveAll(d => d == last);
        var kind = DareOverride ?? pool[UnityEngine.Random.Range(0, pool.Count)];
        _lastDare[player.OwnerClientId] = kind;
        int bar = kind == Dare.Special ? UnityEngine.Random.Range(0, Mathf.Max(1, city.Bars.Count)) : -1;
        player.ServerSetDare(new DareState { Kind = kind, Bar = (sbyte)bar, Goal = (byte)Dares.Goal(kind) });
    }

    /// <summary>Host: this just happened to or because of this player. If it's what they were dared to do, they're a step closer.</summary>
    internal void Dared(ulong client, Dare what, int bar = -1)
    {
        if (!IsServer || !Core || _phase.Value != NightPhase.Run) return;
        var player = ServerPlayer(client);
        if (player == null) return;
        var d = player.Challenge;
        if (d.Done || d.Kind != what || what == Dare.Special && bar != d.Bar) return;
        d.Count++;
        d.Done = d.Count >= d.Goal;
        player.ServerSetDare(d);
        if (!d.Done) return;
        player.ServerCaps(Purse.ForDare, CapsFor.Dare);
        DareDoneRpc(client, d.Kind);
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void DareDoneRpc(ulong client, Dare what) => DareDone?.Invoke(client, Dares.Told(what));

    void OnFight(PedestrianBody body, PedReaction reaction, float damage, ulong by)
    {
        if (reaction == PedReaction.Down) Dared(by, Dare.Floor);
    }

    void WatchFights(bool on)
    {
        if (on == _watchingFights) return;
        _watchingFights = on;
        if (on) PedestrianNet.Damaged += OnFight; else PedestrianNet.Damaged -= OnFight;
    }

    void TickDares()
    {
        bool run = IsServer && Core && _phase.Value == NightPhase.Run;
        WatchFights(run);
        if (!run) return;
        foreach (var p in NetworkPlayer.All)
        {
            if (p == null || !p.IsSpawned || IsHome(p.OwnerClientId)) continue;
            bool down = p.Controller.IsFallen;
            _down.TryGetValue(p.OwnerClientId, out bool was);
            _down[p.OwnerClientId] = down;
            if (down && !was)
            {
                Dared(p.OwnerClientId, Dare.Falls);
                if (p.ServerBlamed is ulong by && by != p.OwnerClientId) Dared(by, Dare.Friend);
            }
            if (!down && HunterLoose && HunterBody != null && (HunterBody.Position - p.transform.position + Vector3.up).sqrMagnitude < 4.4f) Dared(p.OwnerClientId, Dare.Statue);
        }
    }

    // Host: over the doorstep, before anything is taken off them.
    void ServerDaresHome(NetworkPlayer player, int tier, bool hauled)
    {
        ulong id = player.OwnerClientId;
        if (tier >= 3 && !hauled) Dared(id, Dare.Hammered);
        if (player.Kit.Hat != Loot.None && player.Kit.NewHat && !hauled) Dared(id, Dare.Souvenir);
        // The body often crosses the doorstep before whoever has it by the ankle: ask from its side.
        foreach (var p in NetworkPlayer.All) if (p != null && p.IsSpawned && p.DragVictim == player) Dared(p.OwnerClientId, Dare.Drag);
        // Bringing in the only other one still out there counts for whoever does the dragging.
        int here = NetworkManager.ConnectedClientsIds.Count, along = player.DragVictim != null && !_home.Contains(player.DragVictim.OwnerClientId) ? 1 : 0;
        if (here > 1 && !hauled && _home.Count + along >= here) Dared(id, Dare.Last);
        foreach (var prop in GrabbableProp.All)
            if (prop != null && prop.HolderId == id && GrabbableProp.IsTrophy(prop.Kind)) Dared(id, Dare.Trophy);
    }
}
