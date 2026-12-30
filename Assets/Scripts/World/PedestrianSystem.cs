using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Street life: people walking around the blocks, small groups hanging out by bar doors and on the
/// street, and a few patrons in the meeting bar. Added to the NightManager object at runtime.
///
/// Ownership: local scenery on every machine, nothing is sent over the network. Who exists, how they look
/// and where they stand comes from the city seed; a walker's position along its route is a function of the shared
/// server clock, so everyone sees the same crowd in the same place. The route is planned once, when the city is built,
/// against the real colliders (<see cref="Track"/>, <see cref="PlanRoute"/>): it weaves round whatever stands on the
/// sidewalk, and where the sidewalk is blocked right across, the walker turns round there instead of getting stuck. The
/// only local part is the dodge: walkers step aside, slow down or wait for players, each other and loose props.
///
/// The seed selects a painted Humanoid prefab independently of the layout RNG.
///
/// Reactions: every person has a <see cref="PedestrianBody"/> with a stable id (walkers 0.., everyone else
/// 10000..; same on every machine). PedestrianNet (added here) turns hits into host-decided reactions; while a
/// body is Busy this system leaves it alone and only updates where it belongs.
/// </summary>
public class PedestrianSystem : MonoBehaviour
{
    [SerializeField] private int fallbackWalkers = 36;
    [Tooltip("Room walkers leave between their own middle and a player's, another person's or a loose prop's (m).")]
    [SerializeField] private float playerRoom = 0.95f, personRoom = 0.7f, propRoom = 0.65f;
    [Tooltip("Someone held up this long squeezes past people and props (never through a player).")]
    [SerializeField] private float patience = 2.5f;
    [Tooltip("People farther than this from the camera aren't drawn (their animators then cull too). The fog hides the cut.")]
    [SerializeField] private float drawDistance = 65f;
    [Tooltip("People this close turn their heads to watch a staggering or fallen player (m).")]
    [SerializeField] private float gawkRadius = 7f;

    static readonly int SpeedId = Animator.StringToHash("Speed");
    static readonly int DrunkId = Animator.StringToHash("Drunk");

    class Walker
    {
        public Transform t; public Animator anim;
        public int block; public float speed;
        public Track track;
        public float[] route;                        // planned lane per column, from column 'start' on
        public int start, dir; public bool loop;     // loop = all the way round; otherwise back and forth
        public float length, offset;                 // metres of route; metres already walked at clock 0
        public float distance, lane, slow = 1f, held, squeeze, pace;   // distance only ever grows; lane = metres out from the building line
        public bool started;
        public PedestrianBody body;
    }

    class Idler
    {
        public Transform t, head; public Animator anim;
        public int group; public float phase;
        public Quaternion look = Quaternion.identity;
        public PedestrianBody body;
        public CrowdLife life;
    }

    NightManager _night;
    CityLayout _pendingLayout, _layout;
    Transform _root;
    GameObject[] _cast;

    static readonly string[] CastNames = { "NPC/Jock", "NPC/Curls", "NPC/Varsity" };
    /// <summary>The bodies strangers are picked from. The older pair stands in if the new cast was never built.</summary>
    public static GameObject[] Cast()
    {
        var cast = new GameObject[CastNames.Length];
        for (int i = 0; i < cast.Length; i++) if (!(cast[i] = Resources.Load<GameObject>(CastNames[i]))) cast = null;
        if (cast != null) return cast;
        var denim = Resources.Load<GameObject>("NPC/Denim"); var bomber = Resources.Load<GameObject>("NPC/Bomber");
        return denim && bomber ? new[] { denim, bomber } : null;
    }
    readonly List<Walker> _walkers = new();
    readonly List<Idler> _idlers = new();
    readonly List<Vector3> _groupCenters = new();
    readonly List<Transform> _streetPeople = new();   // vendors and rivals: they turn up after the routes are planned
    readonly List<(Vector3 at, float room, Walker who, bool player)> _inTheWay = new();   // root-local, this frame
    readonly List<(Transform t, Renderer[] rends, bool indoors)> _vis = new();   // distance culling
    readonly HashSet<Transform> _hidden = new();
    float _nextCull;
    float _sidewalk, _curbY;
    int _seed;
    [SerializeField] NpcCombatProfile angryPedestrian = new();
    Vector4 _mix = new(0.55f, 0.2f, 0.15f, 0.1f);
    readonly List<Vector3> _gawk = new();   // heads of players worth staring at
    readonly Dictionary<int, PedestrianBody> _bodies = new();

    public static PedestrianSystem Instance { get; private set; }
    /// <summary>The pedestrian with this id, or null.</summary>
    public PedestrianBody Find(int id) => _bodies.TryGetValue(id, out var b) ? b : null;
    /// <summary>Every pedestrian body (tests, debugging).</summary>
    internal CityLayout Layout => _pendingLayout == null ? _layout : null;
    internal void AddEncounterPerson(int id,int group,Vector3 world,Vector3 forward,bool rival,bool enforcer=false,bool solid=false,NpcCombatProfile profile=null)
    {
        // Already a world position: the stands are placed on the real street.
        int seed = _seed ^ (id*7919);
        var (t,anim,body) = Spawn(id,rival ? "Rival" : "Street vendor",seed,_root,
            _root.InverseTransformPoint(world),forward,.15f,rival||solid,rival:rival,enforcer:enforcer,profile:profile);
        _idlers.Add(new Idler { life=Life(anim), t=t,anim=anim,head=Head(anim),group=group,phase=Hash01(seed,2)*10f,body=body });
        _streetPeople.Add(t);
    }

    /// <summary>Somebody from the crowd who isn't in it: no body to bump into, no id, no thoughts. The caller's to throw away.</summary>
    internal Animator Loner(int seed, Vector3 world, Vector3 forward, Transform parent)
    {
        var (t, anim, _) = Spawn(-1, "Loner", seed, parent, parent.InverseTransformPoint(world), forward, 0f, false);
        if (t != null && anim == null) { Destroy(t.gameObject); return null; }
        return anim;
    }

    public bool HasBuilt(CityLayout layout) => _layout == layout;

    /// <summary>
    /// Somebody leaves the crowd for good: no route, no reactions, nobody finds them by id again. The object stays and
    /// belongs to whoever took it (a skin suit coming apart, NightManager.Skins.cs). Null if there is nobody with that id.
    /// </summary>
    internal Transform Take(int id)
    {
        if (!_bodies.TryGetValue(id, out var body) || body == null) return null;
        var t = body.transform;
        _bodies.Remove(id);
        _walkers.RemoveAll(w => w.t == t);
        _idlers.RemoveAll(i => i.t == t);
        _streetPeople.Remove(t);
        for (int i = _vis.Count - 1; i >= 0; i--)
        {
            if (_vis[i].Item1 != t) continue;
            SetDrawn(_vis[i].Item2, true);
            _vis.RemoveAt(i);
        }
        _hidden.Remove(t);
        body.enabled = false;
        foreach (var c in t.GetComponents<Collider>()) c.enabled = false;
        return t;
    }
    public IEnumerable<PedestrianBody> Bodies => _bodies.Values;

    void Awake()
    {
        Instance = this;
        _night = GetComponent<NightManager>();
        if (GetComponent<PedestrianNet>() == null) gameObject.AddComponent<PedestrianNet>();
        if (GetComponent<CityNavMesh>() == null) gameObject.AddComponent<CityNavMesh>();
    }
    void OnEnable() => CityLayout.Built += OnCityBuilt;
    void OnDisable() { CityLayout.Built -= OnCityBuilt; Clear(); }

    void OnCityBuilt(CityLayout layout) => _pendingLayout = layout;   // build next Update, after the generator is done

    float Clock
    {
        get
        {
            var nm = NetworkManager.Singleton;
            return nm != null && nm.IsListening ? (float)nm.ServerTime.Time : Time.time;
        }
    }

    // ─────────────────────────── building ───────────────────────────

    void Clear()
    {
        foreach (var w in _walkers) if (w.t != null) Destroy(w.t.gameObject);
        foreach (var i in _idlers) if (i.t != null) Destroy(i.t.gameObject);
        _walkers.Clear(); _idlers.Clear(); _groupCenters.Clear(); _streetPeople.Clear();
        _vis.Clear(); _hidden.Clear(); _bodies.Clear();
        _layout = null;
        _root = null;
    }

    /// <summary>One person, dressed from <paramref name="seed"/>. Root-local position, facing <paramref name="facing"/>.</summary>
    (Transform t, Animator anim, PedestrianBody body) Spawn(int id, string name, int seed, Transform parent, Vector3 pos, Vector3 facing, float drunk, bool solid, GameObject nativeOutfit = null, bool rival = false, bool enforcer = false, bool indoors = false, NpcCombatProfile profile = null)
    {
        if (!rival && !indoors && Twists.Now == Twist.DrunkTown) drunk = Mathf.Max(drunk, .55f + .4f * Hash01(seed, 57));
        var tpl = _cast[Mathf.Min(_cast.Length - 1, (int)(Hash01(seed, 23) * _cast.Length))];
        if (Hash01(seed, 91) < .2f)
        {
            var regular = Resources.Load<GameObject>("NPC/Regular");
            if (regular) tpl = regular;
        }
        var go = Instantiate(nativeOutfit ? nativeOutfit : tpl, parent, false);
        go.name = name;
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.LookRotation(facing.sqrMagnitude > 0.001f ? facing : Vector3.forward);
        var anim = go.GetComponentInChildren<Animator>();
        if (anim != null)
        {
            if (!nativeOutfit || anim.GetComponent<FixedOutfit>()) PaintedOutfit.DressCrowd(anim, seed);
            anim.SetFloat(DrunkId, drunk);
            anim.SetFloat(SpeedId, 0f);
            anim.speed = 0.9f + 0.2f * Hash01(seed, 3);
            anim.Play("Locomotion", 0, Hash01(seed, 4));   // don't all breathe in step
        }
        if (solid)
        {
            // Something to bump into: players can't walk through people (kinematic, moved by us).
            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.9f, 0f); col.radius = 0.28f; col.height = 1.8f;
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
        }
        _vis.Add((go.transform, go.GetComponentsInChildren<Renderer>(true), indoors));
        PedestrianBody body = null;
        if (solid)
        {
            body = go.AddComponent<PedestrianBody>();
            var personality = rival ? PedPersonality.Grumpy : PickPersonality(seed, drunk);
            body.Init(id, drunk, personality, anim,
                rival ? profile ?? NpcCombatProfile.Rival(enforcer) : personality == PedPersonality.Grumpy ? angryPedestrian : null);
            _bodies[id] = body;
        }
        if (anim != null && anim.isHuman) anim.gameObject.AddComponent<CrowdLife>().Init(seed, drunk, body);
        return (go.transform, anim, body);
    }

    /// <summary>Seeded, so the same person has the same temper on every machine. Properly drunk people are the drunk type.</summary>
    PedPersonality PickPersonality(int seed, float drunk)
    {
        if (drunk > 0.5f) return PedPersonality.Drunk;
        float total = Mathf.Max(0.0001f, _mix.x + _mix.y + _mix.z + _mix.w);
        float r = Hash01(seed, 11) * total;
        if ((r -= _mix.x) < 0f) return PedPersonality.Calm;
        if ((r -= _mix.y) < 0f) return PedPersonality.Timid;
        if ((r -= _mix.z) < 0f) return PedPersonality.Grumpy;
        return PedPersonality.Filmer;
    }

    void Build(CityLayout L)
    {
        Clear();
        _layout = L;
        _root = L.root;
        _seed = L.seed;
        _sidewalk = L.sidewalkWidth;
        _curbY = L.sidewalkHeight;
        if (L.theme != null) _mix = L.theme.pedestrianMix;
        _cast = Cast();
        if (_cast == null)
        {
            Debug.LogError("Missing crowd models. Run BarCrawl/Build NPC Prefabs.");
            return;
        }
        var rng = new System.Random(L.seed ^ 0x9ED5);
        int id = 0;

        // Groups hanging out: by every bar door, a couple by the meeting bar, and a few random spots.
        foreach (var f in L.frontages)
        {
            if (!f.usable || !f.hasDoor) continue;
            bool want = f.isBar || f.isMeeting || rng.NextDouble() < 0.08;
            if (!want) continue;
            Vector3 side = Vector3.Cross(Vector3.up, f.normal);
            Vector3 door = f.front + side * f.doorOffset;
            float sgn = rng.NextDouble() < 0.5 ? -1f : 1f;
            int size = f.isBar || f.isMeeting ? 3 + rng.Next(2) : 2 + rng.Next(2);
            Vector3 center = door + side * sgn * (1.9f + 0.4f * (float)rng.NextDouble()) + f.normal * 1.05f;
            if (Mathf.Abs(f.doorOffset + sgn * 2.3f) > f.width * 0.5f + 0.5f) center = door - side * sgn * 2f + f.normal * 1.05f;
            AddGroup(L, center, size, rng, ref id, f.isBar || f.isMeeting ? 0.35f : 0.1f);
        }

        // And wherever there's something going on.
        foreach (var a in L.areas)
            if (a.people > 0) AddGroup(L, a.peopleAt, a.people, rng, ref id, a.drunk);

        // Walkers around the blocks (the boundary ring has no loop; they'd walk into dead-end corners).
        int walkers = L.theme != null ? L.theme.pedestrians : fallbackWalkers;
        if (L.blocks.Count > 0)
        {
            Physics.SyncTransforms();   // the groups above are standing on the sidewalk now
            var tracks = new Track[L.blocks.Count];
            for (int k = 0; k < walkers; k++)
            {
                float drunk = (float)rng.NextDouble() < 0.3f ? 0.35f + 0.4f * (float)rng.NextDouble() : 0.1f * (float)rng.NextDouble();
                var w = new Walker { speed = (drunk > 0.3f ? 0.8f : 1.05f) + 0.4f * (float)rng.NextDouble() };
                for (int attempt = 0; attempt < 12 && w.route == null; attempt++)
                {
                    int b = rng.Next(L.blocks.Count);
                    w.block = b;
                    w.track = tracks[b] ??= new Track(this, L.blocks[b]);
                    w.dir = rng.NextDouble() < 0.5 ? 1 : -1;
                    // Opposite directions keep to different halves of the sidewalk.
                    float lane = w.dir > 0 ? 0.65f + 0.5f * (float)rng.NextDouble() : _sidewalk - 1.15f - 0.5f * (float)rng.NextDouble();
                    PlanRoute(w, lane, rng.Next(w.track.columns), attempt < 8 ? 14f : 6f);
                }
                if (w.route == null) continue;   // nowhere to walk: a smaller crowd beats someone stuck
                w.offset = (float)rng.NextDouble() * (w.loop ? w.length : 2f * w.length);
                int s = L.seed * 131 + 7 + k * 977;
                var (t, anim, body) = Spawn(k, $"Walker_{k}", s, _root, Vector3.zero, Vector3.forward, drunk, true);
                if (t == null) break;
                w.t = t; w.anim = anim; w.body = body;
                _walkers.Add(w);
            }
        }

        // Patrons in the bars. Crawl bars: group = (bar + 1) * 1000 + role (100 at the counter, 201 dancing, else chatting).
        var city = CityGenerator.Instance;
        if (city != null)
            foreach (var (spot, group) in city.PatronSpots)
            {
                if (spot == null) continue;
                int s = L.seed * 31 + 900 + id;
                float drunk = 0.2f + 0.5f * Hash01(s, 1);
                if (group >= 1000)
                {
                    int bar = group / 1000 - 1, role = group % 1000;
                    // Every other regular in a biker bar is looking for a reason.
                    if (BarConcept.At(L.seed, bar).Kind == BarKind.Biker && id % 2 == 0)
                    {
                        drunk = .3f;
                        for (int tries = 0; tries < 60 && PickPersonality(s, drunk) != PedPersonality.Grumpy; tries++) s += 7919;
                    }
                    var (pt, pa, pb) = Spawn(10000 + id, $"Patron_{id}", s, spot.parent, spot.localPosition, spot.localRotation * Vector3.forward, drunk, true, indoors: true);
                    id++;
                    if (pt == null) break;
                    if (role is 100 or 201) DivePatron.Dress(pa, pb, role, id, city.PintMaterial);
                    else foreach (var mesh in pt.GetComponentsInChildren<Renderer>(true)) mesh.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    _idlers.Add(new Idler { life = Life(pa), t = pt, anim = pa, head = Head(pa), group = 1000 + group, phase = Hash01(s, 2) * 10f, body = pb });
                    continue;
                }
                // Cycle original single-renderer models across the dance floor.
                // Mix in the modular wardrobe at tables and around the pool table.
                GameObject native = null;
                if (city.MeetingBarName == "THE DIVE" && (group == 201 || id % 2 == 0 || group == 100))
                {
                    int model = (int)(((uint)id + (uint)L.seed) % (uint)(_cast.Length + 1));
                    native = model == 0 ? Resources.Load<GameObject>("NPC/Regular") : _cast[model - 1];
                }
                var (t, anim, body) = Spawn(10000 + id, $"Patron_{id}", s, spot.parent, spot.localPosition, spot.localRotation * Vector3.forward, drunk, true, native);
                id++;
                if (t == null) break;
                if (city.MeetingBarName == "THE DIVE")
                    DivePatron.Dress(anim, body, group, id, city.PintMaterial);
                _idlers.Add(new Idler { life = Life(anim), t = t, anim = anim, head = Head(anim), group = 1000 + group, phase = Hash01(s, 2) * 10f, body = body });
            }
    }

    void AddGroup(CityLayout L, Vector3 center, int size, System.Random rng, ref int id, float drunkBias)
    {
        int g = _groupCenters.Count;
        _groupCenters.Add(center);
        float a0 = (float)rng.NextDouble() * Mathf.PI * 2f;
        for (int i = 0; i < size; i++)
        {
            float a = a0 + i * Mathf.PI * 2f / size + ((float)rng.NextDouble() - 0.5f) * 0.5f;
            float r = 0.55f + 0.12f * (float)rng.NextDouble();
            Vector3 p = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
            p.y = _curbY;
            float drunk = Mathf.Clamp01(drunkBias + 0.4f * (float)rng.NextDouble() - 0.1f);
            float phase = (float)rng.NextDouble() * 10f;
            if (!L.ClearAt(p,.4f)) continue;
            L.Reserve(p,.34f,.34f);
            int s = L.seed * 17 + 500 + id;
            Vector3 stand = L.warp != null ? L.warp.Point(p) : p, mid = L.warp != null ? L.warp.Point(center) : center;
            var (t, anim, body) = Spawn(10000 + id, $"Hangout_{id}", s, _root, stand, new Vector3(mid.x - stand.x, 0f, mid.z - stand.z), drunk, true);
            id++;
            if (t == null) return;
            _idlers.Add(new Idler { life = Life(anim), t = t, anim = anim, head = Head(anim), group = g, phase = phase, body = body });
        }
    }

    static CrowdLife Life(Animator a) => a != null ? a.GetComponent<CrowdLife>() : null;
    static Transform Head(Animator a) => a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.Head) : null;

    static float Hash01(int a, int b)
    {
        uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663);
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return (h & 0xFFFFFF) / (float)0x1000000;
    }

    /// <summary>Walkers keep their loops on the flat plan; this is where that is on the bent street.</summary>
    Vector3 Street(Vector3 flat) => _layout?.warp != null ? _layout.warp.Street(flat) : flat;
    Vector3 Heading(Vector3 flat, Vector3 dir) => _layout?.warp != null ? _layout.warp.Along(flat, dir) : dir;

    // ─────────────────────────── routes ───────────────────────────

    const float LaneStep = 0.2f, LaneMargin = 0.4f;

    /// <summary>
    /// The sidewalk round one block: s metres along it (counter-clockwise, along the middle of the sidewalk, rounding the
    /// corners) and a lane, metres out from the building line. Knows which spots are free of solid things, measured
    /// against the finished, bent city, so it's right wherever a prop ended up. Same on every machine.
    /// </summary>
    sealed class Track
    {
        public readonly int columns, lanes;
        public readonly float length, step;
        readonly Vector3 _centre; readonly float _hx, _hz, _bend;
        readonly bool[] _free;

        static readonly Vector3[] Along = { Vector3.right, Vector3.forward, Vector3.left, Vector3.back };
        static readonly Vector3[] Out = { Vector3.back, Vector3.right, Vector3.forward, Vector3.left };
        static readonly Collider[] Hits = new Collider[32];

        public Track(PedestrianSystem o, CityLayout.Block b)
        {
            _centre = b.center; _hx = b.size.x * 0.5f; _hz = b.size.y * 0.5f;
            _bend = Mathf.PI * 0.25f * o._sidewalk;                     // a quarter turn, mid-sidewalk
            length = 4f * (_hx + _hz) + 4f * _bend;
            columns = Mathf.CeilToInt(length / 0.5f);
            step = length / columns;
            lanes = Mathf.FloorToInt((o._sidewalk - 2f * LaneMargin) / LaneStep + 0.01f) + 1;
            _free = new bool[columns * lanes];
            for (int c = 0; c < columns; c++)
            for (int l = 0; l < lanes; l++)
            {
                At(c * step, Lane(l), out var p, out _, out _);
                p.y = o._curbY;
                Vector3 w = o._root.TransformPoint(o.Street(p));
                int n = Physics.OverlapCapsuleNonAlloc(w + Vector3.up * 0.36f, w + Vector3.up * 1.48f, 0.32f, Hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool free = true;
                // Players and loose things move on (and aren't in the same place on every machine); people in groups stay.
                for (int i = 0; i < n && free; i++) free = Hits[i].attachedRigidbody != null && Hits[i].GetComponentInParent<PedestrianBody>() == null;
                _free[c * lanes + l] = free;
            }
        }

        public static float Lane(int l) => LaneMargin + l * LaneStep;
        public int Wrap(int c) => (c % columns + columns) % columns;
        public bool Free(int column, int lane) => _free[Wrap(column) * lanes + lane];
        public bool Free(float s, float lane)
        {
            float at = Mathf.Clamp((lane - LaneMargin) / LaneStep, 0f, lanes - 1f);
            int c = Mathf.RoundToInt(s / step);
            return Free(c, Mathf.FloorToInt(at + 0.02f)) && Free(c, Mathf.CeilToInt(at - 0.02f));
        }

        /// <summary>Flat-plan position, travel direction (toward +s) and the way to the street.</summary>
        public void At(float s, float lane, out Vector3 pos, out Vector3 fwd, out Vector3 outward)
        {
            s = Mathf.Repeat(s, length);
            for (int k = 0; ; k = (k + 1) % 4)
            {
                float side = 2f * (k % 2 == 0 ? _hx : _hz), across = k % 2 == 0 ? _hz : _hx;
                if (s < side)
                {
                    fwd = Along[k]; outward = Out[k];
                    pos = _centre + Along[k] * (s - side * 0.5f) + Out[k] * (across + lane);
                    return;
                }
                s -= side;
                if (s < _bend || k == 3)
                {
                    float a = Mathf.Min(s / _bend, 1f) * Mathf.PI * 0.5f;
                    Vector3 next = Out[(k + 1) % 4];
                    outward = Out[k] * Mathf.Cos(a) + next * Mathf.Sin(a);
                    fwd = next * Mathf.Cos(a) - Out[k] * Mathf.Sin(a);
                    pos = _centre + Along[k] * (side * 0.5f) + Out[k] * across + outward * lane;
                    return;
                }
                s -= _bend;
            }
        }
    }

    /// <summary>
    /// Finds a way along the track that stays near <paramref name="lane"/> and steps round everything solid. All the way
    /// round if there is one, otherwise the longest stretch through <paramref name="column"/>, walked back and forth.
    /// Leaves route null if that's shorter than <paramref name="least"/> metres.
    /// </summary>
    static void PlanRoute(Walker w, float lane, int column, float least)
    {
        var t = w.track;
        int home = -1;
        for (int l = 0; l < t.lanes; l++)
            if (t.Free(column, l) && (home < 0 || Mathf.Abs(Track.Lane(l) - lane) < Mathf.Abs(Track.Lane(home) - lane))) home = l;
        if (home < 0) return;

        var ahead = Way(1, true);
        if (ahead.Count == t.columns + 1)
        {
            w.loop = true; w.start = column; w.length = t.length;
            w.route = ahead.ToArray();
            return;
        }
        var back = Way(-1, false);
        // Turn round a step short of whatever is in the way.
        for (int i = 0; i < 2; i++) { if (ahead.Count > 1) ahead.RemoveAt(ahead.Count - 1); if (back.Count > 1) back.RemoveAt(back.Count - 1); }
        int n = back.Count - 1 + ahead.Count;
        if ((n - 1) * t.step < least) return;
        w.loop = false; w.dir = 1; w.start = column - (back.Count - 1); w.length = (n - 1) * t.step;
        w.route = new float[n];
        for (int i = 0; i < back.Count; i++) w.route[back.Count - 1 - i] = back[i];
        for (int i = 1; i < ahead.Count; i++) w.route[back.Count - 1 + i] = ahead[i];

        // Cheapest lane per column, one lane sideways per column at most; as far as it goes, once round at most.
        List<float> Way(int dir, bool close)
        {
            var from = new int[t.columns + 1, t.lanes];
            var cost = new float[t.lanes]; var next = new float[t.lanes];
            for (int l = 0; l < t.lanes; l++) cost[l] = l == home ? 0f : float.MaxValue;
            int reach = 0, end = home;
            for (int c = 1; c <= t.columns; c++)
            {
                int best = -1;
                for (int l = 0; l < t.lanes; l++)
                {
                    next[l] = float.MaxValue;
                    if (!t.Free(column + dir * c, l)) continue;
                    for (int m = Mathf.Max(0, l - 1); m <= Mathf.Min(t.lanes - 1, l + 1); m++)
                    {
                        // Sideways between two spots only if the lane it leaves is clear there too: no cutting corners.
                        if (cost[m] == float.MaxValue || m != l && !t.Free(column + dir * (c - 1), l) && !t.Free(column + dir * c, m)) continue;
                        float v = cost[m] + Mathf.Abs(Track.Lane(l) - lane) + (m != l ? 0.35f : 0f);
                        if (v < next[l]) { next[l] = v; from[c, l] = m; }
                    }
                    if (next[l] < float.MaxValue && (best < 0 || next[l] < next[best])) best = l;
                }
                if (best < 0) break;
                if (c == t.columns && close && next[home] < float.MaxValue) best = home;   // back where it began
                else if (c == t.columns) break;
                reach = c; end = best;
                (cost, next) = (next, cost);
            }
            var way = new List<float>(reach + 1);
            for (int c = reach, l = end; c >= 0; l = from[c, l], c--) way.Add(Track.Lane(l));
            way.Reverse();
            return way;
        }
    }

    /// <summary>Where on its track a walker is after <paramref name="distance"/> metres, which way it's heading and its planned lane there.</summary>
    static void Route(Walker w, float distance, out float s, out int heading, out float lane)
    {
        float along;
        if (w.loop) { heading = w.dir; along = Mathf.Repeat(heading * distance, w.length); }
        else
        {
            along = Mathf.Repeat(distance, 2f * w.length);
            heading = along < w.length ? 1 : -1;
            if (heading < 0) along = 2f * w.length - along;
        }
        s = w.start * w.track.step + along;
        float at = Mathf.Clamp(along / w.track.step, 0f, w.route.Length - 1f);
        int i = Mathf.Min((int)at, w.route.Length - 2);
        lane = Mathf.Lerp(w.route[i], w.route[i + 1], at - i);
    }

    /// <summary>Root-local position in the bent city, with the heading (toward +s) and the way to the street.</summary>
    void Stand(Walker w, float s, float lane, out Vector3 pos, out Vector3 fwd, out Vector3 outward)
    {
        w.track.At(s, lane, out var flat, out fwd, out outward);
        flat.y = _curbY;
        fwd = Heading(flat, fwd); outward = Heading(flat, outward);
        pos = Street(flat);
    }

    /// <summary>The lane to be in: near the planned one, free here and just ahead, and past everyone in the way. False if there's none.</summary>
    bool PickLane(Walker w, float s, int heading, float planned, Vector3 at, Vector3 fwd, Vector3 outward, out float lane)
    {
        lane = planned;
        bool clear = true;
        float best = float.MaxValue;
        bool Blocked(float x)
        {
            foreach (var (p, room, who, player) in _inTheWay)
            {
                if (who == w || !player && w.squeeze > 0f) continue;
                float dx = p.x - at.x, dz = p.z - at.z;
                if (dx * dx + dz * dz > 6.5f) continue;
                float ahead = dx * fwd.x + dz * fwd.z, side = dx * outward.x + dz * outward.z;
                if (ahead < -0.2f || ahead > 2.4f) continue;
                if (Mathf.Abs(w.lane + side - x) < room) return true;
            }
            return false;
        }
        if (!Blocked(planned)) return true;
        for (int l = 0; l < w.track.lanes; l++)
        {
            float x = Track.Lane(l), cost = Mathf.Abs(x - planned) + 0.6f * Mathf.Abs(x - w.lane);
            if (cost >= best || !w.track.Free(s, x) || !w.track.Free(s + heading * 0.8f, x) || !w.track.Free(s + heading * 1.6f, x) || Blocked(x)) continue;
            best = cost; lane = x;
        }
        if (best == float.MaxValue) { clear = false; lane = w.lane; }
        return clear;
    }

    // ─────────────────────────── update ───────────────────────────

    void Update()
    {
        var city = _night != null ? _night.City : CityGenerator.Instance;
        if (city == null || !city.HasCity) { if (_walkers.Count + _idlers.Count > 0) Clear(); return; }
        if (_pendingLayout != null) { var L = _pendingLayout; _pendingLayout = null; Build(L); }
        if (_root == null) return;

        float now = Clock, dt = Time.deltaTime;
        if (Time.unscaledTime >= _nextCull) { _nextCull = Time.unscaledTime + 0.25f; CullFar(); }
        var players = NetworkPlayer.All;
        Gawk(players);
        if (BlackoutLook.Stare is Vector3 stare)
            foreach (var b in _bodies.Values) if (b != null && !b.Busy && b.IK != null) b.IK.Look(b.transform.position + Vector3.up * 1.6f + Clamp(b.transform, stare), 1f);
        _inTheWay.Clear();
        foreach (var p in players) if (p != null) _inTheWay.Add((_root.InverseTransformPoint(p.transform.position), playerRoom, null, true));
        foreach (var w in _walkers) if (w.t != null && w.started) _inTheWay.Add((w.t.localPosition, personRoom, w, false));
        foreach (var p in _streetPeople) if (p != null) _inTheWay.Add((_root.InverseTransformPoint(p.position), propRoom + 0.3f, null, false));
        if (_night != null && _night.CurrentPhase == NightPhase.Run)
            foreach (var stop in _night.ReviewStops)
                if (stop.Kind != NightManager.StreetKind.Rivals) _inTheWay.Add((_root.InverseTransformPoint(stop.Position), propRoom + 0.15f, null, false));
        foreach (var p in GrabbableProp.All) if (p != null && !p.IsHeld) _inTheWay.Add((_root.InverseTransformPoint(p.transform.position), propRoom, null, false));
        foreach (var w in _walkers)
        {
            if (w.t == null) continue;
            // Where the shared clock says this walker is; waiting for someone only holds it up locally, then it catches up.
            float target = w.offset + w.speed * now;
            if (!w.started) { w.distance = target; Route(w, target, out _, out _, out w.lane); }
            if (w.body != null && w.body.Busy)
            {
                // Reacting: leave the body alone. Home is the spot where they left the route (so the walk back never
                // cuts a block corner); once back they hurry along it until the clock catches up with them.
                Route(w, w.distance, out float hs, out int hh, out _);
                Stand(w, hs, w.lane, out var home, out var hf, out _);
                w.body.HomeWorld = _root.TransformPoint(home);
                w.body.HomeRotation = _root.rotation * Quaternion.LookRotation(hf * hh);
                w.pace = 0f; w.held = 0f;
                // Camera culling is local. A distant client may still be fighting this walker.
                continue;
            }
            if (w.body != null && w.body.JustReturned) w.body.JustReturned = false;
            float lag = target - w.distance;
            // Nobody sees it, or the clock itself jumped: just be there.
            if (Mathf.Abs(lag) > 45f || Mathf.Abs(lag) > 1f && _hidden.Contains(w.t)) { w.distance = target; lag = 0f; Route(w, target, out _, out _, out w.lane); }

            Route(w, w.distance, out float s, out int heading, out float planned);
            Stand(w, s, w.lane, out var at, out var fwd, out var outward);
            fwd *= heading;
            bool open = PickLane(w, s, heading, planned, at, fwd, outward, out float want);
            bool hush = BlackoutLook.Stare.HasValue;   // the lights are doing something: nobody takes another step
            if (hush) open = false;
            w.slow = Mathf.MoveTowards(w.slow, open ? Mathf.Abs(want - w.lane) > 0.5f ? 0.6f : 1f : 0f, (open ? 2f : 5f) * dt);
            w.held = open || hush ? 0f : w.held + dt;
            w.squeeze -= dt;
            if (w.held > patience) { w.squeeze = 2.5f; w.held = 0f; }

            float before = w.distance, laneBefore = w.lane;
            w.distance += w.speed * w.slow * (1f + Mathf.Clamp(lag * 0.5f, -0.3f, 1.1f)) * dt;
            // Sideways about as fast as the walk allows, so nobody slides across the pavement.
            float lane = Mathf.MoveTowards(w.lane, want, (0.35f + 0.75f * w.slow) * dt);
            Route(w, w.distance, out s, out heading, out planned);
            if (!w.track.Free(s, lane) && Mathf.Abs(lane - planned) > 0.05f)
            {
                if (w.track.Free(s, w.lane)) lane = w.lane;                                        // not yet: finish passing it first
                else { w.distance = before; lane = Mathf.MoveTowards(w.lane, planned, 0.8f * dt); }   // get back to the route, then go on
                Route(w, w.distance, out s, out heading, out planned);
            }
            w.lane = lane;
            Stand(w, s, w.lane, out at, out fwd, out outward);
            Vector3 moved = at - w.t.localPosition;
            w.t.localPosition = at;
            Quaternion face = Quaternion.LookRotation(fwd * heading + outward * Mathf.Clamp((w.lane - laneBefore) / Mathf.Max(dt, 0.001f), -0.6f, 0.6f) * 0.7f);
            w.t.localRotation = w.started ? Quaternion.Slerp(w.t.localRotation, face, 1f - Mathf.Exp(-8f * dt)) : face;
            // The legs follow what the body really does: someone who waits stands still.
            float real = w.started && dt > 0f ? Mathf.Min(moved.magnitude / dt, 3f) : w.speed;
            w.pace = Mathf.Lerp(w.pace, real, 1f - Mathf.Exp(-10f * dt));
            if (w.anim != null) w.anim.SetFloat(SpeedId, w.pace < 0.08f ? 0f : w.pace);
            w.started = true;
        }
    }

    // As far round as a neck goes.
    static Vector3 Clamp(Transform who, Vector3 at)
    {
        Vector3 way = at - who.position - Vector3.up * 1.6f;
        return Vector3.RotateTowards(who.forward, way.normalized, 80f * Mathf.Deg2Rad, 0f) * 6f;
    }

    /// <summary>Heads turn toward a player who's staggering or on the ground nearby (local, cosmetic).</summary>
    void Gawk(List<NetworkPlayer> players)
    {
        _gawk.Clear();
        foreach (var p in players)
        {
            if (p == null || p.Controller == null) continue;
            var dp = p.GetComponent<DrunkPhysics>();
            if (p.Controller.IsFallen || (dp != null && dp.IsStaggering))
                _gawk.Add(p.transform.position + Vector3.up * (p.Controller.IsFallen ? 0.4f : 1.5f));
        }
        if (_gawk.Count == 0) return;
        float r2 = gawkRadius * gawkRadius;
        foreach (var b in _bodies.Values)
        {
            if (b == null || b.Busy || b.IK == null) continue;
            Vector3 pos = b.transform.position, fwd = b.transform.forward;
            float best = r2;
            Vector3 look = default;
            bool any = false;
            foreach (var g in _gawk)
            {
                Vector3 d = g - pos; d.y = 0f;
                float d2 = d.sqrMagnitude;
                if (d2 >= best || Vector3.Dot(fwd, d) < -0.3f * Mathf.Sqrt(d2)) continue;   // not behind their back
                best = d2; look = g; any = true;
            }
            if (any) b.IK.Look(look, 0.9f);
        }
    }

    /// <summary>
    /// Hide people beyond <see cref="drawDistance"/> (with a little hysteresis). forceRenderingOff keeps
    /// the outfit's own mesh toggles intact, and with CullCompletely their animators stop as well.
    /// </summary>
    void CullFar()
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 c = cam.transform.position;
        float hide2 = drawDistance * drawDistance, show2 = (drawDistance - 4f) * (drawDistance - 4f);
        foreach (var (t, rends, indoors) in _vis)
        {
            if (t == null) continue;
            float d2 = (t.position - c).sqrMagnitude * (indoors ? 2.6f : 1f);   // people in bars: gone past 40 m
            bool hidden = _hidden.Contains(t);
            if (!hidden && d2 > hide2) { _hidden.Add(t); SetDrawn(rends, false); }
            else if (hidden && d2 < show2) { _hidden.Remove(t); SetDrawn(rends, true); }
        }
    }

    static void SetDrawn(Renderer[] rends, bool on)
    {
        foreach (var r in rends) if (r != null) r.forceRenderingOff = !on;
    }

    public int HiddenCount => _hidden.Count;
    public float DrawDistance { get => drawDistance; set { drawDistance = value; _nextCull = 0f; } }

    void LateUpdate()
    {
        if (_root == null) return;
        float now = Time.time;
        // Chatting: each person looks at someone in their group, switching every few seconds.
        for (int i = 0; i < _idlers.Count; i++)
        {
            var me = _idlers[i];
            if (me.head == null || me.t == null || (me.body != null && me.body.Busy)) continue;
            if (me.body != null && me.body.IK != null && me.body.IK.LookWeight > 0.05f) { me.look = Quaternion.identity; if (me.life != null) me.life.Turn = me.look; continue; }   // watching something
            Idler other = null;
            int n = 0, rank = 0;
            for (int j = 0; j < _idlers.Count; j++)
                if (j != i && _idlers[j].group == me.group) { n++; if (j < i) rank++; }
            // One person in the group has the floor: the others watch them, they look from face to face.
            float floor = (now + Hash01(me.group, 77) * 9f) / 5.2f;
            int turn = Mathf.FloorToInt(floor);
            int speaker = (int)(Hash01(me.group * 13 + 1, turn) * (n + 1)) % (n + 1);
            bool talking = n > 0 && speaker == rank;
            if (me.life != null) me.life.Chat(n > 0, talking, floor - turn);
            if (n > 0)
            {
                int slot = Mathf.FloorToInt((now + me.phase) / (talking ? 1.7f : 3.5f));
                int pick = talking || Hash01(i * 31 + 5, slot) < .2f ? (int)(Hash01(i * 17 + 3, slot) * n) % n : speaker > rank ? speaker - 1 : speaker;
                for (int j = 0, c = 0; j < _idlers.Count; j++)
                {
                    if (j == i || _idlers[j].group != me.group) continue;
                    if (c++ == pick) { other = _idlers[j]; break; }
                }
            }
            Quaternion want = Quaternion.identity;
            if (other != null && other.head != null)
            {
                Vector3 to = other.head.position - me.head.position; to.y *= 0.3f;
                Vector3 fwd = me.t.forward;
                float yaw = Mathf.Clamp(Vector3.SignedAngle(fwd, new Vector3(to.x, 0f, to.z), Vector3.up), -55f, 55f);
                want = Quaternion.AngleAxis(yaw, Vector3.up);
            }
            me.look = Quaternion.Slerp(me.look, want, 1f - Mathf.Exp(-4f * Time.deltaTime));
            if (me.life != null) me.life.Turn = me.look;
            else me.head.rotation = me.look * me.head.rotation;
        }
    }
}
