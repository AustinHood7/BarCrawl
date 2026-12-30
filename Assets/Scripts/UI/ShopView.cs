using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Where bottle caps go (uGUI via <see cref="UIKit"/>, local only). One panel, two places: the machine sells upgrades and gear,
/// the wardrobe sells clothes. Something to wear shows on yourself first, then buy it, put it on or take it off.
/// CrawlHUD opens it, passes on stick and keys, and applies what comes out to the player. House upgrades go to the host.
/// </summary>
public class ShopView : MonoBehaviour
{
    enum Tab { You, House, Feet, Back, Hat, Face, Colour, Falls }

    /// <summary>Something else is on, bought or being tried on.</summary>
    public event Action Changed;
    public event Action DoneClicked, BackClicked;

    sealed class Row { public RectTransform root; public int id; public TextMeshProUGUI name, line, price; public Image border; }

    RectTransform _panel;
    CanvasGroup _group;
    TextMeshProUGUI _title, _sub, _caps;
    UIKit.ButtonRefs _act, _back;
    readonly List<Row> _rows = new();
    readonly UIKit.ButtonRefs[] _tabs = new UIKit.ButtonRefs[8];
    Tab _tab;
    int _shown;
    float _busy;      // a double click is one purchase
    NightManager.HouseState _seen;

    public WareSlot Slot => _tab < Tab.Feet ? WareSlot.Feet : (WareSlot)(_tab - Tab.Feet);
    public Ware Picked { get; private set; }
    /// <summary>The upgrade that's picked, null on the other tabs.</summary>
    public Perk? PickedPerk { get; private set; }
    public bool Open { get; private set; }
    /// <summary>At the wardrobe: only what changes your looks.</summary>
    public bool Clothes { get; private set; }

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

    static string Name(Tab t) => t switch { Tab.You => "YOU", Tab.House => "HOUSE", _ => WareTable.SlotName((WareSlot)(t - Tab.Feet)) };

    void Build(Transform root)
    {
        const float W = 660f;
        _panel = UIKit.Panel(root, "Shop", UIKit.Pink).At(UIKit.Right, new Vector2(-60f, -40f), new Vector2(W, 930f));
        _group = _panel.gameObject.AddComponent<CanvasGroup>();
        _title = UIKit.Label(_panel, "Title", "", UIKit.Face.Display, 56f, UIKit.Text);
        _title.rectTransform.At(UIKit.TopLeft, new Vector2(30f, -20f), new Vector2(360f, 60f));
        _caps = UIKit.Label(_panel, "Caps", "", UIKit.Face.Display, 40f, UIKit.Amber, TextAlignmentOptions.Right);
        _caps.rectTransform.At(UIKit.TopRight, new Vector2(-30f, -26f), new Vector2(280f, 48f));
        _sub = UIKit.Label(_panel, "Sub", "", UIKit.Face.Body, 21f, UIKit.Muted);
        _sub.rectTransform.At(UIKit.TopLeft, new Vector2(30f, -80f), new Vector2(600f, 28f));
        for (int i = 0; i < _tabs.Length; i++)
        {
            var tab = (Tab)i;
            _tabs[i] = UIKit.MakeButton(_panel, tab.ToString(), Name(tab), UIKit.ButtonStyle.Ghost, () => Show(tab), 25f);
            _tabs[i].root.At(UIKit.TopLeft, new Vector2(30f + i % 4 * 151.5f, -120f), new Vector2(145f, 42f));
        }
        for (int i = 0; i < 9; i++)
        {
            var row = new Row();
            int at = i;
            var button = UIKit.MakeButton(_panel, "Row " + i, "", UIKit.ButtonStyle.Ghost, () => PickRow(at));
            row.root = button.root;
            row.root.At(UIKit.TopLeft, new Vector2(30f, -174f - i * 73f), new Vector2(W - 60f, 68f));
            row.border = row.root.Find("Border").GetComponent<Image>();
            row.name = UIKit.Label(row.root, "Name", "", UIKit.Face.Display, 29f, UIKit.Text);
            row.name.rectTransform.At(UIKit.TopLeft, new Vector2(18f, -4f), new Vector2(400f, 34f));
            row.line = UIKit.Label(row.root, "Line", "", UIKit.Face.Body, 19f, UIKit.Muted);
            row.line.rectTransform.At(UIKit.TopLeft, new Vector2(18f, -36f), new Vector2(W - 96f, 28f));
            row.price = UIKit.Label(row.root, "Price", "", UIKit.Face.Display, 27f, UIKit.Amber, TextAlignmentOptions.Right);
            row.price.rectTransform.At(UIKit.TopRight, new Vector2(-18f, -4f), new Vector2(200f, 34f));
            _rows.Add(row);
        }
        _act = UIKit.MakeButton(_panel, "Act", "", UIKit.ButtonStyle.Primary, Act, 30f);
        _back = UIKit.MakeButton(_panel, "Back", "MY CLOTHES", UIKit.ButtonStyle.Secondary, () => BackClicked?.Invoke(), 26f);
        _back.root.At(UIKit.BottomLeft, new Vector2(30f, 24f), new Vector2(160f, 60f));
        var done = UIKit.MakeButton(_panel, "Done", "DONE", UIKit.ButtonStyle.Secondary, () => DoneClicked?.Invoke(), 28f);
        done.root.At(UIKit.BottomRight, new Vector2(-30f, 24f), new Vector2(130f, 60f));
        SetOpen(false, true);
    }

    public void SetOpen(bool open, bool instant = false, bool clothes = false)
    {
        if (open == Open && !instant) return;
        Open = open;
        _group.alpha = open ? 1f : 0f;
        _group.interactable = _group.blocksRaycasts = open;
        Picked = Ware.None;
        PickedPerk = null;
        if (!open) return;
        Clothes = clothes;
        _title.text = clothes ? "SPECIAL PIECES" : "THE MACHINE";
        for (int i = 0; i < _tabs.Length; i++) _tabs[i].root.gameObject.SetActive(i / 4 == (clothes ? 1 : 0));
        _back.root.gameObject.SetActive(clothes);
        _act.root.At(UIKit.BottomLeft, new Vector2(clothes ? 202f : 30f, 24f), new Vector2(clothes ? 286f : 458f, 60f));
        Show((int)_tab / 4 == (clothes ? 1 : 0) ? _tab : clothes ? Tab.Hat : Tab.You);
    }

    public void Show(WareSlot slot) => Show(Tab.Feet + (int)slot);
    public void ShowUpgrades(bool house) => Show(house ? Tab.House : Tab.You);

    void Show(Tab tab)
    {
        _tab = tab;
        // Start on what you have on there, so taking it off is one click.
        Picked = tab < Tab.Feet ? Ware.None : Purse.Worn[Slot];
        PickedPerk = null;
        Refresh();
        Changed?.Invoke();
    }

    public void Pick(Ware w)
    {
        Picked = w;
        PickedPerk = null;
        Refresh();
        Changed?.Invoke();
    }

    public void Pick(Perk p)
    {
        Picked = Ware.None;
        PickedPerk = p;
        Refresh();
    }

    void PickRow(int at) { if (_tab < Tab.Feet) Pick((Perk)_rows[at].id); else Pick((Ware)_rows[at].id); }

    /// <summary>Stick or keys: left and right turns the page, up and down picks.</summary>
    public void Nav(Vector2Int step)
    {
        if (step.x != 0) { int first = Clothes ? 4 : 0; Show((Tab)(first + ((int)_tab - first + step.x + 4) % 4)); }
        else if (step.y != 0 && _shown > 0)
        {
            int at = -1;
            for (int i = 0; i < _shown; i++) if (IsPicked(_rows[i])) at = i;
            PickRow(at < 0 ? step.y > 0 ? 0 : _shown - 1 : (at + step.y + _shown) % _shown);
        }
    }

    bool IsPicked(Row r) => _tab < Tab.Feet ? PickedPerk.HasValue && (int)PickedPerk.Value == r.id : Picked != Ware.None && (int)Picked == r.id;

    static NightManager Night => NightManager.Instance;
    static int Have(Perk p) => PerkTable.Get(p).House ? Night != null ? Night.HouseLevel(p) : 0 : Purse.Perks[p];
    static int Money(Perk p) => PerkTable.Get(p).House ? Night != null ? Night.HouseNow.Fund : 0 : Purse.Caps;
    static string Cost(Perk p, int amount) => PerkTable.Get(p).House ? $"${amount}" : $"{amount} CAPS";

    /// <summary>The one button: whatever makes sense for the thing that's picked.</summary>
    public void Act()
    {
        if (!Open || Time.unscaledTime < _busy) return;
        if (PickedPerk is { } perk)
        {
            int have = Have(perk), price = PerkTable.Price(perk, have);
            if (price < 0 || Money(perk) < price) return;
            _busy = Time.unscaledTime + .45f;
            if (PerkTable.Get(perk).House) Night.BuyForHouse(perk, have);
            else Purse.Buy(perk, have);
        }
        else if (Picked == Ware.None) return;
        else if (!Purse.Owns(Picked)) { if (Purse.Buy(Picked)) _busy = Time.unscaledTime + .45f; }
        else if (Purse.Worn.Has(Picked)) { Purse.Wear(Picked, false); Picked = Ware.None; }
        else Purse.Wear(Picked, true);
        Refresh();
        Changed?.Invoke();
    }

    // The crew's money and the house change under you: somebody else can be buying too.
    void Update()
    {
        if (!Open || Night == null || !Night.IsSpawned || _seen.Equals(Night.HouseNow)) return;
        _seen = Night.HouseNow;
        Refresh();
    }

    void Refresh()
    {
        bool perks = _tab < Tab.Feet, house = _tab == Tab.House;
        _caps.text = house ? $"CREW ${(Night != null ? Night.HouseNow.Fund : 0)}" : $"{Purse.Caps} CAPS";
        _sub.text = house ? "Paid with what the crew brought home. Works for everybody here"
            : _tab == Tab.You ? "Yours for good, in every house. $10 brought home is one cap"
            : Clothes ? "Try it on first. What you buy is yours for good" : "Gear always has a catch. Yours for good";
        for (int i = 0; i < _tabs.Length; i++)
        {
            bool on = (Tab)i == _tab;
            _tabs[i].label.color = on ? Color.white : UIKit.Muted;
            _tabs[i].fill.color = new Color(1f, 1f, 1f, on ? .10f : .03f);
            _tabs[i].root.Find("Border").GetComponent<Image>().color = on ? UIKit.Pink : new Color(1f, 1f, 1f, .16f);
        }
        _shown = 0;
        if (perks)
            for (int i = 0; i < PerkTable.Count && _shown < _rows.Count; i++)
            {
                var perk = (Perk)i;
                var info = PerkTable.Get(perk);
                if (info.House != house) continue;
                var row = _rows[_shown++];
                int have = Have(perk), price = PerkTable.Price(perk, have);
                row.id = i;
                row.name.text = info.Name.ToUpperInvariant() + $"   <size=70%><color={(have > 0 ? "#8FF0B0" : "#FFFFFF60")}>{have} / {info.Prices.Length}</color></size>";
                row.line.text = info.Does;
                row.price.text = price < 0 ? "ALL YOURS" : Cost(perk, price);
                row.price.color = price < 0 ? UIKit.Good : Money(perk) >= price ? UIKit.Amber : UIKit.Bad;
            }
        else
            for (int i = 1; i < WareTable.Count && _shown < _rows.Count; i++)
            {
                var ware = (Ware)i;
                var info = WareTable.Get(ware);
                if (info.Slot != Slot) continue;
                var row = _rows[_shown++];
                bool owned = Purse.Owns(ware), worn = Purse.Worn.Has(ware);
                row.id = i;
                row.name.text = info.Name.ToUpperInvariant();
                row.line.text = info.Catch == "" ? info.Does : $"<color=#8FF0B0>{info.Does}.</color>  <color=#FF9A92>{info.Catch}</color>";
                row.price.text = worn ? "ON" : owned ? "YOURS" : $"{info.Price} CAPS";
                row.price.color = worn ? UIKit.Good : owned ? UIKit.Muted : Purse.Caps >= info.Price ? UIKit.Amber : UIKit.Bad;
            }
        for (int i = 0; i < _rows.Count; i++)
        {
            _rows[i].root.gameObject.SetActive(i < _shown);
            _rows[i].border.color = i < _shown && IsPicked(_rows[i]) ? UIKit.Pink : new Color(1f, 1f, 1f, .16f);
        }
        if (PickedPerk is { } p)
        {
            int price = PerkTable.Price(p, Have(p)), money = Money(p);
            _act.label.text = price < 0 ? "NOTHING LEFT TO ADD" : money >= price ? $"BUY   ·   {Cost(p, price)}" : $"{Cost(p, price - money)} SHORT";
            _act.button.interactable = price >= 0 && money >= price;
            return;
        }
        var it = WareTable.Get(Picked);
        bool mine = Purse.Owns(Picked), enough = Purse.Caps >= it.Price;
        _act.label.text = Picked == Ware.None ? "PICK SOMETHING" : mine ? Purse.Worn.Has(Picked) ? "TAKE IT OFF" : "PUT IT ON" : enough ? $"BUY   ·   {it.Price} CAPS" : $"{it.Price - Purse.Caps} CAPS SHORT";
        _act.button.interactable = Picked != Ware.None && (mine || enough);
    }
}
