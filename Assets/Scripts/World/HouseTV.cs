using UnityEngine;

/// <summary>The set in the corner at home. Shows its usual test card, or static after a night when the blackout's thing was about (<see cref="Undertones.Sighting"/>).</summary>
public sealed class HouseTV : MonoBehaviour
{
    const int W = 64, H = 48;

    Texture2D _snow;
    Material _screen;
    MeshRenderer _face;
    Light _glow;
    Color32[] _px;
    float _next;

    /// <summary>Tests: on whatever happened last night.</summary>
    internal static bool Forced;
    internal bool Snowing => _face != null && _face.enabled;

    void Start()
    {
        // Over the painted screen of Int_PTV (dive.py): .47 x .37 m, a little left of the middle.
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "Snow";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(-.06f, 0f, .249f);
        go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        go.transform.localScale = new Vector3(.47f, .37f, 1f);
        _snow = new Texture2D(W, H, TextureFormat.RGB24, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        _px = new Color32[W * H];
        _screen = FlatLook.Make("TV snow", new Color(.85f, .92f, 1f), _snow);
        _face = go.GetComponent<MeshRenderer>();
        _face.sharedMaterial = _screen;
        _face.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _face.enabled = false;
        _glow = new GameObject("TV light").AddComponent<Light>();
        _glow.transform.SetParent(transform, false);
        _glow.transform.localPosition = new Vector3(-.06f, -.1f, .7f);
        _glow.type = LightType.Point; _glow.color = new Color(.62f, .78f, 1f); _glow.range = 3.4f; _glow.intensity = 1.6f; _glow.enabled = false;
    }

    void OnDestroy() { if (_snow != null) Destroy(_snow); if (_screen != null) Destroy(_screen); }

    void Update()
    {
        if (Time.time < _next || _face == null) return;
        _next = Time.time + .07f;
        bool on = Undertones.Sighting || Forced;
        _face.enabled = _glow.enabled = on;
        if (!on) return;
        // Fine noise only: the picture as a whole never flashes. Now and then something tall stands in it.
        float t = Time.time, there = Mathf.Clamp01(Mathf.Sin(t * .35f) * 6f - 4.6f);
        int bar = (int)(t * 9f) % (H + 14);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = (x - W * .56f) / 5f, v = y / (float)H, g = Random.Range(30, 170);
                float body = v < .62f ? Mathf.Clamp01(1.5f - Mathf.Abs(u) * (v < .3f ? 1.4f : 1f)) : Mathf.Clamp01(1.6f - new Vector2(u * 1.1f, (v - .72f) * 14f).magnitude);
                g *= 1f - .8f * body * there;
                if (Mathf.Abs(y - bar) < 3) g += 26f;
                byte b = (byte)Mathf.Clamp(g, 0f, 255f);
                _px[y * W + x] = new Color32(b, b, b, 255);
            }
        _snow.SetPixels32(_px);
        _snow.Apply(false);
    }
}
