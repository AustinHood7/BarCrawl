using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>Upgrades that stay for good. Wire and saved values: append only, 16 at most.</summary>
public enum Perk : byte { Pockets, Skin, Riser, FirstRound, Back, Sock, Salts, Burp, Party, Keg, Kitty, FirstAid }

/// <summary>Levels of every <see cref="Perk"/>, four bits each.</summary>
[Serializable]
public struct PerkSet : INetworkSerializeByMemcpy, IEquatable<PerkSet>
{
    public long Bits;
    public readonly int this[Perk p] => (int)(Bits >> ((int)p * 4) & 15L);
    public readonly PerkSet With(Perk p, int level) => new() { Bits = Bits & ~(15L << ((int)p * 4)) | (long)Mathf.Clamp(level, 0, 15) << ((int)p * 4) };
    public readonly bool Equals(PerkSet o) => Bits == o.Bits;
}

/// <summary>
/// Names, prices and every number of the upgrades, both modes. A personal one is bought with your own bottle caps, belongs to
/// you (<see cref="Purse"/>) and comes along to other people's houses. One for the house is paid from the crew's money, saved by
/// the host and works for everybody who lives there that night. None of them makes you walk straighter: that stays your problem.
/// </summary>
public static class PerkTable
{
    public readonly struct Info
    {
        public readonly string Name, Does;
        public readonly bool House;
        public readonly int[] Prices;   // caps, or the crew's dollars
        public Info(string name, string does, bool house, params int[] prices) { Name = name; Does = does; House = house; Prices = prices; }
    }

    public const int PocketCash = 10, KittyCash = 5, SkinHealth = 15, AidHealth = 15;
    public const float RiserTime = .13f, BackSpeed = .08f, SockShare = .5f;

    // One cap is $10 brought home. Three plain stops are $225, so the cheap ones take a night, the good ones a few.
    static readonly Info[] All =
    {
        new("Deep Pockets", $"+${PocketCash} in your pocket every night, per level", false, 25, 60, 120),
        new("Thick Skin", $"+{SkinHealth} health, per level", false, 35, 80, 150),
        new("Quick Riser", "Back on your feet 13% faster, per level", false, 25, 55, 100),
        new("First Round", "Your first drink at a bar each night is half price. Level 2: free", false, 30, 75),
        new("Strong Back", "Drag friends home faster, per level", false, 30, 65),
        new("Sock Money", "Muggers only find half your cash", false, 45),
        new("Salts in the Lining", "One dose of smelling salts every night: the next knockout is short", false, 110),
        new("Foghorn", "Every drink ends in a burp the whole street hears", false, 20),
        new("Prize Fighter", "Whoever you floor goes down in confetti", false, 35),
        new("Bigger Keg", "One more on the house before you go, per level", true, 150, 350),
        new("House Kitty", $"Everybody leaves with ${KittyCash} more, per level", true, 200, 400, 700),
        new("First-Aid Kit", $"The whole crew wakes from a knockout with {AidHealth} more health, per level", true, 250, 500),
    };

    public static int Count => All.Length;
    public static Info Get(Perk p) => All[(int)p];
    public static int Levels(Perk p) => Get(p).Prices.Length;
    /// <summary>What the next level costs, -1 when there is none.</summary>
    public static int Price(Perk p, int have) => have >= 0 && have < Levels(p) ? Get(p).Prices[have] : -1;
}
