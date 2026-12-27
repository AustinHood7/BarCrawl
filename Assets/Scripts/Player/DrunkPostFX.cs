using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Drunk screen effects (GTA-style): a runtime URP Volume whose overrides are animated by the
/// local player's intoxication and balance.
///
///   • Lens distortion  — slow swimming warp, synced loosely to the sway rhythm.
///   • Chromatic aberration — colour fringing that pulses with drunkenness.
///   • Vignette         — tunnel vision; punches in when staggering.
///   • Motion blur      — smears camera movement when drunk.
///
/// Put on the camera next to ThirdPersonCamera. Reads the camera's target's DrunkPhysics.
/// </summary>
[RequireComponent(typeof(Camera))]
public class DrunkPostFX : MonoBehaviour
{
    [Tooltip("Accessibility / taste: scales every effect. 0 = off.")]
    [SerializeField, Range(0f, 1f)] private float intensity = 1f;
    [SerializeField] private int volumePriority = 50;

    [Header("Lens Wobble")]
    [SerializeField] private float lensWobble = 0f;
    [SerializeField] private float lensWobbleSpeed = 0.6f;
    [SerializeField] private float lensCenterWobble = 0f;

    [Header("Chromatic Aberration")]
    [SerializeField] private float chromaticSober = 0.05f;
    [SerializeField] private float chromaticWasted = 0.25f;

    [Header("Vignette")]
    [SerializeField] private float vignetteSober = 0.2f;
    [SerializeField] private float vignetteWasted = 0.3f;
    [SerializeField] private float vignetteStagger = 0.05f;

    [Header("Motion Blur")]
    [SerializeField] private float motionBlurWasted = 0.15f;

    [Header("Properly wasted (ramps in past DrunkPhysics' Wasted Start)")]
    [Tooltip("Double vision: how far apart the two images drift (fraction of the screen).")]
    [SerializeField] private float doubleVision = 0.055f;
    [Tooltip("Blur toward the edges of the screen.")]
    [SerializeField, Range(0f, 1f)] private float edgeSmear = 1f;
    [Tooltip("How far the eyelids droop, and how far they sink on a long blink (0 open, 1 shut).")]
    [SerializeField] private Vector2 eyelids = new Vector2(0.16f, 0.72f);
    [SerializeField] private Vector2 blinkEvery = new Vector2(5f, 11f);
    [SerializeField] private float blinkTime = 1.1f;
    [SerializeField] private float wastedChromatic = 0.45f, wastedVignette = 0.12f, wastedBlur = 0.35f;
    [Tooltip("The world goes muffled: low-pass cutoff (Hz) at full drunk.")]
    [SerializeField] private float muffledHz = 1100f;

    [Header("Drugs")]
    [Tooltip("Jellybeans: how far the picture swims (fraction of the screen).")]
    [SerializeField] private float swim = 0.011f;
    [Tooltip("Spark Dust: tunnel vision.")]
    [SerializeField] private float dustVignette = 0.14f;
    [SerializeField] private float drugChromatic = 0.3f;
    private float _beatIn, _swimT;

    private DrunkVision _vision;
    private float _blinkIn = 6f, _blink, _seeing;
    private AudioLowPassFilter _muffle;
    private ThirdPersonCamera _rig;
    private DrunkPhysics _drunk;
    private Volume _volume;
    private VolumeProfile _profile;
    private LensDistortion _lens;
    private ChromaticAberration _chroma;
    private Vignette _vignette;
    private MotionBlur _blur;
    private float _staggerPulse;

    void Awake()
    {
        _rig = GetComponent<ThirdPersonCamera>();

        var data = GetComponent<UniversalAdditionalCameraData>();
        if (data != null) data.renderPostProcessing = true;

        var go = new GameObject("DrunkPostFX Volume");
        go.transform.SetParent(transform, false);
        _volume = go.AddComponent<Volume>();
        _volume.isGlobal = true;
        _volume.priority = volumePriority;

        _profile = ScriptableObject.CreateInstance<VolumeProfile>();
        _profile.name = "DrunkPostFX (runtime)";
        _volume.sharedProfile = _profile;

        _lens = _profile.Add<LensDistortion>(true);
        _chroma = _profile.Add<ChromaticAberration>(true);
        _vignette = _profile.Add<Vignette>(true);
        _vignette.color.value = Color.black;
        _vignette.smoothness.value = 0.45f;
        _blur = _profile.Add<MotionBlur>(true);
        _blur.quality.value = MotionBlurQuality.Medium;
    }

    void OnEnable() => RenderPipelineManager.beginCameraRendering += Draw;
    void OnDisable() => RenderPipelineManager.beginCameraRendering -= Draw;

    void Draw(ScriptableRenderContext _, Camera cam)
    {
        if (_vision != null && _seeing > 0.01f && cam.gameObject == gameObject && cam.TryGetComponent<UniversalAdditionalCameraData>(out var data))
            data.scriptableRenderer.EnqueuePass(_vision);
    }

    /// <summary>Two of everything, heavy lids and cotton wool in the ears. Drifts slowly and never beats in time (that read as pulsing).</summary>
    void Wasted(float gone, float dust, float trip)
    {
        _seeing = Mathf.Max(gone, Mathf.Max(dust, trip));
        if (_seeing > 0.01f && _vision == null)
        {
            var shader = Resources.Load<Shader>("DrunkVision");
            if (shader != null) _vision = new DrunkVision(shader);
        }
        if (dust > 0.7f && (_beatIn -= Time.deltaTime) <= 0f)
        {
            _beatIn = Mathf.Lerp(0.62f, 0.44f, dust);
            CombatFX.Heartbeat(transform.position, Mathf.InverseLerp(0.6f, 1f, dust) * 0.45f);
        }
        if (_vision != null && _seeing > 0.01f)
        {
            _swimT += Time.deltaTime;
            _vision.High(trip, dust, swim * trip, _swimT);
            float t = Time.time;
            // The images slide apart and nearly meet again: wander, not a wave.
            float apart = doubleVision * gone * (0.35f + 0.9f * Mathf.PerlinNoise(t * 0.23f, 5.3f));
            float turn = (Mathf.PerlinNoise(t * 0.11f, 71.9f) - 0.5f) * 1.6f;
            _blinkIn -= Time.deltaTime * Mathf.InverseLerp(0.4f, 1f, gone);
            if (_blinkIn <= 0f) { _blinkIn = Random.Range(blinkEvery.x, blinkEvery.y); _blink = blinkTime; }
            _blink = Mathf.Max(0f, _blink - Time.deltaTime);
            float shut = _blink > 0f ? Mathf.Sin(_blink / blinkTime * Mathf.PI) : 0f;
            _vision.Set(new Vector2(Mathf.Cos(turn), Mathf.Sin(turn)) * apart, Mathf.Clamp01(gone * 1.4f), edgeSmear * gone,
                Mathf.Lerp(eyelids.x * gone, eyelids.y * gone, shut * shut), gone);
        }
        if (_muffle == null)
        {
            if (gone <= 0.01f || !TryGetComponent<AudioListener>(out var _)) return;
            _muffle = gameObject.AddComponent<AudioLowPassFilter>();
            _muffle.lowpassResonanceQ = 1.4f;
        }
        _muffle.enabled = gone > 0.01f;
        _muffle.cutoffFrequency = 22000f * Mathf.Pow(muffledHz / 22000f, gone);
    }

    void OnDestroy()
    {
        _vision?.Dispose();
        if (_profile != null) Destroy(_profile);
    }

    void LateUpdate()
    {
        if (_drunk == null && _rig != null) _drunk = _rig.TargetDrunk;
        float d = _drunk != null ? _drunk.Drunk : 0f;
        float k = d * intensity;
        bool feel = _drunk != null && !_rig.Showcase;
        float gone = feel ? _drunk.Wasted : 0f, dust = feel ? _drunk.Dust : 0f, trip = feel ? _drunk.Trip : 0f;
        float t = Time.time;
        float sway = _drunk != null ? _drunk.SwayPhase : t;

        bool staggering = _drunk != null && _drunk.IsStaggering;
        // Slow attack/release so a stagger eases the vignette in instead of punching it.
        _staggerPulse = Mathf.MoveTowards(_staggerPulse, staggering ? 1f : 0f, Time.deltaTime * 1.5f);

        // Optional swimming warp (off by default: periodic warping reads as a screen "pulse").
        float warp = Mathf.Sin(t * lensWobbleSpeed * Mathf.PI * 2f) * 0.6f + Mathf.Sin(sway) * 0.4f;
        _lens.intensity.value = warp * lensWobble * k;
        _lens.xMultiplier.value = 1f;
        _lens.yMultiplier.value = 1f;
        _lens.center.value = new Vector2(0.5f + Mathf.Sin(t * 0.37f) * lensCenterWobble * k,
                                         0.5f + Mathf.Sin(t * 0.53f + 1f) * lensCenterWobble * k);
        _lens.scale.value = 1f;

        // Steady: scales with drunkenness only, no oscillation.
        _chroma.intensity.value = (Mathf.Lerp(chromaticSober, chromaticWasted, d) + wastedChromatic * gone + drugChromatic * Mathf.Max(dust, trip)) * intensity;

        _vignette.intensity.value = (Mathf.Lerp(vignetteSober, vignetteWasted, d) + wastedVignette * gone + dustVignette * dust + vignetteStagger * _staggerPulse) * Mathf.Max(intensity, 0.5f);

        _blur.intensity.value = (motionBlurWasted * d + wastedBlur * gone) * intensity;
        Wasted(gone * intensity, dust * intensity, trip * intensity);
    }
}
