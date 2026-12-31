using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

/// <summary>
/// The game's UI look, built in code (uGUI + TextMeshPro), so the HUD and menus need no prefabs. Everything on screen is
/// something you'd find in the Dive:
///   • Sheets: stained wood (HUD panels), a chalkboard (drinks menu), a gig poster (briefing, results), painted sign boards
///     (buttons, chips), a coaster, key caps. Blender renders of the painted world's own material in Resources/UI/Kit
///     (ArtSource/UI/kit.py), 9-sliced: borders in UIArtImporter. Icons, logo and title picture come from ArtSource/UI too.
///   • Palette: cream lettering, tomato, teal, amber. On paper use the Paper* inks and <see cref="OnPaper"/>.
///   • Fonts: Londrina Solid (sign painter's display) and Grandstander (body), turned into dynamic TMP font assets at
///     runtime (LiberationSans is the fallback for missing glyphs). Sign / SignBody are for lettering in the 3D world,
///     which is laid out for their widths.
///   • Plain shapes (bars, outlines, soft shadows, the compass arrow) are generated once as textures.
///   • Factory helpers: panels, labels, buttons (with hover), text fields, key caps.
/// Everything is local presentation; no networking here.
/// </summary>
public static class UIKit
{
    // ─────────────────────────── palette ───────────────────────────

    public static readonly Color Ink = new(0.11f, 0.07f, 0.09f, 0.9f);
    public static readonly Color Text = new(1f, 0.945f, 0.835f);
    public static readonly Color Muted = new(0.83f, 0.73f, 0.60f);
    public static readonly Color Dim = new(0.64f, 0.53f, 0.44f);
    public static readonly Color Pink = new(0.95f, 0.36f, 0.27f);     // tomato: the sign over the door
    public static readonly Color Violet = new(0.66f, 0.42f, 0.62f);
    public static readonly Color Cyan = new(0.36f, 0.80f, 0.70f);     // teal paint
    public static readonly Color Amber = new(1f, 0.74f, 0.30f);
    public static readonly Color Good = new(0.66f, 0.84f, 0.38f);
    public static readonly Color Bad = new(1f, 0.42f, 0.32f);

    // Ink on paper.
    public static readonly Color PaperInk = new(0.20f, 0.10f, 0.08f);
    public static readonly Color PaperMuted = new(0.33f, 0.20f, 0.13f);
    public static readonly Color PaperRed = new(0.62f, 0.13f, 0.10f);

    /// <summary>A colour as it would be printed on paper: dark enough to read there.</summary>
    public static Color OnPaper(Color c)
    {
        Color.RGBToHSV(c, out float h, out float s, out float v);
        return Color.HSVToRGB(h, Mathf.Clamp(s * 1.3f, 0.6f, 0.9f), Mathf.Min(v, 0.42f));
    }

    public static string Tag(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

    public static Color A(Color c, float a) => new(c.r, c.g, c.b, a);
    public static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

    /// <summary>A bar's own colour, bright enough to letter with on wood and slate.</summary>
    public static Color Neon(Color c)
    {
        Color.RGBToHSV(c, out float h, out float s, out float v);
        return Color.HSVToRGB(h, Mathf.Clamp(s, 0.35f, 0.62f), Mathf.Max(v, 0.95f));
    }

    // ─────────────────────────── fonts ───────────────────────────

    public enum Face { Display, Body, Bold, Sign, SignBody }

    static readonly Dictionary<Face, TMP_FontAsset> _fonts = new();
    static readonly Dictionary<string, Material> _materials = new();

    public static TMP_FontAsset Font(Face face)
    {
        bool had = _fonts.TryGetValue(face, out var f);
        if (Whole(f)) return f;
        if (had) _materials.Clear();   // they draw from the lost letters
        f = face switch
        {
            Face.Display => Load("LondrinaSolid-Black"),
            Face.Bold => Load("Grandstander-ExtraBold"),
            Face.Sign => Load("BebasNeue-Regular"),
            Face.SignBody => Load("Barlow-SemiBold"),
            _ => Load("Grandstander-SemiBold"),
        };
        _fonts[face] = f;
        return f;
    }

    // In the editor the end of Play mode takes a runtime font's material and letters away and leaves the font itself.
    static bool Whole(TMP_FontAsset f)
    {
        if (f == null || f.material == null || f.atlasTextures == null) return false;
        foreach (var t in f.atlasTextures) if (t == null) return false;
        return true;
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
    /// A font material with an underlay: a soft dark drop shadow (default) or a hard painted one behind headings.
    /// Cached per face + settings.
    /// </summary>
    static Material FontMat(Face face, Color underlay, float softness = 0.45f, float dilate = 0.2f, float offsetY = -0.45f)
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
    /// <summary>Sign painter's drop shade, for headings on wood and slate.</summary>
    public static Material Painted(Face face) => FontMat(face, new Color(0.07f, 0.03f, 0.05f, 0.95f), 0.06f, 0.35f, -0.75f);
    /// <summary>Flat ink, for lettering on paper.</summary>
    public static Material Inked(Face face) => Font(face) != null ? Font(face).material : null;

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

    /// <summary>A 9-sliced sheet from Resources/UI/Kit.</summary>
    public static Sprite Kit(string name) => Art("UI/Kit/" + name);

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
        >= DrinkType.Volcano and <= DrinkType.MoonJuice => d.ToString(),   // house specials: the glass they come in
        DrinkType.Lager or DrinkType.IPA or DrinkType.Stout => "Beer",
        DrinkType.Water or DrinkType.EnergyDrink => "Water",
        DrinkType.Champagne or DrinkType.Margarita or DrinkType.EspressoMartini or DrinkType.LongIsland => "Cocktail",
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
        t.fontSize = face is Face.Body or Face.Bold ? size * 0.9f : size;   // Grandstander runs wide and tall for its size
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
    /// A panel on one of the sheets in Resources/UI/Kit: "Board" (stained wood with a pinstripe in the accent colour),
    /// "Chalk" (chalkboard) or "Poster" (paper: letter it with the Paper* inks and <see cref="Inked"/>).
    /// Returns the root (size it with <see cref="At"/>); children go on it directly.
    /// </summary>
    public static RectTransform Panel(Transform parent, string name, Color accent, float glow = 0.18f, string sheet = "Board")
    {
        bool board = sheet == "Board";
        var root = Node(name, parent);
        var shadow = Img(root, "Shadow", Glow(12, 22), new Color(0.03f, 0.01f, 0.03f, 0.6f));
        shadow.rectTransform.Fill(-16f, -10f, -16f, -26f);
        var halo = Img(root, "Glow", Glow(12, 22), A(accent, board ? glow * 0.6f : 0f));
        halo.rectTransform.Fill(-18f, -18f, -18f, -18f);
        Img(root, "Fill", Kit(sheet), Color.white).rectTransform.Fill();
        if (!board) return root;
        var border = Img(root, "Border", Outline(7, 1.5f), A(accent, 0.55f));
        border.rectTransform.Fill(9f, 9f, 9f, 9f);
        return root;
    }

    /// <summary>Recolour a board made by <see cref="Panel"/> (halo and pinstripe).</summary>
    public static void TintPanel(RectTransform panel, Color accent, float glow = 0.18f)
    {
        var g = panel.Find("Glow")?.GetComponent<Image>();
        if (g != null) g.color = A(accent, glow * 0.6f);
        var b = panel.Find("Border")?.GetComponent<Image>();
        if (b != null) b.color = A(accent, 0.55f);
    }

    /// <summary>A small painted sign with text (e.g. "NIGHT 2", "HOME").</summary>
    public static (RectTransform root, TextMeshProUGUI label, Image fill) Chip(Transform parent, string name, string text, Color color, float height = 30f, float fontSize = 22f)
    {
        var root = Node(name, parent);
        var fill = Img(root, "Fill", Kit("Strip"), Color.white);
        fill.rectTransform.Fill();
        var label = Label(root, "Text", text, Face.Display, fontSize, PaperInk, TextAlignmentOptions.Center, Inked(Face.Display));
        label.rectTransform.Fill(10f, 0f, 10f, -1f);
        var fitter = root.gameObject.AddComponent<ChipSizer>();
        fitter.label = label;
        fitter.height = height;
        var chip = (root, label, fill);
        TintChip(chip, color);
        return chip;
    }

    /// <summary>Repaint a chip; the lettering stays readable on it.</summary>
    public static void TintChip((RectTransform root, TextMeshProUGUI label, Image fill) chip, Color c)
    {
        chip.fill.color = c;
        chip.label.color = 0.3f * c.r + 0.59f * c.g + 0.11f * c.b > 0.5f ? PaperInk : Text;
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
        var shadow = Img(root, "Shadow", Glow(10, 12), new Color(0.03f, 0.01f, 0.03f, 0.5f));
        shadow.rectTransform.Fill(-8f, -4f, -8f, -13f);
        Image glow = null;
        if (style == ButtonStyle.Primary)
        {
            glow = Img(root, "Glow", Glow(12, 20), A(Amber, 0.10f));
            glow.rectTransform.Fill(-18f, -18f, -18f, -18f);
        }
        var fill = Img(root, "Fill", Kit(style switch { ButtonStyle.Primary => "Button", ButtonStyle.Secondary => "Button2", _ => "Button3" }), Color.white, true);
        fill.rectTransform.Fill();
        // Blank until somebody marks the button with it (a picked row, the open tab).
        var border = Img(root, "Border", Outline(8, 2.5f), Color.clear);
        border.rectTransform.Fill(3f, 3f, 3f, 3f);
        var label = Label(root, "Text", text, Face.Display, fontSize, Text, TextAlignmentOptions.Center);
        label.rectTransform.Fill(8f, 0f, 8f, -1f);

        var b = root.gameObject.AddComponent<Button>();
        b.targetGraphic = fill;
        var colors = b.colors;
        colors.normalColor = new Color(0.92f, 0.92f, 0.92f, 1f);
        colors.highlightedColor = Color.white;
        colors.pressedColor = new Color(0.68f, 0.66f, 0.68f, 1f);
        colors.selectedColor = colors.normalColor;
        colors.disabledColor = new Color(0.42f, 0.40f, 0.42f, 0.75f);
        colors.colorMultiplier = 1.12f;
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
        var bg = Img(root, "Fill", Rounded(12), new Color(0.05f, 0.025f, 0.035f, 0.85f), true);
        bg.rectTransform.Fill();
        var border = Img(root, "Border", Outline(12, 1.5f), A(Muted, 0.3f));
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
    public static RectTransform KeyCap(Transform parent, string key, float height = 40f)
    {
        var root = Node("Key " + key, parent);
        Img(root, "Face", Kit("Key"), Color.white).rectTransform.Fill(-2f, -1f, -2f, -4f);
        var label = Label(root, "Text", key, Face.Display, height * 0.66f, PaperInk, TextAlignmentOptions.Center, Inked(Face.Display));
        label.rectTransform.Fill(0f, 0f, 0f, 3f);
        root.sizeDelta = new Vector2(KeyWidth(label, key, height), height);
        return root;
    }

    /// <summary>How wide a key has to be. A label that hasn't been drawn yet can measure far too short, so the number of
    /// letters sets a least width.</summary>
    public static float KeyWidth(TMP_Text label, string key, float height) =>
        key.Length < 2 ? height : Mathf.Max(label.GetPreferredValues(key).x, key.Length * height * 0.36f) + height * 0.6f;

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

    /// <summary>A small note (heading, one or two lines under it) as high as its text.</summary>
    public static void FitNote(RectTransform note, TMP_Text text)
    {
        float high = text.GetPreferredValues(text.text, text.rectTransform.sizeDelta.x, 0f).y > text.fontSize * 1.6f ? 98f : 74f;
        if (note.sizeDelta.y != high) note.sizeDelta = new Vector2(note.sizeDelta.x, high);
    }

    /// <summary>Exponential approach, frame-rate independent.</summary>
    public static float Damp(float current, float target, float speed, float dt) => Mathf.Lerp(current, target, 1f - Mathf.Exp(-speed * dt));
}
