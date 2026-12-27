#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class SpawnCheckBuild
{
    [MenuItem("BarCrawl/Test/Build Four Player Check")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { "Assets/Scenes/Night_Greybox.unity" },
            target = BuildTarget.StandaloneWindows64,
            locationPathName = "Logs/SpawnCheck/Check.exe",
            extraScriptingDefines = new[] { "BARCRAWL_SPAWN_CHECK" },
            options = BuildOptions.Development
        });
        Debug.Log("SpawnCheck build " + report.summary.result);
    }
}
#endif
