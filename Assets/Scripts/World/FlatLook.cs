using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Unlit materials that also exist in a built game (<c>Resources/CityProps/Flat.shader</c>). Use this instead of finding URP's Unlit by name.</summary>
public static class FlatLook
{
    static Shader _shader;
    public static Shader Shader => _shader != null ? _shader : _shader = Resources.Load<Shader>("CityProps/Flat");

    public static Material Make(string name, Color color, Texture texture = null)
    {
        var m = new Material(Shader) { name = name };
        m.SetColor("_BaseColor", color);
        if (texture != null) m.SetTexture("_BaseMap", texture);
        return m;
    }

    /// <summary>For particle systems: their colours count. <paramref name="add"/> = light on light (sparks), else see-through (foam).</summary>
    public static Material Particles(string name, Texture texture, bool add)
    {
        var m = Make(name, Color.white, texture);
        m.SetFloat("_VertexColor", 1f);
        m.SetFloat("_SrcBlend", (float)(add ? BlendMode.One : BlendMode.SrcAlpha));
        m.SetFloat("_DstBlend", (float)(add ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        m.SetFloat("_ZWrite", 0f);
        m.SetShaderPassEnabled("DepthOnly", false);
        m.renderQueue = (int)RenderQueue.Transparent;
        return m;
    }
}
