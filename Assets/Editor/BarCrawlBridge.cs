using UnityEditor;
using UnityEngine;

// Explicit opt-in only. Let the installed Unity MCP package own startup and reconnection.
internal static class BarCrawlBridge
{
    [MenuItem("BarCrawl/Tools/Enable Local Unity MCP")]
    static void Enable()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) {
            Debug.LogWarning("Exit Play Mode before connecting Unity MCP.");
            return;
        }
        EditorPrefs.SetString("MCPForUnity.HttpTransportScope", "local");
        EditorPrefs.SetString("MCPForUnity.HttpUrl", "http://127.0.0.1:8080");
        EditorPrefs.SetBool("MCPForUnity.UseHttpTransport", true);
        EditorPrefs.SetBool("MCPForUnity.AutoStartOnLoad", true);
        SessionState.EraseBool("HttpAutoStartHandler.SessionInitialized");
        EditorUtility.RequestScriptReload();
    }
}
