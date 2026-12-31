using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

/// <summary>
/// Tonight's weather. Each city gets a kind of night from its seed (wet, cold or dry) and the sky changes every couple of
/// minutes. What it is now depends only on the seed and the shared server clock, so every machine sees the same weather,
/// late joiners included, and nothing is synced. It is scenery: no effect on grip, balance or aim.
///
/// Drops and flakes are placed on the GPU (Weather.shader) around the camera and stop at the first thing below the sky,
/// from a small height grid filled with raycasts; the same grid keeps painted floors under a roof dry.
/// Added to Managers by NightManager.
/// </summary>
public class WeatherSystem : MonoBehaviour
{
    public enum Sky { Clear, Drizzle, Rain, Storm, Snow, Fog, Wind }

    struct Mix
    {
        public float rain, snow, leaves, haze, overcast, wind, storm;
        public static Mix Lerp(Mix a, Mix b, float t) => new()
        {
            rain = Mathf.Lerp(a.rain, b.rain, t), snow = Mathf.Lerp(a.snow, b.snow, t), leaves = Mathf.Lerp(a.leaves, b.leaves, t), haze = Mathf.Lerp(a.haze, b.haze, t),
            overcast = Mathf.Lerp(a.overcast, b.overcast, t), wind = Mathf.Lerp(a.wind, b.wind, t), storm = Mathf.Lerp(a.storm, b.storm, t),
        };
    }

    static Mix Of(Sky s) => s switch
    {
        Sky.Drizzle => new Mix { rain = .30f, haze = .004f, overcast = .7f, wind = 1.5f },
        Sky.Rain => new Mix { rain = .72f, haze = .007f, overcast = 1f, wind = 3.5f },
        Sky.Storm => new Mix { rain = 1f, haze = .010f, overcast = 1f, wind = 8f, storm = 1f, leaves = .25f },
        Sky.Snow => new Mix { snow = .85f, haze = .006f, overcast = .9f, wind = 1.2f },
        Sky.Fog => new Mix { haze = .042f, overcast = 1f, wind = .4f },
        Sky.Wind => new Mix { leaves = 1f, haze = 0f, overcast = .3f, wind = 7f },
        _ => new Mix { wind = 1f },
    };

    static readonly Sky[] Wet = { Sky.Drizzle, Sky.Rain, Sky.Storm, Sky.Rain, Sky.Clear, Sky.Drizzle, Sky.Rain };
    static readonly Sky[] Cold = { Sky.Snow, Sky.Snow, Sky.Clear, Sky.Snow };
    static readonly Sky[] Dry = { Sky.Clear, Sky.Fog, Sky.Wind, Sky.Clear, Sky.Drizzle };

    const float Slot = 150f, Fade = 25f;     // seconds per spell, and how long one turns into the next

    /// <summary>For tests and tuning: hold one kind of weather, fully arrived. Null = tonight's own.</summary>
    public static Sky? Force;
    /// <summary>For tests: centre the roof grid here instead of on the player's camera.</summary>
    public static Vector3? Eye;
    /// <summary>For tests: soak or dry everything at once.</summary>
    public static void Settle() { if (_one != null) _one._settled = false; }
    static WeatherSystem _one;
    public static Sky Now { get; private set; }

    [Tooltip("Off = always the theme's plain night.")]
    public bool weather = true;
    [Range(0f, 1f)] public float volume = .55f;

    const int Cells = 64;
    const float Cell = .7f, Area = Cells * Cell;
    readonly float[] _height = new float[Cells * Cells];
    readonly Vector2Int[] _which = new Vector2Int[Cells * Cells];
    Texture2D _heights;
    Transform _city;
    Material[] _mats;
    Mesh[] _meshes;
    float _wet, _lying, _under;
    bool _settled;
    Vector3 _drift;
    Light _bolt;
    AudioSource _rainAudio, _windAudio, _thunder;
    AudioLowPassFilter _muffle;
    AudioClip[] _claps;
    int _lastClap = -1;

    static readonly int WeatherId = Shader.PropertyToID("_Weather"), AreaId = Shader.PropertyToID("_SkyArea"), HeightId = Shader.PropertyToID("_SkyHeight"),
        WindId = Shader.PropertyToID("_WeatherWind"), AmountId = Shader.PropertyToID("_WeatherAmount"), DriftId = Shader.PropertyToID("_WeatherDrift");

    static double Clock
    {
        get { var nm = NetworkManager.Singleton; return nm != null && nm.IsListening ? nm.ServerTime.Time : Time.timeAsDouble; }
    }

    static Sky At(int seed, long slot)
    {
        float family = Hash(seed, 5);
        var list = family < .55f ? Wet : family < .75f ? Cold : Dry;
        return list[(int)(((long)(Hash(seed, 9) * 97f) + slot) % list.Length)];
    }

    static float Hash(int a, int b)
    {
        uint h = (uint)(a * 374761393 + b * 668265263); h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
        return (h & 0xFFFFFF) / 16777216f;
    }

    void OnEnable() => _one = this;
    void OnDisable() => Quiet();

    void OnDestroy()
    {
        if (_heights != null) Destroy(_heights);
        if (_meshes != null) foreach (var m in _meshes) Destroy(m);
        if (_mats != null) foreach (var m in _mats) Destroy(m);
    }

    void Quiet()
    {
        Shader.SetGlobalVector(WeatherId, Vector4.zero);
        Shader.SetGlobalVector(AreaId, Vector4.zero);
        Shader.SetGlobalVector(AmountId, Vector4.zero);
        if (_rainAudio != null) _rainAudio.volume = _windAudio.volume = 0f;
        if (_bolt != null) _bolt.enabled = false;
        _settled = false;
    }

    void LateUpdate()
    {
        var gen = CityGenerator.Instance;
        var cam = Camera.main;
        var root = gen != null ? gen.CityRoot : null;
        if (!weather || root == null || cam == null || gen.Theme == null) { if (_city != null) { Quiet(); _city = null; } return; }
        if (_mats == null) Build();
        if (root != _city) { _city = root; _settled = false; for (int i = 0; i < _which.Length; i++) _which[i] = new Vector2Int(int.MinValue, 0); }

        double clock = Clock;
        long slot = (long)(clock / Slot);
        float into = (float)(clock - slot * (double)Slot);
        // A night with a storm on the card has nothing but.
        Sky? held = Force ?? (Twists.Now == Twist.Storm ? Sky.Storm : null);
        Now = held ?? At(gen.Seed, slot);
        var m = held.HasValue ? Of(held.Value) : Mix.Lerp(Of(At(gen.Seed, slot > 0 ? slot - 1 : 0)), Of(Now), Mathf.SmoothStep(0f, 1f, into / Fade));

        // Ground takes a while to soak, longer to dry. Whoever arrives late starts from what it should be by now.
        float wantWet = Mathf.Clamp01(m.rain * 1.6f), wantSnow = Mathf.Clamp01(m.snow * 1.15f), dt = Time.deltaTime;
        if (!_settled) { _wet = wantWet; _lying = wantSnow; _settled = true; }
        _wet = Mathf.MoveTowards(_wet, wantWet, dt / (wantWet > _wet ? 18f : 70f));
        _lying = Mathf.MoveTowards(_lying, wantSnow, dt / (wantSnow > _lying ? 40f : 60f));

        Vector3 eye = Eye ?? cam.transform.position;
        FillHeights(eye);
        float t = (float)(clock % 600.0), angle = Hash(gen.Seed, 3) * 6.283f;
        Vector3 wind = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * m.wind;
        _drift += wind * dt;   // added up here: speed * clock would make every drop jump when the wind turns
        float flash = m.storm > .5f ? Lightning(gen.Seed, clock, m.storm) : 0f;

        Shader.SetGlobalVector(WeatherId, new Vector4(_wet, _lying, m.rain, t));
        Shader.SetGlobalVector(AreaId, new Vector4(eye.x, eye.z, Area, 1f));
        Shader.SetGlobalVector(WindId, new Vector4(wind.x, 0f, wind.z, t));
        Shader.SetGlobalVector(DriftId, _drift);
        Shader.SetGlobalVector(AmountId, new Vector4(m.rain, m.snow, m.leaves, flash));
        CityLook.Weather(gen.Theme, m.haze, m.overcast, Color.Lerp(new Color(.13f, .16f, .20f), new Color(.26f, .30f, .36f), Mathf.Max(m.snow * .6f, Mathf.InverseLerp(.012f, .042f, m.haze))), flash);

        var bounds = new Bounds(eye, Vector3.one * 60f);
        for (int k = 0; k < 4; k++)
        {
            float amount = k < 2 ? m.rain : k == 2 ? m.snow : m.leaves;
            if (amount < .01f) continue;
            Graphics.RenderMesh(new RenderParams(_mats[k]) { worldBounds = bounds }, _meshes[k], 0, Matrix4x4.identity);
        }

        _bolt.enabled = flash > .01f;
        _bolt.intensity = flash * .9f;
        // Sound, dulled under a roof.
        bool roof = HeightAt(eye) > eye.y + .3f;
        _under = Mathf.MoveTowards(_under, roof ? 1f : 0f, dt * 2.5f);
        _rainAudio.volume = volume * Mathf.Sqrt(m.rain) * Mathf.Lerp(.55f, .20f, _under);
        _windAudio.volume = volume * Mathf.Clamp01((m.wind - 1.5f) / 7f) * Mathf.Lerp(.5f, .12f, _under) * (.8f + .2f * Mathf.Sin(t * .5f));
        _muffle.cutoffFrequency = Mathf.Lerp(16000f, 750f, _under);
        _rainAudio.transform.position = eye;
    }

    /// <summary>One soft pulse every so often, the same on every machine; thunder follows.</summary>
    float Lightning(int seed, double clock, float strength)
    {
        const double Window = 11.0;
        int n = (int)(clock / Window);
        if (Hash(seed ^ n, 71) > .62f || CityPower.Dark > .5f && n % 2 == 0) return 0f;   // in a blackout it's the only light there is: about two a minute
        float at = 1f + 6f * Hash(seed ^ n, 72), since = (float)(clock - n * Window) - at, far = Hash(seed ^ n, 73);
        if (since > .5f + 2.2f * far && since < 4f && _lastClap != n)
        {
            _lastClap = n;
            _thunder.pitch = Mathf.Lerp(1.05f, .8f, far);
            _thunder.PlayOneShot(_claps[n % _claps.Length], volume * Mathf.Lerp(1f, .45f, far));
        }
        if (since < 0f || since > .7f) return 0f;
        float rise = Mathf.Clamp01(since / .06f), fall = Mathf.Exp(-Mathf.Max(0f, since - .06f) * 6f);
        return rise * fall * Mathf.Lerp(1f, .45f, far) * strength;
    }

    // ───────────── what's under the sky ─────────────

    void FillHeights(Vector3 eye)
    {
        int cx = Mathf.FloorToInt(eye.x / Cell), cz = Mathf.FloorToInt(eye.z / Cell);
        bool changed = false;
        for (int j = cz - Cells / 2; j < cz + Cells / 2; j++)
        for (int i = cx - Cells / 2; i < cx + Cells / 2; i++)
        {
            int k = (j % Cells + Cells) % Cells * Cells + (i % Cells + Cells) % Cells;
            var cell = new Vector2Int(i, j);
            if (_which[k] == cell) continue;
            _which[k] = cell;
            _height[k] = TopAt(new Vector3((i + .5f) * Cell, 260f, (j + .5f) * Cell));
            changed = true;
        }
        if (!changed) return;
        _heights.SetPixelData(_height, 0);
        _heights.Apply(false);
    }

    /// <summary>The highest thing that stays put. People, cars and props don't count.</summary>
    static float TopAt(Vector3 p)
    {
        for (int tries = 0; tries < 4; tries++)
        {
            if (!Physics.Raycast(p, Vector3.down, out var h, 400f, ~0, QueryTriggerInteraction.Ignore)) return -3f;
            if (h.rigidbody == null && h.collider.name != "Edge") return h.point.y;
            p.y = h.collider.bounds.min.y - .01f;
        }
        return p.y;
    }

    float HeightAt(Vector3 p)
    {
        int i = Mathf.FloorToInt(p.x / Cell), j = Mathf.FloorToInt(p.z / Cell);
        return _height[(j % Cells + Cells) % Cells * Cells + (i % Cells + Cells) % Cells];
    }

    // ───────────── parts ─────────────

    void Build()
    {
        _heights = new Texture2D(Cells, Cells, TextureFormat.RFloat, false, true) { name = "SkyHeight", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        Shader.SetGlobalTexture(HeightId, _heights);
        var shader = Resources.Load<Shader>("CityProps/Weather");
        int[] counts = { 9500, 700, 8500, 650 };
        _mats = new Material[4];
        _meshes = new Mesh[4];
        for (int k = 0; k < 4; k++)
        {
            _mats[k] = new Material(shader) { name = "Weather" + k, renderQueue = 3020 };
            _mats[k].SetFloat("_Kind", k);
            _meshes[k] = Quads(counts[k], 100 + k);
        }
        var go = new GameObject("Lightning");
        go.transform.SetParent(transform, false);
        go.transform.rotation = Quaternion.Euler(58f, 40f, 0f);
        _bolt = go.AddComponent<Light>();
        _bolt.type = LightType.Directional; _bolt.color = new Color(.75f, .84f, 1f); _bolt.shadows = LightShadows.None; _bolt.enabled = false;

        var ears = new GameObject("WeatherSound");
        ears.transform.SetParent(transform, false);
        AudioSource Voice(AudioClip clip)
        {
            var a = ears.AddComponent<AudioSource>();
            a.clip = clip; a.loop = clip != null; a.spatialBlend = 0f; a.volume = clip != null ? 0f : 1f; a.playOnAwake = false;
            if (clip != null && !Application.isBatchMode) a.Play();
            return a;
        }
        _rainAudio = Voice(Noise("Rain", 6f, 1)); _windAudio = Voice(Noise("Wind", 9f, 2)); _thunder = Voice(null);
        _muffle = ears.AddComponent<AudioLowPassFilter>();
        _claps = new[] { Clap(3), Clap(4), Clap(5) };
    }

    static Mesh Quads(int n, int seed)
    {
        var r = new System.Random(seed);
        var v = new Vector3[n * 4]; var s = new List<Vector4>(n * 4); var t = new int[n * 6];
        for (int i = 0; i < n; i++)
        {
            var q = new Vector4((float)r.NextDouble(), (float)r.NextDouble(), (float)r.NextDouble(), (i + .5f) / n);   // w: which drops go first as it eases off
            for (int c = 0; c < 4; c++) { v[i * 4 + c] = new Vector3(c % 2 * 2 - 1, c / 2, 0f); s.Add(q); }
            int a = i * 4, k = i * 6;
            t[k] = a; t[k + 1] = a + 2; t[k + 2] = a + 1; t[k + 3] = a + 1; t[k + 4] = a + 2; t[k + 5] = a + 3;
        }
        var m = new Mesh { name = "Weather", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        m.vertices = v; m.SetUVs(0, s); m.triangles = t;
        m.bounds = new Bounds(Vector3.zero, Vector3.one * 5000f);
        m.UploadMeshData(true);
        return m;
    }

    const int Rate = 22050;

    /// <summary>Loops of shaped noise: 1 = rain (hiss with patter), 2 = wind (a low moan that comes and goes).</summary>
    static AudioClip Noise(string name, float seconds, int kind)
    {
        var r = new System.Random(kind * 77);
        int n = (int)(seconds * Rate), over = Rate / 2;
        var d = new float[n + over];
        float a = 0f, b = 0f, c = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float w = (float)r.NextDouble() * 2f - 1f, p = i / (float)n * 6.283f;
            if (kind == 1)
            {
                a += (w - a) * .55f; b += (w - b) * .06f;
                if (r.NextDouble() < .004) c = .8f * (float)r.NextDouble();
                c *= .985f;
                d[i] = (a - b) * .5f + b * .8f + c * w * .7f;
            }
            else
            {
                float cut = .018f + .012f * Mathf.Sin(p) + .008f * Mathf.Sin(p * 3f + 1f);
                a += (w - a) * cut; b += (a - b) * cut;
                d[i] = b * (1f + .5f * Mathf.Sin(p * 2f + 2f));
            }
        }
        var o = new float[n];
        System.Array.Copy(d, o, n);
        for (int i = 0; i < over; i++) o[i] = Mathf.Lerp(d[n + i], d[i], i / (float)over);   // joins up with its own end
        return Clip(name, o, .8f);
    }

    static AudioClip Clap(int seed)
    {
        var r = new System.Random(seed * 13);
        int n = (int)(4.2f * Rate);
        var d = new float[n];
        float a = 0f, b = 0f, roll = 1f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, w = (float)r.NextDouble() * 2f - 1f;
            if (i % 2600 == 0) roll = .35f + .65f * (float)r.NextDouble();
            float cut = Mathf.Lerp(.05f, .010f, Mathf.Clamp01(t * .8f));
            a += (w - a) * cut; b += (a - b) * cut * 1.6f;
            d[i] = b * Mathf.Clamp01(t * 14f) * Mathf.Exp(-t * .95f) * Mathf.Lerp(1f, roll, Mathf.Clamp01(t * 2f)) * Mathf.Clamp01((4.2f - t) * 2f);
        }
        return Clip("Thunder", d, .9f);
    }

    static AudioClip Clip(string name, float[] d, float peak)
    {
        float max = 1e-4f;
        foreach (float x in d) max = Mathf.Max(max, Mathf.Abs(x));
        for (int i = 0; i < d.Length; i++) d[i] *= peak / max;
        var c = AudioClip.Create(name, d.Length, 1, Rate, false);
        c.SetData(d, 0);
        return c;
    }
}
