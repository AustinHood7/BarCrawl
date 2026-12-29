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
///   Run: clock + night progress (top centre), crew earnings (top left), drink feed (right), cash (bottom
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
        /// <summary>Tonight's target in dollars (0 = the plain one for this quota). Core Mode: see CoreMode.</summary>
        public int goal, crewSize;
        public bool core, canSwitch;
        /// <summary>The crew has a house (the city was picked there), and is in it right now.</summary>
        public bool hasHouse, inside;
    }

    public struct RunData
    {
        public int night, bars, quota, drinks, crew, secured, carried;
        public float drunk;
        public bool home, trackHome;
        public string city, clock, next, chaosName;
        public int chaos, chaosLevel, goal;
        public bool core;
        /// <summary>Core Mode: your secret dare (null = none).</summary>
        public string dare;
        public bool dareDone;
        public bool lastCallPassed;
        /// <summary>Run progress 0..1 (start → sunrise) and where last call falls on that line.</summary>
        public float progress, lastCallMark;
    }

    public struct FeedItem { public string text; public Color color; public float alpha; public DrinkType drink; }

    public struct MenuRow { public string icon; public DrinkType drink; public string name, blurb, reason; public int price; }

    public struct ResultRow { public string name; public int drinks; public bool home; }

    public struct ResultsData
    {
        public int night, bars, quota, playersHome, secured, carried, lifetime, bonus;
        /// <summary>How sloshed you got home (Sloshed.Tier; -1 = you didn't) and the powers you keep.</summary>
        public int tier;
        public bool hauled;   // dragged in by a friend
        public string kept;
        public bool client, banked;
        public string city, title, button;
        public bool met, core, over;
        /// <summary>Core Mode: bottle caps you have, got tonight, and for what.</summary>
        public int caps, capsTonight;
        public string capsWhy;
        public int goal;
        public ResultRow[] rows; // null for clients (only the host knows everyone)
    }

    static int Goal(int goal, int quota) => goal > 0 ? goal : NightManager.Target(quota);

    public event Action SwitchCore, DifferentCity, NewLayout, StartRun, ToggleRoute, CycleMixer, ResultsButton;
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
        float height = _promptText.text.Contains("\n") ? 92f : 66f;
        float pw = 94f + _promptText.preferredWidth + 34f;
        _promptRoot.sizeDelta = new Vector2(Mathf.Max(260f, pw), height);
        _promptText.rectTransform.sizeDelta = new Vector2(Mathf.Max(10f, pw - 94f), height - 8f);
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
    Fade _briefing, _clock, _quota, _feed, _wallet, _compass, _routeFade, _prompt, _toast, _menu, _results, _hints, _house;
    TextMeshProUGUI _houseTop, _houseLine, _houseHint;

    // Briefing
    TextMeshProUGUI _bNight, _bCity, _bTagline, _bMeet, _bHostNote;
    readonly TextMeshProUGUI[] _bStat = new TextMeshProUGUI[4];
    UIKit.ButtonRefs _bDifferent, _bLayout, _bStart, _locker, _bCore;
    TextMeshProUGUI _ammo;
    int _shownReserve;
    TextMeshProUGUI _hintMouse;

    // Run
    RectTransform _clockPanel;
    TextMeshProUGUI _clockText, _nextText, _quotaHeader, _quotaValue, _drinksText;
    RectTransform _quotaMet;
    Image _progressFill, _lastCallTick;
    RectTransform _progressTrack;
    TextMeshProUGUI _chaosText;
    readonly Image[] _chaosBars = new Image[4];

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
    TextMeshProUGUI _menuKicker, _goodsText;
    UIKit.ButtonRefs _mixerButton, _route;
    Image _weaponSight;
    TextMeshProUGUI _rewardText, _mixHint;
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
        BuildHouse();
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

        string[] labels = { "CREW TARGET", "BARS IN TOWN", "LAST CALL", "SUNRISE" };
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

        _locker = UIKit.MakeButton(card,"Locker","",UIKit.ButtonStyle.Secondary,() => NetworkPlayer.Local?.CycleLoadout(),25f);
        _locker.root.At(UIKit.Top,new Vector2(0,-460),new Vector2(750,52));

        _bCore = UIKit.MakeButton(card, "Core Mode", "", UIKit.ButtonStyle.Secondary, () => SwitchCore?.Invoke(), 25f);
        _bCore.root.At(UIKit.Top, new Vector2(0f, -460f), new Vector2(750f, 52f));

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

    // Core Mode, at home: tonight and what to go after next, in two lines out of the way.
    void BuildHouse()
    {
        var bar = UIKit.Panel(_root, "House", UIKit.Good, 0.16f, 20).At(UIKit.Top, new Vector2(0f, -24f), new Vector2(860f, 92f));
        _house = AddFade(bar, new Vector2(0f, 30f));
        _houseTop = L(bar, "Night", "", UIKit.Face.Display, 32f, UIKit.Text, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, -10f), new Vector2(820f, 38f));
        _houseLine = L(bar, "Next", "", UIKit.Face.Body, 24f, UIKit.Amber, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, -48f), new Vector2(820f, 32f));
        _houseHint = L(bar, "Hint", "", UIKit.Face.Body, 20f, UIKit.Muted, TextAlignmentOptions.Center, UIKit.Bottom, new Vector2(0f, -32f), new Vector2(400f, 28f));
    }

    /// <summary>While this is on, the briefing card stays away.</summary>
    public void SetHouse(bool on, string top, string line, string hint)
    {
        Show(_house, on);
        if (!on) return;
        Show(_briefing, false);
        Show(_hints, false);
        _houseTop.text = top;
        _houseLine.text = line;
        _houseHint.text = hint;
    }

    void BuildRun()
    {
        // Clock (top centre).
        _clockPanel = UIKit.Panel(_root, "Clock", UIKit.Violet, 0.2f, 22).At(UIKit.Top, new Vector2(0f, -24f), new Vector2(460f, 128f));
        var heat = UIKit.Panel(_clockPanel, "Chaos", UIKit.Violet, .22f, 16)
            .At(UIKit.Top, new Vector2(0,-135), new Vector2(386,44));
        _chaosText = L(heat,"Level","",UIKit.Face.Display,28,UIKit.Text,TextAlignmentOptions.Center,
            UIKit.Left,new Vector2(8,0),new Vector2(228,38));
        for (int i=0;i<_chaosBars.Length;i++)
        {
            var segment=UIKit.Img(heat,"Segment",UIKit.Rounded(3),new Color(1,1,1,.2f));
            segment.rectTransform.At(UIKit.Left,new Vector2(244+32*i,0),new Vector2(27,12));
            var fill=UIKit.Img(segment.rectTransform,"Fill",UIKit.Rounded(3),UIKit.Cyan);
            fill.rectTransform.At(UIKit.Left,Vector2.zero,new Vector2(27,12));
            _chaosBars[i]=fill;
        }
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
        _quotaValue = L(q, "Crew", "", UIKit.Face.Display, 48f, UIKit.Text, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(24f,-44f), new Vector2(335f,54f));
        var met = UIKit.Chip(q,"Met","SECURED",UIKit.Good,30f,22f);
        met.root.At(UIKit.TopRight,new Vector2(-24f,-12f),new Vector2(92f,30f));
        _quotaMet = met.root;
        _drinksText = L(q,"Haul","",UIKit.Face.Bold,22f,UIKit.Amber,TextAlignmentOptions.Left,UIKit.TopLeft,new Vector2(24f,-102f),new Vector2(340f,65f));

        var ammo = UIKit.Panel(q,"Magazine",UIKit.Amber,.16f,16).At(UIKit.TopLeft,new Vector2(0,-188),new Vector2(380,76));
        _ammo = L(ammo,"Ammo","",UIKit.Face.Bold,22f,UIKit.Text,TextAlignmentOptions.Left,UIKit.TopLeft,new Vector2(24,-6),new Vector2(335,64));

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

        _goodsText = L(_root, "Goods", "", UIKit.Face.Bold, 21f, UIKit.Good, TextAlignmentOptions.BottomLeft, UIKit.BottomLeft, new Vector2(34f, 118f), new Vector2(620f, 30f));
        // How sloshed you are and what it's worth at the front door.
        _sloshed = UIKit.Panel(_root, "Sloshed", UIKit.Cyan, 0.2f, 16).At(UIKit.TopLeft, new Vector2(28f, -210f), new Vector2(380f, 84f));
        _sloshedFade = AddFade(_sloshed, new Vector2(-40f, 0f));
        _sloshedName = L(_sloshed, "Tier", "", UIKit.Face.Display, 32f, UIKit.Text, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(18f, -8f), new Vector2(170f, 36f));
        _sloshedPay = L(_sloshed, "Pay", "", UIKit.Face.Bold, 17f, UIKit.Muted, TextAlignmentOptions.Right, UIKit.TopRight, new Vector2(-18f, -14f), new Vector2(230f, 24f));
        var gauge = UIKit.Img(_sloshed, "Track", UIKit.Rounded(4), new Color(1f, 1f, 1f, 0.12f)).rectTransform;
        gauge.At(UIKit.Bottom, new Vector2(0f, 16f), new Vector2(344f, 10f));
        _sloshedFill = UIKit.Img(gauge, "Fill", UIKit.Rounded(4), Color.white);
        _sloshedFill.rectTransform.At(UIKit.Left, Vector2.zero, new Vector2(0f, 10f));
        for (int i = 1; i <= Sloshed.Top; i++)
            UIKit.Img(gauge, "Tick", UIKit.Rounded(3), new Color(1f, 1f, 1f, 0.7f)).rectTransform.At(UIKit.Left, new Vector2(344f * Sloshed.Start(i) - 1.5f, 0f), new Vector2(3f, 18f));

        // Your secret for tonight, right under it.
        _dare = UIKit.Panel(_sloshed, "Dare", UIKit.Pink, 0.14f, 16).At(UIKit.TopLeft, new Vector2(0f, -94f), new Vector2(380f, 84f));
        _dareHead = L(_dare, "Head", "", UIKit.Face.Display, 20f, UIKit.Pink, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(18f, -8f), new Vector2(344f, 24f));
        _dareText = L(_dare, "What", "", UIKit.Face.Bold, 20f, UIKit.Text, TextAlignmentOptions.TopLeft, UIKit.TopLeft, new Vector2(18f, -31f), new Vector2(344f, 48f));
        _dareText.textWrappingMode = TextWrappingModes.Normal;

        _perkText = L(_root, "Mix", "", UIKit.Face.Bold, 23f, UIKit.Text, TextAlignmentOptions.BottomRight,
            UIKit.BottomRight,new Vector2(-30f,130f),new Vector2(610f,186f));
        _perkText.raycastTarget = false;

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

        _weaponSight = UIKit.Img(_root,"Weapon sight",UIKit.Circle,Color.white);
        _weaponSight.rectTransform.At(UIKit.Center,Vector2.zero,new Vector2(6,6));
        _weaponSight.raycastTarget = false;
        _route = UIKit.MakeButton(_root,"Route","TRACK HOME",UIKit.ButtonStyle.Secondary,() => ToggleRoute?.Invoke(),24f);
        _route.root.At(UIKit.BottomRight,new Vector2(-28f,28f),new Vector2(212f,50f));
        _routeFade = AddFade(_route.root,Vector2.zero);
    }

    void BuildOrdering()
    {
        // "[E] Order ..." prompt.
        _promptRoot = UIKit.Node("Prompt", _root).At(UIKit.Bottom, new Vector2(0f, 149f), new Vector2(520f, 66f));
        _prompt = AddFade(_promptRoot, new Vector2(0f, -20f));
        _promptPanel = UIKit.Panel(_promptRoot, "Panel", UIKit.Amber, 0.25f, 33).Fill();
        _promptKey = UIKit.KeyCap(_promptRoot, "E", 42f, UIKit.Amber);
        _promptKey.At(UIKit.Left, new Vector2(14f, 2f), _promptKey.sizeDelta);
        _promptText = L(_promptRoot, "Text", "", UIKit.Face.Bold, 28f, UIKit.Text, TextAlignmentOptions.Left, UIKit.Left, new Vector2(94f, 0f), new Vector2(430f, 50f));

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
        _menuKicker = L(_menuRoot, "Kicker", "TONIGHT'S MENU", UIKit.Face.Display, 24f, UIKit.Dim, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, -22f), new Vector2(600f, 26f));
        _menuKicker.characterSpacing = 8f;
        _menuVenueGlow = UIKit.Img(_menuRoot, "Venue Glow", UIKit.Glow(30, 34), UIKit.A(UIKit.Amber, 0.22f));
        _menuVenueGlow.rectTransform.At(UIKit.Top, new Vector2(0f, -48f), new Vector2(400f, 70f));
        _menuVenue = L(_menuRoot, "Venue", "", UIKit.Face.Display, 66f, UIKit.Text, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, -42f), new Vector2(620f, 86f));
        _menuVenue.overflowMode = TextOverflowModes.Ellipsis; // needs the full line height, or Ellipsis hides everything
        _menuDivider = UIKit.Img(_menuRoot, "Divider", UIKit.Rounded(2), Color.white);
        _menuDivider.rectTransform.At(UIKit.Top, new Vector2(0f, -126f), new Vector2(560f, 3f));
        _menuDivider.gameObject.AddComponent<UIGradient>().Set(new Color(1f, 1f, 1f, 0f), Color.white, false);
        _mixerButton = UIKit.MakeButton(_menuRoot,"Mixer","",UIKit.ButtonStyle.Secondary,() => CycleMixer?.Invoke(),26f);
        _mixerButton.root.At(UIKit.Top,new Vector2(0f,-143f),new Vector2(612f,52f));
        _rewardText = L(_menuRoot,"Reward","",UIKit.Face.Bold,22f,UIKit.Good,TextAlignmentOptions.Center,UIKit.Top,new Vector2(0f,-201f),new Vector2(614f,34f));
        _mixHint = L(_menuRoot,"Mixer rule","",UIKit.Face.Body,20f,UIKit.Muted,TextAlignmentOptions.Center,UIKit.Top,new Vector2(0f,-232f),new Vector2(610f,30f));
        _menuFooter = L(_menuRoot, "Footer", "", UIKit.Face.Body, 21f, UIKit.Muted, TextAlignmentOptions.Left, UIKit.BottomLeft, new Vector2(34f, 22f), new Vector2(420f, 30f));

        _menuCash = L(_menuRoot, "Cash", "", UIKit.Face.Display, 32f, UIKit.Good, TextAlignmentOptions.Right, UIKit.BottomRight, new Vector2(-34f, 20f), new Vector2(200f, 34f));
    }


    void EnsureMenuRows(int count)
    {
        while (_menuRows.Count < count)
        {
            int index = _menuRows.Count;
            var b = UIKit.MakeButton(_menuRoot, "Drink " + index, "", UIKit.ButtonStyle.Secondary, () => BuyClicked?.Invoke(index));
            b.root.At(UIKit.Top, new Vector2(0f, -268f - index * 94f), new Vector2(612f, 87f));
            b.fill.color = new Color(1f, 1f, 1f, 0.045f);
            var border = b.root.Find("Border").GetComponent<Image>();
            border.color = new Color(1f, 1f, 1f, 0.1f);
            var g = b.root.gameObject.AddComponent<CanvasGroup>();
            var key = UIKit.KeyCap(b.root, (index + 1).ToString(), 38f);
            key.At(UIKit.Left, new Vector2(18f, 2f), key.sizeDelta);
            var icon = UIKit.Img(b.root, "Icon", null, Color.white);
            icon.rectTransform.At(UIKit.Left, new Vector2(70f, 0f), new Vector2(76f, 76f));
            var name = L(b.root, "Name", "", UIKit.Face.Display, 31f, UIKit.Text, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(164f, -2f), new Vector2(330f, 38f));
            var blurb = L(b.root, "Blurb", "", UIKit.Face.Body, 20f, UIKit.Muted, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(165f, -34f), new Vector2(330f, 52f));
            blurb.overflowMode = TextOverflowModes.Ellipsis;
            var price = L(b.root, "Price", "", UIKit.Face.Display, 54f, UIKit.Amber, TextAlignmentOptions.Right, UIKit.Right, new Vector2(-24f, 0f), new Vector2(120f, 56f), UIKit.Glowing(UIKit.Face.Display, UIKit.Amber));
            _menuRows.Add((b, g, icon, name, blurb, price));
        }
        float h = 268f + count * 94f + 66f;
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
        _rStatus.root.At(UIKit.Top, new Vector2(0f, -170f), new Vector2(550f, 44f));
        _rScar = UIKit.Chip(_resultsRoot, "Scar", "TARGET MISSED", UIKit.Bad, 32f, 24f);
        _rScar.root.At(UIKit.Top, new Vector2(0f, -224f), new Vector2(240f, 32f));
        _rHome = L(_resultsRoot, "Home", "", UIKit.Face.Body, 26f, UIKit.Muted, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, -268f), new Vector2(720f, 108f));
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
        Show(_house, false);
        Show(_hints, mode == HudMode.Briefing);
        bool run = mode == HudMode.Run;
        Show(_clock, run);
        Show(_quota, run);
        Show(_sloshedFade, run);
        Show(_feed, run);
        Show(_routeFade, run);
        var wielder = NetworkPlayer.Local;
        _weaponSight.gameObject.SetActive((run || mode == HudMode.Briefing) && wielder && (wielder.Armed || wielder.CarriesPlunger) &&
            !wielder.Controller.InputBlocked && !wielder.Controller.OrderPointingAt.HasValue && !wielder.Controller.IsFallen);
        Show(_results, mode == HudMode.Results);
        bool walking = mode == HudMode.Briefing || run;
        Show(_wallet, walking);
        _perkText.gameObject.SetActive(walking);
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
        var player = NetworkPlayer.Local;
        var stash = player ? player.Stash : default;
        bool locker = !d.core && stash.Bats + stash.Pistols > 0;
        _locker.root.gameObject.SetActive(locker);
        _bCore.root.gameObject.SetActive(d.canSwitch && d.isHost || d.core);
        _bCore.button.interactable = d.canSwitch && d.isHost;
        _bCore.root.anchoredPosition = new Vector2(0f, locker ? -520f : -460f);
        _bCore.label.text = d.core ? $"CORE MODE   ON      ·      {(d.crewSize == 1 ? "MISS" : $"{d.crewSize} PLAYERS   ·   MISS")} THE TARGET AND THE CRAWL IS OVER"
            : "CORE MODE   OFF      ·      FEWER RULES, HIGHER STAKES";
        string choice = stash.Selected == WeaponKind.Pistol ? $"PISTOL  {stash.Loaded} + {stash.Spare}" :
            stash.Selected == WeaponKind.Bat ? "BAT" : "EMPTY HANDS";
        _locker.label.text = player && player.Armed ? "CARRYING STREET GEAR   ·   DROP IT TO USE YOUR LOCKER" :
            $"LOCKER   {stash.Bats} BAT   /   {stash.Pistols} PISTOL      •      BRING   {choice}   >";
        _bNight.text = $"NIGHT {d.night}";
        _bCity.text = d.city;
        _bTagline.text = d.tagline ?? "";
        _bStat[0].text = $"${Goal(d.goal, d.quota)}";
        _bStat[1].text = d.barsInTown.ToString();
        _bStat[2].text = d.lastCall;
        _bStat[3].text = d.sunrise;
        _bMeet.text = $"Meet at <color=#FFC45C>{d.meetingBar}</color> by the taxi. Earn at bars and bring the cash home.";
        if (d.inside && !d.core) _bMeet.text = $"Pick a city on the board. Leave through the <color=#FFC45C>front door</color> and start at {d.meetingBar}.";
        if (d.core) _bMeet.text = "Leave through the <color=#FFC45C>front door</color>. Get as drunk as you dare. Get everyone home.";
        // With a house, the board on its wall is where the city gets picked.
        _bDifferent.root.gameObject.SetActive(d.isHost && !d.hasHouse);
        _bLayout.root.gameObject.SetActive(d.isHost && !d.hasHouse);
        _bHostNote.text = d.hasHouse ? "The host picks the city and leads the way" : "The host can reroll the city";
        _bHostNote.gameObject.SetActive(!d.isHost);
        _bStart.root.gameObject.SetActive(d.isHost || !d.hasHouse);
        _bStart.root.anchoredPosition = new Vector2(d.hasHouse ? 0f : 250f, -314f);
        _bStart.label.text = d.inside && !d.core ? "HEAD OUT" : "START THE CRAWL";
        _hintMouse.text = d.cursorLocked ? "frees the mouse for the buttons" : "or click the street to walk";
    }

    public void SetRun(in RunData d)
    {
        _clockText.text = d.clock;
        var tint=d.chaosLevel switch { 1 => UIKit.Cyan, 2 => UIKit.Amber, 3 => UIKit.Pink, _ => UIKit.Bad };
        _chaosText.transform.parent.gameObject.SetActive(!d.core);
        _chaosText.color=tint;
        _chaosText.text=$"CHAOS {d.chaosLevel}   ·   {d.chaosName}";
        for (int i=0;i<_chaosBars.Length;i++)
        {
            var bar=_chaosBars[i];
            bar.color=tint;
            bar.rectTransform.sizeDelta=new Vector2(27*Mathf.Clamp01((d.chaos-20*i)/20f),12);
        }
        _nextText.text = d.next;
        _nextText.color = d.lastCallPassed ? UIKit.Bad : UIKit.Muted;
        if (_lastCallPassed && !d.lastCallPassed) UIKit.TintPanel(_clockPanel, UIKit.Violet, 0.2f);
        _lastCallPassed = d.lastCallPassed;
        _progressFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(d.progress), 1f);
        var tick = _lastCallTick.rectTransform;
        tick.anchorMin = tick.anchorMax = new Vector2(Mathf.Clamp01(d.lastCallMark), 0.5f);
        tick.anchoredPosition = Vector2.zero;

        int goal = Goal(d.goal, d.quota);
        _quotaHeader.text = $"NIGHT {d.night}   ·   CREW TARGET";
        _quotaValue.text = $"${d.crew} <color=#BBAAD2>/ ${goal}</color>";
        _quotaMet.gameObject.SetActive(d.secured >= goal);
        SetSloshed(d.drunk);
        _dare.gameObject.SetActive(d.dare != null);
        if (d.dare != null)
        {
            _dareHead.text = d.dareDone ? $"DARE DONE   ·   +{Purse.ForDare} CAPS" : $"YOUR SECRET DARE   ·   {Purse.ForDare} CAPS";
            _dareHead.color = d.dareDone ? UIKit.Good : UIKit.Pink;
            _dareText.text = d.dare;
            _dareText.color = d.dareDone ? UIKit.Muted : UIKit.Text;
        }
        int worth = Sloshed.Pay(d.carried, Sloshed.Tier(d.drunk));
        string mine = d.home ? $"You banked ${d.carried}" : worth > d.carried ? $"You carry ${d.carried}, worth ${worth}" : $"You carry ${d.carried}";
        _drinksText.text = $"{mine}   ·   {d.drinks} {(d.drinks == 1 ? "stop" : "stops")}\n" +
            (d.crew >= goal && d.secured < goal ? "Get home to secure the target" : $"Crew banked ${d.secured}");
        _route.label.text = d.trackHome ? "TRACK BARS" : "TRACK HOME";
        _route.button.interactable = !d.home && !d.lastCallPassed;
    }

    RectTransform _sloshed, _dare;
    TextMeshProUGUI _dareHead, _dareText;
    Fade _sloshedFade;
    TextMeshProUGUI _sloshedName, _sloshedPay;
    Image _sloshedFill;
    int _shownTier = -1;
    void SetSloshed(float drunk)
    {
        _sloshedFill.rectTransform.sizeDelta = new Vector2(344f * Mathf.Clamp01(drunk), 10f);
        int tier = Sloshed.Tier(drunk);
        if (tier == _shownTier) return;
        _shownTier = tier;
        var c = Sloshed.Tint(tier);
        _sloshedName.text = Sloshed.Name(tier);
        _sloshedName.color = Color.Lerp(c, Color.white, 0.2f);
        _sloshedPay.text = Sloshed.Promise(tier);
        _sloshedFill.color = c;
        UIKit.TintPanel(_sloshed, c, 0.12f + 0.08f * tier);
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

    DrinkMix _shownMix;
    bool _shownActive;
    int _reloadTenths;
    WeaponKind _shownWeapon;
    int _shownRounds;
    TextMeshProUGUI _perkText;
    public void SetCash(int cash, DrunkPhysics drunk = null, string goods = "")
    {
        if (_goodsText.text != goods) _goodsText.text = goods;
        var mix = drunk ? drunk.Mix : default;
        bool active = drunk && drunk.Drunk >= DrinkMix.Threshold;
        int reload = mix.Move == DrinkMove.Fireball && NetworkPlayer.Local
            ? Mathf.CeilToInt(NetworkPlayer.Local.FireCooldown * 10f) : 0;
        var gear = NetworkPlayer.Local ? NetworkPlayer.Local.Gear : default;
        _ammo.transform.parent.gameObject.SetActive(gear.Kind == WeaponKind.Pistol);
        if (gear.Kind == WeaponKind.Pistol)
        {
            string action = gear.ReloadUntil != 0 ? "Reloading..." : gear.Reserve == 0 ? "Find cyan ammo boxes at bars" :
                gear.Rounds == NightManager.Magazine ? "Magazine full" : "R / X   Reload";
            _ammo.text = $"PISTOL   {gear.Rounds}/{NightManager.Magazine}    ·    {gear.Reserve} spare\n<color=#FFC45C>{action}</color>";
        }
        if (!mix.Equals(_shownMix) || active != _shownActive || reload != _reloadTenths ||
            _shownWeapon != gear.Kind || _shownRounds != gear.Rounds || _shownReserve != gear.Reserve)
        {
            _shownWeapon = gear.Kind;
            _shownRounds = gear.Rounds;
            _shownReserve = gear.Reserve;
            _shownMix = mix;
            _shownActive = active;
            _reloadTenths = reload;
            _perkText.text = drunk ? mix.Summary(drunk.Drunk) : "";
            if (mix.Move == DrinkMove.Fireball)
            {
                string hint = reload > 0 ? $"Fireball ready in {reload * .1f:0.0}s" :
                    gear.Kind == WeaponKind.Pistol && gear.Rounds > 0 ? "F / B: fireball shot (1 round)" :
                    gear.Kind == WeaponKind.Pistol && gear.Reserve > 0 ? "Reload for Fireball shots" :
                    gear.Kind != WeaponKind.None ? "Drop weapon to throw Fireball" : Drinks.Hint(mix.Move);
                _perkText.text = _perkText.text.Replace(Drinks.Hint(mix.Move),hint);
            }
        }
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

    public void SetMenu(bool open, string venue, Color accent, IReadOnlyList<MenuRow> rows, Mixer mixer = Mixer.Plain, int reward = 0, string kicker = null, bool core = false)
    {
        Show(_menu, open);
        _menuKicker.text = kicker ?? "TONIGHT'S MENU";
        if (!open || rows == null) return;
        EnsureMenuRows(rows.Count);
        _mixerButton.label.text = $"F / B   ·   MIXER   <   {Drinks.MixName(mixer).ToUpperInvariant()}{(mixer == Mixer.Plain ? "" : "  +$2")}   >";
        _mixerButton.button.interactable = reward > 0;
        _mixHint.text = mixer switch
        {
            Mixer.SparkDust => "Faster sprints, bad brakes. Jumpy eyes and hands.",
            Mixer.Jellybeans => "Bounce on landing. The street rolls, colours swim.",
            _ => "Try a mixer for +$25. House specials stack."
        };
        // No mixers in Core Mode: the space says what the game is about instead.
        _mixerButton.root.gameObject.SetActive(!core);
        _rewardText.rectTransform.anchoredPosition = new Vector2(0f, core ? -160f : -201f);
        _mixHint.rectTransform.anchoredPosition = new Vector2(0f, core ? -200f : -232f);
        if (core) _mixHint.text = "The drunker you are when you get home, the more it pays.";
        _rewardText.text = reward > 0 ? $"+${reward} for an alcoholic drink   ·   Bank it at home" : core ? "Paid here already. Another round only gets you drunker" : "No more earnings here";
        var c = UIKit.Neon(accent);
        _menuVenue.text = venue;
        _menuVenue.color = Color.Lerp(c, Color.white, 0.55f);
        _menuVenueGlow.color = UIKit.A(c, 0.22f);
        _menuDivider.GetComponent<UIGradient>().Set(UIKit.A(c, 0f), UIKit.A(c, 0.9f), false);
        UIKit.TintPanel(_menuRoot, c, 0.28f);
        _menuFooter.text = $"{(rows.Count > 4 ? "1–4 drinks   ·   click items" : $"1–{rows.Count} or click")}   ·   E close";
        for (int i = 0; i < _menuRows.Count; i++)
        {
            var r = _menuRows[i];
            bool show = i < rows.Count;
            r.btn.root.gameObject.SetActive(show);
            if (!show) continue;
            var d = rows[i];
            bool ok = d.reason == null;
            r.icon.sprite = d.icon != null ? UIKit.Icon(d.icon) : UIKit.DrinkIcon(d.drink);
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
        _rStatus.label.text = $"CREW BANKED  ${d.secured} / ${Goal(d.goal, d.quota)}";
        _rStatus.label.color = Color.Lerp(c, Color.white, 0.25f);
        _rStatus.fill.color = UIKit.A(c, 0.16f);
        _rStatus.root.Find("Border").GetComponent<Image>().color = UIKit.A(c, 0.6f);
        _rScar.root.gameObject.SetActive(!d.met);
        _rHome.text = $"{(d.banked ? "Banked" : "Lost")} ${d.carried}   ·   Lifetime ${d.lifetime}   ·   Next wallet +${d.bonus}";
        if (d.core) _rHome.text = $"{(d.banked ? "Banked" : "Lost")} ${d.carried}   ·   <color=#FFC55C><b>+{d.capsTonight} caps</b>{(d.capsWhy == "" ? "" : $" ({d.capsWhy})")}, you have {d.caps}</color>";
        var saved = NetworkPlayer.Local ? NetworkPlayer.Local.Stash.Saved : WeaponKind.None;
        if (d.banked && saved != WeaponKind.None) _rHome.text += $"   ·   {saved} saved";
        // The receipt: how you came home, what it paid, what's still in your blood tomorrow.
        string state = d.tier < 0 ? "You never made it home. Nothing paid, nothing kept."
            : d.hauled ? (d.core ? $"Dragged home {Sloshed.Name(d.tier)}: {(d.tier == 0 ? "paid" : $"+{Sloshed.BonusPercent(d.tier)}% pay")}" : "Dragged home by your crew: paid, no bonus") : $"Got home {Sloshed.Name(d.tier)}: {(d.tier == 0 ? "no bonus" : $"+{Sloshed.BonusPercent(d.tier)}% pay")}";
        if (d.over) state += $"\nTarget missed. This crawl ends on night {d.night}.";
        else if (d.tier >= 0) state += string.IsNullOrEmpty(d.kept) ? (d.tier < 2 ? "\nGet home drunk to keep a house power" : "\nNo house powers to keep. Try the specials") : $"\nStill yours tomorrow: {d.kept}";
        _rHome.text = $"<color=#{ColorUtility.ToHtmlStringRGB(Sloshed.Tint(Mathf.Max(0, d.tier)))}><b>{state}</b></color>\n{_rHome.text}";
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
            r.root.anchoredPosition = new Vector2(0f, y - 126f - i * 58f);
            r.name.text = row.name;
            r.drinks.text = row.drinks == 1 ? "1 DRINK" : $"{row.drinks} DRINKS";
            var sc = row.home ? UIKit.Good : UIKit.Bad;
            r.chip.label.text = row.home ? "HOME" : "WATCHED THE SUNRISE";
            r.chip.label.color = Color.Lerp(sc, Color.white, 0.25f);
            r.chip.fill.color = UIKit.A(sc, 0.16f);
            r.chip.root.Find("Border").GetComponent<Image>().color = UIKit.A(sc, 0.6f);
        }
        float h = -y + 126f + rows * 58f + 120f;
        _resultsRoot.sizeDelta = new Vector2(780f, h);
        _rButton.label.text = d.client ? "WAITING FOR HOST" : d.button;
        _rButton.button.interactable = !d.client;
    }
}
