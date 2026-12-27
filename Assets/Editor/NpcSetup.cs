using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Build the painted crowd and bartender on the shared Humanoid controller.</summary>
public static class NpcSetup
{
    const string Art = "Assets/Characters/NightPeople";
    const string ControllerPath = "Assets/Characters/Mixamo/PlayerCharacter.controller";

    [MenuItem("BarCrawl/Build NPC Prefabs")]
    public static void Build()
    {
        var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
        var paint = AssetDatabase.LoadAssetAtPath<Material>("Assets/Characters/Frat21/Frat21.mat");
        if (!controller || !paint) throw new FileNotFoundException("Missing player controller or painted material");
        foreach (string name in new[] { "Denim", "Bomber", "Barkeep" })
        {
            bool bar = name == "Barkeep";
            string path = $"{Art}/{name}";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path + ".fbx");
            if (!importer) throw new FileNotFoundException(path);
            // Meshy normalizes to the longest axis. Rest heights measured in Blender.
            importer.globalScale = name switch
            {
                "Denim" => 1.69f / .951660f,
                "Bomber" => 1.82f / .916015f,
                _ => 1.79f / .898437f
            };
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
            var root = new GameObject(bar ? "Bartender" : name);
            try
            {
                var child = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                child.name = "Character";
                var animator = child.GetComponent<Animator>() ?? child.AddComponent<Animator>();
                animator.avatar = avatar;
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = bar ? AnimatorCullingMode.CullUpdateTransforms : AnimatorCullingMode.CullCompletely;
                var skin = child.GetComponentsInChildren<SkinnedMeshRenderer>().Single();
                skin.sharedMaterial = material;
                if (bar) root.AddComponent<BartenderNPC>();
                string output = $"Assets/Resources/NPC/{root.name}.prefab";
                PrefabUtility.SaveAsPrefabAsset(root, output, out bool ok);
                if (!ok) throw new IOException(output);
                Debug.Log($"NpcSetup built {name} {skin.bounds} {skin.bones.Length} bones");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
