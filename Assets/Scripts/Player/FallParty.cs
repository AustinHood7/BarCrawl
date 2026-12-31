using UnityEngine;

/// <summary>What comes off a player who falls over in style, and the beer out of the keg pack. Local on every machine, only for show.</summary>
public static class FallParty
{
    static Material _paper, _drop;
    static readonly Color[] Party = { new(1f, .25f, .5f), new(1f, .82f, .2f), new(.25f, .75f, 1f), new(.4f, .95f, .5f), new(.75f, .45f, 1f) };

    public static void Burst(Ware what, Vector3 at)
    {
        if (_paper == null) _paper = FlatLook.Particles("Paper", null, false);
        var ps = Make("Fall party", at + Vector3.up * .2f, _paper, 1.6f, 4.5f);
        var main = ps.main;
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 5.2f);
        main.startRotation3D = true;
        main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var spin = ps.rotationOverLifetime; spin.enabled = true; spin.separateAxes = true;
        spin.x = spin.y = spin.z = new ParticleSystem.MinMaxCurve(-7f, 7f);
        var drag = ps.limitVelocityOverLifetime; drag.enabled = true; drag.dampen = .09f; drag.limit = .8f;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Hemisphere; shape.radius = .25f; shape.rotation = new Vector3(-90f, 0f, 0f);
        ps.GetComponent<ParticleSystemRenderer>().alignment = ParticleSystemRenderSpace.Local;
        main.startSize3D = true;
        int count = 140;
        switch (what)
        {
            case Ware.Feathers:
                main.startSizeX = new ParticleSystem.MinMaxCurve(.03f, .05f); main.startSizeY = new ParticleSystem.MinMaxCurve(.10f, .17f); main.startSizeZ = 1f;
                main.gravityModifier = .10f; count = 90;
                break;
            case Ware.CashShower:
                main.startSizeX = .16f; main.startSizeY = .075f; main.startSizeZ = 1f;
                main.gravityModifier = .22f; count = 80;
                break;
            default:
                main.startSizeX = new ParticleSystem.MinMaxCurve(.04f, .08f); main.startSizeY = new ParticleSystem.MinMaxCurve(.07f, .12f); main.startSizeZ = 1f;
                main.gravityModifier = .30f;
                break;
        }
        ps.Play();
        for (int i = 0; i < count; i++)
        {
            var one = new ParticleSystem.EmitParams { applyShapeToPosition = true };
            float shade = Random.Range(.75f, 1f);
            one.startColor = what switch { Ware.Feathers => new Color(shade, shade, shade * .97f), Ware.CashShower => new Color(.30f * shade, .72f * shade, .34f * shade), _ => Party[i % Party.Length] * new Color(shade, shade, shade, 1f) };
            ps.Emit(one, 1);
        }
        CombatFX.Rustle(at);
    }

    /// <summary>Down and out of the nozzles.</summary>
    public static void Beer(Vector3 at)
    {
        if (_drop == null) _drop = FlatLook.Particles("Beer", CombatFX.SoftDot(), false);
        var ps = Make("Beer", at, _drop, .35f, .8f);
        var main = ps.main;
        main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 9f);
        main.startSize = new ParticleSystem.MinMaxCurve(.08f, .24f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .85f, .45f, .9f), new Color(1f, .97f, .85f, .85f));
        main.gravityModifier = .8f;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 16f; shape.radius = .12f; shape.rotation = new Vector3(90f, 0f, 0f);
        ps.Play();
        ps.Emit(80);
    }

    static ParticleSystem Make(string name, Vector3 at, Material look, float least, float most)
    {
        var go = new GameObject(name);
        go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false; main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 200;
        main.startLifetime = new ParticleSystem.MinMaxCurve(least, most);
        var emission = ps.emission; emission.rateOverTime = 0f;
        var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(.85f, 1f), new Keyframe(1f, 0f)));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = look; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        Object.Destroy(go, most + .5f);
        return ps;
    }
}
