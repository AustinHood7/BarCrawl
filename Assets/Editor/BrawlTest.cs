using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The gang side of street fights, in a run on a real street. Solo host, two halves of under a minute each:
/// BarCrawl → Test → Brawl: a charge that lands, one that's sidestepped, staying in the fight after a knockdown, friends.
/// BarCrawl → Test → Brawl Robbery: a thief who gets away until he is floored, one stopped in time, a drunk legging it.
/// Writes Logs/brawl.txt / brawl_robbery.txt and Logs/brawl_*.png. Look for "Finished: passed".
/// </summary>
[InitializeOnLoad]
static class BrawlTest
{
    const string Key = "BarCrawl.Brawl";
    static string LogPath => Robbery ? "Logs/brawl_robbery.txt" : "Logs/brawl.txt";
    static bool Robbery => SessionState.GetBool(Key + ".Robbery", false);
    static readonly StringBuilder _log = new();
    static readonly List<(PedestrianBody b, PedReaction r, float at)> _played = new();
    static readonly HashSet<PedestrianBody> _used = new();
    static IEnumerator _run;
    static double _wait;
    static int _failures;

    static BrawlTest() => EditorApplication.playModeStateChanged += s =>
    {
        if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false)) Begin();
        if (s == PlayModeStateChange.EnteredEditMode) SessionState.SetBool(Key, false);
    };

    [MenuItem("BarCrawl/Test/Brawl")]
    static void Run() => Enter(false);
    [MenuItem("BarCrawl/Test/Brawl Robbery")]
    static void RunRobbery() => Enter(true);

    [MenuItem("BarCrawl/Test/Brawl Stakes")]
    static void RunStakes() { SessionState.SetBool(Key + ".Stakes", true); Enter(false); }
    static bool Stakes => SessionState.GetBool(Key + ".Stakes", false);

    [MenuItem("BarCrawl/Test/Brawl Haul")]   // only the last part of Stakes, eight times over
    static void RunHaul() { SessionState.SetBool(Key + ".Haul", true); RunStakes(); }
    static bool Haul => SessionState.GetBool(Key + ".Haul", false);

    [MenuItem("BarCrawl/Test/Brawl Floor")]   // the second half of Stakes: boot, roll, snapping, robbery (the editor's memory grows all through a run)
    static void RunFloor() { SessionState.SetBool(Key + ".Floor", true); RunStakes(); }
    static bool Floor => SessionState.GetBool(Key + ".Floor", false);

    static void Enter(bool robbery)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        SessionState.SetBool(Key + ".Robbery", robbery);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static void Begin()
    {
        _log.Clear(); _played.Clear(); _used.Clear();
        _failures = 0; _wait = 0;
        Application.runInBackground = true;
        Log($"Brawl {DateTime.Now}");
        _run = Script();
        PedestrianNet.Played += OnPlayed;
        EditorApplication.update += Tick;
    }

    static void OnPlayed(PedestrianBody b, PedReaction r) => _played.Add((b, r, Time.time));
    static void Log(string s) { _log.AppendLine(s); File.WriteAllText(LogPath, _log.ToString()); }
    static void Expect(bool ok, string s) { if (!ok) _failures++; Log((ok ? "ok    " : "FAIL  ") + s); }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) { Finish("left Play mode early"); return; }
        if (Time.timeAsDouble < _wait) return;
        try
        {
            if (!_run.MoveNext()) { Finish(_failures == 0 ? "passed" : $"{_failures} failed"); return; }
            if (_run.Current is float s) _wait = Time.timeAsDouble + s;
        }
        catch (Exception e) { Finish("exception: " + e); }
    }

    static void Finish(string why)
    {
        EditorApplication.update -= Tick;
        PedestrianNet.Played -= OnPlayed;
        Log("Finished: " + why);
        SessionState.SetBool(Key, false);
        SessionState.SetBool(Key + ".Stakes", false);
        SessionState.SetBool(Key + ".Haul", false);
        SessionState.SetBool(Key + ".Floor", false);
        PedestrianNet.Calm = false;
        Debug.Log("Brawl " + why);
        if (EditorApplication.isPlaying) EditorApplication.delayCall += EditorApplication.ExitPlaymode;
    }

    static bool Saw(PedestrianBody b, PedReaction r, int from) => _played.Skip(from).Any(e => (!b || e.b == b) && e.r == r);

    static IEnumerator Script()
    {
        yield return 2f;
        if (NetworkManager.Singleton.IsListening) throw new InvalidOperationException("Another test is already using this Play session");
        var nm = NetworkManager.Singleton;
        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 7793, "127.0.0.1");   // not the usual port: other editors may be hosting
        nm.StartHost();
        while (!NetworkPlayer.Local || !PedestrianSystem.Instance || !PedestrianSystem.Instance.Bodies.Any() || !CityNavMesh.Ready) yield return null;
        yield return 3f;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        var net = PedestrianNet.Instance;
        var drunk = me.GetComponent<DrunkPhysics>();
        night.StartRun();
        yield return 1f;
        drunk.SetSobriety(1f);
        foreach (var a in UnityEngine.Object.FindObjectsByType<Animator>(FindObjectsSortMode.None)) a.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        // Somebody with open ground in front of them, and where to stand on it.
        PedestrianBody Pick(Func<PedestrianBody, bool> where, float distance, out Vector3 spot)
        {
            foreach (var b in PedestrianSystem.Instance.Bodies.OrderBy(b => b.Id))
            {
                if (!b || b.Busy || b.Id >= 20000 || _used.Contains(b) || b.GetComponent<DivePatron>() || !where(b)) continue;
                // A crew on the corner joins in, as it should. These are one-on-one.
                if (PedestrianSystem.Instance.Bodies.Any(o => o && o.Id >= 20000 && (o.transform.position - b.transform.position).sqrMagnitude < 20f * 20f)) continue;
                for (int a = 0; a < 360; a += 15)
                {
                    Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward, at = b.transform.position + dir * distance;
                    if (!CityNavMesh.Sample(at, 0.3f, out var ground) || Mathf.Abs(ground.y - b.transform.position.y) > 0.25f) continue;
                    if (Physics.CheckCapsule(ground + Vector3.up * 0.5f, ground + Vector3.up * 1.7f, 0.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.SphereCast(b.transform.position + Vector3.up * 0.9f + dir * 0.7f, 0.35f, dir, out _, distance - 1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    spot = ground;
                    _used.Add(b);
                    return b;
                }
            }
            throw new InvalidOperationException("Nobody suitable in this city");
        }
        void Stand(Vector3 at, Vector3 look)
        {
            look.y = at.y;
            me.Controller.Teleport(at + Vector3.up * 1.02f, Quaternion.LookRotation(look - at));
            Physics.SyncTransforms();
        }
        void Provoke(PedestrianBody b)
        {
            b.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(me.transform.position - b.transform.position, Vector3.up));
            b.Combat.Provoke(me.OwnerClientId, 0f, Time.time);
            net.SendCombatAction(b, PedReaction.Pursue, me.OwnerClientId, me.transform.position);
        }
        IEnumerable Settle()
        {
            me.ServerResetHealth();
            foreach (var b in PedestrianSystem.Instance.Bodies) if (b && b.Fighting) { b.Combat?.Disengage(); b.ResetNow(); }
            while (me.Controller.IsFallen || me.Controller.IsGettingUp) yield return null;
            yield return 1f;
        }

        PedestrianBody bull, thief;
        Vector3 spot, start;
        int from; float hp, t0;
        if (Robbery) goto robbery;
        if (Stakes) goto stakes;

        // 1. Stand still in front of a charge.
        bull = Pick(b => b.Combat != null, 5f, out spot);
        Stand(spot, bull.transform.position);
        yield return 0.4f;
        from = _played.Count; hp = me.Health; t0 = Time.time;
        Provoke(bull);
        while (!bull.Rushing && Time.time - t0 < 3f) yield return null;
        bool rushed = bull.Rushing; float began = Time.time;
        yield return 0.45f;
        Shot("charge_wind", bull.transform.position, 60f);
        yield return 0.3f;
        Shot("charge_run", bull.transform.position, 60f);
        bool fell = false;
        float landed = 0f;
        while (Time.time - began < 3f) { fell |= me.Controller.IsFallen; if (landed == 0f && me.Health < hp) landed = Time.time - began; yield return null; }
        Expect(rushed && fell && me.Health < hp, $"charge: rushed={rushed}, floored={fell}, HP {hp:0} to {me.Health:0}, {landed:0.00} s after the shout");

        // 2. They don't wander off because you fell over.
        while (me.Controller.IsFallen || me.Controller.IsGettingUp) yield return null;
        yield return 0.2f;
        Expect(bull.Combat.Engaged, $"still in the fight after the knockdown (state {bull.Current})");
        foreach (var x in Settle()) yield return x;

        // 3. Step out of the way late.
        bull = Pick(b => b.Combat != null, 5f, out spot);
        Stand(spot, bull.transform.position);
        yield return 0.4f;
        from = _played.Count; hp = me.Health; t0 = Time.time;
        Provoke(bull);
        while (!bull.Rushing && Time.time - t0 < 3f) yield return null;
        while (bull.Rushing && Vector3.Distance(bull.transform.position, spot) > 2.3f) yield return null;
        Vector3 side = Vector3.Cross(Vector3.up, (spot - bull.transform.position).normalized) * 1.5f;
        if (Physics.CheckCapsule(spot + side + Vector3.up * 0.5f, spot + side + Vector3.up * 1.7f, 0.35f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) side = -side;
        rushed = bull.Rushing;
        Stand(spot + side, bull.transform.position);
        while (bull.Rushing) yield return null;
        Expect(rushed && me.Health >= hp && (Saw(bull, PedReaction.Trip, from) || Saw(bull, PedReaction.StopCombo, from)),
            $"sidestep: untouched={me.Health >= hp}, they {(Saw(bull, PedReaction.Trip, from) ? "fell over" : "ran past")}");
        yield return 0.5f;
        Shot("charge_miss", bull.transform.position, 60f);
        foreach (var x in Settle()) yield return x;

        // 4. Floor somebody whose friends are watching.
        bool Friendly(PedestrianBody b) => PedestrianSystem.Instance.Bodies.Any(o => o && o != b && o.Id < 20000 && o.CanJoin && o.Personality != PedPersonality.Timid &&
            o.Personality != PedPersonality.Filmer && (o.transform.position - b.transform.position).sqrMagnitude < 60f);
        bool joined = false; int crowd = 0, tries = 0;
        while (!joined && tries++ < 3)
        {
            var victim = Pick(b => b.Combat == null && b.Id >= 10000 && Friendly(b), 1.6f, out spot);
            Stand(spot, victim.transform.position);
            yield return 0.2f;
            for (int i = 0; i < 4 && victim.Current != PedestrianBody.State.Down; i++)
            {
                PedestrianNet.ReportHit(victim.Id, (victim.transform.position - me.transform.position).normalized * 8f, PedHitKind.Punch, i % 2 == 0 ? GuardDirection.Left : GuardDirection.Right);
                yield return 0.25f;
            }
            crowd = PedestrianSystem.Instance.Bodies.Count(b => b && b.Combat != null && b.Combat.Engaged && b.Combat.Target == me.OwnerClientId);
            joined = crowd > 0;
            if (!joined) yield return 17f;
        }
        yield return 0.6f;
        Shot("mates", me.transform.position, 60f, 5.5f);
        HudShot("mates_hud");
        Expect(joined, $"friends: {crowd} came after you (try {tries})");
        Expect(CombatShouts.Shown >= 4, $"{CombatShouts.Shown} things shouted");
        yield break;

    robbery:
        // 7, started first: a drunk decides to leave, and has the rest of the test to get home.
        var wobbly = Pick(b => b.Combat == null && b.Personality == PedPersonality.Drunk, 2f, out spot);
        Vector3 from0 = wobbly.transform.position;
        Stand(spot, from0);
        net.SendCombatAction(wobbly, PedReaction.Scatter, me.OwnerClientId, spot);
        yield return 0.9f;
        bool panicking = wobbly.Panicking;
        Shot("drunk_run", wobbly.transform.position, 60f);
        yield return 1.6f;
        Expect(panicking && Vector3.Distance(from0, wobbly.transform.position) > 2.5f, $"drunk ran {Vector3.Distance(from0, wobbly.transform.position):0.0} m");

        // 5. Knocked out: they go through your pockets, get away with it, and hand it back when floored.
        thief = Pick(b => b.Combat != null, 2f, out spot);
        Stand(spot, thief.transform.position);
        me.Cash = 40;
        yield return 0.2f;
        Provoke(thief);
        yield return 0.3f;
        me.TakeDamage(60f); me.TakeDamage(60f);
        yield return null;
        Expect(me.KnockedOut && thief.Frisking, $"knockout: out={me.KnockedOut}, thief {thief.Current}");
        yield return 1.4f;
        Shot("frisk", thief.transform.position, 70f);
        HudShot("frisk_hud");
        t0 = Time.time;
        while (thief.Loot == 0 && Time.time - t0 < 4f) yield return null;
        Expect(thief.Loot == 16 && me.Cash == 24, $"stolen ${thief.Loot}, wallet ${me.Cash}");
        start = thief.transform.position;
        from = _played.Count; t0 = Time.time;
        float far = 0f, still = 0f, stuck = 0f;
        bool pictured = false;
        while (Time.time - t0 < 9f && thief.Loot > 0)
        {
            far = Mathf.Max(far, Vector3.Distance(start, thief.transform.position));
            still = thief.Panicking && thief.Velocity.magnitude < 0.3f ? still + Time.deltaTime : 0f;
            stuck = Mathf.Max(stuck, still);
            if (!pictured && Time.time - t0 > 1.5f) { pictured = true; Shot("thief", thief.transform.position, 60f); HudShot("thief_hud"); }
            yield return null;
        }
        int trips = _played.Skip(from).Count(e => e.b == thief && e.r == PedReaction.Trip);
        Expect(far > 12f && trips >= 1 && stuck < 1.5f && thief.Loot == 16, $"thief: got {far:0} m away, fell {trips}×, longest stuck {stuck:0.0} s, still has ${thief.Loot}");
        while (thief.Hurt) yield return null;
        Stand(thief.transform.position - thief.transform.forward * 1.2f, thief.transform.position);
        PedestrianNet.ReportHit(thief.Id, thief.transform.forward * 7f, PedHitKind.Punch, GuardDirection.Left);
        yield return 0.2f;
        Expect(thief.Loot == 0 && me.Cash == 40 && thief.Current == PedestrianBody.State.Down, $"caught: wallet ${me.Cash}, thief {thief.Current}");
        HudShot("caught_hud");
        foreach (var x in Settle()) yield return x;

        // 6. The same, but a friend steps in before they find the wallet.
        thief = Pick(b => b.Combat != null, 2f, out spot);
        Stand(spot, thief.transform.position);
        yield return 0.2f;
        Provoke(thief);
        yield return 0.3f;
        me.TakeDamage(60f); me.TakeDamage(60f);
        yield return 1f;
        bool frisking = thief.Frisking;
        PedestrianNet.ReportHit(thief.Id, thief.transform.forward * 9f, PedHitKind.Prop);
        yield return 4f;
        Expect(frisking && me.Cash == 40 && thief.Loot == 0, $"stopped in time: wallet ${me.Cash}");
        foreach (var x in Settle()) yield return x;

        Expect(!wobbly.Busy, $"the drunk is back to their evening ({wobbly.Current})");
        Expect(CombatShouts.Shown >= 4, $"{CombatShouts.Shown} things shouted");
        yield break;

    stakes:
        // Everything here is one threat, once answered badly and once well.
        var input = me.GetComponent<PlayerInputReader>();
        var fists = me.GetComponent<PlayerCombat>();
        me.Controller.CameraRig.enabled = true;
        IEnumerable Face(PedestrianBody b)
        {
            me.ServerResetHealth();
            Provoke(b);
            yield return 0.15f;
        }
        PedestrianBody brute = null;
        int hurt = 0;
        if (Haul) goto haul;
        fists.Took += (result, damage, push) => { hurt++; Log($"      {Time.time:0.00} took {damage:0} ({result}) fallen={me.Controller.IsFallen}, from {string.Join(", ", PedestrianSystem.Instance.Bodies.Where(b => b && b.Fighting && (b.transform.position - me.transform.position).sqrMagnitude < 9f).Select(b => $"#{b.Id} {b.Current}{(b == brute ? "*" : "")}"))}"); };
        IEnumerable Punches(PedestrianBody b, int most, Func<bool> enough)
        {
            for (int i = 0; i < most && !enough(); i++)
            {
                PedestrianNet.ReportHit(b.Id, (b.transform.position - me.transform.position).normalized * 8f, PedHitKind.Punch, (GuardDirection)(1 + i % 3));
                yield return null;
                if (!enough()) yield return 0.25f;
            }
        }
        float Loading(PedestrianBody b) => b.LoadingHeavy ? b.Telegraph : 1f;

        if (Floor) goto floor;

        // 8. A haymaker goes through a block.
        PedestrianNet.Calm = true;
        brute = Pick(b => b.Combat != null, 1.45f, out spot);
        Stand(spot, brute.transform.position);
        foreach (var x in Face(brute)) yield return x;
        input.CoverOverride = true;
        t0 = Time.time;
        net.ThrowHaymaker(brute, me);
        while (brute.LoadingHeavy && brute.Telegraph < 0.55f) yield return null;
        Shot("heavy_wind", brute.transform.position, 60f, 2.6f);
        HudShot("heavy_hud");
        while (me.Health > 99f && Time.time - t0 < 2.5f) yield return null;
        float took = Time.time - t0;
        yield return 0.1f;
        Expect(fists.LastBlock == PlayerCombat.BlockResult.GuardBroken && me.Controller.IsFallen && me.Health is < 90f and > 70f && took is > 0.85f and < 1.3f,
            $"haymaker into a block: {fists.LastBlock}, floored={me.Controller.IsFallen}, HP {me.Health:0}, {took:0.00} s of warning");
        input.CoverOverride = null;
        foreach (var x in Settle()) yield return x;

        // 9. Hit them first.
        brute = Pick(b => b.Combat != null, 1.45f, out spot);
        Stand(spot, brute.transform.position);
        foreach (var x in Face(brute)) yield return x;
        net.ThrowHaymaker(brute, me);
        while (Loading(brute) < 0.45f) yield return null;
        PedestrianNet.ReportHit(brute.Id, (brute.transform.position - me.transform.position).normalized * 5f, PedHitKind.Punch, GuardDirection.Left);
        yield return 1.2f;
        Expect(me.Health > 99f && Time.time - brute.StoppedHeavyAt < 1.4f, $"hit first: HP {me.Health:0}, stopped={Time.time - brute.StoppedHeavyAt < 1.4f}");
        foreach (var x in Settle()) yield return x;

        // 10. Step off the line once they've committed, to either side, early and late.
        for (int go = 0; go < 6; go++)
        {
            brute = Pick(b => b.Combat != null, 1.45f, out spot);
            Stand(spot, brute.transform.position);
            foreach (var x in Face(brute)) yield return x;
            net.ThrowHaymaker(brute, me);
            float when = 0.55f + 0.1f * (go / 2);
            while (Loading(brute) < when) yield return null;
            Vector3 aside = Vector3.ProjectOnPlane(me.Controller.CameraRig.transform.right, Vector3.up).normalized * (go % 2 == 0 ? 1f : -1f), was = me.transform.position;
            float room = me.GetComponent<Rigidbody>().SweepTest(aside, out var wall, 1.4f, QueryTriggerInteraction.Ignore) ? wall.distance : 1.4f;
            float gap = Vector3.ProjectOnPlane(was - brute.transform.position, Vector3.up).magnitude;
            input.MoveOverride = go % 2 == 0 ? Vector2.right : Vector2.left;
            input.DodgeOverride = true;
            yield return null; yield return null;
            input.DodgeOverride = false;
            yield return 0.2f;
            float went = Vector3.Dot(me.transform.position - was, aside);
            yield return 0.5f;
            input.MoveOverride = null;
            string how = $"dodge {(go % 2 == 0 ? "right" : "left")} at {when:0.00}: HP {me.Health:0}, went {went:0.00} m, room {room:0.00} m, gap {gap:0.00} m";
            if (room < 0.9f) Log("      no room, " + how); else Expect(me.Health > 99f, how);
            foreach (var x in Settle()) yield return x;
        }

        // 11. Or meet it with a perfect block.
        brute = Pick(b => b.Combat != null, 1.45f, out spot);
        Stand(spot, brute.transform.position);
        foreach (var x in Face(brute)) yield return x;
        net.ThrowHaymaker(brute, me);
        while (Loading(brute) < 0.89f) yield return null;
        input.CoverOverride = true;
        yield return 0.4f;
        Expect(me.Health > 99f && fists.LastBlock == PlayerCombat.BlockResult.Parried && brute.Current == PedestrianBody.State.Stagger, $"perfect block: {fists.LastBlock}, HP {me.Health:0}, them {brute.Current}");
        input.CoverOverride = null;
        foreach (var x in Settle()) yield return x;

        // 12. Win some of it back.
        brute = Pick(b => b.Combat != null, 1.45f, out spot);
        Stand(spot, brute.transform.position);
        foreach (var x in Face(brute)) yield return x;
        me.TakeDamage(20f);
        yield return null; yield return null;
        float owed = me.Grit, low = me.Health;
        hurt = 0;
        // They block and duck like anyone. Keep swinging until one lands.
        foreach (var x in Punches(brute, 8, () => me.Health > low)) yield return x;
        float back = me.Health - low;
        HudShot("grit_hud");
        foreach (var x in Punches(brute, 5, () => false)) yield return x;
        Expect(owed > 11f && back is > 2f and < 8f && hurt == 0 && me.Health <= low + owed + 0.1f, $"grit: owed {owed:0.0}, one punch gave {back:0.0}, ended on {me.Health:0} (never more than was owed), hit again {hurt}x");
        foreach (var x in Settle()) yield return x;

    floor:
        // 13. Stay on the floor and they put the boot in.
        PedestrianNet.Calm = false;
        brute = Pick(b => b.Combat != null, 1.7f, out spot);
        Stand(spot, brute.transform.position);
        foreach (var x in Face(brute)) yield return x;
        drunk.KnockOut(Vector3.ProjectOnPlane(me.transform.position - brute.transform.position, Vector3.up).normalized * 0.1f);
        t0 = Time.time;
        while (!brute.Stomping && Time.time - t0 < 3f) yield return null;
        float raisedAt = Time.time - t0;
        yield return 0.5f;
        Shot("boot", brute.transform.position, 60f, 2.8f);
        HudShot("boot_hud");
        while (brute.Stomping && me.Health > 99f) yield return null;
        yield return 0.15f;
        Expect(me.Health is < 95f and > 85f, $"boot: foot up {raisedAt:0.0} s after the fall, HP {me.Health:0}");
        foreach (var x in Settle()) yield return x;

        // 13b. Wasted, you lie there far longer. Still two at most.
        brute = Pick(b => b.Combat != null, 1.7f, out spot);
        Stand(spot, brute.transform.position);
        foreach (var x in Face(brute)) yield return x;
        drunk.SetSobriety(0f);
        from = _played.Count;
        drunk.KnockOut(Vector3.ProjectOnPlane(me.transform.position - brute.transform.position, Vector3.up).normalized * 0.1f);
        t0 = Time.time;
        while (me.Controller.IsFallen && !me.Controller.IsGettingUp && Time.time - t0 < 9f) yield return null;
        float lain = Time.time - t0;
        int boots = _played.Skip(from).Count(e => e.r == PedReaction.Stomp);
        Expect(boots is 1 or 2, $"wasted: down {lain:0.0} s, {boots} boots, HP {me.Health:0}");
        drunk.SetSobriety(1f);
        foreach (var x in Settle()) yield return x;

        // 14. Or roll.
        foreach (bool limp in new[] { true, false })
        {
            brute = Pick(b => b.Combat != null, 1.7f, out spot);
            Stand(spot, brute.transform.position);
            foreach (var x in Face(brute)) yield return x;
            Vector3 away = Vector3.ProjectOnPlane(me.transform.position - brute.transform.position, Vector3.up).normalized * 0.1f;
            // Just up from the last one: there's a moment in which nothing knocks you over.
            t0 = Time.time;
            if (limp) drunk.KnockOut(away);
            else while (!me.Controller.IsFallen && Time.time - t0 < 3f) { drunk.ForceFall(away); yield return null; }
            t0 = Time.time;
            while (!(brute.Stomping && brute.Telegraph > 0.35f) && Time.time - t0 < 3f) yield return null;
            Vector3 lay = me.transform.position;
            bool could = me.Controller.CanRoll;
            input.DodgeOverride = true;
            yield return null; yield return null;
            input.DodgeOverride = false;
            float rolled = Time.time;
            yield return 0.35f;
            if (limp) Shot("roll", me.transform.position, 60f, 2.8f);
            while (brute.Stomping) yield return null;
            float hpAfter = me.Health, moved = Vector3.ProjectOnPlane(me.transform.position - lay, Vector3.up).magnitude;
            while (me.Controller.IsFallen) yield return null;
            Expect(could && hpAfter > 99f && Time.time - rolled < 2.6f, $"roll ({(limp ? "limp" : "fall clip")}): could={could}, HP {hpAfter:0}, {moved:0.0} m, up {Time.time - rolled:0.0} s later");
            foreach (var x in Settle()) yield return x;
        }

        // 15. Half beaten, and furious about it.
        brute = Pick(b => b.Combat != null, 1.45f, out spot);
        Stand(spot, brute.transform.position);
        float usual = brute.Combat.Profile.rage;
        brute.Combat.Profile.rage = 1f;
        foreach (var x in Face(brute)) yield return x;
        from = _played.Count;
        foreach (var x in Punches(brute, 20, () => brute.Combat.Health(Time.time) < 0.5f)) yield return x;
        float beaten = brute.Combat.Health(Time.time);
        t0 = Time.time;
        while (!brute.Roaring && Time.time - t0 < 6f) yield return null;
        yield return 0.4f;
        Shot("snapped", brute.transform.position, 60f, 2.8f);
        HudShot("snapped_hud");
        yield return 0.8f;
        Expect(Saw(brute, PedReaction.Enrage, from) && brute.Enraged && brute.Fighting, $"snapped: {Saw(brute, PedReaction.Enrage, from)} (beaten down to {beaten:0.00}), still at it: {brute.Current}, engaged={brute.Combat.Engaged}");
        brute.Combat.Profile.rage = usual;
        foreach (var x in Settle()) yield return x;

    haul:
        // 16. Tonight's earnings are on you, so they're on the line.
        var ledger = (NetworkList<NightManager.DrinkRecord>)typeof(NightManager).GetField("_drinks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(night);
        for (int i = 0; i < 3; i++) ledger.Add(new NightManager.DrinkRecord { Client = me.OwnerClientId, Bar = 900 + i, Reward = 50 + 25 * i });
        for (int round = 0; round < (Haul ? 8 : 2); round++)
        {
            foreach (var b in PedestrianSystem.Instance.Bodies) if (b && b.Fighting) b.ResetNow();
            thief = Pick(b => b.Combat != null, 2f, out spot);
            Stand(spot, thief.transform.position);
            me.Cash = 40;
            foreach (var x in Face(thief)) yield return x;
            me.TakeDamage(60f); me.TakeDamage(60f);
            t0 = Time.time;
            PedestrianBody Robber() => PedestrianSystem.Instance.Bodies.FirstOrDefault(b => b && b.Loot > 0);
            string trace = "";
            for (float next = 0f; Robber() == null && Time.time - t0 < 6f;)
            {
                if (Time.time - t0 >= next)
                {
                    next += 0.5f;
                    var by = PedestrianSystem.Instance.Bodies.FirstOrDefault(b => b && b.Frisking) ?? thief;
                    trace += $" {(by == thief ? "" : $"#{by.Id} ")}{by.Current} {Vector3.ProjectOnPlane(by.transform.position - me.transform.position, Vector3.up).magnitude:0.0} m{(me.KnockedOut ? "" : " (up)")},";
                }
                yield return null;
            }
            if (Robber() == null) Log($"      nobody robbed you: #{thief.Id}{trace}");
            thief = Robber() ?? thief;   // whoever was closest
            int loot = thief.Loot, carried = night.Earnings(me.OwnerClientId);
            if (round == 0 || Haul)
            {
                HudShot("haul_hud");
                yield return 1.5f;
                while (thief.Hurt) yield return null;
                Stand(thief.transform.position - thief.transform.forward * 1.2f, thief.transform.position);
                PedestrianNet.ReportHit(thief.Id, thief.transform.forward * 7f, PedHitKind.Punch, GuardDirection.Left);
                yield return 0.2f;
                Expect(loot == 106 && carried == 135 && night.Earnings(me.OwnerClientId) == 225 && me.Cash == 40, $"haul: stole ${loot}, left ${carried} of $225, returned ${night.Earnings(me.OwnerClientId)} and ${me.Cash} cash");
            }
            else
            {
                typeof(PedestrianNet).GetMethod("Escaped", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(net, new object[] { thief });
                yield return 0.2f;
                Expect(loot == 106 && night.Earnings(me.OwnerClientId) == 135 && me.Cash == 24 && thief.Loot == 0, $"got away with ${loot}: ${night.Earnings(me.OwnerClientId)} and ${me.Cash} cash left");
            }
            foreach (var x in Settle()) yield return x;
        }
    }

    // From the side, at head height, on whichever side is open.
    static void Shot(string name, Vector3 at, float fov, float distance = 3.6f)
    {
        var go = new GameObject("shot");
        var cam = go.AddComponent<Camera>();
        cam.CopyFrom(Camera.main);
        cam.fieldOfView = fov;
        cam.cullingMask = ~0;
        Vector3 eye = at + Vector3.up * 1.4f, best = eye + Vector3.forward;
        float most = 0f;
        for (int a = 0; a < 360; a += 30)
        {
            Vector3 dir = Quaternion.Euler(-8f, a, 0f) * Vector3.forward;
            float d = Physics.Raycast(eye + dir * 0.5f, dir, out var hit, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance : distance;
            if (d > most) { most = d; best = eye + dir * d; }
        }
        go.transform.SetPositionAndRotation(best, Quaternion.LookRotation(at + Vector3.up * 1.1f - best));
        var rt = RenderTexture.GetTemporary(1280, 720, 24);
        cam.targetTexture = rt;
        cam.Render();
        Save(rt, name);
        cam.targetTexture = null;
        RenderTexture.ReleaseTemporary(rt);
        UnityEngine.Object.DestroyImmediate(go);
    }

    // The player's own view with the overlay canvases drawn into it.
    static void HudShot(string name)
    {
        var cam = Camera.main;
        var overlays = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToList();
        var rt = RenderTexture.GetTemporary(1920, 1080, 24);
        var old = cam.targetTexture;
        cam.targetTexture = rt;
        foreach (var c in overlays) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.05f; }
        Canvas.ForceUpdateCanvases();
        cam.Render();
        Save(rt, name);
        foreach (var c in overlays) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
        cam.targetTexture = old;
        RenderTexture.ReleaseTemporary(rt);
    }

    static void Save(RenderTexture rt, string name)
    {
        var was = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        RenderTexture.active = was;
        File.WriteAllBytes($"Logs/brawl_{name}.png", tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
    }
}
