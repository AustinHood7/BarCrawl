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
/// Do the walkers walk and do the cars obey the lights? Solo host, three cities, about 25 s each. Judges only what
/// can be seen from outside (transforms, animator speed, the public light state), so it also works on older code.
/// Also logs how far apart the bars are. Writes Logs/street_flow.txt.
/// BarCrawl → Test → Street Flow.
/// </summary>
[InitializeOnLoad]
static class StreetFlowTest
{
    const string Key = "BarCrawl.StreetFlow";
    const float Watch = 20f;   // junctions run out of step, so this sees most of the 28 s light cycle at every kind of junction
    static IEnumerator _run;
    static readonly StringBuilder _log = new();
    static int _errors;

    static StreetFlowTest()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false)) Begin();
            if (s == PlayModeStateChange.ExitingPlayMode && _run != null) End("stopped early");
        };
    }

    [MenuItem("BarCrawl/Test/Street Flow")]
    static void Go()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("StreetFlow: stop Play mode first."); return; }
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static void Begin()
    {
        SessionState.SetBool(Key, false);
        _log.Clear(); _errors = 0;
        _run = Run();
        Application.logMessageReceived += OnLog;
        EditorApplication.update += Tick;
    }

    static void OnLog(string m, string s, LogType t) { if (t is LogType.Error or LogType.Exception && _errors++ < 6) _log.AppendLine("ERROR " + m + " " + s.Split('\n')[0]); }

    static int _frame = -1;
    static void Tick()
    {
        if (_run == null || Time.frameCount == _frame) return;
        _frame = Time.frameCount;
        if (!_run.MoveNext()) End("Finished");
    }

    static void End(string how)
    {
        EditorApplication.update -= Tick;
        Application.logMessageReceived -= OnLog;
        _run = null;
        _log.AppendLine($"Errors: {_errors}\n{how}");
        File.WriteAllText("Logs/street_flow.txt", _log.ToString());
        Debug.Log("StreetFlow: " + how);
        if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
    }

    class Seen { public Vector3 last; public float still, worst, treadmill, busy; public int jumps; public bool inBox; public Vector3 worstAt; }

    static IEnumerator Run()
    {
        float t = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t < 2f || !NetworkManager.Singleton) yield return null;
        var nm = NetworkManager.Singleton;
        var utp = nm.GetComponent<UnityTransport>();
        if (utp) utp.SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
        nm.StartHost();
        while (!NetworkPlayer.Local || !NightManager.Instance.City || !NightManager.Instance.City.HasCity) yield return null;
        for (int round = 0; round < 3; round++)
        {
            var state = (NetworkVariable<NightManager.NightInfo>)typeof(NightManager).GetField("_night",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(NightManager.Instance);
            var n = state.Value; n.Seed = 12345 + round; n.Theme = round; state.Value = n;
            t = Time.time;
            while (Time.time - t < 4f) yield return null;
            PedestrianSystem.Instance.DrawDistance = 10000f;   // judge everyone, not just whoever is near
            foreach (var a in Object.FindObjectsByType<Animator>(FindObjectsSortMode.None)) a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Bars();
            var watch = Judge();
            while (watch.MoveNext()) yield return null;
            Shot(round);
        }
    }

    /// <summary>The junction nearest the middle of town from above, for the paint, the lamps and where cars wait.</summary>
    static void Shot(int round)
    {
        var b = CityGenerator.Instance.WorldBounds;
        var car = Object.FindObjectsByType<TrafficLightProp>(FindObjectsSortMode.None).OrderBy(x => (x.transform.position - b.center).sqrMagnitude).First().transform.position;
        var cam = new GameObject("StreetFlowCam").AddComponent<Camera>();
        cam.transform.position = car + new Vector3(-9f, 24f, -17f);
        cam.transform.LookAt(car + new Vector3(-2f, 0f, -2f));
        cam.fieldOfView = 65f;
        var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
        File.WriteAllBytes($"Logs/street_flow_{round}.png", tex.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null;
        Object.Destroy(cam.gameObject); Object.Destroy(rt); Object.Destroy(tex);
    }

    static void Bars()
    {
        var city = CityGenerator.Instance;
        var stops = city.Bars.Select(b => b.transform.position).ToList();
        _log.AppendLine($"== {city.LastReport}");
        float near = 0f, min = 999f;
        foreach (var a in stops) { float d = stops.Where(b => b != a).Min(b => Vector3.Distance(a, b)); near += d; min = Mathf.Min(min, d); }
        // The lazy crawl: always the closest bar that's left.
        Vector3 at = city.MeetingDoor ? city.MeetingDoor.position : Vector3.zero;
        var left = new List<Vector3>(stops); var legs = new List<float>();
        while (left.Count > 0) { var n = left.OrderBy(p => Vector3.Distance(p, at)).First(); legs.Add(Vector3.Distance(n, at)); at = n; left.Remove(n); }
        _log.AppendLine($"  bars {stops.Count}: nearest neighbour avg {near / stops.Count:0} m, min {min:0} m; crawl legs {string.Join(", ", legs.Select(l => l.ToString("0")))} m; home {Vector3.Distance(at, city.Home.position):0} m from the last");
    }

    static IEnumerator Judge()
    {
        var L = (CityLayout)typeof(PedestrianSystem).GetProperty("Layout", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(PedestrianSystem.Instance);
        var all = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
        var cars = all.Where(x => x.name.StartsWith("TrafficCar_")).ToList();
        var walkers = all.Where(x => x.name.StartsWith("Walker_")).ToList();
        var seen = cars.Concat(walkers).ToDictionary(x => x, x => new Seen { last = x.position });
        var anims = walkers.ToDictionary(x => x, x => x.GetComponentInChildren<Animator>());
        var bodies = walkers.ToDictionary(x => x, x => x.GetComponent<PedestrianBody>());
        int red = 0, entered = 0, inBox = 0, overlaps = 0, nearCar = 0; float boxStop = 0f, zebraStop = 0f, stopped = 0f;
        var touching = new HashSet<(int, int)>();
        float R = L.roadWidth * .5f, t0 = Time.time;
        while (Time.time - t0 < Watch)
        {
            yield return null;
            float dt = Time.deltaTime; if (dt <= 0f) continue;
            foreach (var w in walkers)
            {
                var s = seen[w]; Vector3 d = w.position - s.last; d.y = 0f; s.last = w.position;
                if (bodies[w].Busy) { s.busy += dt; s.still = 0f; continue; }
                float v = d.magnitude / dt;
                if (d.magnitude > .5f + 4f * dt) s.jumps++;
                if (v < .1f) { s.still += dt; if (s.still > s.worst) { s.worst = s.still; s.worstAt = w.position; } if (anims[w].GetFloat("Speed") > .3f) s.treadmill += dt; }
                else s.still = 0f;
            }
            for (int i = 0; i < cars.Count; i++)
            {
                var c = cars[i]; var s = seen[c];
                float v = (c.position - s.last).magnitude / dt; s.last = c.position;
                Vector3 nose = L.Flat(c.position + c.forward * 2.24f), mid = L.Flat(c.position);
                Vector3 Node(Vector3 p) { var x = L.xs.OrderBy(q => Mathf.Abs(q - p.x)).First(); var z = L.zs.OrderBy(q => Mathf.Abs(q - p.z)).First(); return new Vector3(x, 0f, z); }
                var n = Node(nose); float nx = Mathf.Abs(nose.x - n.x), nz = Mathf.Abs(nose.z - n.z);
                bool box = nx < R - .1f && nz < R - .1f;
                var f = c.forward; int axis = Mathf.Abs(f.x) > Mathf.Abs(f.z) ? 0 : 1;
                if (box && !s.inBox && v > .3f)
                {
                    entered++;
                    if (TrafficSystem.TryGetLight(L.root.TransformPoint(L.warp != null ? L.warp.Street(n) : n), out int green, out _) && green != axis) red++;
                }
                s.inBox = box;
                if (v < .15f)
                {
                    stopped += dt; s.still += dt; if (s.still > s.worst) { s.worst = s.still; s.worstAt = c.position; }
                    if (box) boxStop += dt;
                    else if (Mathf.Max(nx, nz) < R + 3f && Mathf.Min(nx, nz) < R) zebraStop += dt;
                }
                else s.still = 0f;
                for (int k = i + 1; k < cars.Count; k++)
                {
                    var o = cars[k]; if ((o.position - c.position).sqrMagnitude > 25f) continue;
                    if (Hit(c, o)) { if (touching.Add((i, k))) overlaps++; } else touching.Remove((i, k));
                }
            }
        }
        var ws = walkers.Select(w => (w, s: seen[w])).ToList(); var cs = cars.Select(c => (c, s: seen[c])).ToList();
        _log.AppendLine($"  walkers {ws.Count}: stood still 3 s+ {ws.Count(x => x.s.worst > 3f)}, 10 s+ {ws.Count(x => x.s.worst > 10f)}, whole time {ws.Count(x => x.s.worst > Watch - 2f)}; walking on the spot {ws.Sum(x => x.s.treadmill):0} person-seconds; jumps {ws.Sum(x => x.s.jumps)}");
        foreach (var (w, s) in ws.OrderByDescending(x => x.s.worst).Take(4)) _log.AppendLine($"    {w.name} still {s.worst:0.0} s at {s.worstAt}");
        _log.AppendLine($"  cars {cs.Count}: {entered} junctions entered, {red} on red; stopped inside a junction {boxStop:0} car-seconds, on a zebra {zebraStop:0} (of {stopped:0} stopped); cars through each other {overlaps}; longest stop {cs.Max(x => x.s.worst):0} s");
    }

    static bool Hit(Transform a, Transform b)
    {
        foreach (var ax in new[] { a.right, a.forward, b.right, b.forward })
        {
            float r = 0f;
            foreach (var t in new[] { a, b }) r += Mathf.Abs(Vector3.Dot(t.right, ax)) * .85f + Mathf.Abs(Vector3.Dot(t.forward, ax)) * 2.1f;
            if (Mathf.Abs(Vector3.Dot(a.position - b.position, ax)) > r) return false;
        }
        return true;
    }
}
