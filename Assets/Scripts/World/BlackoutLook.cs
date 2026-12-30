using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What the blackout looks and sounds like on this machine, all of it from <see cref="NightManager.BlackoutNow"/> and the shared
/// clock: lamps dipping in a slow wave, music running down, the crowd stopping to look the same way, something walking along a
/// roof, then the power going block by block, one lamp that comes back, and the power returning. Nothing here takes the camera
/// or the controls. All flicker stays below three changes a second. Added to Managers by NightManager.
/// </summary>
[DefaultExecutionOrder(-40)]
public sealed class BlackoutLook : MonoBehaviour
{
    /// <summary>How far the light still reaches after each step of the cut (m).</summary>
    static readonly float[] Rings = { 150f, 112f, 84f, 64f, 47f, 32f, 18f, 0f };

    /// <summary>Everybody in the street stands still and looks at this (null = they don't).</summary>
    public static Vector3? Stare { get; private set; }
    public float Radius { get; private set; } = -1f;
    public int Thunks { get; private set; }
    public AlienBody OnRoof { get; private set; }
    public Light LastLamp { get; private set; }

    readonly List<(AudioSource source, float pitch, float volume)> _music = new();
    readonly List<Renderer> _signs = new();
    MaterialPropertyBlock _off;
    BlackoutPhase _was;
    CityLayout _layout;
    int _ring = -1;
    float _nextScan, _nextSpark, _dim = 1f, _left = 1f;
    readonly Dictionary<Light, float> _others = new();   // the moon, and the glow every player has round them
    readonly Dictionary<ReflectionProbe, float> _probes = new();
    Light _eyes;
    bool _dirty;

    void OnEnable() => CityLayout.Built += OnCity;
    void OnDisable() { CityLayout.Built -= OnCity; Restore(); }
    void OnCity(CityLayout layout) { Restore(); _layout = layout; }

    void Update()
    {
        var night = NightManager.Instance;
        var phase = night != null && night.IsSpawned ? night.Blackout : BlackoutPhase.None;
        if (phase == BlackoutPhase.None) { if (_was != BlackoutPhase.None) Restore(); return; }
        bool fresh = _was == BlackoutPhase.None;
        _was = phase; _dirty = true;
        float t = night.BlackoutAge, over = night.BlackoutOver;
        var b = night.BlackoutNow;

        // ── how much of the town has power ──
        float radius = 400f, dip = 0f;
        int ring = -1;
        if (phase == BlackoutPhase.Omens) dip = .72f * Mathf.SmoothStep(0f, 1f, t / 7f);
        else if (phase == BlackoutPhase.Cut) { ring = Mathf.Min(Rings.Length - 1, (int)((t - NightManager.CutAt) / (NightManager.DarkAt - NightManager.CutAt) * Rings.Length)); radius = Rings[ring]; dip = .35f; }
        else if (phase == BlackoutPhase.Returning) { ring = 100 + Mathf.Min(Rings.Length - 1, (int)(over / NightManager.ReturnTakes * Rings.Length)); radius = Rings[Rings.Length - 1 - (ring - 100)] + 14f; }
        else { ring = Rings.Length - 1; radius = 0f; }
        Radius = radius;
        if (ring != _ring)
        {
            _ring = ring;
            if (!fresh && phase is BlackoutPhase.Cut or BlackoutPhase.Returning or BlackoutPhase.Dark) Thud(b.Centre, radius, phase == BlackoutPhase.Returning);
        }

        // ── the last lamp ──
        float lamp = -1f;
        if (phase is BlackoutPhase.Arrival or BlackoutPhase.Hunt && b.Lamp != default)
        {
            float on = t - NightManager.LampAt, dying = Mathf.InverseLerp(NightManager.HuntAt + 1f, NightManager.HuntAt + 5f, t);
            // Comes up buzzing, sags as slowly as breathing, and dies soon after it has walked off.
            lamp = on <= 0f ? 0f : Mathf.Clamp01(on * 2f) * (.62f + .38f * Mathf.PerlinNoise(t * 2.2f, 4f)) * (1f - dying);
            if (dying >= 1f) lamp = 0f;
        }
        CityPower.Set(b.Centre, radius, dip, b.Lamp, lamp);
        ShowLamp(b.Lamp, Mathf.Max(0f, lamp), t);

        // ── air ──
        float dark = phase == BlackoutPhase.Omens ? 0f : phase == BlackoutPhase.Cut ? (t - NightManager.CutAt) / (NightManager.DarkAt - NightManager.CutAt) : phase == BlackoutPhase.Returning ? 1f - over / NightManager.ReturnTakes : 1f;
        var cam = Camera.main;
        if (cam != null && cam.transform.position.y < -25f) dark = 0f;   // at home there's light
        Air(night, Mathf.Clamp01(dark), cam);

        // ── everybody looks the same way ──
        bool hush = phase == BlackoutPhase.Omens && t > 6f || phase is BlackoutPhase.Cut or BlackoutPhase.Dark;
        Stare = hush ? b.RoofA != default ? Vector3.Lerp(b.RoofA, b.RoofB, .5f) + Vector3.up * 1.5f : new Vector3(b.Centre.x + 300f, 20f, b.Centre.z) : null;
        Walker(b, phase, t);

        if (Time.unscaledTime >= _nextScan) { _nextScan = Time.unscaledTime + .25f; Signs(); if (phase != BlackoutPhase.Hunt) Tunes(); }
        Sag(phase, t, over);
    }

    // Sky, moon, fog, what the wet street mirrors, headlights and screens: all of it goes, down to one number. What stays is what
    // you'd see of a street at night a few steps ahead.
    void Air(NightManager night, float dark, Camera cam)
    {
        float left = Mathf.Lerp(1f, night.BlackoutLight, dark);
        CityPower.Dark = dark;
        _left = left;
        // The air keeps a trace more than the streets, so roofs and corners stand out against it as shapes.
        CityLook.Glow = Mathf.Lerp(1f, night.BlackoutLight * 7f, dark);
        if (Mathf.Abs(left - _dim) > .03f || left != _dim && (dark == 0f || dark == 1f)) { _dim = left; CityLook.Dim(night.Theme, left); }
        RenderSettings.reflectionIntensity = left;
        if (Time.unscaledTime >= _nextScan)
        {
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (!_others.ContainsKey(l) && (l.name == "PlayerFillLight" || l.type == LightType.Directional && l.name != "Lightning")) _others[l] = l.intensity;
            foreach (var p in FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None)) if (!_probes.ContainsKey(p)) _probes[p] = p.intensity;
        }
        foreach (var (l, full) in _others) if (l != null) l.intensity = full * (l.type == LightType.Directional ? left : 1f - dark);
        foreach (var (p, full) in _probes) if (p != null) p.intensity = full * left;

        // The few metres you can make out: whoever this screen belongs to, nobody else.
        var me = NetworkPlayer.Local;
        if (me == null || dark <= 0f) { if (_eyes != null) _eyes.enabled = false; return; }
        if (_eyes == null)
        {
            _eyes = new GameObject("Night eyes").AddComponent<Light>();
            _eyes.transform.SetParent(transform, false);
            _eyes.type = LightType.Point; _eyes.color = new Color(.56f, .68f, 1f); _eyes.range = SeenWithin * 1.25f; _eyes.shadows = LightShadows.None;
        }
        _eyes.enabled = true;
        // Snow throws back ten times what a dry road does; without this one is a glare and the other nothing at all.
        Vector3 head = me.transform.position + Vector3.up * 1.2f;
        bool indoors = Physics.Raycast(head, Vector3.up, 6f, ~0, QueryTriggerInteraction.Ignore);
        float need = indoors ? 80f : Mathf.Lerp(230f, 50f, Mathf.Clamp01(Shader.GetGlobalVector("_Weather").y));
        _need = _need <= 0f ? need : Mathf.MoveTowards(_need, need, 150f * Time.deltaTime);
        _eyes.intensity = _need * night.BlackoutLight * dark;
        // Well above your head: from any closer, whatever stands next to you glares.
        _eyes.transform.position = me.transform.position + Vector3.up * 2.8f;
    }

    float _need;

    /// <summary>How far off you can make out more than an outline (m).</summary>
    const float SeenWithin = 8f;

    void Restore()
    {
        _was = BlackoutPhase.None;
        _ring = -1; Radius = -1f; Stare = null;
        CityPower.Clear();
        foreach (var (source, pitch, volume) in _music) if (source != null) { source.pitch = pitch; source.volume = volume; }
        _music.Clear();
        foreach (var r in _signs) if (r != null) r.SetPropertyBlock(null);
        _signs.Clear();
        if (OnRoof != null) Destroy(OnRoof.gameObject);
        if (LastLamp != null) Destroy(LastLamp.gameObject);
        if (_eyes != null) Destroy(_eyes.gameObject);
        foreach (var (l, full) in _others) if (l != null) l.intensity = full;
        foreach (var (p, full) in _probes) if (p != null) p.intensity = full;
        _others.Clear(); _probes.Clear();
        if (!_dirty) return;
        _dirty = false;
        RenderSettings.reflectionIntensity = 1f;
        _dim = _left = 1f; CityLook.Glow = 1f;
        if (NightManager.Instance != null && NightManager.Instance.Theme != null) CityLook.Dim(NightManager.Instance.Theme, 1f);
    }

    // A block going (or coming back): heard from where it happened, never further off than you can hear.
    void Thud(Vector3 centre, float radius, bool back)
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 ear = cam.transform.position, way = Quaternion.Euler(0f, _ring * 137f, 0f) * Vector3.forward;
        Thunks++;
        CombatFX.PowerDown(ear + way * Mathf.Clamp(radius * .4f, 3f, 24f), back);
    }

    void ShowLamp(Vector3 foot, float level, float t)
    {
        if (level <= .01f) { if (LastLamp != null) LastLamp.enabled = false; return; }
        if (LastLamp == null)
        {
            LastLamp = new GameObject("Last lamp").AddComponent<Light>();
            LastLamp.transform.SetParent(transform, false);
            LastLamp.type = LightType.Spot; LastLamp.spotAngle = 82f; LastLamp.innerSpotAngle = 38f; LastLamp.range = 11f; LastLamp.color = new Color(1f, .86f, .62f);
            LastLamp.shadows = LightShadows.Soft; LastLamp.shadowStrength = .9f;
        }
        LastLamp.enabled = true;
        LastLamp.transform.SetPositionAndRotation(foot + new Vector3(.25f, 5.2f, .1f), Quaternion.LookRotation(Vector3.down, Vector3.forward));
        LastLamp.intensity = 95f * level;
        if (t < _nextSpark && _nextSpark - t < 5f) return;
        _nextSpark = t + .8f + Mathf.PerlinNoise(t, 9f) * 1.6f;
        CombatFX.LampSpark(foot + Vector3.up * 4.6f);
    }

    // Along the roof edge, a stop halfway to look down at you, and gone. The body does its own walking.
    void Walker(NightManager.BlackoutState b, BlackoutPhase phase, float t)
    {
        const float From = 9f, Takes = 9f;
        float along = b.RoofA == default ? 0f : (b.RoofB - b.RoofA).magnitude;
        bool there = along > 0f && phase == BlackoutPhase.Omens && t > From && t < From + Takes;
        if (!there) { if (OnRoof != null) { Destroy(OnRoof.gameObject); OnRoof = null; } return; }
        Vector3 way = (b.RoofB - b.RoofA) / along, at;
        float u = (t - From) / Takes, k = u < .36f ? u / .72f : u < .66f ? .5f : .5f + (u - .66f) / .68f;
        at = b.RoofA + way * (along * k);
        float yaw = Quaternion.LookRotation(new Vector3(way.x, 0f, way.z)).eulerAngles.y;
        if (OnRoof == null)
        {
            var prefab = Resources.Load<GameObject>("Monsters/Alien");
            if (prefab == null) return;
            OnRoof = Instantiate(prefab, transform).GetComponent<AlienBody>();
            OnRoof.name = "On the roof";
            OnRoof.Place(at, yaw);
        }
        OnRoof.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
        OnRoof.Tall = .7f;
        // It stops being shy halfway.
        var eye = Camera.main;
        OnRoof.Look = eye != null && u > .32f ? eye.transform.position : null;
    }

    // Lit lettering has its own material (TextMeshPro): it goes out with its block.
    void Signs()
    {
        if (_layout == null || _layout.root == null) return;
        if (_signs.Count == 0) foreach (var text in FindObjectsByType<TMPro.TextMeshPro>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (text.transform.position.y > -25f && text.GetComponentInParent<NetworkPlayer>() == null && text.TryGetComponent<Renderer>(out var r)) _signs.Add(r);
        _off ??= new MaterialPropertyBlock();
        _off.SetColor("_FaceColor", new Color(.10f * _left, .10f * _left, .13f * _left, 1f));
        foreach (var r in _signs) if (r != null) r.SetPropertyBlock(CityPower.At(r.transform.position) < .05f ? _off : null);
    }

    void Tunes()
    {
        foreach (var a in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
        {
            if (!a.loop || !a.isPlaying || a.transform.position.y < -25f || a.spatialBlend < .5f) continue;
            bool known = false;
            foreach (var m in _music) known |= m.source == a;
            if (!known) _music.Add((a, a.pitch, a.volume));
        }
    }

    void Sag(BlackoutPhase phase, float t, float over)
    {
        // Like a record with a thumb on it; silent in the dark; winds up again when the power is back.
        float pitch = phase == BlackoutPhase.Omens ? Mathf.Lerp(1f, .62f, Mathf.InverseLerp(3f, 19f, t)) : phase == BlackoutPhase.Returning ? Mathf.Lerp(.5f, 1f, over / NightManager.ReturnTakes) : .5f;
        foreach (var (source, p, volume) in _music)
        {
            if (source == null) continue;
            source.pitch = p * pitch;
            source.volume = CityPower.At(source.transform.position) < .05f ? 0f : volume;
        }
    }
}
