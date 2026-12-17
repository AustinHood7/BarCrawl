using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Local combat feedback: impact sounds, whooshes and a small spark burst. Static, created on first use, nothing
/// networked: every machine calls it from what it sees (PlayerCombat on the attacker's machine when a hit lands,
/// DrunkCharacterAnimator on every copy when a punch or hit reaction plays). A hit on the same target within
/// <see cref="DedupeTime"/> plays once, so the attacker's instant hit and the victim's replicated hit reaction
/// arriving a moment later don't double up.
///
/// Placeholder audio: the clips are synthesized at startup (a pitched-down thump plus a noise click; whoosh =
/// filtered noise) until real sound effects exist. Swap <see cref="_thuds"/> / <see cref="_heavy"/> /
/// <see cref="_whoosh"/> for imported clips later.
/// </summary>
public static class CombatFX
{
    public const float DedupeTime = 0.35f;
    const int SampleRate = 44100;
    const int PoolSize = 10;

    static GameObject _root;
    static AudioSource[] _pool;
    static int _next;
    static AudioClip[] _thuds, _heavy, _whoosh;
    static ParticleSystem _sparks;
    static readonly Dictionary<int, float> _lastHit = new();
    static System.Random _rng = new System.Random(1234);

    static bool Ensure()
    {
        if (_root != null) return true;
        if (!Application.isPlaying) return false;
        _root = new GameObject("CombatFX");
        Object.DontDestroyOnLoad(_root);
        _pool = new AudioSource[PoolSize];
        for (int i = 0; i < PoolSize; i++)
        {
            var go = new GameObject("Voice" + i);
            go.transform.SetParent(_root.transform, false);
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.spatialBlend = 1f;
            a.rolloffMode = AudioRolloffMode.Logarithmic;
            a.minDistance = 1.5f;
            a.maxDistance = 40f;
            a.dopplerLevel = 0f;
            _pool[i] = a;
        }
        _thuds = new[] { Thud(1, false), Thud(2, false), Thud(3, false) };
        _heavy = new[] { Thud(11, true), Thud(12, true) };
        _whoosh = new[] { Whoosh(21, false), Whoosh(22, false), Whoosh(23, true) };
        _sparks = BuildSparks(_root.transform);
        return true;
    }

    // ─────────────────────────── API ───────────────────────────

    /// <summary>A punch being thrown (every copy plays it).</summary>
    public static void Whoosh(Vector3 pos, bool heavy)
    {
        if (!Ensure()) return;
        Play(heavy ? _whoosh[2] : _whoosh[_rng.Next(2)], pos, heavy ? 0.55f : 0.4f, heavy ? 0.85f : 1f);
    }

    /// <summary>A hit landing on <paramref name="target"/> at <paramref name="point"/>. strength 0..1.</summary>
    public static void Hit(Transform target, Vector3 point, float strength, bool heavy)
    {
        if (!Ensure()) return;
        if (target != null)
        {
            int id = target.GetInstanceID();
            if (_lastHit.TryGetValue(id, out float t) && Time.time - t < DedupeTime) return;
            _lastHit[id] = Time.time;
            if (_lastHit.Count > 64) _lastHit.Clear();
        }
        strength = Mathf.Clamp01(strength);
        var clip = heavy ? _heavy[_rng.Next(_heavy.Length)] : _thuds[_rng.Next(_thuds.Length)];
        Play(clip, point, Mathf.Lerp(0.55f, 1f, strength), heavy ? 0.9f : 1.05f);
        Burst(point, strength, heavy);
    }

    static void Play(AudioClip clip, Vector3 pos, float volume, float pitch)
    {
        var a = _pool[_next];
        _next = (_next + 1) % _pool.Length;
        a.transform.position = pos;
        a.clip = clip;
        a.volume = volume;
        a.pitch = pitch * (0.92f + 0.16f * (float)_rng.NextDouble());
        a.Play();
    }

    static void Burst(Vector3 point, float strength, bool heavy)
    {
        if (_sparks == null) return;
        var e = new ParticleSystem.EmitParams { position = point, applyShapeToPosition = false };
        // Flash.
        e.velocity = Vector3.zero;
        e.startLifetime = 0.09f;
        e.startSize = heavy ? 0.7f : 0.45f;
        e.startColor = new Color(1f, 0.95f, 0.8f, 0.9f);
        _sparks.Emit(e, 1);
        // Sparks.
        int n = heavy ? 14 : 8;
        for (int i = 0; i < n; i++)
        {
            Vector3 dir = new Vector3((float)_rng.NextDouble() * 2f - 1f, (float)_rng.NextDouble() * 1.4f - 0.2f, (float)_rng.NextDouble() * 2f - 1f).normalized;
            e.velocity = dir * Mathf.Lerp(2f, 4.5f, (float)_rng.NextDouble()) * (0.7f + 0.6f * strength);
            e.startLifetime = Mathf.Lerp(0.15f, 0.32f, (float)_rng.NextDouble());
            e.startSize = Mathf.Lerp(0.04f, 0.08f, (float)_rng.NextDouble());
            e.startColor = Color.Lerp(new Color(1f, 0.85f, 0.4f), new Color(1f, 1f, 0.9f), (float)_rng.NextDouble());
            _sparks.Emit(e, 1);
        }
    }

    // ─────────────────────────── building ───────────────────────────

    static ParticleSystem BuildSparks(Transform parent)
    {
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) return null;
        var go = new GameObject("Sparks");
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 0.5f;
        main.maxParticles = 400;
        var em = ps.emission; em.rateOverTime = 0f;
        var shape = ps.shape; shape.enabled = false;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var mat = new Material(shader) { name = "CombatSparks" };
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 2f);   // additive
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = 3000;
        mat.SetTexture("_BaseMap", SoftDot());
        mat.SetColor("_BaseColor", Color.white);
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        ps.Play();
        return ps;
    }

    static Texture2D SoftDot()
    {
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "CombatDot" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                a = a * a;
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    /// <summary>A punch impact: a pitched-down body thump plus a short noise click (louder, lower when heavy).</summary>
    static AudioClip Thud(int seed, bool heavy)
    {
        var rng = new System.Random(seed);
        float len = heavy ? 0.34f : 0.2f;
        int count = (int)(len * SampleRate);
        var data = new float[count];
        float phase = 0f, lp = 0f, hp = 0f, prev = 0f;
        float f0 = heavy ? 115f : 150f, f1 = heavy ? 42f : 60f;
        float decay = heavy ? 11f : 19f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float f = Mathf.Lerp(f1, f0, Mathf.Exp(-t * 30f));
            phase += 2f * Mathf.PI * f / SampleRate;
            float body = Mathf.Sin(phase) * Mathf.Exp(-t * decay);
            float noise = (float)rng.NextDouble() * 2f - 1f;
            lp += (noise - lp) * (heavy ? 0.25f : 0.4f);         // muffled smack
            float click = lp * Mathf.Exp(-t * (heavy ? 70f : 110f)) * 0.9f;
            hp = 0.9f * (hp + noise - prev); prev = noise;         // a bit of slap on top
            float slap = hp * Mathf.Exp(-t * 160f) * (heavy ? 0.15f : 0.3f);
            data[i] = Mathf.Clamp(body * 0.9f + click + slap, -1f, 1f);
        }
        Normalize(data, 0.9f);
        var clip = AudioClip.Create(heavy ? "HitHeavy" : "HitLight", count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>A swing: band-limited noise swelling and fading, the filter opening as it passes.</summary>
    static AudioClip Whoosh(int seed, bool heavy)
    {
        var rng = new System.Random(seed);
        float len = heavy ? 0.36f : 0.24f;
        int count = (int)(len * SampleRate);
        var data = new float[count];
        float lp1 = 0f, lp2 = 0f;
        for (int i = 0; i < count; i++)
        {
            float p = i / (float)count;
            float env = Mathf.Sin(Mathf.PI * Mathf.Pow(p, 0.7f));
            env *= env;
            float cutoff = Mathf.Lerp(0.03f, heavy ? 0.16f : 0.22f, env);
            float noise = (float)rng.NextDouble() * 2f - 1f;
            lp1 += (noise - lp1) * cutoff;
            lp2 += (lp1 - lp2) * cutoff;
            data[i] = (lp1 - lp2 * 0.6f) * env;
        }
        Normalize(data, 0.7f);
        var clip = AudioClip.Create("Whoosh", count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static void Normalize(float[] d, float peak)
    {
        float m = 0f;
        foreach (var v in d) m = Mathf.Max(m, Mathf.Abs(v));
        if (m < 1e-5f) return;
        float k = peak / m;
        for (int i = 0; i < d.Length; i++) d[i] *= k;
    }
}
