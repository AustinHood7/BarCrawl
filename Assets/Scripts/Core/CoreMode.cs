using System;

/// <summary>
/// Core Mode: the same game cut down to "get as drunk as you dare, get everyone home". The host switches it on in the
/// first briefing of a crawl (off by default). It travels with the city in <see cref="NightManager.NightInfo"/>, so every
/// machine and every late joiner agrees. Nothing is deleted: each cut is one check of <see cref="On"/> where that system acts.
///   off:     traits, mixes, mixers, chaos, dice / dealers / mystery cans, bat, pistol, ammo, locker, blocking, finishers, punch moves
///   smaller: six drinks with one effect each, four house powers, punch / shove / grab, a nine minute night
///   changed: a friend dragged home is worth what they'd have earned walking in, the target grows with the crew,
///            and missing it ends the crawl
/// </summary>
public static class CoreMode
{
    public static bool On => NightManager.Instance != null && NightManager.Instance.Core;

    static readonly DrinkType[] Strong = { DrinkType.IPA, DrinkType.Whiskey, DrinkType.Fireball };
    static readonly DrinkType[] Easy = { DrinkType.Lager, DrinkType.Champagne, DrinkType.Margarita };

    /// <summary>The house powers that stay: the ones you can see from across the street.</summary>
    public static bool Pours(DrinkType special) =>
        special is DrinkType.Volcano or DrinkType.RoadRash or DrinkType.ElLuchador or DrinkType.MoonJuice;

    /// <summary>Same four slots as always: strong, easy, the house special (or a third ordinary drink), water.</summary>
    internal static DrinkType[] Menu(DrinkType special, Random r)
    {
        int strong = r.Next(Strong.Length), easy = r.Next(Easy.Length);
        var third = Pours(special) ? special : r.Next(2) == 0 ? Strong[(strong + 1) % Strong.Length] : Easy[(easy + 1) % Easy.Length];
        return new[] { Strong[strong], Easy[easy], third, DrinkType.Water };
    }

    public static bool Sells(BarGood good) => good is not (BarGood.Bat or BarGood.Pistol or BarGood.Ammo or BarGood.Dice);

    public static bool Has(NightManager.StreetKind stop) => stop is NightManager.StreetKind.Food or NightManager.StreetKind.Rivals;
}
