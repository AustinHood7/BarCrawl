using System.Collections.Generic;
using UnityEngine;

public sealed class PaintedOutfit : MonoBehaviour, IAppearanceTarget
{
    PaintedKit kit;
    SkinnedMeshRenderer skin;
    SkinnedMeshRenderer crown, shirt, legs, feet;
    Dictionary<string, Mesh> parts;
    static readonly string[] Models = { "Frat21", "Denim", "Bomber", "Regular" };
    static readonly Dictionary<string, Mesh>[] Libraries = new Dictionary<string, Mesh>[Models.Length];
    readonly PaintedKit[] textiles = new PaintedKit[Models.Length];
    int model;
    static readonly Vector3[] SkinPaint = { new(.8f,.32f,.19f), new(.77f,.225f,.104f), new(.29f,.108f,.055f), new(.76f,.276f,.15f) };
    Vector4 Balance(int donor)
    {
        var a=SkinPaint[model];
        var b=SkinPaint[donor];
        return new Vector4(a.x/b.x,a.y/b.y,a.z/b.z,0);
    }
    static readonly string[] Jackets = { "Rugby", "Denim", "Varsity", "Mechanic" };
    static readonly string[] Shoes = { "High tops", "Canvas", "Trainers", "Work boots" };
    static readonly string[] Pants = { "Shorts", "Cuffed jeans", "Baggy jeans", "Patched jeans" };
    static readonly string[] Beards = { "Original", "Moustache", "Goatee", "Short beard" };
    static readonly string[] Stubble = { "None", "Shadow", "Rough" };
    static readonly string[] Marks = { "None", "Freckles", "Cheek scar", "Black eye", "Blemishes" };
    static readonly string[] Builds = { "Original", "Stocky", "Wiry", "Bouncer" };
    static readonly string[] Faces = { "Original", "Square jaw", "Hollow cheeks", "Crooked nose" };
    static readonly string[] Crowns = { "Original", "Quiff", "Knot", "Crop", "Hawk", "Curls" };
    MeshFilter hat, glasses, collar;
    MaterialPropertyBlock block;
    static readonly string[] Hair = { "Original", "Quiff", "Top knot", "Buzz cut", "Mohawk", "Wild curls" };
    // Keep the three original bases' saved relative offsets when appending the new source.
    int Donor(int offset)
    {
        offset %= Models.Length;
        return model==3 ? (model+offset)%Models.Length : offset==3 ? 3 : (model+offset)%3;
    }
    int HairDonor(int index) => Donor(1+index-Crowns.Length);
    static readonly string[] NativeHair = { "Backwards cap", "Waves", "High fade", "Receding" };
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
        if (System.Array.IndexOf(Models,id)<0) return null;
        var data = Resources.Load<PaintedKit>("PaintedKit/" + id);
        if (!data || !data.body || !data.trim) return null;
        var outfit = anim.gameObject.AddComponent<PaintedOutfit>();
        outfit.kit = data;
        outfit.skin = renderer;
        outfit.model = System.Array.IndexOf(Models,id);
        var library = Libraries[outfit.model];
        if (library == null || !library["Skin"])
        {
            library = new();
            foreach (var mesh in Resources.LoadAll<Mesh>("Fitted/" + id)) library.Add(mesh.name,mesh);
            Libraries[outfit.model] = library;
        }
        outfit.parts = library;
        for (int i=0; i<Models.Length; i++)
            outfit.textiles[i] = Resources.Load<PaintedKit>("PaintedKit/" + Models[i]);
        // FBXs use the source skeleton's rest matrices and ordered bone list.
        var bones = renderer.bones;
        var bounds = renderer.localBounds;
        SkinnedMeshRenderer Layer(string label)
        {
            var go = new GameObject(label) { layer = renderer.gameObject.layer };
            go.transform.SetParent(renderer.transform,false);
            var layer = go.AddComponent<SkinnedMeshRenderer>();
            layer.bones = bones;
            layer.rootBone = renderer.rootBone;
            layer.localBounds = bounds;
            layer.updateWhenOffscreen = renderer.updateWhenOffscreen;
            return layer;
        }
        outfit.crown = Layer("Hairstyle");
        outfit.shirt = Layer("Jacket");
        outfit.legs = Layer("Legwear");
        outfit.feet = Layer("Shoes");
        renderer.sharedMesh = outfit.parts["Skin"];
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
        outfit.hat = Socket(head,"Hat");
        outfit.glasses = Socket(head,"Glasses");
        outfit.collar = Socket(anim.GetBoneTransform(HumanBodyBones.Chest),"Collar");
        outfit.Apply(new PlayerAppearance { valid=true });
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
        a.hair = (byte)(rng.Next(3) == 0 ? 0 : rng.Next(1, outfit.OptionCount(AppearanceSlot.Hair)));
        a.glasses = (byte)(rng.Next(3) == 0 ? rng.Next(1,3) : 0);
        a.accessory = (byte)(rng.Next(3) == 0 ? rng.Next(1,3) : 0);
        a.top = (byte)(rng.Next(3) == 0 ? rng.Next(1,3) : 0);
        a.beard=(byte)(rng.Next(4)==0?rng.Next(1,Beards.Length):0);
        a.stubble=(byte)(rng.Next(3)==0?rng.Next(1,Stubble.Length):0);
        a.marks=(byte)(rng.Next(2)==0?rng.Next(1,Marks.Length):0);
        // Keep the mechanic recognizable in most encounters.
        if(outfit.model==3 && rng.Next(3)!=0)
        {
            a.hair=a.hat=a.jacket=a.top=a.body=a.hairColor=a.topColor=0;
            a.bottom=a.shoes=a.bottomColor=0;
        }
        outfit.Apply(a);
    }

    static string[] Options(AppearanceSlot slot) => slot switch
    {
        AppearanceSlot.Beard => Beards, AppearanceSlot.Stubble => Stubble, AppearanceSlot.Marks => Marks,
        AppearanceSlot.Body => Builds, AppearanceSlot.Face => Faces,
        AppearanceSlot.Jacket => Jackets, AppearanceSlot.Bottom => Pants, AppearanceSlot.Shoes => Shoes,
        AppearanceSlot.Hair => Hair, AppearanceSlot.HairColor => HairTones,
        AppearanceSlot.Hat => Hats, AppearanceSlot.Glasses => Frames,
        AppearanceSlot.Accessory => Collars, AppearanceSlot.Top => Shirts, AppearanceSlot.Eyes => Eyes,
        AppearanceSlot.TopColor or AppearanceSlot.BottomColor => Dyes,
        _ => System.Array.Empty<string>()
    };
    public int OptionCount(AppearanceSlot slot) => slot == AppearanceSlot.Hair ? Hair.Length + Models.Length - 1 : Options(slot).Length;
    public string OptionName(AppearanceSlot slot, int i)
    {
        if (slot == AppearanceSlot.Hair && i >= Crowns.Length)
            return NativeHair[HairDonor(i)];
        return Options(slot)[slot is AppearanceSlot.Jacket or AppearanceSlot.Bottom or AppearanceSlot.Shoes ? Donor(i) : i];
    }

    static void Sculpt(SkinnedMeshRenderer layer, int choice)
    {
        for (int i=0;i<layer.sharedMesh.blendShapeCount;i++)
            layer.SetBlendShapeWeight(i,choice%(layer.sharedMesh.blendShapeCount+1) == i+1 ? 100f : 0f);
    }

    public void Apply(PlayerAppearance a)
    {
        if (!a.valid) return;
        void Wear(MeshFilter socket, Mesh[] options, byte index)
        {
            socket.sharedMesh = options[index % options.Length];
            socket.gameObject.SetActive(socket.sharedMesh != null);
        }
        Wear(hat,kit.hats,a.hat);
        int cut = hat.sharedMesh ? 3 : a.hair % OptionCount(AppearanceSlot.Hair);
        bool borrowed = cut >= Crowns.Length;
        int donor = borrowed ? HairDonor(cut) : model;
        crown.sharedMesh = parts[borrowed ? "Borrowed"+donor : Crowns[cut]];
        crown.sharedMaterial = borrowed || cut==0 ? textiles[donor].body : kit.trim;
        int upper=Donor(a.jacket), lower=Donor(a.bottom);
        var sleeves=parts["Top"+upper];
        if (shirt.sharedMesh != sleeves)
        {
            if (shirt.sharedMesh && Application.isPlaying) GetComponentInParent<FirstPersonBody>()?.ResetSleeves();
            shirt.sharedMesh = sleeves;
            shirt.sharedMaterial = textiles[upper].body;
        }
        legs.sharedMesh = parts["Bottom"+lower];
        legs.sharedMaterial = textiles[lower].body;
        int footwear=Donor(a.shoes);
        feet.sharedMesh = parts["Shoes"+footwear];
        feet.sharedMaterial = textiles[footwear].body;
        Sculpt(legs,a.body);
        Sculpt(shirt,a.body);
        Sculpt(skin,a.face);
        Sculpt(crown,a.face);
        Wear(glasses,kit.frames,a.glasses);
        Wear(collar,kit.collars,a.accessory);
        Color tint = HairColors[a.hairColor % HairColors.Length];
        block ??= new MaterialPropertyBlock();
        block.SetFloat("_ShirtStyle",a.top % Shirts.Length);
        block.SetColor("_HairTint",tint);
        block.SetColor("_ShirtTint",DyeColors[a.topColor % DyeColors.Length]);
        block.SetColor("_PantsTint",DyeColors[a.bottomColor % DyeColors.Length]);
        block.SetColor("_EyeTint",EyeColors[a.eyes % EyeColors.Length]);
        block.SetVector("_Groom",new Vector4(a.beard%Beards.Length,a.stubble%Stubble.Length,a.marks%Marks.Length,0));
        block.SetColor("_Whiskers",tint.a==0 ? kit.originalHair : tint);
        skin.SetPropertyBlock(block,0);
        block.SetVector("_Groom",Vector4.zero);
        block.SetVector("_SkinBalance", Balance(upper));
        shirt.SetPropertyBlock(block,0);
        block.SetVector("_SkinBalance", Balance(lower));
        legs.SetPropertyBlock(block,0);
        if (cut!=0 && tint.a==0) block.SetColor("_HairTint",textiles[donor].originalHair);
        crown.SetPropertyBlock(block,0);
    }
}
