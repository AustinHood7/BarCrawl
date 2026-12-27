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
/// BarCrawl → Test → Tap Combat: does a click punch, does Block block, and does the HUD's data move?
/// Solo host, about 50 s. Real button taps on the real arm: press-to-contact time and hit rate at three distances,
/// sober / tipsy / wasted, punches to a knockdown, block / perfect block / guard break, damage, knockout and wake-up.
/// Writes Logs/tap_combat.txt and Logs/tap_*.png. Lines marked FAIL are regressions.
/// </summary>
[InitializeOnLoad]
static class TapCombatTest
{
    const string Key = "BarCrawl.TapCombat", LogPath = "Logs/tap_combat.txt";
    static readonly StringBuilder _log = new();
    static IEnumerator _run;
    static double _wait;
    static int _failures;

    static TapCombatTest() => EditorApplication.playModeStateChanged += s =>
    {
        if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false)) Begin();
        if (s == PlayModeStateChange.EnteredEditMode) SessionState.SetBool(Key, false);
    };

    [MenuItem("BarCrawl/Test/Tap Combat")]
    static void Run() => Run(false);
    [MenuItem("BarCrawl/Test/Tap Combat Moves")]
    static void RunMoves() => Run(true);

    static void Run(bool moves)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        SessionState.SetBool(Key, true);
        SessionState.SetBool(Key + ".Moves", moves);   // only section 2a
        EditorApplication.EnterPlaymode();
    }

    static void Begin()
    {
        _log.Clear();
        _failures = 0; _wait = 0;
        Log($"Tap combat {DateTime.Now}");
        PedestrianNet.Calm = true;   // these measure one opponent at a time; Brawl covers the rest
        _run = Script();
        EditorApplication.update += Tick;
    }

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
        SessionState.SetBool(Key, false);
        Log("Finished: " + why);
        Debug.Log("Tap Combat " + why);
        if (EditorApplication.isPlaying) EditorApplication.delayCall += EditorApplication.ExitPlaymode;
    }

    static IEnumerator Script()
    {
        yield return 2f;
        var nm = NetworkManager.Singleton;
        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
        nm.StartHost();
        while (!NetworkPlayer.Local || !PedestrianSystem.Instance || !PedestrianSystem.Instance.Bodies.Any()) yield return null;
        yield return 4f;
        bool moves = SessionState.GetBool(Key + ".Moves", false);
        var me = NetworkPlayer.Local;
        var pc = me.Controller;
        var combat = me.GetComponent<PlayerCombat>();
        var drunk = me.GetComponent<DrunkPhysics>();
        var input = me.GetComponent<PlayerInputReader>();
        var cam = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCamera>();
        cam.FirstPerson = true;
        input.PunchOverride = input.RightPunchOverride = false;   // only taps from here on
        input.CoverOverride = false;
        input.LookDegreesOverride = Vector2.zero;
        input.MoveOverride = Vector2.zero;

        NightManager.Instance.StartRun();
        yield return 1f;

        // An empty pad above the city.
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.transform.position = new Vector3(0f, 299.5f, 0f);
        pad.transform.localScale = new Vector3(40f, 1f, 40f);
        Vector3 stand = new(0f, 301.12f, 0f);
        var turns = (Dictionary<ulong, float>)typeof(PedestrianNet).GetField("_nextCounter",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(PedestrianNet.Instance);
        var used = new HashSet<PedestrianBody>();
        PedestrianBody Pick(bool fights)
        {
            var b = PedestrianSystem.Instance.Bodies.FirstOrDefault(x => x && !x.Busy && !used.Contains(x) && x.Id < 10000 && x.IK != null && x.Combat != null == fights && x.Drunk < 0.3f);
            if (!b) throw new InvalidOperationException("Nobody suitable in this city");
            used.Add(b);
            // Off screen the animator stops, and a teleported body would leave its skeleton behind.
            b.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return b;
        }
        void Pin(PedestrianBody b, float distance)
        {
            turns[me.OwnerClientId] = Time.time + 60f;
            if (!b.Busy) b.Play(PedReaction.Watch, Vector3.zero, pc.transform.position, me.OwnerClientId, 60f, 60f);
            b.transform.SetPositionAndRotation(new Vector3(0f, 300f, stand.z + distance), Quaternion.Euler(0f, 180f, 0f));
            Physics.SyncTransforms();
        }
        void Reset(float sobriety)
        {
            drunk.SetSobriety(sobriety);
            pc.Teleport(stand, Quaternion.identity);
            Physics.SyncTransforms();
        }
        int hits = 0; float hitAt = 0f; bool finisher = false;
        combat.Landed += (t, p, landedPower, guarded, fin) => { hits++; hitAt = Time.time; finisher = fin; };

        // Press, then whip the view across the target: from 20 degrees short of it to 20 past it in 0.11 s.
        float sweepFrom = 0f;
        IEnumerator Whip(PedestrianBody b, float distance, bool rightHand, float seconds)
        {
            float side = rightHand ? -1f : 1f, start = Time.time, done = 0f;
            if (rightHand) { input.RightPunchOverride = true; input.RightTapOverride = true; } else { input.PunchOverride = true; input.LeftTapOverride = true; }
            while (Time.time - start < seconds)
            {
                if (hits == 0) Pin(b, distance);
                float now = Mathf.Clamp01((Time.time - start) / 0.11f) * 40f;
                input.LookDegreesOverride = new Vector2(side * (now - done), 0f);
                done = now;
                if (now >= 40f) input.PunchOverride = input.RightPunchOverride = false;
                yield return null;
            }
            input.PunchOverride = input.RightPunchOverride = false;
        }

        // 1. Press → contact, how often it connects and how hard, poked and whipped.
        float power = 0f;
        combat.Landed += (t, p, force, guarded, fin) => power = force;
        var strengths = new Dictionary<string, float>();
        var dummy = Pick(false);
        Vector3 dummyHome = dummy.HomeWorld;
        foreach (var (name, sobriety, slowest, rate, most) in new[] { ("sober", 1f, 0.2f, 0.95f, 1f), ("tipsy", 0.5f, 0.35f, 0.5f, 1f), ("wasted", 0f, 0.5f, 0.15f, 0.85f) }.Where(_ => !moves))
            foreach (bool whip in new[] { false, true })
            {
                float total = 0f, force = 0f; int landed = 0, thrown = 0;
                string by = "";
                foreach (float distance in new[] { 1.15f, 1.5f, 1.85f })
                {
                    var b = dummy;
                    int here = 0;
                    for (int i = 0; i < 6; i++)
                    {
                        bool right = i % 2 == 1;
                        Reset(sobriety);
                        sweepFrom = whip ? (right ? 20f : -20f) : 0f;
                        pc.Teleport(stand, Quaternion.Euler(0f, sweepFrom, 0f));
                        Pin(b, distance);
                        yield return 0.12f;
                        Pin(b, distance);
                        hits = 0;
                        float pressed = Time.time;
                        if (whip) { var w = Whip(b, distance, right, 0.6f); while (hits == 0 && w.MoveNext()) yield return w.Current; input.PunchOverride = input.RightPunchOverride = false; }
                        else
                        {
                            if (right) input.RightTapOverride = true; else input.LeftTapOverride = true;
                            while (Time.time - pressed < 0.6f && hits == 0) { Pin(b, distance); yield return null; }
                        }
                        thrown++;
                        if (hits > 0) { here++; landed++; total += hitAt - pressed; force += power; }
                        yield return 0.2f;
                        b.ResetNow();
                    }
                    by += $" {distance:0.00} m {here}/6";
                    b.HomeWorld = dummyHome;
                    if (!whip && sobriety < 0.9f) break;   // pokes: one distance is enough once drunk
                }
                float mean = landed > 0 ? total / landed : 9f, got = landed / (float)thrown;
                strengths[name + whip] = landed > 0 ? force / landed : 0f;
                Expect(mean <= slowest && (!whip || got >= rate && got <= most), $"{name} {(whip ? "whip" : "poke")}: {landed}/{thrown} connect ({by.Trim()}), {mean * 1000f:0} ms from press to contact, power {strengths[name + whip]:0.0}");
            }
        if (!moves) Expect(strengths["soberTrue"] > strengths["soberFalse"] * 2.2f, "a whip hits more than twice as hard as a poke");

        // 2. Whip left, right, left on the same person. The view between hits: how much your own camera is thrown about.
        foreach (bool fights in new[] { false, true }.Where(_ => !moves))
        {
            var b = Pick(fights);
            Vector3 home = b.HomeWorld;
            Reset(1f);
            pc.Teleport(stand, Quaternion.Euler(0f, -20f, 0f));
            Pin(b, 1.3f);
            yield return 1.8f;   // the view is still narrowing from the wasted round before
            int taps = 0, before = hits, landedTotal = 0; float began = Time.time, jolt = 0f, zoom = 0f;
            var view = Camera.main; float fov = view.fieldOfView;
            Vector3 last = view.transform.position - pc.transform.position;
            bool third = false;
            while (b.Current != PedestrianBody.State.Down && taps < 12)
            {
                hits = 0;
                var w = Whip(b, 1.3f, taps++ % 2 == 1, 0.34f);
                while (w.MoveNext())
                {
                    Vector3 eye = view.transform.position - pc.transform.position;
                    jolt = Mathf.Max(jolt, (eye - last).magnitude / Mathf.Max(Time.deltaTime, 0.002f)); last = eye;
                    zoom = Mathf.Max(zoom, Mathf.Abs(view.fieldOfView - fov));
                    yield return null;
                }
                landedTotal += hits;
                third |= finisher;
                if (hits == 0) Log($"info  whip {taps} missed: down {pc.IsFallen}, them {b.Current} at {b.transform.position - pc.transform.position}, aim {combat.AimDirection}");
                if (taps == 2) ScreenCapture.CaptureScreenshot($"Logs/tap_{(fights ? "fighter" : "bystander")}.png");
            }
            Expect(b.Current == PedestrianBody.State.Down && landedTotal >= 3 && landedTotal <= 6 && third,
                $"{(fights ? "fighter" : "bystander")} down after {landedTotal} whipped punches in {Time.time - began:0.00} s, finisher {third}, HP shown {b.ShownHealth:0.00}");
            Expect(jolt < 2.5f && zoom < 2f, $"steady view while punching: moved at most {jolt:0.00} m/s, zoom {zoom:0.0} degrees");
            b.HomeWorld = home;
            yield return 0.4f;
        }

        // 2a. Moves: what you were doing decides what a whipped punch turns into.
        IEnumerator Sweep(Vector2 degrees, bool right)
        {
            if (right) { input.RightPunchOverride = true; input.RightTapOverride = true; } else { input.PunchOverride = true; input.LeftTapOverride = true; }
            float start = Time.time; Vector2 done = Vector2.zero;
            while (Time.time - start < 0.6f)
            {
                Vector2 now = degrees * Mathf.Clamp01((Time.time - start) / 0.1f);
                input.LookDegreesOverride = now - done; done = now;
                if (now == degrees) input.PunchOverride = input.RightPunchOverride = false;
                yield return null;
            }
            input.LookDegreesOverride = new Vector2(0f, -degrees.y);   // look level again
            yield return null;
            input.LookDegreesOverride = Vector2.zero;
            input.PunchOverride = input.RightPunchOverride = false;
        }
        foreach (var (move, sobriety) in new[] { (PlayerCombat.Move.Superman, 1f), (PlayerCombat.Move.Dash, 1f), (PlayerCombat.Move.Counter, 1f), (PlayerCombat.Move.Superman, 0f), (PlayerCombat.Move.Dash, 0f) })
        {
            int landedMoves = 0, floored = 0; float total = 0f; string got = "";
            for (int i = 0; i < 4; i++)
            {
                float distance = move == PlayerCombat.Move.Superman ? 2.7f : move == PlayerCombat.Move.Dash ? 2.6f : 1.3f;
                Reset(sobriety);
                Pin(dummy, distance);
                yield return 0.3f;
                hits = 0;
                bool right = i % 2 == 1;
                if (move == PlayerCombat.Move.Superman) { input.JumpOverride = true; yield return 0.14f; }
                else if (move == PlayerCombat.Move.Dash)
                {
                    input.MoveOverride = Vector2.up;
                    foreach (bool held in new[] { true, false, true }) { input.SprintOverride = held; yield return 0.05f; }
                    input.SprintOverride = false;
                }
                else { input.DodgeOverride = true; yield return null; input.DodgeOverride = false; yield return 0.2f; }
                var s = Sweep(move == PlayerCombat.Move.Superman ? new Vector2(0f, -32f) : new Vector2(right ? -32f : 32f, 0f), right);
                while (s.MoveNext())
                {
                    if (hits == 0) Pin(dummy, distance);
                    if (hits == 1 && i == 0 && sobriety > 0f) { hits++; ScreenCapture.CaptureScreenshot($"Logs/tap_move_{move}.png"); }
                    yield return null;
                }
                input.MoveOverride = Vector2.zero;
                got += $" [{dummy.transform.position.z - pc.transform.position.z:0.0} m]{combat.LastMove}{(hits > 0 ? "" : " (missed)")}";
                if (hits > 0 && combat.LastMove == move) { landedMoves++; total += power; }
                if (dummy.Current == PedestrianBody.State.Down) floored++;
                yield return 0.3f;
                for (float t = 0f; pc.IsFallen && t < 6f; t += Time.deltaTime) yield return null;
                dummy.ResetNow();
                dummy.HomeWorld = dummyHome;
            }
            float mean = landedMoves > 0 ? total / landedMoves : 0f;
            if (sobriety > 0f) strengths[move.ToString()] = mean;
            Expect((sobriety > 0f ? landedMoves >= 3 : mean < strengths[move.ToString()]) && floored == 0, $"{(sobriety > 0f ? "sober" : "wasted")} {move}: {landedMoves}/4 landed, power {mean:0.0}, floored in one hit {floored} ({got.Trim()})");
        }
        // Three in a row: the last whip's direction names the finisher.
        foreach (var (move, last) in new[] { (PlayerCombat.Move.Hook, Vector2.zero), (PlayerCombat.Move.Uppercut, new Vector2(0f, 30f)), (PlayerCombat.Move.Overhand, new Vector2(0f, -30f)) })
        {
            Reset(1f);
            pc.Teleport(stand, Quaternion.Euler(0f, -20f, 0f));
            Pin(dummy, 1.3f);
            yield return 0.3f;
            for (int i = 0; i < 3; i++)
            {
                hits = 0;
                bool right = i % 2 == 1;
                if (i == 2 && last != Vector2.zero) { input.LookDegreesOverride = new Vector2(20f, 0f); yield return null; input.LookDegreesOverride = Vector2.zero; yield return 0.12f; }
                var s = i < 2 || last == Vector2.zero ? Whip(dummy, 1.3f, right, 0.34f) : Sweep(last, right);
                while (s.MoveNext()) { if (hits == 0) Pin(dummy, 1.3f); yield return null; }
            }
            Expect(hits > 0 && finisher && combat.LastMove == move, $"finisher {move}: got {combat.LastMove}, landed {hits > 0}, power {power:0.0}, them {dummy.Current}");
            yield return 0.3f;
            dummy.ResetNow();
            dummy.HomeWorld = dummyHome;
        }
        Reset(1f);
        yield return 0.3f;
        int dives = combat.SupermanMisses;
        input.JumpOverride = true;
        yield return 0.14f;
        { var s = Sweep(new Vector2(0f, -32f), true); while (s.MoveNext()) yield return null; }
        Expect(combat.SupermanMisses == dives + 1, $"a superman punch at nobody costs your balance: {combat.SupermanMisses - dives}, staggering {drunk.IsStaggering}");
        yield return 1.2f;

        // 2c. Slide kick: a fresh person stumbles, a worn one goes over. Wasted and nobody there: you stay down.
        void Punched(PedestrianBody b, int times) { for (int i = 0; i < times; i++) { PedestrianNet.ReportHit(b.Id, Vector3.forward * 7.5f, PedHitKind.Punch, GuardDirection.None); typeof(PedestrianBody).GetField("LastImpactTime", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(b, -9f); } }
        var fighter = Pick(true);
        Vector3 fighterHome = fighter.HomeWorld;
        foreach (var (who, worn, sobriety) in new[] { (dummy, 0, 1f), (dummy, 1, 1f), (fighter, 0, 1f), (fighter, 2, 1f), (dummy, 0, 0f), (null, 0, 1f), ((PedestrianBody)null, 0, 0f) })
        {
            Reset(sobriety);
            yield return 1.6f;
            pc.Teleport(stand - Vector3.forward * (sobriety > 0f ? 0f : 6f), Quaternion.identity);
            if (who) Pin(who, 4.6f);
            hits = 0; power = 0f;
            cam.FirstPerson = who;   // nobody to kick: look at the pose from outside
            input.MoveOverride = Vector2.up; input.SprintOverride = true;
            for (float t = 0f; t < 2.5f && (sobriety > 0f ? t < 0.4f : pc.transform.position.z < stand.z + 1.4f); t += Time.deltaTime) yield return null;   // drunk legs take longer to get going
            if (who) Punched(who, worn);
            hits = 0;
            input.DodgeOverride = true; yield return null; yield return null; input.DodgeOverride = false;
            var state = PedestrianBody.State.Watch; float from = pc.transform.position.z, slid = 0f; bool kicked = false, down = false, shot = false;
            for (float t = 0f; t < 0.95f; t += Time.deltaTime)
            {
                kicked |= pc.SlideKicking;
                if (pc.SlideKicking) slid = pc.transform.position.z - from; else if (kicked || t > 0.15f) input.MoveOverride = Vector2.zero;
                down |= pc.IsFallen;
                if (pc.SlidePhase > 0.3f && !shot && sobriety > 0f) { shot = true; ScreenCapture.CaptureScreenshot($"Logs/tap_slide_{(who ? who.Combat != null ? "fighter" : "bystander" : "miss")}{worn}.png"); }
                if (who && hits == 0) Pin(who, 4.6f);
                if (who && hits > 0 && state == PedestrianBody.State.Watch) state = who.Current;
                yield return null;
            }
            input.MoveOverride = Vector2.zero; input.SprintOverride = false;
            string label = $"slide kick, {(sobriety > 0f ? "sober" : "wasted")}, {(who ? (who.Combat != null ? "fighter" : "bystander") + (worn > 0 ? " worn down" : " fresh") : "nobody there")}: slid {slid:0.0} m, hits {hits}, power {power:0.0}, them {state}, you fell {down}";
            Expect(kicked && (who ? sobriety <= 0f || hits == 1 && !down && combat.LastMove == PlayerCombat.Move.Slide && state == (worn > 0 ? PedestrianBody.State.Down : PedestrianBody.State.Stagger) : down == sobriety <= 0f), label);
            for (float t = 0f; pc.IsFallen && t < 6f; t += Time.deltaTime) yield return null;
            if (who) { yield return 0.3f; who.ResetNow(); who.HomeWorld = who == dummy ? dummyHome : fighterHome; }
        }

        cam.FirstPerson = true;
        // Wasted, but with somebody 2.4 m ahead of where you are really going: the sway decides.
        int swept = 0; string offs = "";
        for (int i = 0; i < 8; i++)
        {
            Reset(0f);
            pc.Teleport(stand - Vector3.forward * 6f, Quaternion.identity);
            input.MoveOverride = Vector2.up; input.SprintOverride = true;
            for (float t = 0f; t < 1.3f + 0.15f * i; t += Time.deltaTime) yield return null;
            Vector3 way = Vector3.ProjectOnPlane(pc.Velocity, Vector3.up).normalized, spot = pc.transform.position + way * 2.4f + Vector3.down;
            hits = 0;
            bool began = false;
            input.DodgeOverride = true; yield return null; yield return null; input.DodgeOverride = false;
            for (float t = 0f; t < 0.8f; t += Time.deltaTime)
            {
                if (hits == 0) { Pin(dummy, 0f); dummy.transform.position = spot; Physics.SyncTransforms(); }
                if (pc.SlideKicking && !began) { began = true; offs += $" {Vector3.SignedAngle(way, pc.SlideDirection, Vector3.up):0}"; }
                if (began) input.MoveOverride = Vector2.zero;
                yield return null;
            }
            input.MoveOverride = Vector2.zero; input.SprintOverride = false;
            if (hits > 0) swept++;
            for (float t = 0f; pc.IsFallen && t < 6f; t += Time.deltaTime) yield return null;
            yield return 0.2f;
            dummy.ResetNow(); dummy.HomeWorld = dummyHome;
        }
        Expect(swept >= 2, $"slide kick, wasted, at close range: {swept}/8 connect, off line by{offs} degrees");
        // 2d. Grab with empty hands, then press and whip: they go that way. A click only pushes.
        var other = Pick(false);
        Vector3 otherHome = other.HomeWorld;
        foreach (var (who, worn, whipX, sobriety, crowd) in new[] { (dummy, 0, 32f, 1f, false), (dummy, 0, -32f, 1f, true), (dummy, 0, 0f, 1f, false), (fighter, 0, 32f, 1f, false), (fighter, 2, 32f, 1f, false), (dummy, 0, 32f, 0f, false) })
        {
            Reset(sobriety);
            yield return 1.6f;
            pc.Teleport(stand, Quaternion.identity);
            Pin(who, 1.45f);
            yield return 0.1f;
            hits = 0; power = 0f;
            input.GrabOverride = true;
            float asked = Time.time;
            while (!me.Grappling && Time.time - asked < 1f) { Pin(who, 1.45f); yield return null; }
            float took = Time.time - asked;
            bool held = me.Grappling && me.GripTarget == who.transform;
            yield return 0.25f;
            if (whipX > 0f && worn == 0 && who == dummy && sobriety > 0f) { ScreenCapture.CaptureScreenshot("Logs/tap_grab.png"); yield return 0.15f; }   // its hitch would swallow the whip
            if (crowd)
            {
                other.Play(PedReaction.Watch, Vector3.zero, pc.transform.position, me.OwnerClientId, 60f, 60f);
                other.transform.position = who.transform.position + new Vector3(-1.5f, 0f, 0.6f);
                Physics.SyncTransforms();
            }
            if (worn > 0) typeof(NpcCombatAI).GetField("_strain", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(who.Combat, 15f);
            if (worn > 0) typeof(NpcCombatAI).GetField("_lastImpact", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(who.Combat, Time.time);
            Vector3 at = who.transform.position, thrown = Vector3.zero;
            System.Action<PedestrianBody, PedReaction> played = null;
            var state = PedReaction.None; bool bowled = false; float when = 0f;
            var hips = who.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips);
            void Track() { if (state != PedReaction.None && Time.time - when < 0.45f) thrown = hips.position - at; }
            played = (b, r) => { if (r is PedReaction.Stagger or PedReaction.Down) { if (b == who) { state = r; when = Time.time; } if (b == other) bowled = true; } };
            PedestrianNet.Played += played;
            if (whipX == 0f) { input.RightTapOverride = true; for (float t = 0f; t < 0.5f; t += Time.deltaTime) { Track(); yield return null; } }
            else { var s = Sweep(new Vector2(whipX, 0f), true); int frame = 0; while (s.MoveNext()) { Track(); if (state != PedReaction.None && frame++ == 8 && who == dummy) ScreenCapture.CaptureScreenshot("Logs/tap_throw.png"); yield return null; } }
            yield return 0.4f;
            PedestrianNet.Played -= played;
            input.GrabOverride = false;
            var want = who == dummy ? (whipX == 0f ? PedReaction.Stagger : PedReaction.Down) : worn > 0 ? PedReaction.Down : PedReaction.Stagger;
            Expect(held && !me.Grappling && (sobriety <= 0f || state == want && thrown.x * whipX >= 0f && (whipX == 0f || Mathf.Abs(thrown.x) > 0.5f)) && (!crowd || bowled),
                $"{(whipX == 0f ? "push" : whipX > 0f ? "throw right" : "throw left")}, {(sobriety > 0f ? "sober" : "wasted")}, {(who.Combat != null ? "fighter" : "bystander")}{(worn > 0 ? " worn down" : "")}: held {held} after {took:0.00} s, power {power:0.0}, {state}, went ({thrown.x:0.0}, {thrown.z:0.0}) m{(crowd ? $", knocked into someone {bowled}" : "")}");
            for (float t = 0f; pc.IsFallen && t < 6f; t += Time.deltaTime) yield return null;
            who.ResetNow(); who.HomeWorld = who == dummy ? dummyHome : fighterHome;
            if (crowd) { other.ResetNow(); other.HomeWorld = otherHome; }
        }
        input.GrabOverride = null;
        if (moves) yield break;

        // 2b. Everything you aim sways with drink, and you can see where.
        float tipsySway = 0f;
        foreach (var (name, sobriety) in new[] { ("fresh", 0.9f), ("tipsy", 0.5f), ("wasted", 0f) })
        {
            Reset(sobriety);
            float off = 0f, until2 = Time.time + 3f;
            while (Time.time < until2) { off = Mathf.Max(off, Vector3.Angle(Vector3.forward, drunk.SwayAim(Vector3.forward))); yield return null; }
            if (name == "tipsy") tipsySway = off;
            Expect(name == "fresh" ? off < 0.1f : name == "tipsy" ? off > 3f : off > tipsySway, $"weapon sway {name}: up to {off:0.0} degrees");
        }

        // 3. Blocking. Hits come from straight ahead, as an NPC's do.
        PlayerCombat.BlockResult result = default; float lost = 0f;
        combat.Took += (r, dmg, push) => { result = r; lost = dmg; };
        void Hit(float force) => combat.TakeHit(-combat.AimDirection * force, false, true, null, GuardDirection.Left, hurts: true);
        Reset(1f);
        yield return 0.3f;
        float hp = me.Health;
        Hit(5f);
        yield return 0.1f;
        Expect(result == PlayerCombat.BlockResult.None && me.Health < hp - 4f, $"no guard: {result}, HP {hp:0} -> {me.Health:0}");
        ScreenCapture.CaptureScreenshot("Logs/tap_hurt.png");
        yield return 0.8f;
        Reset(1f);
        yield return 0.5f;
        hp = me.Health;
        input.CoverOverride = true;
        yield return 0.5f;
        Hit(5f);
        yield return 0.05f;
        Expect(result == PlayerCombat.BlockResult.Blocked && Mathf.Approximately(me.Health, hp) && !pc.IsFallen, $"held block: {result}, guard {combat.Guard:0.00}, HP {me.Health:0}");
        ScreenCapture.CaptureScreenshot("Logs/tap_block.png");
        yield return 0.2f;
        for (int i = 0; i < 6 && result != PlayerCombat.BlockResult.GuardBroken; i++) { Hit(6f); yield return 0.05f; }
        Expect(result == PlayerCombat.BlockResult.GuardBroken, $"guard breaks under a flurry: {result}");
        input.CoverOverride = false;
        yield return 2.5f;

        // 4. A perfect block on a real fighter's real punch.
        var rival = Pick(true);
        Vector3 rivalHome = rival.HomeWorld;
        Reset(1f);
        Pin(rival, 1.3f);
        yield return 0.4f;
        turns.Clear();
        bool swung = PedestrianNet.Instance.TryCounter(rival, me, GuardDirection.Left, true);
        result = default;
        // The picture first: a 4K one freezes the game for longer than the 0.2 s window it would land in.
        while (rival.Telegraph > 0f && rival.Telegraph < 0.4f) yield return null;
        ScreenCapture.CaptureScreenshot("Logs/tap_telegraph.png");
        while (rival.Telegraph > 0f && rival.Telegraph < 0.86f) yield return null;
        input.CoverOverride = true;
        float limit = Time.time + 0.6f;
        while (result == default && Time.time < limit) yield return null;
        yield return 0.05f;
        Expect(swung && result == PlayerCombat.BlockResult.Parried && rival.Current == PedestrianBody.State.Stagger, $"perfect block: swung {swung}, {result}, attacker {rival.Current}");
        ScreenCapture.CaptureScreenshot("Logs/tap_perfect.png");
        input.CoverOverride = false;
        yield return 0.3f;
        rival.ResetNow();
        rival.HomeWorld = rivalHome;

        // 5. Out of HP: down for the count, then back up.
        for (int i = 0; i < 40 && !me.KnockedOut; i++) { me.TakeDamage(20f); yield return null; }
        yield return 1f;
        Expect(me.KnockedOut && pc.IsFallen, $"knocked out: {me.KnockedOut}, down {pc.IsFallen}");
        ScreenCapture.CaptureScreenshot("Logs/tap_ko.png");
        yield return NetworkPlayer.KnockoutSeconds - 1.5f;
        Expect(pc.IsFallen, "still down before the count ends");
        float until = Time.time + 12f;
        while (pc.IsFallen && Time.time < until) yield return null;
        Expect(!pc.IsFallen && !me.KnockedOut && Mathf.Approximately(me.Health, NetworkPlayer.WakeHealth), $"back up with {me.Health:0} HP");
        input.PunchOverride = input.RightPunchOverride = input.CoverOverride = null;
    }
}
