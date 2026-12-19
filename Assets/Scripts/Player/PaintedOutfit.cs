using UnityEngine;

public sealed class PaintedOutfit : MonoBehaviour, IAppearanceTarget
{
    PaintedKit kit;
    SkinnedMeshRenderer skin;
    Mesh original;
    MeshFilter hair, hat, glasses, collar;
    MaterialPropertyBlock block;
    static readonly string[] Hair = { "Original", "Quiff", "Top knot" };
    static readonly string[] Hats = { "Original", "Dock beanie", "Bucket hat" };
    static readonly string[] Frames = { "None", "Wire rounds", "Shades" };
    static readonly string[] Shirts = { "Original", "Bar league", "Flannel" };
    static readonly string[] Collars = { "Original", "Bandana", "Gold chain" };
    static readonly string[] HairTones = { "Original", "Espresso", "Honey", "Copper", "Silver", "Plum" };
    static readonly string[] Dyes = { "Original", "Oxblood", "Teal", "Mustard", "Slate", "Moss", "Plum", "Black" };
    static readonly string[] Eyes = { "Original", "Blue", "Green", "Amber", "Grey" };
    static Color Hex(int v) => new Color32((byte)(v>>16),(byte)(v>>8),(byte)v,255);
    static readonly Color[] HairColors = { Color.clear, Hex(0x4c302b), Hex(0xe7ae64), Hex(0xb84c2a), Hex(0xa8a9ac), Hex(0x824361) };
    static readonly Color[] DyeColors = { Color.clear, Hex(0xb13e46), Hex(0x278581), Hex(0xdf952c), Hex(0x4c6590), Hex(0x748450), Hex(0x945179), Hex(0x383341) };
    static readonly Color[] EyeColors = { Color.clear, Hex(0x57b5d7), Hex(0x6ab187), Hex(0xe79638), Hex(0xbabed1) };

    public static PaintedOutfit Attach(Animator anim)
    {
        if (!anim || !anim.isHuman) return null;
        if (anim.TryGetComponent(out PaintedOutfit equipped)) return equipped;
        var renderer = anim.GetComponentInChildren<SkinnedMeshRenderer>();
        if (!renderer || !renderer.sharedMaterial) return null;
        string id = renderer.sharedMaterial.name;
        if (id != "Frat21" && id != "Denim" && id != "Bomber") return null;
        var data = Resources.Load<PaintedKit>("PaintedKit/" + id);
        if (!data || !data.body || !data.trim) return null;
        var outfit = anim.gameObject.AddComponent<PaintedOutfit>();
        outfit.kit = data;
        outfit.skin = renderer;
        outfit.original = renderer.sharedMesh;
        renderer.sharedMaterial = data.body;
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        // Create sockets before first-person and pedestrian culling collect renderers.
        MeshFilter Socket(Transform bone, string label)
        {
            var go = new GameObject(label) { layer = renderer.gameObject.layer };
            go.transform.SetParent(bone,false);
            go.AddComponent<MeshRenderer>().sharedMaterial = data.trim;
            return go.AddComponent<MeshFilter>();
        }
        outfit.hair = Socket(head,"Hair");
        outfit.hat = Socket(head,"Hat");
        outfit.glasses = Socket(head,"Glasses");
        outfit.collar = Socket(anim.GetBoneTransform(HumanBodyBones.Chest),"Collar");
        return outfit;
    }

    public static void DressCrowd(Animator anim, int seed)
    {
        var outfit = Attach(anim);
        if (!outfit) return;
        var rng = new System.Random(seed ^ 0x3d2716);
        var a = PlayerAppearance.Random(seed ^ 0x5a796);
        // Keep enough bare faces and original silhouettes in a group.
        a.hat = (byte)(rng.Next(4) == 0 ? rng.Next(1,3) : 0);
        a.hair = (byte)(rng.Next(3) == 0 ? rng.Next(1,3) : 0);
        a.glasses = (byte)(rng.Next(3) == 0 ? rng.Next(1,3) : 0);
        a.accessory = (byte)(rng.Next(3) == 0 ? rng.Next(1,3) : 0);
        a.top = (byte)(rng.Next(3) == 0 ? rng.Next(1,3) : 0);
        outfit.Apply(a);
    }

    static string[] Options(AppearanceSlot slot) => slot switch
    {
        AppearanceSlot.Hair => Hair, AppearanceSlot.HairColor => HairTones,
        AppearanceSlot.Hat => Hats, AppearanceSlot.Glasses => Frames,
        AppearanceSlot.Accessory => Collars, AppearanceSlot.Top => Shirts, AppearanceSlot.Eyes => Eyes,
        AppearanceSlot.TopColor or AppearanceSlot.BottomColor => Dyes,
        _ => System.Array.Empty<string>()
    };
    public int OptionCount(AppearanceSlot slot) => Options(slot).Length;
    public string OptionName(AppearanceSlot slot, int i) => Options(slot)[i];

    public void Apply(PlayerAppearance a)
    {
        if (!a.valid) return;
        void Wear(MeshFilter socket, Mesh[] options, byte index)
        {
            socket.sharedMesh = options[index % options.Length];
            socket.gameObject.SetActive(socket.sharedMesh != null);
        }
        Wear(hat,kit.hats,a.hat);
        Wear(hair,kit.hair,hat.sharedMesh ? (byte)0 : a.hair);
        skin.sharedMesh = hat.sharedMesh || hair.sharedMesh ? kit.TuckCap(original) : original;
        Wear(glasses,kit.frames,a.glasses);
        Wear(collar,kit.collars,a.accessory);
        Color tint = HairColors[a.hairColor % HairColors.Length];
        block ??= new MaterialPropertyBlock();
        block.SetFloat("_ShirtStyle",a.top % Shirts.Length);
        block.SetColor("_HairTint",tint);
        block.SetColor("_ShirtTint",DyeColors[a.topColor % DyeColors.Length]);
        block.SetColor("_PantsTint",DyeColors[a.bottomColor % DyeColors.Length]);
        block.SetColor("_EyeTint",EyeColors[a.eyes % EyeColors.Length]);
        skin.SetPropertyBlock(block,0);
        block.SetColor("_HairTint",tint.a == 0 ? kit.originalHair : tint);
        hair.GetComponent<MeshRenderer>().SetPropertyBlock(block);
    }
}
