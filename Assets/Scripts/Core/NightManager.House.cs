using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>Something you can stand at and use in the crew's house. Wire values: append only.</summary>
public enum HouseSpot : byte { None, Door, Map, Keg, Bench, Cameras, Leashes, Hats, Fridge, Whistles, Fingers, Horns, Extinguishers, Machine, Wardrobe, Locker, Phone, Danger }

/// <summary>Big things stolen for the house, one bit each in <see cref="NightManager.HouseState.Trophies"/>. Append only (saved).</summary>
public enum Trophy : byte { Moose, Jukebox, Goose }

/// <summary>
/// The crew's house: where the game starts, where you plan the night, set out from and come back to. In both modes; what the
/// garage builds, the finds and the bottle caps belong to Core Mode, which is switched on in here.
/// Tests that start a host themselves skip it and begin at the taxi (<see cref="StartInHouse"/>); Core Mode always has it.
/// The host owns everything here. <see cref="_house"/> is replicated, so late joiners see the same walls and workbench.
/// Trophies, the garage, upgrades, the crew's money and what you know how to build are saved on the host's machine and are
/// never lost. The shelf lasts as long as the session. Requests are RPCs, checked for place and price.
/// The room itself (<see cref="CrewHouse"/>) is built locally by every machine, far away from the city.
/// Whoever joins while the crew is home walks in here, later they join the night. Leaving loses nothing for the others.
/// </summary>
public partial class NightManager
{
    public struct HouseState : INetworkSerializeByMemcpy, IEquatable<HouseState>
    {
        public PerkSet Perks;     // upgrades of the house (saved)
        public int Fund;          // money the crew brought home and hasn't spent (saved)
        public byte Trophies;     // see Trophy
        public bool Garage;       // repaired
        public bool Plunger;      // the crew knows how to build it
        public int Found;         // every kind of find that ever got home, one bit per Loot (saved)
        public ulong Shelf;       // how many of each tool are at home, for this crawl: four bits per Loot
        public bool Equals(HouseState o) => Perks.Equals(o.Perks) && Fund == o.Fund && Trophies == o.Trophies && Garage == o.Garage && Plunger == o.Plunger && Found == o.Found && Shelf == o.Shelf;
        public readonly int Count(Loot item) => LootTable.Spent(item) ? 0 : (int)(Shelf >> ((int)item * 4) & 15UL);
        public void Put(Loot item, int count) { if (!LootTable.Spent(item)) Shelf = Shelf & ~(15UL << ((int)item * 4)) | (ulong)Mathf.Clamp(count, 0, 15) << ((int)item * 4); }
        public bool HasFound(Loot item) => (Found & (1 << (int)item)) != 0;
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
    /// <summary>Host: a session started from now on begins in the house. The game sets this (<see cref="ConnectionMenu"/>); a test
    /// that calls StartHost itself doesn't, and gets a city and the meeting bar right away.</summary>
    internal static bool StartInHouse;
    /// <summary>The crew lives in the house between nights.</summary>
    public bool HasHouse => _night.Value.Core || _night.Value.House;
    /// <summary>The night hasn't begun and everybody is at home.</summary>
    public bool InHouse => HasHouse && House != null && _phase.Value == (Core ? NightPhase.Briefing : NightPhase.House);
    /// <summary>On your feet: you can move and look around.</summary>
    public static bool Walking(NightPhase phase) => phase is NightPhase.Briefing or NightPhase.Run or NightPhase.House or NightPhase.FirstBar;

    /// <summary>The house on this machine (null when a test skips it).</summary>
    public CrewHouse House { get; private set; }
    public int GarageCost => garagePerPlayer * Crew;
    public int PlungerCost => _house.Value.Plunger ? plungerAgain : plungerFirst;

    /// <summary>In the house or on the way there: everybody except players out on the run or in the first bar.</summary>
    bool AtHouse => HasHouse && House != null && _phase.Value is not (NightPhase.Run or NightPhase.FirstBar) && (Core || _phase.Value != NightPhase.Briefing);

    /// <summary>Raised on every machine: something happened to the house.</summary>
    public event Action<string> HouseNews;

    // ── every machine ──

    void BuildHouse(bool on)
    {
        if (on && House == null) House = CrewHouse.Build(this);
        else if (!on && House != null) { Destroy(House.gameObject); House = null; }
    }

    public const int JukeboxCash = 10;
    public const float GooseSeconds = 2f;
    /// <summary>What's worth stealing, in words.</summary>
    public static string TrophyName(Trophy t) => t switch { Trophy.Moose => "moose head", Trophy.Jukebox => "jukebox", _ => "goose" };
    public static string TrophyGives(Trophy t) => t switch { Trophy.Moose => "Looks great", Trophy.Jukebox => $"+${JukeboxCash} each, every night", _ => "It bites you awake faster" };
    static Trophy? TrophyFrom(PropKind kind) => kind switch { PropKind.MooseHead => Trophy.Moose, PropKind.Jukebox => Trophy.Jukebox, PropKind.Goose => Trophy.Goose, _ => null };
    /// <summary>Any stolen thing will do: it's about commitment.</summary>
    public bool AnyTrophy => _house.Value.Trophies != 0;

    /// <summary>What the crew should be after next, in one line.</summary>
    public string NextGoal
    {
        get
        {
            var h = _house.Value;
            string steal = !TrophyOut ? null : TrophyBar >= 0 ? $"Steal the {TrophyName(TonightsTrophy)}. It's in {Concept(TrophyBar).AKind}" :
                GooseHome is { } home ? $"Steal the goose. It lives by the {home.name.ToLowerInvariant().Replace("the ", "")}" : null;
            if (!AnyTrophy) return steal ?? "Find something to steal";
            if (!h.Garage) return $"Repair the garage: ${GarageCost}";
            var me = NetworkPlayer.Local;
            if (me != null && !me.OwnsPlunger) return h.Plunger ? $"Build another plunger gun: ${PlungerCost}" : $"Build the plunger gun: ${PlungerCost}";
            return steal ?? "Fill the shelf";
        }
    }

    public HouseSpot SpotFor(NetworkPlayer player)
    {
        if (House == null || player == null || player.Controller.IsFallen) return HouseSpot.None;
        var spot = House.Near(player.transform.position, SpotRange);
        return Works(spot) ? spot : HouseSpot.None;
    }

    /// <summary>Garage and finds only do something on Core Mode nights, and those have no weapons to lock away.</summary>
    bool Works(HouseSpot spot) => spot == HouseSpot.Locker ? !Core : Core || spot is HouseSpot.Machine or HouseSpot.Door or HouseSpot.Map or HouseSpot.Keg or HouseSpot.Fridge or HouseSpot.Wardrobe or HouseSpot.Phone;

    /// <summary>What using this spot would do (the prompt), and whether it would work. The host asks the same question.</summary>
    public string HouseOffer(HouseSpot spot, NetworkPlayer player, out bool can)
    {
        can = false;
        if (player == null) return null;
        var h = _house.Value;
        bool host = player.OwnerClientId == NetworkManager.ServerClientId, before = InHouse;
        if (!Works(spot)) return null;
        switch (spot)
        {
            case HouseSpot.Door:
                can = host && before;
                return !before ? "The night's over for you. Wait for the others" : !host ? "Ready when the host is" : Core ? "Start the crawl" : $"Head out to {(Theme != null ? Theme.displayName : "the city")}";
            case HouseSpot.Wardrobe: can = true; return "Change your clothes";
            case HouseSpot.Phone:   // opens on this machine only
                can = before;
                return !before ? "Everybody's still out" : ConnectionMenu.SessionCode != null ? $"Phone   ·   join code {ConnectionMenu.SessionCode}" : host ? "Phone   ·   invite friends or join them" : "Phone";
            case HouseSpot.Locker:
                var stash = player.Stash;
                can = before && !player.Armed && stash.Bats + stash.Pistols > 0;
                return !before ? "Locker   ·   for the next night" : player.Armed ? "Drop what you carry to use your locker" : !can ? "Your locker's empty. Weapons you bring home end up here" :
                    $"Locker   ·   {stash.Bats} bat{(stash.Bats == 1 ? "" : "s")}, {stash.Pistols} pistol{(stash.Pistols == 1 ? "" : "s")}   ·   taking {(stash.Selected == WeaponKind.None ? "nothing" : $"the {stash.Selected.ToString().ToLowerInvariant()}")}";
            case HouseSpot.Map:
                can = host && before;
                if (!before) return "Tonight's city";
                var o = _offers.Value;
                if (!host || o.Count < 2) return host ? "Tonight's city" : "The host picks the city. Argue";
                var other = o[(Chosen + 1) % o.Count];
                return $"Go to {city.GetTheme(other.Theme).displayName} instead" + (Core ? $"   ·   {NightPlan.Name(other.Kind)}" : "");
            case HouseSpot.Danger: return DangerOffer(host, before, out can);
            case HouseSpot.Keg:
                can = before && player.Pregames < PregamesAllowed;
                return !before ? "Tapped out" : !can ? h.Perks[Perk.Keg] == 0 ? "One before you go. That was it" : "That's the lot. Off you go" : player.Pregamed ? "Have another. It's a bigger keg" : "Have one on the house";
            case HouseSpot.Machine:   // your own caps, your own screen
                can = true;
                return $"Upgrades   ·   you have {Purse.Caps} caps, the crew has ${h.Fund}";
            case HouseSpot.Fridge:   // looking is free, and only happens on your own screen
                can = _roll.Count + _fridge.Count > 0;
                return !can ? "Nothing worth remembering yet" : _roll.Count > 0 ? "Last night's photos" : "The crew's best photos";
            case HouseSpot.Cameras or HouseSpot.Leashes or HouseSpot.Whistles or HouseSpot.Fingers or HouseSpot.Horns or HouseSpot.Extinguishers:
                return ShelfOffer(OnShelf(spot), h.Count(OnShelf(spot)), player, out can);
            case HouseSpot.Hats:
                var next = NextHat(player.Kit.Hat);
                can = next != player.Kit.Hat;
                return !can ? "Nothing on the stand yet. Hats turn up in the streets" : next == Loot.None ? "Take it off" : $"Wear the {LootTable.Get(next).Name.ToLowerInvariant()}";
            case HouseSpot.Bench:
                if (!AnyTrophy) return $"The garage is a wreck. Needs something stolen and ${GarageCost}";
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

    /// <summary>What lies at this place on the shelf.</summary>
    public static Loot OnShelf(HouseSpot spot) => spot switch
    {
        HouseSpot.Cameras => Loot.Camera, HouseSpot.Leashes => Loot.Leash, HouseSpot.Whistles => Loot.Whistle, HouseSpot.Fingers => Loot.Finger,
        HouseSpot.Horns => Loot.Horn, HouseSpot.Extinguishers => Loot.Extinguisher, _ => Loot.None,
    };

    // Where a thing turns up, so an empty place on the shelf tells you where to look.
    string CityOf(Loot item)
    {
        for (int i = 0; city != null && i < city.ThemeCount; i++) if (Array.IndexOf(LootTable.Of(city.GetTheme(i)), item) >= 0) return city.GetTheme(i).displayName;
        return "town";
    }

    string ShelfOffer(Loot item, int count, NetworkPlayer player, out bool can)
    {
        string name = LootTable.Get(item).Name.ToLowerInvariant();
        bool has = player.Kit.Has(item);
        can = has || count > 0 && (player.Kit.Hand == Loot.None || player.Kit.Pocket == Loot.None);
        return has ? $"Leave the {name} for the crew" : can ? $"Take the {name}   ·   {LootTable.Get(item).Does}" : count > 0 ? "Hands and pocket full" :
            _house.Value.HasFound(item) ? $"No {name} left" : $"Empty. Somebody in {CityOf(item)} lost something";
    }

    // The next one along on the stand, bare-headed last.
    Loot NextHat(Loot now)
    {
        for (int i = (int)now + 1; i < LootTable.Count; i++) if (LootTable.Get((Loot)i).Worn && _house.Value.HasFound((Loot)i)) return (Loot)i;
        return Loot.None;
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
        if (!HasHouse || House == null || player == null || House.Near(player.transform.position, SpotRange + 0.8f) != spot) return;
        HouseOffer(spot, player, out bool can);
        if (!can) return;
        var h = _house.Value;
        switch (spot)
        {
            case HouseSpot.Door: ServerSetPhase(Core ? NightPhase.FirstBar : NightPhase.Briefing); break;
            case HouseSpot.Map:
                ServerNextCity();
                break;
            case HouseSpot.Danger: ServerNextDanger(); break;
            case HouseSpot.Keg:
                player.Pregames++;
                player.ServerSetMix(player.Mix.Pour(Drinks.Get(DrinkType.Lager), Mixer.Plain));
                player.DrinkRpc(DrinkType.Lager, Mixer.Plain);
                break;
            case HouseSpot.Cameras or HouseSpot.Leashes or HouseSpot.Whistles or HouseSpot.Fingers or HouseSpot.Horns or HouseSpot.Extinguishers:
                var item = OnShelf(spot);
                int count = h.Count(item);
                if (player.ServerPutDown(item)) h.Put(item, count + 1);
                else if (count > 0 && player.ServerTake(item)) h.Put(item, count - 1);
                SetHouse(h, false);
                break;
            case HouseSpot.Locker: player.ServerCycleLoadout(); break;
            case HouseSpot.Hats: player.ServerWear(NextHat(player.Kit.Hat)); break;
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

    /// <summary>What the crew has built into the house: works for everybody who is here.</summary>
    public int HouseLevel(Perk perk) => _house.Value.Perks[perk];

    /// <summary>Anybody at the counter can spend the crew's money. <paramref name="have"/> is the level the buyer saw, so a second
    /// click, or a friend with the same idea, doesn't pay for the next one.</summary>
    public void BuyForHouse(Perk perk, int have) { if (IsSpawned) BuyPerkRpc(perk, have); }

    // Paid and built in one go: whoever drops out in between either bought it or didn't.
    [Rpc(SendTo.Server)]
    void BuyPerkRpc(Perk perk, int have, RpcParams args = default)
    {
        var player = ServerPlayer(args.Receive.SenderClientId);
        var h = _house.Value;
        if (!InHouse || player == null || (int)perk >= PerkTable.Count || !PerkTable.Get(perk).House || h.Perks[perk] != have ||
            House.Near(player.transform.position, SpotRange + 0.8f) != HouseSpot.Machine) return;
        int price = PerkTable.Price(perk, have);
        if (price < 0 || h.Fund < price) return;
        h.Fund -= price;
        h.Perks = h.Perks.With(perk, have + 1);
        SetHouse(h, true);
        HouseNewsRpc($"{player.DisplayName} bought the crew: {PerkTable.Get(perk).Name}{(have > 0 ? $" {have + 1}" : "")}");
    }

    NetworkPlayer ServerPlayer(ulong id)
    {
        var po = NetworkManager.ConnectedClients.TryGetValue(id, out var client) ? client.PlayerObject : null;
        return po != null ? po.GetComponent<NetworkPlayer>() : null;
    }

    /// <summary>A stolen thing crossed the front door, carried, thrown or dragged by a plunger.</summary>
    public void ServerTrophyHome(GrabbableProp prop)
    {
        if (!IsServer || !Core || _phase.Value != NightPhase.Run || prop == null || !prop.IsSpawned || TrophyFrom(prop.Kind) is not Trophy what) return;
        var h = _house.Value;
        if (!h.Has(what))
        {
            h.Trophies |= (byte)(1 << (int)what);
            SetHouse(h, true);
            HouseNewsRpc($"THE {TrophyName(what).ToUpperInvariant()} IS HOME   ·   +{Purse.ForTrophy} CAPS EACH");
            foreach (var player in ServerPlayers()) player.ServerCaps(Purse.ForTrophy, CapsFor.Trophy);
            if (what == TonightsTrophy) ServerGoal(NightGoal.Trophy);
        }
        prop.NetworkObject.Despawn(true);
    }

    /// <summary>Through the door: whatever they carried comes along, and they're in the living room.</summary>
    void ServerBringIn(NetworkPlayer player, int payout)
    {
        if (House == null) return;
        if (payout > 0) { var h = _house.Value; h.Fund += payout; SetHouse(h, true); }
        for (int i = GrabbableProp.All.Count - 1; i >= 0; i--)
        {
            var prop = GrabbableProp.All[i];
            if (prop != null && prop.HolderId == player.OwnerClientId) ServerTrophyHome(prop);
        }
        ServerLootHome(player);
        ServerPutInHouse(player);
    }

    /// <summary>Everybody's hands and pockets back on the shelf, hats on the stand.</summary>
    void ServerPutAway()
    {
        var h = _house.Value;
        foreach (var player in ServerPlayers())
        {
            if (player.CarriesPlunger) player.ServerMovePlunger();
            foreach (var item in new[] { player.Kit.Hand, player.Kit.Pocket })
                if (item != Loot.None && player.ServerPutDown(item)) h.Put(item, h.Count(item) + 1);
            player.ServerLoseKit();
            player.ServerWear(Loot.None);
        }
        SetHouse(h, false);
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
        if (House == null) return;
        foreach (var player in ServerPlayers())
        {
            if (_home.Contains(player.OwnerClientId)) continue;
            player.ServerLoseKit();
            ServerPutInHouse(player);
        }
    }

    // ── saving (host) ──

    [Serializable] class HouseSave { public int trophies; public bool garage, plunger; public int found, fund; public long perks; }
    const string HouseKey = "house.host";
    /// <summary>Tests: start with an empty house and never touch the saved one.</summary>
    internal static bool ThrowawayHouse;

    void LoadHouse()
    {
        if (!IsServer) return;
        var state = default(HouseState);
        if (!ThrowawayHouse && SaveFile.HasKey(HouseKey))
        {
            var save = JsonUtility.FromJson<HouseSave>(SaveFile.GetString(HouseKey));
            if (save != null) { state.Trophies = (byte)save.trophies; state.Garage = save.garage; state.Plunger = save.plunger; state.Found = save.found; state.Fund = Mathf.Max(0, save.fund); state.Perks = new PerkSet { Bits = save.perks }; }
        }
        _house.Value = StartInHouse && _kept.any ? _kept.house : state;
    }

    void SetHouse(HouseState state, bool save)
    {
        _house.Value = state;
        if (!save || ThrowawayHouse) return;
        SaveFile.SetString(HouseKey, JsonUtility.ToJson(new HouseSave { trophies = state.Trophies, garage = state.Garage, plunger = state.Plunger, found = state.Found, fund = state.Fund, perks = state.Perks.Bits }));
    }
}
