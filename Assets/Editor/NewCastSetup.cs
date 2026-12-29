using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Jock, Curls and Varsity (ArtSource/NewCast/build.py): bodies that come in their own clothes.
/// Imports each FBX as a Humanoid, makes its material (PaintedCloth, _WHOLE, with the _Regions map),
/// the model prefab in Assets/Characters/NewCast (Animator + FixedOutfit, what Player.prefab uses) and
/// the crowd prefab Resources/NPC/&lt;Name&gt;. Run it again after every build.py run.
/// </summary>
public static class NewCastSetup
{
    public const string Art = "Assets/Characters/NewCast";
    public static readonly string[] Names = { "Jock", "Curls", "Varsity" };
    const string ControllerPath = "Assets/Characters/Mixamo/PlayerCharacter.controller";

    // Indices into PaintedOutfit.Tones and HairTones that suit each painting; repeats make one likelier.
    static readonly int[][] Skins = { new[] { 0, 0, 0, 2, 3, 4, 5 }, new[] { 0, 0, 0, 1, 3, 5, 6 }, new[] { 0, 0, 0, 0, 5, 6, 4 } };
    static readonly int[][] Hairs = { new[] { 0, 0, 1, 3, 4 }, new[] { 0, 0, 1, 2, 5, 4 }, new[] { 0, 0, 0, 1, 4 } };
    // The lips, metres above and in front of the head joint: read off the centre line of each painting in the T-pose.
    static readonly Vector2[] Mouths = { new(.062f, .218f), new(.026f, .162f), new(.059f, .188f) };
    // The eyes the same way: above the joint, forward (halfway between the whites and the brow, they are set deep),
    // across both from corner to corner, and how tall. Then the face across without hair or cap.
    static readonly Vector4[] Eyes = { new(.145f, .185f, .134f, .014f), new(.109f, .139f, .162f, .026f), new(.135f, .155f, .119f, .018f) };
    static readonly float[] Faces = { .30f, .21f, .24f };

    [System.Serializable]
    class Paint { public float[] skin; public float hairLuma, topLuma, legsLuma; }

    [MenuItem("BarCrawl/Art/Build New Cast")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Exit Play Mode first");
        var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
        var paint = Shader.Find("BarCrawl/PaintedCloth");
        if (!controller || !paint) throw new FileNotFoundException("Missing player controller or the PaintedCloth shader");
        for (int n = 0; n < Names.Length; n++)
        {
            string name = Names[n], path = $"{Art}/{name}";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path + ".fbx");
            if (!importer) throw new FileNotFoundException(path + ".fbx");
            importer.globalScale = 1f;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            // A saved skeleton would put the bones back where an earlier build had them.
            var d = importer.humanDescription;
            d.human = System.Array.Empty<HumanBone>(); d.skeleton = System.Array.Empty<SkeletonBone>();
            importer.humanDescription = d;
            importer.importAnimation = false;
            importer.importBlendShapes = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = true;                 // FirstPersonBody cuts the arms out of it
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();
            var avatar = AssetDatabase.LoadAllAssetsAtPath(path + ".fbx").OfType<Avatar>().FirstOrDefault();
            if (!avatar || !avatar.isValid || !avatar.isHuman)
                throw new System.InvalidOperationException($"Invalid humanoid for {name}");

            if (AssetImporter.GetAtPath(path + "_Regions.png") is TextureImporter masks && (masks.sRGBTexture || masks.alphaIsTransparency))
            {
                masks.sRGBTexture = false; masks.alphaIsTransparency = false; masks.alphaSource = TextureImporterAlphaSource.FromInput;
                masks.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path + "_BaseColor.png");
            var regions = AssetDatabase.LoadAssetAtPath<Texture2D>(path + "_Regions.png");
            var numbers = AssetDatabase.LoadAssetAtPath<TextAsset>(path + ".json");
            if (!tex || !regions || !numbers) throw new FileNotFoundException(path + " textures or numbers; run ArtSource/NewCast/run.sh --regions");
            var info = JsonUtility.FromJson<Paint>(numbers.text);

            var material = AssetDatabase.LoadAssetAtPath<Material>(path + ".mat");
            if (!material)
            {
                material = new Material(paint);
                AssetDatabase.CreateAsset(material, path + ".mat");
            }
            material.shader = paint;
            material.SetFloat("_Smoothness", .13f);
            material.SetTexture("_BaseMap", tex);
            material.SetTexture("_MainTex", tex);
            material.SetTexture("_Regions", regions);
            material.SetTexture("_FaceMap", null);
            material.SetFloat("_Whole", 1); material.EnableKeyword("_WHOLE");
            material.SetFloat("_Trim", 0); material.DisableKeyword("_TRIM");
            material.SetVector("_RegionLuma", new Vector4(info.hairLuma, info.topLuma, info.legsLuma, 0));
            material.SetVector("_SkinBalance", new Vector4(1, 1, 1, 0));
            material.SetVector("_SkinTone", new Vector4(1, 1, 1, 0));
            material.SetVector("_Groom", Vector4.zero);
            foreach (string tint in new[] { "_HairTint", "_ShirtTint", "_PantsTint", "_EyeTint" }) material.SetColor(tint, Color.clear);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);

            // The model on its own: what a player wears.
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path + ".fbx");
            var body = (GameObject)PrefabUtility.InstantiatePrefab(model);
            GameObject character;
            try
            {
                var animator = body.GetComponent<Animator>() ?? body.AddComponent<Animator>();
                animator.avatar = avatar;
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                var skin = body.GetComponentsInChildren<SkinnedMeshRenderer>().Single();
                skin.sharedMaterial = material;
                skin.updateWhenOffscreen = false;
                var outfit = body.GetComponent<FixedOutfit>() ?? body.AddComponent<FixedOutfit>();
                outfit.Setup(skin, new Vector3(info.skin[0], info.skin[1], info.skin[2]), Skins[n], Hairs[n], Mouths[n], Eyes[n], Faces[n]);
                character = PrefabUtility.SaveAsPrefabAsset(body, path + ".prefab", out bool ok);
                if (!ok) throw new IOException(path + ".prefab");
                Debug.Log($"NewCastSetup built {name}: {skin.sharedMesh.triangles.Length / 3} triangles, {skin.bones.Length} bones, height {skin.sharedMesh.bounds.size.y:F2}, " +
                          $"{importer.humanDescription.human.Length} human bones");
            }
            finally { Object.DestroyImmediate(body); }

            // And in the crowd.
            var root = new GameObject(name);
            try
            {
                var child = (GameObject)PrefabUtility.InstantiatePrefab(character, root.transform);
                child.name = "Character";
                child.GetComponent<Animator>().cullingMode = AnimatorCullingMode.CullCompletely;
                string output = $"Assets/Resources/NPC/{name}.prefab";
                PrefabUtility.SaveAsPrefabAsset(root, output, out bool ok);
                if (!ok) throw new IOException(output);
            }
            finally { Object.DestroyImmediate(root); }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("NewCastSetup: done");
    }
}
