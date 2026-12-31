#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

/// <summary>What the two city reviews share: people to try things on, trophies to carry off.</summary>
public abstract class CityReviewBase : ReviewStage
{
    protected const float Up = 1.05f;
    protected static PedestrianSystem Crowd => PedestrianSystem.Instance;
    protected static GrabbableProp Trophy(PropKind kind) => GrabbableProp.All.FirstOrDefault(p => p != null && p.IsSpawned && p.Kind == kind);
    protected int After => Crowd.Bodies.Count(b => b && b.Combat != null && b.Combat.Engaged && b.Combat.Target == _me.OwnerClientId);

    protected void Hold(Loot item) { _me.ServerLoseKit(); _me.ServerTake(item); }

    /// <summary>Somebody on the street with room in front of them.</summary>
    protected PedestrianBody Somebody(float room, System.Func<PedestrianBody, bool> also = null)
    {
        foreach (var b in Crowd.Bodies)
        {
            if (!b || !b.isActiveAndEnabled || b.Hurt || b.Id >= 20000 || Mathf.Abs(b.transform.position.y - _night.City.SpawnPoints[0].position.y) > 1.5f || also != null && !also(b)) continue;
            if (Room(b, room, out _)) return b;
        }
        return null;
    }

    /// <summary>From outside, with all of me in the picture.</summary>
    protected IEnumerator Outside(string name, Vector3 from, Vector3 at, float fov)
    {
        _pc.CameraRig.FirstPerson = false;
        yield return Wait(.3f);
        View(name, from, at, fov);
        _pc.CameraRig.FirstPerson = true;
        yield return Wait(.1f);
    }

    protected static bool Room(PedestrianBody b, float room, out Vector3 at)
    {
        for (int i = 0; i < 12; i++)
        {
            at = b.transform.position + Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * room;
            if (CityNavMesh.Sample(at, .3f, out at) && NetworkPlayer.Clear(b.transform.position + Vector3.up * 1.2f, at + Vector3.up * 1.2f)) return true;
        }
        at = default;
        return false;
    }

    protected void Chase(PedestrianBody b)
    {
        b.Recruit();
        b.Combat.Provoke(_me.OwnerClientId, 0f, Time.time);
        b.LastEventTime = Time.time;
        PedestrianNet.Instance.SendCombatAction(b, PedReaction.Pursue, _me.OwnerClientId, _me.transform.position);
    }

    protected IEnumerator Grab(GrabbableProp prop, Vector3 from)
    {
        Stand(from, prop.transform.position);
        yield return Wait(.3f);
        var cam = Camera.main.transform;
        for (int i = 0; i < 3; i++)
        {
            Vector3 to = Quaternion.LookRotation(prop.transform.position + Vector3.up * .4f - cam.position).eulerAngles, now = cam.eulerAngles;
            _in.LookDegreesOverride = new Vector2(Mathf.DeltaAngle(now.y, to.y), -Mathf.DeltaAngle(now.x, to.x));
            yield return null;
            _in.LookDegreesOverride = Vector2.zero;
            yield return Wait(.08f);
        }
        Cursor.lockState = CursorLockMode.Locked;
        yield return null;
        _in.GrabOverride = true; _in.GrabPressOverride = true; yield return null; yield return null; _in.GrabPressOverride = false;
        yield return Wait(.5f);
    }

    protected IEnumerator Bring(PropKind kind, Trophy what)
    {
        _night.ServerPlayerReachedHome(_me.OwnerClientId);
        _in.GrabOverride = null;
        yield return Wait(1f);
        Expect(_night.HouseNow.Has(what) && Trophy(kind) == null && _night.House.Contains(_me.transform.position), $"the {NightManager.TrophyName(what)} came home; next: {_night.NextGoal}");
    }
}

/// <summary>
/// Solo host, about 70 s: the three cards on the wall, then Midtown: the jukebox, the whistle, the finger, the taxi sign in a power
/// cut. Logs/city_review.txt ("Finished: passed"), Logs/city_*.png. Brooklyn has its own (<see cref="BrooklynReview"/>).
/// </summary>
public sealed class CityReview : CityReviewBase
{
    protected override string LogName => "city_review";
    [MenuItem("BarCrawl/Test/City Review Midtown")]
    static void Run() => Begin<CityReview>();

    protected override IEnumerator Body()
    {
        // Three cards.
        var o = _night.Offers;
        Expect(o.Count == 3 && o.A.Theme != o.B.Theme && o.B.Theme != o.C.Theme && o.A.Theme != o.C.Theme && _night.Chosen == 0, $"three cities: {string.Join(", ", new[] { o.A, o.B, o.C }.Select(c => $"{_night.City.GetTheme(c.Theme).displayName} ({c.Twist})"))}");
        Expect(o.A.Twist == Twist.None && o.B.Twist != Twist.None && o.C.Twist != Twist.None && o.B.Twist != o.C.Twist, "a plain first night, trouble if you want it");
        yield return Until(() => _night.House && _night.House.Contains(_me.transform.position), 5f);
        Vector3 h = _night.House.transform.position;
        yield return Wait(.6f);
        View("city_cards", h + new Vector3(-4.9f, 1.95f, 1.5f), h + new Vector3(-7f, 1.95f, 1.5f), 56f);
        View("city_wall", h + new Vector3(-2.6f, 1.8f, .1f), h + new Vector3(-7f, 1.8f, .1f), 62f);
        for (int i = 1; i <= 3; i++)
        {
            int seed = _night.Night.Seed;
            yield return House(HouseSpot.Map, Vector3.left);
            yield return Until(() => _night.City.Seed != seed, 15f);
            yield return Wait(.5f);
            var want = o[i % 3];
            Expect(_night.Chosen == i % 3 && _night.Night.Twist == want.Twist && _night.City.Seed == want.Seed && _night.Offers.Equals(o), $"card {i % 3 + 1}: {_night.Theme.displayName}, {_night.Night.Twist}, prompt: {_night.HouseOffer(HouseSpot.Map, _me, out _)}");
            if (i == 1) { Shot("city_at_map"); yield return null; }
        }

        // Everything found: what the shelf, the stand and the cards look like then.
        var state = Var<NightManager.HouseState>("_house");
        var full = state.Value; full.Found = ~0;
        foreach (var t in new[] { Loot.Camera, Loot.Leash, Loot.Whistle, Loot.Finger, Loot.Horn, Loot.Extinguisher }) full.Put(t, 2);
        state.Value = full;
        yield return Wait(.6f);
        View("city_shelf", h + new Vector3(-3.6f, 1.75f, -2.6f), h + new Vector3(-3.6f, 1.5f, -5f), 62f);
        View("city_hats", h + new Vector3(6.67f, 1.9f, -3.4f), h + new Vector3(6.67f, 1.55f, -5.4f), 50f);
        View("city_cards_found", h + new Vector3(-4.9f, 1.95f, 1.5f), h + new Vector3(-7f, 1.95f, 1.5f), 56f);
        yield return House(HouseSpot.Fingers, Vector3.back);
        Expect(_me.Kit.Hand == Loot.Finger && _night.HouseNow.Count(Loot.Finger) == 1 && _night.HouseNow.Count(Loot.Whistle) == 2, "one finger off the shelf");
        yield return Press(); yield return Wait(.3f);
        Expect(_me.Kit.Hand == Loot.None && _night.HouseNow.Count(Loot.Finger) == 2, "and back");
        state.Value = default;

        // Midtown in the dark.
        int plain = _night.NextReward(_me.OwnerClientId, Mixer.Plain);
        yield return Go(ThemeOf(t => t.displayName == "Midtown"), 4711, Twist.PowerCut);
        Expect(_night.NextReward(_me.OwnerClientId, Mixer.Plain) == plain + Twists.CashExtra, $"in the dark a stop pays ${plain + Twists.CashExtra} instead of ${plain}");
        _night.StartRun();
        yield return Until(() => _night.CurrentPhase == NightPhase.Run, 3f);
        yield return Wait(.6f);
        var lamps = _night.GetComponent<LightsOut>();
        Expect(lamps.Count > 10 && lamps.Dead == lamps.Count, $"{lamps.Dead} of {lamps.Count} street lights out");
        Shot("city_powercut"); yield return null;
        _me.ServerTake(Loot.TaxiSign);
        yield return Wait(.4f);
        Shot("city_powercut_sign"); yield return null;
        yield return Outside("city_sign", _me.transform.position + _me.transform.forward * 2.2f + _me.transform.right * .7f + Vector3.up * .7f, _me.transform.position + Vector3.up * .55f, 45f);
        var rival = _night.ReviewStops.Count;
        _me.ServerWear(Loot.None);

        yield return Whistle();
        yield return Finger();
        yield return Jukebox();
        Vector3 at = _night.House.transform.position;
        yield return Wait(.4f);
        View("city_home_jukebox", at + new Vector3(-.4f, 1.6f, 2.2f), at + new Vector3(2.1f, .6f, 4.6f), 55f);
        Expect(_night.House.GetComponentsInChildren<AudioSource>().Any(a => a.isPlaying), "still playing");
        _night.CompleteHome(); yield return Wait(.3f);
        _night.StartNextNight(); yield return Wait(1.5f);
        o = _night.Offers;
        Expect(o.A.Twist != Twist.None && o.A.Twist != o.B.Twist && o.B.Twist != o.C.Twist && o.A.Twist != o.C.Twist || _night.Night.Number == 1, $"night {_night.Night.Number}: {o.A.Twist}, {o.B.Twist}, {o.C.Twist}");
    }

    IEnumerator Whistle()
    {
        // Somebody after me, me on the sidewalk, and a street between us.
        var L = Crowd.Layout;
        Hold(Loot.Whistle);
        var b = Somebody(3.5f, x => WildCab.Plan(L, x.transform.position, out var d) && Mathf.Abs(d.Side) < L.roadWidth * .5f + 1.4f);
        Expect(b != null, "somebody by the road");
        if (b == null) yield break;
        Room(b, 3.5f, out var at);
        Stand(at, b.transform.position);
        yield return Wait(.3f);
        Chase(b);
        yield return Wait(.2f);
        int bowled = WildCab.Bowled;
        // The aim is what the cab goes for: the person.
        var cam = Camera.main.transform;
        Vector3 to = Quaternion.LookRotation(b.transform.position + Vector3.up * .2f - cam.position).eulerAngles;
        _in.LookDegreesOverride = new Vector2(Mathf.DeltaAngle(cam.eulerAngles.y, to.y), -Mathf.DeltaAngle(cam.eulerAngles.x, to.x));
        yield return null; _in.LookDegreesOverride = Vector2.zero; yield return Wait(.1f);
        yield return Use();
        Expect(_me.FindWait > 30f && WildCab.Count == 1, $"a cab is on its way, next one in {_me.FindWait:0} s");
        Vector3 side = Flat(at - b.transform.position).normalized;
        yield return Until(() => { var c = FindFirstObjectByType<WildCab>(); return c && (c.transform.position - b.transform.position).magnitude < 9f && c.transform.position != Vector3.zero; }, 6f);
        var cab = FindFirstObjectByType<WildCab>();
        if (cab) View("city_cab", b.transform.position + side * 6f + Vector3.up * 2.4f, Vector3.Lerp(cab.transform.position, b.transform.position, .5f) + Vector3.up * .8f, 70f);
        yield return Until(() => WildCab.Bowled > bowled, 3f);
        yield return Wait(.25f);
        View("city_cab_hit", b.transform.position + side * 6f + Vector3.up * 2.4f, b.transform.position + Vector3.up * .6f, 60f);
        Expect(WildCab.Bowled > bowled && b.Hurt, $"{WildCab.Bowled - bowled} bowled over");
        yield return Until(() => WildCab.Count == 0, 8f);
        Expect(WildCab.Count == 0, "and gone");
        // And me, standing where I shouldn't.
        WildCab.Plan(L, _me.transform.position, out var drive);
        Vector3 road = L.World(drive.AlongZ ? new Vector3(drive.Line, 0f, drive.Target) : new Vector3(drive.Target, 0f, drive.Line));
        Stand(road, at);
        yield return Wait(.3f);
        WildCab.Plan(L, road, out drive);
        drive.Start = NetworkManager.Singleton.ServerTime.Time;
        float health = _me.Health;
        WildCab.Send(drive, _me.OwnerClientId);
        yield return Until(() => _pc.IsFallen, 5f);
        Expect(_pc.IsFallen && _me.Health >= health - .01f, $"it doesn't brake for me either, health {health:0} and {_me.Health:0} after, down {_pc.IsFallen}");
        yield return Until(() => !_pc.IsFallen && !_pc.IsGettingUp, 9f);
    }

    IEnumerator Finger()
    {
        Hold(Loot.Finger);
        var b = Somebody(1.6f);
        Room(b, 1.6f, out var at);
        Stand(at, b.transform.position);
        yield return Wait(.3f);
        yield return Outside("city_finger_carried", at + _me.transform.right * 1.9f + _me.transform.forward * .6f + Vector3.up * 1.5f, at + Vector3.up * .9f, 60f);
        _pc.CameraRig.FirstPerson = false;
        yield return Wait(.3f);
        Vector3 from = b.transform.position;
        yield return Use();
        yield return Wait(.02f);
        Vector3 side = Vector3.Cross(Vector3.up, _me.transform.forward);
        View("city_finger", at + side * 3f + Vector3.up * 1.6f, Vector3.Lerp(at, from, .5f) + Vector3.up, 55f);
        yield return Wait(1.2f);
        Expect(b.Hurt && _me.FindWait > 0f, $"slapped, landed {Flat(b.transform.position - from).magnitude:0.0} m away, state {b.Current}");
        _pc.CameraRig.FirstPerson = true;
        yield return Until(() => _me.FindWait <= 0f, 6f);
        yield return Use();
        Shot("city_finger_eyes"); yield return null;
        yield return Wait(.5f);
    }

    IEnumerator Jukebox()
    {
        _me.ServerLoseKit();
        var box = Trophy(PropKind.Jukebox);
        Expect(box != null && _night.TrophyBar >= 0 && box.Hung && !box.Taken, $"a jukebox in {_night.Concept(Mathf.Max(0, _night.TrophyBar)).Name}; next: {_night.NextGoal}");
        if (box == null) yield break;
        var life = box.GetComponent<JukeboxLife>();
        Expect(!life.Playing, "quiet so far");
        Vector3 stand = box.transform.position + box.transform.forward * 1.5f;
        View("city_jukebox", stand + box.transform.forward * .8f + Vector3.up * 1.6f, box.transform.position + Vector3.up * .4f, 62f);
        PedestrianNet.Calm = false;
        yield return Grab(box, stand);
        Expect(_me.GetComponent<PlayerGrab>().Held == box && box.Taken && life.Playing, $"picked up and playing, held {(_me.GetComponent<PlayerGrab>().Held != null)}, taken {box.Taken}");
        yield return Wait(.4f);
        Shot("city_jukebox_held"); yield return null;
        int inside = After;
        // Out in the street: the ones who hear it. The regulars may have knocked it out of my hands by now.
        PedestrianNet.Calm = true;
        foreach (var b in Crowd.Bodies) if (b && b.Combat != null && b.Combat.Engaged) { b.Combat.Disengage(); PedestrianNet.Instance.SendCombatAction(b, PedReaction.Disengage, _me.OwnerClientId, b.transform.position, 1f); }
        var near = Somebody(6f);
        Room(near, 6f, out var at);
        Stand(at, near.transform.position);
        box.Body.position = box.transform.position = at + _me.transform.forward * 1.3f + Vector3.up;
        yield return Wait(.3f);
        for (int i = 0; i < 3 && _me.GetComponent<PlayerGrab>().Held != box; i++) { _in.GrabOverride = null; yield return Wait(1f); yield return Grab(box, box.transform.position + (_me.transform.position - box.transform.position).normalized * 1.5f + Vector3.up * .5f); }
        Expect(_me.GetComponent<PlayerGrab>().Held == box, "still in my arms, out in the street");
        PedestrianNet.Calm = false;
        yield return Until(() => After > 0, 18f);
        Expect(After > 0 && inside > 0, $"{inside} in the bar want it back, {After} heard it in the street");
        PedestrianNet.Calm = true;
        yield return Bring(PropKind.Jukebox, global::Trophy.Jukebox);
        Expect(_night.TrophyBar < 0, "no second jukebox");
    }
}

/// <summary>
/// Solo host, about 70 s: Brooklyn's goose, horn, extinguisher and dog head, every new hat on a head, and the other three twists.
/// Logs/brooklyn_review.txt ("Finished: passed"), Logs/city_*.png.
/// </summary>
public sealed class BrooklynReview : CityReviewBase
{
    protected override string LogName => "brooklyn_review";
    [MenuItem("BarCrawl/Test/City Review Brooklyn")]
    static void Run() => Begin<BrooklynReview>();

    protected override IEnumerator Body()
    {
        int brooklyn = ThemeOf(t => t.displayName == "Brooklyn");
        yield return Go(brooklyn, 4711 + 7919);
        int plainSpots = _night.LootSpotsNow.Count;
        float sober = Crowd.Bodies.Where(b => b && b.Id < 20000).Average(b => b.Drunk);

        // Hats, while it's quiet.
        Vector3 h = _night.House.transform.position;
        _pc.Teleport(h + new Vector3(0f, Up, -2f), Quaternion.identity);
        yield return Wait(.6f);
        foreach (var hat in new[] { Loot.Crown, Loot.Hotdog, Loot.TaxiSign, Loot.Pot, Loot.Cone, Loot.DogHead })
        {
            _me.ServerWear(hat);
            _pc.CameraRig.FirstPerson = false;
            yield return Wait(.35f);
            var head = _me.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head).position + Vector3.up * .12f;
            View("city_hat_" + hat, head + _me.transform.forward * 1.05f + _me.transform.right * .45f + Vector3.up * .1f, head, 45f);
        }
        _pc.CameraRig.FirstPerson = true;
        _me.ServerWear(Loot.None);

        _night.StartRun();
        yield return Until(() => _night.CurrentPhase == NightPhase.Run, 3f);
        yield return Wait(.5f);
        yield return Rivals();
        yield return Horn();
        yield return Foam();
        yield return Goose();
        Vector3 at = _night.House.transform.position;
        yield return Wait(2f);
        var goose = _night.House.GetComponentInChildren<HouseGoose>().transform;
        View("city_home_goose", goose.position + new Vector3(1.4f, 1.2f, 1.6f), goose.position + Vector3.up * .35f, 50f);
        Vector3 was = goose.position;
        yield return Until(() => (goose.position - was).magnitude > .4f, 6f);
        Expect((goose.position - was).magnitude > .4f, "it walks about at home");

        // The other twists. Night over, so back to a briefing.
        _night.CompleteHome(); yield return Wait(.3f);
        _night.StartNextNight(); yield return Wait(1.5f);
        yield return Go(brooklyn, 4711 + 7919, Twist.BinDay);
        yield return Go(brooklyn, 4711 + 4 * 7919, Twist.BinDay);
        Expect(_night.LootSpotsNow.Count >= plainSpots + 4, $"bin day: {_night.LootSpotsNow.Count} places to search instead of {plainSpots}");
        const int paying = 0;
        yield return Go(brooklyn, 4711 + 7919);
        DrinkType strong = _night.Concept(paying).Special;
        int plainPrice = _night.Price(strong, paying, _me.OwnerClientId);
        yield return Go(brooklyn, 4711 + 7919, Twist.DrunkTown);
        float drunk = Crowd.Bodies.Where(b => b && b.Id < 20000).Average(b => b.Drunk);
        int price = _night.Price(strong, paying, _me.OwnerClientId);
        Expect(drunk > sober + .2f && price < plainPrice, $"everyone's drunk: {drunk:0.00} instead of {sober:0.00}, the special ${price} instead of ${plainPrice}");
        yield return Go(brooklyn, 4711 + 4 * 7919, Twist.Storm);
        float dry = 0f, wet = 0f;
        _night.StartRun();
        yield return Until(() => _night.CurrentPhase == NightPhase.Run, 3f);
        yield return Wait(1f);
        Expect(WeatherSystem.Now == WeatherSystem.Sky.Storm, "a storm, and it stays");
        Shot("city_storm"); yield return null;
        yield return Skid(d => wet = d);
        yield return Go(brooklyn, 4711 + 4 * 7919);
        yield return Wait(.5f);
        yield return Skid(d => dry = d);
        Expect(dry > .1f && wet > dry * 1.25f, $"stopping from a sprint: {wet:0.0} m in the storm, {dry:0.0} m without");
    }

    // On a flat floor far above town, so only the ground's grip differs.
    IEnumerator Skid(System.Action<float> done)
    {
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, 299.5f, 0f); floor.transform.localScale = new Vector3(20f, 1f, 80f);
        _me.SetSobrietyRpc(1f);
        yield return null;
        _pc.Teleport(new Vector3(0f, 300f + Up, -30f), Quaternion.identity);
        yield return Wait(.6f);
        _in.MoveOverride = Vector2.up; _in.SprintOverride = true;
        yield return Wait(2.2f);
        _in.MoveOverride = Vector2.zero; _in.SprintOverride = null;
        Vector3 from = _me.transform.position;
        Note($"let go at {Flat(_pc.GetComponent<Rigidbody>().linearVelocity).magnitude:0.0} m/s");
        yield return Wait(1.6f);
        done(Flat(_me.transform.position - from).magnitude);
        Destroy(floor);
    }

    IEnumerator Rivals()
    {
        int index = -1;
        for (int i = 0; i < _night.ReviewStops.Count; i++) if (_night.ReviewStops[i].Kind == NightManager.StreetKind.Rivals && !_night.ReviewStops[i].Used) index = i;
        if (index < 0) { Note("no rivals tonight"); yield break; }
        var s = _night.ReviewStops[index];
        // Just inside where they'd start on you, with a dog's head on.
        Vector3 at = default;
        for (int k = 0; k < 24 && at == default; k++)
            if (CityNavMesh.Sample(s.Position + Quaternion.Euler(0f, k * 15f, 0f) * Vector3.forward * (s.AggroRange - 1.6f), .4f, out var p) && NetworkPlayer.Clear(p + Vector3.up, s.Position + Vector3.up)) at = p;
        if (at == default) { Note("no clear way to the rivals"); yield break; }
        _me.ServerWear(Loot.DogHead);
        yield return Wait(.2f);
        Stand(at, s.Position);
        yield return Wait(2.2f);
        Expect(!_night.ReviewStops[index].Used, "rivals leave a dog alone");
        _me.ServerWear(Loot.None);
        yield return Until(() => _night.ReviewStops[index].Used, 2f);
        Expect(_night.ReviewStops[index].Used, "and start on whoever was under it");
        foreach (var b in Crowd.Bodies) if (b && b.Combat != null && b.Combat.Engaged) { b.Combat.Disengage(); PedestrianNet.Instance.SendCombatAction(b, PedReaction.Disengage, _me.OwnerClientId, b.transform.position, 1f); }
    }

    IEnumerator Horn()
    {
        Hold(Loot.Horn);
        var b = Somebody(4f);
        Room(b, 4f, out var at);
        Stand(at, b.transform.position);
        yield return Wait(.3f);
        yield return Use();
        yield return Wait(.15f);
        Shot("city_horn"); yield return null;
        Expect(b.Hurt && _me.FindWait > 8f, $"horn: {Crowd.Bodies.Count(x => x && x.Current == PedestrianBody.State.Stagger)} people jumped");
        yield return Wait(1.5f);
    }

    IEnumerator Foam()
    {
        Hold(Loot.Extinguisher);
        var b = Somebody(3.2f);
        Room(b, 3.2f, out var at);
        Stand(at, b.transform.position);
        yield return Wait(.2f);
        Chase(b);
        yield return Wait(.3f);
        bool engaged = b.Combat.Engaged;
        Vector3 from = _me.transform.position, fwd = _me.transform.forward, side = Vector3.Cross(Vector3.up, fwd);
        yield return Until(() => _me.FindWait <= 0f, 14f);
        Stand(at, b.transform.position); yield return Wait(.2f); from = _me.transform.position;
        if (!b.Combat.Engaged) { Chase(b); yield return Wait(.2f); }
        yield return Use();
        yield return Wait(1f);
        View("city_foam", from - fwd * 5.5f + side * 1.5f + Vector3.up * 2.6f, from + fwd * 2f, 65f);
        Shot("city_foam_eyes"); yield return null;
        yield return Wait(.5f);
        Expect(engaged && !b.Combat.Engaged, "lost in the cloud: nobody after me any more");
        Expect(Flat(_me.transform.position - from).magnitude > 1f, $"pushed back {Flat(_me.transform.position - from).magnitude:0.0} m");
    }

    IEnumerator Goose()
    {
        _me.ServerLoseKit();
        var goose = Trophy(PropKind.Goose);
        Expect(goose != null && _night.GooseHome != null, $"a goose; next: {_night.NextGoal}");
        if (goose == null) yield break;
        Expect(CityNavMesh.Sample(goose.transform.position, 2f, out _), "somewhere you can walk to");
        var life = goose.GetComponent<GooseLife>();
        Vector3 at = goose.transform.position;
        for (int i = 0; i < 12; i++) if (CityNavMesh.Sample(goose.transform.position + Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * 3f, .5f, out at)) break;
        Stand(at, goose.transform.position);
        yield return Wait(.25f);
        View("city_goose", goose.transform.position + new Vector3(1.6f, 1f, 1.6f), goose.transform.position + Vector3.up * .4f, 50f);
        // Chase it until it's out of breath.
        float t0 = Time.time;
        int was = -1;
        while (Time.time < t0 + 9f && life.Hops < 5)
        {
            if (life.Hops != was) { was = life.Hops; yield return Wait(.45f); if (CityNavMesh.Sample(goose.transform.position + Flat(_me.transform.position - goose.transform.position).normalized * 2.4f, 1f, out var next)) Stand(next, goose.transform.position); }
            yield return null;
        }
        Expect(life.Hops >= 4, $"{life.Hops} hops away from me in {Time.time - t0:0.0} s, upright {goose.transform.up.y:0.00}");
        Shot("city_goose_run"); yield return null;
        yield return Until(() => goose.Body.linearVelocity.magnitude < .5f, 2f);
        PedestrianNet.Calm = false;
        CityNavMesh.Sample(goose.transform.position + Flat(_me.transform.position - goose.transform.position).normalized * 1.3f, 1f, out at);
        yield return Grab(goose, at);
        Expect(_me.GetComponent<PlayerGrab>().Held == goose && goose.Taken, "got it");
        yield return Wait(.5f);
        Shot("city_goose_held"); yield return null;
        yield return Outside("city_goose_held3", _me.transform.position + _me.transform.forward * 2.4f + _me.transform.right * 1.2f + Vector3.up * .6f, _me.transform.position + Vector3.up * .3f, 55f);
        PedestrianNet.Calm = true;
        yield return Bring(PropKind.Goose, global::Trophy.Goose);
        _night.ServerSetPhase(NightPhase.Home);
        yield return Wait(.3f);
    }
}
#endif
