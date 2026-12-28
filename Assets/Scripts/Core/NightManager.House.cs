using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>Something you can stand at and use in the crew's house. Wire values: append only.</summary>
public enum HouseSpot : byte { None, Door, Map, Keg, Bench }

/// <summary>Big things stolen for the house, one bit each in <see cref="NightManager.HouseState.Trophies"/>. Append only (saved).</summary>
public enum Trophy : byte { Moose }

/// <summary>
/// The crew's house (Core Mode only): where you wake up, plan the night, set out from and come back to.
/// The host owns everything here. <see cref="_house"/> is replicated, so late joiners see the same walls and workbench.
/// Trophies, the garage and what you know how to build are saved on the host's machine and are never lost. The crew's
/// money is what got home on this crawl: missing the target empties it. Requests are RPCs, checked for place and price.
/// The room itself (<see cref="CrewHouse"/>) is built locally by every machine, far away from the city.
/// Leaving loses nothing for the others. With Core Mode off there is no house and none of this runs.
/// </summary>
public partial class NightManager
{
    public struct HouseState : INetworkSerializeByMemcpy, IEquatable<HouseState>
    {
        public int Fund;          // this crawl's banked money that hasn't been spent
        public byte Trophies;     // see Trophy
        public bool Garage;       // repaired
        public bool Plunger;      // the crew knows how to build it
        public bool Equals(HouseState o) => Fund == o.Fund && Trophies == o.Trophies && Garage == o.Garage && Plunger == o.Plunger;
        public bool Has(Trophy t) => (Trophies & (1 << (int)t)) != 0;
    }

    [Header("House (Core Mode)")]
    [Tooltip("Dollars per player to repair the garage (it also takes a moose head).")]
    [SerializeField] private int garagePerPlayer = 50;
    [Tooltip("The first plunger gun, and every one after it.")]
    [SerializeField] private int plungerFirst = 60, plungerAgain = 30;
    const float SpotRange = 2.1f;

    readonly NetworkVariable<HouseState> _house = new();
    public HouseState HouseNow => _house.Value;
    /// <summary>The house on this machine (null with Core Mode off).</summary>
    public CrewHouse House { get; private set; }
    public int GarageCost => garagePerPlayer * Crew;
    public int PlungerCost => _house.Value.Plunger ? plungerAgain : plungerFirst;

    /// <summary>In the house or on the way there: everybody except players out on the run.</summary>
    bool AtHouse => Core && House != null && _phase.Value != NightPhase.Run;

    /// <summary>Raised on every machine: something happened to the house.</summary>
    public event Action<string> HouseNews;

    // ── every machine ──

    void BuildHouse(bool on)
    {
        if (on && House == null) House = CrewHouse.Build(this);
        else if (!on && House != null) { Destroy(House.gameObject); House = null; }
    }

    /// <summary>The crawl bar with a moose on the wall tonight (-1 = none, or the crew already has it).</summary>
    public int MooseBar
    {
        get
        {
            if (!Core || city == null || !city.HasCity || _house.Value.Has(Trophy.Moose)) return -1;
            foreach (var bar in city.Bars) if (bar != null && bar.TrophyWall != null) return bar.Index;
            return -1;
        }
    }

    /// <summary>What the crew should be after next, in one line.</summary>
    public string NextGoal
    {
        get
        {
            var h = _house.Value;
            if (!h.Has(Trophy.Moose)) return MooseBar >= 0 ? $"Steal the moose head from {Concept(MooseBar).Name}" : "Find a pub with a moose head";
            if (!h.Garage) return $"Repair the garage: ${GarageCost}";
            var me = NetworkPlayer.Local;
            if (me != null && !me.OwnsPlunger) return h.Plunger ? $"Build another plunger gun: ${PlungerCost}" : $"Build the plunger gun: ${PlungerCost}";
            return "Bank the target";
        }
    }

    public HouseSpot SpotFor(NetworkPlayer player) =>
        House == null || player == null || player.Controller.IsFallen ? HouseSpot.None : House.Near(player.transform.position, SpotRange);

    /// <summary>What using this spot would do (the prompt), and whether it would work. The host asks the same question.</summary>
    public string HouseOffer(HouseSpot spot, NetworkPlayer player, out bool can)
    {
        can = false;
        if (player == null) return null;
        var h = _house.Value;
        bool host = player.OwnerClientId == NetworkManager.ServerClientId, before = _phase.Value == NightPhase.Briefing;
        switch (spot)
        {
            case HouseSpot.Door:
                can = host && before;
                return !before ? "The night's over for you. Wait for the others" : host ? "Start the crawl" : "Ready when the host is";
            case HouseSpot.Map:
                can = host && before;
                return !before ? "Tonight's city" : host ? "Different city" : "The host picks the city";
            case HouseSpot.Keg:
                can = before && !player.Pregamed;
                return !before ? "Tapped out" : player.Pregamed ? "One before you go. That was it" : "Have one on the house";
            case HouseSpot.Bench:
                if (!h.Has(Trophy.Moose)) return $"The garage is a wreck. Needs a moose head and ${GarageCost}";
                if (!h.Garage)
                {
                    can = h.Fund >= GarageCost;
                    return $"Repair the garage   ${GarageCost} of the crew's ${h.Fund}";
                }
                can = true;
                if (player.CarriesPlunger) return "Leave the plunger gun here   ·   safe if the night goes wrong";
                if (player.OwnsPlunger) return "Take the plunger gun";
                can = h.Fund >= PlungerCost;
                return $"Build a plunger gun   ${PlungerCost} of the crew's ${h.Fund}";
        }
        return null;
    }

    public void UseHouse(HouseSpot spot)
    {
        if (IsSpawned && spot != HouseSpot.None) HouseRpc(spot);
    }

    // ── host ──

    [Rpc(SendTo.Server)]
    void HouseRpc(HouseSpot spot, RpcParams args = default)
    {
        ulong id = args.Receive.SenderClientId;
        var player = ServerPlayer(id);
        if (!Core || House == null || player == null || House.Near(player.transform.position, SpotRange + 0.8f) != spot) return;
        HouseOffer(spot, player, out bool can);
        if (!can) return;
        var h = _house.Value;
        switch (spot)
        {
            case HouseSpot.Door: ServerSetPhase(NightPhase.Run); break;
            case HouseSpot.Map:
                var n = _night.Value;
                _night.Value = MakeNight(n.Number, city != null && city.ThemeCount > 0 ? (n.Theme + 1) % city.ThemeCount : n.Theme, keepTheme: true);
                break;
            case HouseSpot.Keg:
                player.Pregamed = true;
                player.ServerSetMix(player.Mix.Pour(Drinks.Get(DrinkType.Lager), Mixer.Plain));
                player.DrinkRpc(DrinkType.Lager, Mixer.Plain);
                break;
            case HouseSpot.Bench:
                if (!h.Garage)
                {
                    h.Fund -= GarageCost;
                    h.Garage = true;
                    SetHouse(h, true);
                    HouseNewsRpc("GARAGE REPAIRED");
                }
                else if (player.OwnsPlunger) player.ServerMovePlunger();
                else
                {
                    bool first = !h.Plunger;
                    h.Fund -= PlungerCost;
                    h.Plunger = true;
                    SetHouse(h, first);
                    player.ServerGivePlunger();
                    HouseNewsRpc(first ? "NEW ITEM: PLUNGER GUN" : $"{player.DisplayName} built a plunger gun");
                }
                break;
        }
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void HouseNewsRpc(string text) => HouseNews?.Invoke(text);

    NetworkPlayer ServerPlayer(ulong id)
    {
        var po = NetworkManager.ConnectedClients.TryGetValue(id, out var client) ? client.PlayerObject : null;
        return po != null ? po.GetComponent<NetworkPlayer>() : null;
    }

    /// <summary>A stolen thing crossed the front door, carried, thrown or dragged by a plunger.</summary>
    public void ServerTrophyHome(GrabbableProp prop)
    {
        if (!IsServer || !Core || _phase.Value != NightPhase.Run || prop == null || !prop.IsSpawned || prop.Kind != PropKind.MooseHead) return;
        var h = _house.Value;
        if (!h.Has(Trophy.Moose))
        {
            h.Trophies |= 1 << (int)Trophy.Moose;
            SetHouse(h, true);
            HouseNewsRpc("THE MOOSE IS HOME");
        }
        prop.NetworkObject.Despawn(true);
    }

    /// <summary>Through the door: whatever they carried comes along, and they're in the living room.</summary>
    void ServerBringIn(NetworkPlayer player, int payout)
    {
        if (!Core || House == null) return;
        if (payout > 0) { var h = _house.Value; h.Fund += payout; SetHouse(h, false); }
        for (int i = GrabbableProp.All.Count - 1; i >= 0; i--)
        {
            var prop = GrabbableProp.All[i];
            if (prop != null && prop.HolderId == player.OwnerClientId) ServerTrophyHome(prop);
        }
        ServerPutInHouse(player);
    }

    void ServerPutInHouse(NetworkPlayer player)
    {
        if (player.KnockedOut) player.ServerResetHealth();   // you come round on your own couch
        var at = House.Spawn(SlotOf(player.OwnerClientId));
        player.BringInRpc(at.position, at.rotation, city != null && city.HasCity ? city.Seed : 0);
    }

    /// <summary>The night is over. Whoever is still out there wakes up at home without the item they took.</summary>
    void ServerEndNightAtHouse()
    {
        if (!Core || House == null) return;
        foreach (var player in ServerPlayers())
        {
            if (_home.Contains(player.OwnerClientId)) continue;
            player.ServerLosePlunger();
            ServerPutInHouse(player);
        }
    }

    /// <summary>The target was missed: the crew's money and everything in their hands is gone. The house stays.</summary>
    void ServerHouseLost()
    {
        foreach (var player in ServerPlayers()) player.ServerLosePlunger();
        var h = _house.Value;
        h.Fund = 0;
        SetHouse(h, false);
    }

    // ── saving (host) ──

    [Serializable] class HouseSave { public int trophies; public bool garage, plunger; }
    const string HouseKey = "house.host";
    /// <summary>Tests: start with an empty house and never touch the saved one.</summary>
    internal static bool ThrowawayHouse;

    void LoadHouse()
    {
        if (!IsServer) return;
        var state = default(HouseState);
        if (!ThrowawayHouse && PlayerPrefs.HasKey(HouseKey))
        {
            var save = JsonUtility.FromJson<HouseSave>(PlayerPrefs.GetString(HouseKey));
            if (save != null) { state.Trophies = (byte)save.trophies; state.Garage = save.garage; state.Plunger = save.plunger; }
        }
        _house.Value = state;
    }

    void SetHouse(HouseState state, bool save)
    {
        _house.Value = state;
        if (!save || ThrowawayHouse) return;
        PlayerPrefs.SetString(HouseKey, JsonUtility.ToJson(new HouseSave { trophies = state.Trophies, garage = state.Garage, plunger = state.Plunger }));
        PlayerPrefs.Save();
    }
}
