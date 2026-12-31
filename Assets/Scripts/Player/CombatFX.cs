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

    static void Play(AudioClip clip, Vector3 pos, float volume, float pitch, float near = 1.5f)
    {
        var a = _pool[_next];
        _next = (_next + 1) % _pool.Length;
        a.transform.position = pos;
        a.clip = clip;
        a.volume = volume;
        a.minDistance = near;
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

    static AudioClip _scrape, _shutter, _thunk, _rustle;

    static AudioClip Noise(string name, float seconds, int seed, System.Func<float, float, float, float> shape)
    {
        var rng = new System.Random(seed);
        var data = new float[(int)(seconds * SampleRate)];
        float low = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)SampleRate, n = (float)rng.NextDouble() * 2f - 1f;
            low = Mathf.Lerp(low, n, .06f);
            data[i] = shape(t, n, low);
        }
        Normalize(data, .9f);
        var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>Stone dragged over pavement.</summary>
    public static void Scrape(Vector3 at)
    {
        if (!Ensure()) return;
        if (!_scrape) _scrape = Noise("Scrape", .5f, 71, (t, n, low) =>
            (low * 2.2f + n * .10f) * (.45f + .55f * Mathf.Abs(Mathf.Sin(t * 71f + 3f * Mathf.Sin(t * 17f)))) * Mathf.Clamp01(t * 30f) * Mathf.Clamp01((.5f - t) * 7f));
        Play(_scrape, at, .9f, .8f);
    }

    /// <summary>A camera going off (or, higher, a clip snapping shut).</summary>
    public static void Shutter(Vector3 at, float pitch = 1f)
    {
        if (!Ensure()) return;
        if (!_shutter) _shutter = Noise("Shutter", .6f, 72, (t, n, low) =>
            n * Mathf.Exp(-t * 190f) + (t > .055f ? .8f * n * Mathf.Exp(-(t - .055f) * 230f) : 0f) + .16f * Mathf.Sin(2f * Mathf.PI * (2600f + 5200f * t) * t) * Mathf.Exp(-t * 6f) * Mathf.Clamp01(t * 12f));
        Play(_shutter, at, .8f, pitch);
    }

    /// <summary>A whole street's power going.</summary>
    public static void Thunk(Vector3 at)
    {
        if (!Ensure()) return;
        if (!_thunk) _thunk = Noise("Thunk", .7f, 73, (t, n, low) =>
            Mathf.Sin(2f * Mathf.PI * 62f * t) * Mathf.Exp(-t * 11f) + .5f * n * Mathf.Exp(-t * 120f) + .22f * Mathf.Sin(2f * Mathf.PI * (240f - 210f * t) * t) * Mathf.Exp(-t * 5f));
        Play(_thunk, at, .9f, 1f);
    }

    /// <summary>One firecracker. You hear a string of them two streets off.</summary>
    public static void Cracker(Vector3 at, float pitch) => PlayNamed("Cracker", .28f, 101, at, 1f, pitch, (t, n, low) => n * Mathf.Exp(-t * 55f) * 1.3f + low * 2f * Mathf.Exp(-t * 22f) + Tone(150f - 260f * t, t) * .5f * Mathf.Exp(-t * 30f), 7f);

    /// <summary>Hands in somebody else's rubbish.</summary>
    public static void Rustle(Vector3 at)
    {
        if (!Ensure()) return;
        if (!_rustle) _rustle = Noise("Rustle", .55f, 74, (t, n, low) =>
            n * Mathf.Pow(Mathf.PerlinNoise(t * 34f, 3f), 3f) * Mathf.Clamp01(t * 25f) * Mathf.Clamp01((.55f - t) * 8f) + .5f * Mathf.Sin(2f * Mathf.PI * 1450f * t) * Mathf.Exp(-Mathf.Abs(t - .3f) * 60f));
        Play(_rustle, at, .6f, 1f);
    }

    static readonly Dictionary<string, AudioClip> _named = new();
    static void PlayNamed(string name, float seconds, int seed, Vector3 at, float volume, float pitch, System.Func<float, float, float, float> shape, float near = 1.5f)
    {
        if (!Ensure()) return;
        if (!_named.TryGetValue(name, out var clip) || !clip) _named[name] = clip = Noise(name, seconds, seed, shape);
        Play(clip, at, volume, pitch, near);
    }
    /// <summary>In a dead town, where you can't see it, you hear how far off it is and where: loud close up, still there across the street.</summary>
    static float Carries => CityPower.Dark > .5f ? 3.5f : 1.5f;
    static float Buzz(float hz, float t) { float p = Mathf.Repeat(hz * t, 1f); return 1f - 2f * p; }
    static float Tone(float hz, float t) => Mathf.Sin(2f * Mathf.PI * hz * t);
    static float Gate(float t, float from, float to, float edge = .015f) => Mathf.Clamp01((t - from) / edge) * Mathf.Clamp01((to - t) / edge);

    /// <summary>Something tall and soft-footed, with claws.</summary>
    public static void AlienStep(Vector3 at, float strength) => PlayNamed("AlienStep", .32f, 91, at, .3f + .5f * strength, .92f, (t, n, low) =>
        Tone(54f - 60f * t, t) * Mathf.Exp(-t * 17f) * .9f + low * 1.6f * Mathf.Exp(-t * 30f)
        + n * .3f * (Gate(t, .035f, .05f, .004f) + .7f * Gate(t, .075f, .087f, .004f) + .5f * Gate(t, .1f, .11f, .004f)), Carries);
    /// <summary>The noise it makes while it looks at you: clicks that speed up.</summary>
    public static void Chitter(Vector3 at, float pitch = 1f) => PlayNamed("Chitter", .9f, 92, at, .5f, pitch, (t, n, low) =>
        (Tone(1250f + 500f * Mathf.Sin(t * 31f), t) * .5f + n * .5f) * Mathf.Exp(-Mathf.Repeat(t * (16f + 26f * t), 1f) * 9f) * Mathf.Clamp01(t * 20f) * Mathf.Clamp01((.9f - t) * 5f), Carries);
    /// <summary>A skin coming off.</summary>
    public static void Tear(Vector3 at) => PlayNamed("Tear", 1.1f, 93, at, .9f, 1f, (t, n, low) =>
        (n * Mathf.Pow(Mathf.PerlinNoise(t * 46f, 9f), 2.2f) * 1.6f + low * 1.8f * Mathf.Abs(Mathf.Sin(t * 38f))) * Mathf.Clamp01(t * 14f) * Mathf.Clamp01((1.1f - t) * 3f)
        + Tone(70f + 30f * t, t) * .35f * Mathf.Exp(-t * 3f));

    /// <summary>A block losing its power, or getting it back: a breaker the size of a car.</summary>
    public static void PowerDown(Vector3 at, bool back) => PlayNamed(back ? "PowerUp" : "PowerDown", 1.5f, back ? 96 : 95, at, 1f, 1f, (t, n, low) =>
    {
        float hz = back ? 38f + 62f * Mathf.Clamp01(t / .9f) : 100f * Mathf.Exp(-t * 1.9f) + 24f;
        return Tone(46f, t) * Mathf.Exp(-t * 7f) * 1.3f + n * .55f * Mathf.Exp(-t * 85f) + low * 1.5f * Mathf.Exp(-t * 9f)
            + (Buzz(hz, t) * .16f + Tone(hz * 2f, t) * .2f) * Mathf.Exp(-t * (back ? 1.1f : 2.2f)) * Mathf.Clamp01((1.5f - t) * 3f);
    });
    /// <summary>A lamp that shouldn't be on.</summary>
    public static void LampSpark(Vector3 at)
    {
        PlayNamed("LampSpark", .5f, 97, at, .55f, 1f, (t, n, low) =>
            n * (Mathf.Exp(-t * 60f) + .7f * Gate(t, .09f, .13f, .01f) + .4f * Gate(t, .2f, .22f, .006f)) + Buzz(100f, t) * .18f * Mathf.Exp(-t * 6f));
        if (_sparks == null) return;
        _sparks.transform.position = at;
        _sparks.Emit(9);
    }
    /// <summary>It has got its nose to the ground: two short pulls and a long one.</summary>
    public static void Sniff(Vector3 at, float pitch = 1f) => PlayNamed("Sniff", 1.15f, 98, at, .75f, pitch, (t, n, low) =>
        (n * .7f - low * 1.2f) * (Gate(t, 0f, .16f, .05f) * .7f + Gate(t, .24f, .4f, .05f) * .8f + Gate(t, .52f, 1.1f, .16f)) * (.75f + .25f * Mathf.Sin(t * 190f)), Carries);
    /// <summary>All the air you had, at once.</summary>
    public static void Gasp(Vector3 at) => PlayNamed("Gasp", .7f, 99, at, .8f, 1f, (t, n, low) =>
        (n * .5f - low * .6f) * Gate(t, 0f, .5f, .09f) * (1f + .8f * t) + Tone(420f + 260f * t, t) * .12f * Gate(t, .03f, .42f, .08f));
    /// <summary>The one thing you can't hold in.</summary>
    public static void Hiccup(Vector3 at) => PlayNamed("Hiccup", .3f, 100, at, .85f, 1f, (t, n, low) =>
        (Tone(330f + 900f * t, t) * .7f + Tone(690f + 1500f * t, t) * .25f + n * .12f) * Gate(t, 0f, .13f, .012f) + Tone(120f, t) * .5f * Mathf.Exp(-t * 45f));

    /// <summary>A goose, objecting.</summary>
    public static void Honk(Vector3 at) => PlayNamed("Honk", .42f, 81, at, .8f, 1f, (t, n, low) =>
    {
        float hz = t < .16f ? 330f + 900f * t : 470f - 260f * (t - .16f);
        return (Buzz(hz, t) * .5f + Tone(hz * 2.02f, t) * .8f + Tone(hz * 3.1f, t) * .5f + n * .12f) * (Gate(t, 0f, .15f) * .7f + Gate(t, .17f, .40f, .04f));
    });
    /// <summary>A dog, or somebody being one.</summary>
    public static void Bark(Vector3 at) => PlayNamed("Bark", .5f, 82, at, .8f, 1f, (t, n, low) =>
    {
        float u = t < .24f ? t : t - .26f;
        if (u < 0f) return 0f;
        float hz = 210f + 190f * Mathf.Exp(-u * 16f);
        return (Buzz(hz, u) * .7f + Tone(hz * 2f, u) * .5f + n * .5f * Mathf.Exp(-u * 24f)) * Mathf.Clamp01(u * 120f) * Mathf.Exp(-u * 15f);
    });
    /// <summary>Two fingers and a doorman's lungs.</summary>
    public static void Whistle(Vector3 at) => PlayNamed("Whistle", .95f, 83, at, .75f, 1f, (t, n, low) =>
        (Mathf.Sin(2f * Mathf.PI * 2350f * t + 5f * Mathf.Sin(2f * Mathf.PI * 34f * t)) + n * .16f) * (Gate(t, 0f, .24f) + Gate(t, .32f, .92f, .05f)));
    public static void CarHorn(Vector3 at) => PlayNamed("CarHorn", 1.5f, 84, at, 1f, 1f, (t, n, low) =>
        (Buzz(392f, t) + Buzz(494f, t) + .5f * Tone(784f, t)) * (Gate(t, 0f, .18f) + Gate(t, .26f, 1.45f, .05f)));
    public static void AirHorn(Vector3 at) => PlayNamed("AirHorn", 1.35f, 85, at, 1f, 1f, (t, n, low) =>
    {
        float env = Gate(t, 0f, .12f) + Gate(t, .16f, .28f) + Gate(t, .32f, 1.3f, .08f), hz = 466f * (1f - .06f * Mathf.InverseLerp(1f, 1.3f, t));
        float s = Buzz(hz, t) + .8f * Buzz(hz * 1.26f, t) + .6f * Buzz(hz * 1.5f, t) + n * .2f;
        return Mathf.Clamp(s * 1.4f, -1.6f, 1.6f) * env;
    });
    public static void Spray(Vector3 at) => PlayNamed("Spray", 1.25f, 86, at, .8f, 1f, (t, n, low) => (n - low * 1.5f) * Mathf.Clamp01(t * 25f) * Mathf.Clamp01((1.25f - t) * 3f) * (.85f + .15f * Mathf.Sin(t * 90f)));
    public static void Slap(Vector3 at) => PlayNamed("Slap", .22f, 87, at, 1f, 1f, (t, n, low) => n * Mathf.Exp(-t * 60f) + Tone(170f - 260f * t, t) * Mathf.Exp(-t * 26f));

    /// <summary>Better out than in. Deeper the drunker you are.</summary>
    public static void Burp(Vector3 at, float drunk) => PlayNamed("Burp", .95f, 94, at, .9f, 1.12f - .3f * drunk, (t, n, low) =>
    {
        float hz = 118f - 46f * t + 9f * Mathf.Sin(t * 41f), flap = .55f + .45f * Mathf.Sin(2f * Mathf.PI * (24f - 8f * t) * t);
        return (Buzz(hz, t) * .55f + Tone(hz * 2.1f, t) * .35f + Tone(hz * 4.3f, t) * .2f + low * .9f + n * .08f) * flap * Mathf.Clamp01(t * 22f) * Mathf.Clamp01((.95f - t) * 4f);
    });

    static AudioClip _tune;
    /// <summary>The only song the stolen jukebox knows: eight bars of a pub piano, round and round.</summary>
    public static AudioClip Tune()
    {
        if (_tune) return _tune;
        const float Beat = .24f;
        const int Steps = 64;
        // Semitones from middle C. Four chords, two bars each, and a tune that never quite ends. 99 = rest.
        int[] root = { 0, 0, 9, 9, 5, 5, 7, 7 }, third = { 4, 4, 3, 3, 4, 4, 4, 4 };
        int[] tune = { 7, 99, 7, 9, 7, 99, 4, 99, 12, 99, 12, 14, 12, 9, 7, 99, 9, 99, 9, 12, 9, 99, 4, 99, 16, 14, 12, 99, 9, 99, 12, 99,
                       17, 99, 17, 16, 14, 99, 12, 99, 9, 12, 14, 99, 12, 9, 5, 99, 11, 99, 14, 99, 19, 99, 17, 14, 11, 12, 14, 11, 7, 99, 7, 99 };
        var data = new float[(int)(Steps * Beat * SampleRate)];
        void Note(int semi, float from, float length, float loud, float bright)
        {
            float hz = 261.63f * Mathf.Pow(2f, semi / 12f);
            int a = (int)(from * SampleRate), n = (int)(length * SampleRate);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate, env = Mathf.Clamp01(t * 300f) * Mathf.Exp(-t * 5.5f) * Mathf.Clamp01((length - t) * 60f);
                // Two strings slightly apart: a piano nobody has tuned since the war.
                float s = Tone(hz, t) + Tone(hz * 1.006f, t) * .8f + bright * (Tone(hz * 2f, t) * .5f + Tone(hz * 3.01f, t) * .25f);
                data[(a + i) % data.Length] += s * env * loud;
            }
        }
        for (int i = 0; i < Steps; i++)
        {
            int bar = i / 8, r = root[bar];
            float at = i * Beat, swing = i % 2 == 1 ? .05f : 0f;
            if (i % 4 == 0) Note(r - 24 + (i % 8 == 4 ? 7 : 0), at, .5f, .55f, .3f);
            if (i % 4 == 2) { Note(r - 12 + third[bar], at, .22f, .22f, .6f); Note(r - 12 + 7, at, .22f, .22f, .6f); Note(r, at, .22f, .18f, .6f); }
            if (tune[i] != 99) Note(tune[i], at + swing, .55f, .42f, 1f);
        }
        Normalize(data, .85f);
        _tune = AudioClip.Create("Jukebox", data.Length, 1, SampleRate, false);
        _tune.SetData(data, 0);
        return _tune;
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

        var mat = FlatLook.Particles("CombatSparks", SoftDot(), true);
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        ps.Play();
        return ps;
    }

    internal static Texture2D SoftDot()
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
