using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

/// <summary>
/// The game's UI look, built in code (uGUI + TextMeshPro), so the HUD and menus need no prefabs:
///   • Palette: dark "ink" glass panels with neon accents (pink, cyan, amber).
///   • Fonts: Bebas Neue (display / numbers) and Barlow (body), from Resources/UI/Fonts, turned into
///     dynamic TMP font assets at runtime (LiberationSans is the fallback for missing glyphs).
///   • Sprites: rounded rects, outlines, soft glows, circles and the compass arrow are generated once
///     as 9-sliced textures (crisp at any size, no art files). Icons and the logo are Blender renders in
///     Resources/UI (ArtSource/ui_icons.py).
///   • Factory helpers: panels, labels, buttons (with hover), text fields, key caps.
/// Everything is local presentation; no networking here.
/// </summary>
public static class UIKit
{
    // ─────────────────────────── palette ───────────────────────────

    public static readonly Color Ink = new(0.045f, 0.035f, 0.085f, 0.88f);
    public static readonly Color InkSolid = new(0.06f, 0.045f, 0.11f, 0.97f);
    public static readonly Color InkLight = new(0.14f, 0.11f, 0.22f, 0.9f);
    public static readonly Color Text = new(0.97f, 0.95f, 1f);
    public static readonly Color Muted = new(0.74f, 0.70f, 0.84f);
    public static readonly Color Dim = new(0.50f, 0.46f, 0.62f);
    public static readonly Color Pink = new(1f, 0.24f, 0.60f);
    public static readonly Color Violet = new(0.55f, 0.25f, 1f);
    public static readonly Color Cyan = new(0.30f, 0.88f, 1f);
    public static readonly Color Amber = new(1f, 0.77f, 0.36f);
    public static readonly Color Good = new(0.42f, 1f, 0.62f);
    public static readonly Color Bad = new(1f, 0.43f, 0.42f);

    public static Color A(Color c, float a) => new(c.r, c.g, c.b, a);
    public static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

    /// <summary>A neon colour pushed toward full saturation and brightness (bar signs come in muddy sometimes).</summary>
    public static Color Neon(Color c)
    {
        Color.RGBToHSV(c, out float h, out float s, out float v);
        return Color.HSVToRGB(h, Mathf.Max(s, 0.55f), Mathf.Max(v, 0.95f));
    }

    // ─────────────────────────── fonts ───────────────────────────

    public enum Face { Display, Body, Bold }

    static readonly Dictionary<Face, TMP_FontAsset> _fonts = new();
    static readonly Dictionary<string, Material> _materials = new();

    public static TMP_FontAsset Font(Face face)
    {
        if (_fonts.TryGetValue(face, out var f) && f != null) return f;
        f = face switch
        {
            Face.Display => Load("BebasNeue-Regular"),
            Face.Bold => Load("Barlow-Bold"),
            _ => Load("Barlow-SemiBold"),
        };
        _fonts[face] = f;
        return f;
    }

    static TMP_FontAsset Fallback()
    {
        var fb = TMP_Settings.defaultFontAsset;
        return fb != null ? fb : Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
    }

    static TMP_FontAsset Load(string file)
    {
        var fallback = Fallback();
        var font = Resources.Load<Font>("UI/Fonts/" + file);
        if (font == null) return fallback;
        var asset = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        if (asset == null) return fallback;
        asset.name = file + " (runtime SDF)";
        asset.hideFlags = HideFlags.DontSave;
        if (fallback != null)
        {
            asset.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback };
            // Use the shader the bundled TMP font already references, so builds never strip it.
            if (fallback.material != null && asset.material != null) asset.material.shader = fallback.material.shader;
        }
        return asset;
    }

    /// <summary>
    /// A font material with an underlay: a soft dark drop shadow (default) or a coloured glow behind
    /// neon headings. Cached per face + settings.
    /// </summary>
    public static Material FontMat(Face face, Color underlay, float softness = 0.45f, float dilate = 0.2f, float offsetY = -0.45f)
    {
        var font = Font(face);
        if (font == null || font.material == null) return null;
        string key = $"{face}|{ColorUtility.ToHtmlStringRGBA(underlay)}|{softness:0.00}|{dilate:0.00}|{offsetY:0.00}";
        if (_materials.TryGetValue(key, out var m) && m != null) return m;
        m = new Material(font.material) { name = "TMP " + key, hideFlags = HideFlags.DontSave };
        m.EnableKeyword("UNDERLAY_ON");
        m.SetColor("_UnderlayColor", underlay);
        m.SetFloat("_UnderlaySoftness", softness);
        m.SetFloat("_UnderlayDilate", dilate);
        m.SetFloat("_UnderlayOffsetX", 0f);
        m.SetFloat("_UnderlayOffsetY", offsetY);
        _materials[key] = m;
        return m;
    }

    public static Material Shadowed(Face face) => FontMat(face, new Color(0f, 0f, 0f, 0.7f));
    public static Material Glowing(Face face, Color c) => FontMat(face, A(c, 0.55f), 0.9f, 0.45f, 0f);

    // ─────────────────────────── sprites ───────────────────────────

    static readonly Dictionary<string, Sprite> _sprites = new();

    static Texture2D NewTex(int w, int h)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
        };
        return t;
    }

    static Sprite Make(string key, Texture2D tex, float border)
    {
        tex.Apply(false, true);
        var s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        s.name = key;
        s.hideFlags = HideFlags.DontSave;
        _sprites[key] = s;
        return s;
    }

    /// <summary>Signed distance from pixel centre (x, y) to a rounded box (centre c, half size h, radius r).</summary>
    static float RoundedDist(float x, float y, float c, float h, float r)
    {
        float qx = Mathf.Abs(x - c) - (h - r), qy = Mathf.Abs(y - c) - (h - r);
        float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
        return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
    }

    /// <summary>Filled rounded rect, 9-sliced, white (tint with the Image colour).</summary>
    public static Sprite Rounded(int radius) => Shape("round" + radius, radius, 0, d => Mathf.Clamp01(0.5f - d));

    /// <summary>Rounded outline <paramref name="width"/> px thick, 9-sliced.</summary>
    public static Sprite Outline(int radius, float width = 2f) =>
        Shape($"outline{radius}_{width}", radius, 0, d => Mathf.Clamp01(0.5f - (Mathf.Abs(d + width * 0.5f) - width * 0.5f)));

    /// <summary>A soft glow / shadow around a rounded rect (solid inside, quadratic falloff over <paramref name="blur"/> px).</summary>
    public static Sprite Glow(int radius, int blur) => Shape($"glow{radius}_{blur}", radius, blur, d =>
    {
        if (d <= 0f) return 1f;
        float t = 1f - Mathf.Clamp01(d / blur);
        return t * t * t;
    });

    public static Sprite Circle => Rounded(32);

    static Sprite Shape(string key, int radius, int pad, Func<float, float> alpha)
    {
        if (_sprites.TryGetValue(key, out var s) && s != null) return s;
        int size = 2 * (radius + pad) + 4;
        float c = size * 0.5f, h = radius + 2f;
        var tex = NewTex(size, size);
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = RoundedDist(x + 0.5f, y + 0.5f, c, h, radius);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(d)) * 255f));
            }
        tex.SetPixels32(px);
        return Make(key, tex, radius + pad + 1.5f);
    }

    /// <summary>The compass arrow: a chunky navigation chevron pointing up.</summary>
    public static Sprite Arrow
    {
        get
        {
            if (_sprites.TryGetValue("arrow", out var s) && s != null) return s;
            const int n = 128;
            var tex = NewTex(n, n);
            var px = new Color32[n * n];
            // Triangle with a notch: tip (64,118), wings (20,14)/(108,14), notch (64,44).
            Vector2 tip = new(64, 118), l = new(18, 12), r = new(110, 12), notch = new(64, 46);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Mathf.Max(Mathf.Max(EdgeDist(p, l, tip), EdgeDist(p, tip, r)), -Mathf.Max(EdgeDist(p, l, notch), EdgeDist(p, notch, r)));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - d) * 255f));
                }
            tex.SetPixels32(px);
            return Make("arrow", tex, 0f);
        }
    }

    /// <summary>Signed distance to the line a→b: positive on the left side, i.e. outside a clockwise polygon.</summary>
    static float EdgeDist(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 e = (b - a).normalized;
        Vector2 nrm = new(-e.y, e.x);
        return Vector2.Dot(p - a, nrm);
    }

    /// <summary>A Blender-rendered icon from Resources/UI/Icons (Sprite import, or a plain texture wrapped).</summary>
    public static Sprite Icon(string name) => Art("UI/Icons/" + name);

    public static Sprite Art(string path)
    {
        if (_sprites.TryGetValue(path, out var s) && s != null) return s;
        s = Resources.Load<Sprite>(path);
        if (s == null)
        {
            var tex = Resources.Load<Texture2D>(path);
            if (tex != null)
            {
                s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                s.hideFlags = HideFlags.DontSave;
            }
        }
        if (s != null) _sprites[path] = s;
        return s;
    }

    public static Sprite DrinkIcon(DrinkType d) => Icon(d switch
    {
        DrinkType.Lager or DrinkType.IPA or DrinkType.Stout or DrinkType.Ironside => "Beer",
        DrinkType.Water or DrinkType.EnergyDrink => "Water",
        DrinkType.Margarita or DrinkType.EspressoMartini or DrinkType.LongIsland or DrinkType.Volcano or DrinkType.DiscoFever or DrinkType.VelvetHammer => "Cocktail",
        _ => "Shot"
    });

    // ─────────────────────────── layout helpers ───────────────────────────

    public static RectTransform Node(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5; // UI
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    /// <summary>Anchor + pivot at the same normalized point, then position and size.</summary>
    public static RectTransform At(this RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    public static RectTransform Fill(this RectTransform rt, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
        return rt;
    }

    public static readonly Vector2 TopLeft = new(0f, 1f), Top = new(0.5f, 1f), TopRight = new(1f, 1f);
    public static readonly Vector2 Left = new(0f, 0.5f), Center = new(0.5f, 0.5f), Right = new(1f, 0.5f);
    public static readonly Vector2 BottomLeft = new(0f, 0f), Bottom = new(0.5f, 0f), BottomRight = new(1f, 0f);

    // ─────────────────────────── widgets ───────────────────────────

    public static Image Img(Transform parent, string name, Sprite sprite, Color color, bool raycast = false)
    {
        var rt = Node(name, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = raycast;
        if (sprite != null && sprite.border != Vector4.zero) img.type = Image.Type.Sliced;
        else img.preserveAspect = true;
        return img;
    }

    public static TextMeshProUGUI Label(Transform parent, string name, string text, Face face, float size, Color color,
        TextAlignmentOptions align = TextAlignmentOptions.Left, Material mat = null)
    {
        var rt = Node(name, parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = Font(face);
        var m = mat != null ? mat : Shadowed(face);
        if (m != null) t.fontSharedMaterial = m;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        t.richText = true;
        if (face == Face.Display) t.characterSpacing = 2f;
        return t;
    }

    /// <summary>
    /// A glass panel: drop shadow, accent glow, ink fill, a soft top sheen and a hairline border.
    /// Returns the root (size it with <see cref="At"/>); children go on it directly.
    /// </summary>
    public static RectTransform Panel(Transform parent, string name, Color accent, float glow = 0.18f, int radius = 18, Color? fill = null)
    {
        var root = Node(name, parent);
        var shadow = Img(root, "Shadow", Glow(radius, 28), new Color(0f, 0f, 0f, 0.55f));
        shadow.rectTransform.Fill(-28f, -24f, -28f, -36f);
        var halo = Img(root, "Glow", Glow(radius, 22), A(accent, glow));
        halo.rectTransform.Fill(-22f, -22f, -22f, -22f);
        var body = Img(root, "Fill", Rounded(radius), fill ?? Ink);
        body.rectTransform.Fill();
        var sheen = Img(root, "Sheen", Rounded(radius), new Color(1f, 1f, 1f, 0.07f));
        sheen.rectTransform.Fill();
        sheen.gameObject.AddComponent<UIGradient>().Set(Color.white, new Color(1f, 1f, 1f, 0f), true);
        var border = Img(root, "Border", Outline(radius, 1.5f), A(Color.Lerp(accent, Color.white, 0.35f), 0.38f));
        border.rectTransform.Fill();
        return root;
    }

    /// <summary>Recolour a panel made by <see cref="Panel"/> (accent glow and border).</summary>
    public static void TintPanel(RectTransform panel, Color accent, float glow = 0.18f)
    {
        var g = panel.Find("Glow")?.GetComponent<Image>();
        if (g != null) g.color = A(accent, glow);
        var b = panel.Find("Border")?.GetComponent<Image>();
        if (b != null) b.color = A(Color.Lerp(accent, Color.white, 0.35f), 0.38f);
    }

    /// <summary>A small rounded chip with text (e.g. "NIGHT 2", "QUOTA MET").</summary>
    public static (RectTransform root, TextMeshProUGUI label, Image fill) Chip(Transform parent, string name, string text, Color color, float height = 30f, float fontSize = 22f)
    {
        var root = Node(name, parent);
        var fill = Img(root, "Fill", Rounded(14), A(color, 0.16f));
        fill.rectTransform.Fill();
        var border = Img(root, "Border", Outline(14, 1.5f), A(color, 0.6f));
        border.rectTransform.Fill();
        var label = Label(root, "Text", text, Face.Display, fontSize, Color.Lerp(color, Color.white, 0.25f), TextAlignmentOptions.Center);
        label.rectTransform.Fill(10f, 0f, 10f, -2f);
        var fitter = root.gameObject.AddComponent<ChipSizer>();
        fitter.label = label;
        fitter.height = height;
        return (root, label, fill);
    }

    public enum ButtonStyle { Primary, Secondary, Ghost }

    public class ButtonRefs
    {
        public Button button;
        public TextMeshProUGUI label;
        public RectTransform root;
        public Image fill;
    }

    public static ButtonRefs MakeButton(Transform parent, string name, string text, ButtonStyle style, Action onClick, float fontSize = 30f)
    {
        var root = Node(name, parent);
        Image glow = null;
        if (style == ButtonStyle.Primary)
        {
            glow = Img(root, "Glow", Glow(14, 20), A(Pink, 0.45f));
            glow.rectTransform.Fill(-20f, -20f, -20f, -20f);
        }
        var fill = Img(root, "Fill", Rounded(14), Color.white, true);
        fill.rectTransform.Fill();
        switch (style)
        {
            case ButtonStyle.Primary:
                fill.gameObject.AddComponent<UIGradient>().Set(new Color(1f, 0.28f, 0.62f), new Color(0.62f, 0.22f, 1f), false);
                break;
            case ButtonStyle.Secondary:
                fill.color = InkLight;
                break;
            default:
                fill.color = new Color(1f, 1f, 1f, 0.04f);
                break;
        }
        if (style != ButtonStyle.Primary)
        {
            var border = Img(root, "Border", Outline(14, 1.5f), style == ButtonStyle.Secondary ? A(Cyan, 0.55f) : new Color(1f, 1f, 1f, 0.22f));
            border.rectTransform.Fill();
        }
        else
        {
            var sheen = Img(root, "Sheen", Rounded(14), new Color(1f, 1f, 1f, 0.22f));
            sheen.rectTransform.Fill();
            sheen.gameObject.AddComponent<UIGradient>().Set(Color.white, new Color(1f, 1f, 1f, 0f), true);
        }
        var label = Label(root, "Text", text, Face.Display, fontSize, style == ButtonStyle.Secondary ? Color.Lerp(Cyan, Color.white, 0.55f) : Text, TextAlignmentOptions.Center);
        label.rectTransform.Fill(8f, 0f, 8f, -3f);

        var b = root.gameObject.AddComponent<Button>();
        b.targetGraphic = fill;
        var colors = b.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.85f, 1f);
        colors.selectedColor = Color.white;
        colors.disabledColor = new Color(0.55f, 0.55f, 0.6f, 0.5f);
        colors.colorMultiplier = 1.4f;
        colors.fadeDuration = 0.08f;
        b.colors = colors;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        if (onClick != null) b.onClick.AddListener(() => onClick());
        var hover = root.gameObject.AddComponent<UIHover>();
        hover.glow = glow;
        return new ButtonRefs { button = b, label = label, root = root, fill = fill };
    }

    public static TMP_InputField TextField(Transform parent, string name, string placeholder, int charLimit, float fontSize = 30f)
    {
        var root = Node(name, parent);
        var bg = Img(root, "Fill", Rounded(12), new Color(0.02f, 0.015f, 0.05f, 0.75f), true);
        bg.rectTransform.Fill();
        var border = Img(root, "Border", Outline(12, 1.5f), new Color(1f, 1f, 1f, 0.16f));
        border.rectTransform.Fill();

        var area = Node("Text Area", root);
        area.Fill(18f, 6f, 18f, 6f);
        area.gameObject.AddComponent<RectMask2D>();

        var ph = Label(area, "Placeholder", placeholder, Face.Body, fontSize, A(Dim, 0.9f), TextAlignmentOptions.Left);
        ph.rectTransform.Fill();
        ph.fontStyle = FontStyles.Italic;
        var txt = Label(area, "Text", "", Face.Body, fontSize, Text, TextAlignmentOptions.Left);
        txt.rectTransform.Fill();

        var field = root.gameObject.AddComponent<TMP_InputField>();
        field.textViewport = area;
        field.textComponent = txt;
        field.placeholder = ph;
        field.characterLimit = charLimit;
        field.targetGraphic = bg;
        field.caretColor = Pink;
        field.customCaretColor = true;
        field.caretWidth = 3;
        field.selectionColor = A(Pink, 0.35f);
        field.fontAsset = txt.font;
        field.pointSize = fontSize;
        field.navigation = new Navigation { mode = Navigation.Mode.None };
        var focus = root.gameObject.AddComponent<UIFieldFocus>();
        focus.field = field;
        focus.border = border;
        return field;
    }

    /// <summary>A keyboard key cap ("E", "1", "TAB").</summary>
    public static RectTransform KeyCap(Transform parent, string key, float height = 40f, Color? accent = null)
    {
        var root = Node("Key " + key, parent);
        var c = accent ?? Text;
        var under = Img(root, "Under", Rounded(9), new Color(0f, 0f, 0f, 0.55f));
        under.rectTransform.Fill(0f, 4f, 0f, -4f);
        var face = Img(root, "Face", Rounded(9), new Color(0.93f, 0.91f, 1f, 0.96f));
        face.rectTransform.Fill();
        var border = Img(root, "Border", Outline(9, 2f), A(c, 0.9f));
        border.rectTransform.Fill();
        var label = Label(root, "Text", key, Face.Display, height * 0.72f, new Color(0.08f, 0.06f, 0.14f), TextAlignmentOptions.Center, Font(Face.Display).material);
        label.rectTransform.Fill(0f, 0f, 0f, -3f);
        float w = Mathf.Max(height, label.GetPreferredValues(key).x + height * 0.6f);
        root.sizeDelta = new Vector2(w, height);
        return root;
    }

    /// <summary>A canvas (overlay, or on a camera for offline previews) scaled for 1920×1080.</summary>
    public static Canvas MakeCanvas(string name, int sortingOrder, Camera cam = null)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.layer = 5;
        var canvas = go.GetComponent<Canvas>();
        if (cam != null)
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = cam.nearClipPlane + 0.5f;
        }
        else canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        return canvas;
    }

    /// <summary>Makes sure clicks reach uGUI (the scene normally has an EventSystem with the Input System module).</summary>
    public static void EnsureEventSystem()
    {
        if (!Application.isPlaying || EventSystem.current != null || UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
        var go = new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
        UnityEngine.Object.DontDestroyOnLoad(go);
    }

    /// <summary>Exponential approach, frame-rate independent.</summary>
    public static float Damp(float current, float target, float speed, float dt) => Mathf.Lerp(current, target, 1f - Mathf.Exp(-speed * dt));
}
