using UnityEngine;

/// <summary>
/// The things only one kind of bar sells, put together from simple shapes: on the shelf, in a hand, on the ground. Everything
/// that burns or glows by itself keeps going in a blackout (_Battery 2 in PaintedWorld.shader). About 30 cm high, standing on
/// their own feet at the origin.
/// </summary>
public static class GoodModels
{
    public static readonly Color[] Glows = { new(.15f, 1f, .35f), new(1f, .25f, .75f), new(.2f, .6f, 1f), new(1f, .75f, .1f) };
    public static readonly Color FlareRed = new(1f, .12f, .05f);
    static readonly System.Collections.Generic.Dictionary<string, Material> Mats = new();

    static Material Mat(string name, Color color, float smooth = .3f, Color? glow = null)
    {
        if (Mats.TryGetValue(name, out var m) && m) return m;
        m = PaintedLook.Make("Good " + name, color, smooth, glow, .3f, moving: true);
        if (glow.HasValue && m.HasProperty("_Battery")) m.SetFloat("_Battery", 2f);
        return Mats[name] = m;
    }

    static Transform Part(Transform root, PrimitiveType type, Vector3 at, Vector3 size, Material m, Quaternion? turn = null)
    {
        var go = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(root, false);
        go.transform.localPosition = at; go.transform.localRotation = turn ?? Quaternion.identity; go.transform.localScale = size;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    static Transform Root(string name, Transform parent) { var t = new GameObject(name).transform; t.SetParent(parent, false); return t; }

    /// <summary>What stands on the shelf (null = this one has a model of its own).</summary>
    public static Transform Shelf(BarGood good, Transform parent) => good switch
    {
        BarGood.GlowSticks => Of(Loot.GlowSticks, parent), BarGood.Torch => Of(Loot.Torch, parent), BarGood.Firecrackers => Of(Loot.Firecrackers, parent),
        BarGood.Spray => Of(Loot.Spray, parent), BarGood.Mask => Mask(parent, true), BarGood.Prize => Prize(parent), BarGood.Buyer => Money(parent), _ => null,
    };

    /// <summary>One of the finds, whoever made it.</summary>
    public static Transform Find(Loot item, Transform parent) => LootTable.Get(item).Model is string key ? CrewHouse.Model(key, parent) : Of(item, parent);

    public static Transform Of(Loot item, Transform parent)
    {
        var t = Root(item.ToString(), parent);
        switch (item)
        {
            case Loot.GlowSticks:
                for (int i = 0; i < 4; i++) Part(t, PrimitiveType.Capsule, new Vector3((i - 1.5f) * .045f, .13f, 0f), new Vector3(.03f, .12f, .03f), Glow(i), Quaternion.Euler(0f, 0f, (i - 1.5f) * -13f));
                Part(t, PrimitiveType.Cylinder, new Vector3(0f, .05f, 0f), new Vector3(.13f, .05f, .07f), Mat("cup", new Color(.12f, .10f, .16f)));
                break;
            case Loot.Torch:
                Part(t, PrimitiveType.Cylinder, new Vector3(0f, .15f, 0f), new Vector3(.045f, .15f, .045f), Mat("bamboo", new Color(.62f, .45f, .20f)));
                for (int i = 0; i < 3; i++) Part(t, PrimitiveType.Cylinder, new Vector3(0f, .06f + i * .08f, 0f), new Vector3(.054f, .006f, .054f), Mat("knot", new Color(.35f, .23f, .10f)));
                Part(t, PrimitiveType.Cylinder, new Vector3(0f, .315f, 0f), new Vector3(.10f, .03f, .10f), Mat("cane", new Color(.42f, .27f, .10f)));
                Part(t, PrimitiveType.Sphere, new Vector3(0f, .40f, 0f), new Vector3(.085f, .15f, .085f), Mat("fire", new Color(1f, .45f, .08f), .1f, new Color(5f, 1.7f, .25f))).name = "Flame";
                Part(t, PrimitiveType.Sphere, new Vector3(0f, .38f, 0f), new Vector3(.05f, .10f, .095f), Mat("fire core", new Color(1f, .85f, .4f), .1f, new Color(6f, 4f, 1.4f)));
                break;
            case Loot.Firecrackers:
                for (int i = 0; i < 6; i++) Part(t, PrimitiveType.Cylinder, new Vector3((i % 2 - .5f) * .055f, .05f + i / 2 * .085f, 0f), new Vector3(.042f, .036f, .042f), Mat("cracker", new Color(.80f, .06f, .05f)));
                Part(t, PrimitiveType.Cylinder, new Vector3(0f, .15f, 0f), new Vector3(.012f, .15f, .012f), Mat("string", new Color(.85f, .75f, .45f)));
                Part(t, PrimitiveType.Cube, new Vector3(0f, .30f, 0f), new Vector3(.09f, .03f, .05f), Mat("gold", new Color(.95f, .70f, .15f), .6f));
                break;
            case Loot.Spray:
                Part(t, PrimitiveType.Cylinder, new Vector3(0f, .11f, 0f), new Vector3(.09f, .11f, .09f), Mat("can", new Color(.80f, .95f, .15f), .6f));
                Part(t, PrimitiveType.Cylinder, new Vector3(0f, .11f, 0f), new Vector3(.092f, .035f, .092f), Mat("label", new Color(.08f, .08f, .10f)));
                Part(t, PrimitiveType.Cylinder, new Vector3(0f, .235f, 0f), new Vector3(.05f, .02f, .05f), Mat("nozzle", new Color(.85f, .85f, .88f), .7f));
                Part(t, PrimitiveType.Cube, new Vector3(0f, .262f, .012f), new Vector3(.022f, .02f, .035f), Mat("nozzle", Color.white));
                break;
            case Loot.Flare:
                Part(t, PrimitiveType.Cylinder, new Vector3(0f, .12f, 0f), new Vector3(.045f, .12f, .045f), Mat("flare", new Color(.85f, .10f, .06f)));
                Part(t, PrimitiveType.Cylinder, new Vector3(0f, .25f, 0f), new Vector3(.05f, .015f, .05f), Mat("nozzle", new Color(.85f, .85f, .88f), .7f));
                break;
        }
        return t;
    }

    static Material Glow(int i) { var c = Glows[i % Glows.Length]; return Mat("glow " + i % Glows.Length, c * .6f, .5f, c * 3.2f); }

    /// <summary>One lying in the street. Lit by <see cref="GlowTrail"/>.</summary>
    public static Transform Lying(byte colour, Transform parent)
    {
        var t = Root("Glow", parent);
        if (colour >= Glows.Length) Part(t, PrimitiveType.Capsule, new Vector3(0f, .03f, 0f), new Vector3(.06f, .13f, .06f), Mat("flare lit", FlareRed * .6f, .3f, FlareRed * 7f), Quaternion.Euler(0f, 0f, 90f));
        else Part(t, PrimitiveType.Capsule, new Vector3(0f, .025f, 0f), new Vector3(.05f, .13f, .05f), Glow(colour), Quaternion.Euler(0f, 0f, 90f));
        return t;
    }

    /// <summary>A luchador's mask, facing +z, its middle at the origin (on a head) or standing on the shelf.</summary>
    public static Transform Mask(Transform parent, bool shelf)
    {
        var t = Root("Mask", parent);
        var up = shelf ? Vector3.up * .15f : Vector3.zero;
        Part(t, PrimitiveType.Sphere, up, new Vector3(.225f, .285f, .25f), Mat("mask", new Color(.85f, .06f, .10f), .55f));
        foreach (int s in new[] { -1, 1 })
        {
            Part(t, PrimitiveType.Sphere, up + new Vector3(s * .048f, .025f, .103f), new Vector3(.075f, .06f, .03f), Mat("gold", new Color(.95f, .70f, .15f), .6f), Quaternion.Euler(0f, 0f, s * 18f));
            Part(t, PrimitiveType.Sphere, up + new Vector3(s * .047f, .024f, .112f), new Vector3(.042f, .032f, .03f), Mat("hole", new Color(.02f, .02f, .02f)));
        }
        Part(t, PrimitiveType.Sphere, up + new Vector3(0f, -.062f, .10f), new Vector3(.085f, .036f, .03f), Mat("gold", Color.white));
        Part(t, PrimitiveType.Sphere, up + new Vector3(0f, -.062f, .108f), new Vector3(.058f, .02f, .03f), Mat("hole", Color.black));
        Part(t, PrimitiveType.Cube, up + new Vector3(0f, .115f, .062f), new Vector3(.035f, .09f, .03f), Mat("gold", Color.white), Quaternion.Euler(-48f, 0f, 45f));
        return t;
    }

    static Transform Prize(Transform parent)
    {
        var t = Root("Prize machine", parent);
        Part(t, PrimitiveType.Cube, new Vector3(0f, .075f, 0f), new Vector3(.24f, .15f, .18f), Mat("machine", new Color(.10f, .22f, .75f), .5f));
        Part(t, PrimitiveType.Cube, new Vector3(0f, .05f, .092f), new Vector3(.10f, .05f, .01f), Mat("hole", Color.black));
        Part(t, PrimitiveType.Cube, new Vector3(0f, .345f, 0f), new Vector3(.25f, .035f, .19f), Mat("marquee", new Color(1f, .8f, .2f), .3f, new Color(2.6f, 1.7f, .3f)));
        foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 }) Part(t, PrimitiveType.Cube, new Vector3(x * .112f, .24f, z * .082f), new Vector3(.014f, .19f, .014f), Mat("nozzle", Color.white));
        for (int i = 0; i < 7; i++) Part(t, PrimitiveType.Sphere, new Vector3((i % 4 - 1.5f) * .052f, .175f + i / 4 * .045f, (i % 3 - 1) * .045f), Vector3.one * .055f, Mat("ball " + i % 4, Glows[i % 4] * .8f, .7f));
        return t;
    }

    static Transform Money(Transform parent)
    {
        var t = Root("Money", parent);
        for (int i = 0; i < 4; i++)
        {
            Part(t, PrimitiveType.Cube, new Vector3((i % 2 - .5f) * .10f, .025f + i * .042f, 0f), new Vector3(.17f, .038f, .085f), Mat("note", new Color(.30f, .62f, .32f)), Quaternion.Euler(0f, i * 9f - 12f, 0f));
            Part(t, PrimitiveType.Cube, new Vector3((i % 2 - .5f) * .10f, .025f + i * .042f, 0f), new Vector3(.03f, .040f, .088f), Mat("band", new Color(.92f, .88f, .75f)), Quaternion.Euler(0f, i * 9f - 12f, 0f));
        }
        return t;
    }
}
