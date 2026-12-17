using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// BarCrawl > Apply Graphics Quality
///
/// Anti-aliasing (the project shipped with none, so every edge was jagged):
///   • 4x MSAA on the active URP asset (geometry edges: buildings, poles, characters);
///   • SMAA High on every camera in the open scenes (thin/sub-pixel detail and shader edges).
/// Saves a scene only if it had no unsaved changes before, so nothing of yours gets saved with it.
/// Runs once by itself per Version (in edit mode). Report: Logs/GraphicsQuality.txt.
/// </summary>
[InitializeOnLoad]
public static class GraphicsQualitySetup
{
    const string Version = "1";
    const int Msaa = 4;

    static GraphicsQualitySetup()
    {
        EditorApplication.delayCall += AutoRun;
        EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += AutoRun; };
    }

    static void AutoRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        const string stamp = "Library/GraphicsQualitySetup.version";
        if (File.Exists(stamp) && File.ReadAllText(stamp) == Version) return;
        File.WriteAllText(stamp, Version);
        Apply();
    }

    [MenuItem("BarCrawl/Apply Graphics Quality")]
    public static void Apply()
    {
        var log = new StringBuilder("GraphicsQuality\n");
        try
        {
            // Every URP asset in use (graphics default + each quality level).
            var assets = new System.Collections.Generic.HashSet<UniversalRenderPipelineAsset>();
            if (UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset d) assets.Add(d);
            for (int i = 0; i < QualitySettings.names.Length; i++)
                if (QualitySettings.GetRenderPipelineAssetAt(i) is UniversalRenderPipelineAsset q) assets.Add(q);
            foreach (var a in assets)
            {
                log.AppendLine($"  {a.name}: MSAA {a.msaaSampleCount}x -> {Msaa}x");
                a.msaaSampleCount = Msaa;
                EditorUtility.SetDirty(a);
            }
            AssetDatabase.SaveAssets();

            for (int s = 0; s < EditorSceneManager.sceneCount; s++)
            {
                var scene = EditorSceneManager.GetSceneAt(s);
                if (!scene.isLoaded) continue;
                bool wasDirty = scene.isDirty, changed = false;
                foreach (var root in scene.GetRootGameObjects())
                foreach (var cam in root.GetComponentsInChildren<Camera>(true))
                {
                    var data = cam.GetUniversalAdditionalCameraData();
                    if (data.renderType != CameraRenderType.Base) continue;
                    var so = new SerializedObject(data);
                    so.FindProperty("m_Antialiasing").intValue = (int)AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                    so.FindProperty("m_AntialiasingQuality").intValue = (int)AntialiasingQuality.High;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    cam.allowMSAA = true;
                    EditorUtility.SetDirty(cam);
                    changed = true;
                    log.AppendLine($"  {scene.name}/{cam.name}: SMAA High, MSAA allowed");
                }
                if (!changed) continue;
                EditorSceneManager.MarkSceneDirty(scene);
                if (!wasDirty) { EditorSceneManager.SaveScene(scene); log.AppendLine($"  saved {scene.name}"); }
                else log.AppendLine($"  {scene.name} had unsaved changes: not saved (save it yourself)");
            }
        }
        catch (System.Exception e) { log.AppendLine("FAILED: " + e); }
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/GraphicsQuality.txt", log.ToString());
        Debug.Log(log.ToString());
    }
}
