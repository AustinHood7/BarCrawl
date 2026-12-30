using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The part of the screen that says what tonight is about (Core Mode): the goal while you're out, a line the first time you
/// meet or beat something, and next to the morning's results card what the night was worth for the case and what comes next.
/// Reads everything from <see cref="NightManager"/> and <see cref="Purse"/>. Added to Managers by NightManager.
/// </summary>
public sealed class ProgressHUD : MonoBehaviour
{
    Canvas _canvas;
    RectTransform _goal, _case, _first;
    TextMeshProUGUI _goalHead, _goalText, _firstText, _caseHead, _caseCount, _caseLines, _caseNext;
    readonly RectTransform[] _pins = new RectTransform[NightPlan.CaseSize];
    readonly Queue<string> _news = new();
    float _newsUntil;
    CrawlHUD _hud;

    /// <summary>What is on screen now (tests).</summary>
    public string Goal => _goal != null && _goal.gameObject.activeSelf ? _goalText.text : null;
    public string Morning => _case != null && _case.gameObject.activeSelf ? _caseCount.text + "\n" + _caseLines.text + "\n" + _caseNext.text : null;
    public string First => Time.time < _newsUntil ? _firstText.text : null;

    void OnEnable() => Purse.FirstTime += OnFirst;
    void OnDisable() => Purse.FirstTime -= OnFirst;
    void OnDestroy() { if (_canvas != null) Destroy(_canvas.gameObject); }

    void OnFirst(Foe foe, bool beaten, int caps) => _news.Enqueue($"FIRST TIME {(beaten ? "YOU BEAT" : "YOU MET")} {NightPlan.FoeName(foe).ToUpperInvariant()}   ·   +{caps} CAPS");

    void Build()
    {
        _canvas = UIKit.MakeCanvas("Progress HUD", 11);
        DontDestroyOnLoad(_canvas.gameObject);
        var root = _canvas.transform;

        _goal = UIKit.Panel(root, "Goal", UIKit.Amber, .14f, 16).At(UIKit.TopLeft, new Vector2(30f, -398f), new Vector2(380f, 84f));
        _goalHead = Line(_goal, "Head", 20f, UIKit.Amber, UIKit.Face.Display, new Vector2(18f, -8f), new Vector2(344f, 24f));
        _goalText = Line(_goal, "What", 20f, UIKit.Text, UIKit.Face.Bold, new Vector2(18f, -31f), new Vector2(344f, 48f));

        _first = UIKit.Panel(root, "First", UIKit.Good, .2f, 16).At(UIKit.Top, new Vector2(0f, -168f), new Vector2(900f, 58f));
        _firstText = UIKit.Label(_first, "Text", "", UIKit.Face.Display, 28f, UIKit.Good, TextAlignmentOptions.Center);
        _firstText.rectTransform.Fill(12f, 4f, 12f, 4f);

        _case = UIKit.Panel(root, "Case", UIKit.Amber, .2f, 18, UIKit.InkSolid).At(UIKit.Right, new Vector2(-24f, 40f), new Vector2(500f, 560f));
        _caseHead = Line(_case, "Head", 30f, UIKit.Amber, UIKit.Face.Display, new Vector2(28f, -20f), new Vector2(444f, 38f));
        _caseCount = Line(_case, "Count", 44f, UIKit.Text, UIKit.Face.Display, new Vector2(28f, -58f), new Vector2(444f, 54f));
        for (int i = 0; i < _pins.Length; i++)
            _pins[i] = UIKit.Img(_case, "Pin" + i, UIKit.Rounded(8), UIKit.Dim).rectTransform.At(UIKit.TopLeft, new Vector2(28f + 44.5f * i, -122f), new Vector2(38f, 24f));
        _caseLines = Line(_case, "Lines", 24f, UIKit.Text, UIKit.Face.Bold, new Vector2(28f, -164f), new Vector2(444f, 190f));
        _caseNext = Line(_case, "Next", 23f, UIKit.Muted, UIKit.Face.Bold, new Vector2(28f, -364f), new Vector2(444f, 180f));
    }

    static TextMeshProUGUI Line(Transform parent, string name, float size, Color color, UIKit.Face face, Vector2 at, Vector2 area)
    {
        var t = UIKit.Label(parent, name, "", face, size, color, TextAlignmentOptions.TopLeft);
        t.rectTransform.At(UIKit.TopLeft, at, area);
        t.textWrappingMode = TextWrappingModes.Normal;
        return t;
    }

    void LateUpdate()
    {
        var night = NightManager.Instance;
        bool on = night != null && night.IsSpawned && night.Core && !Application.isBatchMode;
        if (!on) { if (_canvas != null) _canvas.enabled = false; return; }
        if (_canvas == null) Build();
        _canvas.enabled = true;
        if (_hud == null) _hud = GetComponent<CrawlHUD>();
        var me = NetworkPlayer.Local;

        string goal = night.CurrentPhase == NightPhase.Run && me != null && !night.IsHome(me.OwnerClientId) ? night.GoalLine : null;
        _goal.gameObject.SetActive(goal != null);
        if (goal != null)
        {
            bool full = night.CluesHere >= NightPlan.CaseSize;
            _goalHead.text = night.GoalDone ? "GOAL DONE" : $"{NightPlan.Name(night.Kind)}   ·   {(full ? $"+{NightPlan.LateGoalCaps} CAPS" : $"+{NightPlan.GoalClues} CLUES")}";
            _goalHead.color = _goalText.color = night.GoalDone ? UIKit.Good : UIKit.Text;
            _goalText.text = goal;
        }

        if (Time.time >= _newsUntil && _news.Count > 0) { _firstText.text = _news.Dequeue(); _newsUntil = Time.time + 4f; }
        _first.gameObject.SetActive(Time.time < _newsUntil);

        var t = night.LastTally;
        bool morning = t.Id != 0 && _hud != null && _hud.ShowingResults && night.City != null && t.City >= 0;
        if (morning != _case.gameObject.activeSelf) _case.gameObject.SetActive(morning);
        if (morning) Fill(night, t);
    }

    void Fill(NightManager night, NightManager.Tally t)
    {
        string city = night.City.GetTheme(t.City).displayName.ToUpperInvariant();
        _caseHead.text = $"THE {city.Replace("THE ", "")} CASE";
        bool full = t.After >= NightPlan.CaseSize;
        _caseCount.text = full ? "CASE FULL" : $"{t.After} OF {NightPlan.CaseSize} CLUES";
        for (int i = 0; i < _pins.Length; i++) _pins[i].GetComponent<UnityEngine.UI.Image>().color = i < t.Before ? UIKit.Amber : i < t.After ? UIKit.Good : UIKit.A(UIKit.Dim, .45f);
        string Row(int clues, string got, string missed) => clues > 0 ? $"<color=#6BFF9E>+{clues}</color>   {got}\n" : $"<color=#807699>+0   {missed}</color>\n";
        if (!t.Counted) _caseLines.text = "The night was called off, or nobody had a drink.\nNo clues for that.";
        else
        {
            string text = Row(t.Goal, "Tonight's goal", "Tonight's goal: not this time") + Row(t.Home, "Somebody got home", "Nobody got home with anything") + Row(t.Night, "You were out there", "");
            if (t.GoalDone && t.Before >= NightPlan.CaseSize) text += $"The case is full: +{NightPlan.LateGoalCaps} caps for the goal\n";
            if (t.PaidCase) text += $"<color=#FFC45C>CASE PAID: +{NightPlan.CaseCaps} CAPS EACH, ${NightPlan.CaseCash} FOR THE CREW</color>\n";
            _caseLines.text = text;
        }
        var c = night.CaseNow;
        string next = t.Opened > 0 ? $"<color=#FF7A5C>DANGER {t.Opened} IS OPEN</color>\n{NightPlan.WhatsNew(t.Opened)}. Pays x{NightPlan.Pay(NightKind.Stalker, t.Opened):0.##}\n\n" :
            c.Open < NightPlan.MaxDanger ? $"Get somebody home on danger {c.Open} to open {c.Open + 1}\n\n" : "Every danger level is open\n\n";
        next += full ? "You know enough about this town. Where they sleep is a job for later: it isn't in the game yet. Try another city"
            : $"{NightPlan.CaseSize - t.After} more clue{(NightPlan.CaseSize - t.After == 1 ? "" : "s")} and this town pays {NightPlan.CaseCaps} caps each";
        _caseNext.text = next;
    }
}
