using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The alien (ArtSource/Alien/mesh.py, build.py): imports the model with its own skeleton (no avatar, nothing is
/// retargeted onto it), sets up its three maps, makes the AlienSkin material and the prefab
/// Resources/Monsters/Alien (root with <see cref="AlienBody"/>, the model under it). Run it again after every build.py run.
/// </summary>
public static class AlienSetup
{
    public const string Art = "Assets/Characters/Alien/Alien";
    public const string Output = "Assets/Resources/Monsters/Alien.prefab";

    [MenuItem("BarCrawl/Art/Build Alien")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Exit Play Mode first");
        var shader = Shader.Find("BarCrawl/AlienSkin");
        var importer = (ModelImporter)AssetImporter.GetAtPath(Art + ".fbx");
        if (!shader || !importer) throw new FileNotFoundException("Missing the AlienSkin shader or " + Art + ".fbx (sh ArtSource/Alien/run.sh build.py)");
        importer.globalScale = 1f;
        importer.animationType = ModelImporterAnimationType.Generic;      // None would drop the skin as well
        importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
        importer.importAnimation = false;
        importer.importBlendShapes = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.isReadable = false;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.CalculateMikk;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.SaveAndReimport();

        void Map(string name, bool normal, bool colour)
        {
            var t = (TextureImporter)AssetImporter.GetAtPath($"{Art}_{name}.png");
            if (!t) throw new FileNotFoundException($"{Art}_{name}.png");
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (t.textureType == type && t.sRGBTexture == colour && t.maxTextureSize == 2048 && t.mipmapEnabled) return;
            t.textureType = type; t.sRGBTexture = colour; t.maxTextureSize = 2048; t.mipmapEnabled = true; t.alphaSource = TextureImporterAlphaSource.None;
            t.SaveAndReimport();
        }
        Map("Color", false, true); Map("Normal", true, false); Map("Rough", false, false);

        var material = AssetDatabase.LoadAssetAtPath<Material>(Art + ".mat");
        if (!material)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, Art + ".mat");
        }
        material.shader = shader;
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "_Color.png"));
        material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "_Normal.png"));
        material.SetTexture("_RoughMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "_Rough.png"));
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_BumpScale", 1f);
        material.SetFloat("_Wet", 1f);
        material.SetColor("_Sheen", new Color(.012f, .03f, .03f, 0f));
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);

        var root = new GameObject("Alien");
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Art + ".fbx"), root.transform);
            model.name = "Model";
            var skin = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single();
            if (model.TryGetComponent(out Animator unused)) unused.enabled = false;     // AlienBody poses every bone itself
            skin.sharedMaterial = material;
            skin.updateWhenOffscreen = false;
            skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            root.AddComponent<AlienBody>();
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            PrefabUtility.SaveAsPrefabAsset(root, Output, out bool ok);
            if (!ok) throw new IOException(Output);
            var b = skin.sharedMesh.bounds;
            Debug.Log($"AlienSetup built: {skin.sharedMesh.triangles.Length / 3} triangles, {skin.bones.Length} bones, height {b.max.y:F2} (mesh space {b.size}), model scale {model.transform.localScale}");
        }
        finally { Object.DestroyImmediate(root); }
        AssetDatabase.SaveAssets();
        Debug.Log("AlienSetup: done");
    }

    /// <summary>In Play mode: somebody starts following you. Local, harmless, to look at.</summary>
    [MenuItem("BarCrawl/Test/Alien Stalks Me")]
    static void Stalk()
    {
        if (!EditorApplication.isPlaying || NetworkPlayer.Local == null) { Debug.Log("Alien Stalks Me: press Play and start a game first"); return; }
        foreach (var old in Object.FindObjectsByType<AlienStalker>(FindObjectsSortMode.None)) Object.Destroy(old.gameObject);
        AlienStalker.Unleash(NetworkPlayer.Local.transform, 8f);
        Debug.Log("Alien Stalks Me: look behind you");
    }
}
