using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// BarCrawl → City → Create Theme Assets: saves the built-in CityTheme presets to
/// Assets/Resources/Cities (CityGenerator loads every theme there; existing assets are kept).
/// BarCrawl → City → Preview Cities: generates each theme in edit mode (not saved into the scene)
/// and renders Logs/city_&lt;theme&gt;_top.png / _street.png / _bar.png, with a report in Logs/CityPreview.txt.
/// Both run once automatically (per Version).
/// </summary>
[InitializeOnLoad]
public static class CityPreview
{
    const string Version = "19";
    const string Stamp = "Library/CityPreview.version";
    const string ThemeDir = "Assets/Resources/Cities";

    static CityPreview()
    {
        EditorApplication.delayCall += AutoRun;
        EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += AutoRun; };
    }

    static void AutoRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        if (File.Exists(Stamp) && File.ReadAllText(Stamp) == Version) return;
        File.WriteAllText(Stamp, Version);
        CreateThemeAssets();
        PreviewMenu();
    }

    [MenuItem("BarCrawl/City/Create Theme Assets")]
    public static void CreateThemeAssets()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(ThemeDir)) AssetDatabase.CreateFolder("Assets/Resources", "Cities");
        foreach (var t in CityTheme.BuiltInPresets())
        {
            string path = $"{ThemeDir}/{t.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<CityTheme>(path);
            if (existing != null)
            {
                // Keep hand-tuned assets, unless they predate the current presets.
                if (existing.presetVersion < CityTheme.PresetVersion)
                {
                    string keepName = existing.name;
                    EditorUtility.CopySerialized(t, existing);
                    existing.name = keepName;
                    EditorUtility.SetDirty(existing);
                    Debug.Log($"CityPreview: refreshed {path} from the built-in preset");
                }
                Object.DestroyImmediate(t);
                continue;
            }
            AssetDatabase.CreateAsset(t, path);
        }
        AssetDatabase.SaveAssets();
    }

    [MenuItem("BarCrawl/City/Preview Cities")]
    public static void PreviewMenu()
    {
        var log = new StringBuilder("CityPreview\n");
        var go = new GameObject("CityPreview (temp)") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var gen = go.AddComponent<CityGenerator>();
            var so = new SerializedObject(gen);
            so.FindProperty("hideObjectNames").arraySize = 0; // leave the hand-built street alone
            so.ApplyModifiedPropertiesWithoutUndo();

            for (int i = 0; i < gen.ThemeCount; i++)
            {
                gen.Generate(12345 + i, i, 7);
                string key = gen.Theme.name.ToLowerInvariant();
                log.AppendLine("  " + gen.LastReport);
                var b = gen.WorldBounds;
                Vector3 aerial = b.center + new Vector3(-b.extents.x - 25f, 75f, -b.extents.z - 25f);
                Shot($"city_{key}_aerial", aerial, Quaternion.LookRotation(b.center - aerial), false, 0f, 1280, 720, true);
                Shot($"city_{key}_top", b.center + Vector3.up * 200f, Quaternion.Euler(90f, 0f, 0f), true, Mathf.Max(b.extents.x, b.extents.z) + 4f, 1000, 1000, true);
                if (gen.SpawnPoints.Count > 1)
                {
                    var sp = gen.SpawnPoints[1];
                    Shot($"city_{key}_street", sp.position + Vector3.up * 1.2f - sp.forward * 3f, Quaternion.LookRotation(sp.forward + Vector3.down * 0.05f), false, 0f, 1280, 720, false);
                    Shot($"city_{key}_up", sp.position + Vector3.up * 0.6f - sp.forward * 2f, Quaternion.LookRotation(sp.forward + Vector3.up * 0.45f), false, 0f, 1280, 720, false);
                }
                if (gen.Bars.Count > 0)
                {
                    var bar = gen.Bars[0].transform;
                    Vector3 eye = bar.position + bar.forward * 7f + bar.right * 3f + Vector3.up * 0.8f;
                    Shot($"city_{key}_bar", eye, Quaternion.LookRotation(bar.position + Vector3.up * 2f - eye), false, 0f, 1280, 720, false);
                }
                if (gen.MeetingOrderPoint != null)
                {
                    // Inside the meeting bar, from near the door, looking at the bartender and the menu.
                    var op = gen.MeetingOrderPoint;
                    Vector3 eye = op.position + op.forward * 2.6f + op.right * 0.6f + Vector3.up * 0.55f;
                    Shot($"city_{key}_meeting", eye, Quaternion.LookRotation(op.position - op.forward * 1.6f + Vector3.up * 0.7f - eye), false, 0f, 1280, 720, false);
                    Vector3 menuEye = op.position + Vector3.up * 0.6f;
                    Shot($"city_{key}_menu", menuEye, Quaternion.LookRotation(op.position - op.forward * 2f + Vector3.up * 1.5f - menuEye), false, 0f, 1280, 720, false);
                    if (gen.MeetingDoor != null)
                    {
                        // Close-up of the upper-floor windows (interior shader) and the bar's front windows.
                        var door = gen.MeetingDoor.position;
                        Vector3 wEye = door + op.forward * 5f + op.right * 2f + Vector3.up * 2.5f;
                        Shot($"city_{key}_windows", wEye, Quaternion.LookRotation(door + Vector3.up * 5.5f - op.right * 1.5f - wEye), false, 0f, 1280, 720, false);
                    }
                }
                if (gen.Home != null)
                    log.AppendLine($"    home at {gen.Home.position}, spawn at {gen.SpawnPoints[0].position}, distance {(gen.Home.position - gen.SpawnPoints[0].position).magnitude:0} m");
            }
            gen.Clear();
            log.AppendLine("Snapshots: Logs/city_<theme>_top.png, _street.png, _bar.png");
        }
        catch (System.Exception e) { log.AppendLine("FAILED: " + e); }
        finally { Object.DestroyImmediate(go); }

        Debug.Log(log.ToString());
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/CityPreview.txt", log.ToString());
    }

    static void Shot(string file, Vector3 pos, Quaternion rot, bool ortho, float orthoSize, int w, int h, bool brighten)
    {
        var go = new GameObject("SnapshotCam") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.transform.SetPositionAndRotation(pos, rot);
        cam.orthographic = ortho;
        cam.orthographicSize = orthoSize;
        cam.fieldOfView = 60f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 500f;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;

        var oldMode = RenderSettings.ambientMode;
        var oldColor = RenderSettings.ambientLight;
        bool oldFog = RenderSettings.fog;
        GameObject sun = null;
        if (brighten)
        {
            // Ambient changes don't reliably reach URP in edit mode: light the top view with a temporary sun.
            sun = new GameObject("SnapshotSun") { hideFlags = HideFlags.HideAndDontSave };
            sun.transform.rotation = Quaternion.Euler(55f, 35f, 0f);
            var l = sun.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = 1.4f;
            l.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);
            RenderSettings.fog = false;
        }
        try
        {
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            File.WriteAllBytes($"Logs/{file}.png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
        finally
        {
            if (brighten)
            {
                RenderSettings.ambientMode = oldMode;
                RenderSettings.ambientLight = oldColor;
                RenderSettings.fog = oldFog;
            }
            if (sun != null) Object.DestroyImmediate(sun);
            RenderTexture.active = null;
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
        }
    }
}
