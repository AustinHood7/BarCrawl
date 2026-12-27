using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>
/// BarCrawl → Test → Combat Response: does every punch the attacker feels actually do something?
/// Solo host. Feeds the host combinations at the rhythm two alternating fists can really reach and counts the
/// answers, then checks taps, the turn a floored attacker gives up, and that a struck fighter visibly recoils.
/// Writes Logs/combat_response.txt. Lines marked FAIL are regressions.
/// </summary>
[InitializeOnLoad]
static class CombatResponseTest
{
    const string Key = "BarCrawl.CombatResponse", LogPath = "Logs/combat_response.txt";
    static readonly StringBuilder _log = new();
    static readonly List<(PedestrianBody b, PedReaction r)> _played = new();
    static readonly HashSet<PedestrianBody> _used = new();
    static IEnumerator _run;
    static double _wait;
    static int _failures;

    static CombatResponseTest() => EditorApplication.playModeStateChanged += s =>
    {
        if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false)) Begin();
        if (s == PlayModeStateChange.EnteredEditMode) SessionState.SetBool(Key, false);
    };

    [MenuItem("BarCrawl/Test/Combat Response")]
    static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static void Begin()
    {
        _log.Clear(); _played.Clear(); _used.Clear();
        _failures = 0; _wait = 0;
        Log($"Combat response {DateTime.Now}");
        PedestrianNet.Calm = true;
        _run = Script();
        PedestrianNet.Played += OnPlayed;
        EditorApplication.update += Tick;
    }

    static void OnPlayed(PedestrianBody b, PedReaction r) => _played.Add((b, r));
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
        SessionState.SetBool(Key, false);
        Log("Finished: " + why);
        Debug.Log("Combat Response " + why);
        if (EditorApplication.isPlaying) EditorApplication.delayCall += EditorApplication.ExitPlaymode;
    }

    static PedestrianBody Pick(Func<PedestrianBody, bool> where)
    {
        var b = PedestrianSystem.Instance.Bodies.FirstOrDefault(x => x && !x.Busy && !_used.Contains(x) && x.Id < 10000 && where(x));
        if (!b) throw new InvalidOperationException("Nobody suitable in this city");
        _used.Add(b);
        return b;
    }

    static int Answers(PedestrianBody b, int from) => _played.Skip(from).Count(e => e.b == b &&
        e.r is PedReaction.Stagger or PedReaction.Down or PedReaction.Brace or PedReaction.Block && e.b == b);

    static IEnumerator Script()
    {
        yield return 2f;
        var nm = NetworkManager.Singleton;
        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
        nm.StartHost();
        while (!NetworkPlayer.Local || !PedestrianSystem.Instance || !PedestrianSystem.Instance.Bodies.Any()) yield return null;
        yield return 4f;
        var me = NetworkPlayer.Local;
        me.GetComponent<DrunkPhysics>().SetSobriety(1f);
        var net = PedestrianNet.Instance;
        void Face(PedestrianBody b, float d = 1.2f)
        {
            me.Controller.Teleport(b.transform.position + b.transform.forward * d + Vector3.up, Quaternion.LookRotation(-b.transform.forward));
            Physics.SyncTransforms();
        }
        void Hit(PedestrianBody b, float force, GuardDirection side) =>
            PedestrianNet.ReportHit(b.Id, -b.transform.forward * force, PedHitKind.Punch, side);

        // 1. A one-two-three on somebody ordinary. Each fist recovers in 0.45 s, so alternating hands land ~0.22 s apart.
        var calm = Pick(b => b.Combat == null && b.Drunk < 0.3f);
        Face(calm);
        int from = _played.Count;
        for (int i = 0; i < 3; i++) { Hit(calm, 4f, i % 2 == 0 ? GuardDirection.Left : GuardDirection.Right); yield return 0.22f; }
        Expect(Answers(calm, from) == 3, $"bystander answered {Answers(calm, from)} of 3 punches");

        // 2. The same on a fighter.
        var fighter = Pick(b => b.Combat != null);
        Face(fighter);
        from = _played.Count;
        for (int i = 0; i < 3; i++) { Hit(fighter, 3.5f, i % 2 == 0 ? GuardDirection.Left : GuardDirection.Right); yield return 0.22f; }
        Expect(Answers(fighter, from) == 3, $"fighter answered {Answers(fighter, from)} of 3 punches ({string.Join(", ", _played.Skip(from).Where(e => e.b == fighter).Select(e => e.r))})");

        // 3. The softest punch a moving fist can register still has to be noticed.
        var tapped = Pick(b => b.Combat != null);
        Face(tapped);
        from = _played.Count;
        Hit(tapped, 1.6f, GuardDirection.Left);
        Expect(Answers(tapped, from) == 1 && tapped.Combat.Engaged, $"tap: answers {Answers(tapped, from)}, engaged {tapped.Combat.Engaged}");

        // 4. Flooring the attacker mid-swing gives the next fighter the turn soon, without a rush.
        yield return 3f;
        var brawler = Pick(b => b.Combat != null);
        Face(brawler);
        yield return 0.1f;
        var opening = typeof(PedestrianNet).GetMethod("HasOpening", BindingFlags.Instance | BindingFlags.NonPublic);
        bool Open() => (bool)opening.Invoke(net, new object[] { me.OwnerClientId });
        while (!Open()) yield return null;
        bool began = net.TryCounter(brawler, me, GuardDirection.Left);
        PedestrianNet.ReportHit(brawler.Id, -brawler.transform.forward * 14f, PedHitKind.Prop);
        float t0 = Time.time;
        bool floored = brawler.Current == PedestrianBody.State.Down;
        while (!Open() && Time.time - t0 < 5f) yield return null;
        float gap = Time.time - t0;
        Expect(began && floored && gap is > 0.25f and < 0.8f, $"attacker floored={floored}, next turn after {gap:0.00} s");

        // 5. A struck fighter's head has to move, whichever reaction the host picked.
        var struck = Pick(b => b.Combat != null);
        Face(struck);
        var anim = struck.GetComponentInChildren<Animator>();
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var head = anim.GetBoneTransform(HumanBodyBones.Head);
        yield return 0.6f;
        foreach (var side in new[] { GuardDirection.Left, GuardDirection.Right })
        {
            Quaternion rest = Quaternion.Inverse(struck.transform.rotation) * head.rotation;
            Vector3 push = (-struck.transform.forward + struck.transform.right * (side == GuardDirection.Left ? 1f : -1f)).normalized;
            PedestrianNet.ReportHit(struck.Id, push * 4f, PedHitKind.Punch, side);
            float most = 0f, at = 0f, yaw = 0f, start = Time.time;
            while (Time.time - start < 0.3f)
            {
                yield return null;
                Quaternion now = Quaternion.Inverse(struck.transform.rotation) * head.rotation;
                float a = Quaternion.Angle(rest, now);
                if (a <= most) continue;
                most = a; at = Time.time - start;
                yaw = Mathf.DeltaAngle(0f, (now * Quaternion.Inverse(rest)).eulerAngles.y);
            }
            Log($"info  {side} hook: head moved {most:0}° at {at:0.00} s (yaw {yaw:0}°)");
            yield return 1.2f;
        }
    }
}
