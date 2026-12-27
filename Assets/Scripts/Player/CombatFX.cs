using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Local combat feedback: impact sounds, whooshes and a small spark burst. Static, created on first use, nothing
/// networked: every machine calls it from what it sees (PlayerCombat on the attacker's machine when a hit lands,
/// DrunkCharacterAnimator on every copy when a punch or hit reaction plays). Contacts seen first hand always play.
/// An echo (the replicated reaction to one) is dropped for <see cref="DedupeTime"/> after a first-hand contact on the
/// same target, so fast combinations keep every impact and still never double up.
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
    static readonly Dictionary<int, float> _lastHit = new(), _lastEcho = new();
    static AudioClip _guard, _crack;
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
        _guard = GuardSmack(31);
        _crack = Crack(41);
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

    /// <summary>This machine is about to show a contact itself: ignore the reaction it causes.</summary>
    public static void Claim(Transform target)
    {
        if (target == null) return;
        if (_lastHit.Count > 64) _lastHit.Clear();
        _lastHit[target.GetInstanceID()] = Time.time;
    }

    static bool Fresh(Transform target, bool echo)
    {
        if (target == null) return true;
        if (!echo) { Claim(target); return true; }
        int id = target.GetInstanceID();
        if (_lastHit.TryGetValue(id, out float t) && Time.time - t < DedupeTime) return false;
        if (_lastEcho.TryGetValue(id, out t) && Time.time - t < 0.08f) return false;
        if (_lastEcho.Count > 64) _lastEcho.Clear();
        _lastEcho[id] = Time.time;
        return true;
    }

    /// <summary>A punch stopped by a guard: a dry slap and a few cold sparks, so it never reads as a clean hit.</summary>
    public static void Block(Transform target, Vector3 point, bool echo = false)
    {
        if (!Ensure() || !Fresh(target, echo)) return;
        Play(_guard, point, 0.6f, 1f);
        if (_sparks == null) return;
        var e = new ParticleSystem.EmitParams { position = point, applyShapeToPosition = false, startColor = new Color(0.45f, 0.7f, 1f) };
        for (int i = 0; i < 5; i++)
        {
            e.velocity = new Vector3((float)_rng.NextDouble() - 0.5f, (float)_rng.NextDouble() - 0.3f, (float)_rng.NextDouble() - 0.5f) * 4f;
            e.startLifetime = 0.12f;
            e.startSize = 0.05f;
            _sparks.Emit(e, 1);
        }
    }

    /// <summary>A hit landing on <paramref name="target"/> at <paramref name="point"/>. strength 0..1.
    /// echo = a replicated reaction rather than a contact this machine detected.</summary>
    public static void Hit(Transform target, Vector3 point, float strength, bool heavy, bool echo = false)
    {
        if (!Ensure() || !Fresh(target, echo)) return;
        strength = Mathf.Clamp01(strength);
        var clip = heavy ? _heavy[_rng.Next(_heavy.Length)] : _thuds[_rng.Next(_thuds.Length)];
        Play(clip, point, Mathf.Lerp(0.55f, 1f, strength), heavy ? 0.9f : 1.05f);
        Play(_crack, point, Mathf.Lerp(0.35f, 0.9f, strength), heavy ? 0.85f : 1.1f);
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

    static AudioClip _beat;
    /// <summary>Your own heart, when there isn't much left in you.</summary>
    public static void Heartbeat(Vector3 ear, float volume)
    {
        if (!Ensure()) return;
        if (!_beat)
        {
            var data = new float[(int)(0.42f * SampleRate)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate, u = t - 0.17f;
                data[i] = Mathf.Sin(2f * Mathf.PI * 58f * t) * Mathf.Exp(-t * 26f) * Mathf.Clamp01(t * 200f)
                    + (u > 0f ? 0.7f * Mathf.Sin(2f * Mathf.PI * 49f * u) * Mathf.Exp(-u * 24f) * Mathf.Clamp01(u * 200f) : 0f);
            }
            Normalize(data, 0.9f);
            _beat = AudioClip.Create("Heartbeat", data.Length, 1, SampleRate, false);
            _beat.SetData(data, 0);
        }
        Play(_beat, ear, volume, 1f);
    }

    public enum Voice { Hey, Roar, Scream, Laugh, Grunt }
    static readonly Dictionary<Voice, AudioClip> _voices = new();

    /// <summary>Somebody shouting. No words, just drunk vowels; <paramref name="pitch"/> is the person.</summary>
    public static void Shout(Vector3 pos, Voice voice, float pitch)
    {
        if (!Ensure()) return;
        if (!_voices.TryGetValue(voice, out var clip) || !clip) _voices[voice] = clip = Vocal(voice);
        Play(clip, pos, voice is Voice.Roar or Voice.Scream ? 0.85f : 0.6f, pitch);
    }

    // A buzzing throat through two vowel resonances that slide while they shout.
    static AudioClip Vocal(Voice voice)
    {
        var (length, from, to, a, b, rough) = voice switch
        {
            Voice.Roar => (0.85f, 125f, 185f, new Vector2(620f, 1050f), new Vector2(760f, 1250f), 0.55f),
            Voice.Scream => (0.75f, 390f, 300f, new Vector2(850f, 1350f), new Vector2(760f, 1150f), 0.2f),
            Voice.Laugh => (0.9f, 190f, 140f, new Vector2(700f, 1150f), new Vector2(650f, 1080f), 0.3f),
            Voice.Grunt => (0.22f, 150f, 95f, new Vector2(500f, 900f), new Vector2(380f, 800f), 0.4f),
            _ => (0.42f, 175f, 215f, new Vector2(480f, 850f), new Vector2(330f, 2100f), 0.25f),
        };
        var rng = new System.Random(61 + (int)voice);
        var data = new float[(int)(length * SampleRate)];
        float phase = 0f, a1 = 0f, a2 = 0f, b1 = 0f, b2 = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)SampleRate, p = i / (float)data.Length;
            float pitch = Mathf.Lerp(from, to, Mathf.Sin(p * Mathf.PI * 0.6f)) * (1f + 0.035f * Mathf.Sin(t * 38f));
            pitch *= 1f + rough * 0.12f * ((float)rng.NextDouble() - 0.5f);
            phase = Mathf.Repeat(phase + pitch / SampleRate, 1f);
            float noise = (float)rng.NextDouble() * 2f - 1f;
            float throat = (1f - 2f * phase) * (1f - 0.5f * rough * Mathf.Abs(Mathf.Sin(t * 190f))) + noise * 0.25f * rough;
            Vector2 f = Vector2.Lerp(a, b, Mathf.SmoothStep(0f, 1f, p));
            float x = Ring(throat, f.x, 0.985f, ref a1, ref a2) + 0.6f * Ring(throat, f.y, 0.98f, ref b1, ref b2);
            float env = Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((length - t) / (length * 0.35f));
            if (voice == Voice.Laugh) env *= Mathf.Max(0f, Mathf.Sin(t * 33f));
            data[i] = x * env;
        }
        Normalize(data, 1f);
        for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i] * 1.6f, -0.85f, 0.85f);   // pushed until it cracks
        var clip = AudioClip.Create("Voice" + voice, data.Length, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static float Ring(float x, float frequency, float r, ref float y1, ref float y2)
    {
        float y = (1f - r) * x + 2f * r * Mathf.Cos(2f * Mathf.PI * frequency / SampleRate) * y1 - r * r * y2;
        y2 = y1;
        y1 = y;
        return y;
    }

    static AudioClip _report;
    public static void Gunshot(Vector3 muzzle,Vector3 end)
    {
        if (!Ensure()) return;
        if (!_report)
        {
            var random = new System.Random(51);
            var samples = new float[SampleRate/3];
            float filtered = 0;
            for (int i=0;i<samples.Length;i++)
            {
                float t = i/(float)SampleRate;
                float noise = (float)random.NextDouble()*2-1;
                filtered = Mathf.Lerp(filtered,noise,.18f);
                samples[i] = Mathf.Clamp(noise*Mathf.Exp(-120*t)+filtered*1.2f*Mathf.Exp(-15*t)
                    +.58f*Mathf.Sin(600*t)*Mathf.Exp(-32*t),-1,1);
            }
            _report = AudioClip.Create("Pistol",samples.Length,1,SampleRate,false);
            _report.SetData(samples,0);
        }
        Play(_report,muzzle,.9f,1f);
        if (!_sparks) return;
        var e = new ParticleSystem.EmitParams {position=muzzle,startColor=new Color(1,.66f,.16f),
            startSize=.6f,startLifetime=.065f,applyShapeToPosition=false};
        _sparks.Emit(e,2);
        e.startSize = .095f;
        e.startLifetime = .045f;
        for (int i=1;i<=60;i++)
        {
            e.position = Vector3.Lerp(muzzle,end,i/60f);
            _sparks.Emit(e,1);
        }
    }

    public static void Flame(Vector3 center, Vector3 direction)
    {
        if (!Ensure() || !_sparks) return;
        var e = new ParticleSystem.EmitParams { applyShapeToPosition = false, startLifetime = .065f };
        e.position = center;
        e.startColor = new Color(1f,.19f,.015f);
        e.startSize = .95f;
        _sparks.Emit(e,1);
        e.startColor = new Color(1f,.83f,.23f);
        e.startSize = .53f;
        _sparks.Emit(e,1);
        for (int i = 0; i < 2; i++)
        {
            Vector3 curl = new Vector3((float)_rng.NextDouble()-.5f,(float)_rng.NextDouble(),(float)_rng.NextDouble()-.5f);
            e.position = center + curl * .17f;
            e.velocity = curl * 2f - direction * 1.5f;
            e.startLifetime = .14f;
            e.startSize = .23f;
            e.startColor = new Color(1f,.09f,.005f);
            _sparks.Emit(e,1);
        }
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
                px[y * n + x] = new Color(a, a, a, a);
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

    /// <summary>The top of a punch: a sharp split-second snap over the body thump, so contact cuts through the street.</summary>
    static AudioClip Crack(int seed)
    {
        var rng = new System.Random(seed);
        var data = new float[(int)(0.09f * SampleRate)];
        float low = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)SampleRate;
            float noise = (float)rng.NextDouble() * 2f - 1f;
            low += (noise - low) * 0.22f;
            // Two contacts 9 ms apart: skin, then bone.
            float second = t > 0.009f ? Mathf.Exp(-(t - 0.009f) * 95f) : 0f;
            data[i] = (noise - low) * Mathf.Exp(-t * 420f) + low * 1.8f * second;
        }
        Normalize(data, 0.95f);
        var clip = AudioClip.Create("Crack", data.Length, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>Knuckles on forearms: a short mid-range slap with none of the body thump.</summary>
    static AudioClip GuardSmack(int seed)
    {
        var rng = new System.Random(seed);
        var data = new float[(int)(0.11f * SampleRate)];
        float low = 0f, wide = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)SampleRate;
            float noise = (float)rng.NextDouble() * 2f - 1f;
            wide += (noise - wide) * 0.35f;
            low += (noise - low) * 0.06f;
            data[i] = (wide - low) * Mathf.Exp(-t * 60f) + 0.35f * Mathf.Sin(2f * Mathf.PI * 310f * t) * Mathf.Exp(-t * 75f);
        }
        Normalize(data, 0.8f);
        var clip = AudioClip.Create("Guard", data.Length, 1, SampleRate, false);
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
