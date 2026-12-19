using UnityEngine;

// Baked bone-local meshes and one UV dye map per painted base, shared by every instance.
public sealed class PaintedKit : ScriptableObject
{
    public Material body, trim;
    public Mesh[] hair, hats, frames, collars;
    public Color originalHair;
    public int[] tuckedIndices;
    public Vector3[] tuckedPositions;
    [System.NonSerialized] Mesh tucked;
    public Mesh TuckCap(Mesh original)
    {
        if (tuckedIndices == null || tuckedIndices.Length == 0) return original;
        if (tucked) return tucked;
        tucked = Instantiate(original);
        tucked.name = original.name + " (cap tucked)";
        var v = original.vertices;
        for (int i = 0; i < tuckedIndices.Length; i++) v[tuckedIndices[i]] = tuckedPositions[i];
        tucked.vertices = v;
        return tucked;
    }

    void OnDisable()
    {
        if (!tucked) return;
        if (Application.isPlaying) Destroy(tucked);
        else DestroyImmediate(tucked);
    }
}
