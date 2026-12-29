using System;
using Unity.Netcode;

/// <summary>Something stupid to do before sunrise. Wire values: append only.</summary>
public enum Dare : byte { None, Car, Falls, Floor, Friend, Special, Bars, Search, Souvenir, Last, Hammered, Trophy, Drag, Statue }

/// <summary>One player's dare and how far they've got. Host-written, readable only by that player: it's a secret until it's done.</summary>
public struct DareState : INetworkSerializeByMemcpy, IEquatable<DareState>
{
    public Dare Kind;
    public sbyte Bar;   // Special: which one
    public byte Count, Goal;
    public bool Done;
    public bool Equals(DareState o) => Kind == o.Kind && Bar == o.Bar && Count == o.Count && Goal == o.Goal && Done == o.Done;
}

public static class Dares
{
    public static int Goal(Dare d) => d switch { Dare.Falls => 4, Dare.Floor => 2, Dare.Bars => 4, Dare.Search => 4, _ => 1 };

    /// <summary>What the player reads.</summary>
    public static string Text(DareState d, NightManager night) => d.Kind switch
    {
        Dare.Car => "Get hit by a car",
        Dare.Falls => "Fall over 4 times",
        Dare.Floor => "Put 2 strangers on the floor",
        Dare.Friend => "Put a friend on the floor",
        Dare.Special => $"Drink the {Drinks.Get(night.Concept(d.Bar).Special).Name} at {night.Concept(d.Bar).Name}",
        Dare.Bars => "Drink at 4 different bars",
        Dare.Search => "Go through 4 bins or boxes",
        Dare.Souvenir => "Walk home wearing something you found tonight",
        Dare.Last => "Be the last one home",
        Dare.Hammered => "Get home hammered",
        Dare.Trophy => $"Carry the {NightManager.TrophyName(night.TonightsTrophy)} home yourself",
        Dare.Drag => "Drag a friend home",
        Dare.Statue => "Stand right next to the statue once it's awake",
        _ => "",
    };

    /// <summary>What the others get to hear afterwards: "Sam's dare was to ..."</summary>
    public static string Told(Dare d) => d switch
    {
        Dare.Car => "get hit by a car", Dare.Falls => "fall over 4 times", Dare.Floor => "floor 2 strangers", Dare.Friend => "floor a friend. Sorry",
        Dare.Special => "try a house special", Dare.Bars => "drink at 4 bars", Dare.Search => "go through 4 bins", Dare.Souvenir => "wear something off the street home",
        Dare.Last => "be the last one home", Dare.Hammered => "get home hammered", Dare.Trophy => "carry the big one home", Dare.Drag => "drag a friend home", _ => "stand next to the statue",
    };
}
