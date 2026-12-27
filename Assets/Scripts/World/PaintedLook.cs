using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The hand-painted world look (Resources/CityProps/PaintedWorld.shader), shared by every system that makes
/// materials at runtime: brush patches and grime on everything, worn ochre edges on models that carry vertex paint.
/// Presentation only, the same on every machine; nothing is synced and no RNG is touched.
/// </summary>
public static class PaintedLook
{
    static readonly int PatchTex = Shader.PropertyToID("_PatchTex");
    static Shader _shader;
    static Texture2D _patches;
    static readonly Dictionary<string, Material> Slots = new();

    public static bool Available
    {
        get
        {
            if (_shader == null) _shader = Resources.Load<Shader>("CityProps/PaintedWorld");
            if (_patches == null) _patches = Resources.Load<Texture2D>("CityProps/Textures/Tex_Patches");
            return _shader != null && _shader.isSupported && _patches != null;
        }
    }

    /// <summary>A new painted material, or plain URP Lit if the shader is missing. The caller owns it.</summary>
    /// <param name="patch">Strength of the brushwork.</param>
    /// <param name="moving">Paint sticks to the object instead of the world.</param>
    /// <param name="vertexPaint">The mesh carries colour and edge wear in its vertices.</param>
    public static Material Make(string name, Color color, float smoothness, Color? emission = null,
        float patch = .5f, bool moving = false, bool vertexPaint = false, float wear = .8f, float grime = 0f, float metallic = 0f)
    {
        bool painted = Available;
        var m = new Material(painted ? _shader : Shader.Find("Universal Render Pipeline/Lit")) { name = name, enableInstancing = true };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", metallic);
        if (painted)
        {
            m.SetTexture(PatchTex, _patches);
            m.SetFloat("_Patch", patch);
            m.SetFloat("_Wear", wear);
            m.SetFloat("_Grime", grime);
            m.SetFloat("_Local", moving ? 1f : 0f);
            if (vertexPaint) m.EnableKeyword("_VERTEX_PAINT");
        }
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        return m;
    }

    /// <summary>
    /// The shared material behind a slot of the painted models: Painted (matte), PaintedGloss (glass, enamel, metal),
    /// PaintedGlow (lit). One each for the whole city, so hundreds of props merge into a few meshes. Null for other slots.
    /// </summary>
    public static Material Slot(string slot)
    {
        if (string.IsNullOrEmpty(slot) || !slot.StartsWith("Painted")) return null;
        if (Slots.TryGetValue(slot, out var m) && m != null) return m;
        return Slots[slot] = slot switch
        {
            "PaintedGloss" => Make("PaintedGloss", Color.white, .72f, new Color(.09f, .09f, .09f), .35f, moving: true, vertexPaint: true, wear: .45f),
            "PaintedGlow" => Make("PaintedGlow", Color.white, .4f, new Color(1.7f, 1.7f, 1.7f), .2f, moving: true, vertexPaint: true, wear: 0f),
            _ => Make("Painted", Color.white, .16f, null, .55f, moving: true, vertexPaint: true),
        };
    }
}
