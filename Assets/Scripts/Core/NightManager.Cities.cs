using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>What's different about tonight. Wire values: append only.</summary>
public enum Twist : byte { None, PowerCut, Storm, DrunkTown, BinDay }

/// <summary>Every twist takes something and gives something, so no city is simply the right answer.</summary>
public static class Twists
{
    public static string Name(Twist t) => t switch { Twist.PowerCut => "POWER CUT", Twist.Storm => "BIG STORM", Twist.DrunkTown => "EVERYONE'S DRUNK", Twist.BinDay => "BIN DAY", _ => "QUIET NIGHT" };
    public static string Does(Twist t) => t switch
    {
        Twist.PowerCut => $"No street lights. Bars pay ${CashExtra} more",
        Twist.Storm => "Slippery. Nothing hears you",
        Twist.DrunkTown => "Nobody walks straight. Drinks half price",
        Twist.BinDay => "Twice as much to search",
        _ => "Nothing special",
    };
    /// <summary>Paying in the dark means nobody rings it up.</summary>
    public const int CashExtra = 25;
    /// <summary>How much of your grip is left on the wet.</summary>
    public const float StormGrip = .4f;
    /// <summary>Wet enough to skid on, for whoever is out in it.</summary>
    public static bool Slippery => Now == Twist.Storm && NightManager.Instance.CurrentPhase == NightPhase.Run;
    /// <summary>Tonight's, on every machine.</summary>
    public static Twist Now { get { var n = NightManager.Instance; return n != null && n.IsSpawned && n.Core ? n.Night.Twist : Twist.None; } }
}

/// <summary>
/// Three cities to choose from every night. In Core Mode each has its own twist and a big thing worth stealing.
/// The host deals the three when a night begins and picks one at the map in the house. Going back and forth between them
/// brings back the same streets. The offer is replicated, so everybody (late joiners too) argues over the same three cards.
/// </summary>
public partial class NightManager
{
    public struct CityOffer : IEquatable<CityOffer>
    {
        public int Theme, Seed;
        public Twist Twist;
        public NightKind Kind;
        public NightGoal Goal;
        public Loot GoalItem;
        public bool Equals(CityOffer o) => Kind == o.Kind && Goal == o.Goal && GoalItem == o.GoalItem && Theme == o.Theme && Seed == o.Seed && Twist == o.Twist;
    }
    public struct CityOffers : INetworkSerializeByMemcpy, IEquatable<CityOffers>
    {
        public CityOffer A, B, C;
        public byte Count;
        public CityOffer this[int i] { readonly get => i == 0 ? A : i == 1 ? B : C; set { if (i == 0) A = value; else if (i == 1) B = value; else C = value; } }
        public readonly bool Equals(CityOffers o) => A.Equals(o.A) && B.Equals(o.B) && C.Equals(o.C) && Count == o.Count;
    }

    readonly NetworkVariable<CityOffers> _offers = new();
    public CityOffers Offers => _offers.Value;
    /// <summary>Which card is tonight's (-1 = none of them, tests).</summary>
    public int Chosen
    {
        get
        {
            var o = _offers.Value;
            for (int i = 0; i < o.Count; i++) if (o[i].Theme == Night.Theme && o[i].Seed == Night.Seed) return i;
            return -1;
        }
    }

    /// <summary>What there is to steal in this city.</summary>
    public static Trophy TrophyOf(CityTheme theme) => theme == null || LootTable.IsVillage(theme) ? Trophy.Moose : theme.displayName == "Midtown" ? Trophy.Jukebox : Trophy.Goose;
    public Trophy TonightsTrophy => TrophyOf(Theme);
    /// <summary>It's out there and the crew doesn't have one yet.</summary>
    public bool TrophyOut => Core && city != null && city.HasCity && !_house.Value.Has(TonightsTrophy);

    /// <summary>The crawl bar with tonight's trophy in it (-1 = the crew has it already, or it's out in the open).</summary>
    public int TrophyBar
    {
        get
        {
            if (!TrophyOut || TonightsTrophy == Trophy.Goose) return -1;
            if (TonightsTrophy == Trophy.Jukebox) return city.Bars.Count > 0 ? (int)((uint)(city.Seed * 7 + 3) % (uint)city.Bars.Count) : -1;
            foreach (var bar in city.Bars) if (bar != null && bar.TrophyWall != null) return bar.Index;
            return -1;
        }
    }
    /// <summary>The special place the goose has made its own (null = no such thing tonight).</summary>
    public CityLayout.Area? GooseHome
    {
        get
        {
            var layout = PedestrianSystem.Instance != null ? PedestrianSystem.Instance.Layout : null;
            return TrophyOut && TonightsTrophy == Trophy.Goose && layout != null && layout.seed == city.Seed && layout.areas.Count > 0
                ? layout.areas[(int)((uint)(city.Seed * 5 + 1) % (uint)layout.areas.Count)] : null;
        }
    }

    // ── host ──

    // Until the crew has its moose, the city that keeps them has a pub with one on the wall.
    int DealSeed(int theme, int bars, bool core)
    {
        bool pub = core && TrophyOf(city != null ? city.GetTheme(theme) : null) == Trophy.Moose && !_house.Value.Has(Trophy.Moose);
        int seed;
        do seed = UnityEngine.Random.Range(1, int.MaxValue); while (seed == _night.Value.Seed || pub && !BarConcept.Any(seed, bars, BarKind.Pub));
        return seed;
    }

    /// <summary>Three cards for this night, the first one tonight's unless somebody picks another.</summary>
    NightInfo DealCities(NightInfo n)
    {
        int themes = city != null ? city.ThemeCount : 1;
        var twists = new List<Twist> { Twist.PowerCut, Twist.Storm, Twist.DrunkTown, Twist.BinDay };
        for (int i = twists.Count - 1; i > 0; i--) { int j = UnityEngine.Random.Range(0, i + 1); (twists[i], twists[j]) = (twists[j], twists[i]); }
        var offers = new CityOffers { Count = (byte)Mathf.Min(3, themes) };
        for (int i = 0; i < offers.Count; i++)
        {
            int theme = (n.Theme + i) % themes;
            // The very first night is plain, unless you go looking for trouble.
            offers[i] = new CityOffer { Theme = theme, Seed = i == 0 ? n.Seed : DealSeed(theme, n.Bars, n.Core), Twist = !n.Core || i == 0 && n.Number == 1 ? Twist.None : twists[i] };
        }
        if (n.Core) DealNights(ref offers, n.Number);
        _offers.Value = offers;
        n.Twist = offers[0].Twist;
        n.Kind = offers[0].Kind; n.Goal = offers[0].Goal; n.GoalItem = offers[0].GoalItem;
        return n;
    }

    internal void ServerNextCity()
    {
        var o = _offers.Value;
        if (o.Count < 2) return;
        var pick = o[(Chosen + 1) % o.Count];
        var n = _night.Value;
        n.Theme = pick.Theme; n.Seed = pick.Seed; n.Twist = pick.Twist;
        n.Kind = pick.Kind; n.Goal = pick.Goal; n.GoalItem = pick.GoalItem;
        _night.Value = n;
    }
}
