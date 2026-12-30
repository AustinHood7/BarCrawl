#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// BarCrawl/Test/Blackout Review: solo host, a few minutes fast-forwarded. The omens, the power going block by block, the last
/// lamp, what stands under it, and then the hunt: following a trail round a corner, a noise, seen and chased, outrun, hiding with
/// the breath held, hiding with a hiccup, watched getting in, pulled out and carried; the power coming back, a new city.
/// Logs/blackout_review.txt (look for "Finished: passed"), Logs/blackout_*.png. Two machines: Check.exe ... -blackout.
/// BarCrawl/Test/Blackout Now (while playing as host) starts it ten seconds from now in the night you're in.
/// </summary>
public sealed class BlackoutReview : CityReviewBase
{
    protected override string LogName => "blackout_review" + _part;
    static int _part = 1;

    [MenuItem("BarCrawl/Test/Blackout Review 1 (the event)")]
    static void Event() { SessionState.SetInt("BlackoutPart", 1); Begin<BlackoutReview>(); }
    [MenuItem("BarCrawl/Test/Blackout Review 2 (the hunt)")]
    static void Hunt() { SessionState.SetInt("BlackoutPart", 2); Begin<BlackoutReview>(); }
    [MenuItem("BarCrawl/Test/Blackout Review 3 (hiding)")]
    static void Hiding() { SessionState.SetInt("BlackoutPart", 3); Begin<BlackoutReview>(); }

    [MenuItem("BarCrawl/Test/Blackout Review 4 (a bar)")]
    static void Inside() { SessionState.SetInt("BlackoutPart", 4); Begin<BlackoutReview>(); }

    [MenuItem("BarCrawl/Test/Blackout Review 5 (is it fair)")]
    static void Fair() { SessionState.SetInt("BlackoutPart", 5); Begin<BlackoutReview>(); }

    [MenuItem("BarCrawl/Test/Blackout Review 6 (what it costs)")]
    static void Costs() { SessionState.SetInt("BlackoutPart", 6); Begin<BlackoutReview>(); }

    [MenuItem("BarCrawl/Test/Blackout Review 7 (every city)")]
    static void Cities() { SessionState.SetInt("BlackoutPart", 7); Begin<BlackoutReview>(); }

    [MenuItem("BarCrawl/Test/Blackout Review 8 (how dark, one city)")]
    static void Darkness() { SessionState.SetInt("BlackoutPart", 8); Begin<BlackoutReview>(); }

    [MenuItem("BarCrawl/Test/Blackout Review 9 (it prowls)")]
    static void Prowls() { SessionState.SetInt("BlackoutPart", 9); Begin<BlackoutReview>(); }

    // Straight to the hunt, which then doesn't end by itself.
    IEnumerator Loose()
    {
        _night.BlackoutIn(.1f, 3600f);
        yield return Wait(.3f);
        foreach (float to in new[] { NightManager.CutAt - .4f, NightManager.DarkAt - .2f, NightManager.SplitAt - .6f }) { _night.BlackoutSkip(to); yield return Wait(.9f); Note($"    asked for {to:0.0}: {_night.BlackoutAge:0.0} s in, {_night.Blackout}, {_night.CurrentPhase}, home {_night.IsHome(_me.OwnerClientId)}, stalker {_night.Stalker} {It.Mode}"); }
        yield return Until(() => _night.Blackout == BlackoutPhase.Hunt && _night.Stalker >= 0 && It.Mode is not (SkinMode.Turning or SkinMode.Loose), 9f);
    }

    [MenuItem("BarCrawl/Test/Blackout Now")]
    static void Now()
    {
        var night = NightManager.Instance;
        if (!Application.isPlaying || night == null || !night.IsServer || night.CurrentPhase != NightPhase.Run) { Debug.LogWarning("Blackout Now: play as host and set off first."); return; }
        night.BlackoutIn(3f);
    }

    NightManager.SkinState It => _night.Stalker >= 0 ? _night.SkinsNow[_night.Stalker] : default;
    SkinSuitView View() => _night.Stalker >= 0 ? _night.SkinBody(_night.Stalker) : null;
    float Gap => Flat(It.Position - _me.transform.position).magnitude;
    Vector3 Ground => _me.transform.position - Vector3.up * 1.05f;

    void Side(string name, Vector3 at, float back, float height = 1.6f, float up = 1.2f)
    {
        // From wherever there's most room.
        float best = 0f; Vector3 from = at + Vector3.up * height;
        for (int i = 0; i < 12; i++)
        {
            Vector3 d = Quaternion.Euler(0f, i * 30f + 15f, 0f) * Vector3.forward;
            float room = Physics.SphereCast(at + Vector3.up * height, .3f, d, out var hit, back, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : back;
            if (room > best) { best = room; from = at + Vector3.up * height + d * (room - .3f); }
        }
        View(name, from, at + Vector3.up * up, 62f);
    }

    IEnumerator Look(Vector3 at, float seconds = .5f)
    {
        Stand(Ground, at);
        yield return Wait(seconds);
    }

    protected override IEnumerator Body()
    {
        _part = SessionState.GetInt("BlackoutPart", 1);
        string pick = System.IO.File.Exists("Temp/Blackout.city") ? System.IO.File.ReadAllText("Temp/Blackout.city").Trim() : "Village";
        // "Midtown dry": bare asphalt, the darkest ground there is.
        bool dry = pick.EndsWith(" dry"); if (dry) pick = pick[..^4];
        WeatherSystem.Force = dry ? WeatherSystem.Sky.Clear : null;
        int theme = ThemeOf(t => t.displayName.Contains(pick));
        yield return Go(theme, 1636127572);
        yield return Until(() => _night.HidesNow.Count > 0, 12f);
        var kinds = _night.HidesNow;
        int[] n = new int[5];
        for (int i = 0; i < kinds.Count; i++) n[(int)kinds[i].Kind]++;
        Expect(kinds.Count >= 8, $"{_night.Theme.displayName}: {kinds.Count} places to hide ({n[0]} skips, {n[1]} cars, {n[2]} bushes, {n[3]} tables, {n[4]} loos)");
        _night.SkinGraceOverride = 9999f; _night.HunterWakesOverride = 9999f;
        _night.StartRun();
        yield return Until(() => _night.CurrentPhase == NightPhase.Run, 3f);
        yield return Wait(.5f);
        _me.SetSobrietyRpc(1f);
        float planned = (float)(_night.BlackoutNow.Start - Var<double>("_runStart").Value);
        Expect(planned is > 240f and < 405f && _night.Blackout == BlackoutPhase.None, $"planned for {planned:0} s into the run, over by {planned + NightManager.HuntAt + 98f:0} s (last call is at 540 s)");
        float frame = 0f; int frames = 0; float worst = 0f;
        IEnumerator Measure(float s, string what)
        {
            frame = 0f; frames = 0; worst = 0f;
            float end = Time.realtimeSinceStartup + s;
            while (Time.realtimeSinceStartup < end) { yield return null; frame += Time.unscaledDeltaTime; frames++; worst = Mathf.Max(worst, Time.unscaledDeltaTime); }
            Note($"    {what}: {frame / frames * 1000f:0.0} ms a frame, worst {worst * 1000f:0} ms");
        }
        yield return Measure(2f, "before");

        Vector3 start = _night.City.MeetingDoor.position + _night.City.MeetingDoor.forward * 5f;
        Vector3 a, b;
        if (_part == 1) {
        // ── omens ──
        if (Lane(start, 24f, out a, out b)) { Stand(a, b); yield return Wait(1f); }
        Shot("blackout_0_before");
        _night.BlackoutIn(.2f);
        yield return Until(() => _night.Blackout == BlackoutPhase.Omens, 3f);
        yield return Wait(8f);
        Expect(BlackoutLook.Stare.HasValue && !CityPower.Off, "omens: the lamps dip, everybody stops and looks");
        var look = _night.GetComponent<BlackoutLook>();
        Vector3 roof = _night.BlackoutNow.RoofA;
        Note($"    roof {(roof == default ? "none in sight" : $"{Flat(roof - _me.transform.position).magnitude:0} m off, {roof.y - Ground.y:0} m up")}");
        Shot("blackout_1_omens");
        var crowd = PedestrianSystem.Instance.Bodies.Where(p => p && p.Id < 20000 && (p.transform.position - _me.transform.position).magnitude < 40f).OrderBy(p => (p.transform.position - _me.transform.position).sqrMagnitude).FirstOrDefault();
        if (crowd) Side("blackout_1_stare", crowd.transform.position, 4f);
        yield return Wait(5f);
        if (roof != default)
        {
            Expect(look.OnRoof != null, "something walks along a roof");
            if (look.OnRoof) { Vector3 eye = Ground + Vector3.up * 1.65f; View("blackout_1_roof", eye, look.OnRoof.transform.position + Vector3.up, 60f); View("blackout_1_roof_close", eye, look.OnRoof.transform.position + Vector3.up * 1.4f, 14f); }
        }

        // ── the cut ──
        yield return Until(() => _night.Blackout == BlackoutPhase.Cut, 12f);
        yield return Wait(4.6f);
        Shot("blackout_2_cut");
        yield return Until(() => _night.Blackout == BlackoutPhase.Dark, 8f);
        yield return Wait(.9f);
        Expect(look.Thunks >= 7 && look.Radius == 0f, $"the power went in {look.Thunks} steps");
        Expect(FindObjectsByType<Light>(FindObjectsSortMode.None).Count(l => l.enabled && l.intensity > .05f && (l.name == "LampLight" || l.name == "ParkLampLight")) == 0, "not one lamp is on");
        Shot("blackout_3_dark");

        // ── the last lamp ──
        yield return Until(() => _night.Stalker >= 0 && View() != null && PedestrianSystem.Instance.Find(NightManager.StrangerId) != null && look.LastLamp && look.LastLamp.enabled, 5f);
        Expect(It.Mode == SkinMode.Wearing && look.LastLamp && look.LastLamp.enabled, $"a lamp comes back, somebody stands under it, {Gap:0} m away");
        bool seen = NetworkPlayer.Clear(Ground + Vector3.up * 1.6f, It.Position + Vector3.up * 1.5f);
        Expect(seen, "where I can see it");
        yield return Wait(1.2f);
        View("blackout_4_lamp", Ground + Vector3.up * 1.65f, It.Position + Vector3.up * 1.5f, 60f);
        yield return Until(() => It.Mode == SkinMode.Turning, 4f);
        yield return Wait(1.1f);
        View("blackout_4_split", Ground + Vector3.up * 1.65f, It.Position + Vector3.up * 1.5f, 40f);
        yield return Wait(1.9f);
        View("blackout_4_risen", Ground + Vector3.up * 1.65f, It.Position + Vector3.up * 1.7f, 40f);
        yield return Until(() => _night.Blackout == BlackoutPhase.Hunt, 5f);
        yield return Wait(.3f);
        Expect(_night.GetComponent<BlackoutHUD>().Line == "RUN OR HIDE", "and the line says so");
        yield return Measure(2f, "in the dark");
        look.LastLamp.gameObject.SetActive(false); yield return Measure(1.5f, "the same without the last lamp"); look.LastLamp.gameObject.SetActive(true);
        yield return Ending(a, b, theme);
        }
        if (_part == 1) yield break;

        if (_part == 6) { yield return Cost(start); yield break; }
        if (_part == 7) { yield return Everywhere(); yield break; }
        if (_part == 8) { yield return Dark(start, dry ? pick + "_dry" : pick); WeatherSystem.Force = null; yield break; }

        yield return Loose();
        if (_part == 9) { yield return Prowl(start); yield break; }
        // ── a trail ──
        Expect(Lane(start, 26f, out a, out b), "a clear 26 m");
        Vector3 along = (b - a).normalized, away = a;
        // Far off, but not home: that would end the night.
        foreach (var bar in _night.City.Bars)
            if (CityNavMesh.Sample(bar.transform.position + bar.transform.forward * 5f, 3f, out var there) && Flat(there - a).magnitude > Flat(away - a).magnitude && Flat(there - _night.City.Home.position).magnitude > 25f) away = there;
        if (_part == 2) {
        Stand(away, a); yield return Wait(.4f);
        _night.StalkerPut(a, Quaternion.LookRotation(-along).eulerAngles.y);
        Stand(a + along * 3f + Vector3.Cross(Vector3.up, along) * .2f, b);
        yield return Wait(.05f);
        Stand(a + along * 14f, b);   // out of its sight before it turns: only the smell is left
        for (int i = 0; i < 6; i++) { Stand(a + along * (4f + i * 3.4f), b); yield return Wait(.12f); }
        Stand(b, b + along); yield return Wait(.2f);
        float gap = Gap;
        yield return Until(() => It.Mode == SkinMode.Sniffing && View().Body.Speed > 1.5f, 5f);
        yield return Wait(1f);
        Side("blackout_5_sniff", View().Position, 4.5f, 1.5f, .9f);
        View("blackout_5_sniff_eye", Ground + Vector3.up * 1.65f, View().Position + Vector3.up, 45f);
        yield return Until(() => Gap < gap - 6f, 8f);
        Expect(Gap < gap - 5f, $"it follows the trail: from {gap:0.0} m to {Gap:0.0} m ({_night.Scents} bits of it left)");

        // ── a noise ──
        Stand(away, a); yield return Wait(.3f);
        _night.StalkerPut(a + along * 13f, Quaternion.LookRotation(along).eulerAngles.y);
        yield return Wait(.3f);
        _night.HearNoise(a + along);
        yield return Wait(.45f);
        Expect(It.Mode == SkinMode.Listening, $"a noise behind it: it stands up and listens ({It.Mode})");
        yield return Wait(.5f);
        Side("blackout_5_listen", View().Position, 5.5f, 1.8f, 1.8f);
        yield return Until(() => Flat(It.Position - (a + along)).magnitude < 3f, 8f);
        Expect(Flat(It.Position - (a + along)).magnitude < 3f, "and goes to look");

        // ── seen, chased, outrun ──
        for (int i = 0; i < 4 && It.Mode is not (SkinMode.Stalking or SkinMode.Chasing); i++)   // now and then it turns away before it has seen me
        {
            _night.StalkerPut(a, Quaternion.LookRotation(along).eulerAngles.y);
            Stand(a + along * 6.5f, a);
            yield return Until(() => It.Mode is SkinMode.Stalking or SkinMode.Chasing, 1.5f);
        }
        var first = It.Mode;
        Expect(first is SkinMode.Stalking or SkinMode.Chasing, $"stood in front of it: seen ({first})");
        yield return Wait(.6f);
        Shot("blackout_6_seen");
        yield return Until(() => It.Mode == SkinMode.Chasing, 6f);
        yield return Wait(.5f);
        Shot("blackout_6_chase");
        _night.StalkerPut(a, Quaternion.LookRotation(along).eulerAngles.y);
        Stand(a + along * 5f, b);
        yield return Until(() => It.Mode == SkinMode.Chasing, 3f);
        float from = Gap;
        _in.MoveOverride = Vector2.up; _in.SprintOverride = true;
        yield return Wait(3f);
        float ran = Gap;
        _in.MoveOverride = Vector2.zero; _in.SprintOverride = null;
        Expect(!_me.KnockedOut && ran > from - .6f, $"a sober sprint: {from:0.0} m became {ran:0.0} m, not caught");

        // The same with a skinful: legs all over the place, and it gains.
        _me.SetSobrietyRpc(.15f); yield return Wait(.4f);
        _night.StalkerPut(a, Quaternion.LookRotation(along).eulerAngles.y);
        Stand(a + along * 5f, b);
        yield return Until(() => It.Mode == SkinMode.Chasing, 3f);
        from = Gap;
        _in.MoveOverride = Vector2.up; _in.SprintOverride = true;
        yield return Until(() => _me.KnockedOut, 6f);
        ran = Gap;
        _in.MoveOverride = Vector2.zero; _in.SprintOverride = null;
        Expect(_me.KnockedOut || ran < from - .5f, $"a drunk one: {from:0.0} m became {ran:0.0} m{(_me.KnockedOut ? ", caught" : "")} ({It.Mode}, me {Flat(_me.SyncedVelocity).magnitude:0.0} m/s, it {It.Speed:0.0} m/s)");
        _me.SetSobrietyRpc(1f);
        yield return Until(() => It.Mode is not (SkinMode.Carrying or SkinMode.Chasing), 25f);
        yield return Until(() => !_me.KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp, 16f);

        // Behind its back, at a walk: it never knows.
        _night.StalkerPut(a, Quaternion.LookRotation(-along).eulerAngles.y);
        Stand(a + along * 8f, b);
        _in.MoveOverride = Vector2.up;
        bool noticed = false;
        yield return Until(() => noticed |= It.Mode is SkinMode.Stalking or SkinMode.Chasing, 3f);
        _in.MoveOverride = Vector2.zero;
        Expect(!noticed, $"walking off quietly behind its back works ({It.Mode}, {Gap:0.0} m)");

        }
        if (_part == 5) yield return Fairness(start);
        if (_part == 4) yield return Bar(kinds, a, b);
        if (_part != 3) yield break;

        // ── hiding ──
        // Every one of them can be got into from where it says you stand.
        int good = 0;
        _night.StalkerPut(away, 0f);
        for (int i = 0; i < kinds.Count; i++)
        {
            var h = kinds[i];
            if (i % 8 == 0) _night.StalkerPut(Flat(away - h.Stand).magnitude > 25f ? away : a, 0f);
            Stand(h.Stand, h.Position);
            yield return Wait(.3f);
            int near = _me.CanHide ? _night.NearbyHide(_me, out _) : -1;
            if (near >= 0) { good++; continue; }
            Vector3 off = _me.transform.position - Vector3.up * 1.05f - h.Stand;
            Bad($"{h.Kind} {i} at {h.Position}: can hide {_me.CanHide}, stands {h.Stand}, I am {Flat(off).magnitude:0.0} m from there and {off.y:0.0} up, fallen {_pc.IsFallen}, blocked {_pc.InputBlocked}, help {(_me.HelpTarget ? "yes" : "no")}, home {_night.IsHome(_me.OwnerClientId)}, hidden {_me.Hidden}, out {_me.KnockedOut}, it is {Gap:0} m off, {It.Mode}");
            if (good >= i - 3) Side($"blackout_7_bad_{i}", h.Stand, 5f);
        }
        Expect(good == kinds.Count, $"{good} of {kinds.Count} hiding places work");

        for (int kind = 0; kind < 5; kind++)
        {
            int one = -1;
            for (int i = 0; i < kinds.Count && one < 0; i++) if ((int)kinds[i].Kind == kind) one = i;
            if (one < 0) continue;
            _night.StalkerPut(away, 0f);
            Stand(kinds[one].Stand, kinds[one].Position);
            yield return Wait(.5f);
            if (kind == 0 || kind == 1) Shot("blackout_7_prompt_" + kinds[one].Kind);
            Expect(_night.GetComponent<BlackoutHUD>().Prompt != null, $"{kinds[one].Kind}: the prompt says \"{_night.GetComponent<BlackoutHUD>().Prompt}\"");
            Side("blackout_7_at_" + kinds[one].Kind, kinds[one].Stand, 3.5f);
            yield return Press();
            yield return Wait(.5f);
            Expect(_me.Hidden, "in");
            Shot("blackout_7_in_" + kinds[one].Kind);
            yield return Press();
            yield return Wait(.5f);
            Expect(!_me.Hidden && Flat(_me.transform.position - kinds[one].Stand).magnitude < .8f && _pc.IsGrounded, "and out again, on my feet");
        }
        int hide = -1;
        for (int i = 0; i < kinds.Count && hide < 0; i++) if (kinds[i].Kind == HideKind.Skip) hide = i;
        if (hide < 0) for (int i = 0; i < kinds.Count && hide < 0; i++) if (kinds[i].Kind != HideKind.Table) hide = i;
        var spot = kinds[hide];

        // Breath held, not seen going in: it sniffs at the lid and moves on.
        IEnumerator In(float sober)
        {
            _me.SetSobrietyRpc(sober);
            _night.StalkerPut(away, 0f);
            if (_me.Hidden) { yield return Press(); yield return Until(() => !_me.Hidden, 2f); yield return Wait(.4f); }
            Stand(spot.Stand, spot.Position);
            yield return Wait(.4f);
            yield return Press();
            yield return Until(() => _me.Hidden, 2f);
            _me.HiccupIn = 999f;
        }
        bool Near(out Vector3 at)
        {
            for (int i = 0; i < 24; i++)
                if (CityNavMesh.Sample(spot.Stand + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * (i < 8 ? 3.2f : i < 16 ? 2.4f : 1.5f), .5f, out at) && NetworkPlayer.Clear(at + Vector3.up, spot.Stand + Vector3.up)) return true;
            at = spot.Stand; return false;
        }
        yield return In(1f);
        Near(out var by);
        _night.StalkerPut(by, 0f);
        _night.Racket(spot.Stand, 30f);
        yield return Until(() => It.Mode == SkinMode.Searching, 8f);
        Expect(It.Mode == SkinMode.Searching, $"it comes to look and puts its nose to the lid ({It.Mode})");
        _in.HoldJumpOverride = true;
        yield return Wait(1.6f);
        Shot("blackout_8_nose"); Side("blackout_8_nose_side", spot.Stand, 4f, 1.7f, .9f);
        yield return Until(() => It.Mode != SkinMode.Searching, 8f);
        Expect(!_me.KnockedOut && _me.Hidden && It.Mode != SkinMode.Searching, $"breath held: it moves on (breath left {_me.Breath:0.00})");
        yield return Until(() => Flat(It.Position - spot.Stand).magnitude > 3.5f, 5f);
        Expect(Flat(It.Position - spot.Stand).magnitude > 3.5f, $"{Flat(It.Position - spot.Stand).magnitude:0.0} m away after a moment");
        float air = _me.Breath;
        yield return Until(() => _me.Gasping, 12f);
        Expect(_me.Gasping && !_me.HoldsBreath, "nobody holds it for ever: a gasp");
        _in.HoldJumpOverride = false;

        // Not hidden at all, standing next to the thing: it has to take me, whatever is in the way.
        yield return Press(); yield return Until(() => !_me.Hidden, 2f); yield return Wait(.4f);
        Stand(spot.Stand, spot.Position);
        _night.StalkerPut(by, Quaternion.LookRotation(Flat(spot.Stand - by) + Vector3.forward * .001f).eulerAngles.y);
        for (int i = 0; i < 24 && !_me.KnockedOut; i++) { yield return Wait(.4f); if (i % 2 == 1 || i > 14) Note($"      {_night.StalkWhy(_me)}"); }
        Expect(_me.KnockedOut, "standing next to the skip in plain sight: caught");
        yield return Until(() => It.Mode != SkinMode.Carrying, 30f);
        yield return Until(() => !_me.KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp, 45f);

        // Breathing: found.
        yield return In(1f);
        _night.StalkerPut(by, 0f);
        _night.Racket(spot.Stand, 30f);
        yield return Until(() => _me.KnockedOut, 14f);
        Expect(_me.KnockedOut && !_me.Hidden && It.Mode == SkinMode.Carrying, $"breathing with its nose at the lid: pulled out ({It.Mode})");
        yield return Wait(2f);
        Side("blackout_8_taken", View().Position, 5.5f, 2f, 1f);
        yield return Until(() => It.Mode != SkinMode.Carrying, 30f);
        yield return Until(() => !_me.KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp, 16f);
        Expect(!_me.KnockedOut, "dropped, and on my feet again: no game over");

        // Drunk: a hiccup does it, breath held or not.
        yield return In(.2f);
        _in.HoldJumpOverride = true;
        _night.StalkerPut(by, 0f);
        yield return Wait(.6f);
        _me.HiccupIn = 0f;
        yield return Until(() => _me.KnockedOut, 9f);
        Expect(_me.KnockedOut, "a hiccup with it next to me: found");
        _in.HoldJumpOverride = false;
        _me.SetSobrietyRpc(1f);
        yield return Until(() => It.Mode != SkinMode.Carrying, 30f);
        yield return Until(() => !_me.KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp, 16f);

        // Watched getting in.
        _night.StalkerPut(away, 0f);
        Stand(spot.Stand, spot.Position); yield return Wait(.4f);
        _night.StalkerPut(by, Quaternion.LookRotation(Flat(spot.Stand - by) + Vector3.forward * .001f).eulerAngles.y);
        yield return Until(() => It.Mode == SkinMode.Chasing, 3f);
        yield return Press();
        _in.HoldJumpOverride = true;
        yield return Until(() => _me.KnockedOut, 8f);
        Expect(_me.KnockedOut, "it saw me climb in: holding my breath doesn't help");
        _in.HoldJumpOverride = false;
        yield return Until(() => It.Mode != SkinMode.Carrying, 30f);
        yield return Until(() => !_me.KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp, 16f);

    }

    // I made a noise and here it comes, 12 m down an open street: the worst place to be. How long from first seeing it to being caught?
    IEnumerator Fairness(Vector3 start)
    {
        Vector3 a = default, b = default;
        float length = 0f;
        foreach (float l in new[] { 60f, 48f, 38f, 28f }) if (Lane(start, l, out a, out b)) { length = l; break; }
        Vector3 along = (b - a).normalized, away = a;
        foreach (var bar in _night.City.Bars)
            if (CityNavMesh.Sample(bar.transform.position + bar.transform.forward * 5f, 3f, out var there) && Flat(there - a).magnitude > Flat(away - a).magnitude) away = there;
        Note($"    a street of {length:0} m");
        (string what, float sober, bool runs, bool walks, int times)[] tries =
        {
            ("sober, stands there", 1f, false, false, 1), ("sober, walks off", 1f, false, true, 1), ("sober, runs", 1f, true, false, 3),
            ("tipsy, runs", .65f, true, false, 2), ("wasted, runs", .15f, true, false, 2),
        };
        var worst = new System.Collections.Generic.List<float>(); var got = new System.Collections.Generic.List<int>();
        foreach (var t in tries)
        {
            float least = 99f; int caught = 0;
            var line = new System.Text.StringBuilder();
            for (int n = 0; n < t.times; n++)
            {
                _me.SetSobrietyRpc(t.sober);
                Stand(a + along * 12f, a); yield return Wait(.3f);
                _night.StalkerPut(a, Quaternion.LookRotation(along).eulerAngles.y);
                _night.Racket(Ground, 40f);
                float put = Time.time, noticed = -1f, close = 99f; bool off = false;
                while (Time.time - put < 12f && !_me.KnockedOut)
                {
                    if (noticed < 0f && It.Mode is SkinMode.Stalking or SkinMode.Chasing && noticed < 0f) noticed = Time.time;
                    // Turning round and getting going takes a person about a second from when it rears up.
                    if (!off && noticed > 0f && Time.time - noticed > 1f && (t.runs || t.walks)) { off = true; Stand(Ground, b); _in.MoveOverride = Vector2.up; _in.SprintOverride = t.runs; }
                    // The street ends: that isn't what this is about.
                    if (off && Vector3.Dot(Ground - a, along) > length - 2f) break;
                    close = Mathf.Min(close, Gap);
                    yield return null;
                }
                _in.MoveOverride = Vector2.zero; _in.SprintOverride = null;
                float took = Time.time - put;
                if (_me.KnockedOut) { caught++; least = Mathf.Min(least, took); }
                line.Append($"  [{(noticed < 0f ? "never noticed" : $"noticed at {noticed - put:0.0} s")}, {(_me.KnockedOut ? $"caught at {took:0.0} s" : $"away after {took:0.0} s, {Gap:0.0} m between us, {It.Mode}")}, nearest {close:0.0} m]");
                _night.StalkerPut(away, 0f);
                yield return Until(() => !_me.KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp, 45f);   // the second knockout of a night takes longer
                yield return Wait(.5f);
            }
            Note($"    {t.what}: caught {caught} of {t.times}{line}");
            worst.Add(least); got.Add(caught);
        }
        _me.SetSobrietyRpc(1f);
        Expect(worst[0] > 4f, $"standing still in front of it: {worst[0]:0.0} s to see it coming");
        Expect(got[2] == 0, "sober and running: away every time");
        Expect(worst[4] > 5f, $"wasted and running: {(got[4] == 0 ? "never caught" : $"at least {worst[4]:0.0} s")}");
        Expect(got[4] >= got[2], "being drunk is worse");
    }

    // Lights that are on although the power is out: everything but the last lamp and what little you make out around you.
    static System.Collections.Generic.List<string> Lit(Light last) => FindObjectsByType<Light>(FindObjectsSortMode.None)
        .Where(l => l.enabled && l.intensity > .05f && l != last && l.name is not ("Night eyes" or "Lightning") && l.transform.position.y > -25f)
        .Select(l => l.name + (l.transform.parent ? " on " + l.transform.parent.name : ""))
        .Concat(FindObjectsByType<TrafficLightProp>(FindObjectsSortMode.None).Where(t => t.Lit && CityPower.At(t.transform.position) < .05f).Select(t => t.name)).ToList();

    // Surfaces that still shine: what every material in town would give off by the rule of its own shader.
    static System.Collections.Generic.List<string> Shining()
    {
        var all = new System.Collections.Generic.List<string>();
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            Vector3 at = r.bounds.center;
            if (!r.enabled || r.forceRenderingOff || at.y < -25f || r.GetComponentInParent<AlienBody>() != null) continue;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                string shader = m.shader.name;
                float power = CityPower.At(at), glow = 0f;
                if (shader.Contains("TextMeshPro")) { var b = new MaterialPropertyBlock(); r.GetPropertyBlock(b); if (r.GetComponentInParent<NetworkPlayer>() == null) glow = b.isEmpty ? 1f : b.GetColor("_FaceColor").maxColorComponent; }
                else if (shader == "BarCrawl/Flat") glow = m.color.maxColorComponent * (1f - .98f * CityPower.Dark);
                else if (shader is "BarCrawl/InteriorWindow" or "BarCrawl/RoomPaint" or "BarCrawl/LightCone") glow = power;
                else if (m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor")) glow = m.GetColor("_EmissionColor").maxColorComponent * (shader != "BarCrawl/PaintedWorld" ? 1f : m.GetFloat("_Battery") > .5f ? CityPower.Battery : power);
                if (glow > .05f) { all.Add($"{r.name}/{m.name} {glow:0.00}"); break; }
            }
        }
        return all;
    }

    // What the camera makes of it: the brightest bit and the average of a picture, 0..1 as on the screen.
    static (float most, float mean, float share) Seen(Vector3 from, Vector3 at, string save = null)
    {
        var cam = new GameObject("ReviewCam").AddComponent<Camera>();
        cam.CopyFrom(Camera.main);
        cam.transform.position = from; cam.transform.LookAt(at); cam.fieldOfView = 62f;
        // Graded like the game's own picture: bloom and exposure must not bring anything back.
        UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).renderPostProcessing = true;
        if (save != null) Save(cam, save);
        var rt = RenderTexture.GetTemporary(320, 180, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        cam.targetTexture = rt; cam.Render();
        var old = RenderTexture.active; RenderTexture.active = rt;
        var t = new Texture2D(320, 180, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 320, 180), 0, 0);
        RenderTexture.active = old; cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt); Destroy(cam.gameObject);
        var px = t.GetPixels(); Destroy(t);
        float most = 0f, sum = 0f; int over = 0;
        foreach (var p in px) { float l = p.r * .3f + p.g * .59f + p.b * .11f; most = Mathf.Max(most, l); sum += l; if (l > .3f) over++; }
        return (most, sum / px.Length, over / (float)px.Length);
    }

    // One city, the event in real time: the road empties, nothing vanishes in front of you, nothing is left on, how dark it looks,
    // and all of it comes back.
    IEnumerator Dark(Vector3 near, string city)
    {
        city = city.ToLowerInvariant();
        Expect(Lane(near, 20f, out var a, out var b), "a clear 20 m to look down");
        TrafficSystem.Harmless = true;
        Stand(a, b); yield return Wait(1f);
        Vector3 eye = a + Vector3.up * 1.65f, high = a + Vector3.up * 45f, across = a + (b - a).normalized * 45f;
        var bright = Seen(eye, b + Vector3.up * 1.6f, $"dark_{city}_0_before");
        Seen(high, across, $"dark_{city}_0_before_high");
        var compass = FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(x => x.name == "Compass");
        var had = TrafficSystem.Where;
        int moved = TrafficSystem.Moving, vanished = 0, bumps = 0;
        Note($"    before: {had.lane} cars in the lane, {had.kerb} at the kerb, {had.gone} gone, {moved} moving; brightest {bright.most:0.00}, mean {bright.mean:0.000}");
        IEnumerator Watch(float seconds, System.Func<bool> until = null)
        {
            var was = TrafficSystem.Cars;
            var last = new float[was.Count];
            float end = Time.time + seconds;
            while (Time.time < end && (until == null || !until()))
            {
                yield return null;
                var now = TrafficSystem.Cars;
                Vector3 me = _me.transform.position + Vector3.up * .8f;
                for (int i = 0; i < now.Count && i < was.Count; i++)
                {
                    bool gone = now[i].way == CarWay.Gone, went = was[i].way == CarWay.Gone;
                    if (gone != went && (CityPower.Dark < 1f || Flat(now[i].at - me).magnitude < 15f) && Flat((gone ? was[i] : now[i]).at - me).magnitude < 140f && NetworkPlayer.Clear(me, (gone ? was[i] : now[i]).at + Vector3.up * 1.7f)) { vanished++; Note($"    car {i} {(gone ? "vanished" : "appeared")} {Flat(now[i].at - me).magnitude:0} m off, in sight"); }
                    if (gone) continue;
                    for (int k = 0; k < i; k++)
                        if (now[k].way != CarWay.Gone && (now[k].at - now[i].at).magnitude < 1.9f && Time.time > last[i]) { last[i] = Time.time + 3f; bumps++; Note($"    cars {k} ({now[k].way}, {now[k].speed:0.0}) and {i} ({now[i].way}, {now[i].speed:0.0}) in one place"); }
                }
                was = now;
            }
        }
        _night.BlackoutIn(.2f, 3600f);
        yield return Watch(15f, () => _night.BlackoutAge > 13f);
        Shot($"dark_{city}_1_omens");
        yield return Watch(15f, () => _night.BlackoutAge > NightManager.CutAt + 4f);
        Shot($"dark_{city}_2_cut");
        yield return Watch(15f, () => _night.BlackoutAge > NightManager.DarkAt + .8f);
        var look = _night.GetComponent<BlackoutLook>();
        Shot($"dark_{city}_3_dark");
        yield return Watch(12f, () => _night.BlackoutAge > NightManager.HuntAt - 1f);
        Shot($"dark_{city}_4_lastlamp");
        // Then that lamp goes as well.
        _night.BlackoutSkip(NightManager.HuntAt + 5.5f);
        yield return Watch(1.2f);
        if (_night.Stalker >= 0) _night.StalkerPut(b + (b - a).normalized * 30f, 0f);
        yield return Watch(1.5f);
        var where = TrafficSystem.Where;
        Expect(TrafficSystem.Moving == 0, $"no car moves ({where.lane} in the lane, {where.kerb} at the kerb, {where.gone} gone)");
        int near2 = TrafficSystem.Cars.Count(c => c.way != CarWay.Gone && Flat(c.at - _me.transform.position).magnitude < 60f);
        Expect(where.lane == 0, $"the road is empty: {where.lane} cars in the driving lane, {near2} parked ones within 60 m");
        var lit = Lit(null);
        Expect(lit.Count == 0, $"{lit.Count} lights left on {string.Join(", ", lit.Take(8))}");
        var shining = Shining();
        Expect(shining.Count == 0, $"{shining.Count} surfaces still shine {string.Join(", ", shining.GroupBy(x => x).OrderByDescending(g => g.Count()).Take(10).Select(g => $"{g.Count()}x {g.Key}"))}");
        Expect(compass != null && compass.GetComponent<CanvasGroup>().alpha < .05f, "the compass has gone out with it");
        Shot($"dark_{city}_5_eye");
        var dark = Seen(eye, b + Vector3.up * 1.6f, $"dark_{city}_5_street");
        var top = Seen(high, across, $"dark_{city}_5_high");
        Expect(dark.share < .002f && top.share < .0005f, $"nothing bright in the picture: street brightest {dark.most:0.00}, mean {dark.mean:0.000}; from above brightest {top.most:0.00}, mean {top.mean:0.000}");
        Expect(dark.mean > .004f, "and it isn't a black screen");
        _me.SetSobrietyRpc(0f);
        yield return Watch(2.5f);
        Shot($"dark_{city}_6_wasted");
        _me.SetSobrietyRpc(1f);
        yield return Watch(1f);
        if (_night.Stalker >= 0)
            foreach (float m in new[] { 9f, 5f, 2.5f })
            {
                _night.StalkerPut(a + (b - a).normalized * m, Quaternion.LookRotation(a - b).eulerAngles.y);
                _me.Controller.Teleport(a + Vector3.up * 1.05f, Quaternion.LookRotation(Flat(b - a)));
                yield return Wait(.25f);
                Shot($"dark_{city}_7_alien_{m:0}m");
            }
        if (_night.Stalker >= 0) _night.StalkerPut(b + (b - a).normalized * 30f, 0f);
        // A place to hide, two steps off, and a bar.
        var spots = _night.HidesNow;
        int skip = -1, table = -1;
        for (int i = 0; i < spots.Count; i++) { if (skip < 0 && spots[i].Kind == HideKind.Skip) skip = i; if (table < 0 && spots[i].Kind == HideKind.Table) table = i; }
        if (_me.KnockedOut) { yield return Until(() => !_me.KnockedOut, 15f); yield return Wait(2f); }
        if (skip >= 0) { Stand(spots[skip].Stand, spots[skip].Position); yield return Wait(.7f); Expect(_night.GetComponent<BlackoutHUD>().Prompt != null, $"up close it still says \"{_night.GetComponent<BlackoutHUD>().Prompt}\""); Shot($"dark_{city}_8_skip"); }
        if (table >= 0) { Stand(spots[table].Stand, spots[table].Position); yield return Wait(.7f); Shot($"dark_{city}_9_bar"); }
        Stand(a, b); yield return Wait(.5f);
        // ── and back ──
        _night.BlackoutEnd();
        yield return Watch(14f);
        var after = TrafficSystem.Where;
        Expect(CityPower.Off && CityPower.Dark == 0f, "the power is back");
        Shot($"dark_{city}_10_after"); Seen(high, across, $"dark_{city}_10_after_high");
        var again = Seen(eye, b + Vector3.up * 1.6f);
        Expect(Mathf.Abs(again.mean - bright.mean) < bright.mean * .35f, $"as bright as before: mean {bright.mean:0.000} and {again.mean:0.000}");
        yield return Watch(14f, () => TrafficSystem.Where is var w && w.gone == 0 && w.kerb == 0);
        after = TrafficSystem.Where;
        Expect(after.gone <= had.lane / 5 && after.kerb == 0 && TrafficSystem.Moving > 0, $"{_night.BlackoutOver:0} s later {after.lane} of {had.lane} cars are back on the road, {TrafficSystem.Moving} moving, {after.gone} still to come");
        Expect(vanished == 0, $"{vanished} cars came or went in plain sight");
        Expect(bumps == 0, $"{bumps} cars in one another");
        TrafficSystem.Harmless = false;
    }

    // Left alone, sober and still in a corner of a street: where does it go, and could I get to somewhere to hide?
    IEnumerator Prowl(Vector3 near)
    {
        Expect(Lane(near, 14f, out var a, out var b), "a clear 14 m");
        var spots = _night.HidesNow;
        var nav = new UnityEngine.AI.NavMeshPath(); var way = new Vector3[64];
        var walk = new System.Collections.Generic.List<float>();
        var dice = new System.Random(5); int shut = 0;
        CityNavMesh.Sample(near, 3f, out var street);
        for (int i = 0; i < 400 && walk.Count < 60; i++)
        {
            Vector3 from = near + new Vector3((float)dice.NextDouble() * 120f - 60f, 0f, (float)dice.NextDouble() * 120f - 60f);
            if (!CityNavMesh.Sample(from, 1f, out from)) continue;
            if (CityNavMesh.Path(street, from, nav, way, out _) <= 0) { shut++; continue; }   // a yard nobody can walk into
            float least = 999f;
            for (int h = 0; h < spots.Count; h++) if (Flat(spots[h].Stand - from).magnitude < least && CityNavMesh.Path(from, spots[h].Stand, nav, way, out float far) > 0) least = Mathf.Min(least, far);
            walk.Add(least);
        }
        walk.Sort();
        Note($"    from {walk.Count} places in the streets ({shut} more can't be walked to) to the nearest one to hide in: half within {walk[walk.Count / 2]:0} m, nine in ten within {walk[walk.Count * 9 / 10]:0} m, at a run {walk[walk.Count / 2] / 6f:0.0} and {walk[walk.Count * 9 / 10] / 6f:0.0} s");
        for (int run = 0; run < 4; run++)
        {
            if (run > 0) { _night.BlackoutEnd(); yield return Until(() => _night.Blackout == BlackoutPhase.None && _night.Stalker < 0, 24f); Stand(a, b); yield return Loose(); }
            Stand(a, b);
            float t0 = Time.time, moving = 0f, all = 0f, least = 99f, most = 0f, turn = 0f, noticed = -1f, caught = -1f, still = 0f;
            Vector3 was = It.Position;
            while (Time.time < t0 + 28f)
            {
                yield return null;
                all += Time.deltaTime; if (It.Speed > .3f) { moving += Time.deltaTime; still = 0f; }
                else if ((still += Time.deltaTime) > 2.5f) { still = 0f; Note($"        stands: {_night.StalkThinks}"); }
                least = Mathf.Min(least, Gap); most = Mathf.Max(most, Gap);
                turn += Mathf.Abs(Vector3.SignedAngle(Flat(was - _me.transform.position), Flat(It.Position - _me.transform.position), Vector3.up)); was = It.Position;
                if (noticed < 0f && It.Mode is SkinMode.Stalking or SkinMode.Chasing) noticed = Time.time - t0;
                if (_me.KnockedOut) { caught = Time.time - t0; break; }
            }
            Note($"    {run + 1}: standing still, {all:0} s: on the move {moving / all * 100f:0}%, {least:0.0}-{most:0.0} m off, {turn:0} degrees round me, {(noticed < 0f ? "never noticed me" : $"noticed me at {noticed:0.0} s")}{(caught < 0f ? "" : $", had me at {caught:0.0} s")}");
            Expect(moving / all > .5f || caught > 0f, "it goes about, it doesn't stand");
            Expect(caught < 0f || caught > 7f, "and it isn't on me straight away");
            if (_me.KnockedOut) { yield return Until(() => !_me.KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp, 24f); }
        }
    }

    // One spot, one view, blackout off / on / off, and in between one part of it at a time.
    IEnumerator Cost(Vector3 near)
    {
        string[] names = { "Main Thread", "Render Thread", "GPU Frame Time" };
        string[] counts = { "SetPass Calls Count", "Draw Calls Count", "Shadow Casters Count" };
        Expect(Lane(near, 24f, out var a, out var b), "a clear 24 m to look down");
        Vector3 along = (b - a).normalized;
        var took = new System.Collections.Generic.Dictionary<string, float>();
        IEnumerator Frames(string what, Vector3? it = null)
        {
            Stand(a, b);
            if (it.HasValue) _night.StalkerPut(it.Value, Quaternion.LookRotation(along).eulerAngles.y);
            yield return Wait(.7f);
            var ms = names.Select(n => Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Internal, n, 1)).ToArray();
            var no = counts.Select(n => Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, n, 1)).ToArray();
            var all = new System.Collections.Generic.List<float>();
            int asked = _night.PathsAsked;
            var sum = new double[ms.Length]; var many = new double[no.Length];
            float end = Time.realtimeSinceStartup + 2.5f;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                all.Add(Time.unscaledDeltaTime * 1000f);
                for (int i = 0; i < ms.Length; i++) sum[i] += ms[i].LastValue * 1e-6;
                for (int i = 0; i < no.Length; i++) many[i] += no[i].LastValue;
            }
            float paths = (_night.PathsAsked - asked) / 2.5f;
            all.Sort();
            took[what] = all[all.Count / 2];
            int walkers = PedestrianSystem.Instance.Bodies.Count(p => p && p.isActiveAndEnabled);
            Note($"    {what,-34} {all[all.Count / 2],5:0.0} ms (mean {all.Average():0.0}, 95% {all[all.Count * 95 / 100]:0.0})  {string.Join("  ", names.Select((n, i) => $"{n} {sum[i] / all.Count:0.0}"))}  {string.Join("  ", counts.Select((n, i) => $"{n.Replace(" Count", "")} {many[i] / all.Count:0}"))}  lights {FindObjectsByType<Light>(FindObjectsSortMode.None).Count(l => l.enabled)}  walkers {walkers}  ways looked for {paths:0}/s");
            foreach (var r in ms) r.Dispose();
            foreach (var r in no) r.Dispose();
        }
        var look = _night.GetComponent<BlackoutLook>();
        yield return Frames("off");
        yield return Frames("off again");
        yield return Loose();
        yield return Frames("on, the last lamp still lit");
        yield return Wait(4f);
        Vector3 far = b + along * 30f, close = a + along * 12f;
        if (!CityNavMesh.Sample(far, 12f, out far)) far = b;
        yield return Frames("on, it is out of sight", far);
        yield return Frames("on, it is 12 m in front of me", close);
        if (View() != null)
        {
            View().Body.gameObject.SetActive(false);
            yield return Frames("on, its body switched off", close);
            View().Body.gameObject.SetActive(true);
        }
        look.enabled = false;
        yield return Frames("the lights on, the hunt going on", close);
        look.enabled = true;
        yield return Frames("on again", close);
        _night.BlackoutEnd();
        yield return Until(() => _night.Blackout == BlackoutPhase.None && _night.Stalker < 0, 24f);
        yield return Wait(1f);
        yield return Frames("off, afterwards");
        float off = (took["off again"] + took["off, afterwards"]) * .5f, on = (took["on, it is 12 m in front of me"] + took["on again"]) * .5f;
        Expect(on < off * 1.35f + .5f, $"same place, same view: {off:0.0} ms with the lights on, {on:0.0} ms in the blackout");
    }

    // The last lamp in every city, two streets each: somebody under it, in sight, and nothing else lit.
    IEnumerator Everywhere()
    {
        for (int i = 0; i < _night.City.ThemeCount * 2; i++)
        {
            int theme = i / 2;
            yield return Go(theme, 7100 + i * 13);
            yield return Until(() => _night.HidesNow.Count > 0 && PedestrianSystem.Instance.HasBuilt(PedestrianSystem.Instance.Layout), 12f);
            Vector3 door = _night.City.MeetingDoor.position + _night.City.MeetingDoor.forward * 5f;
            if (Lane(door + Vector3.right * (i % 2 * 25f), 20f, out var a, out var b)) Stand(a, b);
            yield return Wait(.6f);
            _night.BlackoutIn(.1f, 3600f);
            yield return Wait(.4f);
            foreach (float to in new[] { NightManager.CutAt - .4f, NightManager.DarkAt - .2f }) { _night.BlackoutSkip(to); yield return Wait(.8f); }
            var look = _night.GetComponent<BlackoutLook>();
            var lit = Lit(look.LastLamp);
            string where = $"{_night.Theme.displayName} {_night.Night.Seed}";
            Expect(lit.Count == 0, $"{where}: dark, {lit.Count} lights left on {string.Join(", ", lit.Take(6))}");
            yield return Until(() => _night.Blackout == BlackoutPhase.Arrival && PedestrianSystem.Instance.Find(NightManager.StrangerId) != null && look.LastLamp && look.LastLamp.enabled, 4f);
            yield return Wait(.9f);
            var who = PedestrianSystem.Instance.Find(NightManager.StrangerId);
            bool drawn = who != null && who.GetComponentsInChildren<Renderer>().Any(r => r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy);
            // From inside a bar it's the street outside the door that counts.
            Vector3 eye = Ground + Vector3.up * 1.6f;
            var outer = _night.BarDoorOf(_me.transform.position);
            if (outer != null) eye = outer.position + outer.forward * 2f + Vector3.up * 1.6f;
            bool clear = NetworkPlayer.Clear(eye, It.Position + Vector3.up * 1.5f);
            Expect(drawn && look.LastLamp && look.LastLamp.enabled, $"{where}: somebody under the last lamp, {Gap:0} m away");
            Expect(clear, $"{where}: in plain sight{(outer != null ? " of the door of the bar I'm in" : "")}");
            View($"blackout_lamp_{i}", eye, It.Position + Vector3.up * 1.5f, 50f);
            _night.BlackoutSkip(NightManager.HuntAt + 5.5f);
            yield return Until(() => It.Mode is not (SkinMode.Wearing or SkinMode.Turning), 6f);
            _night.StalkerPut(It.Position, 0f);
            yield return Wait(.6f);
            lit = Lit(null);
            Expect(lit.Count == 0, $"{where}: the last lamp has died too, {lit.Count} left on {string.Join(", ", lit.Take(6))}");
        }
    }

    IEnumerator Bar(Unity.Netcode.NetworkList<NightManager.HideSpot> kinds, Vector3 a, Vector3 b)
    {
        // ── a bar is no shelter ──
        int table = -1;
        for (int i = 0; i < kinds.Count && table < 0; i++) if (kinds[i].Kind == HideKind.Table) table = i;
        if (table >= 0)
        {
            Stand(kinds[table].Stand, kinds[table].Position);
            var bar = _night.City.Bars.OrderBy(x => Flat(x.transform.position - kinds[table].Stand).sqrMagnitude).First().transform;
            if (Flat(_night.City.MeetingDoor.position - kinds[table].Stand).magnitude < Flat(bar.position - kinds[table].Stand).magnitude) bar = _night.City.MeetingDoor;
            yield return Wait(.3f);
            var nav = new UnityEngine.AI.NavMeshPath(); var way = new Vector3[64];
            Vector3 outside = bar.position;
            for (int i = 0; i < 24; i++)   // out in the street, not up on something
                if (CityNavMesh.Sample(new Vector3(bar.position.x, Ground.y, bar.position.z) + Quaternion.Euler(0f, (i % 5 - 2) * 20f, 0f) * bar.forward * (3f + i / 5), 1f, out outside) && CityNavMesh.Path(outside, Ground, nav, way, out _) > 0) break;
            int steps = CityNavMesh.Path(outside, Ground, nav, way, out float long_);
            Note($"    in {bar.name}: from outside {outside} to me {Ground}: {steps} corners, {long_:0.0} m, ends {(steps > 0 ? Flat(way[steps - 1] - Ground).magnitude : -1f):0.0} m short, {nav.status}");
            _night.StalkerPut(outside, Quaternion.LookRotation(-bar.forward).eulerAngles.y);
            _night.Racket(_me.transform.position, 40f);
            yield return Until(() => Gap < 3f || _me.KnockedOut, 14f);
            Expect(Gap < 3f || _me.KnockedOut, $"it comes into the bar after me ({Gap:0.0} m, {It.Mode})");
            Shot("blackout_9_bar"); if (View() != null) Side("blackout_9_bar_side", View().Position, 4f, 1.6f, 1.1f);
            yield return Until(() => It.Mode is not (SkinMode.Chasing or SkinMode.Stalking or SkinMode.Searching or SkinMode.Carrying), 30f);
            yield return Until(() => !_me.KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp, 16f);
        }
    }

    IEnumerator Ending(Vector3 a, Vector3 b, int theme)
    {
        // ── the power comes back ──
        Stand(a, b); yield return Wait(.4f);
        _night.StalkerPut(b, 0f);
        yield return Wait(.3f);
        _night.BlackoutEnd();
        yield return Wait(.4f);
        Expect(_night.Blackout == BlackoutPhase.Returning && It.Mode == SkinMode.Leaving, $"the power is coming back: it runs ({It.Mode})");
        yield return Wait(4f);
        Shot("blackout_10_returning");
        yield return Until(() => _night.Blackout == BlackoutPhase.None && _night.Stalker < 0, 16f);
        yield return Wait(.8f);
        Expect(_night.Stalker < 0 && FindObjectsByType<AlienBody>(FindObjectsSortMode.None).Length == 0 && CityPower.Off && !BlackoutLook.Stare.HasValue, "all of it back on, and it's gone");
        Expect(FindObjectsByType<Light>(FindObjectsSortMode.None).Count(l => l.enabled && l.intensity > .05f && (l.name == "LampLight" || l.name == "ParkLampLight")) > 3, "the lamps are lit again");
        Shot("blackout_11_after");

        // ── a new city ──
        _night.BlackoutIn(.1f); yield return Wait(.4f); _night.BlackoutSkip(NightManager.HuntAt - 1f); yield return Wait(1.5f);
        yield return Go(theme, _night.Night.Seed + 1);
        yield return Until(() => _night.HidesNow.Count > 0, 10f);
        yield return Wait(.5f);
        Expect(_night.Blackout == BlackoutPhase.None && _night.Stalker < 0 && CityPower.Off && FindObjectsByType<AlienBody>(FindObjectsSortMode.None).Length == 0, "a new city: nothing left over");
    }
}
#endif
