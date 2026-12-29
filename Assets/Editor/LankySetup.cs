using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// BarCrawl > Character > Swap In Frat21 / Swap In Lanky changes Player.prefab's
/// Character child. Both use a Humanoid avatar, the existing controller and FootPlacement.
/// Only Lanky supports CharacterOutfit. A reload refreshes Lanky assets without changing players.
///
/// Preview: renders Logs/lanky_lineup.png (outfits, retargeted Mixamo clips) and
/// Logs/lanky_walk.png (the walk cycle from the side).
///
/// Preview and animation setup run once per Version after a reload or on leaving Play mode.
/// </summary>
[InitializeOnLoad]
public static class LankySetup
{
    const string Version = "6"; // 4: Man/Woman bodies, modular clothes, face atlas material; 5: bigger face, face close-ups
    const string ModelPath = LankyImporter.Dir + "Lanky.fbx";
    const string PrefabPath = "Assets/Prefabs/Player.prefab";
    const string ControllerPath = "Assets/Characters/Mixamo/PlayerCharacter.controller";
    const string MixamoDir = "Assets/Characters/Mixamo/Animations/";
    const string FaceTexPath = LankyImporter.Dir + "Textures/FaceAtlas.png";
    const string FaceMatPath = LankyImporter.Dir + "Face.mat";

    static LankySetup()
    {
        EditorApplication.delayCall += AutoRun;
        EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += AutoRun; };
    }

    static void AutoRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        const string stamp = "Library/LankySetup.version";
        if (File.Exists(stamp) && File.ReadAllText(stamp) == Version) return;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) == null) return;
        File.WriteAllText(stamp, Version);
        EnsureFaceMaterial();
        // Model choice belongs to the checked-in player prefab, even on first import.
        Preview();
        CharacterAnimationSetup.Menu(); // re-measure with the Lanky walk, whichever setup ran first
    }

    static Avatar LankyAvatar() => AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();

    public static AnimationClip LankyClip(string name) =>
        AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>().FirstOrDefault(c => c.name == name);

    [MenuItem("BarCrawl/Character/Swap In Lanky")]
    public static void Swap()
    {
        var log = new StringBuilder("LankySetup\n");
        try { DoSwap(log); }
        catch (System.Exception e) { log.AppendLine("FAILED: " + e); }
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/LankySetup.txt", log.ToString());
        Debug.Log(log.ToString());
    }

    [MenuItem("BarCrawl/Character/Swap In Frat21")]
    public static void SwapFrat21() => SwapPainted("Assets/Characters/Frat21/Frat21.prefab");

    /// <summary>The body every player gets. It keeps its own clothes (FixedOutfit); build it with BarCrawl/Art/Build New Cast.</summary>
    [MenuItem("BarCrawl/Character/Swap In Jock")]
    public static void SwapJock() => SwapPainted(NewCastSetup.Art + "/Jock.prefab");

    static void SwapPainted(string path)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var avatar = model != null ? model.GetComponent<Animator>()?.avatar : null;
        if (avatar == null || !avatar.isHuman || !avatar.isValid)
            throw new System.InvalidOperationException(path + " needs a valid Humanoid avatar");
        var log = new StringBuilder();
        Install(log, model, avatar, false);
        Debug.Log(log.ToString());
    }

    static void DoSwap(StringBuilder log)
    {
        // The FBX may have been imported before LankyImporter compiled: make sure it's Humanoid.
        if (AssetImporter.GetAtPath(ModelPath) is ModelImporter mi && mi.animationType != ModelImporterAnimationType.Human)
        {
            log.AppendLine("Reimporting Lanky.fbx as Humanoid.");
            AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceUpdate);
        }
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var avatar = LankyAvatar();
        if (model == null || avatar == null) { log.AppendLine("!! Lanky.fbx or its avatar is missing."); return; }
        log.AppendLine($"Avatar: valid={avatar.isValid} human={avatar.isHuman}");
        var imp = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
        foreach (var hb in imp.humanDescription.human) log.AppendLine($"  {hb.humanName,-22} <- {hb.boneName}");
        foreach (var c in AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>())
            if (!c.name.StartsWith("__preview")) log.AppendLine($"  clip {c.name}: {c.length:F2}s loop={c.isLooping} human={c.isHumanMotion}");
        if (!avatar.isValid || !avatar.isHuman) { log.AppendLine("!! Avatar is not a valid humanoid; Player.prefab left unchanged."); return; }

        Install(log, model, avatar, true);
    }

    static void Install(StringBuilder log, GameObject model, Avatar avatar, bool modular)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Exit Play Mode before swapping");
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var old = root.transform.Find("Character");
            var oldAnim = old != null ? old.GetComponent<Animator>() : null;
            if (old != null && PrefabUtility.GetCorrespondingObjectFromSource(old.gameObject) == model)
            {
                // Already swapped: refresh settings in place (no instantiate / destroy).
                var cur = old.GetComponent<Animator>() ?? old.gameObject.AddComponent<Animator>();
                cur.avatar = avatar;
                cur.applyRootMotion = false;
                if (cur.runtimeAnimatorController == null) cur.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
                if (old.GetComponent<FootPlacement>() == null) old.gameObject.AddComponent<FootPlacement>();
                if (modular && old.GetComponent<CharacterOutfit>() == null) old.gameObject.AddComponent<CharacterOutfit>();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                log.AppendLine($"Player.prefab already uses {model.name}; settings refreshed in place.");
                return;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            go.name = "Character";
            if (old != null)
            {
                go.transform.SetSiblingIndex(old.GetSiblingIndex());
                go.transform.localPosition = old.localPosition;
                go.transform.localRotation = old.localRotation;
                log.AppendLine($"Old Character at {old.localPosition} rot {old.localEulerAngles} scale {old.localScale} (new scale 1)");
            }
            go.transform.localScale = Vector3.one;

            var an = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
            an.runtimeAnimatorController = oldAnim != null && oldAnim.runtimeAnimatorController != null
                ? oldAnim.runtimeAnimatorController
                : AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            an.avatar = avatar;
            an.applyRootMotion = false;
            if (oldAnim != null) { an.cullingMode = oldAnim.cullingMode; an.updateMode = oldAnim.updateMode; }

            if (old != null)
            {
                foreach (var comp in old.GetComponents<Component>())
                {
                    if (comp is Transform || comp is Animator || comp is CharacterOutfit || comp is FixedOutfit || comp == null) continue;
                    if (go.GetComponent(comp.GetType()) != null) continue;
                    UnityEditorInternal.ComponentUtility.CopyComponent(comp);
                    UnityEditorInternal.ComponentUtility.PasteComponentAsNew(go);
                    log.AppendLine($"Copied {comp.GetType().Name}");
                }
            }
            if (go.GetComponent<FootPlacement>() == null) go.AddComponent<FootPlacement>();
            if (modular && go.GetComponent<CharacterOutfit>() == null) go.AddComponent<CharacterOutfit>();
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = false;

            // Repoint any reference to the old Animator / Character transform.
            foreach (var comp in root.GetComponentsInChildren<Component>(true))
            {
                // Never Transforms: rewriting a parent's m_Children links the new model twice and corrupts the hierarchy (then the save crashes).
                if (comp == null || comp is Transform || comp.transform.IsChildOf(go.transform) || (old != null && comp.transform.IsChildOf(old))) continue;
                var so = new SerializedObject(comp);
                var it = so.GetIterator();
                bool changed = false;
                while (it.Next(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference || it.objectReferenceValue == null) continue;
                    var o = it.objectReferenceValue;
                    if (oldAnim != null && o == oldAnim) { it.objectReferenceValue = an; changed = true; log.AppendLine($"Repointed {comp.GetType().Name}.{it.propertyPath} -> Animator"); }
                    else if (old != null && o == old) { it.objectReferenceValue = go.transform; changed = true; log.AppendLine($"Repointed {comp.GetType().Name}.{it.propertyPath} -> Character"); }
                    else if (old != null && o is Component oc && oc.transform.IsChildOf(old)) log.AppendLine($"!! {comp.GetType().Name}.{it.propertyPath} pointed into the old model ({oc.name}); now missing");
                }
                if (changed) so.ApplyModifiedPropertiesWithoutUndo();
            }

            if (old != null)
            {
                // Destroying an active nested prefab instance inside prefab contents asserts and
                // then crashes SaveAsPrefabAsset (seen in 6000.2): deactivate and unpack it first.
                old.gameObject.SetActive(false);
                if (PrefabUtility.IsOutermostPrefabInstanceRoot(old.gameObject))
                    PrefabUtility.UnpackPrefabInstance(old.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                Object.DestroyImmediate(old.gameObject);
            }
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            log.AppendLine($"Player.prefab: Character = {model.name}");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    /// <summary>
    /// Face.mat: URP Lit, alpha-clipped FaceAtlas.png, matte; remapped onto the FBX's "Face" material slot so
    /// every instance (players, bartender, previews) uses it. CharacterOutfit scrolls _BaseMap_ST per renderer.
    /// </summary>
    [MenuItem("BarCrawl/Character/Rebuild Face Material")]
    public static void EnsureFaceMaterial()
    {
        AssetDatabase.ImportAsset(FaceTexPath, ImportAssetOptions.ForceUpdate);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(FaceTexPath);
        if (tex == null) { Debug.LogWarning("LankySetup: " + FaceTexPath + " missing (run ArtSource/character.py)."); return; }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(FaceMatPath);
        if (mat == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) { Debug.LogWarning("LankySetup: URP Lit shader not found."); return; }
            mat = new Material(shader) { name = "Face" };
            AssetDatabase.CreateAsset(mat, FaceMatPath);
        }
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Surface", 0f);
        mat.SetFloat("_AlphaClip", 1f);
        mat.SetFloat("_Cutoff", 0.5f);
        mat.SetFloat("_Smoothness", 0.1f);
        mat.SetFloat("_Metallic", 0f);
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.renderQueue = (int)RenderQueue.AlphaTest;
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();

        if (AssetImporter.GetAtPath(ModelPath) is ModelImporter mi)
        {
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), "Face");
            var cur = mi.GetExternalObjectMap().TryGetValue(id, out var o) ? o : null;
            if (cur != mat)
            {
                mi.AddRemap(id, mat);
                mi.SaveAndReimport();
            }
        }
    }

    // ─────────────────────────── preview ───────────────────────────

    [MenuItem("BarCrawl/Character/Preview Lanky")]
    public static void Preview()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var avatar = LankyAvatar();
        if (model == null || avatar == null) return;
        var origin = new Vector3(0f, -1000f, 0f);
        var temp = new GameObject("LankyPreview (temp)") { hideFlags = HideFlags.HideAndDontSave };
        temp.transform.position = origin;
        try
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.hideFlags = HideFlags.HideAndDontSave;
            floor.transform.SetParent(temp.transform, false);
            floor.transform.localScale = new Vector3(3f, 1f, 3f);
            AddLight(temp.transform, new Vector3(50f, 150f, 0f), 1.3f, new Color(1f, 0.95f, 0.88f));
            AddLight(temp.transform, new Vector3(20f, -40f, 0f), 0.5f, new Color(0.7f, 0.8f, 1f));

            var walk = LankyClip("Walk");
            AnimationClip Mixamo(string f) => AssetDatabase.LoadAllAssetsAtPath(MixamoDir + f).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
            var lineup = new (AnimationClip clip, float t)[]
            {
                (walk, 0.1f), (Mixamo("Run.fbx"), 0.3f), (Mixamo("Drunk Run Forward.fbx"), 0.4f),
                (Mixamo("Mutant Punch.fbx"), 0.5f), (walk, 0.6f),
            };
            var chars = new GameObject[lineup.Length];
            for (int i = 0; i < lineup.Length; i++)
            {
                var c = Spawn(model, avatar, temp.transform, new Vector3((i - 2) * 1.1f, 0f, 0f), 20f, i, i % 2); // model faces +Z, camera is on +Z
                if (lineup[i].clip != null) lineup[i].clip.SampleAnimation(c, lineup[i].clip.length * lineup[i].t);
                chars[i] = c;
            }
            Shot("lanky_lineup", origin + new Vector3(0f, 1.3f, 6.2f), origin + new Vector3(0f, 1.0f, 0f), 50f);
            foreach (var c in chars) Object.DestroyImmediate(c);

            // Faces: the four expressions on each body, close up (camera on +Z: screen right is -X).
            for (int body = 0; body < 2; body++)
            {
                var faces = new GameObject[4];
                for (int i = 0; i < 4; i++)
                {
                    var c = Spawn(model, avatar, temp.transform, new Vector3((1.5f - i) * 0.42f, 0f, 0f), 0f, 10 + i + 4 * body, body);
                    c.GetComponent<CharacterOutfit>().SetFaceOverride((CharacterOutfit.Face)i);
                    if (walk != null) walk.SampleAnimation(c, 0f);
                    faces[i] = c;
                }
                Shot(body == 0 ? "lanky_faces_man" : "lanky_faces_woman", origin + new Vector3(0f, 1.66f, 1.55f), origin + new Vector3(0f, 1.6f, 0f), 45f);
                foreach (var c in faces) Object.DestroyImmediate(c);
            }

            if (walk != null)
            {
                for (int i = 0; i < 6; i++)
                {
                    var c = Spawn(model, avatar, temp.transform, new Vector3(0f, 0f, (i - 2.5f) * 1.0f), 0f, 5 + i, i % 2);
                    walk.SampleAnimation(c, walk.length * i / 6f);
                }
                Shot("lanky_walk", origin + new Vector3(-7f, 1.1f, 0f), origin + new Vector3(0f, 0.95f, 0f), 50f);
            }
        }
        finally { Object.DestroyImmediate(temp); }
    }

    static GameObject Spawn(GameObject model, Avatar avatar, Transform parent, Vector3 pos, float yaw, int seed, int body)
    {
        var c = Object.Instantiate(model, parent);
        c.hideFlags = HideFlags.HideAndDontSave;
        c.transform.localPosition = pos;
        c.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        var an = c.GetComponent<Animator>() ?? c.AddComponent<Animator>();
        an.avatar = avatar;
        an.applyRootMotion = false;
        var outfit = c.AddComponent<CharacterOutfit>();
        var look = PlayerAppearance.Random(seed * 131 + 7);
        look.body = (byte)body;
        outfit.Apply(look);
        return c;
    }
    static void AddLight(Transform parent, Vector3 euler, float intensity, Color color)
    {
        var go = new GameObject("PreviewLight") { hideFlags = HideFlags.HideAndDontSave };
        go.transform.SetParent(parent, false);
        go.transform.rotation = Quaternion.Euler(euler);
        var l = go.AddComponent<Light>();
        l.type = LightType.Directional;
        l.intensity = intensity;
        l.color = color;
        l.shadows = LightShadows.Soft;
    }

    static void Shot(string file, Vector3 eye, Vector3 target, float fov)
    {
        const int W = 1400, H = 800;
        var go = new GameObject("SnapshotCam") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 50f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.18f, 0.19f, 0.22f);
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        try
        {
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            File.WriteAllBytes($"Logs/{file}.png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
        finally
        {
            RenderTexture.active = null;
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
        }
    }
}
