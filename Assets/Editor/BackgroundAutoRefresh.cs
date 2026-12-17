using System;
using Process = System.Diagnostics.Process;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

/// <summary>
/// Unity's own Auto Refresh only notices changed files when the editor window gains focus. This watches
/// the Assets folder and refreshes while the editor is in the background too, so code and models written
/// by external tools (other editors, Blender exports, AI sessions) import and compile without clicking
/// into Unity. Waits for writes to settle, never refreshes in Play mode (it catches up after), and does
/// nothing while the editor is focused (Unity handles that itself).
/// In the background Windows lets the editor idle, so its update loop barely runs and a change could sit
/// unnoticed until you clicked back in. While a change is pending, a timer thread posts an empty window
/// message (WM_NULL) to the editor's main window, which wakes the loop for one tick so the refresh happens.
/// Toggle: BarCrawl → Auto Refresh In Background (saved per machine in EditorPrefs).
/// </summary>
[InitializeOnLoad]
static class BackgroundAutoRefresh
{
    const string PrefKey = "BarCrawl.BackgroundAutoRefresh";
    const string MenuPath = "BarCrawl/Auto Refresh In Background";
    const double SettleSeconds = 1.5;

    static FileSystemWatcher _watcher;
    static readonly object _lock = new();
    static bool _pending;
    static DateTime _lastChange;
    static System.Threading.Timer _waker;
    static IntPtr _hwnd;

#if UNITY_EDITOR_WIN
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
#endif

    static bool Enabled
    {
        get => EditorPrefs.GetBool(PrefKey, true);
        set => EditorPrefs.SetBool(PrefKey, value);
    }

    static BackgroundAutoRefresh()
    {
        if (Enabled) Start();
        // Files written during the last compile / domain reload had no watcher (or one that was torn down
        // with its queue): check once after every reload. A refresh with nothing new is cheap and compiles nothing.
        lock (_lock) { _pending = true; _lastChange = DateTime.UtcNow; }
        EditorApplication.update += Tick;
        AssemblyReloadEvents.beforeAssemblyReload += Stop;
        EditorApplication.quitting += Stop;
    }

    [MenuItem(MenuPath)]
    static void Toggle()
    {
        Enabled = !Enabled;
        if (Enabled) Start(); else Stop();
        Debug.Log($"BackgroundAutoRefresh: {(Enabled ? "on" : "off")}");
    }

    [MenuItem(MenuPath, true)]
    static bool ToggleValidate()
    {
        Menu.SetChecked(MenuPath, Enabled);
        return true;
    }

    static void Start()
    {
        if (_watcher != null) return;
        try
        {
            _watcher = new FileSystemWatcher(Application.dataPath)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            _watcher.Changed += OnFsEvent;
            _watcher.Created += OnFsEvent;
            _watcher.Deleted += OnFsEvent;
            _watcher.Renamed += (s, e) => OnFsEvent(s, e);
            _watcher.EnableRaisingEvents = true;
            _hwnd = Process.GetCurrentProcess().MainWindowHandle;   // main thread, so it's safe to ask here
            _waker = new System.Threading.Timer(_ => Wake(), null, 500, 500);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"BackgroundAutoRefresh: can't watch Assets ({e.Message})");
            _watcher = null;
        }
    }

    static void Stop()
    {
        _waker?.Dispose();
        _waker = null;
        if (_watcher == null) return;
        _watcher.EnableRaisingEvents = false;
        _watcher.Dispose();
        _watcher = null;
    }

    // Runs on a thread-pool thread: only record that something changed.
    static void OnFsEvent(object sender, FileSystemEventArgs e)
    {
        string path = e.FullPath;
        if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) || path.EndsWith("~") ||
            path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(path).StartsWith("."))
            return;
        lock (_lock) { _pending = true; _lastChange = DateTime.UtcNow; }
    }

    // Timer thread: while a change is waiting, nudge the (possibly idle, unfocused) editor so Tick runs.
    static void Wake()
    {
        bool pending;
        lock (_lock) pending = _pending;
        if (!pending || _hwnd == IntPtr.Zero) return;
#if UNITY_EDITOR_WIN
        PostMessage(_hwnd, 0x0000 /* WM_NULL */, IntPtr.Zero, IntPtr.Zero);
#endif
    }

    static void Tick()
    {
        if (_hwnd == IntPtr.Zero && _watcher != null) _hwnd = Process.GetCurrentProcess().MainWindowHandle;
        bool pending; DateTime last;
        lock (_lock) { pending = _pending; last = _lastChange; }
        if (!pending || !Enabled) return;
        if ((DateTime.UtcNow - last).TotalSeconds < SettleSeconds) return;      // still being written
        if (InternalEditorUtility.isApplicationActive) { Clear(); return; }      // focused: Unity refreshes itself
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        Clear();
        AssetDatabase.Refresh();
    }

    static void Clear() { lock (_lock) _pending = false; }
}
