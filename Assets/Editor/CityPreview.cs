using System.Linq;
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
            log.AppendLine("Snapshots: Logs/city_<theme>_top.png, _street.png, _bar.png");
        }
        catch (System.Exception e) { log.AppendLine("FAILED: " + e); }
        finally
        {
            if (go.TryGetComponent<CityGenerator>(out var gen)) gen.Clear();
            Object.DestroyImmediate(go);
        }

        Debug.Log(log.ToString());
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/CityPreview.txt", log.ToString());
    }

    /// <summary>Every crawl bar of a few cities, from the street and from the door (Logs/bar_*.png), and whether you can walk in and order.</summary>
    [MenuItem("BarCrawl/City/Preview Bars")]
    public static void PreviewBars()
    {
        Directory.CreateDirectory("Logs");
        var log = new StringBuilder();
        var go = new GameObject("Bar preview") { hideFlags = HideFlags.HideAndDontSave };
        var gen = go.AddComponent<CityGenerator>();
        int errors = 0, seen = 0;
        try
        {
            var so = new SerializedObject(gen);
            so.FindProperty("hideObjectNames").arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
            var shot = new System.Collections.Generic.HashSet<BarKind>();
            for (int seed = 500; seed < 512; seed++)
            {
                gen.Generate(seed, seed % gen.ThemeCount, 8);
                Physics.SyncTransforms();
                foreach (var bar in gen.Bars)
                {
                    seen++;
                    var c = BarConcept.At(seed, bar.Index);
                    var order = bar.OrderPoint;
                    Vector3 door = bar.transform.position, counter = order.position;
                    string problem = order == bar.transform ? "no order point" : Walk(door, counter, bar.transform.forward);
                    if (bar.Shelf == null || bar.Shelf.Count != 6) problem += " shelf";
                    if (problem != "") errors++;
                    log.AppendLine($"{seed} {gen.Theme.name} #{bar.Index} {c.Kind} {c.Night} '{bar.BarName}' [{string.Join(",", c.Menu)}] [{string.Join(",", c.Goods)}] {(problem == "" ? "ok" : "PROBLEM " + problem)}");
                    if (seed >= 503 || !shot.Add(c.Kind)) continue;
                    string key = $"bar_{c.Kind}";
                    Vector3 f = bar.transform.forward, up = Vector3.up;
                    Vector3 street = door + f * 6.5f + bar.transform.right * 2.6f + up * .5f;
                    Shot(key + "_street", street, Quaternion.LookRotation(door + up * 1.3f - street), false, 0f, 960, 600, false);
                    Vector3 eye = door - f * 1.75f + up * .4f, to = counter + up * .35f;
                    Shot(key + "_in", eye, Quaternion.LookRotation(to - eye), false, 0f, 960, 600, false);
                    Vector3 at = counter + up * .62f;
                    Shot(key + "_shelf", at + order.forward * .35f, Quaternion.LookRotation(bar.Shelf.transform.position - up * .15f - at), false, 0f, 960, 600, false);
                    Vector3 back = counter - f * .2f + up * .6f + order.forward * .2f;
                    Shot(key + "_back", back, Quaternion.LookRotation(door - f * 2f - up * .1f - back), false, 0f, 960, 600, false);
                }
            }
        }
        catch (System.Exception e) { errors++; log.AppendLine("FAILED: " + e); }
        finally { gen.Clear(); Object.DestroyImmediate(go); }
        log.AppendLine($"Finished: {seen} bars, {errors} errors");
        File.WriteAllText("Logs/bar_preview.txt", log.ToString());
    }

    /// <summary>Can a player get from the door to the counter? Breadth-first over a 0.2 m grid with the player's capsule.</summary>
    static string Walk(Vector3 door, Vector3 counter, Vector3 street)
    {
        const float step = .2f, r = .36f;
        bool Free(Vector3 p) => !Physics.CheckCapsule(new Vector3(p.x, counter.y - .5f, p.z), new Vector3(p.x, counter.y + .5f, p.z), r, ~0, QueryTriggerInteraction.Ignore);
        var open = new System.Collections.Generic.Queue<Vector2Int>();
        var done = new System.Collections.Generic.HashSet<Vector2Int> { Vector2Int.zero };
        open.Enqueue(Vector2Int.zero);
        while (open.Count > 0 && done.Count < 6000)
        {
            var c = open.Dequeue();
            Vector3 p = door + new Vector3(c.x * step, 0f, c.y * step);
            if (new Vector2(p.x - counter.x, p.z - counter.z).magnitude < .3f) return "";
            foreach (var d in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
                if (done.Add(c + d) && Vector3.Dot(new Vector3((c + d).x, 0f, (c + d).y) * step, street) < .6f && Free(door + new Vector3((c + d).x * step, 0f, (c + d).y * step))) open.Enqueue(c + d);
        }
        float best = 99f; Vector3 near = door;
        foreach (var c in done)
        {
            Vector3 p = door + new Vector3(c.x * step, 0f, c.y * step);
            float d = new Vector2(p.x - counter.x, p.z - counter.z).magnitude;
            if (d < best && Free(p)) { best = d; near = p; }
        }
        string by = "";
        foreach (var hit in Physics.OverlapCapsule(new Vector3(counter.x, counter.y - .5f, counter.z), new Vector3(counter.x, counter.y + .5f, counter.z), r, ~0, QueryTriggerInteraction.Ignore)) by += " " + hit.name + hit.bounds.size;
        Vector3 on = near + (counter - near).normalized * .25f;
        foreach (var hit in Physics.OverlapCapsule(new Vector3(on.x, counter.y - .5f, on.z), new Vector3(on.x, counter.y + .5f, on.z), r, ~0, QueryTriggerInteraction.Ignore)) by += " / " + hit.name + hit.bounds.size;
        return $"blocked {best:0.0} m short:{by}";
    }

    /// <summary>One bright picture of every special area, over as many seeds as it takes: Logs/area_*.png.</summary>
    [MenuItem("BarCrawl/City/Preview Areas")]
    public static void PreviewAreas()
    {
        var go = new GameObject("Area preview") { hideFlags = HideFlags.HideAndDontSave };
        CityLayout layout = null;
        void Capture(CityLayout built) => layout = built;
        CityLayout.Built += Capture;
        var done = new System.Collections.Generic.HashSet<string>();
        var gen = go.AddComponent<CityGenerator>();
        try
        {
            var so = new SerializedObject(gen);
            so.FindProperty("hideObjectNames").arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
            for (int seed = 300; seed < 306 && done.Count < 13; seed++)
            {
                gen.Generate(seed, seed % gen.ThemeCount, 7);
                foreach (var a in layout.areas)
                {
                    if (!done.Add(a.name)) continue;
                    bool pier = a.name == "The pier", street = a.name is "Night market" or "Block party" or "Roadworks" or "The mews" or "Beer garden";
                    Vector3 look = layout.World(street ? a.spot - a.facing * 2f : a.spot + Vector3.up * .5f), front = street ? layout.WorldDir(a.spot, Mathf.Abs(a.facing.x) > .5f == (a.name != "Roadworks") ? Vector3.forward : Vector3.right) : layout.root.TransformDirection(layout.warp.Along(a.spot, Quaternion.Euler(0f, Mathf.Round(Quaternion.LookRotation(a.facing).eulerAngles.y / 90f) * 90f, 0f) * Vector3.forward));
                    Vector3 eye = look + front * (pier ? 20f : 15f) + Vector3.up * (pier ? 9f : 8f);
                    Shot("area_" + a.name.Replace(" ", ""), eye, Quaternion.LookRotation(look - eye), false, 0f, 1100, 700, true);
                }
            }
        }
        finally { CityLayout.Built -= Capture; gen.Clear(); Object.DestroyImmediate(go); }
        Debug.Log("Area preview: " + string.Join(", ", done));
    }

    [MenuItem("BarCrawl/Test/City Clearances")]
    public static void Clearances()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var host = new GameObject("Clearance test") { hideFlags = HideFlags.HideAndDontSave };
        var gen = host.AddComponent<CityGenerator>();
        var log = new StringBuilder();
        CityLayout layout = null;
        void Capture(CityLayout built) => layout = built;
        CityLayout.Built += Capture;
        int tested = 0;
        int errors = 0, areas = 0, cities = 0, bars = 0, lines = 0;
        try
        {
            var so = new SerializedObject(gen);
            so.FindProperty("hideObjectNames").arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
            foreach (int seed in new[]{12345,12346,12347,24680,7654,1,257,987654})
            for (int theme=0; theme<gen.ThemeCount; theme++)
            {
                gen.Generate(seed,theme,7);
                Physics.SyncTransforms();
                cities++;
                var door = gen.MeetingDoor;
                var root = door.parent.parent.parent;
                void Fail(string message)
                {
                    errors++;
                    log.AppendLine($"{gen.Theme.name} {seed} {message}");
                }
                if (host.transform.childCount != 1 || root.parent != host.transform)
                    Fail("duplicate or detached preview city");
                foreach (var spawn in gen.SpawnPoints)
                {
                    if (Vector3.Distance(door.position,spawn.position)>3) Fail("spawn away from bar");
                    foreach (var col in Physics.OverlapCapsule(spawn.position - Vector3.up*.52f,
                        spawn.position + Vector3.up*.52f,.34f,~0,QueryTriggerInteraction.Ignore))
                        if (col.transform.IsChildOf(root)) Fail($"{spawn.name} inside {Path(col.transform)}");
                }
                void Passage(Vector3 start, Vector3 direction, float distance, string label)
                {
                    // Short straight pieces along the bent street.
                    int n = Mathf.Max(1,Mathf.CeilToInt(distance/4f));
                    for (int i=0; i<n; i++)
                    {
                        Vector3 p = layout.World(start+direction*(distance*i/n)), q = layout.World(start+direction*(distance*(i+1)/n));
                        // An alley only has to leave a way round what stands in it.
                        string what = null;
                        var side = Vector3.Cross(Vector3.up,(q-p).normalized);
                        foreach (float off in label=="alley" ? new[]{0f,-.55f,.55f,-.9f,.9f} : new[]{0f})
                        {
                            what = null;
                            foreach (var b in Physics.OverlapBox((p+q)*.5f+side*off+Vector3.up,new Vector3(.44f,.75f,(q-p).magnitude*.5f),
                                Quaternion.LookRotation(q-p),~0,QueryTriggerInteraction.Ignore))
                                if (b.transform.IsChildOf(root)) what = $"{Path(b.transform)} at {b.bounds.center}";
                            if (what==null) break;
                        }
                        if (what!=null) Fail($"{label} blocked by {what}");
                    }
                }
                foreach (var f in layout.frontages)
                    if (f.isBar || f.isHome || f.isMeeting)
                        Passage(f.front + Vector3.Cross(Vector3.up,f.normal)*f.doorOffset + f.normal*.42f,
                            f.normal, layout.sidewalkWidth-.85f,"door");
                foreach (var b in layout.blocks)
                    if (b.hasAlley)
                    {
                        float half = b.HalfAlong(b.alleyDir)+layout.sidewalkWidth-.6f;
                        Passage(b.center-b.alleyDir*half,b.alleyDir,half*2,"alley");
                    }
                foreach (var a in layout.areas)
                {
                    areas++;
                    var at = layout.World(a.spot);
                    foreach (var b in Physics.OverlapCapsule(at+Vector3.up*.75f,at+Vector3.up*1.6f,.55f,~0,QueryTriggerInteraction.Ignore))
                        if (b.transform.IsChildOf(root)) Fail($"{a.name} encounter spot blocked by {b.name} at {b.bounds.center}");
                    if (!Physics.Raycast(at+Vector3.up*1.5f,Vector3.down,2.2f)) Fail($"{a.name} has no ground");
                }
                var dressing = root.Find("Dressing");
                var special = root.Find("Areas");
                var street = root.Find("StreetProps");
                foreach (var a in root.GetComponentsInChildren<Collider>())
                {
                    if (a.isTrigger || a.bounds.min.y > 2 || a.bounds.max.y < .2f) continue;
                    if (a.name is "Quay" or "FarQuay" or "Pier" or "Building" or "Edge" or "Parapet") continue;
                    if (!a.transform.IsChildOf(dressing) && !a.transform.IsChildOf(street) && !(special && a.transform.IsChildOf(special))
                        && a.name != "StreetLamp" && a.name != "Column" && a.name != "ParkLamp"
                        && a.name != "Bin" && a.name != "Dumpster" && a.name != "Tree" && a.name != "Bench") continue;
                    tested++;
                    foreach (var b in Physics.OverlapBox(a.bounds.center,a.bounds.extents,Quaternion.identity,~0,QueryTriggerInteraction.Ignore))
                    {
                        if (a.transform == b.transform || b.name=="Edge" || !b.transform.IsChildOf(root) || b.bounds.max.y < .2f) continue;
                        if (Physics.ComputePenetration(a,a.transform.position,a.transform.rotation,
                            b,b.transform.position,b.transform.rotation,out _,out float depth) && depth > .06f && !Excused(a.name,b.name,depth))
                            Fail($"overlap {a.name} with {b.name} {depth:F2} at {a.bounds.center}");
                    }
                }
                var solids = root.GetComponentsInChildren<Collider>();
                void ClearDoor(Collider trigger)
                {
                    foreach (var b in solids)
                        if (b.name=="Building" && b.bounds.Intersects(trigger.bounds) && Physics.ComputePenetration(trigger,trigger.transform.position,trigger.transform.rotation,
                            b,b.transform.position,b.transform.rotation,out _,out float deep) && deep>.3f) Fail($"building {deep:F2} inside {trigger.name}");
                }
                void NoBuilding(Bounds bounds,string area)
                {
                    foreach (var b in solids)
                        if (b.name=="Building" && b.bounds.Intersects(bounds) && Physics.OverlapBox(bounds.center,bounds.extents*.98f).Contains(b)) Fail($"building inside {area} {b.bounds}");
                }
                foreach (var bar in gen.Bars)
                {
                    bars++;
                    ClearDoor(bar.GetComponent<BoxCollider>());
                }
                var centre = (door.position + gen.MeetingOrderPoint.position)*.5f;
                var span = gen.MeetingOrderPoint.position - door.position;
                NoBuilding(new Bounds(centre,new Vector3(Mathf.Abs(span.x)+1f,1.7f,Mathf.Abs(span.z)+1f)),"meeting aisle");
                var deck = root.Find("ElevatedLine/Deck");
                if (!deck && gen.Theme.elevatedTrain) Fail("missing deck");
                if (!deck) continue;
                lines++;
                var track = deck.GetComponent<Renderer>().bounds;
                float x0 = gen.TrackX;
                for (float z=2f; z<layout.zs[^1]; z+=4f)
                {
                    var on = root.TransformPoint(gen.Warp.Street(new Vector3(x0,track.center.y,z)));
                    foreach (var b in Physics.OverlapBox(on+Vector3.up*2.5f,new Vector3(2.9f,2f,2f),Quaternion.LookRotation(gen.Warp.Along(new Vector3(x0,0,z),Vector3.forward))))
                        if (b.name=="Building" && b.transform.IsChildOf(root)) Fail($"building inside train corridor {b.bounds}");
                }
                float travel = track.size.z - 46.1f - 2*ElevatedTrain.StopClearance;
                for (int lane=0; lane<2; lane++)
                {
                    float last = 0, min = travel, max = 0;
                    for (int frame=0; frame<3600; frame++)
                    {
                        float d = ElevatedTrain.Shuttle(frame/60f,travel,13f,lane,out _);
                        if (!(d>=0 && d<=travel) || (frame>0 && Mathf.Abs(d-last)>.22f))
                        { Fail("train jumped or passed buffer"); break; }
                        last = d;
                        min = Mathf.Min(min,d);
                        max = Mathf.Max(max,d);
                    }
                    if (min>.01f || max<travel-.01f) Fail("train missed terminus");
                }
            }
        }
        catch (System.Exception e) { errors++; log.AppendLine(e.ToString()); }
        finally
        {
            gen.Clear();
            CityLayout.Built -= Capture;
            if (host.transform.childCount!=0) errors++;
            Object.DestroyImmediate(host);
        }
        log.AppendLine($"City clearances: {cities} cities, {bars} bars, {lines} lines, {areas} areas, {tested} street colliders, {errors} errors");
        File.WriteAllText("Logs/CityClearances.txt",log.ToString());
        if (errors>0) Debug.LogError($"City clearances: {errors} errors. See Logs/CityClearances.txt");
        else Debug.Log(log.ToString());
    }

    /// <summary>Panels that are meant to join, and poles that may touch the wall they lean on.</summary>
    static bool Excused(string a, string b, float depth) =>
        a==b && (a is "A_ChainFence" or "A_IronFence" or "Collider") || depth<.13f && (a=="Scaffolding" || b=="Scaffolding");

    static string Path(Transform t) => t.parent ? (t.parent.parent ? t.parent.parent.name+"/" : "")+t.parent.name+"/"+t.name : t.name;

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
