using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>Gear and clothes for bottle caps, in both modes. Wire and saved values: append only, 63 at most.</summary>
public enum Ware : byte
{
    None, Skates, Slippers, MoonBoots, FannyPack, DuckRing, KegPack, PartyHat, Propeller, ChefHat, TopHat, Viking, Halo, DiscoBall,
    ClownNose, EyePatch, Disguise, Snorkel, HotPink, Lime, Gold, Confetti, Feathers, CashShower,
    Cowboy, BeerHelmet, Monocle, Royal, Ice,
}

/// <summary>One thing in each place at a time. The first two do something, the rest is for show.</summary>
public enum WareSlot : byte { Feet, Back, Hat, Face, Colour, Falls }

/// <summary>What a player has on. Owner-written on <see cref="NetworkPlayer"/>, so everybody (late joiners too) sees the same.</summary>
public struct Outfit : INetworkSerializeByMemcpy, IEquatable<Outfit>
{
    public Ware Feet, Back, Hat, Face, Colour, Falls;

    public readonly Ware this[WareSlot s] => s switch
    {
        WareSlot.Feet => Feet, WareSlot.Back => Back, WareSlot.Hat => Hat, WareSlot.Face => Face, WareSlot.Colour => Colour, _ => Falls,
    };
    /// <summary>The same with this on (None empties the place).</summary>
    public readonly Outfit With(WareSlot s, Ware w)
    {
        var o = this;
        switch (s)
        {
            case WareSlot.Feet: o.Feet = w; break;
            case WareSlot.Back: o.Back = w; break;
            case WareSlot.Hat: o.Hat = w; break;
            case WareSlot.Face: o.Face = w; break;
            case WareSlot.Colour: o.Colour = w; break;
            default: o.Falls = w; break;
        }
        return o;
    }
    public readonly bool Has(Ware w) => w != Ware.None && this[WareTable.Get(w).Slot] == w;
    public readonly bool Equals(Outfit o) => Feet == o.Feet && Back == o.Back && Hat == o.Hat && Face == o.Face && Colour == o.Colour && Falls == o.Falls;
}

/// <summary>Names, prices and what's good and bad about them. Gear always has a catch.</summary>
public static class WareTable
{
    public readonly struct Info
    {
        public readonly WareSlot Slot;
        public readonly string Name, Does, Catch, Model;
        public readonly int Price;
        public Info(WareSlot slot, string name, int price, string does, string but, string model) { Slot = slot; Name = name; Price = price; Does = does; Catch = but; Model = model; }
    }

    // What the gear does, in one place. Used where it acts (PlayerController, PlayerCombat, NetworkPlayer.Wares).
    public const float SkateSpeed = 1.25f, SkateGrip = .42f, SlipperSpeed = .92f, SlipperNotice = .5f, MoonJump = 1.5f, MoonLanding = 2.2f, DuckDamage = .6f, DuckShove = 1.5f;
    public const float BoostUp = 7.5f, BoostAhead = 3.5f, BoostWait = 5f;
    public const int FannyCash = 15;

    static readonly Info[] All =
    {
        new(WareSlot.Feet, "Nothing", 0, "", "", null),
        new(WareSlot.Feet, "Roller Skates", 40, "Run 25% faster", "Good luck stopping", "Interior/Int_GSkate"),
        new(WareSlot.Feet, "Bunny Slippers", 60, "Searching is silent. Rivals notice you half as far", "A little slower", "Interior/Int_GSlipper"),
        new(WareSlot.Feet, "Moon Boots", 90, "Jump twice as high", "Every landing is a gamble", "Interior/Int_GMoonBoot"),
        new(WareSlot.Back, "Fanny Pack", 40, $"${FannyCash} extra in your pocket every night", "Muggers take all your cash", "Interior/Int_GFanny"),
        new(WareSlot.Back, "Rubber Duck", 70, "Hits hurt 40% less", "They also send you flying", "Interior/Int_GDuck"),
        new(WareSlot.Back, "Keg Pack", 150, "Jump again in the air to take off", "The whole street hears it", "Interior/Int_GKeg"),
        new(WareSlot.Hat, "Party Hat", 15, "It's somebody's birthday", "", "Interior/Int_GParty"),
        new(WareSlot.Hat, "Propeller Cap", 25, "Spins faster when you run", "", "Interior/Int_GPropeller"),
        new(WareSlot.Hat, "Chef's Hat", 25, "Yes, chef", "", "Interior/Int_GChef"),
        new(WareSlot.Hat, "Top Hat", 40, "For a better class of gutter", "", "Interior/Int_GTopHat"),
        new(WareSlot.Hat, "Viking Helmet", 45, "Braids included", "", "Interior/Int_GViking"),
        new(WareSlot.Hat, "Halo", 60, "Nobody will believe it", "", "Interior/Int_GHalo"),
        new(WareSlot.Hat, "Disco Head", 120, "You are the party", "", "Interior/Int_GDisco"),
        new(WareSlot.Face, "Clown Nose", 10, "Honest advertising", "", "Interior/Int_GNose"),
        new(WareSlot.Face, "Eye Patch", 15, "There's a story. You forgot it", "", "Interior/Int_GPatch"),
        new(WareSlot.Face, "Clever Disguise", 25, "That's not you, that's somebody else", "", "Interior/Int_GDisguise"),
        new(WareSlot.Face, "Snorkel", 35, "In case it gets deep", "", "Interior/Int_GSnorkel"),
        new(WareSlot.Colour, "Hot Pink", 20, "Your own clothes, but louder", "", null),
        new(WareSlot.Colour, "Safety Lime", 20, "Cars have no excuse", "", null),
        new(WareSlot.Colour, "Solid Gold", 150, "Everybody will ask what you did for it", "", null),
        new(WareSlot.Falls, "Confetti", 30, "Hooray, you fell over", "", null),
        new(WareSlot.Falls, "Feathers", 30, "Like a pillow fight you lost", "", null),
        new(WareSlot.Falls, "Money Shower", 75, "None of it is real", "", null),
        new(WareSlot.Hat, "Cowboy Hat", 35, "The nearest horse is in another state", "", "Interior/Int_GCowboy"),
        new(WareSlot.Hat, "Beer Helmet", 80, "Hands free. Judgement free", "", "Interior/Int_GBeerHelmet"),
        new(WareSlot.Face, "Monocle", 30, "One eye is a gentleman", "", "Interior/Int_GMonocle"),
        new(WareSlot.Colour, "Royal Purple", 25, "By appointment to nobody", "", null),
        new(WareSlot.Colour, "Ice Blue", 25, "Cool, or just cold", "", null),
    };

    public static int Count => All.Length;
    public static Info Get(Ware w) => All[(int)w < All.Length ? (int)w : 0];
    public static string SlotName(WareSlot s) => s switch { WareSlot.Feet => "FEET", WareSlot.Back => "BACK", WareSlot.Hat => "HATS", WareSlot.Face => "FACES", WareSlot.Colour => "COLOURS", _ => "FALLS" };
    /// <summary>A second jump, faster legs: things that change the night, not only the photo.</summary>
    public static bool IsGear(WareSlot s) => s is WareSlot.Feet or WareSlot.Back;

    /// <summary>What everything you wear is dyed (null = its own colours), and whether it shines.</summary>
    public static Color? Dye(Ware w) => w switch { Ware.HotPink => new Color(1f, .20f, .58f), Ware.Lime => new Color(.66f, .95f, .12f), Ware.Gold => new Color(1f, .70f, .16f), Ware.Royal => new Color(.42f, .16f, .85f), Ware.Ice => new Color(.45f, .85f, 1f), _ => null };
}

/// <summary>Why somebody got bottle caps. Wire values: append only.</summary>
public enum CapsFor : byte { Haul, Dare, Trophy, Goal, Case, First }

/// <summary>
/// This player's savings (bottle caps, both modes) and what they bought with them: gear, clothes and upgrades, on this machine only (<see cref="SaveFile"/>). Never lost, whatever happens to the crawl.
/// The host says what was earned (<c>NetworkPlayer.ServerCaps</c>); spending is this machine's own business, because the
/// game trusts its players: nobody checks whether a hat was paid for. Leaving mid-night keeps what was already paid out.
/// </summary>
public static class Purse
{
    [Serializable] class Save { public int caps; public long owned; public int[] worn; public long perks; public int met, beaten; }
    const string Key = "BarCrawl.Purse.v1";
    /// <summary>Money that gets home, per cap.</summary>
    public const int DollarsPerCap = 10;
    public const int ForDare = 20, ForTrophy = 25;

    public static int Caps { get; private set; }
    static long _owned;
    public static Outfit Worn { get; private set; }
    public static PerkSet Perks { get; private set; }
    static readonly int[] _tonight = new int[6];
    public static int Tonight(CapsFor why) => _tonight[(int)why];
    public static int TonightAll { get { int n = 0; foreach (int caps in _tonight) n += caps; return n; } }
    static int _met, _beaten;   // one bit per Foe
    /// <summary>The first time ever: what it was, whether you beat it, what it was worth.</summary>
    public static event Action<Foe, bool, int> FirstTime;

    // Tests never touch what the person at this machine has saved up.
    static bool Pretend => NightManager.ThrowawayHouse;

    public static void Open()
    {
        Caps = 0; _owned = 0; Worn = default; Perks = default; _met = _beaten = 0;
        NewNight();
        if (!Pretend) Unpack(SaveFile.GetString(Key, "{}"));
    }

    internal static void Unpack(string text)
    {
        var save = JsonUtility.FromJson<Save>(text);
        if (save == null) return;
        Worn = default;
        Caps = Mathf.Max(0, save.caps); _owned = save.owned; Perks = new PerkSet { Bits = save.perks }; _met = save.met; _beaten = save.beaten;
        for (int i = 0; save.worn != null && i < save.worn.Length && i < 6; i++)
            if (save.worn[i] < WareTable.Count && Owns((Ware)save.worn[i])) Worn = Worn.With((WareSlot)i, (Ware)save.worn[i]);
    }

    static void Write()
    {
        if (Pretend) return;
        SaveFile.SetString(Key, Pack());
    }

    internal static string Pack()
    {
        var worn = new int[6];
        for (int i = 0; i < worn.Length; i++) worn[i] = (int)Worn[(WareSlot)i];
        return JsonUtility.ToJson(new Save { caps = Caps, owned = _owned, worn = worn, perks = Perks.Bits, met = _met, beaten = _beaten });
    }

    public static void NewNight() => Array.Clear(_tonight, 0, _tonight.Length);

    public static void Earn(int caps, CapsFor why)
    {
        if (caps <= 0) return;
        Caps += caps;
        _tonight[(int)why] += caps;
        Write();
    }

    public static bool HasMet(Foe f) => (_met & (1 << (int)f)) != 0;
    public static bool HasBeaten(Foe f) => (_beaten & (1 << (int)f)) != 0;

    /// <summary>You ran into one of these, or got the better of it. Pays the first time only, and for good.</summary>
    public static void Met(Foe f, bool beaten)
    {
        int bit = 1 << (int)f, caps = 0;
        if ((_met & bit) == 0) { _met |= bit; caps += NightPlan.MeetCaps; }
        if (beaten && (_beaten & bit) == 0) { _beaten |= bit; caps += NightPlan.BeatCaps; }
        if (caps == 0) return;
        Earn(caps, CapsFor.First);
        FirstTime?.Invoke(f, beaten, caps);
    }

    public static bool Owns(Ware w) => w != Ware.None && (_owned & (1L << (int)w)) != 0;

    public static bool Buy(Ware w)
    {
        int price = WareTable.Get(w).Price;
        if (w == Ware.None || Owns(w) || Caps < price) return false;
        Caps -= price;
        _owned |= 1L << (int)w;
        Wear(w, true);
        return true;
    }

    /// <summary>The next level of a personal upgrade. <paramref name="have"/> is the level you were looking at.</summary>
    public static bool Buy(Perk p, int have)
    {
        int price = PerkTable.Price(p, have);
        if (PerkTable.Get(p).House || Perks[p] != have || price < 0 || Caps < price) return false;
        Caps -= price;
        Perks = Perks.With(p, have + 1);
        Write();
        return true;
    }

    public static void Wear(Ware w, bool on)
    {
        if (!Owns(w)) return;
        Worn = Worn.With(WareTable.Get(w).Slot, on ? w : Ware.None);
        Write();
    }
}
