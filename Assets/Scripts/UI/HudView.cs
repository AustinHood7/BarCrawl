using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum HudMode { Hidden, Briefing, Run, Results }

/// <summary>
/// The crawl HUD's look (uGUI, built in code with <see cref="UIKit"/>). A pure view: it knows nothing
/// about NightManager or the network; <see cref="CrawlHUD"/> feeds it every frame and listens to its
/// button events. Laid out for 1920×1080 (scaled by the canvas).
///   Briefing: a mission card at the top (night, city, quota, times, meeting bar, host reroll, start).
///   Run: clock + night progress (top centre), bars quota (top left), drink feed (right), cash (bottom
///   left), compass (bottom centre).
///   Always while walking: the [E] order prompt, the drinks menu, toasts.
///   Results: the end-of-night card.
/// Sections fade and slide in; <see cref="Snap"/> skips the animation (offline previews).
/// </summary>
public class HudView : MonoBehaviour
{
    public struct BriefingData
    {
        public int night, quota, barsInTown;
        public string city, tagline, lastCall, sunrise, meetingBar;
        public bool isHost, cursorLocked;
    }

    public struct RunData
    {
        public int night, bars, quota, drinks;
        public string city, clock, next;
        public bool lastCallPassed;
        /// <summary>Run progress 0..1 (start → sunrise) and where last call falls on that line.</summary>
        public float progress, lastCallMark;
    }

    public struct FeedItem { public string text; public Color color; public float alpha; public DrinkType drink; }

    public struct MenuRow { public DrinkType drink; public string name, blurb, reason; public int price; }

    public struct ResultRow { public string name; public int drinks; public bool home; }

    public struct ResultsData
    {
        public int night, bars, quota, playersHome;
        public string city, title, button;
        public bool met;
        public ResultRow[] rows; // null for clients (only the host knows everyone)
    }

    public event Action DifferentCity, NewLayout, StartRun, EndRun, ResultsButton;
    public event Action<int> BuyClicked;

    // ─────────────────────────── animation ───────────────────────────

    class Fade
    {
        public CanvasGroup group;
        public RectTransform rt;
        public Vector2 home, slide;
        public float scaleFrom = 1f;
        public bool on;
        public float t;
    }

    readonly List<Fade> _fades = new();

    Fade AddFade(RectTransform rt, Vector2 slide, float scaleFrom = 1f)
    {
        var f = new Fade { group = rt.gameObject.AddComponent<CanvasGroup>(), rt = rt, home = rt.anchoredPosition, slide = slide, scaleFrom = scaleFrom };
        _fades.Add(f);
        Apply(f);
        return f;
    }

    static void Apply(Fade f)
    {
        float e = 1f - (1f - f.t) * (1f - f.t); // ease out
        f.group.alpha = f.t;
        f.group.interactable = f.on;
        f.group.blocksRaycasts = f.on && f.t > 0.5f;
        f.rt.anchoredPosition = f.home + f.slide * (1f - e);
        if (f.scaleFrom != 1f) f.rt.localScale = Vector3.one * Mathf.Lerp(f.scaleFrom, 1f, e);
        bool visible = f.on || f.t > 0.003f;
        if (f.rt.gameObject.activeSelf != visible) f.rt.gameObject.SetActive(visible);
    }

    static void Show(Fade f, bool on) => f.on = on;

    /// <summary>Jump every section to its target state (no animation).</summary>
    public void Snap()
    {
        foreach (var f in _fades) { f.t = f.on ? 1f : 0f; Apply(f); }
        foreach (var c in GetComponentsInChildren<ChipSizer>(true)) c.Refresh();
        Canvas.ForceUpdateCanvases();
        foreach (var t in GetComponentsInChildren<TMPro.TMP_Text>()) t.ForceMeshUpdate();
        FitPills();
        Canvas.ForceUpdateCanvases();
    }

    /// <summary>
    /// Sizes the prompt and toast pills to their text. Done every frame from the laid-out width, because a
    /// dynamic font measures short on the first frame it meets new glyphs.
    /// </summary>
    void FitPills()
    {
        float pw = 74f + _promptText.preferredWidth + 34f;
        _promptRoot.sizeDelta = new Vector2(Mathf.Max(260f, pw), 66f);
        _promptText.rectTransform.sizeDelta = new Vector2(Mathf.Max(10f, pw - 74f), 50f);
        float tw = _toastText.preferredWidth + 80f;
        _toastRoot.sizeDelta = new Vector2(Mathf.Max(320f, tw), 60f);
        _toastText.rectTransform.sizeDelta = new Vector2(_toastRoot.sizeDelta.x - 20f, 50f);
        if (_menuVenueGlow != null)
            _menuVenueGlow.rectTransform.sizeDelta = new Vector2(Mathf.Min(600f, _menuVenue.preferredWidth) + 120f, 70f);
    }

    void LateUpdate() => FitPills();

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        foreach (var f in _fades)
        {
            float target = f.on ? 1f : 0f;
            if (Mathf.Approximately(f.t, target)) continue;
            f.t = Mathf.MoveTowards(UIKit.Damp(f.t, target, 14f, dt), target, dt * 0.5f);
            Apply(f);
        }
        // Last call: the clock card breathes red.
        if (_lastCallPassed && _clockPanel != null)
            UIKit.TintPanel(_clockPanel, UIKit.Bad, 0.18f + 0.22f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f)));
    }

    // ─────────────────────────── build ───────────────────────────

    public static HudView Create(Camera previewCamera = null)
    {
        UIKit.EnsureEventSystem();
        var canvas = UIKit.MakeCanvas("Crawl HUD", 10, previewCamera);
        var v = canvas.gameObject.AddComponent<HudView>();
        v.Build();
        return v;
    }

    HudMode _mode = HudMode.Hidden;
    Fade _briefing, _clock, _quota, _feed, _wallet, _compass, _endRun, _prompt, _toast, _menu, _results, _hints;

    // Briefing
    TextMeshProUGUI _bNight, _bCity, _bTagline, _bMeet, _bHostNote;
    readonly TextMeshProUGUI[] _bStat = new TextMeshProUGUI[4];
    UIKit.ButtonRefs _bDifferent, _bLayout, _bStart;
    TextMeshProUGUI _hintMouse;

    // Run
    RectTransform _clockPanel;
    TextMeshProUGUI _clockText, _nextText, _quotaHeader, _quotaValue, _drinksText;
    RectTransform _quotaMet;
    Image _progressFill, _lastCallTick;
    RectTransform _progressTrack;
    readonly List<Image> _pips = new();
    RectTransform _pipRow;
    bool _lastCallPassed;

    readonly List<(RectTransform root, CanvasGroup group, Image bar, Image icon, TextMeshProUGUI text)> _feedRows = new();

    TextMeshProUGUI _cashText;
    RectTransform _compassRoot, _arrow;
    Image _arrowImg, _compassIcon;
    TextMeshProUGUI _compassLabel, _compassDist;

    // Ordering
    RectTransform _promptRoot, _promptPanel, _promptKey;
    TextMeshProUGUI _promptText;
    RectTransform _toastRoot, _toastPanel;
    TextMeshProUGUI _combatHint;
    RectTransform _combatPanel;
    TextMeshProUGUI _toastText;
    RectTransform _menuRoot;
    TextMeshProUGUI _menuVenue, _menuFooter, _menuCash;
    Image _menuVenueGlow;
    Image _menuDivider;
    readonly List<(UIKit.ButtonRefs btn, CanvasGroup group, Image icon, TextMeshProUGUI name, TextMeshProUGUI blurb, TextMeshProUGUI price)> _menuRows = new();

    // Results
    RectTransform _resultsRoot;
    TextMeshProUGUI _rNight, _rTitle, _rHome;
    (RectTransform root, TextMeshProUGUI label, Image fill) _rStatus, _rScar;
    UIKit.ButtonRefs _rButton;
    readonly List<(RectTransform root, TextMeshProUGUI name, TextMeshProUGUI drinks, (RectTransform root, TextMeshProUGUI label, Image fill) chip)> _rRows = new();

    RectTransform _root;

    void Build()
    {
        _root = UIKit.Node("Root", transform).Fill();
        BuildBriefing();
        BuildRun();
        BuildOrdering();
        BuildResults();
        SetMode(HudMode.Hidden);
        Snap();
    }

    static TextMeshProUGUI L(Transform p, string name, string text, UIKit.Face f, float size, Color c, TextAlignmentOptions a, Vector2 anchor, Vector2 pos, Vector2 sz, Material m = null)
    {
        var t = UIKit.Label(p, name, text, f, size, c, a, m);
        t.rectTransform.At(anchor, pos, sz);
        return t;
    }

    void BuildBriefing()
    {
        const float w = 1000f, h = 392f;
        var card = UIKit.Panel(_root, "Briefing", UIKit.Pink, 0.2f, 22).At(UIKit.Top, new Vector2(0f, -28f), new Vector2(w, h));
        _briefing = AddFade(card, new Vector2(0f, 40f));

        var chip = UIKit.Chip(card, "Night", "NIGHT 1", UIKit.Amber, 32f, 24f);
        chip.root.At(UIKit.Top, new Vector2(0f, -22f), new Vector2(120f, 32f));
        _bNight = chip.label;
        _bCity = L(card, "City", "THE CITY", UIKit.Face.Display, 88f, UIKit.Text, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, -56f), new Vector2(w - 60f, 84f), UIKit.Glowing(UIKit.Face.Display, UIKit.Pink));
        _bCity.characterSpacing = 6f;
        _bTagline = L(card, "Tagline", "", UIKit.Face.Body, 24f, UIKit.Muted, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, -140f), new Vector2(w - 80f, 30f));
        _bTagline.fontStyle = FontStyles.Italic;

        string[] labels = { "BAR QUOTA", "BARS IN TOWN", "LAST CALL", "SUNRISE" };
        const float tileW = 214f, gap = 14f;
        float x0 = -(tileW * 4 + gap * 3) * 0.5f + tileW * 0.5f;
        for (int i = 0; i < 4; i++)
        {
            var tile = UIKit.Img(card, "Stat " + i, UIKit.Rounded(14), new Color(1f, 1f, 1f, 0.05f)).rectTransform;
            tile.At(UIKit.Top, new Vector2(x0 + i * (tileW + gap), -182f), new Vector2(tileW, 76f));
            var border = UIKit.Img(tile, "Border", UIKit.Outline(14, 1.5f), new Color(1f, 1f, 1f, 0.08f));
            border.rectTransform.Fill();
            L(tile, "Label", labels[i], UIKit.Face.Display, 20f, UIKit.Dim, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, -8f), new Vector2(tileW, 22f));
            _bStat[i] = L(tile, "Value", "-", UIKit.Face.Display, 42f, i >= 2 ? UIKit.Amber : UIKit.Text, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, -28f), new Vector2(tileW, 44f));
        }

        var pin = UIKit.Img(card, "Pin", UIKit.Icon("Pin"), Color.white);
        pin.rectTransform.At(UIKit.Top, new Vector2(-w * 0.5f + 70f, -272f), new Vector2(40f, 40f));
        _bMeet = L(card, "Meet", "", UIKit.Face.Body, 25f, UIKit.Text, TextAlignmentOptions.Center, UIKit.Top, new Vector2(10f, -276f), new Vector2(w - 140f, 32f));

        _bDifferent = UIKit.MakeButton(card, "Different City", "DIFFERENT CITY", UIKit.ButtonStyle.Secondary, () => DifferentCity?.Invoke(), 28f);
        _bDifferent.root.At(UIKit.Top, new Vector2(-300f, -318f), new Vector2(230f, 54f));
        _bLayout = UIKit.MakeButton(card, "New Layout", "NEW LAYOUT", UIKit.ButtonStyle.Secondary, () => NewLayout?.Invoke(), 28f);
        _bLayout.root.At(UIKit.Top, new Vector2(-55f, -318f), new Vector2(200f, 54f));
        _bStart = UIKit.MakeButton(card, "Start", "START THE CRAWL", UIKit.ButtonStyle.Primary, () => StartRun?.Invoke(), 34f);
        _bStart.root.At(UIKit.Top, new Vector2(250f, -314f), new Vector2(340f, 62f));
        _bHostNote = L(card, "Host Note", "The host can reroll the city", UIKit.Face.Body, 22f, UIKit.Dim, TextAlignmentOptions.Center, UIKit.Top, new Vector2(-180f, -330f), new Vector2(440f, 30f));

        // Key hints under the card.
        var hints = UIKit.Node("Hints", _root).At(UIKit.Top, new Vector2(0f, -436f), new Vector2(900f, 40f));
        _hints = AddFade(hints, new Vector2(0f, 20f));
        var tab = UIKit.KeyCap(hints, "TAB", 34f);
        tab.anchorMin = tab.anchorMax = tab.pivot = UIKit.Center;
        tab.anchoredPosition = new Vector2(-300f, 0f);
        _hintMouse = L(hints, "Mouse", "frees the mouse", UIKit.Face.Body, 22f, UIKit.Muted, TextAlignmentOptions.Left, UIKit.Center, new Vector2(-50f, 0f), new Vector2(380f, 34f));
        var v = UIKit.KeyCap(hints, "V", 34f);
        v.anchorMin = v.anchorMax = v.pivot = UIKit.Center;
        v.anchoredPosition = new Vector2(190f, 0f);
        L(hints, "View", "first / third person", UIKit.Face.Body, 22f, UIKit.Muted, TextAlignmentOptions.Left, UIKit.Center, new Vector2(330f, 0f), new Vector2(240f, 34f));
    }

    void BuildRun()
    {
        // Clock (top centre).
        _clockPanel = UIKit.Panel(_root, "Clock", UIKit.Violet, 0.2f, 22).At(UIKit.Top, new Vector2(0f, -24f), new Vector2(460f, 128f));
        _clock = AddFade(_clockPanel, new Vector2(0f, 30f));
        var moon = UIKit.Img(_clockPanel, "Moon", UIKit.Icon("Moon"), Color.white);
        moon.rectTransform.At(UIKit.Left, new Vector2(22f, 8f), new Vector2(72f, 72f));
        _clockText = L(_clockPanel, "Time", "10:00 PM", UIKit.Face.Display, 80f, UIKit.Text, TextAlignmentOptions.Center, UIKit.Top, new Vector2(30f, -6f), new Vector2(360f, 78f), UIKit.Glowing(UIKit.Face.Display, UIKit.Violet));
        _nextText = L(_clockPanel, "Next", "", UIKit.Face.Display, 25f, UIKit.Muted, TextAlignmentOptions.Center, UIKit.Top, new Vector2(30f, -80f), new Vector2(380f, 28f));
        _progressTrack = UIKit.Img(_clockPanel, "Track", UIKit.Rounded(4), new Color(1f, 1f, 1f, 0.1f)).rectTransform;
        _progressTrack.At(UIKit.Bottom, new Vector2(0f, 12f), new Vector2(400f, 8f));
        _progressFill = UIKit.Img(_progressTrack, "Fill", UIKit.Rounded(4), Color.white);
        _progressFill.gameObject.AddComponent<UIGradient>().Set(UIKit.Cyan, UIKit.Pink, false);
        _progressFill.rectTransform.anchorMin = Vector2.zero;
        _progressFill.rectTransform.anchorMax = new Vector2(0.3f, 1f);
        _progressFill.rectTransform.offsetMin = _progressFill.rectTransform.offsetMax = Vector2.zero;
        _lastCallTick = UIKit.Img(_progressTrack, "Last Call", UIKit.Rounded(3), UIKit.Amber);
        _lastCallTick.rectTransform.At(UIKit.Left, Vector2.zero, new Vector2(5f, 18f));
        _lastCallTick.rectTransform.pivot = new Vector2(0.5f, 0.5f);

        // Bars quota (top left).
        var q = UIKit.Panel(_root, "Quota", UIKit.Pink, 0.16f, 20).At(UIKit.TopLeft, new Vector2(28f, -24f), new Vector2(380f, 178f));
        _quota = AddFade(q, new Vector2(-40f, 0f));
        _quotaHeader = L(q, "Header", "NIGHT 1 · THE CITY", UIKit.Face.Display, 22f, UIKit.Dim, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(24f, -16f), new Vector2(340f, 24f));
        L(q, "Bars", "BARS", UIKit.Face.Display, 30f, UIKit.Muted, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(24f, -66f), new Vector2(80f, 32f));
        _quotaValue = L(q, "Value", "0 / 3", UIKit.Face.Display, 76f, UIKit.Text, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(98f, -38f), new Vector2(200f, 76f), UIKit.Glowing(UIKit.Face.Display, UIKit.Pink));
        var met = UIKit.Chip(q, "Met", "QUOTA MET", UIKit.Good, 30f, 22f);
        met.root.At(UIKit.TopRight, new Vector2(-20f, -60f), new Vector2(120f, 30f));
        _quotaMet = met.root;
        _pipRow = UIKit.Node("Pips", q).At(UIKit.TopLeft, new Vector2(24f, -122f), new Vector2(200f, 22f));
        var beer = UIKit.Img(q, "Beer", UIKit.Icon("Beer"), Color.white);
        beer.rectTransform.At(UIKit.TopRight, new Vector2(-118f, -112f), new Vector2(46f, 46f));
        _drinksText = L(q, "Drinks", "0", UIKit.Face.Display, 34f, UIKit.Amber, TextAlignmentOptions.Left, UIKit.TopRight, new Vector2(-18f, -120f), new Vector2(98f, 34f));

        // Feed (right, under the session bar).
        var feed = UIKit.Node("Feed", _root).At(UIKit.TopRight, new Vector2(-28f, -170f), new Vector2(500f, 300f));
        _feed = AddFade(feed, new Vector2(40f, 0f));
        for (int i = 0; i < 6; i++)
        {
            var row = UIKit.Node("Row " + i, feed).At(UIKit.TopRight, new Vector2(0f, -i * 50f), new Vector2(500f, 44f));
            var g = row.gameObject.AddComponent<CanvasGroup>();
            var bg = UIKit.Img(row, "Fill", UIKit.Rounded(12), UIKit.A(UIKit.Ink, 0.78f));
            bg.rectTransform.Fill();
            var bar = UIKit.Img(row, "Bar", UIKit.Rounded(3), UIKit.Pink);
            bar.rectTransform.At(UIKit.Left, new Vector2(8f, 0f), new Vector2(5f, 28f));
            var icon = UIKit.Img(row, "Icon", UIKit.Icon("Beer"), Color.white);
            icon.rectTransform.At(UIKit.Left, new Vector2(18f, 0f), new Vector2(36f, 36f));
            var text = L(row, "Text", "", UIKit.Face.Body, 21f, UIKit.Text, TextAlignmentOptions.Left, UIKit.Left, new Vector2(62f, 0f), new Vector2(424f, 40f));
            text.overflowMode = TextOverflowModes.Ellipsis;
            _feedRows.Add((row, g, bar, icon, text));
        }

        // Cash (bottom left).
        var wallet = UIKit.Panel(_root, "Wallet", UIKit.Good, 0.14f, 20).At(UIKit.BottomLeft, new Vector2(28f, 28f), new Vector2(250f, 92f));
        _wallet = AddFade(wallet, new Vector2(-40f, 0f));
        var cash = UIKit.Img(wallet, "Icon", UIKit.Icon("Cash"), Color.white);
        cash.rectTransform.At(UIKit.Left, new Vector2(12f, 0f), new Vector2(74f, 74f));
        L(wallet, "Label", "CASH", UIKit.Face.Display, 20f, UIKit.Dim, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(98f, -8f), new Vector2(120f, 22f));
        _cashText = L(wallet, "Value", "$0", UIKit.Face.Display, 56f, UIKit.Good, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(96f, -32f), new Vector2(150f, 56f), UIKit.Glowing(UIKit.Face.Display, UIKit.Good));

        // Compass (bottom centre).
        _compassRoot = UIKit.Panel(_root, "Compass", UIKit.Cyan, 0.16f, 34).At(UIKit.Bottom, new Vector2(0f, 28f), new Vector2(470f, 76f));
        _compass = AddFade(_compassRoot, new Vector2(0f, -30f));
        var ring = UIKit.Img(_compassRoot, "Ring", UIKit.Circle, UIKit.A(UIKit.Cyan, 0.16f));
        ring.rectTransform.At(UIKit.Left, new Vector2(10f, 0f), new Vector2(58f, 58f));
        var ringLine = UIKit.Img(ring.rectTransform, "Line", UIKit.Outline(32, 3f), UIKit.A(UIKit.Cyan, 0.8f));
        ringLine.rectTransform.Fill();
        _arrowImg = UIKit.Img(ring.rectTransform, "Arrow", UIKit.Arrow, UIKit.Cyan);
        _arrow = _arrowImg.rectTransform;
        _arrow.At(UIKit.Center, Vector2.zero, new Vector2(34f, 34f));
        _compassIcon = UIKit.Img(_compassRoot, "Icon", UIKit.Icon("Pin"), Color.white);
        _compassIcon.rectTransform.At(UIKit.Left, new Vector2(78f, 0f), new Vector2(40f, 40f));
        _compassLabel = L(_compassRoot, "Label", "", UIKit.Face.Display, 32f, UIKit.Text, TextAlignmentOptions.Left, UIKit.Left, new Vector2(124f, 1f), new Vector2(230f, 40f));
        _compassLabel.overflowMode = TextOverflowModes.Ellipsis;
        _compassDist = L(_compassRoot, "Distance", "", UIKit.Face.Display, 30f, UIKit.Cyan, TextAlignmentOptions.Right, UIKit.Right, new Vector2(-24f, 1f), new Vector2(100f, 40f));

        // Debug: end the run (the old scene button).
        var end = UIKit.MakeButton(_root, "End Run", "END RUN", UIKit.ButtonStyle.Ghost, () => EndRun?.Invoke(), 24f);
        end.root.At(UIKit.BottomRight, new Vector2(-28f, 28f), new Vector2(140f, 44f));
        _endRun = AddFade(end.root, Vector2.zero);
    }

    void BuildOrdering()
    {
        // "[E] Order ..." prompt.
        _promptRoot = UIKit.Node("Prompt", _root).At(UIKit.Bottom, new Vector2(0f, 170f), new Vector2(520f, 66f));
        _prompt = AddFade(_promptRoot, new Vector2(0f, -20f));
        _promptPanel = UIKit.Panel(_promptRoot, "Panel", UIKit.Amber, 0.25f, 33).Fill();
        _promptKey = UIKit.KeyCap(_promptRoot, "E", 42f, UIKit.Amber);
        _promptKey.At(UIKit.Left, new Vector2(14f, 2f), _promptKey.sizeDelta);
        _promptText = L(_promptRoot, "Text", "", UIKit.Face.Bold, 28f, UIKit.Text, TextAlignmentOptions.Left, UIKit.Left, new Vector2(74f, 0f), new Vector2(430f, 50f));

        // Toast.
        _combatPanel = UIKit.Panel(_root, "Guard", UIKit.Amber, 0.18f, 20, UIKit.InkSolid)
            .At(UIKit.Center, new Vector2(0f, -146f), new Vector2(280f, 40f));
        _combatHint = L(_combatPanel, "Direction", "", UIKit.Face.Bold, 21f, UIKit.Text,
            TextAlignmentOptions.Center, UIKit.Center, Vector2.zero, new Vector2(500f, 38f));
        _combatPanel.gameObject.SetActive(false);
        _toastRoot = UIKit.Node("Toast", _root).At(UIKit.Bottom, new Vector2(0f, 262f), new Vector2(600f, 60f));
        _toast = AddFade(_toastRoot, new Vector2(0f, -24f), 0.92f);
        _toastPanel = UIKit.Panel(_toastRoot, "Panel", UIKit.Good, 0.25f, 30).Fill();
        _toastText = L(_toastRoot, "Text", "", UIKit.Face.Display, 36f, UIKit.Good, TextAlignmentOptions.Center, UIKit.Center, new Vector2(0f, 0f), new Vector2(580f, 50f));

        // Drinks menu.
        _menuRoot = UIKit.Panel(_root, "Menu", UIKit.Amber, 0.25f, 26, UIKit.InkSolid).At(UIKit.Center, new Vector2(0f, 0f), new Vector2(680f, 640f));
        _menu = AddFade(_menuRoot, new Vector2(0f, -20f), 0.94f);
        L(_menuRoot, "Kicker", "TONIGHT'S MENU", UIKit.Face.Display, 24f, UIKit.Dim, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, -22f), new Vector2(600f, 26f)).characterSpacing = 10f;
        _menuVenueGlow = UIKit.Img(_menuRoot, "Venue Glow", UIKit.Glow(30, 34), UIKit.A(UIKit.Amber, 0.22f));
        _menuVenueGlow.rectTransform.At(UIKit.Top, new Vector2(0f, -48f), new Vector2(400f, 70f));
        _menuVenue = L(_menuRoot, "Venue", "", UIKit.Face.Display, 66f, UIKit.Text, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, -42f), new Vector2(620f, 86f));
        _menuVenue.overflowMode = TextOverflowModes.Ellipsis; // needs the full line height, or Ellipsis hides everything
        _menuDivider = UIKit.Img(_menuRoot, "Divider", UIKit.Rounded(2), Color.white);
        _menuDivider.rectTransform.At(UIKit.Top, new Vector2(0f, -126f), new Vector2(560f, 3f));
        _menuDivider.gameObject.AddComponent<UIGradient>().Set(new Color(1f, 1f, 1f, 0f), Color.white, false);
        _menuFooter = L(_menuRoot, "Footer", "", UIKit.Face.Body, 21f, UIKit.Muted, TextAlignmentOptions.Left, UIKit.BottomLeft, new Vector2(34f, 22f), new Vector2(420f, 30f));
        _menuCash = L(_menuRoot, "Cash", "", UIKit.Face.Display, 32f, UIKit.Good, TextAlignmentOptions.Right, UIKit.BottomRight, new Vector2(-34f, 20f), new Vector2(200f, 34f));
    }

    void EnsureMenuRows(int count)
    {
        while (_menuRows.Count < count)
        {
            int index = _menuRows.Count;
            var b = UIKit.MakeButton(_menuRoot, "Drink " + index, "", UIKit.ButtonStyle.Secondary, () => BuyClicked?.Invoke(index));
            b.root.At(UIKit.Top, new Vector2(0f, -146f - index * 104f), new Vector2(612f, 94f));
            b.fill.color = new Color(1f, 1f, 1f, 0.045f);
            var border = b.root.Find("Border").GetComponent<Image>();
            border.color = new Color(1f, 1f, 1f, 0.1f);
            var g = b.root.gameObject.AddComponent<CanvasGroup>();
            var key = UIKit.KeyCap(b.root, (index + 1).ToString(), 38f);
            key.At(UIKit.Left, new Vector2(18f, 2f), key.sizeDelta);
            var icon = UIKit.Img(b.root, "Icon", null, Color.white);
            icon.rectTransform.At(UIKit.Left, new Vector2(66f, 0f), new Vector2(86f, 86f));
            var name = L(b.root, "Name", "", UIKit.Face.Display, 42f, UIKit.Text, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(164f, -10f), new Vector2(300f, 44f));
            var blurb = L(b.root, "Blurb", "", UIKit.Face.Body, 22f, UIKit.Muted, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(165f, -52f), new Vector2(330f, 34f));
            blurb.overflowMode = TextOverflowModes.Ellipsis;
            var price = L(b.root, "Price", "", UIKit.Face.Display, 54f, UIKit.Amber, TextAlignmentOptions.Right, UIKit.Right, new Vector2(-24f, 0f), new Vector2(120f, 56f), UIKit.Glowing(UIKit.Face.Display, UIKit.Amber));
            _menuRows.Add((b, g, icon, name, blurb, price));
        }
        float h = 146f + count * 104f + 70f;
        _menuRoot.sizeDelta = new Vector2(680f, h);
    }

    void BuildResults()
    {
        _resultsRoot = UIKit.Panel(_root, "Results", UIKit.Pink, 0.25f, 26, UIKit.InkSolid).At(UIKit.Center, new Vector2(0f, 40f), new Vector2(780f, 520f));
        _results = AddFade(_resultsRoot, new Vector2(0f, -30f), 0.95f);
        var chip = UIKit.Chip(_resultsRoot, "Night", "NIGHT 1", UIKit.Amber, 32f, 24f);
        chip.root.At(UIKit.Top, new Vector2(0f, -26f), new Vector2(200f, 32f));
        _rNight = chip.label;
        _rTitle = L(_resultsRoot, "Title", "", UIKit.Face.Display, 92f, UIKit.Text, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, -66f), new Vector2(740f, 92f), UIKit.Glowing(UIKit.Face.Display, UIKit.Pink));
        _rTitle.characterSpacing = 6f;
        _rStatus = UIKit.Chip(_resultsRoot, "Status", "", UIKit.Good, 44f, 34f);
        _rStatus.root.At(UIKit.Top, new Vector2(0f, -170f), new Vector2(300f, 44f));
        _rScar = UIKit.Chip(_resultsRoot, "Scar", "SCAR: LIGHTWEIGHT", UIKit.Bad, 32f, 24f);
        _rScar.root.At(UIKit.Top, new Vector2(0f, -224f), new Vector2(240f, 32f));
        _rHome = L(_resultsRoot, "Home", "", UIKit.Face.Body, 26f, UIKit.Muted, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, -268f), new Vector2(700f, 32f));
        for (int i = 0; i < ConnectionMenu.MaxPlayers; i++)
        {
            var row = UIKit.Img(_resultsRoot, "Row " + i, UIKit.Rounded(12), new Color(1f, 1f, 1f, 0.045f)).rectTransform;
            row.At(UIKit.Top, new Vector2(0f, -316f - i * 58f), new Vector2(680f, 50f));
            var name = L(row, "Name", "", UIKit.Face.Bold, 26f, UIKit.Text, TextAlignmentOptions.Left, UIKit.Left, new Vector2(20f, 0f), new Vector2(300f, 40f));
            var icon = UIKit.Img(row, "Beer", UIKit.Icon("Beer"), Color.white);
            icon.rectTransform.At(UIKit.Left, new Vector2(320f, 0f), new Vector2(40f, 40f));
            var drinks = L(row, "Drinks", "", UIKit.Face.Display, 32f, UIKit.Amber, TextAlignmentOptions.Left, UIKit.Left, new Vector2(366f, 1f), new Vector2(120f, 40f));
            var c = UIKit.Chip(row, "State", "HOME", UIKit.Good, 30f, 22f);
            c.root.At(UIKit.Right, new Vector2(-14f, 0f), new Vector2(100f, 30f));
            _rRows.Add((row, name, drinks, c));
        }
        _rButton = UIKit.MakeButton(_resultsRoot, "Continue", "CONTINUE", UIKit.ButtonStyle.Primary, () => ResultsButton?.Invoke(), 34f);
        _rButton.root.At(UIKit.Bottom, new Vector2(0f, 30f), new Vector2(320f, 62f));
    }

    // ─────────────────────────── API ───────────────────────────

    public void SetMode(HudMode mode)
    {
        _mode = mode;
        Show(_briefing, mode == HudMode.Briefing);
        Show(_hints, mode == HudMode.Briefing);
        bool run = mode == HudMode.Run;
        Show(_clock, run);
        Show(_quota, run);
        Show(_feed, run);
        Show(_endRun, run);
        Show(_results, mode == HudMode.Results);
        bool walking = mode == HudMode.Briefing || run;
        Show(_wallet, walking);
        if (!walking)
        {
            Show(_prompt, false);
            Show(_menu, false);
            Show(_toast, false);
            Show(_compass, false);
        }
    }

    public void SetBriefing(in BriefingData d)
    {
        _bNight.text = $"NIGHT {d.night}";
        _bCity.text = d.city;
        _bTagline.text = d.tagline ?? "";
        _bStat[0].text = $"{d.quota} BARS";
        _bStat[1].text = d.barsInTown.ToString();
        _bStat[2].text = d.lastCall;
        _bStat[3].text = d.sunrise;
        _bMeet.text = $"Meet at <color=#FFC45C>{d.meetingBar}</color> by the taxi. Grab a drink at the bar first.";
        _bDifferent.root.gameObject.SetActive(d.isHost);
        _bLayout.root.gameObject.SetActive(d.isHost);
        _bHostNote.gameObject.SetActive(!d.isHost);
        _hintMouse.text = d.cursorLocked ? "frees the mouse for the buttons" : "or click the street to walk";
    }

    public void SetRun(in RunData d)
    {
        _clockText.text = d.clock;
        _nextText.text = d.next;
        _nextText.color = d.lastCallPassed ? UIKit.Bad : UIKit.Muted;
        if (_lastCallPassed && !d.lastCallPassed) UIKit.TintPanel(_clockPanel, UIKit.Violet, 0.2f);
        _lastCallPassed = d.lastCallPassed;
        _progressFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(d.progress), 1f);
        var tick = _lastCallTick.rectTransform;
        tick.anchorMin = tick.anchorMax = new Vector2(Mathf.Clamp01(d.lastCallMark), 0.5f);
        tick.anchoredPosition = Vector2.zero;

        _quotaHeader.text = $"NIGHT {d.night} · {d.city}";
        bool met = d.bars >= d.quota;
        _quotaValue.text = $"{d.bars}<size=60%><color=#8A80A8> / {d.quota}</color></size>";
        _quotaMet.gameObject.SetActive(met);
        _drinksText.text = d.drinks == 1 ? "1 DRINK" : $"{d.drinks} DRINKS";
        SetPips(d.bars, d.quota);
    }

    void SetPips(int filled, int total)
    {
        total = Mathf.Clamp(total, 0, 12);
        while (_pips.Count < total)
        {
            var pip = UIKit.Img(_pipRow, "Pip", UIKit.Circle, Color.white);
            pip.rectTransform.At(UIKit.Left, new Vector2(_pips.Count * 28f, 0f), new Vector2(20f, 20f));
            var glow = UIKit.Img(pip.rectTransform, "Glow", UIKit.Glow(10, 10), UIKit.A(UIKit.Pink, 0.5f));
            glow.rectTransform.Fill(-10f, -10f, -10f, -10f);
            glow.transform.SetAsFirstSibling();
            _pips.Add(pip);
        }
        for (int i = 0; i < _pips.Count; i++)
        {
            bool show = i < total, on = i < filled;
            _pips[i].gameObject.SetActive(show);
            _pips[i].color = on ? UIKit.Pink : new Color(1f, 1f, 1f, 0.14f);
            _pips[i].transform.GetChild(0).gameObject.SetActive(on);
        }
    }

    public void SetFeed(IReadOnlyList<FeedItem> items)
    {
        for (int i = 0; i < _feedRows.Count; i++)
        {
            var row = _feedRows[i];
            bool on = i < items.Count && items[i].alpha > 0.001f;
            row.root.gameObject.SetActive(on);
            if (!on) continue;
            var it = items[i];
            row.group.alpha = it.alpha;
            row.bar.color = UIKit.Neon(it.color);
            row.icon.sprite = UIKit.DrinkIcon(it.drink);
            row.text.text = it.text;
        }
    }

    public void SetCash(int cash)
    {
        _cashText.text = $"${cash}";
        _menuCash.text = $"YOU HAVE ${cash}";
    }

    public void SetGuard(string text, bool warning)
    {
        bool visible = !string.IsNullOrEmpty(text);
        _combatPanel.gameObject.SetActive(visible);
        if (!visible) return;
        _combatHint.color = warning ? UIKit.Amber : UIKit.Text;
        if (_combatHint.text == text) return;
        _combatHint.text = text;
        _combatPanel.sizeDelta = new Vector2(_combatHint.preferredWidth + 40f, 40f);
    }

    public void SetPrompt(string text, Color accent, string key = "E")
    {
        bool on = text != null;
        Show(_prompt, on);
        if (!on) return;
        var c = UIKit.Neon(accent);
        _promptText.text = text;
        var keyLabel = _promptKey.Find("Text")?.GetComponent<TMPro.TMP_Text>();
        if (keyLabel != null && keyLabel.text != key)
        {
            keyLabel.text = key;
            float h = _promptKey.sizeDelta.y;
            _promptKey.sizeDelta = new Vector2(Mathf.Max(h, keyLabel.GetPreferredValues(key).x + h * 0.6f), h);
        }
        FitPills();
        UIKit.TintPanel(_promptPanel, c, 0.3f);
        var border = _promptKey.Find("Border")?.GetComponent<Image>();
        if (border != null) border.color = c;
    }

    public void SetToast(string text, Color color, float alpha)
    {
        bool on = text != null && alpha > 0.2f; // fades out on its own once the controller's alpha drops
        Show(_toast, on);
        if (!on) return;
        _toastText.text = text;
        FitPills();
        _toastText.color = color;
        UIKit.TintPanel(_toastPanel, color, 0.3f);
    }

    public void SetCompass(bool on, float angle, string label, float meters, bool home)
    {
        Show(_compass, on);
        if (!on) return;
        _arrow.localEulerAngles = new Vector3(0f, 0f, -angle);
        _compassLabel.text = label;
        _compassDist.text = $"{Mathf.RoundToInt(meters)} M";
        var icon = UIKit.Icon(home ? "Home" : "Pin");
        if (_compassIcon.sprite != icon) _compassIcon.sprite = icon;
        var c = home ? UIKit.Amber : UIKit.Cyan;
        _arrowImg.color = c;
        _compassDist.color = c;
    }

    public void SetMenu(bool open, string venue, Color accent, IReadOnlyList<MenuRow> rows)
    {
        Show(_menu, open);
        if (!open || rows == null) return;
        EnsureMenuRows(rows.Count);
        var c = UIKit.Neon(accent);
        _menuVenue.text = venue;
        _menuVenue.color = Color.Lerp(c, Color.white, 0.55f);
        _menuVenueGlow.color = UIKit.A(c, 0.22f);
        _menuDivider.GetComponent<UIGradient>().Set(UIKit.A(c, 0f), UIKit.A(c, 0.9f), false);
        UIKit.TintPanel(_menuRoot, c, 0.28f);
        _menuFooter.text = $"<b>1–{rows.Count}</b> or click to buy  ·  <b>E</b> to close";
        for (int i = 0; i < _menuRows.Count; i++)
        {
            var r = _menuRows[i];
            bool show = i < rows.Count;
            r.btn.root.gameObject.SetActive(show);
            if (!show) continue;
            var d = rows[i];
            bool ok = d.reason == null;
            r.icon.sprite = UIKit.DrinkIcon(d.drink);
            r.name.text = d.name.ToUpperInvariant();
            r.blurb.text = ok ? d.blurb : d.reason;
            r.blurb.color = ok ? UIKit.Muted : UIKit.Bad;
            r.price.text = $"${d.price}";
            r.btn.button.interactable = ok;
            r.group.alpha = ok ? 1f : 0.5f;
        }
    }

    public void SetResults(in ResultsData d)
    {
        _rNight.text = $"NIGHT {d.night} · {d.city}";
        _rTitle.text = d.title;
        var c = d.met ? UIKit.Good : UIKit.Bad;
        _rStatus.label.text = d.met ? $"QUOTA MET  ·  {d.bars} / {d.quota} BARS" : $"MISSED THE QUOTA  ·  {d.bars} / {d.quota} BARS";
        _rStatus.label.color = Color.Lerp(c, Color.white, 0.25f);
        _rStatus.fill.color = UIKit.A(c, 0.16f);
        _rStatus.root.Find("Border").GetComponent<Image>().color = UIKit.A(c, 0.6f);
        _rScar.root.gameObject.SetActive(!d.met);
        _rHome.text = d.playersHome == 1 ? "1 of you made it home." : $"{d.playersHome} of you made it home.";
        float y = d.met ? -224f : -268f;
        _rHome.rectTransform.anchoredPosition = new Vector2(0f, y);
        int rows = d.rows?.Length ?? 0;
        for (int i = 0; i < _rRows.Count; i++)
        {
            var r = _rRows[i];
            bool show = i < rows;
            r.root.gameObject.SetActive(show);
            if (!show) continue;
            var row = d.rows[i];
            r.root.anchoredPosition = new Vector2(0f, y - 50f - i * 58f);
            r.name.text = row.name;
            r.drinks.text = row.drinks == 1 ? "1 DRINK" : $"{row.drinks} DRINKS";
            var sc = row.home ? UIKit.Good : UIKit.Bad;
            r.chip.label.text = row.home ? "HOME" : "WATCHED THE SUNRISE";
            r.chip.label.color = Color.Lerp(sc, Color.white, 0.25f);
            r.chip.fill.color = UIKit.A(sc, 0.16f);
            r.chip.root.Find("Border").GetComponent<Image>().color = UIKit.A(sc, 0.6f);
        }
        float h = -y + 50f + rows * 58f + 120f;
        _resultsRoot.sizeDelta = new Vector2(780f, h);
        _rButton.label.text = d.button;
    }
}
