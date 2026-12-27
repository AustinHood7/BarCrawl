using Mathf = UnityEngine.Mathf;

/// <summary>
/// Why you get drunk. How sloshed you are when you walk in the front door decides two things: how much your haul is
/// worth, and how many of tonight's house powers are still yours tomorrow. Water makes the walk easier and the pay worse.
/// </summary>
public static class Sloshed
{
    public const int Top = 4;
    static readonly string[] Names = { "SOBER", "BUZZED", "DRUNK", "HAMMERED", "BLACKOUT" };
    static readonly float[] From = { 0f, .25f, .45f, .7f, .9f };
    static readonly int[] Bonus = { 0, 25, 50, 100, 200 };
    static readonly int[] Keeps = { 0, 0, 1, 2, DrinkMix.MaxPowers };

    /// <summary>0 sober … 4 blackout.</summary>
    public static int Tier(float drunk)
    {
        int tier = 0;
        while (tier < Top && drunk >= From[tier + 1] - .001f) tier++;   // tolerate rounding on the line
        return tier;
    }
    public static string Name(int tier) => Names[tier];
    public static float Start(int tier) => From[tier];
    /// <summary>Extra pay in percent for getting home like this.</summary>
    public static int BonusPercent(int tier) => Bonus[tier];
    public static int Pay(int reward, int tier) => reward * (100 + Bonus[tier]) / 100;
    /// <summary>House powers you wake up with, newest first.</summary>
    public static int Kept(int tier) => Keeps[tier];
    /// <summary>"PAY x2  ·  KEEP 2 POWERS"</summary>
    public static string Promise(int tier) => tier == 0 ? "NO BONUS YET"
        : $"PAY +{Bonus[tier]}%" + (Keeps[tier] == 0 ? "" : tier == Top ? "  ·  KEEP ALL" : $"  ·  KEEP {Keeps[tier]} POWER{(Keeps[tier] == 1 ? "" : "S")}");
    public static UnityEngine.Color Tint(int tier) => tier switch
    {
        0 => new(.74f, .70f, .84f), 1 => new(.30f, .88f, 1f), 2 => new(.42f, 1f, .62f), 3 => new(1f, .77f, .36f), _ => new(1f, .24f, .60f),
    };
}
