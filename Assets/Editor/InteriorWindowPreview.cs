using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// BarCrawl → City → Preview Window Interiors: windows and shopfronts of a real city from where players see them, in
/// Logs/win_*.png (edit mode, about 10 s). flats = two storeys close up, ground = a home at street level square on and at a
/// slant, shop / bar = the furnished rooms behind the glass.
/// </summary>
static class InteriorWindowPreview
{
    [MenuItem("BarCrawl/City/Preview Window Interiors")]
    static void Render()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var go = new GameObject("Window preview") { hideFlags = HideFlags.HideAndDontSave };
        var gen = go.AddComponent<CityGenerator>();
        CityLayout layout = null;
        void Capture(CityLayout built) => layout = built;
        CityLayout.Built += Capture;
        try
        {
            var so = new SerializedObject(gen);
            so.FindProperty("hideObjectNames").arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
            for (int theme = 0; theme < gen.ThemeCount; theme++)
            {
                gen.Generate(12345 + theme, theme, 7);
                int shops = 0, homes = 0;
                foreach (var f in layout.frontages)
                {
                    if (!f.usable || f.isMeeting || f.isHome || f.width < 5f) continue;
                    Vector3 side = Vector3.Cross(Vector3.up, f.normal);
                    bool shop = false;
                    foreach (var l in go.GetComponentsInChildren<Light>()) if (l.name == "ShopLight" && (l.transform.position - layout.World(f.front + f.normal * .9f)).magnitude < f.width * .4f) shop = true;
                    if (f.isBar && f.barIndex < 2) Pair($"bar{f.barIndex}", f, side);
                    else if (shop && shops < 4) Pair($"shop{shops++}", f, side);
                    else if (!shop && !f.isBar && !f.boundary && homes < 3) { Pair($"ground{homes}", f, side); Eye($"flats{homes++}", f, side, 7f, 2f, 7.2f, 6.4f); }
                }
                void Pair(string name, CityLayout.Frontage f, Vector3 side) { Eye(name + "a", f, side, 3.4f, .3f, 1.7f, 1.6f); Eye(name + "b", f, side, 2.2f, 3.2f, 1.7f, 1.55f); }
                void Eye(string name, CityLayout.Frontage f, Vector3 side, float away, float along, float height, float look)
                {
                    Vector3 eye = layout.World(f.front + f.normal * away + side * along) + Vector3.up * height, at = layout.World(f.front) + Vector3.up * look;
                    Shot($"Logs/win_{theme}_{name}.png", eye, at);
                }
            }
            Debug.Log("InteriorWindowPreview: done");
        }
        finally { CityLayout.Built -= Capture; gen.Clear(); Object.DestroyImmediate(go); }
    }

    static void Shot(string file, Vector3 eye, Vector3 at)
    {
        var cam = new GameObject("Cam") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Camera>();
        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
        cam.fieldOfView = 62f; cam.nearClipPlane = .05f; cam.farClipPlane = 300f;
        var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        var req = new RenderPipeline.StandardRequest { destination = rt };
        if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req); else cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
        File.WriteAllBytes(file, tex.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null;
        Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(cam.gameObject);
    }
}
