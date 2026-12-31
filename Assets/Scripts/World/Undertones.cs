using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The small wrong things that lead up to the blackout (NightManager.Blackout.cs). Funny first, then not: missing-person
/// posters with the faces of people who are walking about, claw marks on the skips, somebody who stands too still, an
/// empty skin by the bins, what the barkeep says, static on the TV at home. Local and cosmetic: laid out by private dice from the
/// city's seed so everybody finds the same things, except the one who watches, who is there for you alone.
/// Nothing appears or changes where you could see it happen.
/// </summary>
public sealed class Undertones : MonoBehaviour
{
    const int Papers = 6, Claws = 3;

    /// <summary>It showed itself on the last night out. The TV at home hasn't been right since.</summary>
    public static bool Sighting { get; private set; }

    /// <summary>0 = an ordinary night .. 1 = the power is about to go; 2 = it has been here.</summary>
    public static float Wrong { get; private set; }

    sealed class Paper { public Transform At; public TextMeshPro Head, Line; public int Stage, N; }

    readonly List<Paper> _papers = new();
    readonly List<GameObject> _claws = new();
    readonly List<Texture2D> _faces = new();
    readonly List<Material> _made = new();
    Transform _root;
    CityLayout _layout;
    Texture2D _scratch;
    Material _clawInk;
    Mesh _quad;
    System.Random _dice;
    bool _dressed;
    float _next, _nextWatch, _seen;

    // Who stands there.
    Transform _watcher;
    Animator _watching;

    internal int Posters => _papers.Count;
    internal int Marks { get { int n = 0; foreach (var c in _claws) if (c != null && c.activeSelf) n++; return n; } }
    internal Transform Skin { get; private set; }
    internal Transform Watcher => _watcher;
    internal Vector3 PosterAt(int i) => _papers[i].At.position;
    internal Vector3 PosterWay(int i) => -_papers[i].At.forward;
    internal Transform MarkAt(int i) => _claws[i].transform;
    /// <summary>Tests: how wrong it is, whatever the clock says (below 0 = the clock).</summary>
    internal static float WrongOverride = -1f;
    internal void WatchNow() => _nextWatch = 0f;

    void OnEnable() => CityLayout.Built += OnCity;
    void OnDisable() { CityLayout.Built -= OnCity; Clear(); }
    void OnCity(CityLayout layout) { Clear(); _layout = layout; }

    void Clear()
    {
        if (_root != null) Destroy(_root.gameObject);
        foreach (var t in _faces) if (t != null) Destroy(t);
        foreach (var m in _made) if (m != null) Destroy(m);
        _papers.Clear(); _claws.Clear(); _faces.Clear(); _made.Clear();
        _root = null; Skin = _watcher = null; _watching = null; _dressed = false; Wrong = 0f;
    }

    void Update()
    {
        if (Time.time < _next) return;
        _next = Time.time + .2f;
        var night = NightManager.Instance;
        if (night == null || !night.IsSpawned || !night.BlackoutTonight || night.CurrentPhase != NightPhase.Run || _layout == null || _layout.root == null) return;
        var crowd = PedestrianSystem.Instance;
        if (crowd == null || crowd.Layout != _layout) return;
        Wrong = WrongOverride >= 0f ? WrongOverride : night.Uneasy;
        if (night.Blackout == BlackoutPhase.Hunt) Sighting = true;
        if (!_dressed)
        {
            if (night.HidesNow.Count == 0 || Camera.main == null) return;
            _dressed = true;
            Sighting = false;
            Dress(night, crowd);
        }
        var eye = Camera.main;
        if (eye == null) return;
        foreach (var p in _papers) Reword(p, eye);
        for (int i = 0; i < _claws.Count; i++)
            if (!_claws[i].activeSelf && Wrong > .3f + .25f * i && !InView(eye, _claws[i].transform.position, 45f)) _claws[i].SetActive(true);
        if (Skin == null && Wrong > .6f) LeaveSkin(night, crowd, eye);
        Watch(night, crowd, eye);
    }

    // ── posters ──

    static readonly string[][] Lines =
    {
        new[] { "LAST SEEN: HAPPY HOUR", "STILL OWES ME $20", "HAS MY GOOD JACKET", "ANSWERS TO \"SHOTS\"", "REWARD: ONE BEER", "WAS JUST GETTING ICE" },
        new[] { "HE'S BEEN GONE A WEEK", "DON'T FOLLOW HIM HOME", "HE NEVER HAD A TWIN", "ASK HIM WHAT DAY IT IS", "HE DOESN'T BLINK", "THAT ISN'T HIS WALK" },
    };

    void Dress(NightManager night, PedestrianSystem crowd)
    {
        _root = new GameObject("Undertones").transform;
        _root.SetParent(transform, false);
        _dice = new System.Random(_layout.seed ^ 0x0DD5);
        _quad = _quad != null ? _quad : Quad();

        // The faces: whoever is wearing a skin tonight first, then anybody.
        var who = new List<int>();
        foreach (var s in night.SkinsNow) if (s.Seed == _layout.seed && s.Ped < 10000) who.Add(s.Ped);
        var others = new List<int>();
        foreach (var b in crowd.Bodies) if (b != null && b.Id < 10000 && !who.Contains(b.Id)) others.Add(b.Id);
        others.Sort();
        while (who.Count < 4 && others.Count > 0) { int k = _dice.Next(others.Count); who.Add(others[k]); others.RemoveAt(k); }
        foreach (int id in who) { if (_faces.Count >= 4) break; var body = crowd.Find(id); if (body != null && Portrait(body) is Texture2D face) _faces.Add(face); }
        Mark(night);
        if (_faces.Count == 0) return;

        // On lamp posts, along the pavement, not two on one corner.
        var lamps = new List<Transform>();
        foreach (var l in _layout.root.GetComponentsInChildren<Light>(true)) if (l.name == "LampLight" && l.transform.parent != null) lamps.Add(l.transform);
        lamps.Sort((a, b) => a.position.x != b.position.x ? a.position.x.CompareTo(b.position.x) : a.position.z.CompareTo(b.position.z));
        Vector3 door = night.City.MeetingDoor.position;
        // One where the night begins, so somebody gets to laugh at it.
        int first = -1; float near = 28f;
        for (int i = 0; i < lamps.Count; i++) { float d = Flat(lamps[i].parent.position - door).magnitude; if (d > 5f && d < near) { near = d; first = i; } }
        for (int tries = 0; tries < 60 && _papers.Count < Papers && lamps.Count > 0; tries++)
        {
            int k = tries == 0 && first >= 0 ? first : _dice.Next(lamps.Count);
            Vector3 pole = lamps[k].parent.position, arm = Flat(lamps[k].position - pole).normalized;
            if (arm == Vector3.zero) continue;
            bool close = false;
            foreach (var p in _papers) close |= Flat(p.At.position - pole).sqrMagnitude < 18f * 18f;
            if (close) continue;
            Vector3 side = Vector3.Cross(Vector3.up, arm) * (_dice.Next(2) == 0 ? 1f : -1f);
            Paste(pole, side, _papers.Count);
        }
    }

    void Paste(Vector3 pole, Vector3 way, int n)
    {
        // Where the pole really is, whatever the city did to it.
        Vector3 at = pole + Vector3.up * 1.62f;
        if (Physics.Raycast(at + way * 1.2f, -way, out var hit, 1.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) at = hit.point;
        var t = new GameObject("Missing").transform;
        t.SetParent(_root, false);
        t.SetPositionAndRotation(at + way * .012f, Quaternion.LookRotation(-way) * Quaternion.Euler(0f, 0f, (float)_dice.NextDouble() * 7f - 3.5f));
        Sheet(t, "Paper", Paint("Poster paper", new Color(.78f, .74f, .64f), null), Vector3.zero, new Vector2(.44f, .60f));
        Sheet(t, "Face", Paint("Poster face", new Color(.86f, .83f, .76f), _faces[n % _faces.Count]), new Vector3(0f, .015f, -.004f), new Vector2(.32f, .32f));
        var p = new Paper { At = t, N = n, Head = Write(t, new Vector3(0f, .235f, -.006f), new Vector2(.42f, .10f), .95f), Line = Write(t, new Vector3(0f, -.225f, -.006f), new Vector2(.40f, .11f), .42f) };
        p.Head.text = "MISSING"; p.Line.text = Lines[0][n % Lines[0].Length];
        _papers.Add(p);
    }

    // Behind your back somebody changes what they say.
    void Reword(Paper p, Camera eye)
    {
        int stage = Wrong > .45f + .08f * p.N ? 1 : 0;
        if (Wrong >= 2f) stage = 2;
        if (stage <= p.Stage || InView(eye, p.At.position, 60f)) return;
        p.Stage = stage;
        p.Head.text = stage == 2 ? "FOUND" : p.N % 3 == 2 ? "<s>MISSING</s>" : "MISSING";
        p.Line.text = stage == 2 ? "HE CAME HOME. DON'T LET HIM IN" : Lines[1][p.N % Lines[1].Length];
    }

    // A photocopy of somebody's face: taken where they stand, then black and white with the contrast up.
    Texture2D Portrait(PedestrianBody body)
    {
        var anim = body.GetComponentInChildren<Animator>();
        var head = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
        if (head == null) return null;
        Vector3 way = body.transform.forward, mid = head.position + Vector3.up * .07f;
        var cam = new GameObject("Copier").AddComponent<Camera>();
        var lamp = new GameObject("Flash").AddComponent<Light>();
        var rt = RenderTexture.GetTemporary(192, 192, 24);
        Texture2D face = null;
        var was = RenderTexture.active;
        try
        {
            cam.enabled = false;
            cam.transform.SetPositionAndRotation(mid + way * .95f, Quaternion.LookRotation(-way));
            cam.fieldOfView = 26f; cam.nearClipPlane = .3f; cam.farClipPlane = 1.5f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.62f, .62f, .62f);
            cam.targetTexture = rt;
            lamp.type = LightType.Point; lamp.range = 3f; lamp.intensity = 3.2f;
            lamp.transform.position = mid + way * .9f + Vector3.up * .3f;
            foreach (var r in body.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = false;
            cam.Render();
            RenderTexture.active = rt;
            face = new Texture2D(192, 192, TextureFormat.RGB24, true) { name = "Missing face", wrapMode = TextureWrapMode.Clamp };
            face.ReadPixels(new Rect(0, 0, 192, 192), 0, 0);
            var px = face.GetPixels32();
            var grey = new float[px.Length];
            var sorted = new float[px.Length];
            for (int i = 0; i < px.Length; i++) sorted[i] = grey[i] = px[i].r * .3f + px[i].g * .59f + px[i].b * .11f;
            System.Array.Sort(sorted);
            float low = sorted[px.Length / 50], high = Mathf.Max(low + 12f, sorted[px.Length * 49 / 50]);
            for (int i = 0; i < px.Length; i++)
            {
                float v = Mathf.Clamp01((grey[i] - low) / (high - low));
                v = Mathf.Round(Mathf.SmoothStep(0f, 1f, v) * 7f) / 7f * .92f + ((i / 192 % 3 == 0) ? .0f : .05f);
                byte b = (byte)(255f * Mathf.Clamp01(v));
                px[i] = new Color32(b, b, b, 255);
            }
            face.SetPixels32(px);
            face.Apply(true, true);
        }
        finally
        {
            RenderTexture.active = was;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            Destroy(cam.gameObject); Destroy(lamp.gameObject);
        }
        return face;
    }

    // ── claw marks ── on the skips: whatever you were going to hide in, something has been at it.

    void Mark(NightManager night)
    {
        if (_clawInk == null) { _scratch = Scratch(); _clawInk = FlatLook.Particles("Claw marks", _scratch, false); }
        foreach (var h in night.HidesNow)
        {
            if (_claws.Count >= Claws) break;
            if (h.Kind != HideKind.Skip) continue;
            Vector3 way = Flat(h.Position - h.Stand).normalized, from = h.Stand + Vector3.up * .82f;
            if (!Physics.Raycast(from, way, out var hit, 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.normal.y) > .2f) continue;
            var q = Sheet(_root, "Claws", _clawInk, Vector3.zero, new Vector2(.95f, .72f));
            q.SetPositionAndRotation(hit.point + hit.normal * .025f, Quaternion.LookRotation(-hit.normal) * Quaternion.Euler(0f, 0f, 14f * (_claws.Count % 2 == 0 ? 1f : -1f)));
            q.gameObject.SetActive(false);
            _claws.Add(q.gameObject);
        }
    }

    static Texture2D Scratch()
    {
        const int W = 256, H = 192;
        var t = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "Claw marks", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = x / (float)W, v = y / (float)H, ink = 0f, bright = 0f;
                for (int c = 0; c < 4; c++)
                {
                    float at = .17f + .19f * c + .10f * (v - .5f) + .05f * Mathf.Sin(v * 3f + c), top = .95f - .08f * Mathf.Abs(c - 1.4f), end = .06f + .10f * Mathf.Abs(c - 1.8f);
                    if (v > top || v < end) continue;
                    float k = Mathf.InverseLerp(end, top, v), wide = .023f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(k * .93f + .05f)), .55f) * (.8f + .4f * Mathf.PerlinNoise(v * 22f, c * 7f));
                    float d = (u - at) / Mathf.Max(.002f, wide);
                    if (Mathf.Abs(d) < 1f) ink = Mathf.Max(ink, Mathf.Clamp01((1f - Mathf.Abs(d)) * 4f));
                    if (d is > .55f and < 1.5f) bright = Mathf.Max(bright, 1f - Mathf.Abs(d - 1f) * 2f);   // the torn edge catches the light
                }
                float g = bright * .30f * (1f - ink);
                px[y * W + x] = new Color(g, g * 1.02f, g * 1.05f, Mathf.Max(ink * .95f, bright * .6f));
            }
        t.SetPixels32(px);
        t.Apply(true, true);
        return t;
    }

    // ── somebody's skin ──

    void LeaveSkin(NightManager night, PedestrianSystem crowd, Camera eye)
    {
        foreach (var h in night.HidesNow)
        {
            if (h.Kind != HideKind.Skip || (h.Position - eye.transform.position).sqrMagnitude < 14f * 14f || InView(eye, h.Position, 50f)) continue;
            Vector3 side = Vector3.Cross(Vector3.up, Flat(h.Position - h.Stand).normalized);
            for (int s = -1; s <= 1; s += 2)
            {
                if (!CityNavMesh.Sample(h.Stand + side * s * 1.5f, .5f, out var at)) continue;
                Skin = Slough(crowd.Loner(_layout.seed ^ 0x5C1, at, side * s, _root));
                return;
            }
        }
    }

    static Transform Slough(Animator a)
    {
        if (a == null) return null;
        if (a.speed > 0f) a.Update(.1f);   // standing like somebody, not like a scarecrow
        var tell = SkinTell.On(a);
        return tell != null ? tell.Shed(a.transform.parent != null && a.transform.parent.name == "Loner" ? a.transform.parent : a.transform, null) : a.transform;
    }

    // ── somebody who doesn't blink ──

    void Watch(NightManager night, PedestrianSystem crowd, Camera eye)
    {
        var me = NetworkPlayer.Local;
        bool calm = night.Blackout is BlackoutPhase.None or BlackoutPhase.Omens && me != null && !me.KnockedOut && !night.IsHome(me.OwnerClientId);
        if (_watcher == null)
        {
            if (!calm || Wrong < .35f || me == null || Time.time < _nextWatch) return;
            _nextWatch = Time.time + 3f;
            // Behind you, in the open, a little too far off to be sure.
            for (int i = 0; i < 12; i++)
            {
                Vector3 way = Quaternion.Euler(0f, Random.Range(75f, 285f), 0f) * Flat(eye.transform.forward).normalized;
                if (!CityNavMesh.Sample(me.transform.position - Vector3.up + way * Random.Range(13f, 21f), 1.5f, out var at) || !NetworkPlayer.Clear(me.transform.position + Vector3.up * .6f, at + Vector3.up * 1.5f) || InView(eye, at + Vector3.up, 60f)) continue;
                _watching = crowd.Loner(_layout.seed ^ 0x7A7 ^ (int)(Wrong * 10f), at, Flat(me.transform.position - at), _root);
                if (_watching == null) return;
                _watcher = _watching.transform.parent != null && _watching.transform.parent.name == "Loner" ? _watching.transform.parent : _watching.transform;
                _watching.speed = 0f;
                foreach (var life in _watcher.GetComponentsInChildren<CrowdLife>()) life.enabled = false;
                _seen = 0f;
                return;
            }
            return;
        }
        if (me == null) return;
        bool looked = InView(eye, _watcher.position + Vector3.up, 34f) && NetworkPlayer.Clear(eye.transform.position, _watcher.position + Vector3.up * 1.4f);
        float d = Flat(_watcher.position - me.transform.position).magnitude;
        if (looked)
        {
            _seen += .2f;
            // Walk up to it and there is nobody in there.
            if (d < 4.5f) { CombatFX.Tear(_watcher.position + Vector3.up); Slough(_watching); _watcher = null; _watching = null; _nextWatch = Time.time + 140f; }
            return;
        }
        if (InView(eye, _watcher.position + Vector3.up, 60f)) return;
        // Not while you look: it turns after you, and once you've had a good look it isn't there any more.
        if (!calm || _seen > 1.2f || d > 40f) { Destroy(_watcher.gameObject); _watcher = null; _watching = null; _nextWatch = Time.time + (Wrong > .8f ? 40f : 75f); return; }
        _watcher.rotation = Quaternion.LookRotation(Flat(me.transform.position - _watcher.position));
    }

    // ── the barkeep ──

    static readonly string[][] Talk =
    {
        new[] { "Fella in here earlier drank nothing. Just held it. Tipped well, though.", "Half my regulars came back from holiday taller.", "Power company says the flickering is squirrels. Big squirrels." },
        new[] { "Don't walk home alone tonight. Don't ask me why I know that.", "Somebody left his whole outfit by the bins. Boots and all. Buttoned up.", "My cousin came round. My cousin's in Ohio." },
        new[] { "You came through that? Then there's one more of you than I counted.", "Lights are back. Count your friends.", "It asked for you. Used your voice to do it." },
    };

    /// <summary>What a barkeep has to say about tonight, or null when it's just business.</summary>
    public static string Overheard()
    {
        if (Random.value < .45f || NightManager.Instance == null || !NightManager.Instance.BlackoutTonight) return null;
        var t = Talk[Wrong >= 2f ? 2 : Wrong > .5f ? 1 : 0];
        return t[Random.Range(0, t.Length)];
    }

    // ── bits ──

    static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

    static bool InView(Camera eye, Vector3 at, float cone) => Vector3.Angle(eye.transform.forward, at - eye.transform.position) < cone && (at - eye.transform.position).sqrMagnitude < 70f * 70f;

    Material Paint(string name, Color color, Texture2D face)
    {
        var m = PaintedLook.Make(name, color, .1f, null, .15f, wear: 0f);
        if (face != null) m.SetTexture("_BaseMap", face);
        _made.Add(m);
        return m;
    }

    Transform Sheet(Transform parent, string name, Material m, Vector3 at, Vector2 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localScale = new Vector3(size.x, size.y, 1f);
        go.AddComponent<MeshFilter>().sharedMesh = _quad;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    TextMeshPro Write(Transform parent, Vector3 at, Vector2 size, float most)
    {
        var t = new GameObject("Text").AddComponent<TextMeshPro>();
        t.transform.SetParent(parent, false);
        t.transform.localPosition = at;
        t.font = UIKit.Font(UIKit.Face.Display);
        t.color = new Color(.05f, .04f, .04f);
        t.alignment = TextAlignmentOptions.Center;
        t.rectTransform.sizeDelta = size;
        t.enableAutoSizing = true; t.fontSizeMin = .1f; t.fontSizeMax = most;
        t.textWrappingMode = TextWrappingModes.Normal;
        return t;
    }

    // Faces -z, like everything that is read.
    static Mesh Quad()
    {
        var m = new Mesh { name = "Sheet" };
        m.vertices = new Vector3[] { new(-.5f, -.5f), new(-.5f, .5f), new(.5f, .5f), new(.5f, -.5f) };
        m.uv = new Vector2[] { new(0f, 0f), new(0f, 1f), new(1f, 1f), new(1f, 0f) };
        m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
        m.tangents = new Vector4[] { new(1f, 0f, 0f, -1f), new(1f, 0f, 0f, -1f), new(1f, 0f, 0f, -1f), new(1f, 0f, 0f, -1f) };
        m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        m.RecalculateBounds();
        return m;
    }
}
