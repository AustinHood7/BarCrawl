using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Build The Regular on the shared Humanoid controller.</summary>
public static class RegularSetup
{
    const string Art = "Assets/Characters/NightPeople";
    const string ControllerPath = "Assets/Characters/Mixamo/PlayerCharacter.controller";

    [MenuItem("BarCrawl/Art/Build Regular")]
    public static void Build()
    {
        var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
        var paint = AssetDatabase.LoadAssetAtPath<Material>("Assets/Characters/Frat21/Frat21.mat");
        if (!controller || !paint) throw new FileNotFoundException("Missing player controller or painted material");
        const string name="Regular";
        string path=$"{Art}/{name}";
        var importer=(ModelImporter)AssetImporter.GetAtPath(path+".fbx");
        importer.globalScale=1f;
        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.importAnimation = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.SaveAndReimport();
        var avatar = AssetDatabase.LoadAllAssetsAtPath(path + ".fbx").OfType<Avatar>().FirstOrDefault();
        if (!avatar || !avatar.isValid || !avatar.isHuman)
            throw new System.InvalidOperationException($"Invalid humanoid for {name}");

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path + "_BaseColor.png");
        if (!tex) throw new FileNotFoundException(path + "_BaseColor.png");
        var material = AssetDatabase.LoadAssetAtPath<Material>(path + ".mat");
        if (!material)
        {
            material = new Material(paint);
            AssetDatabase.CreateAsset(material, path + ".mat");
        }
        material.SetTexture("_BaseMap", tex);
        material.SetTexture("_MainTex", tex);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path + ".fbx");
        var root = new GameObject(name);
        try
        {
            var child = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            child.name = "Character";
            var animator = child.GetComponent<Animator>() ?? child.AddComponent<Animator>();
            animator.avatar = avatar;
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullCompletely;
            var skin = child.GetComponentsInChildren<SkinnedMeshRenderer>().Single();
            skin.sharedMaterial = material;

            string output = $"Assets/Resources/NPC/{root.name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, output, out bool ok);
            if (!ok) throw new IOException(output);
            Debug.Log($"RegularSetup built {name} {skin.bounds} {skin.bones.Length} bones");
        }
        finally { Object.DestroyImmediate(root); }
    }
}
