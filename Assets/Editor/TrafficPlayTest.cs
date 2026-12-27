using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Automated smoke test for NPC traffic: enters Play mode, starts a solo host, waits for the city and its
/// cars, then logs how far each car moved over a few seconds, any errors, and renders two aerial shots
/// (Logs/traffic_1.png, traffic_2.png; report in Logs/traffic_test.txt). Exits Play mode when done.
/// BarCrawl → Test → Traffic Play Test, or automatically once when <see cref="Version"/> changes.
/// </summary>
[InitializeOnLoad]
static class TrafficPlayTest
{
    const string Version = "14";
    const string Stamp = "Library/TrafficPlayTest.version";
    const string StateKey = "BarCrawl.TrafficPlayTest.State";

    static double _t0;
    static int _stage;
    static int _frame0; static float _real0;
    static PlayerController _pc;
    static readonly StringBuilder _log = new();
    static readonly List<string> _errors = new();
    static Dictionary<string, Vector3> _first;

    static bool _running;

    static TrafficPlayTest()
    {
        // Also catch Play mode entered without a domain reload (Enter Play Mode options).
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetInt(StateKey, 0) == 1 && !_running) Begin();
        };
        EditorApplication.delayCall += () =>
        {
            if (SessionState.GetInt(StateKey, 0) == 1 && EditorApplication.isPlaying) { if (!_running) Begin(); return; }
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (File.Exists(Stamp) && File.ReadAllText(Stamp) == Version) return;
            File.WriteAllText(Stamp, Version);
            EditorApplication.delayCall += () =>   // one more tick: let other auto-builders (NpcSetup) go first
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) { File.Delete(Stamp); return; }   // you're playing: try again next time
                Run();
            };
        };
    }

    [MenuItem("BarCrawl/Test/Traffic Play Test")]
    static void Run()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("TrafficPlayTest: stop Play mode first."); return; }
        SessionState.SetInt(StateKey, 1);
        EditorApplication.EnterPlaymode();
    }

    static void Begin()
    {
        _running = true;
        _stage = 0; _t0 = EditorApplication.timeSinceStartup; _log.Clear(); _errors.Clear(); _first = null;
        Application.logMessageReceived += OnLog;
        EditorApplication.update += Tick;
    }

    static void OnLog(string msg, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception) _errors.Add(msg + "\n" + stack.Split('\n').FirstOrDefault());
    }

    static double T => EditorApplication.timeSinceStartup - _t0;

    static void Tick()
    {
        if (!EditorApplication.isPlaying) { Finish("left Play mode early"); return; }
        var nm = NetworkManager.Singleton;
        switch (_stage)
        {
            case 0:
                if (T < 2.0 || nm == null) return;
                var utp = nm.GetComponent<UnityTransport>();
                if (utp != null) utp.SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
                _log.AppendLine($"StartHost: {nm.StartHost()}");
                _stage = 1; _t0 = EditorApplication.timeSinceStartup;
                break;
            case 1:
                var cars = Cars();
                if (cars.Count == 0) { if (T > 40) Finish("no traffic cars appeared within 40 s"); return; }
                if (T < 4) return;   // let them get going
                _first = cars.ToDictionary(c => c.name, c => c.position);
                foreach (var w in Named("Walker_")) _first[w.name] = w.position;
                _log.AppendLine($"Cars: {cars.Count} (after {T:F1} s)");
                Shot("Logs/traffic_1.png");
                _stage = 2; _t0 = EditorApplication.timeSinceStartup;
                _frame0 = Time.frameCount; _real0 = Time.realtimeSinceStartup;
                break;
            case 2:
                if (T < 5) return;
                var now = Cars();
                int moving = 0; float total = 0f;
                foreach (var c in now)
                {
                    if (!_first.TryGetValue(c.name, out var p)) continue;
                    float d = Vector3.Distance(p, c.position);
                    total += d;
                    if (d > 1f) moving++;
                    _log.AppendLine($"  {c.name}: moved {d:F1} m");
                }
                _log.AppendLine($"Moving: {moving}/{now.Count}, average {total / Mathf.Max(1, now.Count):F1} m in {T:F1} s");
                // Performance over the last 5 s (Game view at its current size; editor overhead included).
                float secs = Time.realtimeSinceStartup - _real0;
                int frames = Time.frameCount - _frame0;
                var cityGen = CityGenerator.Instance;
                _log.AppendLine($"City: {(cityGen != null ? cityGen.LastReport : "none")}");
                _log.AppendLine($"Perf: {frames / Mathf.Max(0.01f, secs):F1} fps ({secs * 1000f / Mathf.Max(1, frames):F1} ms/frame) over {secs:F1} s; " +
                    $"triangles {UnityEditor.UnityStats.triangles}, batches {UnityEditor.UnityStats.batches}, setpass {UnityEditor.UnityStats.setPassCalls}");
                var peds = Object.FindFirstObjectByType<PedestrianSystem>();
                _log.AppendLine($"Lights: {CityLightCuller.Active} on of {CityLightCuller.Count} culled; pedestrians hidden by distance {(peds != null ? peds.HiddenCount : -1)}");
                if (Camera.main != null) Render("Logs/street_main.png", Camera.main.transform.position, Camera.main.transform.rotation, Camera.main.fieldOfView);
                if (peds != null) peds.DrawDistance = 10000f;   // the close-up shots below use their own cameras
                Shot("Logs/traffic_2.png");
                // Skinned meshes are only posed when a real camera sees them: keep the crowd animating for the shots.
                foreach (var a in Object.FindObjectsByType<Animator>(FindObjectsSortMode.None)) a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                foreach (var r in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) r.updateWhenOffscreen = true;
                DivePatron.ForceSip = true;   // the glass close-ups show the hardest pose
                _stage = 3; _t0 = EditorApplication.timeSinceStartup;
                break;
            case 3:
            {
                if (T < 0.6) return;
                var cars3 = Cars();
                var walkers = Named("Walker_");
                int wm = walkers.Count(w => _first.TryGetValue(w.name, out var p0) && Vector3.Distance(p0, w.position) > 1f);
                _log.AppendLine($"Pedestrians: {walkers.Count} walkers ({wm} moved), {Named("Hangout_").Count} hanging out, {Named("Patron_").Count} patrons");
                foreach (var w in walkers.Take(2).Concat(Named("Hangout_").Take(1)))
                {
                    var rs = w.GetComponentsInChildren<Renderer>(true);
                    _log.AppendLine($"  {w.name}: active {w.gameObject.activeInHierarchy} pos {w.position} scale {w.lossyScale} renderers {rs.Length} " +
                        $"enabled {rs.Count(r => r.enabled && r.gameObject.activeInHierarchy)} " +
                        string.Join(" ", rs.Where(r => r.enabled && r.gameObject.activeInHierarchy).Take(4).Select(r => $"[{r.name} {r.shadowCastingMode} {r.bounds.center} {r.bounds.size}]")));
                }
                if (cars3.Count > 0) ShotNear("Logs/street_car.png", cars3[cars3.Count / 2], new Vector3(4f, 2.2f, 7f));
                if (walkers.Count > 0) ShotNear("Logs/street_walkers.png", walkers[0], new Vector3(3f, 1.8f, 5f));
                var hang = Named("Hangout_");
                if (hang.Count > 0) ShotNear("Logs/street_hangout.png", hang[0], new Vector3(3.5f, 1.9f, 4.5f));
                var pat = Named("Patron_");
                if (pat.Count > 0) ShotNear("Logs/street_patrons.png", pat[0], new Vector3(0.8f, 1.6f, 2.6f));
                // Fixed views of The Dive (in the door's frame: x along the front, z into the room) and of the street outside.
                var door = CityGenerator.Instance.MeetingDoor; var bar = CityGenerator.Instance.MeetingOrderPoint;
                if (door != null && bar != null)
                {
                    float deep = Vector3.Distance(door.position, bar.position);
                    void View(string name, float x, float y, float z, float tx, float ty, float tz, float fov = 68f)
                    {
                        Vector3 P(float a, float b, float c) => door.position - Vector3.up + door.right * a + Vector3.up * b - door.forward * c;
                        Render($"Logs/{name}.png", P(x, y, z), Quaternion.LookRotation(P(tx, ty, tz) - P(x, y, z)), fov);
                    }
                    View("dive-0", 0f, 1.7f, 2.0f, 0f, 1.5f, deep); View("dive-1", 0f, 1.7f, deep - .6f, 0f, 1.75f, deep + 3f);
                    View("dive-2", 1.6f, 1.8f, deep - 1f, -4f, 1.3f, deep * .4f); View("dive-3", -1.6f, 1.8f, deep - 1f, 4f, 1.3f, deep * .4f);
                    View("dive-4", 0f, 1.8f, deep, 0f, 1.4f, 0f); View("dive-5", 0f, 1.9f, -9f, 0f, 2.6f, 0f);
                    View("street-0", 0f, 1.8f, -3f, 25f, 3f, -7f); View("street-1", 0f, 1.8f, -3f, -25f, 3f, -7f); var crawl = Object.FindObjectsByType<BarVenue>(FindObjectsSortMode.None).FirstOrDefault();
                    if (crawl != null) Render("Logs/street-bar.png", crawl.transform.position + crawl.transform.forward * 8f + crawl.transform.right * 3f + Vector3.up, Quaternion.LookRotation(-crawl.transform.forward - crawl.transform.right * .3f + Vector3.up * .08f), 68f);
                    View("street-2", 0f, 1.8f, -1f, 0f, 3f, -30f);
                }
                // Do the hands hold their glasses?
                int pints = 0;
                foreach (var glass in Named("Pint").Where(g => g.GetComponent<Renderer>().enabled).Take(6))
                {
                    var who = glass.parent;
                    var eye = glass.position + who.right * .45f + who.forward * .75f + Vector3.up * .25f;
                    Render($"Logs/pint_{pints++}.png", eye, Quaternion.LookRotation(glass.position + Vector3.up * .1f - eye), 50f);
                }
                _log.AppendLine($"Glasses in hand: {pints}");
                DivePatron.ForceSip = false;
                var train = Named("Train_North").FirstOrDefault();
                if (train != null) ShotNear("Logs/street_train.png", train, new Vector3(10f, -5.5f, 18f));
                var sub = Named("SubwayEntrance").FirstOrDefault();
                if (sub != null) ShotNear("Logs/street_subway.png", sub, new Vector3(3.5f, 1.8f, 4.5f));
                var tower = Named("DecoTower").FirstOrDefault();
                if (tower != null) Render("Logs/street_landmark.png", tower.position + new Vector3(-50f, 2f, -55f), Quaternion.LookRotation(new Vector3(50f, 70f, 55f)), 60f);
                _log.AppendLine($"Landmarks: train {train != null}, subway {sub != null}, deco tower {tower != null}, billboards {Named("BillboardSquare").Count > 0}");
                // Grabbable props (host-spawned network objects).
                var props = GrabbableProp.All.Where(p => p != null && p.IsSpawned).ToList();
                _log.AppendLine($"Grabbables: {props.Count} spawned (" + string.Join(", ", props.GroupBy(p => p.Kind).Select(g => $"{g.Key} {g.Count()}")) + ")");
                var me = Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None).FirstOrDefault(p => p.enabled);
                if (me != null && props.Count > 0)
                {
                    var near = props.OrderBy(p => (p.transform.position - me.transform.position).sqrMagnitude).First();
                    Vector3 at = near.transform.position;
                    Vector3 eye = at + new Vector3(1.6f, 1.1f, 1.6f);
                    Render("Logs/grab_prop.png", eye, Quaternion.LookRotation(at - eye), 50f);
                    _log.AppendLine($"Nearest grabbable: {near.DisplayName} at {at:F1}, {Vector3.Distance(at, me.transform.position):F1} m from the player, mass {near.Mass}, owner {near.OwnerClientId}");
                }
                // Ragdoll: knock the local player over.
                _pc = Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None).FirstOrDefault(p => p.enabled);
                if (_pc == null) { Finish("done (no local player for the ragdoll check)"); break; }
                _pc.GetComponent<DrunkPhysics>().ForceFall(_pc.transform.forward, true);
                _stage = 4; _t0 = EditorApplication.timeSinceStartup;
                break;
            }
            case 4:
            {
                if (T < 1.6) return;
                var rag = _pc.GetComponentInChildren<CharacterRagdoll>();
                _log.AppendLine($"Ragdoll: fallen {_pc.IsFallen} (ragdoll fall {_pc.FallRagdolls}), component {(rag != null ? (rag.enabled ? "on" : "disabled") : "missing")}, active {rag != null && rag.Active}, " +
                                $"hips {(rag != null ? rag.HipsPosition.ToString("F2") : "-")} root {_pc.transform.position:F2}");
                if (rag != null)
                {
                    Vector3 h = rag.HipsPosition;
                    Render("Logs/ragdoll_fall.png", h + new Vector3(2.6f, 1.6f, 2.6f), Quaternion.LookRotation(h - (h + new Vector3(2.6f, 1.6f, 2.6f))), 55f);
                }
                _stage = 5; _t0 = EditorApplication.timeSinceStartup;
                break;
            }
            case 5:
            {
                if (_pc.IsFallen && T < 8) return;
                _log.AppendLine($"Got up: {!_pc.IsFallen} after {T + 1.6:F1} s; root {_pc.transform.position:F2}");
                // First person draws the local body shadows-only: show it for the shot.
                var rends = _pc.GetComponentsInChildren<Renderer>();
                var modes = rends.Select(r => r.shadowCastingMode).ToArray();
                foreach (var r in rends) if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                if (!_pc.IsFallen) Render("Logs/ragdoll_up.png", _pc.transform.position + _pc.transform.forward * 3f + Vector3.up * 1.6f,
                                          Quaternion.LookRotation(-_pc.transform.forward + Vector3.down * 0.15f), 55f);
                for (int i = 0; i < rends.Length; i++) rends[i].shadowCastingMode = modes[i];
                Finish("done");
                break;
            }
        }
    }

    static List<Transform> Cars() =>
        Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name.StartsWith("TrafficCar_")).OrderBy(t => t.name).ToList();

    static List<Transform> Named(string prefix) =>
        Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name.StartsWith(prefix)).OrderBy(t => t.name).ToList();

    /// <summary>A shot of <paramref name="target"/> from an offset in its own frame (x right, y up, z forward).</summary>
    static void ShotNear(string file, Transform target, Vector3 offset)
    {
        Vector3 look = target.position + Vector3.up * 1.1f;
        Vector3 pos = target.position + target.right * offset.x + Vector3.up * offset.y + target.forward * offset.z;
        Render(file, pos, Quaternion.LookRotation(look - pos), 55f);
    }

    static void Render(string file, Vector3 pos, Quaternion rot, float fov)
    {
        var go = new GameObject("TrafficTestCam");
        var cam = go.AddComponent<Camera>();
        cam.transform.SetPositionAndRotation(pos, rot);
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.1f;
        var rt = new RenderTexture(1280, 800, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(file, tex.EncodeToPNG());
        cam.targetTexture = null;
        Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
    }

    static void Shot(string file)
    {
        var city = CityGenerator.Instance;
        if (city == null || !city.HasCity) return;
        var b = city.WorldBounds;
        var go = new GameObject("TrafficTestCam");
        var cam = go.AddComponent<Camera>();
        cam.transform.position = b.center + new Vector3(-b.extents.x * 0.35f, 70f, -b.extents.z * 0.35f);
        cam.transform.rotation = Quaternion.LookRotation(b.center - cam.transform.position);
        cam.fieldOfView = 50f;
        var rt = new RenderTexture(1280, 800, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(file, tex.EncodeToPNG());
        cam.targetTexture = null;
        Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
    }

    static void Finish(string why)
    {
        _running = false;
        EditorApplication.update -= Tick;
        Application.logMessageReceived -= OnLog;
        SessionState.SetInt(StateKey, 0);
        _log.Insert(0, $"TrafficPlayTest: {why}\n");
        _log.AppendLine($"Errors: {_errors.Count}");
        foreach (var e in _errors.Take(10)) _log.AppendLine("  " + e);
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/traffic_test.txt", _log.ToString());
        Debug.Log(_log.ToString());
        EditorApplication.ExitPlaymode();
    }
}
