using UnityEngine;

/// <summary>
/// A body that comes in its own clothes (Jock, Curls, Varsity): one mesh, one painting, nothing to swap.
/// What can change is colour: hair, top, legwear and skin, through the body's <c>_Regions</c> map
/// (<c>PaintedCloth.shader</c>, <c>_WHOLE</c>). Sits on the model's Animator, put there by NewCastSetup.
/// The colour tables are <see cref="PaintedOutfit"/>'s, so a saved look means the same on either kind of body.
/// </summary>
public sealed class FixedOutfit : MonoBehaviour, IAppearanceTarget
{
    [SerializeField] SkinnedMeshRenderer body;
    [Tooltip("Average colour of the painted skin (linear), from ArtSource/NewCast/regions.py")]
    [SerializeField] Vector3 skinPaint = Vector3.one;
    [Tooltip("Skin tones that suit this painting, as indices into PaintedOutfit.Tones. Repeats make one likelier.")]
    [SerializeField] int[] crowdSkin = { 0 };
    [SerializeField] int[] crowdHair = { 0 };
    [Tooltip("The lips: metres above and in front of the head joint, standing straight")]
    [SerializeField] Vector2 mouth = new(.05f, .19f);

    [Tooltip("The painted eyes: metres above and in front of the head joint, from corner to corner, and how tall")]
    [SerializeField] Vector4 eyes = new(.14f, .16f, .13f, .02f);
    [Tooltip("The bare face across, without the hair")]
    [SerializeField] float face = .25f;

    /// <summary>Where a glass has to go: metres above and in front of the head joint.</summary>
    public Vector2 Mouth => mouth * transform.lossyScale.y;
    /// <summary>The one mesh that is body, hair and clothes.</summary>
    public SkinnedMeshRenderer Body => body;
    /// <summary>Above and in front of the head joint, across and tall, in the pose it was modelled in.</summary>
    public Vector4 Eyes => eyes;
    public float Face => face;

    /// <summary>Everything they have on in one bought colour (null = their own), and whether it shines. Counts from the next Apply.</summary>
    public Color? Dye;
    public bool Gilded;

    MaterialPropertyBlock block;

#if UNITY_EDITOR
    public void Setup(SkinnedMeshRenderer renderer, Vector3 skin, int[] skins, int[] hair, Vector2 lips, Vector4 eyeBox, float bareFace)
    {
        body = renderer; skinPaint = skin; crowdSkin = skins; crowdHair = hair; mouth = lips; eyes = eyeBox; face = bareFace;
    }
#endif

    static string[] Options(AppearanceSlot slot) => slot switch
    {
        AppearanceSlot.Skin => PaintedOutfit.Tones,
        AppearanceSlot.HairColor => PaintedOutfit.HairTones,
        AppearanceSlot.TopColor or AppearanceSlot.BottomColor => PaintedOutfit.Dyes,
        _ => System.Array.Empty<string>()
    };
    public int OptionCount(AppearanceSlot slot) => Options(slot).Length;
    public string OptionName(AppearanceSlot slot, int i) => Options(slot)[i];

    public void Apply(PlayerAppearance a)
    {
        if (!a.valid || !body) return;
        block ??= new MaterialPropertyBlock();
        Vector4 tone = Vector4.one;
        int shade = a.skin % PaintedOutfit.Complexion.Length;
        if (shade != 0)
        {
            for (int i = 0; i < 3; i++) tone[i] = PaintedOutfit.Complexion[shade][i] / Mathf.Max(.01f, skinPaint[i]);
            // A dark face only takes so much light before its painted highlights burn out.
            float gain = .3f * tone.x + .6f * tone.y + .1f * tone.z;
            if (gain > 1.9f) tone *= 1.9f / gain;
            float top = Mathf.Max(tone.x, tone.y, tone.z);
            if (top > 2.6f) for (int i = 0; i < 3; i++) tone[i] = Mathf.Min(tone[i], 2.6f);
        }
        tone.w = 1;
        block.SetVector("_SkinTone", tone);
        block.SetColor("_HairTint", PaintedOutfit.HairColors[a.hairColor % PaintedOutfit.HairColors.Length]);
        block.SetColor("_ShirtTint", Dye ?? PaintedOutfit.DyeColors[a.topColor % PaintedOutfit.DyeColors.Length]);
        block.SetColor("_PantsTint", Dye ?? PaintedOutfit.DyeColors[a.bottomColor % PaintedOutfit.DyeColors.Length]);
        block.SetFloat("_Gilded", Gilded ? 1 : 0);
        body.SetPropertyBlock(block, 0);
    }

    /// <summary>One stranger, the same on every machine: their own clothes in other colours.</summary>
    public void DressCrowd(int seed)
    {
        var rng = new System.Random(seed ^ 0x51c7ed);
        byte Some(int percent, int options) { int v = rng.Next(1, options); return (byte)(rng.Next(100) < percent ? v : 0); }
        var a = new PlayerAppearance { valid = true };
        a.topColor = Some(72, PaintedOutfit.Dyes.Length);
        a.bottomColor = Some(48, PaintedOutfit.Dyes.Length);
        // A head-to-toe single colour reads as a uniform.
        if (a.topColor == a.bottomColor) a.bottomColor = 0;
        a.skin = (byte)crowdSkin[rng.Next(crowdSkin.Length)];
        a.hairColor = (byte)crowdHair[rng.Next(crowdHair.Length)];
        Apply(a);
        transform.localScale *= .95f + .10f * (float)rng.NextDouble();
    }
}
