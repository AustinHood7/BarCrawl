using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The night's hidden photographer (Core Mode only). Every machine watches its own player for moments worth keeping, walks a
/// little camera round to wherever the picture is best, and keeps the best one of each kind. Nobody is told. When the
/// night ends this player's best few go to the host's album (<see cref="NightManager.HandIn"/>). The host also takes the
/// group picture at the taxi. Nothing is sent during the run and nothing here changes the game.
/// </summary>
[DefaultExecutionOrder(160)]   // after the camera, before the first-person arms take the shoulders away
public sealed class CameraRoll : MonoBehaviour
{
    public const int Width = 576, Height = 432;
    const float Gap = 2.5f, Again = 12f;

    sealed class Shot { public Moment moment; public float at, score; public int pick; public Func<(Vector3 on, Vector3? with, Vector3 face)?> aim; public bool mine; }
    sealed class Kept { public PhotoInfo info; public byte[] jpg; }

    readonly Dictionary<Moment, Kept> _kept = new();
    readonly Dictionary<Moment, float> _next = new();
    readonly RaycastHit[] _hits = new RaycastHit[16];
    NightManager _night;
    NetworkPlayer _watched;
    Shot _due;
    float _quiet, _carried, _start;
    bool _running, _held, _was, _fell, _out, _out0, _towed, _dark, _grouped;
    Camera _camera;
    Light _flash;

    /// <summary>Tests: no graphics card, so make something up.</summary>
    internal static bool Blank;
    /// <summary>Pictures kept so far tonight (tests).</summary>
    internal int Count => _kept.Count;
    internal bool Has(Moment m) => _kept.ContainsKey(m);
    /// <summary>The furthest gone the local player got last night (0..1).</summary>
    public float Drunkest { get; private set; }

    void Awake() => _night = GetComponent<NightManager>();
    void OnEnable()
    {
        PedestrianNet.Damaged += OnDamaged;
        PedestrianNet.Mugged += OnMugged;
    }
    void OnDisable()
    {
        PedestrianNet.Damaged -= OnDamaged;
        PedestrianNet.Mugged -= OnMugged;
        Watch(null);
    }
    void OnDestroy() { if (_camera != null) Destroy(_camera.gameObject); }

    // ─────────────────────────── what's worth it ───────────────────────────

    void Watch(NetworkPlayer me)
    {
        if (me == _watched) return;
        if (_watched != null) _watched.Flashed -= OnFlashed;
        _watched = me;
        if (me != null) me.Flashed += OnFlashed;
    }

    static Vector3 Face(NetworkPlayer p) => p.transform.forward;
    static Vector3 Chest(NetworkPlayer p) => p.Body != null && p.Body.Active ? p.Body.HipsPosition + Vector3.up * .1f : p.transform.position + Vector3.up * .35f;

    void Want(Moment m, float delay, Func<(Vector3, Vector3?, Vector3)?> aim, float worth = 1f)
    {
        float score = Moments.Worth(m) * worth;
        if (_next.TryGetValue(m, out float next) && Time.time < next) return;
        if (_due != null && _due.score >= score || _kept.TryGetValue(m, out var old) && old.info.Score >= score) return;
        _due = new Shot { moment = m, at = Mathf.Max(Time.time + delay, _quiet), score = score, aim = aim, pick = UnityEngine.Random.Range(0, 99) };
    }

    void LateUpdate()
    {
        var me = NetworkPlayer.Local;
        bool run = _night != null && _night.IsSpawned && _night.Core && _night.CurrentPhase == NightPhase.Run;
        if (run != _running)
        {
            _running = run;
            _due = null;
            if (run) Begin();
            else if (_night != null && _night.IsSpawned && _night.Core) HandIn();
        }
        Watch(run ? me : null);
        if (!run || me == null) return;
        if (_night.IsHome(me.OwnerClientId)) { _due = null; return; }
        Look(me);
        if (_due == null || Time.time < _due.at) return;
        var shot = _due;
        _due = null;
        var aim = shot.aim();
        if (aim.HasValue) Take(shot, aim.Value.on, aim.Value.with, aim.Value.face);
    }

    void Begin()
    {
        _kept.Clear(); _next.Clear();
        _quiet = 0f; _carried = 0f; _start = Time.time;
        _held = _fell = _out = _towed = _dark = _grouped = false;
        Drunkest = 0f;
    }

    void Look(NetworkPlayer me)
    {
        float drunk = me.Controller.Drunkness.Drunk;
        Drunkest = Mathf.Max(Drunkest, drunk);

        // Everybody at the taxi, before any of it.
        if (!_grouped && Time.time > _start + 2.5f)
        {
            _grouped = true;
            if (me.IsServer)
                Want(Moment.Before, 0f, () =>
                {
                    Vector3 sum = Vector3.zero, face = Vector3.zero;
                    int n = 0;
                    foreach (var p in NetworkPlayer.All)
                        if (p != null && (p.transform.position - me.transform.position).sqrMagnitude < 100f) { sum += Chest(p); face += Face(p); n++; }
                    return (sum / Mathf.Max(1, n), null, face.sqrMagnitude > .01f ? face.normalized : Face(me));
                });
        }

        // Something that belongs on a wall, in somebody's arms.
        GrabbableProp loot = null;
        foreach (var p in GrabbableProp.All) if (p != null && p.HolderId == me.OwnerClientId && GrabbableProp.IsTrophy(p.Kind)) loot = p;
        if (loot != null && !_held) Want(Moment.Theft, .9f, () => loot == null ? null : (Chest(me), loot.transform.position, Face(me)));
        _held = loot != null;
        if (loot != null) _carried += Time.deltaTime;

        int after = 0;
        Vector3 pack = Vector3.zero;
        var crowd = PedestrianSystem.Instance;
        if (crowd != null)
            foreach (var b in crowd.Bodies)
                if (b != null && b.PursuitTarget == me.OwnerClientId && (b.transform.position - me.transform.position).sqrMagnitude < 81f) { after++; pack += b.transform.position; }
        if (after > 0) pack = pack / after + Vector3.up * 1.2f;
        bool legging = me.Controller.Velocity.sqrMagnitude > 9f;
        if (after >= 2 && legging) Want(Moment.Chase, .1f, () => (Chest(me), pack, Face(me)), Mathf.Min(1.2f, .85f + .1f * after));
        else if (loot != null && _carried > 12f && legging) Want(Moment.Escape, .1f, () => loot == null ? null : (Chest(me), loot.transform.position, Face(me)));

        // The founder. Best when he's close and you haven't noticed.
        var statue = _night.HunterBody;
        bool caught = _night.HunterHand(me).HasValue;
        if (statue != null && _night.HunterLoose)
        {
            Vector3 at = statue.Position + Vector3.up * 1.3f, to = at - me.transform.position;
            var eyes = Camera.main;
            if (caught) Want(Moment.Caught, 1.2f, () => statue == null ? null : (Chest(me), statue.Position + Vector3.up * 1.3f, -Face(me)));
            else if (!me.KnockedOut && to.sqrMagnitude < 64f && eyes != null && Vector3.Dot(eyes.transform.forward, to.normalized) < .3f && Open(Chest(me), at))
                Want(Moment.Behind, 0f, () => (Chest(me), at, -Flat(to)), Mathf.Lerp(1.04f, .7f, (to.magnitude - 1.5f) / 6.5f));
        }

        bool fell = me.Controller.IsFallen, outCold = me.KnockedOut;
        if (outCold && !_out && !caught) Want(Moment.Knockout, .5f, () => (Chest(me), null, Face(me)));
        else if (fell && !_fell && !outCold && drunk > .25f) Want(Moment.Tumble, .28f, () => (Chest(me), null, Face(me)), Mathf.Lerp(.6f, 1.3f, drunk));
        _fell = fell; _out = outCold;

        var friend = me.DraggedBy;
        if (friend != null && !_towed) Want(Moment.Towed, 2f, () => me.DraggedBy == null ? null : (Chest(me), Chest(me.DraggedBy), Face(me.DraggedBy)));
        _towed = friend != null;

        bool dark = drunk >= .9f;
        if (dark && !_dark && !fell) Want(Moment.Blackout, 1.2f, () => (Chest(me) + Vector3.up * .25f, null, Face(me)));
        _dark = dark;
    }

    /// <summary>A car just went through the local player.</summary>
    public static void HitByCar()
    {
        var night = NightManager.Instance;
        var me = NetworkPlayer.Local;
        if (me != null) me.TellCar();
        if (night == null || me == null || !night.TryGetComponent<CameraRoll>(out var roll) || !roll._running) return;
        roll.Want(Moment.Car, .42f, () => (Chest(me), null, Face(me)));
    }

    void OnDamaged(PedestrianBody body, PedReaction reaction, float damage, ulong by)
    {
        var me = NetworkPlayer.Local;
        if (!_running || me == null || by != me.OwnerClientId || reaction != PedReaction.Down || body == null) return;
        if ((body.transform.position - me.transform.position).sqrMagnitude > 25f) return;
        Want(Moment.Decked, .2f, () => body == null ? null : (Chest(me), body.transform.position + Vector3.up * .8f, Face(me)));
    }

    void OnMugged(PedestrianBody body, PedReaction reaction, int amount, ulong whose)
    {
        var me = NetworkPlayer.Local;
        if (!_running || me == null || whose != me.OwnerClientId || reaction != PedReaction.Frisk || body == null) return;
        Want(Moment.Robbed, 1.1f, () => body == null ? null : (Chest(me), body.transform.position + Vector3.up * .8f, Face(me)));
    }

    // Somebody pressed the button on purpose: their view, their picture.
    void OnFlashed()
    {
        var main = Camera.main;
        var me = NetworkPlayer.Local;
        if (!_running || main == null || me == null) return;
        int people = 0;
        foreach (var p in NetworkPlayer.All) if (p != null && p != me && NetworkPlayer.Lit(main.transform.position, main.transform.forward, p.transform.position + Vector3.up * .6f)) people++;
        var statue = _night.HunterBody;
        if (statue != null && _night.HunterLoose && NetworkPlayer.Lit(main.transform.position, main.transform.forward, statue.Position + Vector3.up)) people += 2;
        float score = Moments.Worth(Moment.Snapped) * (.7f + .25f * Mathf.Min(people, 2));
        if (_kept.TryGetValue(Moment.Snapped, out var old) && old.info.Score >= score) return;
        Develop(new Shot { moment = Moment.Snapped, score = score, pick = UnityEngine.Random.Range(0, 99) }, main.transform.position, main.transform.rotation, main.fieldOfView, hands: true);
    }

    // ─────────────────────────── taking it ───────────────────────────

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > .0001f ? v.normalized : Vector3.forward; }

    // Nothing but people and loose things in the way.
    bool Open(Vector3 from, Vector3 to, float radius = .05f)
    {
        Vector3 way = to - from;
        int n = Physics.SphereCastNonAlloc(from, radius, way.normalized, _hits, way.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++) if (_hits[i].rigidbody == null && !_hits[i].collider.CompareTag("Player")) return false;
        return true;
    }

    void Take(Shot shot, Vector3 on, Vector3? with, Vector3 face)
    {
        face = Flat(face);
        bool group = shot.moment == Moment.Before;
        float spread = 0f;
        if (group) foreach (var p in NetworkPlayer.All) if (p != null) spread = Mathf.Max(spread, Mathf.Min(6f, (p.transform.position - on).magnitude));
        float best = float.MinValue;
        Vector3 where = default, look = default;
        bool both = false;
        for (int step = 0; step < 16; step++)
            for (int h = 0; h < 3; h++)
                for (int d = 0; d < 2; d++)
                {
                    Vector3 dir = Quaternion.Euler(0f, step * 22.5f, 0f) * face;
                    float far = group ? 2.4f + spread * 1.1f + d : d == 0 ? 1.9f : 3.1f, up = h == 0 ? .35f : h == 1 ? 1.0f : -.25f;
                    Vector3 at = on + dir * far + Vector3.up * up;
                    // In front, a little to one side; a low angle for the big moments.
                    float score = 1f - Mathf.Abs(Vector3.Dot(dir, face) - .8f) + (h == 2 ? -.1f : 0f) + (d == 0 ? .1f : 0f) + .15f * Mathf.Repeat(shot.pick * .37f + step * .61f, 1f);
                    Vector3 to = on;
                    bool pair = false;
                    if (with.HasValue)
                    {
                        Vector3 a = (on - at).normalized, b = (with.Value - at).normalized;
                        float apart = Vector3.Angle(a, b);
                        pair = apart < 44f && Open(at, with.Value);
                        score += pair ? 1.6f - Mathf.Abs(apart - 18f) * .02f : 0f;
                        if (pair) to = at + (a * 1.25f + b).normalized * 3f;
                    }
                    if (score <= best || !Open(on, at, .14f)) continue;
                    best = score; where = at; look = to; both = pair;
                }
        if (best == float.MinValue) return;
        if (with.HasValue && !both) shot.score *= .75f;
        var turn = Quaternion.LookRotation(look - where) * Quaternion.Euler(0f, 0f, group ? 0f : Mathf.Lerp(-9f, 9f, Mathf.Repeat(shot.pick * .173f, 1f)));
        Develop(shot, where, turn, group ? 52f : 58f, hands: false);
    }

    void Develop(Shot shot, Vector3 at, Quaternion turn, float fov, bool hands)
    {
        var me = NetworkPlayer.Local;
        _quiet = Time.time + Gap;
        _next[shot.moment] = Time.time + Again;
        var info = new PhotoInfo
        {
            Moment = shot.moment, Client = me.OwnerClientId, Score = shot.score, Clock = (short)Mathf.Clamp(_night.ClockMinutes, 0f, 9999f), Night = (short)_night.Night.Number,
            Caption = PhotoInfo.Fit(Moments.Caption(shot.moment, me.DisplayName, shot.pick)), City = PhotoInfo.FitCity(_night.Theme != null ? _night.Theme.displayName : ""),
        };
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) { if (Blank) Keep(info, Nothing(shot.pick)); return; }
        var main = Camera.main;
        if (main == null) return;

        if (_camera == null)
        {
            _camera = new GameObject("Hidden camera").AddComponent<Camera>();
            _camera.enabled = false;
            _flash = new GameObject("Flash").AddComponent<Light>();
            _flash.transform.SetParent(_camera.transform, false);
            _flash.type = LightType.Spot; _flash.spotAngle = 100f; _flash.innerSpotAngle = 55f; _flash.range = 13f; _flash.intensity = 15f;
            _flash.color = new Color(.93f, .96f, 1f); _flash.shadows = LightShadows.None;
            _flash.enabled = false;
        }
        _camera.CopyFrom(main);
        _camera.enabled = false;
        _camera.targetTexture = null;
        _camera.transform.SetPositionAndRotation(at, turn);
        _camera.fieldOfView = fov; _camera.nearClipPlane = .05f;
        _camera.cullingMask &= ~(1 << 5);
        var data = _camera.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;

        // Whole people, no name tags, and nobody else's double vision.
        var rig = main.GetComponent<ThirdPersonCamera>();
        var haze = main.GetComponentInChildren<Volume>();
        var tags = new List<Renderer>();
        foreach (var p in NetworkPlayer.All) if (p != null && p.NameTag != null && p.NameTag.enabled) { p.NameTag.enabled = false; tags.Add(p.NameTag); }
        if (rig != null && !hands) rig.PoseForPhoto(true);
        if (haze != null) haze.enabled = false;
        _flash.enabled = true;
        var film = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        _camera.targetTexture = film;
        try { _camera.Render(); }
        finally
        {
            _camera.targetTexture = null;
            _flash.enabled = false;
            if (haze != null) haze.enabled = true;
            if (rig != null && !hands) rig.PoseForPhoto(false);
            foreach (var t in tags) if (t != null) t.enabled = true;
        }
        AsyncGPUReadback.Request(film, 0, TextureFormat.RGBA32, done =>
        {
            RenderTexture.ReleaseTemporary(film);
            if (done.hasError || this == null) return;
            var pixels = done.GetData<byte>().ToArray();
            Keep(info, ImageConversion.EncodeArrayToJPG(pixels, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB, Width, Height, 0, 78));
        });
    }

    void Keep(PhotoInfo info, byte[] jpg)
    {
        if (jpg == null || !_running || _kept.TryGetValue(info.Moment, out var old) && old.info.Score > info.Score) return;
        _kept[info.Moment] = new Kept { info = info, jpg = jpg };
        Debug.Log($"CameraRoll: {info.Moment} ({info.Score:0}), {jpg.Length / 1024} KB: {info.Caption}");
    }

    static byte[] Nothing(int seed)
    {
        var random = new System.Random(seed);
        var pixels = new byte[Width * Height * 3];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = (byte)(random.Next(40) + i / 3 / Width / 3);
        return ImageConversion.EncodeArrayToJPG(pixels, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8_SRGB, Width, Height, 0, 60);
    }

    // The best few. A bigger crew sends fewer each, so nobody sits through a slideshow.
    void HandIn()
    {
        int most = Mathf.Max(2, 6 / _night.Crew);
        if (_kept.TryGetValue(Moment.Before, out var before)) { _night.HandIn(before.info, before.jpg); _kept.Remove(Moment.Before); }
        var best = new List<Kept>(_kept.Values);
        best.Sort((a, b) => b.info.Score.CompareTo(a.info.Score));
        for (int i = 0; i < best.Count && i < most; i++) _night.HandIn(best[i].info, best[i].jpg);
        _kept.Clear();
    }
}
