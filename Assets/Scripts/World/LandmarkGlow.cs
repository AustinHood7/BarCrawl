using UnityEngine;

/// <summary>
/// Slowly cycles a landmark's floodlight colour (the deco tower's crown) through the theme's neon
/// colours. Local cosmetic: changes the shared material's emission, so it works on static-batched meshes.
/// </summary>
public class LandmarkGlow : MonoBehaviour
{
    [SerializeField] private float holdSeconds = 7f, blendSeconds = 2.5f;

    Material _mat;
    Color[] _colors;
    float _intensity = 1.5f;

    public void Init(Material mat, Color[] colors, float intensity)
    {
        _mat = mat;
        _colors = colors != null && colors.Length > 0 ? colors : new[] { Color.white };
        _intensity = intensity;
    }

    void Update()
    {
        if (_mat == null) return;
        float period = holdSeconds + blendSeconds;
        float t = Time.time / period;
        int i = Mathf.FloorToInt(t);
        float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(((t - i) * period - holdSeconds) / blendSeconds));
        // Every other step is warm white, the classic floodlit look.
        Color a = Pick(i), b = Pick(i + 1);
        _mat.SetColor("_EmissionColor", Color.Lerp(a, b, k) * _intensity);
    }

    Color Pick(int i) => i % 2 == 0 ? new Color(1f, 0.93f, 0.78f) : Color.Lerp(_colors[(i / 2) % _colors.Length], Color.white, 0.25f);
}
