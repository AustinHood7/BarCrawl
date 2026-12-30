using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>One traffic car as the host sees it: which lane edge it's on, how many edges it has driven, how far along, how fast.</summary>
public struct TrafficCarState : INetworkSerializable, IEquatable<TrafficCarState>
{
    public ushort edge, hop;
    public float d, speed;

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref edge); s.SerializeValue(ref hop); s.SerializeValue(ref d); s.SerializeValue(ref speed);
    }
    public bool Equals(TrafficCarState o) => edge == o.edge && hop == o.hop && d == o.d && speed == o.speed;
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
    class Edge { public int from, to, axis; public Vector3 a, b, dir; public float straight; }
    class Car
    {
        public int edge, hop, from = -1;   // from = the street it came in by (-1 = not known)
        public float d, speed, maxSpeed;
        public Vector3 pos, fwd;
        public Transform t;
        public Material tail;
        public bool braking;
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
            if (k == id) continue;
            var o = _cars[k];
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
            Eval(i, car.edge, car.hop, car.d, out car.pos, out car.fwd);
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
        if (!_night.IsServer) ApplyHostStates();

        _people.Clear();
        foreach (var p in NetworkPlayer.All) if (p != null) _people.Add(_root.InverseTransformPoint(p.transform.position));
        var crowd = PedestrianSystem.Instance;   // someone running away, fighting or lying in the road
        if (crowd != null) foreach (var b in crowd.Bodies) if (b != null && b.Busy) _people.Add(_root.InverseTransformPoint(b.transform.position));

        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        for (int i = 0; i < _cars.Count; i++) Step(i, dt);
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
                    list[i] = new TrafficCarState { edge = (ushort)c.edge, hop = (ushort)c.hop, d = c.d, speed = c.speed };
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

        // The car ahead, measured along the road so it also counts round a corner; anything else only when it's right in front.
        Vector3 right = Vector3.Cross(Vector3.up, c.fwd);
        bool emergency = false;
        float toNext = EdgeLength(id, c.edge, c.hop) - c.d;
        for (int k = 0; k < _cars.Count; k++)
        {
            if (k == id) continue;
            var o = _cars[k];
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
        if (c.tail != null) c.tail.SetColor("_EmissionColor", c.braking ? new Color(3f, 0.15f, 0.08f) : new Color(0.8f, 0.05f, 0.03f));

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
        Eval(id, c.edge, c.hop, c.d, out c.pos, out c.fwd);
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
            if (c.speed < minHitSpeed) continue;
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
