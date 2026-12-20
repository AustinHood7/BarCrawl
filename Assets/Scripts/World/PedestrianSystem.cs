using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Street life: people walking around the blocks, small groups hanging out by bar doors and on the
/// street, and a few patrons in the meeting bar. Added to the NightManager object at runtime.
///
/// Ownership: local scenery on every machine, nothing is sent over the network. Who exists, how they look
/// and where they stand comes from the city seed; a walker's position along its sidewalk loop is a function
/// of the shared server clock, so everyone sees the same crowd in the same place. The only local part is
/// the dodge: walkers step aside and slow down for players (and for props on the sidewalk) on each machine.
///
/// Bodies are clones of the player prefab's Character (model + animator + CharacterOutfit; falls back to
/// Resources/NPC/Bartender), dressed with a seeded random <see cref="PlayerAppearance"/>; the clothing
/// pieces they don't wear are removed from the clone.
///
/// Reactions: every person has a <see cref="PedestrianBody"/> with a stable id (walkers 0.., everyone else
/// 10000..; same on every machine). PedestrianNet (added here) turns hits into host-decided reactions; while a
/// body is Busy this system leaves it alone and only updates where it belongs.
/// </summary>
public class PedestrianSystem : MonoBehaviour
{
    [SerializeField] private int fallbackWalkers = 36;
    [SerializeField] private float avoidRadius = 1.1f;
    [SerializeField] private float playerAvoidRadius = 1.6f;
    [Tooltip("People farther than this from the camera aren't drawn (their animators then cull too). The fog hides the cut.")]
    [SerializeField] private float drawDistance = 65f;
    [Tooltip("People this close turn their heads to watch a staggering or fallen player (m).")]
    [SerializeField] private float gawkRadius = 7f;

    static readonly int SpeedId = Animator.StringToHash("Speed");
    static readonly int DrunkId = Animator.StringToHash("Drunk");

    class Walker
    {
        public Transform t; public Animator anim;
        public int block; public float hx, hz, lane, u0, speed, dir, drunk;   // loop half-extents = block half + lane
        public float lateral, slow = 1f, distance;   // local dodge state; distance = how far it has walked (with slowdowns)
        public bool started;
        public PedestrianBody body;
    }

    class Idler
    {
        public Transform t, head; public Animator anim;
        public int group; public float phase;
        public Quaternion look = Quaternion.identity;
        public PedestrianBody body;
    }

    NightManager _night;
    CityLayout _pendingLayout;
    Transform _root, _holder;
    GameObject _template;
    readonly List<Walker> _walkers = new();
    readonly List<Idler> _idlers = new();
    readonly List<Vector3> _groupCenters = new();
    readonly Dictionary<int, List<Vector3>> _blockObstacles = new();
    readonly List<Vector3> _blockCenters = new();
    readonly List<(Transform t, Renderer[] rends)> _vis = new();   // distance culling
    readonly HashSet<Transform> _hidden = new();
    float _nextCull;
    float _sidewalk, _curbY;
    readonly List<Vector2> _blockHalves = new();
    int _seed;
    [SerializeField] NpcCombatProfile angryPedestrian = new();
    Vector4 _mix = new(0.55f, 0.2f, 0.15f, 0.1f);
    readonly List<Vector3> _gawk = new();   // heads of players worth staring at
    readonly Dictionary<int, PedestrianBody> _bodies = new();

    public static PedestrianSystem Instance { get; private set; }
    /// <summary>The pedestrian with this id, or null.</summary>
    public PedestrianBody Find(int id) => _bodies.TryGetValue(id, out var b) ? b : null;
    /// <summary>Every pedestrian body (tests, debugging).</summary>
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
        _walkers.Clear(); _idlers.Clear(); _groupCenters.Clear(); _blockObstacles.Clear(); _blockCenters.Clear();
        _vis.Clear(); _hidden.Clear(); _blockHalves.Clear(); _bodies.Clear();
        _root = null;
    }

    GameObject Template()
    {
        if (_template != null) return _template;
        if (_holder == null)
        {
            _holder = new GameObject("PedestrianTemplate").transform;
            _holder.SetParent(transform, false);
            _holder.gameObject.SetActive(false);   // clones made under it don't wake up
        }
        // Preferred body: the player prefab's own Character (always the current model and animator setup).
        var nm = NetworkManager.Singleton;
        var playerPrefab = nm != null && nm.NetworkConfig != null ? nm.NetworkConfig.PlayerPrefab : null;
        var character = playerPrefab != null ? playerPrefab.GetComponentInChildren<CharacterOutfit>(true) : null;
        if (character != null)
        {
            _template = new GameObject("Pedestrian");
            _template.transform.SetParent(_holder, false);
            var body = Instantiate(character.gameObject, _template.transform, false);
            body.name = "Character";
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;
            foreach (var fp in body.GetComponentsInChildren<FootPlacement>(true)) DestroyImmediate(fp);   // IK raycasts: not worth it for a crowd
            foreach (var nb in body.GetComponentsInChildren<NetworkBehaviour>(true)) DestroyImmediate(nb);
        }
        else
        {
            // Fallback: the bartender prefab (NpcSetup), minus the bartender behaviour.
            var prefab = Resources.Load<GameObject>("NPC/Bartender");
            if (prefab == null) return null;
            _template = Instantiate(prefab, _holder, false);
            _template.name = "Pedestrian";
        }
        foreach (var b in _template.GetComponentsInChildren<BartenderNPC>(true)) DestroyImmediate(b);
        foreach (var a in _template.GetComponentsInChildren<Animator>(true))
        {
            a.applyRootMotion = false;
            a.cullingMode = AnimatorCullingMode.CullCompletely;   // positions come from here, not from the clip
        }
        return _template;
    }

    /// <summary>One person, dressed from <paramref name="seed"/>. Root-local position, facing <paramref name="facing"/>.</summary>
    (Transform t, Animator anim, PedestrianBody body) Spawn(int id, string name, int seed, Transform parent, Vector3 pos, Vector3 facing, float drunk, bool solid, GameObject nativeOutfit = null)
    {
        var tpl = Template();
        if (tpl == null) return (null, null, null);
        if (Hash01(seed, 91) < .2f)
        {
            var regular = Resources.Load<GameObject>("NPC/Regular");
            if (regular) tpl = regular;
        }
        var go = Instantiate(nativeOutfit ? nativeOutfit : tpl, parent, false);
        go.name = name;
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.LookRotation(facing.sqrMagnitude > 0.001f ? facing : Vector3.forward);
        go.SetActive(true);
        var outfit = go.GetComponentInChildren<CharacterOutfit>();
        var face = drunk > 0.55f ? CharacterOutfit.Face.Wasted : drunk > 0.3f ? CharacterOutfit.Face.Tipsy : CharacterOutfit.Face.Sober;
        if (outfit != null)
        {
            outfit.Apply(PlayerAppearance.Random(seed));
            outfit.SetFaceOverride(face);
            // The clone carries every clothing piece; a crowd only needs what each person wears.
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (!smr.gameObject.activeSelf) DestroyImmediate(smr.gameObject);
        }
        var anim = go.GetComponentInChildren<Animator>();
        if (anim != null)
        {
            if (!nativeOutfit) PaintedOutfit.DressCrowd(anim, seed);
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
        _vis.Add((go.transform, go.GetComponentsInChildren<Renderer>(true)));
        PedestrianBody body = null;
        if (solid)
        {
            body = go.AddComponent<PedestrianBody>();
            var personality = PickPersonality(seed, drunk);
            body.Init(id, drunk, personality, anim, outfit, face,
                personality == PedPersonality.Grumpy ? angryPedestrian : null);
            _bodies[id] = body;
        }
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
        _root = L.root;
        _seed = L.seed;
        _sidewalk = L.sidewalkWidth;
        _curbY = L.sidewalkHeight;
        if (L.theme != null) _mix = L.theme.pedestrianMix;
        if (Template() == null) return;
        var rng = new System.Random(L.seed ^ 0x9ED5);
        int id = 0;

        // Obstacles per block: generator props on the sidewalk band, so walkers step around them.
        for (int b = 0; b < L.blocks.Count; b++)
        {
            Vector3 c = L.blocks[b].center;
            Vector2 half = L.blocks[b].size * 0.5f;
            _blockCenters.Add(c);
            _blockHalves.Add(half);
            var list = new List<Vector3>();
            foreach (var o in L.occupied)
                if (InBand(o - c, half)) list.Add(new Vector3(o.x, 0f, o.z));
            _blockObstacles[b] = list;
        }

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

        // Walkers around the blocks (the boundary ring has no loop; they'd walk into dead-end corners).
        int walkers = L.theme != null ? L.theme.pedestrians : fallbackWalkers;
        if (L.blocks.Count > 0)
            for (int k = 0; k < walkers; k++)
            {
                int b = rng.Next(L.blocks.Count);
                float dir = rng.NextDouble() < 0.5 ? 1f : -1f;
                // Opposite directions keep to different halves of the sidewalk.
                float lane = dir > 0 ? 0.65f + 0.5f * (float)rng.NextDouble() : _sidewalk - 1.15f - 0.5f * (float)rng.NextDouble();
                float drunk = (float)rng.NextDouble() < 0.3f ? 0.35f + 0.4f * (float)rng.NextDouble() : 0.1f * (float)rng.NextDouble();
                var w = new Walker
                {
                    block = b, hx = _blockHalves[b].x + lane, hz = _blockHalves[b].y + lane, lane = lane, dir = dir, drunk = drunk,
                    u0 = (float)rng.NextDouble(),
                    speed = (drunk > 0.3f ? 0.8f : 1.05f) + 0.4f * (float)rng.NextDouble(),
                };
                int s = L.seed * 131 + 7 + k * 977;
                var (t, anim, body) = Spawn(k, $"Walker_{k}", s, _root, Vector3.zero, Vector3.forward, drunk, true);
                if (t == null) break;
                w.t = t; w.anim = anim; w.body = body;
                _walkers.Add(w);
            }

        // Patrons in the meeting bar.
        var city = CityGenerator.Instance;
        if (city != null)
            foreach (var (spot, group) in city.PatronSpots)
            {
                if (spot == null) continue;
                int s = L.seed * 31 + 900 + id;
                float drunk = 0.2f + 0.5f * Hash01(s, 1);
                // Cycle original single-renderer models across the dance floor.
                // Mix in the modular wardrobe at tables and around the pool table.
                GameObject native = null;
                if (city.MeetingBarName == "THE DIVE" && (group == 201 || id % 2 == 0 || group == 100))
                {
                    int model = (int)(((uint)id + (uint)L.seed) % 3);
                    native = Resources.Load<GameObject>(model == 0 ? "NPC/Regular" : model == 1 ? "NPC/Denim" : "NPC/Bomber");
                }
                var (t, anim, body) = Spawn(10000 + id, $"Patron_{id}", s, spot.parent, spot.localPosition, spot.localRotation * Vector3.forward, drunk, true, native);
                id++;
                if (t == null) break;
                if (city.MeetingBarName == "THE DIVE")
                    DivePatron.Dress(anim, body, group, id, city.PintMaterial);
                _idlers.Add(new Idler { t = t, anim = anim, head = Head(anim), group = 1000 + group, phase = Hash01(s, 2) * 10f, body = body });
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
            int s = L.seed * 17 + 500 + id;
            var (t, anim, body) = Spawn(10000 + id, $"Hangout_{id}", s, _root, p, new Vector3(center.x - p.x, 0f, center.z - p.z), drunk, true);
            id++;
            if (t == null) return;
            _idlers.Add(new Idler { t = t, anim = anim, head = Head(anim), group = g, phase = (float)rng.NextDouble() * 10f, body = body });
            // Walkers on the inner blocks should step around them.
            for (int b = 0; b < _blockCenters.Count; b++)
            {
                Vector3 d = p - _blockCenters[b];
                Vector2 h = _blockHalves[b];
                if (Mathf.Abs(d.x) < h.x + _sidewalk + 0.5f && Mathf.Abs(d.z) < h.y + _sidewalk + 0.5f) _blockObstacles[b].Add(new Vector3(p.x, 0f, p.z));
            }
        }
    }

    static Transform Head(Animator a) => a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.Head) : null;

    static float Hash01(int a, int b)
    {
        uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663);
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return (h & 0xFFFFFF) / (float)0x1000000;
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
        foreach (var w in _walkers)
        {
            if (w.t == null) continue;
            float L = 4f * (w.hx + w.hz);
            // Where the shared clock says this walker is; dodging only slows it locally, then it catches up.
            float target = w.u0 * L + w.dir * w.speed * now;
            if (!w.started) { w.distance = target; w.started = true; }
            if (w.body != null && w.body.Busy)
            {
                // Reacting: leave the body alone. Home is the spot where they left the loop (so the walk back never
                // cuts a block corner); once back they hurry along the loop until the clock catches up with them.
                Loop(w, w.distance, out Vector3 hp, out Vector3 hf, out Vector3 ho);
                Vector3 home = _blockCenters[w.block] + hp + ho * w.lateral;
                home.y = _curbY;
                w.body.HomeWorld = _root.TransformPoint(home);
                w.body.HomeRotation = _root.rotation * Quaternion.LookRotation(hf);
                // Camera culling is local. A distant client may still be fighting this walker.
                continue;
            }
            if (w.body != null && w.body.JustReturned) w.body.JustReturned = false;
            float lag = target - w.distance;
            float catchUp = Mathf.Clamp(lag * w.dir * 0.5f, -0.3f, 1.1f);   // speed fraction to close the gap (up to a hurry)
            w.distance += w.dir * w.speed * Mathf.Max(0f, w.slow + catchUp) * dt;
            if (Mathf.Abs(lag) > 30f || (Mathf.Abs(lag) > 1f && _hidden.Contains(w.t))) w.distance = target;   // stalled or unseen: snap

            Loop(w, w.distance, out Vector3 pos, out Vector3 fwd, out Vector3 outward);

            // Dodge props, groups and players: push sideways (toward the free side), slow down for players.
            float push = 0f, slow = 1f;
            Vector3 c = _blockCenters[w.block];
            Vector3 world = c + pos;
            foreach (var o in _blockObstacles[w.block])
            {
                Vector3 d = world - o; d.y = 0f;
                float ahead = Vector3.Dot(-d, fwd);
                if (ahead < -0.6f || ahead > 2.2f) continue;
                float side = Vector3.Dot(d, outward);
                if (Mathf.Abs(side) > avoidRadius) continue;
                push += (side >= 0f ? 1f : -1f) * (avoidRadius - Mathf.Abs(side));
            }
            foreach (var p in players)
            {
                if (p == null) continue;
                Vector3 pl = _root.InverseTransformPoint(p.transform.position);
                Vector3 d = world - pl; d.y = 0f;
                float dist = d.magnitude;
                if (dist > playerAvoidRadius * 2f) continue;
                float ahead = Vector3.Dot(-d, fwd);
                if (ahead > -0.5f && dist < playerAvoidRadius * 1.6f)
                {
                    float side = Vector3.Dot(d, outward);
                    push += (side >= 0f ? 1f : -1f) * Mathf.Max(0f, playerAvoidRadius - Mathf.Abs(side));
                    if (ahead > 0f && dist < playerAvoidRadius) slow = Mathf.Min(slow, Mathf.InverseLerp(0.6f, playerAvoidRadius, dist));
                }
            }
            float laneOff = w.lane;
            float targetLat = Mathf.Clamp(push, 0.45f - laneOff, _sidewalk - 0.55f - laneOff);
            w.lateral = Mathf.MoveTowards(w.lateral, targetLat, 1.4f * dt);
            w.slow = Mathf.MoveTowards(w.slow, slow, 3f * dt);

            Vector3 at = world + outward * w.lateral;
            at.y = _curbY;
            w.t.localPosition = at;
            Quaternion want = Quaternion.LookRotation(fwd + outward * (targetLat - w.lateral) * 0.6f);
            w.t.localRotation = Quaternion.Slerp(w.t.localRotation, want, 1f - Mathf.Exp(-8f * dt));
            if (w.anim != null) w.anim.SetFloat(SpeedId, w.speed * Mathf.Max(0f, w.slow + catchUp));
        }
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
        foreach (var (t, rends) in _vis)
        {
            if (t == null) continue;
            float d2 = (t.position - c).sqrMagnitude;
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

    /// <summary>True if d (offset from a block centre) lies in that block's sidewalk band.</summary>
    bool InBand(Vector3 d, Vector2 half)
    {
        float ax = Mathf.Abs(d.x), az = Mathf.Abs(d.z);
        bool insideOuter = ax < half.x + _sidewalk + 0.5f && az < half.y + _sidewalk + 0.5f;
        bool insideInner = ax < half.x - 0.5f && az < half.y - 0.5f;
        return insideOuter && !insideInner;
    }

    /// <summary>Position on the rectangular loop (half-extents hx, hz) around the block centre, travel direction and the street-side normal.</summary>
    static void Loop(Walker w, float distance, out Vector3 pos, out Vector3 fwd, out Vector3 outward)
    {
        float hx = w.hx, hz = w.hz;
        float u = Mathf.Repeat(distance, 4f * (hx + hz));
        if (u < 2f * hx) { pos = new Vector3(u - hx, 0f, -hz); fwd = Vector3.right; outward = Vector3.back; }
        else if ((u -= 2f * hx) < 2f * hz) { pos = new Vector3(hx, 0f, u - hz); fwd = Vector3.forward; outward = Vector3.right; }
        else if ((u -= 2f * hz) < 2f * hx) { pos = new Vector3(hx - u, 0f, hz); fwd = Vector3.left; outward = Vector3.forward; }
        else { u -= 2f * hx; pos = new Vector3(-hx, 0f, hz - u); fwd = Vector3.back; outward = Vector3.left; }
        if (w.dir < 0f) fwd = -fwd;
    }

    void LateUpdate()
    {
        if (_root == null) return;
        float now = Time.time;
        // Chatting: each person looks at someone in their group, switching every few seconds.
        for (int i = 0; i < _idlers.Count; i++)
        {
            var me = _idlers[i];
            if (me.head == null || me.t == null || (me.body != null && me.body.Busy)) continue;
            if (me.body != null && me.body.IK != null && me.body.IK.LookWeight > 0.05f) { me.look = Quaternion.identity; continue; }   // watching something
            int slot = Mathf.FloorToInt((now + me.phase) / 3.5f);
            Idler other = null;
            int n = 0;
            for (int j = 0; j < _idlers.Count; j++)
                if (j != i && _idlers[j].group == me.group) n++;
            if (n > 0)
            {
                int pick = (int)(Hash01(i * 31 + 5, slot) * n) % n;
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
            me.head.rotation = me.look * me.head.rotation;
        }
    }
}
