using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The generated city's look (the "look pass"), driven by the theme's <c>Look</c> settings:
///   • Atmosphere — a three-colour ambient (cool sky above, theme colour at eye level, dark warm ground)
///     instead of one flat colour, so things have a top and a bottom; fog matched to the sky's horizon.
///   • Sky        — <c>BarCrawl/NightSky</c>: dark zenith, the city's light-pollution glow on the horizon, stars.
///   • Grade      — a global post-processing volume under the city root: bloom so neon and bulbs glow,
///     split toning (cool shadows, warm highlights), contrast / saturation / exposure per neighbourhood.
///   • Wet streets — the road gets a generated tiling map: damp asphalt with puddles that mirror the lights.
///   • Lamp cones — <c>BarCrawl/LightCone</c>: a soft additive cone of light under every street lamp.
///
/// Atmosphere, sky and the volume are play mode only (edit-mode previews keep the scene's settings and
/// don't dirty it). Wet roads and cones are geometry/materials, built in both modes. Local only: nothing
/// here is synced, and none of it draws from the generator's RNG.
/// </summary>
public static class CityLook
{
    // ─────────────────────────── atmosphere / sky / grade (play mode) ───────────────────────────

    static Material _sky;
    /// <summary>How well you can see between the lamps.</summary>
    const float Moonlight = 1.75f;

    /// <summary>What's left of the light in the air and the sky: 1 = an ordinary night, less in a blackout.</summary>
    public static float Glow = 1f;
    /// <summary>Extra fog density with all the light gone: shapes sink into it a street away.</summary>
    const float DarkAir = .02f;

    /// <summary>Weather on top of the theme's air: haze (extra fog density), overcast 0..1 hides the stars, flash = lightning.</summary>
    public static void Weather(CityTheme t, float haze, float overcast, Color hazeTint, float flash)
    {
        if (t == null || !t.overrideAtmosphere) return;
        Color fog = Color.Lerp(t.fogColor + t.skyGlow * 0.35f, hazeTint, overcast * 0.45f) * Glow + new Color(.10f, .12f, .18f) * flash;
        RenderSettings.fog = t.fogDensity + haze > 0f;
        RenderSettings.fogDensity = t.fogDensity + haze + (1f - Glow) * DarkAir;
        RenderSettings.fogColor = fog;
        if (_sky == null) return;
        _sky.SetFloat("_Stars", t.stars * (1f - overcast) * Glow * Glow * Glow);
        _sky.SetColor("_Glow", t.skyGlow * Glow);
        _sky.SetColor("_Ground", t.fogColor * (.4f * Glow));
        _sky.SetColor("_Horizon", Color.Lerp(t.fogColor * Glow, fog, overcast));
        _sky.SetColor("_Zenith", Color.Lerp(t.skyZenith * Glow, fog * .55f, overcast) + new Color(.16f, .19f, .28f) * flash);
    }

    /// <summary>Less light from the sky (1 = as usual): the town's own glow goes when its lamps do.</summary>
    public static void Dim(CityTheme t, float light)
    {
        if (t == null || !t.overrideAtmosphere) return;
        Ambient(t, Moonlight * light);
        DynamicGI.UpdateEnvironment();
    }

    static void Ambient(CityTheme t, float light)
    {
        RenderSettings.ambientSkyColor = Color.Lerp(t.ambientColor * 1.6f, t.shadowTint * 0.45f, 0.25f) * light;
        RenderSettings.ambientEquatorColor = t.ambientColor * 1.2f * light;
        RenderSettings.ambientGroundColor = Color.Lerp(t.ambientColor * 0.45f, t.lampColor * 0.12f, 0.35f) * light;
    }

    public static void ApplyAtmosphere(CityTheme t)
    {
        if (t == null || !t.overrideAtmosphere) return;
        Color fog = t.fogColor + t.skyGlow * 0.35f;
        RenderSettings.fog = t.fogDensity > 0f;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = fog;
        RenderSettings.fogDensity = t.fogDensity;

        // Trilight: light from above a little cooler and brighter, the ground bounce darker and warmer.
        RenderSettings.ambientMode = AmbientMode.Trilight;
        Ambient(t, Moonlight);

        var shader = Resources.Load<Shader>("CityProps/NightSky");
        if (shader != null && shader.isSupported)
        {
            if (_sky == null) _sky = new Material(shader) { name = "CityNightSky" };
            _sky.SetColor("_Zenith", t.skyZenith);
            _sky.SetColor("_Horizon", t.fogColor);
            _sky.SetColor("_Glow", t.skyGlow);
            _sky.SetFloat("_GlowHeight", t.skyGlowHeight);
            _sky.SetColor("_Ground", t.fogColor * 0.4f);
            _sky.SetFloat("_Stars", t.stars);
            RenderSettings.skybox = _sky;
        }
        DynamicGI.UpdateEnvironment();   // ambient probe + reflections of the new sky (wet road, glass)
    }

    /// <summary>A global post-processing volume for this city, parented to the city root (goes away with it).</summary>
    public static Volume AddGrade(Transform root, CityTheme t)
    {
        if (root == null || t == null) return null;
        var go = new GameObject("CityLook Volume");
        go.transform.SetParent(root, false);
        var v = go.AddComponent<Volume>();
        v.isGlobal = true;
        v.priority = 10f;   // over the scene's Global Volume; under DrunkPostFX (50), which only touches its own effects
        var p = ScriptableObject.CreateInstance<VolumeProfile>();
        p.name = "CityLook";
        v.sharedProfile = p;

        var bloom = p.Add<Bloom>(true);
        bloom.intensity.Override(t.bloomIntensity);
        bloom.threshold.Override(t.bloomThreshold);
        bloom.scatter.Override(0.72f);
        bloom.tint.Override(Color.white);

        var tone = p.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);

        var adj = p.Add<ColorAdjustments>(true);
        adj.postExposure.Override(t.postExposure);
        adj.contrast.Override(t.contrast);
        adj.saturation.Override(t.saturation);

        var split = p.Add<SplitToning>(true);
        split.shadows.Override(t.shadowTint);
        split.highlights.Override(t.highlightTint);
        split.balance.Override(t.splitBalance);

        var smh = p.Add<ShadowsMidtonesHighlights>(true);
        Color sh = Color.Lerp(Color.white, t.shadowTint, 0.35f);
        smh.shadows.Override(new Vector4(sh.r, sh.g, sh.b, -0.05f));   // deepen the darks a touch
        return v;
    }

    // ─────────────────────────── wet streets ───────────────────────────

    static readonly Dictionary<int, (Texture2D albedo, Texture2D gloss)> _wet = new();

    /// <summary>
    /// The road material: damp asphalt with puddles. <paramref name="tileMetres"/> = size of one texture tile;
    /// <paramref name="roadSize"/> = the road slab's x/z size (it's one big box with 0..1 UVs per face).
    /// </summary>
    public static Material WetRoad(Color roadColor, CityTheme t, Vector2 roadSize, float tileMetres = 16f)
    {
        var (albedo, gloss) = WetMaps(t.wetness, t.puddles);
        Material m;
        if (PaintedLook.Available)
        {
            m = PaintedLook.Make("City_WetRoad", roadColor * 1.9f, 1f, patch: 0f);   // the painted patches in the map bring it back down in places
            m.SetTexture("_GlossMap", gloss);     // alpha = smoothness; the weather wets it further
            m.SetFloat("_Road", 1f);
        }
        else
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "City_WetRoad", enableInstancing = true };
            m.SetColor("_BaseColor", roadColor * 1.9f);
            m.SetTexture("_MetallicGlossMap", gloss);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", 1f);
            m.SetFloat("_Metallic", 0f);
        }
        m.SetTexture("_BaseMap", albedo);
        m.SetTextureScale("_BaseMap", new Vector2(roadSize.x / tileMetres, roadSize.y / tileMetres));
        return m;
    }

    static (Texture2D, Texture2D) WetMaps(float wetness, float puddles)
    {
        int key = Mathf.RoundToInt(wetness * 20f) * 100 + Mathf.RoundToInt(puddles * 20f);
        if (_wet.TryGetValue(key, out var maps) && maps.albedo != null) return maps;
        const int N = 256;
        var albedo = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "WetRoad_Albedo", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
        var gloss = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "WetRoad_Gloss", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
        var a = new Color32[N * N];
        var g = new Color32[N * N];
        float dry = Mathf.Lerp(0.25f, 0.6f, wetness);
        float cut = Mathf.Lerp(0.72f, 0.5f, puddles);   // fbm above this = puddle
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float u = x / (float)N, v = y / (float)N;
            float big = Fbm(u, v, 4, 5, 11);                         // puddle shapes
            float fine = Fbm(u, v, 32, 3, 57);                       // asphalt grain
            float stain = Fbm(u, v, 8, 3, 91);                       // oil / patching
            float puddle = puddles > 0f ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(cut, cut + 0.06f, big)) : 0f;
            float shade = 0.82f + 0.3f * fine - 0.18f * Mathf.Clamp01((stain - 0.55f) * 4f);
            // Brush patches: angular planes of tar, a few of them old repairs, like the painted walls.
            shade *= 0.80f + 0.34f * Patch(u, v, 13, 5) + 0.16f * Patch(v, u, 29, 8) - (Patch(u, v, 5, 23) > 0.8f ? 0.2f : 0f);
            shade = Mathf.Lerp(shade, 0.42f, puddle);                // water darkens the asphalt
            float smooth = Mathf.Lerp(dry + 0.15f * (fine - 0.5f) + 0.1f * Mathf.Clamp01((stain - 0.5f) * 3f), 0.97f, puddle);
            byte s = (byte)(Mathf.Clamp01(shade) * 255f);
            a[y * N + x] = new Color32(s, s, s, 255);
            g[y * N + x] = new Color32(0, 0, 0, (byte)(Mathf.Clamp01(smooth) * 255f));
        }
        albedo.SetPixels32(a); albedo.Apply(true, true);
        gloss.SetPixels32(g); gloss.Apply(true, true);
        maps = (albedo, gloss);
        _wet[key] = maps;
        return maps;
    }

    /// <summary>Tileable flat-toned angular cells, 0..1.</summary>
    static float Patch(float u, float v, int cells, int seed)
    {
        float x = u * cells, y = v * cells, best = 99f, tone = 0f;
        int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
        for (int j = -1; j <= 1; j++)
        for (int i = -1; i <= 1; i++)
        {
            uint h = (uint)((((cx + i) % cells + cells) % cells) * 374761393 + (((cy + j) % cells + cells) % cells) * 668265263 + seed * 144665);
            h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
            float dx = cx + i + (h & 255) / 255f - x, dy = cy + j + ((h >> 8) & 255) / 255f - y;
            float d = Mathf.Abs(dx) * 0.7f + Mathf.Abs(dy) + Mathf.Abs(dx + dy) * 0.4f;   // straight-edged, not round
            if (d < best) { best = d; tone = ((h >> 16) & 255) / 255f; }
        }
        return tone;
    }

    /// <summary>Tileable value-noise fbm (period 1 in u/v), 0..1.</summary>
    static float Fbm(float u, float v, int freq, int octaves, int seed)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        for (int o = 0; o < octaves; o++)
        {
            sum += amp * ValueNoise(u * freq, v * freq, freq, seed + o * 17);
            norm += amp;
            amp *= 0.5f;
            freq *= 2;
        }
        return sum / norm;
    }

    static float ValueNoise(float x, float y, int period, int seed)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
        float H(int ix, int iy)
        {
            ix = ((ix % period) + period) % period; iy = ((iy % period) + period) % period;
            uint h = (uint)(ix * 374761393 + iy * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
        return Mathf.Lerp(Mathf.Lerp(H(x0, y0), H(x0 + 1, y0), fx), Mathf.Lerp(H(x0, y0 + 1), H(x0 + 1, y0 + 1), fx), fy);
    }

    // ─────────────────────────── lamp cones ───────────────────────────

    static Mesh _cone;
    static readonly Dictionary<Color, Material> _coneMats = new();

    /// <summary>A soft cone of light from <paramref name="lampWorldLocal"/> (parent-local) straight down to the ground.</summary>
    public static GameObject LampCone(Transform parent, Vector3 lampLocal, float height, Color color, float intensity)
    {
        if (intensity <= 0f) return null;
        var shader = Resources.Load<Shader>("CityProps/LightCone");
        if (shader == null || !shader.isSupported) return null;
        if (!_coneMats.TryGetValue(color, out var mat) || mat == null)
        {
            mat = new Material(shader) { name = "LampCone" };
            mat.SetColor("_Color", color);
            mat.SetFloat("_Intensity", intensity);
            _coneMats[color] = mat;
        }
        if (_cone == null) _cone = BuildCone(24);
        var go = new GameObject("LampCone");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = lampLocal;
        float radius = height * 0.55f;
        go.transform.localScale = new Vector3(radius, height, radius);
        go.AddComponent<MeshFilter>().sharedMesh = _cone;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return go;
    }

    /// <summary>An open cone: apex region at y=0 (small radius), base at y=-1 (radius 1). UV.y 0 at the top, 1 at the bottom.</summary>
    static Mesh BuildCone(int seg)
    {
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        const float top = 0.08f;
        for (int i = 0; i <= seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2f;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var n = (dir + Vector3.up * (1f - top)).normalized;   // outward, tilted by the cone's slope
            verts.Add(dir * top); norms.Add(n); uvs.Add(new Vector2(i / (float)seg, 0f));
            verts.Add(dir + Vector3.down); norms.Add(n); uvs.Add(new Vector2(i / (float)seg, 1f));
        }
        for (int i = 0; i < seg; i++)
        {
            int k = i * 2;
            tris.Add(k); tris.Add(k + 2); tris.Add(k + 1);
            tris.Add(k + 1); tris.Add(k + 2); tris.Add(k + 3);
        }
        var m = new Mesh { name = "LampCone" };
        m.SetVertices(verts); m.SetNormals(norms); m.SetUVs(0, uvs); m.SetTriangles(tris, 0);
        m.bounds = new Bounds(new Vector3(0f, -0.5f, 0f), new Vector3(2.2f, 1.2f, 2.2f));
        return m;
    }
}
