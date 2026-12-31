using System.Collections.Generic;
using UnityEngine;

/// <summary>What leads tonight (Core Mode). None = nobody dealt a card (tests, the full game): the old rules.
/// Hot and Nest are kept free for later and never dealt. Wire values: append only.</summary>
public enum NightKind : byte { None, Stalker, Turf, Hot, Nest }

/// <summary>The one thing worth three clues tonight. Wire values: append only.</summary>
public enum NightGoal : byte { None, Trophy, Find, Survive, Photo, Crew, Bank }

/// <summary>What kind of people stand at a rival stop. Old = by chaos, as in the full game. Wire values: append only.</summary>
public enum CrewRole : byte { Old, Loose, Armed, Bouncer, War, Boss, Mugger }

/// <summary>Everything you can run into, for the one-time caps. Saved as bits: append only, 31 at most.</summary>
public enum Foe : byte { Brawler, Mugger, Armed, Bouncer, War, Boss, SkinSuit, Stalker, Statue }

/// <summary>
/// Who is out there on which kind of night at which danger level, and what that pays. One table for the host that puts them
/// there, the cards in the house that promise them and the review that counts them, so the card can't say anything else.
/// </summary>
public static class NightPlan
{
    public const int MaxDanger = 5, CaseSize = 10;
    public const int GoalClues = 3, HomeClues = 2, NightClues = 1;
    /// <summary>What a full case pays each player, once per city, and the crew.</summary>
    public const int CaseCaps = 150, CaseCash = 300;
    /// <summary>A goal still pays when there's nothing left to find out.</summary>
    public const int LateGoalCaps = 30;
    public const int MeetCaps = 5, BeatCaps = 15;

    public struct Rules
    {
        public int Skins, Blackouts;
        public bool Remembers;      // the big one looks into the kinds of places people have hidden in before
        public float Surprise;      // chance of a blackout nobody announced
        public CrewRole[] Crews;    // one entry per group; War is two crews
        public readonly int Count(CrewRole r) { int n = 0; foreach (var c in Crews) if (c == r) n++; return n; }
    }

    static readonly CrewRole[][] Turf =
    {
        new[] { CrewRole.Loose, CrewRole.Loose, CrewRole.Mugger },
        new[] { CrewRole.Armed, CrewRole.Armed, CrewRole.Loose, CrewRole.Mugger },
        new[] { CrewRole.Bouncer, CrewRole.Bouncer, CrewRole.Armed, CrewRole.Mugger },
        new[] { CrewRole.War, CrewRole.Bouncer, CrewRole.Armed, CrewRole.Mugger },
        new[] { CrewRole.Boss, CrewRole.War, CrewRole.Bouncer, CrewRole.Mugger },
    };
    static readonly CrewRole[][] Visiting =
    {
        new[] { CrewRole.Mugger },
        new[] { CrewRole.Armed, CrewRole.Mugger },
        new[] { CrewRole.Bouncer, CrewRole.Mugger },
        new[] { CrewRole.War, CrewRole.Mugger },
        new[] { CrewRole.War, CrewRole.Mugger },
    };
    static readonly int[] StalkerSkins = { 1, 1, 2, 2, 3 }, TurfSkins = { 0, 0, 1, 1, 1 };

    public static Rules For(NightKind kind, int danger)
    {
        int d = Mathf.Clamp(danger, 1, MaxDanger) - 1;
        return kind == NightKind.Turf
            ? new Rules { Crews = Turf[d], Skins = TurfSkins[d], Surprise = d == 0 ? 0f : .12f, Remembers = d >= 2 }
            : new Rules { Crews = Visiting[d], Skins = StalkerSkins[d], Blackouts = d == 4 ? 2 : 1, Remembers = d >= 2 };
    }

    /// <summary>How many stand there. Muggers come in pairs from level 3.</summary>
    public static int Size(CrewRole role, int danger) => role switch
    {
        CrewRole.Mugger => danger >= 3 ? 2 : 1, CrewRole.Bouncer or CrewRole.War => 3, CrewRole.Boss => 4, _ => 2,
    };

    /// <summary>Every level pays half as much again as the one below it; turf nights a quarter on top.</summary>
    public static float Pay(NightKind kind, int danger) =>
        kind == NightKind.None ? 1f : Mathf.Pow(1.5f, Mathf.Clamp(danger, 1, MaxDanger) - 1) * (kind == NightKind.Turf ? 1.25f : 1f);
    public static int Paid(int dollars, float times) => times == 1f ? dollars : Mathf.RoundToInt(dollars * times / 5f) * 5;

    public static Foe FoeOf(CrewRole role) => role switch
    {
        CrewRole.Mugger => Foe.Mugger, CrewRole.Armed => Foe.Armed, CrewRole.Bouncer => Foe.Bouncer, CrewRole.War => Foe.War, _ => Foe.Brawler,
    };
    /// <summary>How the k-th of them fights (null = as rivals always did). The same on every machine.</summary>
    public static NpcCombatProfile Fighter(CrewRole role, int k)
    {
        if (role == CrewRole.Old) return null;
        var p = NpcCombatProfile.Rival(role == CrewRole.Bouncer && k == 2 || role == CrewRole.Boss && k == 3);
        if (role != CrewRole.Armed) p.allowedWeapons = NpcWeapon.None;
        switch (role)
        {
            case CrewRole.Loose: p.resolve = 50f; p.poise = 24f; p.punchForce = 4.6f; p.heavy = .12f; break;
            case CrewRole.Armed: p.carries = true; break;
            case CrewRole.Bouncer: if (k == 2) { p.blocks = true; p.dodgeHeavySwings = false; } break;
            case CrewRole.Mugger: p.mugs = true; p.resolve = 44f; p.poise = 22f; p.heavy = 0f; p.rushRest = 3f; p.chaseSpeed = 5.4f; p.panic = .5f; break;
        }
        return p;
    }

    public static string FoeName(Foe f) => f switch
    {
        Foe.Brawler => "street brawlers", Foe.Mugger => "a mugger", Foe.Armed => "a crew with bottles and pipes", Foe.Bouncer => "a bouncer", Foe.War => "a turf war",
        Foe.Boss => "the boss who isn't a person", Foe.SkinSuit => "a skin suit", Foe.Stalker => "the big one", _ => "the statue",
    };

    // ── words ──

    public static string Name(NightKind k) => k switch { NightKind.Stalker => "STALKER NIGHT", NightKind.Turf => "TURF NIGHT", NightKind.Hot => "HOT NIGHT", NightKind.Nest => "NEST NIGHT", _ => "" };
    public static Color Tint(NightKind k) => k == NightKind.Turf ? new Color(1f, .55f, .25f) : new Color(.45f, .95f, .75f);

    /// <summary>Who is out there, in one breath.</summary>
    public static string Threats(NightKind kind, int danger)
    {
        var r = For(kind, danger);
        var says = new List<string>();
        if (kind == NightKind.Stalker) says.Add(r.Blackouts > 1 ? "Two full blackouts, with something huge in them" : r.Remembers ? "A full blackout. It checks where people hide" : "A full blackout, with something huge in it");
        foreach (var role in new[] { CrewRole.Boss, CrewRole.War, CrewRole.Bouncer, CrewRole.Armed, CrewRole.Loose, CrewRole.Mugger })
        {
            int n = r.Count(role);
            if (n == 0) continue;
            says.Add(role switch
            {
                CrewRole.Boss => "a crew whose boss isn't a person",
                CrewRole.War => "two crews at war",
                CrewRole.Bouncer => n == 1 ? "a crew with a bouncer" : $"{n} crews with bouncers",
                CrewRole.Armed => n == 1 ? "a crew with bottles and pipes" : $"{n} crews with bottles and pipes",
                CrewRole.Loose => n == 1 ? "a pair of brawlers" : $"{n} pairs of brawlers",
                _ => danger >= 3 ? "muggers in pairs" : "a mugger",
            });
        }
        if (r.Skins > 0) says.Add(r.Skins == 1 ? "one skin suit" : $"{r.Skins} skin suits");
        string text = string.Join(", ", says);
        return text.Length == 0 ? "" : char.ToUpperInvariant(text[0]) + text.Substring(1);
    }

    /// <summary>What is new at this level, for the plate beside the cards.</summary>
    public static string WhatsNew(int danger) => danger switch
    {
        1 => "Brawlers, a mugger, and what comes in the blackout",
        2 => "Crews carry bottles and pipes",
        3 => "Bouncers block punches: shove first. Muggers in pairs. It checks where people hide",
        4 => "Two crews at war, you in between",
        _ => "One boss isn't a person. Stalker nights go dark twice",
    };
}
