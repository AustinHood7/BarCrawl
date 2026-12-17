using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Read-only description of a freshly generated city, handed from <see cref="CityGenerator"/> to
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
        CityDressing.Dress(layout);
        Built?.Invoke(layout);
    }
}
