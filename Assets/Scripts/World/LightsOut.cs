using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Core Mode after last call: the lamps die street by street, the far side of town first and home last.
/// How many are out is a function of the shared clock, so every machine and every late joiner sees the same dark streets
/// and nothing is synced. Purely what it looks like. Rebuilt with each city. Added to Managers by NightManager.
/// </summary>
public sealed class LightsOut : MonoBehaviour
{
    class Lamp { public Light light; public Transform home; public Renderer[] parts; public GameObject cone; public float at; public bool dying, dead; }

    /// <summary>The last lamp goes this much of the way from last call to sunrise.</summary>
    const float Done = .82f, Flicker = .55f;
    readonly List<Lamp> _lamps = new();
    CityLayout _layout;
    int _seed;
    static Material _dead;
    float _dim;

    public int Count => _lamps.Count;
    public int Dead { get; private set; }

    void OnEnable() => CityLayout.Built += OnCity;
    void OnDisable() => CityLayout.Built -= OnCity;
    void OnCity(CityLayout layout) { _layout = layout; _seed = 0; _lamps.Clear(); Dead = 0; _dim = 0f; }

    void Collect(CityGenerator city)
    {
        _seed = city.Seed;
        _lamps.Clear();
        Dead = 0;
        if (city.Home == null || _layout == null || _layout.root == null) return;
        foreach (var l in _layout.root.GetComponentsInChildren<Light>(true))
        {
            if (l.name is not ("LampLight" or "ParkLampLight")) continue;
            Transform unit = l.transform.parent;
            var lamp = new Lamp { light = l };
            var parts = new List<Renderer>();
            Vector3 at = l.transform.position;
            // A park's lamps share a parent with the whole park: only what stands right here.
            foreach (var r in unit.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name == "LampCone") { if ((r.transform.position - at).sqrMagnitude < 1f) lamp.cone = r.gameObject; continue; }
                Vector3 off = r.bounds.center - at;
                off.y = 0f;
                if (off.sqrMagnitude < 9f && r.bounds.size.x < 4f && r.bounds.size.z < 4f && Glows(r)) parts.Add(r);
            }
            lamp.parts = parts.ToArray();
            lamp.at = (at - city.Home.position).magnitude;
            _lamps.Add(lamp);
        }
        _lamps.Sort((a, b) => b.at.CompareTo(a.at));
        // Whole streets together: lamps within a few metres of the same distance go almost at once.
        for (int i = 0; i < _lamps.Count; i++) _lamps[i].at = Done * Mathf.Floor(i / 3f) * 3f / Mathf.Max(1, _lamps.Count) + i % 3 * .004f;
    }

    static bool Glows(Renderer r)
    {
        foreach (var m in r.sharedMaterials) if (m != null && m.IsKeywordEnabled("_EMISSION")) return true;
        return false;
    }

    void Update()
    {
        var night = NightManager.Instance;
        var city = night != null ? night.City : null;
        if (city == null || !city.HasCity || !night.Core) return;
        if (_seed != city.Seed) Collect(city);
        bool cut = night.Night.Twist == Twist.PowerCut;   // nobody ever switched them on
        float late = cut ? 1f : night.CurrentPhase == NightPhase.Run ? Mathf.InverseLerp(night.LastCallMark, 1f, night.RunProgress) : 0f;
        if (late <= 0f) return;
        float target = Mathf.Clamp01(late / Done);
        if (Mathf.Abs(target - _dim) > .02f) { _dim = target; CityLook.Dim(night.Theme, 1f - .42f * _dim); }
        float seconds = night.ReturnLength;
        foreach (var l in _lamps)
        {
            if (l.dead || l.light == null) continue;
            float age = cut ? 99f : (late - l.at) * seconds;
            if (age <= 0f) break;   // sorted: nobody after this one either
            if (age < Flicker)
            {
                l.dying = true;
                CityLightCuller.Scale(l.light, Mathf.PerlinNoise(age * 22f, l.at * 90f) > .5f ? 1.25f : .1f);
                continue;
            }
            l.dead = true;
            Dead++;
            CityLightCuller.Scale(l.light, 0f);
            if (l.cone != null) l.cone.SetActive(false);
            if (_dead == null) _dead = PaintedLook.Make("Dead bulb", new Color(.10f, .10f, .11f), .4f);
            foreach (var r in l.parts)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) if (mats[i] != null && mats[i].IsKeywordEnabled("_EMISSION")) mats[i] = _dead;
                r.sharedMaterials = mats;
            }
            if (l.dying) CombatFX.Thunk(l.light.transform.position);   // not for the ones that were out before you joined
        }
    }
}
