using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hand-painted models (ArtSource/PaintedWorld): shopfronts, doors, car variants and the contents of The Dive.
/// Decor only. Choices come from <see cref="Hash01"/>, never the city RNG, so every machine builds the same thing.
/// </summary>
public partial class CityGenerator
{
    readonly Dictionary<Material, Material> _worn = new();

    /// <summary>The same material reading a painted model's vertex tones and edge wear.</summary>
    Material Worn(Material m, string slot)
    {
        if (m == null || slot == "Glass" || slot.StartsWith("Painted") || !m.HasProperty("_Wear")) return m;
        if (_worn.TryGetValue(m, out var w) && w != null) return w;
        w = new Material(m) { name = m.name + "_Worn" };
        w.EnableKeyword("_VERTEX_PAINT");
        _mats["worn " + m.name] = w;   // destroyed with the rest of the city
        return _worn[m] = w;
    }

    static readonly Color[] ShopColors =
    {
        new(.62f,.15f,.12f), new(.14f,.46f,.40f), new(.18f,.30f,.52f), new(.45f,.47f,.18f), new(.78f,.46f,.14f), new(.46f,.20f,.40f), new(.80f,.68f,.46f),
    };
    static readonly string[] ShopNames =
    {
        "CORNER GROCER", "SHOE REPAIR", "RECORDS", "LAUNDROMAT", "PAWN & LOAN", "BARBER", "HARDWARE", "NOODLES", "TAILOR", "BOOKS",
        "FLOWERS", "PIZZA", "LOCKSMITH", "BAKERY", "FISH MARKET", "TATTOO", "TV REPAIR", "DELI", "COBBLER", "BUTCHER",
    };

    /// <summary>Shop colours catch a little of their own lamps, so they read as colour at night.</summary>
    Material ShopPaint(float pick)
    {
        var c = ShopColors[(int)(pick * ShopColors.Length)];
        return Mat(c, .3f, c * .11f);
    }

    /// <summary>Framed window bays from a to b in front of the glass.</summary>
    void ShopBays(Transform row, float a, float b, Material paint)
    {
        int n = Mathf.Max(1, Mathf.RoundToInt((b - a) / 1.15f));
        float w = (b - a) / n;
        for (int i = 0; i < n; i++)
            KitAt(row, "Shop_Bay", new Vector3(a + (i + .5f) * w, 0f, 0f), Face.Front, new Vector3(w, 1f, 1f), _ => paint);
    }

    /// <summary>Pilasters, sign board and shop name around a storefront. False if the kit is missing.</summary>
    bool ShopFrame(Lot lot, float a, float b, float doorX, bool open, bool glazed)
    {
        if (Kit("Shop_Bay") == null) return false;
        float h = Hash01(lot.front + Vector3.up * 5f), h2 = Hash01(lot.front + Vector3.up * 9f);
        Material paint = ShopPaint(h);
        if (b - a > .6f) ShopBays(lot.row, a, b, paint);
        KitAt(lot.row, glazed ? "R_Door" : "Shop_Door", new Vector3(doorX, 0f, 0f), Face.Front, new Vector3(1.05f, 1f, 1f), _ => paint);
        foreach (float x in new[] { lot.x0 + .2f, lot.x0 + lot.w - .2f })
            KitAt(lot.row, "Shop_Pilaster", new Vector3(x, 0f, 0f), Face.Front, Vector3.one, _ => paint);
        float cx = lot.x0 + lot.w * .5f;
        KitAt(lot.row, "Shop_Fascia", new Vector3(cx, 0f, 0f), Face.Front, new Vector3(lot.w - .3f, 1f, 1f), _ => paint);
        var sign = SignText(lot.row, ShopNames[(int)(h2 * ShopNames.Length)], new Vector3(cx, 3.1f, .18f), new Vector2(Mathf.Min(lot.w - 1.2f, 4.2f), .34f), h > .857f ? new Color(.25f, .08f, .06f) : new Color(1f, .84f, .52f));
        if (sign) sign.fontSharedMaterial = TMPro.TMP_Settings.defaultFontAsset.material;   // paint, not neon
        if (open && h2 * 7f % 1f < .7f && b - a > 2f)
            SignText(lot.row, "OPEN", new Vector3(Mathf.Lerp(a, b, .3f), 2.02f, .12f), new Vector2(.8f, .26f), h < .5f ? new Color(1f, .35f, .3f) : new Color(.35f, 1f, .75f));
        for (int i = -1; i <= 1; i += 2)
            KitAt(lot.row, "Lamp_Goose", new Vector3(cx + i * Mathf.Min(1.5f, lot.w * .28f), 3.62f, 0f), Face.Front, Vector3.one, _ => paint);
        return true;
    }

    /// <summary>A house door in its own shallow porch of wall, so it never cuts through a window's trim.</summary>
    bool HouseDoor(Lot lot, float x)
    {
        string kit = Hash01(lot.front + Vector3.up * 3f) switch { < .45f => "Door_Stoop", < .8f => "Door_Plain", _ => "Door_Steel" };
        if (Kit(kit) == null) return false;
        float half = kit == "Door_Stoop" ? .98f : .78f;
        DestroyCollider(WallBlock(lot.row, x - half, x + half, 0f, 2.98f, -.05f, .2f, lot.wall).GetComponent<Collider>());   // looks only: the facade stays flat to walk along
        KitAt(lot.row, kit, new Vector3(x, 0f, .2f), Face.Front, Vector3.one, _ => lot.trim);
        return true;
    }

    /// <summary>Model for a car: taxis have their own, the rest are spread by <paramref name="pick"/> (0..1).</summary>
    public static string CarModel(bool taxi, float pick) => taxi ? "Cars/Car_Taxi" : pick switch
    {
        < .36f => "Cars/Car_Sedan", < .62f => "Cars/Car_Hatch", < .82f => "Cars/Car_Pickup", _ => "Cars/Car_Van",
    };

    // ───────────── The Dive: everything that makes it feel lived in ─────────────

    void FillDive(Transform row, float cx, float half, float depth, float bar, float back, float mid, float counter, System.Func<string, Material> finish, bool dive = true)
    {
        if (Kit("Int_PBottlesA") == null) return;
        bool At(string name, float x, float y, float z, float yaw = 0f, float s = 1f)
        {
            if (Kit(name) == null) return false;
            KitAt(row, name, new Vector3(cx + x, y, z), Quaternion.Euler(0f, yaw, 0f), Vector3.one * s, finish);
            return true;
        }
        void Solid(float x, float z, float w, float h, float d) => ColliderBox(row, new Vector3(cx + x, h * .5f, z), new Vector3(w, h, d));

        // Behind the bartender: two packed shelves under the four drinks, a tarnished mirror behind them.
        float shelf = -depth + .58f;
        var mirror = Mat(new Color(.16f, .20f, .18f), .85f, new Color(.10f, .062f, .03f));
        var glow = Mat(new Color(1f, .6f, .25f), .3f, new Color(1.9f, .82f, .25f));
        Box("Mirror", row, new Vector3(cx, 1.83f, shelf - .088f), new Vector3(3.9f, .84f, .012f), mirror, false);
        Box("Shelf", row, new Vector3(cx, 1.80f, shelf + .01f), new Vector3(4.0f, .035f, .22f), Mat(new Color(.27f, .14f, .075f), .35f), false);
        Box("Shelf light", row, new Vector3(cx, 2.27f, shelf - .02f), new Vector3(3.8f, .02f, .05f), glow, false);
        At("Int_PBottlesB", -1.30f, 1.395f, shelf + .03f); At("Int_PMugShelf", 0f, 1.395f, shelf + .03f); At("Int_PBottlesC", 1.30f, 1.395f, shelf + .03f);
        At("Int_PBottlesA", -1.28f, 1.82f, shelf + .03f); At("Int_PBottlesC", 0f, 1.82f, shelf + .03f); At("Int_PBottlesB", 1.28f, 1.82f, shelf + .03f);
        PointLight(row, "Back shelf glow", new Vector3(cx, 1.95f, shelf + .75f), new Color(1f, .66f, .34f), 2.2f, 3f);

        // On and over the counter. The middle stays clear for ordering.
        float end = counter * .5f;
        const float top = 1.11f;
        At("Int_PRegister", end - .85f, top, bar - .08f, 180f);
        At("Int_PCounterClutter", -end * .60f, top, bar + .06f);
        At("Int_PPints", end * .14f, top, bar - .08f, 35f);
        if (counter > 5f) At("Int_PTapTower", end * .52f, top, bar + .02f);
        foreach (int side in new[] { -1, 1 }) At("Int_PGlassRack", side * Mathf.Min(1.55f, end - .9f), 2.66f, bar);

        // Beside the bar.
        if (half - end > .85f)
        {
            float gap = (half + end) * .5f + .1f;
            At("Int_PKegs", -gap, .03f, back + .42f, 14f); Solid(-gap, back + .42f, .95f, 1.2f, .5f);
            At("Int_PCrates", gap - .2f, .03f, back + .38f, -8f); Solid(gap + .05f, back + .38f, 1.05f, .6f, .5f);
            At("Int_PMopBucket", -gap + .1f, .03f, back + 1.05f, 60f, .9f);
        }
        if (half > 3f)
        {
            float room = half - 2.11f, x = -(room > 1.5f ? 2.68f : 2.11f + room * .5f);
            At("Int_POctopus", x, 2.3f, back + .06f, 0f, Mathf.Min(1.1f, room / .72f));
            PointLight(row, "Trophy light", new Vector3(cx + x, 2.75f, back + 1.0f), new Color(1f, .74f, .46f), 2.2f, 2.6f);
        }

        // Walls: each piece takes its stretch between the sconces, and is left out where a short lot has no room.
        var taken = new List<(int side, float a, float b)>();
        for (float z = -1.2f; z > back; z -= 3.7f) foreach (int side in new[] { -1, 1 }) taken.Add((side, z - .1f, z + .1f));
        if (dive)
        {
            foreach (int side in new[] { -1, 1 }) taken.Add((side, -3.67f, -2.53f));   // the framed prints
            taken.Add((1, mid - 1.06f, mid + 1.06f));                                 // league board
        }
        else taken.Clear();   // no sconces
        void Hang(string name, int side, float z, float y, float w, float s = 1f, float off = .02f)
        {
            float a = z - w * .5f, b = z + w * .5f;
            if (b > -.35f || a < back + .1f || taken.Exists(t => t.side == side && t.a < b - .04f && t.b > a + .04f)) return;
            if (At(name, side * (half - off), y, z, side > 0 ? -90f : 90f, s)) taken.Add((side, a, b));
        }
        if (!dive)
        {
            Hang("Int_PFramesA", 1, -2.3f, 1.95f, 1.2f); Hang("Int_PLifebuoy", -1, -1.5f, 1.95f, .72f, 1f, .08f); Hang("Int_PFramesC", -1, -2.7f, 1.95f, .7f);
            Hang("Int_PDartboard", 1, mid, 1.86f, 1.34f, .95f, .05f); Hang("Int_PMarlin", 1, bar + 1.3f, 2.3f, 1.86f, 1f, .04f); Hang("Int_PWheel", -1, bar + 1.2f, 2.05f, 1f, .95f, .07f);
        }
        Hang("Int_PCoats", 1, -1.92f, 2.02f, 1.05f);
        Hang("Int_PLifebuoy", -1, -1.90f, 1.95f, .72f, 1f, .08f);
        Hang("Int_PFramesC", 1, -4.25f, 1.95f, .70f);
        Hang("Int_PAnchor", -1, -4.26f, 1.90f, .84f, .95f, .06f);
        Hang("Int_PDartboard", -1, mid + 1.18f, 1.86f, 1.34f, .95f, .05f);
        Hang("Int_PFramesA", -1, mid - 1.12f, 2.02f, 1.2f);
        Hang("Int_PCueRack", 1, mid + 1.46f, 1.62f, .72f, 1f, .04f);
        Hang("Int_PMarlin", 1, bar + 2.35f, 2.32f, 1.86f, 1f, .04f);
        Hang("Int_PWheel", -1, bar + 2.75f, 2.02f, 1.0f, .95f, .07f);
        Hang("Int_PFramesB", -1, bar + 1.45f, 2.0f, 1.2f);
        Hang("Int_PTrophies", 1, bar + .75f, 1.86f, 1.2f);
        Hang("Int_PChalkMenu", -1, bar - .15f, 1.9f, .92f, .9f, .04f);
        if (half > 3.7f) At("Int_PTV", -(half - .42f), 2.52f, back + .62f, 38f, .9f);

        // Neon facing the street from both front windows.
        float window = (half + .9f) * .5f;
        if (half > 2.6f)
        {
            At("Int_PNeonMug", window, 1.72f, -.34f); At("Int_PNeonAnchor", -window, 1.72f, -.34f);
            PointLight(row, "Window neon", new Vector3(cx + window, 1.75f, .35f), new Color(1f, .62f, .2f), 1.6f, 2.8f);
            PointLight(row, "Window neon", new Vector3(cx - window, 1.75f, .35f), new Color(1f, .4f, .5f), 1.6f, 2.8f);
        }

        // Floor: the way from the door to the bar stays open.
        if (!dive && half >= 2.6f)
        {
            // The smaller bars of the other neighbourhoods: a jukebox and a high table across from it.
            At("Int_PJukebox", -(half - .34f), .03f, mid - .25f, 90f); Solid(-(half - .34f), mid - .25f, .6f, 1.6f, .95f);
            At("Int_PBarrelTable", half - .6f, .03f, mid - .2f); At("Int_PPints", half - .6f, .98f, mid - .2f, 70f);
            ColliderCapsule(row, new Vector3(cx + half - .6f, .5f, mid - .2f), .36f, .95f);
            foreach (int side in new[] { -1, 1 }) At("Int_PPlant", side * (half - .45f), .03f, -.7f, side * 40f, .66f);
        }
        if (dive && half >= 3f)
        {
            foreach (int side in new[] { -1, 1 })
            {
                At("Int_PBooth", side * (half - .07f), .03f, -3.1f, side > 0 ? -90f : 90f);
                Solid(side * (half - .32f), -3.1f, .52f, 1.15f, 1.5f);
                At("Int_PPlant", side * (half - .5f), .03f, -.78f, side * 40f, .72f);
            }
            float pin = mid - 2.05f;
            if (pin - .5f > bar + 1.5f)
            {
                At("Int_PPinball", -(half - .82f), .03f, pin, 90f);
                Solid(-(half - .78f), pin, 1.42f, 1.0f, .68f);
            }
            float barrel = mid + 2.15f;
            if (barrel < -4.3f)
            {
                At("Int_PBarrelTable", -(half - .62f), .03f, barrel); At("Int_PPints", -(half - .62f), .98f, barrel, 70f);
                ColliderCapsule(row, new Vector3(cx - half + .62f, .5f, barrel), .36f, .95f);
            }
            barrel = bar + 1.85f;
            if (barrel < mid - 1.9f)
            {
                At("Int_PBarrelTable", half - .62f, .03f, barrel, 40f); At("Int_PPints", half - .62f, .98f, barrel, -50f);
                ColliderCapsule(row, new Vector3(cx + half - .62f, .5f, barrel), .36f, .95f);
            }
        }

        // The middle: a rug, and high tables either side of the walk to the bar.
        At("Int_PRug", 0f, .034f, mid + .4f, 12f, dive ? 1f : .72f);
        if (dive && half > 4.4f)
            foreach (int side in new[] { -1, 1 })
                foreach (float z in new[] { -4.9f, bar + 2.9f })
                {
                    float x = side * Mathf.Min(2.45f, half - 3.2f);
                    if (z < bar + 2.4f || z > bar + 3f && z < mid + 1.2f) continue;
                    At("Int_PBarrelTable", x, .03f, z, side * 30f + z * 20f, .96f); At("Int_PPints", x, .945f, z, side * 80f + z * 45f);
                    ColliderCapsule(row, new Vector3(cx + x, .5f, z), .36f, .95f);
                }

        // Overhead.
        At("Int_PFan", 0f, 3.13f, -3.05f, 10f);
        if (bar + 1.9f < mid - 1.2f) At("Int_PFan", 0f, 3.13f, mid - .2f, 55f);
        int flags = Mathf.Max(1, Mathf.RoundToInt(half * 2f / 3f));
        foreach (float z in new[] { -1.95f, mid - 1.3f })
            for (int i = 0; i < flags; i++)
                KitAt(row, "Int_PPennants", new Vector3(cx - half + (i + .5f) * half * 2f / flags, 3.05f, z), Quaternion.identity, new Vector3(half * 2f / flags / 3f, 1f, 1f), finish);
    }
}
