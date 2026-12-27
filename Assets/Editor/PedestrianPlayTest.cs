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
/// Reactive pedestrians (phases 1–2): plays a solo host in the generated city and
///   1. walks the player into a walker (stagger) and sprints into another (knockdown, get-up, back to the loop),
///   2. bumps one person of each personality and logs the follow-up (calm glare, timid flee, grumpy confront + shove,
///      drunk wobble, filmer films; Logs/ped_filmer.png),
///   3. knocks someone down by a group and counts the bystander reactions,
///   4. reports a thrown punch by another group (scatter / watch / film), then a second one at once (rate-limited),
///   5. knocks six people down at once (ragdoll cap, all recover),
///   6. floors the player next to a crowd and counts the heads turning,
///   7. (phase 3, NavMesh) bumps a grumpy person and walks away (do they follow?), knocks down a timid one and
///      tracks the flee (path corners, distance, out of sight?) and the walk home.
/// Logs every state change with timings to Logs/pedestrian_test.txt. BarCrawl → Test → Pedestrian Play Test.
/// Don't click in the Game view while it runs.
/// </summary>
[InitializeOnLoad]
static class PedestrianPlayTest
{
    const string StateKey = "BarCrawl.PedestrianPlayTest.State";
    const string LogPath = "Logs/pedestrian_test.txt";

    static double _tStart, _waitUntil;
    static bool _running;
    static readonly Stack<IEnumerator> _stack = new();
    static NetworkPlayer _np;
    static PlayerController _pc;
    static PlayerInputReader _in;
    static PedestrianSystem _peds;
    static readonly Dictionary<PedestrianBody, PedestrianBody.State> _last = new();
    static readonly HashSet<PedestrianBody> _watch = new();
    static readonly HashSet<PedestrianBody> _used = new();
    static readonly List<(PedestrianBody b, PedReaction r, double t)> _played = new();
    static readonly StringBuilder _log = new();
    static int _shoves;

    static PedestrianPlayTest()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetInt(StateKey, 0) > 0 && !_running) Begin();
            if (s == PlayModeStateChange.EnteredEditMode) SessionState.SetInt(StateKey, 0);
        };
    }

    [MenuItem("BarCrawl/Test/Pedestrian Play Test")]
    static void Run()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("PedestrianPlayTest: stop Play mode first."); return; }
        SessionState.SetInt(StateKey, 1);
        EditorApplication.EnterPlaymode();
    }

    [MenuItem("BarCrawl/Test/NPC Weapon Play Test")]
    static void RunWeapons()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        SessionState.SetInt(StateKey, 2);
        EditorApplication.EnterPlaymode();
    }

    static void Begin()
    {
        _running = true; _shoves = 0;
        PedestrianNet.Calm = true;   // these measure one opponent at a time; Brawl covers the rest
        _log.Clear(); _last.Clear(); _watch.Clear(); _used.Clear(); _played.Clear(); _stack.Clear();
        _log.AppendLine($"Pedestrian play test {DateTime.Now}");
        _tStart = EditorApplication.timeSinceStartup;
        _waitUntil = 0;
        _stack.Push(Script());
        PedestrianNet.Played += OnPlayed;
        PedestrianBody.Shoved += OnShoved;
        EditorApplication.update += Tick;
    }

    static double Now => EditorApplication.timeSinceStartup;
    static double Total => Now - _tStart;
    static void Log(string s) { _log.AppendLine($"[{Total,6:0.0}s] {s}"); File.WriteAllText(LogPath, _log.ToString()); }
    static void OnPlayed(PedestrianBody b, PedReaction r) => _played.Add((b, r, Now));
    static void OnShoved(PedestrianBody b) { _shoves++; Log($"    #{b.Id} shoved the player (lean now {_np.GetComponent<DrunkPhysics>().LeanAmount:0.00})"); }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) { Finish("left Play mode early"); return; }
        try
        {
            WatchStates();
            if (Now < _waitUntil) return;
            // Nested steps: an IEnumerator yielded runs to its end first; a float waits that many seconds.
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

    static void WatchStates()
    {
        foreach (var b in _watch)
        {
            if (b == null) continue;
            if (_last.TryGetValue(b, out var prev) && prev == b.Current) continue;
            _last[b] = b.Current;
            Log($"    #{b.Id} {b.name} ({b.Personality}): {b.Current}");
        }
    }

    // ─────────────────────────── the script ───────────────────────────

    static IEnumerator Script()
    {
        // Solo host, wait for the crowd.
        yield return 2f;
        var nm = NetworkManager.Singleton;
        var utp = nm.GetComponent<UnityTransport>();
        if (utp != null) utp.SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
        nm.StartHost();
        double t0 = Now;
        while (NetworkPlayer.Local == null || PedestrianSystem.Instance == null || !PedestrianSystem.Instance.Bodies.Any())
        {
            if (Now - t0 > 60) { Log("no player / pedestrians"); yield break; }
            yield return null;
        }
        yield return 4f;
        _np = NetworkPlayer.Local; _pc = _np.Controller; _in = _np.GetComponent<PlayerInputReader>();
        _peds = PedestrianSystem.Instance;
        _np.GetComponent<DrunkPhysics>().SetSobriety(0.6f);

        t0 = Now;
        while (!CityNavMesh.Ready && Now - t0 < 30) yield return null;
        var navm = CityNavMesh.Instance;
        Log(CityNavMesh.Ready ? $"NavMesh: baked in {navm.LastBakeSeconds:0.00} s in the background ({navm.LastSourceCount} colliders, collected in {navm.LastCollectSeconds * 1000f:0} ms on the main thread)"
                              : "NavMesh: NOT READY after 30 s");
        var all = _peds.Bodies.Where(b => b != null).ToList();
        Log($"Pedestrians: {all.Count} (walkers {all.Count(b => b.Id < 10000)}); SkinnedMeshRenderers: {UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length}");
        Log("Personalities: " + string.Join(", ", Enum.GetValues(typeof(PedPersonality)).Cast<PedPersonality>().Select(p => $"{p} {all.Count(b => b.Personality == p)}")));

        if (SessionState.GetInt(StateKey, 0) == 2)
        {
            yield return WeaponFight();
            yield return GuardFight();
            yield break;
        }

        // 1. Bumps (phase 1).
        yield return Approach("1a. walk into a walker", sprint: false);
        yield return Approach("1b. sprint into a walker", sprint: true);

        // 2. One of each personality, bumped (stagger strength) by the player standing behind them.
        foreach (PedPersonality p in Enum.GetValues(typeof(PedPersonality)))
            yield return BumpPersonality(p);

        // 3. A knockdown by a group: bystanders.
        yield return Bystanders();

        // 4. A punch thrown by another group.
        yield return PunchCommotion();

        // 5. Mass knockdown.
        yield return MassKnockdown();

        // 6. Gawking at a fallen player.
        yield return Gawk();

        // 7. Off the loop (NavMesh).
        yield return GrumpyFollows();
        yield return TimidFlees();

        // Everyone back to normal?
        t0 = Now;
        while (_peds.Bodies.Any(b => b != null && b.Busy) && Now - t0 < 25) yield return 0.5f;
        var stuck = _peds.Bodies.Where(b => b != null && b.Busy).ToList();
        Log(stuck.Count == 0 ? $"Everyone back to normal {Now - t0:0.0} s after the last step"
                             : "STILL BUSY after 25 s: " + string.Join(", ", stuck.Select(b => $"#{b.Id} {b.Current}")));
    }

    /// <summary>Put the player behind <paramref name="b"/> and let the camera and distance culling catch up.</summary>
    static IEnumerator GoTo(PedestrianBody b, float behind)
    {
        Vector3 back = -b.transform.forward;
        Vector3 at = b.transform.position + back * behind + Vector3.up * 0.2f;
        _pc.Teleport(at, Quaternion.LookRotation(-back));
        yield return 1.0f;
    }

    static PedestrianBody Pick(Func<PedestrianBody, bool> where)
    {
        var c = _peds.Bodies.Where(b => b != null && !b.Busy && !_used.Contains(b) && !b.name.StartsWith("Patron") && where(b))
                            .OrderBy(_ => UnityEngine.Random.value).FirstOrDefault();
        if (c != null) { _used.Add(c); _watch.Add(c); }
        return c;
    }

    static IEnumerator Approach(string label, bool sprint)
    {
        // A walker with a clear run-up behind them (no building corner, lamp or car in between).
        float back = sprint ? 12f : 4f;
        PedestrianBody target = null;
        Vector3 start = default;
        foreach (var c in _peds.Bodies.Where(b => b != null && !b.Busy && b.Id < 10000 && !_used.Contains(b)).OrderBy(_ => UnityEngine.Random.value))
        {
            Vector3 bdir = -c.transform.forward;
            Vector3 p = c.transform.position + bdir * back + Vector3.up * 0.2f;
            if (Physics.CheckCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 1.5f, 0.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            if (Physics.SphereCast(p + Vector3.up * 0.9f, 0.4f, -bdir, out var hit, back - 1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && PedestrianBody.From(hit.collider) == null) continue;
            if (!Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, 1.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            target = c; start = p; break;
        }
        if (target == null) { Log($"{label}: no walker with a clear run-up"); yield break; }
        _used.Add(target); _watch.Add(target);
        Log($"{label}: #{target.Id} ({target.Personality})");
        _pc.Teleport(start, Quaternion.LookRotation(target.transform.forward));
        _in.MoveOverride = Vector2.zero; _in.SprintOverride = false;
        yield return 1.0f;
        double t0 = Now;
        float minDist = 999f;
        var cam = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();
        while (!target.Busy && Now - t0 < 12)
        {
            Vector3 to = target.transform.position - _np.transform.position; to.y = 0f;
            minDist = Mathf.Min(minDist, to.magnitude);
            Vector3 local = Quaternion.Inverse(cam != null ? cam.YawRotation : Quaternion.identity) * to.normalized;
            _in.MoveOverride = new Vector2(local.x, local.z);
            _in.SprintOverride = sprint;
            yield return null;
        }
        _in.MoveOverride = Vector2.zero; _in.SprintOverride = false;
        if (!target.Busy) { Log($"  NO REACTION (closest {minDist:0.0} m)"); yield break; }
        Log($"  hit → {target.Current}");
        yield return WaitDone(target, 20f);
    }

    static IEnumerator WaitDone(PedestrianBody b, float max)
    {
        double t0 = Now;
        while (b != null && b.Busy && Now - t0 < max) yield return null;
        Log(b == null || !b.Busy ? $"  back to normal after {Now - t0:0.0} s" : $"  STILL {b.Current} after {max} s");
    }

    static IEnumerator BumpPersonality(PedPersonality p)
    {
        var b = Pick(x => x.Personality == p);
        if (b == null) { Log($"2. {p}: nobody with that personality"); yield break; }
        Log($"2. bump a {p}: #{b.Id} {b.name}");
        yield return GoTo(b, 3f);
        _pc.Teleport(b.transform.position - b.transform.forward * 1.1f + Vector3.up * 0.1f, b.transform.rotation);
        yield return null;
        var seen = new List<PedestrianBody.State>();
        float maxLean = 0f;
        bool filmed = false, shot = false;
        int shoves = _shoves;
        PedestrianNet.ReportHit(b.Id, b.transform.forward * 4f, PedHitKind.Body);
        double t0 = Now;
        while (Now - t0 < 0.2 || (b.Busy && Now - t0 < 20))
        {
            if (seen.Count == 0 || seen[^1] != b.Current) seen.Add(b.Current);
            if (_shoves > shoves) maxLean = Mathf.Max(maxLean, _np.GetComponent<DrunkPhysics>().LeanAmount);
            var phone = b.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Phone");
            if (phone != null && phone.gameObject.activeInHierarchy)
            {
                filmed = true;
                if (!shot && Now - t0 > 1.5) { shot = true; Shot(b, "Logs/ped_filmer.png"); }
            }
            yield return null;
        }
        string extra = p == PedPersonality.Grumpy ? $", shoves landed {_shoves - shoves} (peak lean after {maxLean:0.00}, player fallen {_pc.IsFallen})" : p == PedPersonality.Filmer ? $", phone out {filmed}" : "";
        Log($"  {p}: {string.Join(" → ", seen)} in {Now - t0:0.0} s{extra}");
        _np.GetComponent<DrunkPhysics>().ResetBalance();
    }

    static IEnumerator Bystanders()
    {
        var b = Pick(x => x.name.StartsWith("Hangout") && x.Combat == null);
        if (b == null) { Log("3. no hangout found"); yield break; }
        Log($"3. knock down #{b.Id} {b.name} by its group");
        yield return GoTo(b, 1.4f);
        int from = _played.Count;
        PedestrianNet.ReportHit(b.Id, b.transform.forward * 8f, PedHitKind.Prop);
        yield return 0.5f;
        var reacts = _played.Skip(from).Where(x => x.b != b).ToList();
        foreach (var x in reacts) _watch.Add(x.b);
        Log($"  bystanders: {reacts.Count} ({string.Join(", ", reacts.GroupBy(x => x.r).Select(g => $"{g.Key} {g.Count()}"))})");
        yield return WaitDone(b, 20f);
    }

    static IEnumerator PunchCommotion()
    {
        var b = Pick(x => x.name.StartsWith("Hangout")
                          && _peds.Bodies.Count(o => o != null && o.name.StartsWith("Hangout") && (o.transform.position - x.transform.position).sqrMagnitude < 9f) >= 3
                          && !_watch.Any(w => w != null && w != x && (w.transform.position - x.transform.position).sqrMagnitude < 400f));
        if (b == null) b = Pick(x => x.name.StartsWith("Hangout"));
        if (b == null) { Log("4. no group for the punch"); yield break; }
        Log($"4. punch thrown next to the group of #{b.Id} {b.name}");
        yield return GoTo(b, 2.5f);
        int from = _played.Count;
        PedestrianNet.ReportCommotion(_np.transform.position);
        yield return 0.3f;
        var reacts = _played.Skip(from).ToList();
        foreach (var x in reacts) _watch.Add(x.b);
        Log($"  reactions: {reacts.Count} ({string.Join(", ", reacts.GroupBy(x => x.r).Select(g => $"{g.Key} {g.Count()}"))})");
        from = _played.Count;
        PedestrianNet.ReportCommotion(_np.transform.position);
        yield return 0.3f;
        Log($"  a second punch right away: {_played.Count - from} reactions (rate-limited: expect 0)");
        double t0 = Now;
        while (reacts.Any(x => x.b != null && x.b.Busy) && Now - t0 < 20) yield return null;
        Log($"  everyone settled after {Now - t0:0.0} s");
    }

    static IEnumerator MassKnockdown()
    {
        var mass = _peds.Bodies.Where(b => b != null && !b.Busy && !_used.Contains(b) && b.Id < 10000)
                               .OrderBy(b => (b.transform.position - _np.transform.position).sqrMagnitude).Take(6).ToList();
        Log($"5. knock down {mass.Count} walkers at once (prop hits)");
        foreach (var b in mass) { _used.Add(b); PedestrianNet.ReportHit(b.Id, b.transform.forward * 12f, PedHitKind.Prop); }
        yield return 1.0f;
        Log($"  ragdolls active: {mass.Count(b => b.GetComponentInChildren<CharacterRagdoll>() is CharacterRagdoll r && r.Active)} of {mass.Count}");
        double t0 = Now;
        while (mass.Any(b => b != null && b.Busy) && Now - t0 < 30) yield return 0.25f;
        Log(mass.All(b => b == null || !b.Busy) ? $"  everyone recovered after {Now - t0 + 1:0.0} s"
                                                : "  NOT recovered: " + string.Join(", ", mass.Where(b => b.Busy).Select(b => $"#{b.Id} {b.Current}")));
    }

    static IEnumerator Gawk()
    {
        var b = Pick(x => x.name.StartsWith("Hangout")
                          && _peds.Bodies.Count(o => o != null && o != x && !o.Busy && (o.transform.position - x.transform.position).sqrMagnitude < 9f) >= 2);
        if (b == null) { Log("6. no group to gawk"); yield break; }
        yield return GoTo(b, 2.5f);
        var near = _peds.Bodies.Where(o => o != null && !o.Busy && (o.transform.position - _np.transform.position).sqrMagnitude < 36f).ToList();
        _np.GetComponent<DrunkPhysics>().ForceFall(_np.transform.forward);
        yield return 1.2f;
        int looking = near.Count(o => o.IK != null && o.IK.LookWeight > 0.3f);
        Log($"6. player falls next to #{b.Id}'s group: {looking} of {near.Count} people within 6 m turned to look");
        yield return 4f;
    }

    static IEnumerator GuardFight()
    {
        var npc = Pick(x => x.Combat != null && x.IK != null && x.Id < 10000);
        if (!npc) throw new InvalidOperationException("No second fighter");
        // Isolate the guard from the weapon search and the previous crew's attack reservation.
        yield return 3f;
        var forward = npc.transform.forward;
        _pc.Teleport(npc.transform.position + forward * 1.2f + Vector3.up, Quaternion.LookRotation(-forward));
        Physics.SyncTransforms();
        PedestrianNet.ReportHit(npc.Id, -forward * 5f, PedHitKind.Punch, GuardDirection.High);
        double deadline = Now + 1.1;
        while (npc.GuardSide != GuardDirection.High && Now < deadline) yield return null;
        if (npc.GuardSide != GuardDirection.High)
            throw new InvalidOperationException($"No high cover after high hit, state={npc.Current}");
        PedestrianNet.ReportHit(npc.Id, -forward * 5f, PedHitKind.Punch, GuardDirection.High);
        if (!_played.Any(e => e.b == npc && e.r == PedReaction.Block) || npc.Current != PedestrianBody.State.Shove)
            throw new InvalidOperationException($"No counter after block, state={npc.Current}");
        Log("Covered the previous hit and countered the repeated high punch");
        // Fix the plan so all three contact frames run against a stationary, unbuffed player.
        var balance = _np.GetComponent<DrunkPhysics>();
        balance.ResetBalance();
        balance.SetSobriety(1);
        int start = _shoves;
        npc.StartCounter(_np.OwnerClientId, _pc.transform.position, new PedestrianBody.PunchPlan {
            First=GuardDirection.Left, Second=GuardDirection.Right, Third=GuardDirection.High }, 0f);
        deadline = Now + 4;
        while (!_pc.IsFallen && Now < deadline) yield return null;
        if (!_pc.IsFallen || _shoves-start != 3)
            throw new InvalidOperationException($"Combo hits={_shoves-start} fallen={_pc.IsFallen} state={npc.Current}");
        Log("Three clean strikes knocked down the stationary player");
    }

    static IEnumerator WeaponFight()
    {
        var npc = Pick(x => x.Combat != null && x.IK != null && x.Id < 10000);
        var pipe = GrabbableProp.All.FirstOrDefault(x => x.Kind == PropKind.Pipe && !x.IsHeld);
        if (npc == null || pipe == null) throw new InvalidOperationException("Missing fighter or pipe");
        yield return GoTo(npc, 3f);
        Vector3 forward = npc.transform.forward;
        _pc.Teleport(npc.transform.position - forward * 2.3f + Vector3.up * 0.15f, npc.transform.rotation);
        pipe.Body.position = npc.transform.position + forward * 1.1f + Vector3.up * 0.12f;
        pipe.Body.rotation = npc.transform.rotation;
        pipe.Body.linearVelocity = pipe.Body.angularVelocity = Vector3.zero;
        PedestrianNet.ReportHit(npc.Id, forward * 4f, PedHitKind.Punch);
        if (npc.Current != PedestrianBody.State.Stagger || !npc.Combat.Engaged)
            throw new InvalidOperationException("Opening punch ended fight");
        double deadline = Now + 6;
        while (pipe.NpcHolder != npc.Id && Now < deadline) yield return null;
        if (pipe.NpcHolder != npc.Id || !pipe.Body.isKinematic || pipe.Colliders.Any(c => c != null && c.enabled))
            throw new InvalidOperationException($"Failed to equip pipe at {pipe.transform.position}, fighter at {npc.transform.position}");
        pipe.RequestGrabRpc();
        if (pipe.HolderId != GrabbableProp.NoHolder) throw new InvalidOperationException("Player stole equipped pipe");
        Log("Equipped pipe and rejected competing grab");
        bool hit = false;
        void Contact(PedestrianBody attacker) { if (attacker == npc && pipe.NpcHolder == npc.Id) hit = true; }
        PedestrianBody.Shoved += Contact;
        try
        {
            deadline = Now + 7;
            while (!hit && Now < deadline) yield return null;
            if (!hit) throw new InvalidOperationException("No armed strike");
        }
        finally { PedestrianBody.Shoved -= Contact; }
        Log("Armed contact");
        // A heavy punch alone used to floor a fresh fighter. Break stance with a follow-up.
        PedestrianNet.ReportHit(npc.Id, forward * 9f, PedHitKind.Punch);
        for (int i = 0; i < 3 && npc.Current != PedestrianBody.State.Down; i++)
        {
            yield return .3f;
            PedestrianNet.ReportHit(npc.Id, forward * 9f, PedHitKind.Punch);
        }
        if (npc.Current != PedestrianBody.State.Down)
            throw new InvalidOperationException("Follow-up failed to break stance");
        yield return 0.3f;
        if (pipe.IsHeld || pipe.Body.isKinematic || pipe.Colliders.Any(c => c != null && !c.enabled))
            throw new InvalidOperationException("Knockdown did not release pipe");
        pipe.RequestGrabRpc();
        if (pipe.HolderId != _np.OwnerClientId) throw new InvalidOperationException("Dropped pipe not grabbable");
        pipe.ReleaseRpc();
        Log("Knockdown restored physics and player pickup");
    }

    static IEnumerator GrumpyFollows()
    {
        var b = Pick(x => x.Personality == PedPersonality.Grumpy);
        if (b == null) { Log("7a. no grumpy pedestrian left"); yield break; }
        Log($"7a. bump grumpy #{b.Id} {b.name}, then walk away");
        yield return GoTo(b, 3f);
        _pc.Teleport(b.transform.position - b.transform.forward * 1.1f + Vector3.up * 0.1f, b.transform.rotation);
        yield return null;
        int shoves = _shoves;
        Vector3 start = b.transform.position;
        PedestrianNet.ReportHit(b.Id, b.transform.forward * 4f, PedHitKind.Body);
        while (b.Current == PedestrianBody.State.Stagger) yield return null;
        // Walk away from them for 2 s (camera-relative input), then stand.
        var cam = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();
        double t0 = Now;
        float travelled = 0f; Vector3 last = b.transform.position; int corners = 0;
        while (Now - t0 < 2.0)
        {
            Vector3 away = _np.transform.position - b.transform.position; away.y = 0f;
            Vector3 local = Quaternion.Inverse(cam != null ? cam.YawRotation : Quaternion.identity) * away.normalized;
            _in.MoveOverride = new Vector2(local.x, local.z);
            travelled += Vector3.Distance(last, b.transform.position); last = b.transform.position;
            corners = Mathf.Max(corners, b.PathCorners);
            yield return null;
        }
        _in.MoveOverride = Vector2.zero;
        while (b.Busy && Now - t0 < 20)
        {
            travelled += Vector3.Distance(last, b.transform.position); last = b.transform.position;
            if (b.Current == PedestrianBody.State.Confront) corners = Mathf.Max(corners, b.PathCorners);
            yield return null;
        }
        Log($"  grumpy walked {travelled:0.0} m (path corners up to {corners}), shoves landed {_shoves - shoves}, back to normal after {Now - t0:0.0} s");
        _np.GetComponent<DrunkPhysics>().ResetBalance();
    }

    static IEnumerator TimidFlees()
    {
        var b = Pick(x => x.Personality == PedPersonality.Timid);
        if (b == null) { Log("7b. no timid pedestrian left"); yield break; }
        Log($"7b. knock down timid #{b.Id} {b.name}");
        yield return GoTo(b, 1.4f);
        Vector3 src = _np.transform.position;
        PedestrianNet.ReportHit(b.Id, b.transform.forward * 8f, PedHitKind.Prop);
        double t0 = Now;
        while (b.Current != PedestrianBody.State.Flee && b.Busy && Now - t0 < 15) yield return null;
        if (b.Current != PedestrianBody.State.Flee) { Log($"  didn't flee ({b.Current})"); yield break; }
        int corners = b.PathCorners;
        Vector3 fleeStart = b.transform.position;
        while (b.Current == PedestrianBody.State.Flee) yield return null;
        Vector3 end = b.transform.position;
        bool hidden = Physics.Linecast(src + Vector3.up * 1.5f, end + Vector3.up * 1.5f, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                      && PedestrianBody.From(hit.collider) == null && hit.collider.GetComponentInParent<NetworkPlayer>() == null;
        Log($"  fled {Vector3.Distance(fleeStart, end):0.0} m along a {corners}-corner path; now {Vector3.Distance(src, end):0.0} m from the hitter, out of sight: {hidden}");
        int homeCorners = 0;
        while (b.Busy && Now - t0 < 40) { if (b.Current == PedestrianBody.State.Returning) homeCorners = Mathf.Max(homeCorners, b.PathCorners); yield return null; }
        Log($"  walked home (path corners {homeCorners}); back to normal {(b.Busy ? "NOT" : "")} after {Now - t0:0.0} s");
    }

    /// <summary>Render a pedestrian from the front (their animator posed for it).</summary>
    static void Shot(PedestrianBody b, string path)
    {
        var anim = b.GetComponentInChildren<Animator>();
        if (anim != null) anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var go = new GameObject("PedShotCam");
        var cam = go.AddComponent<Camera>();
        Vector3 head = b.transform.position + Vector3.up * 1.5f;
        go.transform.position = head + b.transform.forward * 1.6f + b.transform.right * 0.9f + Vector3.up * 0.1f;
        go.transform.LookAt(head - Vector3.up * 0.15f);
        cam.fieldOfView = 45f; cam.nearClipPlane = 0.05f;
        var rt = new RenderTexture(960, 720, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(960, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 960, 720), 0, 0);
        RenderTexture.active = null;
        File.WriteAllBytes(path, tex.EncodeToPNG());
        cam.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(rt);
        UnityEngine.Object.DestroyImmediate(tex);
        UnityEngine.Object.DestroyImmediate(go);
        if (anim != null) anim.cullingMode = AnimatorCullingMode.CullCompletely;
    }

    static void Finish(string why)
    {
        EditorApplication.update -= Tick;
        PedestrianNet.Played -= OnPlayed;
        PedestrianBody.Shoved -= OnShoved;
        _running = false;
        if (_in != null) { _in.MoveOverride = null; _in.SprintOverride = null; }
        Log($"Finished: {why}");
        Debug.Log("PedestrianPlayTest: " + why + " → " + LogPath);
        SessionState.SetInt(StateKey, 0);
        if (EditorApplication.isPlaying) EditorApplication.delayCall += EditorApplication.ExitPlaymode;
    }
}
