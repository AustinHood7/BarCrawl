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
/// drop-off). Turns follow a curve through the intersection; where two streets cross, a traffic light (a
/// timer on the shared server clock) lets one axis go at a time.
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
    [SerializeField] private float allRedSeconds = 1.5f;
    [SerializeField] private float yellowSeconds = 2.5f;

    [Header("Network")]
    [SerializeField] private float sendInterval = 0.2f;

    [Header("Hits")]
    [SerializeField] private float minHitSpeed = 2.5f;
    [SerializeField] private float hitKnock = 10f;
    [SerializeField] private float hitKnockPerSpeed = 1.6f;

    const float HalfLength = 2.24f, HalfWidth = 0.98f, RingLaneOffset = 0.8f;

    class Node { public Vector3 p; public readonly List<int> outs = new(); public int incoming; public float offset; }
    class Edge { public int from, to, axis; public Vector3 a, b, dir; public float straight; }
    class Car
    {
        public int edge, hop;
        public float d, speed, maxSpeed, stuck;
        public Vector3 pos, fwd;
        public Transform t;
        public Material tail;
        public bool braking;
        public TrafficCarState lastSeen;
    }

    NightManager _night;
    Transform _root;
    float _radius;
    readonly List<Node> _nodes = new();
    readonly List<Edge> _edges = new();
    readonly List<Car> _cars = new();
    readonly Dictionary<int, float> _cornerLen = new();
    readonly List<Vector3> _players = new();
    CityLayout _pendingLayout;
    int _seed;
    float _sendTimer, _hitCooldown;
    static TrafficSystem _instance;

    // Shared visuals.
    GameObject _carModel;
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
        int N(int i, int j) => i * (bz + 1) + j;

        // Streets of constant z (along x): ring edges south +x, north -x; inner ones alternate.
        for (int j = 0; j <= bz; j++)
        {
            int sign = j == 0 ? 1 : j == bz ? -1 : (j % 2 == 1 ? -1 : 1);
            Vector3 inward = j == 0 ? Vector3.forward : j == bz ? Vector3.back : Vector3.zero;
            for (int i = 0; i < bx; i++)
                AddEdge(sign > 0 ? N(i, j) : N(i + 1, j), sign > 0 ? N(i + 1, j) : N(i, j), 0, inward * RingLaneOffset);
        }
        // Streets of constant x (along z): ring edges east +z, west -z; inner ones alternate.
        for (int i = 0; i <= bx; i++)
        {
            int sign = i == bx ? 1 : i == 0 ? -1 : (i % 2 == 1 ? 1 : -1);
            Vector3 inward = i == 0 ? Vector3.right : i == bx ? Vector3.left : Vector3.zero;
            for (int j = 0; j < bz; j++)
                AddEdge(sign > 0 ? N(i, j) : N(i, j + 1), sign > 0 ? N(i, j + 1) : N(i, j), 1, inward * RingLaneOffset);
        }
    }

    void AddEdge(int from, int to, int axis, Vector3 offset)
    {
        var e = new Edge { from = from, to = to, axis = axis, a = _nodes[from].p + offset, b = _nodes[to].p + offset };
        e.dir = (e.b - e.a).normalized;
        e.straight = Mathf.Max(0.1f, (e.b - e.a).magnitude - 2f * _radius);
        _nodes[from].outs.Add(_edges.Count);
        _nodes[to].incoming++;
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

    void Eval(int carId, int e, int hop, float d, out Vector3 pos, out Vector3 fwd)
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

    /// <summary>Can a car on <paramref name="axis"/> enter node <paramref name="node"/> now? Uncontrolled corners always say yes.</summary>
    bool CanGo(int node, int axis, out float green)
    {
        green = 99f;
        var nd = _nodes[node];
        if (nd.incoming < 2) return true;
        float T = Clock + nd.offset;
        float cycle = Mathf.Repeat(T, 2f * phaseSeconds);
        int greenAxis = cycle < phaseSeconds ? 0 : 1;
        float tIn = cycle - greenAxis * phaseSeconds;
        green = phaseSeconds - yellowSeconds - tIn;
        return greenAxis == axis && tIn >= allRedSeconds && green > 0f;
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
    /// False if there's no traffic or no controlled intersection within 12 m.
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
            float d = (t._nodes[i].p - p).sqrMagnitude;
            if (d < bestD && t._nodes[i].incoming >= 2) { bestD = d; best = i; }
        }
        if (best < 0) return false;
        float cycle = Mathf.Repeat(t.Clock + t._nodes[best].offset, 2f * t.phaseSeconds);
        int axis = cycle < t.phaseSeconds ? 0 : 1;
        float tIn = cycle - axis * t.phaseSeconds;
        if (tIn < t.allRedSeconds) return true;
        greenAxis = axis;
        yellow = tIn >= t.phaseSeconds - t.yellowSeconds;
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
                float d = (float)rng.NextDouble() * _edges[e].straight;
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
        Color paint = rng.NextDouble() < taxi ? new Color(0.98f, 0.76f, 0.1f) : palette[rng.Next(palette.Length)]; // taxi yellow
        car.tail = new Material(Lit()) { name = "TailLight" };
        car.tail.SetColor("_BaseColor", new Color(0.5f, 0.03f, 0.03f));
        car.tail.EnableKeyword("_EMISSION");
        car.tail.SetColor("_EmissionColor", new Color(0.8f, 0.05f, 0.03f));

        if (_carModel == null) _carModel = Resources.Load<GameObject>("CityProps/Car");
        if (_carModel != null)
        {
            var model = Instantiate(_carModel, go.transform, false);
            model.name = "Body";
            Material paintMat = SharedMat("Paint" + paint, paint, 0.6f, paint * 0.07f);   // a faint lift so the colour reads at night
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials;
                for (int k = 0; k < mats.Length; k++)
                {
                    string slot = mats[k] != null ? mats[k].name.Replace(" (Instance)", "") : "";
                    mats[k] = slot switch
                    {
                        "Paint" => paintMat,
                        "Glass" => SharedMat("Glass", new Color(0.14f, 0.18f, 0.24f), 0.9f),
                        "Tire" => SharedMat("Tire", new Color(0.03f, 0.03f, 0.03f), 0.2f),
                        "Chrome" => SharedMat("Chrome", new Color(0.6f, 0.6f, 0.62f), 0.85f),
                        "Plate" => SharedMat("Plate", new Color(0.85f, 0.85f, 0.8f), 0.3f),
                        "HeadLight" => SharedMat("HeadLight", new Color(0.9f, 0.9f, 0.8f), 0.5f, new Color(2.5f, 2.4f, 2f)),
                        "TailLight" => car.tail,
                        _ => SharedMat("Trim", new Color(0.16f, 0.16f, 0.18f), 0.4f),
                    };
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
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
        CityLightCuller.Register(l);

        // Solid to players (a kinematic body pushes them; the knock-down comes from CheckHits).
        var col = go.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.75f, 0f);
        col.size = new Vector3(1.9f, 1.4f, 4.4f);
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        return car;
    }

    static Shader Lit() => Shader.Find("Universal Render Pipeline/Lit");

    Material SharedMat(string key, Color c, float smooth, Color? emission = null)
    {
        if (_mats.TryGetValue(key, out var m) && m != null) return m;
        m = new Material(Lit()) { name = key, enableInstancing = true };
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); }
        return _mats[key] = m;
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

        _players.Clear();
        foreach (var p in NetworkPlayer.All) if (p != null) _players.Add(_root.InverseTransformPoint(p.transform.position));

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

        // Lights: stop at the line unless it's green with time to clear.
        float toLine = E.straight - 0.5f - c.d;
        if (toLine > -0.3f && !CanGo(E.to, E.axis, out _))
            target = Mathf.Min(target, toLine <= 0.2f ? 0f : Mathf.Sqrt(2f * braking * toLine));

        // Cars and players ahead.
        Vector3 right = Vector3.Cross(Vector3.up, c.fwd);
        float range = c.stuck > 6f ? lookAhead * 0.35f : lookAhead;   // a stuck car creeps past whatever's blocking it
        bool emergency = false, playerAhead = false;
        for (int k = 0; k < _cars.Count; k++)
        {
            if (k == id) continue;
            Vector3 rel = _cars[k].pos - c.pos;
            float f = Vector3.Dot(rel, c.fwd);
            if (f <= 0f || f > range || Mathf.Abs(Vector3.Dot(rel, right)) > 1.9f) continue;
            float gap = f - 2f * HalfLength - 1.5f;
            target = Mathf.Min(target, Mathf.Max(0f, Mathf.Min(gap / 1.1f, Mathf.Sqrt(2f * braking * Mathf.Max(0f, gap)))));
            if (gap < 2f) emergency = true;
        }
        foreach (var p in _players)
        {
            Vector3 rel = p - c.pos; rel.y = 0f;
            float f = Vector3.Dot(rel, c.fwd);
            if (f <= 0f || f > range || Mathf.Abs(Vector3.Dot(rel, right)) > HalfWidth + 0.7f) continue;
            float gap = f - HalfLength - 1.2f;
            target = Mathf.Min(target, Mathf.Max(0f, Mathf.Sqrt(2f * emergencyBraking * Mathf.Max(0f, gap))));
            playerAhead = true;
            if (gap < 6f) emergency = true;
        }

        float decel = emergency ? emergencyBraking : braking;
        c.speed = target < c.speed ? Mathf.Max(target, c.speed - decel * dt) : Mathf.Min(target, c.speed + acceleration * dt);
        c.braking = target < c.speed + 0.1f && c.speed > 0.5f || c.speed < 0.3f;
        c.stuck = c.speed < 0.3f && toLine > 1f ? c.stuck + dt : 0f;
        if (c.tail != null) c.tail.SetColor("_EmissionColor", c.braking ? new Color(3f, 0.15f, 0.08f) : new Color(0.8f, 0.05f, 0.03f));
        _ = playerAhead; // (horn: hook for audio later)

        c.d += c.speed * dt;
        float len = EdgeLength(id, c.edge, c.hop);
        int guard = 0;
        while (c.d >= len && guard++ < 4)
        {
            c.d -= len;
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
                c.edge = s.edge; c.hop = s.hop; c.d = s.d; c.speed = s.speed;
            }
            else
            {
                c.d += diff * 0.35f;
                c.speed = Mathf.Lerp(c.speed, s.speed, 0.5f);
                if (c.d < 0f && s.hop != c.hop) { c.edge = s.edge; c.hop = s.hop; c.d = s.d; }
            }
        }
    }

    /// <summary>The local player's owner checks it against every car: a moving car knocks you flat.</summary>
    void CheckHits()
    {
        var me = NetworkPlayer.Local;
        if (me == null || Time.time < _hitCooldown) return;
        Vector3 p = _root.InverseTransformPoint(me.transform.position);
        foreach (var c in _cars)
        {
            if (c.speed < minHitSpeed) continue;
            Vector3 rel = p - c.pos; rel.y = 0f;
            Vector3 right = Vector3.Cross(Vector3.up, c.fwd);
            float f = Vector3.Dot(rel, c.fwd), l = Vector3.Dot(rel, right);
            if (Mathf.Abs(f) > HalfLength + 0.4f || Mathf.Abs(l) > HalfWidth + 0.4f) continue;
            Vector3 dirLocal = (c.fwd + right * Mathf.Sign(l) * 0.6f).normalized;
            Vector3 dir = _root.TransformDirection(dirLocal);
            me.ApplyHitLocal(dir * (hitKnock + c.speed * hitKnockPerSpeed), true);
            _hitCooldown = Time.time + 1.5f;
            break;
        }
    }
}
