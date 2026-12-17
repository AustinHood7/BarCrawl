using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds Assets/Resources/NPC/Bartender.prefab: the Lanky character (same model as the players) with the
/// player's animator controller (Speed 0 = idle), a fixed-seed <see cref="CharacterOutfit"/> so the
/// bartender always wears the same clothes, and <see cref="BartenderNPC"/>. CityGenerator loads it for the meeting
/// bar (and PedestrianSystem clones it for the crowd). Runs once automatically per Version, whenever Lanky.fbx is newer
/// than the prefab (after a script reload in edit mode), or from
/// BarCrawl → Build NPC Prefabs.
/// </summary>
[InitializeOnLoad]
public static class NpcSetup
{
    const string Version = "3";
    const string Stamp = "Library/NpcSetup.version";
    const string ModelPath = "Assets/Characters/Lanky/Lanky.fbx";
    const int OutfitSeed = 1337; // the bartender's look; change to redress
    const string ControllerPath = "Assets/Characters/Mixamo/PlayerCharacter.controller";
    const string OutDir = "Assets/Resources/NPC";
    const string OutPath = OutDir + "/Bartender.prefab";

    static NpcSetup()
    {
        EditorApplication.delayCall += AutoRun;
    }

    static void AutoRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        // Also rebuild when the model was re-exported after the prefab (an old copy's meshes/bones no longer match).
        bool stale = File.Exists(OutPath) && File.Exists(ModelPath) && File.GetLastWriteTimeUtc(ModelPath) > File.GetLastWriteTimeUtc(OutPath);
        if (!stale && File.Exists(Stamp) && File.ReadAllText(Stamp) == Version && File.Exists(OutPath)) return;
        File.WriteAllText(Stamp, Version);
        Build();
    }

    [MenuItem("BarCrawl/Build NPC Prefabs")]
    public static void Build()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
        if (model == null) { Debug.LogWarning($"NpcSetup: no model at {ModelPath}"); return; }

        if (!AssetDatabase.IsValidFolder(OutDir)) AssetDatabase.CreateFolder("Assets/Resources", "NPC");
        // A linked instance, so the saved prefab is a variant of the model and follows re-exports.
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        try
        {
            go.name = "Bartender";
            var anim = go.GetComponent<Animator>();
            if (anim == null) anim = go.AddComponent<Animator>();
            foreach (var a in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
                if (a is Avatar av) { anim.avatar = av; break; }
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            var outfit = anim.GetComponent<CharacterOutfit>() ?? anim.gameObject.AddComponent<CharacterOutfit>();
            var so = new SerializedObject(outfit);
            so.FindProperty("seedFromOwner").boolValue = false;
            so.FindProperty("seed").intValue = OutfitSeed;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (go.GetComponent<BartenderNPC>() == null) go.AddComponent<BartenderNPC>();
            PrefabUtility.SaveAsPrefabAsset(go, OutPath);
            Debug.Log($"NpcSetup: built {OutPath}");
        }
        finally { Object.DestroyImmediate(go); }
    }
}
