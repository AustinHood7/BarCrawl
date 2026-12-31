using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public enum NightPhase
{
    Briefing,  // tonight's city and bar quota; the crew gathers at the meeting bar by the taxi drop-off
    Run,       // the crawl: hit bars until last call, get home before sunrise
    Home,
    Score,
    House,     // everybody is in the crew's house, before they leave for tonight's city (Core Mode calls this Briefing). Wire value: append only
    FirstBar   // Core Mode: the crew is inside the first bar, one drink on the house, no clock (NightManager.FirstBar.cs)
}

/// <summary>
/// Sequences the night: Briefing → Run → Home → Score. Networked (in-scene NetworkObject):
///   • the host owns the phase, tonight's city (seed + theme), the clock and the
///     record of who drank where; anyone's UI buttons send requests to the host
///   • every machine generates the same city locally from the synced seed (<see cref="CityGenerator"/>)
///     and reacts to phase changes for its own UI and its own local player
///   • the run ends when every connected player is home, or at sunrise
/// </summary>
public partial class NightManager : NetworkBehaviour
{
    public static NightManager Instance { get; private set; }

    [SerializeField] private GameObject barPhaseUI;   // briefing panel (Start Run button)
    [SerializeField] private GameObject runPhaseUI;
    [SerializeField] private GameObject homePhaseUI;
    [SerializeField] private GameObject scorePhaseUI;
    [Tooltip("Show the scene's old per-phase uGUI panels (CrawlHUD has its own buttons).")]
    [SerializeField] private bool legacyPhaseUI;

    [Tooltip("Fallback spawn points (4) when no city is generated.")]
    [SerializeField] private Transform[] spawnPoints;

    [Header("City")]
    [SerializeField] private bool useGeneratedCity = true;
    [Tooltip("Left empty, one is added to this object at runtime.")]
    [SerializeField] private CityGenerator city;

    [Header("Crawl rules")]
    [Tooltip("Bars in the city, per night (the last value repeats).")]
    [SerializeField] private int[] barsByNight = { 6, 7, 8, 9, 11 };
    [SerializeField, Range(0f, 1f)] private float startSobriety = 0.9f;

    [Header("Money")]
    [Tooltip("Cash each player starts the night with, per night (the last value repeats).")]
    [SerializeField] private int[] cashByNight = { 45, 50, 55, 60, 70 };
    [Tooltip("How close (m) you must be to a bar's door or the meeting bar's counter to buy.")]
    [SerializeField] private float orderRange = 6f;

    [Header("Clock (game time)")]
    [SerializeField] private float startHour = 22f;
    [SerializeField] private float lastCallHour = 2f;
    [SerializeField] private float sunriseHour = 5f;
    [SerializeField, Min(1)] private float crawlSeconds = 720f;
    [SerializeField, Min(1)] private float returnSeconds = 180f;

    public struct NightInfo : INetworkSerializeByMemcpy, IEquatable<NightInfo>
    {
        public int Seed, Theme, Number, Bars;
        public bool Core;   // see CoreMode
        public Twist Twist;   // Core Mode only
        public bool House;    // the crew lives in the house between nights (always so in Core Mode)
        public NightKind Kind;   // Core Mode: what leads tonight, and what's worth three clues (see NightPlan)
        public NightGoal Goal;
        public Loot GoalItem;
        public bool Equals(NightInfo o) => Kind == o.Kind && Goal == o.Goal && GoalItem == o.GoalItem && House == o.House && Seed == o.Seed && Theme == o.Theme && Number == o.Number && Bars == o.Bars && Core == o.Core && Twist == o.Twist;
    }

    public struct DrinkRecord : INetworkSerializeByMemcpy, IEquatable<DrinkRecord>
    {
        public ulong Client;
        public int Bar, Reward;
        public bool Secured;
        public bool Equals(DrinkRecord o) => Client == o.Client && Bar == o.Bar && Reward == o.Reward && Secured == o.Secured;
    }

    private readonly NetworkVariable<NightPhase> _phase = new(NightPhase.Briefing);
    private readonly NetworkVariable<NightInfo> _night = new();
    private readonly NetworkVariable<double> _runStart = new();
    private NetworkList<DrinkRecord> _drinks;
    private NetworkList<ulong> _home;
    private NetworkList<TrafficCarState> _traffic;
    /// <summary>NPC traffic, host-written (TrafficSystem simulates; clients ease toward these states).</summary>
    public NetworkList<TrafficCarState> TrafficCars => _traffic;

    // Server only
    private readonly Dictionary<ulong, int> _spawnSlots = new();
    private NightInfo _generatedFor;

    /// <summary>Someone drank somewhere: (client, bar index). Raised on every machine.</summary>
    public event Action<ulong, int> DrinkHad;
    /// <summary>Someone bought a drink: (client, drink, venue: bar index or <see cref="MeetingVenue"/>). Raised on every machine.</summary>
    public event Action<ulong, DrinkType, int> Purchased;
    /// <summary>The host turned down the local player's order (reason). Local machine only.</summary>
    public event Action<string> PurchaseRejected;

    /// <summary>Venue id of the meeting bar (crawl bars use their index).</summary>
    public const int MeetingVenue = -1;
    public int StartingCash => ByNight(Core ? coreCashByNight : cashByNight, _night.Value.Number, 45);
    static int ByNight(int[] list, int number, int none) => list.Length > 0 ? list[Mathf.Clamp(number - 1, 0, list.Length - 1)] : none;

    public NightPhase CurrentPhase => _phase.Value;
    public NightInfo Night => _night.Value;
    public CityGenerator City => city;
    public CityTheme Theme => city != null && city.HasCity ? city.Theme : null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        _gear = new NetworkList<Gear>();
        _encounters = new NetworkList<StreetStop>();
        _loot = new NetworkList<LootSpot>();
        _glows = new NetworkList<Glow>();
        _skins = new NetworkList<SkinState>();
        _hides = new NetworkList<HideSpot>();
        _drinks = new NetworkList<DrinkRecord>();
        _home = new NetworkList<ulong>();
        _results = new NetworkList<NightResult>();
        _traffic = new NetworkList<TrafficCarState>();
        if (useGeneratedCity && city == null)
        {
            city = GetComponent<CityGenerator>();
            if (city == null) city = gameObject.AddComponent<CityGenerator>();
        }
        if (GetComponent<CrawlHUD>() == null) gameObject.AddComponent<CrawlHUD>();
        if (GetComponent<TrafficSystem>() == null) gameObject.AddComponent<TrafficSystem>();
        if (GetComponent<PedestrianSystem>() == null) gameObject.AddComponent<PedestrianSystem>();
        if (GetComponent<WeatherSystem>() == null) gameObject.AddComponent<WeatherSystem>();
        if (GetComponent<PropSpawner>() == null) gameObject.AddComponent<PropSpawner>();   // grabbable props (host spawns)
        if (GetComponent<LightsOut>() == null) gameObject.AddComponent<LightsOut>();
        if (GetComponent<CityLeads>() == null) gameObject.AddComponent<CityLeads>();
        if (GetComponent<Undertones>() == null) gameObject.AddComponent<Undertones>();
        if (GetComponent<BlackoutLook>() == null) gameObject.AddComponent<BlackoutLook>();
        if (GetComponent<BlackoutHUD>() == null) gameObject.AddComponent<BlackoutHUD>();
        if (GetComponent<ProgressHUD>() == null) gameObject.AddComponent<ProgressHUD>();
        if (GetComponent<CameraRoll>() == null) gameObject.AddComponent<CameraRoll>();
        SetPhaseUI(null); // nothing until a session starts
    }

    public override void OnNetworkSpawn()
    {
        _phase.OnValueChanged += OnPhaseChanged;
        _night.OnValueChanged += OnNightChanged;
        _drinks.OnListChanged += OnDrinksChanged;
        if (IsServer)
        {
            NetworkManager.OnClientDisconnectCallback += ServerOnClientDisconnected;
            NetworkManager.OnClientConnectedCallback += ServerOnClientConnected;
            LoadHouse();   // the cards ask what the crew has
            LoadCase();
            _found.Value = 0;
            _goal.Value = default;
            _tally.Value = default;
            if (useGeneratedCity)
            {
                // The opening venue follows its theme even if the preset order changes.
                int opening = -1;
                for (int i = 0; city && i < city.ThemeCount; i++)
                    if (city.GetTheme(i)?.meetingBarName == "THE DIVE")
                    {
                        opening = i;
                        break;
                    }
                bool back = StartInHouse && _kept.any;   // the same crew, only the session is new
                _night.Value = back ? MakeNight(_kept.number, _kept.theme, keepTheme: true, core: _kept.core) : MakeNight(1, opening, core: false);
                _phase.Value = HasHouse && !Core ? NightPhase.House : NightPhase.Briefing;
            }
            _drinks.Clear();   // left over from an earlier session on this machine
            _home.Clear();
            _results.Clear();
            LoadFridge();
        }
        _book.OnValueChanged += OnBook;
        _tally.OnValueChanged += OnTally;
        GenerateCityIfNeeded();
        ApplyPhase(_phase.Value);
    }

    public override void OnNetworkDespawn()
    {
        for (int i=0; i<boxes.Length; i++) { boxes[i]?.Dispose(); boxes[i] = null; }
        for (int i=0; i<models.Length; i++) { models[i]?.Dispose(); models[i] = null; }
        ClearStops();
        ClearLoot(); ClearGoods();
        ClearHunter();
        ClearSkins();
        ClearBlackout();
        WatchFights(false);
        _book.OnValueChanged -= OnBook;
        _tally.OnValueChanged -= OnTally;
        ClearPhotos();
        _phase.OnValueChanged -= OnPhaseChanged;
        _night.OnValueChanged -= OnNightChanged;
        _drinks.OnListChanged -= OnDrinksChanged;
        if (NetworkManager != null)
        {
            NetworkManager.OnClientDisconnectCallback -= ServerOnClientDisconnected;
            NetworkManager.OnClientConnectedCallback -= ServerOnClientConnected;
        }
        _spawnSlots.Clear();
        _generatedFor = default;
        if (city != null) city.Clear();
        BuildHouse(false);
        SetPhaseUI(null);
    }

    void OnPhaseChanged(NightPhase previous, NightPhase current)
    {
        Debug.Log($"NightManager: {previous} → {current}");
        if (current == NightPhase.Run) Purse.NewNight();
        ApplyPhase(current);
    }

    void OnNightChanged(NightInfo previous, NightInfo current) => GenerateCityIfNeeded();

    void OnDrinksChanged(NetworkListEvent<DrinkRecord> e)
    {
        if (e.Type == NetworkListEvent<DrinkRecord>.EventType.Add) DrinkHad?.Invoke(e.Value.Client, e.Value.Bar);
    }

    // ─────────────────────────── every machine ───────────────────────────

    void GenerateCityIfNeeded()
    {
        if (!useGeneratedCity || city == null) return;
        var n = _night.Value;
        if (n.Seed == 0 || n.Equals(_generatedFor)) return;
        _generatedFor = n;
        ClearStops();
        ClearLoot(); ClearGoods();
        ClearHunter();
        ClearSkins();
        ClearBlackout();
        if (IsServer) { _encounters.Clear(); ResetChaos(); _found.Value = 0; }
        BuildHouse(n.Core || n.House);
        city.Generate(n.Seed, n.Theme, n.Bars);
        if (IsServer)
        {
            ResetGear();
            ServerTeleportAllToSpawns(); // everyone to tonight's taxi drop-off
            foreach (var player in ServerPlayers()) ServerStartNightFor(player);
        }
    }

    void ApplyPhase(NightPhase phase)
    {
        SetPhaseUI(phase); // the cursor is managed by CrawlHUD (locked while walking, free for menus)
        ApplyToLocalPlayer(phase);
    }

    void ApplyToLocalPlayer(NightPhase phase)
    {
        var local = NetworkPlayer.Local;
        if (local == null) return;
        // The crew walks around during the briefing too (into the meeting bar, buying a round).
        local.Controller.enabled = Walking(phase);
    }

    /// <summary>Called by the local player when it spawns (it may arrive after the phase did).</summary>
    public void OnLocalPlayerSpawned(NetworkPlayer player)
    {
        if (IsSpawned) ApplyToLocalPlayer(_phase.Value);
        else player.Controller.enabled = false;
    }

    void SetPhaseUI(NightPhase? phase)
    {
        // CrawlHUD draws its own phase buttons; the scene's plain uGUI panels stay hidden unless asked for.
        if (!legacyPhaseUI) phase = null;
        if (barPhaseUI != null) barPhaseUI.SetActive(phase == NightPhase.Briefing);
        if (runPhaseUI != null) runPhaseUI.SetActive(phase == NightPhase.Run);
        if (homePhaseUI != null) homePhaseUI.SetActive(phase == NightPhase.Home);
        if (scorePhaseUI != null) scorePhaseUI.SetActive(phase == NightPhase.Score);
    }

    // ─────────────────────────── queries (every machine) ───────────────────────────

    float RunSeconds => !IsSpawned || _phase.Value is NightPhase.Briefing or NightPhase.House or NightPhase.FirstBar ? 0f :
        Mathf.Max(0f, (float)(NetworkManager.ServerTime.Time - _runStart.Value));

    public float ClockMinutes => ClockAt(RunSeconds);
    public float RunProgress => Mathf.Clamp01(RunSeconds / (CrawlSeconds + ReturnSeconds));
    public float LastCallMark => CrawlSeconds / (CrawlSeconds + ReturnSeconds);

    // Keep the displayed closing times while giving the crew most of the night to explore.
    float ClockAt(float seconds)
    {
        if (seconds < CrawlSeconds)
            return Mathf.Lerp(0f, LastCallMinutes, seconds / CrawlSeconds);
        return Mathf.Lerp(LastCallMinutes, SunriseMinutes, (seconds - CrawlSeconds) / ReturnSeconds);
    }

    float MinutesUntil(float hour) => Mathf.Repeat(hour - startHour, 24f) * 60f;
    public float LastCallMinutes => MinutesUntil(lastCallHour);
    public float SunriseMinutes => MinutesUntil(sunriseHour);
    public bool BarsOpen => _phase.Value == NightPhase.Run && ClockMinutes < LastCallMinutes;

    /// <summary>When a night starts, in minutes since midnight.</summary>
    public float StartMinutes => startHour * 60f;

    /// <summary>"HH:MM" for a number of game minutes since the start of the night.</summary>
    public string FormatClock(float minutes)
    {
        int total = Mathf.FloorToInt(startHour * 60f + minutes) % (24 * 60);
        return $"{total / 60:00}:{total % 60:00}";
    }

    public int DistinctBarsVisited
    {
        get
        {
            var seen = new HashSet<int>();
            foreach (var d in _drinks) seen.Add(d.Bar);
            return seen.Count;
        }
    }

    public bool BarVisited(int bar)
    {
        foreach (var d in _drinks) if (d.Bar == bar) return true;
        return false;
    }

    public bool HasDrunkAt(int bar, ulong client)
    {
        foreach (var d in _drinks) if (d.Bar == bar && d.Client == client) return true;
        return false;
    }

    public int DrinksFor(ulong client)
    {
        int n = 0;
        foreach (var d in _drinks) if (d.Client == client) n++;
        return n;
    }

    public bool IsHome(ulong client) => _home.Contains(client);
    public int PlayersHome => _home.Count;
    // Base payout grows with personal stops.
    internal const int FirstReward = 50, StopIncrease = 25, MixerReward = 25;
    public int NextReward(ulong client, Mixer additive, int venue = MeetingVenue) => (LastOrders ? 2 : 1) * PlainReward(client, additive, venue);
    int PlainReward(ulong client, Mixer additive, int venue) => NightPlan.Paid(FirstReward + DrinksFor(client) * StopIncrease + (additive == Mixer.Plain ? 0 : MixerReward)
        + (venue >= 0 && Concept(venue).Night == HouseNight.BigTipper ? 50 : 0) + (Core && Night.Twist == Twist.PowerCut ? Twists.CashExtra : 0), NightPay);
    public int Earnings(ulong? client = null, bool securedOnly = false)
    {
        int sum = 0;
        foreach (var d in _drinks)
            if ((!client.HasValue || client.Value == d.Client) && (!securedOnly || d.Secured)) sum += d.Reward;
        return sum;
    }

    public bool CanDrinkAt(int bar, ulong client) => BarsOpen && !IsHome(client) && !HasDrunkAt(bar, client);

    /// <summary>The meeting bar serves during the briefing and the run, until last call.</summary>
    public bool MeetingBarOpen => _phase.Value is NightPhase.Briefing or NightPhase.FirstBar || BarsOpen;

    /// <summary>Is a venue serving right now? (Crawl bars: open, you're not home. Rules per drink are checked on purchase.)</summary>
    public bool VenueOpen(int venue, ulong client) => !IsHome(client) && (venue == MeetingVenue ? MeetingBarOpen : BarsOpen);

    /// <summary>Why the local player can't buy this here (null = they can). Mirrors the host's checks.</summary>
    public string WhyNot(DrinkType drink, int venue, NetworkPlayer player, Mixer additive = Mixer.Plain)
    {
        if (player == null) return "No player";
        if (Array.IndexOf(Drinks.MenuFor(_night.Value.Seed, venue), drink) < 0) return "Not served here";
        var info = Drinks.Get(drink);
        if (!VenueOpen(venue, player.OwnerClientId)) return venue == MeetingVenue || BarsOpen ? "Closed" : "Closed: last call has been";
        if (!Core && venue != MeetingVenue && info.Alcoholic && HasDrunkAt(venue, player.OwnerClientId)) return "One per bar. Next bar!";
        if (Core && venue == MeetingVenue && info.Alcoholic && player.Pregames >= PregamesAllowed) return PregamesAllowed > 1 ? "That's your lot. The bars out there pay" : "That was your one. The bars out there pay";
        if (additive != Mixer.Plain && (Core || !info.Alcoholic || venue == MeetingVenue || (byte)additive > (byte)Mixer.Jellybeans))
            return "Mixer unavailable";
        if (player.Cash < Price(drink, venue, player.OwnerClientId, additive)) return "Not enough cash";
        return null;
    }

    // ─────────────────────────── UI buttons (any player) ───────────────────────────

    public void StartRun() => Request(NightPhase.Run);
    public void CompleteRun() => Request(NightPhase.Home);
    public void CompleteHome() => Request(NightPhase.Score);
    public void StartNextNight() => Request(HasHouse && !Core ? NightPhase.House : NightPhase.Briefing);
    /// <summary>Out of the front door, all together: into tonight's first bar (Core Mode), or to the pavement outside it.</summary>
    public void LeaveHouse() => Request(Core ? NightPhase.FirstBar : NightPhase.Briefing);

    void Request(NightPhase phase)
    {
        if (!IsSpawned) return;
        RequestPhaseRpc(phase);
    }

    [Rpc(SendTo.Server)]
    void RequestPhaseRpc(NightPhase phase, RpcParams args = default)
    {
        // A repeated start must never erase the ledger. Only the host can abandon a run.
        if (args.Receive.SenderClientId != NetworkManager.ServerClientId) return;
        // Out of the house into the first bar. The run starts when somebody opens its door; straight into it is for tests.
        if ((_phase.Value, phase) is (NightPhase.Briefing, NightPhase.FirstBar) && !Core) return;
        if ((_phase.Value, phase) is (NightPhase.Briefing, NightPhase.Run) or (NightPhase.Briefing, NightPhase.FirstBar) or
            (NightPhase.Run, NightPhase.Home) or (NightPhase.Home, NightPhase.Score) or
            (NightPhase.Score, NightPhase.Briefing) or (NightPhase.Score, NightPhase.House) or
            (NightPhase.House, NightPhase.Briefing)) ServerSetPhase(phase);
    }

    public static int Price(Drinks.Info info, Mixer additive) => info.Price + (additive == Mixer.Plain ? 0 : 2);

    public void RequestBuy(DrinkType drink, int venue, Mixer additive = Mixer.Plain)
    {
        if (IsSpawned) BuyRpc(drink, venue, additive);
    }

    [Rpc(SendTo.Server)]
    void BuyRpc(DrinkType drink, int venue, Mixer additive, RpcParams rpcParams = default) => ServerBuy(rpcParams.Receive.SenderClientId, drink, venue, additive);

    [Rpc(SendTo.Everyone)]
    void PurchasedRpc(ulong client, DrinkType drink, int venue) => Purchased?.Invoke(client, drink, venue);

    [Rpc(SendTo.SpecifiedInParams)]
    void PurchaseRejectedRpc(FixedString64Bytes reason, RpcParams rpcParams) => PurchaseRejected?.Invoke(reason.ToString());

    /// <summary>Host only, during the briefing: a different city (theme) or just a new layout.</summary>
    public void RerollCity(bool newTheme)
    {
        if (IsSpawned) RerollCityRpc(newTheme);
    }

    [Rpc(SendTo.Server)]
    void RerollCityRpc(bool newTheme, RpcParams args = default)
    {
        if (args.Receive.SenderClientId != NetworkManager.ServerClientId) return;
        if (_phase.Value != NightPhase.Briefing || !useGeneratedCity) return;
        var n = _night.Value;
        int theme = newTheme ? NextTheme(n.Theme) : n.Theme;
        _night.Value = MakeNight(n.Number, theme, keepTheme: !newTheme);
    }

    // ─────────────────────────── server ───────────────────────────

    void Update()
    {
        if (IsSpawned && IsServer) { TickCrew(); TickChaos(); TickMorning(); TickFirstBar(); }
        if (IsSpawned) { TickEncounters(); TickDares(); TickLoot(); TickGoods(); TickHunter(); TickBlackout(); TickSkins(); TickPhotos(); TickProgress(); }
        if (!IsServer || _phase.Value != NightPhase.Run) return;
        if (ClockMinutes >= SunriseMinutes)
        {
            Debug.Log("NightManager: the sun is up. The night is over.");
            ServerSetPhase(NightPhase.Home);
        }
    }

    NightInfo MakeNight(int number, int theme, bool keepTheme = false, bool? core = null)
    {
        bool simple = core ?? Core;
        int themeCount = city != null ? city.ThemeCount : 1;
        if (!keepTheme && theme < 0) theme = UnityEngine.Random.Range(0, themeCount);
        int bars = simple ? coreBars : Mathf.Min(ByNight(barsByNight, number, 6), 12);
        int seed;
        if (simple) seed = DealSeed(theme, bars, true);
        else do seed = UnityEngine.Random.Range(1, int.MaxValue); while (seed == _night.Value.Seed);
        var night = new NightInfo { Seed = seed, Theme = theme, Number = number, Bars = bars, Core = simple, House = StartInHouse };
        return simple || night.House ? DealCities(night) : night;
    }

    int NextTheme(int current)
    {
        int count = city != null ? city.ThemeCount : 1;
        return count <= 1 ? current : (current + 1 + UnityEngine.Random.Range(0, count - 1)) % count;
    }

    public void ServerSetPhase(NightPhase phase)
    {
        if (!IsServer) return;
        var previous = _phase.Value;
        TickCrew();   // somebody may have left this very frame
        if (phase is NightPhase.Briefing or NightPhase.House && previous == NightPhase.Score && useGeneratedCity)
        {
            // Next night: a new city.
            var n = _night.Value;
            _night.Value = MakeNight(n.Number + 1, NextTheme(n.Theme));
            _drinks.Clear();
            _home.Clear();
        }
        if (phase is NightPhase.Briefing or NightPhase.Run or NightPhase.House) ResetChaos();
        if (phase == NightPhase.Run)
        {
            // No teleport and no sobriety reset: the crew starts from the meeting bar with whatever
            // they drank there (sobriety and cash are set when the night begins, see ServerStartNightFor).
            _drinks.Clear();
            _home.Clear();
            ServerNewRoll();
            foreach (var player in ServerPlayers()) { IssueGear(player); player.ServerSetOut(); if (player.Wears(Ware.FannyPack)) player.Cash += WareTable.FannyCash; }
            _runStart.Value = NetworkManager.ServerTime.Time;
        }
        if (phase == NightPhase.Run) ServerStartGoal();
        _phase.Value = phase;
        if (Core && phase == NightPhase.Run) ServerDealDares();
        if (!HasHouse) return;
        // The house is somewhere else: out through its door is the taxi, and at sunrise everybody ends up back in it.
        if (phase == NightPhase.FirstBar || phase == (Core ? NightPhase.Run : NightPhase.Briefing) && previous != NightPhase.FirstBar) ServerTeleportAllToSpawns();
        else if (phase == NightPhase.Home) { ServerEndNightAtHouse(); ServerSettleNight(); ServerWriteResults(); }
    }

    IEnumerable<NetworkPlayer> ServerPlayers()
    {
        foreach (ulong id in NetworkManager.ConnectedClientsIds)
        {
            var po = NetworkManager.ConnectedClients[id].PlayerObject;
            var player = po != null ? po.GetComponent<NetworkPlayer>() : null;
            if (player != null) yield return player;
        }
    }

    void ServerTeleportAllToSpawns()
    {
        foreach (var player in ServerPlayers())
        {
            // Changing the city from the house: nobody has to move.
            if (InHouse && House.Contains(player.transform.position)) continue;
            if (AtHouse) { ServerPutInHouse(player); continue; }
            Transform sp = ServerClaimSpawnPoint(player.OwnerClientId);
            if (sp != null) player.TeleportRpc(sp.position, sp.rotation, city && city.HasCity ? city.Seed : 0);
        }
    }

    /// <summary>The spawn point for a client, claiming the lowest free slot the first time.</summary>
    public Transform ServerClaimSpawnPoint(ulong clientId)
    {
        int slot = SlotOf(clientId);
        if (AtHouse) return clientId == NetworkManager.ServerClientId ? House.Spawn(slot) : House.Arrival(slot);
        if (_phase.Value == NightPhase.FirstBar && FirstBarStand(slot) is { } stand) return stand;
        if (city != null && city.HasCity && city.SpawnPoints.Count > 0)
            return city.SpawnPoints[slot % city.SpawnPoints.Count];
        if (spawnPoints == null || spawnPoints.Length == 0) return null;
        return spawnPoints[slot % spawnPoints.Length];
    }

    int SlotOf(ulong clientId)
    {
        if (!_spawnSlots.TryGetValue(clientId, out int slot))
        {
            slot = 0;
            while (_spawnSlots.ContainsValue(slot)) slot++;
            _spawnSlots[clientId] = slot;
        }
        return slot;
    }

    void ServerOnClientConnected(ulong clientId)
    {
        // Connection approval may have placed the player before tonight's city existed.
        if (!NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) || client.PlayerObject == null) return;
        var player = client.PlayerObject.GetComponent<NetworkPlayer>();
        Transform sp = ServerClaimSpawnPoint(clientId);
        // The owner can start simulating before the city is ready, including
        // mid-fight joins. Snap that player once their copy has the same seed.
        if (player != null && sp != null) player.TeleportRpc(sp.position, sp.rotation, city && city.HasCity ? city.Seed : 0);
        if (Core) ServerSendAlbum(clientId);
        if (player != null) ServerStartNightFor(player); // late joiners mid-run get a fresh wallet too
    }

    /// <summary>Start of a night for one player: sober-ish and a full wallet.</summary>
    void ServerStartNightFor(NetworkPlayer player)
    {
        player.SetSobrietyRpc(startSobriety);
        player.ServerResetHealth();
        player.ServerSetMix(player.ServerWake());   // last night's house powers, if you got home sloshed enough
        player.ServerClearGoods();
        player.ServerClearBarTools();
        player.Pregamed = false;
        // Core Mode: a night's money is the night's. What lasts is bottle caps.
        player.Cash = StartingCash + (Core ? _house.Value.Has(Trophy.Jukebox) ? JukeboxCash : 0 : player.WalletBonus);
        player.ServerNewPerkNight();
        ServerDeal(player);
    }

    void ServerOnClientDisconnected(ulong clientId)
    {
        DropGear(clientId);
        ServerForgetPhotos(clientId);
        _spawnSlots.Remove(clientId);
        _home.Remove(clientId);
        for (int i = _drinks.Count - 1; i >= 0; i--)
            if (_drinks[i].Client == clientId && !_drinks[i].Secured) _drinks.RemoveAt(i);
        ServerCheckRunComplete();
    }

    /// <summary>Host: validate and apply a purchase (open, in range, rules, cash), then tell everyone.</summary>
    void ServerBuy(ulong clientId, DrinkType drink, int venue, Mixer additive)
    {
        if (!IsServer || city == null || !city.HasCity) return;
        var po = NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) ? client.PlayerObject : null;
        var player = po != null ? po.GetComponent<NetworkPlayer>() : null;
        if (player == null || !Enum.IsDefined(typeof(DrinkType), drink)) return;

        Transform at = OrderPoint(venue);
        string why = at == null ? "No bar there"
                   : (player.transform.position - at.position).magnitude > orderRange ? "Too far from the bar"
                   : WhyNot(drink, venue, player, additive);
        if (why != null)
        {
            PurchaseRejectedRpc(why, RpcTarget.Single(clientId, RpcTargetUse.Temp));
            return;
        }

        var info = Drinks.Get(drink);
        bool stop = venue != MeetingVenue && info.Alcoholic && !HasDrunkAt(venue, clientId);   // another round here (Core Mode) only gets you drunker
        player.Cash += (stop ? BarConcept.Tip : 0) - Price(drink, venue, clientId, additive);
        var mix = player.Mix.Pour(info,additive);
        if (stop && Concept(venue).Night == HouseNight.Doubles) mix = mix.Pour(info,additive);
        player.ServerSetMix(mix);
        player.DrinkRpc(drink, additive);
        if (!info.Alcoholic) player.ServerHeal(30f);
        else if (Core && venue == MeetingVenue) player.Pregames++;
        if (stop)
        {
            _drinks.Add(new DrinkRecord { Client = clientId, Bar = venue, Reward = NextReward(clientId,additive,venue) });
            Debug.Log($"NightManager: {player.DisplayName} drank at {city.Bars[venue].BarName} (crew earned ${Earnings()}).");
        }
        if (info.Alcoholic) ReportTrouble(clientId,2);
        if (stop) Dared(clientId, Dare.Bars);
        if (venue >= 0 && drink == Concept(venue).Special) Dared(clientId, Dare.Special, venue);
        PurchasedRpc(clientId, drink, venue);
    }

    /// <summary>A player's body entered the HomeZone (server-side trigger).</summary>
    public void ServerPlayerReachedHome(ulong clientId)
    {
        if (!IsServer || _phase.Value != NightPhase.Run) return;
        if (!_home.Contains(clientId))
        {
            if (ClockMinutes >= SunriseMinutes || !NetworkManager.ConnectedClients.TryGetValue(clientId,out var client) ||
                !client.PlayerObject || !client.PlayerObject.TryGetComponent<NetworkPlayer>(out var player)) return;
            _home.Add(clientId);
            SecureGear(player);
            // The drunker you walk in, the more the same haul is worth.
            // Dragged in unconscious still counts, but only for the plain amount: the bonus is for walking in.
            // In Core Mode your friends are the loot: a body is worth what it had in it.
            bool hauled = player.KnockedOut;
            int tier = hauled && !Core ? 0 : Sloshed.Tier(player.Controller.Drunkness.Drunk);
            player.ServerHome(tier, hauled);
            int payout = 0;
            for (int i = 0; i < _drinks.Count; i++)
            {
                var record = _drinks[i];
                if (record.Client != clientId || record.Secured) continue;
                record.Secured = true;
                record.Reward = Sloshed.Pay(record.Reward, tier);
                payout += record.Reward;
                _drinks[i] = record;
            }
            if (payout > 0) player.ServerBank(payout);
            player.ServerCaps(payout / Purse.DollarsPerCap, CapsFor.Haul);   // savings, in both modes
            if (Core) { ServerDaresHome(player, tier, hauled); ServerGoalHome(player); }
            // The door takes you straight into the house: whoever you have by the ankle comes in with you.
            if (House != null && player.DragVictim is NetworkPlayer friend && friend != null) ServerPlayerReachedHome(friend.OwnerClientId);
            ServerBringIn(player, payout);
            Debug.Log($"NightManager: player {clientId} made it home ({_home.Count}/{NetworkManager.ConnectedClientsIds.Count}).");
        }
        ServerCheckRunComplete();
    }

    void ServerCheckRunComplete()
    {
        if (!IsServer || _phase.Value != NightPhase.Run) return;
        int total = NetworkManager.ConnectedClientsIds.Count;
        if (total > 0 && _home.Count >= total) ServerSetPhase(NightPhase.Home);
    }
}
