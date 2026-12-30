#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Night types, danger levels and the city case (Core Mode), solo host, about a minute each. 1: both kinds of night at all five
/// levels, what is out there against what the card says. 2: the people themselves (bouncer, mugger, the war, the boss, bottles).
/// 3: what nights are worth (home, a goal, a disaster, one broken off, a full case), saving, old and broken saves, the results.
/// Logs/night_plan1-3.txt ("Finished: passed"), Logs/plan_*.png.
/// </summary>
public abstract class NightPlanStage : CityReviewBase
{
    protected NetworkList<NightManager.StreetStop> Stops => _night.ReviewStops;
    protected static int Id(int stop, int k) => 20000 + stop * 4 + k;
    protected T Private<T>(string field) => (T)typeof(NightManager).GetField(field, Hidden).GetValue(_night);
    protected void Phase(NightPhase p) => Var<NightPhase>("_phase").Value = p;
    protected IEnumerator Run()
    {
        _night.StartRun();
        yield return Until(() => _night.CurrentPhase == NightPhase.Run, 4f);
        yield return Wait(.4f);
    }
    protected int Stop(CrewRole role) { for (int i = 0; i < Stops.Count; i++) if (Stops[i].Role == role) return i; return -1; }
}

public sealed class NightPlanReview1 : NightPlanStage
{
    protected override string LogName => "night_plan1";
    [MenuItem("BarCrawl/Test/Night Plan Review 1")]
    static void Menu() => Begin<NightPlanReview1>();

    /// <summary>While you play as the host: every danger level can be picked at the plate. Nothing of it is saved.</summary>
    [MenuItem("BarCrawl/Test/Try Every Danger Level")]
    static void Lend() { if (Application.isPlaying && NightManager.Instance && NightManager.Instance.IsServer) NightManager.Instance.LendDanger(); }
    [MenuItem("BarCrawl/Test/Try Every Danger Level", true)]
    static bool CanLend() => Application.isPlaying;

    protected override IEnumerator Body()
    {
        yield return Until(() => _night.House && _night.House.Contains(_me.transform.position), 5f);
        var h = _night.House.transform.position;
        var o = _night.Offers;
        Note($"first cards: {o.A.Kind} {o.A.Goal}, {o.B.Kind} {o.B.Goal}, {o.C.Kind} {o.C.Goal}");
        yield return Wait(.8f);

        // Three hundred deals.
        var deal = typeof(NightManager).GetMethod("DealNights", Hidden);
        int both = 0, apart = 0, dark = 0; var goals = new Dictionary<NightGoal, int>(); var kinds = new HashSet<(int, NightKind)>();
        for (int i = 0; i < 300; i++)
        {
            var args = new object[] { o, 2 + i };
            deal.Invoke(_night, args);
            var d = (NightManager.CityOffers)args[0];
            var three = new[] { d.A, d.B, d.C };
            if (three.Any(c => c.Kind == NightKind.Stalker) && three.Any(c => c.Kind == NightKind.Turf)) both++;
            if (three.Select(c => c.Goal).Distinct().Count() == 3) apart++;
            foreach (var c in three)
            {
                goals[c.Goal] = goals.GetValueOrDefault(c.Goal) + 1; kinds.Add((c.Theme, c.Kind));
                if (c.Kind == NightKind.Turf && (c.Twist == Twist.PowerCut || c.Goal is NightGoal.Survive or NightGoal.Photo) || c.Kind == NightKind.Stalker && c.Goal == NightGoal.Crew || c.Goal == NightGoal.Find && c.GoalItem == Loot.None) dark++;
            }
        }
        Expect(both == 300 && apart == 300 && dark == 0 && kinds.Count == 6, $"300 deals: {both} with both kinds, {apart} with three goals, {dark} that make no sense, {kinds.Count} of 6 city and kind pairs; {string.Join(", ", goals.Select(g => g.Key + " " + g.Value))}");

        // Only what's open can be picked.
        _night.ServerSetDanger(4);
        Expect(_night.Danger == 1, "danger 4 is shut");
        yield return House(HouseSpot.Danger, Vector3.left);
        Expect(_night.Danger == 1, "the plate does nothing yet");
        _night.SetOpen(3);
        yield return House(HouseSpot.Danger, Vector3.left);
        Expect(_night.Danger == 2, $"pressed: danger {_night.Danger}");
        yield return House(HouseSpot.Danger, Vector3.left);
        yield return House(HouseSpot.Danger, Vector3.left);
        Expect(_night.Danger == 1, $"round to danger {_night.Danger}");
        yield return Wait(.4f);
        Shot("plan_plate");
        View("plan_cards", h + new Vector3(-5.2f, 2.05f, 1.75f), h + new Vector3(-8f, 2.05f, 1.75f), 50f);
        View("plan_wall", h + new Vector3(-3.4f, 1.7f, .8f), h + new Vector3(-8f, 1.9f, .8f), 66f);
        View("plan_case", h + new Vector3(-4.9f, 1.6f, .42f), h + new Vector3(-2.7f, 1.45f, .42f), 58f);
        View("plan_room", h + new Vector3(-7.2f, 1.9f, -4.2f), h + new Vector3(-2.7f, 1.2f, .4f), 70f);
        _night.SetOpen(5);

        float last = 0f;
        for (int k = 0; k < 2; k++)
            for (int level = 1; level <= 5; level++)
            {
                var kind = k == 0 ? NightKind.Stalker : NightKind.Turf;
                Phase(NightPhase.Briefing);
                _night.ServerSetDanger(level);
                yield return Go((level + k) % 3, 5000 + level * 37 + k * 1000, Twist.None, kind, NightGoal.Bank);
                yield return Until(() => _night.SkinsNow.Count >= NightPlan.For(kind, level).Skins, 6f);
                yield return Wait(.3f);
                var rules = NightPlan.For(kind, level);
                string what = $"{NightPlan.Name(kind)} {level} in {_night.Theme.displayName}";
                yield return Run();
                bool good = true; int people = 0, armed = 0; var there = new List<CrewRole>();
                for (int i = 0; i < Stops.Count; i++)
                {
                    var s = Stops[i];
                    if (s.Role == CrewRole.Old) continue;
                    if (s.Side != 2) there.Add(s.Role);
                    good &= s.CrewSize == NightPlan.Size(s.Role, level);
                    for (int n = 0; n < s.CrewSize; n++)
                    {
                        var b = Crowd.Find(Id(i, n));
                        if (b == null) { good = false; Note($"nobody at {s.Role} {n}"); continue; }
                        people++;
                        if (b.Combat == null || b.Combat.Profile.blocks != (s.Role == CrewRole.Bouncer && n == 2) || b.Combat.Profile.mugs != (s.Role == CrewRole.Mugger)) { good = false; Note($"{s.Role} {n} fights like somebody else"); }
                        if (s.Role == CrewRole.Armed) armed++;
                    }
                }
                Expect(good && there.OrderBy(r => r).SequenceEqual(rules.Crews.OrderBy(r => r)), $"{what}: {string.Join(", ", there)}, {people} people");
                int bottles = GrabbableProp.All.Count(p => p != null && p.IsSpawned && p.NpcHolder >= 20000);
                Expect(bottles == armed, $"{bottles} bottles and pipes in {armed} hands");
                Expect(_night.SkinsNow.Count == rules.Skins, $"{_night.SkinsNow.Count} skin suits");
                float pay = _night.NightPay;
                Expect(level == 1 ? pay is 1f or 1.25f : Mathf.Abs(pay / last - 1.5f) < .01f, $"pays x{pay:0.##}; card: \"{NightPlan.Threats(kind, level)}\"");
                last = pay;
                yield return Until(() => _night.BlackoutNow.Start > 0, 1.5f);
                bool cut = _night.BlackoutNow.Start > 0;
                Expect(kind == NightKind.Stalker ? cut : !cut || rules.Surprise > 0f, cut ? $"the lights go {_night.BlackoutNow.Start - Var<double>("_runStart").Value:0} s in" : "no blackout");
                Expect(_night.GoalLine != null && _night.GoalNow.Need > 0, $"goal: {_night.GoalLine}");
                if (kind == NightKind.Stalker && level == 5)
                {
                    // The first one over, the second one planned. And after that no more.
                    double first = _night.BlackoutNow.Start;
                    _night.BlackoutSkip((float)(_night.BlackoutNow.End - _night.BlackoutNow.Start) + 20f);
                    yield return Until(() => _night.BlackoutNow.Start > NetworkManager.Singleton.ServerTime.Time, 4f);
                    Expect(_night.BlackoutNow.Start > NetworkManager.Singleton.ServerTime.Time + 20, "and it goes dark again later");
                    _night.BlackoutSkip((float)(_night.BlackoutNow.End - _night.BlackoutNow.Start) + 20f);
                    yield return Wait(2f);
                    Expect(_night.BlackoutNow.Start < NetworkManager.Singleton.ServerTime.Time, "not a third time");
                }
            }
        // Turf nights that go dark: rare.
        int surprises = 0;
        for (int s = 0; s < 2000; s++) if (new System.Random((s * 7919) ^ 0x5A12).NextDouble() < NightPlan.For(NightKind.Turf, 3).Surprise) surprises++;
        Expect(surprises is > 120 and < 380, $"{surprises / 20f:0.0}% of turf nights go dark after all");
    }
}

public sealed class NightPlanReview2 : NightPlanStage
{
    protected override string LogName => "night_plan2";
    [MenuItem("BarCrawl/Test/Night Plan Review 2")]
    static void Menu() => Begin<NightPlanReview2>();

    void Hit(int id, float force, PedHitKind kind) { var b = Crowd.Find(id); if (b) PedestrianNet.ReportHit(id, Flat(b.transform.position - _me.transform.position).normalized * force, kind, kind == PedHitKind.Punch ? GuardDirection.Left : GuardDirection.None); }
    static float Hp(PedestrianBody b) => b.Combat.Health(Time.time);

    IEnumerator Night(int level, NightGoal goal, int theme, int seed)
    {
        Phase(NightPhase.Briefing);
        _night.SetOpen(5); _night.ServerSetDanger(level);
        yield return Go(theme, seed, Twist.None, NightKind.Turf, goal);
        yield return Run();
    }

    // In front of one of them, close.
    void Before(PedestrianBody b, float far)
    {
        Vector3 at = b.transform.position + b.transform.forward * far;
        if (CityNavMesh.Sample(at, 1f, out var g)) at = g;
        Stand(at, b.transform.position);
    }

    IEnumerator Beat(int id)
    {
        var b = Crowd.Find(id);
        for (int i = 0; i < 40 && b && !b.Combat.Scared(Time.time) && b.Current is not (PedestrianBody.State.Down or PedestrianBody.State.GettingUp); i++)
        {
            Before(b, 1.1f);
            Hit(id, i % 3 == 0 ? 6f : 8f, i % 3 == 0 ? PedHitKind.Kick : PedHitKind.Punch);
            yield return Wait(.22f);
        }
        Note($"  {id}: {b.Current}, {Hp(b):P0}, scared {b.Combat.Scared(Time.time)}, me {_me.Health:0}");
    }

    protected override IEnumerator Body()
    {
        // Temp/plan.part = some of the letters, to look at one thing.
        string part = System.IO.File.Exists("Temp/plan.part") ? System.IO.File.ReadAllText("Temp/plan.part") : "abcde";
        if (part.Contains('a')) yield return Bottles();
        if (part.Contains('b')) yield return Mugger();
        if (part.Contains('c')) yield return Bouncer();
        if (part.Contains('d')) yield return War();
        if (part.Contains('e')) yield return Boss();
    }

    // Bottles and pipes, and a whole crew beaten.
    IEnumerator Bottles()
    {
        yield return Night(2, NightGoal.Crew, 1, 6101);
        int armed = Stop(CrewRole.Armed);
        var one = Crowd.Find(Id(armed, 0));
        Before(one, 3.4f);
        yield return Wait(1.2f);
        View("plan_armed", one.transform.position + one.transform.forward * 3.2f + Vector3.up * 1.5f, one.transform.position + Vector3.up * 1.1f, 55f);
        Shot("plan_goal");
        yield return Until(() => Stops[armed].Used, 3f);
        Expect(Stops[armed].Used, "they come for me");
        for (int k = 0; k < 2; k++) yield return Beat(Id(armed, k));
        yield return Until(() => _night.GoalDone, 2f);
        Expect(_night.GoalDone, $"both down: goal done ({_night.GoalLine})");
        Expect(Purse.HasMet(Foe.Armed) && Purse.HasBeaten(Foe.Armed) && Purse.Tonight(CapsFor.First) == NightPlan.MeetCaps + NightPlan.BeatCaps, $"first time: +{Purse.Tonight(CapsFor.First)} caps");
        Shot("plan_first");

    }

    // A mugger does what his name says.
    IEnumerator Mugger()
    {
        yield return Wait(1f);
        yield return Night(1, NightGoal.Bank, 1, 6102);
        int mug = Stop(CrewRole.Mugger);
        var thief = Crowd.Find(Id(mug, 0));
        _me.Cash = 100;
        Before(thief, 3f);
        foreach (var hit in Physics.RaycastAll(_me.transform.position, (Stops[mug].Position + Vector3.up - _me.transform.position).normalized, 3.2f, ~0, QueryTriggerInteraction.Ignore)) Note($"  in the way: {hit.collider.name} of {hit.collider.transform.root.name}/{hit.collider.transform.parent?.name} at {hit.distance:0.0}");
        PedestrianNet.Calm = false;
        for (int i = 0; i < 40 && thief.Loot == 0; i++) { yield return Wait(.5f); if (i % 3 == 0) Note($"  {thief.Current} {(thief.transform.position - _me.transform.position).magnitude:0.0} m, engaged {thief.Combat.Engaged}, used {Stops[mug].Used} at {(Stops[mug].Position - _me.transform.position).magnitude:0.0} m, clear {NetworkPlayer.Clear(Stops[mug].Position + Vector3.up * 1.2f, _me.transform.position + Vector3.up * .4f)}, me {_me.Health:0} {(_me.KnockedOut ? "out" : "")}"); }
        Expect(thief.Loot > 0 && _me.Cash < 100, $"mugged: ${_me.Cash} left, he has ${thief.Loot}");
        PedestrianNet.Calm = true;

    }

    // The bouncer's wall.
    IEnumerator Bouncer()
    {
        yield return Wait(.5f);
        yield return Night(3, NightGoal.Bank, 1, 6103);
        int bounce = Stop(CrewRole.Bouncer);
        var wall = Crowd.Find(Id(bounce, 2));
        Before(wall, 1.2f);
        yield return Wait(.6f);
        View("plan_bouncer", wall.transform.position + wall.transform.forward * 3f + wall.transform.right * .8f + Vector3.up * 1.5f, wall.transform.position + Vector3.up * 1.1f, 55f);
        // Every time his arms are up, one from the front.
        int tried = 0; float lost = 0f;
        for (float end = Time.time + 9f; Time.time < end && tried < 4;)
        {
            if (!wall.Walled) { yield return null; continue; }
            Before(wall, 1.2f);
            float was = Hp(wall);
            Hit(wall.Id, 7f, PedHitKind.Punch); tried++;
            yield return Wait(.3f);
            lost += was - Hp(wall);
        }
        float after = Hp(wall);
        Expect(tried >= 3 && lost < .01f, $"{tried} punches into his arms: {after:P0} left");
        Before(wall, 1.2f); yield return Until(() => wall.Walled, 3f); Hit(wall.Id, 6f, PedHitKind.Kick);
        yield return Wait(.35f);
        float before = Hp(wall);
        for (int i = 0; i < 3; i++) { Before(wall, 1.2f); Hit(wall.Id, 7f, PedHitKind.Punch); yield return Wait(.3f); Note($"  {wall.Current} {wall.GuardSide} walled {wall.Walled} {Hp(wall):P0} me {_me.Health:0}"); }
        Expect(Hp(wall) < before - .1f || wall.Current == PedestrianBody.State.Down, $"kicked open, then three punches: {before:P0} to {Hp(wall):P0}");

    }

    // A war, with nobody near it, and then with me.
    IEnumerator War()
    {
        yield return Night(4, NightGoal.Bank, 1, 6104);
        int war = Stop(CrewRole.War);
        Expect(war >= 0 && Stops[war].Side == 1 && Stops[war + 1].Side == 2, "two crews face to face");
        var left = Crowd.Find(Id(war, 2)); var right = Crowd.Find(Id(war + 1, 2));
        Vector3 mid = (left.transform.position + right.transform.position) * .5f, side = Vector3.Cross(Vector3.up, (right.transform.position - left.transform.position).normalized);
        if (!NetworkPlayer.Clear(mid + Vector3.up * 1.5f, mid + side * 5f + Vector3.up * 1.7f)) side = -side;
        if (!Lane(mid + side * 11f, 2f, out var off, out _)) off = mid + side * 11f;
        Stand(off, mid);
        int scraps = 0;
        for (int i = 0; i < 12; i++) { yield return Wait(.2f); if (left.Scrapping || right.Scrapping) scraps++; if (i % 4 == 1) View("plan_war" + i / 4, mid + side * 4.5f + Vector3.up * 1.7f, mid + Vector3.up, 55f); }
        Expect(scraps >= 8 && !Stops[war].Used, $"they're at each other ({scraps} of 12 looks)");
        Stand(mid + side * 1.2f, mid);
        yield return Until(() => Stops[war].Used && Stops[war + 1].Used, 4f);
        yield return Wait(.6f);
        Expect(Stops[war].Used && Stops[war + 1].Used && After >= 2, $"in between: {After} after me");

    }

    // The boss.
    IEnumerator Boss()
    {
        yield return Night(5, NightGoal.Crew, 1, 6105);
        int crew = Stop(CrewRole.Boss);
        var boss = Crowd.Find(Id(crew, 3));
        int suits = _night.SkinsNow.Count;
        Before(boss, 3f);
        yield return Until(() => Stops[crew].Used, 4f);
        for (int k = 0; k < 2; k++) yield return Beat(Id(crew, k));
        yield return Until(() => _night.SkinsNow.Count > suits, 4f);
        Expect(_night.SkinsNow.Count == suits + 1 && _night.SkinsNow[suits].Ped == boss.Id && _night.SkinsNow[suits].Mode >= SkinMode.Turning, "two of his down: the boss splits");
        yield return Wait(1.2f);
        var it = _night.SkinBody(suits);
        if (it) View("plan_boss", _me.transform.position + Vector3.up * .8f, it.Position + Vector3.up * 1.6f, 62f);
        yield return Wait(4f);
        it = _night.SkinBody(suits);
        Expect(it != null && _night.SkinsNow[suits].Mode is not (SkinMode.Wearing or SkinMode.None), $"and there's an alien ({(it ? _night.SkinsNow[suits].Mode : SkinMode.None)})");
        if (it) View("plan_boss_after", _me.transform.position + Vector3.up * .8f, it.Position + Vector3.up * 1.4f, 62f);
        Expect(Purse.HasMet(Foe.Boss), "met the boss");
        yield return Beat(Id(crew, 2));
        yield return Wait(.3f);
        Expect(_night.GoalDone, "his three down is a crew beaten");
    }
}

public sealed class NightPlanReview3 : NightPlanStage
{
    protected override string LogName => "night_plan3";
    [MenuItem("BarCrawl/Test/Night Plan Review 3")]
    static void Menu() => Begin<NightPlanReview3>();

    void Earn(int dollars) => Private<NetworkList<NightManager.DrinkRecord>>("_drinks").Add(new NightManager.DrinkRecord { Client = _me.OwnerClientId, Bar = 900 + _night.Night.Number, Reward = dollars });

    // A night in this city. How it ends: h = home, s = the sun, q = broken off by the host, e = home at once without a drink.
    IEnumerator Night(char end, bool goal, int theme = 1)
    {
        if (_night.CurrentPhase == NightPhase.Home) { _night.CompleteHome(); yield return Wait(.3f); }
        if (_night.CurrentPhase == NightPhase.Score) { int was = _night.Night.Seed; _night.StartNextNight(); yield return Until(() => _night.Night.Seed != was && _night.City.Seed == _night.Night.Seed, 15f); }
        yield return Go(theme, 6200 + _night.Night.Number * 11 + end, Twist.None, NightKind.Turf, NightGoal.Crew);
        yield return Run();
        if (goal) _night.ServerGoal(NightGoal.Crew);
        if (end is 'h' or 's') Earn(100);
        if (end is 'h' or 'e') _night.ServerPlayerReachedHome(_me.OwnerClientId);
        if (end == 's') Clock(100000f);
        if (end == 'q') _night.CompleteRun();
        yield return Until(() => _night.CurrentPhase == NightPhase.Home, 4f);
        yield return Wait(.5f);
    }

    int Clues(int theme = 1) => _night.CaseNow.Of(theme);

    protected override IEnumerator Body()
    {
        Expect(_night.CaseNow.Open == 1 && _night.CaseNow.Clues == 0, "a new house: danger 1, no clues");
        yield return Night('s', false);
        var t = _night.LastTally;
        Expect(Clues() == 1 && t.Night == 1 && t.Home == 0 && t.Goal == 0 && t.Opened == 0 && _night.CaseNow.Open == 1, $"the sun came up on me: {Clues()} clue, nothing opened");
        Shot("plan_results_bad");
        yield return Night('q', true);
        Expect(Clues() == 1 && !_night.LastTally.Counted, "broken off with the goal done: nothing");
        yield return Night('e', false);
        Expect(Clues() == 1 && !_night.LastTally.Counted && _night.CaseNow.Open == 1, "straight home without a drink: nothing");
        int fund = _night.HouseNow.Fund;
        yield return Night('h', true);
        t = _night.LastTally;
        Expect(Clues() == 7 && t.Goal == 3 && t.Home == 2 && t.Night == 1 && t.Opened == 2 && _night.CaseNow.Open == 2, $"goal and home: {Clues()} clues, danger {t.Opened} opened");
        Shot("plan_results");
        fund = _night.HouseNow.Fund; int caps = Purse.Caps;
        yield return Night('h', true);
        t = _night.LastTally;
        Expect(Clues() == 10 && t.PaidCase && _night.CaseNow.HasPaid(1) && Purse.Tonight(CapsFor.Case) == NightPlan.CaseCaps && t.Opened == 0 && _night.CaseNow.Open == 2, $"full: +{Purse.Tonight(CapsFor.Case)} caps, danger 1 again opens nothing");
        Expect(_night.HouseNow.Fund >= fund + NightPlan.CaseCash + 100, $"crew money ${fund} to ${_night.HouseNow.Fund}");
        Shot("plan_results_full");
        yield return Night('h', true);
        Expect(Clues() == 10 && !_night.LastTally.PaidCase && Purse.Tonight(CapsFor.Goal) == NightPlan.LateGoalCaps, $"once only; the goal pays {Purse.Tonight(CapsFor.Goal)} caps instead");
        _night.ServerSetDanger(2);
        yield return Night('h', false, 0);
        Expect(_night.CaseNow.Open == 3 && Clues(0) == 3, $"home on 2: open to {_night.CaseNow.Open}, the other city has {Clues(0)}");
        yield return Night('s', false, 2);

        // The board with all of that on it.
        _night.CompleteHome(); yield return Wait(.3f);
        int old = _night.Night.Seed; _night.StartNextNight();
        yield return Until(() => _night.Night.Seed != old && _night.City.Seed == _night.Night.Seed, 15f);
        // Two pictures from Midtown on the fridge.
        var fridge = Private<List<Photo>>("_fridge");
        for (int i = 0; i < 2; i++)
        {
            var tex = new Texture2D(64, 48); var c = new Color32[64 * 48];
            for (int k = 0; k < c.Length; k++) c[k] = Color.HSVToRGB(.55f + .3f * i, .7f, k / (float)c.Length);
            tex.SetPixels32(c); tex.Apply();
            fridge.Add(new Photo { Info = new PhotoInfo { Id = 900 + i, City = PhotoInfo.FitCity("Midtown") }, Jpg = tex.EncodeToJPG() });
            Destroy(tex);
        }
        typeof(NightManager).GetProperty("PhotoVersion").SetValue(_night, _night.PhotoVersion + 1);
        yield return Wait(1.2f);
        var h = _night.House.transform.position;
        Expect(_night.House.GetComponentsInChildren<Renderer>().Count(r => r.sharedMaterial && r.sharedMaterial.name.StartsWith("Clue photo")) == 2, "two of Midtown's clues are our own pictures");
        View("plan_board", h + new Vector3(-4.7f, 1.6f, .42f), h + new Vector3(-2.7f, 1.45f, .42f), 58f);
        View("plan_cards_late", h + new Vector3(-5.2f, 2.05f, 1.75f), h + new Vector3(-8f, 2.05f, 1.75f), 50f);

        // Closing and opening again.
        var kept = _night.CaseNow;
        Var<NightManager.CaseState>("_case").Value = default;
        _night.ReloadCase();
        Expect(_night.CaseNow.Equals(kept), $"read back the same: {_night.PackCase(_night.CaseNow)}");
        foreach (string bad in new[] { "", "{", "null", "[1,2]", "{\"danger\":99,\"open\":-4,\"cities\":[null,{\"city\":\"Nowhere\",\"clues\":7},{\"city\":\"Brooklyn\",\"clues\":400}]}" })
        {
            var c = _night.UnpackCase(bad);
            Expect(c.Danger == 1 && c.Open == 1 && c.Of(0) <= 10 && c.Of(1) <= 10 && c.Of(2) <= 10, $"a save that says '{bad}': danger 1, {c.Of(0)}, {c.Of(1)}, {c.Of(2)} clues");
        }
        // Levels lent for a try don't end up in the save.
        _night.LendDanger(); _night.ServerSetDanger(5);
        var saved = _night.UnpackCase(SaveFile.GetString(NightManager.CaseKey, ""));
        Expect(_night.Danger == 5 && saved.Open == 3 && saved.Danger == 3, $"danger 5 on loan; saved: danger {saved.Danger} of {saved.Open}");
        // A purse from before all this.
        int now = Purse.Caps;
        Purse.Unpack("{\"caps\":123,\"owned\":6}");
        Expect(Purse.Caps == 123 && !Purse.HasMet(Foe.Mugger), "an old purse keeps its caps and has met nobody");
    }
}
#endif
