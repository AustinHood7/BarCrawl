using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The wardrobe panel (uGUI via <see cref="UIKit"/>, local only): one row per appearance slot the character
/// offers, with ‹ › to step through options, plus Random and Done. CrawlHUD opens it (C, briefing and
/// results), feeds it the local player's look and applies changes through NetworkPlayer.SetAppearance.
/// Also shows a small "[C] Wardrobe" hint while closed and allowed.
/// </summary>
public class WardrobeView : MonoBehaviour
{
    public event Action<AppearanceSlot, int> Step;   // slot, -1 / +1
    public event Action RandomClicked, DoneClicked, SpecialClicked;

    static readonly string[] SlotNames = { "Body", "Skin", "Hair", "Hair colour", "Top", "Top colour", "Bottom", "Bottom colour", "Shoes", "Hat", "Glasses", "Extra", "Eyes", "Shirt", "Face", "Facial hair", "Stubble", "Marks", "Hat colour" };

    static readonly AppearanceSlot[] PaintedOrder = {
        AppearanceSlot.Body, AppearanceSlot.Face, AppearanceSlot.Skin, AppearanceSlot.Eyes,
        AppearanceSlot.Hair, AppearanceSlot.HairColor, AppearanceSlot.Beard, AppearanceSlot.Stubble, AppearanceSlot.Marks, AppearanceSlot.Hat, AppearanceSlot.HatColor, AppearanceSlot.Glasses,
        AppearanceSlot.Accessory, AppearanceSlot.Jacket, AppearanceSlot.Top, AppearanceSlot.TopColor,
        AppearanceSlot.Bottom, AppearanceSlot.BottomColor, AppearanceSlot.Shoes
    };

    RectTransform _panel, _rows, _hint;
    CanvasGroup _panelGroup, _hintGroup;
    TextMeshProUGUI _empty;
    readonly Dictionary<AppearanceSlot, TextMeshProUGUI> _values = new();
    readonly Dictionary<AppearanceSlot, UnityEngine.UI.Image> _swatches = new();
    static bool IsColourSlot(AppearanceSlot s) => s is AppearanceSlot.Skin or AppearanceSlot.HairColor or AppearanceSlot.TopColor or AppearanceSlot.BottomColor or AppearanceSlot.Shoes;
    string _layoutKey;
    bool _open, _hintOn;
    readonly List<(AppearanceSlot slot, UnityEngine.UI.Image back)> _order = new();
    UIKit.ButtonRefs _special;
    int _row = -1;
    public bool CloseUp { get; private set; }

    public static WardrobeView Create()
    {
        UIKit.EnsureEventSystem();
        var canvas = UIKit.MakeCanvas("WardrobeCanvas", 60);
        DontDestroyOnLoad(canvas.gameObject);
        var view = canvas.gameObject.AddComponent<WardrobeView>();
        view.Build(canvas.transform);
        return view;
    }

    void Build(Transform root)
    {
        _panel = UIKit.Panel(root, "Wardrobe", UIKit.Cyan).At(UIKit.Right, new Vector2(-70f, 0f), new Vector2(540f, 820f));
        _panelGroup = _panel.gameObject.AddComponent<CanvasGroup>();
        UIKit.Label(_panel, "Title", "WARDROBE", UIKit.Face.Display, 58f, UIKit.Text, TextAlignmentOptions.Center)
            .rectTransform.At(UIKit.Top, new Vector2(0f, -20f), new Vector2(480f, 64f));
        UIKit.Label(_panel, "Sub", "Pick your look for tonight", UIKit.Face.Body, 22f, UIKit.Muted, TextAlignmentOptions.Center)
            .rectTransform.At(UIKit.Top, new Vector2(0f, -80f), new Vector2(480f, 30f));
        _rows = UIKit.Node("Rows", _panel);
        _rows.Fill(24f, 121f, 24f, 170f);
        var zoom = UIKit.MakeButton(_panel, "Portrait", "FACE  /  FULL OUTFIT", UIKit.ButtonStyle.Ghost,
            () => CloseUp = !CloseUp, 25f);
        zoom.root.At(UIKit.Bottom,new Vector2(0,102),new Vector2(472,46));
        _special = UIKit.MakeButton(_panel, "Special", "SPECIAL PIECES   ·   R / X", UIKit.ButtonStyle.Secondary, () => SpecialClicked?.Invoke(), 27f);
        _special.root.At(UIKit.Bottom, new Vector2(0f, 158f), new Vector2(472f, 50f));
        _empty = UIKit.Label(_panel, "Empty", "This character can't change clothes yet.", UIKit.Face.Body, 24f, UIKit.Muted, TextAlignmentOptions.Center);
        _empty.rectTransform.At(UIKit.Center, Vector2.zero, new Vector2(480f, 60f));
        _empty.textWrappingMode = TextWrappingModes.Normal;

        var random = UIKit.MakeButton(_panel, "Random", "RANDOM", UIKit.ButtonStyle.Secondary, () => RandomClicked?.Invoke(), 30f);
        random.root.At(UIKit.Bottom, new Vector2(-122f, 25f), new Vector2(220f, 58f));
        var done = UIKit.MakeButton(_panel, "Done", "DONE", UIKit.ButtonStyle.Primary, () => DoneClicked?.Invoke(), 30f);
        done.root.At(UIKit.Bottom, new Vector2(122f, 25f), new Vector2(220f, 58f));

        _hint = UIKit.Node("Hint", root).At(UIKit.BottomRight, new Vector2(-150f, 40f), new Vector2(260f, 44f));
        _hintGroup = _hint.gameObject.AddComponent<CanvasGroup>();
        _hintGroup.blocksRaycasts = false;
        UIKit.KeyCap(_hint, "C", 40f, UIKit.Cyan).At(UIKit.Left, new Vector2(6f, 0f), new Vector2(40f, 40f));
        UIKit.Label(_hint, "Text", "WARDROBE", UIKit.Face.Display, 30f, UIKit.Text).rectTransform.At(UIKit.Left, new Vector2(58f, 0f), new Vector2(180f, 40f));

        SetOpen(false, true);
        SetHint(false, true);
    }

    public void SetOpen(bool open, bool instant = false)
    {
        if (open == _open && !instant) return;
        _open = open;
        _panelGroup.alpha = open ? 1f : 0f;
        _panelGroup.interactable = _panelGroup.blocksRaycasts = open;
        _row = -1;
        Mark();
    }

    /// <summary>Special pieces are for sale (only at home).</summary>
    public void SetSpecial(bool on) { if (_special.root.gameObject.activeSelf != on) _special.root.gameObject.SetActive(on); }

    /// <summary>Stick or keys: up and down picks the row, left and right changes it.</summary>
    public void Nav(Vector2Int step)
    {
        if (step == default || _order.Count == 0) return;
        if (_row < 0) _row = 0;
        else if (step.y != 0) _row = (_row + step.y + _order.Count) % _order.Count;
        if (step.x != 0) Step?.Invoke(_order[_row].slot, step.x);
        Mark();
    }

    void Mark() { for (int i = 0; i < _order.Count; i++) if (_order[i].back) _order[i].back.enabled = i == _row; }

    public void SetHint(bool on, bool instant = false)
    {
        if (on == _hintOn && !instant) return;
        _hintOn = on;
        _hintGroup.alpha = on ? 1f : 0f;
    }

    /// <summary>Rebuilds the rows if the character's options changed, then shows the current choices.</summary>
    public void Refresh(IAppearanceTarget target, PlayerAppearance look)
    {
        string key = "";
        if (target != null)
            for (int i = 0; i < PlayerAppearance.SlotCount; i++) key += target.OptionCount((AppearanceSlot)i) + ",";
        if (key != _layoutKey) BuildRows(target, key);
        _empty.gameObject.SetActive(target == null || _values.Count == 0);
        if (target == null) return;
        foreach (var kv in _values)
        {
            int n = Mathf.Max(1, target.OptionCount(kv.Key));
            int idx = look.Get(kv.Key) % n;
            kv.Value.text = target is PaintedOutfit && kv.Key == AppearanceSlot.Hair && PaintedOutfit.HatOn(look)
                ? "Under hat" : target.OptionName(kv.Key, idx);
            if (_swatches.TryGetValue(kv.Key, out var sw) && target is CharacterOutfit outfit) sw.color = outfit.OptionColor(kv.Key, idx);
        }
    }

    void BuildRows(IAppearanceTarget target, string key)
    {
        _layoutKey = key;
        foreach (Transform c in _rows) Destroy(c.gameObject);
        _values.Clear();
        _swatches.Clear();
        _order.Clear();
        _row = -1;
        if (target == null) return;
        float y = 0f;
        int visible = 0;
        for (int i=0; i<PlayerAppearance.SlotCount; i++)
            if (target.OptionCount((AppearanceSlot)i)>0) visible++;
        float rowH = Mathf.Min(58f,480f/Mathf.Max(1,visible));
        for (int index = 0; index < PlayerAppearance.SlotCount; index++)
        {
            var slot = target is PaintedOutfit ? PaintedOrder[index] : (AppearanceSlot)index;
            int i = (int)slot;
            if (target.OptionCount(slot) <= 0) continue;
            var row = UIKit.Node(slot.ToString(), _rows).At(UIKit.TopLeft, new Vector2(0f, -y), new Vector2(492f, rowH - 1f));
            var back = UIKit.Img(row, "Marked", UIKit.Rounded(8), UIKit.A(UIKit.Cyan, .16f));
            back.rectTransform.Fill(-8f, 0f, -8f, 0f);
            back.enabled = false;
            _order.Add((slot, back));
            string title = target is PaintedOutfit ? slot switch
            {
                AppearanceSlot.Accessory => "NECKWEAR",
                AppearanceSlot.Top => "FABRIC",
                AppearanceSlot.Bottom => "LEGWEAR",
                _ => SlotNames[i].ToUpperInvariant()
            } : SlotNames[i].ToUpperInvariant();
            UIKit.Label(row, "Name", title, UIKit.Face.Display, 26f, UIKit.Muted).rectTransform.At(UIKit.Left, new Vector2(0f, 0f), new Vector2(174f, 40f));
            var prev = UIKit.MakeButton(row, "Prev", "<", UIKit.ButtonStyle.Ghost, () => Step?.Invoke(slot, -1), 28f);
            prev.root.At(UIKit.Left, new Vector2(180f, 0f), new Vector2(44f, Mathf.Min(rowH-2,38f)));
            var val = UIKit.Label(row, "Value", "", UIKit.Face.Bold, 24f, UIKit.Text, TextAlignmentOptions.Center);
            val.rectTransform.At(UIKit.Left, new Vector2(224f, 0f), new Vector2(220f, 40f));
            val.overflowMode = TextOverflowModes.Ellipsis;
            var next = UIKit.MakeButton(row, "Next", ">", UIKit.ButtonStyle.Ghost, () => Step?.Invoke(slot, +1), 28f);
            next.root.At(UIKit.Left, new Vector2(448f, 0f), new Vector2(44f, Mathf.Min(rowH-2,38f)));
            _values[slot] = val;
            if (IsColourSlot(slot) && target is CharacterOutfit)
            {
                var sw = UIKit.Img(row, "Swatch", UIKit.Rounded(8), Color.white);
                sw.rectTransform.At(UIKit.Left, new Vector2(230f, 0f), new Vector2(26f, 26f));
                val.rectTransform.At(UIKit.Left, new Vector2(259f, 0f), new Vector2(190f, 40f));
                _swatches[slot] = sw;
            }
            y += rowH;
        }
    }
}
