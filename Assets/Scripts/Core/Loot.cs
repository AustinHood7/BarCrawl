using UnityEngine;

/// <summary>Things you find, carry and wear in Core Mode. Wire and save values: append only.</summary>
public enum Loot : byte { None, Plunger, Camera, Leash, StatueHead, Beret, Pigeon, Whistle, Finger, TaxiSign, Crown, Hotdog, Horn, Extinguisher, DogHead, Pot, Cone, GlowSticks, Torch, Firecrackers, Spray, Flare }

/// <summary>What the finds are and where they turn up. Every one does something useful and something terrible to a friend.</summary>
public static class LootTable
{
    public readonly struct Info
    {
        public readonly string Name, Does, Model;
        /// <summary>Goes on your head, and once it's home it's the crew's for good.</summary>
        public readonly bool Worn;
        public Info(string name, string does, string model, bool worn = false) { Name = name; Does = does; Model = model; Worn = worn; }
    }

    static readonly Info[] All =
    {
        new("Nothing", "", null),
        new("Plunger gun", "Yanks things and people", "Interior/Int_HPlungerGun"),
        new("Flash camera", "Freezes the statue. Blinds friends", "Interior/Int_VCamera"),
        new("Dog leash", "Drags a friend home fast. Yanks one who isn't ready", "Interior/Int_VLeash"),
        new("Statue's spare head", "The statue thinks you're family. You see almost nothing", "Interior/Int_VHead", true),
        new("Beret", "You have opinions now", "Interior/Int_VBeret", true),
        new("Pigeon", "It lives there now", "Interior/Int_VPigeon", true),
        new("Taxi whistle", "A cab comes to wherever you look. It won't brake for anybody", "Interior/Int_KWhistle"),
        new("Giant foam finger", "Slaps people across the street. Friends too", "Interior/Int_KFinger"),
        new("Taxi sign", "Lights your way home. Every rival can see you coming", "Interior/Int_KTaxi", true),
        new("Foam crown", "Give me your tired, your drunk", "Interior/Int_KCrown", true),
        new("Hot dog", "Not for eating. Probably", "Interior/Int_KHotdog", true),
        new("Air horn", "Clears a street. Drunk friends fall over", "Interior/Int_KHorn"),
        new("Fire extinguisher", "A cloud to vanish in and a push to ride on. Not in the face", "Interior/Int_KExtinguisher"),
        new("Dog head", "Nobody starts a fight with a dog. You bark, though", "Interior/Int_KDog", true),
        new("Cooking pot", "Dinner is cancelled", "Interior/Int_KPot", true),
        new("Traffic cone", "A classic", "Interior/Int_KCone", true),
        // Bought over one kind of bar (the flare is found). Used up, never the crew's.
        new("Glow sticks", "Drop them behind you. Everybody sees them, all night", null),
        new("Tiki torch", "Light without electricity. It sees it from far off, and shies from it up close", null),
        new("Firecrackers", "Throw them where you aren't", null),
        new("Scent spray", "Nothing can follow your smell for a while", null),
        new("Flare", "Drop it: a red light half the street can see", null),
    };

    public static int Count => All.Length;
    public static Info Get(Loot item) => All[(int)item < All.Length ? (int)item : 0];

    /// <summary>Used up in a night: it isn't a find, the crew doesn't keep it.</summary>
    public static bool Spent(Loot item) => item >= Loot.GlowSticks;
    /// <summary>How often it works (0 = as often as you like).</summary>
    public static byte Uses(Loot item) => item switch { Loot.GlowSticks => 6, Loot.Firecrackers => 3, Loot.Spray => 2, Loot.Flare => 1, _ => 0 };
    /// <summary>What a find would fetch anywhere ($). Only the lounge's buyer has money on him, and he pays double.</summary>
    public static int Worth(Loot item)
    {
        if (item is Loot.None or Loot.Plunger || Spent(item)) return 0;
        if (item is Loot.StatueHead or Loot.TaxiSign or Loot.DogHead) return 25;   // the rare ones
        return Get(item).Worn ? 9 : 12;
    }
    /// <summary>What the prize machine has in it.</summary>
    public static readonly Loot[] Prizes = { Loot.Camera, Loot.Leash, Loot.Whistle, Loot.Finger, Loot.Horn, Loot.Extinguisher };

    static readonly Loot[] None = { }, Midtown = { Loot.Whistle, Loot.Finger, Loot.Crown, Loot.Hotdog, Loot.TaxiSign }, Brooklyn = { Loot.Horn, Loot.Extinguisher, Loot.Pot, Loot.Cone, Loot.DogHead },
        Village = { Loot.Camera, Loot.Leash, Loot.Beret, Loot.Pigeon, Loot.StatueHead };

    /// <summary>What only turns up in this city. The last one is the rare one. Empty: just cash and pockets' worth of odds and ends.</summary>
    public static Loot[] Of(CityTheme theme) => IsVillage(theme) ? Village : theme == null ? None : theme.displayName == "Midtown" ? Midtown : theme.displayName == "Brooklyn" ? Brooklyn : None;
    /// <summary>The Village is where the founder's statue stands.</summary>
    public static bool IsVillage(CityTheme theme) => theme != null && theme.displayName == "The Village";

    public static readonly string[] Junk =
    {
        "One left shoe", "Half a sandwich, warm", "Somebody's retainer", "A parking ticket from 1994", "Wet socks", "A key. No idea",
        "Eleven lighters, none work", "A love letter to a bouncer", "A bag of smaller bags", "A very old kebab",
    };
}
