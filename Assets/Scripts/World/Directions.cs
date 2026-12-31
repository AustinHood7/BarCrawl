using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// How people in this town tell you the way: "there's a nightclub past the scrapyard, left out of the door". Made from the real
/// streets (the walk over the navmesh and the places it passes), so a barkeep is always right. Drunks are sure of themselves,
/// and wrong about one time in three. Pure words from what every machine already has: nothing is sent, nothing is drawn.
/// </summary>
public static class Directions
{
    public readonly struct Place { public readonly string Name; public readonly Vector3 At; public Place(string name, Vector3 at) { Name = name; At = at; } }

    static readonly List<Place> _places = new();
    static CityLayout _of;
    static NavMeshPath _path;
    static readonly Vector3[] Corners = new Vector3[96];

    /// <summary>Everything in tonight's city you could steer by. What there are two of is no help and left out.</summary>
    public static IReadOnlyList<Place> Places
    {
        get
        {
            var layout = PedestrianSystem.Instance != null ? PedestrianSystem.Instance.Layout : null;
            if (layout == _of && layout != null) return _places;
            _of = layout;
            _places.Clear();
            if (layout == null || layout.root == null) return _places;
            foreach (var a in layout.areas) _places.Add(new Place("the " + a.name.ToLowerInvariant().Replace("the ", ""), layout.World(a.spot)));
            foreach (var (kind, name) in new[] { (CityLayout.BlockKind.Park, "the park"), (CityLayout.BlockKind.Plaza, "the square"), (CityLayout.BlockKind.Landmark, "the big tower") })
            {
                var all = layout.blocks.FindAll(b => b.kind == kind);
                if (all.Count == 1) _places.Add(new Place(name, layout.World(all[0].center)));
            }
            var once = _places.FindAll(p => _places.FindAll(o => o.Name == p.Name).Count == 1);
            _places.Clear(); _places.AddRange(once);   // four back lots are no landmark
            return _places;
        }
    }

    /// <summary>What you'd hear before you see it.</summary>
    public static string Sound(BarKind kind) => kind switch
    {
        BarKind.Tiki => "steel drums", BarKind.Pub => "a fiddle", BarKind.Lounge => "a slow piano", BarKind.Club => "the bass",
        BarKind.Biker => "guitars", BarKind.Arcade => "the bleeping", BarKind.Cantina => "trumpets", _ => "a humming noise",
    };

    static float Off(Vector3 a, Vector3 b) { a.y = b.y = 0f; return (a - b).magnitude; }

    /// <summary>The way from a door in words. <paramref name="wrong"/>: the other way, with a straight face.</summary>
    public static string Way(Transform door, Vector3 to, BarKind? kind, bool wrong = false)
    {
        _path ??= new NavMeshPath();
        int n = CityNavMesh.Path(door.position, to, _path, Corners, out float length);
        // Which way you turn when you come out: where the walk is after its first ten metres.
        Vector3 early = to, walked = door.position;
        float sum = 0f;
        for (int i = 1; i < n; i++)
        {
            float step = Off(Corners[i], walked);
            if (sum + step >= 10f || i == n - 1) { early = Vector3.Lerp(walked, Corners[i], step < .01f ? 1f : Mathf.Clamp01((10f - sum) / step)); break; }
            sum += step; walked = Corners[i];
        }
        Vector3 local = door.InverseTransformDirection(early - door.position);
        bool over = Mathf.Abs(local.x) < 3.5f && local.z > 0f;
        string turn = over ? wrong ? "Not over the road. Behind us" : "Straight over the road" : local.x > 0f != wrong ? "Right out of the door" : "Left out of the door";

        // The best thing to steer by: something you pass, or else something it stands next to.
        string by = null;
        float best = 30f;
        foreach (var p in Places)
        {
            if (Off(p.At, door.position) < 22f) continue;   // you're standing at it
            float near = Off(p.At, to);
            if (near < best * .8f) { best = near / .8f; by = "by " + p.Name; }
            for (int i = 1; i < n; i++)
            {
                Vector3 a = Corners[i - 1], b = Corners[i];
                float k = Mathf.Clamp01(Vector3.Dot(p.At - a, b - a) / Mathf.Max(.01f, (b - a).sqrMagnitude));
                float d = Off(p.At, Vector3.Lerp(a, b, k));
                if (d < best && near > 18f) { best = d; by = "past " + p.Name; }
            }
        }
        string far = n == 0 ? "somewhere round here" : length < 60f ? "just round the corner" : length < 120f ? "a couple of streets away" : "a fair walk";
        return by != null ? $"{by}. {turn}" : kind is BarKind k2 ? $"{far}. {turn}, then listen for {Sound(k2)}" : $"{far}. {turn}";
    }

    /// <summary>The nearest bar the crew hasn't been in, told by whoever stands at this door (null = they know them all).</summary>
    public static BarVenue Next(NightManager night, Vector3 from, int not, int skip = 0)
    {
        var bars = new List<BarVenue>();
        foreach (var bar in night.City.Bars) if (bar != null && bar.Index != not && !night.BarFound(bar.Index)) bars.Add(bar);
        if (bars.Count == 0) return null;
        bars.Sort((a, b) => Off(a.transform.position, from).CompareTo(Off(b.transform.position, from)));
        return bars[Mathf.Min(skip, bars.Count - 1)];
    }

    static int CountFound(NightManager night) { int n = 0; for (int i = 0; i < night.City.Bars.Count; i++) if (night.BarFound(i)) n++; return n; }

    /// <summary>What a barkeep says. Always true.</summary>
    public static string Barkeep(NightManager night, int venue)
    {
        var city = night.City;
        Transform door = venue == NightManager.MeetingVenue ? city.MeetingDoor : venue < city.Bars.Count ? city.Bars[venue].transform : null;
        if (door == null) return null;
        var next = Next(night, door.position, venue);
        // Enough for one night, or nothing left: the way home.
        if (city.Home != null && (next == null || CountFound(night) >= 3 && night.Night.Seed % 2 == venue % 2)) return $"home's {Way(door, city.Home.position, null)}. Look for the light in the sky";
        if (next == null) return "that's every bar in town. Go home";
        var bar = night.Concept(next.Index);
        string on = bar.Night == HouseNight.None ? "" : $", {bar.Rumour}";
        return $"there's {bar.AKind} {Way(door, next.transform.position, bar.Kind)}{on}";
    }

    /// <summary>What a drunk outside says (null = nothing to say). The same person always says the same about the same bar.</summary>
    public static string Drunk(NightManager night, PedestrianBody who, out bool wrong)
    {
        wrong = false;
        int dice = (who.Id * 7919 ^ night.Night.Seed) & 0x7fffffff;
        var bar = Next(night, who.transform.position, -1, dice % 2);
        if (bar == null) return null;
        wrong = dice / 7 % 3 == 0;
        var kind = night.Concept(bar.Index);
        // Nobody out here has a door to turn from: only what it's near.
        string near = null;
        float best = 45f;
        var places = Places;
        foreach (var p in places) { float d = Off(p.At, bar.transform.position); if (d < best && Off(p.At, who.transform.position) > 18f) { best = d; near = p.Name; } }
        if (near == null || wrong && places.Count < 2) { wrong = false; return $"{kind.AKind}? FOLLOW {Sound(kind.Kind)}!".ToUpperInvariant(); }
        if (wrong)
        {
            var not = places[dice / 31 % places.Count];
            if (not.Name == near || Off(not.At, bar.transform.position) < 45f) wrong = false; else near = not.Name;
        }
        return $"{kind.AKind}? {(dice % 5 < 2 ? "THINK IT'S" : "IT'S")} BY {near}!".ToUpperInvariant();
    }
}
