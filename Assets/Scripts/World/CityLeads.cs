using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Core Mode has no arrows, so the city itself shows the way. Every bar throws a glow in its own colour over the roofs and
/// plays its own tune (<see cref="BarMusic"/>): a thump through the wall from a block off, the real thing at the door. Home has
/// one tall lit sign that you can see from across town. Drunks outside will tell you where to go, whether they know or not.
/// Local on every machine: placed from the finished city, no dice, nothing synced; the tunes run on the server's clock, so
/// friends hear the same bar of music. It all hangs on the town's electricity: a blackout takes the glow, the tunes and the sign.
/// Added to Managers by NightManager.
/// </summary>
public sealed class CityLeads : MonoBehaviour
{
    sealed class Lead { public BarVenue bar; public Transform door; public int kind; public AudioSource music; public AudioLowPassFilter wall; public Vector3 glow; public float lift; public GameObject board; }

    /// <summary>How far off you can still hear a bar (m).</summary>
    public const float Earshot = 68f;
    /// <summary>Nothing else in town has this colour.</summary>
    public static readonly Color HomeLight = new(1f, .88f, .62f);
    const float Loud = .8f;

    readonly List<Lead> _leads = new();
    readonly List<Object> _made = new();
    readonly Dictionary<int, float> _told = new();
    static AnimationCurve _fall;
    static Mesh _quad;
    Transform _root;
    int _seed;
    float _nextTalk;
    NightPhase _phase;

    internal const float GlowReach = 125f, TallReach = 220f, BeamReach = 260f;
    /// <summary>How far a bar's glow was drawn up into the sky so the next door along can see it (0: it needn't).</summary>
    internal float LiftOf(int bar) { foreach (var l in _leads) if (l.bar != null && l.bar.Index == bar) return l.lift; return 0f; }
    internal bool Reached { get; private set; }
    const float BeamHeight = 110f;
    /// <summary>How high up the beam over home is still easy to see (tests).</summary>
    internal float BeamTop { get; private set; }
    /// <summary>The top of the sign over home (tests).</summary>
    internal Vector3 HomeSign { get; private set; }
    internal Vector3 GlowOf(int bar) { foreach (var l in _leads) if (l.bar != null && l.bar.Index == bar) return l.glow; return default; }
    internal AudioSource MusicOf(int bar) { foreach (var l in _leads) if (l.bar != null && l.bar.Index == bar) return l.music; return null; }
    /// <summary>How loud a bar is this far from its door, 0..1.</summary>
    internal static float Heard(float metres) => Fall.Evaluate(Mathf.Clamp01(metres / Earshot));
    internal static string LastTold { get; private set; }

    static AnimationCurve Fall => _fall ??= new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(.07f, .95f), new Keyframe(.22f, .46f), new Keyframe(.45f, .22f), new Keyframe(.75f, .09f), new Keyframe(1f, 0f));

    void OnDisable() => Clear();

    void Clear()
    {
        if (_root != null) Destroy(_root.gameObject);
        foreach (var o in _made) if (o != null) Destroy(o);
        _made.Clear(); _leads.Clear(); _told.Clear();
        _root = null; _seed = 0; Reached = false;
    }

    void Update()
    {
        var night = NightManager.Instance;
        var city = night != null && night.IsSpawned && night.Core ? night.City : null;
        var layout = PedestrianSystem.Instance != null ? PedestrianSystem.Instance.Layout : null;
        if (city == null || !city.HasCity || layout == null || layout.root == null || layout.seed != city.Seed) { if (_seed != 0) Clear(); return; }
        if (_seed != city.Seed || _root == null) Build(city, layout);
        if (!Reached && CityNavMesh.Ready) { Reached = true; Reach(); }
        // The door of the first bar falls shut behind whoever goes first.
        if (_phase == NightPhase.FirstBar && night.CurrentPhase == NightPhase.Run && city.MeetingDoor != null) CombatFX.Thunk(city.MeetingDoor.position);
        _phase = night.CurrentPhase;
        Play();
        if (Time.time >= _nextTalk) { _nextTalk = Time.time + .3f; Talk(night); }
    }

    // ── building ──

    void Build(CityGenerator city, CityLayout layout)
    {
        Clear();
        _seed = city.Seed;
        _root = new GameObject("City leads").transform;
        _root.SetParent(city.transform, false);
        foreach (var bar in city.Bars)
        {
            if (bar == null) continue;
            float height = 12f;
            foreach (var f in layout.frontages) if (f.isBar && f.barIndex == bar.Index) height = f.height;
            var lead = new Lead { bar = bar, door = bar.transform, kind = (int)BarConcept.At(city.Seed, bar.Index).Kind };
            lead.glow = bar.transform.position - bar.transform.forward * 5f + Vector3.up * (height + 5f);
            Halo(lead.glow, bar.NeonColor, new Vector2(15f, 17f), .6f);
            _leads.Add(lead);
        }
        if (city.MeetingDoor != null) _leads.Add(new Lead { door = city.MeetingDoor, kind = BarMusic.First });
        if (city.Home != null)
        {
            float height = 12f;
            foreach (var f in layout.frontages) if (f.isHome) height = f.height;
            Sign(city.Home, height);
        }
    }

    void Halo(Vector3 at, Color color, Vector2 size, float strength, float far = 170f)
    {
        var shader = Resources.Load<Shader>("CityProps/Halo");
        if (shader == null || !shader.isSupported) return;
        if (_quad == null)
        {
            _quad = new Mesh { name = "Halo", vertices = new Vector3[] { new(-.5f, -.5f), new(.5f, -.5f), new(.5f, .5f), new(-.5f, .5f) }, triangles = new[] { 0, 2, 1, 0, 3, 2 } };
            _quad.bounds = new Bounds(Vector3.zero, Vector3.one * 30f);   // the shader turns and sizes it
        }
        var m = new Material(shader) { name = "Halo" };
        m.SetColor("_Color", color); m.SetFloat("_Intensity", strength); m.SetVector("_Size", size); m.SetFloat("_FadeFar", far);
        _made.Add(m);
        var go = new GameObject("Halo");
        go.transform.SetParent(_root, false);
        go.transform.position = at;
        go.AddComponent<MeshFilter>().sharedMesh = _quad;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    // Four letters on a tower on the roof, readable from every side.
    void Sign(Transform home, float roof)
    {
        const float wide = 2.7f, tall = 10.4f, legs = 2.2f;
        var at = new GameObject("Home sign").transform;
        at.SetParent(_root, false);
        at.SetPositionAndRotation(new Vector3(home.position.x, 0f, home.position.z) - home.forward * 5.2f + Vector3.up * (home.position.y - 1f + roof), home.rotation);
        Material slab = PaintedLook.Make("Home sign", new Color(.05f, .04f, .05f), .3f), tube = PaintedLook.Make("Home sign tube", HomeLight * .5f, .5f, HomeLight * 5f);
        _made.Add(slab); _made.Add(tube);
        void Box(Vector3 mid, Vector3 size, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(at, false);
            go.transform.localPosition = mid; go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Box(new Vector3(0f, legs + tall * .5f, 0f), new Vector3(wide, tall, wide), slab);
        foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
        {
            Box(new Vector3(x * wide * .42f, legs * .5f, z * wide * .42f), new Vector3(.18f, legs, .18f), slab);
            Box(new Vector3(x * wide * .5f, legs + tall * .5f, z * wide * .5f), new Vector3(.2f, tall, .2f), tube);
        }
        var font = TMP_Settings.defaultFontAsset;
        if (font != null)
        {
            var glow = new Material(font.material) { name = "Home sign glow" };
            glow.SetColor("_FaceColor", new Color(3.2f, 3.2f, 3.2f, 1f));
            _made.Add(glow);
            for (int i = 0; i < 4; i++)
            {
                var t = new GameObject("SignText").AddComponent<TextMeshPro>();
                t.transform.SetParent(at, false);
                Vector3 way = Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward;
                t.transform.localPosition = new Vector3(0f, legs + tall * .5f, 0f) + way * (wide * .5f + .03f);
                t.transform.localRotation = Quaternion.LookRotation(-way);
                t.font = font; t.fontSharedMaterial = glow; t.text = "H\nO\nM\nE"; t.color = HomeLight; t.fontStyle = FontStyles.Bold;
                t.alignment = TextAlignmentOptions.Center; t.lineSpacing = -28f; t.textWrappingMode = TextWrappingModes.NoWrap;
                t.enableAutoSizing = true; t.fontSizeMin = 4f; t.fontSizeMax = 40f;
                t.rectTransform.sizeDelta = new Vector2(wide - .2f, tall - .3f);
            }
        }
        HomeSign = at.position + Vector3.up * (legs + tall * .6f);
        Halo(HomeSign, HomeLight, new Vector2(14f, 14f), .3f);
        // And a beam straight up out of it, over every roof in town.
        BeamTop = HomeSign.y + BeamHeight * .9f;
        Halo(HomeSign + Vector3.up * (BeamHeight * .5f), HomeLight, new Vector2(3f, BeamHeight), 1f, BeamReach * 1.3f);
    }

    // No door without a next lead: where you can neither see nor hear another bar on coming out, the nearest one's glow is
    // drawn up into the sky until you can. Rays against the finished city, the same on every machine.
    void Reach()
    {
        Physics.SyncTransforms();
        var eyes = new List<Vector3>();
        foreach (var from in _leads)
        {
            if (from.door == null) continue;
            eyes.Clear();
            Vector3 front = from.door.position + from.door.forward * 2.5f, along = from.door.right;
            foreach (float x in new[] { 0f, -10f, 10f, -22f, 22f })
            {
                Vector3 want = front + along * x;
                if (CityNavMesh.Sample(want, 2.5f, out var ground)) eyes.Add(ground + Vector3.up * 1.65f);
            }
            bool led = false;
            Lead best = null; float lift = float.MaxValue;
            foreach (var to in _leads)
            {
                if (to.bar == null || to == from) continue;
                foreach (var eye in eyes)
                {
                    float d = (to.glow - eye).magnitude;
                    if (Heard((to.door.position - eye).magnitude) > .06f) { led = true; break; }
                    if (d > TallReach) continue;
                    for (float up = d > GlowReach && to.lift <= 0f ? 6f : 0f; up <= 96f; up += 6f)
                    {
                        if (up >= lift || !Clear(eye, to.glow + Vector3.up * up)) continue;
                        if (up <= to.lift) led = true; else { lift = up; best = to; }
                        break;
                    }
                    if (led) break;
                }
                if (led) break;
            }
            if (led) continue;
            if (best != null) { best.lift = Mathf.Max(best.lift, lift); continue; }
            // Towers all round: no light gets in here. The bar next along has put a board out.
            Lead next = null; float near = float.MaxValue;
            foreach (var to in _leads) if (to.bar != null && to != from && (to.door.position - from.door.position).sqrMagnitude < near) { near = (to.door.position - from.door.position).sqrMagnitude; next = to; }
            if (next != null) Board(from, next);
        }
        foreach (var l in _leads)
            if (l.lift > 0f) Halo(l.glow + Vector3.up * (l.lift * .6f), l.bar.NeonColor, new Vector2(7f, l.lift * .8f + 8f), .6f, TallReach * 1.33f);
    }
    /// <summary>The pavement board outside a door that no glow reaches, if it has one (tests).</summary>
    internal GameObject BoardAt(Transform door) { foreach (var l in _leads) if (l.door == door) return l.board; return null; }

    // A lit board by the door in the next bar's colour: which bar, and roughly where.
    void Board(Lead from, Lead to)
    {
        Transform door = from.door;
        // The marker of a bar's door hangs 1.25 m up and 1.3 m outside the wall; the pavement is 3 m wide.
        static Vector3 Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * .8f, Vector3.down, out var hit, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.point : p;
        Vector3 at = Ground(door.position + door.forward * 1f + door.right * 1.9f);
        foreach (float side in new[] { 1.9f, -1.9f, 2.7f, -2.7f })
        {
            Vector3 want = Ground(door.position + door.forward * 1f + door.right * side);
            if (CityNavMesh.Sample(want, .4f, out var ground) && !Physics.CheckSphere(ground + Vector3.up * .8f, .45f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) { at = ground; break; }
        }
        Vector3 face = door.position - at; face.y = 0f;
        var go = new GameObject("Bar board");
        go.transform.SetParent(_root, false);
        go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(face));
        from.board = go;
        Color c = to.bar.NeonColor;
        Material slab = PaintedLook.Make("Bar board", new Color(.17f, .09f, .055f), .3f), tube = PaintedLook.Make("Bar board tube", c * .5f, .5f, c * 3f);
        _made.Add(slab); _made.Add(tube);
        void Box(Vector3 mid, Vector3 size, Material m)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(b.GetComponent<Collider>());
            b.transform.SetParent(go.transform, false);
            b.transform.localPosition = mid; b.transform.localScale = size;
            b.GetComponent<Renderer>().sharedMaterial = m;
        }
        Box(new Vector3(0f, .75f, 0f), new Vector3(1.1f, 1.3f, .07f), slab);
        foreach (int x in new[] { -1, 1 }) { Box(new Vector3(x * .55f, .75f, 0f), new Vector3(.05f, 1.3f, .1f), tube); Box(new Vector3(x * .45f, .06f, 0f), new Vector3(.08f, .12f, .4f), slab); }
        Box(new Vector3(0f, 1.4f, 0f), new Vector3(1.15f, .05f, .1f), tube);
        string way = Directions.Way(door, to.door.position, null);
        if (way.Length > 0) way = char.ToUpperInvariant(way[0]) + way.Substring(1);
        for (int i = 0; i < 2; i++)
        {
            var t = new GameObject("SignText").AddComponent<TextMeshPro>();
            t.transform.SetParent(go.transform, false);
            Vector3 outward = i == 0 ? Vector3.forward : Vector3.back;
            t.transform.localPosition = new Vector3(0f, .75f, 0f) + outward * .045f;
            t.transform.localRotation = Quaternion.LookRotation(-outward);
            t.font = UIKit.Font(UIKit.Face.Sign); t.text = $"{to.bar.BarName}\n<size=55%>{way.ToUpperInvariant()}</size>"; t.color = Color.Lerp(c, Color.white, .35f);
            t.alignment = TextAlignmentOptions.Center; t.enableAutoSizing = true; t.fontSizeMin = .4f; t.fontSizeMax = 2.4f;
            t.rectTransform.sizeDelta = new Vector2(.98f, 1.15f);
        }
    }

    static bool Clear(Vector3 a, Vector3 b) => !Physics.Linecast(a, b, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.rigidbody != null;

    // ── sound ──

    void Play()
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 ears = cam.transform.position;
        foreach (var l in _leads)
        {
            if (l.door == null) continue;
            if (l.music == null)
            {
                var clip = BarMusic.Get(l.kind);
                if (clip == null) continue;
                var go = new GameObject("Bar music");
                go.transform.SetParent(_root, false);
                go.transform.position = l.door.position - l.door.forward * 1.6f + Vector3.up * .6f;
                l.music = go.AddComponent<AudioSource>();   // first: the filter won't go on without it
                l.wall = go.AddComponent<AudioLowPassFilter>();
                l.wall.cutoffFrequency = 400f;
                var a = l.music;
                a.clip = clip; a.loop = true; a.playOnAwake = false; a.spatialBlend = 1f; a.dopplerLevel = 0f; a.priority = 90;
                a.rolloffMode = AudioRolloffMode.Custom;
                a.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Fall);
                a.maxDistance = l.kind == BarMusic.First ? 34f : Earshot;   // you've been there: it doesn't call you back
                a.volume = l.kind == BarMusic.First ? .5f : Loud;
                var nm = NetworkManager.Singleton;
                double now = nm != null && nm.IsListening ? nm.ServerTime.Time : Time.timeAsDouble;
                a.Play();
                a.timeSamples = (int)(now * clip.frequency % clip.samples);
            }
            // Through the wall you only get the thump. In the doorway it opens up.
            Vector3 p = l.door.InverseTransformPoint(ears);
            float d = p.magnitude;
            bool inside = p.z < -1.2f && p.z > -12f && Mathf.Abs(p.x) < 7f && Mathf.Abs(p.y) < 3f;
            float open = inside ? 16000f : Mathf.Lerp(7000f, 420f, Mathf.Pow(Mathf.InverseLerp(3f, 34f, d), .55f));
            l.wall.cutoffFrequency = Mathf.Lerp(l.wall.cutoffFrequency, open, 1f - Mathf.Exp(-6f * Time.deltaTime));
        }
    }

    // ── drunks who know the way ──

    void Talk(NightManager night)
    {
        var me = NetworkPlayer.Local;
        if (me == null || night.CurrentPhase != NightPhase.Run || night.IsHome(me.OwnerClientId) || me.Controller.IsFallen || night.Blackout != BlackoutPhase.None) return;
        PedestrianBody best = null;
        float near = 3.2f;
        foreach (var b in PedestrianSystem.Instance.Bodies)
        {
            if (b == null || b.Drunk < .35f || b.Id >= 20000 || b.Busy || _told.TryGetValue(b.Id, out float at) && Time.time < at) continue;
            Vector3 to = b.transform.position - me.transform.position;
            float d = to.magnitude;
            if (d < near && Vector3.Dot(to, me.transform.forward) > 0f && Indoors(b) == false) { near = d; best = b; }
        }
        if (best == null) return;
        _told[best.Id] = Time.time + 120f;
        _nextTalk = Time.time + 14f;
        string words = Directions.Drunk(night, best, out _);
        if (words == null) return;
        LastTold = words;
        CombatShouts.Tell(best, words);
    }

    bool Indoors(PedestrianBody b)
    {
        foreach (var l in _leads) if (l.door != null) { var p = l.door.InverseTransformPoint(b.transform.position); if (p.z < -1.2f && p.z > -11f && Mathf.Abs(p.x) < 7f) return true; }
        return false;
    }
}
