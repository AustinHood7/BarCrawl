using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// A tune for every kind of bar, made up of nothing: short loops written out as notes and played by simple synthesis, the
/// way the rest of the game's sound is made. Each kind has its own instrument and beat, so you know the place before you see
/// it. Composed on a worker thread the first time a kind is needed and kept. Slot 8 is the first bar's.
/// </summary>
public static class BarMusic
{
    public const int Rate = 22050, First = 8;
    static readonly AudioClip[] Clips = new AudioClip[9];
    static readonly Task<float[]>[] Work = new Task<float[]>[9];

    /// <summary>The loop for this kind, or null while it's still being written.</summary>
    public static AudioClip Get(int kind)
    {
        if (Clips[kind]) return Clips[kind];
        Work[kind] ??= Task.Run(() => Compose(kind));
        if (!Work[kind].IsCompleted) return null;
        if (Work[kind].IsFaulted) { Debug.LogException(Work[kind].Exception); Work[kind] = Task.FromResult(new float[Rate]); }
        var data = Work[kind].Result;
        var clip = AudioClip.Create("Bar " + (kind == First ? "first" : ((BarKind)kind).ToString()), data.Length, 1, Rate, false);
        clip.SetData(data, 0);
        Work[kind] = null;
        return Clips[kind] = clip;
    }

    // ── the instruments ──

    sealed class Tape
    {
        public readonly float[] Data;
        readonly System.Random _noise = new(5);
        readonly float _beat;
        public Tape(float beat, int beats) { _beat = beat; Data = new float[(int)(beats * beat * Rate)]; }

        /// <summary>One note. Starts at <paramref name="at"/> beats, <paramref name="hold"/> beats long, semitones from middle C.</summary>
        public void Note(float at, float hold, int semi, float loud, Func<float, float, float> voice, float decay = 3f, float attack = .006f)
        {
            float hz = 261.63f * Mathf.Pow(2f, semi / 12f), length = hold * _beat;
            int a = (int)(at * _beat * Rate), n = (int)(length * Rate);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, env = Mathf.Min(1f, t / attack) * Mathf.Exp(-t * decay) * Mathf.Clamp01((length - t) * 40f);
                Data[(a + i) % Data.Length] += voice(hz, t) * env * loud;
            }
        }
        public void Kick(float at, float loud) => Hit(at, .22f, loud, (t, n) => Mathf.Sin(6.2832f * (46f * t + 2.6f * (1f - Mathf.Exp(-t * 38f)))) * Mathf.Exp(-t * 13f));
        public void Snare(float at, float loud) => Hit(at, .16f, loud, (t, n) => (n * .7f + Mathf.Sin(6.2832f * 185f * t) * .5f) * Mathf.Exp(-t * 24f));
        public void Hat(float at, float loud, float fall = 60f) => Hit(at, .09f, loud, (t, n) => n * Mathf.Exp(-t * fall));
        void Hit(float at, float length, float loud, Func<float, float, float> voice)
        {
            int a = (int)(at * _beat * Rate), c = (int)(length * Rate);
            float last = 0f;
            for (int i = 0; i < c; i++)
            {
                float white = (float)_noise.NextDouble() * 2f - 1f, high = white - last;
                last = white;
                Data[(a + i) % Data.Length] += voice(i / (float)Rate, high * .7f) * loud;
            }
        }
        public float[] Done(float level = .8f)
        {
            float top = .001f;
            foreach (float s in Data) top = Mathf.Max(top, Mathf.Abs(s));
            for (int i = 0; i < Data.Length; i++) Data[i] = (float)Math.Tanh(Data[i] / top * 1.5f) / .905f * level;
            return Data;
        }
    }

    static float Sin(float hz, float t) => Mathf.Sin(6.2832f * Mathf.Repeat(hz * t, 1f));
    static float Saw(float hz, float t) => 1f - 2f * Mathf.Repeat(hz * t, 1f);
    static float Square(float hz, float t) => Mathf.Repeat(hz * t, 1f) < .5f ? 1f : -1f;
    static float Piano(float hz, float t) => Sin(hz, t) + .45f * Sin(hz * 2f, t) + .2f * Sin(hz * 3.01f, t) + .5f * Sin(hz * 1.004f, t);
    static float SteelDrum(float hz, float t) => Sin(hz, t) + .7f * Sin(hz * 2.01f, t) * Mathf.Exp(-t * 6f) + .4f * Sin(hz * 3.03f, t) * Mathf.Exp(-t * 14f);
    static float Fiddle(float hz, float t) { float v = hz * (1f + .004f * Mathf.Sin(t * 36f)); return .5f * Saw(v, t) + .4f * Sin(v, t) + .15f * Saw(v * 2f, t); }
    static float Trumpet(float hz, float t) => Sin(hz, t) + .8f * Sin(hz * 2f, t) + .6f * Sin(hz * 3f, t) + .35f * Sin(hz * 4f, t) + .2f * Sin(hz * 5f, t);
    static float Guitar(float hz, float t) => (float)Math.Tanh(3.5f * (Saw(hz, t) + Saw(hz * 1.498f, t) + .6f * Saw(hz * 2.003f, t)));
    static float Bass(float hz, float t) => Sin(hz, t) + .5f * Sin(hz * 2f, t) + .2f * Sin(hz * 3f, t);
    static float Theremin(float hz, float t) => Sin(hz * (1f + .012f * Mathf.Sin(t * 31f) / Mathf.Max(.3f, 1f)), t) + .15f * Sin(hz * 2f, t);

    const int __ = 99;   // a rest

    static void Line(Tape t, int[] notes, float step, float hold, float loud, Func<float, float, float> voice, float decay = 3f, int up = 0, float attack = .006f)
    {
        for (int i = 0; i < notes.Length; i++) if (notes[i] != __) t.Note(i * step, hold, notes[i] + up, loud, voice, decay, attack);
    }

    static float[] Compose(int kind)
    {
        switch (kind)
        {
            case (int)BarKind.Tiki:   // steel drums and a shaker, sun out
            {
                var t = new Tape(.27f, 32);
                Line(t, new[] { 7, __, 12, 7, __, 4, 7, __, 9, __, 12, 9, __, 5, 9, __, 11, __, 14, 11, __, 7, 11, __, 12, 11, 9, 7, 4, __, 0, __,
                                7, __, 12, 7, __, 16, 12, __, 9, __, 17, 16, __, 12, 9, __, 11, __, 14, 17, __, 14, 11, __, 12, __, 7, __, 12, __, __, __ }, .5f, 1.4f, .5f, SteelDrum, 5f, 0);
                int[] low = { 0, 5, 7, 0, 0, 5, 7, 0 };
                for (int b = 0; b < 8; b++) { t.Note(b * 4, .9f, low[b] - 24, .7f, Bass, 3f); t.Note(b * 4 + 1.5f, .5f, low[b] - 24, .5f, Bass, 3f); t.Note(b * 4 + 3f, .9f, low[b] - 17, .5f, Bass, 3f); }
                for (int i = 0; i < 64; i++) t.Hat(i * .5f, i % 2 == 0 ? .10f : .22f, 45f);
                return t.Done();
            }
            case (int)BarKind.Pub:   // a jig on a fiddle, somebody stamping
            {
                var t = new Tape(.155f, 96);
                int[] jig = { 7, 9, 11, 14, 11, 9, 7, 9, 7, 4, 2, 4, 7, 9, 11, 14, 16, 14, 11, 9, 7, 9, __, __, 16, 14, 16, 19, 16, 14, 11, 14, 11, 9, 7, 9, 11, 9, 7, 4, 2, 4, 7, 7, 7, 7, __, __ };
                Line(t, jig, 1f, 1f, .42f, Fiddle, 1.5f, 0, .02f); for (int i = 0; i < 48; i++) if (jig[i] != __) t.Note(48 + i, 1f, jig[i] + (i > 23 ? 0 : 12), .36f, Fiddle, 1.5f, .02f);
                int[] low = { 0, 0, 7, 0, 4, 9, 2, 7 };
                for (int b = 0; b < 16; b++) { t.Note(b * 6, 2.6f, 7 - 24 + low[b % 8] % 8, .55f, Bass, 2f); t.Note(b * 6 + 3, 2.6f, 14 - 24, .4f, Bass, 2f); t.Kick(b * 6, .55f); t.Snare(b * 6 + 3, .28f); }
                return t.Done(.75f);
            }
            case (int)BarKind.Lounge:   // slow piano, walking bass, brushes
            {
                var t = new Tape(.62f, 16);
                int[][] chord = { new[] { 3, 7, 10, 14 }, new[] { 0, 5, 8, 14 }, new[] { 2, 5, 11, 15 }, new[] { 3, 7, 10, 12 } };
                int[] walk = { 0, 3, 7, 10, 5, 8, 12, 8, 7, 11, 14, 11, 0, 7, 3, -1 };
                for (int b = 0; b < 4; b++) foreach (int n in chord[b]) { t.Note(b * 4 + .02f * n, 2.8f, n - 12, .20f, Piano, 1.1f); t.Note(b * 4 + 2.66f, 1.1f, n - 12, .12f, Piano, 1.6f); }
                for (int i = 0; i < 16; i++) { t.Note(i, .95f, walk[i] - 24, .7f, Bass, 2.4f, .015f); t.Hat(i, .06f, 18f); t.Hat(i + (i % 2 == 1 ? .66f : .5f), .05f, 30f); }
                foreach (var (at, n) in new[] { (.66f, 19), (1f, 22), (1.66f, 19), (3.5f, 15), (4.66f, 20), (5f, 17), (6.33f, 14), (8f, 23), (8.66f, 26), (9.33f, 23), (10.5f, 19), (12f, 22), (13.33f, 19), (14f, 15), (14.66f, 12) }) t.Note(at, 1.6f, n, .3f, Piano, 2.2f);
                return t.Done(.7f);
            }
            case (int)BarKind.Club:   // four on the floor
            {
                var t = new Tape(.476f, 16);
                int[] bass = { 0, 0, 3, 0, 0, 0, 5, 3 };
                for (int i = 0; i < 16; i++)
                {
                    t.Kick(i, 1f); t.Hat(i + .5f, .30f, 35f); t.Hat(i + .25f, .08f); t.Hat(i + .75f, .10f);
                    if (i % 2 == 1) t.Snare(i, .34f);
                    int root = bass[i / 2 % 8] - 24;
                    t.Note(i + .5f, .4f, root, .75f, (hz, s) => Saw(hz, s) * .5f + Sin(hz, s), 4f); t.Note(i + .75f, .22f, root + 12, .4f, Saw, 8f);
                }
                Line(t, new[] { 12, __, __, 15, __, __, 12, __, 10, __, __, 12, __, __, 7, __ }, .5f, .45f, .22f, (hz, s) => Saw(hz, s) + Saw(hz * 1.008f, s), 5f);
                Line(t, new[] { __, __, __, __, __, __, __, __, __, __, __, __, __, __, __, __, 12, __, __, 15, __, __, 19, __, 17, __, __, 15, __, 12, 10, __ }, .5f, .45f, .22f, (hz, s) => Saw(hz, s) + Saw(hz * 1.008f, s), 5f);
                return t.Done(.85f);
            }
            case (int)BarKind.Biker:   // three chords and a bad attitude
            {
                var t = new Tape(.4f, 32);
                int[] root = { -20, -20, -17, -15, -20, -20, -13, -15 };
                for (int b = 0; b < 8; b++)
                {
                    foreach (var (at, hold) in new[] { (0f, .8f), (1f, .4f), (1.5f, .9f), (2.5f, .4f), (3f, .9f) }) t.Note(b * 4 + at, hold, root[b], .34f, Guitar, 1.2f, .004f);
                    for (int i = 0; i < 8; i++) { t.Note(b * 4 + i * .5f, .45f, root[b] - 12, .4f, Bass, 3f); t.Hat(b * 4 + i * .5f, .12f, 40f); }
                    t.Kick(b * 4, .9f); t.Kick(b * 4 + 2.5f, .7f); t.Snare(b * 4 + 1, .6f); t.Snare(b * 4 + 3, .6f);
                }
                foreach (var (at, n) in new[] { (12f, 4), (12.5f, 7), (13f, 10), (13.5f, 9), (14f, 7), (15f, 4), (28f, 16), (28.5f, 14), (29f, 10), (29.5f, 7), (30f, 9), (31f, 4) }) t.Note(at, .9f, n, .22f, Guitar, 1.5f);
                return t.Done(.8f);
            }
            case (int)BarKind.Arcade:   // a game nobody has finished
            {
                var t = new Tape(.2f, 64);
                int[] root = { 0, -4, 3, -2, 0, -4, 5, 7 };
                for (int b = 0; b < 8; b++)
                    for (int i = 0; i < 16; i++)
                    {
                        int[] arp = { 0, 7, 12, 16, 12, 7, 0, 7 };
                        t.Note(b * 8 + i * .5f, .42f, root[b] + arp[i % 8] - (i % 8 == 3 && b % 2 == 0 ? 1 : 0), .16f, Square, 5f, .002f);
                        if (i % 4 == 0) { t.Note(b * 8 + i * .5f, .9f, root[b] - 24, .4f, Square, 2f, .002f); t.Hat(b * 8 + i * .5f + 1f, .25f); }
                    }
                Line(t, new[] { 24, __, 19, __, 22, 24, __, 27, 20, __, 15, __, 20, 22, __, 24, 27, __, 22, __, 27, 29, __, 31, 26, __, 22, __, 26, 24, 22, 19,
                                24, __, 19, __, 22, 24, __, 27, 32, 31, 27, __, 24, __, 20, __, 29, __, 24, __, 29, 31, 32, __, 31, 29, 26, 23, 31, __, __, __ }, 1f, .8f, .2f, Square, 3f, 0, .002f);
                return t.Done(.62f);
            }
            case (int)BarKind.Cantina:   // two trumpets and a waltz
            {
                var t = new Tape(.33f, 48);
                int[] root = { 0, 0, 7, 7, 7, 7, 0, 0, 0, 0, 5, 5, 0, 7, 0, 0 };
                for (int b = 0; b < 16; b++)
                {
                    t.Note(b * 3, 1f, root[b] - 24 + (b % 2 == 1 ? 7 : 0), .7f, Bass, 2.5f);
                    int third = root[b] == 7 ? -1 : root[b] == 5 ? 9 : 4, fifth = root[b] == 7 ? 5 : root[b] == 5 ? 12 : 7;
                    for (int k = 1; k < 3; k++) { t.Note(b * 3 + k, .5f, third, .16f, Piano, 7f); t.Note(b * 3 + k, .5f, fifth, .16f, Piano, 7f); t.Hat(b * 3 + k, .12f, 40f); }
                }
                int[] tune = { 7, 12, 16, 19, __, 16, 17, 14, 11, 7, __, __, 7, 11, 14, 17, __, 14, 16, 12, 7, 12, __, __, 12, 16, 19, 24, __, 19, 21, 17, 21, 24, __, 21, 19, 16, 12, 14, 11, 7, 12, __, 12, 12, __, __ };
                Line(t, tune, 1f, .9f, .26f, Trumpet, 1.6f, 0, .02f);
                for (int i = 0; i < tune.Length; i++) if (tune[i] != __) t.Note(i, .9f, tune[i] - (tune[i] % 12 is 0 or 7 or 5 ? 5 : 3), .16f, Trumpet, 1.6f, .02f);
                return t.Done(.75f);
            }
            case (int)BarKind.Lab:   // something is humming down there
            {
                var t = new Tape(.5f, 24);
                for (int b = 0; b < 3; b++) { t.Note(b * 8, 8f, new[] { -28, -27, -30 }[b], .5f, (hz, s) => Saw(hz, s) * .4f + Saw(hz * 1.007f, s) * .4f + Sin(hz, s), .05f, .6f); t.Note(b * 8, 8f, new[] { -16, -9, -18 }[b], .2f, (hz, s) => Sin(hz * (1f + .003f * Mathf.Sin(s * 5f)), s), .05f, .9f); }
                foreach (var (at, hold, n) in new[] { (1f, 2.6f, 8), (4f, 1.6f, 7), (6f, 2f, 1), (9f, 2.8f, 9), (12f, 3f, 13), (16f, 2f, 8), (18.5f, 1.4f, 5), (20f, 3.6f, 2) }) t.Note(at, hold, n, .3f, Theremin, .3f, .25f);
                var r = new System.Random(3);
                for (int i = 0; i < 26; i++) t.Note((float)r.NextDouble() * 24f, .16f, 20 + r.Next(16), .12f, Sin, 14f, .002f);   // bubbles
                return t.Done(.7f);
            }
            default:   // the first bar: warm, slow, everybody knows it
            {
                var t = new Tape(.5f, 32);
                int[] root = { 0, 5, 7, 0, -3, 5, 7, 0 };
                int[] third = { 4, 4, 4, 4, 3, 4, 4, 4 };
                for (int b = 0; b < 8; b++)
                {
                    t.Note(b * 4, 1.8f, root[b] - 24, .6f, Bass, 1.6f); t.Note(b * 4 + 2, 1.8f, root[b] - 17, .45f, Bass, 1.6f);
                    for (int k = 0; k < 4; k++) t.Note(b * 4 + k + .5f, .6f, root[b] - 12 + (k % 2 == 0 ? third[b] : 7), .16f, Piano, 3f);
                    t.Hat(b * 4 + 1, .06f, 30f); t.Hat(b * 4 + 3, .06f, 30f);
                }
                Line(t, new[] { 4, __, 7, __, 12, __, 7, __, 9, __, 12, __, 9, __, __, __, 11, __, 14, __, 11, __, 7, __, 12, __, __, 7, 4, __, __, __,
                                9, __, 12, __, 16, __, 12, __, 14, __, 12, 9, 5, __, __, __, 7, __, 11, __, 14, __, 11, 9, 12, __, __, __, __, __, __, __ }, .5f, 1.1f, .3f, Piano, 2.2f);
                return t.Done(.6f);
            }
        }
    }
}
