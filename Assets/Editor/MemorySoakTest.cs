using System.IO;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Diagnostics for the D3D12 out-of-memory crash: plays two short sessions (solo host → briefing → run →
/// several city rerolls), with MemoryWatch samples tagged per step into Logs/memory_watch_session*.txt.
/// Aborts early if graphics-driver memory passes <see cref="AbortMb"/>.
/// BarCrawl → Test → Memory Soak Test, or automatically once when <see cref="Version"/> changes.
/// </summary>
[InitializeOnLoad]
static class MemorySoakTest
{
    const string Version = "2";
    const string Stamp = "Library/MemorySoakTest.version";
    const string StateKey = "BarCrawl.MemorySoak.Session";   // 0 idle, 1..Sessions = running that session
    const int Sessions = 2;
    const int Cycles = 4;
    const float AbortMb = 6000f;

    static double _t0;
    static int _stage, _cycle;
    static bool _running;

    static MemorySoakTest()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetInt(StateKey, 0) > 0 && !_running) Begin();
            if (s == PlayModeStateChange.EnteredEditMode && SessionState.GetInt(StateKey, 0) > 0) NextSession();
        };
        EditorApplication.delayCall += () =>
        {
            if (SessionState.GetInt(StateKey, 0) > 0 && EditorApplication.isPlaying) { if (!_running) Begin(); return; }
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (File.Exists(Stamp) && File.ReadAllText(Stamp) == Version) return;
            File.WriteAllText(Stamp, Version);
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) { File.Delete(Stamp); return; }
                Run();
            };
        };
    }

    [MenuItem("BarCrawl/Test/Memory Soak Test")]
    static void Run()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("MemorySoakTest: stop Play mode first."); return; }
        SessionState.SetInt(StateKey, 1);
        EditorApplication.EnterPlaymode();
    }

    static void NextSession()
    {
        int s = SessionState.GetInt(StateKey, 0);
        string src = "Logs/memory_watch.txt";
        if (File.Exists(src)) File.Copy(src, $"Logs/memory_watch_session{s}.txt", true);
        if (s >= Sessions || File.Exists("Logs/memory_soak_aborted.txt")) { SessionState.SetInt(StateKey, 0); Debug.Log("MemorySoakTest: done."); return; }
        SessionState.SetInt(StateKey, s + 1);
        EditorApplication.delayCall += EditorApplication.EnterPlaymode;
    }

    static void Begin()
    {
        _running = true;
        _stage = 0; _cycle = 0; _t0 = EditorApplication.timeSinceStartup;
        MemoryWatch.Ensure();   // off by default; the test needs it
        if (SessionState.GetInt(StateKey, 0) == 1 && File.Exists("Logs/memory_soak_aborted.txt")) File.Delete("Logs/memory_soak_aborted.txt");
        EditorApplication.update += Tick;
    }

    static double T => EditorApplication.timeSinceStartup - _t0;
    static void Next(int stage) { _stage = stage; _t0 = EditorApplication.timeSinceStartup; }

    static void Sample(string tag)
    {
        if (MemoryWatch.Instance != null) MemoryWatch.Instance.Sample($"s{SessionState.GetInt(StateKey, 0)} {tag}");
        if (MemoryWatch.LastGfxBytes / (1024f * 1024f) > AbortMb)
        {
            File.WriteAllText("Logs/memory_soak_aborted.txt", $"gfx driver memory {MemoryWatch.LastGfxBytes / (1024 * 1024)} MB at '{tag}'");
            Stop();
        }
    }

    static void Stop()
    {
        EditorApplication.update -= Tick;
        _running = false;
        if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; _running = false; return; }
        var nm = NetworkManager.Singleton;
        var night = NightManager.Instance;
        switch (_stage)
        {
            case 0:   // start a solo host
                if (T < 2.0 || nm == null) return;
                var utp = nm.GetComponent<UnityTransport>();
                if (utp != null) utp.SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
                nm.StartHost();
                Next(1);
                break;
            case 1:   // wait for the city
                if (CityGenerator.Instance == null || !CityGenerator.Instance.HasCity || night == null) { if (T > 60) Stop(); return; }
                if (T < 5) return;
                Sample("briefing");
                night.StartRun();
                Next(2);
                break;
            case 2:   // run for a bit
                if (T < 10) return;
                Sample($"run c{_cycle}");
                if (_cycle >= Cycles) { Stop(); return; }
                night.ServerSetPhase(NightPhase.Briefing);
                Next(3);
                break;
            case 3:   // reroll the city (new theme) and start again
                if (T < 1) return;
                night.RerollCity(true);
                _cycle++;
                Next(4);
                break;
            case 4:
                if (T < 8) return;
                Sample($"reroll c{_cycle}");
                night.StartRun();
                Next(2);
                break;
        }
    }
}
