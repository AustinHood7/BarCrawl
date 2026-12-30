using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The connection screen and the in-game session bar (uGUI, built in code with <see cref="UIKit"/>).
/// A pure view: <see cref="ConnectionMenu"/> owns the session logic, reads the fields and listens to
/// the button events.
///   Menu: the sign, name, Host online / Join with code (Relay), LAN host / join by IP, Solo, status.
///   Session bar (top right, while connected): join code + copy, role, player pips, Leave.
/// </summary>
public class MenuView : MonoBehaviour
{
    public event Action HostOnline, JoinOnline, HostLan, JoinLan, Solo, Leave, CopyCode;
#if UNITY_EDITOR
    public event Action Playground;
#endif

    public TMP_InputField NameField { get; private set; }
    public TMP_InputField CodeField { get; private set; }
    public TMP_InputField IpField { get; private set; }

    RectTransform _menu, _wall, _session, _sessionCodeRow;
    CanvasGroup _menuGroup, _sessionGroup, _formGroup;
    TextMeshProUGUI _status, _lanLabel, _code, _role;
    UIKit.ButtonRefs _copy, _leave;
    readonly Image[] _pips = new Image[ConnectionMenu.MaxPlayers];
    bool _menuOn, _sessionOn;
    float _menuT, _sessionT, _copiedAt = -10f;
    CanvasGroup _fade;
    TextMeshProUGUI _fadeText, _soloLabel;
    bool _fadeOn;

    public static MenuView Create(Camera previewCamera = null)
    {
        UIKit.EnsureEventSystem();
        var canvas = UIKit.MakeCanvas("Connection Menu", 20, previewCamera);
        var v = canvas.gameObject.AddComponent<MenuView>();
        v.Build();
        return v;
    }

    void Build()
    {
        var root = UIKit.Node("Root", transform).Fill();
        BuildMenu(root);
        BuildSession(root);
        // From one house to another.
        var black = UIKit.Img(root, "Fade", null, new Color(.05f, .025f, .04f, 1f), true);
        black.rectTransform.Fill();
        _fade = black.gameObject.AddComponent<CanvasGroup>();
        _fadeText = L(black.transform, "Text", "", UIKit.Face.Display, 44f, UIKit.Muted, TextAlignmentOptions.Center, UIKit.Center, Vector2.zero, new Vector2(1500f, 60f));
        ShowMenu(false);
        ShowSession(false, null, "", 0);
        Snap();
    }

    static TextMeshProUGUI L(Transform p, string name, string text, UIKit.Face f, float size, Color c, TextAlignmentOptions a, Vector2 anchor, Vector2 pos, Vector2 sz, Material m = null)
    {
        var t = UIKit.Label(p, name, text, f, size, c, a, m);
        t.rectTransform.At(anchor, pos, sz);
        return t;
    }

    void BuildMenu(RectTransform root)
    {
        _menu = UIKit.Node("Menu", root).Fill();
        _menuGroup = _menu.gameObject.AddComponent<CanvasGroup>();

        // Without a session there is nothing behind the menu, so the title picture is.
        _wall = UIKit.Node("Wall", _menu).Fill();
        TitleView.Picture(_wall);

        // Backdrop: darken the scene, heavier at the bottom.
        var shade = UIKit.Img(_menu, "Shade", null, Color.white, true);
        shade.rectTransform.Fill();
        shade.gameObject.AddComponent<UIGradient>().Set(new Color(0.08f, 0.04f, 0.07f, 0.45f), new Color(0.08f, 0.04f, 0.06f, 0.82f), true);

        var logo = UIKit.Img(_menu, "Logo", UIKit.Art("UI/Logo"), Color.white);
        logo.rectTransform.At(UIKit.TopLeft, new Vector2(150f, 6f), new Vector2(480f, 300f));

        const float w = 640f, h = 610f;
        var card = UIKit.Panel(_menu, "Card", UIKit.Pink, 0.22f).At(UIKit.TopLeft, new Vector2(70f, -300f), new Vector2(w, h));
        _formGroup = card.gameObject.AddComponent<CanvasGroup>();
        float x = 40f, cw = w - 80f, y = -30f;

        L(card, "Name Label", "YOUR NAME", UIKit.Face.Display, 24f, UIKit.Dim, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(x, y), new Vector2(cw, 26f)).characterSpacing = 6f;
        y -= 30f;
        NameField = UIKit.TextField(card, "Name", "Pick a name", 16);
        ((RectTransform)NameField.transform).At(UIKit.TopLeft, new Vector2(x, y), new Vector2(cw, 58f));
        y -= 84f;

        L(card, "Online Label", "PLAY ONLINE", UIKit.Face.Display, 24f, UIKit.Dim, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(x, y), new Vector2(cw, 26f)).characterSpacing = 6f;
        y -= 32f;
        var host = UIKit.MakeButton(card, "Host Online", "HOST ONLINE CRAWL", UIKit.ButtonStyle.Primary, () => HostOnline?.Invoke(), 38f);
        host.root.At(UIKit.TopLeft, new Vector2(x, y), new Vector2(cw, 68f));
        y -= 84f;
        CodeField = UIKit.TextField(card, "Code", "Join code", 12);
        CodeField.onValidateInput = (text, index, c) => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : '\0';
        ((RectTransform)CodeField.transform).At(UIKit.TopLeft, new Vector2(x, y), new Vector2(cw - 196f, 58f));
        var join = UIKit.MakeButton(card, "Join", "JOIN", UIKit.ButtonStyle.Secondary, () => JoinOnline?.Invoke(), 32f);
        join.root.At(UIKit.TopRight, new Vector2(-x, y), new Vector2(180f, 58f));
        y -= 88f;

        // "or play locally" divider.
        var left = UIKit.Img(card, "Rule L", UIKit.Rounded(1), UIKit.A(UIKit.Muted, 0.3f));
        left.rectTransform.At(UIKit.TopLeft, new Vector2(x, y - 12f), new Vector2(cw * 0.5f - 110f, 2f));
        var right = UIKit.Img(card, "Rule R", UIKit.Rounded(1), UIKit.A(UIKit.Muted, 0.3f));
        right.rectTransform.At(UIKit.TopRight, new Vector2(-x, y - 12f), new Vector2(cw * 0.5f - 110f, 2f));
        L(card, "Or", "OR PLAY LOCALLY", UIKit.Face.Display, 22f, UIKit.Dim, TextAlignmentOptions.Center, UIKit.Top, new Vector2(0f, y), new Vector2(200f, 26f));
        y -= 40f;

        _lanLabel = L(card, "LAN Label", "LAN / DIRECT IP", UIKit.Face.Display, 24f, UIKit.Dim, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(x, y), new Vector2(cw, 26f));
        _lanLabel.characterSpacing = 6f;
        y -= 32f;
        var hostLan = UIKit.MakeButton(card, "Host LAN", "HOST LAN", UIKit.ButtonStyle.Secondary, () => HostLan?.Invoke(), 30f);
        hostLan.root.At(UIKit.TopLeft, new Vector2(x, y), new Vector2(160f, 56f));
        IpField = UIKit.TextField(card, "IP", "127.0.0.1", 40, 28f);
        ((RectTransform)IpField.transform).At(UIKit.TopLeft, new Vector2(x + 172f, y), new Vector2(cw - 172f - 152f, 56f));
        var joinIp = UIKit.MakeButton(card, "Join IP", "JOIN IP", UIKit.ButtonStyle.Secondary, () => JoinLan?.Invoke(), 30f);
        joinIp.root.At(UIKit.TopRight, new Vector2(-x, y), new Vector2(140f, 56f));
        y -= 72f;

        var solo = UIKit.MakeButton(card, "Solo", "PLAY SOLO", UIKit.ButtonStyle.Ghost, () => Solo?.Invoke(), 30f);
        float soloWidth = cw;
#if UNITY_EDITOR
        soloWidth = 194f;
        var lab = UIKit.MakeButton(card, "Combat Playground", "COMBAT PLAYGROUND", UIKit.ButtonStyle.Secondary,
            () => Playground?.Invoke(), 29f);
        lab.root.At(UIKit.TopLeft, new Vector2(x + soloWidth + 14f, y), new Vector2(cw - soloWidth - 14f, 54f));
#endif
        solo.root.At(UIKit.TopLeft, new Vector2(x, y), new Vector2(soloWidth, 54f));
        _soloLabel = solo.label;
        y -= 66f;

        _status = L(card, "Status", "", UIKit.Face.Body, 22f, UIKit.Amber, TextAlignmentOptions.Center, UIKit.TopLeft, new Vector2(x, y), new Vector2(cw, 34f));
        _status.overflowMode = TextOverflowModes.Ellipsis;
        card.sizeDelta = new Vector2(w, -y + 40f);

        L(_menu, "Footer", "1–4 PLAYERS  ·  ONLINE CO-OP  ·  STUMBLE HOME BEFORE SUNRISE", UIKit.Face.Display, 24f, UIKit.A(UIKit.Muted, 0.7f),
            TextAlignmentOptions.Center, UIKit.Bottom, new Vector2(0f, 26f), new Vector2(1200f, 30f)).characterSpacing = 8f;
    }

    void BuildSession(RectTransform root)
    {
        _session = UIKit.Panel(root, "Session", UIKit.Cyan, 0.14f).At(UIKit.TopRight, new Vector2(-28f, -24f), new Vector2(396f, 124f));
        _sessionGroup = _session.gameObject.AddComponent<CanvasGroup>();

        _sessionCodeRow = UIKit.Node("Code Row", _session).At(UIKit.TopLeft, new Vector2(0f, 0f), new Vector2(396f, 58f));
        L(_sessionCodeRow, "Label", "JOIN CODE", UIKit.Face.Display, 20f, UIKit.Dim, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(22f, -20f), new Vector2(110f, 22f));
        _code = L(_sessionCodeRow, "Code", "", UIKit.Face.Display, 44f, UIKit.Text, TextAlignmentOptions.Left, UIKit.TopLeft, new Vector2(122f, -8f), new Vector2(190f, 46f), UIKit.Painted(UIKit.Face.Display));
        _code.characterSpacing = 8f;
        _copy = UIKit.MakeButton(_sessionCodeRow, "Copy", "COPY", UIKit.ButtonStyle.Secondary, () => { CopyCode?.Invoke(); _copiedAt = Time.unscaledTime; }, 22f);
        _copy.root.At(UIKit.TopRight, new Vector2(-18f, -14f), new Vector2(88f, 36f));

        for (int i = 0; i < _pips.Length; i++)
        {
            _pips[i] = UIKit.Img(_session, "Pip " + i, UIKit.Circle, Color.white);
            _pips[i].rectTransform.At(UIKit.BottomLeft, new Vector2(22f + i * 24f, 25f), new Vector2(16f, 16f));
        }
        _role = L(_session, "Role", "", UIKit.Face.Display, 26f, UIKit.Muted, TextAlignmentOptions.Left, UIKit.BottomLeft, new Vector2(22f + _pips.Length * 24f + 8f, 18f), new Vector2(200f, 30f));
        _leave = UIKit.MakeButton(_session, "Leave", "LEAVE", UIKit.ButtonStyle.Ghost, () => Leave?.Invoke(), 22f);
        _leave.root.At(UIKit.BottomRight, new Vector2(-18f, 16f), new Vector2(88f, 36f));
    }

    /// <param name="calling">On the phone at home: the last button hangs up.</param>
    public void ShowMenu(bool on, bool calling = false) { _menuOn = on; _soloLabel.text = calling ? "HANG UP" : "PLAY SOLO"; if (on) _wall.gameObject.SetActive(!calling); }

    /// <summary>Black over everything while one session ends and the next begins.</summary>
    public void Fade(bool on, string text = null) { _fadeOn = on; if (text != null) _fadeText.text = text; }

    public void SetBusy(bool busy) => _formGroup.interactable = !busy;

    public void SetStatus(string text) => _status.text = text ?? "";

    public void SetLanPort(ushort port) => _lanLabel.text = $"LAN / DIRECT IP  ·  PORT {port}";

    public void ShowSession(bool on, string code, string role, int players, bool canLeave = true)
    {
        _sessionOn = on;
        if (!on) return;
        _leave.root.gameObject.SetActive(canLeave);   // alone at home there's nowhere to leave to
        bool hasCode = !string.IsNullOrEmpty(code);
        _sessionCodeRow.gameObject.SetActive(hasCode);
        _session.sizeDelta = new Vector2(396f, hasCode ? 124f : 70f);
        if (hasCode) _code.text = code;
        _copy.label.text = Time.unscaledTime - _copiedAt < 1.5f ? "COPIED" : "COPY";
        _role.text = $"{role.ToUpperInvariant()}  ·  {players}/{ConnectionMenu.MaxPlayers}";
        for (int i = 0; i < _pips.Length; i++)
            _pips[i].color = i < players ? UIKit.Cyan : new Color(1f, 1f, 1f, 0.15f);
    }

    public void Snap()
    {
        _menuT = _menuOn ? 1f : 0f;
        _sessionT = _sessionOn ? 1f : 0f;
        _fade.alpha = _fadeOn ? 1f : 0f;
        Apply();
        Canvas.ForceUpdateCanvases();
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        _menuT = Mathf.MoveTowards(UIKit.Damp(_menuT, _menuOn ? 1f : 0f, 12f, dt), _menuOn ? 1f : 0f, dt * 0.5f);
        _sessionT = Mathf.MoveTowards(UIKit.Damp(_sessionT, _sessionOn ? 1f : 0f, 12f, dt), _sessionOn ? 1f : 0f, dt * 0.5f);
        _fade.alpha = Mathf.MoveTowards(_fade.alpha, _fadeOn ? 1f : 0f, Mathf.Min(dt, .05f) * 4f);
        Apply();
    }

    void Apply()
    {
        _fade.blocksRaycasts = _fadeOn;
        if (_fade.gameObject.activeSelf != (_fadeOn || _fade.alpha > .003f)) _fade.gameObject.SetActive(_fadeOn || _fade.alpha > .003f);
        _menuGroup.alpha = _menuT;
        _menuGroup.blocksRaycasts = _menuOn;
        _menuGroup.interactable = _menuOn;
        if (_menu.gameObject.activeSelf != (_menuOn || _menuT > 0.003f)) _menu.gameObject.SetActive(_menuOn || _menuT > 0.003f);
        _sessionGroup.alpha = _sessionT;
        _sessionGroup.blocksRaycasts = _sessionOn;
        _sessionGroup.interactable = _sessionOn;
        if (_session.gameObject.activeSelf != (_sessionOn || _sessionT > 0.003f)) _session.gameObject.SetActive(_sessionOn || _sessionT > 0.003f);
    }
}
