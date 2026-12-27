using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// BarCrawl → City → Preview Dressing: generates one city per theme in edit mode (not saved) and
/// renders street-level shots of CityDressing's work: an inner intersection, a mid-block sidewalk,
/// an alley, a park and a construction site → Logs/dressing_&lt;theme&gt;_*.png. Runs once per Version.
/// </summary>
[InitializeOnLoad]
public static class DressingPreview
{
    const string Version = "4";
    const string Stamp = "Library/DressingPreview.version";

    static DressingPreview()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            if (File.Exists(Stamp) && File.ReadAllText(Stamp) == Version) return;
            File.WriteAllText(Stamp, Version);
            Run();
        };
    }

    static CityLayout _last;

    [MenuItem("BarCrawl/City/Preview Dressing")]
    public static void Run()
    {
        var go = new GameObject("DressingPreview (temp)") { hideFlags = HideFlags.HideAndDontSave };
        CityLayout.Built += Capture;
        var log = new System.Text.StringBuilder("DressingPreview\n");
        try
        {
            var gen = go.AddComponent<CityGenerator>();
            var so = new SerializedObject(gen);
            so.FindProperty("hideObjectNames").arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
            for (int t = 0; t < gen.ThemeCount; t++)
            {
                _last = null;
                gen.Generate(777 + t, t, 7);
                if (_last == null) { log.AppendLine("  no layout (hook missing?)"); continue; }
                var L = _last;
                string key = gen.Theme.name.ToLowerInvariant();
                Vector3 o = L.root.position;
                float h = L.sidewalkHeight;

                // Inner intersection, from a corner.
                Vector3 ix = o + new Vector3(L.xs[1], 0f, L.zs[1]);
                Shot($"dressing_{key}_intersection", ix + new Vector3(-16f, 2.2f, 1.8f), ix + new Vector3(0f, 1.5f, 0f));

                // Mid-block sidewalk, looking along it.
                if (L.blocks.Count > 5)
                {
                    var b = L.blocks[5];
                    Vector3 side = o + b.center + Vector3.forward * (b.size.y * 0.5f + L.sidewalkWidth * 0.5f) + Vector3.up * (h + 1.7f);
                    Shot($"dressing_{key}_sidewalk", side + Vector3.left * 12f, side + Vector3.right * 6f + Vector3.down * 1f);
                }
                foreach (var b in L.blocks)
                    if (b.hasAlley)
                    {
                        Vector3 a = o + b.center + Vector3.up * (h + 1.7f);
                        Shot($"dressing_{key}_alley", a - b.alleyDir * (b.HalfAlong(b.alleyDir) + 1f), a + b.alleyDir * 4f);
                        break;
                    }
                foreach (var b in L.blocks)
                    if (b.kind == CityLayout.BlockKind.Park)
                    {
                        Vector3 c = o + b.center;
                        Shot($"dressing_{key}_park", c + new Vector3(-b.size.x * 0.5f - 2f, 3f, -b.size.y * 0.5f - 2f), c + Vector3.up);
                        break;
                    }
                var dressing = L.root.Find("Dressing");
                if (dressing != null)
                {
                    var sc = FindChild(dressing, "Scaffolding");
                    if (sc != null)
                        Shot($"dressing_{key}_construction", sc.position + sc.forward * 9f + sc.right * 4f + Vector3.up * 2f, sc.position + Vector3.up * 1.5f);
                    var sub = FindChild(dressing, "SubwayEntrance");
                    if (sub != null)
                        Shot($"dressing_{key}_subway", sub.position + sub.forward * 4.5f + sub.right * 3.5f + Vector3.up * 1.9f, sub.position + Vector3.up * 0.6f);
                    log.AppendLine($"  {gen.Theme.displayName}: {dressing.childCount} dressing objects, subway entrance {(sub != null ? "yes" : "no")}");
                }
                // Landmarks (generator): the deco tower, billboard square, elevated line, park arch.
                var tower = FindDeep(L.root, "DecoTower");
                if (tower != null)
                {
                    Vector3 tp = tower.position;
                    Shot($"dressing_{key}_landmark", tp + new Vector3(-55f, 2f, -60f), tp + Vector3.up * 70f);
                    Shot($"dressing_{key}_skyline", tp + new Vector3(-140f, 60f, -150f), tp + Vector3.up * 40f);
                }
                var glow = FindDeep(L.root, "ScreenGlow");
                if (glow != null)
                {
                    Vector3 sq = glow.parent.GetChild(0).position, sq2 = glow.parent.GetChild(2).position;
                    Vector3 mid = (sq + sq2) * 0.5f; mid.y = o.y;
                    Shot($"dressing_{key}_billboards", mid + new Vector3(-22f, 1.8f, -6f), mid + Vector3.up * 12f);
                }
                var col = FindDeep(L.root, "Column");
                if (col != null)
                    Shot($"dressing_{key}_elevated", col.position + new Vector3(5f, 1.8f, -14f), col.position + new Vector3(-2f, 5f, 12f));
                var arch = FindDeep(L.root, "ArchSpan");
                if (arch != null)
                    Shot($"dressing_{key}_arch", arch.position + new Vector3(3f, -6f, -16f), arch.position + Vector3.down * 3f);
                log.AppendLine($"    landmarks: tower {tower != null}, billboards {glow != null}, elevated {col != null}, arch {arch != null}");
            }
        }
        catch (System.Exception e) { log.AppendLine("FAILED: " + e); }
        finally
        {
            CityLayout.Built -= Capture;
            _last = null;
            if (go.TryGetComponent<CityGenerator>(out var gen)) gen.Clear();
            Object.DestroyImmediate(go);
        }
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/DressingPreview.txt", log.ToString());
        Debug.Log(log.ToString());
    }

    static void Capture(CityLayout l) => _last = l;

    static Transform FindDeep(Transform parent, string name)
    {
        foreach (Transform c in parent)
        {
            if (c.name == name) return c;
            var r = FindDeep(c, name);
            if (r != null) return r;
        }
        return null;
    }

    static Transform FindChild(Transform parent, string name)
    {
        foreach (Transform c in parent) if (c.name == name) return c;
        return null;
    }

    static void Shot(string file, Vector3 eye, Vector3 target)
    {
        var go = new GameObject("SnapshotCam") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
        cam.fieldOfView = 65f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 300f;
        var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        try
        {
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            File.WriteAllBytes($"Logs/{file}.png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
        finally
        {
            RenderTexture.active = null;
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
        }
    }
}
