using System;
using System.Collections.Generic;

/// <summary>What sort of place a crawl bar is. Decides the room, the drinks, the goods and the house special.</summary>
public enum BarKind : byte { Tiki, Pub, Lounge, Club, Biker, Arcade, Cantina, Lab }

/// <summary>What's on tonight. Most bars have something, a few are just open.</summary>
public enum HouseNight : byte { None, HappyHour, BigTipper, Doubles, OnTheHouse }

/// <summary>Things sold over the bar. Kept until the night ends unless used up. Append only (wire IDs and flag bits).</summary>
public enum BarGood : byte { Knuckles, Jacket, Shoes, Salts, MoneyBelt, Dice, Sandwich, Ammo, Bat, Pistol, Pie, GlowSticks, Torch, Firecrackers, Mask, Spray, Prize, Buyer }

/// <summary>
/// One bar tonight: a pure function of (city seed, bar index), so every machine and every late joiner agrees without
/// anything being sent. Only what has been sold is synced (<see cref="NightManager.Sold"/>).
/// </summary>
public sealed class BarConcept
{
    public const int GoodSlots = 2;
    /// <summary>Cash in hand with the first drink at each new bar, so there is something to spend at the next one.</summary>
    public const int Tip = 12;

    public BarKind Kind { get; private set; }
    public string Name { get; private set; }
    public HouseNight Night { get; private set; }
    /// <summary>Four drinks: two regulars, the house special (slot 2), water.</summary>
    public DrinkType[] Menu { get; private set; }
    public BarGood[] Goods { get; private set; }
    public DrinkType Special => Menu[2];

    /// <summary>"TIKI BAR"</summary>
    public string KindName => Kind switch
    {
        BarKind.Tiki => "TIKI BAR", BarKind.Pub => "OLD PUB", BarKind.Lounge => "LOUNGE", BarKind.Club => "NIGHTCLUB",
        BarKind.Biker => "BIKER BAR", BarKind.Arcade => "ARCADE BAR", BarKind.Cantina => "CANTINA", _ => "THE LABORATORY",
    };
    /// <summary>"a biker bar", as somebody would say it.</summary>
    public string AKind => A(Kind);
    public static string A(BarKind kind) => kind switch
    {
        BarKind.Tiki => "a tiki bar", BarKind.Pub => "an old pub", BarKind.Lounge => "a lounge", BarKind.Club => "a nightclub",
        BarKind.Biker => "a biker bar", BarKind.Arcade => "an arcade bar", BarKind.Cantina => "a cantina", _ => "a laboratory",
    };
    /// <summary>For the blade sign over the sidewalk (stacked letters).</summary>
    public string Blade => Kind switch
    {
        BarKind.Tiki => "TIKI", BarKind.Pub => "PUB", BarKind.Lounge => "JAZZ", BarKind.Club => "CLUB",
        BarKind.Biker => "BIKES", BarKind.Arcade => "PLAY", BarKind.Cantina => "TACOS", _ => "LAB",
    };
    public string NightName => Night switch
    {
        HouseNight.HappyHour => "HAPPY HOUR", HouseNight.BigTipper => "BIG TIPPER IN", HouseNight.Doubles => "DOUBLES NIGHT",
        HouseNight.OnTheHouse => "FIRST ONE'S FREE", _ => "",
    };
    public string NightRule => Night switch
    {
        HouseNight.HappyHour => "Drinks half price", HouseNight.BigTipper => "First drink earns $50 more", HouseNight.Doubles => "Every drink pours its traits twice",
        HouseNight.OnTheHouse => "Your first drink is free", _ => "",
    };
    /// <summary>What a barkeep down the road says about this place.</summary>
    public string Rumour => Night switch
    {
        HouseNight.HappyHour => "half price tonight", HouseNight.BigTipper => "a big tipper's in", HouseNight.Doubles => "pouring doubles",
        HouseNight.OnTheHouse => "first one's free", _ => $"try the {Drinks.Get(Special).Label}",
    };

    static readonly (string[] names, DrinkType[] strong, DrinkType[] easy, DrinkType special, BarGood[] goods)[] Kinds =
    {
        (new[] { "THE LAVA ROOM", "MONKEY PAW", "LOST LAGOON" }, new[] { DrinkType.Whiskey, DrinkType.Fireball }, new[] { DrinkType.Rum, DrinkType.LongIsland }, DrinkType.Volcano, new[] { BarGood.Shoes, BarGood.Sandwich, BarGood.Dice }),
        (new[] { "THE CROOKED PINT", "THE BLIND BADGER", "HALF A LEG" }, new[] { DrinkType.Stout, DrinkType.IPA }, new[] { DrinkType.Lager, DrinkType.Rum }, DrinkType.Ironside, new[] { BarGood.Sandwich, BarGood.Jacket, BarGood.Bat }),
        (new[] { "MIDNIGHT VELVET", "THE LAST NOTE", "PURPLE ROOM" }, new[] { DrinkType.Whiskey, DrinkType.Tequila }, new[] { DrinkType.EspressoMartini, DrinkType.Gin, DrinkType.Champagne }, DrinkType.VelvetHammer, new[] { BarGood.MoneyBelt, BarGood.Dice, BarGood.Salts, BarGood.Pistol }),
        (new[] { "CLUB STATIC", "GLITTERBOX", "NO SLEEP" }, new[] { DrinkType.Tequila, DrinkType.Fireball }, new[] { DrinkType.Vodka, DrinkType.EnergyDrink, DrinkType.Champagne }, DrinkType.DiscoFever, new[] { BarGood.Shoes, BarGood.Salts, BarGood.MoneyBelt }),
        (new[] { "THE BROKEN SPOKE", "ROAD KILL", "GREASE PIT" }, new[] { DrinkType.Whiskey, DrinkType.Fireball }, new[] { DrinkType.Lager, DrinkType.Vodka }, DrinkType.RoadRash, new[] { BarGood.Knuckles, BarGood.Jacket, BarGood.Bat, BarGood.Ammo }),
        (new[] { "INSERT COIN", "HIGH SCORE", "BUTTON MASH" }, new[] { DrinkType.IPA, DrinkType.Fireball }, new[] { DrinkType.EnergyDrink, DrinkType.LongIsland }, DrinkType.ExtraLife, new[] { BarGood.Dice, BarGood.Shoes, BarGood.Sandwich, BarGood.Salts }),
        (new[] { "LA MASCARA", "TRES GALLOS", "EL ULTIMO TACO" }, new[] { DrinkType.Tequila, DrinkType.Stout }, new[] { DrinkType.Margarita, DrinkType.Rum }, DrinkType.ElLuchador, new[] { BarGood.Knuckles, BarGood.Sandwich, BarGood.MoneyBelt }),
        (new[] { "SPECIMEN 9", "THE BASEMENT LAB", "DOCTOR'S ORDERS" }, new[] { DrinkType.Fireball, DrinkType.IPA }, new[] { DrinkType.Absinthe, DrinkType.Gin }, DrinkType.MoonJuice, new[] { BarGood.Salts, BarGood.Pistol, BarGood.Ammo, BarGood.Dice }),
    };

    // Core Mode: every kind has things nobody else in town sells, so finding one means something. Twice the same = two of them.
    static readonly BarGood[][] CoreGoods =
    {
        new[] { BarGood.Torch, BarGood.Torch }, new[] { BarGood.Jacket, BarGood.Pie }, new[] { BarGood.MoneyBelt, BarGood.Buyer }, new[] { BarGood.Shoes, BarGood.GlowSticks },
        new[] { BarGood.Knuckles, BarGood.Bat }, new[] { BarGood.Prize, BarGood.Prize }, new[] { BarGood.Firecrackers, BarGood.Mask }, new[] { BarGood.Salts, BarGood.Spray },
    };
    internal static BarGood[] GoodsOf(BarKind kind) => CoreGoods[(int)kind];

    static readonly Dictionary<int, BarConcept> Cache = new();
    static int _cached;
    static bool _cachedCore;

    public static BarConcept At(int seed, int venue)
    {
        bool core = CoreMode.On;
        if (_cached != seed || _cachedCore != core) { Cache.Clear(); _cached = seed; _cachedCore = core; }
        return Cache.TryGetValue(venue, out var made) ? made : Cache[venue] = new BarConcept(seed, venue, core);
    }

    /// <summary>What sort of place a bar is, without making it. Doesn't depend on Core Mode.</summary>
    static BarKind KindAt(int seed, int venue)
    {
        int n = Kinds.Length;
        // A shuffled deck per eight bars: no two alike until every kind has turned up.
        var deck = new int[n];
        var shuffle = new Random(seed ^ 0x6B1D ^ (venue / n) * 7919);
        for (int i = 0; i < n; i++) deck[i] = i;
        for (int i = n - 1; i > 0; i--) { int j = shuffle.Next(i + 1); (deck[i], deck[j]) = (deck[j], deck[i]); }
        return (BarKind)deck[venue % n];
    }

    /// <summary>One kind that is in town for certain: what people have heard about a city before anybody goes. Not where.</summary>
    public static BarKind Heard(int seed, int bars) => KindAt(seed, (int)((uint)(seed * 13 + 5) % (uint)Math.Max(1, bars)));

    /// <summary>Is there one of these among a city's first <paramref name="bars"/> bars?</summary>
    public static bool Any(int seed, int bars, BarKind kind)
    {
        for (int i = 0; i < bars; i++) if (KindAt(seed, i) == kind) return true;
        return false;
    }

    BarConcept(int seed, int venue, bool core)
    {
        int n = Kinds.Length;
        Kind = KindAt(seed, venue);

        var r = new Random(seed * 31 + venue * 1009 + 17);
        // The nights are dealt too, so every city has some of each and always a quiet one or two.
        var nights = new[] { HouseNight.HappyHour, HouseNight.BigTipper, HouseNight.Doubles, HouseNight.OnTheHouse, HouseNight.None };
        int turn = (int)((uint)seed % (uint)nights.Length);
        Night = nights[(venue * 2 + turn) % nights.Length];
        if (core && Night == HouseNight.Doubles) Night = HouseNight.None;   // no traits to pour twice

        var k = Kinds[(int)Kind];
        Name = k.names[(int)((uint)seed % 3 + (uint)(venue / n)) % 3];
        Menu = core ? CoreMode.Menu(k.special, r) : new[] { k.strong[r.Next(k.strong.Length)], k.easy[r.Next(k.easy.Length)], k.special, DrinkType.Water };
        if (core) { Goods = (BarGood[])CoreGoods[(int)Kind].Clone(); return; }
        var pool = new List<BarGood>(k.goods);
        Goods = new BarGood[GoodSlots];
        for (int i = 0; i < GoodSlots; i++) { int j = r.Next(pool.Count); Goods[i] = pool[j]; pool.RemoveAt(j); }
    }
}

public static class BarGoods
{
    public readonly struct Info
    {
        public readonly string Name, Label, Effect, Model; public readonly int Price;
        /// <summary>Sits in your pockets for the night (the others are used on the spot or go in your hands).</summary>
        public readonly bool Kept;
        /// <summary>Only one behind the bar, for the whole crew.</summary>
        public readonly bool Single;
        /// <summary>Goes in your hand or your pocket, like a find.</summary>
        public readonly Loot Tool;
        /// <summary>"Belt  $8", for the shelf.</summary>
        public string Tag => Price > 0 ? $"{Label}  ${Price}" : Label;
        public Info(string name, string label, int price, string effect, bool kept = true, bool single = true, Loot tool = Loot.None)
        { Name = name; Label = label; Price = price; Effect = effect; Kept = kept; Single = single; Model = null; Tool = tool; }
    }

    static readonly Info[] All =
    {
        new("Brass Knuckles", "Knuckles", 14, "Punches hit 25% harder"),
        new("Leather Jacket", "Jacket", 14, "Take 35% less damage"),
        new("Running Shoes", "Shoes", 12, "Sprint faster, stop and turn on a dime"),
        new("Smelling Salts", "Salts", 10, "Next knockout: up fast, full health"),
        new("Money Belt", "Belt", 8, "Muggers find nothing"),
        new("Loaded Dice", "Dice", 10, "Bad street rolls get a second throw"),
        new("Late-Night Sandwich", "Sandwich", 7, "Eat now: +60 health, sober up a bit", kept: false, single: false),
        new("Box of Rounds", "12 rounds", 9, "12 spare pistol rounds", kept: false, single: false),
        new("Baseball Bat", "Bat", 16, "Yours to swing, and to take home", kept: false),
        new("Pistol", "Pistol", 26, "Six rounds. Under the counter", kept: false),
        new("Hot Pie", "Hot pie", 7, "Eat now: +60 health, sober up a bit", kept: false, single: false),
        new("Glow Sticks", "Glow sticks", 9, "Drop them behind you: a trail the whole crew can follow", kept: false, single: false, tool: Loot.GlowSticks),
        new("Tiki Torch", "Torch", 14, "Burns when the lights go out. It sees you coming, and it hates fire", kept: false, tool: Loot.Torch),
        new("Firecrackers", "Crackers", 12, "Throw them: whatever is listening goes to look", kept: false, single: false, tool: Loot.Firecrackers),
        new("Wrestling Mask", "Mask", 16, "Slip out of one grab"),
        new("Scent Spray", "No-scent", 12, "You leave no smell to follow for a while", kept: false, single: false, tool: Loot.Spray),
        new("Prize Machine", "Prize", 13, "Something useful from anywhere. You never know what", kept: false),
        new("The Buyer", "BUYS FINDS x2", 0, "Pays double for the find in your hand", kept: false, single: false),
    };

    public static int Count => All.Length;
    public static Info Get(BarGood good) => All[(int)good];
    public static string Model(BarGood good) => "Int_PItem" + (good == BarGood.MoneyBelt ? "Belt" : good == BarGood.Pie ? "Sandwich" : good.ToString());

    /// <summary>What a player is carrying, for the HUD.</summary>
    public static string List(int flags)
    {
        string text = "";
        for (int i = 0; i < All.Length; i++) if ((flags & (1 << i)) != 0) text += (text == "" ? "" : "  ·  ") + All[i].Name;
        return text;
    }
}
