#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Solo host, about 90 s, Core Mode: wakes up in the crew's house, uses every spot, steals the moose, runs it home, repairs
/// the garage, builds the plunger gun, fires it at a prop, a person and a wall, then loses the crawl and checks what is left.
/// Never touches the saved house. Logs/house_review.txt ("Finished: passed"), Logs/house_*.png.
/// </summary>
[InitializeOnLoad]
public sealed class HouseReview : MonoBehaviour
{
    const string Key = "BarCrawl.HouseReview";
    readonly StringBuilder _log = new();
    int _errors;

    static HouseReview() => EditorApplication.playModeStateChanged += s =>
    {
        if (s != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
        SessionState.SetBool(Key, false);
        new GameObject("HouseReview").AddComponent<HouseReview>();
    };

    [MenuItem("BarCrawl/Test/House Review")]
    static void Run()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.isDirty || scene.path != "Assets/Scenes/Night_Greybox.unity") return;
        SessionState.SetBool(Key, true);
        PlayTest.Enter();
    }

    void OnEnable() => Application.logMessageReceived += OnLog;
    void OnDisable() => Application.logMessageReceived -= OnLog;
    void OnLog(string m, string s, LogType t) { if (t is LogType.Error or LogType.Exception) Bad(m + " " + s.Split('\n')[0]); }
    void Bad(string what) { if (++_errors < 40) _log.AppendLine("PROBLEM " + what); }
    void Note(string what) => _log.AppendLine($"{Time.realtimeSinceStartup:0.0} {what}");
    void Expect(bool good, string what) { if (good) Note("ok  " + what); else Bad(what); }

    IEnumerator Start()
    {
        Application.runInBackground = true;
        var run = Body();
        // Nested steps run here too, so an exception in one still ends the test properly.
        var stack = new System.Collections.Generic.Stack<IEnumerator>();
        stack.Push(run);
        while (stack.Count > 0)
        {
            object now;
            try { if (!stack.Peek().MoveNext()) { stack.Pop(); continue; } now = stack.Peek().Current; }
            catch (System.Exception e) { Bad(e.ToString()); break; }
            if (now is IEnumerator inner) { stack.Push(inner); continue; }
            yield return now;
        }
        _log.AppendLine($"Finished: {(_errors == 0 ? "passed" : _errors + " problems")}");
        File.WriteAllText("Logs/house_review.txt", _log.ToString());
        EditorApplication.ExitPlaymode();
    }

    // The player's view with the HUD, drawn by hand: ScreenCapture writes nothing in a batch-mode editor.
    void Shot(string name)
    {
        var cam = Camera.main;
        var over = FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToList();
        var rt = new RenderTexture(1600, 900, 24);
        cam.targetTexture = rt;
        foreach (var c in over) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + .05f; }
        Canvas.ForceUpdateCanvases();
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
        RenderTexture.active = null; cam.targetTexture = null;
        foreach (var c in over) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
        File.WriteAllBytes($"Logs/{name}.png", tex.EncodeToPNG());
        Destroy(tex); Destroy(rt);
    }

    // The room from a corner, without the HUD.
    void View(string name, Vector3 from, Vector3 at, float fov = 70f)
    {
        var cam = new GameObject("ReviewCam").AddComponent<Camera>();
        cam.CopyFrom(Camera.main);
        cam.transform.position = from; cam.transform.LookAt(at); cam.fieldOfView = fov; cam.nearClipPlane = .05f;
        var rt = new RenderTexture(1600, 900, 24);
        cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
        RenderTexture.active = null; cam.targetTexture = null;
        File.WriteAllBytes($"Logs/{name}.png", tex.EncodeToPNG());
        Destroy(tex); Destroy(rt); Destroy(cam.gameObject);
    }

    IEnumerator City(int not)
    {
        float limit = Time.realtimeSinceStartup + 20f;
        while ((_night.Night.Seed == not || _night.City.Seed != _night.Night.Seed) && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(1.2f);
    }

    static WaitForSeconds Wait(float s) => new(s);

    NightManager _night; NetworkPlayer _me; PlayerController _pc; PlayerInputReader _in;

    IEnumerator Go(HouseSpot spot, Vector3 look)
    {
        var at = _night.House.At(spot);
        _pc.Teleport(at + Vector3.up * 1.05f, Quaternion.LookRotation(look));
        yield return Wait(.5f);
    }

    IEnumerator Use()
    {
        foreach (var album in FindObjectsByType<PhotoView>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (album.Open) { album.Close(); yield return null; yield return null; }   // last night's photos come up first
        _in.InteractOverride = true; yield return null; _in.InteractOverride = false;
        yield return Wait(.3f);
    }

    IEnumerator Body()
    {
        yield return new WaitForSecondsRealtime(1.5f);
        var nm = NetworkManager.Singleton;
        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
        NightManager.ThrowawayHouse = true;
        nm.StartHost();
        float limit = Time.realtimeSinceStartup + 40f;
        while (!(NightManager.Instance && NightManager.Instance.City && NightManager.Instance.City.HasCity && NetworkPlayer.Local) && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(2f);
        _night = NightManager.Instance; _me = NetworkPlayer.Local; _pc = _me.Controller; _in = _me.GetComponent<PlayerInputReader>();
        _me.SkipProfileSave = true;
        _in.LookDegreesOverride = Vector2.zero; _in.MoveOverride = Vector2.zero;
        string news = "";
        _night.HouseNews += t => news += t + "; ";
        if (_pc.CameraRig) _pc.CameraRig.FirstPerson = true;
        Expect(_night.House == null && _night.TrophyBar < 0, "no house in the full game");

        int seed = _night.Night.Seed;
        _night.SetCoreMode(true);
        yield return City(seed);
        for (int i = 0; i < 3 && !LootTable.IsVillage(_night.Theme); i++) { seed = _night.Night.Seed; _night.ServerNextCity(); yield return City(seed); }   // the moose lives there
        var house = _night.House;
        Expect(house != null && house.Contains(_me.transform.position) && !_pc.IsFallen, $"woke up at home, at {house.transform.InverseTransformPoint(_me.transform.position)}");
        Expect(_night.TrophyBar >= 0, $"a pub with a moose tonight: bar {_night.TrophyBar}; next: {_night.NextGoal}");
        Cursor.lockState = CursorLockMode.Locked;
        Shot("house_wake");
        yield return null;
        Vector3 o = house.transform.position;
        View("house_living", o + new Vector3(6.3f, 2.5f, -4.4f), o + new Vector3(-2.5f, .9f, 2.5f));
        View("house_living2", o + new Vector3(-6.3f, 2.5f, 4.4f), o + new Vector3(3f, .9f, -3f));
        View("house_garage_wreck", o + new Vector3(8f, 2.2f, -3.4f), o + new Vector3(11.3f, 1f, 3.5f));
        View("house_map", o + new Vector3(-4.6f, 1.95f, -.9f), o + new Vector3(-7f, 1.95f, -.9f), 62f);
        View("house_front", o + new Vector3(.6f, 1.7f, 1.6f), o + new Vector3(0f, 1.3f, -5f));

        // The map, the keg, the locked-up garage.
        yield return Go(HouseSpot.Map, Vector3.left);
        Shot("house_at_map");
        yield return null;
        seed = _night.Night.Seed;
        int theme = _night.Night.Theme;
        yield return Use();
        yield return City(seed);
        Expect(_night.Night.Seed != seed && _night.Night.Theme != theme && _night.House == house && _night.SpotFor(_me) == HouseSpot.Map, "another city, still standing at the map");
        View("house_map2", o + new Vector3(-4.6f, 1.95f, -.9f), o + new Vector3(-7f, 1.95f, -.9f), 62f);
        int home = seed;
        for (int i = 0; i < 2; i++) { seed = _night.Night.Seed; yield return Go(HouseSpot.Map, Vector3.left); yield return Use(); yield return City(seed); }
        Expect(_night.Night.Seed == home && _night.Night.Theme == theme, "once round the three cards: the same city as before");
        yield return Go(HouseSpot.Bench, Vector3.forward);
        yield return Use();
        Expect(!_night.HouseNow.Garage, "no moose, no garage: " + _night.HouseOffer(HouseSpot.Bench, _me, out _));
        yield return Go(HouseSpot.Keg, new Vector3(-1f, 0f, .6f));
        Shot("house_at_keg");
        yield return null;
        float before = _pc.Drunkness.Drunk;
        yield return Use();
        yield return Wait(1f);
        float one = _pc.Drunkness.Drunk;
        yield return Use();
        yield return Wait(1f);
        Expect(_me.Pregamed && one > before && _pc.Drunkness.Drunk <= one + .001f, $"one pregame drink only: {before:0.00} to {one:0.00} to {_pc.Drunkness.Drunk:0.00}");

        // Out of the front door.
        yield return Go(HouseSpot.Door, Vector3.back);
        Shot("house_at_door");
        yield return null;
        yield return Use();
        yield return Wait(.6f);
        Expect(_night.CurrentPhase == NightPhase.FirstBar && !house.Contains(_me.transform.position) && !_night.OutsideFirstBar(_me.transform.position), "through the door into the first bar");
        Expect(_night.WhyNot(DrinkType.Lager, NightManager.MeetingVenue, _me) != null, "had one from the keg, none on the house here");
        yield return StepOut();
        Expect(_night.CurrentPhase == NightPhase.Run, "stepping out starts the night");
        limit = Time.realtimeSinceStartup + 15f;
        while (!_night.Planned && Time.realtimeSinceStartup < limit) yield return null;

        yield return Moose(house);

        // Repair, build, take it along.
        Expect(news.Contains("THE MOOSE HEAD IS HOME"), "news: " + news);
        int fund = _night.HouseNow.Fund;
        Expect(fund == _me.Bank && fund > 0, $"crew money ${fund}, my bank ${_me.Bank}");
        _night.CompleteHome();
        yield return Wait(.6f);
        Shot("house_results");
        yield return null;
        seed = _night.Night.Seed;
        _night.StartNextNight();
        yield return City(seed);
        Expect(_night.CurrentPhase == NightPhase.Briefing && _night.Night.Number == 2 && house.Contains(_me.transform.position) && !_me.Pregamed, $"night {_night.Night.Number} starts at home; next: {_night.NextGoal}");
        Expect(!GrabbableProp.All.Any(p => p.Kind == PropKind.MooseHead), "no second moose");
        Cursor.lockState = CursorLockMode.Locked;
        yield return Go(HouseSpot.Bench, Vector3.forward);
        Shot("house_at_wreck");
        yield return null;
        yield return Use();
        Expect(_night.HouseNow.Garage && _night.HouseNow.Fund == fund - _night.GarageCost, $"garage repaired for ${_night.GarageCost}, ${_night.HouseNow.Fund} left");
        yield return Wait(.4f);
        Shot("house_at_bench");
        yield return null;
        int cost = _night.PlungerCost;
        fund = _night.HouseNow.Fund;
        yield return Use();
        Expect(_me.CarriesPlunger && _night.HouseNow.Plunger && _night.HouseNow.Fund == fund - cost, $"plunger gun for ${cost}, ${_night.HouseNow.Fund} left");
        yield return Use();
        yield return Wait(.4f);
        Expect(_me.PlungerAtHome, "left on the rack");
        View("house_garage_done", o + new Vector3(8f, 2.2f, -3.4f), o + new Vector3(11.3f, 1f, 3.5f));
        yield return Use();
        Expect(_me.CarriesPlunger, "taken again");
        View("house_trophy", o + new Vector3(0f, 1.8f, 1.2f), o + new Vector3(0f, 1.9f, 5f));
        Expect(house.TrophyWall.gameObject.activeSelf, "the moose is on the wall");

        // Night two, with it.
        yield return Go(HouseSpot.Door, Vector3.back);
        yield return Use();
        yield return Wait(.6f);
        yield return StepOut();
        Expect(_night.CurrentPhase == NightPhase.Run && _me.CarriesPlunger, "out with the gun");
        Shot("house_street_gun");
        yield return null;
        yield return Plunge();

        // Home with nothing earned: nothing is lost for it.
        fund = _night.HouseNow.Fund;
        _night.ServerPlayerReachedHome(_me.OwnerClientId);
        yield return Wait(.5f);
        Expect(_night.CurrentPhase == NightPhase.Home && house.Contains(_me.transform.position), "home with nothing");
        _night.CompleteHome();
        yield return Wait(.6f);
        Shot("house_empty_handed");
        yield return null;
        seed = _night.Night.Seed;
        _night.StartNextNight();
        yield return City(seed);
        var h = _night.HouseNow;
        Expect(_night.Night.Number == 3 && h.Fund == fund && _me.OwnsPlunger && h.Garage && h.Plunger && h.Has(Trophy.Moose) && _night.PlungerCost < cost, $"kept: ${h.Fund}, the gun, moose, garage, recipe (next one ${_night.PlungerCost})");

        // Sunrise finds you in the street, blackout on the floor: you come round at home.
        _night.StartRun();
        yield return Wait(1f);
        if (!_me.CarriesPlunger) _me.ServerGivePlunger();
        _pc.Drunkness.ForceFall(Vector3.forward, true);
        yield return Wait(1.2f);
        bool down = _pc.IsFallen;
        _night.ServerSetPhase(NightPhase.Home);
        yield return Wait(.6f);
        var hips = _me.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips).position;
        Expect(down && !_pc.IsFallen && house.Contains(_me.transform.position) && (hips - _me.transform.position).magnitude < 1f && !_me.OwnsPlunger, $"sunrise: up at home, hips {(hips - _me.transform.position).magnitude:0.00} m from the root, gun lost {!_me.OwnsPlunger}");
        View("house_sunrise", _me.transform.position + new Vector3(1.5f, 1f, 2.6f), _me.transform.position);

        // And back to the full game.
        _night.CompleteHome();
        yield return Wait(.3f);
        seed = _night.Night.Seed;
        _night.StartNextNight();
        yield return City(seed);
        seed = _night.Night.Seed;
        _night.SetCoreMode(false);
        yield return City(seed);
        yield return Wait(.5f);
        Expect(!CoreMode.On && _night.House == null && (_me.transform.position - _night.City.SpawnPoints[0].position).magnitude < 8f, "switched off: no house, back at the taxi");
    }

    IEnumerator StepOut()
    {
        var door = _night.City.MeetingDoor;
        _me.Controller.Teleport(door.position + door.forward * .6f + Vector3.up * .05f, door.rotation);
        yield return Wait(.6f);
    }

    IEnumerator Moose(CrewHouse house)
    {
        int index = _night.TrophyBar;
        var bar = _night.City.Bars[index];
        var moose = GrabbableProp.All.FirstOrDefault(p => p.Kind == PropKind.MooseHead);
        Expect(moose != null && (moose.transform.position - bar.TrophyWall.position).magnitude < .3f, $"moose on the wall of {_night.Concept(index).Name}");
        if (moose == null) yield break;
        Vector3 front = bar.TrophyWall.forward, stand = bar.TrophyWall.position + front * 1.75f;
        stand.y = bar.transform.position.y;
        if (Physics.Raycast(stand + Vector3.up * 1.5f, Vector3.down, out var floor, 4f, ~0, QueryTriggerInteraction.Ignore)) stand = floor.point;
        View("house_moose_wall", stand + front * 1.4f + Vector3.up * 1.6f, bar.TrophyWall.position + Vector3.down * .5f);
        _pc.Teleport(stand + Vector3.up * 1.05f, Quaternion.LookRotation(-front));
        yield return Wait(.6f);
        Expect(moose.Body.isKinematic, "still hanging there");
        // Look up at it and take it.
        yield return Aim(moose.transform.position + Vector3.up * .15f);
        Shot("house_moose_aim");
        yield return null;
        Cursor.lockState = CursorLockMode.Locked;
        yield return null;
        var grab = _me.GetComponent<PlayerGrab>();
        Note($"cursor {Cursor.lockState}, target {(grab.Target ? grab.Target.Kind.ToString() : "none")}");
        _in.GrabOverride = true; _in.GrabPressOverride = true; yield return null; yield return null; _in.GrabPressOverride = false;
        yield return Wait(.6f);
        Expect(grab.Held == moose && !moose.Body.isKinematic, "in both hands");
        int after = PedestrianSystem.Instance.Bodies.Count(b => b && b.Combat != null && b.Combat.Engaged && b.Combat.Target == _me.OwnerClientId);
        Expect(after > 0, $"{after} people want it back");
        yield return Wait(.6f);
        Shot("house_moose_held");
        yield return null;
        PedestrianNet.Calm = true;

        // Earn on the way: enough for the garage, and the gun.
        int need = 125 + _night.GarageCost + _night.PlungerCost;
        var drinks = (NetworkList<NightManager.DrinkRecord>)typeof(NightManager).GetField("_drinks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(_night);
        drinks.Add(new NightManager.DrinkRecord { Client = _me.OwnerClientId, Bar = 900, Reward = need });

        // Out into the street with it, then up to the front door on foot.
        var homeAt = FindFirstObjectByType<RunFinishTrigger>().transform;
        foreach (var t in FindObjectsByType<RunFinishTrigger>(FindObjectsSortMode.None)) if (t.gameObject.activeInHierarchy) homeAt = t.transform;
        var trigger = homeAt.GetComponent<Collider>().bounds;
        Vector3 outside = _night.City.Home.forward;
        Vector3 from = trigger.center + outside * (Mathf.Max(trigger.extents.x, trigger.extents.z) + 2.5f);
        from.y = _night.City.Home.position.y;
        Expect(grab.Held == moose, "still holding it");
        // The jump to the front door breaks the grip, so pick it up again there.
        _in.GrabOverride = false;
        yield return Wait(.2f);
        _pc.Teleport(from + Vector3.up * 1.1f, Quaternion.LookRotation(-outside));
        moose.Body.position = moose.transform.position = from - outside * 1.3f + Vector3.up * .3f;
        moose.Body.linearVelocity = moose.Body.angularVelocity = Vector3.zero;
        yield return Wait(.6f);
        yield return Aim(moose.GetComponentInChildren<Collider>().bounds.center);
        Cursor.lockState = CursorLockMode.Locked;
        _in.GrabOverride = true; _in.GrabPressOverride = true; yield return null; yield return null; _in.GrabPressOverride = false;
        yield return Wait(.5f);
        yield return Aim(from - outside * 6f + Vector3.up * 1.6f);
        Expect(grab.Held == moose, "carried to the front door");
        Shot("house_moose_home");
        yield return null;
        _in.MoveOverride = new Vector2(0f, 1f);
        float limit = Time.time + 6f;
        while (!_night.IsHome(_me.OwnerClientId) && Time.time < limit) yield return null;
        _in.MoveOverride = Vector2.zero; _in.GrabOverride = false;
        yield return Wait(.6f);
        PedestrianNet.Calm = false;
        Expect(_night.IsHome(_me.OwnerClientId) && house.Contains(_me.transform.position) && !_pc.IsFallen, "walked in: in the living room");
        Expect(_night.HouseNow.Has(Trophy.Moose) && (moose == null || !moose.IsSpawned), "the moose came along");
        _in.GrabOverride = null;
        Shot("house_moose_hung");
        yield return null;
    }

    IEnumerator Fire()
    {
        float limit = Time.time + 4f;
        while (_me.PlungeWait > 0f && Time.time < limit) yield return null;
        _in.CoverOverride = true; yield return null; yield return null; _in.CoverOverride = false;
    }

    IEnumerator Plunge()
    {
        PedestrianNet.Calm = true;
        _pc.Drunkness.SetSobriety(1f);
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.transform.position = new Vector3(0f, 299.5f, 0f); pad.transform.localScale = new Vector3(60f, 1f, 60f);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position = new Vector3(0f, 302f, 11f); wall.transform.localScale = new Vector3(20f, 4f, 1f);
        Vector3 stand = new(0f, 301.05f, 0f);
        var what = NetworkPlayer.Stuck.Nothing; int shots = 0;
        _me.Plunged += s => { what = s; shots++; };
        void Stand() { _pc.Teleport(stand, Quaternion.identity); }

        // A crate, 9 m away.
        var prop = GrabbableProp.All.First(p => p.Kind == PropKind.Crate || p.Kind == PropKind.TrafficCone);
        Stand();
        prop.Body.position = prop.transform.position = new Vector3(0f, 301.3f, 9f); prop.Body.linearVelocity = Vector3.zero;
        yield return Wait(.6f);
        yield return Aim(prop.transform.position + Vector3.up * .1f);
        yield return Fire();
        yield return Wait(.12f);
        Shot("house_plunge_prop");
        float near = 99f;
        for (float end = Time.time + 1.6f; Time.time < end;) { near = Mathf.Min(near, Flat(prop.transform.position - _me.transform.position)); yield return null; }
        Expect(what == NetworkPlayer.Stuck.Prop && near < 2f, $"{prop.Kind} from 9 m to {near:0.0} m ({what})");
        prop.Body.position = prop.transform.position = new Vector3(20f, 301.3f, -20f);

        // A stranger.
        var b = PedestrianSystem.Instance.Bodies.First(x => x && !x.Busy && x.Id < 10000 && x.Combat == null);
        b.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var back = b.HomeWorld;
        Stand();
        b.Play(PedReaction.Watch, Vector3.zero, stand, _me.OwnerClientId, 60f, 60f);
        b.transform.SetPositionAndRotation(new Vector3(0f, 300f, 8f), Quaternion.Euler(0f, 180f, 0f));
        Physics.SyncTransforms();
        yield return Aim(new Vector3(0f, 301.1f, 8f));
        b.transform.SetPositionAndRotation(new Vector3(0f, 300f, 8f), Quaternion.Euler(0f, 180f, 0f));
        Physics.SyncTransforms();
        yield return Fire();
        yield return Wait(.3f);
        Shot("house_plunge_person");
        near = 99f;
        var hips = b.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips);
        for (float end = Time.time + 1.5f; Time.time < end;) { near = Mathf.Min(near, Flat(hips.position - _me.transform.position)); yield return null; }
        Expect(what == NetworkPlayer.Stuck.Person && near < 4f, $"a stranger from 8 m to {near:0.0} m ({what}, {b.Current})");
        b.ResetNow(); b.HomeWorld = back;

        // The wall, the cooldown and drink.
        Stand();
        yield return Wait(.4f);
        yield return Aim(new Vector3(0f, 302f, 10.5f));
        yield return Fire();
        yield return Wait(.15f);
        Shot("house_plunge_wall");
        if (_pc.CameraRig) _pc.CameraRig.FirstPerson = false;
        yield return Wait(.5f);
        Expect(what == NetworkPlayer.Stuck.Wall && _me.PlungeWait > 1f, $"stuck to a wall, {_me.PlungeWait:0.0} s to the next");
        int so = shots;
        _in.CoverOverride = true; yield return null; yield return null; _in.CoverOverride = false;
        yield return Wait(.2f);
        Expect(shots == so, "no shot while it's reeling in");
        yield return Fire();
        yield return Wait(.2f);
        View("house_plunge_body", _me.transform.position + new Vector3(2.4f, .8f, 1.6f), _me.transform.position + new Vector3(0f, .2f, .9f));
        yield return Wait(1.5f);
        View("house_gun_back", _me.transform.position + new Vector3(-1.1f, .7f, -1.9f), _me.transform.position + new Vector3(0f, .2f, 0f));
        if (_pc.CameraRig) _pc.CameraRig.FirstPerson = true;
        Destroy(wall);
        PedestrianNet.Calm = false;
        _me.Controller.Teleport(_night.City.SpawnPoints[0].position, Quaternion.identity);
        Destroy(pad);
        yield return Wait(.4f);
    }

    IEnumerator Aim(Vector3 at)
    {
        for (int i = 0; i < 3; i++)
        {
            var cam = Camera.main.transform;
            Vector3 to = at - cam.position;
            float pitch = Mathf.Asin(to.normalized.y) * Mathf.Rad2Deg, now = -Mathf.DeltaAngle(0f, cam.eulerAngles.x);
            _in.LookDegreesOverride = new Vector2(Mathf.DeltaAngle(cam.eulerAngles.y, Quaternion.LookRotation(to).eulerAngles.y), pitch - now);
            yield return Wait(.25f);
        }
    }

    static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
}
#endif
