using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The crawl HUD's logic (local only; added to NightManager at runtime). The look is <see cref="HudView"/>
/// (uGUI, built in code); this class reads NightManager's synced state every frame and feeds it:
///   • Briefing: tonight's city and where to meet (the meeting bar by the taxi); the host can
///     reroll the city or its layout; Start the crawl.
///   • Run: clock with last call / sunrise, crew haul, your drinks, a feed of who bought what
///     where, and in the full game an arrow to the nearest bar you haven't drunk at. Core Mode has no arrow.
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
    Mixer _mixer;
    bool _trackHome;
    Transform _route;
    void CycleMixer()
    {
        if (_menuOpen && _menuVenue >= 0 && !_night.Core) _mixer = (Mixer)(((int)_mixer + 1) % 3);
    }
    DrinkType[] CurrentMenu => Drinks.MenuFor(_night.Night.Seed, _menuVenue);
    void PickRow(int row)
    {
        if (!_menuOpen || row < 0) return;
        if (row < CurrentMenu.Length) Buy(CurrentMenu[row]);
        else BuyGood(_menuVenue, row - CurrentMenu.Length);
    }
    bool _consumingOrder;
    const int NoVenue = int.MinValue;
    bool _menuOpen, _cursorFree, _wasCore;
    // Wardrobe (local): change your look in the briefing or on the results screen.
    WardrobeView _wardrobe;
    bool _wardrobeOpen;
    // The morning after (Core Mode): last night's photos, once, before you can do anything else.
    PhotoView _photos;
    bool _photosDue;
    float _photosUntil;
    bool PhotosOpen => _photos != null && _photos.Open;
    // The machine in the house (Core Mode): bottle caps, all on this side of the screen.
    ShopView _shop;
    bool _shopOpen;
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
        if (_night != null) { _night.Purchased += OnPurchased; _night.PurchaseRejected += OnRejected; _night.StreetResult += Toast; _night.GoodSold += OnGoodSold; _night.HouseNews += OnHouseNews; _night.Found += OnFound; _night.HunterGone += OnHunterGone; _night.SkinTurned += OnSkinTurned; _night.DareDone += OnDareDone; }
        if (_view == null)
        {
            _view = HudView.Create();
            _view.DifferentCity += () => _night.RerollCity(true);
            _view.NewLayout += () => _night.RerollCity(false);
            _view.StartRun += () => { if (_night.InHouse) _night.LeaveHouse(); else _night.StartRun(); };
            _view.SwitchCore += () => _night.SetCoreMode(!_night.Core);
            _view.ToggleRoute += () => _trackHome = !_trackHome;
            _view.CycleMixer += CycleMixer;
            _view.ResultsButton += () =>
            {
                if (_card.HasValue) { CloseCard(); return; }
                // A test with a house: one card, then you're on your feet in the living room.
                if (_night.CurrentPhase == NightPhase.Home) { _night.CompleteHome(); if (_night.HasHouse) _night.StartNextNight(); }
                else _night.StartNextNight();
            };
            _view.BuyClicked += PickRow;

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
            _wardrobe.SpecialClicked += () => Special(true);
        }
        _wardrobe.gameObject.SetActive(true);
        if (_photos == null)
        {
            _photos = PhotoView.Create();
            _photos.Pin += p => _night.PinPhoto(p);
        }
        _photos.gameObject.SetActive(true);
        if (_shop == null)
        {
            _shop = ShopView.Create();
            _shop.DoneClicked += () => _shopOpen = false;
            _shop.BackClicked += () => Special(false);
            _shop.Changed += OnShop;
        }
        _shop.gameObject.SetActive(true);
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
        if (_night != null) { _night.Purchased -= OnPurchased; _night.PurchaseRejected -= OnRejected; _night.StreetResult -= Toast; _night.GoodSold -= OnGoodSold; _night.HouseNews -= OnHouseNews; _night.Found -= OnFound; _night.HunterGone -= OnHunterGone; _night.SkinTurned -= OnSkinTurned; _night.DareDone -= OnDareDone; }
        if (_view != null) _view.gameObject.SetActive(false);
        if (_wardrobe != null) _wardrobe.gameObject.SetActive(false);
        if (_photos != null) _photos.gameObject.SetActive(false);
        if (_shop != null) _shop.gameObject.SetActive(false);
        if (_camera != null) _camera.Showcase = false;
    }

    void OnDestroy()
    {
        if (_view != null) Destroy(_view.gameObject);
        if (_wardrobe != null) Destroy(_wardrobe.gameObject);
        if (_photos != null) Destroy(_photos.gameObject);
        if (_shop != null) Destroy(_shop.gameObject);
    }

    // The wardrobe has two doors: your own clothes, and what costs caps.
    void Special(bool on)
    {
        if (_spot != HouseSpot.Wardrobe) return;
        _shopOpen = on; _wardrobeOpen = !on;
    }

    // Something bought, put on or only tried on.
    void OnShop()
    {
        var me = NetworkPlayer.Local;
        if (me == null) return;
        me.PutOn(Purse.Worn);
        me.Report(Purse.Perks);
        me.TryOn = _shop.Open ? _shop.Look : null;
        if (_shop.Open && WareTable.Get(_shop.Picked).Slot == WareSlot.Falls) FallParty.Burst(_shop.Picked, me.transform.position + Vector3.up * .5f);
    }

    void OnDareDone(ulong client, string what)
    {
        bool mine = NetworkPlayer.Local != null && client == NetworkPlayer.Local.OwnerClientId;
        _feed.Add(new FeedLine { text = $"<b>{PlayerName(client)}</b> {(mine ? "did your dare" : "did a dare")}: {what}", color = UIKit.Pink, time = Time.time + 2f, drink = DrinkType.Water });
        if (_feed.Count > 6) _feed.RemoveAt(0);
        if (mine) { Toast($"DARE DONE!  +{Purse.ForDare} CAPS", UIKit.Pink); _toastTime += 1f; }
    }

    bool _ordersCalled;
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
        string article = drink == DrinkType.Water ? "" : "aeiou".Contains(char.ToLowerInvariant(info.Name[0]).ToString()) ? "an " : "a ";
        _feed.Add(new FeedLine { text = $"<b>{who}</b> bought {article}{info.Name.ToLowerInvariant()} at {VenueName(venue)}", color = VenueColor(venue), time = Time.time, drink = drink });
        if (_feed.Count > 6) _feed.RemoveAt(0);
        if (NetworkPlayer.Local != null && client == NetworkPlayer.Local.OwnerClientId)
        {
            if (venue >= 0 && info.Alcoholic) _menuOpen = false;
            Toast(DrinkMix.IsPower(info.Move) ? "HOUSE POWER! " + info.Action : info.Action, UIKit.Good);
            if (venue >= 0 && info.Alcoholic || _night.Core) Gossip(venue, client);
        }
    }

    void OnGoodSold(ulong client, BarGood good, int venue)
    {
        var info = BarGoods.Get(good);
        _feed.Add(new FeedLine { text = $"<b>{PlayerName(client)}</b> got {info.Name.ToLowerInvariant()}", color = VenueColor(venue), time = Time.time, drink = DrinkType.Water });
        if (_feed.Count > 6) _feed.RemoveAt(0);
        if (NetworkPlayer.Local != null && client == NetworkPlayer.Local.OwnerClientId) Toast(info.Effect, UIKit.Good);
    }

    void OnHouseNews(string text)
    {
        Toast(text, UIKit.Good);
        _toastTime += 1.5f;
    }

    void OnFound(ulong client, string what, bool good)
    {
        bool mine = NetworkPlayer.Local != null && client == NetworkPlayer.Local.OwnerClientId;
        if (good || !mine)
        {
            _feed.Add(new FeedLine { text = $"<b>{PlayerName(client)}</b> found: {what}", color = good ? UIKit.Good : UIKit.Muted, time = Time.time, drink = DrinkType.Water });
            if (_feed.Count > 6) _feed.RemoveAt(0);
        }
        if (!mine) return;
        for (int i = 1; i < LootTable.Count; i++)
            if (LootTable.Get((Loot)i).Name == what) { Toast($"{what.ToUpperInvariant()}!  {LootTable.Get((Loot)i).Does}", UIKit.Good); _toastTime += 1.5f; return; }
        Toast(what, good ? UIKit.Good : UIKit.Muted);
    }

    // Somebody near you just came apart (NightManager.Skins.cs). Says the rule, not too often.
    float _skinWarned = -99f;
    void OnSkinTurned(NightManager.SkinState skin, bool onePlayer)
    {
        var local = NetworkPlayer.Local;
        if (local == null || (skin.Position - local.transform.position).sqrMagnitude > 45f * 45f || Time.time - _skinWarned < 40f) return;
        _skinWarned = Time.time;
        Toast(onePlayer ? "THAT WASN'T A PERSON. DON'T STOP MOVING" : "THAT WASN'T A PERSON. DON'T BE ALONE", UIKit.Bad);
        _toastTime += 2f;
    }

    float _warned = -99f;
    void OnHunterGone()
    {
        Toast("THE STATUE HAS LEFT ITS PLINTH", UIKit.Bad);
        _toastTime += 2f;
        _warned = -99f;
    }

    // The first time you lay eyes on it out there, and again if it's been a while.
    void WatchStatue(NetworkPlayer local)
    {
        if (local == null || !_night.HunterLoose || !local.SeesHunterNow) return;
        if (Time.time - _warned > 60f && _night.HunterBody != null && (_night.HunterBody.Position - local.transform.position).sqrMagnitude < 900f)
        {
            Toast("IT ONLY MOVES WHEN NOBODY LOOKS. DON'T BLINK", UIKit.Bad);
            _toastTime += 1.5f;
            _warned = Time.time;
        }
        else if (Time.time - _warned > 5f) _warned = Mathf.Max(_warned, Time.time - 40f);
    }

    void BuyGood(int venue, int slot)
    {
        var why = _night.WhyNot(venue, slot, NetworkPlayer.Local);
        if (why != null) { Toast(why, UIKit.Bad); return; }
        _night.RequestGood(venue, slot);
    }

    /// <summary>The barkeep talks: what's on at the nearest bar you haven't been to.</summary>
    void Gossip(int venue, ulong me)
    {
        var city = _night.City;
        var local = NetworkPlayer.Local;
        if (city == null || local == null) return;
        if (Undertones.Overheard() is string odd)
        {
            _feed.Add(new FeedLine { text = $"<b>Barkeep:</b> {odd}", color = UIKit.Text, time = Time.time + 7f });
            if (_feed.Count > 6) _feed.RemoveAt(0);
            return;
        }
        if (_night.Core)
        {
            // Nobody draws you a map: they tell you the way.
            if (Directions.Barkeep(_night, venue) is not string way) return;
            Toast($"\"{char.ToUpperInvariant(way[0])}{way.Substring(1)}.\"", UIKit.Text);   // the feed cuts long lines short
            _toastTime += 4.5f;
            return;
        }
        BarVenue near = null;
        float best = float.MaxValue;
        foreach (var bar in city.Bars)
        {
            if (bar == null || bar.Index == venue || _night.HasDrunkAt(bar.Index, me)) continue;
            float d = (bar.transform.position - local.transform.position).sqrMagnitude;
            if (d < best) { best = d; near = bar; }
        }
        if (near == null) return;
        _feed.Add(new FeedLine { text = $"<b>Barkeep:</b> {near.BarName}, {_night.Concept(near.Index).Rumour}", color = near.NeonColor, time = Time.time + 6f, drink = _night.Concept(near.Index).Special });
        if (_feed.Count > 6) _feed.RemoveAt(0);
    }

    void OnRejected(string reason) => Toast(reason, UIKit.Bad);

    void Toast(string text, Color color) { _toast = text; _toastColor = color; _toastTime = Time.time; }

    // ─────────────────────────── input, cursor, menu ───────────────────────────

    /// <summary>Where the local player could order right now: meeting bar, a crawl bar's door, or none.</summary>
    int CurrentVenue(NightPhase phase)
    {
        var keeper = BartenderNPC.LocalInRange;
        if (keeper == null || keeper.Venue >= 0 && phase != NightPhase.Run) return NoVenue;
        return keeper.Venue;
    }

    void Update()
    {
        if (_night == null || !_night.IsSpawned) { _card = null; _wardrobeOpen = _menuOpen = _shopOpen = false; if (_view != null) _view.SetMode(HudMode.Hidden); return; }
        var phase = _night.CurrentPhase;
        _instance = this;
        // Entering the briefing (or joining into it) starts with the mouse free, so the host can click
        // the reroll / Start buttons straight away; a click on the game or Tab grabs it for walking.
        if (phase != _lastPhase || _night.Core != _wasCore) { _trackHome = false; _cursorFree = phase == NightPhase.Briefing && !_night.HasHouse; _photosDue = _night.Core && phase == NightPhase.Briefing && _lastPhase is NightPhase.Score or NightPhase.Home; _photosUntil = Time.time + 15f; _lastPhase = phase; _wasCore = _night.Core; }
        var local = NetworkPlayer.Local;
        var input = local != null ? local.GetComponent<PlayerInputReader>() : null;
        bool walking = NightManager.Walking(phase);
        int venue = walking ? CurrentVenue(phase) : NoVenue;
        _spot = walking && _night.HasHouse ? _night.SpotFor(local) : HouseSpot.None;

        Mornings(phase, local);
        if (PhotosOpen) _spot = HouseSpot.None;

        var town = _night.City;
        var shelf = !town || venue == NoVenue ? null : venue == NightManager.MeetingVenue ? town.DrinkShelf : venue < town.Bars.Count ? town.Bars[venue].Shelf : null;
        Welcome(phase);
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
                        _mixer = Mixer.Plain;
                        var slot = shelf.At(_shelfSlot);
                        if (slot.good >= 0) BuyGood(venue, slot.good);
                        else Buy(slot.drink, venue);
                    }
                }
            }
            controller.OrderClickConsumed = _consumingOrder;
        }
        if (shelf) shelf.Highlight(_shelfSlot);

        if (input != null && input.enabled)
        {
            if (_card.HasValue && phase != NightPhase.Home)
            {
                if (input.InteractPressed || input.CursorPressed) CloseCard();
            }
            else if (PhotosOpen)
            {
                if (input.InteractPressed || input.JumpPressed) _photos.Next();
                else if (input.CursorPressed) _photos.Close();
            }
            else if (_menuOpen)
            {
                if (input.ShovePressed) CycleMixer();
                if (controller) controller.OrderClickConsumed = true;
                int pick = input.MenuPressed;
                PickRow(pick);
                if (input.InteractPressed || input.CursorPressed) _menuOpen = false;
            }
            else if (_shopOpen)
            {
                _shop.Nav(input.MenuStep());
                if (input.JumpPressed) _shop.Act();
                if (_shop.Clothes && input.GrabPressed) Special(false);
                else if (input.InteractPressed || input.CursorPressed || input.ShovePressed) _shopOpen = false;
            }
            else if (_wardrobeOpen)
            {
                _wardrobe.Nav(input.MenuStep());
                if (_night.InHouse && input.GrabPressed) Special(true);
                else if (_night.InHouse ? input.InteractPressed || input.ShovePressed : input.WardrobePressed) _wardrobeOpen = false;
                else if (input.CursorPressed) _wardrobeOpen = false;
            }
            else if (_spot != HouseSpot.None && input.InteractPressed)
            {
                string offer = _night.HouseOffer(_spot, local, out bool can);
                if (_spot == HouseSpot.Machine) _shopOpen = true;
                else if (can && _spot == HouseSpot.Wardrobe) _wardrobeOpen = true;
                else if (can && _spot == HouseSpot.Phone) ConnectionMenu.Open = true;
                else if (can && _spot == HouseSpot.Fridge) _photos.Show(_night.LastNight, _night.Fridge, "What the crew has to show for itself", _night.OnFridge);
                else if (can) _night.UseHouse(_spot); else Toast(offer, UIKit.Muted);
            }
            else if (venue == NoVenue && input.InteractPressed)
            {
                int index=_night.NearbyStop(local,out var stop);
                if (index>=0 && stop.Kind!=NightManager.StreetKind.Rivals) _night.UseStop(index);
            }
            else if (venue != NoVenue && (!shelf || venue >= 0) && input.InteractPressed) { _mixer = Mixer.Plain; _menuOpen = true; _menuVenue = venue; }
            else if (!_night.HasHouse && WardrobeAllowed(phase, local) && input.WardrobePressed) _wardrobeOpen = true;
            else if (input.CursorPressed) _cursorFree = !_cursorFree;
        }
        if (_wardrobeOpen && !WardrobeAllowed(phase, local)) _wardrobeOpen = false;
        if (_shopOpen && (_spot is not (HouseSpot.Machine or HouseSpot.Wardrobe) || !_night.InHouse)) _shopOpen = false;
        if (_shop.Open != _shopOpen)
        {
            _shop.SetOpen(_shopOpen, clothes: _spot == HouseSpot.Wardrobe);
            if (!_shopOpen) OnShop();
        }
        // Back to the machine, so there's a room to look at you from.
        if (_shopOpen && controller) controller.HoldFacing(_shop.Clothes ? 0f : -90f, .2f);
        if (_menuOpen && venue != _menuVenue) _menuOpen = false; // walked (or got knocked) away
        if (local != null && local.Controller != null && local.Controller.IsFallen) _menuOpen = false;

        // On the phone: the keyboard types into its fields, not into the game.
        if (ConnectionMenu.Open && !_night.InHouse) ConnectionMenu.Open = false;
        if (_calling != ConnectionMenu.Open) { _calling = ConnectionMenu.Open; if (input != null) input.enabled = !_calling; }
        if (_card.HasValue && phase == NightPhase.Run) _card = null;
        // Look into the room, so there's space for the camera in front of you.
        if (_wardrobeOpen && _night.InHouse && controller) controller.HoldFacing(0f, .2f);

        bool blocked = _menuOpen || _wardrobeOpen || _shopOpen || PhotosOpen || _calling || _card.HasValue;
        bool free = blocked || _cursorFree || !walking || local == null;
        Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = free;
        if (local != null && local.Controller != null) local.Controller.InputBlocked = blocked;

        // Wardrobe panel + showcase camera (faces your character from the front).
        if (_camera == null) _camera = FindAnyObjectByType<ThirdPersonCamera>();
        if (_camera != null)
        {
            _camera.Showcase = _wardrobeOpen || _shopOpen;
            _camera.Portrait = _wardrobeOpen && _wardrobe != null && _wardrobe.CloseUp || _shopOpen && _shop.Clothes && _shop.Slot == WareSlot.Face;
            _camera.ShowcaseTurn = _shopOpen && _shop.Look.Back == Ware.KegPack && _shop.Slot == WareSlot.Back ? 118f : 0f;
        }
        if (_wardrobe != null)
        {
            _wardrobe.SetOpen(_wardrobeOpen);
            _wardrobe.SetSpecial(_night.InHouse);
            _wardrobe.SetHint(!_night.HasHouse && !_wardrobeOpen && !_shopOpen && !_menuOpen && WardrobeAllowed(phase, local));
            if (_wardrobeOpen) _wardrobe.Refresh(local.AppearanceTarget, local.Appearance.valid ? local.Appearance : PlayerAppearance.Load());
        }

        if (_wardrobeOpen || _shopOpen || PhotosOpen || _calling) _view.SetMode(HudMode.Hidden);
        else if (_card.HasValue && phase != NightPhase.Home) { _view.SetMode(HudMode.Results); _view.SetResults(_card.Value); }
        else Present(phase, venue);
    }

    // The album arrives while everybody is still looking at the results.
    void Mornings(NightPhase phase, NetworkPlayer local)
    {
        if (phase != NightPhase.Briefing || !_night.Core) { if (PhotosOpen) _photos.Close(); _photosDue = false; return; }
        if (!_photosDue || _card.HasValue || local == null || _night.City == null || !_night.City.HasCity) return;
        if (Time.time > _photosUntil) { _photosDue = false; if (_night.LastNight.Count > 0) Toast("LAST NIGHT'S PHOTOS ARE ON THE FRIDGE", UIKit.Amber); return; }
        if (!_night.RollReady) return;
        _photosDue = false;
        bool gone = _night.TryGetComponent<CameraRoll>(out var roll) && roll.Drunkest >= .9f;
        _photos.Show(_night.LastNight, _night.Fridge, gone ? "You won't remember any of this" : "Somebody had a camera", _night.OnFridge);
        _photos.OnlyLastNight();
    }

    HouseSpot _spot;
    bool _calling;
    // How the night went. It stays up in the living room until you put it away.
    HudView.ResultsData? _card;
    /// <summary>The morning's results card is up.</summary>
    public bool ShowingResults => _night != null && _night.IsSpawned && !PhotosOpen && (_card.HasValue || _night.CurrentPhase is NightPhase.Home or NightPhase.Score);
    /// <summary>Where the notes on the left end, measured down from the top.</summary>
    public float NotesEnd => _view != null ? _view.NotesEnd : 404f;
    void CloseCard() { _card = null; _photosUntil = Time.time + 15f; }

    HudView.ResultRow[] Rows()
    {
        var rows = new HudView.ResultRow[_night.Results.Count];
        for (int i = 0; i < rows.Length; i++)
        {
            var r = _night.Results[i];
            rows[i] = new HudView.ResultRow { name = r.Name.ToString(), drinks = r.Stops, money = r.Home ? r.Banked : r.Lost, home = r.Home, hauled = r.Hauled };
        }
        return rows;
    }

    int _greeted = NoVenue;
    /// <summary>Walking up to a new bar: what it is, what's on, what it's known for.</summary>
    void Welcome(NightPhase phase)
    {
        var door = phase == NightPhase.Run ? BarVenue.LocalCurrent : null;
        if (door == null) { if (phase != NightPhase.Run) _greeted = NoVenue; return; }
        if (door.Index == _greeted) return;
        _greeted = door.Index;
        var bar = _night.Concept(door.Index);
        if (door.Index == _night.TrophyBar && TrophyWaits()) { Toast($"That {NightManager.TrophyName(_night.TonightsTrophy)} would look great at home", UIKit.Amber); return; }
        Toast(bar.Night == HouseNight.None ? $"{bar.KindName}: try the {Drinks.Get(bar.Special).Name}" : $"{bar.NightName}! {bar.NightRule}", Color.Lerp(door.NeonColor, Color.white, .35f));
    }

    // Still in there, or did somebody get to it first?
    static bool TrophyWaits()
    {
        foreach (var p in GrabbableProp.All) if (p != null && GrabbableProp.IsTrophy(p.Kind) && !p.Taken) return true;
        return false;
    }

    /// <summary>Clothes change at the wardrobe at home, or without a house before the crawl (briefing) or after it (results), never while down.</summary>
    bool WardrobeAllowed(NightPhase phase, NetworkPlayer local) =>
        local != null && (_night.HasHouse ? _spot == HouseSpot.Wardrobe : phase == NightPhase.Briefing || phase == NightPhase.Score)
        && (local.Controller == null || !local.Controller.IsFallen);

    void Buy(DrinkType drink) => Buy(drink, _menuVenue);

    void Buy(DrinkType drink, int venue)
    {
        var mixer = venue >= 0 && Drinks.Get(drink).Alcoholic ? _mixer : Mixer.Plain;
        var why = _night.WhyNot(drink, venue, NetworkPlayer.Local, mixer);
        if (why != null) { Toast(why, UIKit.Bad); return; }
        _night.RequestBuy(drink, venue, mixer);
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
        else if (e.type == EventType.MouseUp && _cursorFree && !_menuOpen && !_wardrobeOpen && !_shopOpen && !PhotosOpen && !OverHud()
                 && NightManager.Walking(_night.CurrentPhase))
            _cursorFree = false;
    }

    /// <summary>True over any uGUI element (HUD, session bar), so clicking a button never grabs the mouse.</summary>
    static bool OverHud()
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        return es != null && es.IsPointerOverGameObject();
    }

    int _tier = -1;
    float _tierToastAt;
    /// <summary>Crossing a line is a moment: say what it's worth (after the drink's own toast has had its time).</summary>
    void WatchSloshed(NightPhase phase, NetworkPlayer local)
    {
        if (phase != NightPhase.Run || local == null) { _tier = -1; _tierToastAt = 0f; return; }
        int tier = Sloshed.Tier(local.Controller.Drunkness.Drunk);
        if (_tier >= 0 && tier > _tier) _tierToastAt = Time.time + 1.8f;
        else if (_tier >= 0 && tier < _tier) { _tierToastAt = 0f; Toast($"SOBERING UP: {Sloshed.Name(tier)}, {Sloshed.Promise(tier)}", UIKit.Muted); }
        _tier = tier;
        if (_tierToastAt <= 0f || Time.time < _tierToastAt || _night.IsHome(local.OwnerClientId)) return;
        _tierToastAt = 0f;
        Toast($"{Sloshed.Name(tier)}!  {Sloshed.Promise(tier)}", Sloshed.Tint(tier));
    }

    string DareLine(DareState d) => d.Kind == Dare.None ? null : Dares.Text(d, _night) + (d.Goal > 1 && !d.Done ? $"   {d.Count}/{d.Goal}" : "");

    static string CapsWhy()
    {
        string text = "";
        foreach (CapsFor why in System.Enum.GetValues(typeof(CapsFor)))
            if (Purse.Tonight(why) > 0) text += (text == "" ? "" : ", ") + $"{why.ToString().ToLowerInvariant()} {Purse.Tonight(why)}";
        return text;
    }

    static string Powers(DrinkMix mix)
    {
        if (mix.PowerCount > 2) return $"{mix.PowerCount} house powers";   // the full list doesn't fit on the card
        string text = "";
        for (int i = 0; i < mix.PowerCount; i++) text += (i > 0 ? ", " : "") + Drinks.Hint(mix.Power(i)).Split(':')[0];
        return text;
    }

    // ─────────────────────────── presentation ───────────────────────────

    void Present(NightPhase phase, int venue)
    {
        var n = _night.Night;
        var theme = _night.Theme;
        string cityName = theme != null ? theme.displayName.ToUpperInvariant() : "THE CITY";
        var local = NetworkPlayer.Local;
        ulong me = local != null ? local.OwnerClientId : ulong.MaxValue;
        bool walking = NightManager.Walking(phase);

        _view.SetMode(phase switch
        {
            NightPhase.Briefing or NightPhase.House => HudMode.Briefing,
            NightPhase.Run or NightPhase.FirstBar => HudMode.Run,
            _ => HudMode.Results,
        });
        // At home there's a room to walk around in: the card waits behind Tab.
        bool inside = _night.InHouse;
        _view.SetHouse(inside && !_cursorFree, $"NIGHT {n.Number}   ·   {cityName}",
            !inside ? "" : _night.Core ? $"Crew has ${_night.HouseNow.Fund}   ·   {_night.NextGoal}   ·   {Purse.Caps} caps" : $"Crew has ${_night.HouseNow.Fund}   ·   {Purse.Caps} caps   ·   Pick a city, then leave by the front door", _night.CanSwitchCore ? "TAB  options" : "");

        if (phase is NightPhase.Briefing or NightPhase.House)
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            _view.SetBriefing(new HudView.BriefingData
            {
                night = n.Number, cash = _night.StartingCash, barsInTown = n.Bars, city = cityName,
                tagline = theme != null ? theme.tagline : "",
                lastCall = _night.FormatClock(_night.LastCallMinutes), sunrise = _night.FormatClock(_night.SunriseMinutes),
                meetingBar = VenueName(NightManager.MeetingVenue), isHost = nm != null && nm.IsServer,
                cursorLocked = Cursor.lockState == CursorLockMode.Locked,
                core = _night.Core, canSwitch = _night.CanSwitchCore, hasHouse = _night.HasHouse, inside = inside,
            });
        }
        else if (phase is NightPhase.Run or NightPhase.FirstBar)
        {
            float clock = _night.ClockMinutes, lastCall = _night.LastCallMinutes, sunrise = Mathf.Max(1f, _night.SunriseMinutes);
            bool open = _night.BarsOpen || _night.InFirstBar;
            _view.SetRun(new HudView.RunData
            {
                night = n.Number, city = cityName, bars = _night.DistinctBarsVisited, drinks = _night.DrinksFor(me),
                core = _night.Core,
                crew = _night.Core ? _night.CrewWorth : _night.Earnings(), secured = _night.Earnings(securedOnly:true),
                carried = _night.Earnings(me), home = _night.IsHome(me), trackHome = _trackHome,
                drunk = local != null ? local.Controller.Drunkness.Drunk : 0f,
                clock = _night.FormatClock(clock),
                chaos = _night.Chaos, chaosName = _night.ChaosName, chaosLevel = _night.ChaosLevel,
                next = _night.InFirstBar ? "THE NIGHT STARTS OUTSIDE" : _night.LastOrders ? "LAST ORDERS!  DRINKS PAY DOUBLE" : open ? $"LAST CALL AT {_night.FormatClock(lastCall)}" : $"LAST CALL!  HOME BY {_night.FormatClock(sunrise)}",
                dare = local != null && _night.Core ? DareLine(local.Challenge) : null, dareDone = local != null && local.Challenge.Done,
                lastCallPassed = !open, progress = _night.RunProgress, lastCallMark = _night.LastCallMark,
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
            bool morning = _night.HasHouse && !PlayTest.Running;   // it goes on by itself
            bool showRows = morning || nm != null && nm.IsServer; // ConnectedClientsIds is server-only; clients see the summary
            HudView.ResultRow[] rows = null;
            if (_night.HasHouse) rows = Rows();
            else if (showRows)
            {
                var ids = nm.ConnectedClientsIds;
                rows = new HudView.ResultRow[ids.Count];
                for (int i = 0; i < ids.Count; i++)
                    rows[i] = new HudView.ResultRow { name = PlayerName(ids[i]), drinks = _night.DrinksFor(ids[i]), home = _night.IsHome(ids[i]), money = _night.Earnings(ids[i]) };
            }
            bool home = phase == NightPhase.Home;
            var card = new HudView.ResultsData
            {
                core = _night.Core,
                caps = Purse.Caps, capsTonight = Purse.TonightAll, capsWhy = CapsWhy(),
                night = n.Number, city = cityName, bars = _night.DistinctBarsVisited, playersHome = _night.PlayersHome,
                rows = rows, secured = _night.Earnings(securedOnly:true),
                carried = _night.Earnings(me), banked = _night.IsHome(me), client = !showRows,
                lifetime = local ? local.LifetimeEarnings : 0, bonus = local ? local.WalletBonus : 0,
                tier = local ? local.HomeTier : -1, hauled = local && local.HauledHome, kept = local ? Powers(local.Tomorrow) : "",
                title = home ? (_night.IsHome(me) ? "YOU MADE IT HOME" : "THE SUN IS UP") : "THE MORNING AFTER",
                button = home && _night.HasHouse ? "BACK TO THE HOUSE" : home ? "GO TO SLEEP" : "NEXT NIGHT", wait = morning,
            };
            _view.SetResults(card);
            if (morning) { card.wait = false; card.button = "GET UP"; _card = card; }
        }

        WatchSloshed(phase, local);
        if (phase == NightPhase.Run) WatchStatue(local);
        if (_night.LastOrders != _ordersCalled)
        {
            _ordersCalled = _night.LastOrders;
            if (_ordersCalled && !_night.IsHome(me)) { Toast("LAST ORDERS!  EVERY NEW BAR PAYS DOUBLE", UIKit.Amber); _toastTime += 2f; }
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
        _view.SetCash(local.Cash, local.Controller.Drunkness, Carrying(local));
        float toastAge = Time.time - _toastTime;
        if (BalanceWarning(local, out string warn, out Color warnColor)) _view.SetToast(warn, warnColor, 1f);
        else _view.SetToast(_toast != null && toastAge < ToastSeconds ? _toast : null, _toastColor, Mathf.Clamp01(ToastSeconds - toastAge));

        if (_menuOpen)
        {
            _menuRows.Clear();
            foreach (var d in CurrentMenu)
            {
                var info = Drinks.Get(d);
                Mixer mixer = info.Alcoholic ? _mixer : Mixer.Plain;
                string effect = local.Discovered(d,mixer) ? Drinks.Effect(info.Move,mixer) : "Unknown mix · try to reveal";
                string description = _night.Core ? (info.Alcoholic ? $"+{info.Strength * 100f:0}% drunk\n{info.Action}" : info.Action) : mixer == Mixer.Plain ? info.MenuText : info.Action + "\n" + effect;
                _menuRows.Add(new HudView.MenuRow { drink = d, name = info.Name, blurb = description,
                    price = _night.Price(d,_menuVenue,me,mixer), reason = _night.WhyNot(d, _menuVenue, local, mixer) });
            }
            string kicker = null;
            if (_menuVenue >= 0)
            {
                var bar = _night.Concept(_menuVenue);
                for (int i = 0; i < bar.Goods.Length; i++)
                {
                    var good = BarGoods.Get(bar.Goods[i]);
                    _menuRows.Add(new HudView.MenuRow { icon = bar.Goods[i].ToString(), name = good.Name, blurb = good.Effect, price = good.Price, reason = _night.WhyNot(_menuVenue, i, local) });
                }
                kicker = bar.Night == HouseNight.None ? bar.KindName : $"{bar.NightName}: {bar.NightRule.ToUpperInvariant()}";
            }
            _view.SetMenu(true, VenueName(_menuVenue), VenueColor(_menuVenue), _menuRows, _mixer,
                _night.CanDrinkAt(_menuVenue,me) ? _night.NextReward(me,_mixer,_menuVenue) : 0, kicker, _night.Core);
            _view.SetPrompt(null, Color.white);
        }
        else
        {
            _view.SetMenu(false, null, Color.white, null);
            if (local.Gear.ReloadUntil != 0) _view.SetPrompt(null,Color.white);
            else if (_spot != HouseSpot.None)
            {
                string offer = _night.HouseOffer(_spot, local, out bool can);
                _view.SetPrompt(offer, can ? UIKit.Good : UIKit.Muted, !can ? "!" : local.GetComponent<PlayerInputReader>().LookFromGamepad ? "Y" : "E");
            }
            else if (venue==NoVenue && _night.NearbyStop(local,out var stop)>=0)
            {
                bool pad=local.GetComponent<PlayerInputReader>().LookFromGamepad;
                _view.SetPrompt(stop.Prompt(local),stop.Tint,stop.Kind==NightManager.StreetKind.Rivals ? "!" : pad ? "Y" : "E");
            }
            else if (venue == NoVenue && local.HelpTarget == null && _night.NearbyLoot(local, out var find) >= 0)
            {
                bool pad = local.GetComponent<PlayerInputReader>().LookFromGamepad;
                string what = find.Kind switch { LootKind.Bin => "the bin", LootKind.Box => "the lost property", LootKind.Case => "the suitcase", _ => "" };
                _view.SetPrompt(find.Kind == LootKind.Sack ? $"Pick up the {LootTable.Get(find.Item).Name.ToLowerInvariant()}" :
                    local.SearchProgress > 0f ? $"Going through {what}   {new string('I', Mathf.RoundToInt(local.SearchProgress * 12f))}" : $"Hold to go through {what}   ·   it makes noise", UIKit.Amber, pad ? "Y" : "E");
            }
            else if (local.Armed && venue == NoVenue)
            {
                var gear = local.Gear;
                string action = gear.Kind == WeaponKind.Bat ? _night.Core ? $"Bat   ·   {gear.Rounds} hits left in it" : "Bat   ·   Tap or hold + drag" :
                    gear.Rounds == 0 ? "Pistol empty" : $"Pistol   ·   {gear.Rounds}/6   ·   Fire";
                bool pad = local.GetComponent<PlayerInputReader>().LookFromGamepad;
                _view.SetPrompt(action + (pad ? "    D-pad right to drop" : "    3 to drop"),UIKit.Amber,pad ? "RT" : "LMB");
            }
            else if (venue == NoVenue) GrabPrompt(local);
            else if (_drinkShelf)
            {
                if (_shelfSlot < 0) _view.SetPrompt(venue < 0 ? "Look at a drink on the shelf" : "Point at the shelf   ·   E  menu and mixers", VenueColor(venue), "Aim");
                else
                {
                    var slot = _drinkShelf.At(_shelfSlot);
                    string line;
                    if (slot.good >= 0)
                    {
                        var good = BarGoods.Get(_night.Concept(venue).Goods[slot.good]);
                        string deal = _night.Concept(venue).Goods[slot.good] == BarGood.Buyer ? _night.Offer(local, out var find2) is > 0 and var pays ? $"${pays} for your {LootTable.Get(find2).Name.ToLowerInvariant()}" : null : null;
                        line = $"{good.Name}{(good.Price > 0 ? $"  ${good.Price}" : "")}    {deal ?? _night.WhyNot(venue, slot.good, local) ?? good.Effect}";
                    }
                    else
                    {
                        var info = Drinks.Get(slot.drink);
                        string preview = local.Mix.Preview(info,local.Controller.Drunkness.Drunk);
                        if (venue >= 0) preview = _night.WhyNot(slot.drink, venue, local) ?? Drinks.Hint(info.Move);
                        line = $"{info.Name}  ${_night.Price(slot.drink, venue, me)}    {preview}";
                    }
                    _view.SetPrompt(line, new Color(.43f,.9f,.68f),
                        NetworkPlayer.Local.GetComponent<PlayerInputReader>().LookFromGamepad ? "LT" : "LMB");
                }
            }
            else _view.SetPrompt(venue == NightManager.MeetingVenue ? "Order from the bartender" : $"Order at {VenueName(venue)}", VenueColor(venue));
        }

        if (_route == null) _route = _view.transform.Find("Root/Route");
        if (_route != null && _route.gameObject.activeSelf == _night.Core) _route.gameObject.SetActive(!_night.Core);   // its button turns the arrow round
        // Core Mode: no arrows. The city shows the way (CityLeads, Directions).
        if (inside || _night.Core || local != null && CityPower.Grid(local.transform.position) <= 0f) _view.SetCompass(false, 0f, null, 0f, false);
        else if (phase == NightPhase.Briefing) CompassTo(_night.City != null ? _night.City.MeetingOrderPoint : null, VenueName(NightManager.MeetingVenue), 4f, false);
        else Compass(_night.BarsOpen && !_trackHome, me);
    }

    static string Carrying(NetworkPlayer local)
    {
        string goods = BarGoods.List(local.Goods);
        var kit = local.Kit;
        if (kit.Hand == Loot.None && kit.Pocket == Loot.None) return goods;
        bool pad = local.GetComponent<PlayerInputReader>().LookFromGamepad;
        float wait = local.HandWait;
        string hand = kit.Hand == Loot.None ? "" : wait > 0f ? $"{Named(kit.Hand, kit.HandLeft)} {wait:0.0}s"
            : kit.Hand == Loot.Leash && local.Leashed != null ? $"[{(pad ? "LB" : "Q")}] YANK" : kit.Hand == Loot.Torch ? "Tiki torch" : $"[{(pad ? "LB" : "Q")}] {Named(kit.Hand, kit.HandLeft)}";
        string text = kit.Pocket == Loot.None ? hand : $"{hand}  ·  [{(pad ? "D-pad right" : "3")}] {Named(kit.Pocket, kit.PocketLeft)}";
        return goods == "" ? text : $"{text}  ·  {goods}";
    }
    static string Named(Loot item, byte left) => left > 0 ? $"{LootTable.Get(item).Name} x{left}" : LootTable.Get(item).Name;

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
        if (open && local.Cash >= 4)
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
            bool padded = local.GetComponent<PlayerInputReader>().LookFromGamepad;
            if (_night.Core) { _view.SetGuard(padded ? "RT  THROW   /   RELEASE X TO LET GO" : "CLICK  THROW   /   RELEASE R TO LET GO", false); return; }
            _view.SetGuard(padded ?
                "RT + WHIP VIEW  THROW   /   RELEASE X TO LET GO" : "CLICK + WHIP VIEW  THROW   /   RELEASE R TO LET GO", false);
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
        _view.SetGuard(text, false);   // guards and health sit over their heads (CombatHud)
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
        var item = _night.Nearby(local);
        if (item.Kind != WeaponKind.None && (!grab || !grab.IsHolding))
        {
            string label = item.Kind == WeaponKind.Bat ? "Pick up baseball bat" : $"Pick up pistol   ·   {item.Rounds}/6";
            _view.SetPrompt(label,UIKit.Amber,local.GetComponent<PlayerInputReader>().LookFromGamepad ? "Right" : "3");
            return;
        }
        if (grab != null && grab.Held != null)
            _view.SetPrompt("Throw or release grab to drop", new Color(1f, 0.55f, 0.2f), local.GetComponent<PlayerInputReader>().LookFromGamepad ? "RT" : "LMB");
        else if (grab != null && grab.Target != null)
            _view.SetPrompt($"Hold to grab {grab.Target.DisplayName.ToLowerInvariant()}", new Color(1f, 0.75f, 0.25f), local.GetComponent<PlayerInputReader>().LookFromGamepad ? "X" : "R");
        else _view.SetPrompt(null, Color.white);
    }
}
