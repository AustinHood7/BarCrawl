using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// What the crew plans a night by (Core Mode): what each city card promises, the danger plate beside the cards and the case
/// board, where every clue is something pinned up: the crew's own photos of that city as far as there are any, notes after that.
/// Drawn on every machine from what the host replicates (NightManager.Progress.cs).
/// </summary>
public sealed partial class CrewHouse
{
    // The lettering out in the room, in one place.
    // By name: signs have a face of their own in the redesigned UI, and this has to read the same before and after it.
    static readonly UIKit.Face Letters = System.Enum.TryParse("Sign", out UIKit.Face sign) ? sign : UIKit.Face.Display;
    static readonly UIKit.Face Small = System.Enum.TryParse("SignBody", out UIKit.Face small) ? small : UIKit.Face.Body;
    const float CaseX = -2.72f, CaseZ = .42f, PlateZ = 2.46f;
    Transform _plate, _case;
    readonly List<Object> _drawn = new();

    /// <summary>Changes when anything drawn here does.</summary>
    string PlanStamp()
    {
        var c = _night.CaseNow; var o = _night.Offers;
        return $"{c.Clues}|{c.Paid}|{c.Danger}|{c.Open}|{o.A.Kind}{o.A.Goal}|{o.B.Kind}{o.B.Goal}|{o.C.Kind}{o.C.Goal}|{_night.Night.Kind}";
    }

    void MakeCase()
    {
        // Danger: a plate on the wall next to the cards.
        _plate = Facing(-W + .05f, 1.36f, PlateZ, 90f);   // low enough to read under the board at the top of the screen
        _plate.name = "Danger";
        _spots.Add((HouseSpot.Danger, new Vector3(-W + 1.3f, 0f, PlateZ)));

        // The case: a cork board on legs, its face to the map.
        Material wood = Slot("case wood", new Color(.32f, .20f, .11f), .25f), cork = Slot("case cork", new Color(.46f, .31f, .18f), .05f);
        const float half = .98f, low = .80f, top = 2.12f;
        Block("Cork", CaseX, CaseX + .035f, low, top, CaseZ - half, CaseZ + half, cork);
        Block("CaseBack", CaseX + .035f, CaseX + .05f, low, top, CaseZ - half, CaseZ + half, wood, false);
        Block("CaseTop", CaseX - .02f, CaseX + .06f, top, top + .06f, CaseZ - half - .05f, CaseZ + half + .05f, wood, false);
        Block("CaseLow", CaseX - .02f, CaseX + .06f, low - .06f, low, CaseZ - half - .05f, CaseZ + half + .05f, wood, false);
        foreach (int s in new[] { -1, 1 })
        {
            float z = CaseZ + s * (half + .025f);
            Block("CaseLeg", CaseX - .02f, CaseX + .06f, .06f, top, z - .025f, z + .025f, wood, false);
            Block("CaseFoot", CaseX - .24f, CaseX + .28f, .02f, .08f, z - .03f, z + .03f, wood, false);
        }
        _case = Facing(CaseX - .006f, (low + top) * .5f, CaseZ, -90f);
        _case.name = "Case";
        Lamp(CaseX - .9f, 2.75f, CaseZ, new Color(1f, .80f, .52f), 3.2f, 3f);
    }

    void DrawPlan()
    {
        foreach (var o in _drawn) if (o != null) Destroy(o);
        _drawn.Clear();
        
        bool on = _night.Core;
        _plate.gameObject.SetActive(on);
        if (on) DrawPlate();
        DrawCase(on);
    }

    void Pips(Transform on, Vector3 at, float step, float size, int level, int open)
    {
        for (int i = 0; i < NightPlan.MaxDanger; i++)
            Print(on, at + Vector3.right * (step * i), new Vector2(size, size), i < level ? Slot("pip on", new Color(1f, .36f, .22f), .3f, new Color(1.5f, .42f, .2f)) : i < open ? Card("pip open", new Color(.72f, .56f, .40f)) : Card("pip shut", new Color(.09f, .05f, .04f)));
    }

    // Kind of night, danger, what to do and what it pays, readable from the map; then what turns up in the streets.
    void FillCard(Transform card, NightManager.CityOffer offer, CityTheme theme, bool on)
    {
        var c = _night.CaseNow;
        int clues = c.Of(offer.Theme);
        Color quiet = new(.88f, .80f, .68f);
        Print(card, new Vector3(0f, 0f, .004f), new Vector2(1.05f, .605f), on ? Slot("card lit", UIKit.Amber, .2f, UIKit.Amber * 1.1f) : Card("edge", new Color(.52f, .35f, .21f)));
        Print(card, Vector3.zero, new Vector2(1.01f, .565f), Board(on));
        Text(card, new Vector3(-.02f, .222f, -.004f), new Vector2(.92f, .14f), .12f, on ? UIKit.Text : new Color(.82f, .72f, .60f), TextAlignmentOptions.Left, Letters).text = theme.displayName.ToUpperInvariant();
        Text(card, new Vector3(.26f, .230f, -.004f), new Vector2(.40f, .10f), .055f, clues >= NightPlan.CaseSize ? UIKit.Good : quiet, TextAlignmentOptions.Right, Letters).text = clues >= NightPlan.CaseSize ? "CASE FULL" : $"CASE {clues}/{NightPlan.CaseSize}";
        Text(card, new Vector3(-.10f, .150f, -.004f), new Vector2(.76f, .09f), .080f, NightPlan.Tint(offer.Kind), TextAlignmentOptions.Left, Letters).text = NightPlan.Name(offer.Kind);
        Pips(card, new Vector3(.215f, .150f, -.004f), .058f, .042f, _night.Danger, c.Open);
        Fitted(card, new Vector3(-.02f, .083f, -.004f), new Vector2(.94f, .090f), .032f, .041f, quiet).text = NightPlan.Threats(offer.Kind, _night.Danger);
        string goal = _night.GoalText(offer.Goal, offer.GoalItem, offer.Theme, offer.Kind).ToUpperInvariant();
        var line = Text(card, new Vector3(-.02f, .006f, -.004f), new Vector2(.94f, .06f), .053f, UIKit.Amber, TextAlignmentOptions.Left, Letters);
        OneLine(line, goal);
        if (offer.Twist != Twist.None)
        {
            var twist = Text(card, new Vector3(-.02f, -.083f, -.004f), new Vector2(.94f, .05f), .040f, quiet, TextAlignmentOptions.Left, Small);
            OneLine(twist, $"<color=#FFC45C>{Twists.Name(offer.Twist)}</color>: {Twists.Does(offer.Twist)}");
        }
        Text(card, new Vector3(-.02f, -.039f, -.004f), new Vector2(.94f, .05f), .042f, quiet, TextAlignmentOptions.Left, Small).text =
            $"<color=#A8D661>{(clues >= NightPlan.CaseSize ? $"+{NightPlan.LateGoalCaps} CAPS" : $"+{NightPlan.GoalClues} CLUES")}   ·   BARS PAY x{NightPlan.Pay(offer.Kind, _night.Danger):0.##}</color>";
        // What people say about the place. True, but not where.
        OneLine(Text(card, new Vector3(-.02f, offer.Twist != Twist.None ? -.125f : -.085f, -.004f), new Vector2(.94f, .05f), .038f, new Color(.62f, .88f, .76f), TextAlignmentOptions.Left, Small),
            $"Word is there's {BarConcept.A(BarConcept.Heard(offer.Seed, _night.Night.Bars))} in town tonight");
        var finds = LootTable.Of(theme);
        for (int k = 0; k < finds.Length; k++)
        {
            var at = new Vector3(-.425f + .125f * k, -.221f, 0f);
            Print(card, at + Vector3.back * .002f, new Vector2(.106f, .106f), Card(k == finds.Length - 1 ? "rare" : "slot", k == finds.Length - 1 ? new Color(.78f, .55f, .16f) : new Color(.58f, .42f, .27f)));
            var item = Model(LootTable.Get(finds[k]).Model, card);
            if (!_night.HouseNow.HasFound(finds[k])) Hide(item);
            item.localRotation = Quaternion.Euler(0f, 180f, 0f) * Quaternion.Euler(finds[k] is Loot.Finger ? -80f : 12f, finds[k] is Loot.Finger ? 0f : 24f, 0f);
            Fit(item, card.TransformPoint(at + Vector3.back * .05f), .09f);
        }
    }

    // One line, as large as its width allows. TextMeshPro's own auto size takes steps too coarse for letters this small.
    static void OneLine(TextMeshPro t, string text)
    {
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.text = text;
        t.ForceMeshUpdate();
        float wide = t.preferredWidth, room = t.rectTransform.sizeDelta.x;
        if (wide > room) t.fontSize *= room / wide * .99f;
    }

    // Small print as large as it fits.
    TextMeshPro Fitted(Transform on, Vector3 at, Vector2 size, float least, float most, Color color, TextAlignmentOptions align = TextAlignmentOptions.Left)
    {
        var t = Text(on, at, size, most, color, align, Small);
        t.enableAutoSizing = true; t.fontSizeMin = least * 10f; t.fontSizeMax = most * 10f;
        return t;
    }

    // Nobody has seen it: just the shape of it.
    void Hide(Transform item)
    {
        foreach (var r in item.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int m = 0; m < mats.Length; m++) mats[m] = Secret;
            r.sharedMaterials = mats;
        }
    }

    Transform Sheet(Transform on, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(on, false);
        _drawn.Add(t.gameObject);
        return t;
    }

    void DrawPlate()
    {
        var c = _night.CaseNow;
        int d = _night.Danger;
        var p = Sheet(_plate, "Plate");
        // Low and compact: it has to fit between the board at the top of the screen and the prompts.
        Print(p, new Vector3(0f, 0f, .004f), new Vector2(.66f, .92f), Card("edge", new Color(.52f, .35f, .21f)));
        Print(p, Vector3.zero, new Vector2(.62f, .88f), Board(false));
        Text(p, new Vector3(-.075f, .325f, -.004f), new Vector2(.42f, .14f), .13f, new Color(1f, .42f, .28f), TextAlignmentOptions.Left, Letters).text = "DANGER";
        Text(p, new Vector3(.205f, .325f, -.004f), new Vector2(.18f, .22f), .22f, UIKit.Text, TextAlignmentOptions.Center, Letters).text = d.ToString();
        Pips(p, new Vector3(-.20f, .185f, -.004f), .10f, .07f, d, c.Open);
        Text(p, new Vector3(0f, .095f, -.004f), new Vector2(.58f, .09f), .072f, UIKit.Good, TextAlignmentOptions.Center, Letters).text = $"PAYS x{NightPlan.Pay(NightKind.Stalker, d):0.##}";
        Text(p, new Vector3(0f, -.045f, -.004f), new Vector2(.56f, .17f), .042f, new Color(.93f, .86f, .74f), TextAlignmentOptions.Center, Small).text = NightPlan.WhatsNew(d);
        Text(p, new Vector3(0f, -.205f, -.004f), new Vector2(.56f, .13f), .042f, UIKit.Amber, TextAlignmentOptions.Center, Small).text =
            c.Open >= NightPlan.MaxDanger ? "It doesn't get worse than 5" : $"Get somebody home on {c.Open} to open {c.Open + 1}";
    }

    void DrawCase(bool on)
    {
        var b = Sheet(_case, "Board");
        var city = _night.City;
        Text(b, new Vector3(0f, .56f, -.004f), new Vector2(1.8f, .14f), .11f, UIKit.Text, TextAlignmentOptions.Center, Letters).text = "WHAT'S GOING ON IN THIS TOWN?";
        if (!on || city == null)
        {
            Text(b, Vector3.zero, new Vector2(1.6f, .4f), .06f, UIKit.Text, TextAlignmentOptions.Center, Small).text = "Clues turn up on Core Mode nights";
            return;
        }
        var c = _night.CaseNow;
        int cities = Mathf.Min(3, city.ThemeCount);
        Material note = Card("note", new Color(.80f, .76f, .62f)), string_ = Slot("case string", new Color(.70f, .08f, .07f), .1f), pin = Slot("case pin", new Color(.85f, .15f, .12f), .5f), empty = Card("no clue", new Color(.36f, .24f, .14f));
        for (int i = 0; i < cities; i++)
        {
            string name = city.GetTheme(i).displayName;
            int clues = c.Of(i);
            float x = (i - (cities - 1) * .5f) * .64f;
            bool here = _night.Night.Theme == i;
            Text(b, new Vector3(x, .41f, -.004f), new Vector2(.62f, .11f), .085f, here ? UIKit.Amber : UIKit.Text, TextAlignmentOptions.Center, Letters).text = name.ToUpperInvariant();
            Text(b, new Vector3(x, .325f, -.004f), new Vector2(.62f, .07f), .052f, clues >= NightPlan.CaseSize ? UIKit.Good : UIKit.Text, TextAlignmentOptions.Center, Letters).text = clues >= NightPlan.CaseSize ? "CASE FULL" : $"{clues} OF {NightPlan.CaseSize} CLUES";
            // The crew's own pictures of this town first.
            var shots = new List<Photo>();
            string fit = PhotoInfo.FitCity(name).ToString();
            foreach (var list in new[] { _night.Fridge, _night.LastNight })
                foreach (var photo in list) if (photo.Texture != null && photo.Info.City.ToString() == fit && !shots.Contains(photo)) shots.Add(photo);
            Vector3 last = default;
            for (int k = 0; k < NightPlan.CaseSize; k++)
            {
                // Two to a row, never quite straight, the last one in the middle of it all.
                int row = k / 2, side = k % 2 * 2 - 1;
                var at = new Vector3(x + side * .145f + ((k * 37 + i * 11) % 7 - 3) * .005f, .215f - .165f * row, -.002f - .001f * k);
                if (k >= clues) { Print(b, at, new Vector2(.05f, .008f), empty); continue; }
                var card = Sheet(b, "Clue");
                card.localPosition = at;
                card.localRotation = Quaternion.Euler(0f, 0f, ((k * 53 + i * 29) % 11 - 5) * 1.3f);
                if (k < shots.Count)
                {
                    Print(card, Vector3.zero, new Vector2(.205f, .150f), Paper);
                    var m = FlatLook.Make("Clue photo", new Color(.82f, .80f, .76f), shots[k].Texture);
                    _drawn.Add(m);
                    Print(card, Vector3.back * .001f, new Vector2(.185f, .130f), m);
                }
                else
                {
                    Print(card, Vector3.zero, new Vector2(.19f, .130f), note);
                    Fitted(card, new Vector3(0f, -.006f, -.003f), new Vector2(.178f, .112f), .022f, .036f, new Color(.16f, .10f, .08f), TextAlignmentOptions.Center).text = Notes[(k + i * 4) % Notes.Length];
                }
                Print(card, new Vector3(0f, .055f, -.004f), new Vector2(.016f, .016f), pin);
                var hole = new Vector3(at.x, at.y + .055f, -.0012f);   // behind the notes, or it crosses their words
                if (k > 0)
                {
                    var thread = Sheet(b, "String");
                    Vector3 way = hole - last;
                    thread.localPosition = (hole + last) * .5f;
                    thread.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
                    Print(thread, Vector3.zero, new Vector2(new Vector2(way.x, way.y).magnitude, .005f), string_);
                }
                last = hole;
            }
            if (clues >= NightPlan.CaseSize)
                Text(b, new Vector3(x, -.60f, -.008f), new Vector2(.60f, .08f), .034f, UIKit.Good, TextAlignmentOptions.Center, Small).text = c.HasPaid(i) ? "Paid. Their nest isn't in the game yet" : "Pays after your next night out";
        }
    }

    static readonly string[] Notes =
    {
        "IT SMELLS YOU", "WHO TURNS THE LIGHTS OFF?", "SAME FACE, TWO BARS", "THREE FINGERS", "HE NEVER BLINKS", "ASK THE BARKEEP", "SKIN BEHIND THE BINS", "THEY DON'T LIKE THE FLASH",
        "IT KNOWS THE SKIP", "WHERE DO THEY SLEEP?", "THE BOSS IS OFF", "NOT A COSTUME", "DON'T GO ALONE",
    };
}
