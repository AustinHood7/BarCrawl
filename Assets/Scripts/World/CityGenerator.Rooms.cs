using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Real rooms behind the street windows: a shop or bar front is cut open and a furnished room (ArtSource/PaintedWorld/rooms.py,
/// people.py) stands behind the glass, lit by its own shader (Resources/CityProps/RoomPaint.shader). Looks only: the building's
/// collider stays solid. Every choice comes from a private random seeded by the lot, never the city RNG, so machines agree.
/// </summary>
public partial class CityGenerator
{
    const float RoomTop = 2.95f, SillY = .5f, PaneTop = 2.78f;

    class ShopKind
    {
        public string[] wall, floor, window; public Color paint, tiles; public bool cool, clerk = true, wood;
    }

    static ShopKind Shop(string wall, string floor, string window, Color paint, Color tiles, bool cool = false, bool wood = false, bool clerk = true) =>
        new() { wall = wall.Split(' '), floor = floor.Split(' '), window = window.Split(' '), paint = paint, tiles = tiles, cool = cool, wood = wood, clerk = clerk };

    static readonly Color Cream = new(.86f, .78f, .60f), Mint = new(.42f, .62f, .52f), Brick = new(.55f, .24f, .18f), Pine = new(.62f, .42f, .25f), Slate = new(.36f, .38f, .42f), Navy = new(.20f, .28f, .42f);

    static ShopKind KindOf(string name) => name switch
    {
        "CORNER GROCER" => Shop("Goods Fridge Goods", "Gondola Fruit", "Plants", Cream, Mint, true),
        "DELI" => Shop("Meat Goods Fridge", "Table Gondola", "Bowls Cakes", Cream, Brick),
        "BAKERY" => Shop("Bread", "Table", "Cakes", new(.80f, .60f, .42f), Cream),
        "BUTCHER" => Shop("Meat", "Meat", "Plants", new(.82f, .80f, .74f), Brick, true),
        "FISH MARKET" => Shop("Fridge Meat", "Ice", "Bowls", new(.45f, .62f, .68f), Cream, true),
        "SHOE REPAIR" or "COBBLER" => Shop("Tools Posters", "Bench", "Shoes", new(.50f, .46f, .28f), Pine, wood: true),
        "RECORDS" => Shop("Posters", "RecordBin", "Guitar Books", Navy, Pine, wood: true),
        "LAUNDROMAT" => Shop("Washers", "Bench", "Plants", Mint, Cream, true, clerk: false),
        "PAWN & LOAN" => Shop("Screens Goods", "Gondola", "Guitar", new(.52f, .50f, .26f), Brick),
        "TV REPAIR" => Shop("Screens Tools", "Bench", "Tools", Slate, Pine, wood: true),
        "BARBER" => Shop("Mirrors", "BarberChair", "Plants", Cream, new(.25f, .25f, .27f), true),
        "TATTOO" => Shop("Posters Mirrors", "BarberChair", "Plants Guitar", new(.42f, .20f, .26f), new(.24f, .22f, .22f)),
        "HARDWARE" or "LOCKSMITH" => Shop("Tools", "Gondola", "Tools", new(.62f, .55f, .36f), Pine, wood: true),
        "NOODLES" => Shop("Oven", "Table", "Bowls", Brick, Cream),
        "PIZZA" => Shop("Oven", "Table", "Plants", Mint, Brick),
        "TAILOR" => Shop("Cloth", "MannequinA MannequinB", "Shoes", new(.38f, .44f, .36f), Pine, wood: true),
        "BOOKS" => Shop("Books", "Table", "Books", new(.36f, .46f, .40f), Pine, wood: true),
        _ => Shop("Flowers", "Buckets", "Plants", Cream, Mint),   // florist
    };

    // ─────────────── the shell ───────────────

    class RoomMesh
    {
        public readonly List<Vector3> v = new(); public readonly List<Vector2> uv = new(); public readonly List<Color> c = new(); public readonly List<int> tri = new();
        public System.Random r;
        /// <summary>Corners counter-clockwise as seen from inside the room.</summary>
        public void Quad(Vector3 p, Vector3 q, Vector3 s, Vector3 t, Color col, float vary = .05f)
        {
            float k = 1f + ((float)r.NextDouble() * 2f - 1f) * vary; col *= k; col.a = 0f;
            int b = v.Count;
            v.Add(p); v.Add(q); v.Add(s); v.Add(t);
            for (int i = 0; i < 4; i++) { c.Add(col); uv.Add(Vector2.zero); }
            tri.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
        }
    }

    readonly List<(Material m, Transform row, Vector3 a, Vector3 b, Vector3 front)> _roomLamps = new();
    int _roomCount;

    /// <summary>Opens the front of a building between a..b (row-local x), from the sill to the top of the shop window.</summary>
    static void CutFront(Lot lot, List<(float a, float b, float y0, float y1)> holes)
    {
        var mesh = lot.lowerWall.GetComponent<MeshFilter>().sharedMesh;
        var v = new List<Vector3>(mesh.vertices); var n = new List<Vector3>(mesh.normals); var uv = new List<Vector2>(mesh.uv); var tri = new List<int>(mesh.triangles);
        tri.RemoveRange(0, 6);   // WallBlock lists the front first
        void Patch(float x0, float x1, float y0, float y1)
        {
            if (x1 - x0 < .001f || y1 - y0 < .001f) return;
            int s = v.Count;
            foreach (var p in new[] { new Vector3(x1, y0, 0f), new Vector3(x0, y0, 0f), new Vector3(x0, y1, 0f), new Vector3(x1, y1, 0f) }) { v.Add(p); n.Add(Vector3.forward); uv.Add(new Vector2(-p.x, p.y)); }
            tri.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
        }
        float x = lot.x0;
        holes.Sort((p, q) => p.a.CompareTo(q.a));
        foreach (var (a, b, y0, y1) in holes)
        {
            Patch(x, a, 0f, PaneTop);
            Patch(a, b, 0f, y0); Patch(a, b, y1, PaneTop);
            x = b;
        }
        Patch(x, lot.x0 + lot.w, 0f, PaneTop);
        Patch(lot.x0, lot.x0 + lot.w, PaneTop, lot.frontTop);
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
        mesh.RecalculateTangents();
    }

    /// <summary>Clear shop glass: the room is real, the pane only adds a little shine.</summary>
    Material PaneGlass()
    {
        const string key = "PaneGlass";
        if (_mats.TryGetValue(key, out var m) && m != null) return m;
        m = new Material(SeeThroughGlass()) { name = key };
        m.SetColor("_BaseColor", new Color(.50f, .58f, .66f, .06f));
        return _mats[key] = m;
    }

    bool RoomsAvailable => useModelProps && Kit("R_CTube") != null && Resources.Load<Shader>($"{propsFolder}/RoomPaint") is { isSupported: true };

    /// <summary>An empty room across the whole lot, its windows, and the two materials everything inside uses.</summary>
    (Material paint, Material glow, float x0, float x1, float back) RoomShell(Lot lot, System.Random r, Color paint, Color tiles, bool wood, Color lamp, float strength, Color fill, Color accent, float doorX, Vector2 door, params (float a, float b)[] windows)
    {
        var holes = new List<(float a, float b, float y0, float y1)>();
        foreach (var (a, b) in windows) holes.Add((a, b, SillY, PaneTop));
        holes.Add((doorX - .41f * door.x, doorX + .41f * door.x, .94f * door.y, 2.75f * door.y));   // behind R_Door's glass
        CutFront(lot, holes);
        float x0 = lot.x0 + .14f, x1 = lot.x0 + lot.w - .14f, back = -Mathf.Min(4.3f, lot.depth - .7f), cx = (x0 + x1) * .5f;
        Material Make(float glow)
        {
            var m = new Material(Resources.Load<Shader>($"{propsFolder}/RoomPaint")) { name = glow > 0f ? "RoomGlow" : "Room" };
            m.SetTexture("_PatchTex", Tex("Tex_Patches"));
            m.SetVector("_LampA", new Vector4(0f, 0f, 0f, strength)); m.SetVector("_LampB", new Vector4(0f, 0f, 0f, 2.5f));
            m.SetColor("_Lamp", lamp); m.SetColor("_Fill", fill); m.SetColor("_Accent", accent); m.SetFloat("_Glow", glow);
            _mats[$"{m.name}{_roomCount}"] = m;
            _roomLamps.Add((m, lot.row, new Vector3(Mathf.Min(cx, x0 + 1f), 2.55f, back * .45f), new Vector3(Mathf.Max(cx, x1 - 1f), 2.55f, back * .45f), new Vector3(cx, 1.7f, .1f)));
            return m;
        }
        Material mat = Make(0f), glowMat = Make(1f);
        _roomCount++;

        var q = new RoomMesh { r = r };
        const float y = .02f;
        // Floor: boards towards the window, or a chequered lino.
        int nx = Mathf.Max(2, Mathf.RoundToInt((x1 - x0) / (wood ? .22f : .42f))), nz = Mathf.Max(2, Mathf.RoundToInt(-back / (wood ? 1.4f : .42f)));
        float sx = (x1 - x0) / nx, sz = -back / nz;
        for (int i = 0; i < nx; i++)
        for (int k = 0; k < nz; k++)
        {
            float shift = wood ? (i * 37 % 10) * .1f * sz : 0f, za = Mathf.Max(back, -k * sz - shift), zb = Mathf.Max(back, -(k + 1) * sz - shift);
            if (wood && k == 0) za = 0f;
            if (za - zb < .01f) continue;
            var col = wood || (i + k) % 2 == 0 ? tiles : Color.Lerp(tiles, new Color(.92f, .88f, .78f), .62f);
            q.Quad(new(x0 + i * sx, y, zb), new(x0 + (i + 1) * sx, y, zb), new(x0 + (i + 1) * sx, y, za), new(x0 + i * sx, y, za), col, wood ? .14f : .06f);
        }
        Color low = Color.Lerp(paint, new Color(.16f, .10f, .07f), .55f), rail = new(.36f, .23f, .14f), ceiling = new(.70f, .66f, .58f);
        void Wall(Vector3 a, Vector3 b)
        {
            void Band(float y0, float y1, Color col, float v = .04f) => q.Quad(new(a.x, y0, a.z), new(b.x, y0, b.z), new(b.x, y1, b.z), new(a.x, y1, a.z), col, v);
            Band(y, .92f, low); Band(.92f, 1.0f, rail); Band(1.0f, RoomTop, paint);
        }
        Wall(new(x1, 0f, back), new(x0, 0f, back)); Wall(new(x0, 0f, back), new(x0, 0f, -.02f)); Wall(new(x1, 0f, -.02f), new(x1, 0f, back));
        q.Quad(new(x1, RoomTop, back), new(x0, RoomTop, back), new(x0, RoomTop, 0f), new(x1, RoomTop, 0f), ceiling);
        foreach (var (a, b) in windows)   // the window board, and the reveal around the opening
        {
            const float d = .52f, s = SillY + .02f;
            Color board = new(.50f, .33f, .20f);
            q.Quad(new(a, s, -d), new(b, s, -d), new(b, s, 0f), new(a, s, 0f), board);
            q.Quad(new(a, y, -d), new(b, y, -d), new(b, s, -d), new(a, s, -d), low);
            q.Quad(new(a, SillY, -.14f), new(a, SillY, 0f), new(a, PaneTop, 0f), new(a, PaneTop, -.14f), rail);
            q.Quad(new(b, SillY, 0f), new(b, SillY, -.14f), new(b, PaneTop, -.14f), new(b, PaneTop, 0f), rail);
            q.Quad(new(a, PaneTop, 0f), new(b, PaneTop, 0f), new(b, PaneTop, -.14f), new(a, PaneTop, -.14f), rail);
        }
        foreach (var (a, b, y0, y1) in holes)
            BoxMinMax("Pane", lot.row, a, b, y0, y1, -.035f, -.025f, PaneGlass(), false)
                .GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var mesh = new Mesh { name = "Building" };   // bent vertex by vertex with its wall, like every "Building"
        mesh.SetVertices(q.v); mesh.SetUVs(0, q.uv); mesh.SetColors(q.c); mesh.SetTriangles(q.tri, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        _meshes.Add(mesh);
        var go = new GameObject("RoomShell");
        go.transform.SetParent(lot.row, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _static.Add(go);
        _count++;
        return (mat, glowMat, x0, x1, back);
    }

    /// <summary>A painted model inside a room: its glowing parts glow, everything else takes the room's light.</summary>
    void InRoom(Lot lot, string kit, Vector3 pos, float yaw, Vector3 scale, Material paint, Material glow)
    {
        var k = Kit(kit);
        if (k == null || k.prop.Individual) return;
        if (!_batches.TryGetValue(lot.row, out var byMat)) _batches[lot.row] = byMat = new();
        var m = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), scale);
        foreach (var s in k.surfaces)
        {
            var mat = s.slot == "PaintedGlow" ? glow : paint;
            if (!byMat.TryGetValue(mat, out var list)) byMat[mat] = list = new List<CombineInstance>();
            list.Add(new CombineInstance { mesh = s.mesh, subMeshIndex = s.index, transform = m * s.local });
        }
    }

    // ─────────────── shops ───────────────

    static readonly string[] Clerks = { "R_PClerkA", "R_PClerkB", "R_PClerkC" }, Callers = { "R_PBrowseA", "R_PBrowseB", "R_PStandA", "R_PStandB" }, Sitters = { "R_PSitA", "R_PSitB", "R_PSitC" };

    string ShopName(Lot lot) => ShopNames[(int)(Hash01(lot.front + Vector3.up * 9f) * ShopNames.Length)];

    /// <summary>Furnishes the room behind a shop window. False if the models are missing.</summary>
    bool ShopRoom(Lot lot, float a, float b, float doorX, bool lit)
    {
        if (!RoomsAvailable || lot.lowerWall == null) return false;
        var r = new System.Random((int)(Hash01(lot.front + Vector3.up * 13f) * 1e6f));
        float R(float lo, float hi) => lo + (float)r.NextDouble() * (hi - lo);
        string One(string[] of) => of[r.Next(of.Length)];
        var kind = KindOf(ShopName(lot));
        Color lamp = kind.cool ? new Color(.92f, 1f, .92f) : new Color(1f, .74f, .44f);
        // Closed for the night: only what the street gives, and a lamp somebody left on at the back.
        var (paint, glow, x0, x1, back) = RoomShell(lot, r, kind.paint, kind.tiles, kind.wood, lit ? lamp : new Color(.45f, .60f, 1f), lit ? 1.15f : .10f,
            lit ? lamp * .10f : new Color(.030f, .040f, .065f), new Color(1f, .62f, .32f, lit ? 0f : .10f), doorX, new Vector2(1.05f, 1f), (a, b));
        void Put(string kit, float x, float y, float z, float yaw = 0f, float s = 1f, float sx = 0f) => InRoom(lot, kit, new Vector3(x, y, z), yaw, new Vector3(sx > 0f ? sx : s, s, s), paint, glow);
        const float y = .02f;
        float wide = x1 - x0;

        int units = Mathf.Max(1, Mathf.FloorToInt(wide / 1.95f));
        for (int i = 0; i < units; i++) Put("R_B" + kind.wall[i % kind.wall.Length], x0 + (i + .5f) * wide / units, y, back + .02f, 0f, 1f, Mathf.Min(1.25f, wide / units / 2.02f));
        if (wide > 4.2f)
        {
            Put("R_B" + kind.wall[^1], x0 + .02f, y, back * .5f - .25f, 90f);
            Put("R_BPosters", x1 - .02f, y, back * .5f - .1f, -90f);
        }
        // The counter stands at the far end, the rest of the floor is stock.
        float from = x0 + (wide > 4.2f ? 1.35f : .9f), to = x1 - .9f;
        int slots = Mathf.Max(1, Mathf.FloorToInt((to - from) / 1.9f) + 1), till = kind.clerk ? r.Next(slots) : -1;
        for (int i = 0; i < slots; i++)
        {
            float x = slots == 1 ? (from + to) * .5f : Mathf.Lerp(from, to, i / (slots - 1f));
            if (i == till)
            {
                Put("R_MCounter", x, y, back + 1.75f);
                if (lit) Put(One(Clerks), x - .2f, y, back + 1.2f, R(-14f, 14f));
                if (lit && r.NextDouble() < .6) Put(One(Callers), x + R(-.3f, .3f), y, back + 2.45f, 180f + R(-25f, 25f));
                continue;
            }
            string thing = kind.floor[i % kind.floor.Length];
            float z = back * .52f + R(-.12f, .12f);
            Put("R_M" + thing, x, y, z, thing is "Table" or "BarberChair" ? R(-25f, 25f) : 0f);
            if (!lit) continue;
            if (thing == "BarberChair") { if (r.NextDouble() < .6) Put(One(Callers), x + .72f, y, z - .15f, -75f); }
            else if (thing != "Table" && r.NextDouble() < .45) Put(One(Callers), x + R(-.4f, .4f), y, z + .75f, 180f + R(-35f, 35f));
        }
        int shows = Mathf.Max(1, Mathf.FloorToInt((b - a) / 1.3f));
        for (int i = 0; i < shows; i++) Put("R_D" + kind.window[(i + units) % kind.window.Length], a + (i + .5f) * (b - a) / shows, SillY + .02f, -.27f, R(-6f, 6f));
        int lamps = Mathf.Max(1, Mathf.RoundToInt(wide / 2.3f));
        for (int i = 0; i < lamps; i++) Put(kind.cool ? "R_CTube" : "R_CPendant", x0 + (i + .5f) * wide / lamps, RoomTop, back * .45f);
        // What falls out of the window onto the sidewalk.
        if (lit) PointLight(lot.row, "ShopLight", new Vector3((a + b) * .5f, 1.75f, .95f), lamp, 2.4f, 5.2f);
        return true;
    }

    /// <summary>A roller shutter across a closed shop, often with somebody's tag on it.</summary>
    bool ShopShutter(Lot lot, float a, float b, float doorX)
    {
        if (Kit("R_Shutter") == null) return false;
        float h = Hash01(lot.front + Vector3.up * 17f);
        KitAt(lot.row, "R_Shutter", new Vector3((a + b) * .5f, 0f, .02f), Quaternion.identity, new Vector3(b - a, 1f, 1f), _ => ShopPaint(Hash01(lot.front + Vector3.up * 5f)));
        BoxMinMax("DoorDark", lot.row, doorX - .42f, doorX + .42f, .94f, 2.75f, 0f, .012f, WindowMat(0), false);
        if (h < .7f) KitAt(lot.row, h < .35f ? "R_TagA" : "R_TagB", new Vector3(Mathf.Lerp(a + 1.05f, b - 1.05f, h * 11f % 1f), 0f, .021f), Quaternion.identity, Vector3.one * Mathf.Min(1f, (b - a) / 2.2f), _ => null);
        return true;
    }

    /// <summary>After the city is bent: tell each room's materials where its lamps ended up.</summary>
    void PlaceRoomLamps()
    {
        foreach (var (m, row, a, b, front) in _roomLamps)
        {
            if (m == null || row == null) continue;
            Vector4 World(Vector3 p, float w) { Vector3 q = row.TransformPoint(BentKit(row, Matrix4x4.Translate(p)).GetColumn(3)); return new Vector4(q.x, q.y, q.z, w); }
            m.SetVector("_LampA", World(a, m.GetVector("_LampA").w)); m.SetVector("_LampB", World(b, m.GetVector("_LampB").w)); m.SetVector("_Front", World(front, 0f));
            m.SetFloat("_FloorY", row.position.y);
        }
        _roomLamps.Clear();
        _roomCount = 0;
        RoomCuller.Watch(_root);
    }
}
