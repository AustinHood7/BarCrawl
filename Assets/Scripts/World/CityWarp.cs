using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Turns the generator's straight plan into streets that wander. The city is laid out, dressed and checked for
/// clearances on a flat grid; this maps every flat position to where it really stands: a slow bend across town
/// (<see cref="Street"/>), plus each building's own set-back and angle (<see cref="Point"/>).
///
/// Pure function of the seed, so every machine bends the same city; nothing is synced. Anything that thinks in street
/// coordinates (traffic, walkers, props) works on the flat plan and maps the result. Positions are root-local.
/// The meeting bar and its doorstep never move: <see cref="Hold"/>.
/// </summary>
public sealed class CityWarp
{
    /// <summary>One building (or open lot) of a row: a flat rectangle and where its four corners really are.</summary>
    public sealed class Lot
    {
        public Vector3 origin, right, normal;      // flat: front-left corner of x = 0, along the row, toward the street
        public float x0, w, depth, s0, s1;         // s0 / s1: how far the two front corners stand back
        public Vector3 a, b, c, d;                 // bent: front x0, front x1, back x0, back x1
        public bool boundary;                      // an outer row
        public bool behind;                        // walls around an open lot: things follow them from further out
        public bool still;                         // the meeting bar: exactly where the plan says
    }

    const float Ease = 60f, FrontIn = 1.0f, FrontOut = 2.4f, SideIn = 2.2f, SideOut = 4.2f;   // how the bend starts away from the bar; set-back fades over the sidewalk
    readonly (Vector2 dir, float k, float amp, float phase, float fade, float from)[] _waves;   // displacement = dir * amp * sin(k * across + phase), fading along
    readonly Vector2 _skew;
    Rect _hold;
    Vector2 _zero;
    readonly Dictionary<Vector2Int, List<Lot>> _cells = new();

    public CityWarp(int seed, float strength)
    {
        var r = new System.Random(seed ^ 0x3C6EF);
        float R(float a, float b) => a + (float)r.NextDouble() * (b - a);
        // Mostly shear (a street slides sideways along its length), so road and sidewalk widths hold. Each bend is strong in
        // one part of town and nearly gone in another, or the streets would all sway in step like a wobbling grid.
        float l1 = R(150f, 235f), l2 = R(150f, 235f), l3 = R(62f, 90f), l4 = R(62f, 90f);
        (Vector2, float, float, float, float, float) W(Vector2 dir, float len, float slope) =>
            (dir, 2f * Mathf.PI / len, len * slope * strength, R(0f, 6.28f), 2f * Mathf.PI / R(190f, 280f), R(0f, 6.28f));
        _waves = new[] { W(Vector2.right, l1, .047f), W(Vector2.up, l2, .047f), W(Vector2.right, l3, .013f), W(Vector2.up, l4, .013f) };
        _skew = new Vector2(R(-.10f, .10f), R(-.10f, .10f)) * strength;   // corners that aren't square
    }

    /// <summary>Nothing inside this flat rectangle moves; the bend eases in around it.</summary>
    public void Hold(Rect area) { _hold = area; _zero = Vector2.zero; _zero = Raw(area.center); }

    Vector2 Raw(Vector2 p)
    {
        Vector2 sum = new Vector2((p.y - _hold.center.y) * _skew.x, (p.x - _hold.center.x) * _skew.y);
        foreach (var (dir, k, amp, phase, fade, from) in _waves)
        {
            bool x = dir.x > .5f;
            float across = x ? p.y + .18f * p.x : p.x - .14f * p.y;
            sum += dir * (amp * (.6f + .4f * Mathf.Sin(fade * (x ? p.x : p.y) + from)) * Mathf.Sin(k * across + phase));
        }
        return sum - _zero;
    }

    /// <summary>The town's bend alone: streets, traffic, people walking.</summary>
    public Vector3 Street(Vector3 p)
    {
        var q = new Vector2(p.x, p.z);
        float dx = Mathf.Max(0f, Mathf.Max(_hold.xMin - q.x, q.x - _hold.xMax)), dz = Mathf.Max(0f, Mathf.Max(_hold.yMin - q.y, q.y - _hold.yMax));
        float t = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dz * dz) / Ease);
        if (t <= 0f) return p;
        var d = Raw(q) * (t * t * (3f - 2f * t));
        return new Vector3(p.x + d.x, p.y, p.z + d.y);
    }

    /// <summary>The flat position that <see cref="Street"/> maps to <paramref name="bent"/>.</summary>
    public Vector3 Unstreet(Vector3 bent)
    {
        Vector3 p = bent;
        for (int i = 0; i < 14; i++) { var e = Street(p) - bent; e.y = 0f; p -= e; if (e.sqrMagnitude < 1e-7f) break; }
        return p;
    }

    /// <summary>A flat direction at <paramref name="p"/>, as it runs in the bent city.</summary>
    public Vector3 Along(Vector3 p, Vector3 dir)
    {
        var d = Street(p + dir * .5f) - Street(p - dir * .5f);
        d.y = 0f;
        return d.normalized;
    }

    // ───────────── buildings ─────────────

    public void Add(Lot l)
    {
        Vector3 F(float x, float s) => l.origin + l.right * x - l.normal * s;
        if (l.still) { l.a = F(l.x0, 0); l.b = F(l.x0 + l.w, 0); l.c = F(l.x0, l.depth); l.d = F(l.x0 + l.w, l.depth); }
        else { l.a = Street(F(l.x0, l.s0)); l.b = Street(F(l.x0 + l.w, l.s1)); l.c = Street(F(l.x0, l.depth)); l.d = Street(F(l.x0 + l.w, l.depth)); }
        Vector3 p = F(l.x0 - SideOut, -SideOut), q = F(l.x0 + l.w + SideOut, l.depth + FrontOut);
        for (int i = Cell(Mathf.Min(p.x, q.x)); i <= Cell(Mathf.Max(p.x, q.x)); i++)
        for (int j = Cell(Mathf.Min(p.z, q.z)); j <= Cell(Mathf.Max(p.z, q.z)); j++)
        {
            var key = new Vector2Int(i, j);
            if (!_cells.TryGetValue(key, out var list)) _cells[key] = list = new();
            list.Add(l);
        }
    }

    static int Cell(float v) => Mathf.FloorToInt(v * .125f);

    /// <summary>Where a point of a lot stands. x along the row, z out of the facade (negative = inside), both flat.</summary>
    public static Vector3 InLot(Lot l, float x, float z)
    {
        float u = (x - l.x0) / l.w;
        Vector3 f = Vector3.LerpUnclamped(l.a, l.b, u), k = Vector3.LerpUnclamped(l.c, l.d, u);
        return z > 0f ? f + (f - k).normalized * z : f + (f - k) * (z / l.depth);
    }

    /// <summary>The local stretch of a lot at (x, z): columns are along the row, up, and out of the facade.</summary>
    public static void Frame(Lot l, float x, float z, out Vector3 ex, out Vector3 ez)
    {
        float t = Mathf.Clamp01(-z / l.depth), u = (x - l.x0) / l.w;
        ex = Vector3.Lerp(l.b - l.a, l.d - l.c, t) / l.w;
        Vector3 f = Vector3.LerpUnclamped(l.a, l.b, u), k = Vector3.LerpUnclamped(l.c, l.d, u);
        ez = z > 0f ? (f - k).normalized : (f - k) / l.depth;
    }

    /// <summary>
    /// Where a thing on the ground stands: with a building when it leans against one of its walls, on the street's bend out
    /// at the curb, in between across the sidewalk. <paramref name="turn"/> = that wall's turn in degrees, or NaN out in the open.
    /// </summary>
    public Vector3 Point(Vector3 p, out float turn)
    {
        turn = float.NaN;
        Vector3 s = Street(p);
        if (!_cells.TryGetValue(new Vector2Int(Cell(p.x), Cell(p.z)), out var list)) return s;
        Lot lot = null;
        float best = 1f, bx = 0f, bz = 0f;
        int side = 0;                                       // 0 front, 1 back, 2 end wall
        foreach (var l in list)
        {
            var d = p - l.origin;
            float x = Vector3.Dot(d, l.right), z = Vector3.Dot(d, l.normal), off, near, far;
            int k;
            if (x >= l.x0 && x <= l.x0 + l.w)
            {
                k = z > -l.depth * .5f ? 0 : 1;
                off = k == 0 ? z : -l.depth - z; near = l.behind ? SideIn : FrontIn; far = l.behind ? SideOut : FrontOut;
                if (k == 1) { near = FrontIn; far = FrontOut; }
            }
            else if (z <= .3f && z >= -l.depth - .3f) { k = 2; off = Mathf.Max(l.x0 - x, x - l.x0 - l.w); near = l.boundary ? SideIn : FrontIn; far = l.boundary ? SideOut : FrontOut; }
            else continue;
            float t = off < -1.2f ? 1f : Mathf.InverseLerp(near, far, off);
            // Equally close to two walls: the one that's really nearer.
            float score = t + Mathf.Abs(off) * .001f;
            if (t >= 1f || score >= best) continue;
            best = score; lot = l; bx = x; bz = z; side = k;
        }
        if (lot == null) return s;
        float f = Mathf.Clamp01(best);
        Vector3 q = InLot(lot, bx, bz); q.y = p.y;
        if (f < .5f)                                        // else turn with the street, not with the wall
        {
            Frame(lot, bx, Mathf.Min(bz, 0f), out var ex, out var ez);
            turn = side == 2 ? Vector3.SignedAngle(lot.normal, Flat(ez), Vector3.up) : Vector3.SignedAngle(lot.right, Flat(ex), Vector3.up);
        }
        return Vector3.Lerp(q, s, f * f * (3f - 2f * f));
    }

    static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

    public Vector3 Point(Vector3 p) => Point(p, out _);
}
