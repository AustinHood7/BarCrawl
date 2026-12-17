using System.Linq;
using UnityEditor;
using UnityEngine;
using Binding = CityPropLibrary.Binding;
using Entry = CityPropLibrary.Entry;

public static class CityPropTests
{
    [MenuItem("BarCrawl/Test/Asset Pipeline Preflight")]
    public static void Preflight()
    {
        Check(!EditorApplication.isPlayingOrWillChangePlaymode, "Run in Edit Mode");
        Run();
        const string folder = "Assets/Art/CityProps";
        Check(AssetDatabase.IsValidFolder(folder), "Missing authored import folder");
        var guid = AssetDatabase.CreateFolder(folder, "Preflight_" + System.Guid.NewGuid().ToString("N"));
        var dir = AssetDatabase.GUIDToAssetPath(guid);
        Check(dir.StartsWith(folder + "/Preflight_"), "Missing scratch directory");
        var library = Resources.Load<CityPropLibrary>(CityPropLibrary.Path);
        var props = library.props;
        var shared = library.shared;
        var root = new GameObject("Preflight") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            string modelPath = dir + "/Stool.fbx", mapPath = dir + "/Paint.png";
            System.IO.File.Copy("Assets/Resources/CityProps/Interior/Int_Stool.fbx", modelPath);
            System.IO.File.Copy("Assets/Resources/CityProps/Textures/Tex_WoodFloor.png", mapPath);
            AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(mapPath, ImportAssetOptions.ForceSynchronousImport);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var map = AssetDatabase.LoadAssetAtPath<Texture2D>(mapPath);
            Check(model && map, "FBX or base color import");
            var source = Object.Instantiate(model);
            source.transform.SetParent(root.transform, false);
            var mesh = source.GetComponentInChildren<MeshFilter>().sharedMesh;
            Check(mesh.isReadable && mesh.vertexCount > 0, "Read/Write disabled or empty FBX");
            var mat = CityPropImporter.MakePainted(map);
            foreach (var renderer in source.GetComponentsInChildren<MeshRenderer>())
                renderer.sharedMaterials = renderer.sharedMaterials.Select(_ => mat).ToArray();
            var prefab = PrefabUtility.SaveAsPrefabAsset(source, dir + "/Stool.prefab");
            Check(prefab && mat.shader.isSupported, "Prefab save or URP material");
            Object.DestroyImmediate(source);
            library.props = new[] { new Entry { key = "Interior/Int_Stool", prefab = prefab } };
            library.shared = new Binding[0];
            var gen = root.AddComponent<CityGenerator>();
            var so = new SerializedObject(gen);
            so.FindProperty("hideObjectNames").arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
            gen.Generate(12345, 0, 7);
            var batch = gen.MeetingOrderPoint.root.GetComponentsInChildren<MeshRenderer>()
                .Single(r => r.sharedMaterial == mat);
            var combined = batch.GetComponent<MeshFilter>().sharedMesh;
            Check(combined.vertexCount > mesh.vertexCount && batch.sharedMaterial.GetTexture("_BaseMap") == map,
                "Batched stool lost geometry or texture");
            var uv = combined.uv;
            Check(uv.Length == combined.vertexCount && uv.Any(v => v != uv[0]), "Missing or flat UVs");
        }
        finally
        {
            library.props = props;
            library.shared = shared;
            // Edit-mode generators don't reliably receive OnDestroy. Their city is a separate root.
            if (root.TryGetComponent<CityGenerator>(out var generator)) generator.Clear();
            Object.DestroyImmediate(root);
            Check(AssetDatabase.DeleteAsset(dir), "Scratch cleanup failed");
        }
        Debug.Log("Asset pipeline preflight passed: FBX, texture, URP, prefab, city batch, UVs and cleanup");
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new System.InvalidOperationException("City prop test: " + message);
    }

    [MenuItem("BarCrawl/Test/City Prop Materials")]
    public static void Run()
    {
        Check(!EditorApplication.isPlayingOrWillChangePlaymode, "Run in Edit Mode");
        var library = Resources.Load<CityPropLibrary>(CityPropLibrary.Path);
        Check(library != null, "Missing city prop library");
        var originalProps = library.props;
        var originalShared = library.shared;
        var root = new GameObject("Material test") { hideFlags = HideFlags.HideAndDontSave };
        var fixture = new GameObject("Fixture") { hideFlags = HideFlags.DontSave };
        var paint = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "TestPaint" };
        var chrome = new Material(paint) { name = "TestChrome" };
        var metal = new Material(paint) { name = "TestShared" };
        try
        {
            var texture = Resources.Load<Texture2D>("CityProps/Textures/Tex_WoodFloor");
            Check(texture != null, "Missing reference texture");
            paint.mainTexture = texture;
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            Check(cube != null, "Missing fixture mesh");
            foreach (var material in new[] { paint, chrome })
            {
                var child = new GameObject(material.name);
                child.transform.SetParent(fixture.transform, false);
                child.transform.localPosition = material == paint ? Vector3.up : Vector3.zero;
                child.AddComponent<MeshFilter>().sharedMesh = cube;
                child.AddComponent<MeshRenderer>().sharedMaterial = material;
            }

            // Temporary rules in memory only. Restore the original arrays even on failure.
            var stool = new Entry { key = "Interior/Int_Stool", prefab = fixture };
            library.props = new[] { stool };
            library.shared = new[] { new Binding { slot = chrome.name, material = metal } };
            var legacy = CityPropLibrary.Load("Car");
            Check(legacy.Resolve(paint, paint.name, _ => chrome) == chrome, "Procedural fallback");
            var prop = CityPropLibrary.Load(stool.key);
            stool.overrides = new[] { new Binding { slot = chrome.name, material = paint } };
            Check(prop.Resolve(chrome, chrome.name, _ => null) == paint, "Local override");
            stool.proceduralSlots = new[] { chrome.name };
            Check(prop.Resolve(chrome, chrome.name, _ => chrome) == chrome, "Procedural override");
            stool.proceduralSlots = new string[0];
            stool.overrides = new Binding[0];

            var gen = root.AddComponent<CityGenerator>();
            var so = new SerializedObject(gen);
            so.FindProperty("hideObjectNames").arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
            gen.Generate(12345, 0, 7);
            var order = gen.MeetingOrderPoint.position;
            var city = gen.MeetingOrderPoint.root;
            var bars = gen.Bars.Select(b => b.transform.position).ToArray();
            var renderers = city.GetComponentsInChildren<MeshRenderer>();
            int count = 0;
            foreach (var mat in new[] { paint, metal })
            {
                var batch = renderers.Single(r => r.sharedMaterial == mat);
                var mesh = batch.GetComponent<MeshFilter>().sharedMesh;
                Check(mesh.vertexCount > cube.vertexCount, "No repeated geometry batched");
                if (count == 0) count = mesh.vertexCount / cube.vertexCount;
                Check(mesh.vertexCount == count * cube.vertexCount, "Missing child mesh");
            }
            int capsules = city.GetComponentsInChildren<CapsuleCollider>().Length;
            fixture.AddComponent<BoxCollider>();
            stool.ownsCollision = true;
            gen.Generate(12345, 0, 7);
            city = gen.MeetingOrderPoint.root;
            var copies = city.GetComponentsInChildren<MeshRenderer>().Where(r => r.sharedMaterial == paint).ToArray();
            Check(copies.Length == count && copies.All(r => r.GetComponentInParent<BoxCollider>() != null),
                "Individual prefab hierarchy or authored collision");
            Check(city.GetComponentsInChildren<CapsuleCollider>().Length == capsules - count, "Duplicate stool collisions");
            Check(city.GetComponentsInChildren<MeshRenderer>().Count(r => r.sharedMaterial == metal) == count, "Shared material on instances");
            Check(order == gen.MeetingOrderPoint.position && bars.SequenceEqual(gen.Bars.Select(b => b.transform.position)), "Layout drift");
            gen.Clear();
            Check(paint != null && paint.mainTexture == texture && metal != null, "Authored materials lost on reroll");
            Debug.Log($"City prop tests passed: {count} two-mesh stools, two material batches, individual collision, same layout");
        }
        finally
        {
            library.props = originalProps;
            library.shared = originalShared;
            if (root.TryGetComponent<CityGenerator>(out var generator)) generator.Clear();
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(fixture);
            Object.DestroyImmediate(paint);
            Object.DestroyImmediate(chrome);
            Object.DestroyImmediate(metal);
        }
    }
}
