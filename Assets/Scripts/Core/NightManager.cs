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
    Score
}

/// <summary>
/// Sequences the night: Briefing → Run → Home → Score. Networked (in-scene NetworkObject):
///   • the host owns the phase, tonight's city (seed + theme), the bar quota, the clock and the
///     record of who drank where; anyone's UI buttons send requests to the host
///   • every machine generates the same city locally from the synced seed (<see cref="CityGenerator"/>)
///     and reacts to phase changes for its own UI and its own local player
///   • the run ends when every connected player is home, or at sunrise
/// </summary>
public class NightManager : NetworkBehaviour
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
    [Tooltip("Bars the crew must hit, per night (the last value repeats).")]
    [SerializeField] private int[] quotaByNight = { 3, 4, 5, 6, 8 };
    [Tooltip("Bars in the city on top of the quota.")]
    [SerializeField] private int extraBars = 3;
    [SerializeField, Range(0f, 1f)] private float startSobriety = 0.9f;

    [Header("Money")]
    [Tooltip("Cash each player starts the night with: base + perQuotaBar × tonight's quota.")]
    [SerializeField] private int startingCashBase = 30;
    [SerializeField] private int startingCashPerQuotaBar = 5;
    [Tooltip("How close (m) you must be to a bar's door or the meeting bar's counter to buy.")]
    [SerializeField] private float orderRange = 6f;

    [Header("Clock (game time)")]
    [SerializeField] private float startHour = 22f;
    [SerializeField] private float lastCallHour = 2f;
    [SerializeField] private float sunriseHour = 5f;
    [Tooltip("Game minutes per real second. 0.6 = last call after ~6.7 min, sunrise after ~11.7 min.")]
    [SerializeField] private float gameMinutesPerSecond = 0.6f;

    public struct NightInfo : INetworkSerializeByMemcpy, IEquatable<NightInfo>
    {
        public int Seed, Theme, Number, Quota, Bars;
        public bool Equals(NightInfo o) => Seed == o.Seed && Theme == o.Theme && Number == o.Number && Quota == o.Quota && Bars == o.Bars;
    }

    public struct DrinkRecord : INetworkSerializeByMemcpy, IEquatable<DrinkRecord>
    {
        public ulong Client;
        public int Bar;
        public bool Equals(DrinkRecord o) => Client == o.Client && Bar == o.Bar;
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
    public int StartingCash => startingCashBase + startingCashPerQuotaBar * Mathf.Max(0, _night.Value.Quota);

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
        _drinks = new NetworkList<DrinkRecord>();
        _home = new NetworkList<ulong>();
        _traffic = new NetworkList<TrafficCarState>();
        if (useGeneratedCity && city == null)
        {
            city = GetComponent<CityGenerator>();
            if (city == null) city = gameObject.AddComponent<CityGenerator>();
        }
        if (GetComponent<CrawlHUD>() == null) gameObject.AddComponent<CrawlHUD>();
        if (GetComponent<TrafficSystem>() == null) gameObject.AddComponent<TrafficSystem>();
        if (GetComponent<PedestrianSystem>() == null) gameObject.AddComponent<PedestrianSystem>();
        if (GetComponent<PropSpawner>() == null) gameObject.AddComponent<PropSpawner>();   // grabbable props (host spawns)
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
                _night.Value = MakeNight(1, opening);
            }
        }
        GenerateCityIfNeeded();
        ApplyPhase(_phase.Value);
    }

    public override void OnNetworkDespawn()
    {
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
        SetPhaseUI(null);
    }

    void OnPhaseChanged(NightPhase previous, NightPhase current)
    {
        Debug.Log($"NightManager: {previous} → {current}");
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
        city.Generate(n.Seed, n.Theme, n.Bars);
        if (IsServer)
        {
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
        local.Controller.enabled = phase == NightPhase.Briefing || phase == NightPhase.Run;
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

    /// <summary>Game minutes since the run started (0 outside the run).</summary>
    public float ClockMinutes
    {
        get
        {
            if (!IsSpawned || _phase.Value == NightPhase.Briefing) return 0f;
            return Mathf.Max(0f, (float)(NetworkManager.ServerTime.Time - _runStart.Value) * gameMinutesPerSecond);
        }
    }

    float MinutesUntil(float hour) => Mathf.Repeat(hour - startHour, 24f) * 60f;
    public float LastCallMinutes => MinutesUntil(lastCallHour);
    public float SunriseMinutes => MinutesUntil(sunriseHour);
    public bool BarsOpen => _phase.Value == NightPhase.Run && ClockMinutes < LastCallMinutes;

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
    public bool QuotaMet => DistinctBarsVisited >= _night.Value.Quota;

    public bool CanDrinkAt(int bar, ulong client) => BarsOpen && !IsHome(client) && !HasDrunkAt(bar, client);

    /// <summary>The meeting bar serves during the briefing and the run, until last call.</summary>
    public bool MeetingBarOpen => _phase.Value == NightPhase.Briefing || BarsOpen;

    /// <summary>Is a venue serving right now? (Crawl bars: open, you're not home. Rules per drink are checked on purchase.)</summary>
    public bool VenueOpen(int venue, ulong client) => venue == MeetingVenue ? MeetingBarOpen : BarsOpen && !IsHome(client);

    /// <summary>Why the local player can't buy this here (null = they can). Mirrors the host's checks.</summary>
    public string WhyNot(DrinkType drink, int venue, NetworkPlayer player)
    {
        if (player == null) return "No player";
        var info = Drinks.Get(drink);
        if (!VenueOpen(venue, player.OwnerClientId)) return venue == MeetingVenue || BarsOpen ? "Closed" : "Closed: last call has been";
        if (venue != MeetingVenue && info.Alcoholic && HasDrunkAt(venue, player.OwnerClientId)) return "One per bar. Next bar!";
        if (player.Cash < info.Price) return "Not enough cash";
        return null;
    }

    // ─────────────────────────── UI buttons (any player) ───────────────────────────

    public void StartRun() => Request(NightPhase.Run);
    public void CompleteRun() => Request(NightPhase.Home);
    public void CompleteHome() => Request(NightPhase.Score);
    public void StartNextNight() => Request(NightPhase.Briefing);

    void Request(NightPhase phase)
    {
        if (!IsSpawned) return;
        RequestPhaseRpc(phase);
    }

    [Rpc(SendTo.Server)]
    void RequestPhaseRpc(NightPhase phase) => ServerSetPhase(phase);

    /// <summary>The local player orders a drink at a venue (crawl bar index or <see cref="MeetingVenue"/>).</summary>
    public void RequestBuy(DrinkType drink, int venue)
    {
        if (IsSpawned) BuyRpc(drink, venue);
    }

    [Rpc(SendTo.Server)]
    void BuyRpc(DrinkType drink, int venue, RpcParams rpcParams = default) => ServerBuy(rpcParams.Receive.SenderClientId, drink, venue);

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
    void RerollCityRpc(bool newTheme)
    {
        if (_phase.Value != NightPhase.Briefing || !useGeneratedCity) return;
        var n = _night.Value;
        int theme = newTheme ? NextTheme(n.Theme) : n.Theme;
        _night.Value = MakeNight(n.Number, theme, keepTheme: !newTheme);
    }

    // ─────────────────────────── server ───────────────────────────

    void Update()
    {
        if (!IsServer || _phase.Value != NightPhase.Run) return;
        if (ClockMinutes >= SunriseMinutes)
        {
            Debug.Log("NightManager: the sun is up. The night is over.");
            ServerSetPhase(NightPhase.Home);
        }
    }

    NightInfo MakeNight(int number, int theme, bool keepTheme = false)
    {
        int quota = quotaByNight.Length > 0 ? quotaByNight[Mathf.Clamp(number - 1, 0, quotaByNight.Length - 1)] : 3;
        int themeCount = city != null ? city.ThemeCount : 1;
        if (!keepTheme && theme < 0) theme = UnityEngine.Random.Range(0, themeCount);
        int seed;
        do seed = UnityEngine.Random.Range(1, int.MaxValue); while (seed == _night.Value.Seed);
        return new NightInfo { Seed = seed, Theme = theme, Number = number, Quota = quota, Bars = Mathf.Min(quota + extraBars, 12) };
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
        if (phase == NightPhase.Briefing && previous == NightPhase.Score && useGeneratedCity)
        {
            // Next night: a new city, a bigger quota.
            var n = _night.Value;
            _night.Value = MakeNight(n.Number + 1, NextTheme(n.Theme));
            _drinks.Clear();
            _home.Clear();
        }
        if (phase == NightPhase.Run)
        {
            // No teleport and no sobriety reset: the crew starts from the meeting bar with whatever
            // they drank there (sobriety and cash are set when the night begins, see ServerStartNightFor).
            _drinks.Clear();
            _home.Clear();
            _runStart.Value = NetworkManager.ServerTime.Time;
        }
        _phase.Value = phase;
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
            Transform sp = ServerClaimSpawnPoint(player.OwnerClientId);
            if (sp != null) player.TeleportRpc(sp.position, sp.rotation);
        }
    }

    /// <summary>The spawn point for a client, claiming the lowest free slot the first time.</summary>
    public Transform ServerClaimSpawnPoint(ulong clientId)
    {
        if (!_spawnSlots.TryGetValue(clientId, out int slot))
        {
            slot = 0;
            while (_spawnSlots.ContainsValue(slot)) slot++;
            _spawnSlots[clientId] = slot;
        }
        if (city != null && city.HasCity && city.SpawnPoints.Count > 0)
            return city.SpawnPoints[slot % city.SpawnPoints.Count];
        if (spawnPoints == null || spawnPoints.Length == 0) return null;
        return spawnPoints[slot % spawnPoints.Length];
    }

    void ServerOnClientConnected(ulong clientId)
    {
        // Connection approval may have placed the player before tonight's city existed.
        if (!NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) || client.PlayerObject == null) return;
        var player = client.PlayerObject.GetComponent<NetworkPlayer>();
        Transform sp = ServerClaimSpawnPoint(clientId);
        if (player != null && sp != null && _phase.Value != NightPhase.Run) player.TeleportRpc(sp.position, sp.rotation);
        if (player != null) ServerStartNightFor(player); // late joiners mid-run get a fresh wallet too
    }

    /// <summary>Start of a night for one player: sober-ish and a full wallet.</summary>
    void ServerStartNightFor(NetworkPlayer player)
    {
        player.SetSobrietyRpc(startSobriety);
        player.Cash = StartingCash;
    }

    void ServerOnClientDisconnected(ulong clientId)
    {
        _spawnSlots.Remove(clientId);
        _home.Remove(clientId);
        ServerCheckRunComplete();
    }

    /// <summary>Host: validate and apply a purchase (open, in range, rules, cash), then tell everyone.</summary>
    void ServerBuy(ulong clientId, DrinkType drink, int venue)
    {
        if (!IsServer || city == null || !city.HasCity) return;
        var po = NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) ? client.PlayerObject : null;
        var player = po != null ? po.GetComponent<NetworkPlayer>() : null;
        if (player == null || !Enum.IsDefined(typeof(DrinkType), drink)) return;

        Transform at = venue == MeetingVenue ? city.MeetingOrderPoint
                     : venue >= 0 && venue < city.Bars.Count ? city.Bars[venue].transform : null;
        string why = at == null ? "No bar there"
                   : (player.transform.position - at.position).magnitude > orderRange ? "Too far from the bar"
                   : WhyNot(drink, venue, player);
        if (why != null)
        {
            PurchaseRejectedRpc(why, RpcTarget.Single(clientId, RpcTargetUse.Temp));
            return;
        }

        var info = Drinks.Get(drink);
        player.Cash -= info.Price;
        player.DrinkRpc(info.Strength);
        if (venue != MeetingVenue && info.Alcoholic)
        {
            _drinks.Add(new DrinkRecord { Client = clientId, Bar = venue });
            Debug.Log($"NightManager: {player.DisplayName} drank at {city.Bars[venue].BarName} ({DistinctBarsVisited}/{_night.Value.Quota} bars).");
        }
        PurchasedRpc(clientId, drink, venue);
    }

    /// <summary>A player's body entered the HomeZone (server-side trigger).</summary>
    public void ServerPlayerReachedHome(ulong clientId)
    {
        if (!IsServer || _phase.Value != NightPhase.Run) return;
        if (!_home.Contains(clientId))
        {
            _home.Add(clientId);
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
