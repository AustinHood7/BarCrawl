using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>What a car is up to: driving, standing at the kerb on its right or left with everything off, or not in town at all (a blackout).</summary>
public enum CarWay : byte { Drives, Right, Left, Gone }

/// <summary>One traffic car as the host sees it: which lane edge it's on, how many edges it has driven, how far along, how fast.</summary>
public struct TrafficCarState : INetworkSerializable, IEquatable<TrafficCarState>
{
    public ushort edge, hop;
    public float d, speed;
    public CarWay way;
    public float stop;      // where along the street it stands at the kerb

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref edge); s.SerializeValue(ref hop); s.SerializeValue(ref d); s.SerializeValue(ref speed);
        s.SerializeValue(ref way); s.SerializeValue(ref stop);
    }
    public bool Equals(TrafficCarState o) => edge == o.edge && hop == o.hop && d == o.d && speed == o.speed && way == o.way && stop == o.stop;
    public override bool Equals(object obj) => obj is TrafficCarState o && Equals(o);
    public override int GetHashCode() => (edge * 397) ^ (hop * 31) ^ d.GetHashCode();
}

/// <summary>
/// NPC traffic on the generated city's streets (added to NightManager at runtime).
///
/// Roads: the generator's grid of streets becomes a lane graph. Inner streets are one-way (alternating), the
/// ring road is a one-way loop (counter-clockwise from above), so cars never meet head-on and drive down
/// the middle of the road, clear of parked cars (ring lanes sit a little toward the city, clear of the taxi
/// drop-off). Turns follow a curve through the intersection; wherever two streets feed a junction, a traffic light
/// (a timer on the shared server clock) lets one axis go at a time. Cars wait behind the zebra crossing
/// (<see cref="StopBack"/>) and only enter a junction that's empty and has room to leave on the other side, so nobody
/// blocks the box. On amber they stop if they still can.
///
/// Who owns it: the host. Every machine runs the same simulation locally for smooth motion (follow the car
/// ahead, slow for corners, stop at red, brake for players in the road); the host writes each car's state
/// into NightManager.TrafficCars a few times a second and clients ease their cars toward it. Route choices
/// come from a hash of (car, hop), so host and clients pick the same turns. Getting hit is checked by each
/// player's owner against the cars it sees (like punches): a hard knock-down.
///
/// In a blackout the streets empty. From the first omen the host takes cars nobody can see out of town and sends the others to
/// a free bit of kerb (<see cref="CarWay"/>), where they go dark; afterwards they pull out, and the rest come back where nobody
/// is looking. The host rules, the state carries it, so late joiners see the same empty street.
/// </summary>
public class TrafficSystem : MonoBehaviour
{
    [Header("Driving")]
    [SerializeField] private float cruiseSpeed = 9f;
    [SerializeField] private float cornerSpeed = 4.5f;
    [SerializeField] private float acceleration = 3f;
    [SerializeField] private float braking = 6f;
    [SerializeField] private float emergencyBraking = 11f;
    [SerializeField] private float lookAhead = 18f;

    [Header("Traffic lights")]
    [SerializeField] private float phaseSeconds = 14f;
    [SerializeField] private float allRedSeconds = 2f;
    [SerializeField] private float yellowSeconds = 2.5f;

    [Header("Network")]
    [SerializeField] private float sendInterval = 0.2f;

    [Header("Hits")]
    [SerializeField] private float minHitSpeed = 2.5f;
    [SerializeField] private float hitKnock = 10f;
    [SerializeField] private float hitKnockPerSpeed = 1.6f;

    const float HalfLength = 2.24f, HalfWidth = 0.98f, RingLaneOffset = 0.4f;
    /// <summary>Junction edge to the painted stop line, just behind the zebra crossing (CityDressing.Crosswalk ends at 3.0 m).</summary>
    public const float StopLine = 3.4f;
    const float StopBack = StopLine + 0.4f + HalfLength;   // ... and to the middle of a car waiting there

    class Node { public Vector3 p; public readonly List<int> outs = new(); public int incoming, axis; public float offset; }   // axis = direction of the last street in: the only one if incoming < 2
    class Edge { public int from, to, axis; public Vector3 a, b, dir; public float straight, shift; }   // shift = how far right of the middle of the street the lane runs
    class Car
    {
        public int edge, hop, from = -1;   // from = the street it came in by (-1 = not known)
        public float d, speed, maxSpeed;
        public Vector3 pos, fwd;
        public Transform t;
        public Material tail;
        public bool braking;
        public CarWay way;
        public float stop, off, slope, think;   // off = metres right of its lane, slope = how much it's turned while getting there
        public Light lamp;
        public bool Kerbed => way is CarWay.Right or CarWay.Left;
        public bool Aside => Mathf.Abs(off) > HalfWidth + .7f;
        public TrafficCarState lastSeen;
    }

    NightManager _night;
    Transform _root;
    float _radius;
    CityWarp _warp;
    readonly List<Node> _nodes = new();
    readonly List<Edge> _edges = new();
    readonly List<Car> _cars = new();
    readonly Dictionary<int, float> _cornerLen = new();
    readonly List<Vector3> _people = new();   // players, and pedestrians who left their sidewalk
    CityLayout _pendingLayout;
    int _seed;
    float _sendTimer, _hitCooldown;
    static TrafficSystem _instance;

    // Shared visuals.
    readonly Dictionary<string, CityPropLibrary.Prop> _carModels = new();
    readonly Dictionary<string, Material> _mats = new();

    void Awake()
    {
        _instance = this;
        _night = GetComponent<NightManager>();
        CityLayout.Built += OnCityBuilt;
    }

    void OnDestroy()
    {
        CityLayout.Built -= OnCityBuilt;
        ClearCars();
        foreach (var m in _mats.Values) if (m != null) Destroy(m);
    }

    void OnCityBuilt(CityLayout layout) => _pendingLayout = layout;   // build on the next Update (after the generator finishes)

    // ─────────────────────────── graph ───────────────────────────

    void BuildGraph(CityLayout L)
    {
        ClearCars();
        _nodes.Clear(); _edges.Clear(); _cornerLen.Clear();
        _root = L.root;
        _seed = L.seed;
        _radius = L.roadWidth * 0.5f;
        int bx = L.blocksX, bz = L.blocksZ;
        for (int i = 0; i <= bx; i++)
        for (int j = 0; j <= bz; j++)
            _nodes.Add(new Node { p = new Vector3(L.xs[i], 0f, L.zs[j]), offset = ((i * 7 + j * 3) % 4) * phaseSeconds * 0.5f });
        _warp = L.warp;
        int N(int i, int j) => i * (bz + 1) + j;

        for (int j = 0; j <= bz; j++)
        {
            bool plus = Forward(0, j, bz);
            Vector3 inward = j == 0 ? Vector3.forward : j == bz ? Vector3.back : Vector3.zero;
            for (int i = 0; i < bx; i++)
                if (!L.closed.Contains((0, j, i))) AddEdge(plus ? N(i, j) : N(i + 1, j), plus ? N(i + 1, j) : N(i, j), 0, inward * RingLaneOffset);
        }
        for (int i = 0; i <= bx; i++)
        {
            bool plus = Forward(1, i, bx);
            Vector3 inward = i == 0 ? Vector3.right : i == bx ? Vector3.left : Vector3.zero;
            for (int j = 0; j < bz; j++)
                if (!L.closed.Contains((1, i, j))) AddEdge(plus ? N(i, j) : N(i, j + 1), plus ? N(i, j + 1) : N(i, j), 1, inward * RingLaneOffset);
        }
    }

    /// <summary>Which way a one-way street runs: true = toward +x (axis 0) or +z (axis 1). <paramref name="last"/> is the
    /// index of the last parallel street. The ring runs counter-clockwise, inner streets alternate.</summary>
    public static bool Forward(int axis, int line, int last) =>
        axis == 0 ? line == 0 || line != last && line % 2 == 0 : line == last || line != 0 && line % 2 == 1;

    /// <summary>Can a car still get from every junction to every other with these streets closed? (Same one-way rules as BuildGraph.)</summary>
    public static bool Connected(int bx, int bz, HashSet<(int axis, int line, int seg)> closed)
    {
        int count = (bx + 1) * (bz + 1);
        int N(int i, int j) => i * (bz + 1) + j;
        var ways = new List<(int a, int b)>();
        for (int j = 0; j <= bz; j++)
        {
            bool plus = Forward(0, j, bz);
            for (int i = 0; i < bx; i++) if (!closed.Contains((0, j, i))) ways.Add(plus ? (N(i, j), N(i + 1, j)) : (N(i + 1, j), N(i, j)));
        }
        for (int i = 0; i <= bx; i++)
        {
            bool plus = Forward(1, i, bx);
            for (int j = 0; j < bz; j++) if (!closed.Contains((1, i, j))) ways.Add(plus ? (N(i, j), N(i, j + 1)) : (N(i, j + 1), N(i, j)));
        }
        foreach (bool back in new[] { false, true })
        {
            var seen = new HashSet<int> { 0 };
            for (bool more = true; more;)
            {
                more = false;
                foreach (var (a, b) in ways) if (seen.Contains(back ? b : a) && seen.Add(back ? a : b)) more = true;
            }
            if (seen.Count != count) return false;
        }
        return true;
    }

    void AddEdge(int from, int to, int axis, Vector3 offset)
    {
        var e = new Edge { from = from, to = to, axis = axis, a = _nodes[from].p + offset, b = _nodes[to].p + offset };
        e.dir = (e.b - e.a).normalized;
        e.shift = Vector3.Dot(offset, Vector3.Cross(Vector3.up, e.dir));
        e.straight = Mathf.Max(0.1f, (e.b - e.a).magnitude - 2f * _radius);
        _nodes[from].outs.Add(_edges.Count);
        _nodes[to].incoming++;
        _nodes[to].axis = axis;
        _edges.Add(e);
    }

    int Next(int carId, int edge, int hop)
    {
        var outs = _nodes[_edges[edge].to].outs;
        if (outs.Count == 0) return edge;
        uint h = unchecked((uint)(carId * 73856093) ^ (uint)(hop * 19349663) ^ (uint)(_seed * 83492791));
        h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
        return outs[(int)(h % (uint)outs.Count)];
    }

    void Corner(int e, int n, out Vector3 p0, out Vector3 p1, out Vector3 p2)
    {
        var a = _edges[e]; var b = _edges[n];
        p0 = a.b - a.dir * _radius;
        p2 = b.a + b.dir * _radius;
        p1 = a.axis == b.axis ? (p0 + p2) * 0.5f : p0 + a.dir * Vector3.Dot(p2 - p0, a.dir);
    }

    float CornerLength(int e, int n)
    {
        int key = e * 4096 + n;
        if (_cornerLen.TryGetValue(key, out float len)) return len;
        Corner(e, n, out var p0, out var p1, out var p2);
        len = 0f; Vector3 prev = p0;
        for (int k = 1; k <= 12; k++)
        {
            float t = k / 12f;
            Vector3 q = Bezier(p0, p1, p2, t);
            len += (q - prev).magnitude; prev = q;
        }
        return _cornerLen[key] = Mathf.Max(0.1f, len);
    }

    static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t) => (1 - t) * (1 - t) * a + 2 * (1 - t) * t * b + t * t * c;

    float EdgeLength(int carId, int e, int hop) => _edges[e].straight + CornerLength(e, Next(carId, e, hop));

    /// <summary>Position on the lane graph (a flat plan), carried over to the bent street.</summary>
    void Eval(int carId, int e, int hop, float d, out Vector3 pos, out Vector3 fwd)
    {
        EvalFlat(carId, e, hop, d, out pos, out fwd);
        if (_warp == null) return;
        fwd = _warp.Along(pos, fwd);
        pos = _warp.Street(pos);
    }

    void EvalFlat(int carId, int e, int hop, float d, out Vector3 pos, out Vector3 fwd)
    {
        var E = _edges[e];
        if (d <= E.straight) { pos = E.a + E.dir * (_radius + d); fwd = E.dir; return; }
        int n = Next(carId, e, hop);
        Corner(e, n, out var p0, out var p1, out var p2);
        float t = Mathf.Clamp01((d - E.straight) / CornerLength(e, n));
        pos = Bezier(p0, p1, p2, t);
        Vector3 tan = 2 * (1 - t) * (p1 - p0) + 2 * t * (p2 - p1);
        fwd = tan.sqrMagnitude > 1e-6f ? tan.normalized : E.dir;
    }

    /// <summary>The signal at a node: which axis may go (-1 = all red) and whether it's amber. A junction fed by one street only is always green for it.</summary>
    void Signal(int node, out int greenAxis, out bool amber) => Signal(node, out greenAxis, out amber, out _);

    void Signal(int node, out int greenAxis, out bool amber, out float left)
    {
        var nd = _nodes[node];
        amber = false;
        left = 99f;                                   // seconds until red
        greenAxis = nd.axis;
        if (nd.incoming < 2) return;
        float cycle = Mathf.Repeat(Clock + nd.offset, 2f * phaseSeconds);
        int axis = cycle < phaseSeconds ? 0 : 1;
        float tIn = cycle - axis * phaseSeconds;
        greenAxis = tIn < allRedSeconds ? -1 : axis;
        left = phaseSeconds - tIn;
        amber = greenAxis >= 0 && left <= yellowSeconds;
    }

    /// <summary>May this car, <paramref name="toLine"/> metres from its stop line, drive on into the junction ahead?</summary>
    bool MayEnter(int id, int next, float toLine)
    {
        var c = _cars[id];
        var E = _edges[c.edge];
        Signal(E.to, out int green, out bool amber, out float left);
        if (green != E.axis) return false;
        // Amber: stop, unless it's too late for that and the car is over the crossing before red.
        if (amber && (c.speed * c.speed <= 2f * braking * toLine + 0.5f || c.speed * left < toLine + StopLine + 0.4f)) return false;
        if (toLine > 6f) return true;                                             // too early to judge the junction itself
        for (int k = 0; k < _cars.Count; k++)
        {
            var o = _cars[k];
            if (k == id || o.way == CarWay.Gone || o.Aside) continue;
            // In the junction, coming from another street (its tail counts too)?
            if (o.edge != c.edge && _edges[o.edge].to == E.to && o.d > _edges[o.edge].straight - StopBack + 0.8f) return false;
            if (_edges[o.edge].from == E.to && o.d < HalfLength && o.from != c.edge) return false;
            // No room to get out on the far side: wait here, not in the middle.
            if (o.edge == next && o.d < 3f * HalfLength + 2f && o.speed < 2f) return false;
            if (o.edge == c.edge && o.d > c.d && o.d > E.straight - StopBack + 0.8f && o.speed < 1f) return false;
        }
        return true;
    }

    float Clock
    {
        get
        {
            var nm = NetworkManager.Singleton;
            return nm != null && nm.IsListening ? (float)nm.ServerTime.Time : Time.time;
        }
    }

    /// <summary>
    /// Light state at the intersection nearest <paramref name="worldPos"/> (for traffic-light props): which axis
    /// is green (0 = streets along world-ish x of the city, 1 = along z), or -1 when all red; and whether it's yellow.
    /// A junction only one street feeds is always green for that street. False if there's no traffic or no junction within 12 m.
    /// </summary>
    public static bool TryGetLight(Vector3 worldPos, out int greenAxis, out bool yellow)
    {
        greenAxis = -1; yellow = false;
        var t = _instance;
        if (t == null || t._root == null || t._nodes.Count == 0) return false;
        Vector3 p = t._root.InverseTransformPoint(worldPos);
        int best = -1; float bestD = 144f;
        for (int i = 0; i < t._nodes.Count; i++)
        {
            float d = ((t._warp != null ? t._warp.Street(t._nodes[i].p) : t._nodes[i].p) - p).sqrMagnitude;
            if (d < bestD) { bestD = d; best = i; }
        }
        if (best < 0) return false;
        t.Signal(best, out greenAxis, out yellow);
        return true;
    }

    // ─────────────────────────── cars ───────────────────────────

    void SpawnInitialCars(CityLayout L)
    {
        var list = _night.TrafficCars;
        list.Clear();
        int count = L.theme != null ? L.theme.trafficCars : 16;
        var rng = new System.Random(L.seed ^ 0x7A3F11);
        var placed = new List<Vector3>();
        Vector3 spawn = L.spawnCenter;
        for (int c = 0; c < count; c++)
        {
            for (int attempt = 0; attempt < 30; attempt++)
            {
                int e = rng.Next(_edges.Count);
                float d = (float)rng.NextDouble() * Mathf.Max(1f, _edges[e].straight - StopBack - 1f);   // behind the line
                Vector3 p = _edges[e].a + _edges[e].dir * (_radius + d);
                if ((p - spawn).sqrMagnitude < 18f * 18f) continue;          // keep the taxi drop-off clear at the start
                bool clash = false;
                foreach (var q in placed) if ((q - p).sqrMagnitude < 9f * 9f) { clash = true; break; }
                if (clash) continue;
                placed.Add(p);
                list.Add(new TrafficCarState { edge = (ushort)e, hop = 0, d = d, speed = 0f });
                break;
            }
        }
    }

    void SyncCarsToList()
    {
        var list = _night.TrafficCars;
        if (_cars.Count == list.Count) return;
        ClearCars();
        for (int i = 0; i < list.Count; i++)
        {
            var s = list[i];
            if (s.edge >= _edges.Count) continue;
            var car = MakeCar(i);
            car.edge = s.edge; car.hop = s.hop; car.d = s.d; car.speed = s.speed; car.lastSeen = s;
            car.way = s.way; car.stop = s.stop; car.off = car.Kerbed && s.speed < 1f ? Kerb(car) : 0f;
            Pose(i, car);
            Place(car);
            _cars.Add(car);
        }
    }

    Car MakeCar(int id)
    {
        var rng = new System.Random(_seed * 31 + id);
        var car = new Car { maxSpeed = cruiseSpeed * (0.85f + 0.3f * (float)rng.NextDouble()) };
        var go = new GameObject($"TrafficCar_{id}");
        go.transform.SetParent(_root, false);
        car.t = go.transform;

        Color[] palette = _night.Theme != null && _night.Theme.carColors != null && _night.Theme.carColors.Length > 0
            ? _night.Theme.carColors : new[] { new Color(0.5f, 0.1f, 0.08f) };
        float taxi = _night.Theme != null ? _night.Theme.taxiChance : 0.12f;
        bool isTaxi = rng.NextDouble() < taxi;
        Color paint = isTaxi ? new Color(0.98f, 0.76f, 0.1f) : palette[rng.Next(palette.Length)]; // taxi yellow
        car.tail = new Material(Lit()) { name = "TailLight" };
        car.tail.SetColor("_BaseColor", new Color(0.5f, 0.03f, 0.03f));
        car.tail.EnableKeyword("_EMISSION");
        car.tail.SetColor("_EmissionColor", new Color(0.8f, 0.05f, 0.03f));

        string kind = CityGenerator.CarModel(isTaxi, Mathf.Repeat(id * .6180339f, 1f));   // looks only, no draw from rng
        if (!_carModels.TryGetValue(kind, out var carModel) || carModel == null)
            _carModels[kind] = carModel = CityPropLibrary.Load(kind) ?? CityPropLibrary.Load("Car");
        bool worn = carModel != null && carModel.prefab.name != "Car";
        if (carModel != null)
        {
            var model = Instantiate(carModel.prefab, go.transform, false);
            model.name = "Body";
            Material paintMat = SharedMat("Paint" + paint + worn, paint, 0.5f, paint * 0.13f, worn);   // a faint lift so the colour reads at night
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(carModel.Authored))
            {
                carModel.Apply(r, slot => slot switch
                {
                    "Paint" => paintMat,
                    "Glass" => SharedMat("Glass", new Color(0.14f, 0.18f, 0.24f), 0.9f),
                    "Tire" => SharedMat("Tire", new Color(0.03f, 0.03f, 0.03f), 0.2f),
                    "Chrome" => SharedMat("Chrome", new Color(0.6f, 0.6f, 0.62f), 0.85f),
                    "Plate" => SharedMat("Plate", new Color(0.85f, 0.85f, 0.8f), 0.3f),
                    "HeadLight" => SharedMat("HeadLight", new Color(0.9f, 0.9f, 0.8f), 0.5f, new Color(2.5f, 2.4f, 2f)),
                    "TailLight" => car.tail,
                    _ => SharedMat("Trim", new Color(0.16f, 0.16f, 0.18f), 0.4f),
                });
                if (!carModel.Authored) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }
        else
        {
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(go.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            body.transform.localScale = new Vector3(1.9f, 1f, 4.3f);
            body.GetComponent<MeshRenderer>().sharedMaterial = SharedMat("Paint" + paint, paint, 0.55f);
        }

        // Headlights (one spot is enough to read at night).
        var lightGo = new GameObject("Headlights");
        lightGo.transform.SetParent(go.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 0.75f, 2.3f);
        lightGo.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Spot;
        l.color = new Color(1f, 0.93f, 0.8f);
        l.intensity = 30f;
        l.range = 20f;
        l.spotAngle = 75f;
        l.innerSpotAngle = 40f;
        l.shadows = LightShadows.None;
        CityLightCuller.Register(l, mains: false);
        car.lamp = l;

        // Solid to players (a kinematic body pushes them; the knock-down comes from CheckHits).
        if (carModel == null || !carModel.OwnsCollision)
        {
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.75f, 0f);
            col.size = new Vector3(1.9f, 1.4f, 4.4f);
        }
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        return car;
    }

    static Shader Lit() => Shader.Find("Universal Render Pipeline/Lit");

    Material SharedMat(string key, Color c, float smooth, Color? emission = null, bool vertexPaint = false)
    {
        if (_mats.TryGetValue(key, out var m) && m != null) return m;
        m = _mats[key] = PaintedLook.Make(key, c, smooth, emission, .4f, moving: true, vertexPaint: vertexPaint);
        if (m.HasProperty("_Battery")) m.SetFloat("_Battery", 1f);   // headlights don't care about a power cut
        return m;
    }

    void ClearCars()
    {
        foreach (var c in _cars)
        {
            if (c.t != null) Destroy(c.t.gameObject);
            if (c.tail != null) Destroy(c.tail);
        }
        _cars.Clear();
    }

    void Place(Car c)
    {
        if (c.t == null) return;
        bool here = c.way != CarWay.Gone;
        if (c.t.gameObject.activeSelf != here) c.t.gameObject.SetActive(here);
        if (!here) return;
        c.t.localPosition = c.pos;
        c.t.localRotation = Quaternion.LookRotation(c.fwd);
    }

    // ─────────────────────────── update ───────────────────────────

    void Update()
    {
        if (_night == null || !_night.IsSpawned) { if (_cars.Count > 0) ClearCars(); return; }
        var city = _night.City;
        if (city == null || !city.HasCity) { if (_cars.Count > 0) ClearCars(); _root = null; return; }

        if (_pendingLayout != null)
        {
            var L = _pendingLayout;
            _pendingLayout = null;
            BuildGraph(L);
            if (_night.IsServer) SpawnInitialCars(L);
        }
        if (_root == null || _edges.Count == 0) return;

        SyncCarsToList();
        if (_night.IsServer) ServerClear(); else ApplyHostStates();

        _people.Clear();
        foreach (var p in NetworkPlayer.All) if (p != null) _people.Add(_root.InverseTransformPoint(p.transform.position));
        var crowd = PedestrianSystem.Instance;   // someone running away, fighting or lying in the road
        if (crowd != null) foreach (var b in crowd.Bodies) if (b != null && b.Busy) _people.Add(_root.InverseTransformPoint(b.transform.position));

        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        for (int i = 0; i < _cars.Count; i++) if (_cars[i].way != CarWay.Gone) Step(i, dt);
        for (int i = 0; i < _cars.Count; i++) Place(_cars[i]);

        if (_night.IsServer)
        {
            _sendTimer -= Time.deltaTime;
            if (_sendTimer <= 0f)
            {
                _sendTimer = sendInterval;
                var list = _night.TrafficCars;
                for (int i = 0; i < _cars.Count && i < list.Count; i++)
                {
                    var c = _cars[i];
                    list[i] = new TrafficCarState { edge = (ushort)c.edge, hop = (ushort)c.hop, d = c.d, speed = c.speed, way = c.way, stop = c.stop };
                }
            }
        }
        CheckHits();
    }

    void Step(int id, float dt)
    {
        var c = _cars[id];
        var E = _edges[c.edge];
        int next = Next(id, c.edge, c.hop);
        bool turning = _edges[next].axis != E.axis;
        float target = c.maxSpeed;

        // Corners.
        if (turning)
        {
            float toCorner = E.straight - c.d;
            target = Mathf.Min(target, toCorner > 0f ? Mathf.Sqrt(cornerSpeed * cornerSpeed + 2f * braking * toCorner) : cornerSpeed);
        }

        // Lights: wait behind the zebra crossing until it's our turn and the junction is clear.
        float toLine = E.straight - StopBack - c.d;
        if (toLine > -0.8f && !MayEnter(id, next, Mathf.Max(0f, toLine)))
            target = Mathf.Min(target, toLine <= 0.1f ? 0f : Mathf.Sqrt(2f * braking * toLine));

        // A blackout: to the kerb, or if there is none, stop where nobody has to get past. Never in a junction.
        if (c.Kerbed)
        {
            float to = c.stop - c.d;
            target = Mathf.Min(target, to <= .05f ? 0f : Mathf.Max(.8f, Mathf.Sqrt(2f * acceleration * to)));
        }
        else if (Dead && c.d > 3f * HalfLength + 2f && toLine > -.8f) target = 0f;

        // The car ahead, measured along the road so it also counts round a corner; anything else only when it's right in front.
        Vector3 right = Vector3.Cross(Vector3.up, c.fwd);
        bool emergency = false;
        float toNext = EdgeLength(id, c.edge, c.hop) - c.d;
        for (int k = 0; k < _cars.Count; k++)
        {
            var o = _cars[k];
            if (k == id || o.way == CarWay.Gone || o.Aside != c.Aside) continue;
            float f;
            if (o.edge == c.edge) f = o.d - c.d;
            else if (o.edge == next) f = toNext + o.d;
            else
            {
                Vector3 rel = o.pos - c.pos;
                f = Vector3.Dot(rel, c.fwd);
                if (f > 8f || Mathf.Abs(Vector3.Dot(rel, right)) > 1.9f) continue;
            }
            if (f <= 0f || f > lookAhead) continue;
            float gap = f - 2f * HalfLength - 1.5f;
            target = Mathf.Min(target, Mathf.Max(0f, Mathf.Min(gap / 1.1f, Mathf.Sqrt(2f * braking * Mathf.Max(0f, gap)))));
            if (gap < 2f) emergency = true;
        }
        foreach (var p in _people)
        {
            Vector3 rel = p - c.pos; rel.y = 0f;
            float f = Vector3.Dot(rel, c.fwd);
            if (f <= 0f || f > lookAhead || Mathf.Abs(Vector3.Dot(rel, right)) > HalfWidth + 0.7f) continue;
            float gap = f - HalfLength - 1.2f;
            target = Mathf.Min(target, Mathf.Max(0f, Mathf.Sqrt(2f * emergencyBraking * Mathf.Max(0f, gap))));
            if (gap < 6f) emergency = true;
        }

        float decel = emergency ? emergencyBraking : braking;
        c.speed = target < c.speed ? Mathf.Max(target, c.speed - decel * dt) : Mathf.Min(target, c.speed + acceleration * dt);
        c.braking = target < c.speed + 0.1f && c.speed > 0.5f || c.speed < 0.3f;
        bool off = (c.Kerbed || Dead) && c.speed < .3f;   // parked: the lights go off
        if (c.tail != null) c.tail.SetColor("_EmissionColor", off ? Color.black : (c.braking ? new Color(3f, 0.15f, 0.08f) : new Color(0.8f, 0.05f, 0.03f)) * CityPower.Battery);
        CityLightCuller.Scale(c.lamp, off ? 0f : 1f);
        // Over to the kerb in the last metres, and out again as it drives off.
        float want = c.Kerbed && c.stop - c.d < 11f ? Kerb(c) : 0f, was = c.off;
        c.off = Mathf.MoveTowards(c.off, want, c.speed * .32f * dt);
        c.slope = Mathf.MoveTowards(c.slope, c.speed > .1f ? Mathf.Clamp((c.off - was) / (c.speed * dt), -.32f, .32f) : 0f, 1.1f * dt);

        c.d += c.speed * dt;
        float len = EdgeLength(id, c.edge, c.hop);
        int guard = 0;
        while (c.d >= len && guard++ < 4)
        {
            c.d -= len;
            c.from = c.edge;
            c.edge = Next(id, c.edge, c.hop);
            c.hop = (c.hop + 1) & 0xFFFF;
            len = EdgeLength(id, c.edge, c.hop);
        }
        Pose(id, c);
    }

    /// <summary>Where the kerb is for a car that has to stand at it, in metres right of its lane.</summary>
    float Kerb(Car c) => (c.way == CarWay.Left ? -1f : 1f) * (_radius - HalfWidth - .22f) - _edges[c.edge].shift;

    void Pose(int id, Car c)
    {
        EvalFlat(id, c.edge, c.hop, c.d, out c.pos, out c.fwd);
        Vector3 right = Vector3.Cross(Vector3.up, c.fwd);
        c.pos += right * c.off;
        c.fwd = (c.fwd + right * c.slope).normalized;
        if (_warp == null) return;
        c.fwd = _warp.Along(c.pos, c.fwd);
        c.pos = _warp.Street(c.pos);
    }

    // ─────────────────────────── a blackout ───────────────────────────

    /// <summary>The power has gone: whatever still drives stops.</summary>
    bool Dead => _night != null && !_night.CarsOut && _night.BlackoutAge > NightManager.CutAt + 2f;
    /// <summary>Cars on the move, on this machine (tests).</summary>
    internal static int Moving { get { int n = 0; if (_instance != null) foreach (var c in _instance._cars) if (c.way != CarWay.Gone && c.speed > .2f) n++; return n; } }
    /// <summary>Cars in the driving lane, at the kerb and out of town, on this machine (tests).</summary>
    internal static (int lane, int kerb, int gone) Where
    {
        get
        {
            (int lane, int kerb, int gone) n = default;
            if (_instance != null) foreach (var c in _instance._cars) if (c.way == CarWay.Gone) n.gone++; else if (c.Aside) n.kerb++; else n.lane++;
            return n;
        }
    }
    /// <summary>Tests: where the car with this number is, and what it's up to.</summary>
    internal static List<(Vector3 at, CarWay way, float speed)> Cars
    {
        get
        {
            var all = new List<(Vector3, CarWay, float)>();
            if (_instance != null && _instance._root != null) foreach (var c in _instance._cars) all.Add((_instance._root.TransformPoint(c.pos), c.way, c.speed));
            return all;
        }
    }

    readonly System.Random _dice = new();
    float _nextBack;
    int _turn;

    // Host: who leaves, who parks, who comes back. A few cars a frame.
    void ServerClear()
    {
        if (_cars.Count == 0) return;
        if (!_night.CarsOut)
        {
            for (int n = 0; n < 3; n++)
            {
                var c = _cars[_turn = (_turn + 1) % _cars.Count];
                if (c.way == CarWay.Gone || Time.time < c.think) continue;
                c.think = Time.time + .2f;
                bool night = _night.BlackoutAge >= NightManager.DarkAt && _night.BlackoutOver < 0f;   // the clock's, not this screen's: the host may be at home
                if (!c.Aside && Unseen(_root.TransformPoint(c.pos), night)) { c.way = CarWay.Gone; c.speed = 0f; c.off = c.slope = 0f; continue; }
                if (!c.Kerbed && _night.BlackoutAge > 9f) FindKerb(c);
            }
            return;
        }
        if (Time.time < _nextBack) return;
        _nextBack = Time.time + .35f;
        // Whoever stands at the kerb pulls out when there's nothing coming, one at a time.
        foreach (var c in _cars)
        {
            if (!c.Kerbed) continue;
            bool clear = true;
            foreach (var o in _cars) if (o != c && o.way == CarWay.Drives && o.edge == c.edge && o.d - c.d is > -16f and < 9f) { clear = false; break; }
            if (!clear) continue;
            c.way = CarWay.Drives;
            return;
        }
        for (int i = 0; i < _cars.Count; i++)
        {
            var c = _cars[i];
            if (c.way != CarWay.Gone) continue;
            for (int n = 0; n < 6; n++)
            {
                int e = _dice.Next(_edges.Count);
                float most = _edges[e].straight - StopBack - 1f;
                if (most < 9f) continue;
                float d = 8f + (float)_dice.NextDouble() * (most - 8f);
                bool clear = true;
                foreach (var o in _cars) if (o.way != CarWay.Gone && o.edge == e && Mathf.Abs(o.d - d) < 12f) { clear = false; break; }
                if (!clear) continue;
                Eval(i, e, c.hop, d, out var at, out _);
                if (!Unseen(_root.TransformPoint(at), false)) continue;
                c.edge = e; c.d = d; c.from = -1; c.speed = 5f; c.off = c.slope = 0f; c.way = CarWay.Drives;
                Pose(i, c);
                return;
            }
            return;
        }
    }

    // Nobody can see a car here: too far off in the pitch dark, or something solid is in between.
    static bool Unseen(Vector3 at, bool night)
    {
        foreach (var p in NetworkPlayer.All)
        {
            if (p == null || !p.IsSpawned || p.transform.position.y < -25f) continue;
            Vector3 eye = p.transform.position + Vector3.up * .8f, way = at - eye;
            way.y = 0f;
            float d = way.magnitude;
            if (d > (night ? 24f : 140f)) continue;
            if (d < 24f) return false;
            Vector3 side = Vector3.Cross(Vector3.up, way / d) * 2.2f, up = Vector3.up * 1.7f;
            // From where they stand and from over their shoulder, to both ends of it.
            if (NetworkPlayer.Clear(eye, at + side + up) || NetworkPlayer.Clear(eye, at - side + up) || NetworkPlayer.Clear(eye + up, at + up)) return false;
        }
        return true;
    }

    /// <summary>A gap to pull into before the stop line, with room to swing in and out: nothing standing there, nobody else going for it, not across a place to hide.</summary>
    void FindKerb(Car c)
    {
        var e = _edges[c.edge];
        float last = e.straight - StopBack - 1f, first = Mathf.Max(3f * HalfLength + 2f, c.d + Mathf.Max(9.5f, c.speed * c.speed / (2f * acceleration) + 2f));
        for (float d = first; d <= last; d += 1.2f)
            foreach (var way in new[] { CarWay.Right, CarWay.Left })
            {
                float off = (way == CarWay.Left ? -1f : 1f) * (_radius - HalfWidth - .22f) - e.shift;
                Vector3 at = e.a + e.dir * (_radius + d) + Vector3.Cross(Vector3.up, e.dir) * off, fwd = e.dir;
                bool free = true;
                foreach (var o in _cars) if (o != c && o.edge == c.edge && o.way == way && Mathf.Abs(o.stop - d) < 2f * HalfLength + 1.2f) { free = false; break; }
                if (!free) continue;
                if (_warp != null) { fwd = _warp.Along(at, fwd); at = _warp.Street(at); }
                Vector3 world = _root.TransformPoint(at);
                if (Physics.CheckBox(world + Vector3.up * .9f - _root.TransformDirection(fwd) * .5f, new Vector3(HalfWidth + .05f, .45f, HalfLength + 2f), Quaternion.LookRotation(_root.TransformDirection(fwd)), ~0, QueryTriggerInteraction.Ignore)) continue;
                foreach (var h in _night.HidesNow) if (Vector3.ProjectOnPlane(h.Stand - world, Vector3.up).sqrMagnitude < 10f) { free = false; break; }
                if (!free) continue;
                c.way = way; c.stop = d;
                return;
            }
    }

    /// <summary>Clients: ease each car toward the host's latest state (snap if it's far off).</summary>
    void ApplyHostStates()
    {
        var list = _night.TrafficCars;
        for (int i = 0; i < _cars.Count && i < list.Count; i++)
        {
            var s = list[i];
            var c = _cars[i];
            if (s.Equals(c.lastSeen)) continue;
            c.lastSeen = s;
            if (s.edge >= _edges.Count) continue;
            bool back = c.way == CarWay.Gone && s.way != CarWay.Gone;
            c.way = s.way; c.stop = s.stop;
            if (back) { c.edge = s.edge; c.hop = s.hop; c.d = s.d; c.speed = s.speed; c.from = -1; c.off = c.slope = 0f; continue; }
            // Express the host's position in this car's edge frame where possible.
            float diff;
            if (s.hop == c.hop && s.edge == c.edge) diff = s.d - c.d;
            else if (s.hop == ((c.hop + 1) & 0xFFFF)) diff = s.d + EdgeLength(i, c.edge, c.hop) - c.d;          // host is one edge ahead
            else if (c.hop == ((s.hop + 1) & 0xFFFF)) diff = s.d - (c.d + EdgeLength(i, s.edge, s.hop));        // host is one edge behind
            else diff = float.MaxValue;

            if (Mathf.Abs(diff) > 4f)
            {
                c.edge = s.edge; c.hop = s.hop; c.d = s.d; c.speed = s.speed; c.from = -1;
            }
            else
            {
                c.d += diff * 0.35f;
                c.speed = Mathf.Lerp(c.speed, s.speed, 0.5f);
                if (c.d < 0f && s.hop != c.hop) { c.edge = s.edge; c.hop = s.hop; c.d = s.d; c.from = -1; }
            }
        }
    }

    /// <summary>Tests: ordinary cars pass through the player.</summary>
    internal static bool Harmless;

    /// <summary>The local player's owner checks it against every car: a moving car knocks you flat.</summary>
    void CheckHits()
    {
        if (Harmless) return;
        var me = NetworkPlayer.Local;
        if (me == null || Time.time < _hitCooldown) return;
        Vector3 p = _root.InverseTransformPoint(me.transform.position);
        foreach (var c in _cars)
        {
            if (c.speed < minHitSpeed || c.way == CarWay.Gone) continue;
            Vector3 rel = p - c.pos;
            if (rel.y > 4f) continue;   // far above the road
            rel.y = 0f;
            Vector3 right = Vector3.Cross(Vector3.up, c.fwd);
            float f = Vector3.Dot(rel, c.fwd), l = Vector3.Dot(rel, right);
            if (Mathf.Abs(f) > HalfLength + 0.4f || Mathf.Abs(l) > HalfWidth + 0.4f) continue;
            Vector3 dirLocal = (c.fwd + right * Mathf.Sign(l) * 0.6f).normalized;
            Vector3 dir = _root.TransformDirection(dirLocal);
            me.ApplyHitLocal(dir * (hitKnock + c.speed * hitKnockPerSpeed), true, hurts: true);
            _hitCooldown = Time.time + 1.5f;
            CameraRoll.HitByCar();
            break;
        }
    }
}
