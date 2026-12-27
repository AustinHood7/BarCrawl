using UnityEditor;
using UnityEngine;

/// <summary>Room pictures for BarCrawl/InteriorWindow (ArtSource/PaintedWorld/flats.py): 4 x 4 sheets become texture arrays.</summary>
public class RoomTextureImporter : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Resources/CityProps/Rooms/")) return;
        var t = (TextureImporter)assetImporter;
        bool sheet = !assetPath.EndsWith("Flats_Sill.png");
        t.textureType = TextureImporterType.Default;
        t.sRGBTexture = true;
        t.alphaIsTransparency = false;   // the colour is already bled under the rim
        t.mipmapEnabled = true;
        t.wrapMode = TextureWrapMode.Clamp;
        t.npotScale = TextureImporterNPOTScale.None;
        t.maxTextureSize = 4096;
        t.textureCompression = TextureImporterCompression.CompressedHQ;
        t.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Standalone", overridden = true, maxTextureSize = 4096, format = TextureImporterFormat.BC7, compressionQuality = 50 });
        t.textureShape = sheet ? TextureImporterShape.Texture2DArray : TextureImporterShape.Texture2D;
        if (!sheet) return;
        var s = new TextureImporterSettings();
        t.ReadTextureSettings(s);
        s.flipbookColumns = s.flipbookRows = 4;
        t.SetTextureSettings(s);
    }
}
