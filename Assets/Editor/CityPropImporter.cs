using UnityEditor;

/// <summary>
/// Import settings for the Blender-made street props in Assets/Resources/CityProps (source:
/// ArtSource/CityProps.blend). CityGenerator instantiates them at runtime and static-batches the city,
/// which needs readable meshes. Legacy props use procedural slots. Library entries can
/// keep authored materials, including those on models outside Resources.
/// </summary>
public class CityPropImporter : AssetPostprocessor
{
    const string Folder = "Assets/Resources/CityProps/";
    const string Authored = "Assets/Art/CityProps/";

    const string PaintedMenu = "Assets/BarCrawl/Create Hand-Painted Material";

    [MenuItem(PaintedMenu, true)]
    static bool CanCreatePainted() => Selection.activeObject is UnityEngine.Texture2D &&
        AssetDatabase.GetAssetPath(Selection.activeObject).StartsWith("Assets/");

    [MenuItem(PaintedMenu)]
    static void CreatePainted() => Selection.activeObject = MakePainted((UnityEngine.Texture2D)Selection.activeObject);

    internal static UnityEngine.Material MakePainted(UnityEngine.Texture2D texture)
    {
        string path = AssetDatabase.GenerateUniqueAssetPath(
            System.IO.Path.ChangeExtension(AssetDatabase.GetAssetPath(texture), ".mat"));
        var material = new UnityEngine.Material(UnityEngine.Shader.Find("Universal Render Pipeline/Lit"));
        material.SetTexture("_BaseMap", texture);
        material.SetFloat("_Metallic", 0f);
        material.SetFloat("_Smoothness", 0.12f);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    [MenuItem("BarCrawl/City/Prop Library")]
    static void OpenLibrary()
    {
        string path = "Assets/Resources/" + CityPropLibrary.Path + ".asset";
        var library = AssetDatabase.LoadAssetAtPath<CityPropLibrary>(path);
        if (library == null)
        {
            if (System.IO.File.Exists(path)) throw new System.IO.IOException("Unexpected asset at " + path);
            library = UnityEngine.ScriptableObject.CreateInstance<CityPropLibrary>();
            AssetDatabase.CreateAsset(library, path);
        }
        Selection.activeObject = library;
    }

    void OnPreprocessModel()
    {
        if (assetPath.StartsWith(Authored))
        {
            // Keep authored rigs, materials, scale and animation settings intact.
            if (assetImporter.importSettingsMissing) ((ModelImporter)assetImporter).isReadable = true;
            return;
        }
        if (!assetPath.StartsWith(Folder)) return;
        var m = (ModelImporter)assetImporter;
        m.isReadable = true;
        m.animationType = ModelImporterAnimationType.None;
        m.importAnimation = false;
        m.importCameras = false;
        m.importLights = false;
        m.importBlendShapes = false;
        m.addCollider = false;
        m.useFileScale = true;
        m.globalScale = 1f;
        // The painted models have no normal maps: leaving tangents out saves a quarter of the merged city meshes.
        string file = System.IO.Path.GetFileName(assetPath);
        if (assetPath.StartsWith(Folder + "Facade/") || assetPath.StartsWith(Folder + "Painted/") || assetPath.StartsWith(Folder + "Cars/") || file.StartsWith("Int_P") && char.IsUpper(file[5]) && file != "Int_Pendant.fbx")
            m.importTangents = ModelImporterTangents.None;
    }

    /// <summary>Wall textures (Textures/Tex_*.png, made in Blender): tiling, and *_N files are normal maps.</summary>
    void OnPreprocessTexture()
    {
        if (assetPath.StartsWith(Authored))
        {
            if (!assetImporter.importSettingsMissing) return;
            var imported = (TextureImporter)assetImporter;
            string stem = System.IO.Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
            if (stem.EndsWith("_normal") || stem.EndsWith("_n"))
                imported.textureType = TextureImporterType.NormalMap;
            else if (stem.EndsWith("_mask") || stem.EndsWith("_metallic") || stem.EndsWith("_roughness") ||
                     stem.EndsWith("_ao") || stem.EndsWith("_orm"))
                imported.sRGBTexture = false;
            return;
        }
        if (!assetPath.StartsWith(Folder + "Textures/")) return;
        var t = (TextureImporter)assetImporter;
        bool normal = System.IO.Path.GetFileNameWithoutExtension(assetPath).EndsWith("_N");
        t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        t.sRGBTexture = !normal && !assetPath.EndsWith("Tex_Patches.png");   // the brushwork map is data
        t.wrapMode = UnityEngine.TextureWrapMode.Repeat;
        t.mipmapEnabled = true;
        t.anisoLevel = 8;
        t.maxTextureSize = 1024;
    }
}
