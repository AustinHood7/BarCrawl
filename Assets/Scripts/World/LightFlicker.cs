using UnityEngine;

/// <summary>
/// Cosmetic flicker for a dying light (alleys, back doors). Purely local: every client flickers
/// on its own, nothing is synced.
/// </summary>
[RequireComponent(typeof(Light))]
public class LightFlicker : MonoBehaviour
{
    [SerializeField] private float minIntensity = 0.15f;
    [Tooltip("Chance per second of a short blackout.")]
    [SerializeField] private float dropoutRate = 0.6f;
    [SerializeField] private float buzzSpeed = 18f;
    [Tooltip("Optional emissive renderer that dims along with the light.")]
    [SerializeField] private Renderer glow;

    private Light _light;
    private float _base, _dropout, _seed;
    private MaterialPropertyBlock _mpb;
    private Color _glowColor;
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    void Awake()
    {
        _light = GetComponent<Light>();
        _base = _light.intensity;
        _seed = Random.value * 100f;
    }

    /// <summary>Set the glow after AddComponent (Awake has already run by then).</summary>
    public Renderer Glow { get => glow; set { glow = value; _mpb = null; } }

    void Update()
    {
        if (_dropout > 0f) _dropout -= Time.deltaTime;
        else if (Random.value < dropoutRate * Time.deltaTime) _dropout = Random.Range(0.05f, 0.35f);

        float buzz = Mathf.PerlinNoise(_seed, Time.time * buzzSpeed);
        float k = _dropout > 0f ? minIntensity * 0.3f : Mathf.Lerp(0.75f, 1f, buzz);
        k *= CityPower.At(transform.position);
        _light.intensity = _base * k;

        if (glow != null)
        {
            if (_mpb == null)
            {
                _mpb = new MaterialPropertyBlock();
                var m = glow.sharedMaterial;
                _glowColor = m != null && m.HasProperty(EmissionId) ? m.GetColor(EmissionId) : Color.white;
            }
            glow.GetPropertyBlock(_mpb);
            _mpb.SetColor(EmissionId, _glowColor * k);
            glow.SetPropertyBlock(_mpb);
        }
    }
}
