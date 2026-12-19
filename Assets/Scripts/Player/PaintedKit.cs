using UnityEngine;

// Baked bone-local meshes and one UV dye map per painted base, shared by every instance.
public sealed class PaintedKit : ScriptableObject
{
    public Material body, trim;
    public Mesh[] hats, frames, collars;
    public Color originalHair;
}
