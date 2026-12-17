using UnityEditor;

/// <summary>
/// Imports the Blender-rendered UI art (Assets/Resources/UI: icons and the logo, from ArtSource/ui_icons.py)
/// as uncompressed sprites with straight alpha and mipmaps, so they stay clean when drawn small.
/// </summary>
public class UIArtImporter : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Resources/UI/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = true;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.wrapMode = UnityEngine.TextureWrapMode.Clamp;
        ti.npotScale = TextureImporterNPOTScale.None;
    }
}
