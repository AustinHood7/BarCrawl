using System.IO;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Leak hunting: enters Play mode, optionally starts a solo host (so the city and crowd get built), waits, and
/// leaves Play mode again, writing "done" to Logs/memory_probe.txt. Measure the editor's GPU memory from outside
/// (Windows "GPU Process Memory" counters) before and after. Mode comes from Temp/BarCrawl.probe:
/// "empty" (Play mode only), "host" (solo host) or "host-nopeds" (solo host, PedestrianSystem disabled); add
/// "-tour" to teleport the player from bar to bar every 2 s (new parts of the city come into view).
/// BarCrawl → Test → Memory Probe.
/// </summary>
[InitializeOnLoad]
static class MemoryProbe
{
    const string Key = "BarCrawl.MemoryProbe";
    static double _t0;
    static string _mode;
    static double _nextHop;
    static int _hop;

    static MemoryProbe()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetString(Key, "") != "")
            {
                _mode = SessionState.GetString(Key, "");
                _t0 = EditorApplication.timeSinceStartup;
                _nextHop = 0; _hop = 0;
                EditorApplication.update += Tick;
            }
            if (s == PlayModeStateChange.EnteredEditMode && SessionState.GetString(Key, "") != "")
            {
                SessionState.SetString(Key, "");
                EditorApplication.delayCall += () => { System.GC.Collect(); EditorUtility.UnloadUnusedAssetsImmediate(); File.WriteAllText("Logs/memory_probe.txt", "done " + System.DateTime.Now); };
            }
        };
    }

    [MenuItem("BarCrawl/Test/Memory Probe")]
    static void Run()
    {
        if (EditorApplication.isPlaying) return;
        string mode = File.Exists("Temp/BarCrawl.probe") ? File.ReadAllText("Temp/BarCrawl.probe").Trim() : "host";
        SessionState.SetString(Key, mode);
        File.WriteAllText("Logs/memory_probe.txt", "running " + mode);
        EditorApplication.EnterPlaymode();
    }

    static void Tick()
    {
        double t = EditorApplication.timeSinceStartup - _t0;
        var nm = NetworkManager.Singleton;
        if (_mode.StartsWith("host") && t > 2 && nm != null && !nm.IsListening)
        {
            if (_mode.Contains("nopeds"))
                foreach (var ps in Object.FindObjectsByType<PedestrianSystem>(FindObjectsSortMode.None)) ps.enabled = false;
            var utp = nm.GetComponent<UnityTransport>();
            if (utp != null) utp.SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
            nm.StartHost();
        }
        if (_mode.Contains("tour") && t > 6 && t >= _nextHop && NetworkPlayer.Local != null && CityGenerator.Instance != null && CityGenerator.Instance.Bars.Count > 0)
        {
            _nextHop = t + 2.0;
            var bars = CityGenerator.Instance.Bars;
            var bar = bars[_hop++ % bars.Count].transform;
            NetworkPlayer.Local.Controller.Teleport(bar.position + bar.forward * 4f + Vector3.up * 0.3f, Quaternion.LookRotation(-bar.forward));
        }
        if (t > (_mode.Contains("tour") ? 34 : 25))
        {
            EditorApplication.update -= Tick;
            EditorApplication.ExitPlaymode();
        }
    }
}
