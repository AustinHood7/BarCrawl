using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Street dressing for a generated city: crosswalks, traffic lights, street signs, subway entrances, manholes and
/// drains; curb-side clutter (parking meters, newspaper boxes, bike racks, planters, bollards, phone
/// booths, trash bags); wall AC units; a couple of construction sites (scaffolding, barriers, cones);
/// crawl-bar exteriors (velvet rope, café tables, chalkboard, string lights); alley clutter (steam
/// vents, laundry lines, pallets, crates, trash bags) and park extras (picnic tables, bushes, a statue).
///
/// Runs from <see cref="CityLayout.RaiseBuilt"/> at the end of CityGenerator.Generate. Deterministic:
/// its own System.Random(seed ^ 0x5EED), never the generator's, so every client dresses the same city.
/// Models come from Resources/CityProps/Street or CityPropLibrary. Legacy slots
/// use runtime URP materials. Everything is parented under the city root, so it
/// is destroyed with the city. Purely local scenery: nothing here is networked.
/// </summary>
public static class CityDressing
{
    const string Folder = "Street/";
    const int SeedSalt = 0x5EED;

    static readonly Dictionary<string, CityPropLibrary.Prop> Models = new();
    static readonly HashSet<GameObject> OwnCollision = new();
    static readonly Dictionary<string, Material> Mats = new();

    static CityLayout _L;
    static System.Random _rng;
    static Transform _group;
    static readonly List<Vector3> _taken = new();
    static int _count;

    // ─────────────────────────── entry ───────────────────────────

    public static void Dress(CityLayout layout)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        _L = layout;
        _rng = new System.Random(layout.seed ^ SeedSalt);
        _taken.Clear();
        _taken.AddRange(layout.occupied);
        Models.Clear();
        OwnCollision.Clear();
        _count = 0;
        try
        {
            _group = new GameObject("Dressing").transform;
            _group.SetParent(layout.root, false);

            Intersections();
            Roads();
            SubwayEntrances();
            Sidewalks();
            Construction();
            BarExteriors();
            Facades();
            Alleys();
            Parks();
            layout.IndexSolids(_group);

            Debug.Log($"CityDressing: {_count} props in {timer.ElapsedMilliseconds} ms");
        }
        catch (System.Exception e)
        {
            // Never break city generation over decoration.
            Debug.LogError("CityDressing failed: " + e);
        }
        finally
        {
            _L = null;
            OwnCollision.Clear();
            _group = null;
        }
    }

    // ─────────────────────────── layout helpers ───────────────────────────

    static float HalfRoad => _L.roadWidth * 0.5f;
    static float MaxX => _L.MaxX;
    static float MaxZ => _L.MaxZ;
    static float Range(float a, float b) => a + (float)_rng.NextDouble() * (b - a);
    static bool Chance(float p) => _rng.NextDouble() < p;
    static Vector3 Right(Vector3 normal) => Vector3.Cross(Vector3.up, normal);

    static IEnumerable<Vector3> Sides()
    {
        yield return Vector3.forward; yield return Vector3.right; yield return Vector3.back; yield return Vector3.left;
    }

    /// <summary>True if nothing (generator props or our own) is within <paramref name="radius"/> on the ground plane.</summary>
    static bool Free(Vector3 p, float radius)
    {
        float r2 = radius * radius;
        foreach (var o in _taken)
        {
            float dx = o.x - p.x, dz = o.z - p.z;
            if (dx * dx + dz * dz < r2) return false;
        }
        return true;
    }

    static void Take(Vector3 p) { _taken.Add(p); _L.occupied.Add(p); }

    /// <summary>Keep the taxi drop-off, home and the meeting bar's doorstep clear.</summary>
    static bool NearKeyPlace(Vector3 p, float radius)
    {
        if ((p - _L.spawnCenter).sqrMagnitude < radius * radius) return true;
        foreach (var f in _L.frontages)
            if ((f.isHome || f.isMeeting) && (p - f.front).sqrMagnitude < (radius + f.width * 0.5f) * (radius + f.width * 0.5f)) return true;
        return false;
    }

    // ─────────────────────────── intersections ───────────────────────────

    static void Intersections()
    {
        float h = _L.sidewalkHeight, a = HalfRoad + 0.6f;
        for (int i = 0; i <= _L.blocksX; i++)
        for (int j = 0; j <= _L.blocksZ; j++)
        {
            var c = new Vector3(_L.xs[i], 0f, _L.zs[j]);
            bool inner = i > 0 && i < _L.blocksX && j > 0 && j < _L.blocksZ;

            // Zebra crossings on every approach that is a road.
            if (i > 0) Crosswalk(c, Vector3.left);
            if (i < _L.blocksX) Crosswalk(c, Vector3.right);
            if (j > 0) Crosswalk(c, Vector3.back);
            if (j < _L.blocksZ) Crosswalk(c, Vector3.forward);

            // Traffic lights wherever two streets meet (not the four outer bends): one hangs over the E-W road, one over
            // N-S. Cars obey the signal at all of these, so each needs a lamp to look at: try the next corner if one's taken.
            if ((i == 0 || i == _L.blocksX) && (j == 0 || j == _L.blocksZ)) continue;
            foreach (bool ew in new[] { true, false })
                foreach (var (x, z) in ew ? new[] { (1, 1), (-1, -1), (-1, 1), (1, -1) } : new[] { (-1, -1), (1, 1), (-1, 1), (1, -1) })
                {
                    var p = c + new Vector3(a * x, h, a * z);
                    if (!Free(p, 1f) || !_L.ClearAt(p, .2f) || NearKeyPlace(p, 1.2f)) continue;
                    TrafficLight(p, ew ? new Vector3(0f, 0f, -z) : new Vector3(-x, 0f, 0f), green: ew);
                    Take(p);
                    break;
                }

            if (!inner || NearKeyPlace(c, 6f)) continue;

            // Street signs on the other two.
            foreach (var corner in new[] { c + new Vector3(a, h, -a), c + new Vector3(-a, h, a) })
            {
                if (!Chance(0.7f) || !Free(corner, 1f)) continue;
                var s = Place("StreetSign", corner, Quaternion.Euler(0f, Range(-8f, 8f), 0f));
                PoleCollider(s, 0.06f, 3f);
                Take(corner);
            }
        }
    }

    static void Crosswalk(Vector3 center, Vector3 dir)
    {
        // Stripes run along the traffic direction, side by side across the road.
        Vector3 across = Right(dir);
        float start = HalfRoad + 0.4f, len = 2.6f;
        Vector3 mid = center + dir * (start + len * 0.5f) + Vector3.up * 0.006f;
        int stripes = Mathf.FloorToInt(_L.roadWidth / 0.9f);
        Material paint = Mat("Crosswalk", new Color(0.62f, 0.62f, 0.58f), 0.45f);
        for (int k = 0; k < stripes; k++)
        {
            float t = -_L.roadWidth * 0.5f + 0.45f + k * 0.9f;
            Vector3 size = Mathf.Abs(dir.x) > 0.5f ? new Vector3(len, 0.01f, 0.45f) : new Vector3(0.45f, 0.01f, len);
            Cube(mid + across * t, size, paint);
        }
    }

    static void TrafficLight(Vector3 at, Vector3 armDir, bool green)
    {
        Material redOn = Mat("LightRedOn", new Color(1f, 0.1f, 0.05f), 0.8f, new Color(4f, 0.3f, 0.15f));
        Material redOff = Mat("LightRedOff", new Color(0.2f, 0.02f, 0.02f), 0.8f);
        Material amberOn = Mat("LightAmberOn", new Color(1f, 0.6f, 0.08f), 0.8f, new Color(4f, 2.2f, 0.3f));
        Material amberOff = Mat("LightAmberOff", new Color(0.2f, 0.12f, 0.02f), 0.8f);
        Material greenOn = Mat("LightGreenOn", new Color(0.1f, 1f, 0.4f), 0.8f, new Color(0.3f, 4f, 1.4f));
        Material greenOff = Mat("LightGreenOff", new Color(0.02f, 0.15f, 0.05f), 0.8f);
        var go = Place("TrafficLight", at, Quaternion.LookRotation(armDir), slot => slot switch
        {
            "LightRed" => green ? redOff : redOn,
            "LightGreen" => green ? greenOn : greenOff,
            "LightAmber" => amberOff,
            _ => null,
        });
        if (go == null) return;
        PoleCollider(go, 0.14f, 5.4f);
        // The arm spans the road it signals: along Z it crosses the X road (axis 0), along X the Z road (axis 1).
        // Live phases come from TrafficSystem (shared server clock); local cosmetic, no RNG.
        go.AddComponent<TrafficLightProp>().Init(Mathf.Abs(armDir.z) > 0.5f ? 0 : 1, redOn, redOff, amberOn, amberOff, greenOn, greenOff, green);
    }

    // ─────────────────────────── roads ───────────────────────────

    static void Roads()
    {
        // Manholes and steam vents on road segments between intersections.
        for (int i = 0; i <= _L.blocksX; i++)
        for (int j = 0; j < _L.blocksZ; j++)
            if (!_L.closed.Contains((1, i, j))) RoadSegment(new Vector3(_L.xs[i], 0f, (_L.zs[j] + _L.zs[j + 1]) * 0.5f), Vector3.forward, _L.zs[j + 1] - _L.zs[j]);
        for (int j = 0; j <= _L.blocksZ; j++)
        for (int i = 0; i < _L.blocksX; i++)
            if (!_L.closed.Contains((0, j, i))) RoadSegment(new Vector3((_L.xs[i] + _L.xs[i + 1]) * 0.5f, 0f, _L.zs[j]), Vector3.right, _L.xs[i + 1] - _L.xs[i]);

        // Storm drains along the curbs.
        foreach (var b in _L.blocks)
            foreach (var n in Sides())
            {
                if (!Chance(0.6f)) continue;
                Vector3 p = b.center + n * (b.HalfAlong(n) + _L.sidewalkWidth + 0.22f) + Right(n) * Range(-b.HalfAcross(n) * 0.8f, b.HalfAcross(n) * 0.8f);
                Place("Drain", p + Vector3.up * 0.002f, Quaternion.LookRotation(n));
            }
    }

    static void RoadSegment(Vector3 mid, Vector3 along, float length)
    {
        float half = (length - _L.roadWidth) * 0.5f - 1f;
        Vector3 across = Right(along);
        if (Chance(0.55f))
            Place("Manhole", mid + along * Range(-half, half) + across * Range(-1.6f, 1.6f) + Vector3.up * 0.002f, Quaternion.Euler(0f, Range(0f, 360f), 0f));
        if (Chance(_L.theme != null ? _L.theme.steamVentChance : 0.12f))
            Place("SteamVent", mid + along * Range(-half, half) + across * Range(-2f, 2f), Quaternion.Euler(0f, Range(0f, 90f), 0f));
    }

    // ─────────────────────────── sidewalks ───────────────────────────

    static void Sidewalks()
    {
        float clutter = _L.theme != null ? _L.theme.streetClutter : 1f;
        float chance = Mathf.Min(0.92f, 0.6f * clutter), step = Mathf.Lerp(2.0f, 1.5f, Mathf.Clamp01(clutter - 1f));
        foreach (var b in _L.blocks)
        {
            if (b.kind == CityLayout.BlockKind.Meeting) continue;
            foreach (var n in Sides())
            {
                Vector3 r = Right(n);
                float curb = b.HalfAlong(n) + _L.sidewalkWidth - 0.5f, ht = b.HalfAcross(n);   // block centre to the clutter line
                for (float t = -ht + 1.2f; t <= ht - 1.2f; t += step)
                {
                    Vector3 p = b.center + n * curb + r * t + Vector3.up * _L.sidewalkHeight;
                    if (Mathf.Abs(t)<2f && (b.kind==CityLayout.BlockKind.Park ||
                        b.hasAlley && Mathf.Abs(Vector3.Dot(b.alleyDir,n))>.5f)) continue;
                    if (!Chance(chance) || !Free(p, 1.5f) || !_L.ClearAt(p,.55f) || NearKeyPlace(p, 4f) || NearBar(p, 3.2f)) continue;
                    CurbItem(p, n, r, b.kind == CityLayout.BlockKind.Park);
                    Take(p);
                }
            }
        }
    }

    // ─────────────────────────── subway ───────────────────────────

    /// <summary>
    /// Subway entrances (CityTheme.subwayEntrances): a stairwell on the curb half of a block sidewalk,
    /// near a corner, fenced by dark green railings with two green globe lamps at the open end. The
    /// stairs are a fake (dark steps on top of the slab), so a box collider keeps players out of it.
    /// </summary>
    static void SubwayEntrances()
    {
        int want = _L.theme != null ? _L.theme.subwayEntrances : 0;
        if (want <= 0) return;
        var pool = new List<int>();
        for (int i = 0; i < _L.blocks.Count; i++)
            if (_L.blocks[i].kind != CityLayout.BlockKind.Meeting) pool.Add(i);
        const float len = 3.6f, wid = 1.5f;
        Material rail = Mat("SubwayRail", new Color(0.06f, 0.2f, 0.11f), 0.55f, null, 0.4f);
        Material globe = Mat("SubwayGlobe", new Color(0.3f, 0.9f, 0.45f), 0.6f, new Color(0.5f, 2.4f, 0.9f));
        int placed = 0;
        for (int tries = 0; tries < want * 4 && placed < want && pool.Count > 0; tries++)
        {
            int bi = pool[_rng.Next(pool.Count)];
            var b = _L.blocks[bi];
            Vector3 n = Side(_rng.Next(4)), r = Right(n);
            float end = _rng.NextDouble() < 0.5 ? -1f : 1f;           // which corner of that side
            float acrossC = b.HalfAlong(n) + _L.sidewalkWidth - 0.2f - wid * 0.5f;
            Vector3 c = b.center + n * acrossC + r * end * (b.HalfAcross(n) - 2.2f - len * 0.5f) + Vector3.up * _L.sidewalkHeight;
            if (!Free(c, 2.6f) || NearKeyPlace(c, 6f) || NearBar(c, 3.5f)) continue;
            pool.Remove(bi);
            placed++;
            Vector3 open = r * end;                                     // the stairs go down away from the corner
            SubwayEntrance(c, open, n, len, wid, rail, globe);
            for (int k = -1; k <= 1; k++) { Vector3 o = c + r * (k * len * 0.4f); Take(o); }
            _L.Reserve(c, (Mathf.Abs(r.x) * len + Mathf.Abs(n.x) * wid) * 0.5f + 0.05f, (Mathf.Abs(r.z) * len + Mathf.Abs(n.z) * wid) * 0.5f + 0.05f);
        }
    }

    static Vector3 Side(int i) => i switch { 0 => Vector3.forward, 1 => Vector3.right, 2 => Vector3.back, _ => Vector3.left };

    static void SubwayEntrance(Vector3 c, Vector3 open, Vector3 n, float len, float wid, Material rail, Material globe)
    {
        // One piece, so the railings stay joined when the street bends.
        var street = _group;
        _group = new GameObject("Subway").transform;
        _group.SetParent(street, false);
        _group.localPosition = c;
        c = Vector3.zero;
        float hl = len * 0.5f, hw = wid * 0.5f;
        Vector3 Pt(float a, float b, float y) => c + open * a + n * b + Vector3.up * y;   // a along (+ = open end), b across

        // Fake stairwell: steps darkening as they "descend" toward the closed end.
        int steps = 7;
        for (int i = 0; i < steps; i++)
        {
            float a0 = hl - (i + 1) * len / steps, a1 = hl - i * len / steps;
            float k = 0.16f * (1f - i / (float)steps) + 0.015f;
            Material m = Mat("SubwayStep" + i, new Color(k, k, k * 1.05f), 0.3f);
            var go = Cube(Pt((a0 + a1) * 0.5f, 0f, 0.012f), Vector3.one, m);
            go.transform.localRotation = Quaternion.LookRotation(n);
            go.transform.localScale = new Vector3(len / steps - 0.04f, 0.02f, wid - 0.1f);
        }

        // Railings on both long sides and the closed end, at hip height.
        const float h = 1.05f;
        Vector3 o1 = Pt(hl, -hw, 0f), o2 = Pt(hl, hw, 0f), c1 = Pt(-hl, -hw, 0f), c2 = Pt(-hl, hw, 0f);
        foreach (var (a, b) in new[] { (o1, c1), (o2, c2), (c1, c2) })
        {
            Segment(a + Vector3.up * h, b + Vector3.up * h, 0.035f, rail);
            Segment(a + Vector3.up * h * 0.5f, b + Vector3.up * h * 0.5f, 0.02f, rail);
            int posts = Mathf.Max(1, Mathf.RoundToInt((b - a).magnitude / 0.9f));
            for (int i = 0; i <= posts; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)posts);
                Segment(p, p + Vector3.up * h, 0.025f, rail);
            }
        }
        // Globe lamps on tall posts at the open end.
        foreach (var p in new[] { o1, o2 })
        {
            Segment(p, p + Vector3.up * 2.3f, 0.045f, rail);
            Sphere(p + Vector3.up * 2.45f, 0.34f, globe);
        }

        // One box keeps players and props out of the fake hole.
        var col = new GameObject("SubwayEntrance");
        col.transform.SetParent(_group, false);
        col.transform.localPosition = c + Vector3.up * 0.6f;
        col.transform.localRotation = Quaternion.LookRotation(n);
        var box = col.AddComponent<BoxCollider>();
        box.size = new Vector3(len + 0.1f, 1.2f, wid + 0.1f);
        _count++;
        _group = street;
    }

    static bool NearBar(Vector3 p, float radius)
    {
        foreach (var f in _L.frontages)
            if (f.isBar && (p - f.front).sqrMagnitude < radius * radius + f.width * f.width * 0.25f) return true;
        return false;
    }

    static void CurbItem(Vector3 p, Vector3 n, Vector3 r, bool park)
    {
        double roll = _rng.NextDouble();
        // Models are long along their local X, so facing the street lays them along the curb.
        Quaternion facingStreet = Quaternion.LookRotation(n), alongCurb = facingStreet;
        GameObject go;
        if (park ? roll < 0.35 : roll < 0.22)
        {
            go = Place("Planter", p, alongCurb);
            BoxCollider(go);
        }
        else if (roll < 0.42)
        {
            // A short row of parking meters.
            int k = 1 + _rng.Next(2);
            for (int i = 0; i < k; i++)
            {
                Vector3 meter = p + r * (i * 1.2f);
                if (i>0 && (!Free(meter,1.3f) || !_L.ClearAt(meter,.4f))) continue;
                BoxCollider(Place("ParkingMeter", meter, facingStreet, slot => slot == "Paint" ? Mat("MeterPaint", new Color(0.12f, 0.14f, 0.16f), 0.5f) : null));
                if (i>0) Take(meter);
            }
        }
        else if (roll < 0.56)
        {
            go = Place("NewspaperBox", p - n * 0.1f, Quaternion.LookRotation(-n), slot => slot == "Paint" ? PickPaint() : null);
            BoxCollider(go);
            if (Chance(0.5f) && Free(p+r*.55f,1.15f)) BoxCollider(Place("NewspaperBox", p - n * 0.1f + r * 0.55f, Quaternion.LookRotation(-n), slot => slot == "Paint" ? PickPaint() : null));
        }
        else if (roll < 0.68)
        {
            go = Place("BikeRack", p, alongCurb);
            BoxCollider(go);
        }
        else if (roll < 0.8)
        {
            BoxCollider(Place("Bollard", p - r * 0.6f, Quaternion.identity));
            BoxCollider(Place("Bollard", p + r * 0.6f, Quaternion.identity));
        }
        else if (roll < 0.94)
        {
            go = Place("TrashBags", p, Quaternion.Euler(0f, Range(0f, 360f), 0f));
            BoxCollider(go, 0.7f);
        }
        else
        {
            go = Place("PhoneBooth", p - n * 0.05f, Quaternion.LookRotation(-n), slot => slot switch
            {
                "Paint" => Mat("BoothPaint", new Color(0.55f, 0.06f, 0.05f), 0.5f),
                "Sign" => Mat("BoothSign", new Color(0.9f, 0.9f, 0.85f), 0.5f, new Color(1.6f, 1.6f, 1.5f)),
                _ => null,
            });
            BoxCollider(go);
        }
    }

    static Material PickPaint()
    {
        var colors = new[] { new Color(0.1f, 0.25f, 0.55f), new Color(0.55f, 0.08f, 0.06f), new Color(0.75f, 0.6f, 0.08f), new Color(0.1f, 0.35f, 0.15f) };
        var c = colors[_rng.Next(colors.Length)];
        return Mat("Paint_" + ColorUtility.ToHtmlStringRGB(c), c, 0.5f);
    }

    // ─────────────────────────── construction ───────────────────────────

    static void Construction()
    {
        var pool = new List<CityLayout.Frontage>();
        foreach (var f in _L.frontages)
            if (f.usable && !f.isBar && !f.isHome && !f.isMeeting && f.width >= 6.5f && f.height >= 8f) pool.Add(f);
        int sites = Mathf.Min(pool.Count, 1 + _rng.Next(3));
        for (int s = 0; s < sites; s++)
        {
            var f = pool[_rng.Next(pool.Count)];
            pool.Remove(f);
            if (NearKeyPlace(f.front, 6f)) continue;
            Vector3 r = Right(f.normal);
            int bays = Mathf.FloorToInt((f.width - 0.4f) / 3.07f);
            for (int i = 0; i < bays; i++)
            {
                float t = (i - (bays - 1) * 0.5f) * 3.07f;
                Vector3 p = f.front + r * t + f.normal * 0.66f + Vector3.up * _L.sidewalkHeight;
                if (!_L.ClearAt(p,.6f) || !_L.ClearAt(p-r*1.5f,.14f) || !_L.ClearAt(p+r*1.5f,.14f)
                    || !_L.ClearAt(p+f.normal*.6f-r*1.46f,.1f) || !_L.ClearAt(p+f.normal*.6f+r*1.46f,.1f)) continue;   // room for the outer poles too
                var sc = Place("Scaffolding", p, Quaternion.LookRotation(f.normal));
                foreach (var x in new[] { -1.46f, 1.46f })
                    foreach (var y in new[] { -0.6f, 0.6f })
                        AddCapsule(sc, new Vector3(x, 2.3f, y), 0.06f, 4.6f);
                Take(p);
            }
            // Barriers and cones out at the curb.
            Vector3 curb = f.front + f.normal * (_L.sidewalkWidth - 0.45f) + Vector3.up * _L.sidewalkHeight;
            for (int side=-1; side<=1; side+=2)
            {
                Vector3 at = curb + r * (1.2f*side);
                if (side>0 && f.width<=8f || !Free(at,2f) || !_L.ClearAt(at,1.05f)) continue;
                BoxCollider(Place("Barrier", at, Quaternion.LookRotation(f.normal)));
                Take(at);
            }
            int cones = 2 + _rng.Next(4);
            for (int i = 0; i < cones; i++)
            {
                Vector3 p = curb + f.normal * Range(0.6f, 1.6f) + r * Range(-f.width * 0.5f, f.width * 0.5f) - Vector3.up * _L.sidewalkHeight;
                if (!Free(p,.8f) || !_L.ClearAt(p,.45f)) continue;
                Take(p);
                BoxCollider(Place("TrafficCone", p, Quaternion.Euler(0f, Range(0f, 360f), 0f)));
            }
            Take(curb);
        }
    }

    // ─────────────────────────── bars ───────────────────────────

    static void BarExteriors()
    {
        foreach (var f in _L.frontages)
        {
            if (!f.isBar) continue;
            Vector3 n = f.normal, r = Right(f.normal), g = f.front + Vector3.up * _L.sidewalkHeight;
            float half = f.width * 0.5f;
            int ropeSide = Chance(0.5f) ? 1 : -1;

            // Velvet rope by the door: where the bouncer will stand.
            if (half > 3.2f)
            {
                var posts = new List<Vector3>();
                for (float t = 1.65f; t <= Mathf.Min(half - 0.4f, 3.9f); t += 1.1f) posts.Add(g + r * (t * ropeSide) + n * 1.85f);
                while (posts.Count>0 && posts.Exists(p => !Free(p,.9f) || !_L.ClearAt(p,.3f))) posts.RemoveAt(posts.Count-1);
                foreach (var p in posts) { BoxCollider(Place("Stanchion", p, Quaternion.identity)); Take(p); }
                for (int i = 0; i + 1 < posts.Count; i++) Rope(posts[i] + Vector3.up * 0.88f, posts[i + 1] + Vector3.up * 0.88f);
            }

            // Café tables on the other side.
            if (half > 3f)
            {
                int tables = half > 4.5f ? 2 : 1;
                for (int i = 0; i < tables; i++)
                {
                    Vector3 p = g + r * (-ropeSide * (2.3f + i * 2.25f)) + n * .85f;
                    if (Vector3.Dot(p - g, r) * -ropeSide > half - 1.05f || !Free(p,1.6f) ||
                        !_L.ClearAt(p,.47f) || !_L.ClearAt(p-r*.76f,.4f) || !_L.ClearAt(p+r*.76f,.4f)) break;
                    BoxCollider(Place("CafeTable", p, Quaternion.identity));
                    BoxCollider(Place("CafeChair", p - r * 0.76f, Quaternion.LookRotation(r) * Quaternion.Euler(0f, Range(-15f, 15f), 0f), slot => slot == "Seat" ? BarSeat() : null));
                    BoxCollider(Place("CafeChair", p + r * 0.76f, Quaternion.LookRotation(-r) * Quaternion.Euler(0f, Range(-15f, 15f), 0f), slot => slot == "Seat" ? BarSeat() : null));
                    Take(p);
                }
            }

            // Chalkboard out by the curb.
            Vector3 board = g + r * (ropeSide * Range(1.7f, 2.4f)) + n * 2.45f;
            if (Free(board,1f) && _L.ClearAt(board,.45f))
            {
                BoxCollider(Place("ChalkboardSign", board, Quaternion.LookRotation(r) * Quaternion.Euler(0f, Range(-20f, 20f), 0f)));
                Take(board);
            }

            // String lights sagging along the front.
            Color bulb = Chance(0.6f) ? new Color(1f, 0.82f, 0.55f) : (_L.theme != null && _L.theme.neonColors.Length > 0 ? _L.theme.neonColors[_rng.Next(_L.theme.neonColors.Length)] : Color.white);
            StringLights(g + r * (-half + 0.4f) + n * 0.15f + Vector3.up * 3.05f, g + r * (half - 0.4f) + n * 0.15f + Vector3.up * 3.05f, 0.35f, bulb);

            Take(g + n * 1.5f);
        }
    }

    static Material BarSeat()
    {
        var seats = new[] { new Color(0.45f, 0.08f, 0.06f), new Color(0.08f, 0.2f, 0.12f), new Color(0.12f, 0.12f, 0.14f) };
        var c = seats[_rng.Next(seats.Length)];
        return Mat("Seat_" + ColorUtility.ToHtmlStringRGB(c), c, 0.4f);
    }

    static void Rope(Vector3 a, Vector3 b)
    {
        Material velvet = Mat("Velvet", new Color(0.45f, 0.02f, 0.05f), 0.3f);
        int seg = 4;
        for (int i = 0; i < seg; i++)
        {
            Vector3 p0 = Sag(a, b, i / (float)seg, 0.12f), p1 = Sag(a, b, (i + 1) / (float)seg, 0.12f);
            Segment(p0, p1, 0.025f, velvet);
        }
    }

    static Vector3 Sag(Vector3 a, Vector3 b, float t, float sag) => Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4f * t * (1f - t));

    static void StringLights(Vector3 a, Vector3 b, float sag, Color bulbColor)
    {
        Material wire = Mat("Wire", new Color(0.03f, 0.03f, 0.03f), 0.3f);
        Material bulb = Mat("Bulb_" + ColorUtility.ToHtmlStringRGB(bulbColor), bulbColor, 0.5f, bulbColor * 3.5f);
        int n = Mathf.Max(3, Mathf.RoundToInt((b - a).magnitude / 0.55f));
        Vector3 prev = a;
        for (int i = 1; i <= n; i++)
        {
            Vector3 p = Sag(a, b, i / (float)n, sag);
            Segment(prev, p, 0.008f, wire);
            if (i < n) Sphere(p + Vector3.down * 0.06f, 0.09f, bulb);
            prev = p;
        }
    }

    // ─────────────────────────── facades ───────────────────────────

    static void Facades()
    {
        Material unit = Mat("ACUnit", new Color(0.5f, 0.5f, 0.48f), 0.35f);
        foreach (var f in _L.frontages)
        {
            if (!f.usable || f.isMeeting || f.height < 7f) continue;
            int units = Chance(0.55f) ? 1 + _rng.Next(2) : 0;
            Vector3 r = Right(f.normal);
            for (int i = 0; i < units; i++)
            {
                int floors = Mathf.Max(1, Mathf.FloorToInt((f.height - 4f) / 3.2f));
                float y = _L.sidewalkHeight + 2.75f + 3.2f * (1 + _rng.Next(floors));
                if (y > f.height - 1f) continue;
                Vector3 p = f.front + Vector3.up * y + r * Range(-f.width * 0.5f + 0.6f, f.width * 0.5f - 0.6f);
                Place("WallAC", p, Quaternion.LookRotation(f.normal), slot => slot == "Unit" ? unit : null, collider: false);
            }

            // Trash bags against the wall, only where we know the door isn't.
            if (f.hasDoor && !f.isBar && !f.isHome && Chance(0.4f))
            {
                float side = f.doorOffset > 0f ? -1f : 1f;
                Vector3 p = f.front + r * (side * (f.width * 0.5f - 0.7f)) + f.normal * 0.8f + Vector3.up * _L.sidewalkHeight;
                if (Free(p, 1.9f) && _L.ClearAt(p,.76f) && !NearKeyPlace(p, 4f)) { BoxCollider(Place("TrashBags", p, Quaternion.Euler(0f, Range(0f, 360f), 0f)), 0.7f); Take(p); }
            }
        }
    }

    // ─────────────────────────── alleys ───────────────────────────

    static void Alleys()
    {
        foreach (var b in _L.blocks)
        {
            if (!b.hasAlley) continue;
            Vector3 along = b.alleyDir.normalized, across = Right(along);
            float half = b.HalfAlong(along), wall = _L.alleyWidth * 0.5f;
            Vector3 floor = b.center + Vector3.up * _L.sidewalkHeight;

            // Laundry lines overhead, wall to wall.
            int lines = 1 + _rng.Next(3);
            for (int i = 0; i < lines; i++)
            {
                Vector3 mid = floor + along * Range(-half + 2f, half - 2f) + Vector3.up * Range(4.5f, 8f);
                LaundryLine(mid - across * wall, mid + across * wall);
            }

            // Steam vents and junk on the floor, kept off the centre line so the alley stays passable.
            if (Chance(0.6f)) Place("SteamVent", floor + along * Range(-half + 3f, half - 3f) + across * Range(-0.6f, 0.6f), Quaternion.Euler(0f, Range(0f, 90f), 0f));
            int junk = 1 + _rng.Next(3);
            for (int i = 0; i < junk; i++)
            {
                float side = Chance(0.5f) ? -1f : 1f;
                Vector3 p = floor + along * Range(-half + 1.5f, half - 1.5f) + across * side * (wall - 0.78f);
                if (!Free(p, 1.85f) || !_L.ClearAt(p,.77f)) continue;
                double roll = _rng.NextDouble();
                if (roll < 0.4) BoxCollider(Place("TrashBags", p, Quaternion.Euler(0f, Range(0f, 360f), 0f)), 0.7f);
                else if (roll < 0.7)
                {
                    Place("Pallet", p, Quaternion.LookRotation(along), collider: true);
                    if (Chance(0.5f)) BoxCollider(Place("Pallet", p + Vector3.up * 0.13f, Quaternion.LookRotation(along) * Quaternion.Euler(0f, Range(-12f, 12f), 0f)));
                }
                else
                {
                    BoxCollider(Place("Crate", p, Quaternion.Euler(0f, Range(0f, 30f), 0f)));
                    if (Chance(0.5f)) BoxCollider(Place("Crate", p + Vector3.up * 0.6f, Quaternion.Euler(0f, Range(0f, 40f), 0f)));
                }
                Take(p);
            }

            // AC units on the alley walls.
            for (int i = 0; i < 2; i++)
            {
                float side = Chance(0.5f) ? -1f : 1f;
                Vector3 p = floor + along * Range(-half + 2f, half - 2f) + across * side * wall + Vector3.up * Range(3f, 7f);
                Place("WallAC", p, Quaternion.LookRotation(-across * side), slot => slot == "Unit" ? Mat("ACUnit", new Color(0.5f, 0.5f, 0.48f), 0.35f) : null, collider: false);
            }
        }
    }

    static void LaundryLine(Vector3 a, Vector3 b)
    {
        Material wire = Mat("Wire", new Color(0.03f, 0.03f, 0.03f), 0.3f);
        var cloths = new[] { new Color(0.8f, 0.8f, 0.78f), new Color(0.6f, 0.1f, 0.1f), new Color(0.15f, 0.3f, 0.6f), new Color(0.7f, 0.6f, 0.2f), new Color(0.2f, 0.5f, 0.3f) };
        int seg = 6;
        Vector3 prev = a;
        for (int i = 1; i <= seg; i++)
        {
            Vector3 p = Sag(a, b, i / (float)seg, 0.4f);
            Segment(prev, p, 0.008f, wire);
            if (i < seg && Chance(0.75f))
            {
                var c = cloths[_rng.Next(cloths.Length)];
                Vector3 dir = (b - a).normalized;
                Vector3 size = new Vector3(Range(0.35f, 0.6f), Range(0.4f, 0.8f), 0.02f);
                var cloth = Cube(p + Vector3.down * (size.y * 0.5f + 0.02f), size, Mat("Cloth_" + ColorUtility.ToHtmlStringRGB(c), c, 0.15f));
                cloth.transform.localRotation = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up));
            }
            prev = p;
        }
    }

    // ─────────────────────────── parks ───────────────────────────

    static void Parks()
    {
        foreach (var b in _L.blocks)
        {
            if (b.kind != CityLayout.BlockKind.Park) continue;
            float hx = b.size.x * 0.5f, hz = b.size.y * 0.5f;
            Vector3 floor = b.center + Vector3.up * (_L.sidewalkHeight + 0.04f);

            // A statue in the middle if nothing's there (the generator sometimes puts a fountain there).
            if (Free(floor, 3.8f) && Chance(0.6f))
            {
                var st = Place("Statue", floor, Quaternion.Euler(0f, 90f * _rng.Next(4), 0f), slot => slot switch
                {
                    "Bronze" => Mat("Bronze", new Color(0.25f, 0.17f, 0.08f), 0.6f, null, 0.8f),
                    "Stone" => Mat("StatueStone", new Color(0.42f, 0.41f, 0.4f), 0.3f),
                    _ => null,
                });
                BoxCollider(st);
                Take(floor);
            }

            // Picnic tables in the quadrants, bushes along the hedges.
            for (int q = 0; q < 4; q++)
            {
                float sx = (q & 1) == 0 ? -1f : 1f, sz = (q & 2) == 0 ? -1f : 1f;
                Vector3 p = floor + new Vector3(sx * Range(4f, hx - 3f), 0f, sz * Range(4f, hz - 3f));
                if (Chance(0.5f) && Free(p, 2.5f) && _L.ClearAt(p,1.65f)) { BoxCollider(Place("PicnicTable", p, Quaternion.Euler(0f, Range(0f, 180f), 0f))); Take(p); }
            }
            int bushes = 4 + _rng.Next(5);
            for (int i = 0; i < bushes; i++)
            {
                Vector3 n = new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left }[_rng.Next(4)];
                Vector3 p = floor + n * (b.HalfAlong(n) - 1.85f) + Right(n) * Range(-b.HalfAcross(n) + 2f, b.HalfAcross(n) - 2f);
                if (Mathf.Abs(Vector3.Dot(p - floor, Right(n))) < 2.2f || !Free(p, 2.5f) || !_L.ClearAt(p,1f)) continue; // keep the path entrances open
                BoxCollider(Place("Bush", p, Quaternion.Euler(0f, Range(0f, 360f), 0f), slot => slot == "Foliage" ? Foliage() : null), 0.8f);
                Take(p);
            }
        }
    }

    static Material Foliage()
    {
        Color g = _L.theme != null ? _L.theme.grassColor : new Color(0.07f, 0.16f, 0.06f);
        return Mat("Bush_" + ColorUtility.ToHtmlStringRGB(g), g * 0.85f, 0.15f);
    }

    // ─────────────────────────── building blocks ───────────────────────────

    /// <summary>Instantiates a street prop at a root-local position. Falls back to nothing if the model is missing.</summary>
    static GameObject Place(string model, Vector3 pos, Quaternion rot, System.Func<string, Material> overrides = null, bool collider = false)
    {
        if (!Models.TryGetValue(model, out var prefab))
            Models[model] = prefab = CityPropLibrary.Load(Folder + model);
        if (prefab == null) return null;

        var go = Object.Instantiate(prefab.prefab, _group, false);
        go.name = model;
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        if (prefab.OwnsCollision) OwnCollision.Add(go);
        foreach (var r in go.GetComponentsInChildren<Renderer>(prefab.Authored))
        {
            prefab.Apply(r, slot => overrides?.Invoke(slot) ?? SlotMaterial(slot));
            if (!prefab.Authored) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (!prefab.Individual) _L.staticObjects?.Add(r.gameObject);
        }
        if (collider) BoxCollider(go);
        _count++;
        return go;
    }

    /// <summary>The shared street-prop material for a slot name (for props built outside the dressing, e.g. grabbables).</summary>
    public static Material PropMaterial(string slot) => SlotMaterial(slot);

    /// <summary>Default material per slot name (shared by every prop).</summary>
    static Material SlotMaterial(string slot) => slot switch
    {
        "Metal" => Mat("Metal", new Color(0.15f, 0.16f, 0.17f), 0.55f, null, 0.6f),
        "Paint" => Mat("PaintBlue", new Color(0.1f, 0.25f, 0.5f), 0.5f),
        "Glass" => Mat("Glass", new Color(0.04f, 0.05f, 0.07f), 0.95f),
        "Plastic" => Mat("Plastic", new Color(0.06f, 0.06f, 0.06f), 0.4f),
        "Stripe" => Mat("Stripe", new Color(0.85f, 0.85f, 0.82f), 0.5f),
        "Orange" => Mat("Orange", new Color(0.9f, 0.3f, 0.02f), 0.4f),
        "Wood" => Mat("Wood", new Color(0.33f, 0.21f, 0.12f), 0.2f),
        "WoodDark" => Mat("WoodDark", new Color(0.18f, 0.11f, 0.06f), 0.2f),
        "Stone" => Mat("Stone", new Color(0.4f, 0.39f, 0.37f), 0.3f),
        "Foliage" => Mat("Foliage", new Color(0.06f, 0.15f, 0.05f), 0.15f),
        "Sign" => Mat("StreetSignGreen", new Color(0.04f, 0.3f, 0.12f), 0.6f),
        "Housing" => Mat("Housing", new Color(0.08f, 0.08f, 0.05f), 0.4f),
        "LightRed" => Mat("LightRedOff", new Color(0.2f, 0.02f, 0.02f), 0.8f),
        "LightAmber" => Mat("LightAmberOff", new Color(0.2f, 0.12f, 0.02f), 0.8f),
        "LightGreen" => Mat("LightGreenOff", new Color(0.02f, 0.15f, 0.05f), 0.8f),
        "Board" => Mat("Chalkboard", new Color(0.04f, 0.06f, 0.05f), 0.2f),
        "Seat" => Mat("SeatRed", new Color(0.45f, 0.08f, 0.06f), 0.4f),
        "Top" => Mat("TableTop", new Color(0.3f, 0.3f, 0.3f), 0.6f, null, 0.5f),
        "Chrome" => Mat("Chrome", new Color(0.6f, 0.6f, 0.62f), 0.9f, null, 1f),
        "Unit" => Mat("ACUnit", new Color(0.5f, 0.5f, 0.48f), 0.35f),
        "Grille" => Mat("Grille", new Color(0.07f, 0.07f, 0.07f), 0.4f),
        "Bronze" => Mat("Bronze", new Color(0.25f, 0.17f, 0.08f), 0.6f, null, 0.8f),
        "Bag" => Mat("TrashBag", new Color(0.03f, 0.03f, 0.035f), 0.75f),
        _ => Mat("Default", new Color(0.4f, 0.4f, 0.4f), 0.3f),
    };

    static GameObject Cube(Vector3 pos, Vector3 size, Material m) => Prim(PrimitiveType.Cube, pos, size, m);
    static GameObject Sphere(Vector3 pos, float diameter, Material m) => Prim(PrimitiveType.Sphere, pos, Vector3.one * diameter, m);

    static void Segment(Vector3 a, Vector3 b, float radius, Material m)
    {
        Vector3 d = b - a;
        if (d.sqrMagnitude < 1e-6f) return;
        var go = Prim(PrimitiveType.Cylinder, (a + b) * 0.5f, new Vector3(radius * 2f, d.magnitude * 0.5f, radius * 2f), m);
        go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
    }

    static GameObject Prim(PrimitiveType type, Vector3 pos, Vector3 scale, Material m)
    {
        var go = GameObject.CreatePrimitive(type);
        var col = go.GetComponent<Collider>();
        if (Application.isPlaying) { col.enabled = false; Object.Destroy(col); } else Object.DestroyImmediate(col);
        go.transform.SetParent(_group, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _L.staticObjects?.Add(go);
        _count++;
        return go;
    }

    /// <summary>Box collider fitted to the prop's mesh (optionally shrunk, for soft things like bags and bushes).</summary>
    static void BoxCollider(GameObject go, float shrink = 1f)
    {
        if (go == null || OwnCollision.Contains(go)) return;
        var mf = go.GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return;
        var b = mf.sharedMesh.bounds;
        var box = mf.gameObject.AddComponent<BoxCollider>();
        box.center = b.center;
        box.size = new Vector3(b.size.x * shrink, b.size.y, b.size.z * shrink);
    }

    /// <summary>A vertical capsule around the prop's base (poles: a box would block the arm's whole footprint).</summary>
    static void PoleCollider(GameObject go, float radius, float height) => AddCapsule(go, new Vector3(0f, height * 0.5f, 0f), radius, height);

    static void AddCapsule(GameObject go, Vector3 localCenter, float radius, float height)
    {
        if (go == null || OwnCollision.Contains(go)) return;
        var c = go.AddComponent<CapsuleCollider>();
        c.center = localCenter;
        c.radius = radius;
        c.height = height;
        c.direction = 1;
    }

    static Material Mat(string name, Color baseColor, float smoothness, Color? emission = null, float metallic = 0f)
    {
        string key = $"{name}|{baseColor}|{smoothness}|{emission}|{metallic}";
        if (Mats.TryGetValue(key, out var m) && m != null) return m;
        m = PaintedLook.Make("Dressing_" + name, baseColor, smoothness, emission, emission.HasValue ? .15f : .55f, metallic: metallic);
        Mats[key] = m;
        return m;
    }
}
