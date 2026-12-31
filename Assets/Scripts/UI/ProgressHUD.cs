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

        _goal = UIKit.Panel(root, "Goal", UIKit.Amber).At(UIKit.TopLeft, new Vector2(28f, -414f), new Vector2(380f, 74f));
        _goalHead = Line(_goal, "Head", 20f, UIKit.Amber, UIKit.Face.Display, new Vector2(18f, -12f), new Vector2(344f, 24f));
        _goalText = Line(_goal, "What", 21f, UIKit.Text, UIKit.Face.Body, new Vector2(18f, -37f), new Vector2(344f, 50f));

        _first = UIKit.Panel(root, "First", UIKit.Good).At(UIKit.Top, new Vector2(0f, -168f), new Vector2(900f, 58f));
        _firstText = UIKit.Label(_first, "Text", "", UIKit.Face.Display, 28f, UIKit.Good, TextAlignmentOptions.Center);
        _firstText.rectTransform.Fill(12f, 4f, 12f, 4f);

        _case = UIKit.Panel(root, "Case", UIKit.Amber, 0.25f, "Poster").At(UIKit.Right, new Vector2(-24f, 40f), new Vector2(500f, 560f));
        _caseHead = Line(_case, "Head", 30f, UIKit.PaperRed, UIKit.Face.Display, new Vector2(36f, -28f), new Vector2(428f, 38f), true);
        _caseCount = Line(_case, "Count", 44f, UIKit.PaperInk, UIKit.Face.Display, new Vector2(36f, -64f), new Vector2(428f, 54f), true);
        for (int i = 0; i < _pins.Length; i++)
            _pins[i] = UIKit.Img(_case, "Pin" + i, UIKit.Rounded(8), UIKit.PaperMuted).rectTransform.At(UIKit.TopLeft, new Vector2(36f + 43f * i, -126f), new Vector2(37f, 24f));
        _caseLines = Line(_case, "Lines", 23f, UIKit.PaperInk, UIKit.Face.Bold, new Vector2(36f, -168f), new Vector2(428f, 180f), true);
        _caseNext = Line(_case, "Next", 22f, UIKit.PaperMuted, UIKit.Face.Bold, new Vector2(36f, -358f), new Vector2(428f, 172f), true);
    }

    static TextMeshProUGUI Line(Transform parent, string name, float size, Color color, UIKit.Face face, Vector2 at, Vector2 area, bool paper = false)
    {
        var t = UIKit.Label(parent, name, "", face, size, color, TextAlignmentOptions.TopLeft, paper ? UIKit.Inked(face) : null);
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
            UIKit.FitNote(_goal, _goalText);
            if (_hud != null) _goal.anchoredPosition = new Vector2(28f, -10f - _hud.NotesEnd);
        }

        if (Time.time >= _newsUntil && _news.Count > 0) { _firstText.text = _news.Dequeue(); _newsUntil = Time.time + 4f; }
        _first.gameObject.SetActive(Time.time < _newsUntil);

        var t = night.LastTally;
        bool morning = t.Id != 0 && _hud != null && _hud.ShowingResults && night.City != null && t.City >= 0;
        if (morning != _case.gameObject.activeSelf) _case.gameObject.SetActive(morning);
        if (morning) Fill(night, t);
    }

    // The morning is on paper.
    static readonly string Won = Ink(UIKit.OnPaper(UIKit.Good)), Missed = Ink(UIKit.PaperMuted), Red = Ink(UIKit.PaperRed);
    static string Ink(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

    void Fill(NightManager night, NightManager.Tally t)
    {
        string city = night.City.GetTheme(t.City).displayName.ToUpperInvariant();
        _caseHead.text = $"THE {city.Replace("THE ", "")} CASE";
        bool full = t.After >= NightPlan.CaseSize;
        _caseCount.text = full ? "CASE FULL" : $"{t.After} OF {NightPlan.CaseSize} CLUES";
        for (int i = 0; i < _pins.Length; i++) _pins[i].GetComponent<UnityEngine.UI.Image>().color = i < t.Before ? UIKit.PaperMuted : i < t.After ? UIKit.PaperRed : UIKit.A(UIKit.PaperMuted, .22f);
        string Row(int clues, string got, string missed) => clues > 0 ? $"<color={Won}>+{clues}</color>   {got}\n" : $"<color={Missed}>+0   {missed}</color>\n";
        if (!t.Counted) _caseLines.text = "The night was called off, or nobody had a drink.\nNo clues for that.";
        else
        {
            string text = Row(t.Goal, "Tonight's goal", "Tonight's goal: not this time") + Row(t.Home, "Somebody got home", "Nobody got home with anything") + Row(t.Night, "You were out there", "");
            if (t.GoalDone && t.Before >= NightPlan.CaseSize) text += $"The case is full: +{NightPlan.LateGoalCaps} caps for the goal\n";
            if (t.PaidCase) text += $"<color={Red}>CASE PAID: +{NightPlan.CaseCaps} CAPS EACH, ${NightPlan.CaseCash} FOR THE CREW</color>\n";
            _caseLines.text = text;
        }
        var c = night.CaseNow;
        string next = t.Opened > 0 ? $"<color={Red}>DANGER {t.Opened} IS OPEN</color>\n{NightPlan.WhatsNew(t.Opened)}. Pays x{NightPlan.Pay(NightKind.Stalker, t.Opened):0.##}\n\n" :
            c.Open < NightPlan.MaxDanger ? $"Get somebody home on danger {c.Open} to open {c.Open + 1}\n\n" : "Every danger level is open\n\n";
        next += full ? "You know enough about this town. Where they sleep is a job for later: it isn't in the game yet. Try another city"
            : $"{NightPlan.CaseSize - t.After} more clue{(NightPlan.CaseSize - t.After == 1 ? "" : "s")} and this town pays {NightPlan.CaseCaps} caps each";
        _caseNext.text = next;
    }
}
