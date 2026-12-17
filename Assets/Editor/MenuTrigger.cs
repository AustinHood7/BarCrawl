using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Runs a menu item named in <c>Temp/BarCrawl.run</c> (one menu path per file), then deletes the file. Lets an
/// external tool start a play test (e.g. "BarCrawl/Test/Pedestrian Play Test") without focusing the editor or an
/// MCP connection; BackgroundAutoRefresh keeps the editor ticking while it's in the background.
/// </summary>
[InitializeOnLoad]
static class MenuTrigger
{
    const string Path = "Temp/BarCrawl.run";
    static double _next;

    static MenuTrigger() => EditorApplication.update += Poll;

    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < _next) return;
        _next = EditorApplication.timeSinceStartup + 1.0;
        if (!File.Exists(Path) || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        string item = File.ReadAllText(Path).Trim();
        File.Delete(Path);
        if (string.IsNullOrEmpty(item)) return;
        bool ok = EditorApplication.ExecuteMenuItem(item);
        Debug.Log($"MenuTrigger: {item} → {(ok ? "started" : "no such menu item")}");
    }
}
