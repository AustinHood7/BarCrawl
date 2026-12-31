using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Contact sheets of the crowd, posed on the game's own animations: Logs/crowd_*.png.
/// native = the four untouched models, street = what the city really spawns, then one sheet per wardrobe slot.
/// </summary>
public static class CrowdLineup
{
    static readonly string[] Models = { "Frat21", "Denim", "Bomber", "Regular" };
    static Scene scene;
    static Camera cam;
    static readonly List<Object> trash = new();

    [MenuItem("BarCrawl/Test/Crowd Lineup")]
    static void Run()
    {
        if (EditorApplication.isPlaying) return;
        scene = EditorSceneManager.NewPreviewScene();
        try
        {
            cam = Node("Camera").AddComponent<Camera>();
            cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            cam.scene = scene;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.34f, .35f, .4f);
            cam.orthographic = true;
            cam.nearClipPlane = .02f; cam.farClipPlane = 12f;
            Lamp(new Vector3(35, 155, 0), 1.7f, new Color(1, .93f, .84f));
            Lamp(new Vector3(10, 225, 0), .8f, new Color(.8f, .86f, 1));
            Lamp(new Vector3(20, 20, 0), 1.2f, new Color(1, .85f, .7f));

            Sheet("native", 4, i => (Models[i], null, 0));
            // Bodies in their own clothes next to the two they are measured against, then each one as the street dresses it.
            Sheet("cast", 5, i => (i < 3 ? NewCastSetup.Names[i] : i == 3 ? "Regular" : "Bartender", null, 0));
            foreach (string body in NewCastSetup.Names) Sheet("cast_" + body, 8, i => (body, null, 2000 + i * 977));
            for (int s = 0; s < 3; s++)
            {
                int k = s * 8;
                Sheet("street" + s, 8, i => (Pick(k + i), null, 1000 + (k + i) * 977));
            }
            foreach (var (name, slot, count) in new[] { ("hat", AppearanceSlot.Hat, 6), ("hair", AppearanceSlot.Hair, 8), ("glasses", AppearanceSlot.Glasses, 4),
                ("collar", AppearanceSlot.Accessory, 2), ("top", AppearanceSlot.Jacket, 3), ("bottom", AppearanceSlot.Bottom, 3), ("shoes", AppearanceSlot.Shoes, 3), ("build", AppearanceSlot.Body, 3), ("face", AppearanceSlot.Face, 3), ("skin", AppearanceSlot.Skin, 6) })
                for (int m = 0; m < 4; m++)
                {
                    int model = m;
                    Sheet($"{name}_{Models[m]}", count, i =>
                    {
                        var a = new PlayerAppearance { valid = true };
                        a.Set(slot, (byte)(i + 1));
                        return (Models[model], a, 0);
                    });
                }
            Debug.Log("CrowdLineup: done");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    // The same choice as PedestrianSystem.Spawn, roughly.
    static string Pick(int i) => i % 5 == 4 ? "Regular" : NewCastSetup.Names[i % 3];

    static GameObject Node(string label)
    {
        var go = new GameObject(label);
        SceneManager.MoveGameObjectToScene(go, scene);
        return go;
    }
    static void Lamp(Vector3 euler, float power, Color color)
    {
        var l = Node("Light").AddComponent<Light>();
        l.type = LightType.Directional; l.transform.rotation = Quaternion.Euler(euler); l.intensity = power; l.color = color;
    }

    /// <summary>Top row front, middle row three quarter back, bottom row heads (front and side).</summary>
    static void Sheet(string name, int count, Func<int, (string model, PlayerAppearance? look, int seed)> pick)
    {
        const int W = 300, H = 480, F = 300;
        var sheet = new Texture2D(W * count, H * 2 + F * 2, TextureFormat.RGB24, false);
        for (int i = 0; i < count; i++)
        {
            var (model, look, seed) = pick(i);
            string path = model == "Frat21" ? "Assets/Characters/Frat21/Frat21.prefab" : $"Assets/Resources/NPC/{model}.prefab";
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), scene);
            var anim = go.GetComponentInChildren<Animator>();
            if (look.HasValue) PaintedOutfit.Attach(anim)?.Apply(look.Value);
            else if (seed != 0) PaintedOutfit.DressCrowd(anim, seed);
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.SetFloat("Drunk", .1f);
            anim.SetFloat("Speed", 0f);
            anim.Play("Locomotion", 0, .2f);
            anim.Update(0f);
            Freeze(go);
            Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
            Shot(sheet, i * W, H + F * 2, W, H, new Vector3(go.transform.position.x, .95f, 0), 0, 2.05f);
            Shot(sheet, i * W, F * 2, W, H, new Vector3(go.transform.position.x, .95f, 0), 140, 2.05f);
            Vector3 face = head.position + Vector3.up * .08f;
            Shot(sheet, i * W, F, W, F, face, 20, .62f);
            Shot(sheet, i * W, 0, W, F, face, 95, .62f);
            Object.DestroyImmediate(go);
            foreach (var o in trash) Object.DestroyImmediate(o);
            trash.Clear();
        }
        sheet.Apply();
        File.WriteAllBytes($"Logs/crowd_{name}.png", sheet.EncodeToPNG());
        Object.DestroyImmediate(sheet);
    }

    /// <summary>A preview scene doesn't skin on its own: swap every layer for its baked pose.</summary>
    static void Freeze(GameObject go)
    {
        var block = new MaterialPropertyBlock();
        foreach (var layer in go.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var mesh = new Mesh();
            trash.Add(mesh);
            layer.BakeMesh(mesh, true);
            var copy = Node("Baked");
            copy.transform.SetParent(layer.transform, false);
            copy.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = copy.AddComponent<MeshRenderer>();
            r.sharedMaterials = layer.sharedMaterials;
            layer.GetPropertyBlock(block, 0);
            r.SetPropertyBlock(block, 0);
            layer.enabled = false;
        }
    }

    static void Shot(Texture2D sheet, int x, int y, int w, int h, Vector3 at, float yaw, float span)
    {
        cam.orthographicSize = span / 2;
        cam.transform.rotation = Quaternion.Euler(4, 180 + yaw, 0);
        cam.transform.position = at - cam.transform.forward * 4;
        var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
        var prev = RenderTexture.active;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        sheet.ReadPixels(new Rect(0, 0, w, h), x, y);
        cam.targetTexture = null;
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
    }
}
