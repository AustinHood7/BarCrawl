using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>
/// First-person body check: solo host, first person on, then renders the player's own view to
/// Logs/fp_*.png: standing (sober), looking down, walking, mid-jab, guard after the jab, wasted, and a
/// third-person shot after switching back (head restored). Logs hand / eye positions to Logs/fp_test.txt.
/// BarCrawl → Test → First Person Play Test.
/// </summary>
[InitializeOnLoad]
static class FirstPersonPlayTest
{
    const string StateKey = "BarCrawl.FirstPersonPlayTest.State";
    const string LogPath = "Logs/fp_test.txt";

    static readonly Stack<IEnumerator> _stack = new();
    static readonly StringBuilder _log = new();
    static double _tStart, _waitUntil;
    static bool _running;
    static PlayerInputReader _in;

    static FirstPersonPlayTest()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetInt(StateKey, 0) == 1 && !_running) Begin();
            if (s == PlayModeStateChange.EnteredEditMode) SessionState.SetInt(StateKey, 0);
        };
    }

    [MenuItem("BarCrawl/Test/NPC Punch Test")]
    static void RunCounters()
    {
        if (EditorApplication.isPlaying) return;
        SessionState.SetBool(StateKey + ".Counters", true);
        Run();
    }

    [MenuItem("BarCrawl/Test/First Person Play Test")]
    static void Run()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("FirstPersonPlayTest: stop Play mode first."); return; }
        SessionState.SetInt(StateKey, 1);
        EditorApplication.EnterPlaymode();
    }

    static double Now => EditorApplication.timeSinceStartup;
    static void Log(string s) { _log.AppendLine($"[{Now - _tStart,6:0.0}s] {s}"); File.WriteAllText(LogPath, _log.ToString()); }

    static void Begin()
    {
        _running = true;
        PedestrianNet.Calm = true;   // these measure one opponent at a time; Brawl covers the rest
        _log.Clear(); _stack.Clear();
        _log.AppendLine($"First person play test {DateTime.Now}");
        _tStart = Now; _waitUntil = 0;
        _stack.Push(Script());
        EditorApplication.update += Tick;
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) { Finish("left Play mode early"); return; }
        try
        {
            if (Now < _waitUntil) return;
            while (_stack.Count > 0)
            {
                var top = _stack.Peek();
                if (!top.MoveNext()) { _stack.Pop(); continue; }
                if (top.Current is IEnumerator inner) { _stack.Push(inner); continue; }
                if (top.Current is float secs) _waitUntil = Now + secs;
                return;
            }
            Finish("done");
        }
        catch (Exception e) { Finish("exception: " + e); }
    }

    static IEnumerator Counters(NetworkPlayer player, ThirdPersonCamera camera)
    {
        PedestrianBody npc = null;
        foreach (var p in PedestrianSystem.Instance.Bodies)
            if (p != null && p.Personality == PedPersonality.Grumpy && !p.Busy && p.IK != null)
            { npc = p; break; }
        if (npc == null) throw new InvalidOperationException("No fighter");
        var rig = npc.GetComponentInChildren<Animator>();
        rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.transform.position = new Vector3(0, 299.5f, 0);
        pad.transform.localScale = new Vector3(30, 1, 30);
        var spot = new Vector3(0, 300.05f, 0);
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(ThirdPersonCamera).GetField("_targetYaw", flags).SetValue(camera, 0f);
        typeof(ThirdPersonCamera).GetField("_targetPitch", flags).SetValue(camera, 0f);
        var seen = new HashSet<GuardDirection>();
        var timer = typeof(PedestrianBody).GetField("_t", flags);
        IEnumerator WaitForPhase(float time)
        {
            double limit = Now + 4;
            while (npc.Current != PedestrianBody.State.Shove || (float)timer.GetValue(npc) < time)
            {
                if (Now > limit) throw new InvalidOperationException("Counter timed out");
                yield return null;
            }
        }
        for (int i = 0; i < 4; i++)
        {
            player.Controller.Teleport(spot, Quaternion.identity);
            npc.transform.SetPositionAndRotation(spot + Vector3.forward, Quaternion.LookRotation(Vector3.back));
            npc.Play(PedReaction.Block, Vector3.zero, spot, player.OwnerClientId, 0f, 0f);
            yield return WaitForPhase(0.38f);
            var side = npc.CounterSide;
            if (npc.Current != PedestrianBody.State.Shove || !seen.Add(side))
                throw new InvalidOperationException($"Unexpected counter {npc.Current} {side}");
            bool right = side == GuardDirection.Left || side == GuardDirection.High;
            var wrist = rig.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            var head = rig.GetBoneTransform(HumanBodyBones.Head);
            Vector3 Offset() => npc.transform.InverseTransformDirection(wrist.position - head.position);
            var back = Offset();
            Shot(camera, "Logs/wind_" + side + ".png");
            _in.CoverOverride = side == GuardDirection.High || side == GuardDirection.Low;
            _in.PunchOverride = side == GuardDirection.Left;
            _in.GrabOverride = side == GuardDirection.Right;
            typeof(ThirdPersonCamera).GetField("_targetPitch", flags).SetValue(camera, side == GuardDirection.Low ? 24f : 0f);
            yield return WaitForPhase(PedestrianBody.PunchContact);
            Log($"{side} wind={back:F2} strike={Offset():F2} block={player.GetComponent<PlayerCombat>().LastBlock}");
            Shot(camera, "Logs/hit_" + side + ".png");
            _in.CoverOverride = _in.PunchOverride = _in.GrabOverride = null;
            typeof(ThirdPersonCamera).GetField("_targetPitch", flags).SetValue(camera, 0f);
            double limit = Now + 4;
            while (npc.Current == PedestrianBody.State.Shove && Now < limit) yield return null;
            yield return 0.45f;
        }

        var yaw = typeof(ThirdPersonCamera).GetField("_targetYaw", flags);
        player.Controller.Teleport(spot, Quaternion.identity);
        npc.transform.SetPositionAndRotation(spot + Vector3.forward * 1.45f, Quaternion.LookRotation(Vector3.back));
        npc.Play(PedReaction.Watch, Vector3.zero, spot, player.OwnerClientId, 20f, 20f);
        _in.GrabOverride = true;
        var guards = new HashSet<GuardDirection>();
        float lateral = 0f;
        double deadline = Now + 10;
        while (guards.Count < 4 && Now < deadline)
        {
            lateral = Mathf.Max(lateral, Mathf.Abs(npc.transform.position.x - spot.x));
            if (npc.GuardSide != GuardDirection.None && guards.Add(npc.GuardSide))
                Log($"NPC guard {npc.GuardSide}");
            if (npc.Current == PedestrianBody.State.Shove) throw new InvalidOperationException("Attacked a steady guard");
            yield return null;
        }
        Log($"circle lateral={lateral:F2}");
        if (lateral < 0.5f) throw new InvalidOperationException("Missing lateral movement");
        if (guards.Count != 4) throw new InvalidOperationException("Missing guard changes");
        yaw.SetValue(camera, 60f);
        yield return 0.11f;
        Log($"feint exposed {player.ExposedSide}");
        _in.GrabOverride = false;
        yield return 0.4f;
        if (npc.Current == PedestrianBody.State.Shove) throw new InvalidOperationException("Instant feint counter");
        bool landed = false;
        var contacts = new List<GuardDirection>();
        void OnContact(PedestrianBody b)
        {
            if (b != npc) return;
            landed = true;
            contacts.Add(b.CounterSide);
        }
        PedestrianBody.Shoved += OnContact;
        try
        {
            foreach (bool right in new[] { true, false })
            {
                yaw.SetValue(camera, 0f);
                player.Controller.Teleport(spot, Quaternion.identity);
                npc.transform.SetPositionAndRotation(spot + Vector3.forward * 1.45f, Quaternion.LookRotation(Vector3.back));
                npc.Play(PedReaction.Watch, Vector3.zero, spot, player.OwnerClientId, 10f, 10f);
                _in.GrabOverride = right;
                _in.PunchOverride = !right;
                yield return 0.5f;
                landed = false;
                double start = Now;
                yaw.SetValue(camera, right ? 60f : -60f);
                while (npc.Current != PedestrianBody.State.Shove && Now < start + 1.2) yield return null;
                Log($"opening={player.ExposedSide} counter={npc.CounterSide} after={Now-start:F2} state={npc.Current}");
                if (npc.Current != PedestrianBody.State.Shove || npc.CounterSide != player.ExposedSide || Now-start < 0.15)
                    throw new InvalidOperationException("Missed wind-up or wrong side");
                if (!right) player.Controller.Teleport(spot + Vector3.back * 3f, Quaternion.identity);
                yield return WaitForPhase(PedestrianBody.PunchContact + 0.07f);
                Log($"stepped away={!right} contact={landed}");
                if (landed != right) throw new InvalidOperationException("Counter range failed");
                _in.PunchOverride = _in.GrabOverride = false;
                if (right) yield return 3.2f;
            }

            yield return 3.2f;
            player.Controller.Teleport(spot, Quaternion.identity);
            npc.transform.SetPositionAndRotation(spot + Vector3.forward * 1.55f, Quaternion.LookRotation(Vector3.back));
            npc.Play(PedReaction.Watch, Vector3.zero, spot, player.OwnerClientId, 10f, 10f);
            yaw.SetValue(camera, 45f);
            yield return 0.45f;
            _in.GrabOverride = true;
            yield return 0.4f;
            landed = false;
            float Distance() => Vector3.ProjectOnPlane(npc.transform.position - player.transform.position, Vector3.up).magnitude;
            float initial = Distance(), far = initial, close = 10f;
            bool dodged = false, missed = false, replied = false;
            double whip = Now;
            contacts.Clear();
            float retreat = 0f, orbit = 0f;
            Vector3 exitDir = Vector3.zero;
            while (Now < whip + 5.4f)
            {
                yaw.SetValue(camera, 45f - Mathf.Min(100f, (float)(Now - whip) * 760f));
                dodged |= npc.Dodging;
                if (npc.Dodging) far = Mathf.Max(far, Distance());
                missed |= player.ReadSwing == PlayerCombat.SwingRead.Miss;
                if (npc.Current == PedestrianBody.State.Shove)
                {
                    if (!missed) throw new InvalidOperationException("Counter before miss");
                    replied = true;
                    close = Mathf.Min(close, Distance());
                }
                if (contacts.Count > 0 && npc.Current == PedestrianBody.State.Watch)
                {
                    var radial = Vector3.ProjectOnPlane(npc.transform.position - player.transform.position, Vector3.up);
                    if (exitDir == Vector3.zero) exitDir = radial.normalized;
                    retreat = Mathf.Max(retreat, radial.magnitude);
                    orbit = Mathf.Max(orbit, Vector3.Angle(exitDir, radial));
                }
                yield return null;
            }
            Log($"circle exchange dodge={dodged} miss={missed} reply={replied} contact={landed} range={initial:F2}->{far:F2}->{close:F2}");
            if (!dodged || !missed || !replied || !landed || far < initial + 0.35f || close > 1.55f)
                throw new InvalidOperationException("Failed retreat or step-in");
            Log($"combo={string.Join(",", contacts)} exit range={retreat:F2} orbit={orbit:F1}");
            if (contacts.Count < 1 || contacts.Count > 3 || retreat < close + 0.35f || orbit < 10f)
                throw new InvalidOperationException("Combo or disengagement failed");

            _in.GrabOverride = false;
            yaw.SetValue(camera, 0f);
            for (int count = 1; count <= 3; count++)
            {
                contacts.Clear();
                player.Controller.Teleport(spot, Quaternion.identity);
                npc.transform.SetPositionAndRotation(spot + Vector3.forward * 1.1f, Quaternion.LookRotation(Vector3.back));
                var plan = new PedestrianBody.PunchPlan
                {
                    Fake = GuardDirection.Left, First = GuardDirection.Right,
                    Second = count >= 2 ? GuardDirection.High : GuardDirection.None,
                    Third = count == 3 ? GuardDirection.Low : GuardDirection.None
                };
                npc.StartCounter(player.OwnerClientId, spot, plan, 0f);
                double end = Now + 5;
                yield return 0.27f;
                if (!npc.Feinting || npc.FeintSide == npc.CounterSide) throw new InvalidOperationException("Missing fake");
                if (count == 1) Shot(camera, "Logs/npc_feint.png");
                yield return WaitForPhase(0.35f);
                if (contacts.Count != 0) throw new InvalidOperationException("Fake landed");
                if (count == 1) Shot(camera, "Logs/npc_real.png");
                while (npc.Current == PedestrianBody.State.Shove && Now < end) yield return null;
                Log($"fake={plan.Fake} expected={count} hits={string.Join(",", contacts)}");
                if (contacts.Count != count || contacts[0] != plan.First ||
                    (count >= 2 && contacts[1] != plan.Second) || (count == 3 && contacts[2] != plan.Third))
                    throw new InvalidOperationException("Unexpected punch sequence");
                yield return 0.65f;
            }
            // Stagger the attacker between the first and second contacts.
            contacts.Clear();
            npc.transform.SetPositionAndRotation(spot + Vector3.forward * 1.1f, Quaternion.LookRotation(Vector3.back));
            player.Controller.Teleport(spot, Quaternion.identity);
            npc.StartCounter(player.OwnerClientId, spot, new PedestrianBody.PunchPlan { First = GuardDirection.Left, Second = GuardDirection.Low }, 0f);
            yield return 0.78f;
            PedestrianNet.ReportHit(npc.Id, Vector3.forward * 4f, PedHitKind.Punch, GuardDirection.Right);
            if (!npc.Hurt) throw new InvalidOperationException("Could not interrupt combo");
            yield return 0.9f;
            Log($"interrupted combo contacts={contacts.Count}");
            if (contacts.Count != 1) throw new InvalidOperationException("Interrupted combo kept hitting");
            _in.GrabOverride = null;
        }
        finally { PedestrianBody.Shoved -= OnContact; }
    }

    static IEnumerator TestWhipPunch(PlayerCombat combat, ThirdPersonCamera cam)
    {
        var yaw = typeof(ThirdPersonCamera).GetField("_targetYaw", BindingFlags.NonPublic | BindingFlags.Instance);
        var pitch = typeof(ThirdPersonCamera).GetField("_targetPitch", BindingFlags.NonPublic | BindingFlags.Instance);
        float home = (float)yaw.GetValue(cam);
        float oldPitch = (float)pitch.GetValue(cam);
        _in.PunchOverride = _in.GrabOverride = _in.CoverOverride = false;
        pitch.SetValue(cam, 0f);
        yield return 0.4f;
        _in.GrabOverride = true;
        yield return 0.15f;
        if (combat.FistActive) throw new InvalidOperationException("Empty grab raised fists");
        _in.GrabOverride = false;
        _in.PunchOverride = true;
        yield return 0.85f;
        var network = combat.GetComponent<NetworkPlayer>();
        if (network.BothFistsUp || network.FistRightHand || !combat.FistsUp || combat.FistRight || combat.BothUp || combat.IsAttacking || combat.Guarding)
            throw new InvalidOperationException("Left grip incorrect");
        Shot(cam, "Logs/fp_hold.png");
        _in.RightPunchOverride = true;
        yield return 0.3f;
        if (!network.BothFistsUp || !combat.OpenStance || combat.Guarding || combat.Swinging)
            throw new InvalidOperationException("Second grip blocked or fired");
        Shot(cam, "Logs/fp_both.png");
        _in.PunchOverride = false;
        yield return 0.35f;
        if (network.BothFistsUp || !network.FistRightHand || !combat.FistsUp || !combat.FistRight || combat.BothUp || combat.Guarding || combat.IsAttacking)
            throw new InvalidOperationException("Right grip incorrect");
        Shot(cam, "Logs/fp_right.png");
        var missed = new List<string>();
        _in.LookDegreesOverride = Vector2.zero;
        Quaternion steady = cam.transform.rotation;
        float startX = cam.transform.InverseTransformPoint(combat.FistWorld).x;
        double dragStart = Now;
        float dragged = 0f;
        while (dragged < 18f)
        {
            float amount = Mathf.Min(18f, (float)(Now - dragStart) * 35f);
            _in.LookDegreesOverride = Vector2.right * (amount - dragged);
            dragged = amount;
            yield return null;
        }
        yield return 0.38f;
        float heldX = cam.transform.InverseTransformPoint(combat.FistWorld).x;
        Log($"hand placement: {startX:F2} to {heldX:F2}, camera {Quaternion.Angle(steady, cam.transform.rotation):F2}");
        if (heldX - startX < 0.10f || Quaternion.Angle(steady, cam.transform.rotation) > 1f ||
            combat.Swinging || combat.RecoveryRemaining(true) > 0f)
            missed.Add("slow hand placement");
        Shot(cam, "Logs/fp_drawn.png");
        _in.LookDegreesOverride = Vector2.right * 24f;
        yield return 0.4f;
        float overflow = Quaternion.Angle(steady, cam.transform.rotation);
        Log($"edge turn: {overflow:F2}");
        if (overflow < 8f || overflow > 12f) missed.Add("edge turn");
        _in.RightPunchOverride = false;
        yield return 0.15f;
        _in.RightPunchOverride = true;
        // A short, fast drag from a drawn fist must stop short. Reversing it
        // should return to the draw, without a release or a strike animation.
        yield return 0.35f;
        _in.LookDegreesOverride = Vector2.right * 20f;
        float drawDepth = 0f;
        double drawEnd = Now + 0.40;
        while (Now < drawEnd)
        {
            drawDepth = Mathf.Max(drawDepth, cam.transform.InverseTransformPoint(combat.FistWorld).z);
            yield return null;
        }
        Vector3 draw = cam.transform.InverseTransformPoint(combat.FistWorld);
        if (combat.Swinging || combat.RecoveryRemaining(true) > 0f || draw.z > 0.37f || drawDepth > 0.47f)
            missed.Add("draw consumed a punch or did not retract");
        _in.LookDegreesOverride = Vector2.left * 12f;
        float minX = draw.x;
        double pauseEnd = Now + 0.48;
        while (Now < pauseEnd)
        {
            minX = Mathf.Min(minX, cam.transform.InverseTransformPoint(combat.FistWorld).x);
            yield return null;
        }
        Vector3 paused = cam.transform.InverseTransformPoint(combat.FistWorld);
        _in.LookDegreesOverride = Vector2.right * 12f;
        yield return 0.40f;
        Vector3 reversed = cam.transform.InverseTransformPoint(combat.FistWorld);
        Log($"manual: draw {draw}, peak depth {drawDepth:F2}, pause {paused}, min x {minX:F2}, reverse {reversed}");
        if (minX < 0.16f || draw.x - paused.x < 0.06f || Vector3.Distance(draw, reversed) > 0.05f)
            missed.Add("hand continued through a stopped drag");
        Vector2 offset = Vector2.right * 20f;
        // Wind up slowly and physically trace each full sweep across many frames.
        foreach (var sample in new[] {
            ("right-out", Vector2.right), ("left", Vector2.left),
            ("left-out", Vector2.left), ("right", Vector2.right), ("up", Vector2.up), ("down", Vector2.down),
            ("diagonal", new Vector2(1, 1).normalized) })
        {
            if (sample.Item1 == "left-out") { offset = Vector2.zero; _in.PunchOverride = true; _in.RightPunchOverride = false; }
            if (sample.Item1 == "up") _in.RightPunchOverride = true;
            yaw.SetValue(cam, home);
            pitch.SetValue(cam, 0f);
            yield return 0.15f;
            var dir = sample.Item2;
            Vector2 wind = -dir * 23f;
            double stepTime = Now;
            while (Vector2.Distance(offset, wind) > 0.001f)
            {
                Vector2 step = Vector2.MoveTowards(offset, wind, (float)(Now - stepTime) * 42f);
                stepTime = Now;
                _in.LookDegreesOverride = step - offset;
                offset = step;
                yield return null;
            }
            yield return 0.4f;
            Quaternion start = cam.transform.rotation;
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "WhipTarget";
            box.transform.position = cam.transform.position + cam.transform.forward * 1.03f - Vector3.up * 0.08f;
            box.transform.localScale = new Vector3(0.34f, 0.34f, 0.18f);
            var rb = box.AddComponent<Rigidbody>();
            rb.mass = 4f;
            rb.useGravity = false;
            yield return 0.1f;
            if (rb.linearVelocity.sqrMagnitude > 0.001f || combat.Swinging)
                throw new InvalidOperationException("Hit without a whip");
            float rest = cam.transform.InverseTransformPoint(combat.FistWorld).z;
            double until = Now + 0.42;
            double sweepStart = Now;
            float approach = 0f, follow = 0f;
            bool setup = false, finish = false;
            bool captured = false;
            float maxDepth = 0f;
            float maxReach = 0f;
            float hitAt = -1f;
            while (Now < until)
            {
                Vector2 step = Vector2.Lerp(wind, -wind, (float)(Now - sweepStart) / 0.18f);
                _in.LookDegreesOverride = step - offset;
                offset = step;
                Vector3 point = cam.transform.InverseTransformPoint(combat.FistWorld);
                float projected = Vector2.Dot(dir, new Vector2(point.x, point.y));
                approach = Mathf.Min(approach, projected);
                follow = Mathf.Max(follow, projected);
                bool show = sample.Item1 == "left" || sample.Item1 == "down";
                // A picture stalls the editor for a while that depends on the body being drawn. Take that time out of
                // the sweep, or a heavier model lands its punch late and seems to have no follow-through.
                double before = Now;
                if (show && !setup && Now >= until - 0.38)
                {
                    Shot(cam, $"Logs/arc_{sample.Item1}_start.png");
                    setup = true;
                }
                if (show && !finish && Now >= until - 0.11)
                {
                    Shot(cam, $"Logs/arc_{sample.Item1}_end.png");
                    finish = true;
                }
                if (!captured && show && Now >= until - 0.23)
                {
                    Shot(cam, sample.Item1 == "left" ? "Logs/fp_whip.png" : "Logs/arc_down_mid.png");
                    captured = true;
                }
                double stall = Now - before;
                until += stall; sweepStart += stall;
                if (hitAt < 0 && rb.linearVelocity.sqrMagnitude > 0.001f) hitAt = (float)(Now - sweepStart);
                maxDepth = Mathf.Max(maxDepth, cam.transform.InverseTransformPoint(combat.FistWorld).z);
                maxReach = Mathf.Max(maxReach, Vector3.Distance(cam.transform.position, combat.FistWorld));
                yield return null;
            }
            float angle = Quaternion.Angle(start, cam.transform.rotation);
            if (angle > 1f) missed.Add(sample.Item1 + " camera rotation " + angle);
            yield return 0.30f;
            Vector3 kick = Quaternion.Inverse(start) * rb.linearVelocity;
            float settled = cam.transform.InverseTransformPoint(combat.FistWorld).z;
            Log($"whip: {sample.Item1}, kick {kick}, arc {approach:F2} to {follow:F2}, reach {maxReach:F2}, depth {rest:F2} -> {maxDepth:F2} -> {settled:F2}, contact at {hitAt:F2} s");
            if ((sample.Item1 == "left" || sample.Item1 == "right" || sample.Item1 == "down") &&
                (approach > -0.14f || follow < 0.13f || follow - approach < 0.48f))
                missed.Add(sample.Item1 + " insufficient arc");
            if (rest > 0.48f || maxDepth < rest + 0.12f || settled > 0.48f)
                missed.Add(sample.Item1 + " extension or return");
            if (!combat.FistsUp || combat.Guarding || Vector2.Dot(new Vector2(kick.x, kick.y), dir) <= 0f)
                missed.Add(sample.Item1);
            UnityEngine.Object.Destroy(box);
        }
        // A direct downward drag must never lift the arm on its own.
        _in.PunchOverride = _in.RightPunchOverride = false;
        yield return 0.2f;
        _in.RightPunchOverride = true;
        yield return 0.42f;
        float highest = -1f, lowest = 1f, inputSoFar = 0f;
        double startCut = Now;
        while (Now - startCut < 0.44)
        {
            float total = Mathf.Min(24f, (float)(Now - startCut) * 220f);
            _in.LookDegreesOverride = Vector2.down * (total - inputSoFar);
            inputSoFar = total;
            float height = cam.transform.InverseTransformPoint(combat.FistWorld).y;
            highest = Mathf.Max(highest, height);
            lowest = Mathf.Min(lowest, height);
            yield return null;
        }
        Log($"continuous downward drag: high {highest:F2}, low {lowest:F2}");
        if (highest > 0f || lowest > -0.35f) missed.Add("uncommanded wind-up");
        // The forearm must meet the wall even when the motor aims beyond it.
        _in.PunchOverride = _in.RightPunchOverride = false;
        yield return 0.15f;
        _in.RightPunchOverride = true;
        yield return 0.4f;
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "ArmStop";
        wall.transform.SetPositionAndRotation(cam.transform.position + cam.transform.forward * 0.68f, cam.transform.rotation);
        wall.transform.localScale = new Vector3(2f, 2f, 0.1f);
        var behind = GameObject.CreatePrimitive(PrimitiveType.Cube);
        behind.transform.position = cam.transform.position + cam.transform.forward * 0.82f - Vector3.up * 0.1f;
        behind.transform.localScale = Vector3.one * 0.18f;
        var protectedBody = behind.AddComponent<Rigidbody>();
        protectedBody.useGravity = false;
        yield return 0.1f;
        _in.LookDegreesOverride = Vector2.left * 24f;
        float wallDepth = 0f;
        double wallUntil = Now + 0.32;
        while (Now < wallUntil)
        {
            wallDepth = Mathf.Max(wallDepth, cam.transform.InverseTransformPoint(combat.FistWorld).z);
            yield return null;
        }
        Log($"wall: max fist depth {wallDepth:F2}, target speed {protectedBody.linearVelocity.magnitude:F2}");
        if (wallDepth > 0.60f || wallDepth < 0.46f || protectedBody.linearVelocity.magnitude > 0.01f)
            missed.Add("wall resistance");
        UnityEngine.Object.Destroy(wall);
        UnityEngine.Object.Destroy(behind);
        _in.RightPunchOverride = false;
        yield return 0.25f;
        _in.RightPunchOverride = _in.PunchOverride = true;
        yield return 0.4f;
        // Empty swing, reverse immediately with the other fist, then re-grip.
        _in.LookDegreesOverride = Vector2.left * 24f;
        yield return 0.13f;
        if (combat.RecoveryRemaining(true) <= 0f || combat.RecoveryRemaining(false) > 0f)
            missed.Add("right miss did not recover independently");
        _in.LookDegreesOverride = Vector2.right * 24f;
        yield return 0.14f;
        float rightRemaining = combat.RecoveryRemaining(true);
        if (combat.RecoveryRemaining(false) <= 0f || rightRemaining <= 0f)
            missed.Add("left follow-up failed");
        _in.PunchOverride = _in.RightPunchOverride = false;
        yield return 0.04f;
        _in.RightPunchOverride = true;
        yield return 0.03f;
        _in.LookDegreesOverride = Vector2.left * 24f;
        yield return 0.08f;
        if (combat.Swinging || combat.RecoveryRemaining(true) > rightRemaining)
            missed.Add("release bypassed cooldown");
        _in.PunchOverride = true;
        cam.FirstPerson = false;
        yield return 0.7f;
        Shot(cam, "Logs/third_ready.png");
        _in.LookDegreesOverride = Vector2.left * 28f;
        yield return 0.15f;
        Shot(cam, "Logs/third_whip.png");
        cam.FirstPerson = true;
        _in.PunchOverride = _in.RightPunchOverride = false;
        yield return 0.1f;
        if (combat.FistActive || combat.IsAttacking)
            throw new InvalidOperationException("Release fired a punch");
        if (missed.Count > 0) throw new InvalidOperationException("Miss or wrong impulse: " + string.Join(", ", missed));
        Log("whip: independent grips, both held, no guard, repeated hits and release passed");
        yield return 0.5f;
        var pc = combat.GetComponent<PlayerController>();
        foreach (Vector2 move in new[] { Vector2.zero, Vector2.right })
        {
            Vector3 origin = pc.transform.position;
            Vector3 direction = cam.YawRotation * (move == Vector2.zero ? Vector3.back : Vector3.right);
            _in.MoveOverride = move;
            _in.DodgeOverride = true;
            yield return 0.06f;
            _in.DodgeOverride = false;
            _in.MoveOverride = Vector2.zero;
            if (!pc.Dodging) throw new InvalidOperationException("Dodge did not start");
            yield return 0.28f;
            float travel = Vector3.Dot(pc.transform.position - origin, direction);
            Log($"dodge: {move} moved {travel:F2}m");
            _in.DodgeOverride = true;
            yield return 0.06f;
            _in.DodgeOverride = false;
            if (pc.Dodging || travel < 1f || travel > 1.8f)
                throw new InvalidOperationException("Dodge distance or cooldown");
            yield return 0.5f;
        }
        // Isolate one live NPC on the pad for the clinch and host shove.
        PedestrianBody partner = null;
        foreach (var b in PedestrianSystem.Instance.Bodies)
            if (b != null && b.isActiveAndEnabled && !b.Busy && b.Combat == null)
            { partner = b; break; }
        if (partner == null) throw new InvalidOperationException("Missing grapple partner");
        Vector3 oldSpot = partner.transform.position;
        yaw.SetValue(cam, home);
        pitch.SetValue(cam, 0f);
        _in.RightPunchOverride = true;
        yield return 0.45f;
        Vector3 forward = cam.YawRotation * Vector3.forward;
        Vector3 gripSpot = pc.transform.position + forward * 0.86f - Vector3.up;
        void PlacePartner()
        {
            partner.transform.SetPositionAndRotation(gripSpot, Quaternion.LookRotation(-forward));
            partner.Play(PedReaction.Watch, Vector3.zero, pc.transform.position, network.OwnerClientId, 4f, 4f);
        }
        PlacePartner();
        var divider = GameObject.CreatePrimitive(PrimitiveType.Cube);
        divider.transform.SetPositionAndRotation(pc.transform.position + forward * 0.48f, Quaternion.LookRotation(forward));
        divider.transform.localScale = new Vector3(2f, 2f, 0.06f);
        Physics.SyncTransforms();
        _in.GrabOverride = true;
        yield return 0.25f;
        if (network.Grappling) throw new InvalidOperationException("Grab reached through wall");
        UnityEngine.Object.Destroy(divider);
        _in.GrabOverride = false;
        yield return 0.3f;
        PlacePartner();
        _in.GrabOverride = true;
        yield return 0.3f;
        Log($"grapple: held={network.Grappling} range={Vector3.Distance(combat.FistWorld, partner.transform.position + Vector3.up * 1.35f):F2}");
        if (network.GripTarget != partner.transform) throw new InvalidOperationException("Clinch not acquired");
        Shot(cam, "Logs/fp_grapple.png");
        _in.MoveOverride = Vector2.down;
        yield return 0.36f;
        _in.MoveOverride = Vector2.zero;
        yield return 0.2f;
        float pulled = Vector3.Dot(gripSpot - partner.transform.position, forward);
        Log($"grapple: dragged {pulled:F2} m");
        if (!network.Grappling || pulled < 0.10f) throw new InvalidOperationException("Clinch did not pull");
        _in.GrabOverride = false;
        yield return 0.12f;
        if (network.Grappling) throw new InvalidOperationException("Clinch did not release");
        yield return 0.7f;
        gripSpot = pc.transform.position + forward * 0.86f - Vector3.up;
        PlacePartner();
        _in.GrabOverride = true;
        yield return 0.35f;
        if (!network.Grappling) throw new InvalidOperationException("Clinch not reacquired");
        _in.DodgeOverride = true;
        yield return 0.08f;
        _in.DodgeOverride = false;
        if (network.Grappling) throw new InvalidOperationException("Dodge did not break clinch");
        _in.GrabOverride = false;
        yield return 0.85f;
        gripSpot = pc.transform.position + forward * 0.86f - Vector3.up;
        PlacePartner();
        _in.GrabOverride = true;
        yield return 0.35f;
        if (!network.Grappling) throw new InvalidOperationException("Clinch not reacquired after dodge");
        Log("grapple: wall rejected, dodge broke grip, re-grip passed");
        _in.ShoveOverride = true;
        yield return 0.08f;
        _in.ShoveOverride = false;
        _in.GrabOverride = false;
        Log($"grapple: shove released={!network.Grappling}, NPC={partner.Current}");
        if (network.Grappling || !partner.Hurt) throw new InvalidOperationException("Host shove failed");
        _in.RightPunchOverride = false;
        yield return 1.2f;
        partner.transform.position = oldSpot;
        _in.LookDegreesOverride = null;
        _in.RightPunchOverride = null;
        yaw.SetValue(cam, home);
        pitch.SetValue(cam, oldPitch);
        _in.PunchOverride = _in.GrabOverride = _in.CoverOverride = null;
        yield return 0.5f;
    }


    static IEnumerator Script()
    {
        yield return 2f;
        var nm = NetworkManager.Singleton;
        var utp = nm.GetComponent<UnityTransport>();
        if (utp != null) utp.SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
        nm.StartHost();
        double t0 = Now;
        while (NetworkPlayer.Local == null) { if (Now - t0 > 60) { Log("no player"); yield break; } yield return null; }
        yield return 4f;

        var np = NetworkPlayer.Local;
        var pc = np.Controller;
        var drunk = np.GetComponent<DrunkPhysics>();
        _in = np.GetComponent<PlayerInputReader>();
        var cam = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCamera>();
        var anim = np.GetComponentInChildren<Animator>();
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var dca = np.GetComponent<DrunkCharacterAnimator>();
        cam.FirstPerson = true;
        drunk.SetSobriety(1f);
        yield return 1.5f;

        if (SessionState.GetBool(StateKey + ".Counters", false))
        {
            SessionState.SetBool(StateKey + ".Counters", false);
            np.GetComponent<PlayerCombat>().LegacyGuardDrill = true; // Directional counter drills.
            yield return Counters(np, cam);
            yield break;
        }
        var fp = anim.GetComponent<FirstPersonBody>();
        Log(fp != null ? $"FirstPersonBody on {anim.name}, head scale {anim.GetBoneTransform(HumanBodyBones.Head).localScale.x:0.000}" : "NO FirstPersonBody");
        var pitch = typeof(ThirdPersonCamera).GetField("_targetPitch", BindingFlags.NonPublic | BindingFlags.Instance);

        void SetPitch(float p) => pitch.SetValue(cam, p);
        void LogHands(string tag)
        {
            var c = cam.transform;
            Vector3 r = c.InverseTransformPoint(anim.GetBoneTransform(HumanBodyBones.RightHand).position);
            Vector3 l = c.InverseTransformPoint(anim.GetBoneTransform(HumanBodyBones.LeftHand).position);
            Vector3 head = anim.GetBoneTransform(HumanBodyBones.Head).position;
            Log($"{tag}: hands in view space R {r:F2} L {l:F2}; eye {c.position.y - pc.transform.position.y:0.00} m above capsule, head bone {Vector3.Distance(c.position, head):0.00} m from eye");
        }

        SetPitch(0f); yield return 1.2f;
        LogHands("standing"); Shot(cam, "Logs/fp_stand.png");
        SetPitch(55f); yield return 1.2f;
        LogHands("look down"); Shot(cam, "Logs/fp_down.png");
        SetPitch(-40f); yield return 1.2f;
        LogHands("look up"); Shot(cam, "Logs/fp_up.png");
        SetPitch(5f);
        _in.MoveOverride = new Vector2(0f, 1f); yield return 1.6f;
        LogHands("walking"); Shot(cam, "Logs/fp_walk.png");
        _in.MoveOverride = Vector2.zero; yield return 1.2f;

        var combat = np.GetComponent<PlayerCombat>();
        var combatBegin = typeof(PlayerCombat).GetMethod("Begin", BindingFlags.NonPublic | BindingFlags.Instance);
        var jabField = typeof(PlayerCombat).GetField("jab", BindingFlags.NonPublic | BindingFlags.Instance);
        var hayField = typeof(PlayerCombat).GetField("haymaker", BindingFlags.NonPublic | BindingFlags.Instance);
        void Punch(CharacterAction a) => combatBegin.Invoke(combat, new[] { (a == CharacterAction.Haymaker ? hayField : jabField).GetValue(combat) });
        combat.TryGetTiming(CharacterAction.Jab, out float ji, out float jd);
        combat.TryGetTiming(CharacterAction.Haymaker, out float hi, out float hd);
        Log($"timings: jab impact {ji:0.00}/{jd:0.00} s, haymaker {hi:0.00}/{hd:0.00} s; arm reach {fp.ArmReach:0.00} m; raised {fp.Raised:0.00} while idle (want 0)");
        IEnumerator Swing(CharacterAction act, float impact, string name)
        {
            float t = 0f;
            Punch(act);
            foreach (var (frac, tag) in new[] { (0.35f, "windup"), (0.72f, "swing"), (1.0f, "impact"), (1.0f + 0.1f / impact, "follow"), (1.0f + 0.35f / impact, "return") })
            {
                float at = impact * frac + 0.01f;
                yield return at - t; t = at;
                LogHands($"{name} {tag}"); Shot(cam, $"Logs/fp_{name}_{tag}.png");
            }
        }
        yield return Swing(CharacterAction.Jab, ji, "jab");
        yield return 1.2f;
        yield return Swing(CharacterAction.Haymaker, hi, "hay");
        yield return 0.8f;
        LogHands("guard"); Shot(cam, "Logs/fp_guard.png");
        yield return 0.3f;

        // Guard fades in game time, while the editor test uses wall time.
        yield return 3f;
        double lowerDeadline = Now + 2.0;
        while (fp.Raised > 0.001f && Now < lowerDeadline) yield return null;
        int idleOn = 0;
        foreach (var r in np.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name.StartsWith(FirstPersonBody.ArmsPrefix) && r.enabled) idleOn++;
        Log($"idle after the guard: raised {fp.Raised:0.00}, {idleOn} arm copies drawn (want 0)"); Shot(cam, "Logs/fp_idle.png");
        if (idleOn != 0) throw new InvalidOperationException("First-person arms stayed visible at idle");

        // Aim: camera turned 90° right of the body, then a jab: the body should turn to the camera.
        var yawField = typeof(ThirdPersonCamera).GetField("_targetYaw", BindingFlags.NonPublic | BindingFlags.Instance);
        float bodyYaw0 = pc.transform.eulerAngles.y;
        yawField.SetValue(cam, (float)yawField.GetValue(cam) + 90f);
        yield return 0.8f;
        Log($"aim: body {pc.transform.eulerAngles.y:0}, camera {cam.Yaw % 360f:0} before the jab");
        combatBegin.Invoke(combat, new[] { jabField.GetValue(combat) });
        yield return ji + 0.1f;
        float off = Mathf.DeltaAngle(pc.transform.eulerAngles.y, cam.Yaw);
        float aimOff = Vector3.Angle(combat.AimDirection, Quaternion.Euler(0f, cam.Yaw, 0f) * Vector3.forward);
        Log($"aim: at impact body {pc.transform.eulerAngles.y:0} (was {bodyYaw0:0}), camera {cam.Yaw % 360f:0}: body off by {off:0.0}°, punch aim off by {aimOff:0.0}° (want ~0)");
        Shot(cam, "Logs/fp_aim.png");
        yield return 1.2f;

        // The rest on an empty pad high above the city, so nothing nearby gets in the way of the swings.
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.name = "FPTestPad";
        pad.transform.position = new Vector3(0f, 299.5f, 0f);
        pad.transform.localScale = new Vector3(400f, 1f, 400f);
        pc.Teleport(new Vector3(0f, 300.1f, 0f), Quaternion.identity);
        yield return 1.5f;

        combat.LegacyGuardDrill = false;
        yield return TestWhipPunch(combat, cam);
        // Keep historical directional block drills isolated from playable controls.
        combat.LegacyGuardDrill = true;
        // Momentum: a jab standing vs one thrown at a sprint along the aim.
        combatBegin.Invoke(combat, new[] { jabField.GetValue(combat) });
        yield return ji + 0.3f;
        float standing = combat.LastMomentum;
        yield return 0.8f;
        _in.MoveOverride = new Vector2(0f, 1f); _in.SprintOverride = true;
        yield return 2.5f;
        float sprintSpeed = pc.Velocity.magnitude;
        combatBegin.Invoke(combat, new[] { hayField.GetValue(combat) });
        yield return hi + 0.4f;
        Log($"momentum: standing jab ×{standing:0.00}, sprinting haymaker ×{combat.LastMomentum:0.00} (running {sprintSpeed:0.0} m/s when it started)");
        _in.MoveOverride = Vector2.zero; _in.SprintOverride = false;
        yield return 1.5f;

        // Body swing: a haymaker standing still vs one thrown while whipping the camera left (the way the right fist sweeps).
        combatBegin.Invoke(combat, new[] { hayField.GetValue(combat) });
        yield return hi + 0.4f;
        float stillHay = combat.LastMomentum, stillSpeed = combat.LastFistSpeed;
        yield return 1.2f;
        float yaw0 = cam.Yaw;
        combatBegin.Invoke(combat, new[] { hayField.GetValue(combat) });
        double swingEnd = Now + hi + 0.05;
        double last = Now;
        bool shotMid = false;
        while (Now < swingEnd)
        {
            float step = (float)(Now - last); last = Now;
            yawField.SetValue(cam, (float)yawField.GetValue(cam) - 520f * step);
            if (!shotMid && Now > swingEnd - hi * 0.4) { shotMid = true; Shot(cam, "Logs/fp_bodyswing.png"); }
            yield return null;
        }
        float yawEnd = cam.Yaw;
        yield return 0.4f;
        Log($"body swing: camera turned {Mathf.DeltaAngle(yaw0, yawEnd):0}° during the swing");
        Log($"body swing: still haymaker ×{stillHay:0.00}, swung haymaker ×{combat.LastMomentum:0.00} (fist {combat.LastFistSpeed:0.0} m/s vs {stillSpeed:0.0} still)");
        // The wrong way (turning right with the right hand) adds nothing.
        yield return 1.2f;
        combatBegin.Invoke(combat, new[] { hayField.GetValue(combat) });
        swingEnd = Now + hi + 0.05; last = Now;
        while (Now < swingEnd) { float step = (float)(Now - last); last = Now; yawField.SetValue(cam, (float)yawField.GetValue(cam) + 520f * step); yield return null; }
        yield return 0.4f;
        Log($"whipped the other way: ×{combat.LastMomentum:0.00} (fist {combat.LastFistSpeed:0.0} m/s)");
        _in.MoveOverride = Vector2.zero; _in.SprintOverride = false;
        yield return 1.5f;

        // Fists up (hold Grab with nothing to grab): the fist held out like a weapon, swung with the camera.
        {
            _in.GrabOverride = true;
            yield return 0.6f;
            var netp = np;
            Log($"fists up: active {combat.FistsUp}, synced flag {netp.FistUp}, fist in view {cam.transform.InverseTransformPoint(combat.FistWorld):F2}");
            Shot(cam, "Logs/fp_fists.png");
            var failures = new List<string>();
            // Sample while guard is held. The automatic guard after a swing may already have faded.
            int armsOn = 0, armsTris = 0, bodyVisible = 0;
            foreach (var r in np.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!r.enabled || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                if (!r.name.StartsWith(FirstPersonBody.ArmsPrefix)) { bodyVisible++; continue; }
                armsOn++;
                for (int k = 0; k < r.sharedMesh.subMeshCount; k++)
                    armsTris += (int)r.sharedMesh.GetIndexCount(k) / 3;
            }
            Log($"arms-only (guard up): {armsOn} arm copies drawn ({armsTris} triangles), {bodyVisible} body renderers still visible (want 0)");
            if (armsTris == 0 || bodyVisible != 0) failures.Add("First-person arms missing or body visible during guard");
            using (var settings = new SerializedObject(combat))
                Log($"wrist spring={settings.FindProperty("handSpring").floatValue} drag={settings.FindProperty("handDrag").floatValue} acceleration={settings.FindProperty("maxHandAcceleration").floatValue}");
            // Same inward motion from each stance. Short travel is the quick standing variant.
            foreach (var sample in new[]
            {
                (PlayerCombat.HookStyle.Quick, Vector2.zero, false),
                (PlayerCombat.HookStyle.Planted, Vector2.zero, false),
                (PlayerCombat.HookStyle.StepIn, Vector2.up, false),
                (PlayerCombat.HookStyle.Running, Vector2.up, true),
                (PlayerCombat.HookStyle.Retreat, Vector2.down, false),
                (PlayerCombat.HookStyle.Sidestep, Vector2.right, false)
            })
            {
                _in.MoveOverride = sample.Item2;
                _in.SprintOverride = sample.Item3;
                yield return 1.35f;
                bool quick = sample.Item1 == PlayerCombat.HookStyle.Quick;
                float startYaw = (float)yawField.GetValue(cam);
                float distance = quick ? 21f : 48f;
                float furthest = 0f, twist = 0f, posePitch = 0f;
                float speedAtStart = pc.Velocity.magnitude;
                double start = Now, first = -1, lastActive = -1;
                while (Now < start + 0.91)
                {
                    float travel = Mathf.Min(distance, (float)(Now - start) * 800f);
                    yawField.SetValue(cam, startYaw - travel);
                    if (combat.Swinging)
                    {
                        if (first < 0) first = Now;
                        lastActive = Now;
                        furthest = Mathf.Max(furthest, Vector3.Distance(cam.transform.position, combat.FistWorld));
                        twist = Mathf.Max(twist, Mathf.Abs(np.HookPose.y));
                        if (Mathf.Abs(np.HookPose.x) > Mathf.Abs(posePitch)) posePitch = np.HookPose.x;
                    }
                    yield return null;
                }
                Log($"stance {sample.Item1} got {combat.LastHook} speed={speedAtStart:0.0} duration={lastActive-first:0.00} reach={furthest:0.00} twist={twist:0.0} posePitch={posePitch:0.0} guard={combat.Guarding}");
                if (first < 0 || !combat.Guarding || combat.LastHook != sample.Item1 || twist < 5f)
                    failures.Add("Stance check failed: " + sample.Item1);
            }
            _in.MoveOverride = Vector2.zero;
            _in.SprintOverride = false;
            yield return 1.2f;
            // Same start, then either stop or reverse before the mass catches up.
            float carry = 0f;
            foreach (bool reverse in new[] { false, true })
            {
                float initialYaw = (float)yawField.GetValue(cam);
                double started = Now;
                float atStop = 0f, after = 0f;
                float peakLag = 0f, farthest = float.MaxValue, peakTime = 0f;
                while (Now < started + 1.05)
                {
                    float seconds = (float)(Now - started);
                    float turn = Mathf.Min(48f, seconds * 800f);
                    if (reverse) turn -= Mathf.Clamp((seconds - 0.07f) * 800f, 0f, 48f);
                    yawField.SetValue(cam, initialYaw - turn);
                    Vector3 offset = Quaternion.Euler(0f, -initialYaw, 0f) * (combat.FistWorld - cam.transform.position);
                    Vector3 grip = cam.transform.TransformPoint(combat.HeldGuard);
                    peakLag = Mathf.Max(peakLag, Vector3.Distance(combat.FistWorld, grip));
                    if (offset.x < farthest) { farthest = offset.x; peakTime = seconds; }
                    if (seconds <= 0.07f) atStop = offset.x;
                    if (seconds <= 0.23f) after = offset.x;
                    yield return null;
                }
                Log($"inertia reverse={reverse} atStop={atStop:0.00} after={after:0.00} travel={atStop-after:0.00} lag={peakLag:0.00} fullCarry={atStop-farthest:0.00} peakTime={peakTime:0.000}");
                if (!reverse) carry = atStop - after;
                else if (carry < 0.18f || atStop - after > carry - 0.1f)
                    failures.Add("Hand did not carry through or respond to reversal");
            }
            // Measure the rendered wrist, including arm IK and camera projection.
            foreach (bool windRight in new[] { true, false })
            {
                _in.PunchOverride = !windRight;
                _in.GrabOverride = windRight;
                yield return 1.0f;
                float sign = windRight ? 1f : -1f;
                var wrist = anim.GetBoneTransform(windRight ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                var lens = cam.GetComponent<Camera>();
                float initialYaw = (float)yawField.GetValue(cam);
                float outside = 0f, opposite = 1f, rearDepth = 1f;
                bool crossedCentre = false, hitOnDraw = false;
                var guardSide = windRight ? GuardDirection.Right : GuardDirection.Left;
                bool guardedAttack = false, checkedSwing = false;
                if (combat.GuardSide != guardSide) failures.Add("Wrong starting guard " + guardSide);
                double startWide = Now;
                const float whipAt = 3.5f;
                float heldMin = 1f, heldMax = 0f;
                while (Now < startWide + whipAt + 1.2f)
                {
                    float t = (float)(Now - startWide);
                    // Pause in the drawn position and aim slowly before the deliberate whip.
                    float correction = Mathf.Clamp((t - 1.4f) * 22f, 0f, 8f);
                    float angle = Mathf.Min(65f, t * 360f) - correction - Mathf.Clamp((t - whipAt) * 760f, 0f, 140f);
                    yawField.SetValue(cam, initialYaw + sign * angle);
                    Vector3 screen = lens.WorldToViewportPoint(wrist.position);
                    if (t > 0.45f && t < whipAt || combat.Swinging)
                        guardedAttack |= combat.Guarding;
                    if (!checkedSwing && combat.Swinging && t > whipAt)
                    {
                        checkedSwing = true;
                        guardedAttack |= combat.BlockShove(-combat.AimDirection * 2f, guardSide);
                        Log($"during {guardSide} swing: block={combat.LastBlock}");
                    }
                    float x = windRight ? screen.x : 1f - screen.x;
                    if (t > 1.9f && t < whipAt)
                    {
                        heldMin = Mathf.Min(heldMin, screen.z);
                        heldMax = Mathf.Max(heldMax, screen.z);
                    }
                    if (t < whipAt)
                    {
                        hitOnDraw |= combat.Swinging;
                        outside = Mathf.Max(outside, x);
                        rearDepth = Mathf.Min(rearDepth, screen.z);
                    }
                    else if (screen.z > 0.05f && screen.y > 0f && screen.y < 1f)
                    {
                        crossedCentre |= Mathf.Abs(x - 0.5f) < 0.10f;
                        opposite = Mathf.Min(opposite, x);
                    }
                    yield return null;
                }
                Log($"wide right={windRight} wind={outside:F2} depth={rearDepth:F2} held={heldMin:F2}..{heldMax:F2} opposite={opposite:F2} centre={crossedCentre} drawHit={hitOnDraw}");
                if (guardedAttack || !checkedSwing || combat.GuardSide != guardSide)
                    failures.Add($"Guard commitment {guardSide} blocked={guardedAttack} swung={checkedSwing} recovered={combat.GuardSide}");
                if (heldMax > 0.32f || heldMax - heldMin > 0.05f || hitOnDraw || !crossedCentre || outside < 0.90f || opposite > 0.18f || rearDepth > 0.33f)
                    failures.Add("Wrist did not wind up and cross the view cleanly");
            }
            // No yaw input. Raise each wrist over the eye, then whip it down onto a prop.
            foreach (bool useRight in new[] { true, false })
            {
                _in.PunchOverride = !useRight;
                _in.GrabOverride = useRight;
                SetPitch(-76f);
                yield return 1.1f;
                double settleStart = Now;
                while (Now - settleStart < 1.2)
                {
                    SetPitch(Mathf.Min(0f, -76f + (float)(Now - settleStart) * 72f));
                    yield return null;
                }
                yield return 2f;
                Vector3 raised = combat.FistWorld - cam.transform.position;
                float wristY = anim.GetBoneTransform(useRight ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand).position.y - cam.transform.position.y;
                Log($"overhead held right={useRight} level={cam.transform.forward.y:F2} handY={raised.y:F2} wristY={wristY:F2} overhead={combat.Overhead}");
                if (wristY < 0.2f) failures.Add("Rendered hand below overhead pose");
                if (!combat.Overhead || combat.Guarding || Mathf.Abs(cam.transform.forward.y) > 0.08f)
                    failures.Add("Overhead hold lost on slow recenter");
                var target = GameObject.CreatePrimitive(PrimitiveType.Cube);
                target.transform.localScale = Vector3.one * 0.26f;
                target.transform.position = cam.transform.position + cam.YawRotation *
                    new Vector3(useRight ? 0.39f : -0.39f, -0.13f, 0.64f);
                var body = target.AddComponent<Rigidbody>();
                body.useGravity = false;
                body.mass = 4f;
                float lowest = raised.y;
                double started = Now;
                while (Now < started + 0.85)
                {
                    SetPitch(Mathf.Min(52f, (float)(Now - started) * 900f));
                    lowest = Mathf.Min(lowest, (combat.FistWorld - cam.transform.position).y);
                    yield return null;
                }
                Log($"overhand right={useRight} high={raised.y:0.00} low={lowest:0.00} boxY={body.linearVelocity.y:0.00}");
                if (raised.y < 0.28f || lowest > -0.40f || body.linearVelocity.y > -0.05f)
                    failures.Add("Vertical impact failed");
                UnityEngine.Object.Destroy(target);
                SetPitch(5f);
                yield return 1.0f;
            }
            // Slow aim keeps cover. Drawing back opens the guard without striking.
            foreach (bool right in new[] { true, false })
            {
                _in.PunchOverride = !right;
                _in.GrabOverride = right;
                yield return 0.4f;
                foreach (int gesture in new[] { 0, 1, 2 })
                {
                    float duration = gesture == 0 ? 0.5f : 0.065f;
                    float side = right ? 1f : -1f;
                    float initial = (float)yawField.GetValue(cam);
                    float minSide = 1f, maxReach = 0f;
                    bool launched = false;
                    double startTurn = Now;
                    while (Now < startTurn + duration + 0.65)
                    {
                        float phase = Mathf.Clamp01((float)(Now - startTurn) / duration);
                        yawField.SetValue(cam, initial + (gesture == 1 ? 38f : -38f) * side * phase);
                        launched |= combat.Swinging;
                        Vector3 local = cam.transform.InverseTransformPoint(combat.FistWorld);
                        minSide = Mathf.Min(minSide, local.x * side);
                        maxReach = Mathf.Max(maxReach, local.magnitude);
                        yield return null;
                    }
                    Log($"right={right} gesture={gesture} swing={launched} reach={maxReach:0.00} minSide={minSide:0.00} guard={combat.Guarding}");
                    if (launched != (gesture == 2) || combat.FistRight != right || combat.Guarding != (gesture != 1) ||
                        // A modest flick should lag and settle, never force a full cross-body arc.
                        (launched && (minSide < 0f || minSide > combat.HeldGuard.x - 0.025f)))
                        failures.Add("Directional hook or recovery failed");
                }
            }
            _in.PunchOverride = _in.GrabOverride = true;
            yield return 0.4f;
            Shot(cam, "Logs/open.png");
            if (!combat.OpenStance || combat.Guarding || combat.Covers(GuardDirection.High)) failures.Add("Open stance blocked");
            if (!combat.BothUp || !np.BothFistsUp) failures.Add("Both fists not raised");
            // Compare a short inward flick against both fully committed hooks.
            var closeBox = GameObject.CreatePrimitive(PrimitiveType.Cube);
            closeBox.transform.localScale = Vector3.one * 0.4f;
            closeBox.transform.position = cam.transform.position + cam.transform.forward * 0.96f - Vector3.up * 0.22f;
            var closeBody = closeBox.AddComponent<Rigidbody>();
            closeBody.mass = 4f;
            closeBody.useGravity = false;
            float quickYaw = (float)yawField.GetValue(cam);
            double quickStart = Now;
            while (Now < quickStart + 0.6)
            {
                yawField.SetValue(cam, quickYaw - Mathf.Min(21f, (float)(Now - quickStart) * 800f));
                yield return null;
            }
            float quickImpact = closeBody.linearVelocity.magnitude;
            Log($"quick impact box={quickImpact:0.00} m/s");
            if (combat.LastHook != PlayerCombat.HookStyle.Quick || quickImpact < 0.1f)
                failures.Add("Quick hook missed the close target");
            UnityEngine.Object.Destroy(closeBox);
            yield return 0.45f;
            // Keep both buttons held and reverse direction between targets.
            foreach (bool right in new[] { true, false })
            {
                float direction = right ? -1f : 1f;
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.transform.localScale = Vector3.one * 0.4f;
                box.transform.position = cam.transform.position + Quaternion.Euler(0f, cam.Yaw + direction * 110f, 0f)
                    * Vector3.forward * 0.85f + Vector3.down * 0.12f;
                var rb = box.AddComponent<Rigidbody>(); rb.mass = 4f; rb.useGravity = false;
                yield return 0.3f;
                bool shot = false;
                double end = Now + 0.35; double lastT = Now;
                while (Now < end)
                {
                    float step = (float)(Now - lastT); lastT = Now;
                    yawField.SetValue(cam, (float)yawField.GetValue(cam) + direction * 650f * step);
                    if (!shot && Now > end - 0.2)
                    {
                        shot = true;
                        Shot(cam, right ? "Logs/fp_fists_swing.png" : "Logs/fp_left_swing.png");
                    }
                    yield return null;
                }
                yield return 0.3f;
                Log($"hook right={right} box={rb.linearVelocity.magnitude:0.00} m/s fist={combat.LastFistSpeed:0.0} m/s");
                if (combat.FistRight != right || np.FistRightHand != right || rb.linearVelocity.magnitude <= quickImpact)
                    failures.Add("Wrong hand or hook missed the box");
                UnityEngine.Object.Destroy(box);
            }
            foreach (var guard in new[] { GuardDirection.Left, GuardDirection.Right, GuardDirection.High, GuardDirection.Low })
            {
                _in.CoverOverride = guard == GuardDirection.High || guard == GuardDirection.Low;
                _in.PunchOverride = guard == GuardDirection.Left;
                _in.GrabOverride = guard == GuardDirection.Right;
                SetPitch(guard == GuardDirection.Low ? 24f : 0f);
                yield return 0.9f;
                Shot(cam, "Logs/guard_" + guard + ".png");
                Log($"guard wanted={guard} actual={combat.GuardSide}");
                if (guard == GuardDirection.High)
                {
                    _in.MoveOverride = Vector2.up;
                    _in.SprintOverride = true;
                    yield return 1f;
                    var left = anim.GetBoneTransform(HumanBodyBones.LeftHand);
                    var right = anim.GetBoneTransform(HumanBodyBones.RightHand);
                    var view = cam.transform;
                    var l0 = view.InverseTransformPoint(left.position);
                    var r0 = view.InverseTransformPoint(right.position);
                    var ql = Quaternion.Inverse(view.rotation) * left.rotation;
                    var qr = Quaternion.Inverse(view.rotation) * right.rotation;
                    float drift = 0f, twist = 0f;
                    double until = Now + 1.5;
                    while (Now < until)
                    {
                        yield return null;
                        drift = Mathf.Max(drift, Vector3.Distance(l0, view.InverseTransformPoint(left.position)),
                            Vector3.Distance(r0, view.InverseTransformPoint(right.position)));
                        twist = Mathf.Max(twist, Quaternion.Angle(ql, Quaternion.Inverse(view.rotation) * left.rotation),
                            Quaternion.Angle(qr, Quaternion.Inverse(view.rotation) * right.rotation));
                    }
                    Log($"sprint cover: speed {pc.Velocity.magnitude:F1}, wrist drift {drift:F3} m, twist {twist:F1} degrees");
                    Shot(cam, "Logs/guard_sprint.png");
                    // Blocking stops everything from the front, so it costs speed: 60% of a sprint (6 m/s).
                    if (pc.Velocity.magnitude is < 3f or > 4.2f) failures.Add("Blocking should slow a sprint to about 3.6 m/s");
                    if (drift > 0.06f || twist > 12f) failures.Add("Unstable running guard");
                    _in.MoveOverride = Vector2.zero;
                    _in.SprintOverride = false;
                }
                foreach (var incoming in new[] { GuardDirection.Left, GuardDirection.Right, GuardDirection.High, GuardDirection.Low })
                    if (combat.Covers(incoming) != (guard == incoming)) failures.Add("Guard mismatch " + guard);
            }
            SetPitch(5f);
            _in.CoverOverride = null;
            _in.PunchOverride = null;
            _in.GrabOverride = null;
            yield return 0.5f;
            Log($"fists down: active {combat.FistsUp}");
            if (failures.Count > 0) throw new InvalidOperationException(string.Join(", ", failures));
            yield return 0.5f;
        }

        // Blocking: hits from the front while your fists are up (as if someone in front of you punched).
        {
            string R(string what) => $"{what}: {combat.LastBlock}, took {combat.LastTakenImpulse:0.00}, guard {combat.Guard:0.00}, fists up {combat.FistsUp}, fallen {pc.IsFallen}";
            Vector3 Front(float p) => -combat.AimDirection * p;   // pushes you back = came from the front
            combat.TakeHit(Front(4f), false);
            Log(R("block: unguarded jab 4 (want None, 4)"));
            yield return 2f;
            _in.GrabOverride = true;
            yield return 0.08f;
            combat.TakeHit(Front(4f), false, incoming: GuardDirection.Right);
            Log(R("block: fresh guard jab 4 (want Parried, 0)"));
            yield return 0.8f;
            combat.TakeHit(Front(4f), false, incoming: GuardDirection.Right);
            Log(R("block: steady guard jab 4 (want Blocked, 1.2)"));
            yield return 0.1f;
            Shot(cam, "Logs/fp_block.png");
            yield return 1.2f;
            combat.TakeHit(-Front(4f), false);
            Log(R("block: jab 4 from behind (want None, 4)"));
            yield return 2f;
            combat.TakeHit(Front(7f), true);
            Log(R("block: haymaker 7 #1 (want Blocked)"));
            yield return 0.3f;
            combat.TakeHit(Front(7f), true);
            Log(R("block: haymaker 7 #2 (want GuardBroken, full)"));
            yield return 0.5f;
            Log($"block: 0.5 s after the break, fists up {combat.FistsUp} (want False)");
            yield return 1.2f;
            Log($"block: 1.7 s after the break, fists up {combat.FistsUp} (want True), guard {combat.Guard:0.00}");
            _in.GrabOverride = null;
            yield return 2f;
        }

        // A real hit: a loose box in front of you, a plain haymaker sweeps into it.
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.localScale = Vector3.one * 0.4f;
            box.transform.position = cam.transform.position + Quaternion.Euler(0f, cam.Yaw, 0f) * Vector3.forward * 0.8f + Vector3.down * 0.15f;
            var rb = box.AddComponent<Rigidbody>(); rb.mass = 4f; rb.useGravity = false;
            yield return 0.2f;
            Punch(CharacterAction.Haymaker);
            yield return hi + 0.25f;
            Log($"box hit: connected with '{combat.LastHitName}', box moving {rb.linearVelocity.magnitude:0.00} m/s (want > 0), fist {combat.LastFistSpeed:0.0} m/s, ×{combat.LastMomentum:0.00}");
            UnityEngine.Object.Destroy(box);
            yield return 1.0f;
        }

        drunk.SetSobriety(0f); yield return 3f;
        Punch(CharacterAction.Haymaker); yield return hi * 0.8f;
        LogHands("wasted swing"); Shot(cam, "Logs/fp_wasted.png");
        drunk.SetSobriety(1f);

        cam.FirstPerson = false; yield return 1.5f;
        UnityEngine.Object.Destroy(pad);
        Log($"third person: head scale {anim.GetBoneTransform(HumanBodyBones.Head).localScale.x:0.000}");
        Shot(cam, "Logs/fp_third.png");
        cam.FirstPerson = true;

        // Exercise the host decision on a real defender in the generated city.
        PedestrianBody defender = null;
        foreach (var candidate in PedestrianSystem.Instance.Bodies)
        {
            if (!candidate || candidate.Personality != PedPersonality.Grumpy || candidate.Busy || !candidate.IK) continue;
            // Leave a clear lane for the player capsule and the subsequent focus check.
            Vector3 chest = candidate.transform.position + Vector3.up * 1.4f;
            if (Physics.SphereCast(chest, .45f, candidate.transform.forward, out _, 2.25f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            defender = candidate;
            break;
        }
        if (defender == null) throw new InvalidOperationException("No defender spawned");
        var spot = defender.transform.position + defender.transform.forward * 2.25f + Vector3.up * 1.02f;
        pc.Teleport(spot, Quaternion.LookRotation(-defender.transform.forward));
        yawField.SetValue(cam, defender.transform.eulerAngles.y + 180f);
        defender.Play(PedReaction.Watch, Vector3.zero, spot, np.OwnerClientId, 6f, 6f);
        _in.GrabOverride = true;
        // A defender can counter with a shove, during which guarding is disabled.
        // Test the actual guarded window instead of sampling a fixed frame.
        double guardDeadline = Now + 3.0;
        while ((!np.FistUp || defender.GuardSide == GuardDirection.None) && Now < guardDeadline)
            yield return null;
        var covered = defender.GuardSide;
        Log($"defender {defender.Id} side={covered} state={defender.Current}");
        if (covered == GuardDirection.None) throw new InvalidOperationException("NPC did not raise guard");
        // Frame the defender up close so bystanders in the crowd don't hide the guard.
        var originalPosition = cam.transform.position;
        var originalRotation = cam.transform.rotation;
        var rig = defender.GetComponentInChildren<Animator>();
        var face = rig.GetBoneTransform(HumanBodyBones.Head).position;
        var defenderWrist = rig.GetBoneTransform(HumanBodyBones.RightHand).position;
        Log($"defender right wrist from head: {defender.transform.InverseTransformDirection(defenderWrist - face):F2}");
        cam.transform.SetPositionAndRotation(face + defender.transform.forward * 1.05f - Vector3.up * 0.2f,
            Quaternion.LookRotation(-defender.transform.forward));
        Shot(cam, "Logs/fp_defender.png");
        cam.transform.SetPositionAndRotation(originalPosition, originalRotation);
        Vector3 shove = -defender.transform.forward * 5f;   // clear of the 4 that an engaged fighter shrugs off
        PedestrianNet.ReportHit(defender.Id, shove, PedHitKind.Punch, covered);
        if (defender.Current != PedestrianBody.State.Confront) throw new InvalidOperationException("Guarded NPC hit passed through");
        var open = covered == GuardDirection.High ? GuardDirection.Low : GuardDirection.High;
        PedestrianNet.ReportHit(defender.Id, shove, PedHitKind.Punch, open);
        Log($"defender blocked {covered}, open {open} -> {defender.Current}");
        if (defender.Current != PedestrianBody.State.Stagger) throw new InvalidOperationException("Open NPC hit blocked");
        _in.GrabOverride = false;
        combat.LegacyGuardDrill = false;
        _in.RightPunchOverride = true;
        _in.LookDegreesOverride = Vector2.zero;
        yawField.SetValue(cam, Quaternion.LookRotation(defender.transform.position - pc.transform.position).eulerAngles.y);
        typeof(ThirdPersonCamera).GetField("_targetPitch", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(cam, 0f);
        yield return 0.35f;
        _in.FocusOverride = true;
        yield return 0.25f;
        if (cam.FocusedOpponent == null)
        {
            Vector3 eye = pc.transform.position + Vector3.up * .68f, gap = defender.transform.position + Vector3.up * 1.4f - eye;
            string between = "";
            foreach (var h in Physics.RaycastAll(eye, gap.normalized, gap.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!h.transform.IsChildOf(pc.transform) && !h.transform.IsChildOf(defender.transform)) between += " " + h.collider.name;
            throw new InvalidOperationException($"No visible opponent acquired: {defender.Current}, {gap.magnitude:F2} m, facing {Vector3.Dot(cam.transform.forward, gap.normalized):F2}, fists {combat.FistsUp}, fallen {pc.IsFallen}, between:{between}");
        }
        Log($"focus: locked on {cam.FocusedOpponent.name}");
        Shot(cam, "Logs/fp_focus.png");
        _in.RightPunchOverride = false;
        yield return 0.1f;
        if (cam.FocusedOpponent != null) throw new InvalidOperationException("Focus persisted after lowering hands");
        _in.GrabOverride = _in.RightPunchOverride = null;
        _in.LookDegreesOverride = null;
    }

    static void Shot(ThirdPersonCamera tpc, string path)
    {
        var cam = tpc.GetComponent<Camera>();
        var rt = new RenderTexture(1280, 720, 24);
        var old = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        RenderTexture.active = null;
        File.WriteAllBytes(path, tex.EncodeToPNG());
        cam.targetTexture = old;
        UnityEngine.Object.DestroyImmediate(rt);
        UnityEngine.Object.DestroyImmediate(tex);
        Log("  shot " + path);
    }

    static void Finish(string why)
    {
        EditorApplication.update -= Tick;
        _running = false;
        if (_in != null) { _in.MoveOverride = null; _in.SprintOverride = null; }
        Log($"Finished: {why}");
        Debug.Log("FirstPersonPlayTest: " + why + " → " + LogPath);
        SessionState.SetInt(StateKey, 0);
        if (EditorApplication.isPlaying) EditorApplication.delayCall += EditorApplication.ExitPlaymode;
    }
}
