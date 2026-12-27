using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Bends the finished flat city (<see cref="CityWarp"/>): walls, window kits and ground slabs vertex by vertex, everything
/// else moved and turned as a piece. Runs once, after dressing and before static batching. Draws no random numbers.
/// </summary>
public partial class CityGenerator
{
    [Tooltip("How far the streets wander. 0 = the straight plan.")]
    [SerializeField, Range(0f, 1.3f)] private float bend = 1f;

    /// <summary>Flat plan to real position for tonight's city (null without one).</summary>
    public CityWarp Warp { get; private set; }

    /// <summary>Lots of a building row (or a free-standing tower), and the row-local z of its front.</summary>
    readonly Dictionary<Transform, (List<CityWarp.Lot> lots, float front)> _rows = new();
    readonly List<(Transform t, float w, float d)> _towers = new();

    static readonly HashSet<string> Folders = new()
    {
        "Ground", "Blocks", "Boundary", "StreetProps", "Dressing", "Park", "Alley", "ElevatedLine", "BillboardSquare", "Areas",
    };

    void PlanWarp(Lot home, List<Lot> bars)
    {
        Warp = new CityWarp(Seed, bend);
        Vector3 Flat(Vector3 world) => _root.InverseTransformPoint(world);
        var lot0 = _meetingLot;
        Vector3 c = lot0 != null ? Flat(lot0.front) : Vector3.zero, n = lot0 != null ? LocalDir(lot0.normal) : Vector3.forward, r = Vector3.Cross(Vector3.up, n);
        float half = lot0 != null ? lot0.w * .5f + 3f : 5f;
        Vector3 p = c - r * half - n * 16f, q = c + r * half + n * 9f;
        Warp.Hold(Rect.MinMaxRect(Mathf.Min(p.x, q.x), Mathf.Min(p.z, q.z), Mathf.Max(p.x, q.x), Mathf.Max(p.z, q.z)));

        void Register(Lot lot, bool behind)
        {
            float s0 = 0f, s1 = 0f;
            if (!behind && lot != lot0 && lot != home && !bars.Contains(lot) && lot.usable && ClearCorner(lot))   // bars stay flush: their tables, ropes and signs do
            {
                float a = Hash01(lot.front + Vector3.up * 21f), b = Hash01(lot.front + Vector3.up * 33f), k = Hash01(lot.front + Vector3.up * 47f);
                {
                    float most = Mathf.Min(lot.boundary ? 3.4f : 2.3f, lot.depth - 5f);
                    float at = a < .28f ? 0f : most * b * b * .75f + .25f * most * b;
                    s0 = Mathf.Clamp(at + (k - .5f) * .16f * lot.w, 0f, most); s1 = Mathf.Clamp(at - (k - .5f) * .16f * lot.w, 0f, most);
                }
            }
            var l = new CityWarp.Lot
            {
                origin = Flat(lot.row.position), right = LocalDir(lot.row.right), normal = LocalDir(lot.row.forward),
                x0 = lot.x0, w = lot.w, depth = lot.depth, s0 = s0, s1 = s1, still = lot == lot0, boundary = lot.boundary && !behind, behind = behind,
            };
            Warp.Add(l);
            if (!_rows.TryGetValue(lot.row, out var e)) _rows[lot.row] = e = (new List<CityWarp.Lot>(), 0f);
            e.lots.Add(l);
            if (!behind && lot.interior != null) _rows[lot.interior] = (new List<CityWarp.Lot> { l }, 0f);
        }
        foreach (var lot in _lots) Register(lot, false);
        foreach (var lot in _backLots) Register(lot, true);
        foreach (var (t, w, d) in _towers)
        {
            var l = new CityWarp.Lot { origin = Flat(t.position) + Vector3.forward * (d * .5f), right = Vector3.right, normal = Vector3.forward, x0 = -w * .5f, w = w, depth = d };
            Warp.Add(l);
            _rows[t] = (new List<CityWarp.Lot> { l }, d * .5f);
        }
    }

    static CityWarp.Lot LotAt(List<CityWarp.Lot> lots, float x)
    {
        CityWarp.Lot best = null; float off = float.MaxValue;
        foreach (var l in lots)
        {
            float d = Mathf.Max(0f, Mathf.Max(l.x0 - x, x - l.x0 - l.w));
            if (d < off) { off = d; best = l; }
        }
        return best;
    }

    /// <summary>Row-local kit matrix, before it is merged: sits on its own building's bent wall.</summary>
    Matrix4x4 BentKit(Transform space, Matrix4x4 m)
    {
        if (Warp == null || !_rows.TryGetValue(space, out var row)) return m;
        Vector3 at = m.GetColumn(3);
        var l = LotAt(row.lots, at.x);
        if (l.still) return m;
        Vector3 to = space.InverseTransformPoint(_root.TransformPoint(CityWarp.InLot(l, at.x, at.z - row.front)));
        to.y = at.y;
        CityWarp.Frame(l, at.x, at.z - row.front, out var ex, out var ez);
        ex = space.InverseTransformDirection(_root.TransformDirection(ex)); ez = space.InverseTransformDirection(_root.TransformDirection(ez));
        var a = Matrix4x4.identity;
        a.SetColumn(0, ex); a.SetColumn(2, ez);
        a.SetColumn(3, new Vector4(to.x, to.y, to.z, 1f));
        return a * Matrix4x4.Translate(-at) * m;
    }

    void BendCity()
    {
        _loose.Clear();
        BendFolder(_root);
        Physics.SyncTransforms();
        Untangle();
    }

    readonly List<Transform> _loose = new();

    static readonly HashSet<string> Rooted = new()
    {
        "LampUnit", "Subway", "ParkArch", "Column", "CrossBeam", "Scaffolding", "Street/Bollard", "Bollard", "A_ChainFence", "A_IronFence", "A_Rail",
        "Edge", "Collider", "A_FestoonPost", "A_Hoop", "A_FloodLight", "Tree", "Hydrant", "TrafficLight", "A_Canopy", "A_Kiosk", "A_ChapelFront", "A_BaitShack", "A_Pit",
    };

    /// <summary>
    /// Things that stood a hand apart on the plan can touch once their wall has turned. Slide the smaller ones clear.
    /// A continuous function of the layout, so machines agree to well under a millimetre.
    /// </summary>
    void Untangle()
    {
        var hits = new Collider[24];
        for (int round = 0; round < 3; round++)
        {
            foreach (var t in _loose)
            {
                Vector3 push = Vector3.zero;
                foreach (var c in t.GetComponentsInChildren<Collider>())
                {
                    if (c.isTrigger) continue;
                    var b = c.bounds;
                    int n = Physics.OverlapBoxNonAlloc(b.center, b.extents + Vector3.one * .03f, hits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++)
                    {
                        var o = hits[i];
                        if (!o.transform.IsChildOf(_root) || o.transform.IsChildOf(t) || o.bounds.max.y < b.min.y + .22f || o.name == "Edge") continue;
                        if (!Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, o, o.transform.position, o.transform.rotation, out var dir, out float deep)) continue;
                        dir.y = 0f;
                        if (dir.sqrMagnitude < .2f) continue;
                        dir = dir.normalized * (deep + .02f);
                        if (dir.sqrMagnitude > push.sqrMagnitude) push = dir;
                    }
                }
                if (push != Vector3.zero) t.position += Vector3.ClampMagnitude(push, .35f);
            }
            Physics.SyncTransforms();
        }
    }

    void BendFolder(Transform folder)
    {
        var kids = new List<Transform>();
        foreach (Transform t in folder) kids.Add(t);
        foreach (var t in kids)
        {
            if (_rows.TryGetValue(t, out var row)) BendRow(t, row.lots, row.front);
            else if (Folders.Contains(t.name) || t.name.StartsWith("Block_")) BendFolder(t);
            else if (t.name is "SpawnPoints" or "ElevatedTrains" or "Water" or "CityLook Volume") continue;   // still, or bends itself
            else BendThing(t);
        }
    }

    void BendRow(Transform row, List<CityWarp.Lot> lots, float front)
    {
        var kids = new List<Transform>();
        foreach (Transform t in row) kids.Add(t);
        float y0 = _root.InverseTransformPoint(row.position).y;
        foreach (var t in kids)
        {
            var mf = t.GetComponent<MeshFilter>();
            bool wall = mf != null && mf.sharedMesh != null && mf.sharedMesh.name == "Building", box = mf != null && mf.sharedMesh != null && mf.sharedMesh.name == "Cube" && t.childCount == 0;
            Vector3 c = wall ? mf.sharedMesh.bounds.center : t.localPosition;
            var l = LotAt(lots, c.x);
            if (l.still) continue;
            if (wall || box)
            {
                Vector3 Map(Vector3 v) { var p = CityWarp.InLot(l, v.x, v.z - front); p.y = y0 + v.y; return p; }
                var mesh = wall ? mf.sharedMesh : Instantiate(mf.sharedMesh);
                mesh.name = wall ? "Building" : "Bent";
                var local = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale);
                var v3 = mesh.vertices;
                for (int i = 0; i < v3.Length; i++) v3[i] = Map(local.MultiplyPoint3x4(v3[i]));
                Finish(t, mf, mesh, v3, true);
                continue;
            }
            Vector3 lp = t.localPosition;
            CityWarp.Frame(l, lp.x, lp.z - front, out var ex, out _);
            Vector3 at = CityWarp.InLot(l, lp.x, lp.z - front); at.y = y0 + lp.y;
            float turn = Vector3.SignedAngle(LocalDir(row.right), new Vector3(ex.x, 0f, ex.z), Vector3.up);
            var rot = Quaternion.AngleAxis(turn, Vector3.up) * t.rotation;
            t.SetPositionAndRotation(_root.TransformPoint(at), rot);
        }
    }

    /// <summary>Hands a mesh whose vertices are now city coordinates back to its object, with a matching collider.</summary>
    void Finish(Transform t, MeshFilter mf, Mesh mesh, Vector3[] verts, bool convex)
    {
        mesh.vertices = verts;
        mesh.RecalculateNormals();
        if (mesh.name == "Building") mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        if (!_meshes.Contains(mesh)) _meshes.Add(mesh);
        t.SetPositionAndRotation(_root.position, _root.rotation);
        t.localScale = Vector3.one;
        if (mf != null) mf.sharedMesh = mesh;
        var old = t.GetComponent<BoxCollider>();
        if (old == null || !old.enabled) return;
        DestroyCollider(old);
        var col = t.gameObject.AddComponent<MeshCollider>();
        col.convex = convex;
        col.sharedMesh = mesh;
    }

    void BendThing(Transform t)
    {
        Vector3 p = _root.InverseTransformPoint(t.position);
        var mf = t.GetComponent<MeshFilter>();
        string shape = mf != null && mf.sharedMesh != null && t.childCount == 0 ? mf.sharedMesh.name : "";
        Vector3 size = t.localScale;
        if (shape == "Cube" && Mathf.Max(size.x, size.z) > 2.5f && Mathf.Abs(t.up.y) > .99f) { BendSlab(t, mf); return; }
        if (shape == "Cylinder" && size.y > 1.5f * size.x)   // wires, rails, ropes: keep both ends where they belong
        {
            Vector3 half = _root.InverseTransformDirection(t.up) * size.y;
            Vector3 a = Warp.Point(p - half), b = Warp.Point(p + half), d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            t.position = _root.TransformPoint((a + b) * .5f);
            t.rotation = Quaternion.FromToRotation(Vector3.up, _root.TransformDirection(d.normalized));
            t.localScale = new Vector3(size.x, d.magnitude * .5f, size.z);
            return;
        }
        Vector3 at = Warp.Point(p, out float turn);
        if (float.IsNaN(turn)) turn = StreetTurn(p);
        t.SetPositionAndRotation(_root.TransformPoint(at), Quaternion.AngleAxis(turn, Vector3.up) * t.rotation);
        if (!Rooted.Contains(t.name) && (Warp.Point(p) - p).sqrMagnitude > 1e-4f) _loose.Add(t);
    }

    /// <summary>How far the nearest street has turned at a flat position (degrees). Mid-block: the average of both directions.</summary>
    float StreetTurn(Vector3 p)
    {
        float dx = float.MaxValue, dz = float.MaxValue;
        foreach (float x in _xs) dx = Mathf.Min(dx, Mathf.Abs(p.x - x));
        foreach (float z in _zs) dz = Mathf.Min(dz, Mathf.Abs(p.z - z));
        float alongZ = Vector3.SignedAngle(Vector3.forward, Warp.Along(p, Vector3.forward), Vector3.up), alongX = Vector3.SignedAngle(Vector3.right, Warp.Along(p, Vector3.right), Vector3.up);
        if (p.x < 0f || p.x > _maxX) dz = float.MaxValue; else if (p.z < 0f || p.z > _maxZ) dx = float.MaxValue;   // past the ring road
        if (dx > _edge + 1f && dz > _edge + 1f) return (alongZ + alongX) * .5f;
        return dx < dz ? alongZ : alongX;
    }

    /// <summary>A long flat box, cut into short lengths that follow the bend.</summary>
    void BendSlab(Transform t, MeshFilter mf)
    {
        const float Step = 3f;
        Vector3 size = t.localScale;
        int nx = Mathf.Clamp(Mathf.CeilToInt(size.x / Step), 1, 120), nz = Mathf.Clamp(Mathf.CeilToInt(size.z / Step), 1, 120);
        var m = _root.worldToLocalMatrix * t.localToWorldMatrix;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        void Sheet(System.Func<float, float, Vector3> at, int a, int b, bool flip)
        {
            int s = v.Count;
            for (int j = 0; j <= b; j++)
            for (int i = 0; i <= a; i++) { float x = i / (float)a, y = j / (float)b; v.Add(Warp.Street(m.MultiplyPoint3x4(at(x, y)))); uv.Add(new Vector2(x, y)); }
            for (int j = 0; j < b; j++)
            for (int i = 0; i < a; i++)
            {
                int k = s + j * (a + 1) + i;
                if (flip) tri.AddRange(new[] { k, k + 1, k + a + 1, k + 1, k + a + 2, k + a + 1 });
                else tri.AddRange(new[] { k, k + a + 1, k + 1, k + 1, k + a + 1, k + a + 2 });
            }
        }
        Sheet((x, y) => new Vector3(x - .5f, .5f, y - .5f), nx, nz, false);                                   // top
        if (size.y > .02f)
        {
            Sheet((x, y) => new Vector3(x - .5f, y - .5f, -.5f), nx, 1, false); Sheet((x, y) => new Vector3(x - .5f, y - .5f, .5f), nx, 1, true);
            Sheet((x, y) => new Vector3(-.5f, y - .5f, x - .5f), nz, 1, true); Sheet((x, y) => new Vector3(.5f, y - .5f, x - .5f), nz, 1, false);
            if (_root.InverseTransformPoint(t.position).y > 1.5f) Sheet((x, y) => new Vector3(x - .5f, -.5f, y - .5f), nx, nz, true);   // seen from below
        }
        var mesh = new Mesh { name = "Bent", indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
        var verts = v.ToArray();
        mesh.vertices = verts; mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
        Finish(t, t.GetComponent<MeshRenderer>() != null ? mf : null, mesh, verts, false);
    }
}
