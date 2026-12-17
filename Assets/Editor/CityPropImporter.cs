using UnityEditor;

/// <summary>
/// Import settings for the Blender-made street props in Assets/Resources/CityProps (source:
/// ArtSource/CityProps.blend). CityGenerator instantiates them at runtime and static-batches the city,
/// which needs readable meshes. Materials are imported only for their slot names: CityGenerator swaps
/// each slot (Paint, Metal, Bulb, ...) for its own runtime material so themes and car paint still apply.
/// </summary>
public class CityPropImporter : AssetPostprocessor
{
    const string Folder = "Assets/Resources/CityProps/";

    void OnPreprocessModel()
    {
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
    }

    /// <summary>Wall textures (Textures/Tex_*.png, made in Blender): tiling, and *_N files are normal maps.</summary>
    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Folder + "Textures/")) return;
        var t = (TextureImporter)assetImporter;
        bool normal = System.IO.Path.GetFileNameWithoutExtension(assetPath).EndsWith("_N");
        t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        t.sRGBTexture = !normal;
        t.wrapMode = UnityEngine.TextureWrapMode.Repeat;
        t.mipmapEnabled = true;
        t.anisoLevel = 8;
        t.maxTextureSize = 1024;
    }
}
