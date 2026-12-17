/// <summary>What you can order. Sent over the network as a byte.</summary>
public enum DrinkType : byte { Beer, Shot, Cocktail, Water }

/// <summary>
/// The drinks menu: names, prices and how much each one gets you drunk. One menu for every bar for
/// now (bar specialties and SubstanceProfiles come later, see GDD §6). The host validates every
/// purchase against these numbers, so clients can't buy at their own prices.
/// </summary>
public static class Drinks
{
    public struct Info
    {
        public string Name, Blurb;
        public int Price;
        /// <summary>Sobriety lost (negative = sobers you up).</summary>
        public float Strength;
        /// <summary>Counts as "drinking at" a crawl bar (the quota, one per bar per player).</summary>
        public bool Alcoholic;
    }

    public static readonly DrinkType[] Menu = { DrinkType.Beer, DrinkType.Shot, DrinkType.Cocktail, DrinkType.Water };

    public static Info Get(DrinkType d) => d switch
    {
        DrinkType.Beer     => new Info { Name = "Beer",     Price = 5, Strength = 0.08f,  Alcoholic = true,  Blurb = "Cheap and mild." },
        DrinkType.Shot     => new Info { Name = "Shot",     Price = 4, Strength = 0.13f,  Alcoholic = true,  Blurb = "Hits hard, fast." },
        DrinkType.Cocktail => new Info { Name = "Cocktail", Price = 9, Strength = 0.18f,  Alcoholic = true,  Blurb = "Fancy. Strong." },
        _                  => new Info { Name = "Water",    Price = 2, Strength = -0.06f, Alcoholic = false, Blurb = "Sobers you up a bit." },
    };
}
