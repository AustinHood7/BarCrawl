using UnityEngine;
using UnityEngine.UI;

/// <summary>What lies over your eyes: closing lids, the white after a flash, a stone head with two holes. Under the HUD, local only.</summary>
public sealed class EyeCover : MonoBehaviour
{
    Image _top, _bottom, _white;
    RawImage _mask;
    static Texture2D _holes;

    public static EyeCover Create()
    {
        var canvas = UIKit.MakeCanvas("Eyes", 5);
        var cover = canvas.gameObject.AddComponent<EyeCover>();
        DontDestroyOnLoad(canvas.gameObject);
        cover._mask = new GameObject("Stone", typeof(RectTransform)).AddComponent<RawImage>();
        cover._mask.transform.SetParent(canvas.transform, false);
        if (_holes == null) _holes = Holes();
        cover._mask.texture = _holes;
        cover._mask.raycastTarget = false;
        Fill(cover._mask.rectTransform, 0f, 1f);
        cover._white = Sheet(canvas.transform, Color.white);
        cover._top = Sheet(canvas.transform, new Color(.02f, .012f, .012f));
        cover._bottom = Sheet(canvas.transform, new Color(.02f, .012f, .012f));
        return cover;
    }

    static Image Sheet(Transform parent, Color color)
    {
        var image = UIKit.Img(parent, "Sheet", null, color);
        image.preserveAspect = false;
        return image;
    }

    static void Fill(RectTransform t, float low, float high)
    {
        t.anchorMin = new Vector2(0f, low); t.anchorMax = new Vector2(1f, high);
        t.offsetMin = t.offsetMax = Vector2.zero;
    }

    public void Set(float shut, float white, bool mask)
    {
        float gap = 1f - Mathf.SmoothStep(0f, 1f, shut);
        _top.enabled = _bottom.enabled = shut > 0f;
        Fill(_top.rectTransform, .5f + gap * .5f - (shut >= 1f ? .01f : 0f), 1f);
        Fill(_bottom.rectTransform, 0f, .5f - gap * .5f);
        _white.enabled = white > 0f;
        _white.color = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, white));
        Fill(_white.rectTransform, 0f, 1f);
        _mask.enabled = mask;
    }

    // Two ragged eyeholes. Not much of a view.
    static Texture2D Holes()
    {
        const int W = 256, H = 144;
        var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Eyeholes" };
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float best = 9f;
                foreach (float c in new[] { .30f, .70f })
                {
                    float dx = (x / (float)W - c) / .135f, dy = (y / (float)H - .54f) / .20f;
                    best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dy * dy) + .16f * (Mathf.PerlinNoise(x * .09f, y * .09f + c * 20f) - .5f));
                }
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.86f, 1.12f, best)), grain = .05f + .05f * Mathf.PerlinNoise(x * .2f, y * .2f);
                float rim = Mathf.Clamp01(1f - Mathf.Abs(best - 1.12f) * 5f) * .16f;
                px[y * W + x] = new Color(grain + rim, grain + rim, grain + rim * .95f, a);
            }
        t.SetPixels32(px);
        t.Apply();
        return t;
    }
}
