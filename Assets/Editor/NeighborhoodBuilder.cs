using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// BarCrawl > Build Neighborhood
///
/// Greyboxes the area around the main street in Night_Greybox (re-runnable; everything it makes
/// lives under Environment/Neighborhood and is rebuilt from scratch each run):
///   • West: two openings in the left buildings joined by a narrow back alley (dumpsters, crates
///     to hop, puddles, fire escape, a flickering light): the dark, risky side route.
///   • East: two openings into a small plaza/park (fountain, uneven grass mounds, trees, benches,
///     park lamps) with a KEBAB kiosk and a HOTEL sign as landmarks.
///   • Building blocks of varied heights behind the street walls, with lit/dark windows.
///   • Main street props: parked cars, a bus stop, bins, hydrants.
/// The original flat walls are disabled and replaced by segments with the openings; windows that
/// fell inside an opening are disabled. Afterwards it renders snapshots to Logs/neighborhood_*.png.
/// Runs once automatically (per Version) when Night_Greybox is open in edit mode.
/// </summary>
[InitializeOnLoad]
public static class NeighborhoodBuilder
{
    const string Version = "2";
    const string ScenePath = "Assets/Scenes/Night_Greybox.unity";
    const string MatDir = "Assets/Materials/Neighborhood";
    const string Stamp = "Library/NeighborhoodBuilder.version";

    // Main street. The street was 21 m of road + two 5 m sidewalks (32 m wall to wall); NarrowStreet
    // pulls it in to a 10 m road + 3.5 m sidewalks (19 m), centred on the same line.
    const float StreetCenterX = -32.8f;
    const float RoadHalf = 5f, CurbWidth = 1f, SidewalkWidth = 3.5f;
    const float CurbShift = 5f;    // how far curb-side things (lamps, bins) move toward the centre
    const float WallShift = 6.5f;  // how far the building fronts (walls, signs, windows) move in
    // The west/east districts below are authored in the ORIGINAL street coordinates and placed under
    // West/East roots offset by ±WallShift, so these are the original wall planes.
    const float LeftWallFront = -48.8f, LeftWallBack = -49.8f;
    const float RightWallFront = -16.8f, RightWallBack = -15.8f;
    const float WallHeight = 10f, StreetZMin = -50f, StreetZMax = 50f;
    static readonly Vector2[] LeftGaps = { new Vector2(-22.5f, -18.5f), new Vector2(21f, 25f) };
    static readonly Vector2[] RightGaps = { new Vector2(-12f, -4f), new Vector2(12f, 19f) };

    static Transform _root, _side, _blocks, _windows;
    static System.Random _rng;
    static int _count;
    static Material _wall, _brick, _concrete, _stucco, _trim, _asphalt, _paving, _stone, _grass, _foliage,
                    _bark, _wood, _metal, _dumpster, _puddle, _water, _door, _glass, _awning, _kiosk,
                    _redPaint, _tire, _winWarm, _winDark, _winTV, _lampGlow, _lampPole, _adPanel, _tail;

    static NeighborhoodBuilder()
    {
        EditorApplication.delayCall += AutoRun;
        EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += AutoRun; };
    }

    static void AutoRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        if (File.Exists(Stamp) && File.ReadAllText(Stamp) == Version) return;
        if (EditorSceneManager.GetActiveScene().path != ScenePath) return;
        File.WriteAllText(Stamp, Version);
        Menu();
    }

    [MenuItem("BarCrawl/Build Neighborhood")]
    public static void Menu()
    {
        var scene = EditorSceneManager.GetActiveScene();
        string report;
        if (scene.path != ScenePath)
        {
            report = $"NeighborhoodBuilder: open {ScenePath} first.";
        }
        else
        {
            try
            {
                report = Build();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                report += "Scene saved.\n";
                try { report += Snapshots(); }
                catch (System.Exception e) { report += "Snapshots failed: " + e.Message + "\n"; }
            }
            catch (System.Exception e) { report = "NeighborhoodBuilder FAILED (scene not saved): " + e; }
        }
        Debug.Log(report);
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/NeighborhoodBuilder.txt", report);
    }

    // ─────────────────────────── build ───────────────────────────

    static string Build()
    {
        var log = new StringBuilder("NeighborhoodBuilder\n");
        var envGo = GameObject.Find("Environment");
        if (envGo == null) throw new System.Exception("No 'Environment' object in the scene.");
        Transform env = envGo.transform;

        // Undo a previous build.
        var old = env.Find("Neighborhood");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        Transform wallL = env.Find("Buildings/BuildingWallLeft"), wallR = env.Find("Buildings/BuildingWallRight");
        if (wallL != null) wallL.gameObject.SetActive(true);
        if (wallR != null) wallR.gameObject.SetActive(true);
        Transform streetWindows = env.Find("NightLighting/Windows");
        if (streetWindows != null)
            foreach (Transform w in streetWindows) if (w.name == "Win") w.gameObject.SetActive(true);

        NarrowStreet(env, log);

        _rng = new System.Random(1337);
        _count = 0;
        LoadMaterials();

        _root = new GameObject("Neighborhood").transform;
        _root.SetParent(env, false);

        // ── west: street wall with openings, blocks, alley ──
        BeginSide("West", WallShift);
        var wallsW = Group("StreetWall");
        foreach (var seg in Segments(LeftGaps))
            BoxMinMax("WallLeft", wallsW, LeftWallBack, LeftWallFront, 0f, WallHeight, seg.x, seg.y, _wall);
        BuildWestBlocks();
        BuildAlley();

        // ── east: street wall with openings, blocks, plaza ──
        BeginSide("East", -WallShift);
        var wallsE = Group("StreetWall");
        foreach (var seg in Segments(RightGaps))
            BoxMinMax("WallRight", wallsE, RightWallFront, RightWallBack, 0f, WallHeight, seg.x, seg.y, _wall);
        BuildEastBlocks();
        BuildPlaza(env);

        _side = null;
        BuildStreetProps();

        if (wallL != null) wallL.gameObject.SetActive(false);
        if (wallR != null) wallR.gameObject.SetActive(false);

        int hidden = 0;
        if (streetWindows != null)
        {
            foreach (Transform w in streetWindows)
            {
                Vector3 p = w.position;
                var gaps = p.x < StreetCenterX ? LeftGaps : RightGaps;
                foreach (var g in gaps)
                    if (p.z > g.x - 0.7f && p.z < g.y + 0.7f) { w.gameObject.SetActive(false); hidden++; break; }
            }
        }
        log.AppendLine($"  Street walls split at {LeftGaps.Length + RightGaps.Length} openings; {hidden} street windows hidden.");

        // Lamp_7 sat exactly on top of Lamp_5 (double-bright light): move it to light the start area.
        var lamp7 = env.Find("NightLighting/StreetLamps/Lamp_7");
        if (lamp7 != null && Mathf.Abs(lamp7.position.z + 1f) < 0.1f)
        {
            lamp7.position = new Vector3(lamp7.position.x, lamp7.position.y, -46f);
            log.AppendLine("  Moved Lamp_7 (duplicate of Lamp_5) to z = -46.");
        }

        log.AppendLine($"  Created {_count} objects under Environment/Neighborhood.");
        return log.ToString();
    }

    // ─────────────────────────── narrowing ───────────────────────────

    /// <summary>
    /// Pulls the hand-built main street in (one time: detected by where CurbLeft is). Road, curbs and
    /// sidewalks are set to the new widths; lamps and the overhead street lights move with the curbs;
    /// walls, neon signs and windows move with the building fronts. Test props wider than the road are
    /// squeezed to the road width.
    /// </summary>
    static void NarrowStreet(Transform env, StringBuilder log)
    {
        Transform curbL = env.Find("Street/CurbLeft");
        if (curbL == null || Mathf.Abs(curbL.position.x - StreetCenterX) < 8f) return; // missing or already narrow

        float curbOff = RoadHalf + CurbWidth * 0.5f;
        float walkOff = RoadHalf + CurbWidth + SidewalkWidth * 0.5f;
        SetX(env.Find("Street/CurbLeft"), StreetCenterX - curbOff);
        SetX(env.Find("Street/CurbRight"), StreetCenterX + curbOff);
        foreach (var (path, sign) in new[] { ("Street/SideWalkLeft", -1f), ("Street/SideWalkRight", 1f) })
        {
            var t = env.Find(path);
            if (t == null) continue;
            SetX(t, StreetCenterX + sign * walkOff);
            t.localScale = new Vector3(SidewalkWidth, t.localScale.y, t.localScale.z);
        }
        float outer = 2f * (RoadHalf + CurbWidth + SidewalkWidth + 1f); // reaches past the wall backs
        foreach (var path in new[] { "Street/StreetEndNear", "Street/StreetEndFar" })
        {
            var t = env.Find(path);
            if (t != null) t.localScale = new Vector3(outer, t.localScale.y, t.localScale.z);
        }
        var ground = env.Find("Street/Ground"); // a Plane is 10 m per unit of scale
        if (ground != null) ground.localScale = new Vector3(RoadHalf * 2f / 10f, ground.localScale.y, ground.localScale.z);

        int moved = 0;
        void ShiftChildren(string path, float amount, System.Func<Transform, bool> skip = null)
        {
            var parent = env.Find(path);
            if (parent == null) return;
            foreach (Transform c in parent)
            {
                if (skip != null && skip(c)) continue;
                float side = Mathf.Sign(c.position.x - StreetCenterX);
                c.position += Vector3.right * (-side * amount);
                moved++;
            }
        }
        ShiftChildren("Buildings", WallShift);
        ShiftChildren("NightLighting/StreetLamps", CurbShift);
        ShiftChildren("NightLighting/NeonSigns", WallShift, c => Mathf.Abs(c.position.x - StreetCenterX) < 8f); // LAST CALL faces down the street
        ShiftChildren("NightLighting/Windows", WallShift);
        ShiftChildren("Props/StreetLights", CurbShift);

        // Test props (the 20 m wide boxes) would poke through the new walls: squeeze to the road width.
        var props = env.Find("Props");
        if (props != null)
            foreach (Transform c in props)
                if (c.GetComponent<Renderer>() != null && c.localScale.x > RoadHalf * 2f)
                {
                    c.localScale = new Vector3(RoadHalf * 2f, c.localScale.y, c.localScale.z);
                    SetX(c, StreetCenterX);
                    moved++;
                }

        log.AppendLine($"  Narrowed the main street to a {RoadHalf * 2f:0} m road + {SidewalkWidth} m sidewalks; moved {moved} street objects in.");
    }

    static void SetX(Transform t, float x)
    {
        if (t != null) t.position = new Vector3(x, t.position.y, t.position.z);
    }

    /// <summary>Starts a district root (offset in X) that Group() and the blocks/windows go under.</summary>
    static void BeginSide(string name, float dx)
    {
        _side = null;
        _side = Group(name);
        _side.localPosition = new Vector3(dx, 0f, 0f);
        _blocks = Group("Blocks");
        _windows = Group("Windows");
    }

    // ─────────────────────────── west ───────────────────────────

    static void BuildWestBlocks()
    {
        // x -60..-49.8 next to the street (alley at x -60..-56 between the openings), x -72..-60 beyond.
        Block("W1a", -60f, -49.8f, -50f, -36f, 12f, _brick, (Face.XPos, 11f));
        Block("W1b", -60f, -49.8f, -36f, -22.5f, 14f, _concrete, (Face.XPos, 11f), (Face.ZPos, 3.5f));
        Block("W2", -56f, -49.8f, -18.5f, 21f, 11f, _stucco, (Face.XNeg, 3.5f), (Face.ZNeg, 3.5f), (Face.ZPos, 3.5f));
        Block("W3a", -60f, -49.8f, 25f, 38f, 13f, _brick, (Face.XPos, 11f), (Face.ZNeg, 3.5f));
        Block("W3b", -60f, -49.8f, 38f, 50f, 10.5f, _concrete);
        Block("W4a", -72f, -60f, -50f, -22.5f, 15f, _stucco);
        Block("W4b", -72f, -60f, -22.5f, 2f, 18f, _brick, (Face.XPos, 3.5f));
        Block("W4c", -72f, -60f, 2f, 25f, 13f, _concrete, (Face.XPos, 3.5f));
        Block("W4d", -72f, -60f, 25f, 50f, 16f, _brick);
    }

    static void BuildAlley()
    {
        var g = Group("Alley");
        BoxMinMax("AlleyFloor", g, -60f, LeftWallFront, -0.1f, 0.04f, -22.5f, 25f, _asphalt);

        Dumpster(g, new Vector3(-59.35f, 0f, -12f));
        Dumpster(g, new Vector3(-56.65f, 0f, 6.5f));
        Bin(g, new Vector3(-59.6f, 0.04f, -2.6f));
        Bin(g, new Vector3(-59.6f, 0.04f, -1.8f));
        Bin(g, new Vector3(-56.4f, 0.04f, 17f));
        Bin(g, new Vector3(-50.4f, 0.04f, -21.9f));

        // Crate pile half-blocking the alley: hop the low crate or squeeze past on the right.
        Box("Crate", g, new Vector3(-59.6f, 0.04f + 0.3f, 1.4f), Vector3.one * 0.6f, _wood);
        Box("Crate", g, new Vector3(-59.55f, 0.04f + 0.9f, 1.45f), Vector3.one * 0.6f, _wood);
        Box("Crate", g, new Vector3(-58.9f, 0.04f + 0.3f, 1.6f), Vector3.one * 0.6f, _wood);
        Box("CrateLow", g, new Vector3(-58.1f, 0.04f + 0.25f, 1.3f), new Vector3(0.8f, 0.5f, 0.8f), _wood);
        Box("Pallet", g, new Vector3(-57.6f, 0.04f + 0.07f, 2.6f), new Vector3(1.2f, 0.14f, 1.0f), _wood);

        Puddle(g, new Vector3(-58f, 0.045f, -8f), new Vector2(2.2f, 1.4f));
        Puddle(g, new Vector3(-57.5f, 0.045f, 12.5f), new Vector2(1.6f, 2.4f));
        Puddle(g, new Vector3(-52.5f, 0.045f, 23f), new Vector2(2f, 1.2f));

        // Back doors with lights; one of them is dying.
        Door(g, new Vector3(-56f, 0.04f, -4f), Face.XNeg, new Color(1f, 0.6f, 0.3f), 6f, false);
        Door(g, new Vector3(-60f, 0.04f, 14f), Face.XPos, new Color(0.75f, 1f, 0.85f), 7f, true);
        Door(g, new Vector3(-53f, 0.04f, -18.5f), Face.ZNeg, new Color(1f, 0.55f, 0.25f), 5f, false);

        // Fire escape on the far wall.
        for (int i = 0; i < 3; i++)
        {
            float y = 4.2f + i * 3.2f;
            BoxMinMax("FireEscape", g, -60f, -59f, y, y + 0.08f, -8f, -3f, _metal, false);
            BoxMinMax("FireEscapeRail", g, -59.05f, -59f, y, y + 0.95f, -8f, -3f, _metal, false);
            BoxMinMax("FireEscapeRail", g, -60f, -59f, y + 0.9f, y + 0.95f, -8.02f, -7.98f, _metal, false);
        }
        // AC units on the alley walls.
        Box("ACUnit", g, new Vector3(-56.3f, 5.2f, 10f), new Vector3(0.6f, 0.6f, 0.9f), _metal, false);
        Box("ACUnit", g, new Vector3(-59.7f, 6.4f, 19f), new Vector3(0.6f, 0.6f, 0.9f), _metal, false);
        Box("ACUnit", g, new Vector3(-56.3f, 8.4f, -12f), new Vector3(0.6f, 0.6f, 0.9f), _metal, false);

        PointLight(g, "AlleyGlow", new Vector3(-58f, 6f, -16f), new Color(0.45f, 0.55f, 1f), 3f, 10f);
    }

    // ─────────────────────────── east ───────────────────────────

    static void BuildEastBlocks()
    {
        Block("E1a", RightWallBack, 8f, -50f, -30f, 13f, _concrete, (Face.XNeg, 11f));
        Block("E1b", RightWallBack, 8f, -30f, -12f, 11.5f, _brick, (Face.ZPos, 5.5f));
        Block("E2", RightWallBack, -9f, -4f, 12f, 10f, _stucco, (Face.XPos, 4f), (Face.ZNeg, 4f), (Face.ZPos, 4f));
        Block("E3a", RightWallBack, 8f, 19f, 34f, 15f, _brick, (Face.XNeg, 11f), (Face.ZNeg, 4f));
        Block("E3b", RightWallBack, 8f, 34f, 50f, 12f, _concrete, (Face.XNeg, 11f));
        Block("E4", 6f, 18f, -12f, 19f, 16f, _concrete, (Face.XNeg, 5.5f));
    }

    static void BuildPlaza(Transform env)
    {
        var g = Group("Plaza");
        BoxMinMax("PlazaFloor", g, RightWallFront, 6f, -0.1f, 0.1f, -12f, 19f, _paving);
        BoxMinMax("Grass", g, -7f, 4.5f, 0.1f, 0.14f, -8.5f, 15.5f, _grass);

        // Uneven ground: low grass mounds to stumble over.
        Mound(g, new Vector3(-4.8f, 0.12f, 11f), new Vector3(5f, 1.0f, 4f));
        Mound(g, new Vector3(2.4f, 0.12f, -5.2f), new Vector3(4f, 0.8f, 4.6f));
        Mound(g, new Vector3(2.8f, 0.12f, 12.3f), new Vector3(3f, 0.6f, 3f));

        // Fountain.
        var c = new Vector3(-1.5f, 0f, 3.5f);
        Prim(PrimitiveType.Cylinder, "FountainPaving", g, c + Vector3.up * 0.16f, new Vector3(9f, 0.04f, 9f), _paving, false);
        Prim(PrimitiveType.Cylinder, "FountainBasin", g, c + Vector3.up * 0.45f, new Vector3(6f, 0.35f, 6f), _stone);
        Prim(PrimitiveType.Cylinder, "FountainWater", g, c + Vector3.up * 0.79f, new Vector3(5.4f, 0.02f, 5.4f), _water, false);
        Prim(PrimitiveType.Cylinder, "FountainPillar", g, c + Vector3.up * 1.6f, new Vector3(0.5f, 0.8f, 0.5f), _stone);
        Prim(PrimitiveType.Cylinder, "FountainBowl", g, c + Vector3.up * 2.4f, new Vector3(1.8f, 0.1f, 1.8f), _stone);
        Prim(PrimitiveType.Cylinder, "FountainBowlWater", g, c + Vector3.up * 2.51f, new Vector3(1.5f, 0.02f, 1.5f), _water, false);
        PointLight(g, "FountainLight", c + Vector3.up * 1.2f, new Color(0.3f, 0.85f, 1f), 6f, 9f);

        foreach (var p in new[] { new Vector2(-5.5f, -6.5f), new Vector2(3.5f, -1f), new Vector2(-5.8f, 5.5f), new Vector2(3.6f, 7.5f), new Vector2(-3f, 14.5f) })
            Tree(g, new Vector3(p.x, 0.14f, p.y));

        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.PI * 0.5f;
            Vector3 pos = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 5.2f;
            pos.y = 0.14f;
            Bench(g, pos, Quaternion.LookRotation(new Vector3(c.x - pos.x, 0f, c.z - pos.z)));
        }

        BoxMinMax("Hedge", g, -7f, -2f, 0.1f, 0.85f, 15f, 15.5f, _foliage);
        BoxMinMax("Hedge", g, 0f, 4.5f, 0.1f, 0.85f, -8.5f, -8f, _foliage);

        foreach (var p in new[] { new Vector2(-12.5f, -8.5f), new Vector2(-12.5f, 16f), new Vector2(5.2f, -3f), new Vector2(5.2f, 10f), new Vector2(-3.5f, -10.5f) })
            ParkLamp(g, new Vector3(p.x, 0.1f, p.y));

        // KEBAB kiosk against the south block: a landmark (and a future heal/sober stop).
        var k = Group("KebabKiosk", g);
        BoxMinMax("Kiosk", k, -2.2f, 2.2f, 0.1f, 3f, -12f, -9.8f, _kiosk);
        BoxMinMax("Counter", k, -2.2f, 2.2f, 0.1f, 1.05f, -9.8f, -9.3f, _wood);
        BoxMinMax("Awning", k, -2.4f, 2.4f, 2.95f, 3.05f, -9.8f, -8.7f, _awning, false);
        PointLight(k, "KioskLight", new Vector3(0f, 2.2f, -9f), new Color(1f, 0.7f, 0.4f), 5f, 7f);
        Sign(env, k, "Neon_TACOS", "KEBAB", new Vector3(0f, 3.85f, -9.75f), Quaternion.Euler(0f, 180f, 0f));

        // HOTEL on the far side of the plaza.
        var h = Group("Hotel", g);
        Sign(env, h, "Neon_LIQUOR", "HOTEL", new Vector3(5.92f, 4.2f, 3.5f), Quaternion.Euler(0f, 90f, 0f));
        BoxMinMax("HotelCanopy", h, 4.6f, 6f, 2.9f, 3.0f, 1.8f, 5.2f, _trim, false);
    }

    // ─────────────────────────── main street ───────────────────────────

    static void BuildStreetProps()
    {
        var g = Group("StreetProps");
        // Parked against the curbs, leaving ~6 m of road between them.
        float carL = StreetCenterX - RoadHalf + 1.2f, carR = StreetCenterX + RoadHalf - 1.2f;
        Car(g, new Vector3(carL, 0f, 4f), 0f, new Color(0.28f, 0.05f, 0.05f));
        Car(g, new Vector3(carL, 0f, 30f), 0f, new Color(0.06f, 0.12f, 0.26f));
        Car(g, new Vector3(carR, 0f, -36f), 180f, new Color(0.16f, 0.16f, 0.17f));
        Car(g, new Vector3(carR, 0f, 8f), 180f, new Color(0.3f, 0.27f, 0.18f));

        // Bus stop against the right-hand wall (2 m deep, so the sidewalk stays passable).
        float wall = StreetCenterX + RoadHalf + CurbWidth + SidewalkWidth; // right wall front
        var b = Group("BusStop", g);
        BoxMinMax("Back", b, wall - 0.2f, wall - 0.1f, 0.1f, 2.3f, 32.6f, 37.4f, _glass);
        BoxMinMax("Roof", b, wall - 2.1f, wall - 0.05f, 2.35f, 2.45f, 32.4f, 37.6f, _metal, false);
        BoxMinMax("Post", b, wall - 1.95f, wall - 1.85f, 0.1f, 2.35f, 32.55f, 32.65f, _metal);
        BoxMinMax("Post", b, wall - 1.95f, wall - 1.85f, 0.1f, 2.35f, 37.35f, 37.45f, _metal);
        BoxMinMax("AdPanel", b, wall - 1.9f, wall - 0.2f, 0.3f, 2.2f, 37.45f, 37.55f, _adPanel);
        BoxMinMax("BenchSeat", b, wall - 0.9f, wall - 0.25f, 0.5f, 0.56f, 33.2f, 36.8f, _wood);
        BoxMinMax("BenchLeg", b, wall - 0.8f, wall - 0.35f, 0.1f, 0.5f, 33.4f, 33.5f, _metal, false);
        BoxMinMax("BenchLeg", b, wall - 0.8f, wall - 0.35f, 0.1f, 0.5f, 36.5f, 36.6f, _metal, false);
        PointLight(b, "AdGlow", new Vector3(wall - 1.2f, 1.4f, 37f), new Color(0.5f, 0.85f, 1f), 3f, 5f);

        // Bins and hydrants near the curbs (old positions moved in with the curbs).
        foreach (var p in new[] { new Vector3(-44.6f + CurbShift, 0.1f, -30f), new Vector3(-44.6f + CurbShift, 0.1f, 20f), new Vector3(-20.5f - CurbShift, 0.1f, -14.5f), new Vector3(-20.5f - CurbShift, 0.1f, 41f) })
            Bin(g, p);
        foreach (var p in new[] { new Vector3(-44.4f + CurbShift, 0.1f, -5f), new Vector3(-21.2f - CurbShift, 0.1f, 29.5f) })
        {
            Prim(PrimitiveType.Cylinder, "Hydrant", g, p + Vector3.up * 0.35f, new Vector3(0.3f, 0.35f, 0.3f), _redPaint);
            Prim(PrimitiveType.Sphere, "HydrantCap", g, p + Vector3.up * 0.72f, Vector3.one * 0.3f, _redPaint, false);
        }
    }

    // ─────────────────────────── kit pieces ───────────────────────────

    enum Face { XNeg, XPos, ZNeg, ZPos }

    static void Block(string name, float x0, float x1, float z0, float z1, float h, Material m, params (Face face, float yMin)[] faces)
    {
        BoxMinMax(name, _blocks, x0, x1, 0f, h, z0, z1, m);
        BoxMinMax(name + "_Cornice", _blocks, x0 - 0.15f, x1 + 0.15f, h, h + 0.35f, z0 - 0.15f, z1 + 0.15f, _trim, false);
        foreach (var f in faces)
        {
            switch (f.face)
            {
                case Face.XNeg: Windows(f.face, x0, z0, z1, f.yMin, h); break;
                case Face.XPos: Windows(f.face, x1, z0, z1, f.yMin, h); break;
                case Face.ZNeg: Windows(f.face, z0, x0, x1, f.yMin, h); break;
                case Face.ZPos: Windows(f.face, z1, x0, x1, f.yMin, h); break;
            }
        }
    }

    /// <summary>Grid of lit/dark windows on one face. <paramref name="at"/> is the face's plane.</summary>
    static void Windows(Face face, float at, float aMin, float aMax, float yMin, float h)
    {
        const float spacing = 3f, rowHeight = 3.2f, outset = 0.03f;
        int cols = Mathf.FloorToInt((aMax - aMin - 1f) / spacing);
        if (cols < 1) return;
        float start = (aMin + aMax) * 0.5f - (cols - 1) * spacing * 0.5f;
        for (float y = yMin; y <= h - 1.3f; y += rowHeight)
        {
            for (int i = 0; i < cols; i++)
            {
                float a = start + i * spacing;
                double r = _rng.NextDouble();
                Material m = r < 0.42 ? _winWarm : r < 0.93 ? _winDark : _winTV;
                Vector3 pos, size;
                switch (face)
                {
                    case Face.XNeg: pos = new Vector3(at - outset, y, a); size = new Vector3(0.05f, 1.4f, 1.1f); break;
                    case Face.XPos: pos = new Vector3(at + outset, y, a); size = new Vector3(0.05f, 1.4f, 1.1f); break;
                    case Face.ZNeg: pos = new Vector3(a, y, at - outset); size = new Vector3(1.1f, 1.4f, 0.05f); break;
                    default:        pos = new Vector3(a, y, at + outset); size = new Vector3(1.1f, 1.4f, 0.05f); break;
                }
                Box("Win", _windows, pos, size, m, false);
            }
        }
    }

    static void Dumpster(Transform p, Vector3 at)
    {
        Box("Dumpster", p, at + new Vector3(0f, 0.04f + 0.6f, 0f), new Vector3(1.1f, 1.2f, 2.0f), _dumpster);
        Box("DumpsterLid", p, at + new Vector3(0.02f, 0.04f + 1.24f, 0f), new Vector3(1.15f, 0.08f, 2.05f), _dumpster, false);
    }

    static void Bin(Transform p, Vector3 at)
    {
        Prim(PrimitiveType.Cylinder, "Bin", p, at + Vector3.up * 0.45f, new Vector3(0.6f, 0.45f, 0.6f), _metal);
        Prim(PrimitiveType.Cylinder, "BinLid", p, at + Vector3.up * 0.92f, new Vector3(0.66f, 0.03f, 0.66f), _metal, false);
    }

    static void Puddle(Transform p, Vector3 at, Vector2 size) =>
        Box("Puddle", p, at, new Vector3(size.x, 0.01f, size.y), _puddle, false);

    static void Door(Transform p, Vector3 at, Face face, Color lightColor, float intensity, bool flicker)
    {
        Vector3 n = face == Face.XNeg ? Vector3.left : face == Face.XPos ? Vector3.right : face == Face.ZNeg ? Vector3.back : Vector3.forward;
        bool alongZ = face == Face.XNeg || face == Face.XPos;
        Vector3 doorSize = alongZ ? new Vector3(0.08f, 2.2f, 1.2f) : new Vector3(1.2f, 2.2f, 0.08f);
        Box("Door", p, at + n * 0.04f + Vector3.up * 1.1f, doorSize, _door, false);
        Vector3 fixSize = alongZ ? new Vector3(0.2f, 0.12f, 0.35f) : new Vector3(0.35f, 0.12f, 0.2f);
        var fixture = Box("DoorLamp", p, at + n * 0.12f + Vector3.up * 2.55f, fixSize, _lampGlow, false);
        var light = PointLight(p, "DoorLight", at + n * 0.6f + Vector3.up * 2.5f, lightColor, intensity, 8f);
        if (flicker)
        {
            var f = light.gameObject.AddComponent<LightFlicker>();
            var so = new SerializedObject(f);
            so.FindProperty("glow").objectReferenceValue = fixture.GetComponent<Renderer>();
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    static void Mound(Transform p, Vector3 at, Vector3 size)
    {
        var go = Prim(PrimitiveType.Sphere, "Mound", p, at, size, _grass, false);
        go.AddComponent<MeshCollider>(); // a sphere collider can't squash
    }

    static void Tree(Transform p, Vector3 at)
    {
        float s = 0.85f + (float)_rng.NextDouble() * 0.35f;
        Prim(PrimitiveType.Cylinder, "Trunk", p, at + Vector3.up * 1.5f * s, new Vector3(0.35f, 1.5f * s, 0.35f), _bark);
        Prim(PrimitiveType.Sphere, "Canopy", p, at + Vector3.up * 3.9f * s, new Vector3(3f, 2.6f, 3f) * s, _foliage, false);
        Prim(PrimitiveType.Sphere, "Canopy", p, at + new Vector3(0.6f, 4.6f, 0.3f) * s, new Vector3(2f, 1.8f, 2f) * s, _foliage, false);
    }

    static void Bench(Transform p, Vector3 at, Quaternion facing)
    {
        var b = new GameObject("Bench").transform;
        b.SetParent(p, false);
        b.localPosition = at;
        b.localRotation = facing;
        Box("Seat", b, new Vector3(0f, 0.45f, 0f), new Vector3(1.8f, 0.08f, 0.5f), _wood);
        Box("Back", b, new Vector3(0f, 0.78f, -0.22f), new Vector3(1.8f, 0.45f, 0.06f), _wood);
        Box("Leg", b, new Vector3(-0.75f, 0.21f, 0f), new Vector3(0.08f, 0.42f, 0.45f), _metal, false);
        Box("Leg", b, new Vector3(0.75f, 0.21f, 0f), new Vector3(0.08f, 0.42f, 0.45f), _metal, false);
    }

    static void ParkLamp(Transform p, Vector3 at)
    {
        Prim(PrimitiveType.Cylinder, "LampPost", p, at + Vector3.up * 1.8f, new Vector3(0.12f, 1.8f, 0.12f), _lampPole);
        Prim(PrimitiveType.Sphere, "LampGlobe", p, at + Vector3.up * 3.75f, Vector3.one * 0.45f, _lampGlow, false);
        PointLight(p, "ParkLampLight", at + Vector3.up * 3.5f, new Color(1f, 0.75f, 0.45f), 14f, 11f);
    }

    static void Car(Transform p, Vector3 at, float yaw, Color paint)
    {
        var c = new GameObject("ParkedCar").transform;
        c.SetParent(p, false);
        c.localPosition = at;
        c.localRotation = Quaternion.Euler(0f, yaw, 0f);
        var body = Mat("CarPaint_" + ColorUtility.ToHtmlStringRGB(paint), paint, 0.75f);
        Box("Body", c, new Vector3(0f, 0.56f, 0f), new Vector3(1.8f, 0.76f, 4.3f), body);
        Box("Cabin", c, new Vector3(0f, 1.24f, -0.25f), new Vector3(1.6f, 0.6f, 2.3f), _glass);
        Box("CabinRoof", c, new Vector3(0f, 1.56f, -0.25f), new Vector3(1.62f, 0.05f, 2.0f), body, false);
        Box("TailLights", c, new Vector3(0f, 0.75f, -2.16f), new Vector3(1.5f, 0.12f, 0.03f), _tail, false);
        foreach (var w in new[] { new Vector3(-0.86f, 0.31f, 1.4f), new Vector3(0.86f, 0.31f, 1.4f), new Vector3(-0.86f, 0.31f, -1.4f), new Vector3(0.86f, 0.31f, -1.4f) })
            Prim(PrimitiveType.Cylinder, "Wheel", c, w, new Vector3(0.62f, 0.11f, 0.62f), _tire, false, Quaternion.Euler(0f, 0f, 90f));
    }

    /// <summary>Copies an existing neon sign from the street (same style) and relabels it.</summary>
    static void Sign(Transform env, Transform parent, string source, string text, Vector3 pos, Quaternion rot)
    {
        var src = env.Find("NightLighting/NeonSigns/" + source);
        if (src == null) return;
        var copy = Object.Instantiate(src.gameObject, parent);
        copy.name = "Neon_" + text;
        copy.transform.localPosition = pos;
        copy.transform.localRotation = rot;
        foreach (var t in copy.GetComponentsInChildren<TMPro.TMP_Text>(true)) t.text = text;
        _count++;
    }

    // ─────────────────────────── primitives ───────────────────────────

    static Transform Group(string name, Transform parent = null)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent != null ? parent : _side != null ? _side : _root, false);
        return t;
    }

    static IEnumerable<Vector2> Segments(Vector2[] gaps)
    {
        float z = StreetZMin;
        foreach (var g in gaps) { yield return new Vector2(z, g.x); z = g.y; }
        yield return new Vector2(z, StreetZMax);
    }

    static GameObject BoxMinMax(string name, Transform p, float x0, float x1, float y0, float y1, float z0, float z1, Material m, bool collider = true) =>
        Box(name, p, new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, y1 - y0, z1 - z0), m, collider);

    static GameObject Box(string name, Transform p, Vector3 center, Vector3 size, Material m, bool collider = true) =>
        Prim(PrimitiveType.Cube, name, p, center, size, m, collider);

    static GameObject Prim(PrimitiveType type, string name, Transform p, Vector3 pos, Vector3 scale, Material m, bool collider = true, Quaternion? rot = null)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(p, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot ?? Quaternion.identity;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = m;
        var col = go.GetComponent<Collider>();
        if (!collider) Object.DestroyImmediate(col);
        else if (type == PrimitiveType.Cylinder && scale.y * 2f < Mathf.Max(scale.x, scale.z))
        {
            // Squat cylinders (basins, bowls): a capsule would turn into a ball. Use the real shape.
            Object.DestroyImmediate(col);
            go.AddComponent<MeshCollider>().convex = true;
        }
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        _count++;
        return go;
    }

    static Light PointLight(Transform p, string name, Vector3 pos, Color color, float intensity, float range)
    {
        var go = new GameObject(name);
        go.transform.SetParent(p, false);
        go.transform.localPosition = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        _count++;
        return l;
    }

    // ─────────────────────────── materials ───────────────────────────

    static void LoadMaterials()
    {
        _wall = Existing("Assets/Materials/ExteriorWallMat.mat", new Color(0.28f, 0.25f, 0.23f));
        _asphalt = Mat("AlleyAsphalt", new Color(0.09f, 0.09f, 0.1f), 0.75f);
        _paving = Existing("Assets/Materials/SidewalkMat.mat", new Color(0.5f, 0.48f, 0.46f));
        _lampGlow = Existing("Assets/Materials/Night/LampGlow.mat", Color.white);
        _lampPole = Existing("Assets/Materials/Night/LampPole.mat", new Color(0.1f, 0.1f, 0.1f));
        _winWarm = Existing("Assets/Materials/Night/WindowWarm.mat", Color.yellow);
        _winDark = Existing("Assets/Materials/Night/WindowDark.mat", Color.black);
        _winTV = Existing("Assets/Materials/Night/WindowTV.mat", Color.blue);

        _brick = Mat("BuildingBrick", new Color(0.26f, 0.13f, 0.1f), 0.25f);
        _concrete = Mat("BuildingConcrete", new Color(0.3f, 0.3f, 0.31f), 0.3f);
        _stucco = Mat("BuildingStucco", new Color(0.2f, 0.24f, 0.26f), 0.3f);
        _trim = Mat("BuildingTrim", new Color(0.11f, 0.11f, 0.12f), 0.3f);
        _stone = Mat("Stone", new Color(0.42f, 0.41f, 0.4f), 0.35f);
        _grass = Mat("Grass", new Color(0.07f, 0.16f, 0.06f), 0.15f);
        _foliage = Mat("Foliage", new Color(0.05f, 0.12f, 0.05f), 0.1f);
        _bark = Mat("Bark", new Color(0.14f, 0.09f, 0.06f), 0.1f);
        _wood = Mat("Wood", new Color(0.33f, 0.21f, 0.12f), 0.2f);
        _metal = Mat("Metal", new Color(0.16f, 0.17f, 0.18f), 0.6f);
        _dumpster = Mat("Dumpster", new Color(0.06f, 0.2f, 0.12f), 0.45f);
        _puddle = Mat("Puddle", new Color(0.02f, 0.02f, 0.03f), 0.98f);
        _water = Mat("Water", new Color(0.02f, 0.08f, 0.12f), 0.95f, new Color(0.02f, 0.25f, 0.35f));
        _door = Mat("Door", new Color(0.12f, 0.08f, 0.06f), 0.3f);
        _glass = Mat("GlassDark", new Color(0.04f, 0.05f, 0.07f), 0.95f);
        _awning = Mat("AwningRed", new Color(0.45f, 0.06f, 0.05f), 0.3f);
        _kiosk = Mat("KioskWhite", new Color(0.55f, 0.53f, 0.5f), 0.4f);
        _redPaint = Mat("RedPaint", new Color(0.55f, 0.05f, 0.04f), 0.5f);
        _tire = Mat("Tire", new Color(0.03f, 0.03f, 0.03f), 0.2f);
        _adPanel = Mat("AdPanel", new Color(0.3f, 0.5f, 0.6f), 0.8f, new Color(0.6f, 1.1f, 1.4f));
        _tail = Mat("TailLight", new Color(0.3f, 0.02f, 0.02f), 0.8f, new Color(0.8f, 0.05f, 0.05f));
    }

    static Material Existing(string path, Color fallback)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        return m != null ? m : Mat(Path.GetFileNameWithoutExtension(path) + "_Fallback", fallback, 0.4f);
    }

    static Material Mat(string name, Color baseColor, float smoothness, Color? emission = null)
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Neighborhood");
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", baseColor);
        m.SetFloat("_Smoothness", smoothness);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        else m.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(m);
        return m;
    }

    // ─────────────────────────── snapshots ───────────────────────────

    static string Snapshots()
    {
        Shot("neighborhood_top", new Vector3(-30f, 150f, 0f), Quaternion.Euler(90f, 0f, 0f), true, 54f, 900, 1000, true);
        Shot("neighborhood_street", new Vector3(-33f, 2.6f, -48f), Quaternion.Euler(6f, 0f, 0f), false, 0f, 1280, 720, false);
        Shot("neighborhood_alley", new Vector3(-58f + WallShift, 2.2f, -21.8f), Quaternion.Euler(8f, 0f, 0f), false, 0f, 1280, 720, false);
        Vector3 plazaCam = new Vector3(-15.5f - WallShift, 2.6f, -9f), fountain = new Vector3(-1.5f - WallShift, 1.2f, 3.5f);
        Shot("neighborhood_plaza", plazaCam, Quaternion.LookRotation(fountain - plazaCam), false, 0f, 1280, 720, false);
        return "Snapshots: Logs/neighborhood_top.png, _street.png, _alley.png, _plaza.png\n";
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
        cam.farClipPlane = 400f;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;

        var oldMode = RenderSettings.ambientMode;
        var oldColor = RenderSettings.ambientLight;
        if (brighten)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.5f, 0.5f, 0.55f);
            DynamicGI.UpdateEnvironment();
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
            Directory.CreateDirectory("Logs");
            File.WriteAllBytes($"Logs/{file}.png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
        finally
        {
            if (brighten)
            {
                RenderSettings.ambientMode = oldMode;
                RenderSettings.ambientLight = oldColor;
                DynamicGI.UpdateEnvironment();
            }
            RenderTexture.active = null;
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
        }
    }
}
