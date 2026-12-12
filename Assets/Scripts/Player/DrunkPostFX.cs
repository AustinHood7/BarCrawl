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

    void OnDestroy()
    {
        if (_profile != null) Destroy(_profile);
    }

    void LateUpdate()
    {
        if (_drunk == null && _rig != null) _drunk = _rig.TargetDrunk;
        float d = _drunk != null ? _drunk.Drunk : 0f;
        float k = d * intensity;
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
        _chroma.intensity.value = Mathf.Lerp(chromaticSober, chromaticWasted, d) * intensity;

        _vignette.intensity.value = (Mathf.Lerp(vignetteSober, vignetteWasted, d) + vignetteStagger * _staggerPulse) * Mathf.Max(intensity, 0.5f);

        _blur.intensity.value = motionBlurWasted * k;
    }
}
