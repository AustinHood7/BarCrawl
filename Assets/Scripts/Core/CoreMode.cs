using System;

/// <summary>
/// Core Mode: the same game cut down to "get as drunk as you dare, get everyone home". The host switches it on in the
/// first briefing of a crawl (off by default). It travels with the city in <see cref="NightManager.NightInfo"/>, so every
/// machine and every late joiner agrees. Nothing is deleted: each cut is one check of <see cref="On"/> where that system acts.
///   off:     traits, mixes, mixers, chaos, dice / dealers / mystery cans, pistol, ammo, locker, blocking, finishers, punch moves
///   smaller: six drinks with one effect each and the eight house powers, punch / shove / grab, a nine minute night
///   goods:   every kind of bar sells its own things and nobody else's (BarConcept.CoreGoods); a bat breaks after a few hits
///   changed: a friend dragged home is worth what they'd have earned walking in
///   added:   the crew's house to set out from and build up (NightManager.House.cs), one drink before you go,
///            a moose head to steal and the plunger gun
/// </summary>
public static class CoreMode
{
    public static bool On => NightManager.Instance != null && NightManager.Instance.Core;

    static readonly DrinkType[] Strong = { DrinkType.IPA, DrinkType.Whiskey, DrinkType.Fireball };
    static readonly DrinkType[] Easy = { DrinkType.Lager, DrinkType.Champagne, DrinkType.Margarita };

    /// <summary>Same four slots as always: strong, easy, the house special, water. Every bar pours its own, so every bar is worth a detour.</summary>
    internal static DrinkType[] Menu(DrinkType special, Random r)
    {
        return new[] { Strong[r.Next(Strong.Length)], Easy[r.Next(Easy.Length)], special, DrinkType.Water };
    }

    public static bool Sells(BarGood good) => good is not (BarGood.Pistol or BarGood.Ammo or BarGood.Dice or BarGood.Sandwich);
    /// <summary>Hard hits a bat takes before it breaks.</summary>
    public const int BatHits = 8;

    public static bool Has(NightManager.StreetKind stop) => stop is NightManager.StreetKind.Food or NightManager.StreetKind.Rivals;
}
