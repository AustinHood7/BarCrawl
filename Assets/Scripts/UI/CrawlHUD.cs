using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The crawl HUD's logic (local only; added to NightManager at runtime). The look is <see cref="HudView"/>
/// (uGUI, built in code); this class reads NightManager's synced state every frame and feeds it:
///   • Briefing: tonight's city, quota and where to meet (the meeting bar by the taxi); the host can
///     reroll the city or its layout; Start the crawl.
///   • Run: clock with last call / sunrise, bars hit vs quota, your drinks, a feed of who bought what
///     where, and an arrow to the nearest bar you haven't drunk at.
///   • Always (briefing + run): your cash, the "E: order" prompt at a bar door or the bartender, and
///     the drinks menu (1–4 or click; E closes). Purchases go to the host, which validates them.
///   • Home / Score: how the night went, and the button to move on.
/// Also owns the cursor: locked while walking, free for menus, results, or after Tab.
/// It sends only phase, reroll and purchase requests.
/// </summary>
[DefaultExecutionOrder(-50)]
public class CrawlHUD : MonoBehaviour
{
    struct FeedLine { public string text; public Color color; public float time; public DrinkType drink; }

    const float FeedSeconds = 8f, ToastSeconds = 2.5f;

    readonly List<FeedLine> _feed = new();
    readonly List<HudView.FeedItem> _feedItems = new();
    readonly List<HudView.MenuRow> _menuRows = new();
    NightManager _night;
    HudView _view;

    // Drinks menu (local).
    DiveDrinkShelf _drinkShelf;
    int _shelfSlot = -1;
    bool _consumingOrder;
    const int NoVenue = int.MinValue;
    bool _menuOpen, _cursorFree;
    // Wardrobe (local): change your look in the briefing or on the results screen.
    WardrobeView _wardrobe;
    bool _wardrobeOpen;
    ThirdPersonCamera _camera;
    NightPhase? _lastPhase;
    static CrawlHUD _instance;

    /// <summary>Frees the mouse (e.g. Esc from another menu) until the player clicks the game or presses Tab.</summary>
    public static void FreeCursor() { if (_instance != null) _instance._cursorFree = true; }
    int _menuVenue = NoVenue;
    string _toast; Color _toastColor; float _toastTime;

    void OnEnable()
    {
        _night = GetComponent<NightManager>();
        if (_night != null) { _night.Purchased += OnPurchased; _night.PurchaseRejected += OnRejected; }
        if (_view == null)
        {
            _view = HudView.Create();
            _view.DifferentCity += () => _night.RerollCity(true);
            _view.NewLayout += () => _night.RerollCity(false);
            _view.StartRun += () => _night.StartRun();
            _view.EndRun += () => _night.CompleteRun();
            _view.ResultsButton += () =>
            {
                if (_night.CurrentPhase == NightPhase.Home) _night.CompleteHome();
                else _night.StartNextNight();
            };
            _view.BuyClicked += i => { if (_menuOpen && i >= 0 && i < Drinks.Menu.Length) Buy(Drinks.Menu[i]); };
        }
        _view.gameObject.SetActive(true);
        if (_wardrobe == null)
        {
            _wardrobe = WardrobeView.Create();
            _wardrobe.Step += StepAppearance;
            _wardrobe.RandomClicked += () =>
            {
                var p = NetworkPlayer.Local;
                if (p != null) p.SetAppearance(PlayerAppearance.Random(System.Environment.TickCount));
            };
            _wardrobe.DoneClicked += () => _wardrobeOpen = false;
        }
        _wardrobe.gameObject.SetActive(true);
    }

    void StepAppearance(AppearanceSlot slot, int delta)
    {
        var p = NetworkPlayer.Local;
        var target = p != null ? p.AppearanceTarget : null;
        if (target == null) return;
        int n = target.OptionCount(slot);
        if (n <= 0) return;
        var a = p.Appearance;
        if (!a.valid) a = PlayerAppearance.Load();
        // Make a hair change visible immediately while a hat is covering the crown.
        if (target is PaintedOutfit && slot == AppearanceSlot.Hair) a.hat = 0;
        a.Set(slot, ((a.Get(slot) % n) + delta + n) % n);
        p.SetAppearance(a);
    }

    void OnDisable()
    {
        if (_night != null) { _night.Purchased -= OnPurchased; _night.PurchaseRejected -= OnRejected; }
        if (_view != null) _view.gameObject.SetActive(false);
        if (_wardrobe != null) _wardrobe.gameObject.SetActive(false);
        if (_camera != null) _camera.Showcase = false;
    }

    void OnDestroy()
    {
        if (_view != null) Destroy(_view.gameObject);
        if (_wardrobe != null) Destroy(_wardrobe.gameObject);
    }

    string VenueName(int venue)
    {
        var city = _night.City;
        if (venue == NightManager.MeetingVenue) return city != null && city.MeetingBarName != "" ? city.MeetingBarName : "the meeting bar";
        return city != null && venue >= 0 && venue < city.Bars.Count ? city.Bars[venue].BarName : "a bar";
    }

    Color VenueColor(int venue)
    {
        var city = _night.City;
        return city != null && venue >= 0 && venue < city.Bars.Count ? city.Bars[venue].NeonColor : new Color(1f, 0.8f, 0.5f);
    }

    void OnPurchased(ulong client, DrinkType drink, int venue)
    {
        var info = Drinks.Get(drink);
        string who = PlayerName(client);
        string article = drink == DrinkType.Water ? "" : "a ";
        _feed.Add(new FeedLine { text = $"<b>{who}</b> bought {article}{info.Name.ToLowerInvariant()} at {VenueName(venue)}", color = VenueColor(venue), time = Time.time, drink = drink });
        if (_feed.Count > 6) _feed.RemoveAt(0);
        if (NetworkPlayer.Local != null && client == NetworkPlayer.Local.OwnerClientId)
            Toast(drink == DrinkType.Water ? "Water. Your liver thanks you." : $"{info.Name}! Down it goes.", UIKit.Good);
    }

    void OnRejected(string reason) => Toast(reason, UIKit.Bad);

    void Toast(string text, Color color) { _toast = text; _toastColor = color; _toastTime = Time.time; }

    // ─────────────────────────── input, cursor, menu ───────────────────────────

    /// <summary>Where the local player could order right now: meeting bar, a crawl bar's door, or none.</summary>
    int CurrentVenue(NightPhase phase)
    {
        if (BartenderNPC.LocalInRange != null) return NightManager.MeetingVenue;
        if (phase == NightPhase.Run && BarVenue.LocalCurrent != null) return BarVenue.LocalCurrent.Index;
        return NoVenue;
    }

    void Update()
    {
        if (_night == null || !_night.IsSpawned) { if (_view != null) _view.SetMode(HudMode.Hidden); return; }
        var phase = _night.CurrentPhase;
        _instance = this;
        // Entering the briefing (or joining into it) starts with the mouse free, so the host can click
        // the reroll / Start buttons straight away; a click on the game or Tab grabs it for walking.
        if (phase != _lastPhase) { _cursorFree = phase == NightPhase.Briefing; _lastPhase = phase; }
        var local = NetworkPlayer.Local;
        var input = local != null ? local.GetComponent<PlayerInputReader>() : null;
        bool walking = phase == NightPhase.Briefing || phase == NightPhase.Run;
        int venue = walking ? CurrentVenue(phase) : NoVenue;

        var shelf = venue == NightManager.MeetingVenue && _night.City ? _night.City.DrinkShelf : null;
        if (_drinkShelf != shelf)
        {
            if (_drinkShelf) _drinkShelf.Highlight(-1);
            _drinkShelf = shelf;
        }
        var controller = local ? local.Controller : null;
        _shelfSlot = -1;
        if (controller)
        {
            controller.OrderPointingAt = null;
            if (input == null || !input.PunchHeld) _consumingOrder = false;
            var camera = Camera.main;
            if (shelf && camera && input && input.enabled && !_cursorFree && !_wardrobeOpen &&
                !_menuOpen && !controller.IsFallen && !controller.IsGettingUp)
            {
                _shelfSlot = shelf.Pick(camera.ViewportPointToRay(new Vector3(.5f,.5f,0f)), local.transform, out var point);
                if (_shelfSlot >= 0)
                {
                    controller.OrderPointingAt = point;
                    if (input.OrderConfirmPressed)
                    {
                        _consumingOrder = true;
                        Buy(Drinks.Menu[_shelfSlot], NightManager.MeetingVenue);
                    }
                }
            }
            controller.OrderClickConsumed = _consumingOrder;
        }
        if (shelf) shelf.Highlight(_shelfSlot);

        if (input != null && input.enabled)
        {
            if (_menuOpen)
            {
                int pick = input.MenuPressed;
                if (pick >= 0 && pick < Drinks.Menu.Length) Buy(Drinks.Menu[pick]);
                if (input.InteractPressed || input.CursorPressed) _menuOpen = false;
            }
            else if (_wardrobeOpen)
            {
                if (input.WardrobePressed || input.CursorPressed) _wardrobeOpen = false;
            }
            else if (venue != NoVenue && !shelf && input.InteractPressed) { _menuOpen = true; _menuVenue = venue; }
            else if (WardrobeAllowed(phase, local) && input.WardrobePressed) _wardrobeOpen = true;
            else if (input.CursorPressed) _cursorFree = !_cursorFree;
        }
        if (_wardrobeOpen && !WardrobeAllowed(phase, local)) _wardrobeOpen = false;
        if (_menuOpen && venue != _menuVenue) _menuOpen = false; // walked (or got knocked) away
        if (local != null && local.Controller != null && local.Controller.IsFallen) _menuOpen = false;

        bool free = _menuOpen || _wardrobeOpen || _cursorFree || !walking || local == null;
        Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = free;
        if (local != null && local.Controller != null) local.Controller.InputBlocked = _menuOpen || _wardrobeOpen;

        // Wardrobe panel + showcase camera (faces your character from the front).
        if (_camera == null) _camera = FindAnyObjectByType<ThirdPersonCamera>();
        if (_camera != null)
        {
            _camera.Showcase = _wardrobeOpen;
            _camera.Portrait = _wardrobeOpen && _wardrobe != null && _wardrobe.CloseUp;
        }
        if (_wardrobe != null)
        {
            _wardrobe.SetOpen(_wardrobeOpen);
            _wardrobe.SetHint(!_wardrobeOpen && !_menuOpen && WardrobeAllowed(phase, local));
            if (_wardrobeOpen) _wardrobe.Refresh(local.AppearanceTarget, local.Appearance.valid ? local.Appearance : PlayerAppearance.Load());
        }

        if (_wardrobeOpen) _view.SetMode(HudMode.Hidden);
        else Present(phase, venue);
    }

    /// <summary>Clothes change before the crawl (briefing) or after it (results), never mid-run or while down.</summary>
    static bool WardrobeAllowed(NightPhase phase, NetworkPlayer local) =>
        local != null && (phase == NightPhase.Briefing || phase == NightPhase.Score)
        && (local.Controller == null || !local.Controller.IsFallen);

    void Buy(DrinkType drink) => Buy(drink, _menuVenue);

    void Buy(DrinkType drink, int venue)
    {
        var why = _night.WhyNot(drink, venue, NetworkPlayer.Local);
        if (why != null) { Toast(why, UIKit.Bad); return; }
        _night.RequestBuy(drink, venue);
    }

    static string PlayerName(ulong client)
    {
        var nm = Unity.Netcode.NetworkManager.Singleton;
        if (nm != null && nm.SpawnManager != null)
        {
            var po = nm.SpawnManager.GetPlayerNetworkObject(client);
            var p = po != null ? po.GetComponent<NetworkPlayer>() : null;
            if (p != null) return p == NetworkPlayer.Local ? "You" : p.DisplayName;
        }
        return $"Player {client}";
    }

    /// <summary>
    /// Esc frees the mouse; a click that no HUD element took grabs it back for walking. Handled here
    /// because this HUD owns Cursor.lockState and re-applies it every frame. (IMGUI events only; nothing is drawn.)
    /// </summary>
    void OnGUI()
    {
        if (_night == null || !_night.IsSpawned) return;
        var e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) _cursorFree = true;
        else if (e.type == EventType.MouseUp && _cursorFree && !_menuOpen && !_wardrobeOpen && !OverHud()
                 && (_night.CurrentPhase == NightPhase.Briefing || _night.CurrentPhase == NightPhase.Run))
            _cursorFree = false;
    }

    /// <summary>True over any uGUI element (HUD, session bar), so clicking a button never grabs the mouse.</summary>
    static bool OverHud()
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        return es != null && es.IsPointerOverGameObject();
    }

    // ─────────────────────────── presentation ───────────────────────────

    void Present(NightPhase phase, int venue)
    {
        var n = _night.Night;
        var theme = _night.Theme;
        string cityName = theme != null ? theme.displayName.ToUpperInvariant() : "THE CITY";
        var local = NetworkPlayer.Local;
        ulong me = local != null ? local.OwnerClientId : ulong.MaxValue;
        bool walking = phase == NightPhase.Briefing || phase == NightPhase.Run;

        _view.SetMode(phase switch
        {
            NightPhase.Briefing => HudMode.Briefing,
            NightPhase.Run => HudMode.Run,
            _ => HudMode.Results,
        });

        if (phase == NightPhase.Briefing)
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            _view.SetBriefing(new HudView.BriefingData
            {
                night = n.Number, quota = n.Quota, barsInTown = n.Bars, city = cityName,
                tagline = theme != null ? theme.tagline : "",
                lastCall = _night.FormatClock(_night.LastCallMinutes), sunrise = _night.FormatClock(_night.SunriseMinutes),
                meetingBar = VenueName(NightManager.MeetingVenue), isHost = nm != null && nm.IsServer,
                cursorLocked = Cursor.lockState == CursorLockMode.Locked,
            });
        }
        else if (phase == NightPhase.Run)
        {
            float clock = _night.ClockMinutes, lastCall = _night.LastCallMinutes, sunrise = Mathf.Max(1f, _night.SunriseMinutes);
            bool open = _night.BarsOpen;
            _view.SetRun(new HudView.RunData
            {
                night = n.Number, city = cityName, bars = _night.DistinctBarsVisited, quota = n.Quota, drinks = _night.DrinksFor(me),
                clock = _night.FormatClock(clock),
                next = open ? $"LAST CALL AT {_night.FormatClock(lastCall)}" : $"LAST CALL!  HOME BY {_night.FormatClock(sunrise)}",
                lastCallPassed = !open, progress = clock / sunrise, lastCallMark = lastCall / sunrise,
            });
            _feedItems.Clear();
            for (int i = _feed.Count - 1; i >= 0; i--)
            {
                float age = Time.time - _feed[i].time;
                if (age > FeedSeconds) continue;
                _feedItems.Add(new HudView.FeedItem { text = _feed[i].text, color = _feed[i].color, drink = _feed[i].drink, alpha = Mathf.Clamp01(FeedSeconds - age) });
            }
            _view.SetFeed(_feedItems);
        }
        else
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            bool showRows = nm != null && nm.IsServer; // ConnectedClientsIds is server-only; clients see the summary
            HudView.ResultRow[] rows = null;
            if (showRows)
            {
                var ids = nm.ConnectedClientsIds;
                rows = new HudView.ResultRow[ids.Count];
                for (int i = 0; i < ids.Count; i++)
                    rows[i] = new HudView.ResultRow { name = PlayerName(ids[i]), drinks = _night.DrinksFor(ids[i]), home = _night.IsHome(ids[i]) };
            }
            bool home = phase == NightPhase.Home;
            _view.SetResults(new HudView.ResultsData
            {
                night = n.Number, city = cityName, bars = _night.DistinctBarsVisited, quota = n.Quota, playersHome = _night.PlayersHome,
                met = _night.DistinctBarsVisited >= n.Quota, rows = rows,
                title = home ? (_night.IsHome(me) ? "YOU MADE IT HOME" : "THE SUN IS UP") : "THE MORNING AFTER",
                button = home ? "GO TO SLEEP" : "NEXT NIGHT",
            });
        }

        PresentGuard(walking && !_menuOpen && !_wardrobeOpen ? local : null);
        // Ordering: cash, prompt, menu, toast, compass.
        if (!walking || local == null)
        {
            _view.SetPrompt(null, Color.white);
            _view.SetMenu(false, null, Color.white, null);
            _view.SetCompass(false, 0f, null, 0f, false);
            return;
        }
        _view.SetCash(local.Cash);
        float toastAge = Time.time - _toastTime;
        if (BalanceWarning(local, out string warn, out Color warnColor)) _view.SetToast(warn, warnColor, 1f);
        else _view.SetToast(_toast != null && toastAge < ToastSeconds ? _toast : null, _toastColor, Mathf.Clamp01(ToastSeconds - toastAge));

        if (_menuOpen)
        {
            _menuRows.Clear();
            foreach (var d in Drinks.Menu)
            {
                var info = Drinks.Get(d);
                _menuRows.Add(new HudView.MenuRow { drink = d, name = info.Name, blurb = info.Blurb, price = info.Price, reason = _night.WhyNot(d, _menuVenue, local) });
            }
            _view.SetMenu(true, VenueName(_menuVenue), VenueColor(_menuVenue), _menuRows);
            _view.SetPrompt(null, Color.white);
        }
        else
        {
            _view.SetMenu(false, null, Color.white, null);
            if (venue == NoVenue) GrabPrompt(local);
            else if (_drinkShelf)
            {
                if (_shelfSlot < 0) _view.SetPrompt("Look at a drink on the shelf", VenueColor(venue), "Aim");
                else
                {
                    var info = Drinks.Get(Drinks.Menu[_shelfSlot]);
                    _view.SetPrompt($"Order {info.Name}  ${info.Price}", new Color(.43f,.9f,.68f),
                        NetworkPlayer.Local.GetComponent<PlayerInputReader>().LookFromGamepad ? "LT" : "LMB");
                }
            }
            else _view.SetPrompt(venue == NightManager.MeetingVenue ? "Order from the bartender" : $"Order at {VenueName(venue)}", VenueColor(venue));
        }

        if (phase == NightPhase.Briefing) CompassTo(_night.City != null ? _night.City.MeetingOrderPoint : null, VenueName(NightManager.MeetingVenue), 4f, false);
        else Compass(_night.BarsOpen, me);
    }

    /// <summary>The nearest bar you haven't drunk at (or home after last call).</summary>
    void Compass(bool open, ulong me)
    {
        var city = _night.City;
        var local = NetworkPlayer.Local;
        if (city == null || !city.HasCity || local == null || _night.IsHome(me)) { _view.SetCompass(false, 0f, null, 0f, false); return; }

        Vector3 from = local.transform.position;
        Transform target = null;
        string label = null;
        float best = float.MaxValue;
        if (open)
        {
            foreach (var bar in city.Bars)
            {
                if (bar == null || _night.HasDrunkAt(bar.Index, me)) continue;
                float d = (bar.transform.position - from).sqrMagnitude;
                if (d < best) { best = d; target = bar.transform; label = bar.BarName; }
            }
        }
        bool home = false;
        if (target == null && city.Home != null) { target = city.Home; label = "HOME"; home = true; }
        CompassTo(target, label, 0f, home);
    }

    /// <summary>The compass toward a target (hidden within <paramref name="hideWithin"/> m and while the menu is open).</summary>
    void CompassTo(Transform target, string label, float hideWithin, bool home)
    {
        var local = NetworkPlayer.Local;
        var cam = Camera.main;
        if (target == null || local == null || cam == null || _menuOpen) { _view.SetCompass(false, 0f, null, 0f, false); return; }
        Vector3 to = target.position - local.transform.position;
        float dist = to.magnitude;
        to.y = 0f;
        Vector3 camFwd = cam.transform.forward; camFwd.y = 0f;
        if (dist < hideWithin || camFwd.sqrMagnitude < 0.001f || to.sqrMagnitude < 0.001f) { _view.SetCompass(false, 0f, null, 0f, false); return; }
        _view.SetCompass(true, Vector3.SignedAngle(camFwd, to, Vector3.up), label.ToUpperInvariant(), dist, home);
    }

    void PresentGuard(NetworkPlayer local)
    {
        var combat = local != null ? local.GetComponent<PlayerCombat>() : null;
        if (combat == null || !combat.FistsUp) { _view.SetGuard(null, false); return; }
        if (local.Grappling)
        {
            _view.SetGuard(local.GetComponent<PlayerInputReader>().LookFromGamepad ?
                "B  SHOVE   /   RELEASE X TO LET GO" : "F  SHOVE   /   RELEASE R TO LET GO", false);
            return;
        }
        var camera = local.Controller.CameraRig;
        Transform focus = camera != null ? camera.FocusedOpponent : null;
        string text = focus != null ? "LOCKED ON" : null;
        var system = PedestrianSystem.Instance;
        PedestrianBody closest = null;
        float nearest = 12.25f;
        if (system != null)
        {
            foreach (var ped in system.Bodies)
            {
                if (ped == null || ped.GuardSide == GuardDirection.None || (focus != null && focus != ped.transform)) continue;
                Vector3 to = ped.transform.position - local.transform.position;
                if (to.sqrMagnitude >= nearest || Vector3.Dot(to.normalized, combat.AimDirection) < 0.55f) continue;
                nearest = to.sqrMagnitude;
                closest = ped;
            }
        }
        if (closest != null)
        {
            text = (text == null ? "" : text + "   /   ") + "THEY COVER " +
                PedestrianBody.MirrorSide(closest.GuardSide).ToString().ToUpperInvariant();
        }
        _view.SetGuard(text, closest != null);
    }

    bool BalanceWarning(NetworkPlayer local, out string text, out Color color)
    {
        text = null; color = Color.white;
        var drunk = local.GetComponent<DrunkPhysics>();
        var pc = local.GetComponent<PlayerController>();
        var cam = Camera.main;
        if (drunk == null || pc == null || cam == null || pc.IsFallen || !drunk.IsStaggering) return false;
        Vector3 lean = drunk.LeanWorld;
        if (lean.sqrMagnitude < 0.0001f) return false;
        Vector3 f = cam.transform.forward; f.y = 0f;
        float ang = Vector3.SignedAngle(f.sqrMagnitude > 0.001f ? f : Vector3.forward, -lean, Vector3.up);
        string way = Mathf.Abs(ang) < 45f ? "FORWARD" : Mathf.Abs(ang) > 135f ? "BACK" : ang > 0f ? "RIGHT" : "LEFT";
        float danger = Mathf.InverseLerp(0.7f, 0.95f, drunk.LeanAmount);
        text = danger > 0.6f ? $"GOING DOWN! STEER {way}!" : $"WHOA! STEER {way} TO CATCH IT";
        color = Color.Lerp(new Color(1f, 0.75f, 0.2f), new Color(1f, 0.25f, 0.3f), danger);
        if (danger > 0.6f && Mathf.Repeat(Time.time * 6f, 1f) < 0.3f) color *= 0.7f;
        return true;
    }

    /// <summary>Show grab and throw hints for the current input device.</summary>
    void GrabPrompt(NetworkPlayer local)
    {
        var grab = local != null ? local.GetComponent<PlayerGrab>() : null;
        if (grab != null && grab.Held != null)
            _view.SetPrompt("Throw or release grab to drop", new Color(1f, 0.55f, 0.2f), local.GetComponent<PlayerInputReader>().LookFromGamepad ? "RT" : "LMB");
        else if (grab != null && grab.Target != null)
            _view.SetPrompt($"Hold to grab {grab.Target.DisplayName.ToLowerInvariant()}", new Color(1f, 0.75f, 0.25f), local.GetComponent<PlayerInputReader>().LookFromGamepad ? "X" : "R");
        else _view.SetPrompt(null, Color.white);
    }
}
