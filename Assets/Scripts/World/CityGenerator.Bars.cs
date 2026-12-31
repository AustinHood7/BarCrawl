using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Crawl bars you walk into. What a bar is (kind, menu, goods, tonight's event) comes from <see cref="BarConcept"/>; this
/// builds the room for it: the ground floor of the lot is hollowed out, the counter goes on the back or a side wall, and
/// the kind's furniture is dealt along the walls with a clear way from the door to the counter. Every choice draws from a
/// private random seeded by (city, bar), never the city RNG, so machines agree and nothing is synced.
/// Walls, floor and glass belong to the building row; everything else sits in <see cref="Lot.interior"/>, a twin of the
/// row that <see cref="BarInterior"/> stops drawing from far away.
/// </summary>
public partial class CityGenerator
{
    sealed class BarStyle
    {
        public Color wall, low, floor, wood, lamp, neon;
        public string sign, roof;                    // window neon, thing that hangs from the ceiling
        public string[] floorPieces, wallPieces;
        public int garlands;                         // rows of papel / pennants
    }

    // One neon colour per kind, all over: sign, door, spill, glow over the roof (CityLeads). No two alike, and none is home's warm white.
    static BarStyle StyleOf(BarKind kind) => kind switch
    {
        BarKind.Tiki => new() { wall = new(.20f,.42f,.36f), low = new(.42f,.27f,.13f), floor = new(.86f,.70f,.48f), wood = new(.52f,.33f,.16f), lamp = new(1f,.62f,.30f), neon = new(.05f,.95f,.85f), sign = "Int_PNeonPalm",
            floorPieces = new[] { "Table", "Int_PPlant", "Int_PTikiTorch", "Int_PBooth", "Int_PTikiTorch", "Table", "Int_PPlant" }, wallPieces = new[] { "Int_PTikiMaskA", "Int_PNeonPalm", "Int_PTikiMaskB", "Int_PMarlin", "Int_PLifebuoy", "Int_PTikiMaskA" }, garlands = 1 },
        BarKind.Pub => new() { wall = new(.20f,.30f,.20f), low = new(.27f,.15f,.08f), floor = new(.62f,.44f,.30f), wood = new(.33f,.17f,.08f), lamp = new(1f,.66f,.36f), neon = new(.20f,1f,.28f), sign = "Int_PNeonClover",
            floorPieces = new[] { "Int_PFireplace", "Int_PBooth", "Table", "Int_PJukebox", "Table", "Int_PBooth" }, wallPieces = new[] { "Int_PDartboard", "Int_PFramesA", "Int_PNeonClover", "Int_PCoats", "Int_PFramesB", "Int_PFramesC" }, garlands = 1 },
        BarKind.Lounge => new() { wall = new(.24f,.13f,.30f), low = new(.10f,.06f,.12f), floor = new(.34f,.22f,.20f), wood = new(.16f,.08f,.07f), lamp = new(1f,.55f,.42f), neon = new(.58f,.25f,1f), sign = "Int_PNeonMartini", roof = "Int_PChandelier",
            floorPieces = new[] { "Int_PSofa", "Int_PPiano", "Table", "Int_PPlant", "Int_PSofa", "Table" }, wallPieces = new[] { "Int_PFramesB", "Int_PNeonMartini", "Int_PFramesC", "Int_PFramesA" } },
        BarKind.Club => new() { wall = new(.10f,.07f,.17f), low = new(.05f,.04f,.08f), floor = new(.16f,.14f,.20f), wood = new(.10f,.09f,.14f), lamp = new(.95f,.25f,.95f), neon = new(1f,.15f,.62f), sign = "Int_PNeonBolt", roof = "Int_PDiscoBall",
            floorPieces = new[] { "Int_PDJBooth", "Int_PSofa", "Int_PJukebox", "Table" }, wallPieces = new[] { "Int_PNeonBolt", "Int_PNeonBolt", "Int_PNeonMartini", "Int_PTV" } },
        BarKind.Biker => new() { wall = new(.34f,.13f,.10f), low = new(.13f,.10f,.09f), floor = new(.46f,.38f,.32f), wood = new(.22f,.12f,.07f), lamp = new(1f,.45f,.24f), neon = new(1f,.10f,.06f), sign = "Int_PNeonSkull",
            floorPieces = new[] { "Int_PMotorbike", "Int_PPoolTable", "Table", "Int_PKegs", "Int_PJukebox", "Table" }, wallPieces = new[] { "Int_PSkullWall", "Int_PNeonSkull", "Int_PCueRack", "Int_PDartboard", "Int_PFramesC", "Int_PSkullWall" } },
        BarKind.Arcade => new() { wall = new(.13f,.15f,.36f), low = new(.07f,.07f,.16f), floor = new(.26f,.22f,.38f), wood = new(.14f,.14f,.26f), lamp = new(.45f,.60f,1f), neon = new(.18f,.42f,1f), sign = "Int_PNeonGhost",
            floorPieces = new[] { "Int_PArcadeA", "Int_PArcadeB", "Int_PPinball", "Int_PArcadeB", "Int_PArcadeA", "Int_PArcadeA", "Int_PArcadeB", "Table" }, wallPieces = new[] { "Int_PNeonGhost", "Int_PTV", "Int_PNeonBolt", "Int_PFramesA" }, garlands = 1 },
        BarKind.Cantina => new() { wall = new(.74f,.38f,.16f), low = new(.10f,.40f,.40f), floor = new(.78f,.46f,.32f), wood = new(.46f,.24f,.12f), lamp = new(1f,.70f,.36f), neon = new(1f,.50f,.06f), sign = "Int_PNeonPepper",
            floorPieces = new[] { "Int_PCactus", "Table", "Int_PBooth", "Int_PCactus", "Table", "Int_PJukebox" }, wallPieces = new[] { "Int_PLuchaMasks", "Int_PNeonPepper", "Int_PFramesA", "Int_PFramesB" }, garlands = 3 },
        _ => new() { wall = new(.20f,.30f,.28f), low = new(.09f,.14f,.14f), floor = new(.40f,.46f,.44f), wood = new(.16f,.18f,.18f), lamp = new(.50f,1f,.70f), neon = new(.86f,1f,.08f), sign = "Int_PNeonFlask",
            floorPieces = new[] { "Int_PStill", "Int_PSpecimens", "Table", "Int_PSpecimens", "Int_PDrum" }, wallPieces = new[] { "Int_POctopus", "Int_PNeonFlask", "Int_PFramesC", "Int_PFan" } },
    };

    Bounds KitBounds(string name)
    {
        var k = Kit(name);
        var b = new Bounds();
        bool any = false;
        if (k == null || k.prop.Individual) return b;
        foreach (var s in k.surfaces)
        {
            var m = s.mesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = s.local.MultiplyPoint3x4(m.center + Vector3.Scale(m.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) * .5f - 1)));
                if (any) b.Encapsulate(p); else { b = new Bounds(p, Vector3.zero); any = true; }
            }
        }
        return b;
    }

    void BarFront(Lot lot, int index, string _)
    {
        _rng.Next(Theme.neonColors.Length);   // keeps the city's draw order
        var bar = BarConcept.At(Seed, index);
        var style = StyleOf(bar.Kind);
        float cx = lot.x0 + lot.w * 0.5f;
        var row = lot.row;

        var trig = new GameObject($"Bar_{index}_{bar.Name}");
        trig.layer = 2; // Ignore Raycast: ground checks and foot IK must not stand on it
        trig.transform.SetParent(row, false);
        trig.transform.localPosition = new Vector3(cx, 1.25f, 1.3f);
        var box = trig.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(2.8f, 2.5f, 2.4f);
        var venue = trig.AddComponent<BarVenue>();
        venue.Init(index, bar.Name, style.neon);
        _bars.Add(venue);

        // ── the front ──
        Material paint = Mat(Color.Lerp(style.low, style.neon, .10f), .3f);
        float left = lot.x0 + .4f, right = lot.x0 + lot.w - .4f;
        if (Kit("Shop_Bay") != null)
        {
            if (cx - .9f - left > .6f) { ShopBays(row, left, cx - .9f, paint); ShopBays(row, cx + .9f, right, paint); }
            foreach (float x in new[] { lot.x0 + .2f, lot.x0 + lot.w - .2f }) KitAt(row, "Shop_Pilaster", new Vector3(x, 0f, 0f), Face.Front, Vector3.one, _ => paint);
            for (int i = -1; i <= 1; i += 2) KitAt(row, "Lamp_Goose", new Vector3(cx + i * Mathf.Min(2.2f, lot.w * .3f), 5.05f, 0f), Face.Front, Vector3.one, _ => paint);
        }
        if (cx - .9f - left > 1f) KitAt(row, style.sign, new Vector3((left + cx - .9f) * .5f, 1.72f, .10f), Quaternion.identity, Vector3.one * .95f, _ => null);
        Material frame = Mat(style.neon * 0.3f, 0.5f, style.neon * 2.5f);
        BoxMinMax("DoorFrame", row, cx - 0.95f, cx + 0.95f, 2.6f, 2.7f, 0f, 0.12f, frame, false);
        // What it is and what's on, over the door.
        string on = bar.Night == HouseNight.None ? bar.KindName : $"{bar.KindName}  ·  {bar.NightName}";
        BoxMinMax("Marquee", row, cx - 1.65f, cx + 1.65f, 2.74f, 3.14f, 0f, .16f, Mat(new Color(.03f, .025f, .03f), .3f), false);
        SignText(row, on, new Vector3(cx, 2.94f, .175f), new Vector2(3.1f, .30f), bar.Night == HouseNight.None ? new Color(1f, .84f, .55f) : new Color(1f, .93f, .35f));
        NeonSign(lot, cx, bar.Name, style.neon, bar.Blade);
        lot.doorX = cx;
        _occupied.Add(row.TransformPoint(new Vector3(cx, 0f, 1.3f)));

        BarInside(lot, bar, style, venue);
        _count++;
    }

    void BarInside(Lot lot, BarConcept bar, BarStyle style, BarVenue venue)
    {
        var r = new System.Random(Seed * 17 + venue.Index * 131 + 5);
        float R(float lo, float hi) => lo + (float)r.NextDouble() * (hi - lo);
        T[] Dealt<T>(T[] from) { var a = (T[])from.Clone(); for (int i = a.Length - 1; i > 0; i--) { int j = r.Next(i + 1); (a[i], a[j]) = (a[j], a[i]); } return a; }

        var row = lot.row;
        const float H = FloorH, t = .25f, doorHalf = .9f, doorH = 2.6f, y = .03f;
        float x0 = lot.x0, x1 = lot.x0 + lot.w, cx = (x0 + x1) * .5f;
        float depth = lot.depth > 9.4f ? 8.8f : lot.depth;   // the rest of the block stays solid
        float half = lot.w * .5f - t;                        // centre to inner wall

        var inside = new GameObject("BarInterior").transform;
        inside.SetParent(row.parent, false);
        inside.SetLocalPositionAndRotation(row.localPosition, row.localRotation);
        lot.interior = inside;

        // ── shell ──
        Material wall = lot.wall, lining = Mat(Tone(style.wall, r), .22f, null, bar.Kind is BarKind.Pub or BarKind.Biker ? "Tex_Brick" : "Tex_Plaster", 2f);
        if (lot.lowerWall != null)
        {
            _static.Remove(lot.lowerWall);
            DestroyImmediate(lot.lowerWall);
            lot.lowerWall = WallBlock(row, x0, x1, H, lot.frontTop, -lot.depth, 0f, wall);
        }
        WallBlock(row, x0, x1, 0f, H, -lot.depth, -depth + t, wall);                // back, and whatever is behind the room
        WallBlock(row, x0, x0 + t, 0f, H, -depth, 0f, wall);
        WallBlock(row, x1 - t, x1, 0f, H, -depth, 0f, wall);
        WallBlock(row, cx - doorHalf, cx + doorHalf, doorH, H, -t, 0f, wall);
        Material glass = SeeThroughGlass(), low = Mat(style.low, .35f);
        const float skin = .03f;
        void Inner(float a, float b, float ya, float yb, float za, float zb, Material m) => BoxMinMax("Lining", row, a, b, ya, yb, za, zb, m, false);
        foreach (var (a, b) in new[] { (x0 + t, cx - doorHalf), (cx + doorHalf, x1 - t) })
        {
            float wa = Mathf.Max(a, x0 + .4f), wb = Mathf.Min(b, x1 - .4f);
            if (wb - wa < .6f)
            {
                WallBlock(row, a, b, 0f, H, -t, 0f, wall);
                Inner(a, b, y, H, -t - skin, -t, lining);
                continue;
            }
            WallBlock(row, a, b, 0f, SillY, -t, 0f, wall);
            WallBlock(row, a, b, PaneTop, H, -t, 0f, wall);
            Inner(a, b, y, SillY, -t - skin, -t, low);
            Inner(a, b, PaneTop, H, -t - skin, -t, lining);
            if (wa - a > .01f) WallBlock(row, a, wa, SillY, PaneTop, -t, 0f, wall);
            if (b - wb > .01f) WallBlock(row, wb, b, SillY, PaneTop, -t, 0f, wall);
            BoxMinMax("Window", row, wa, wb, SillY, PaneTop, -.16f, -.1f, glass)   // keeps its collider
                .GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Inner(x0 + t, x0 + t + skin, 1.05f, H, -depth + t, -t, lining); Inner(x1 - t - skin, x1 - t, 1.05f, H, -depth + t, -t, lining);
        Inner(x0 + t, x0 + t + .05f, y, 1.05f, -depth + t, -t, low); Inner(x1 - t - .05f, x1 - t, y, 1.05f, -depth + t, -t, low);
        Inner(x0 + t, x1 - t, y, H, -depth + t, -depth + t + skin, lining);
        Inner(cx - doorHalf, cx + doorHalf, doorH, H, -t - skin, -t, lining);
        WallBlock(row, x0 + t, x1 - t, 0f, y, -depth + t, 0f, Mat(style.floor, bar.Kind is BarKind.Club or BarKind.Lab ? .7f : .4f, null, "Tex_WoodFloor", 2f));
        BoxMinMax("Ceiling", row, x0, x1, H - .06f, H, -depth, 0f, Mat(style.low * .55f, .2f), false);

        // ── finishes ──
        Material wood = Mat(Tone(style.wood, r), .5f), dark = Mat(style.wood * .45f, .4f), brass = Mat(new Color(.74f, .54f, .29f), .63f), iron = Mat(new Color(.12f, .12f, .13f), .6f);
        Material bulb = Mat(Color.Lerp(style.lamp, Color.white, .3f), .5f, style.lamp * 2.4f), seat = Mat(Color.Lerp(style.neon, style.low, .55f) * .7f, .45f);
        System.Func<string, Material> fallback = slot => slot switch
        {
            "Wood" or "Walnut" or "Edge" => wood, "WoodDark" or "Trim" or "Handle" or "Black" => dark, "Brass" or "Copper" or "Chrome" => brass,
            "Bulb" or "Amber" => bulb, "Leather" or "Claret" or "Teal" or "Enamel" => seat, "Glass" or "BottleGreen" => Mat(new Color(.05f, .3f, .1f), .9f, new Color(.02f, .12f, .04f)),
            "BottleAmber" => Mat(new Color(.45f, .2f, .03f), .9f, new Color(.2f, .08f, .01f)), "Paper" => Mat(new Color(.8f, .67f, .48f), .18f), _ => iron,
        };

        // ── the counter: along the back, or down one side where the room is wide enough ──
        int where = lot.w >= 7.4f && lot.w < 10f && depth >= 6.2f ? r.Next(3) - 1 : 0;   // -1 left, 0 back, 1 right
        Vector3 origin = where == 0 ? new Vector3(cx, 0f, -depth + t) : new Vector3(cx + where * half, 0f, Mathf.Min(-depth * .5f - .35f, -3.3f));
        var turn = Quaternion.Euler(0f, -90f * where, 0f);
        Vector3 At(float x, float up, float z) => origin + turn * new Vector3(x, up, z);
        void Put(string kit, float x, float up, float z, float yaw = 0f, Vector3? scale = null) => KitAt(inside, kit, At(x, up, z), turn * Quaternion.Euler(0f, yaw, 0f), scale ?? Vector3.one, fallback);
        void Block(Vector3 at, Vector3 size) { ColliderBox(inside, At(at.x, at.y, at.z), where == 0 ? size : new Vector3(size.z, size.y, size.x)); }

        float L = where == 0 ? Mathf.Clamp(2f * half - 1.25f, 3.2f, 5f) : 3.9f, counter = 1.9f, end = L * .5f;
        Put("Int_DiveCounter", 0f, y, counter, 0f, new Vector3(L / 5.6f, 1f, 1f));
        Block(new Vector3(0f, .55f, counter), new Vector3(L + .1f, 1.1f, .8f));
        Block(new Vector3(0f, .66f, .15f), new Vector3(4.1f, 1.32f, .30f));
        Put("Int_PRegister", end - .55f, 1.11f, counter - .08f, 180f);
        Put(bar.Kind is BarKind.Lounge or BarKind.Club ? "Int_PCounterClutter" : "Int_PTapTower", -end + .6f, 1.11f, counter + .02f);
        venue.Shelf = BuildBarShelf(inside, At(0f, 2.21f, .33f), turn, bar, venue.Index, style, wood, dark);
        Put("Int_PMugShelf", 0f, 1.395f, .36f); Put("Int_PBottles" + "ABC"[r.Next(3)], 0f, 1.82f, .36f);
        foreach (float x in new[] { -1.65f, -.95f, .95f, 1.65f })   // the middle is where you order
        {
            if (Mathf.Abs(x) > end - .25f) continue;
            Put("Int_Stool", x, y, counter + .75f);
            var s = At(x, .43f, counter + .75f);
            ColliderCapsule(inside, s, .2f, .8f);
        }
        if (bar.Kind == BarKind.Tiki) Put("Int_PTikiRoof", 0f, y, counter, 0f, new Vector3(Mathf.Min(1f, (L + .2f) / 4.2f), 1f, 1f));
        else for (int i = -1; i <= 1; i += 2) Put(bar.Kind is BarKind.Club or BarKind.Arcade or BarKind.Lab ? "Int_Pendant" : "Int_DivePendant", i * (end - .5f), H - .06f, counter);

        var order = new GameObject("OrderPoint").transform;
        order.SetParent(row, false);
        order.SetLocalPositionAndRotation(At(0f, 1f, counter + .85f), turn);
        venue.OrderPoint = order;
        BarKeeper(row, At(0f, y, 1.0f), turn, order, venue, r.Next());

        // ── the room: pieces dealt along the side walls, the middle left free ──
        int people = 0;
        void Person(Vector3 at, Vector3 facing, int role) { if (people++ < (half > 3.6f ? 7 : 5)) PatronSpot(row, at, facing, (venue.Index + 1) * 1000 + role); }
        bool dance = bar.Kind == BarKind.Club;
        float room = half - (dance ? 1.2f : .62f);
        var tall = new List<(int side, float a, float b)>();
        (int side, float z)? mantel = null;
        var pieces = new Queue<string>(Dealt(style.floorPieces));
        // The first piece is the one the place is known for: give it the first pick of a wall.
        var first = style.floorPieces[0];
        var ordered = new List<string> { first }; bool skipped = false;
        foreach (var p in pieces) if (p == first && !skipped) skipped = true; else ordered.Add(p);
        float[] next = { -1.3f, -1.3f };
        float backLine = -depth + t + .25f, counterLine = -depth + t + 3.3f;
        int turnTo = r.Next(2);
        if (half > 3.4f) ordered.AddRange(Dealt(style.floorPieces));   // a big room takes a second helping
        foreach (var piece in ordered)
            for (int tryside = 0; tryside < 2; tryside++)
            {
                int k = (turnTo + tryside) % 2, side = k == 0 ? -1 : 1;
                if (side == where) continue;
                bool table = piece == "Table", pool = piece == "Int_PPoolTable";
                var b = KitBounds(table ? "Int_PBarrelTable" : piece);
                if (b.size.y < .01f) break;
                float along = table ? 1.9f : pool ? b.size.z : b.size.x, off = pool ? .62f : piece == "Int_PDJBooth" ? .66f : table ? .4f : .06f, reach = off + (pool ? b.size.x : b.size.z) + (pool ? .1f : 0f);
                // Beside the counter too, where the room is wider than it.
                float limit = where != 0 || half - reach > end + .6f ? backLine : counterLine;
                if (reach > room || next[k] - along < limit) continue;
                float z = next[k] - along * .5f, edge = cx + side * half, yaw = pool ? 0f : side > 0 ? -90f : 90f;
                float x = edge - side * (off + (pool ? b.size.x * .5f : -b.min.z));
                KitAt(inside, table ? "Int_PBarrelTable" : piece, new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f), Vector3.one, fallback);
                float deep = pool ? b.size.x : b.size.z;
                if (table)
                {
                    KitAt(inside, "Int_PPints", new Vector3(x, y + b.max.y, z), Quaternion.Euler(0f, R(0f, 180f), 0f), Vector3.one, fallback);
                    ColliderCapsule(inside, new Vector3(x, .5f, z), .36f, 1f);
                    int g = 20 + people;   // the pair talks to each other
                    Person(new Vector3(x, y, z + .68f), Vector3.back, g); Person(new Vector3(x, y, z - .68f), Vector3.forward, g);
                }
                else
                {
                    float h = Mathf.Min(b.max.y, 2f);
                    ColliderBox(inside, new Vector3(edge - side * (off + deep * .5f), h * .5f, z), new Vector3(deep, h, along));
                    var facing = new Vector3(side, 0f, 0f);
                    if (piece == "Int_PDJBooth") Person(new Vector3(edge - side * .34f, y, z), -facing, 201);
                    if (piece.StartsWith("Int_PArcade") && r.NextDouble() < .5) Person(new Vector3(edge - side * (off + deep + .42f), y, z), facing, 50 + people);
                    if (pool) Person(new Vector3(x, y, z + along * .5f + .42f), Vector3.back, 60);
                }
                if (b.max.y > 1.3f) tall.Add((side, z + along * .5f, z - along * .5f));
                if (piece == "Int_PFireplace") mantel ??= (side, z);
                next[k] -= along + (table ? .15f : .28f);
                turnTo = 1 - k;
                break;
            }
        // A wide room gets islands halfway out to either side, clear of the walls' pieces and of the way in.
        if (half > 3.5f)
            foreach (int side in new[] { -1, 1 })
            {
                if (side == where) continue;
                float x = cx + side * half * .47f, to = where == 0 ? counterLine : backLine + .6f;
                bool pool = bar.Kind is BarKind.Biker or BarKind.Pub && side == (r.Next(2) == 0 ? 1 : -1) && -1.5f - 2.6f > to && half > 4.2f;
                if (pool)
                {
                    float z = Mathf.Max(-3.1f, to + 1.3f);
                    KitAt(inside, "Int_PPoolTable", new Vector3(x, y, z), Quaternion.identity, Vector3.one, fallback);
                    ColliderBox(inside, new Vector3(x, .45f, z), new Vector3(1.36f, .9f, 2.52f));
                    Person(new Vector3(x, y, z + 1.68f), Vector3.back, 60);
                    continue;
                }
                for (float z = -1.95f; z - .9f > to; z -= 2.3f)
                {
                    KitAt(inside, "Int_PBarrelTable", new Vector3(x, y, z), Quaternion.identity, Vector3.one, fallback);
                    KitAt(inside, "Int_PPints", new Vector3(x, y + KitBounds("Int_PBarrelTable").max.y, z), Quaternion.Euler(0f, R(0f, 180f), 0f), Vector3.one, fallback);
                    ColliderCapsule(inside, new Vector3(x, .5f, z), .36f, 1f);
                    int g = 20 + people;
                    Person(new Vector3(x - side * .15f, y, z + .7f), Vector3.back, g); Person(new Vector3(x + side * .1f, y, z - .7f), Vector3.forward, g);
                }
            }
        if (dance)
        {
            float s = Mathf.Min(1.1f, (2f * half - .5f) / 2.46f), z = where == 0 ? Mathf.Max(-2.75f, (counterLine - 1.2f) * .5f - .4f) : -depth * .5f;
            float x = cx - where * .9f;
            KitAt(inside, "Int_PDanceFloor", new Vector3(x, y, z), Quaternion.identity, Vector3.one * s, fallback);
            if (style.roof != null) KitAt(inside, style.roof, new Vector3(x, H - .06f, z), Quaternion.identity, Vector3.one, fallback);
            Person(new Vector3(x - .8f, y + .03f, z + .45f), new Vector3(1f, 0f, -.4f), 201); Person(new Vector3(x + .8f, y + .03f, z + .1f), Vector3.left, 201); Person(new Vector3(x - .7f, y + .03f, z - .8f), new Vector3(.8f, 0f, .7f), 201);
        }
        else if (style.roof != null) KitAt(inside, style.roof, new Vector3(cx, H - .06f, -2.6f), Quaternion.identity, Vector3.one, fallback);

        // Core Mode: something worth stealing hangs over the fireplace (PropSpawner puts it there). No RNG, so the room stays the same.
        if (bar.Kind == BarKind.Pub && CoreMode.On)
        {
            var at = mantel ?? (where == -1 ? 1 : -1, -2.1f);
            if (mantel == null) tall.Add((at.side, at.z + .7f, at.z - .7f));
            venue.TrophyWall = new GameObject("TrophyWall").transform;
            venue.TrophyWall.SetParent(row, false);
            venue.TrophyWall.SetLocalPositionAndRotation(new Vector3(cx + at.side * (half - skin - .02f), 2.36f, at.z), Quaternion.Euler(0f, at.side > 0 ? -90f : 90f, 0f));
            // A picture light, so you see it from the door.
            var spot = new GameObject("TrophyLight").AddComponent<Light>();
            spot.transform.SetParent(venue.TrophyWall, false);
            spot.transform.localPosition = new Vector3(0f, .55f, 1.3f);
            spot.type = LightType.Point; spot.color = new Color(1f, .82f, .56f); spot.intensity = 5f; spot.range = 3f; spot.shadows = LightShadows.None;
        }

        if (CoreMode.On)
            foreach (var (side, z) in new[] { (-1, -.62f), (1, -.62f), (-1, -1.4f), (1, -1.4f), (-1, -2.3f), (1, -2.3f), (-1, -3.2f), (1, -3.2f) })
            {
                var stand = new GameObject("TrophyFloor").transform;
                stand.SetParent(row, false);
                stand.SetLocalPositionAndRotation(new Vector3(cx + side * (half - skin - .32f), y, z), Quaternion.Euler(0f, side > 0 ? -90f : 90f, 0f));
                venue.TrophyFloor.Add(stand);
            }

        // Walls: whatever fits between the tall pieces.
        float[] hang = { -.75f, -.75f };
        turnTo = r.Next(2);
        var hung = new List<string>(Dealt(style.wallPieces));
        if (depth > 7f) hung.AddRange(Dealt(style.wallPieces));
        foreach (var piece in hung)
            for (int tryside = 0; tryside < 2; tryside++)
            {
                int k = (turnTo + tryside) % 2, side = k == 0 ? -1 : 1;
                var b = KitBounds(piece);
                if (b.size.y < .01f) break;
                float z = hang[k], w = b.size.x;
                foreach (var (s, a, c) in tall) if (s == side && z > c && z - w < a) z = c - .08f;
                if (side == where && z - w < origin.z + 2.2f || z - w < (where == 0 ? -depth + t + 1.6f : backLine)) continue;
                KitAt(inside, piece, new Vector3(cx + side * (half - skin - .01f) + side * b.min.z, 1.98f - b.center.y, z - w * .5f), Quaternion.Euler(0f, side > 0 ? -90f : 90f, 0f), Vector3.one, fallback);
                hang[k] = z - w - R(.18f, .5f);
                turnTo = 1 - k;
                break;
            }
        for (int i = 0; i < style.garlands; i++)
            KitAt(inside, bar.Kind == BarKind.Cantina ? "Int_PPapel" : "Int_PPennants", new Vector3(cx, 2.98f, -1.1f - i * 1.15f), Quaternion.identity, new Vector3(2f * half / 3f, 1f, 1f), fallback);

        foreach (int s in new[] { -1, 1 }) if (end > 1.7f && r.NextDouble() < .75) Person(At(s * (end - .12f), y, counter + .82f), turn * Vector3.back, 100);

        // ── light ──
        PointLight(row, "CounterLight", At(0f, 2.45f, 1.75f), Color.Lerp(style.lamp, new Color(1f, .82f, .6f), .5f), 6.5f, 6f);
        int lamps = half > 3.6f ? 2 : 1;
        for (int i = 0; i < lamps; i++)
            PointLight(row, "RoomLight", new Vector3(cx + (lamps == 1 ? 0f : (i * 2 - 1) * half * .5f), 2.5f, Mathf.Max(-2.6f, -depth * .4f)), Color.Lerp(style.lamp, Color.white, .12f), 8.5f, 8.5f);
        PointLight(row, "NeonLight", new Vector3(cx - (where == 0 ? 1 : where) * (half - .8f), 2.1f, -depth * .55f), style.neon, 3.6f, 5f);
        inside.gameObject.AddComponent<BarInterior>().Init(venue.transform);
    }

    /// <summary>The same colour, a little lighter or darker: two bars of a kind never match exactly.</summary>
    static Color Tone(Color c, System.Random r) { float k = .84f + .32f * (float)r.NextDouble(); return new Color(c.r * k, c.g * k, c.b * k); }

    static readonly string[] Keepers = { "NPC/Regular", "NPC/Jock", "NPC/Curls", "NPC/Varsity" };

    void BarKeeper(Transform row, Vector3 pos, Quaternion rot, Transform order, BarVenue venue, int seed)
    {
        var prefab = Resources.Load<GameObject>(Keepers[(seed & 0x7fffffff) % Keepers.Length]);
        if (prefab == null) prefab = Resources.Load<GameObject>("NPC/Bartender");
        var go = prefab != null ? Instantiate(prefab, row, false) : new GameObject();
        go.name = "Bartender";
        go.transform.SetParent(row, false);
        go.transform.SetLocalPositionAndRotation(pos, rot);
        var anim = go.GetComponentInChildren<Animator>();
        if (anim != null)
        {
            anim.applyRootMotion = false;
            PaintedOutfit.DressCrowd(anim, seed);
        }
        if (!go.TryGetComponent<BartenderNPC>(out var npc)) npc = go.AddComponent<BartenderNPC>();
        npc.Init(order, venue.BarName, venue.Index);
        _count++;
    }

    static string HouseModel(DrinkType drink) => drink switch
    {
        DrinkType.Volcano => "Volcano", DrinkType.Ironside => "Ironside", DrinkType.VelvetHammer => "Velvet", DrinkType.DiscoFever => "Disco",
        DrinkType.RoadRash => "Road", DrinkType.ExtraLife => "Life", DrinkType.ElLuchador => "Lucha", DrinkType.MoonJuice => "Moon", _ => null
    };

    /// <summary>Four drinks along the top, tonight's goods on a ledge at either side. Aim and click, as at The Dive.</summary>
    DiveDrinkShelf BuildBarShelf(Transform space, Vector3 pos, Quaternion rot, BarConcept bar, int venue, BarStyle style, Material wood, Material dark)
    {
        var shelf = new GameObject("Drink shelf").AddComponent<DiveDrinkShelf>();
        shelf.transform.SetParent(space, false);
        shelf.transform.SetLocalPositionAndRotation(pos, rot);
        shelf.Venue = venue;
        var glass = Mat(new(.65f, .9f, 1f), .84f, new(.34f, .63f, .76f));
        var cream = Mat(new(1f, .93f, .74f), .32f, new(.86f, .72f, .46f));
        var normal = Mat(new(.08f, .06f, .05f), .28f);
        var selected = Mat(new(.14f, .37f, .25f), .32f, new(.09f, .24f, .14f));
        var tube = Mat(style.neon * .5f, .5f, style.neon * 1.25f);
        var frame = shelf.transform;
        Box("Back bar", frame, new(0, -.68f, -.18f), new(4.19f, 2.97f, .17f), dark, false);
        foreach (int side in new[] { -1, 1 }) Box("Stile", frame, new(2.055f * side, -.60f, 0), new(.10f, 2.99f, .30f), wood, false);
        Box("Cornice", frame, new(0, .89f, 0), new(4.26f, .085f, .36f), wood, false);
        Box("Cornice light", frame, new(0, .835f, .15f), new(4.0f, .02f, .03f), tube, false);
        Box("Cabinet", frame, new(0, -1.47f, 0), new(4.0f, 1.30f, .30f), wood, false);
        for (int i = -2; i <= 2; i++) Box("Cabinet panel", frame, new(.79f * i, -1.45f, .16f), new(.736f, 1.10f, .03f), dark, false);

        Transform Ledge(float up, float x, float width)
        {
            var rail = new GameObject("Rail").transform;
            rail.SetParent(frame, false);
            rail.localPosition = Vector3.up * up;
            Box("Ledge", rail, new(x, -.10f, 0), new(width, .06f, .34f), wood, false);
            Box("Trim", rail, new(x, -.078f, .17f), new(width, .012f, .015f), cream, false);
            return rail;
        }
        TMPro.TextMeshPro Plaque(Transform rail, float x, float width, string text, Color ink, out Renderer face)
        {
            var tile = Box("Price plaque", rail, new(x, -.20f, .13f), new(width, .145f, .035f), normal, false);
            _static.Remove(tile);   // highlighting changes its material
            face = tile.GetComponent<Renderer>();
            var label = SignText(rail, text, new(x, -.20f, .152f), new(width - .055f, .113f), ink);
            if (label)
            {
                label.fontSharedMaterial = TMPro.TMP_Settings.defaultFontAsset.material;
                label.color = ink;
            }
            return label;
        }

        Color plain = new(1f, .82f, .57f), house = new(1f, .95f, .4f);
        var slots = new List<DiveDrinkShelf.Slot>();
        var top = Ledge(.32f, 0f, 4.02f);
        for (int i = 0; i < bar.Menu.Length; i++)
        {
            var drink = bar.Menu[i];
            var info = Drinks.Get(drink);
            float x = DiveDrinkShelf.Center(i);
            int price = bar.Night == HouseNight.HappyHour ? Mathf.Max(1, info.Price / 2) : info.Price;
            bool special = HouseModel(drink) != null;
            Plaque(top, x, .73f, $"{info.Label}  ${price}", special ? house : plain, out var face);
            if (special)
            {
                KitAt(top, "Int_PDrink" + HouseModel(drink), new Vector3(x, -.07f, .04f), Quaternion.identity, Vector3.one * 1.12f, _ => null);
                Box("House light", top, new(x, -.285f, .15f), new(.73f, .018f, .03f), tube, false);
            }
            else BuildShelfGlass(top, x, drink, glass, cream);
            slots.Add(new DiveDrinkShelf.Slot { x = x, y = .32f, half = new Vector2(.37f, .285f), drink = drink, good = -1, plaque = face });
        }
        for (int i = 0; i < bar.Goods.Length; i++)
        {
            float x = i == 0 ? 1.42f : -1.42f, up = -.50f;
            var good = bar.Goods[i];
            var info = BarGoods.Get(good);
            var rail = Ledge(up, x, 1.12f);
            var label = Plaque(rail, x, 1.04f, info.Tag, new Color(.55f, 1f, .8f), out var face);
            Box("Spot", rail, new(x, .52f, .02f), new(.7f, .02f, .05f), tube, false);
            var stock = new GameObject("Goods").transform;
            stock.SetParent(rail, false);
            stock.localPosition = new Vector3(x, -.07f, .05f);
            if (GoodModels.Shelf(good, stock) is Transform own) { own.localRotation = Quaternion.Euler(0f, i == 0 ? -14f : 14f, 0f); own.localScale = Vector3.one * 1.3f; }
            else KitAt(stock, BarGoods.Model(good), Vector3.zero, Quaternion.Euler(0f, i == 0 ? -14f : 14f, 0f), Vector3.one * 1.25f, _ => null);
            slots.Add(new DiveDrinkShelf.Slot { x = x, y = up + .06f, half = new Vector2(.54f, .36f), good = i, plaque = face, stock = stock.gameObject, label = label });
        }
        shelf.SetSlots(slots.ToArray(), normal, selected);
        return shelf;
    }
}
