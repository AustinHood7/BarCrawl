using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Renders the interior-mapping window shader on a few test panes (different seeds and modes) into
/// Logs/interior_test.png, to tune it without walking the city. BarCrawl → City → Preview Window Interiors.
/// Also runs once whenever <see cref="Version"/> changes.
/// </summary>
[InitializeOnLoad]
static class InteriorWindowPreview
{
    const string Version = "3";
    const string Stamp = "Library/InteriorWindowPreview.version";

    static InteriorWindowPreview()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (File.Exists(Stamp) && File.ReadAllText(Stamp) == Version) return;
            File.WriteAllText(Stamp, Version);
            Render();
        };
    }

    [MenuItem("BarCrawl/City/Preview Window Interiors")]
    static void Render()
    {
        var shader = Resources.Load<Shader>("CityProps/InteriorWindow");
        if (shader == null) { Debug.LogError("InteriorWindowPreview: shader not found"); return; }
        var root = new GameObject("InteriorPreview") { hideFlags = HideFlags.HideAndDontSave };
        var mats = new System.Collections.Generic.List<Material>();
        try
        {
            // Two rows of panes 1.1 x 1.6 m: top = homes (dark, lit, lit, TV, lit, lit), bottom = shops / angled.
            int[] modes = { 0, 1, 1, 2, 1, 1, 3, 4, 1, 2, 3, 1 };
            for (int k = 0; k < modes.Length; k++)
            {
                int col = k % 6, row = k / 6;
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.hideFlags = HideFlags.HideAndDontSave;
                q.transform.SetParent(root.transform, false);
                q.transform.localPosition = new Vector3((col - 2.5f) * 1.5f, 1000f + (row == 0 ? 1.0f : -1.0f), 0f);
                q.transform.localScale = new Vector3(1.1f, 1.6f, 1f);
                q.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // quad faces -Z by default; face the camera at -Z
                var m = new Material(shader);
                m.SetVector("_Override", new Vector4(1f, 0.137f * (k + 1) % 1f, modes[k], 0f));
                if (modes[k] >= 3) m.SetVector("_WinScale", new Vector4(0.7f, 0.62f, 0f, 0f));
                q.GetComponent<MeshRenderer>().sharedMaterial = m;
                mats.Add(m);
            }
            var camGo = new GameObject("Cam") { hideFlags = HideFlags.HideAndDontSave };
            camGo.transform.SetParent(root.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(1.2f, 1000.3f, 5.2f);
            cam.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 1000f, 0f) - cam.transform.position);
            cam.fieldOfView = 55f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.06f, 0.06f);
            var rt = new RenderTexture(1400, 760, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory("Logs");
            File.WriteAllBytes("Logs/interior_test.png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Debug.Log("InteriorWindowPreview: wrote Logs/interior_test.png");
        }
        finally
        {
            Object.DestroyImmediate(root);
            foreach (var m in mats) Object.DestroyImmediate(m);
        }
    }
}
