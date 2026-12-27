using System;
using UnityEngine;

/// <summary>Opt-in city replacements. Assets outside Resources can be referenced directly.</summary>
public sealed class CityPropLibrary : ScriptableObject
{
    public const string Path = "CityProps/Library";

    [Serializable]
    public struct Binding
    {
        public string slot;
        public Material material;
    }

    [Serializable]
    public sealed class Entry
    {
        [Tooltip("Relative to CityProps, e.g. Interior/Int_Stool, Street/Crate or Car")]
        public string key;
        [Tooltip("Leave empty to use the original mesh with new material rules.")]
        public GameObject prefab;
        [Tooltip("Keep the hierarchy, components and renderer settings. Never static batch.")]
        public bool individual;
        [Tooltip("Use this prefab's own collision instead of generated static prop collision.")]
        public bool ownsCollision;
        [Tooltip("Only these slots still use procedural city materials, e.g. Paint, TailLight or Glass.")]
        public string[] proceduralSlots = Array.Empty<string>();
        public Binding[] overrides = Array.Empty<Binding>();
    }

    public Binding[] shared = Array.Empty<Binding>();
    public Entry[] props = Array.Empty<Entry>();

    static Material Find(Binding[] bindings, string slot)
    {
        foreach (var b in bindings)
            if (b.slot == slot && b.material != null) return b.material;
        return null;
    }

    public sealed class Prop
    {
        public readonly GameObject prefab;
        readonly Entry entry;
        readonly CityPropLibrary library;
        public bool Authored => entry != null;
        public bool Individual { get; }
        public bool OwnsCollision { get; }

        internal Prop(GameObject model, CityPropLibrary source, Entry rule)
        {
            prefab = model;
            library = source;
            entry = rule;
            if (rule == null) return;
            OwnsCollision = rule.ownsCollision && model.GetComponentInChildren<Collider>(true) != null;
            Individual = rule.individual || OwnsCollision ||
                model.GetComponentInChildren<Behaviour>(true) != null ||
                model.GetComponentInChildren<Rigidbody>(true) != null ||
                model.GetComponentInChildren<Collider>(true) != null ||
                model.GetComponentInChildren<SkinnedMeshRenderer>(true) != null;
            foreach (var f in model.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null && !f.sharedMesh.isReadable) Individual = true;
        }

        public bool Procedural(string slot) => entry == null || Array.IndexOf(entry.proceduralSlots, slot) >= 0;

        public Material Resolve(Material original, string slot, Func<string, Material> procedural)
        {
            var painted = PaintedLook.Slot(slot);   // models that carry their own paint
            if (painted != null) return painted;
            if (Procedural(slot)) return procedural(slot) ?? original;
            return Find(entry.overrides, slot) ?? Find(library.shared, slot) ?? original;
        }

        public void Apply(Renderer renderer, Func<string, Material> procedural)
        {
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
                materials[i] = Resolve(materials[i], Slot(materials[i]), procedural);
            renderer.sharedMaterials = materials;
        }
    }

    public static string Slot(Material material) =>
        material != null ? material.name.Replace(" (Instance)", "") : "";

    public static Prop Load(string key, string folder = "CityProps")
    {
        var library = Resources.Load<CityPropLibrary>(folder + "/Library");
        Entry rule = library != null ? Array.Find(library.props, e => e != null && e.key == key) : null;
        var model = rule?.prefab;
        if (model == null && folder == "CityProps" && PaintedLook.Available)
        {
            // The hand-painted models (ArtSource/PaintedWorld) replace older ones of the same name.
            string name = key.Substring(key.LastIndexOf('/') + 1);
            model = Resources.Load<GameObject>("CityProps/Painted/" + name);
            if (model == null) model = Resources.Load<GameObject>("CityProps/Facade/" + name);
        }
        if (model == null) model = Resources.Load<GameObject>(folder + "/" + key);
        return model == null ? null : new Prop(model, library, rule);
    }
}
