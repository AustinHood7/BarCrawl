using System.IO;
using System.Linq;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Solo host, about 40 s: photographs every special area at head height and the player's first view in every weather.
/// Logs/place_*.png, Logs/weather_*.png, Logs/area_review.txt (look for "Finished: passed").
/// </summary>
[InitializeOnLoad]
static class AreaReview
{
    const string Key = "BarCrawl.AreaReview";
    static double _t0;
    static int _stage, _i;
    static bool _running;
    static CityLayout _layout;
    static readonly StringBuilder _log = new();
    static int _errors;

    static AreaReview()
    {
        CityLayout.Built += l => { if (_running || SessionState.GetInt(Key, 0) == 1) _layout = l; };
        EditorApplication.delayCall += () => { if (SessionState.GetInt(Key, 0) == 1 && EditorApplication.isPlaying && !_running) Begin(); };
        EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetInt(Key, 0) == 1 && !_running) Begin(); };
    }

    [MenuItem("BarCrawl/Test/Area and Weather Review")]
    static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        SessionState.SetInt(Key, 1);
        EditorApplication.EnterPlaymode();
    }

    static void Begin()
    {
        _running = true; _stage = 0; _i = 0; _errors = 0; _log.Clear(); _t0 = EditorApplication.timeSinceStartup;
        Application.logMessageReceived += OnLog;
        EditorApplication.update += Tick;
    }

    static void OnLog(string m, string s, LogType t)
    {
        if (t is LogType.Error or LogType.Exception) { if (++_errors < 30) _log.AppendLine("ERROR " + m + " " + s.Split('\n').FirstOrDefault()); }
        else if (m.StartsWith("EncounterRoutes")) _log.AppendLine(m);
    }

    static double T => EditorApplication.timeSinceStartup - _t0;
    static void Next() { _stage++; _t0 = EditorApplication.timeSinceStartup; }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) { Finish("left Play mode"); return; }
        var nm = NetworkManager.Singleton;
        var skies = (WeatherSystem.Sky[])System.Enum.GetValues(typeof(WeatherSystem.Sky));
        switch (_stage)
        {
            case 0:
                if (T < 2 || nm == null) return;
                nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
                nm.StartHost();
                Next();
                break;
            case 1:
                if (_layout == null || T < 7) { if (T > 40) Finish("no city"); return; }
                _log.AppendLine($"{CityGenerator.Instance.LastReport}  weather tonight: {WeatherSystem.Now}");
                Next();
                NightManager.Instance.StartRun();
                WeatherSystem.Force = skies[0]; WeatherSystem.Settle();
                break;
            case 2:   // every weather from the spawn
                if (T < 1.6) return;
                var cam = Camera.main.transform;
                if (_i == 0)   // from the street, looking along it
                {
                    var door = CityGenerator.Instance.MeetingDoor;
                    Object.FindFirstObjectByType<ThirdPersonCamera>().enabled = false;
                    Vector3 way = door.parent.forward, at = door.position + way * 6.5f + Vector3.up * .7f;
                    cam.SetPositionAndRotation(at, Quaternion.LookRotation(door.parent.right * 1.6f - way * .5f + Vector3.up * .08f));
                }
                Shot($"weather_{skies[_i]}", cam.position, cam.rotation);
                _t0 = EditorApplication.timeSinceStartup;
                if (++_i < skies.Length) { WeatherSystem.Force = skies[_i]; WeatherSystem.Settle(); return; }
                _i = 0; Next();
                WeatherSystem.Force = WeatherSystem.Sky.Rain; WeatherSystem.Settle();
                break;
            case 3:   // every place, clear / rain / snow in turn
                if (_i >= _layout.areas.Count) { Finish(_errors == 0 ? "passed" : $"{_errors} errors"); return; }
                var a = _layout.areas[_i];
                Vector3 look = _layout.World(a.spot) + Vector3.up * 1.2f, best = look;
                float far = 0f;
                // Whichever way has the longest clear view of it.
                for (int k = 0; k < 24; k++)
                {
                    var d = Quaternion.Euler(0f, k * 15f, 0f) * Vector3.forward;
                    float r = Physics.SphereCast(look + Vector3.up, .3f, d, out var hit, 13f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : 13f;
                    if (r > far) { far = r; best = look + Vector3.up * .9f + d * (r - .3f); }
                }
                if (T < 1.3) { Camera.main.transform.SetPositionAndRotation(best, Quaternion.LookRotation(look - best)); return; }
                Shot($"place_{_i:00}_{a.name.Replace(" ", "")}", best, Quaternion.LookRotation(look - best));
                int stops = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Count(s => s.name == "Marquee" && (s.parent.position - _layout.World(a.spot)).magnitude < 2.5f);
                _log.AppendLine($"{_i} {a.name}: people {a.people}, encounter {(stops > 0 ? a.kind.ToString() : "none")}");
                _i++;
                WeatherSystem.Force = _i % 3 == 0 ? WeatherSystem.Sky.Rain : _i % 3 == 1 ? WeatherSystem.Sky.Clear : WeatherSystem.Sky.Snow; WeatherSystem.Settle();
                _t0 = EditorApplication.timeSinceStartup;
                break;
        }
    }

    static void Shot(string name, Vector3 at, Quaternion rot)
    {
        var go = new GameObject("ReviewCam");
        var cam = go.AddComponent<Camera>();
        cam.CopyFrom(Camera.main);
        cam.transform.SetPositionAndRotation(at, rot);
        cam.fieldOfView = 68f; cam.farClipPlane = 600f; cam.cullingMask = ~0;
        var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
        data.renderPostProcessing = true;
        foreach (var an in Object.FindObjectsByType<Animator>(FindObjectsSortMode.None)) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var rt = new RenderTexture(1120, 630, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1120, 630, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1120, 630), 0, 0); tex.Apply();
        File.WriteAllBytes($"Logs/{name}.png", tex.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null;
        Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
    }

    static void Finish(string why)
    {
        EditorApplication.update -= Tick;
        Application.logMessageReceived -= OnLog;
        SessionState.SetInt(Key, 0);
        _running = false; _layout = null;
        WeatherSystem.Force = null; WeatherSystem.Eye = null;
        _log.AppendLine("Finished: " + why);
        File.WriteAllText("Logs/area_review.txt", _log.ToString());
        Debug.Log("AreaReview " + "Finished: " + why);
        if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
    }
}
