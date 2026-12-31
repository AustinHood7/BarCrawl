using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds a crawlable city from a seed and a <see cref="CityTheme"/>: a grid of blocks inside a ring
/// road, closed in by boundary buildings. Blocks are rows of buildings (some split by a back alley)
/// or a park. Bars are spread across the street frontages, home sits on the far side from the taxi
/// drop-off where the crew starts.
///
/// Networking: nothing here is networked. The host picks (seed, theme) and NightManager syncs them;
/// every machine generates the same city locally (System.Random with a fixed call order). Only the
/// results (bar visits, who's home) go over the network, by bar index.
/// </summary>
public partial class CityGenerator : MonoBehaviour
{
    public static CityGenerator Instance { get; private set; }

    [Tooltip("Themes to pick from (NightManager syncs an index). Empty = every CityTheme in Resources/Cities, else the built-in presets.")]
    [SerializeField] private CityTheme[] themes;
    [Tooltip("Where the city's south-west street corner goes (kept clear of the hand-built street).")]
    [SerializeField] private Vector3 origin = new Vector3(40f, 0f, -80f);
    [Tooltip("Grid used when the theme doesn't set one (CityTheme.grid).")]
    [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("blocksX")] private int defaultBlocksX = 4;
    [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("blocksZ")] private int defaultBlocksZ = 4;
    int blocksX = 4, blocksZ = 4;   // tonight's grid, set in Generate from the theme
    [SerializeField] private float blockSize = 26f, sidewalkWidth = 3f, roadWidth = 8f, sidewalkHeight = 0.1f;
    [SerializeField] private float alleyWidth = 4f, boundaryDepth = 10f;
    [Tooltip("Scene objects hidden while a generated city exists (the hand-built test street).")]
    [SerializeField] private string[] hideObjectNames = { "Environment", "HomeZone" };
    [Tooltip("Use the Blender-made props in Resources/CityProps (lamps, cars, bins, hydrants, benches, trees). Missing models fall back to primitives. Purely visual: the layout and RNG order are the same either way.")]
    [SerializeField] private bool useModelProps = true;
    [SerializeField] private string propsFolder = "CityProps";

    public CityTheme Theme { get; private set; }
    public int Seed { get; private set; }
    /// <summary>The current city's root, or null.</summary>
    public Transform CityRoot => _root;
    public IReadOnlyList<Transform> SpawnPoints => _spawns;
    public IReadOnlyList<BarVenue> Bars => _bars;
    public Transform Home { get; private set; }
    /// <summary>Where you stand to order from the meeting bar's bartender (null without a city).</summary>
    public Transform MeetingOrderPoint { get; private set; }
    /// <summary>On the sidewalk outside the meeting bar's door.</summary>
    public DiveDrinkShelf DrinkShelf { get; private set; }
    public Transform MeetingDoor { get; private set; }
    /// <summary>Where background patrons stand in the meeting bar (forward = the way they face). Same group index = chatting together.</summary>
    public IReadOnlyList<(Transform spot, int group)> PatronSpots => _patronSpots;
    readonly List<(Transform spot, int group)> _patronSpots = new();
    public string MeetingBarName { get; private set; } = "";
    public bool HasCity => _root != null;
    public string LastReport { get; private set; } = "";
    public int ThemeCount => Themes.Length;
    public CityTheme GetTheme(int index) => Themes[((index % Themes.Length) + Themes.Length) % Themes.Length];
    /// <summary>City extents in world space (ring road + boundary sidewalk), for cameras and previews.</summary>
    public Bounds WorldBounds { get; private set; }

    // ─────────────────────────── state ───────────────────────────

    class Lot
    {
        public Transform row;      // local frame: +x along the row, front face at z = 0 facing +z
        public float x0, w, h, depth;
        public bool boundary;
        public bool usable;        // front opens onto the streets (corner boundary lots face a wall)
        public Vector3 front;      // world position of the front-face centre at ground level
        public Vector3 normal;     // world, toward the street
        public int floors, frontFloors; // frontFloors < floors when the top steps back
        public WinStyle style;
        public Material wall, trim;
        public Transform interior;     // a crawl bar's furniture: same place as the row, culled on its own
        public GameObject lowerWall;   // the ground-to-frontTop block (the meeting bar hollows it out)
        public float frontTop;
        public float doorX = float.NaN; // row-local x of the door, if any
        public bool protrudes;          // bay / balcony windows on the front (no fire escape)
    }

    /// <summary>A window module from the building kit and how it's spaced along a facade.</summary>
    class WinStyle
    {
        public string kit; public float pitch, margin; public bool modern, protrude;
        public WinStyle(string kit, float pitch, float margin, bool modern = false, bool protrude = false)
        { this.kit = kit; this.pitch = pitch; this.margin = margin; this.modern = modern; this.protrude = protrude; }
    }

    /// <summary>
    /// Which window style each floor of a building uses: a main style, optionally a different top floor and
    /// one feature floor (balconies or bays), so neighbouring buildings with the same style still differ.
    /// </summary>
    class WinPlan
    {
        public WinStyle main, top, band; public int bandFloor = -1, floors;
        public WinStyle For(int f, Face face)
        {
            var s = f == floors - 1 && top != null ? top : f == bandFloor && band != null ? band : main;
            // protruding modules only on the front and back (row ends would poke into the street corner)
            return s.protrude && face is Face.Start or Face.End ? Styles["Classic"] : s;
        }
        public bool Protrudes => main.protrude || band != null && band.protrude;
        public static WinPlan Only(WinStyle s) => new WinPlan { main = s };
    }

    static readonly Dictionary<string, WinStyle> Styles = new()
    {
        ["Classic"] = new WinStyle("Win_Classic", 2.4f, 1.2f),
        ["Twin"]    = new WinStyle("Win_Twin", 3.0f, 1.4f),
        ["Modern"]  = new WinStyle("Win_Modern", 2.6f, 0.6f, true),
        ["Arch"]    = new WinStyle("Win_Arch", 2.4f, 1.2f),
        ["Sash"]    = new WinStyle("Win_Sash", 2.0f, 1.0f),
        ["Shutter"] = new WinStyle("Win_Shutter", 2.7f, 1.5f),
        ["Balcony"] = new WinStyle("Win_Balcony", 2.8f, 1.4f, false, true),
        ["Bay"]     = new WinStyle("Win_Bay", 3.0f, 1.5f, false, true),
        ["Ribbon"]  = new WinStyle("Win_Ribbon", 2.6f, 0.1f, true),
    };
    static readonly string[] AccentStyles = { "Arch", "Sash", "Classic", "Shutter", "Twin" };

    const float FloorH = 3.2f;
    // Wall textures (Resources/CityProps/Textures) and the size one tile covers, in metres.
    static readonly string[] WallTex = { "Tex_Brick", "Tex_Concrete", "Tex_Plaster" };
    static readonly float[] WallTile = { 2f, 3.2f, 4f };

    CityTheme[] _themes;
    Transform _root;
    System.Random _rng;
    readonly List<Transform> _spawns = new();
    readonly List<BarVenue> _bars = new();
    readonly List<Lot> _lots = new();
    readonly List<GameObject> _static = new();
    readonly List<Vector3> _occupied = new();   // sidewalk spots already used (lamps, doors)
    Lot _meetingLot;
    // For CityLayout (street dressing): blocks and extra props to keep clear of. Export only: the
    // generator never reads these, so they can't change its RNG order.
    readonly List<CityLayout.Block> _layoutBlocks = new();
    readonly List<(Transform space, Vector3 at, bool pool)> _tables = new();
    readonly List<Vector3> _layoutOccupied = new();      // world space
    void Occupy(Transform space, Vector3 local) => _layoutOccupied.Add(space.TransformPoint(local));
    readonly Dictionary<string, Material> _mats = new();
    readonly List<GameObject> _hidden = new();
    readonly Dictionary<string, CityPropLibrary.Prop> _propModels = new();
    readonly Dictionary<string, KitPart> _kit = new();
    readonly Dictionary<Transform, Dictionary<Material, List<CombineInstance>>> _batches = new();
    readonly List<Mesh> _meshes = new();          // generated at runtime; destroyed in Clear
    readonly Dictionary<string, Texture2D> _textures = new();
    Material _textGlow;
    int _count;
    float _maxX, _maxZ, _edge;

    // Street centre lines (root-local): x = _xs[i], z = _zs[j]. Spacing varies per column / row.
    float[] _xs = { 0f }, _zs = { 0f };
    Vector2 _bs;                         // the block being built: lot-area size (x, z)
    CityLayout.BlockKind[,] _kinds;
    Vector3 _core;                       // centre of the skyline cluster
    float StreetGap => 2f * sidewalkWidth + roadWidth;
    Vector3 BlockCenter(int bx, int bz) => new Vector3((_xs[bx] + _xs[bx + 1]) * 0.5f, 0f, (_zs[bz] + _zs[bz + 1]) * 0.5f);
    Vector2 BlockSize(int bx, int bz) => new Vector2(_xs[bx + 1] - _xs[bx] - StreetGap, _zs[bz + 1] - _zs[bz] - StreetGap);
    /// <summary>Block centre to lot edge in axis direction n (current block).</summary>
    float HalfAlong(Vector3 n) => Mathf.Abs(n.x) > 0.5f ? _bs.x * 0.5f : _bs.y * 0.5f;
    /// <summary>Half the length of the current block's lot edge on the side facing n.</summary>
    float HalfAcross(Vector3 n) => Mathf.Abs(n.x) > 0.5f ? _bs.y * 0.5f : _bs.x * 0.5f;
    float HalfRoad => roadWidth * 0.5f;

    CityTheme[] Themes
    {
        get
        {
            if (_themes != null && _themes.Length > 0) return _themes;
            if (themes != null && themes.Length > 0) { _themes = themes; return _themes; }
            var loaded = Resources.LoadAll<CityTheme>("Cities");
            if (loaded != null && loaded.Length > 0)
            {
                System.Array.Sort(loaded, (a, b) => string.CompareOrdinal(a.name, b.name)); // same order on every machine
                _themes = loaded;
            }
            else _themes = CityTheme.BuiltInPresets();
            return _themes;
        }
    }

    void OnEnable() => Instance = this;
    void OnDisable() { if (Instance == this) Instance = null; }
    void OnDestroy() => Clear();

    // ─────────────────────────── API ───────────────────────────

    /// <summary>Destroys any previous city and builds a new one. Deterministic for (seed, theme, barCount).</summary>
    public void Generate(int seed, int themeIndex, int barCount)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        Clear();
        Seed = seed;
        Theme = GetTheme(themeIndex);
        _rng = new System.Random(seed);
        _count = 0;
        blocksX = Theme.grid.x > 0 ? Mathf.Clamp(Theme.grid.x, 2, 7) : defaultBlocksX;
        blocksZ = Theme.grid.y > 0 ? Mathf.Clamp(Theme.grid.y, 2, 7) : defaultBlocksZ;

        _root = new GameObject($"City ({Theme.displayName}, seed {seed})").transform;
        // An interrupted editor preview must never serialize another city's buildings.
        if (!Application.isPlaying)
        {
            _root.gameObject.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
            if ((gameObject.hideFlags & HideFlags.DontSaveInEditor) != 0)
                _root.SetParent(transform, false);
        }
        _root.position = origin;

        HideSceneStreet(true);

        // Irregular grid: each column / row gets its own block size. The landmark's row and column are
        // widened so the supertower has room.
        int lmX = -1, lmZ = -1;
        if (Theme.decoTower && blocksX >= 3 && blocksZ >= 3) { lmX = 1 + _rng.Next(blocksX - 2); lmZ = 1 + _rng.Next(blocksZ - 2); }
        _xs = StreetLines(blocksX, Theme.blockWidth, lmX);
        _zs = StreetLines(blocksZ, Theme.blockDepth, lmZ);
        float maxX = _xs[blocksX], maxZ = _zs[blocksZ];
        _core = lmX >= 0 ? BlockCenter(lmX, lmZ) : new Vector3(Range(0.25f, 0.75f) * maxX, 0f, Range(0.25f, 0.75f) * maxZ);
        float edge = HalfRoad + sidewalkWidth; // ring road + boundary sidewalk beyond the outer street lines
        _maxX = maxX; _maxZ = maxZ; _edge = edge;

        // ── ground: one road slab, sidewalk slabs on top ──
        var ground = Group("Ground");
        Vector2 roadSize = new Vector2(maxX + 2f * (edge + 1f), maxZ + 2f * (edge + 1f));
        BoxMinMax("Road", ground, -edge - 1f, maxX + edge + 1f, -0.3f, 0f, -edge - 1f, maxZ + edge + 1f,
                  CityLook.WetRoad(Theme.roadColor, Theme, roadSize));   // damp asphalt + puddles
        Material walk = Mat(Theme.sidewalkColor, 0.35f);
        BoxMinMax("BoundaryWalk_S", ground, -edge, maxX + edge, 0f, sidewalkHeight, -edge - 4f, -HalfRoad, walk);
        BoxMinMax("BoundaryWalk_N", ground, -edge, maxX + edge, 0f, sidewalkHeight, maxZ + HalfRoad, maxZ + edge + 4f, walk);
        BoxMinMax("BoundaryWalk_W", ground, -edge - 4f, -HalfRoad, 0f, sidewalkHeight, -HalfRoad, maxZ + HalfRoad, walk);
        BoxMinMax("BoundaryWalk_E", ground, maxX + HalfRoad, maxX + edge + 4f, 0f, sidewalkHeight, -HalfRoad, maxZ + HalfRoad, walk);

        // ── taxi drop-off: on the ring road, looking down an inner street ──
        int spawnSide = _rng.Next(4);
        Vector3 spawnCenter = RingPoint(spawnSide, _rng.Next(1, SideBlocks(spawnSide)), maxX, maxZ, out Vector3 inward);

        // ── blocks ──
        var blocks = Group("Blocks");
        DecideBlockKinds(lmX, lmZ);
        PlanAreas(spawnSide, spawnCenter, maxX, maxZ);
        LaneMarkings(ground, maxX, maxZ);
        bool firstPark = true;
        for (int bx = 0; bx < blocksX; bx++)
        for (int bz = 0; bz < blocksZ; bz++)
        {
            Vector3 c = BlockCenter(bx, bz);
            _bs = BlockSize(bx, bz);
            var block = Group($"Block_{bx}_{bz}", blocks);
            BoxMinMax("Sidewalk", block, c.x - _bs.x * 0.5f - sidewalkWidth, c.x + _bs.x * 0.5f + sidewalkWidth, 0f, sidewalkHeight,
                      c.z - _bs.y * 0.5f - sidewalkWidth, c.z + _bs.y * 0.5f + sidewalkWidth, walk);
            var kind = _kinds[bx, bz];
            var lb = new CityLayout.Block { center = c, kind = kind, size = _bs };
            switch (kind)
            {
                case CityLayout.BlockKind.Park: BuildPark(block, c, firstPark && Theme.parkArch); firstPark = false; break;
                case CityLayout.BlockKind.Landmark: BuildDecoTower(block, c); break;
                case CityLayout.BlockKind.Plaza: BuildPlaza(block, c); break;
                default:
                    var (hasAlley, alleyDir) = BuildBuildingBlock(block, c);
                    lb.hasAlley = hasAlley; lb.alleyDir = alleyDir;
                    break;
            }
            _layoutBlocks.Add(lb);
            BlockLamps(block, c, bx + bz);
        }
        if (Theme.elevatedTrain) BuildElevatedLine(maxZ, edge);

        // ── boundary buildings facing in ──
        var boundary = Group("Boundary");
        for (int side = 0; side < 4; side++) if (side != _waterSide) BuildBoundary(boundary, side, maxX, maxZ, edge);

        // ── meeting bar: the building right by the taxi drop-off ──
        _meetingLot = PickMeeting(spawnCenter);

        // ── home: on the far side from the drop-off ──
        Lot home = PickHome(spawnSide, spawnCenter);

        // ── bars spread over the frontages ──
        var barLots = PickBars(barCount, home, spawnCenter);

        // ── ground floors ──
        var names = Shuffled(Theme.barNames);
        foreach (var lot in _lots)
        {
            int barIndex = barLots.IndexOf(lot);
            if (barIndex >= 0) BarFront(lot, barIndex, names[barIndex % names.Length]);
            else if (lot == _meetingLot) MeetingBar(lot);
            else if (lot == home) HomeFront(lot);
            else if (_rng.NextDouble() < Theme.storefrontChance) Storefront(lot);
            else PlainGroundFloor(lot);
        }
        _bars.Sort((a, b) => a.Index.CompareTo(b.Index));

        // ── billboard square (big ad screens around one intersection) ──
        var screens = Theme.billboardSquare ? BillboardSquare(spawnCenter) : new HashSet<Lot>();

        // ── fire escapes (not over bars or home: their signs live there) ──
        foreach (var lot in _lots)
            if (_rng.NextDouble() < Theme.fireEscapeChance && !screens.Contains(lot) && lot != home && lot != _meetingLot && !barLots.Contains(lot) && !lot.style.modern && !lot.protrudes && lot.frontFloors >= 4 && lot.w >= 5f)
                FireEscape(lot);

        BuildSupports();
        // Lamps are laid out before doors are chosen. Move only the conflicting
        // poles, keeping the original occupancy for seeded street prop draws.
        foreach (var lamp in _lamps)
        {
            Vector3 side = Vector3.Cross(Vector3.up,lamp.normal);
            for (int k=0; k<=6; k++)
            {
                var p = lamp.at + side * ((k+1)/2 * (k%2==0 ? -.75f : .75f));
                if (!ApproachClear(p) || _occupied.Exists(o => o != _root.TransformPoint(lamp.at)
                    && (o-_root.TransformPoint(p)).sqrMagnitude < 1.1f)) continue;
                StreetLamp(lamp.parent,p,lamp.normal);
                _layoutOccupied.Add(_root.TransformPoint(p));
                break;
            }
        }
        BuildAreas();

        // ── street props ──
        var props = Group("StreetProps");
        Taxi(props, spawnCenter, inward);
        for (int bx = 0; bx < blocksX; bx++)
        for (int bz = 0; bz < blocksZ; bz++)
        {
            _bs = BlockSize(bx, bz);
            BlockSideProps(props, BlockCenter(bx, bz), spawnCenter);
        }

        // ── spawn points ──
        var spawnGroup = Group("SpawnPoints");
        Vector3 across = Vector3.Cross(Vector3.up, inward);
        for (int i = 0; i < 4; i++)
        {
            var t = new GameObject($"Spawn_{i}").transform;
            t.SetParent(spawnGroup, false);
            if (MeetingDoor)
            {
                // MeetingDoor is 1.2 m outside the facade. Stay on the 3 m sidewalk,
                // behind the regulars, with slot zero directly opposite the opening.
                float lateral = i switch { 1 => -1f, 2 => 1f, 3 => 2f, _ => 0f };
                t.position = MeetingDoor.TransformPoint(lateral, .05f, 1.25f);
            }
            else
                t.localPosition = spawnCenter - inward * 1.5f + across * (i - 1.5f) * 1.5f + Vector3.up * 1.05f;
            // Face the meeting bar: the taxi drops you right at its door.
            Vector3 face = inward;
            if (MeetingDoor != null) { face = _root.InverseTransformPoint(MeetingDoor.position) - t.localPosition; face.y = 0f; }
            if (face.sqrMagnitude < 0.01f) face = inward;
            t.localRotation = Quaternion.LookRotation(face); // spawnGroup sits at the root's frame
            _spawns.Add(t);
            _layoutOccupied.Add(t.position - Vector3.up * 1.05f);
        }

        WorldBounds = new Bounds(origin + new Vector3(maxX * 0.5f, 5f, maxZ * 0.5f), new Vector3(maxX + 2f * edge + 16f, 10f, maxZ + 2f * edge + 16f));
        if (Application.isPlaying)
        {
            ApplyAtmosphere();
            CityLook.AddGrade(_root, Theme);   // bloom + colour grade for this neighbourhood
        }
        // Everything so far stands on the straight plan. Dress it, then bend it.
        PlanWarp(home, barLots);
        RaiseLayout(spawnCenter, inward, home, barLots);
        BendCity();
        PlaceRoomLamps();
        FlushBatches();
        if (Application.isPlaying)
        {
            if (_static.Count > 0)
            {
                StaticBatchingUtility.Combine(_static.ToArray(), _root.gameObject);
                // The merged "Combined Mesh" objects aren't destroyed with the GameObjects: without this every
                // city (reroll, next night) leaked ~0.5 GB until D3D12 ran out of memory and the editor crashed.
                foreach (var mf in _root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var m = mf.sharedMesh;
                    if (m != null && m.name.StartsWith("Combined Mesh") && !_meshes.Contains(m)) _meshes.Add(m);
                }
                FreeBatchedSources();
            }
            CityLightCuller.RegisterAll(_root);   // only the nearest lamps stay on
        }

        timer.Stop();
        LastReport = $"City '{Theme.displayName}' seed {seed}: {_lots.Count} buildings, {_bars.Count} bars, {_count} objects, {timer.ElapsedMilliseconds} ms";
        Debug.Log("CityGenerator: " + LastReport);
    }

    /// <summary>
    /// Batching copied every merged wall and window mesh into the combined ones. Drop the originals, and the
    /// processor-side copy of the combined ones: together about half of a city's mesh memory.
    /// </summary>
    void FreeBatchedSources()
    {
        var used = new HashSet<Mesh>();
        foreach (var mf in _root.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null) used.Add(mf.sharedMesh);
        foreach (var mc in _root.GetComponentsInChildren<MeshCollider>(true)) if (mc.sharedMesh != null) used.Add(mc.sharedMesh);
        for (int i = _meshes.Count - 1; i >= 0; i--)
        {
            var m = _meshes[i];
            if (m == null) { _meshes.RemoveAt(i); continue; }
            if (used.Contains(m)) { if (m.name.StartsWith("Combined Mesh") && m.isReadable) m.UploadMeshData(true); continue; }
            Destroy(m);
            _meshes.RemoveAt(i);
        }
        _subCache.Clear();
    }

    /// <summary>Removes the generated city and shows the hand-built street again.</summary>
    public void Clear()
    {
        if (Application.isPlaying) CityNavMesh.CityGoing();
        if (_root != null)
        {
            // Destroy is deferred. Remove old colliders before the next layout and spawn checks.
            _root.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(_root.gameObject);
            else DestroyImmediate(_root.gameObject);
        }
        _root = null;
        Home = null;
        MeetingOrderPoint = MeetingDoor = null;
        DrinkShelf = null;
        MeetingBarName = "";
        PintMaterial = null;
        _meetingLot = null;
        _glass.Clear(); _tables.Clear();
        _roomLamps.Clear(); _roomCount = 0;
        _subCache.Clear();
        _layoutBlocks.Clear();
        _layoutOccupied.Clear();
        _spawns.Clear();
        _bars.Clear();
        _patronSpots.Clear();
        _lots.Clear();
        _static.Clear();
        _kit.Clear();
        _propModels.Clear();
        _ownCollision.Clear();
        _occupied.Clear();
        _lamps.Clear();
        _gaps.Clear(); _closed.Clear(); _closedKinds.Clear(); _open.Clear(); _areas.Clear(); _backLots.Clear(); _rows.Clear(); _towers.Clear();
        _waterSide = -1; _nooks = 0; _areaGroup = null; Warp = null;
        _supports.Clear();
        _batches.Clear();
        foreach (var m in _meshes) if (m != null) { if (Application.isPlaying) Destroy(m); else DestroyImmediate(m); }
        _meshes.Clear();
        foreach (var m in _mats.Values) if (m != null) { if (Application.isPlaying) Destroy(m); else DestroyImmediate(m); }
        _mats.Clear();
        _worn.Clear();
        if (_textGlow != null) { if (Application.isPlaying) Destroy(_textGlow); else DestroyImmediate(_textGlow); }
        _textGlow = null;
        HideSceneStreet(false);
    }

    void HideSceneStreet(bool hide)
    {
        if (hide)
        {
            if (_hidden.Count == 0 && hideObjectNames != null)
                foreach (var n in hideObjectNames)
                {
                    var go = GameObject.Find(n);
                    if (go != null && go.transform.parent == null) _hidden.Add(go);
                }
            // Older preview failures could leave a complete city in the scene. Only hide
            // matching legacy roots during play, never edit or delete the saved scene.
            if (Application.isPlaying)
                foreach (var old in _root.gameObject.scene.GetRootGameObjects())
                    if (old.activeSelf && old.transform != _root &&
                        old.name.StartsWith("City (", System.StringComparison.Ordinal) &&
                        old.transform.Find("Blocks") && old.transform.Find("Boundary") &&
                        old.transform.Find("SpawnPoints/Spawn_0"))
                        _hidden.Add(old);
            foreach (var go in _hidden) if (go != null) go.SetActive(false);
        }
        else
        {
            foreach (var go in _hidden) if (go != null) go.SetActive(true);
            _hidden.Clear();
        }
    }

    void ApplyAtmosphere() => CityLook.ApplyAtmosphere(Theme);   // trilight ambient, fog, night sky

    // ─────────────────────────── layout ───────────────────────────

    int SideBlocks(int side) => side % 2 == 0 ? blocksZ : blocksX; // 0 W, 1 S, 2 E, 3 N

    /// <summary>A point on the ring road at inner street k of a side, and the direction into the city.</summary>
    Vector3 RingPoint(int side, int k, float maxX, float maxZ, out Vector3 inward)
    {
        switch (side)
        {
            case 0: inward = Vector3.right; return new Vector3(0f, 0f, _zs[k]);
            case 1: inward = Vector3.forward; return new Vector3(_xs[k], 0f, 0f);
            case 2: inward = Vector3.left; return new Vector3(maxX, 0f, _zs[k]);
            default: inward = Vector3.back; return new Vector3(_xs[k], 0f, maxZ);
        }
    }

    (bool alley, Vector3 alleyDir) BuildBuildingBlock(Transform block, Vector3 c)
    {
        // Rows run along the block's long side (fronts face the long streets), like Manhattan's blocks.
        bool coin = _rng.NextDouble() < 0.5;
        bool alongX = _bs.x > _bs.y + 4f || (_bs.y <= _bs.x + 4f && coin);
        bool alley = _rng.NextDouble() < Theme.alleyChance;
        float len = alongX ? _bs.x : _bs.y, across = alongX ? _bs.y : _bs.x;
        float depth = alley ? (across - alleyWidth) * 0.5f : across * 0.5f;
        Vector3 n1 = alongX ? Vector3.forward : Vector3.right;
        foreach (var n in new[] { n1, -n1 })
            BuildRow(block, c + n * (across * 0.5f), n, len, depth, endWindows: true, backWindows: alley, boundary: false, GapsIn(-1, len, alley));
        Vector3 along = alongX ? Vector3.right : Vector3.forward;
        if (alley) BuildAlley(block, c, along, len);
        return (alley, along);
    }

    void BuildBoundary(Transform parent, int side, float maxX, float maxZ, float edge)
    {
        RowFrame(side, maxX, maxZ, edge, out var start, out var right, out var normal, out float len);
        BuildRow(parent, start + right * (len * 0.5f), normal, len, boundaryDepth, false, false, true, GapsIn(side, len, false));
    }

    /// <summary>A row of buildings whose fronts lie on a line through <paramref name="facadeCenter"/>, facing <paramref name="normal"/>.</summary>
    void BuildRow(Transform parent, Vector3 facadeCenter, Vector3 normal, float length, float depth, bool endWindows, bool backWindows, bool boundary, List<Gap> gaps = null)
    {
        var row = new GameObject(boundary ? "BoundaryRow" : "Row").transform;
        row.SetParent(parent, false);
        Quaternion rot = Quaternion.LookRotation(normal);
        row.localRotation = rot;
        row.localPosition = facadeCenter - rot * Vector3.right * (length * 0.5f) + Vector3.up * sidewalkHeight;

        Vector2 lw = Theme.lotWidth;
        float x = 0f;
        int gap = 0;
        bool openLeft = false;   // the last building stood beside an open lot: windows on that wall too
        while (length - x > 0.05f)
        {
            if (gaps != null && gap < gaps.Count && x >= gaps[gap].x - 0.05f)
            {
                _open.Add((row, gaps[gap], depth));
                x = gaps[gap++].x + gaps[gap - 1].w;
                openLeft = true;
                continue;
            }
            bool beforeGap = gaps != null && gap < gaps.Count;
            float rem = (beforeGap ? gaps[gap].x : length) - x, w;
            bool wide = _rng.NextDouble() < Theme.wideLotChance;
            float minW = wide ? lw.y : lw.x, maxW = wide ? lw.y * 2f : lw.y;
            if (rem <= maxW) w = rem;
            else
            {
                w = Range(minW, maxW);
                if (rem - w < lw.x) w = Mathf.Max(lw.x * 0.75f, rem - lw.x);
            }
            Vector2 hr = Theme.buildingHeight + (boundary ? Theme.boundaryExtraHeight : Vector2.zero);
            Vector3 lotLocal = row.localPosition + row.localRotation * new Vector3(x + w * 0.5f, 0f, 0f);
            int floors = Mathf.Max(2, Mathf.RoundToInt((LotHeight(hr, lotLocal, boundary) - 0.8f) / FloorH));
            float h = floors * FloorH + 0.8f;
            Color facadeColor = Theme.facadeColors[_rng.Next(Theme.facadeColors.Length)];
            int wallKind = PickWallKind();
            WinStyle style = PickStyle();
            var plan = new WinPlan { main = style, floors = floors };
            // Tall buildings may step back for their top floors (wedding-cake towers).
            int frontFloors = floors;
            if (floors >= 8 && _rng.NextDouble() < Theme.setbackChance) frontFloors = Mathf.Max(3, floors - 2 - _rng.Next(Mathf.Max(1, floors / 3)));
            bool setback = frontFloors < floors;
            const float inset = 2.2f;
            if (!style.modern)
            {
                if (_rng.NextDouble() < 0.45)
                {
                    var accent = Styles[AccentStyles[_rng.Next(AccentStyles.Length)]];
                    if (accent != style) plan.top = accent;
                }
                if (frontFloors >= 4 && _rng.NextDouble() < 0.35)
                {
                    plan.band = Styles[_rng.NextDouble() < 0.6 ? "Balcony" : "Bay"];
                    plan.bandFloor = 2 + _rng.Next(Mathf.Max(1, frontFloors - 3));
                }
            }

            Material facade = Mat(facadeColor, 0.25f, null, WallTex[wallKind], WallTile[wallKind]);
            Material trim = Mat(Color.Lerp(Theme.trimColor, new Color(0.52f, 0.5f, 0.46f), style.modern ? 0.1f : 0.45f), 0.3f);
            float frontTop = setback ? frontFloors * FloorH + 0.6f : h;

            var lowerWall = WallBlock(row, x, x + w, 0f, frontTop, -depth, 0f, facade);
            if (setback) WallBlock(row, x, x + w, frontTop - 0.01f, h, -depth, -inset, facade);
            RoofEdge(row, x, w, frontTop, 0f, style, trim);
            if (setback) RoofEdge(row, x, w, h, -inset, style, trim);
            if (backWindows) RoofEdge(row, x, w, h, -depth, style, trim, Face.Back);
            if (!style.modern) KitAt(row, "Ledge", new Vector3(x + w * 0.5f, 3.0f, 0f), Face.Front, new Vector3(w, 1f, 1f), _ => trim);

            float lit = Theme.windowLitChance;
            WindowGrid(row, Face.Front, x, x + w, 0f, 1, frontFloors, lit, plan, trim);
            if (setback) WindowGrid(row, Face.Front, x, x + w, -inset, frontFloors, floors, lit, plan, trim);
            if (backWindows) WindowGrid(row, Face.Back, x, x + w, -depth, 0, floors, lit * 0.6f, plan, trim);
            if (endWindows && x < 0.01f || openLeft) EndWindows(row, Face.Start, x, depth, frontFloors, floors, setback ? inset : 0f, lit, plan, trim);
            if ((endWindows || beforeGap) && rem <= w + 0.01f) EndWindows(row, Face.End, x + w, depth, frontFloors, floors, setback ? inset : 0f, lit, plan, trim);
            if (floors >= 11 && _rng.NextDouble() < Theme.crownChance) Crown(row, x + w * 0.5f, (setback ? -inset : 0f) - (depth - (setback ? inset : 0f)) * 0.5f, w, depth - (setback ? inset : 0f), h, facadeColor, trim);
            else if (!Lopsided(row, x, w, h, depth, setback ? inset : 0f, floors, style, plan, facade, trim))
                Rooftop(row, x, w, h, -depth, setback ? -inset : 0f, floors, facade, trim);
            openLeft = false;

            Vector3 rootLocalFront = row.localPosition + row.localRotation * new Vector3(x + w * 0.5f, 0f, 0f);
            bool usable = rootLocalFront.x > -_edge - 0.5f && rootLocalFront.x < _maxX + _edge + 0.5f
                       && rootLocalFront.z > -_edge - 0.5f && rootLocalFront.z < _maxZ + _edge + 0.5f;
            _lots.Add(new Lot
            {
                row = row, x0 = x, w = w, h = h, depth = depth, boundary = boundary, usable = usable,
                floors = floors, frontFloors = frontFloors, style = style, wall = facade, trim = trim,
                lowerWall = lowerWall, frontTop = frontTop, protrudes = plan.Protrudes,
                front = row.TransformPoint(new Vector3(x + w * 0.5f, -sidewalkHeight, 0f)),
                normal = row.rotation * Vector3.forward,
            });
            x += w;
        }
    }

    enum Face { Front, Back, Start, End }

    /// <summary>
    /// Windows for floors [f0, f1) on one face of a row. Front/Back span x a..b at plane z; Start/End span
    /// z a..b at plane x. Each floor uses the plan's style for it (kit module merged into one mesh per row
    /// and material, or a plain box if the kit is missing). One RNG draw per window either way.
    /// Glass goes to the interior-mapping shader with a per-window seed and mode in its vertex colour.
    /// </summary>
    void WindowGrid(Transform row, Face face, float a, float b, float plane, int f0, int f1, float litChance, WinPlan plan, Material trim)
    {
        float span = b - a;
        Material metal = Mat(new Color(0.05f, 0.05f, 0.055f), 0.6f), panel = Mat(new Color(0.035f, 0.035f, 0.04f), 0.5f);
        Material shutter = Mat(Color.Lerp(Theme.trimColor, new Color(0.14f, 0.26f, 0.2f), 0.7f), 0.3f);
        Material interior = InteriorMat();
        for (int f = f0; f < f1; f++)
        {
            var style = plan.For(f, face);
            int cols = Mathf.FloorToInt((span - style.margin) / style.pitch);
            if (cols < 1) continue;
            // Old houses are never quite regular: the stairwell's windows sit between floors, some were bricked up.
            float odd = style.modern ? 1f : Hash01(row.position + new Vector3(a * 3f, 71f, plane));
            int stair = face == Face.Front && cols >= 3 && odd < .5f ? (int)(odd * 2f * cols) % cols : -1;
            // Bevels only near the street: a city has thousands of windows.
            var kit = (f >= 3 || face == Face.Back ? Kit(style.kit + "_Lite") : null) ?? Kit(style.kit);
            for (int i = 0; i < cols; i++)
            {
                float t = a + (i + 0.5f) * span / cols, y = f * FloorH;
                int mode = WindowMode(litChance);
                if (i == stair && f0 > 0) { if (f == f1 - 1 || style.protrude) continue; y += FloorH * .5f; }
                else if (!style.modern && f > 0 && Hash01(row.TransformPoint(new Vector3(t, y, plane + 7f))) < .06f) continue;
                Vector3 pos = face is Face.Front or Face.Back ? new Vector3(t, y, plane) : new Vector3(plane, y, t);
                if (kit != null)
                {
                    Material glass = interior != null ? interior : WindowMat(mode);
                    Color? data = interior != null ? new Color(Hash01(row.TransformPoint(pos)), mode * 0.5f, style.modern ? 1f : 0f, f == 0 ? 0f : 1f) : null;
                    AddKit(row, kit, Matrix4x4.TRS(pos + FaceNormal(face) * 0.005f, FaceRot(face), Vector3.one),
                           slot => slot switch { "Glass" => glass, "Metal" => metal, "Panel" => panel, "Shutter" => shutter, _ => trim }, data);
                    continue;
                }
                Vector3 size = face is Face.Front or Face.Back ? new Vector3(1.1f, 1.4f, 0.06f) : new Vector3(0.06f, 1.4f, 1.1f);
                Box("Win", row, pos + Vector3.up * 1.65f + FaceNormal(face) * 0.03f, size, WindowMat(mode), false);
            }
        }
    }

    void EndWindows(Transform row, Face face, float planeX, float depth, int frontFloors, int floors, float inset, float lit, WinPlan plan, Material trim)
    {
        WindowGrid(row, face, -depth, 0f, planeX, 0, frontFloors, lit, plan, trim);
        if (frontFloors < floors) WindowGrid(row, face, -depth, -inset, planeX, frontFloors, floors, lit, plan, trim);
    }

    /// <summary>Visual-only hash of a position to 0..1 (not part of the seeded RNG sequence).</summary>
    static float Hash01(Vector3 p)
    {
        unchecked
        {
            uint h = (uint)Mathf.RoundToInt(p.x * 10f) * 73856093u ^ (uint)Mathf.RoundToInt(p.y * 10f) * 19349663u ^ (uint)Mathf.RoundToInt(p.z * 10f) * 83492791u;
            h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
            return (h & 0xFFFFFF) / (float)0x1000000;
        }
    }

    static Vector3 FaceNormal(Face f) => f switch { Face.Front => Vector3.forward, Face.Back => Vector3.back, Face.Start => Vector3.left, _ => Vector3.right };
    static Quaternion FaceRot(Face f) => Quaternion.LookRotation(FaceNormal(f));

    int PickWallKind()
    {
        Vector3 m = Theme.wallMix;
        float total = Mathf.Max(0.0001f, m.x + m.y + m.z), r = (float)_rng.NextDouble() * total;
        return r < m.x ? 0 : r < m.x + m.y ? 1 : 2;
    }

    WinStyle PickStyle()
    {
        var names = Theme.windowStyles;
        int i = _rng.Next(Mathf.Max(1, names?.Length ?? 0));
        return names != null && i < names.Length && Styles.TryGetValue(names[i], out var s) ? s : Styles["Classic"];
    }

    /// <summary>Cornice (or a flat metal coping for modern buildings) along a roof line at plane z.</summary>
    void RoofEdge(Transform row, float x, float w, float y, float plane, WinStyle style, Material trim, Face face = Face.Front)
    {
        if (!style.modern && Kit("Cornice") != null)
            KitAt(row, "Cornice", new Vector3(x + w * 0.5f, y, plane), face, new Vector3(w, 1f, 1f), _ => trim);
        else
        {
            float out0 = face == Face.Back ? plane - 0.12f : plane - 0.4f, out1 = face == Face.Back ? plane + 0.4f : plane + 0.12f;
            BoxMinMax("Coping", row, x, x + w, y, y + 0.18f, out0, out1, style.modern ? Mat(new Color(0.12f, 0.12f, 0.13f), 0.6f) : trim, false);
        }
    }

    /// <summary>Rooftop clutter: water tower, AC units, stair bulkhead, antenna. Merged meshes, no colliders.</summary>
    void Rooftop(Transform row, float x, float w, float y, float zBack, float zFront, int floors, Material wall, Material trim)
    {
        if (_rng.NextDouble() >= Theme.rooftopChance || w < 4f) return;
        var items = new List<string>();
        if (floors >= 4 && _rng.NextDouble() < Theme.waterTowerChance) items.Add("Roof_WaterTower");
        int extra = 1 + _rng.Next(items.Count > 0 ? 1 : 3);
        for (int i = 0; i < extra; i++)
        {
            double r = _rng.NextDouble();
            items.Add(r < 0.5 ? "Roof_AC" : r < 0.8 ? "Roof_Bulkhead" : "Roof_Antenna");
        }
        Material wood = Mat(new Color(0.2f, 0.13f, 0.08f), 0.15f), metal = Mat(new Color(0.07f, 0.07f, 0.075f), 0.5f);
        Material unit = Mat(new Color(0.32f, 0.33f, 0.34f), 0.4f), panel = Mat(new Color(0.035f, 0.035f, 0.04f), 0.5f);
        Material beacon = Mat(new Color(0.4f, 0.02f, 0.02f), 0.5f, new Color(2f, 0.1f, 0.1f));
        for (int i = 0; i < items.Count; i++)
        {
            float px = x + w * (i + 1f) / (items.Count + 1f);
            float pz = Range(zBack + 2f, Mathf.Min(zFront - 2f, zBack + 2.01f + (zFront - zBack) * 0.6f));
            int yaw = _rng.Next(4) * 90;
            KitAt(row, items[i], new Vector3(px, y, pz), Quaternion.Euler(0f, yaw, 0f), Vector3.one, slot => slot switch
            {
                "Wall" => wall, "Wood" => wood, "Unit" => unit, "Panel" => panel, "Trim" => trim, "TailLight" => beacon, _ => metal,
            });
        }
    }

    void FireEscape(Lot lot)
    {
        var kit = Kit("FireEscape");
        if (kit == null) return;
        Material iron = Mat(new Color(0.045f, 0.045f, 0.05f), 0.45f);
        float cx = lot.x0 + lot.w * 0.5f;
        for (int f = 1; f < lot.frontFloors; f++)
            AddKit(lot.row, (f >= 3 ? Kit("FireEscape_Lite") : null) ?? kit, Matrix4x4.TRS(new Vector3(cx, f * FloorH, 0f), Quaternion.identity, Vector3.one), _ => iron);
    }

    /// <summary>A building volume: a box mesh with UVs in metres (wall textures tile at true scale) and a box collider.</summary>
    GameObject WallBlock(Transform row, float x0, float x1, float y0, float y1, float z0, float z1, Material m)
    {
        var go = new GameObject("Building");
        go.transform.SetParent(row, false);
        var mesh = new Mesh { name = "Building" };
        var v = new List<Vector3>(20); var uv = new List<Vector2>(20); var n = new List<Vector3>(20); var tri = new List<int>(30);
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, System.Func<Vector3, Vector2> map)
        {
            int s = v.Count;
            foreach (var p in new[] { a, b, c, d }) { v.Add(p); uv.Add(map(p)); n.Add(normal); }
            tri.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 }); // quads are listed CCW from outside; Unity wants CW
        }
        Quad(new(x1, y0, z1), new(x0, y0, z1), new(x0, y1, z1), new(x1, y1, z1), Vector3.forward, p => new(-p.x, p.y)); // front (+z)
        Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), Vector3.back, p => new(p.x, p.y));     // back
        Quad(new(x0, y0, z1), new(x0, y0, z0), new(x0, y1, z0), new(x0, y1, z1), Vector3.left, p => new(-p.z, p.y));   // start (-x)
        Quad(new(x1, y0, z0), new(x1, y0, z1), new(x1, y1, z1), new(x1, y1, z0), Vector3.right, p => new(p.z, p.y));   // end (+x)
        Quad(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), Vector3.up, p => new(p.x, p.z));      // roof
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
        mesh.RecalculateTangents(); mesh.RecalculateBounds();
        _meshes.Add(mesh);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = m;
        var col = go.AddComponent<BoxCollider>();
        col.center = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
        col.size = new Vector3(x1 - x0, y1 - y0, z1 - z0);
        _static.Add(go);
        _count++;
        return go;
    }

    /// <summary>0 dark, 1 lit, 2 TV glow. One RNG draw.</summary>
    int WindowMode(float litChance)
    {
        double r = _rng.NextDouble();
        return r < litChance ? 1 : r < litChance + 0.05 ? 2 : 0;
    }

    /// <summary>The interior-mapping glass material (fake rooms), or null if the shader is missing.</summary>
    Material InteriorMat()
    {
        string key = "Interior" + Theme.windowLitColor;
        if (_mats.TryGetValue(key, out var m)) return m;
        var shader = useModelProps ? Resources.Load<Shader>($"{propsFolder}/InteriorWindow") : null;
        if (shader != null && shader.isSupported)
        {
            m = new Material(shader) { name = "InteriorWindow" };
            m.SetColor("_LitColor", Theme.windowLitColor);
            m.SetTexture("_Rooms", Resources.Load<Texture2DArray>($"{propsFolder}/Rooms/Flats_Room"));
            m.SetTexture("_Mids", Resources.Load<Texture2DArray>($"{propsFolder}/Rooms/Flats_Mid"));
            m.SetTexture("_Sill", Resources.Load<Texture2D>($"{propsFolder}/Rooms/Flats_Sill"));
        }
        _mats[key] = m;
        return m;
    }

    /// <summary>Transparent tinted glass (URP Lit, transparent surface) for windows with a real room behind them.</summary>
    Material SeeThroughGlass()
    {
        const string key = "SeeThroughGlass";
        if (_mats.TryGetValue(key, out var m) && m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = key };
        m.SetColor("_BaseColor", new Color(0.55f, 0.6f, 0.65f, 0.18f));
        m.SetFloat("_Smoothness", 0.95f);
        m.SetFloat("_Surface", 1f);   // transparent
        m.SetFloat("_Blend", 0f);     // alpha
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return _mats[key] = m;
    }

    /// <summary>Flat glass for windows without the kit or the interior shader.</summary>
    Material WindowMat(int mode)
    {
        if (mode == 1) return Mat(Theme.windowLitColor * 0.5f, 0.9f, Theme.windowLitColor * 0.8f); // soft: big kit panes glare at full strength
        if (mode == 2) return Mat(new Color(0.1f, 0.15f, 0.3f), 0.9f, new Color(0.25f, 0.4f, 1.2f)); // TV glow
        return Mat(new Color(0.02f, 0.025f, 0.035f), 0.95f);
    }

    // ─────────────────────────── picking ───────────────────────────

    bool ClearCorner(Lot lot)
    {
        // North/south boundary rows continue behind the perpendicular buildings.
        if (!lot.boundary || Mathf.Abs(LocalDir(lot.normal).z)<.5f) return true;
        float x = _root.InverseTransformPoint(lot.front).x;
        return x > -_edge + 1.8f && x < _maxX + _edge - 1.8f;
    }

    Lot PickHome(int spawnSide, Vector3 spawnCenter)
    {
        int farSide = (spawnSide + 2) % 4;
        Vector3 farNormal = farSide switch { 0 => Vector3.right, 1 => Vector3.forward, 2 => Vector3.left, _ => Vector3.back };
        var candidates = new List<Lot>();
        foreach (var lot in _lots)
            if (lot != _meetingLot && lot.boundary && lot.usable && ClearCorner(lot) && lot.w >= 5f && Vector3.Dot(LocalDir(lot.normal), farNormal) > 0.9f) candidates.Add(lot);
        if (candidates.Count == 0) return null;
        Vector3 spawnWorld = _root.TransformPoint(spawnCenter);
        candidates.Sort((p, q) => (q.front - spawnWorld).sqrMagnitude.CompareTo((p.front - spawnWorld).sqrMagnitude));
        return candidates[_rng.Next(Mathf.Min(3, candidates.Count))];
    }

    List<Lot> PickBars(int count, Lot home, Vector3 spawnCenter)
    {
        var pool = new List<Lot>();
        foreach (var lot in _lots) if (lot != home && lot != _meetingLot && lot.usable && lot.w >= 5f) pool.Add(lot);
        for (int i = pool.Count - 1; i > 0; i--) { int j = _rng.Next(i + 1); (pool[i], pool[j]) = (pool[j], pool[i]); }
        // Roomy lots first at every spacing: there's a room in there now.
        // Bay windows and balconies would hang in front of the sign.
        bool Good(Lot l) => l.w >= 6.5f && !l.protrudes;
        var roomy = pool.FindAll(Good);
        roomy.AddRange(pool.FindAll(l => !Good(l) && !l.protrudes));
        if (roomy.Count < count * 4) roomy.AddRange(pool.FindAll(l => l.protrudes));
        pool = roomy;

        Vector3 spawnWorld = _root.TransformPoint(spawnCenter);
        var chosen = new List<Lot>();
        // Core Mode: a short walk from bar to bar, and a long one home from the last of them.
        if (CoreMode.On)
            for (float gap = 150f; gap >= 75f; gap -= 12f)
                for (float spacing = 60f; spacing >= 45f; spacing -= 5f)
                {
                    chosen.Clear();
                    foreach (var lot in pool)
                    {
                        if (chosen.Count >= count) return chosen;
                        if (!ClearCorner(lot) || (lot.front - spawnWorld).magnitude < 28f || home != null && (lot.front - home.front).magnitude < gap) continue;
                        if (chosen.TrueForAll(c => (c.front - lot.front).magnitude >= spacing)) chosen.Add(lot);
                    }
                    if (chosen.Count >= count) return chosen;
                }
        chosen.Clear();
        // As far apart as they'll go: the walk between bars is where the night happens.
        for (float spacing = 110f; spacing > 4f && chosen.Count < count; spacing *= 0.88f)
        {
            foreach (var lot in pool)
            {
                if (chosen.Count >= count) break;
                if (!ClearCorner(lot) || chosen.Contains(lot) || (lot.front - spawnWorld).magnitude < Mathf.Max(12f, spacing * .5f)) continue;
                if (home != null && (lot.front - home.front).magnitude < Mathf.Max(10f, spacing * .5f)) continue;
                bool ok = true;
                foreach (var c in chosen) if ((c.front - lot.front).magnitude < spacing) { ok = false; break; }
                if (ok) chosen.Add(lot);
            }
        }
        return chosen;
    }

    Vector3 LocalDir(Vector3 worldDir) => _root.InverseTransformDirection(worldDir);

    // ─────────────────────────── ground floors ───────────────────────────

    void PlainGroundFloor(Lot lot)
    {
        WindowGrid(lot.row, Face.Front, lot.x0, lot.x0 + lot.w, 0f, 0, 1, Theme.windowLitChance * 0.7f, WinPlan.Only(lot.style), lot.trim);
        if (_rng.NextDouble() >= 0.5) return;
        float x = lot.x0 + Range(1f, Mathf.Max(1f, lot.w - 1f));
        if (HouseDoor(lot, x)) { lot.doorX = x; _occupied.Add(lot.row.TransformPoint(new Vector3(x, 0f, 1f))); }
        else Door(lot, x, Mat(new Color(0.1f, 0.07f, 0.05f), 0.3f));
    }

    void Storefront(Lot lot)
    {
        float doorX = lot.x0 + (_rng.NextDouble() < 0.5 ? 1.1f : lot.w - 1.1f);
        bool lit = _rng.NextDouble() < 0.4;
        float a = lot.x0 + 0.4f, b = lot.x0 + lot.w - 0.4f;
        if (doorX < lot.x0 + lot.w * 0.5f) a = doorX + 0.8f; else b = doorX - 0.8f;
        // Lit shops show their room. Of the closed ones, half have the shutter down.
        bool shut = !lit && Hash01(lot.front + Vector3.up * 27f) < .5f && b - a > 1f && ShopShutter(lot, a, b, doorX);
        bool room = !shut && b - a > 0.6f && ShopRoom(lot, a, b, doorX, lit);
        if (!shut && !room && b - a > 0.6f)
            BoxMinMax("ShopWindow", lot.row, a, b, 0.4f, 2.8f, 0f, 0.05f, WindowMat(lit ? 1 : 0), false);
        bool framed = shut ? ShopFrame(lot, 0f, 0f, doorX, false, true) : ShopFrame(lot, a, b, doorX, lit, room);
        if (framed) { lot.doorX = doorX; _occupied.Add(lot.row.TransformPoint(new Vector3(doorX, 0f, 1f))); }
        else Door(lot, doorX, Mat(new Color(0.06f, 0.06f, 0.07f), 0.6f));
        if (_rng.NextDouble() < 0.4)
        {
            Material fabric = Mat(Theme.facadeColors[_rng.Next(Theme.facadeColors.Length)] * 1.3f, 0.3f);
            if (Kit("Awning") != null)
                KitAt(lot.row, "Awning", new Vector3(lot.x0 + lot.w * 0.5f, framed ? 2.9f : 3.15f, framed ? .17f : 0f), Face.Front, new Vector3(lot.w - 0.6f, 1f, 1f),
                      slot => slot == "Fabric" ? fabric : Mat(new Color(0.05f, 0.05f, 0.05f), 0.5f));
            else BoxMinMax("Awning", lot.row, lot.x0 + 0.3f, lot.x0 + lot.w - 0.3f, 3.0f, 3.1f, 0f, 1.2f, fabric, false);
        }
    }

    void Door(Lot lot, float x, Material m)
    {
        Box("Door", lot.row, new Vector3(x, 1.15f, 0.04f), new Vector3(1.2f, 2.3f, 0.08f), m, false);
        lot.doorX = x;
        _occupied.Add(lot.row.TransformPoint(new Vector3(x, 0f, 1f)));
    }

    /// <summary>A bar's street signage: lit name sign over the door, a blade sign over the sidewalk, coloured light spill.</summary>
    void NeonSign(Lot lot, float cx, string barName, Color neon, string blade = "BAR")
    {
        var row = lot.row;
        // Sign above the door: backing, tube frame, name.
        float sw = Mathf.Min(lot.w - 0.8f, 6.5f), sy = 3.9f;
        Material tube = Mat(neon * 0.5f, 0.5f, neon * 4f);
        Box("SignBacking", row, new Vector3(cx, sy, 0.12f), new Vector3(sw, 1.4f, 0.21f), Mat(new Color(0.02f, 0.02f, 0.025f), 0.3f), false);
        Box("SignTube", row, new Vector3(cx, sy + 0.66f, 0.24f), new Vector3(sw - 0.1f, 0.07f, 0.07f), tube, false);
        Box("SignTube", row, new Vector3(cx, sy - 0.66f, 0.24f), new Vector3(sw - 0.1f, 0.07f, 0.07f), tube, false);
        Box("SignTube", row, new Vector3(cx - sw * 0.5f + 0.05f, sy, 0.24f), new Vector3(0.07f, 1.3f, 0.07f), tube, false);
        Box("SignTube", row, new Vector3(cx + sw * 0.5f - 0.05f, sy, 0.24f), new Vector3(0.07f, 1.3f, 0.07f), tube, false);
        SignText(row, barName, new Vector3(cx, sy, 0.25f), new Vector2(sw - 0.4f, 1.1f), neon);

        // Blade sign sticking out over the sidewalk: you see it from down the street.
        float bx = lot.x0 + 0.5f;
        // Dark slab, neon tubes along its outer edge, top and bottom, and "BAR" stacked on both faces.
        Box("BladeSign", row, new Vector3(bx, 6.2f, 0.75f), new Vector3(0.18f, 3.2f, 1.3f), Mat(new Color(0.02f, 0.02f, 0.025f), 0.3f), false);
        Box("BladeTube", row, new Vector3(bx, 6.2f, 1.42f), new Vector3(0.07f, 3.25f, 0.07f), tube, false);
        Box("BladeTube", row, new Vector3(bx, 7.82f, 0.75f), new Vector3(0.07f, 0.07f, 1.35f), tube, false);
        Box("BladeTube", row, new Vector3(bx, 4.58f, 0.75f), new Vector3(0.07f, 0.07f, 1.35f), tube, false);
        foreach (float side in new[] { 1f, -1f })
        {
            var t = SignText(row, string.Join("\n", blade.ToCharArray()), new Vector3(bx + side * 0.1f, 6.2f, 0.72f), new Vector2(1.0f, 2.8f), neon);
            if (t != null) t.transform.localRotation = Quaternion.LookRotation(new Vector3(-side, 0f, 0f)); // readable from that side
        }
        Box("BladeArm", row, new Vector3(bx, 7.9f, 0.6f), new Vector3(0.08f, 0.08f, 1.2f), Mat(new Color(0.05f, 0.05f, 0.05f), 0.5f), false);

        if (lot == _meetingLot && MeetingBarName == "THE DIVE")
        {
            PointLight(row, "BarLight", new Vector3(cx, 3.45f, 1.32f), new(.14f,1,.57f), 3f, 6f);
            PointLight(row, "DoorLight", new Vector3(cx, 2.17f, .63f), new(1,.59f,.28f), 3.5f, 4.6f);
        }
        else PointLight(row, "BarLight", new Vector3(cx, 3.2f, 1.6f), neon, 8f, 10f);
        PointLight(row, "BladeLight", new Vector3(bx, 6.2f, 1.6f), neon, 5f, 9f);
    }

    /// <summary>
    /// Hands the finished city to <see cref="CityLayout"/> (street dressing by CityDressing, its own RNG).
    /// Before static batching, so the dressing gets batched too.
    /// </summary>
    void RaiseLayout(Vector3 spawnCenter, Vector3 inward, Lot home, List<Lot> barLots)
    {
        var layout = new CityLayout
        {
            root = _root, seed = Seed, theme = Theme,
            sidewalkWidth = sidewalkWidth, roadWidth = roadWidth, sidewalkHeight = sidewalkHeight, alleyWidth = alleyWidth,
            xs = (float[])_xs.Clone(), zs = (float[])_zs.Clone(), blocksX = blocksX, blocksZ = blocksZ,
            blocks = new List<CityLayout.Block>(_layoutBlocks),
            spawnCenter = spawnCenter, inward = inward,
            staticObjects = _static, warp = Warp, closed = new HashSet<(int, int, int)>(_closed), areas = new List<CityLayout.Area>(_areas),
        };
        foreach (var t in _tables) if (t.space != null) layout.tables.Add((t.space.TransformPoint(t.at), t.pool));
        foreach (var lot in _lots)
        {
            int bar = barLots.IndexOf(lot);
            layout.frontages.Add(new CityLayout.Frontage
            {
                front = _root.InverseTransformPoint(lot.front), normal = LocalDir(lot.normal),
                width = lot.w, height = lot.h, boundary = lot.boundary, usable = lot.usable,
                isBar = bar >= 0, barIndex = bar, isHome = lot == home, isMeeting = lot == _meetingLot,
                hasDoor = !float.IsNaN(lot.doorX), doorOffset = float.IsNaN(lot.doorX) ? 0f : lot.doorX - (lot.x0 + lot.w * 0.5f),
            });
        }
        foreach (var w in _occupied) layout.occupied.Add(_root.InverseTransformPoint(w));
        foreach (var w in _layoutOccupied) layout.occupied.Add(_root.InverseTransformPoint(w));
        foreach (var t in _spawns)
            layout.Reserve(_root.InverseTransformPoint(t.position),.48f,.48f);
        CityLayout.RaiseBuilt(layout);
    }

    // ─────────────────────────── meeting bar ───────────────────────────

    /// <summary>The usable boundary building nearest the taxi drop-off that's wide enough for an interior.</summary>
    Lot PickMeeting(Vector3 spawnCenter)
    {
        Vector3 spawnWorld = _root.TransformPoint(spawnCenter);
        Lot best = null;
        float bestD = float.MaxValue;
        foreach (float minW in new[] { 7f, 5.5f })
        {
            foreach (var lot in _lots)
            {
                if (!lot.boundary || !lot.usable || !ClearCorner(lot) || lot.w < minW) continue;
                float d = (lot.front - spawnWorld).sqrMagnitude;
                if (d < bestD) { bestD = d; best = lot; }
            }
            if (best != null) return best;
        }
        return null;
    }

    /// <summary>
    /// The crew's meeting point: the ground floor of the lot becomes a walk-in bar (counter, back bar,
    /// stools, tables, pendant lights, a bartender NPC and the drinks menu on the wall). The floors
    /// above stay a solid block. Furniture comes from the Blender kit (Resources/CityProps/Interior)
    /// merged per material; colliders are plain boxes and capsules.
    /// </summary>
    void MeetingBar(Lot lot)
    {
        var row = lot.row;
        float x0 = lot.x0, x1 = lot.x0 + lot.w, cx = (x0 + x1) * 0.5f, depth = lot.depth;
        const float H = FloorH, t = 0.25f, doorHalf = 0.9f, doorH = 2.6f;
        Color neon = Theme.neonColors[_rng.Next(Theme.neonColors.Length)];
        MeetingBarName = string.IsNullOrEmpty(Theme.meetingBarName) ? "THE LOCAL" : Theme.meetingBarName;

        // Hollow out the ground floor: replace the full-height block with a shell + a solid block above.
        bool dive = MeetingBarName == "THE DIVE";
        // The boundary row faces into town. Only the ground floor annex extends out of town.
        if (dive) depth += 4.5f;
        if (lot.lowerWall != null)
        {
            _static.Remove(lot.lowerWall);
            DestroyImmediate(lot.lowerWall);
            lot.lowerWall = WallBlock(row, x0, x1, H, lot.frontTop, -lot.depth, 0f, lot.wall);
        }
        Material wall = dive ? Mat(new Color(.46f,.24f,.19f),.16f,null,"Tex_Brick",2f) : lot.wall;
        if (dive) WallBlock(row, x0, x1, H, H+.15f, -depth, -lot.depth, wall);
        WallBlock(row, x0, x1, 0f, H, -depth, -depth + t, wall);                 // back
        WallBlock(row, x0, x0 + t, 0f, H, -depth, 0f, wall);                      // sides
        WallBlock(row, x1 - t, x1, 0f, H, -depth, 0f, wall);
        WallBlock(row, cx - doorHalf, cx + doorHalf, doorH, H, -t, 0f, wall);    // over the door
        Material glass = SeeThroughGlass();   // the real room is behind it
        foreach (var (a, b) in new[] { (x0 + t, cx - doorHalf), (cx + doorHalf, x1 - t) })
        {
            // Front wall either side of the door, with a big window if there's room.
            float wa = a + 0.45f, wb = b - 0.45f;
            if (wb - wa < 0.6f) { WallBlock(row, a, b, 0f, H, -t, 0f, wall); continue; }
            WallBlock(row, a, b, 0f, 0.8f, -t, 0f, wall);
            WallBlock(row, a, b, 2.5f, H, -t, 0f, wall);
            WallBlock(row, a, wa, 0.8f, 2.5f, -t, 0f, wall);
            WallBlock(row, wb, b, 0.8f, 2.5f, -t, 0f, wall);
            BoxMinMax("Window", row, wa, wb, 0.8f, 2.5f, -0.16f, -0.1f, glass)   // keeps its collider
                .GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // Floor, ceiling, wainscot.
        WallBlock(row, x0 + t, x1 - t, 0f, 0.03f, -depth + t, -t, Mat(new Color(0.9f, 0.85f, 0.8f), 0.45f, null, "Tex_WoodFloor", 2f));
        BoxMinMax("Ceiling", row, x0, x1, H - 0.06f, H, -depth, 0f, Mat(new Color(0.09f, 0.07f, 0.06f), 0.2f), false);
        Material panel = Mat(new Color(0.2f, 0.12f, 0.07f), 0.35f);
        BoxMinMax("Wainscot", row, x0 + t, x0 + t + 0.04f, 0f, 1.05f, -depth + t, -t, panel, false);
        BoxMinMax("Wainscot", row, x1 - t - 0.04f, x1 - t, 0f, 1.05f, -depth + t, -t, panel, false);

        // Bar counter across the back, back bar against the wall, bartender between them.
        float inner = lot.w - 2f * t;
        float L = Mathf.Clamp(inner - 1.6f, 2f, dive ? 5.6f : 4f);
        float counterZ = -depth + 2.3f;
        Material wood = Mat(new Color(0.42f, 0.26f, 0.14f), 0.55f), woodDark = Mat(new Color(0.16f, 0.09f, 0.05f), 0.45f);
        Material chrome = Mat(new Color(0.6f, 0.6f, 0.62f), 0.9f), metal = Mat(new Color(0.12f, 0.12f, 0.13f), 0.6f);
        Material leather = Mat(new Color(0.32f, 0.07f, 0.05f), 0.5f), trimDark = Mat(new Color(0.05f, 0.04f, 0.035f), 0.3f);
        Material bulb = Mat(new Color(1f, 0.8f, 0.55f), 0.5f, new Color(3f, 2.1f, 1.2f));
        System.Func<string, Material> furniture = slot => slot switch
        {
            "Wood" => wood, "WoodDark" => woodDark, "Chrome" => chrome, "Leather" => leather, "Trim" => trimDark,
            "Bulb" => bulb, "Handle" => trimDark, "Board" => Mat(new Color(0.035f, 0.045f, 0.04f), 0.15f),
            "Mirror" => Mat(new Color(0.35f, 0.38f, 0.4f), 0.97f),
            "BottleGreen" => Mat(new Color(0.05f, 0.3f, 0.1f), 0.9f, new Color(0.02f, 0.12f, 0.04f)),
            "BottleAmber" => Mat(new Color(0.45f, 0.2f, 0.03f), 0.9f, new Color(0.2f, 0.08f, 0.01f)),
            "BottleClear" => Mat(new Color(0.6f, 0.7f, 0.75f), 0.95f, new Color(0.15f, 0.18f, 0.2f)),
            _ => metal,
        };
        if (dive) furniture = DiveFinish(furniture);
        bool detailed = dive && Kit("Int_DiveCounter") != null;
        if (!KitAt(row, detailed ? "Int_DiveCounter" : "Int_BarCounter", new Vector3(cx, 0.03f, counterZ), Face.Front, new Vector3(L / (detailed ? 5.6f : 4f), 1f, 1f), furniture))
            ColliderBox(row, new Vector3(cx, 0.55f, counterZ), new Vector3(L + 0.1f, 1.1f, 0.8f));
        KitAt(row, detailed ? "Int_DiveTaps" : "Int_Taps", new Vector3(cx - L * 0.44f, 1.11f, counterZ + 0.05f), Face.Front, Vector3.one, furniture);
        ColliderBox(row,new(cx,.66f,-depth+t+.15f),new(4.1f,1.32f,.30f));
        BuildDrinkShelf(row,cx,-depth+t+.33f);

        int stools = Mathf.Clamp(Mathf.FloorToInt(L / 0.8f), 2, 5);
        int variant = 0;
        var variants = Theme.stoolVariants;
        for (int i = 0; i < stools; i++)
        {
            var at = new Vector3(cx - L * 0.5f + (i + 0.5f) * L / stools, 0.03f, counterZ + 0.8f);
            // Right to left from the entrance. Keep cosmetic variation off the layout RNG.
            string stool = i == 1 ? Theme.accentStool : null;
            float yaw = 0f;
            if (string.IsNullOrEmpty(stool) && variants != null && variants.Length > 0)
            {
                stool = variants[variant++ % variants.Length];
                yaw = i < 2 ? -12f : 17f;
            }
            if (string.IsNullOrEmpty(stool) || Kit(stool) == null)
            {
                stool = "Int_Stool";
                yaw = 0f;
            }
            if (detailed) KitAt(row, "Int_DiveStoolKit", at, Face.Front, Vector3.one, furniture);
            if (!KitAt(row, stool, at, Quaternion.Euler(0f, yaw, 0f), Vector3.one, furniture))
                ColliderCapsule(row, at + Vector3.up * 0.4f, 0.2f, 0.8f);
        }

        // A couple of tables in the front room, clear of the door.
        if (inner >= 6f)
            foreach (float tx in new[] { x0 + t + 1.2f, x1 - t - 1.2f })
            {
                var at = new Vector3(tx, 0.03f, dive ? -3.1f : -2.4f);
                int g = _patronSpots.Count;
                if (detailed && Kit("Int_Chair") != null)
                {
                    int group = tx > cx ? DivePatron.PoolTableGroup : DivePatron.BluesTableGroup;
                    PatronSpot(row, at + new Vector3(0f, 0f, .70f), Vector3.back, group);
                    float side = tx > cx ? -1f : 1f;
                    PatronSpot(row, at + new Vector3(side * .79f, 0f, 0f), Vector3.left * side, group);
                    PointLight(row, "Table amber", at + new Vector3(side * .32f, 1.84f, .32f),
                        new Color(1f, .80f, .62f), 2.05f, 2.7f);
                }
                else
                {
                    PatronSpot(row, at + new Vector3(-.75f, 0f, 0f), Vector3.right, g);
                    PatronSpot(row, at + new Vector3(.75f, 0f, 0f), Vector3.left, g);
                }
                if (!KitAt(row, "Int_Table", at, Face.Front, Vector3.one, furniture))
                    ColliderCapsule(row, at + Vector3.up * 0.4f, 0.43f, 0.8f);
                // One interrupted game on the pool side. Leave the other table free.
                if (detailed && tx > cx)
                    KitAt(row, "Int_DiveRound", at + Vector3.up * .775f, Face.Front, Vector3.one, furniture);
                KitAt(row, "Int_Chair", at + new Vector3(0f, 0f, 0.7f), Face.Back, Vector3.one, furniture);
                KitAt(row, "Int_Chair", at + new Vector3(0f, 0f, -0.7f), Face.Front, Vector3.one, furniture);
            }

        // Light: pendants over the counter, warm fill for the room, neon outside.
        for (int i = -1; i <= 1; i += 2)
            KitAt(row, detailed ? "Int_DivePendant" : "Int_Pendant", new Vector3(cx + i * (inner * .5f - .55f), H - 0.06f, counterZ), Face.Front, Vector3.one, furniture);
        if (dive)
            DressDive(row, cx, inner, depth, counterZ, wood, woodDark, metal, bulb, furniture);
        else
        {
            PointLight(row, "CounterLight", new Vector3(cx, H - 0.9f, counterZ + 0.4f), new Color(1f, 0.72f, 0.45f), 5f, 7f);
            PointLight(row, "RoomLight", new Vector3(cx, H - 0.5f, -2.4f), new Color(1f, 0.62f, 0.38f), 3.5f, 7f);
            FillDive(row, cx, inner * .5f, depth, counterZ, t - depth, counterZ * .56f, L, furniture, false);
        }
        NeonSign(lot, cx, MeetingBarName, neon);
        lot.doorX = cx;

        // The bartender, and where you stand to order.
        var order = new GameObject("MeetingOrderPoint").transform;
        order.SetParent(row, false);
        order.localPosition = new Vector3(cx, 1f, counterZ + 0.95f);
        MeetingOrderPoint = order;
        var door = new GameObject("MeetingDoor").transform;
        door.SetParent(row, false);
        door.localPosition = new Vector3(cx, 1f, 1.2f);
        MeetingDoor = door;
        Bartender(row, new Vector3(cx, 0.03f, -depth + 1.3f), order);
        if (L > 3f) PatronSpot(row, new Vector3(cx - L * 0.5f + 0.4f, 0.03f, counterZ + 1.25f), Vector3.back, 100);

        _occupied.Add(row.TransformPoint(new Vector3(cx, 0f, 1.2f)));
        _count++;
    }

    void PatronSpot(Transform row, Vector3 pos, Vector3 facing, int group)
    {
        var t = new GameObject("PatronSpot").transform;
        t.SetParent(row, false);
        t.localPosition = pos;
        t.localRotation = Quaternion.LookRotation(facing);
        _patronSpots.Add((t, group));
    }

    /// <summary>The bartender NPC (Resources/NPC/Bartender, built by NpcSetup), or a stand-in figure if it's missing.</summary>
    void Bartender(Transform row, Vector3 pos, Transform orderPoint)
    {
        var prefab = Resources.Load<GameObject>("NPC/Bartender");
        GameObject go;
        if (prefab != null)
        {
            go = Instantiate(prefab, row, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.LookRotation(Vector3.forward);
        }
        else
        {
            go = new GameObject("Bartender (stand-in)");
            go.transform.SetParent(row, false);
            go.transform.localPosition = pos;
            Material shirt = Mat(new Color(0.08f, 0.08f, 0.1f), 0.3f), skin = Mat(new Color(0.75f, 0.55f, 0.42f), 0.3f);
            Prim(PrimitiveType.Capsule, "Body", go.transform, new Vector3(0f, 0.85f, 0f), new Vector3(0.5f, 0.85f, 0.35f), shirt, false);
            Prim(PrimitiveType.Sphere, "Head", go.transform, new Vector3(0f, 1.72f, 0f), Vector3.one * 0.26f, skin, false);
        }
        go.name = "Bartender";
        var npc = go.GetComponent<BartenderNPC>();
        if (npc == null) npc = go.AddComponent<BartenderNPC>();
        npc.Init(orderPoint, MeetingBarName);
        _count++;
    }

    void ColliderBox(Transform p, Vector3 center, Vector3 size)
    {
        var go = new GameObject("Collider");
        go.transform.SetParent(p, false);
        go.transform.localPosition = center;   // where it is, not the parent's origin: the city is bent by position
        Box(go, Vector3.zero, size);
    }

    void ColliderCapsule(Transform p, Vector3 center, float radius, float height)
    {
        var go = new GameObject("Collider");
        go.transform.SetParent(p, false);
        go.transform.localPosition = center;
        Capsule(go, Vector3.zero, radius, height);
    }

    void HomeFront(Lot lot)
    {
        float cx = lot.x0 + lot.w * 0.5f;
        var row = lot.row;
        Color warm = new Color(1f, 0.75f, 0.45f), green = CoreMode.On ? CityLeads.HomeLight : new Color(0.4f, 1f, 0.5f);
        WindowGrid(row, Face.Front, lot.x0, cx - 1.2f, 0f, 0, 1, 1f, WinPlan.Only(lot.style), lot.trim);
        WindowGrid(row, Face.Front, cx + 1.2f, lot.x0 + lot.w, 0f, 0, 1, 1f, WinPlan.Only(lot.style), lot.trim);
        lot.doorX = cx;
        if (Kit("Door_Stoop") != null) KitAt(row, "Door_Stoop", new Vector3(cx, .12f, 0f), Face.Front, Vector3.one, _ => lot.trim);
        else Box("HomeDoor", row, new Vector3(cx, 1.15f, 0.04f), new Vector3(1.3f, 2.3f, 0.08f), Mat(new Color(0.25f, 0.08f, 0.05f), 0.4f), false);
        BoxMinMax("Porch", row, cx - 1.6f, cx + 1.6f, 0f, 0.12f, 0f, 1.4f, Mat(new Color(0.3f, 0.22f, 0.15f), 0.3f));
        BoxMinMax("PorchRoof", row, cx - 1.6f, cx + 1.6f, 2.7f, 2.8f, 0f, 1.4f, Mat(Theme.trimColor, 0.3f), false);
        Box("PorchLamp", row, new Vector3(cx + 0.95f, 2.2f, 0.12f), new Vector3(0.2f, 0.3f, 0.2f), Mat(warm, 0.5f, warm * 3f), false);
        PointLight(row, "PorchLight", new Vector3(cx, 2.3f, 1.2f), warm, 6f, 8f);
        SignText(row, "HOME", new Vector3(cx, 3.3f, 0.1f), new Vector2(2.6f, 0.8f), green);

        var zone = new GameObject("HomeZone (generated)");
        zone.layer = 2;
        zone.transform.SetParent(row, false);
        zone.transform.localPosition = new Vector3(cx, 1f, 2.2f);
        var sphere = zone.AddComponent<SphereCollider>();
        sphere.isTrigger = true;
        sphere.radius = 2f;
        if (Application.isPlaying) zone.AddComponent<RunFinishTrigger>();
        Home = zone.transform;
        _occupied.Add(row.TransformPoint(new Vector3(cx, 0f, 1.5f)));
        _count++;
    }

    TMPro.TextMeshPro SignText(Transform parent, string text, Vector3 localPos, Vector2 size, Color color)
    {
        var font = TMPro.TMP_Settings.defaultFontAsset;
        if (font == null) return null;
        if (_textGlow == null)
        {
            _textGlow = new Material(font.material) { name = "CitySignGlow" };
            if (_textGlow.HasProperty("_FaceColor")) _textGlow.SetColor("_FaceColor", new Color(2.5f, 2.5f, 2.5f, 1f));
        }
        var go = new GameObject("SignText");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.LookRotation(Vector3.back); // readable from the street
        var tmp = go.AddComponent<TMPro.TextMeshPro>();
        tmp.font = font;
        tmp.fontSharedMaterial = _textGlow;
        tmp.text = text;
        tmp.color = color;
        tmp.alignment = TMPro.TextAlignmentOptions.Center;
        tmp.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 1f;
        tmp.fontSizeMax = 12f;
        tmp.fontStyle = TMPro.FontStyles.Bold;
        tmp.rectTransform.sizeDelta = size;
        _count++;
        return tmp;
    }

    // ─────────────────────────── alleys, parks ───────────────────────────

    void BuildAlley(Transform block, Vector3 c, Vector3 along, float length)
    {
        var a = new GameObject("Alley").transform;
        a.SetParent(block, false);
        a.localPosition = c + Vector3.up * sidewalkHeight;
        a.localRotation = Quaternion.LookRotation(along); // local z along the alley, x across
        float half = length * 0.5f, side = alleyWidth * 0.5f - 0.65f;

        bool Room(float x, float z, float gap)
        {
            var w = a.TransformPoint(new Vector3(x,0f,z));
            return !_layoutOccupied.Exists(o => (w-o).sqrMagnitude < gap*gap);
        }
        int dumpsters = 1 + _rng.Next(2);
        for (int i = 0; i < dumpsters; i++)
        {
            float z = Range(-half + 3f, half - 3f), x = _rng.NextDouble() < 0.5 ? -side : side;
            if (!Room(x,z,2.25f)) continue;
            Material green = Mat(new Color(0.06f, 0.2f, 0.12f), 0.45f);
            Box("Dumpster", a, new Vector3(x, 0.6f, z), new Vector3(1.1f, 1.2f, 2f), green);
            Occupy(a, new Vector3(x, 0f, z));
            Box("DumpsterLid", a, new Vector3(x, 1.24f, z), new Vector3(1.15f, 0.08f, 2.05f), green, false);
        }
        for (int i = 0; i < 2; i++)
        {
            var at = new Vector3(_rng.NextDouble() < 0.5 ? -side - 0.1f : side + 0.1f, 0f, Range(-half + 1.5f, half - 1.5f));
            if (!Room(at.x,at.z,1.5f)) continue;
            Bin(a,at);
            Occupy(a,at);
        }
        if (_rng.NextDouble() < 0.6)
        {
            float z = Range(-half + 4f, half - 4f);
            if (Room(-side,z,2.35f))
            {
                Material wood = Mat(new Color(0.33f, 0.21f, 0.12f), 0.2f);
                Box("Crate", a, new Vector3(-side, 0.3f, z), Vector3.one * 0.6f, wood);
                Occupy(a, new Vector3(-side + 0.3f, 0f, z));
                Box("Crate", a, new Vector3(-side + 0.05f, 0.9f, z + 0.05f), Vector3.one * 0.6f, wood);
                Box("CrateLow", a, new Vector3(-side, 0.25f, z + 0.8f), new Vector3(0.8f, 0.5f, 0.8f), wood);
            }
        }
        Box("Puddle", a, new Vector3(Range(-0.8f, 0.8f), 0.005f, Range(-half + 2f, half - 2f)), new Vector3(Range(1.2f, 2f), 0.01f, Range(1.5f, 2.6f)),
            Mat(new Color(0.02f, 0.02f, 0.03f), 0.98f), false);

        var light = PointLight(a, "AlleyLight", new Vector3(side, 3.2f, Range(-half * 0.5f, half * 0.5f)),
                               _rng.NextDouble() < 0.5 ? new Color(0.45f, 0.55f, 1f) : new Color(1f, 0.6f, 0.3f), 4f, 9f);
        if (_rng.NextDouble() < 0.35 && Application.isPlaying) light.gameObject.AddComponent<LightFlicker>();
    }

    void BuildPark(Transform block, Vector3 c, bool arch = false)
    {
        var p = new GameObject("Park").transform;
        p.SetParent(block, false);
        p.localPosition = c + Vector3.up * sidewalkHeight;
        float hx = _bs.x * 0.5f, hz = _bs.y * 0.5f;
        Material grass = Mat(Theme.grassColor, 0.15f), path = Mat(Theme.sidewalkColor * 0.9f, 0.3f);
        Material foliage = Mat(Theme.grassColor * 0.7f, 0.1f), bark = Mat(new Color(0.14f, 0.09f, 0.06f), 0.1f);

        Box("Grass", p, new Vector3(0f, 0.02f, 0f), new Vector3(_bs.x, 0.04f, _bs.y), grass);
        Box("Path", p, new Vector3(0f, 0.025f, 0f), new Vector3(2.4f, 0.05f, _bs.y), path);
        Box("Path", p, new Vector3(0f, 0.025f, 0f), new Vector3(_bs.x, 0.05f, 2.4f), path);

        // Hedges along the edges, open where the paths come in.
        foreach (var n in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
        {
            Vector3 t = Vector3.Cross(Vector3.up, n);
            float hn = HalfAlong(n), ht = HalfAcross(n);
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 mid = n * (hn - 0.35f) + t * s * (ht + 1.5f) * 0.5f;
                Vector3 size = new Vector3(Mathf.Abs(t.x) * (ht - 1.5f) + Mathf.Abs(n.x) * 0.7f, 0.9f, Mathf.Abs(t.z) * (ht - 1.5f) + Mathf.Abs(n.z) * 0.7f);
                Box("Hedge", p, mid + Vector3.up * 0.45f, size, foliage);
            }
        }

        bool fountain = _rng.NextDouble() < 0.5;
        if (arch)
        {
            ParkArch(p, hz);
            // The square's fountain sits in front of the arch.
            if (fountain && hz > 11f) ParkFountain(p, new Vector3(0f, 0f, -hz * 0.5f));
        }
        else if (fountain) ParkFountain(p, Vector3.zero);

        // Reserve the footprint before adding secondary park furniture.
        var parkSpace = new List<(Vector3 at,float radius)>();
        if (fountain && (!arch || hz>11f)) parkSpace.Add((arch ? Vector3.back*hz*.5f : Vector3.zero,2.55f));
        bool ParkRoom(Vector3 at,float radius)
        {
            foreach (var obstacle in parkSpace)
                if ((at-obstacle.at).sqrMagnitude < Mathf.Pow(radius+obstacle.radius,2)) return false;
            parkSpace.Add((at,radius));
            return true;
        }
        int trees = 4 + _rng.Next(4);

        for (int i = 0; i < trees; i++)
        {
            Vector3 at = new Vector3(Range(2.5f, hx - 2f) * (_rng.NextDouble() < 0.5 ? -1 : 1), 0.04f, Range(2.5f, hz - 2f) * (_rng.NextDouble() < 0.5 ? -1 : 1));
            if (arch && Mathf.Abs(at.x) < 6f && Mathf.Abs(at.z) < 3f) at.x = Mathf.Sign(at.x + 0.01f) * 6.5f;   // clear of the arch
            float s = Range(0.85f, 1.25f);
            if (!ParkRoom(at,.48f)) continue;
            float yaw = Mathf.Repeat(at.x * 37f + at.z * 101f, 360f); // varied but deterministic, no RNG draw
            Occupy(p, at);
            var tree = Model("Tree", p, at, Quaternion.Euler(0f, yaw, 0f), slot => slot == "Foliage" ? foliage : bark, s);
            if (tree != null) Capsule(tree, new Vector3(0f, 1.5f, 0f), 0.2f, 3f);
            else
            {
                Prim(PrimitiveType.Cylinder, "Trunk", p, at + Vector3.up * 1.5f * s, new Vector3(0.35f, 1.5f * s, 0.35f), bark);
                Prim(PrimitiveType.Sphere, "Canopy", p, at + Vector3.up * 3.9f * s, new Vector3(3f, 2.6f, 3f) * s, foliage, false);
            }
        }

        int mounds = _rng.Next(3);
        for (int i = 0; i < mounds; i++)
        {
            Vector3 at = new Vector3(Range(3f, hx - 3f) * (_rng.NextDouble() < 0.5 ? -1 : 1), 0f, Range(3f, hz - 3f) * (_rng.NextDouble() < 0.5 ? -1 : 1));
            var size = new Vector3(Range(3f, 5f), Range(0.6f, 1f), Range(3f, 5f));
            if (!ParkRoom(at,Mathf.Max(size.x,size.z)*.5f)) continue;
            Occupy(p, at);
            var m = Prim(PrimitiveType.Sphere, "Mound", p, at, size, grass, false);
            m.AddComponent<MeshCollider>();
        }

        Material wood = Mat(new Color(0.33f, 0.21f, 0.12f), 0.2f);
        foreach (var n in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
        {
            if (_rng.NextDouble() < 0.4) continue;
            Vector3 t = Vector3.Cross(Vector3.up, n);
            var seat = n * Range(5f, Mathf.Max(5.1f, HalfAlong(n) - 3f)) + t * 1.9f;
            if (!ParkRoom(seat,1f)) continue;
            var b = new GameObject("Bench").transform;
            b.SetParent(p, false);
            b.localPosition = seat;
            b.localRotation = Quaternion.LookRotation(-t);
            Material iron = Mat(new Color(0.06f, 0.06f, 0.065f), 0.45f);
            Occupy(b, Vector3.zero);
            var bench = Model("Bench", b, Vector3.zero, Quaternion.identity, slot => slot == "Wood" ? wood : iron);
            if (bench != null)
            {
                Box(bench, new Vector3(0f, 0.24f, 0f), new Vector3(1.8f, 0.48f, 0.5f));
                Box(bench, new Vector3(0f, 0.72f, -0.25f), new Vector3(1.8f, 0.4f, 0.08f));
            }
            else
            {
                Box("Seat", b, new Vector3(0f, 0.45f, 0f), new Vector3(1.8f, 0.08f, 0.5f), wood);
                Box("Back", b, new Vector3(0f, 0.78f, -0.22f), new Vector3(1.8f, 0.45f, 0.06f), wood);
            }
        }

        foreach (var at in new[] { new Vector3(1.6f, 0f, hz * 0.5f + (arch ? 2f : 0f)), new Vector3(-1.6f, 0f, -hz * 0.5f - (arch ? 2f : 0f)) })
        {
            Material post = Mat(new Color(0.08f, 0.08f, 0.08f), 0.5f), globe = Mat(Theme.lampColor, 0.5f, Theme.lampColor * 3f);
            if (!ParkRoom(at,.24f)) continue;
            Occupy(p, at);
            var lamp = Model("ParkLamp", p, at, Quaternion.identity, slot => slot == "Bulb" ? globe : post);
            if (lamp != null) Capsule(lamp, new Vector3(0f, 1.9f, 0f), 0.12f, 3.8f);
            else
            {
                Prim(PrimitiveType.Cylinder, "ParkLampPost", p, at + Vector3.up * 1.8f, new Vector3(0.12f, 1.8f, 0.12f), post);
                Prim(PrimitiveType.Sphere, "ParkLampGlobe", p, at + Vector3.up * 3.75f, Vector3.one * 0.45f, globe, false);
            }
            PointLight(p, "ParkLampLight", at + Vector3.up * 3.5f, Theme.lampColor, 10f, 11f);
            CityLook.LampCone(p, at + Vector3.up * 3.4f, 3.4f, Theme.lampColor, Theme.lampCones * 0.8f);
        }
    }

    // ─────────────────────────── street furniture ───────────────────────────

    readonly List<(Transform parent, Vector3 at, Vector3 normal)> _lamps = new();

    bool ApproachClear(Vector3 p)
    {
        foreach (var lot in _lots)
        {
            if (float.IsNaN(lot.doorX)) continue;
            var d = lot.row.InverseTransformPoint(_root.TransformPoint(p));
            if (Mathf.Abs(d.x-lot.doorX)<1.1f && d.z>=0 && d.z<sidewalkWidth+.1f) return false;
        }
        foreach (var b in _layoutBlocks)
        {
            if (!b.hasAlley && b.kind != CityLayout.BlockKind.Park) continue;
            var d = p-b.center;
            if (Mathf.Abs(d.x) < 1.1f && Mathf.Abs(d.z)<b.size.y*.5f+sidewalkWidth ||
                Mathf.Abs(d.z) < 1.1f && Mathf.Abs(d.x)<b.size.x*.5f+sidewalkWidth) return false;
        }
        return true;
    }

    void BlockLamps(Transform block, Vector3 c, int parity)
    {
        var dirs = new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        for (int i = 0; i < 4; i++)
        {
            Vector3 n = dirs[i], t = Vector3.Cross(Vector3.up, n);
            float hn = HalfAlong(n), ht = HalfAcross(n);
            int count = ht > 17f ? 2 : 1;   // long sides get two lamps
            for (int k = 0; k < count; k++)
            {
                float along = count == 1 ? ((i + parity) % 2 == 0 ? 1f : -1f) * ht * 0.5f : (k == 0 ? -1f : 1f) * ht * 0.55f;
                Vector3 basePos = c + n * (hn + sidewalkWidth - 0.45f) + t * along + Vector3.up * sidewalkHeight;
                _lamps.Add((block,basePos,n));
                _occupied.Add(_root.TransformPoint(basePos));
            }
        }
    }

    void StreetLamp(Transform block, Vector3 at, Vector3 outward)
    {
        var parent = new GameObject("LampUnit").transform;   // pole, light and cone turn together
        parent.SetParent(block, false);
        parent.localPosition = at;
        Vector3 basePos = Vector3.zero;
        Material pole = Mat(new Color(0.08f, 0.08f, 0.09f), 0.5f), bulb = Mat(Theme.lampColor, 0.5f, Theme.lampColor * 4f);
        var model = Model("StreetLamp", parent, basePos, Quaternion.LookRotation(outward), slot => slot == "Bulb" ? bulb : pole);
        if (model != null) Capsule(model, new Vector3(0f, 3f, 0f), 0.16f, 6f);
        else
        {
            Prim(PrimitiveType.Cylinder, "LampPole", parent, basePos + Vector3.up * 3f, new Vector3(0.16f, 3f, 0.16f), pole);
            Box("LampArm", parent, basePos + outward * 0.9f + Vector3.up * 5.95f, AlongSize(outward, 1.8f, 0.1f, 0.12f), pole, false);
            Box("LampHead", parent, basePos + outward * 1.8f + Vector3.up * 5.85f, AlongSize(outward, 0.6f, 0.14f, 0.32f), pole, false);
            Box("LampBulb", parent, basePos + outward * 1.8f + Vector3.up * 5.77f, AlongSize(outward, 0.5f, 0.03f, 0.24f), bulb, false);
        }
        var go = new GameObject("LampLight");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = basePos + outward * 1.8f + Vector3.up * 5.65f;
        go.transform.localRotation = Quaternion.LookRotation(Vector3.down + outward * 0.25f, outward);
        var l = go.AddComponent<Light>();
        l.type = LightType.Spot;
        l.color = Theme.lampColor;
        l.intensity = Theme.lampIntensity;
        l.range = 18f;
        l.spotAngle = 115f;
        l.innerSpotAngle = 60f;
        l.shadows = LightShadows.None;
        CityLook.LampCone(parent, go.transform.localPosition, 5.65f + sidewalkHeight, Theme.lampColor, Theme.lampCones);
        _count++;
    }

    /// <summary>Box size with its long side along a horizontal axis direction.</summary>
    static Vector3 AlongSize(Vector3 dir, float along, float height, float across) =>
        Mathf.Abs(dir.x) > 0.5f ? new Vector3(along, height, across) : new Vector3(across, height, along);

    void BlockSideProps(Transform parent, Vector3 c, Vector3 spawnCenter)
    {
        foreach (var n in new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left })
        {
            Vector3 t = Vector3.Cross(Vector3.up, n);
            if (_rng.NextDouble() < Theme.parkedCarChance)
            {
                Vector3 at = c + n * (HalfAlong(n) + sidewalkWidth + 1.15f) + t * Range(-HalfAcross(n) * 0.7f, HalfAcross(n) * 0.7f);
                if ((at - spawnCenter).magnitude > 9f && !OnClosedStreet(at))
                    Car(parent, at, Quaternion.LookRotation(_rng.NextDouble() < 0.5 ? t : -t), Theme.carColors[_rng.Next(Theme.carColors.Length)]);
            }
            int bits = _rng.Next(3);
            for (int i = 0; i < bits; i++)
            {
                Vector3 at = c + n * (HalfAlong(n) + sidewalkWidth - 0.55f) + t * Range(-HalfAcross(n) * 0.9f, HalfAcross(n) * 0.9f) + Vector3.up * sidewalkHeight;
                if (!Free(at, 1.6f)) continue;
                bool bin = _rng.NextDouble() < 0.7;
                Vector3 w = _root.TransformPoint(at);
                _occupied.Add(w);
                if (!ApproachClear(at) || _layoutOccupied.Exists(o => (o-w).sqrMagnitude<1f)) continue;
                if (bin) Bin(parent, at);
                else Hydrant(parent, at);
            }
        }
    }

    bool Free(Vector3 localPos, float radius)
    {
        Vector3 w = _root.TransformPoint(localPos);
        foreach (var o in _occupied) if ((o - w).sqrMagnitude < radius * radius) return false;
        return true;
    }

    void Taxi(Transform parent, Vector3 spawnCenter, Vector3 inward)
    {
        Vector3 across = Vector3.Cross(Vector3.up, inward);
        Vector3 at = spawnCenter - inward * (HalfRoad - 1.15f) + across * 10f; // beyond the zebra crossing, including the rear bumper
        float roof = Car(parent, at, Quaternion.LookRotation(-across), new Color(0.85f, 0.65f, 0.08f), true);
        if (roof > 0f) Box("TaxiSign", parent, at + Vector3.up * (roof + 0.1f), new Vector3(0.5f, 0.2f, 0.25f), Mat(new Color(1f, 0.9f, 0.5f), 0.5f, new Color(2f, 1.6f, 0.6f)), false);
    }

    /// <summary>Places a parked car (nose toward +z of <paramref name="rot"/>) and returns its roof height.</summary>
    float Car(Transform parent, Vector3 at, Quaternion rot, Color paint, bool taxi = false)
    {
        Material body = Mat(paint, 0.75f), glass = Mat(new Color(0.04f, 0.05f, 0.07f), 0.95f), tire = Mat(new Color(0.03f, 0.03f, 0.03f), 0.2f);
        Material tail = Mat(new Color(0.3f, 0.02f, 0.02f), 0.8f, new Color(0.8f, 0.05f, 0.05f));
        string kind = CarModel(taxi, Hash01(at));
        if (!HasModel(kind)) kind = "Car";
        if (HasModel(kind))
        {
            Material trim = Mat(new Color(0.02f, 0.02f, 0.022f), 0.4f), chrome = Mat(new Color(0.45f, 0.46f, 0.48f), 0.85f);
            Material head = Mat(new Color(0.8f, 0.78f, 0.7f), 0.9f, new Color(0.6f, 0.58f, 0.5f)), plate = Mat(new Color(0.7f, 0.7f, 0.65f), 0.3f);
            var model = Model(kind, parent, at, rot, slot => slot switch
            {
                "Paint" => body, "Glass" => glass, "Tire" => tire, "TailLight" => tail,
                "HeadLight" => head, "Chrome" => chrome, "Plate" => plate, _ => trim,
            });
            model.name = "ParkedCar";
            Box(model, new Vector3(0f, 0.6f, 0f), new Vector3(1.8f, 0.7f, 4.3f));
            Box(model, new Vector3(0f, 1.2f, -0.2f), new Vector3(1.5f, 0.55f, 2.1f));
            if (kind.EndsWith("Van")) Box(model, new Vector3(0f, 1.5f, -1f), new Vector3(1.7f, .9f, 2.1f));
            return kind == "Car" ? 1.48f : 0f;   // 0: the taxi model has its own roof light
        }
        var c = new GameObject("ParkedCar").transform;
        c.SetParent(parent, false);
        c.localPosition = at;
        c.localRotation = rot;
        Box("Body", c, new Vector3(0f, 0.56f, 0f), new Vector3(1.8f, 0.76f, 4.3f), body);
        Box("Cabin", c, new Vector3(0f, 1.24f, -0.25f), new Vector3(1.6f, 0.6f, 2.3f), glass);
        Box("TailLights", c, new Vector3(0f, 0.75f, -2.16f), new Vector3(1.5f, 0.12f, 0.03f), tail, false);
        foreach (var w in new[] { new Vector3(-0.86f, 0.31f, 1.4f), new Vector3(0.86f, 0.31f, 1.4f), new Vector3(-0.86f, 0.31f, -1.4f), new Vector3(0.86f, 0.31f, -1.4f) })
            Prim(PrimitiveType.Cylinder, "Wheel", c, w, new Vector3(0.62f, 0.11f, 0.62f), tire, false, Quaternion.Euler(0f, 0f, 90f));
        return 1.54f;
    }

    void Bin(Transform parent, Vector3 at)
    {
        Material metal = Mat(new Color(0.16f, 0.17f, 0.18f), 0.6f);
        if (HasModel("Bin"))
        {
            Material green = Mat(new Color(0.05f, 0.12f, 0.07f), 0.45f), dark = Mat(new Color(0.02f, 0.02f, 0.022f), 0.3f);
            var bin = Model("Bin", parent, at, Quaternion.Euler(0f, Mathf.Repeat(at.x * 41f + at.z * 67f, 360f), 0f),
                slot => slot == "Plastic" ? green : slot == "Trim" ? dark : metal);
            Capsule(bin, new Vector3(0f, 0.5f, 0f), 0.33f, 1f);
            return;
        }
        Prim(PrimitiveType.Cylinder, "Bin", parent, at + Vector3.up * 0.45f, new Vector3(0.6f, 0.45f, 0.6f), metal);
        Prim(PrimitiveType.Cylinder, "BinLid", parent, at + Vector3.up * 0.92f, new Vector3(0.66f, 0.03f, 0.66f), metal, false);
    }

    void Hydrant(Transform parent, Vector3 at)
    {
        Material red = Mat(new Color(0.55f, 0.05f, 0.04f), 0.5f);
        if (HasModel("Hydrant"))
        {
            var h = Model("Hydrant", parent, at, Quaternion.Euler(0f, Mathf.Repeat(at.x * 53f + at.z * 29f, 360f), 0f),
                slot => slot == "Chrome" ? Mat(new Color(0.45f, 0.46f, 0.48f), 0.85f) : red);
            Capsule(h, new Vector3(0f, 0.39f, 0f), 0.17f, 0.78f);
            return;
        }
        Prim(PrimitiveType.Cylinder, "Hydrant", parent, at + Vector3.up * 0.35f, new Vector3(0.3f, 0.35f, 0.3f), red);
        Prim(PrimitiveType.Sphere, "HydrantCap", parent, at + Vector3.up * 0.72f, Vector3.one * 0.3f, red, false);
    }

    /// <summary>
    /// Every street is one-way with a single driving lane and parking on both sides, so that's what the paint says: two
    /// edge lines, a stop line behind the zebra crossing and an arrow. (Directions and stop line come from TrafficSystem.)
    /// </summary>
    void LaneMarkings(Transform parent, float maxX, float maxZ)
    {
        const float half = 1.65f;                    // between the cars driving and the cars parked
        Material paint = Mat(new Color(0.55f, 0.52f, 0.4f), 0.4f);
        for (int axis = 0; axis < 2; axis++)
        {
            var lines = axis == 0 ? _zs : _xs;       // the streets, and the lines that cross them
            var cross = axis == 0 ? _xs : _zs;
            Vector3 along = axis == 0 ? Vector3.right : Vector3.forward, across = axis == 0 ? Vector3.forward : Vector3.right;
            for (int n = 0; n < lines.Length; n++)
            {
                Vector3 way = TrafficSystem.Forward(axis, n, lines.Length - 1) ? along : -along;
                float mid = lines[n] + (n == 0 ? .4f : n == lines.Length - 1 ? -.4f : 0f);   // ring lanes sit a little inward
                for (int k = 0; k + 1 < cross.Length; k++)
                {
                    float a = cross[k] + HalfRoad + TrafficSystem.StopLine, b = cross[k + 1] - HalfRoad - TrafficSystem.StopLine;
                    Vector3 c = along * ((a + b) * .5f) + across * mid + Vector3.up * .005f;
                    if (b - a < 3f || OnClosedStreet(along * ((a + b) * .5f) + across * lines[n])) continue;
                    foreach (float side in new[] { -half, half })
                        Box("Lane", parent, c + across * side, along * (b - a) + across * .12f + Vector3.up * .01f, paint, false);
                    Box("Lane", parent, c + way * ((b - a) * .5f), along * .35f + across * (2f * half) + Vector3.up * .01f, paint, false);
                    Vector3 tip = c - way * ((b - a) * .5f - 4f);   // just after the junction, where you decide to turn in
                    Quaternion rot = Quaternion.LookRotation(way);
                    Box("Lane", parent, tip - way * .9f, new Vector3(.16f, .01f, 1.8f), paint, false).transform.localRotation = rot;
                    foreach (int s in new[] { -1, 1 })
                        Box("Lane", parent, tip + rot * new Vector3(s * .3f, .001f, -.3f), new Vector3(.16f, .01f, .95f), paint, false).transform.localRotation = rot * Quaternion.Euler(0f, -45f * s, 0f);
                }
            }
        }
    }

    // ─────────────────────────── primitives ───────────────────────────

    float Range(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

    string[] Shuffled(string[] src)
    {
        var a = (src != null && src.Length > 0) ? (string[])src.Clone() : new[] { "BAR" };
        for (int i = a.Length - 1; i > 0; i--) { int j = _rng.Next(i + 1); (a[i], a[j]) = (a[j], a[i]); }
        return a;
    }

    Transform Group(string name, Transform parent = null)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent != null ? parent : _root, false);
        return t;
    }

    GameObject BoxMinMax(string name, Transform p, float x0, float x1, float y0, float y1, float z0, float z1, Material m, bool collider = true) =>
        Box(name, p, new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, y1 - y0, z1 - z0), m, collider);

    GameObject Box(string name, Transform p, Vector3 center, Vector3 size, Material m, bool collider = true) =>
        Prim(PrimitiveType.Cube, name, p, center, size, m, collider);

    GameObject Prim(PrimitiveType type, string name, Transform p, Vector3 pos, Vector3 scale, Material m, bool collider = true, Quaternion? rot = null)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(p, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot ?? Quaternion.identity;
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = collider ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        var col = go.GetComponent<Collider>();
        if (!collider) DestroyCollider(col);
        else if (type == PrimitiveType.Cylinder && scale.y * 2f < Mathf.Max(scale.x, scale.z))
        {
            DestroyCollider(col); // squat cylinders: a capsule would be a ball
            go.AddComponent<MeshCollider>().convex = true;
        }
        _static.Add(go);
        _count++;
        return go;
    }

    // ─────────────────────────── model props (Blender, Resources/CityProps) ───────────────────────────

    bool HasModel(string name) => LoadModel(name) != null;

    readonly HashSet<GameObject> _ownCollision = new();

    CityPropLibrary.Prop LoadModel(string name)
    {
        if (!useModelProps) return null;
        if (!_propModels.TryGetValue(name, out var prefab))
            _propModels[name] = prefab = CityPropLibrary.Load(name, propsFolder);
        return prefab;
    }

    /// <summary>
    /// Instantiates a prop model, or returns null if it isn't available (callers fall back to primitives).
    /// Unless opted into the library, each material slot is swapped by name (Paint, Metal, Bulb, ...) for one of our runtime materials,
    /// so themes and per-car paint work. Visual only: never draws from the RNG.
    /// </summary>
    GameObject Model(string name, Transform p, Vector3 pos, Quaternion rot, System.Func<string, Material> slotMaterial, float scale = 1f)
    {
        var prefab = LoadModel(name);
        if (prefab == null) return null;
        var go = Instantiate(prefab.prefab, p, false);
        go.name = name;
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = (prefab.Authored ? go.transform.localScale : Vector3.one) * scale;
        if (prefab.OwnsCollision) _ownCollision.Add(go);
        foreach (var r in go.GetComponentsInChildren<Renderer>(prefab.Authored))
        {
            var mesh = r.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            bool worn = mesh != null && mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color);
            prefab.Apply(r, slot => worn ? Worn(slotMaterial(slot), slot) : slotMaterial(slot));
            if (!prefab.Authored) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (prefab.Authored && !prefab.Individual) _static.Add(r.gameObject);
        }
        if (!prefab.Authored) _static.Add(go);
        _count++;
        return go;
    }

    // ─────────────────────────── building kit (Resources/CityProps/Building) ───────────────────────────

    class KitPart
    {
        public CityPropLibrary.Prop prop;
        public readonly List<KitSurface> surfaces = new();
    }

    struct KitSurface
    {
        public Mesh mesh;
        public int index;
        public Material original;
        public string slot;
        public Matrix4x4 local;
    }

    KitPart Kit(string name)
    {
        if (!useModelProps) return null;
        if (_kit.TryGetValue(name, out var part)) return part;
        string key = (name.StartsWith("Int_") ? "Interior/" : "Building/") + name;
        var prop = CityPropLibrary.Load(key, propsFolder);
        if (prop == null) return _kit[name] = null;
        part = new KitPart { prop = prop };
        if (prop.Individual) return _kit[name] = part;
        var root = prop.prefab.transform;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            var mr = mf.GetComponent<MeshRenderer>();
            var mesh = mf.sharedMesh;
            if (mesh == null || mr == null || !mr.enabled) continue;
            var mats = mr.sharedMaterials;
            var local = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            if (prop.Authored) local = Matrix4x4.Scale(root.localScale) * local;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                var mat = mats.Length == 0 ? null : mats[Mathf.Min(i, mats.Length - 1)];
                part.surfaces.Add(new KitSurface { mesh = mesh, index = i, original = mat,
                    slot = CityPropLibrary.Slot(mat), local = local });
            }
            if (!prop.Authored) break; // Legacy kit exports use only their first mesh.
        }
        return _kit[name] = part.surfaces.Count > 0 ? part : null;
    }

    // Return true only when a separate prefab supplies its own collision.
    bool KitAt(Transform space, string name, Vector3 pos, Face face, Vector3 scale, System.Func<string, Material> slot) =>
        KitAt(space, name, pos, FaceRot(face), scale, slot);

    bool KitAt(Transform space, string name, Vector3 pos, Quaternion rot, Vector3 scale, System.Func<string, Material> slot)
    {
        var k = Kit(name);
        if (k == null) return false;
        AddKit(space, k, Matrix4x4.TRS(pos, rot, scale), slot);
        if (name is "Int_PBarrelTable" or "Int_PPoolTable") _tables.Add((space, pos, name == "Int_PPoolTable"));
        return k.prop.OwnsCollision;
    }

    /// <summary>Queues a kit mesh in <paramref name="space"/>'s local frame; FlushBatches merges each (space, material) into one mesh.</summary>
    /// <remarks>With <paramref name="glassData"/>, the "Glass" submesh is merged separately and every vertex gets that colour (the interior shader's per-window seed/mode).</remarks>
    void AddKit(Transform space, KitPart k, Matrix4x4 m, System.Func<string, Material> slot, Color? glassData = null)
    {
        if (k.prop.Individual)
        {
            var go = Instantiate(k.prop.prefab, space, false);
            go.transform.localPosition = m.GetColumn(3);
            go.transform.localRotation = m.rotation;
            go.transform.localScale = Vector3.Scale(go.transform.localScale, m.lossyScale);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) k.prop.Apply(r, slot);
            _count++;
            return;
        }
        if (!_batches.TryGetValue(space, out var byMat)) _batches[space] = byMat = new();
        foreach (var surface in k.surfaces)
        {
            var mat = k.prop.Resolve(surface.original, surface.slot, slot);
            if (mat == null) continue;
            if (surface.mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color)) mat = Worn(mat, surface.slot);
            if (glassData.HasValue && surface.slot == "Glass" && k.prop.Procedural(surface.slot))
            {
                if (!_glass.TryGetValue(space, out var gl)) _glass[space] = gl = new List<GlassPiece>();
                gl.Add(new GlassPiece { mesh = surface.mesh, sub = surface.index, m = m * surface.local, local = surface.local, data = glassData.Value, mat = mat });
                continue;
            }
            if (!byMat.TryGetValue(mat, out var list)) byMat[mat] = list = new List<CombineInstance>();
            list.Add(new CombineInstance { mesh = surface.mesh, subMeshIndex = surface.index, transform = m * surface.local });
        }
    }

    struct GlassPiece { public Mesh mesh; public int sub; public Matrix4x4 m, local; public Color data; public Material mat; }
    class SubMeshData { public Vector3[] v, n; public Vector2[] uv; public int[] tris; }
    readonly Dictionary<Transform, List<GlassPiece>> _glass = new();
    readonly Dictionary<(Mesh, int), SubMeshData> _subCache = new();

    /// <summary>One submesh as its own compact vertex arrays (cached per kit mesh).</summary>
    SubMeshData Sub(Mesh mesh, int sub)
    {
        if (_subCache.TryGetValue((mesh, sub), out var d)) return d;
        var idx = mesh.GetIndices(sub);
        Vector3[] v = mesh.vertices, n = mesh.normals; Vector2[] uv = mesh.uv;
        var map = new Dictionary<int, int>(); var vv = new List<Vector3>(); var nn = new List<Vector3>(); var uu = new List<Vector2>();
        var tris = new int[idx.Length];
        for (int i = 0; i < idx.Length; i++)
        {
            if (!map.TryGetValue(idx[i], out int j))
            {
                j = map[idx[i]] = vv.Count;
                vv.Add(v[idx[i]]); nn.Add(n.Length > 0 ? n[idx[i]] : Vector3.forward); uu.Add(uv.Length > 0 ? uv[idx[i]] : Vector2.zero);
            }
            tris[i] = j;
        }
        return _subCache[(mesh, sub)] = new SubMeshData { v = vv.ToArray(), n = nn.ToArray(), uv = uu.ToArray(), tris = tris };
    }

    /// <summary>Merges each row's window glass into one mesh, with the per-window data in the vertex colours.</summary>
    void FlushGlass()
    {
        foreach (var space in _glass)
        {
            var pieces = space.Value;
            if (pieces.Count == 0) continue;
            var at = new List<Vector3>(); var face = new List<Vector3>(); var pane = new List<Vector3>();   // the room shader works in metres
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var cols = new List<Color>(); var tris = new List<int>();
            foreach (var g0 in pieces)
            {
                var g = g0;
                g.m = BentKit(space.Key, g.m);
                var d = Sub(g.mesh, g.sub);
                int b = verts.Count;
                Vector3 to = space.Key.TransformDirection((g.m * g.local.inverse).MultiplyVector(Vector3.forward)); to.y = 0f; to.Normalize();
                float half = 0f, low = float.MaxValue, high = 0f;
                foreach (var p in d.v) { var q = g.local.MultiplyPoint3x4(p); half = Mathf.Max(half, Mathf.Abs(q.x)); low = Mathf.Min(low, q.y); high = Mathf.Max(high, q.y); }
                for (int i = 0; i < d.v.Length; i++)
                {
                    at.Add(g.local.MultiplyPoint3x4(d.v[i])); face.Add(to); pane.Add(new Vector3(half, low, high));
                    verts.Add(g.m.MultiplyPoint3x4(d.v[i]));
                    norms.Add(g.m.MultiplyVector(d.n[i]).normalized);
                    uvs.Add(d.uv[i]);
                    cols.Add(g.data);
                }
                foreach (int t in d.tris) tris.Add(b + t);
            }
            var mesh = new Mesh { name = "Kit_WindowGlass", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetUVs(1, at); mesh.SetUVs(2, face); mesh.SetUVs(3, pane); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            _meshes.Add(mesh);
            var go = new GameObject(mesh.name);
            go.transform.SetParent(space.Key, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = pieces[0].mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _static.Add(go);
            _count++;
        }
        _glass.Clear();
    }

    void FlushBatches()
    {
        FlushGlass();
        foreach (var space in _batches)
        foreach (var byMat in space.Value)
        {
            var mesh = new Mesh { name = "Kit_" + byMat.Key.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            var parts = byMat.Value.ToArray();
            for (int i = 0; i < parts.Length; i++) parts[i].transform = BentKit(space.Key, parts[i].transform);
            mesh.CombineMeshes(parts, true, true);
            _meshes.Add(mesh);
            var go = new GameObject(mesh.name);
            go.transform.SetParent(space.Key, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = byMat.Key;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // flat facade details: shadows cost more than they show
            _static.Add(go);
            _count++;
        }
        _batches.Clear();
    }

    Texture2D Tex(string name)
    {
        if (string.IsNullOrEmpty(name) || !useModelProps) return null;
        if (!_textures.TryGetValue(name, out var t)) _textures[name] = t = Resources.Load<Texture2D>($"{propsFolder}/Textures/{name}");
        return t;
    }

    void Capsule(GameObject go, Vector3 center, float radius, float height)
    {
        if (_ownCollision.Contains(go)) return;
        var c = go.AddComponent<CapsuleCollider>();
        c.center = center; c.radius = radius; c.height = height;
    }

    void Box(GameObject go, Vector3 center, Vector3 size)
    {
        if (_ownCollision.Contains(go)) return;
        var c = go.AddComponent<BoxCollider>();
        c.center = center; c.size = size;
    }

    static void DestroyCollider(Collider c)
    {
        if (c == null) return;
        if (Application.isPlaying) { c.enabled = false; Destroy(c); }
        else DestroyImmediate(c);
    }

    Light PointLight(Transform p, string name, Vector3 pos, Color color, float intensity, float range)
    {
        var go = new GameObject(name);
        go.transform.SetParent(p, false);
        go.transform.localPosition = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        _count++;
        return l;
    }

    /// <param name="tex">Optional tiling texture in Resources/CityProps/Textures (greyscale, tinted by baseColor), with a "_N" normal map.</param>
    /// <param name="tile">Metres covered by one texture tile (meshes using it have UVs in metres).</param>
    /// <param name="vertexPaint">The mesh is one of the painted models: its vertices shade the colour and say where edges are worn.</param>
    Material Mat(Color baseColor, float smoothness, Color? emission = null, string tex = null, float tile = 1f, bool vertexPaint = false)
    {
        bool painted = useModelProps && PaintedLook.Available;
        // Hand-painted walls: every brick and patch has its own tone, multiplied by the facade colour.
        float gain = 1f;
        if (painted && WallPaint.TryGetValue(tex ?? "", out var wall)) (tex, gain) = wall;
        bool isWall = gain > 1f;
        Texture2D albedo = Tex(tex);
        // Flat look without the painted shader: wall textures keep only their relief, colour is flat, surface matte.
        bool flat = !painted && albedo != null && Theme != null && Theme.flatLook && tex != "Tex_WoodFloor" && tex != "Tex_DiveWalnut";
        if (flat || isWall) smoothness = Mathf.Min(smoothness, 0.15f);
        string key = $"{baseColor}{smoothness}{emission}{(albedo != null ? tex + tile : "")}{flat}{vertexPaint}";
        if (_mats.TryGetValue(key, out var m) && m != null) return m;
        float patch = emission.HasValue ? .15f : smoothness > .85f ? .2f : isWall ? .35f : .5f;
        m = PaintedLook.Make("City_" + _mats.Count, baseColor, smoothness, emission, patch, vertexPaint: vertexPaint, grime: isWall ? .6f : 0f);
        if (albedo != null)
        {
            if (!flat) m.SetTexture("_BaseMap", albedo);
            if (painted) m.SetFloat("_MapGain", gain);
            m.SetTextureScale("_BaseMap", Vector2.one / tile);   // also tiles the normal map
            var normal = Tex(tex + "_N");
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", flat ? Theme.wallRelief : isWall ? .8f : 1f);
                m.EnableKeyword("_NORMALMAP");
            }
        }
        _mats[key] = m;
        return m;
    }

    // Wall texture → its painted version and the gain that brings its average back to the facade colour.
    static readonly Dictionary<string, (string tex, float gain)> WallPaint = new()
    {
        ["Tex_Brick"] = ("Tex_PaintBrick", 3.8f), ["Tex_Concrete"] = ("Tex_PaintConcrete", 3.6f), ["Tex_Plaster"] = ("Tex_PaintPlaster", 3.4f),
    };
}
