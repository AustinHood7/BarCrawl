using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What breaks up the grid: irregular street spacing, a clustered skyline (towers near a core, low
/// walk-ups wedged in), stepped crowns, plaza blocks, and the per-theme landmarks: the art-deco
/// supertower, the billboard square, the elevated subway line and the park arch.
/// All of it draws from the generator's seeded <c>_rng</c> in a fixed order (deterministic per seed + theme).
/// </summary>
public partial class CityGenerator
{
    // ─────────────────────────── grid ───────────────────────────

    /// <summary>Street centre lines for n blocks: each block gets a random size in <paramref name="range"/> (min 18 m).
    /// Block <paramref name="bump"/> (the landmark's) is made at least 34 m.</summary>
    float[] StreetLines(int n, Vector2 range, int bump)
    {
        var a = new float[n + 1];
        float lo = Mathf.Max(18f, range.x > 0f ? range.x : blockSize), hi = Mathf.Max(lo, range.y);
        for (int i = 0; i < n; i++)
        {
            float u = (float)_rng.NextDouble();
            u = u < .5f ? 2f * u * u : 1f - 2f * (1f - u) * (1f - u);              // short or long rather than average
            float size = Mathf.Max(18f, Mathf.Lerp(lo * .92f, hi * 1.18f, 1.25f * (u - .5f) + .5f));
            if (i == bump) size = Mathf.Max(size, 34f);
            a[i + 1] = a[i] + size + StreetGap;
        }
        return a;
    }

    /// <summary>Which blocks are parks, plazas and the landmark. Parks are rolled in a shuffled order so they land anywhere.</summary>
    void DecideBlockKinds(int lmX, int lmZ)
    {
        _kinds = new CityLayout.BlockKind[blocksX, blocksZ];   // default: Buildings
        if (lmX >= 0) _kinds[lmX, lmZ] = CityLayout.BlockKind.Landmark;
        var order = new List<int>();
        for (int i = 0; i < blocksX * blocksZ; i++) order.Add(i);
        for (int i = order.Count - 1; i > 0; i--) { int j = _rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }

        int parks = 0;
        foreach (int i in order)
        {
            int bx = i / blocksZ, bz = i % blocksZ;
            if (_kinds[bx, bz] != CityLayout.BlockKind.Buildings) continue;
            if (parks < Theme.maxParks && _rng.NextDouble() < Theme.parkChance) { _kinds[bx, bz] = CityLayout.BlockKind.Park; parks++; }
        }
        if (Theme.parkArch && parks == 0)
            foreach (int i in order)
            {
                int bx = i / blocksZ, bz = i % blocksZ;
                if (_kinds[bx, bz] != CityLayout.BlockKind.Buildings) continue;
                _kinds[bx, bz] = CityLayout.BlockKind.Park;
                break;
            }
        int plazas = 0;
        foreach (int i in order)
        {
            int bx = i / blocksZ, bz = i % blocksZ;
            if (_kinds[bx, bz] != CityLayout.BlockKind.Buildings || plazas >= 2) continue;
            if (_rng.NextDouble() < Theme.plazaChance) { _kinds[bx, bz] = CityLayout.BlockKind.Plaza; plazas++; }
        }
    }

    // ─────────────────────────── skyline ───────────────────────────

    /// <summary>
    /// A lot's height: uniform in the theme's range, pulled toward tall near the skyline core and low far
    /// from it (heightClustering), with the odd tower punching through and low walk-ups in between.
    /// </summary>
    float LotHeight(Vector2 hr, Vector3 lotLocal, bool boundary)
    {
        float u = (float)_rng.NextDouble();
        float span = Mathf.Max(_xs[blocksX], _zs[blocksZ]);
        float core = Mathf.Clamp01(1f - Vector3.Distance(new Vector3(lotLocal.x, 0f, lotLocal.z), _core) / (0.6f * span));
        core = core * core * (3f - 2f * core);
        float clustered = Mathf.Lerp(u * 0.55f, 0.45f + u * 0.55f, core);
        float h = Mathf.Lerp(hr.x, hr.y, Mathf.Lerp(u, clustered, Theme.heightClustering));
        double roll = _rng.NextDouble();
        if (boundary) return h;
        if (roll < Theme.towerChance * (0.4f + 1.2f * core)) return hr.y * Range(1.35f, 1.9f);
        if (roll > 1.0 - Theme.lowriseChance * (1.3f - core)) return Range(7.5f, 13.5f);
        return h;
    }

    /// <summary>Stepped crown and spire on a roof (row-local centre cx, cz; footprint w × d; roof at h).</summary>
    void Crown(Transform row, float cx, float cz, float w, float d, float h, Color color, Material trim)
    {
        if (w < 5f || d < 5f) return;
        Material lit = Mat(color * 1.05f, 0.3f, color * 0.45f);   // floodlit stone
        float y = h, f = 0.8f;
        int tiers = 2 + _rng.Next(2);
        for (int t = 0; t < tiers; t++)
        {
            float th = Range(2.4f, 3.6f);
            Box("Crown", row, new Vector3(cx, y + th * 0.5f, cz), new Vector3(w * f, th, d * f), lit, false);
            Box("CrownCap", row, new Vector3(cx, y + th + 0.08f, cz), new Vector3(w * f + 0.3f, 0.16f, d * f + 0.3f), trim, false);
            y += th; f *= 0.68f;
        }
        float spire = Range(4f, 9f) * (h > 45f ? 1.6f : 1f);
        Box("Spire", row, new Vector3(cx, y + spire * 0.5f, cz), new Vector3(0.22f, spire, 0.22f), Mat(new Color(0.55f, 0.56f, 0.58f), 0.8f), false);
        Prim(PrimitiveType.Sphere, "Beacon", row, new Vector3(cx, y + spire + 0.15f, cz), Vector3.one * 0.35f,
             Mat(new Color(0.4f, 0.02f, 0.02f), 0.5f, new Color(3f, 0.15f, 0.1f)), false);
    }

    /// <summary>A free-standing box building centred on <paramref name="t"/>: walls y0..y1, windows on floors f0..f1 on all four faces.</summary>
    void TowerBox(Transform t, float w, float d, float y0, float y1, int f0, int f1, Material facade, Material trim, WinPlan plan, float lit)
    {
        WallBlock(t, -w * 0.5f, w * 0.5f, y0, y1, -d * 0.5f, d * 0.5f, facade);
        Box("Coping", t, new Vector3(0f, y1 + 0.1f, 0f), new Vector3(w + 0.3f, 0.2f, d + 0.3f), trim, false);
        WindowGrid(t, Face.Front, -w * 0.5f, w * 0.5f, d * 0.5f, f0, f1, lit, plan, trim);
        WindowGrid(t, Face.Back, -w * 0.5f, w * 0.5f, -d * 0.5f, f0, f1, lit, plan, trim);
        WindowGrid(t, Face.Start, -d * 0.5f, d * 0.5f, -w * 0.5f, f0, f1, lit, plan, trim);
        WindowGrid(t, Face.End, -d * 0.5f, d * 0.5f, w * 0.5f, f0, f1, lit, plan, trim);
    }

    Material LobbyGlass() => Mat(new Color(0.1f, 0.09f, 0.07f), 0.9f, new Color(0.9f, 0.75f, 0.5f));

    // ─────────────────────────── plaza ───────────────────────────

    /// <summary>An open plaza with one glass-and-concrete tower in the middle, trees and benches around it.</summary>
    void BuildPlaza(Transform block, Vector3 c)
    {
        var t = new GameObject("PlazaTower").transform;
        t.SetParent(block, false);
        t.localPosition = c + Vector3.up * sidewalkHeight;
        float w = _bs.x * Range(0.42f, 0.56f), d = _bs.y * Range(0.42f, 0.56f);
        int floors = Mathf.Max(8, Mathf.RoundToInt(Theme.buildingHeight.y * Range(1.1f, 1.5f) / FloorH));
        float h = floors * FloorH + 0.8f;
        Color col = Theme.facadeColors[_rng.Next(Theme.facadeColors.Length)];
        Material facade = Mat(col, 0.25f, null, WallTex[1], WallTile[1]);
        Material trim = Mat(Color.Lerp(Theme.trimColor, new Color(0.5f, 0.5f, 0.5f), 0.2f), 0.4f);
        var plan = new WinPlan { main = Styles[_rng.NextDouble() < 0.5 ? "Modern" : "Ribbon"], floors = floors };
        _towers.Add((t, w, d));
        TowerBox(t, w, d, 0f, h, 1, floors, facade, trim, plan, Theme.windowLitChance);
        Box("Lobby", t, new Vector3(0f, 1.6f, 0f), new Vector3(w + 0.12f, 3f, d + 0.12f), LobbyGlass(), false);
        if (_rng.NextDouble() < 0.6) Crown(t, 0f, 0f, w, d, h, col, trim);

        // Trees and benches in the open ring around the tower.
        Material foliage = Mat(Theme.grassColor * 0.7f, 0.1f), bark = Mat(new Color(0.14f, 0.09f, 0.06f), 0.1f);
        Material wood = Mat(new Color(0.33f, 0.21f, 0.12f), 0.2f), iron = Mat(new Color(0.06f, 0.06f, 0.065f), 0.45f);
        float rx = (w * 0.5f + _bs.x * 0.5f) * 0.5f, rz = (d * 0.5f + _bs.y * 0.5f) * 0.5f;
        foreach (var (sx, sz) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
        {
            Vector3 at = new Vector3(sx * rx, 0f, sz * rz);
            Occupy(t, at);
            var tree = Model("Tree", t, at, Quaternion.Euler(0f, Mathf.Repeat(at.x * 37f + at.z * 101f, 360f), 0f), slot => slot == "Foliage" ? foliage : bark, Range(0.9f, 1.2f));
            if (tree != null) Capsule(tree, new Vector3(0f, 1.5f, 0f), 0.2f, 3f);
        }
        foreach (var n in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
        {
            float r = Mathf.Abs(n.x) > 0.5f ? rx : rz;
            Vector3 at = n * r;
            Occupy(t, at);
            var bench = Model("Bench", t, at, Quaternion.LookRotation(-n), slot => slot == "Wood" ? wood : iron);
            if (bench != null) Box(bench, new Vector3(0f, 0.24f, 0f), new Vector3(1.8f, 0.48f, 0.5f));
        }
    }

    // ─────────────────────────── art-deco supertower ───────────────────────────

    /// <summary>
    /// The skyline's landmark: a wide base filling the block, a tall shaft with setbacks, a stepped crown
    /// lit in slowly changing colours, a mast and an antenna with a beacon. Visible from everywhere.
    /// </summary>
    void BuildDecoTower(Transform block, Vector3 c)
    {
        var t = new GameObject("DecoTower").transform;
        t.SetParent(block, false);
        t.localPosition = c + Vector3.up * sidewalkHeight;
        Color stone = new Color(0.76f, 0.72f, 0.62f);
        Material facade = Mat(stone, 0.25f, null, WallTex[1], WallTile[1]);
        Material trim = Mat(stone * 0.82f, 0.3f);
        var plan = new WinPlan { main = Styles["Sash"], floors = 999 };
        float lit = Mathf.Max(0.55f, Theme.windowLitChance);

        // Base: six floors over the whole lot, lobby glass all round.
        float bw = _bs.x, bd = _bs.y;
        int f = 6;
        _towers.Add((t, bw, bd));
        TowerBox(t, bw, bd, 0f, f * FloorH, 1, f, facade, trim, plan, lit);
        Box("Lobby", t, new Vector3(0f, 1.6f, 0f), new Vector3(bw + 0.12f, 3f, bd + 0.12f), LobbyGlass(), false);
        foreach (var n in new[] { Vector3.forward, Vector3.back })   // entrance canopies on the long faces
            Box("Canopy", t, n * (bd * 0.5f + 0.9f) + Vector3.up * 3.4f, new Vector3(7f, 0.25f, 1.8f), trim, false);

        // Shaft with setbacks.
        float sd = Mathf.Max(12f, bd - 8f), sw = Mathf.Min(bw - 10f, sd * 1.3f);
        foreach (var (shrink, n) in new[] { (0f, 22), (4f, 6), (8f, 4) })
        {
            float w = Mathf.Max(6f, sw - shrink), d = Mathf.Max(6f, sd - shrink);
            TowerBox(t, w, d, f * FloorH, (f + n) * FloorH, f, f + n, facade, trim, plan, lit);
            f += n;
        }
        float y = f * FloorH;

        // Crown: stepped, floodlit, colour cycling.
        Material crown = Mat(new Color(0.86f, 0.83f, 0.76f), 0.4f, new Color(1.5f, 1.4f, 1.15f));
        float cw = Mathf.Max(6f, sw - 12f), cd = Mathf.Max(6f, sd - 12f);
        for (int i = 0; i < 3; i++)
        {
            Box("Crown", t, new Vector3(0f, y + 1.5f, 0f), new Vector3(cw, 3f, cd), crown, false);
            Box("CrownCap", t, new Vector3(0f, y + 3.05f, 0f), new Vector3(cw + 0.4f, 0.12f, cd + 0.4f), trim, false);
            y += 3f; cw *= 0.75f; cd *= 0.75f;
        }
        if (Application.isPlaying)
            t.gameObject.AddComponent<LandmarkGlow>().Init(crown, Theme.neonColors, 1.6f);

        // Mast, antenna, beacon.
        Material metal = Mat(new Color(0.6f, 0.62f, 0.64f), 0.8f);
        Prim(PrimitiveType.Cylinder, "Mast", t, new Vector3(0f, y + 7f, 0f), new Vector3(2.4f, 7f, 2.4f), crown, false);
        Prim(PrimitiveType.Cylinder, "MastTop", t, new Vector3(0f, y + 15f, 0f), new Vector3(1.2f, 1f, 1.2f), metal, false);
        Box("Antenna", t, new Vector3(0f, y + 16f + 8f, 0f), new Vector3(0.25f, 16f, 0.25f), metal, false);
        Prim(PrimitiveType.Sphere, "Beacon", t, new Vector3(0f, y + 32.3f, 0f), Vector3.one * 0.6f,
             Mat(new Color(0.4f, 0.02f, 0.02f), 0.5f, new Color(4f, 0.2f, 0.1f)), false);
    }

    // ─────────────────────────── billboard square ───────────────────────────

    static readonly string[] AdTexts =
    {
        "FIZZ COLA", "LIVE TONIGHT", "NOODLES 24H", "THE MUSICAL", "BREAKING NEWS", "SALE 50%", "BURGERS",
        "KICKS", "DANCE ALL NIGHT", "PIZZA SLICE", "HOTEL", "COMEDY", "NEW PHONE", "SUPER JUICE", "BIG SHOW", "JEANS",
    };

    /// <summary>
    /// Huge glowing ad screens on every tall front around one intersection near the skyline core.
    /// Returns the lots it covered (no fire escapes go over the screens).
    /// </summary>
    HashSet<Lot> BillboardSquare(Vector3 spawnCenter)
    {
        var covered = new HashSet<Lot>();
        if (blocksX < 2 || blocksZ < 2) return covered;
        Vector3 best = Vector3.zero; float bestD = float.MaxValue;
        for (int i = 1; i < blocksX; i++)
        for (int j = 1; j < blocksZ; j++)
        {
            var p = new Vector3(_xs[i], 0f, _zs[j]);
            if ((p - spawnCenter).magnitude < 35f) continue;
            float d = (p - _core).sqrMagnitude + 400f;   // near the core, but not the landmark's own corner
            if (_kinds != null && NearLandmark(p)) d += 2500f;
            if (d < bestD) { bestD = d; best = p; }
        }
        if (bestD == float.MaxValue) return covered;

        var g = Group("BillboardSquare");
        int ad = _rng.Next(AdTexts.Length);
        foreach (var lot in _lots)
        {
            if (lot == _meetingLot || lot.protrudes || !lot.usable) continue;
            Vector3 local = _root.InverseTransformPoint(lot.front);
            if ((local - best).magnitude > 30f || lot.frontTop < 12f) continue;
            float top = Mathf.Min(lot.frontTop - 1f, 32f), cx = lot.x0 + lot.w * 0.5f, pw = lot.w - 0.6f;
            if (pw < 3f) continue;
            for (float y = 9f; y + 4f < top;)
            {
                float h = Mathf.Min(Range(4.5f, 8f), top - y);
                Color neon = Theme.neonColors[_rng.Next(Theme.neonColors.Length)];
                Box("BillboardFrame", lot.row, new Vector3(cx, y + h * 0.5f, 0.2f), new Vector3(pw + 0.3f, h + 0.3f, 0.2f), Mat(new Color(0.03f, 0.03f, 0.035f), 0.4f), false);
                Box("Billboard", lot.row, new Vector3(cx, y + h * 0.5f, 0.34f), new Vector3(pw, h, 0.1f), Mat(neon * 0.2f, 0.5f, neon * 1.1f), false);
                SignText(lot.row, AdTexts[ad++ % AdTexts.Length], new Vector3(cx, y + h * 0.5f, 0.41f), new Vector2(pw * 0.85f, h * 0.55f), Color.white);
                y += h + 0.6f;
            }
            covered.Add(lot);
        }
        // Colour spill on the street from the screens.
        for (int k = 0; k < 4; k++)
        {
            float a = k * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
            PointLight(g, "ScreenGlow", best + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 9f + Vector3.up * 9f,
                       Theme.neonColors[k % Theme.neonColors.Length], 14f, 24f);
        }
        return covered;
    }

    bool NearLandmark(Vector3 p)
    {
        for (int bx = 0; bx < blocksX; bx++)
        for (int bz = 0; bz < blocksZ; bz++)
            if (_kinds[bx, bz] == CityLayout.BlockKind.Landmark && (BlockCenter(bx, bz) - p).magnitude < 45f) return true;
        return false;
    }

    // ─────────────────────────── elevated subway ───────────────────────────

    /// <summary>The viaduct's flat x (themes with an elevated line).</summary>
    public float TrackX { get; private set; }

    /// <summary>
    /// A green steel viaduct down one inner north-south street: girders and a deck at 7 m, column pairs on
    /// the curbs (never in an intersection or on a lamp), and two trains running on it (local scenery,
    /// moved by <see cref="ElevatedTrain"/> from the shared clock). Buffered terminals end over the ring road.
    /// </summary>
    void BuildElevatedLine(float maxZ, float edge)
    {
        if (blocksX < 2) return;
        float X = _xs[1 + _rng.Next(blocksX - 1)];
        TrackX = X;
        var g = Group("ElevatedLine");
        // Keep the entire deck street-side of the boundary sidewalks and projecting signs.
        float z0 = -HalfRoad, z1 = maxZ + HalfRoad;
        const float deckY = 7.2f;
        Material steel = Mat(new Color(0.2f, 0.32f, 0.27f), 0.45f), dark = Mat(new Color(0.08f, 0.09f, 0.09f), 0.4f);
        Material rail = Mat(new Color(0.45f, 0.45f, 0.47f), 0.85f);

        foreach (float sx in new[] { -2.7f, 2.7f })
            BoxMinMax("Girder", g, X + sx - 0.3f, X + sx + 0.3f, deckY - 1.2f, deckY, z0, z1, steel, false);
        BoxMinMax("Deck", g, X - 3.3f, X + 3.3f, deckY, deckY + 0.3f, z0, z1, dark);   // solid: it keeps the rain off
        foreach (float sx in new[] { -3.25f, 3.25f })
            BoxMinMax("Parapet", g, X + sx - 0.08f, X + sx + 0.08f, deckY + 0.3f, deckY + 0.9f, z0, z1, steel, false);
        foreach (float track in new[] { -1.6f, 1.6f })
            foreach (float r in new[] { -0.72f, 0.72f })
                BoxMinMax("Rail", g, X + track + r - 0.04f, X + track + r + 0.04f, deckY + 0.3f, deckY + 0.45f, z0, z1, rail, false);

        var warning = Mat(new Color(.9f,.45f,.04f), .4f);
        var red = Mat(new Color(.7f,.02f,.01f), .4f, new Color(2f,.025f,.01f));
        foreach (float end in new[] { z0 + .45f, z1 - .45f })
        foreach (float track in new[] { X - 1.6f, X + 1.6f })
        {
            Box("Buffer", g, new(track,deckY+.9f,end),new(2.86f,1.2f,.62f),steel,false);
            Box("Stop beam",g,new(track,deckY+1.38f,end),new(2.9f,.27f,.7f),warning,false);
            foreach (int side in new[]{-1,1})
                Box("Stop lamp",g,new(track+side,deckY+1.69f,end),new(.22f,.26f,.22f),red,false);
        }

        float cx = HalfRoad + 0.35f;
        for (float z = -edge + 2f; z < maxZ + edge - 2f; z += 9f)
        {
            bool nearCross = false;
            foreach (float l in _zs) if (Mathf.Abs(z - l) < HalfRoad + 1.2f) nearCross = true;
            if (nearCross) continue;
            Vector3 a = new Vector3(X - cx, sidewalkHeight, z), b = new Vector3(X + cx, sidewalkHeight, z);
            if (!Free(a, 1.1f) || !Free(b, 1.1f)) continue;
            // Retain the original reservations for seeded street prop draws.
            _occupied.Add(_root.TransformPoint(a));
            _occupied.Add(_root.TransformPoint(b));
            _supports.Add((g,steel,a,b));
        }

        if (Application.isPlaying)
        {
            var trains = new GameObject("ElevatedTrains");
            trains.transform.SetParent(_root, false);
            trains.AddComponent<ElevatedTrain>().Init(X, deckY + 0.3f, z0, z1, Seed);
        }
    }

    // ─────────────────────────── park pieces ───────────────────────────

    readonly List<(Transform parent, Material steel, Vector3 a, Vector3 b)> _supports = new();

    // Doors are chosen after the rail route. Build complete pairs only where
    // neither foot obstructs a doorway or an alley mouth.
    void BuildSupports()
    {
        const float deckY = 7.2f;
        foreach (var (g,steel,a,b) in _supports)
        {
            if (!ApproachClear(a) || !ApproachClear(b)) continue;
            float z = a.z;
            foreach (var p in new[] { a, b })
            {
                BoxMinMax("Column", g, p.x - 0.22f, p.x + 0.22f, 0f, deckY - 1.2f, z - 0.22f, z + 0.22f, steel);
                BoxMinMax("ColumnFoot", g, p.x - 0.35f, p.x + 0.35f, 0f, 0.5f, z - 0.35f, z + 0.35f, steel, false);
            }
            BoxMinMax("CrossBeam", g, a.x - .3f, b.x + .3f, deckY - 1.9f, deckY - 1.2f, z - .3f, z + .3f, steel, false);
        }
    }

    void ParkFountain(Transform p, Vector3 at)
    {
        Material stone = Mat(new Color(0.42f, 0.41f, 0.4f), 0.35f), water = Mat(new Color(0.02f, 0.08f, 0.12f), 0.95f, new Color(0.02f, 0.25f, 0.35f));
        Prim(PrimitiveType.Cylinder, "FountainBasin", p, at + new Vector3(0f, 0.35f, 0f), new Vector3(5f, 0.3f, 5f), stone);
        Occupy(p, at);
        Prim(PrimitiveType.Cylinder, "FountainWater", p, at + new Vector3(0f, 0.66f, 0f), new Vector3(4.5f, 0.02f, 4.5f), water, false);
        Prim(PrimitiveType.Cylinder, "FountainPillar", p, at + new Vector3(0f, 1.3f, 0f), new Vector3(0.45f, 0.7f, 0.45f), stone);
        PointLight(p, "FountainLight", at + new Vector3(0f, 1.2f, 0f), new Color(0.3f, 0.85f, 1f), 5f, 8f);
    }

    /// <summary>A marble triumphal arch straddling the park's north-south path, floodlit from both sides.</summary>
    void ParkArch(Transform park, float hz)
    {
        var p = new GameObject("ParkArch").transform;   // stays square: moved as one piece
        p.SetParent(park, false);
        Material stone = Mat(new Color(0.84f, 0.8f, 0.72f), 0.3f, new Color(0.1f, 0.09f, 0.08f));
        Material trim = Mat(new Color(0.7f, 0.66f, 0.58f), 0.3f);
        const float openW = 4.6f, pier = 2.3f, depth = 2.8f, openH = 7.4f, spanTop = 8.6f;
        float total = openW + 2f * pier;
        foreach (float s in new[] { -1f, 1f })
        {
            Box("ArchPier", p, new Vector3(s * (openW * 0.5f + pier * 0.5f), openH * 0.5f, 0f), new Vector3(pier, openH, depth), stone);
            Box("ArchPlinth", p, new Vector3(s * (openW * 0.5f + pier * 0.5f), 0.4f, 0f), new Vector3(pier + 0.3f, 0.8f, depth + 0.3f), trim, false);
            // Rounded-ish top corners of the opening.
            Box("ArchCurve", p, new Vector3(s * (openW * 0.5f - 0.45f), openH - 0.45f, 0f), new Vector3(0.9f, 0.9f, depth), stone, false);
            Box("ArchCurve", p, new Vector3(s * (openW * 0.5f - 0.15f), openH - 1.2f, 0f), new Vector3(0.3f, 0.6f, depth), stone, false);
            Occupy(p, new Vector3(s * (openW * 0.5f + pier * 0.5f), 0f, 0f));
        }
        Box("ArchSpan", p, new Vector3(0f, (openH + spanTop) * 0.5f, 0f), new Vector3(total, spanTop - openH, depth), stone, false);
        Box("ArchCornice", p, new Vector3(0f, spanTop + 0.15f, 0f), new Vector3(total + 0.6f, 0.3f, depth + 0.5f), trim, false);
        Box("ArchAttic", p, new Vector3(0f, spanTop + 1.5f, 0f), new Vector3(total - 0.2f, 2.4f, depth - 0.2f), stone, false);
        Box("ArchCap", p, new Vector3(0f, spanTop + 2.85f, 0f), new Vector3(total + 0.2f, 0.3f, depth + 0.2f), trim, false);
        foreach (float s in new[] { -1f, 1f })
            PointLight(p, "ArchFlood", new Vector3(0f, 1.2f, s * 5f), new Color(1f, 0.88f, 0.7f), 10f, 14f);
    }

    // ─────────────────────────── roofs that don't match ───────────────────────────

    /// <summary>Low buildings get a gable, a mansard or an extra storey over one half, so roof lines step. False = a flat roof as usual.</summary>
    bool Lopsided(Transform row, float x, float w, float h, float depth, float inset, int floors, WinStyle style, WinPlan plan, Material wall, Material trim)
    {
        if (style.modern || floors > 7 || w < 4.5f || depth < 5f) return false;
        float pick = Hash01(row.TransformPoint(new Vector3(x + w * .5f, 57f, 0f)));
        Material tiles = Mat(pick * 13f % 1f < .5f ? new Color(.24f, .12f, .10f) : new Color(.13f, .16f, .19f), .25f);
        if (pick < .24f) { Roof(row, x, w, h, -depth, -inset, 1.6f + w * .22f, tiles, wall, pick < .12f); return true; }
        if (pick > .56f) return false;
        // One more storey on one side, set back a little, under its own small roof.
        bool left = pick * 29f % 1f < .5f;
        float part = w * Mathf.Lerp(.42f, .62f, pick * 7f % 1f), a = left ? x : x + w - part, front = -inset - .5f, top = h + FloorH + .1f;
        WallBlock(row, a, a + part, h - .01f, top, -depth, front, wall);
        int cols = Mathf.Max(1, Mathf.FloorToInt((part - .8f) / 2.2f));
        var kit = Kit("Win_Sash_Lite") ?? Kit("Win_Sash");
        var glass = InteriorMat();
        if (kit != null && glass != null)
            for (int i = 0; i < cols; i++)
            {
                Vector3 at = new Vector3(a + (i + .5f) * part / cols, h, front + .005f);
                float s = Hash01(row.TransformPoint(at));
                AddKit(row, kit, Matrix4x4.Translate(at), slot => slot == "Glass" ? glass : trim, new Color(s, s < Theme.windowLitChance ? .5f : 0f, 0f, 1f));
            }
        if (pick < .42f) Roof(row, a, part, top, -depth, front, 1.3f + part * .2f, tiles, wall, left);
        else RoofEdge(row, a, part, top, front, style, trim);
        return true;
    }

    /// <summary>A pitched roof: ridge along the row, or (side) running back from a street gable.</summary>
    void Roof(Transform row, float x, float w, float y, float z0, float z1, float rise, Material tiles, Material wall, bool side)
    {
        const float o = .3f;
        var mesh = new Mesh { name = "Building" };
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var roof = new List<int>(); var gable = new List<int>();
        void Face(List<int> tri, params Vector3[] p)
        {
            int s = v.Count;
            var n = Vector3.Cross(p[1] - p[0], p[2] - p[0]).normalized;
            Vector3 u = Mathf.Abs(n.y) > .95f ? Vector3.right : Vector3.Cross(Vector3.up, n).normalized, t = Vector3.Cross(n, u);
            foreach (var q in p) { v.Add(q); uv.Add(new Vector2(Vector3.Dot(q, u), Vector3.Dot(q, t))); }
            for (int i = 2; i < p.Length; i++) tri.AddRange(new[] { s, s + i - 1, s + i });
        }
        float x1 = x + w, mx = x + w * .5f, mz = (z0 + z1) * .5f, top = y + rise, low = y - .12f;
        if (side)
        {
            Vector3 f = new(mx, top, z1 + o), k = new(mx, top, z0);
            Face(roof, new(x, low, z1 + o), new(x, low, z0), k, f); Face(roof, new(x1, low, z0), new(x1, low, z1 + o), f, k);
            Face(gable, new(x1, y, z1), new(x, y, z1), new(mx, top - .1f, z1)); Face(gable, new(x, y, z0), new(x1, y, z0), new(mx, top - .1f, z0));
        }
        else
        {
            Vector3 l = new(x, top, mz), r = new(x1, top, mz);
            Face(roof, new(x1, low, z1 + o), new(x, low, z1 + o), l, r); Face(roof, new(x, low, z0), new(x1, low, z0), r, l);
            Face(gable, new(x, y, z1), new(x, y, z0), new(x, top, mz)); Face(gable, new(x1, y, z0), new(x1, y, z1), new(x1, top, mz));
        }
        // Eaves seen from below. Their own vertices: shared ones would average the two normals to nothing (black, fogless).
        int top0 = v.Count;
        for (int i = 0; i < top0; i++) { v.Add(v[i]); uv.Add(uv[i]); }
        for (int i = 0, n = roof.Count; i < n; i += 3) { roof.Add(top0 + roof[i]); roof.Add(top0 + roof[i + 2]); roof.Add(top0 + roof[i + 1]); }
        mesh.SetVertices(v); mesh.SetUVs(0, uv);
        mesh.subMeshCount = 2; mesh.SetTriangles(roof, 0); mesh.SetTriangles(gable, 1);
        mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        _meshes.Add(mesh);
        var go = new GameObject("PitchedRoof");
        go.transform.SetParent(row, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { tiles, wall };
        _static.Add(go);
        _count++;
    }
}
