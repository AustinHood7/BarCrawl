using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shared description of a freshly generated city, handed from <see cref="CityGenerator"/> to
/// <see cref="CityDressing"/> (street clutter) through <see cref="RaiseBuilt"/>.
///
/// All positions are root-local (the city root is translated, never rotated or scaled), at ground
/// level (y = 0 is the road surface). The generator fills this at the end of Generate, before static
/// batching, and passes its static-object list so dressing gets batched too.
/// </summary>
public class CityLayout
{
    public enum BlockKind { Buildings, Park, Meeting, Other, Plaza, Landmark }

    public struct Block
    {
        public Vector3 center;      // centre of the block's lot area
        public BlockKind kind;
        public bool hasAlley;
        public Vector3 alleyDir;    // unit vector along the alley (through the block centre), if hasAlley
        public Vector2 size;        // lot area (inside the sidewalks): x along world-ish x, y along z
        /// <summary>Centre to lot edge in direction <paramref name="n"/> (an axis direction).</summary>
        public float HalfAlong(Vector3 n) => Mathf.Abs(n.x) > 0.5f ? size.x * 0.5f : size.y * 0.5f;
        /// <summary>Half the lot edge's length on the side facing <paramref name="n"/>.</summary>
        public float HalfAcross(Vector3 n) => Mathf.Abs(n.x) > 0.5f ? size.y * 0.5f : size.x * 0.5f;
    }

    public struct Frontage
    {
        public Vector3 front;       // centre of the building's front face, at ground level
        public Vector3 normal;      // unit, horizontal, pointing at the street
        public float width;         // along the facade
        public float height;        // building height
        public bool boundary;       // one of the boundary buildings around the ring road
        public bool usable;         // front opens onto a street (corner boundary lots don't)
        public bool isBar, isHome, isMeeting;
        public int barIndex;        // valid if isBar
        public bool hasDoor;        // doorOffset is valid
        public float doorOffset;    // door centre, metres along Vector3.Cross(Vector3.up, normal) from front
    }

    /// <summary>A place with a character of its own: where an encounter can happen (flat plan).</summary>
    public struct Area
    {
        public string name;
        public Vector3 spot, facing;        // clear ground for one encounter, and the way it faces
        public NightManager.StreetKind kind;
        public Vector3 peopleAt;            // a group hangs out here
        public int people;
        public float drunk;
    }
    public List<Area> areas = new();
    /// <summary>Tables in the bars you could get under (world; the pool table is the wide one). They are merged into the rooms, so there is no object to find.</summary>
    public List<(Vector3 at, bool pool)> tables = new();
    /// <summary>Streets without cars: (0 = along x, 1 = along z; which street; which stretch).</summary>
    public HashSet<(int axis, int line, int seg)> closed = new();
    /// <summary>Everything here is on the straight plan. This says where it really stands.</summary>
    public CityWarp warp;
    /// <summary>World position of a flat-plan point (standing things).</summary>
    public Vector3 World(Vector3 flat) => root.TransformPoint(warp != null ? warp.Point(flat) : flat);
    /// <summary>Flat-plan position of a world point.</summary>
    public Vector3 Flat(Vector3 world) { var p = root.InverseTransformPoint(world); return warp != null ? warp.Unstreet(p) : p; }
    /// <summary>World direction of a flat-plan direction at a point.</summary>
    public Vector3 WorldDir(Vector3 flat, Vector3 dir) => root.TransformDirection(warp != null ? warp.Along(flat, dir) : dir);

    public Transform root;
    public int seed;
    public CityTheme theme;

    public float sidewalkWidth, roadWidth, sidewalkHeight, alleyWidth;
    /// <summary>Street centre lines: x = xs[i] (i = 0..blocksX), z = zs[j] (j = 0..blocksZ); xs[0] = zs[0] = 0.
    /// Spacing varies per column/row (CityTheme.blockWidth / blockDepth), so blocks are rectangles of different sizes.</summary>
    public float[] xs, zs;
    public int blocksX, blocksZ;
    public float MaxX => xs[blocksX];
    public float MaxZ => zs[blocksZ];

    public List<Block> blocks = new();
    public List<Frontage> frontages = new();
    /// <summary>Spots already taken by generator props (lamps, doors, bins, trees, dumpsters...).</summary>
    public List<Vector3> occupied = new();

    // Ground-level footprints in city space. Index by 4m cells so walkers can query
    // the same static geometry every frame without scanning the whole city.
    readonly Dictionary<Vector2Int,List<Rect>> _cells = new();
    static int Cell(float value) => Mathf.FloorToInt(value * .25f);

    public void Reserve(Vector3 point, float x, float z)
    {
        var rect = Rect.MinMaxRect(point.x-x,point.z-z,point.x+x,point.z+z);
        for (int i=Cell(rect.xMin); i<=Cell(rect.xMax); i++)
        for (int j=Cell(rect.yMin); j<=Cell(rect.yMax); j++)
        {
            var key = new Vector2Int(i,j);
            if (!_cells.TryGetValue(key,out var items)) _cells[key] = items = new();
            items.Add(rect);
        }
    }

    // Static placements must leave a path across the sidewalk. Moving people
    // can cross that path, but still avoid the solids and stationary groups.
    readonly List<Rect> _access = new();
    public bool ClearAt(Vector3 point, float radius, bool moving = false)
    {
        if (!moving)
            foreach (var r in _access)
                if (point.x+radius > r.xMin && point.x-radius < r.xMax &&
                    point.z+radius > r.yMin && point.z-radius < r.yMax) return false;
        for (int i=Cell(point.x-radius); i<=Cell(point.x+radius); i++)
        for (int j=Cell(point.z-radius); j<=Cell(point.z+radius); j++)
        {
            if (!_cells.TryGetValue(new Vector2Int(i,j),out var items)) continue;
            foreach (var r in items)
                if (point.x+radius > r.xMin && point.x-radius < r.xMax &&
                    point.z+radius > r.yMin && point.z-radius < r.yMax) return false;
        }
        return true;
    }

    void Access(Vector3 start, Vector3 direction, float length)
    {
        var end = start + direction * length;
        _access.Add(Rect.MinMaxRect(Mathf.Min(start.x,end.x)-.58f, Mathf.Min(start.z,end.z)-.58f,
            Mathf.Max(start.x,end.x)+.58f, Mathf.Max(start.z,end.z)+.58f));
    }

    public void IndexSolids(Transform group)
    {
        Physics.SyncTransforms();
        foreach (var col in group.GetComponentsInChildren<Collider>())
        {
            if (col.isTrigger || !col.enabled) continue;
            var b = col.bounds;
            if (b.max.y <= root.position.y + sidewalkHeight + .08f || b.min.y > root.position.y + 1.9f) continue;
            Reserve(root.InverseTransformPoint(b.center), b.extents.x, b.extents.z);
        }
    }

    /// <summary>Taxi drop-off on the ring road, and the direction into the city.</summary>
    public Vector3 spawnCenter, inward;

    /// <summary>The generator's static-batching list (may be null); dressing appends what it creates.</summary>
    public List<GameObject> staticObjects;

    /// <summary>Raised after dressing, for anything else that wants to decorate the city.</summary>
    public static event Action<CityLayout> Built;

    /// <summary>Called by CityGenerator at the end of Generate (before static batching).</summary>
    public static void RaiseBuilt(CityLayout layout)
    {
        if (layout == null || layout.root == null) return;
        layout.IndexSolids(layout.root);
        foreach (var f in layout.frontages)
        {
            if (!f.hasDoor || !(f.isBar || f.isHome || f.isMeeting)) continue;
            var side = Vector3.Cross(Vector3.up,f.normal);
            var door = f.front + side*f.doorOffset;
            layout.Access(door,f.normal,layout.sidewalkWidth);
        }
        foreach (var b in layout.blocks)
        {
            if (b.hasAlley)
            {
                float span = b.HalfAlong(b.alleyDir) + layout.sidewalkWidth;
                layout.Access(b.center-b.alleyDir*span,b.alleyDir,2*span);
            }
            if (b.kind == BlockKind.Park)
                foreach (var n in new[]{Vector3.forward,Vector3.right,Vector3.back,Vector3.left})
                    layout.Access(b.center+n*b.HalfAlong(n),n,layout.sidewalkWidth);
        }
        CityDressing.Dress(layout);
        Built?.Invoke(layout);
    }
}
