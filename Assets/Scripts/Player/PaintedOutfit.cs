using System.Collections.Generic;
using UnityEngine;

public sealed class PaintedOutfit : MonoBehaviour, IAppearanceTarget
{
    PaintedKit kit;
    SkinnedMeshRenderer skin;
    SkinnedMeshRenderer crown, shirt, legs, feet, hat, glasses, collar, lids;
    Dictionary<string, Mesh> parts;
    static readonly string[] Models = { "Frat21", "Denim", "Bomber", "Regular" };
    static readonly Dictionary<string, Mesh>[] Libraries = new Dictionary<string, Mesh>[Models.Length];
    readonly PaintedKit[] textiles = new PaintedKit[Models.Length];
    int model;
    /// <summary>The mechanic: too round to put a hand on his hip.</summary>
    public bool Stout => model==3;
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
    const int BackwardsCap = 4;
    MaterialPropertyBlock block;
    static readonly string[] Hair = { "Original", "Quiff", "Top knot", "Buzz cut", "Mohawk", "Wild curls" };
    // Keep the three original bases' saved relative offsets when appending the new source.
    int Donor(int offset)
    {
        offset %= Models.Length;
        return model==3 ? (model+offset)%Models.Length : offset==3 ? 3 : (model+offset)%3;
    }
    int HairDonor(int index) => Donor(1+index-Crowns.Length);
    static readonly string[] NativeHair = { "Backwards cap", "Waves", "Curly top", "Ponytail" };
    static readonly string[] Hats = { "Original", "Dock beanie", "Bucket hat", "Ball cap", "Backwards cap", "Cowboy hat", "Traffic cone" };
    static readonly string[] HatParts = { null, "HatBeanie", "HatBucket", "HatCap", "HatBackwards", "HatCowboy", "HatCone" };
    static readonly string[] FrameParts = { null, "FrameWire", "FrameShades", "FrameThick", "FrameAviator" };
    static readonly string[] CollarParts = { null, "Scarf", "Chain" };
    static readonly string[] Frames = { "None", "Wire rounds", "Shades", "Thick frames", "Aviators" };
    static readonly string[] Shirts = { "Original", "Bar league", "Flannel" };
    static readonly string[] Collars = { "Original", "Bandana", "Gold chain" };
    internal static readonly string[] HairTones = { "Original", "Espresso", "Honey", "Copper", "Silver", "Plum" };
    internal static readonly string[] Dyes = { "Original", "Oxblood", "Teal", "Mustard", "Slate", "Moss", "Plum", "Black" };
    static readonly string[] Eyes = { "Original", "Blue", "Green", "Amber", "Grey" };
    static readonly string[] HatDyes = { "Original", "Oxblood", "Teal", "Mustard", "Navy", "Moss", "Pink", "Charcoal", "Cream" };
    internal static readonly string[] Tones = { "Original", "Pale", "Fair", "Tan", "Olive", "Brown", "Deep" };
    static Color Hex(int v) => new Color32((byte)(v>>16),(byte)(v>>8),(byte)v,255);
    internal static readonly Color[] HairColors = { Color.clear, Hex(0x4c302b), Hex(0xe7ae64), Hex(0xb84c2a), Hex(0xa8a9ac), Hex(0x824361) };
    internal static readonly Color[] DyeColors = { Color.clear, Hex(0xb13e46), Hex(0x278581), Hex(0xdf952c), Hex(0x4c6590), Hex(0x748450), Hex(0x945179), Hex(0x383341) };
    static readonly Color[] EyeColors = { Color.clear, Hex(0x57b5d7), Hex(0x6ab187), Hex(0xe79638), Hex(0xbabed1) };

    static readonly Color[] HatColors = { Color.clear, Hex(0x9a2f36), Hex(0x2a8580), Hex(0xd59a2f), Hex(0x34456f), Hex(0x64733f), Hex(0xd8688f), Hex(0x3a363f), Hex(0xd9c6a0) };
    // What each hat is made of until somebody dyes it.
    static readonly Color[] HatCloth = { Color.clear, Hex(0xa2343a), Hex(0x4a6650), Hex(0x2f5673), Hex(0xa8323c), Hex(0x8d6238), Hex(0xef6a1e) };
    // Linear skin colours; the painted shading of each face is kept.
    internal static readonly Vector3[] Complexion = { Vector3.zero, new(.86f,.47f,.36f), new(.82f,.38f,.25f), new(.62f,.27f,.15f), new(.50f,.23f,.115f), new(.33f,.130f,.066f), new(.17f,.066f,.038f) };
    /// <summary>Is the hairstyle hidden under a hat?</summary>
    public static bool HatOn(PlayerAppearance a) => a.hat % Hats.Length != 0;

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
        // Create the empty layers before first-person and pedestrian culling collect renderers.
        SkinnedMeshRenderer Trim(string label) { var layer=Layer(label); layer.sharedMaterial=data.trim; return layer; }
        outfit.hat = Trim("Hat");
        outfit.glasses = Trim("Glasses");
        outfit.collar = Trim("Collar");
        outfit.lids = Layer("Eyelids");
        outfit.lids.sharedMaterial = data.body;
        outfit.lids.sharedMesh = library["Lids"];
        outfit.lids.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        outfit.openLids = outfit.lids.sharedMesh.GetBlendShapeIndex("Open");
        outfit.nextBlink = Random.Range(.3f,4f);
        outfit.Lids(1);
        outfit.Apply(new PlayerAppearance { valid=true });
        return outfit;
    }

    // What suits whom, by source model. Repeats make a choice likelier. Hair: 0-5 are Crowns, 6+ is a borrowed head of hair.
    static readonly int[][] CrowdTops = { null, new[]{1,1,1,0,2}, new[]{2,2,2,0,1}, new[]{3} };   // his hunched neck only fits his own collar
    static readonly int[][] CrowdPants = { null, new[]{1,1,1,2,0}, new[]{2,2,3,0}, new[]{3,3,3,2} };
    static readonly int[][] CrowdShoes = { null, new[]{1,1,0,2}, new[]{2,2,0,3}, new[]{3,3,2} };
    static readonly int[][] CrowdHair = { null, new[]{0,0,0,1,2,3,5,102,103}, new[]{0,0,0,2,3,4,5,103}, new[]{0,0,0,3,1,102} };
    static readonly int[][] CrowdHairColor = { null, new[]{0,0,1,1,2,3,5}, new[]{0,0,0,1,4}, new[]{0,0,0,4,1} };
    static readonly int[][] CrowdSkin = { null, new[]{0,0,1,2,3,4,5,6}, new[]{0,0,0,3,4,5,6}, new[]{0,0,0,2,3,5} };

    byte Slot(int donor)
    {
        for (int o=0;o<Models.Length;o++) if (Donor(o)==donor) return (byte)o;
        return 0;
    }

    /// <summary>One stranger, the same on every machine. Mostly their own clothes, recoloured, with a few swaps that suit them.</summary>
    public static void DressCrowd(Animator anim, int seed)
    {
        // A body in its own clothes only changes colour.
        if (anim && anim.TryGetComponent(out FixedOutfit own)) { own.DressCrowd(seed); return; }
        var outfit = Attach(anim);
        if (!outfit) return;
        var rng = new System.Random(seed ^ 0x3d2716);
        int m = outfit.model;
        int From(int[] list) => list[rng.Next(list.Length)];
        bool Chance(int percent) => rng.Next(100) < percent;
        byte Some(int percent, int options) { int v = rng.Next(1,options); return (byte)(Chance(percent) ? v : 0); }
        if (m==0) { outfit.Apply(PlayerAppearance.Random(seed)); return; }
        var a = new PlayerAppearance { valid = true };
        a.jacket = outfit.Slot(From(CrowdTops[m]));
        a.bottom = outfit.Slot(From(CrowdPants[m]));
        a.shoes = outfit.Slot(From(CrowdShoes[m]));
        a.topColor = Some(65,Dyes.Length);
        a.bottomColor = Some(45,Dyes.Length);
        // A head-to-toe single colour reads as a uniform.
        if (a.topColor==a.bottomColor) a.bottomColor = 0;
        a.top = Some(18,Shirts.Length);
        a.skin = (byte)From(CrowdSkin[m]);
        int hair = From(CrowdHair[m]);
        a.hair = (byte)hair;
        if (hair>=100)
            for (int i=Crowns.Length;i<Crowns.Length+Models.Length-1;i++) if (outfit.HairDonor(i)==hair-100) a.hair=(byte)i;
        a.hairColor = (byte)From(CrowdHairColor[m]);
        a.eyes = Some(50,Eyes.Length);
        a.hat = Some(26,Hats.Length);
        if (HatParts[a.hat]=="HatCone" && !Chance(35)) a.hat = 1;      // a treat, not a trend
        a.hatColor = HatParts[a.hat]=="HatCone" ? (byte)0 : Some(60,HatDyes.Length);
        a.glasses = Some(24,Frames.Length);
        a.accessory = Some(22,Collars.Length);
        a.body = Some(40,Builds.Length);
        if (m==1 && a.body==3) a.body = 0;
        a.face = Some(50,Faces.Length);
        a.beard = Some(m==2 ? 0 : 25,Beards.Length);
        a.stubble = Some(20,Stubble.Length);
        a.marks = Some(25,Marks.Length);
        outfit.Apply(a);
        anim.transform.localScale *= .95f + .10f*(float)rng.NextDouble();
    }

    /// <summary>How far the eyelids hang: 0 wide awake, 1 shut (asleep, knocked out). Local and cosmetic.</summary>
    public float Droop { get; set; }
    int openLids;
    float nextBlink, lidsAt=-1, droop;

    /// <summary>1 = eyes open, 0 = shut.</summary>
    public void Lids(float open)
    {
        if (Mathf.Abs(open-lidsAt)<.01f) return;
        lidsAt=open;
        lids.SetBlendShapeWeight(openLids,100f*open);
        lids.enabled=open<.99f;
    }

    void LateUpdate()
    {
        if (!lids || !skin.isVisible) return;
        // Blinks: quick shut, slower open, sometimes twice in a row. Heavy eyes blink slower.
        droop=Mathf.MoveTowards(droop,Droop,3f*Time.deltaTime);
        float t=(Time.time-nextBlink)/Mathf.Lerp(.17f,.42f,droop);
        float shut=t<0 || t>1 ? 0 : t<.35f ? t/.35f : 1-(t-.35f)/.65f;
        if (t>1) nextBlink=Time.time+(Random.value<.18f ? .12f : Random.Range(1.8f,5.5f));
        Lids(1-Mathf.Max(droop,Mathf.SmoothStep(0,1,shut)));
    }

    static string[] Options(AppearanceSlot slot) => slot switch
    {
        AppearanceSlot.Beard => Beards, AppearanceSlot.Stubble => Stubble, AppearanceSlot.Marks => Marks,
        AppearanceSlot.Body => Builds, AppearanceSlot.Face => Faces,
        AppearanceSlot.Jacket => Jackets, AppearanceSlot.Bottom => Pants, AppearanceSlot.Shoes => Shoes,
        AppearanceSlot.Hair => Hair, AppearanceSlot.HairColor => HairTones,
        AppearanceSlot.Hat => Hats, AppearanceSlot.Glasses => Frames,
        AppearanceSlot.HatColor => HatDyes, AppearanceSlot.Skin => Tones,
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
        const int options=3;
        for (int i=0;i<layer.sharedMesh.blendShapeCount && i<options;i++)
            layer.SetBlendShapeWeight(i,choice%(options+1) == i+1 ? 100f : 0f);
    }

    /// <summary>Everything they have on in one bought colour (null = their own), and whether it shines. Counts from the next Apply.</summary>
    public Color? Dye;
    public bool Gilded;
    /// <summary>Something else is on their feet.</summary>
    public bool Shod { set => feet.gameObject.SetActive(!value); }

    public void Apply(PlayerAppearance a)
    {
        if (!a.valid) return;
        void Wear(SkinnedMeshRenderer layer, string part)
        {
            layer.sharedMesh = part!=null ? parts[part] : null;
            layer.gameObject.SetActive(part!=null);
        }
        int lid = a.hat % Hats.Length;
        int cut = a.hair % OptionCount(AppearanceSlot.Hair);
        bool borrowed = cut >= Crowns.Length;
        int donor = borrowed ? HairDonor(cut) : model;
        Color cloth = HatColors[a.hatColor % HatColors.Length];
        // The first model's hair is a cap: anybody else simply puts one on.
        if (lid==0 && borrowed && donor==0) lid = BackwardsCap;
        if (cloth.a==0) cloth = HatCloth[lid];
        Wear(hat,HatParts[lid]);
        // Loose hair stays below the hat; the rest is pressed flat inside it.
        string scalp = lid!=0 ? "HatHair" : !borrowed ? Crowns[cut] : donor==3 ? "Ponytail" : "Borrowed"+donor;
        if (lid!=0 || donor==3) { borrowed=false; donor=model; }
        crown.sharedMesh = parts[scalp];
        crown.sharedMaterial = textiles[donor].body;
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
        Sculpt(lids,a.face);
        Wear(glasses,FrameParts[a.glasses % FrameParts.Length]);
        int scarf = a.accessory % CollarParts.Length;
        Wear(collar,scarf==0 ? null : CollarParts[scarf]+upper);
        if (scarf!=0) Sculpt(collar,a.body);
        Color tint = HairColors[a.hairColor % HairColors.Length];
        block ??= new MaterialPropertyBlock();
        Vector4 tone=Vector4.one;
        int shade=a.skin % Complexion.Length;
        if (shade!=0)
        {
            for (int i=0;i<3;i++) tone[i]=Complexion[shade][i]/SkinPaint[model][i];
            // A dark face only takes so much light before its painted highlights burn out.
            float gain=.3f*tone.x+.6f*tone.y+.1f*tone.z;
            if (gain>1.9f) tone*=1.9f/gain;
        }
        // Every layer dyes only its own kind of cloth, so nothing bleeds across a cuff or a waistband.
        void Paint(SkinnedMeshRenderer layer, int source, Color shirtDye, Color pantsDye, Color hairDye, bool flesh)
        {
            block.SetFloat("_ShirtStyle",a.top % Shirts.Length);
            block.SetColor("_HairTint",hairDye);
            block.SetColor("_ShirtTint",shirtDye);
            block.SetColor("_PantsTint",pantsDye);
            block.SetFloat("_Gilded",Gilded && !flesh ? 1 : 0);
            block.SetVector("_SkinBalance",Balance(source));
            Vector4 mix=tone; mix.w=flesh ? 1 : 0;
            block.SetVector("_SkinTone",mix);
            layer.SetPropertyBlock(block,0);
        }
        bool bearded = model!=1;
        Color none=Color.clear;
        block.SetColor("_HatTint",cloth);
        block.SetColor("_EyeTint",EyeColors[a.eyes % EyeColors.Length]);
        block.SetVector("_Groom",new Vector4(bearded ? a.beard%Beards.Length : 0,bearded ? a.stubble%Stubble.Length : 0,a.marks%Marks.Length,0));
        block.SetColor("_Whiskers",tint.a==0 ? kit.originalHair : tint);
        Paint(skin,model,none,none,tint,true);
        Paint(lids,model,none,none,tint,true);
        block.SetVector("_Groom",Vector4.zero);
        Paint(shirt,upper,Dye ?? DyeColors[a.topColor % DyeColors.Length],none,none,false);
        Paint(legs,lower,none,Dye ?? DyeColors[a.bottomColor % DyeColors.Length],none,false);
        Color strands=tint;
        // Modelled locks read the colour even when the painted hair keeps its own.
        if (tint.a==0) { strands=textiles[donor].originalHair; strands.a=0; }
        // His bald patch and her hairline carry a little skin.
        Paint(crown,donor,none,none,strands,!borrowed && (model==1 || model==3));
        Paint(hat,model,none,none,none,false);
        Paint(collar,model,none,none,none,false);
        Paint(glasses,model,none,none,none,false);
    }
}
