using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

/// <summary>
/// What the world looks like when you're properly gone: two of everything, a smeared edge, heavy eyelids.
/// Drawn on the local camera only, before bloom, so the HUD stays sharp. Fed by <see cref="DrunkPostFX"/>.
/// </summary>
sealed class DrunkVision : ScriptableRenderPass
{
    static readonly int SplitId = Shader.PropertyToID("_Split"), ShapeId = Shader.PropertyToID("_Shape"), HighId = Shader.PropertyToID("_High");
    readonly Material _material;

    public DrunkVision(Shader shader)
    {
        _material = CoreUtils.CreateEngineMaterial(shader);
        renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        requiresIntermediateTexture = true;
    }

    /// <param name="split">Screen offset (0..1) between the two images.</param>
    /// <param name="ghost">0..1 how solid the second image is.</param>
    /// <param name="smear">0..1 blur toward the edges.</param>
    /// <param name="lids">0 open, 1 shut.</param>
    public void Set(Vector2 split, float ghost, float smear, float lids, float colour)
    {
        _material.SetVector(SplitId, new Vector4(split.x, split.y, ghost, 0f));
        _material.SetVector(ShapeId, new Vector4(smear, lids, colour, 0f));
    }

    /// <summary>Jellybeans (colours turn, the picture swims) and Spark Dust (hard edges, washed out, dark at the sides).</summary>
    public void High(float trip, float dust, float swim, float time) => _material.SetVector(HighId, new Vector4(trip, dust, swim, time));

    public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
    {
        var resources = frame.Get<UniversalResourceData>();
        if (resources.isActiveTargetBackBuffer) return;
        var from = resources.activeColorTexture;
        var desc = graph.GetTextureDesc(from);
        desc.name = "Drunk vision";
        desc.clearBuffer = false;
        desc.msaaSamples = MSAASamples.None;
        var to = graph.CreateTexture(desc);
        graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(from, to, _material, 0), "Drunk vision");
        resources.cameraColor = to;
    }

    public void Dispose() => CoreUtils.Destroy(_material);
}
