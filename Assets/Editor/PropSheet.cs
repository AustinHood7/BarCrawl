using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// BarCrawl → City → Painted Prop Sheet: contact sheets of the painted models (ArtSource/PaintedWorld) with the game's
/// own materials, in Logs/props_*.png. Edit mode, about 5 s. Look at them after changing a model or the shader.
/// </summary>
public static class PropSheet
{
    [MenuItem("BarCrawl/City/Painted Prop Sheet")]
    public static void Run()
    {
        Directory.CreateDirectory("Logs");
        Sheet("dive", "Interior", n => n.StartsWith("Int_P") && Resources.Load<GameObject>("CityProps/Interior/" + n) && Painted("Interior/" + n), 6);
        Sheet("cars", "Cars", _ => true, 3);
        Sheet("facade", "Facade", n => !n.EndsWith("_Lite"), 6); Sheet("facade_lite", "Facade", n => n.EndsWith("_Lite"), 5);
        Sheet("street", "Painted", n => !n.StartsWith("A_"), 6); Sheet("areas", "Painted", n => n.StartsWith("A_"), 8);
        Debug.Log("PropSheet: done");
    }

    static bool Painted(string key) => Resources.Load<GameObject>("CityProps/" + key).GetComponentInChildren<Renderer>()
        .sharedMaterials.Any(m => m && m.name.StartsWith("Painted"));

    static Material Tint(string slot) => PaintedLook.Slot(slot) ?? slot switch
    {
        "Paint" => PaintedLook.Make(slot, new Color(.20f, .42f, .45f), .5f, vertexPaint: true),
        "Trim" => PaintedLook.Make(slot, new Color(.55f, .50f, .42f), .2f, vertexPaint: true),
        "Shutter" => PaintedLook.Make(slot, new Color(.12f, .28f, .22f), .2f, vertexPaint: true),
        "Fabric" => PaintedLook.Make(slot, new Color(.5f, .12f, .1f), .1f, vertexPaint: true),
        "Glass" => PaintedLook.Make(slot, new Color(.9f, .65f, .3f), .8f, new Color(.7f, .45f, .16f)),
        "TailLight" => PaintedLook.Make(slot, Color.red, .5f, Color.red),
        _ => PaintedLook.Make(slot, Color.gray, .3f),
    };

    static void Sheet(string file, string folder, System.Func<string, bool> pick, int cols)
    {
        var models = Resources.LoadAll<GameObject>("CityProps/" + folder).Where(g => pick(g.name)).OrderBy(g => g.name).ToList();
        if (models.Count == 0) return;
        const int S = 400;
        int rows = (models.Count + cols - 1) / cols;
        var sheet = new Texture2D(cols * S, rows * S, TextureFormat.RGB24, false);
        var root = new GameObject("PropSheet") { hideFlags = HideFlags.HideAndDontSave };
        root.transform.position = Vector3.down * 900f;
        Light L(Vector3 euler, Color c, float i)
        {
            var go = new GameObject("L") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(root.transform, false); go.transform.rotation = Quaternion.Euler(euler);
            var l = go.AddComponent<Light>(); l.type = LightType.Directional; l.color = c; l.intensity = i; return l;
        }
        L(new Vector3(38, 215, 0), new Color(1f, .93f, .82f), 1.5f); L(new Vector3(15, 120, 0), new Color(.6f, .72f, 1f), .5f); L(new Vector3(-30, 180, 0), new Color(1f, .8f, .6f), .3f);
        var cam = new GameObject("Cam") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Camera>();
        cam.transform.SetParent(root.transform, false);
        cam.fieldOfView = 24; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.23f, .24f, .28f); cam.farClipPlane = 200;
        var rt = new RenderTexture(S, S, 24); cam.targetTexture = rt;
        bool fog = RenderSettings.fog; RenderSettings.fog = false;
        var tints = new System.Collections.Generic.Dictionary<string, Material>();
        try
        {
            for (int i = 0; i < models.Count; i++)
            {
                var go = Object.Instantiate(models[i], root.transform, false);
                go.hideFlags = HideFlags.HideAndDontSave;
                var b = new Bounds(); bool first = true;
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    r.sharedMaterials = r.sharedMaterials.Select(m => { var s = CityPropLibrary.Slot(m); if (!tints.TryGetValue(s, out var t)) tints[s] = t = Tint(s); return t; }).ToArray();
                    if (first) b = r.bounds; else b.Encapsulate(r.bounds); first = false;
                }
                var dir = new Vector3(.55f, .38f, 1f).normalized;
                cam.transform.position = b.center + dir * (b.extents.magnitude / Mathf.Sin(12f * Mathf.Deg2Rad) * .93f);
                cam.transform.LookAt(b.center);
                var req = new RenderPipeline.StandardRequest { destination = rt };
                RenderPipeline.SubmitRenderRequest(cam, req);
                RenderTexture.active = rt;
                sheet.ReadPixels(new Rect(0, 0, S, S), i % cols * S, (rows - 1 - i / cols) * S);
                Object.DestroyImmediate(go);
            }
            sheet.Apply();
            File.WriteAllBytes($"Logs/props_{file}.png", sheet.EncodeToPNG());
        }
        finally
        {
            RenderSettings.fog = fog; RenderTexture.active = null; cam.targetTexture = null; rt.Release();
            Object.DestroyImmediate(rt); Object.DestroyImmediate(sheet); Object.DestroyImmediate(root);
            foreach (var t in tints.Values) if (t && !(PaintedLook.Slot(t.name) == t)) Object.DestroyImmediate(t);
        }
    }
}
