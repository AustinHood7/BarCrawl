using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps only the nearest city lights on (street lamps, park lamps, bar lights, car headlights) so a
/// denser city doesn't pay for a hundred-plus realtime lights. Lights past <see cref="maxDistance"/>,
/// or beyond the nearest <see cref="maxLights"/>, fade out; the bulbs' emissive materials still glow,
/// and the fog hides the rest. Lights behind the camera count as farther away.
///
/// Local and per machine: it only toggles rendering, so there is nothing to sync. Play mode only:
/// <see cref="Register"/> does nothing in edit mode (the city previews keep every light).
/// </summary>
public class CityLightCuller : MonoBehaviour
{
    [SerializeField] private int maxLights = 48;
    [SerializeField] private float maxDistance = 70f;
    [SerializeField] private float behindPenalty = 2.2f;   // distance² multiplier for lights behind the camera
    [SerializeField] private float fadeTime = 0.45f;
    [SerializeField] private float interval = 0.2f;

    class Entry { public Light light; public float baseIntensity, weight, scale = 1f, power = 1f; public bool want, dirty, mains; public float key; }

    static CityLightCuller _instance;
    readonly List<Entry> _entries = new();
    readonly Dictionary<Light, Entry> _byLight = new();
    readonly List<Entry> _sorted = new();
    float _next;

    public static int Count => _instance != null ? _instance._entries.Count : 0;
    public static int Active { get; private set; }

    /// <param name="mains">On the town's electricity (<see cref="CityPower"/>). Car lights and things that shine by themselves aren't: they follow <see cref="CityPower.Battery"/>.</param>
    public static void Register(Light l, bool mains = true)
    {
        if (l == null || !Application.isPlaying) return;
        if (_instance == null) _instance = new GameObject("CityLightCuller").AddComponent<CityLightCuller>();
        if (_instance._byLight.ContainsKey(l)) return;
        var e = new Entry { light = l, baseIntensity = l.intensity, weight = 0f, want = false, mains = mains };
        l.intensity = 0f;
        l.enabled = false;
        _instance._entries.Add(e);
        _instance._byLight[l] = e;
        _instance._next = 0f;   // pick on the next frame, so new lights don't sit dark
    }

    /// <summary>Not on the town's electricity: headlights and such (tests).</summary>
    internal static bool OnBattery(Light l) => l != null && _instance != null && _instance._byLight.TryGetValue(l, out var e) && !e.mains;

    /// <summary>A lamp that flickers (any factor) or has died (0) since the city was built.</summary>
    public static void Scale(Light l, float factor)
    {
        if (l == null || _instance == null || !_instance._byLight.TryGetValue(l, out var e)) return;
        e.scale = factor;
        e.dirty = true;
    }

    public static void RegisterAll(Transform root)
    {
        if (root == null || !Application.isPlaying) return;
        foreach (var l in root.GetComponentsInChildren<Light>(true)) Register(l);
    }

    void OnDestroy() { if (_instance == this) _instance = null; }

    void Update()
    {
        var cam = Camera.main;
        if (cam == null) return;
        if (Time.unscaledTime >= _next)
        {
            _next = Time.unscaledTime + interval;
            Pick(cam.transform);
        }
        float step = fadeTime > 0f ? Time.unscaledDeltaTime / fadeTime : 1f;
        for (int i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            float target = e.want ? 1f : 0f;
            if (e.mains && e.light != null && (e.power < 1f || !CityPower.Off))
            {
                float power = CityPower.At(e.light.transform.position);
                if (power != e.power) { e.power = power; e.dirty = true; }
            }
            else if (!e.mains && e.power != CityPower.Battery) { e.power = CityPower.Battery; e.dirty = true; }
            if (Mathf.Approximately(e.weight, target) && !e.dirty) continue;
            e.dirty = false;
            e.weight = Mathf.MoveTowards(e.weight, target, step);
            if (e.light == null) continue;
            e.light.intensity = e.baseIntensity * e.weight * e.scale * e.power;
            e.light.enabled = e.weight * e.scale * e.power > 0.001f;
        }
    }

    void Pick(Transform cam)
    {
        Vector3 p = cam.position, fwd = cam.forward;
        float max2 = maxDistance * maxDistance;
        _sorted.Clear();
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            var e = _entries[i];
            if (e.light == null) { _entries.RemoveAt(i); continue; }   // destroyed with its city / car
            Vector3 d = e.light.transform.position - p;
            float k = d.sqrMagnitude;
            if (Vector3.Dot(d, fwd) < 0f) k *= behindPenalty;
            e.key = k;
            e.want = false;
            if (k < max2 && e.scale > 0f && e.power > 0f && e.light.gameObject.activeInHierarchy) _sorted.Add(e);
        }
        if (_byLight.Count != _entries.Count)
        {
            _byLight.Clear();
            foreach (var e in _entries) _byLight[e.light] = e;
        }
        _sorted.Sort((a, b) => a.key.CompareTo(b.key));
        int n = Mathf.Min(maxLights, _sorted.Count);
        for (int i = 0; i < n; i++) _sorted[i].want = true;
        Active = n;
    }
}
