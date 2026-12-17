using UnityEditor;

/// <summary>
/// Import settings for the Blender character in Assets/Characters/Lanky (built by
/// ArtSource/character.py): Humanoid avatar created from the model (T-pose rest, Mixamo-style bone
/// names, so Unity auto-maps it and the Mixamo clips retarget onto it); the "Walk" clip loops in
/// place with root motion baked into the pose.
/// </summary>
public class LankyImporter : AssetPostprocessor
{
    public const string Dir = "Assets/Characters/Lanky/";

    // v2: meshes readable (FirstPersonBody cuts arm-only copies of the body + sleeves at runtime).
    public override uint GetVersion() => 2;

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(Dir)) return;
        var imp = (ModelImporter)assetImporter;
        imp.useFileScale = true;
        imp.globalScale = 1f;
        imp.importCameras = false;
        imp.importLights = false;
        imp.importBlendShapes = false;
        imp.isReadable = true;   // FirstPersonBody builds arm-only meshes from the skinned body + clothing
        imp.animationType = ModelImporterAnimationType.Human;
        imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        imp.importAnimation = true;
        imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
    }

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Dir)) return;
        // The face atlas: alpha-clipped over the skin, scrolled cell by cell (no wrap bleeding between cells).
        var imp = (TextureImporter)assetImporter;
        imp.textureType = TextureImporterType.Default;
        imp.sRGBTexture = true;
        imp.alphaSource = TextureImporterAlphaSource.FromInput;
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = true;
        imp.wrapMode = UnityEngine.TextureWrapMode.Clamp;
        imp.filterMode = UnityEngine.FilterMode.Bilinear;
        imp.anisoLevel = 4;
        imp.textureCompression = TextureImporterCompression.CompressedHQ;
    }

    void OnPreprocessAnimation()
    {
        if (!assetPath.StartsWith(Dir)) return;
        var imp = (ModelImporter)assetImporter;
        var clips = imp.defaultClipAnimations;
        foreach (var c in clips)
        {
            // Blender names takes "Armature|Walk".
            string n = c.name.Contains("|") ? c.name.Substring(c.name.LastIndexOf('|') + 1) : c.name;
            bool loop = n == "Walk";
            c.name = n;
            c.loopTime = loop;
            c.loopPose = false;
            c.lockRootRotation = true;
            c.lockRootHeightY = true;
            c.lockRootPositionXZ = true;
            c.keepOriginalOrientation = true;
            c.keepOriginalPositionY = true;
            c.keepOriginalPositionXZ = true;
            c.heightFromFeet = false;
        }
        imp.clipAnimations = clips;
    }
}
