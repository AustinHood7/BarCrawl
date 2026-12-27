using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>
/// What the furnished shop and bar rooms cost: solo host, one city, fixed cameras. Every view is measured with no rooms, every
/// room in full, and RoomCuller's choice, in turn and repeated, so crowd and traffic noise evens out. About 45 s.
/// Report in Logs/room_cost.txt, pictures Logs/room_cost_*.png (full and culled).
/// </summary>
[InitializeOnLoad]
static class RoomCostTest
{
    const string Key = "BarCrawl.RoomCostTest";
    const int Rounds = 6; const float Settle = .15f, Sample = .6f;
    static readonly string[] Modes = { "no rooms", "all full", "culled" };

    static bool _running; static double _t0; static int _stage, _view, _mode, _round, _frames, _errors;
    static readonly List<(string name, Vector3 at, Quaternion look)> _views = new();
    static readonly List<MeshRenderer> _rooms = new();
    static List<float>[,] _ms; static string[,] _stats;
    static readonly StringBuilder _log = new();

    static RoomCostTest()
    {
        EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false)) Begin(); };
        EditorApplication.delayCall += () => { if (EditorApplication.isPlaying && SessionState.GetBool(Key, false)) Begin(); };
    }

    [MenuItem("BarCrawl/Test/Room Cost")]
    static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static void Begin()
    {
        if (_running) return;
        _running = true; _stage = _view = _mode = _round = _errors = 0; _log.Clear(); _views.Clear(); _rooms.Clear(); _t0 = EditorApplication.timeSinceStartup;
        Application.logMessageReceived += OnLog; EditorApplication.update += Tick;
    }

    static void OnLog(string m, string s, LogType t) { if (t is LogType.Error or LogType.Exception) { _errors++; _log.AppendLine("ERROR " + m); } }
    static float T => (float)(EditorApplication.timeSinceStartup - _t0);
    static void Next(int stage) { _stage = stage; _t0 = EditorApplication.timeSinceStartup; }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) { Finish("left Play mode early"); return; }
        var cam = Camera.main;
        switch (_stage)
        {
            case 0:
                var nm = NetworkManager.Singleton;
                if (T < 2f || nm == null) return;
                nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
                nm.StartHost(); Next(1); break;
            case 1:
                if (T > 40f) { Finish("no rooms appeared"); return; }
                if (T < 7f || RoomCuller.Rooms == 0 || cam == null) return;
                Prepare(cam);
                _ms = new List<float>[_views.Count, 3]; _stats = new string[_views.Count, 3];
                Set(cam); Next(2); break;
            case 2:
                if (T < Settle) return;
                if (_frames != Time.frameCount)
                {
                    _frames = Time.frameCount;
                    (_ms[_view, _mode] ??= new()).Add(Time.unscaledDeltaTime * 1000f);
                    _stats[_view, _mode] = $"{UnityStats.triangles / 1000f,7:F0}k tris {UnityStats.batches,5} batches {UnityStats.setPassCalls,4} setpass";
                }
                if (T < Settle + Sample) return;
                if (_round == 0 && _mode > 0) Shot(cam, $"Logs/room_cost_{_view}_{(_mode == 1 ? "full" : "culled")}.png");
                if (++_mode == 3) { _mode = 0; if (++_round == Rounds) { _round = 0; if (++_view == _views.Count) { Report(); Finish(_errors == 0 ? "passed" : "errors"); return; } } }
                Set(cam); Next(2); break;
        }
    }

    static void Prepare(Camera cam)
    {
        foreach (var b in cam.GetComponents<MonoBehaviour>()) if (b is ThirdPersonCamera) b.enabled = false;
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            if (r.sharedMaterial != null && r.sharedMaterial.shader.name == "BarCrawl/RoomPaint") _rooms.Add(r);
        long Tris(IEnumerable<MeshRenderer> of) => of.Sum(r => { var m = r.GetComponent<MeshFilter>().sharedMesh; long n = 0; for (int i = 0; i < r.sharedMaterials.Length; i++) n += m.GetIndexCount(Mathf.Min(m.subMeshCount - 1, r.subMeshStartIndex + i)) / 3; return n; });
        _log.AppendLine($"{CityGenerator.Instance.LastReport}");
        _log.AppendLine($"{SystemInfo.graphicsDeviceName}, {cam.pixelWidth}x{cam.pixelHeight}. {RoomCuller.Rooms} rooms, {_rooms.Count} renderers, {Tris(_rooms) / 1000}k triangles, of which furniture and people {Tris(_rooms.Where(r => r.name == "Kit_Room")) / 1000}k");
        foreach (var n in new[] { "Flats_Room", "Flats_Mid", "Flats_Sill" }) { var t = Resources.Load<Texture>("CityProps/Rooms/" + n); _log.AppendLine($"{n}: {UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t) >> 20} MB"); }
        _views.Add(("player at the start", cam.transform.position, cam.transform.rotation));
        // The view along a street, at eye height, with the most rooms on screen; and one right at a window.
        var fronts = _rooms.Select(r => (front: (Vector3)r.sharedMaterial.GetVector("_Front"), lamp: (Vector3)(r.sharedMaterial.GetVector("_LampA") + r.sharedMaterial.GetVector("_LampB")) * .5f)).Distinct().ToList();
        int best = -1, near = -1; (Vector3, Quaternion) street = default, close = default;
        foreach (var (front, lamp) in fronts)
        {
            Vector3 o = front - lamp; o.y = 0f; o.Normalize(); var side = Vector3.Cross(Vector3.up, o); var at = front + o * 3f;
            foreach (float s in new[] { -1f, 1f })
            {
                var look = Quaternion.LookRotation(side * s);
                int seen = fronts.Count(f => { var p = Quaternion.Inverse(look) * (f.front - at); return p.z > 1f && p.z < 200f && Mathf.Abs(p.x) < p.z; });
                if (seen > best) { best = seen; street = (at, look); }
            }
            int by = fronts.Count(f => (f.front - front).sqrMagnitude < 900f);
            if (by > near) { near = by; close = (front + o * 3f, Quaternion.LookRotation(-o)); }
        }
        _views.Add(($"along the busiest street ({best} rooms ahead)", street.Item1, street.Item2));
        _views.Add(("right at a shop window", close.Item1, close.Item2));
    }

    static void Set(Camera cam)
    {
        cam.transform.SetPositionAndRotation(_views[_view].at, _views[_view].look);
        RoomCuller.Bypass = _mode != 2;
        foreach (var r in _rooms) if (r != null) r.enabled = _mode != 0;
    }

    static void Shot(Camera cam, string path)
    {
        var rt = RenderTexture.GetTemporary(1280, 720, 24); var old = cam.targetTexture; var active = RenderTexture.active;
        cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        cam.targetTexture = old; RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt); Object.Destroy(tex);
    }

    static void Report()
    {
        for (int v = 0; v < _views.Count; v++)
        {
            _log.AppendLine(_views[v].name);
            for (int m = 0; m < 3; m++)
            {
                var l = _ms[v, m]; l.Sort();
                _log.AppendLine($"  {Modes[m],-9} median {l[l.Count / 2],6:F2} ms  mean {l.Average(),6:F2} ms  p95 {l[(int)(l.Count * .95f)],6:F2} ms  {_stats[v, m]}  ({l.Count} frames)");
            }
        }
    }

    static void Finish(string how)
    {
        _running = false; RoomCuller.Bypass = false; SessionState.SetBool(Key, false);
        EditorApplication.update -= Tick; Application.logMessageReceived -= OnLog;
        _log.AppendLine($"Errors: {_errors}\nFinished: {how}");
        File.WriteAllText("Logs/room_cost.txt", _log.ToString());
        if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
    }
}
