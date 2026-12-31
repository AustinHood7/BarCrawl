#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// The night starts in the first bar (Core Mode, solo host, about 25 s): out of the house into the room, one drink on the house,
/// no clock, no arrow; walking out of the door with the real controls starts the night. Logs/first_bar.txt, Logs/firstbar_*.png.
/// </summary>
public sealed class FirstBarReview : ReviewStage
{
    protected override string LogName => "first_bar";
    [MenuItem("BarCrawl/Test/First Bar Review")]
    static void Menu() => Begin<FirstBarReview>();

    bool Arrow()
    {
        var view = FindFirstObjectByType<HudView>();
        var compass = view.transform.Find("Root/Compass"); var route = view.transform.Find("Root/Route");
        return compass != null && compass.gameObject.activeInHierarchy && compass.GetComponentInParent<CanvasGroup>()?.alpha > .02f || route != null && route.gameObject.activeInHierarchy;
    }

    protected override IEnumerator Body()
    {
        yield return Until(() => _night.House && _night.House.Contains(_me.transform.position) && CityNavMesh.Ready, 15f);
        for (int theme = 0; theme < _night.City.ThemeCount; theme++)
        {
            yield return Go(theme, 4100 + theme * 77);
            string town = _night.Theme.displayName;
            Expect(_night.BarsFound == 0, $"{town}: nothing on the map yet");
            if (theme == 0) { var h = _night.House.transform.position; yield return Wait(.6f); View("firstbar_map", h + new Vector3(-5.0f, 2f, -.9f), h + new Vector3(-7f, 1.95f, -.9f), 62f); }
            if (theme == 0) yield return House(HouseSpot.Door, Vector3.back); else _night.LeaveHouse();
            yield return Wait(.8f);
            var door = _night.City.MeetingDoor;
            Vector3 p = door.InverseTransformPoint(_me.transform.position);
            Expect(_night.CurrentPhase == NightPhase.FirstBar && !_night.OutsideFirstBar(_me.transform.position) && p.z < -1.8f, $"{town}: inside {_night.City.MeetingBarName}, {-p.z:0.0} m behind the door, {(_me.transform.position - _night.City.MeetingOrderPoint.position).magnitude:0.0} m from the counter");
            var stands = Enumerable.Range(0, 4).Select(i => _night.ServerClaimSpawnPoint((ulong)(i == 0 ? _me.OwnerClientId : 90UL + (ulong)i))).ToList();
            Expect(stands.Distinct().Count() == 4 && stands.All(s => !_night.OutsideFirstBar(s.position)), $"room for four: {string.Join(", ", stands.Select(s => door.InverseTransformPoint(s.position).ToString("0.0")))}");
            ((Dictionary<ulong, int>)typeof(NightManager).GetField("_spawnSlots", Hidden).GetValue(_night)).Keys.Where(k => k >= 90).ToList().ForEach(k => ((Dictionary<ulong, int>)typeof(NightManager).GetField("_spawnSlots", Hidden).GetValue(_night)).Remove(k));
            Shot($"firstbar_{theme}");
            yield return Wait(2f);
            Expect(_night.ClockMinutes == 0f && _night.CurrentPhase == NightPhase.FirstBar && !Arrow(), "no clock, no arrow");

            Stand(_night.City.MeetingOrderPoint.position - Vector3.up, _night.City.MeetingOrderPoint.position - door.forward);
            yield return Wait(.4f);
            int cash = _me.Cash;
            float sober = _pc.Drunkness.Drunk;
            string refused = null;
            void No(string why) => refused = why;
            _night.PurchaseRejected += No;
            _night.RequestBuy(Drinks.MenuFor(0, NightManager.MeetingVenue).First(d => Drinks.Get(d).Alcoholic), NightManager.MeetingVenue);
            yield return Wait(.5f);
            Expect(_me.Pregames == 1 && _me.Cash == cash && _pc.Drunkness.Drunk > sober, $"one on the house: ${_me.Cash}, drunk {sober:0.00} to {_pc.Drunkness.Drunk:0.00}");
            Note("barkeep: " + Directions.Barkeep(_night, NightManager.MeetingVenue));
            if (theme == 0) Shot("firstbar_drink");
            _night.RequestBuy(Drinks.MenuFor(0, NightManager.MeetingVenue).First(d => Drinks.Get(d).Alcoholic), NightManager.MeetingVenue);
            yield return Wait(.4f);
            _night.PurchaseRejected -= No;
            Expect(_me.Pregames == 1 && refused != null, "the second one: " + refused);

            // On your own two feet.
            Stand(door.TransformPoint(new Vector3(0f, -1f, -3.2f)), door.position);
            yield return Wait(.3f);
            _in.MoveOverride = Vector2.up;
            float t0 = Time.time;
            yield return Until(() => _night.CurrentPhase == NightPhase.Run, 6f);
            float at = door.InverseTransformPoint(_me.transform.position).z;
            Expect(_night.CurrentPhase == NightPhase.Run && at > -1.2f && at < 1.5f, $"out of the door after {Time.time - t0:0.0} s: the night is on, nobody was moved ({at:0.0} m)");
            yield return Wait(.6f);
            _in.MoveOverride = Vector2.zero;
            yield return Wait(.4f);
            Expect(!Arrow() && _me.Pregames == 1 && _pc.Drunkness.Drunk > sober, "no arrow outside; still a little drunk");
            Shot($"firstbar_street_{theme}");

            // Walking into a bar puts it on the map at home.
            var bar = _night.City.Bars[1];
            Stand(bar.transform.position - Vector3.up * 1.2f, bar.transform.position - bar.transform.forward);
            yield return Wait(.5f);
            Expect(!_night.BarFound(1), "standing outside a bar isn't finding it");
            Stand(bar.OrderPoint.position - Vector3.up, bar.OrderPoint.position + bar.OrderPoint.forward * -2f);
            yield return Wait(.6f);
            Expect(_night.BarFound(1) && !_night.BarFound(0), "inside it is");
            Note("barkeep: " + Directions.Barkeep(_night, 1));
            _night.ServerPlayerReachedHome(_me.OwnerClientId);
            yield return Wait(.6f);
            if (theme == 0) { var h = _night.House.transform.position; View("firstbar_map_found", h + new Vector3(-5.0f, 2f, -.9f), h + new Vector3(-7f, 1.95f, -.9f), 62f); }
            _night.CompleteHome();
            yield return Wait(.3f);
            int seed = _night.Night.Seed;
            _night.StartNextNight();
            yield return Until(() => _night.InHouse && _night.Night.Seed != seed && _night.City.Seed == _night.Night.Seed && CityNavMesh.Ready, 20f);
            Expect(_night.BarsFound == 0 && _me.Pregames == 0, "a new night: a new map, a new drink");
            yield return Wait(.4f);
        }
    }
}

/// <summary>
/// Can you find your way by light and sound alone? (Core Mode, solo host, about a minute.) In two cities of every theme: what there
/// is to see or hear from each bar's door, then somebody who knows nothing walks out of the first bar, goes after whatever
/// glows or plays, wanders when nothing does, and has to get home after three bars. Sight is a ray against the buildings.
/// The walker is a point on the navmesh, not the player: this measures the city, not the fun. Logs/explore.txt, Logs/explore_*.png.
/// </summary>
public sealed class ExploreReview : ReviewStage
{
    protected override string LogName => "explore";
    [MenuItem("BarCrawl/Test/Explore Review")]
    static void Menu() { SessionState.SetBool("Explore.cost", false); Begin<ExploreReview>(); }
    [MenuItem("BarCrawl/Test/Explore Review (what it costs)")]
    static void MenuCost() { SessionState.SetBool("Explore.cost", true); Begin<ExploreReview>(); }

    // The same views with and without the lights and tunes that lead you, back and forth, so a slow moment hits both.
    IEnumerator Cost()
    {
        yield return Go(ThemeOf(t => t.displayName == "Midtown"), 5593);
        yield return Until(() => _leads.Reached, 6f);
        yield return Wait(2f);
        var with = new List<float>(); var without = new List<float>();
        foreach (var bar in _night.City.Bars)
        {
            CityNavMesh.Sample(bar.transform.position + bar.transform.forward * 4f, 3f, out var at);
            Stand(at, at + bar.transform.right);
            for (int k = 0; k < 4; k++)
            {
                bool on = k is 0 or 3;
                _leads.enabled = on;
                yield return Wait(.6f);
                float end = Time.realtimeSinceStartup + 1.3f;
                while (Time.realtimeSinceStartup < end) { yield return null; (on ? with : without).Add(Time.unscaledDeltaTime * 1000f); }
            }
        }
        _leads.enabled = true;
        with.Sort(); without.Sort();
        float a = with[with.Count / 2], b = without[without.Count / 2];
        Expect(a - b < 1f, $"a frame: {a:0.00} ms with the leads, {b:0.00} without; the slowest 5%: {with[with.Count * 95 / 100]:0.0} and {without[without.Count * 95 / 100]:0.0} ({with.Count} + {without.Count} frames)");
    }

    const float Pace = 4.2f, Step = 4f, EyeHeight = 1.65f;
    CityLeads _leads;
    NavMeshPath _path;
    readonly Vector3[] _corners = new Vector3[128];

    static bool Open(Vector3 a, Vector3 b) => !Physics.Linecast(a, b, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.rigidbody != null;

    // The glow over the roof, or the sign over the pavement.
    bool Sees(Vector3 ground, BarVenue bar, out string what)
    {
        Vector3 eye = ground + Vector3.up * EyeHeight, glow = _leads.GlowOf(bar.Index);
        what = "sign";
        Vector3 sign = bar.transform.position + bar.transform.forward * .2f + Vector3.up * 5f;
        if ((sign - eye).magnitude < 75f && Open(eye, sign)) return true;
        what = "glow";
        float lift = _leads.LiftOf(bar.Index);
        if ((glow - eye).magnitude > (lift > 0f ? CityLeads.TallReach : 130f)) return false;
        Vector3 side = Vector3.Cross(Vector3.up, glow - eye).normalized;
        foreach (var off in new[] { Vector3.up * lift, Vector3.zero, Vector3.up * 6f, side * 5f + Vector3.up * 3f, side * -5f + Vector3.up * 3f }) if (Open(eye, glow + off)) return true;
        return false;
    }
    bool SeesHome(Vector3 ground)
    {
        Vector3 eye = ground + Vector3.up * EyeHeight, top = _leads.HomeSign;
        return Open(eye, top) || Open(eye, top + Vector3.up * 3.5f) || Open(eye, top + Vector3.down * 3f) || (top - eye).magnitude < CityLeads.BeamReach && (Open(eye, new Vector3(top.x, _leads.BeamTop, top.z)) || Open(eye, new Vector3(top.x, (_leads.BeamTop + top.y) * .5f, top.z)));
    }
    static bool Hears(Vector3 ground, BarVenue bar) => CityLeads.Heard(Flat(bar.transform.position - ground).magnitude) > .06f;

    Vector3 Toward(Vector3 from, Vector3 to, float far)
    {
        int n = CityNavMesh.Path(from, to, _path, _corners, out _);
        for (int i = 1; i < n; i++)
        {
            float d = (_corners[i] - from).magnitude;
            if (d >= far) return Vector3.Lerp(from, _corners[i], far / d);
            far -= d; from = _corners[i];
        }
        return from;
    }

    protected override IEnumerator Body()
    {
        yield return Until(() => _night.House && CityNavMesh.Ready, 15f);
        _path = new NavMeshPath();
        _leads = _night.GetComponent<CityLeads>();
        if (SessionState.GetBool("Explore.cost", false)) { yield return Cost(); yield break; }
        var lostAll = new List<float>(); var legs = new List<float>();
        for (int run = 0; run < _night.City.ThemeCount * 2; run++)
        {
            int theme = run / 2;
            yield return Go(theme, 5200 + run * 131);
            yield return Until(() => _leads.HomeSign != default && _leads.GlowOf(0) != default && _leads.Reached, 4f);
            var city = _night.City; var layout = PedestrianSystem.Instance.Layout;
            string town = $"{_night.Theme.displayName} {_night.Night.Seed}";
            Note($"── {town}: {string.Join(", ", Enumerable.Range(0, city.Bars.Count).Select(i => _night.Concept(i).Kind))}; landmarks {string.Join(", ", Directions.Places.Select(p => p.Name))}");
            Expect(city.Bars.Select(b => b.NeonColor).Distinct().Count() == city.Bars.Count, "every bar its own colour");

            // From every bar's door: how far to walk before there's something to go after?
            var doors = city.Bars.Select(b => (b.BarName, at: b.transform, i: b.Index)).ToList();
            doors.Insert(0, (city.MeetingBarName, city.MeetingDoor, -1));
            foreach (var (name, at, index) in doors)
            {
                float best = 99f; string lead = "nothing"; bool home = false;
                CityNavMesh.Sample(at.position, 2f, out var start);
                var spots = new List<(Vector3 p, float d)> { (start, 0f) };
                foreach (float r in new[] { 8f, 16f, 24f, 32f }) for (int k = 0; k < 12; k++)
                    if (CityNavMesh.Sample(start + Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward * r, 2f, out var q) && CityNavMesh.Path(start, q, _path, _corners, out float len) > 0 && len < r * 1.5f) spots.Add((q, len));
                foreach (var (p, d) in spots)
                {
                    if (SeesHome(p)) home = true;
                    if (d >= best) continue;
                    foreach (var b in city.Bars)
                    {
                        if (b.Index == index) continue;
                        if (Sees(p, b, out string what)) { best = d; lead = $"{what} of {_night.Concept(b.Index).Kind} at {(b.transform.position - p).magnitude:0} m"; break; }
                        if (Hears(p, b)) { best = d; lead = $"music of {_night.Concept(b.Index).Kind} at {(b.transform.position - p).magnitude:0} m"; }
                    }
                }
                var board = _leads.BoardAt(at);
                if (best > 34f && board != null)
                {
                    best = 0f; lead = $"a board: {board.GetComponentInChildren<TMPro.TextMeshPro>().text.Replace("\n", " / ")}";
                    View($"explore_board_{run}_{index}", at.position + at.forward * .3f + Vector3.up * .6f, board.transform.position + Vector3.up * .75f, 62f);
                }
                Expect(best <= 34f, $"{name}: {(best == 0f ? "at the door" : $"after {best:0} m")}, {lead}{(home ? "; home's sign in reach" : "")}   |  \"{Directions.Barkeep(_night, index)}\"");
            }

            // Somebody who knows nothing.
            var seen = new HashSet<int>(); var crossings = new List<Vector3>();
            foreach (float x in layout.xs) foreach (float z in layout.zs) if (CityNavMesh.Sample(layout.World(new Vector3(x, 0f, z)), 6f, out var c)) crossings.Add(c);
            var been = new HashSet<Vector3>();
            CityNavMesh.Sample(city.MeetingDoor.position, 2f, out var here);
            Vector3 heading = city.MeetingDoor.forward; float walked = 0f, lost = 0f, spell = 0f, longest = 0f, leg = 0f; int got = 0, spells = 0; var story = new List<string>();
            Vector3? wander = null, last = null; float memory = 0f;   // a light that slips behind a house isn't forgotten at once
            while (walked < 2400f)
            {
                foreach (var c in crossings) if (Flat(c - here).magnitude < 9f) been.Add(c);
                Vector3? go = null;
                if (got < 3)
                {
                    BarVenue target = null; float near = float.MaxValue;
                    foreach (var b in city.Bars) if (!seen.Contains(b.Index)) { float d = Flat(b.transform.position - here).magnitude; bool see = Sees(here, b, out _); if ((see || Hears(here, b)) && d + (see ? 0f : 25f) < near) { near = d + (see ? 0f : 25f); target = b; } }
                    if (target != null)
                    {
                        go = target.transform.position;
                        if (Flat(target.transform.position - here).magnitude < 4f)
                        {
                            seen.Add(target.Index); got++; legs.Add(leg / Pace);
                            story.Add($"{_night.Concept(target.Index).Kind} {leg / Pace:0} s"); leg = 0f; wander = last = null; continue;
                        }
                    }
                }
                else if (SeesHome(here) || Flat(city.Home.position - here).magnitude < 25f)
                {
                    go = city.Home.position;
                    if (Flat(city.Home.position - here).magnitude < 5f) { story.Add($"home {leg / Pace:0} s"); break; }
                }
                if (go != null) { last = go; memory = 48f; }
                else if (last != null && memory > 0f) { go = last; memory -= Step; }
                if (go == null)
                {
                    if (spell == 0f) spells++;
                    if (wander == null || Flat(wander.Value - here).magnitude < 9f)
                    {
                        // The next corner that lies ahead and is new.
                        wander = crossings.Where(c => Flat(c - here).magnitude > 9f).OrderBy(c => Flat(c - here).magnitude + (been.Contains(c) ? 70f : 0f) + Vector3.Angle(Flat(c - here), heading) * .25f).First();
                    }
                    go = wander; lost += Step; spell += Step; longest = Mathf.Max(longest, spell);
                }
                else { spell = 0f; wander = null; }
                Vector3 next = Toward(here, go.Value, Step);
                if ((next - here).sqrMagnitude < .04f) { been.Add(wander ?? here); wander = null; next = here + Vector3.zero; walked += Step; leg += Step; continue; }
                heading = Flat(next - here).normalized; here = next; walked += Step; leg += Step;
            }
            lostAll.Add(longest / Pace);
            Expect(got == 3 && story.Count == 4, $"{town}: {string.Join(", ", story)}; {walked / Pace:0} s on foot in all, without a lead {spells} times, {lost / Pace:0} s, the longest {longest / Pace:0} s");

            // Would you know it from a block away?
            if (run % 2 == 0)
                foreach (var b in city.Bars)
                {
                    foreach (float far in new[] { 45f, 38f, 30f, 22f })
                    {
                        bool done = false;
                        for (int k = 0; k < 24 && !done; k++)
                            if (CityNavMesh.Sample(b.transform.position + Quaternion.Euler(0f, k * 15f, 0f) * Vector3.forward * far, 2f, out var p) && Open(p + Vector3.up * EyeHeight, b.transform.position + Vector3.up * 3.5f + b.transform.forward * .6f))
                            { View($"explore_{theme}_{_night.Concept(b.Index).Kind}", p + Vector3.up * EyeHeight, b.transform.position + Vector3.up * 4f, 62f); done = true; }
                        if (done) break;
                    }
                    yield return null;
                }
            foreach (float back in new[] { 120f, 100f, 80f })
            {
                if (run % 2 != 0) break;
                if (CityNavMesh.Sample(city.Home.position + city.Home.forward * back, 12f, out var p) && SeesHome(p)) { View($"explore_{theme}_home", p + Vector3.up * EyeHeight, _leads.HomeSign - Vector3.up * 6f, 62f); break; }
            }
        }
        legs.Sort();
        Note($"walks from bar to bar: middle {legs[legs.Count / 2]:0} s, longest {legs[^1]:0} s; longest time without a lead {lostAll.Max():0} s");
    }
}
#endif
