using Mathf = UnityEngine.Mathf;
using static Trait;

// Append only. Shelf slots and wire IDs are independent.
public enum DrinkType : byte
{
    Lager, IPA, Stout, Whiskey, Tequila,
    Vodka, Rum, Gin, Champagne, Absinthe,
    Margarita, EspressoMartini, LongIsland, EnergyDrink, Water, Fireball,
    // House specials: each poured in one kind of bar only (BarConcept).
    Volcano, Ironside, VelvetHammer, DiscoFever, RoadRash, ExtraLife, ElLuchador, MoonJuice
}

public enum Mixer : byte { Plain, SparkDust, Jellybeans }

public enum DrinkMove : byte { None, Dash, DoubleJump, Glide, Fireball, DoubleShot, HeavyDrop, Hops, IceSlide, LongJump, Wings,
    Eruption, ThickSkin, Hammer, Footwork, Freight, ExtraLife, FlyingPress, LowGravity }

public enum Trait : byte { None, Rowdy, Loose, Fearless, Wired, Social, Wobbly, All }

public static class Drinks
{
    public readonly struct Info
    {
        public readonly string Name, Label, Blurb, MenuText;
        public readonly DrinkMove Move;
        public string Action => Hint(Move);
        public readonly int Price;
        public readonly float Strength;
        public readonly Trait Primary, Secondary;
        public bool Alcoholic => Strength > 0f;

        public Info(string name, int price, int points, Trait primary, Trait secondary = None, string label = null, DrinkMove move = DrinkMove.None)
        {
            Name = name;
            Move = move;
            Label = label ?? name;
            Price = price;
            Strength = points / 100f;
            Primary = primary;
            Secondary = secondary;
            Blurb = primary == None ? "+6 sober / -1 each" : primary == All ? "All traits +1" :
                secondary == None ? $"{primary} +2" : $"{primary} +2  {secondary} +1";
            MenuText = $"{Hint(move)}\n{Blurb}";
        }
    }

    public static string MixName(Mixer mix) => mix switch
    {
        Mixer.SparkDust => "Spark Dust",
        Mixer.Jellybeans => "Jellybeans",
        _ => "Plain"
    };

    // The actual result appears after buying. Each special keeps its original action.
    public static string Effect(DrinkMove move, Mixer mix) => (mix,move) switch
    {
        (Mixer.SparkDust,DrinkMove.Fireball) => "Roman candle / 1.3s reload",
        (Mixer.SparkDust,DrinkMove.Dash) => "Rocket dash / twice as far",
        (Mixer.SparkDust,DrinkMove.IceSlide) => "Clash / runaway slide",
        (Mixer.SparkDust,_) => "Overdrive / fast, poor brakes",
        (Mixer.Jellybeans,DrinkMove.HeavyDrop) => "Clash / rebound on impact",
        (Mixer.Jellybeans,DrinkMove.Hops) => "Pinball / towering hops",
        (Mixer.Jellybeans,_) => "Spring legs / bounce on landing",
        _ => ""
    };

    public static string Hint(DrinkMove move) => move switch
    {
        DrinkMove.Fireball => "F / B: throw fireball",
        DrinkMove.DoubleShot => "Double shot: 2 air jumps",
        DrinkMove.Hops => "Hops: hold Jump to bounce",
        DrinkMove.IceSlide => "Frozen slide: ground Dodge",
        DrinkMove.LongJump => "Long jump: sprint + Jump",
        DrinkMove.Wings => "Fairy wings: hold Jump",
        DrinkMove.HeavyDrop => "Heavy drop: Dodge in air",
        DrinkMove.Dash => "Air dash: Dodge in air",
        DrinkMove.DoubleJump => "Double jump: tap Jump again",
        DrinkMove.Glide => "Glide: hold Jump",
        DrinkMove.Eruption => "Eruption: Dodge in air, floor everyone near",
        DrinkMove.ThickSkin => "Thick skin: hits barely move you",
        DrinkMove.Hammer => "Hammer hands: punches hit 45% harder",
        DrinkMove.Footwork => "Fancy feet: Dodge again and again",
        DrinkMove.Freight => "Freight train: long sprints mow people down",
        DrinkMove.ExtraLife => "Extra life: one knockout doesn't count",
        DrinkMove.FlyingPress => "Flying press: Dodge in air into somebody",
        DrinkMove.LowGravity => "Low gravity: jumps float",
        _ => "Clear move / dilute traits"
    };

    public static readonly DrinkType[] Shelf =
        { DrinkType.Lager, DrinkType.Fireball, DrinkType.Champagne, DrinkType.Water };

    public static DrinkType[] MenuFor(int seed, int venue) => venue == NightManager.MeetingVenue
        ? Shelf : BarConcept.At(seed, venue).Menu;

    static readonly Info[] Recipes =
    {
        new("Lager",5,8,Fearless,Social,move: DrinkMove.DoubleJump),
        new("IPA",6,10,Rowdy,Fearless,move: DrinkMove.Hops),
        new("Stout",6,12,Fearless,Wobbly,move: DrinkMove.HeavyDrop),
        new("Whiskey",5,15,Rowdy,Loose,move: DrinkMove.Dash),
        new("Tequila",4,13,Rowdy,Wired,move: DrinkMove.Dash),
        new("Vodka",5,14,Loose,Rowdy,move: DrinkMove.DoubleJump),
        new("Rum",5,12,Loose,Social,move: DrinkMove.DoubleJump),
        new("Gin",6,11,Social,Loose,move: DrinkMove.Glide),
        new("Champagne",8,10,Social,Wired,"Bubbly",move: DrinkMove.Glide),
        new("Absinthe",9,19,Wobbly,Wired,move: DrinkMove.Wings),
        new("Margarita",8,15,Wobbly,Social,"Marg",move: DrinkMove.IceSlide),
        new("Espresso Martini",9,18,Wired,Rowdy,"Espresso",move: DrinkMove.DoubleShot),
        new("Long Island",11,22,All,None,"Island",move: DrinkMove.LongJump),
        new("Energy Drink",4,0,Wired,None,"Energy",move: DrinkMove.DoubleJump),
        new("Water",2,-6,None),
        new("Fireball Shot",6,16,Wired,Fearless,"Fireball",DrinkMove.Fireball),
        new("Volcano Bowl",9,20,Rowdy,Wobbly,"Volcano",DrinkMove.Eruption),
        new("Old Ironside",8,16,Fearless,Rowdy,"Ironside",DrinkMove.ThickSkin),
        new("Velvet Hammer",10,17,Loose,Rowdy,"Hammer",DrinkMove.Hammer),
        new("Disco Fever",8,14,Social,Loose,"Disco",DrinkMove.Footwork),
        new("Road Rash",8,18,Fearless,Wired,"Road Rash",DrinkMove.Freight),
        new("Extra Life",10,13,Wired,Social,"1-Up",DrinkMove.ExtraLife),
        new("El Luchador",9,17,Rowdy,Fearless,"Luchador",DrinkMove.FlyingPress),
        new("Moon Juice",9,15,Wobbly,Loose,"Moon Juice",DrinkMove.LowGravity)
    };
    public static Info Get(DrinkType drink) => Recipes[(int)drink];

}

// Six bounded counters. Only the host commits a pour. Clients can preview it without side effects.
public struct DrinkMix : Unity.Netcode.INetworkSerializeByMemcpy, System.IEquatable<DrinkMix>
{
    public const float Threshold = .4f - .00001f; // tolerate float rounding at exactly 40%
    int levels;
    public DrinkMove Move { get; private set; }
    public Mixer Additive { get; private set; }
    public bool Equals(DrinkMix other) => levels == other.levels && Move == other.Move && Additive == other.Additive;
    public int this[Trait t] => (levels >> (3 * (int)t)) & 7;
    public bool Empty => levels == 0;
    public DrinkMix WithMove(DrinkMove move) { var next = this; next.Move = move; return next; }
    public DrinkMix WithMixer(Mixer additive)
    {
        var next = this;
        next.Additive = additive;
        return next;
    }
    public DrinkMix Pour(Drinks.Info d, Mixer additive = Mixer.Plain)
    {
        var next = this;
        next.Move = d.Move;
        next.Additive = d.Alcoholic ? additive : Mixer.Plain;
        for (Trait t = Rowdy; t <= Wobbly; t++)
        {
            int delta = d.Primary == None ? -1 : d.Primary == All ? 1 :
                d.Primary == t ? 2 : d.Secondary == t ? 1 : 0;
            int level = this[t];
            next.levels += (Mathf.Clamp(level + delta,0,4) - level) << (3 * (int)t);
        }
        return next;
    }

    public bool Pair(Trait a, Trait b) => this[a] >= 2 && this[b] >= 2;
    public bool Liability => Pair(Rowdy,Loose) && Pair(Fearless,Wired) && Pair(Social,Wobbly);

    public static readonly (Trait a,Trait b,string name,string effect)[] Combos =
    {
        (Rowdy,Wired,"Bar Fight Turbo","Stronger punch chains"),
        (Rowdy,Loose,"Drunken Master","Stronger spinning hits"),
        (Fearless,Wired,"Freight Train","Faster runs, harder bumps"),
        (Fearless,Wobbly,"Human Bowling Ball","Longer dashes hit harder"),
        (Loose,Wired,"Parkour Disaster","Higher jumps, rough landings"),
        (Social,Fearless,"Hold My Beer","Crew resists hits"),
        (Social,Rowdy,"Everyone's My Mate","Crew punches harder"),
        (Loose,Wobbly,"Boneless","Softer impacts, extra drift")
    };

    public string Summary(float drunk)
    {
        if (Empty) return "";
        string text = Move == DrinkMove.None ? "" : Drinks.Hint(Move) + "\n";
        if (Additive != Mixer.Plain) text += Drinks.MixName(Additive) + " · " + Drinks.Effect(Move,Additive) + "\n";
        for (Trait t = Rowdy; t <= Wobbly; t++)
            if (this[t] > 0) text += $"{t} {this[t]}   ";
        if (drunk < Threshold) return text + "\nMixes need 2 of each + 40% drunk";
        if (Liability) return text + "\nAbsolute Liability / all mixes";
        int count = 0;
        foreach (var c in Combos)
            if (Pair(c.a,c.b)) text += (count++ % 2 == 0 ? "\n" : "  +  ") + c.name;
        return text;
    }

    public string Preview(Drinks.Info info, float drunk)
    {
        var next = Pour(info);
        float after = Mathf.Clamp01(drunk + info.Strength);
        string prefix = $"{after*100f:0}% drunk   {info.Blurb}";
        if (after >= Threshold)
        {
            if (next.Liability) return prefix + "\nAbsolute Liability / all mixes";
            foreach (var c in Combos)
                if (next.Pair(c.a,c.b) && (drunk < Threshold || !Pair(c.a,c.b)))
                    return prefix + $"\n{c.name} / {c.effect}";
        }
        return prefix + "\n" + info.Action;
    }
}
