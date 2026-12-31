using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Imports the Blender-rendered UI art (Assets/Resources/UI, from ArtSource/UI) as uncompressed sprites with straight alpha
/// and mipmaps, so they stay clean when drawn small. The sheets in Kit are drawn at twice their size on screen and get the
/// borders they are 9-sliced with here.
/// </summary>
public class UIArtImporter : AssetPostprocessor
{
    // In pixels of the picture: left, bottom, right, top.
    static readonly Dictionary<string, Vector4> Borders = new()
    {
        ["Board"] = new(40, 40, 40, 40), ["Chalk"] = new(64, 64, 64, 64), ["Poster"] = new(116, 60, 116, 84),
        ["Button"] = new(36, 34, 36, 34), ["Button2"] = new(36, 34, 36, 34), ["Button3"] = new(36, 34, 36, 34),
        ["Strip"] = new(30, 30, 30, 30), ["Ticket"] = new(24, 24, 24, 24), ["Key"] = new(44, 48, 44, 40),
    };

    public override uint GetVersion() => 2;

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Resources/UI/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = true;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.npotScale = TextureImporterNPOTScale.None;
        bool sheet = assetPath.Contains("/Kit/");
        ti.spritePixelsPerUnit = sheet ? 200f : 100f;
        ti.spriteBorder = sheet && Borders.TryGetValue(Path.GetFileNameWithoutExtension(assetPath), out var b) ? b : Vector4.zero;
    }
}
