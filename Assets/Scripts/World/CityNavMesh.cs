using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A walkable NavMesh of the generated city (sidewalks, roads, plazas, parks, the meeting bar), baked at runtime
/// in the background after each city is built. Added to Managers by PedestrianSystem.
///
/// Ownership: local on every machine, nothing synced. Every machine bakes the same city from the same colliders,
/// so paths agree; the host still corrects pedestrians that walk off their loop (PedestrianNet).
///
/// Baked from physics colliders under the city root, without anything that moves (colliders with a rigidbody:
/// traffic, props, people, players) or triggers, and only up to <see cref="maxHeight"/> above the street so the
/// skyline costs nothing. Agent: one pedestrian (radius 0.3, height 1.8, steps up a curb).
/// </summary>
public class CityNavMesh : MonoBehaviour
{
    [SerializeField] private float agentRadius = 0.3f;
    [SerializeField] private float agentHeight = 1.8f;
    [SerializeField] private float agentClimb = 0.4f;
    [Tooltip("Voxel size (m). Smaller = more accurate around props but slower to bake.")]
    [SerializeField] private float voxelSize = 0.15f;
    [Tooltip("Only geometry up to this height above the city root is baked (m).")]
    [SerializeField] private float maxHeight = 10f;

    public static CityNavMesh Instance { get; private set; }
    /// <summary>True once the current city's NavMesh is baked.</summary>
    public static bool Ready => Instance != null && Instance._ready;
    /// <summary>Seconds the last bake took, start to finish (it runs in the background) / collecting sources.</summary>
    public float LastBakeSeconds { get; private set; }
    public float LastCollectSeconds { get; private set; }
    public int LastSourceCount { get; private set; }

    CityLayout _pending;
    NavMeshData _data;
    NavMeshDataInstance _instance;
    AsyncOperation _op;
    float _bakeStart;
    bool _ready;
    readonly List<NavMeshBuildSource> _sources = new();
    readonly List<NavMeshBuildMarkup> _markups = new();

    void Awake() => Instance = this;
    void OnEnable() => CityLayout.Built += OnBuilt;
    void OnDisable() { CityLayout.Built -= OnBuilt; Clear(); }
    void OnDestroy() { if (Instance == this) Instance = null; }

    void OnBuilt(CityLayout L) => _pending = L;   // bake next frame, after the dressing has gone in

    void Update()
    {
        if (_pending != null) { var L = _pending; _pending = null; Bake(L); }
        if (_op != null && _op.isDone)
        {
            _op = null;
            _ready = true;
            LastBakeSeconds = Time.realtimeSinceStartup - _bakeStart;
            Debug.Log($"CityNavMesh: baked in {LastBakeSeconds:0.00} s ({LastSourceCount} sources, collected in {LastCollectSeconds * 1000f:0} ms)");
        }
        var city = CityGenerator.Instance;
        if ((_ready || _op != null) && (city == null || !city.HasCity)) Clear();
    }

    /// <summary>The city is about to go: a bake still reading its meshes in the background has to stop first.</summary>
    public static void CityGoing() { if (Instance != null) Instance.Clear(); }

    void Clear()
    {
        _ready = false;
        if (_op != null && !_op.isDone && _data != null) NavMeshBuilder.Cancel(_data);
        _op = null;
        if (_instance.valid) _instance.Remove();
        _instance = default;
        if (_data != null) { Destroy(_data); _data = null; }
    }

    void Bake(CityLayout L)
    {
        Clear();
        if (L.root == null) return;
        float t0 = Time.realtimeSinceStartup;
        _bakeStart = t0;

        var settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = agentRadius;
        settings.agentHeight = agentHeight;
        settings.agentClimb = agentClimb;
        settings.agentSlope = 40f;
        settings.overrideVoxelSize = true;
        settings.voxelSize = voxelSize;
        settings.overrideTileSize = true;
        settings.tileSize = 128;
        settings.minRegionArea = 2f;

        // Everything solid and still under the city (Ignore Raycast = triggers, ragdolls: left out).
        int mask = Physics.DefaultRaycastLayers & ~(1 << 2);
        _sources.Clear(); _markups.Clear();
        NavMeshBuilder.CollectSources(L.root, mask, NavMeshCollectGeometry.PhysicsColliders, 0, _markups, _sources);
        var bounds = new Bounds(L.root.position, Vector3.zero);
        bool any = false;
        for (int i = _sources.Count - 1; i >= 0; i--)
        {
            var c = _sources[i].component as Collider;
            if (c == null) continue;
            if (c.isTrigger || c.attachedRigidbody != null || c.GetComponentInParent<PedestrianBody>() != null) { _sources.RemoveAt(i); continue; }
            if (!any) { bounds = c.bounds; any = true; } else bounds.Encapsulate(c.bounds);
        }
        LastSourceCount = _sources.Count;
        if (!any) return;
        // The street level only: towers are walls, not floors.
        float y0 = L.root.position.y;
        Vector3 min = bounds.min, max = bounds.max;
        min.y = y0 - 3f; max.y = y0 + maxHeight;
        bounds.SetMinMax(min, max);
        LastCollectSeconds = Time.realtimeSinceStartup - t0;

        _data = new NavMeshData(settings.agentTypeID) { name = "CityNavMesh" };
        _instance = NavMesh.AddNavMeshData(_data);
        _op = NavMeshBuilder.UpdateNavMeshDataAsync(_data, settings, _sources, bounds);
    }

    // ─────────────────────────── queries ───────────────────────────

    /// <summary>Nearest point on the NavMesh within <paramref name="radius"/>, at roughly the same height (no rooftops).</summary>
    public static bool Sample(Vector3 p, float radius, out Vector3 onMesh)
    {
        onMesh = p;
        if (!Ready || !NavMesh.SamplePosition(p, out var hit, radius, NavMesh.AllAreas)) return false;
        if (Mathf.Abs(hit.position.y - p.y) > 1.2f) return false;
        onMesh = hit.position;
        return true;
    }

    /// <summary>A walkable path from <paramref name="from"/> to <paramref name="to"/> (both snapped to the NavMesh).
    /// Fills <paramref name="corners"/>; returns the corner count (0 = no path).</summary>
    public static int Path(Vector3 from, Vector3 to, NavMeshPath path, Vector3[] corners, out float length)
    {
        length = 0f;
        if (!Sample(from, 1.5f, out var a) || !Sample(to, 2f, out var b)) return 0;
        if (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, path) || path.status == NavMeshPathStatus.PathInvalid) return 0;
        int n = path.GetCornersNonAlloc(corners);
        if (n == 0 || (path.status == NavMeshPathStatus.PathPartial && (corners[n - 1] - b).sqrMagnitude > 1f)) return 0;   // doesn't get there
        for (int i = 1; i < n; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
        return n;
    }
}
