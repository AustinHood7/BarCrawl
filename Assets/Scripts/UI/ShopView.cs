using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The machine in the crew's house (uGUI via <see cref="UIKit"/>, local only): what bottle caps buy. Click something to see
/// it on yourself first, then buy it, put it on or take it off. CrawlHUD opens it and applies what comes out to the player.
/// </summary>
public class ShopView : MonoBehaviour
{
    /// <summary>Something else is on (or being tried on).</summary>
    public event Action Changed;
    public event Action DoneClicked;

    sealed class Row { public RectTransform root; public Ware ware; public TextMeshProUGUI name, line, price; public UnityEngine.UI.Image border; }

    RectTransform _panel;
    CanvasGroup _group;
    TextMeshProUGUI _caps;
    UIKit.ButtonRefs _act;
    readonly List<Row> _rows = new();
    readonly UIKit.ButtonRefs[] _tabs = new UIKit.ButtonRefs[6];
    public WareSlot Slot { get; private set; }
    public Ware Picked { get; private set; }
    public bool Open { get; private set; }

    /// <summary>What you'd look like: everything you have on, plus whatever is picked.</summary>
    public Outfit Look => Picked == Ware.None ? Purse.Worn : Purse.Worn.With(WareTable.Get(Picked).Slot, Picked);

    public static ShopView Create()
    {
        UIKit.EnsureEventSystem();
        var canvas = UIKit.MakeCanvas("ShopCanvas", 60);
        DontDestroyOnLoad(canvas.gameObject);
        var view = canvas.gameObject.AddComponent<ShopView>();
        view.Build(canvas.transform);
        return view;
    }

    void Build(Transform root)
    {
        const float W = 660f;
        _panel = UIKit.Panel(root, "Shop", UIKit.Pink).At(UIKit.Right, new Vector2(-60f, 0f), new Vector2(W, 900f));
        _group = _panel.gameObject.AddComponent<CanvasGroup>();
        UIKit.Label(_panel, "Title", "THE MACHINE", UIKit.Face.Display, 56f, UIKit.Text).rectTransform.At(UIKit.TopLeft, new Vector2(30f, -20f), new Vector2(360f, 60f));
        _caps = UIKit.Label(_panel, "Caps", "", UIKit.Face.Display, 40f, UIKit.Amber, TextAlignmentOptions.Right);
        _caps.rectTransform.At(UIKit.TopRight, new Vector2(-30f, -26f), new Vector2(280f, 48f));
        UIKit.Label(_panel, "Sub", "Caps are yours for good, whatever happens to the crawl", UIKit.Face.Body, 21f, UIKit.Muted).rectTransform.At(UIKit.TopLeft, new Vector2(30f, -80f), new Vector2(600f, 28f));
        for (int i = 0; i < _tabs.Length; i++)
        {
            var slot = (WareSlot)i;
            _tabs[i] = UIKit.MakeButton(_panel, slot.ToString(), WareTable.SlotName(slot), UIKit.ButtonStyle.Ghost, () => Show(slot), 23f);
            _tabs[i].root.At(UIKit.TopLeft, new Vector2(30f + i * 101f, -122f), new Vector2(95f, 42f));
        }
        for (int i = 0; i < 7; i++)
        {
            var row = new Row();
            var button = UIKit.MakeButton(_panel, "Row " + i, "", UIKit.ButtonStyle.Ghost, () => Pick(row.ware));
            row.root = button.root;
            row.root.At(UIKit.TopLeft, new Vector2(30f, -182f - i * 80f), new Vector2(W - 60f, 74f));
            row.border = row.root.Find("Border").GetComponent<UnityEngine.UI.Image>();
            row.name = UIKit.Label(row.root, "Name", "", UIKit.Face.Display, 30f, UIKit.Text);
            row.name.rectTransform.At(UIKit.TopLeft, new Vector2(18f, -7f), new Vector2(380f, 34f));
            row.line = UIKit.Label(row.root, "Line", "", UIKit.Face.Body, 19f, UIKit.Muted);
            row.line.rectTransform.At(UIKit.TopLeft, new Vector2(18f, -40f), new Vector2(W - 96f, 28f));
            row.price = UIKit.Label(row.root, "Price", "", UIKit.Face.Display, 28f, UIKit.Amber, TextAlignmentOptions.Right);
            row.price.rectTransform.At(UIKit.TopRight, new Vector2(-18f, -7f), new Vector2(200f, 34f));
            _rows.Add(row);
        }
        _act = UIKit.MakeButton(_panel, "Act", "", UIKit.ButtonStyle.Primary, Act, 32f);
        _act.root.At(UIKit.Bottom, new Vector2(-110f, 26f), new Vector2(380f, 62f));
        var done = UIKit.MakeButton(_panel, "Done", "DONE", UIKit.ButtonStyle.Secondary, () => DoneClicked?.Invoke(), 30f);
        done.root.At(UIKit.Bottom, new Vector2(200f, 26f), new Vector2(200f, 62f));
        SetOpen(false, true);
    }

    public void SetOpen(bool open, bool instant = false)
    {
        if (open == Open && !instant) return;
        Open = open;
        _group.alpha = open ? 1f : 0f;
        _group.interactable = _group.blocksRaycasts = open;
        Picked = Ware.None;
        if (open) Show(Slot);
    }

    public void Show(WareSlot slot)
    {
        Slot = slot;
        // Start on what you have on there, so taking it off is one click.
        Picked = Purse.Worn[slot];
        Refresh();
        Changed?.Invoke();
    }

    public void Pick(Ware w)
    {
        Picked = w;
        Refresh();
        Changed?.Invoke();
    }

    /// <summary>The one button: whatever makes sense for the thing that's picked.</summary>
    public void Act()
    {
        if (Picked == Ware.None) return;
        if (!Purse.Owns(Picked)) Purse.Buy(Picked);
        else if (Purse.Worn.Has(Picked)) { Purse.Wear(Picked, false); Picked = Ware.None; }
        else Purse.Wear(Picked, true);
        Refresh();
        Changed?.Invoke();
    }

    void Refresh()
    {
        _caps.text = $"{Purse.Caps} CAPS";
        for (int i = 0; i < _tabs.Length; i++)
        {
            _tabs[i].label.color = (WareSlot)i == Slot ? Color.white : UIKit.Muted;
            _tabs[i].fill.color = new Color(1f, 1f, 1f, (WareSlot)i == Slot ? .10f : .03f);
            _tabs[i].root.Find("Border").GetComponent<UnityEngine.UI.Image>().color = (WareSlot)i == Slot ? UIKit.Pink : new Color(1f, 1f, 1f, .16f);
        }
        int at = 0;
        for (int i = 1; i < WareTable.Count && at < _rows.Count; i++)
        {
            var ware = (Ware)i;
            var info = WareTable.Get(ware);
            if (info.Slot != Slot) continue;
            var row = _rows[at++];
            bool owned = Purse.Owns(ware), worn = Purse.Worn.Has(ware), picked = ware == Picked;
            row.ware = ware;
            row.root.gameObject.SetActive(true);
            row.name.text = info.Name.ToUpperInvariant();
            row.line.text = info.Catch == "" ? info.Does : $"<color=#8FF0B0>{info.Does}.</color>  <color=#FF9A92>{info.Catch}</color>";
            row.price.text = worn ? "ON" : owned ? "YOURS" : $"{info.Price} CAPS";
            row.price.color = worn ? UIKit.Good : owned ? UIKit.Muted : Purse.Caps >= info.Price ? UIKit.Amber : UIKit.Bad;
            row.border.color = picked ? UIKit.Pink : new Color(1f, 1f, 1f, .16f);
        }
        for (; at < _rows.Count; at++) { _rows[at].root.gameObject.SetActive(false); _rows[at].ware = Ware.None; }
        var it = WareTable.Get(Picked);
        bool mine = Purse.Owns(Picked), enough = Purse.Caps >= it.Price;
        _act.label.text = Picked == Ware.None ? "PICK SOMETHING" : mine ? Purse.Worn.Has(Picked) ? "TAKE IT OFF" : "PUT IT ON" : enough ? $"BUY   ·   {it.Price} CAPS" : $"{it.Price - Purse.Caps} CAPS SHORT";
        _act.button.interactable = Picked != Ware.None && (mine || enough);
    }
}
