using UnityEngine;

/// <summary>What comes out of the fire extinguisher: a white cloud that hangs in the street for a while. Local on every machine, purely what it looks like.</summary>
public static class FoamCloud
{
    static Material _mat;

    public static void Burst(Vector3 from, Vector3 aim, float seconds)
    {
        if (_mat == null) Build();
        var go = new GameObject("Foam cloud");
        go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(aim));
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = .8f; main.loop = false; main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 220;
        main.startLifetime = new ParticleSystem.MinMaxCurve(seconds * .6f, seconds);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 15f);
        main.startSize = new ParticleSystem.MinMaxCurve(1.7f, 3.4f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.74f, .78f, .84f, .55f), new Color(.55f, .60f, .68f, .45f));
        main.gravityModifier = .01f;
        var em = ps.emission; em.rateOverTime = 190f;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 34f; shape.radius = .08f;
        var drag = ps.limitVelocityOverLifetime; drag.enabled = true; drag.dampen = .10f; drag.limit = .3f;
        var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .15f), new Keyframe(.12f, .8f), new Keyframe(1f, 1.35f)));
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .06f), new GradientAlphaKey(.8f, .6f), new GradientAlphaKey(0f, 1f) });
        var col = ps.colorOverLifetime; col.enabled = true; col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = _mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; r.maxParticleSize = 3f;
        ps.Play();
        Object.Destroy(go, seconds + 1.2f);
    }

    static void Build()
    {
        // A lumpy puff.
        const int N = 64;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "Puff", wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + .5f) / N * 2f - 1f, v = (y + .5f) / N * 2f - 1f, d = Mathf.Sqrt(u * u + v * v);
                float lump = Mathf.PerlinNoise(x * .09f + 3f, y * .09f + 7f), a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - d) * 1.7f)) * Mathf.Lerp(.55f, 1f, lump);
                float shade = Mathf.Lerp(.82f, 1f, Mathf.Clamp01(lump + v * .3f));
                px[y * N + x] = new Color(shade, shade, shade, a);
            }
        tex.SetPixels(px); tex.Apply(true, true);
        _mat = FlatLook.Particles("Foam", tex, false);
    }
}
