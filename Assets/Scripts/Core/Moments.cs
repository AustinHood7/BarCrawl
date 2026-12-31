using UnityEngine;

/// <summary>What the hidden camera thinks is worth a picture. Wire and saved values: append only.</summary>
public enum Moment : byte { Before, Theft, Escape, Behind, Caught, Knockout, Tumble, Car, Decked, Chase, Blackout, Towed, Robbed, Snapped }

/// <summary>How good a story each moment is (0..100) and what gets scribbled under it. {0} is whoever's in it.</summary>
public static class Moments
{
    public static float Worth(Moment m) => m switch
    {
        Moment.Before => 20f, Moment.Behind => 95f, Moment.Caught => 92f, Moment.Car => 82f, Moment.Towed => 78f, Moment.Escape => 74f, Moment.Chase => 72f,
        Moment.Knockout => 70f, Moment.Robbed => 68f, Moment.Theft => 66f, Moment.Snapped => 60f, Moment.Blackout => 56f, Moment.Tumble => 52f, _ => 46f,
    };

    static string[] Lines(Moment m) => m switch
    {
        Moment.Before => new[] { "Before", "Everybody still upright", "One quiet drink, they said" },
        Moment.Theft => new[] { "{0} did a little shopping", "It was like that when {0} got there", "Exhibit A: {0}" },
        Moment.Escape => new[] { "{0} is just borrowing it", "Nothing to see here", "{0} made a new friend" },
        Moment.Behind => new[] { "{0} has no idea", "Don't turn round, {0}", "{0} was not alone" },
        Moment.Caught => new[] { "{0} got taken for granite", "Last known photo of {0}", "{0} met somebody" },
        Moment.Knockout => new[] { "{0} is resting", "Goodnight, {0}", "{0} had a point to make" },
        Moment.Tumble => new[] { "{0} found the floor", "{0} meant to do that", "Gravity 1, {0} 0" },
        Moment.Car => new[] { "{0} had right of way", "{0} caught a cab", "{0} looked the wrong way" },
        Moment.Decked => new[] { "{0} made a strong argument", "{0} settled it", "He started it, says {0}" },
        Moment.Chase => new[] { "{0} is very popular tonight", "Cardio with {0}", "They only want to talk, {0}" },
        Moment.Blackout => new[] { "{0} won't remember this", "{0} has left the building", "Lights on, nobody home: {0}" },
        Moment.Towed => new[] { "Door to door service for {0}", "{0} got a lift home", "{0} travels light" },
        Moment.Robbed => new[] { "{0} paid for everybody", "{0} made a donation", "Somebody else's round, {0}" },
        _ => new[] { "Photo by {0}", "{0} is an artist", "Say cheese, says {0}" },
    };

    public static string Caption(Moment m, string who, int pick)
    {
        var lines = Lines(m);
        return string.Format(lines[(int)((uint)pick % lines.Length)], who);
    }
}
