using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Places worth walking to. One side of town is a waterfront; the other outer rows open into deep lots (petrol station,
/// ball court, scrapyard, churchyard, container yard, food court); a few streets are closed to cars (night market, block
/// party, roadworks); and some block rows have a gap you can cut through. Each one is handed on as a
/// <see cref="CityLayout.Area"/>, which the street encounters and hangout groups prefer over a bare sidewalk.
///
/// All of it is scenery from the seed with its own random sequence, the same on every machine; nothing is synced.
/// Laid out on the flat plan and bent with the rest (CityWarp).
/// </summary>
public partial class CityGenerator
{
    class Gap { public int side; public float x, w; public string kind; }

    readonly List<Gap> _gaps = new();                                     // open lots in the outer rows
    readonly HashSet<(int axis, int line, int seg)> _closed = new();      // streets without cars: axis 0 = along x
    readonly List<(int axis, int line, int seg, string kind)> _closedKinds = new();
    readonly List<(Transform row, Gap gap, float depth)> _open = new();   // what BuildRow left open, to be filled
    readonly List<CityLayout.Area> _areas = new();
    readonly List<Lot> _backLots = new();                                 // buildings behind the open lots: scenery only
    int _waterSide = -1, _nooks;
    float _pierAt;
    Transform _areaGroup;
    const float OpenDepth = 18f, Promenade = 7f;

    // ───────────── deciding ─────────────

    void PlanAreas(int spawnSide, Vector3 spawnCenter, float maxX, float maxZ)
    {
        var r = new System.Random(Seed ^ 0x51A7E);
        _waterSide = (spawnSide + (r.Next(2) == 0 ? 1 : 3)) % 4;          // never the taxi's side nor home's
        var kinds = new List<string> { "Gas", "Court", "Scrap", "Church", "Yard", "Food" };
        Mix(kinds, r);
        for (int k = 0; k < 4; k++)
        {
            int side = (spawnSide + 2 + k) % 4;                           // home's side first
            if (side == _waterSide) continue;
            RowFrame(side, maxX, maxZ, _edge, out var start, out var right, out _, out float len);
            float skip = _edge + (side % 2 == 1 ? boundaryDepth : 0f) + 7f, taxi = Vector3.Dot(spawnCenter - start, right);
            int want = len > 150f ? 2 : side == spawnSide ? 1 : 2;
            for (int tries = 0; tries < 60 && want > 0 && kinds.Count > 0; tries++)
            {
                float w = 17f + 4f * (float)r.NextDouble(), x = skip + (float)r.NextDouble() * (len - 2f * skip - w);
                if (side == spawnSide && Mathf.Abs(x + w * .5f - taxi) < 24f + w * .5f) continue;
                if (_gaps.Exists(g => g.side == side && Mathf.Abs(g.x - x) < w + 16f)) continue;
                _gaps.Add(new Gap { side = side, x = x, w = w, kind = kinds[0] });
                kinds.RemoveAt(0);
                want--;
            }
        }
        _gaps.Sort((a, b) => a.side != b.side ? a.side - b.side : a.x.CompareTo(b.x));

        // Streets without cars. Traffic is one-way, so every junction must still reach every other.
        var streets = new List<string> { "Market", "Party", "Works" };
        Mix(streets, r);
        streets.Add("Mews"); streets.Add("Terrace");
        var picks = new List<(int axis, int line, int seg)>();
        for (int j = 1; j < blocksZ; j++) for (int i = 0; i < blocksX; i++) picks.Add((0, j, i));
        if (!Theme.elevatedTrain) for (int i = 1; i < blocksX; i++) for (int j = 0; j < blocksZ; j++) picks.Add((1, i, j));
        Mix(picks, r);
        foreach (var s in picks)
        {
            if (_closedKinds.Count >= streets.Count) break;
            Segment(s, out var mid, out _, out float len);
            if (len < 30f || (mid - spawnCenter).magnitude < 40f) continue;
            bool near = false;
            foreach (var o in _closed) { Segment(o, out var m, out _, out _); if ((m - mid).magnitude < 30f) near = true; }
            if (near) continue;
            _closed.Add(s);
            if (!TrafficSystem.Connected(blocksX, blocksZ, _closed)) { _closed.Remove(s); continue; }
            _closedKinds.Add((s.axis, s.line, s.seg, streets[_closedKinds.Count]));
        }
    }

    static void Mix<T>(List<T> l, System.Random r)
    {
        for (int i = l.Count - 1; i > 0; i--) { int j = r.Next(i + 1); (l[i], l[j]) = (l[j], l[i]); }
    }

    /// <summary>A street between two junctions: its middle, direction and centre-to-centre length.</summary>
    void Segment((int axis, int line, int seg) s, out Vector3 mid, out Vector3 along, out float len)
    {
        if (s.axis == 0) { mid = new Vector3((_xs[s.seg] + _xs[s.seg + 1]) * .5f, 0f, _zs[s.line]); along = Vector3.right; len = _xs[s.seg + 1] - _xs[s.seg]; }
        else { mid = new Vector3(_xs[s.line], 0f, (_zs[s.seg] + _zs[s.seg + 1]) * .5f); along = Vector3.forward; len = _zs[s.seg + 1] - _zs[s.seg]; }
    }

    /// <summary>True on the roadway of a street that's closed to cars.</summary>
    bool OnClosedStreet(Vector3 p)
    {
        foreach (var s in _closed)
        {
            Segment(s, out var mid, out var along, out float len);
            var d = p - mid;
            if (Mathf.Abs(Vector3.Dot(d, along)) < len * .5f - HalfRoad && Mathf.Abs(Vector3.Dot(d, Vector3.Cross(Vector3.up, along))) < HalfRoad + .2f) return true;
        }
        return false;
    }

    /// <summary>An outer row: where x = 0 is, which way it runs, which way it faces.</summary>
    void RowFrame(int side, float maxX, float maxZ, float edge, out Vector3 start, out Vector3 right, out Vector3 normal, out float len)
    {
        Vector3 mid = new Vector3(maxX * .5f, 0f, maxZ * .5f);
        (Vector3 at, Vector3 n, float l) = side switch
        {
            0 => (new Vector3(-edge, 0f, mid.z), Vector3.right, maxZ + 2f * edge),
            1 => (new Vector3(mid.x, 0f, -edge), Vector3.forward, maxX + 2f * (edge + boundaryDepth)),
            2 => (new Vector3(maxX + edge, 0f, mid.z), Vector3.left, maxZ + 2f * edge),
            _ => (new Vector3(mid.x, 0f, maxZ + edge), Vector3.back, maxX + 2f * (edge + boundaryDepth)),
        };
        normal = n; len = l; right = Quaternion.LookRotation(n) * Vector3.right;
        start = at - right * (l * .5f);
    }

    /// <summary>Openings for this row, left to right. Block rows get a narrow cut-through now and then.</summary>
    List<Gap> GapsIn(int side, float length, bool alley)
    {
        if (side >= 0) return _gaps.FindAll(g => g.side == side);
        var none = new List<Gap>();
        if (length < 21f || _nooks >= 4 || _rng.NextDouble() >= .3) return none;
        _nooks++;
        float w = Range(5.5f, 7.5f);
        none.Add(new Gap { side = -1, x = Range(7f, length - 7f - w), w = w, kind = alley ? "Cut" : "Nook" });
        return none;
    }

    // ───────────── building ─────────────

    /// <summary>A small coordinate frame for laying out one area: x across, z out toward the street, y from the ground.</summary>
    struct Spot { public Vector3 at; public Quaternion rot; public Vector3 P(float x, float z, float y = 0f) => at + rot * new Vector3(x, y, z); }

    void BuildAreas()
    {
        var keep = _rng;
        _rng = new System.Random(Seed ^ 0x2E11D);
        foreach (var (row, gap, depth) in _open)
        {
            var s = new Spot { at = _root.InverseTransformPoint(row.TransformPoint(new Vector3(gap.x + gap.w * .5f, 0f, 0f))), rot = row.localRotation };
            if (gap.side < 0) { FillNook(s, gap.w, depth, gap.kind == "Cut"); continue; }
            float w = gap.w;
            // Ground, then the backs of the buildings around it.
            Color g = gap.kind switch { "Church" => Theme.grassColor, "Scrap" => new Color(.20f, .15f, .10f), "Court" => new Color(.16f, .27f, .26f), _ => Theme.sidewalkColor * .85f };
            Slab("AreaGround", s, 0f, -OpenDepth * .5f, w, OpenDepth, .02f, Mat(g, gap.kind == "Gas" ? .4f : .2f));
            BackRow(s.P(0f, -OpenDepth), s.rot * Vector3.forward, w + 12f);
            float deep = OpenDepth - boundaryDepth;
            BackRow(s.P(-w * .5f, -boundaryDepth - deep * .5f), s.rot * Vector3.right, deep);
            BackRow(s.P(w * .5f, -boundaryDepth - deep * .5f), s.rot * Vector3.left, deep);
            switch (gap.kind)
            {
                case "Gas": FillGas(s, w); break;
                case "Court": FillCourt(s, w); break;
                case "Scrap": FillScrap(s, w); break;
                case "Church": FillChurch(s, w); break;
                case "Yard": FillYard(s, w); break;
                default: FillFood(s, w); break;
            }
        }
        foreach (var (axis, line, seg, kind) in _closedKinds)
        {
            Segment((axis, line, seg), out var mid, out var along, out float len);
            var s = new Spot { at = mid, rot = Quaternion.LookRotation(along) };   // z along the street, x across
            float half = len * .5f - HalfRoad - 3.5f;                              // inside the zebra crossings
            Slab("Paving", s, 0f, 0f, roadWidth, half * 2f, .05f, Mat(kind == "Works" ? new Color(.17f, .14f, .12f) : kind == "Mews" ? Theme.sidewalkColor * .8f : new Color(.36f, .27f, .22f), .3f));
            s.at += Vector3.up * .05f;
            for (int end = -1; end <= 1; end += 2)
                for (int i = 0; i < 5; i++)
                    if (kind == "Works") { if (i is 0 or 2 or 4) Put("Barrier", s, (i - 2) * 1.35f, end * (half - .3f), 0f); }
                    else Put("Bollard", s, (i - 2) * 1.7f, end * (half - .2f), 0f);
            if (kind == "Mews") FillMews(s, half); else if (kind == "Terrace") FillTerrace(s, half); else if (kind == "Market") FillMarket(s, half); else if (kind == "Party") FillParty(s, half); else FillWorks(s, half);
        }
        BuildWaterfront();
        _rng = keep;
    }

    Transform AreaGroup => _areaGroup != null ? _areaGroup : _areaGroup = Group("Areas");

    GameObject Slab(string name, Spot s, float x, float z, float w, float d, float top, Material m, float thick = .3f)
    {
        var go = Box(name, AreaGroup, s.P(x, z, top - thick * .5f), new Vector3(w, thick, d), m);
        go.transform.localRotation = s.rot;
        go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    /// <summary>A painted line on the ground.</summary>
    void Line(Spot s, float x, float z, float w, float d, Material m, float y = .028f)
    {
        var go = Box("Line", AreaGroup, s.P(x, z, y), new Vector3(w, .012f, d), m, false);
        go.transform.localRotation = s.rot;
    }

    /// <summary>A set piece on the ground with a box collider: fitted to the model, or <paramref name="solid"/> (width, height, depth). Zero = none.</summary>
    GameObject Put(string model, Spot s, float x, float z, float yaw, float y = 0f, Vector3? solid = null)
    {
        var go = Model(model.StartsWith("A_") ? model : "Street/" + model, AreaGroup, s.P(x, z, y), s.rot * Quaternion.Euler(0f, yaw, 0f), slot => slot switch
        {
            "Paint" => Mat(new Color(.10f, .25f, .5f), .5f), "Foliage" => Mat(Theme.grassColor * .8f, .1f), _ => Mat(new Color(.3f, .3f, .3f), .3f),
        });
        if (go == null) return null;
        if (solid.HasValue) { var v = solid.Value; if (v.sqrMagnitude > 0f) Box(go, Vector3.up * v.y * .5f, v); return go; }
        var mf = go.GetComponentInChildren<MeshFilter>();
        if (mf != null) { var b = mf.sharedMesh.bounds; var c = mf.gameObject.AddComponent<BoxCollider>(); c.center = b.center; c.size = b.size; }
        return go;
    }

    void Glow(Spot s, float x, float y, float z, Color c, float intensity, float range) => PointLight(AreaGroup, "AreaLight", s.P(x, z, y), c, intensity * 1.9f, range * 1.45f);

    void AreaDone(string name, Spot s, float x, float z, float yaw, NightManager.StreetKind kind, int people, float px, float pz, float drunk = .25f) =>
        _areas.Add(new CityLayout.Area
        {
            name = name, spot = s.P(x, z), facing = s.rot * Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, kind = kind,
            people = people, peopleAt = s.P(px, pz), drunk = drunk,
        });

    /// <summary>Buildings standing behind an opening. Never a bar, never home.</summary>
    void BackRow(Vector3 front, Vector3 normal, float length)
    {
        int first = _lots.Count;
        front.y = 0f;
        BuildRow(AreaGroup, front, normal, length, 6f, false, false, true);
        for (int i = first; i < _lots.Count; i++)
        {
            var lot = _lots[i];
            WindowGrid(lot.row, Face.Front, lot.x0, lot.x0 + lot.w, 0f, 0, 1, Theme.windowLitChance * .5f, WinPlan.Only(lot.style), lot.trim);
            lot.usable = false;
            _backLots.Add(lot);
        }
        _lots.RemoveRange(first, _lots.Count - first);
    }

    void Fence(Spot s, string panel, float x0, float x1, float z, float height)
    {
        int n = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / 2f));
        for (int i = 0; i < n; i++) Put(panel, s, x0 + (i + .5f) * (x1 - x0) / n, z, 0f, 0f, new Vector3((x1 - x0) / n, height, .1f));
    }

    static readonly Color Warm = new(1f, .72f, .40f), Cold = new(.80f, .92f, 1f);

    void FillGas(Spot s, float w)
    {
        Put("A_Canopy", s, -1f, -7f, 0f, 0f, Vector3.zero);
        Solid(s, -1f, 4.5f, -7f, new Vector3(9.4f, .3f, 5.6f));
        foreach (float x in new[] { -4.4f, 2.4f }) Solid(s, x, 2.1f, -7f, new Vector3(.6f, 4.2f, .6f));
        foreach (float x in new[] { -2.7f, .7f }) Put("A_Pump", s, x, -7f, 0f);
        Line(s, -1f, -7f, 5.6f, 1.1f, Mat(new Color(.55f, .5f, .4f), .3f), .035f);
        Put("A_Kiosk", s, 2f, -15.9f, 0f, 0f, new Vector3(5f, 3f, 3f));
        Put("A_PriceSign", s, w * .5f - 1.7f, -1.7f, 0f, 0f, new Vector3(1.6f, 4f, .3f));
        Put("A_TyreStack", s, -w * .5f + 1.6f, -16f, 20f); Put("A_TyreStack", s, -w * .5f + 1.4f, -13.6f, 130f);
        Put("Bin", s, -.6f, -13.6f, 0f); Put("PhoneBooth", s, -w * .5f + 1.2f, -3f, 90f); Put("Crate", s, 5.6f, -15.6f, 12f); Put("Crate", s, 5.7f, -14.7f, 40f);
        Car(AreaGroup, s.P(-1f, -4.7f, .02f), s.rot * Quaternion.Euler(0f, 90f, 0f), Theme.carColors[_rng.Next(Theme.carColors.Length)]);
        Glow(s, -3f, 3.9f, -7f, Cold, 9f, 11f); Glow(s, 1.6f, 3.9f, -7f, Cold, 9f, 11f); Glow(s, 1f, 1.9f, -13.4f, Warm, 5f, 7f);
        AreaDone("Petrol station", s, w * .5f - 2.2f, -10.5f, -60f, NightManager.StreetKind.Vending, 2, -5.2f, -11f);
    }

    void FillCourt(Spot s, float w)
    {
        Material paint = Mat(new Color(.72f, .66f, .52f), .3f), key = Mat(new Color(.50f, .20f, .14f), .25f);
        float hx = w * .5f - 1.9f, z0 = -9f, hz = 5.6f;
        foreach (int e in new[] { -1, 1 })
        {
            Line(s, e * (hx - 2f), z0, 4f, 3.6f, key, .026f); Line(s, e * hx, z0, .1f, hz * 2f, paint); Line(s, 0f, z0 + e * hz, hx * 2f, .1f, paint);
            Line(s, e * (hx - 4f), z0, .1f, 3.6f, paint, .034f);
            Put("A_Hoop", s, e * (hx + .5f), z0, -90f * e, 0f, new Vector3(.8f, 3f, .5f));
            Put("A_FloodLight", s, e * (w * .5f - .7f), -17.1f, 0f, 0f, new Vector3(.3f, 6f, .3f));
            Glow(s, e * 5f, 5.4f, -12.5f, Cold, 13f, 15f);
        }
        Line(s, 0f, z0, .1f, hz * 2f, paint);
        for (int i = 0; i < 12; i++) { float a = i * 30f * Mathf.Deg2Rad; Line(s, Mathf.Cos(a) * 1.6f, z0 + Mathf.Sin(a) * 1.6f, .22f, .22f, paint, .034f); }
        Put("A_Bleacher", s, -2.4f, -16.5f, 0f); Put("A_Bleacher", s, 2.4f, -16.5f, 0f);
        Fence(s, "A_ChainFence", -w * .5f + .2f, -2.2f, -.5f, 3f); Fence(s, "A_ChainFence", 2.2f, w * .5f - .2f, -.5f, 3f);
        Put("Bin", s, w * .5f - 1.2f, -1.6f, 0f); Put("A_Speaker", s, -w * .5f + 1f, -2f, 35f);
        AreaDone("Ball court", s, -5f, -2.3f, 0f, NightManager.StreetKind.Rivals, 4, 2.5f, -7f, .15f);
    }

    void FillScrap(Spot s, float w)
    {
        Put("A_WreckA", s, -5.6f, -14.4f, 84f); Put("A_WreckB", s, -5.4f, -14.3f, 98f, 1.24f, Vector3.zero);
        Put("A_WreckB", s, -6.4f, -10.8f, 72f); Put("A_WreckA", s, 5.6f, -15.2f, -70f);
        Put("A_ScrapHeap", s, .2f, -15.8f, 0f); Put("A_ScrapHeap", s, w * .5f - 2.5f, -11.2f, 100f);
        Put("A_ContainerA", s, w * .5f - 1.5f, -5.2f, 90f); Put("A_TyreStack", s, -w * .5f + 1.4f, -7f, 10f); Put("A_TyreStack", s, -w * .5f + 1.5f, -4.8f, 200f);
        Put("A_TyreStack", s, 3.4f, -12.2f, 80f); Put("A_FireBarrel", s, -.6f, -7.6f, 0f); Put("A_PalletStack", s, -w * .5f + 1.5f, -2.2f, 8f); Put("A_WorkLight", s, 3.6f, -9.6f, 200f, 0f, new Vector3(.5f, 2f, .5f));
        Fence(s, "A_ChainFence", -w * .5f + .2f, -3f, -.5f, 3f); Fence(s, "A_ChainFence", 3f, w * .5f - .2f, -.5f, 3f);
        Glow(s, -.6f, 1.4f, -7.6f, new Color(1f, .5f, .2f), 8f, 9f); Glow(s, 3.2f, 2.3f, -10.4f, Cold, 8f, 10f);
        AreaDone("Scrapyard", s, .2f, -10.8f, 0f, NightManager.StreetKind.Rivals, 2, -2.2f, -8.4f, .4f);
    }

    void FillChurch(Spot s, float w)
    {
        Material path = Mat(new Color(.42f, .38f, .34f), .25f);
        Line(s, 0f, -7f, 2.6f, 13.6f, path, .03f);
        Put("A_ChapelFront", s, 0f, -17f, 0f, 0f, new Vector3(7.4f, 5.2f, 1.2f));
        string[] graves = { "A_GraveA", "A_GraveB", "A_GraveA", "A_GraveC" };
        for (int side = -1; side <= 1; side += 2)
            for (int r = 0; r < 4; r++)
                for (int k = 0; k < 2; k++)
                {
                    if (side > 0 && r == 3) continue;
                    float x = side * (2.9f + k * 2.3f) + Range(-.15f, .15f), z = -3.6f - r * 2.9f + Range(-.2f, .2f);
                    Put(graves[_rng.Next(4)], s, x, z, Range(-7f, 7f));
                }
        Fence(s, "A_IronFence", -w * .5f + .2f, -1.7f, -.4f, 1.6f); Fence(s, "A_IronFence", 1.7f, w * .5f - .2f, -.4f, 1.6f);
        foreach (float x in new[] { -w * .5f + 1.4f, w * .5f - 1.4f }) { Put("Tree", s, x, -9f, x * 40f, 0f, new Vector3(.45f, 3f, .45f)); Put("Bush", s, x, -2f, x * 9f, 0f, new Vector3(.8f, .8f, .8f)); }
        Put("Bench", s, 2.3f, -14.2f, -90f, 0f, new Vector3(1.8f, .8f, .55f)); Put("ParkLamp", s, -1.8f, -1.6f, 0f, 0f, new Vector3(.25f, 3.6f, .25f)); Put("ParkLamp", s, 1.8f, -11.9f, 0f, 0f, new Vector3(.25f, 3.6f, .25f));
        Glow(s, -1.8f, 3.4f, -1.6f, Theme.lampColor, 8f, 9f); Glow(s, 1.8f, 3.4f, -11.9f, Theme.lampColor, 8f, 9f); Glow(s, 0f, 3f, -14.6f, new Color(1f, .6f, .3f), 6f, 8f);
        AreaDone("Churchyard", s, -2.6f, -14.6f, 60f, NightManager.StreetKind.Dealer, 2, 5f, -13.4f, .5f);
    }

    void FillYard(Spot s, float w)
    {
        Put("A_ContainerA", s, -w * .5f + 3.5f, -16.5f, 0f); Put("A_ContainerB", s, -w * .5f + 3.7f, -13.6f, 0f); Put("A_ContainerB", s, -w * .5f + 3.6f, -16.3f, 2f, 2.61f, Vector3.zero);
        Put("A_ContainerB", s, w * .5f - 1.5f, -13.6f, 90f); Put("A_ContainerA", s, w * .5f - 1.5f, -6.9f, 90f); Put("A_ContainerA", s, w * .5f - 1.6f, -13.2f, 87f, 2.61f, Vector3.zero);
        Put("A_Forklift", s, .6f, -11.6f, 28f, 0f, new Vector3(1.2f, 2.1f, 2.6f)); Put("A_PalletStack", s, 2.6f, -15.8f, 5f); Put("A_PalletStack", s, -w * .5f + 1.4f, -9.8f, 92f); Put("A_PalletStack", s, -w * .5f + 1.4f, -8.2f, 88f);
        Put("A_NetPile", s, -w * .5f + 1.6f, -5.4f, 40f); Put("A_CrabPots", s, -w * .5f + 1.2f, -3f, 10f); Put("A_Mooring", s, -3f, -1.2f, 0f); Put("A_Mooring", s, 3f, -1.2f, 0f);
        Put("Crate", s, -2.6f, -9.4f, 20f); Put("Crate", s, -2.5f, -8.6f, 50f); Put("Crate", s, -2.6f, -9.3f, 35f, .61f, Vector3.zero);
        Put("A_FloodLight", s, 0f, -17.2f, 0f, 0f, new Vector3(.3f, 6f, .3f)); Glow(s, 0f, 5.2f, -14.5f, Cold, 14f, 16f); Glow(s, -4f, 2.6f, -4f, Warm, 6f, 8f);
        AreaDone("Container yard", s, 2.6f, -5f, -30f, NightManager.StreetKind.Dice, 3, -.6f, -5.6f, .3f);
    }

    void FillFood(Spot s, float w)
    {
        Put("A_FoodTruck", s, -3.2f, -15.6f, 0f, 0f, new Vector3(5.4f, 2.6f, 2.1f)); Put("A_FoodTruck", s, w * .5f - 1.7f, -9f, -90f, 0f, new Vector3(5.4f, 2.6f, 2.1f));
        for (int i = 0; i < 4; i++) Put("PicnicTable", s, -5.6f + (i % 2) * 4.6f, -5f - (i / 2) * 4f, Range(-9f, 9f));
        for (int r = 0; r < 3; r++)
        {
            float z = -3f - r * 4f;
            foreach (float x in new[] { -7.4f, -.3f }) Put("A_FestoonPost", s, x, z, 0f, 0f, new Vector3(.4f, 4f, .4f));
            Put("A_Festoon", s, -3.85f, z, 0f, 0f, Vector3.zero);
        }
        Put("A_KegTable", s, 3.4f, -15.8f, 0f); Put("Bin", s, 1.2f, -13.2f, 0f); Put("Bin", s, 6f, -3.6f, 0f); Put("ChalkboardSign", s, -.8f, -13.3f, 15f); Put("Planter", s, -4.4f, -.6f, 0f); Put("Planter", s, 4.4f, -.6f, 0f);
        Glow(s, -3.6f, 2.8f, -13.4f, Warm, 9f, 9f); Glow(s, w * .5f - 4.2f, 2.8f, -9f, Warm, 9f, 9f); Glow(s, -3.8f, 3.2f, -5f, Warm, 7f, 9f);
        AreaDone("Food court", s, 3f, -5.6f, 20f, NightManager.StreetKind.Food, 4, 3.4f, -12.4f);
    }

    void FillMarket(Spot s, float half)
    {
        string[] kinds = { "A_StallA", "A_StallB", "A_StallC" };
        int n = Mathf.Max(2, Mathf.FloorToInt((half * 2f - 3f) / 3.3f)), k = _rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            float z = (i - (n - 1) * .5f) * 3.3f;
            for (int side = -1; side <= 1; side += 2)
            {
                if (i == n / 2 && side > 0) { Put("A_Baskets", s, 3f, z, 30f); Put("Crate", s, 3.2f, z + 1f, 14f); continue; }   // room for whoever's dealing
                Put(kinds[k++ % 3], s, side * 2.85f, z, -90f * side + Range(-3f, 3f), 0f, new Vector3(2.4f, 1f, 1.5f));
            }
            if (i % 2 == 0) { Put("A_Lanterns", s, 0f, z + 1.65f, 0f, 0f, Vector3.zero); foreach (float x in new[] { -3.85f, 3.85f }) Put("A_FestoonPost", s, x, z + 1.65f, 0f, 0f, new Vector3(.4f, 4f, .4f)); }
            if (i % 2 == 0) Glow(s, 0f, 3.1f, z + 1.2f, new Color(1f, .55f, .28f), 9f, 9f);
        }
        AreaDone("Night market", s, 1.5f, (n / 2 - (n - 1) * .5f) * 3.3f, -90f, NightManager.StreetKind.Dealer, 4, 0f, -half + 1.8f);
    }

    void FillParty(Spot s, float half)
    {
        float z = half - 3.1f;
        Put("A_Stage", s, 0f, z, 180f, 0f, Vector3.zero);
        Solid(s, 0f, .26f, z, new Vector3(6f, .52f, 3.6f)); Solid(s, 0f, 1.8f, z + 1.72f, new Vector3(6f, 3.6f, .2f));
        foreach (float x in new[] { -3.7f, 3.7f }) Put("A_Speaker", s, x, z - 1.7f, 180f);
        float free = z - 2.2f + half;
        Put("A_KegTable", s, -3.3f, -half + 3f, 90f); Put("A_PortaLoo", s, 3.3f, -half + 1.6f, -90f); Put("A_PortaLoo", s, 3.3f, -half + 2.9f, -90f); Put("Bin", s, -3.4f, -half + 5f, 0f); Put("A_FireBarrel", s, 3.2f, -half + 5.4f, 0f);
        for (float q = -half + 4.4f; q < z - 3f; q += 4.5f)
        {
            Put("A_Lanterns", s, 0f, q, 0f, 0f, Vector3.zero);
            foreach (float x in new[] { -3.85f, 3.85f }) Put("A_FestoonPost", s, x, q, 0f, 0f, new Vector3(.4f, 4f, .4f));
        }
        Glow(s, -2f, 3f, z - 2.6f, new Color(1f, .35f, .6f), 9f, 9f); Glow(s, 2f, 3f, z - 2.6f, new Color(.3f, .7f, 1f), 9f, 9f); Glow(s, 0f, 3.2f, -half + 4f, Warm, 8f, 9f);
        AreaDone("Block party", s, -2.6f, -half + 6.6f, 90f, NightManager.StreetKind.Dice, 5, .4f, z - 5f, .5f);
    }

    /// <summary>A bare collider, for models that aren't one simple box.</summary>
    void Solid(Spot s, float x, float y, float z, Vector3 size)
    {
        var go = new GameObject("Collider");
        go.transform.SetParent(AreaGroup, false);
        go.transform.localPosition = s.P(x, z, y);
        go.transform.localRotation = s.rot;
        Box(go, Vector3.zero, size);
    }

    void FillWorks(Spot s, float half)
    {
        Put("A_Pit", s, -.6f, 0f, 90f, 0f, new Vector3(4.2f, .7f, 2.6f)); Put("A_Digger", s, 1.9f, 4.6f, 200f, 0f, new Vector3(1.6f, 2.2f, 2.4f)); Put("A_PipeStack", s, -2.6f, 5.8f, 90f); Put("A_SandHeap", s, 2.2f, -4.6f, 30f, 0f, new Vector3(1.9f, .6f, 1.6f));
        Put("A_WorkLight", s, 2.9f, .4f, -90f, 0f, new Vector3(.5f, 2f, .5f)); Put("A_WorkLight", s, -3f, -3f, 60f, 0f, new Vector3(.5f, 2f, .5f)); Put("A_PortaLoo", s, -3.2f, -5.4f, 90f); Put("A_PalletStack", s, -3f, -half + 1.6f, 90f);
        foreach (var (x, z) in new[] { (2.4f, 2f), (-2.8f, 2.6f), (1.9f, -2.3f), (-2.2f, -2.4f) }) Put("TrafficCone", s, x, z, 0f);
        Glow(s, 1.6f, 2.4f, .4f, Cold, 9f, 10f); Glow(s, -1.8f, 2.4f, -2.4f, Cold, 8f, 9f);
        AreaDone("Roadworks", s, -.2f, -half + 2.2f, 180f, NightManager.StreetKind.Rivals, 0, 0f, 0f);
    }

    /// <summary>A street given back to trees.</summary>
    void FillMews(Spot s, float half)
    {
        int n = Mathf.Max(2, Mathf.FloorToInt((half * 2f - 3f) / 5.5f));
        for (int i = 0; i < n; i++)
        {
            float z = (i - (n - 1) * .5f) * 5.5f;
            Slab("Bed", s, 0f, z, 1.9f, 3.4f, .16f, Mat(Theme.grassColor, .1f), .2f);
            Put("Tree", s, 0f, z + .7f, i * 77f, .16f, new Vector3(.45f, 3f, .45f)); Put("Bush", s, 0f, z - 1f, i * 40f, .16f, new Vector3(.8f, .8f, .8f));
            int e = i % 2 == 0 ? -1 : 1;
            Put("Bench", s, e * 1.55f, z, e * 90f, 0f, new Vector3(1.8f, .8f, .55f));
            Put("Planter", s, -e * 3.5f, z + 1.2f, 90f);
            if (i < n - 1) { Put("ParkLamp", s, 0f, z + 2.75f, 0f, 0f, new Vector3(.25f, 3.6f, .25f)); Glow(s, 0f, 3.5f, z + 2.75f, Theme.lampColor, 9f, 10f); }
        }
        Put("Bin", s, 3.4f, -half + 1.4f, 0f);
        AreaDone("The mews", s, -2.6f, (n % 2 == 0 ? 0f : 2.75f), 90f, NightManager.StreetKind.Vending, 2, 2.6f, -half + 3.6f, .4f);
    }

    /// <summary>A street of tables under strings of bulbs.</summary>
    void FillTerrace(Spot s, float half)
    {
        int n = Mathf.Max(2, Mathf.FloorToInt((half * 2f - 3f) / 3.8f));
        for (int i = 0; i < n; i++)
        {
            float z = (i - (n - 1) * .5f) * 3.8f;
            Put("PicnicTable", s, -2.3f, z, 90f + Range(-7f, 7f));
            if (i != n / 2) Put("PicnicTable", s, 2.3f, z, 90f + Range(-7f, 7f));
            if (i % 2 != 0) continue;
            foreach (float x in new[] { -3.5f, 3.5f }) Put("A_FestoonPost", s, x, z + 1.9f, 0f, 0f, new Vector3(.4f, 4f, .4f));
            Put("A_Festoon", s, 0f, z + 1.9f, 0f, 0f, Vector3.zero);
            Glow(s, 0f, 3.2f, z + 1.9f, Warm, 8f, 9f);
        }
        Put("ChalkboardSign", s, 1.1f, -half + 1f, 170f); Put("Planter", s, -3.3f, half - 1f, 0f); Put("Planter", s, 3.3f, half - 1f, 0f);
        AreaDone("Beer garden", s, 2.5f, (n / 2 - (n - 1) * .5f) * 3.8f, -90f, NightManager.StreetKind.Food, 4, .1f, -half + 2.6f, .5f);
    }

    /// <summary>A gap between two buildings of a block. Kept clear down the middle: it may be a way through.</summary>
    void FillNook(Spot s, float w, float depth, bool through)
    {
        Slab("AreaGround", s, 0f, -depth * .5f, w, depth, .02f, Mat(Theme.sidewalkColor * .7f, .3f));
        float e = w * .5f, last = -depth + 1.4f;
        switch (_rng.Next(3))
        {
            case 0:   // somebody's garden
                for (float z = -1.6f; z > last; z -= 2f) Put("Planter", s, -e + .45f, z, 90f);
                Put("Bench", s, e - .5f, -3.4f, -90f, 0f, new Vector3(1.8f, .8f, .55f)); Put("Bush", s, e - .7f, -5.6f, 20f, 0f, new Vector3(.8f, .8f, .8f)); Put("Crate", s, e - .6f, -1.4f, 10f);
                break;
            case 1:   // the back of a shop
                Put("A_PalletStack", s, -e + .7f, -2.2f, 90f); Put("TrashBags", s, -e + .8f, -4.4f, 0f); Put("Crate", s, e - .5f, -2f, 8f); Put("Crate", s, e - .5f, -2.8f, 30f); Put("Crate", s, e - .5f, -2.4f, 20f, .61f, Vector3.zero); Put("Bin", s, e - .5f, -4.6f, 0f);
                break;
            default:  // where the regulars keep warm
                Put("A_FireBarrel", s, e - 1f, -4.4f, 0f); Put("A_TyreStack", s, -e + .9f, -3f, 40f); Put("Pallet", s, e - .8f, -1.8f, 90f); Put("Crate", s, -e + .6f, -5f, 25f);
                Glow(s, e - 1f, 1.4f, -4.4f, new Color(1f, .5f, .2f), 6f, 7f);
                break;
        }
        if (!through)
        {
            Glow(s, 0f, 3.2f, -depth + 1.5f, Warm, 5f, 7f);
            AreaDone("Back lot", s, 0f, Mathf.Max(-depth + 1.6f, -7.5f), 0f, NightManager.StreetKind.Dealer, 0, 0f, 0f);
        }
    }

    // ───────────── the waterfront ─────────────

    void BuildWaterfront()
    {
        if (_waterSide < 0) return;
        RowFrame(_waterSide, _maxX, _maxZ, _edge, out var start, out var right, out var normal, out float len);
        var s = new Spot { at = start + right * (len * .5f) + Vector3.up * sidewalkHeight, rot = Quaternion.LookRotation(normal) };   // z negative = out over the water
        float half = len * .5f, pier = Range(-.22f, .22f) * len, pw = 5.6f, pl = 12f, rail = -Promenade + .25f;
        _pierAt = pier;
        Material stone = Mat(new Color(.33f, .31f, .30f), .3f), wood = Mat(new Color(.40f, .27f, .17f), .3f, null, "Tex_WoodFloor", 2f), dark = Mat(new Color(.10f, .07f, .05f), .2f);
        Slab("Promenade", s, 0f, -Promenade * .5f, len, Promenade, .0f, Mat(Theme.sidewalkColor * 1.1f, .35f));
        Slab("Quay", s, 0f, -Promenade - .2f, len, .5f, .06f, stone, 2.2f);
        Slab("Pier", s, pier, -Promenade - pl * .5f, pw, pl, .07f, wood, .22f);
        for (int i = 0; i < 4; i++)
            foreach (int e in new[] { -1, 1 })
                Prim(PrimitiveType.Cylinder, "PierPost", AreaGroup, s.P(pier + e * (pw * .5f - .2f), -Promenade - 1.5f - i * 3.2f, -1.1f), new Vector3(.32f, 1.1f, .32f), dark, false);

        // Rail along the quay and around the pier, with something solid behind it that nobody vaults.
        for (float x = -half + 1f; x < half - .5f; x += 2f) if (Mathf.Abs(x - pier) > pw * .5f + .9f) Put("A_Rail", s, x, rail, 0f, 0f, Vector3.zero);
        for (int i = 0; i < 6; i++) foreach (int e in new[] { -1, 1 }) Put("A_Rail", s, pier + e * (pw * .5f - .12f), -Promenade - 1f - i * 2f, 90f, .07f, Vector3.zero);
        for (int i = 0; i < 3; i++) Put("A_Rail", s, pier + (i - 1) * 1.8f, -Promenade - pl + .15f, 0f, .07f, Vector3.zero);
        Wall(s, (-half + pier - pw * .5f) * .5f, rail, pier - pw * .5f + half, .16f); Wall(s, (half + pier + pw * .5f) * .5f, rail, half - pier - pw * .5f, .16f);
        foreach (int e in new[] { -1, 1 }) Wall(s, pier + e * (pw * .5f - .1f), -Promenade - pl * .5f, .16f, pl);
        Wall(s, pier, -Promenade - pl + .1f, pw, .16f);

        // The pier.
        float z0 = -Promenade - pl;
        Put("A_BaitShack", s, pier - .7f, z0 + 1.7f, 0f, .07f, new Vector3(3.5f, 2.5f, 2.4f)); Put("A_CrabPots", s, pier + 1.6f, z0 + 3.9f, 80f, .07f); Put("A_NetPile", s, pier - 1.7f, z0 + 5.2f, 70f, .07f, new Vector3(1.2f, .5f, 1f));
        Put("A_Mooring", s, pier + 2.2f, z0 + 6.6f, 0f, .07f); Put("A_Mooring", s, pier - 2.2f, z0 + 8.4f, 0f, .07f); Put("A_LifeRing", s, pier + 2.3f, z0 + 9f, -90f, .07f);
        Glow(s, pier, 2.4f, z0 + 3.8f, Warm, 8f, 9f); Glow(s, pier, 2.8f, -Promenade + .5f, Theme.lampColor, 7f, 9f);
        AreaDone("The pier", s, pier + .5f, z0 + 7f, 0f, NightManager.StreetKind.Dice, 3, pier - .2f, -Promenade + 2f, .35f);

        // Along the promenade.
        for (float x = -half + 16f; x < half - 14f; x += 12f)
        {
            if (Mathf.Abs(x - pier) < 6f) continue;
            Put("Bench", s, x, -4.6f, 180f, 0f, new Vector3(1.8f, .8f, .55f));
            Put("ParkLamp", s, x + 4f, -5.6f, 0f, 0f, new Vector3(.25f, 3.6f, .25f)); Glow(s, x + 4f, 3.5f, -5.6f, Theme.lampColor, 9f, 11f);
            Put("A_Mooring", s, x - 3f, -6.1f, 0f);
            if (_rng.NextDouble() < .5) Put("A_LifeRing", s, x + 2f, -6.2f, 180f);
            if (_rng.NextDouble() < .4) Put("A_CrabPots", s, x - 1.6f, -5.9f, 0f); else if (_rng.NextDouble() < .5) Put("Planter", s, x + 6.6f, -5.7f, 0f);
        }

        // Out there: water, two boats and the far shore.
        var water = Prim(PrimitiveType.Cube, "Water", AreaGroup, s.P(0f, -40f, -1.5f), new Vector3(len + 260f, .1f, 220f), PaintedWater(), false);
        water.transform.localRotation = s.rot;
        Ship("A_Tug", s, pier + (pier > 0f ? -17f : 17f), -Promenade - 4.6f, 90f, .3f);
        Ship("A_Trawler", s, pier + (pier > 0f ? -34f : 34f), -Promenade - 13f, 86f, .7f);
        BackRow(s.P(0f, -78f), normal, len + 30f);
        Slab("FarQuay", s, 0f, -77f, len + 60f, 3f, .0f, stone, 2.4f);
    }

    /// <summary>Something to stop at that isn't there to see (nor for the camera).</summary>
    void Wall(Spot s, float x, float z, float w, float d)
    {
        var go = Box("Edge", AreaGroup, s.P(x, z, 1.8f), new Vector3(w, 3.6f, d), null);
        go.transform.localRotation = s.rot;
        go.layer = 2;
        _static.Remove(go);
        DestroyImmediate(go.GetComponent<MeshRenderer>());
    }

    Material PaintedWater()
    {
        var m = Mat(new Color(.03f, .09f, .11f), .93f);
        return m;
    }

    void Ship(string model, Spot s, float x, float z, float yaw, float phase)
    {
        var go = Put(model, s, x, z, yaw, -1.25f, Vector3.zero);
        if (go == null) return;
        _static.Remove(go);
        go.AddComponent<Afloat>().phase = phase * 6f;
        Glow(s, x, 3f, z + 1f, Warm, 6f, 10f);
    }
}
