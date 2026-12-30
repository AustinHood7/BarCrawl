using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Danger, tonight's goal and the city case (Core Mode). The host owns all of it: <see cref="_case"/> is what the house keeps
/// (saved on the host's machine under "case.host"), <see cref="_goal"/> how tonight's goal is going, <see cref="_tally"/> what
/// the last night was worth. Late joiners read the three as they are. The host picks the danger at the plate beside the cards;
/// during a run it is fixed. A night is settled once, when it ends: everybody home or the sun up. A run the host breaks off,
/// or quits, was never settled and is worth nothing, and neither is one where nobody had a drink.
/// <para>Guests take the clues home too: whoever saw the night end adds the same clues to their own save. Their own case
/// pays when they next finish a night in their own house. Danger levels stay with the house they were opened in.</para>
/// </summary>
public partial class NightManager
{
    public struct CaseState : INetworkSerializeByMemcpy, IEquatable<CaseState>
    {
        public uint Clues;          // four bits per city (theme index)
        public byte Paid;           // one bit per city: the full case has paid
        public byte Danger, Open;   // tonight's level, and the highest one that can be picked
        public uint Hidden;         // how often people hid in each kind of place, four bits per HideKind
        public bool Equals(CaseState o) => Clues == o.Clues && Paid == o.Paid && Danger == o.Danger && Open == o.Open && Hidden == o.Hidden;
        public readonly int Of(int city) => city is < 0 or > 7 ? 0 : (int)(Clues >> (city * 4) & 15u);
        public readonly bool HasPaid(int city) => city is >= 0 and < 8 && (Paid & (1 << city)) != 0;
        public void Set(int city, int clues) { if (city is >= 0 and < 8) Clues = Clues & ~(15u << (city * 4)) | (uint)Mathf.Clamp(clues, 0, NightPlan.CaseSize) << (city * 4); }
        public readonly int HidIn(HideKind k) => (int)(Hidden >> ((int)k * 4) & 15u);
    }

    public struct GoalState : INetworkSerializeByMemcpy, IEquatable<GoalState>
    {
        public int Seed;
        public short Count, Need;
        public bool Done;
        public bool Equals(GoalState o) => Seed == o.Seed && Count == o.Count && Need == o.Need && Done == o.Done;
    }

    /// <summary>What a night was worth, for the results card.</summary>
    public struct Tally : INetworkSerializeByMemcpy, IEquatable<Tally>
    {
        public int Id;              // 0 = no night yet
        public sbyte City;
        public byte Goal, Home, Night;   // clues for each
        public byte Before, After;       // the case
        public byte Danger, Opened;      // Opened: the level this night opened (0 = none)
        public bool Counted, GoalDone, PaidCase, SomebodyHome;
        public bool Equals(Tally o) => Id == o.Id && City == o.City && Goal == o.Goal && Home == o.Home && Night == o.Night && Before == o.Before && After == o.After &&
            Danger == o.Danger && Opened == o.Opened && Counted == o.Counted && GoalDone == o.GoalDone && PaidCase == o.PaidCase && SomebodyHome == o.SomebodyHome;
    }

    readonly NetworkVariable<CaseState> _case = new(new CaseState { Danger = 1, Open = 1 });
    readonly NetworkVariable<GoalState> _goal = new();
    readonly NetworkVariable<Tally> _tally = new();

    public CaseState CaseNow => _case.Value;
    public Tally LastTally => _tally.Value;
    public GoalState GoalNow => _goal.Value;
    /// <summary>Tonight's level (1 outside Core Mode).</summary>
    public int Danger => Core ? Mathf.Clamp(_case.Value.Danger, 1, NightPlan.MaxDanger) : 1;
    public NightKind Kind => Core ? _night.Value.Kind : NightKind.None;
    public NightPlan.Rules RulesNow => NightPlan.For(Kind, Danger);
    public float NightPay => NightPlan.Pay(Kind, Danger);
    public int CluesHere => _case.Value.Of(_night.Value.Theme);

    // ── words (every machine) ──

    /// <summary>What there is to do for three clues, for a card or for tonight.</summary>
    public string GoalText(NightGoal goal, Loot item, int theme, NightKind kind) => goal switch
    {
        NightGoal.Trophy => $"Steal the {TrophyName(TrophyOf(city.GetTheme(theme)))}",
        NightGoal.Find => $"Bring home a {LootTable.Get(item).Name.ToLowerInvariant()}",
        NightGoal.Survive => "Sit out a blackout in the streets, then get home",
        NightGoal.Photo => "Catch the big one with the flash camera",
        NightGoal.Crew => "Beat a whole rival crew",
        NightGoal.Bank => $"Get ${GoalMoney(kind)} home between you",
        _ => "",
    };
    public int GoalMoney(NightKind kind) => NightPlan.Paid(200 * Crew, NightPlan.Pay(kind, Danger));
    /// <summary>Tonight's, with how far along it is.</summary>
    public string GoalLine
    {
        get
        {
            if (!Core || Night.Goal == NightGoal.None || city == null) return null;
            var g = _goal.Value;
            string text = GoalText(Night.Goal, Night.GoalItem, Night.Theme, Night.Kind);
            return g.Done || g.Need <= 1 || g.Seed != Night.Seed ? text : Night.Goal == NightGoal.Bank ? $"{text}   ${g.Count}" : $"{text}   {g.Count}/{g.Need}";
        }
    }
    public bool GoalDone => _goal.Value.Done && _goal.Value.Seed == Night.Seed;

    string DangerOffer(bool host, bool before, out bool can)
    {
        var c = _case.Value;
        can = host && before && c.Open > 1;
        if (!before) return $"Danger {Danger}";
        if (!host) return $"Danger {Danger}   ·   the host sets it";
        if (c.Open <= 1) return "Danger 1   ·   get somebody home and level 2 opens";
        int next = c.Danger >= c.Open ? 1 : c.Danger + 1;
        return $"Set danger {next}   ·   pays x{NightPlan.Pay(NightKind.Stalker, next):0.##}" + (c.Danger >= c.Open && c.Open < NightPlan.MaxDanger ? $"   ·   get home on {c.Open} to open {c.Open + 1}" : "");
    }

    // ── host: the plate ──

    void ServerNextDanger()
    {
        var c = _case.Value;
        ServerSetDanger(c.Danger >= c.Open ? 1 : c.Danger + 1);
    }

    /// <summary>Host, before a run: this level, and the streets filled accordingly. Only what has been opened.</summary>
    internal void ServerSetDanger(int level)
    {
        if (!IsServer || _phase.Value == NightPhase.Run) return;
        var c = _case.Value;
        level = Mathf.Clamp(level, 1, Mathf.Clamp(c.Open, 1, NightPlan.MaxDanger));
        if (level == c.Danger) return;
        c.Danger = (byte)level;
        _case.Value = c;
        SaveCase();
        // Same streets, other people in them.
        ClearStops();
        _encounters.Clear();
        ClearSkins();
        HouseNewsRpc($"DANGER {level}   ·   PAYS x{NightPlan.Pay(NightKind.Stalker, level):0.##}");
    }

    // ── host: tonight's goal ──

    readonly Dictionary<ulong, (double blackout, bool ok)> _satOut = new();
    readonly HashSet<ulong> _sat = new();
    readonly Dictionary<int, HashSet<int>> _floored = new();
    readonly HashSet<(ulong, Foe, bool)> _metTonight = new();

    void ServerStartGoal()
    {
        _satOut.Clear(); _sat.Clear(); _floored.Clear(); _metTonight.Clear();
        var g = new GoalState { Seed = Night.Seed, Need = 1 };
        if (Night.Goal == NightGoal.Bank) g.Need = (short)Mathf.Min(short.MaxValue, GoalMoney(Night.Kind));
        _goal.Value = g;
    }

    internal void ServerGoal(NightGoal what)
    {
        if (!IsServer || !Core || _phase.Value != NightPhase.Run || Night.Goal != what || GoalDone) return;
        var g = _goal.Value;
        g.Done = true; g.Count = g.Need;
        _goal.Value = g;
        HouseNewsRpc(CluesHere >= NightPlan.CaseSize ? $"TONIGHT'S GOAL IS DONE   ·   +{NightPlan.LateGoalCaps} CAPS EACH" : $"TONIGHT'S GOAL IS DONE   ·   +{NightPlan.GoalClues} CLUES");
    }

    // Host, every frame of a run.
    void TickProgress()
    {
        if (!IsServer || !Core || _phase.Value != NightPhase.Run) return;
        var phase = Blackout;
        double which = _blackout.Value.Start;
        foreach (var p in NetworkPlayer.All)
        {
            if (p == null || !p.IsSpawned) continue;
            ulong id = p.OwnerClientId;
            bool home = IsHome(id);
            if (HunterLoose && !home && p.SeesHunter) ServerMet(id, Foe.Statue, false);
            if (home) continue;
            // Out there from the moment the last light goes until they come back on, and never taken.
            if (phase is BlackoutPhase.Dark) _satOut[id] = (which, true);
            if (phase is BlackoutPhase.Hunt && Taken(p)) _satOut[id] = (which, false);
            if (phase is BlackoutPhase.Returning && _satOut.TryGetValue(id, out var sat) && sat.blackout == which && sat.ok && !Taken(p) && _sat.Add(id)) ServerMet(id, Foe.Stalker, true);
        }
        if (phase == BlackoutPhase.Hunt && _stalker >= 0 && _stalker < _skins.Count && _skins[_stalker].Prey != 0) ServerMet(_skins[_stalker].Prey - 1, Foe.Stalker, false);
        for (int i = 0; i < _skins.Count; i++)
            if (_skins[i].Ped != StrangerId && _skins[i].Prey != 0 && _skins[i].Mode >= SkinMode.Turning) ServerMet(_skins[i].Prey - 1, _skins[i].Ped >= 20000 ? Foe.Boss : Foe.SkinSuit, false);
        if (Night.Goal == NightGoal.Bank && !GoalDone)
        {
            var g = _goal.Value;
            int need = GoalMoney(Night.Kind), have = Earnings(securedOnly: true);   // somebody dropped out: the others need less
            if (have >= need) ServerGoal(NightGoal.Bank);
            else if (g.Need != need || g.Count != have) { g.Need = (short)Mathf.Min(short.MaxValue, need); g.Count = (short)Mathf.Min(short.MaxValue, have); _goal.Value = g; }
        }
    }

    // Host: over the doorstep, with whatever they have on them.
    void ServerGoalHome(NetworkPlayer player)
    {
        if (Night.Goal == NightGoal.Bank && Earnings(securedOnly: true) >= GoalMoney(Night.Kind)) ServerGoal(NightGoal.Bank);
        if (_sat.Contains(player.OwnerClientId)) ServerGoal(NightGoal.Survive);
        var kit = player.Kit;
        if (Night.GoalItem != Loot.None && (kit.Hand == Night.GoalItem || kit.Pocket == Night.GoalItem || kit.Hat == Night.GoalItem)) ServerGoal(NightGoal.Find);
    }

    /// <summary>Host: one of a stop's people hit the pavement because of this player.</summary>
    internal void ServerFoeDown(PedestrianBody body, ulong by)
    {
        if (!Core || _phase.Value != NightPhase.Run || body == null || body.Id < 20000) return;
        int stop = (body.Id - 20000) / 4;
        if (stop >= _encounters.Count || ServerPlayer(by) == null) return;
        var s = _encounters[stop];
        ServerMet(by, NightPlan.FoeOf(s.Role), s.Role != CrewRole.Bouncer || body.Combat != null && body.Combat.Profile.blocks);   // the bouncer, not his friends
        if (s.Role == CrewRole.Mugger) return;
        if (!_floored.TryGetValue(stop, out var down)) _floored[stop] = down = new HashSet<int>();
        down.Add(body.Id & 3);
        // A boss who has come apart won't be floored by anybody: the others are enough.
        if (down.Count >= s.CrewSize - (s.Role == CrewRole.Boss ? 1 : 0)) ServerGoal(NightGoal.Crew);
    }

    /// <summary>Host: this player has run into one of these, or got the better of it. Worth caps the first time ever; their own machine knows whether it is.</summary>
    internal void ServerMet(ulong client, Foe foe, bool beaten)
    {
        if (!IsServer || !Core || Night.Kind == NightKind.None || !_metTonight.Add((client, foe, beaten))) return;
        var p = ServerPlayer(client);
        if (p != null) p.ServerMet(foe, beaten);
    }

    /// <summary>Host: somebody climbed in somewhere. It learns.</summary>
    internal void ServerHidIn(HideKind kind)
    {
        if (!IsServer || !Core || Blackout == BlackoutPhase.None) return;
        var c = _case.Value;
        int n = Mathf.Min(15, c.HidIn(kind) + 1), at = (int)kind * 4;
        c.Hidden = c.Hidden & ~(15u << at) | (uint)n << at;
        _case.Value = c;
    }

    // ── host: the night is over ──

    void ServerSettleNight()
    {
        if (!Core) return;
        var n = _night.Value;
        bool ended = ClockMinutes >= SunriseMinutes || _home.Count > 0 && _home.Count >= NetworkManager.ConnectedClientsIds.Count;
        bool counted = ended && (_drinks.Count > 0 || ClockMinutes >= SunriseMinutes), home = counted && _home.Count > 0 && Earnings(securedOnly: true) > 0;
        var c = _case.Value;
        var t = new Tally { Id = n.Seed ^ (n.Number << 8) | 1, City = (sbyte)n.Theme, Danger = (byte)Danger, Counted = counted, GoalDone = counted && GoalDone, SomebodyHome = home, Before = (byte)c.Of(n.Theme) };
        if (counted)
        {
            t.Night = NightPlan.NightClues;
            if (home) t.Home = NightPlan.HomeClues;
            if (t.GoalDone) t.Goal = NightPlan.GoalClues;
            if (t.GoalDone && t.Before >= NightPlan.CaseSize) foreach (var p in ServerPlayers()) p.ServerCaps(NightPlan.LateGoalCaps, CapsFor.Goal);
            c.Set(n.Theme, t.Before + t.Night + t.Home + t.Goal);
            if (home && c.Danger >= c.Open && c.Open < NightPlan.MaxDanger) t.Opened = ++c.Open;
            // This city's, and any other that filled up while its owner was a guest somewhere.
            for (int i = 0; i < 8; i++)
            {
                if (c.Of(i) < NightPlan.CaseSize || c.HasPaid(i)) continue;
                c.Paid |= (byte)(1 << i);
                t.PaidCase = true;
                foreach (var p in ServerPlayers()) p.ServerCaps(NightPlan.CaseCaps, CapsFor.Case);
                var h = _house.Value; h.Fund += NightPlan.CaseCash; SetHouse(h, true);
            }
        }
        t.After = (byte)c.Of(n.Theme);
        _case.Value = c;
        SaveCase();
        _tally.Value = t;
        Debug.Log($"NightManager: the night is settled: counted {counted}, clues {t.Before} to {t.After} (goal {t.Goal}, home {t.Home}, night {t.Night}), danger {t.Danger}, opened {t.Opened}");
    }

    // A guest who was there when it ended: the same clues into their own save.
    void OnTally(Tally before, Tally now)
    {
        if (IsServer || !now.Counted || now.Id == before.Id || city == null || now.City < 0) return;
        int clues = now.Goal + now.Home + now.Night;
        var mine = UnpackCase(SaveFile.GetString(CaseKey, ""));
        mine.Set(now.City, mine.Of(now.City) + clues);
        SaveFile.SetString(CaseKey, PackCase(mine));
    }

    // ── saving ──

    [Serializable] class CityCase { public string city; public int clues; public bool paid; }
    [Serializable] class CaseSave { public int danger = 1, open = 1; public long hidden; public List<CityCase> cities = new(); }
    internal const string CaseKey = "case.host";

    void LoadCase()
    {
        if (IsServer) _case.Value = UnpackCase(SaveFile.GetString(CaseKey, ""));
    }

    int _lent;   // tests: what was really open before all levels were lent for a try
    void SaveCase()
    {
        if (!IsServer) return;
        var c = _case.Value;
        if (_lent > 0) { c.Open = (byte)_lent; c.Danger = (byte)Mathf.Min(c.Danger, _lent); }
        SaveFile.SetString(CaseKey, PackCase(c));
    }

    // By name: the cities may change places one day.
    internal string PackCase(CaseState c)
    {
        var save = new CaseSave { danger = c.Danger, open = c.Open, hidden = c.Hidden };
        for (int i = 0; city != null && i < city.ThemeCount && i < 8; i++)
            if (c.Of(i) > 0) save.cities.Add(new CityCase { city = city.GetTheme(i).displayName, clues = c.Of(i), paid = c.HasPaid(i) });
        return JsonUtility.ToJson(save);
    }

    /// <summary>Whatever is in there that makes sense. Nothing, or nonsense, is a fresh start at danger 1.</summary>
    internal CaseState UnpackCase(string text)
    {
        var c = new CaseState { Danger = 1, Open = 1 };
        CaseSave save = null;
        try { if (!string.IsNullOrEmpty(text)) save = JsonUtility.FromJson<CaseSave>(text); }
        catch (Exception e) { Debug.LogWarning("NightManager: couldn't read the case, starting a new one: " + e.Message); }
        if (save == null) return c;
        c.Open = (byte)Mathf.Clamp(save.open, 1, NightPlan.MaxDanger);
        c.Danger = (byte)Mathf.Clamp(save.danger, 1, c.Open);
        c.Hidden = (uint)save.hidden;
        if (save.cities != null)
            foreach (var one in save.cities)
                for (int i = 0; one != null && city != null && i < city.ThemeCount && i < 8; i++)
                {
                    if (city.GetTheme(i).displayName != one.city) continue;
                    c.Set(i, one.clues);
                    if (one.paid) c.Paid |= (byte)(1 << i);
                }
        return c;
    }

#if UNITY_EDITOR || BARCRAWL_SPAWN_CHECK
    /// <summary>Host, tests: levels opened without playing for them.</summary>
    internal void SetOpen(int level) { var c = _case.Value; c.Open = (byte)level; _case.Value = c; }
    internal void SetClues(int theme, int clues) { var c = _case.Value; c.Set(theme, clues); _case.Value = c; SaveCase(); }
    internal void ReloadCase() => LoadCase();
    /// <summary>All five levels to try, until you stop playing. What is really open stays as it is in the save.</summary>
    internal void LendDanger() { if (_lent == 0) _lent = _case.Value.Open; SetOpen(NightPlan.MaxDanger); }
#endif
}
