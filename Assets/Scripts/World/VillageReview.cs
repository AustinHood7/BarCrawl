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
/// Solo host, about 100 s, Core Mode in The Village: distances, extra rounds, the statue (climbs down, moves only unseen, a
/// flash, catching and dragging), searching, every find, the dark after last call and the shelf at home.
/// Never touches the saved house. Logs/village_review.txt ("Finished: passed"), Logs/village_*.png.
/// </summary>
[InitializeOnLoad]
public sealed class VillageReview : MonoBehaviour
{
    const string Key = "BarCrawl.VillageReview";
    const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
    readonly StringBuilder _log = new();
    int _errors;

    static VillageReview() => EditorApplication.playModeStateChanged += s =>
    {
        if (s != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
        SessionState.SetBool(Key, false);
        new GameObject("VillageReview").AddComponent<VillageReview>();
    };

    [MenuItem("BarCrawl/Test/Village Review")]
    static void Run()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.isDirty || scene.path != "Assets/Scenes/Night_Greybox.unity") return;
        SessionState.SetBool(Key, true);
        PlayTest.Enter();
    }

    [MenuItem("BarCrawl/Test/Core Cities")]
    static void RunCities() { SessionState.SetBool(Key + ".Cities", true); Run(); }

    // Fifteen cities, five of each kind: how far everything is, and whether the statue and the loot found a place.
    IEnumerator Cities()
    {
        for (int i = 0; i < 15; i++)
        {
            var n = _night.Night; n.Kind = NightKind.None; n.Goal = NightGoal.None;
            n.Seed = 4711 + i * 7919; n.Theme = i % _night.City.ThemeCount;
            Var<NightManager.NightInfo>("_night").Value = n;
            yield return Until(() => _night.City.Seed == n.Seed, 10f);
            yield return Until(() => CityNavMesh.Ready && _night.Planned && _night.LootSpotsNow.Count > 0, 10f);
            yield return null; yield return null;
            var city = _night.City;
            float closest = float.MaxValue, next = 0f, home = float.MaxValue;
            foreach (var a in city.Bars)
            {
                float near = float.MaxValue;
                home = Mathf.Min(home, (a.transform.position - city.Home.position).magnitude);
                foreach (var b in city.Bars) if (a != b) near = Mathf.Min(near, (a.transform.position - b.transform.position).magnitude);
                closest = Mathf.Min(closest, near); next = Mathf.Max(next, near);
            }
            string name = city.Theme.displayName;
            bool statue = _night.Hunter.Mode == HunterMode.Plinth;
            int stops = _night.ReviewStops.Count;
            Expect(city.Bars.Count == 5 && statue == LootTable.IsVillage(city.Theme) && _night.LootSpotsNow.Count >= 5, $"{name} {n.Seed}: {city.Bars.Count} bars {closest:0}-{next:0} m apart, home {home:0} m, {_night.LootSpotsNow.Count} to search, {stops} encounters{(statue ? ", statue" : "")}");
            // The thing to steal: there, on its feet or its wall, and not inside anything.
            GrabbableProp trophy = null;
            foreach (var p in GrabbableProp.All) if (p != null && p.IsSpawned && GrabbableProp.IsTrophy(p.Kind)) trophy = p;
            string stuck = "";
            if (trophy != null)
            {
                Physics.SyncTransforms();
                if (trophy.Kind != PropKind.MooseHead)
                    foreach (var c in Physics.OverlapBox(trophy.transform.position + Vector3.up * .5f, new Vector3(.24f, .3f, .16f), trophy.transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        if (!c.transform.IsChildOf(trophy.transform)) stuck += " " + c.name;
                bool floor = trophy.Kind == PropKind.MooseHead || Physics.Raycast(trophy.transform.position + Vector3.up * .3f, Vector3.down, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                float far = trophy.Kind == PropKind.Goose ? _night.GooseHome is { } g ? (Flat(trophy.transform.position) - Flat(PedestrianSystem.Instance.Layout.World(g.spot))).magnitude : 99f
                    : (Flat(trophy.transform.position) - Flat(city.Bars[_night.TrophyBar].transform.position)).magnitude;
                Expect(stuck == "" && floor && far < 14f, $"   {trophy.DisplayName} {far:0.0} m from its door or place{(stuck == "" ? "" : ", inside" + stuck)}{(floor ? "" : ", nothing under it")}");
            }
            else Bad($"nothing to steal in {name} {n.Seed}");
            Expect(home >= 74f && closest >= 38f, $"   distances fine in {name}");
        }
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
        var stack = new System.Collections.Generic.Stack<IEnumerator>();
        stack.Push(Body());
        while (stack.Count > 0)
        {
            object now;
            try { if (!stack.Peek().MoveNext()) { stack.Pop(); continue; } now = stack.Peek().Current; }
            catch (System.Exception e) { Bad(e.ToString()); break; }
            if (now is IEnumerator inner) { stack.Push(inner); continue; }
            yield return now;
        }
        PedestrianNet.Calm = false;
        _log.AppendLine($"Finished: {(_errors == 0 ? "passed" : _errors + " problems")}");
        File.WriteAllText("Logs/village_review.txt", _log.ToString());
        EditorApplication.ExitPlaymode();
    }

    void Save(Camera cam, string name)
    {
        var rt = new RenderTexture(1600, 900, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
        RenderTexture.active = null; cam.targetTexture = null;
        File.WriteAllBytes($"Logs/{name}.png", tex.EncodeToPNG());
        Destroy(tex); Destroy(rt);
    }

    void Shot(string name)
    {
        var cam = Camera.main;
        var over = FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToList();
        foreach (var c in over) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + .05f; }
        Canvas.ForceUpdateCanvases();
        Save(cam, name);
        foreach (var c in over) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
    }

    void View(string name, Vector3 from, Vector3 at, float fov = 60f)
    {
        var cam = new GameObject("ReviewCam").AddComponent<Camera>();
        cam.CopyFrom(Camera.main);
        cam.transform.position = from; cam.transform.LookAt(at); cam.fieldOfView = fov; cam.nearClipPlane = .05f;
        Save(cam, name);
        Destroy(cam.gameObject);
    }

    static WaitForSeconds Wait(float s) => new(s);
    NightManager _night; NetworkPlayer _me; PlayerController _pc; PlayerInputReader _in;
    NetworkVariable<T> Var<T>(string field) => (NetworkVariable<T>)typeof(NightManager).GetField(field, Hidden).GetValue(_night);

    void Clock(float seconds) => Var<double>("_runStart").Value = NetworkManager.Singleton.ServerTime.Time - seconds;
    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    // On your feet at a place on the ground, looking at something.
    void Stand(Vector3 ground, Vector3 look)
    {
        _pc.Teleport(ground + Vector3.up * 1.05f, Quaternion.LookRotation(Flat(look - ground) + Vector3.forward * .001f));
        if (_pc.CameraRig) _pc.CameraRig.Snap();
    }

    IEnumerator Until(System.Func<bool> done, float seconds)
    {
        float limit = Time.realtimeSinceStartup + seconds;
        while (!done() && Time.realtimeSinceStartup < limit) yield return null;
    }

    // A clear straight run of sidewalk or path: ground points a and b, walkable between.
    bool Lane(Vector3 near, float length, out Vector3 a, out Vector3 b)
    {
        for (float r = 0f; r < 30f; r += 2.5f)
            for (int i = 0; i < 12; i++)
            {
                b = default;
                if (!CityNavMesh.Sample(near + Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * r, 1f, out a)) continue;
                for (int k = 0; k < 12; k++)
                {
                    if (!CityNavMesh.Sample(a + Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward * length, .5f, out b)) continue;
                    if (!UnityEngine.AI.NavMesh.Raycast(a, b, out _, UnityEngine.AI.NavMesh.AllAreas) && NetworkPlayer.Clear(a + Vector3.up * 1.6f, b + Vector3.up * 1.6f)) return true;
                }
            }
        a = b = default;
        return false;
    }

    void PutHunter(Vector3 at, HunterMode mode = HunterMode.Loose)
    {
        var v = Var<NightManager.HunterState>("_hunter");
        var s = v.Value;
        s.Mode = mode; s.Position = at; s.Victim = 0;
        v.Value = s;
        typeof(NightManager).GetField("_hunterStill", Hidden).SetValue(_night, 0f);
    }

    IEnumerator Search(int index, Vector3 look)
    {
        var s = _night.LootSpotsNow[index];
        Stand(s.Position + look * .95f, s.Position);
        yield return Wait(.4f);
        _in.InteractOverride = true;
        yield return Wait(s.Kind == LootKind.Sack ? .7f : 1.6f);
        if (s.Kind != LootKind.Sack) Shot("village_search");
        yield return Until(() => _night.LootSpotsNow[index].Used, 3f);
        _in.InteractOverride = false;
        yield return Wait(.3f);
    }

    IEnumerator Use()
    {
        _in.CoverOverride = true; yield return Wait(.12f); _in.CoverOverride = false;
        yield return Wait(.05f);
    }

    IEnumerator House(HouseSpot spot, Vector3 look)
    {
        _pc.Teleport(_night.House.At(spot) + Vector3.up * 1.05f, Quaternion.LookRotation(look));
        yield return Wait(.5f);
        foreach (var album in FindObjectsByType<PhotoView>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (album.Open) { album.Close(); yield return null; yield return null; }   // the morning after shows last night's photos first
        _in.InteractOverride = true; yield return null; _in.InteractOverride = false;
        yield return Wait(.3f);
    }

    IEnumerator Body()
    {
        yield return new WaitForSecondsRealtime(1.5f);
        var nm = NetworkManager.Singleton;
        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
        NightManager.ThrowawayHouse = true;
        PedestrianNet.Calm = true;
        nm.StartHost();
        yield return Until(() => NightManager.Instance && NightManager.Instance.City && NightManager.Instance.City.HasCity && NetworkPlayer.Local, 40f);
        yield return new WaitForSecondsRealtime(1f);
        _night = NightManager.Instance; _me = NetworkPlayer.Local; _pc = _me.Controller; _in = _me.GetComponent<PlayerInputReader>();
        _me.SkipProfileSave = true;
        _in.LookDegreesOverride = Vector2.zero; _in.MoveOverride = Vector2.zero;
        if (_pc.CameraRig) _pc.CameraRig.FirstPerson = true;
        _night.SetCoreMode(true);
        yield return new WaitForSecondsRealtime(1f);
        if (SessionState.GetBool(Key + ".Cities", false)) { SessionState.SetBool(Key + ".Cities", false); yield return Cities(); NetworkManager.Singleton.Shutdown(); yield return Wait(.5f); yield break; }
        int seed = _night.Night.Seed;
        for (int i = 0; i < 6 && !LootTable.IsVillage(_night.Theme); i++) { _night.RerollCity(true); int was = seed; yield return Until(() => _night.Night.Seed != was && _night.City.Seed == _night.Night.Seed, 15f); seed = _night.Night.Seed; }
        if (!LootTable.IsVillage(_night.Theme))
        {
            var n = _night.Night; n.Kind = NightKind.None; n.Goal = NightGoal.None;
            for (int i = 0; i < _night.City.ThemeCount; i++) if (LootTable.IsVillage(_night.City.GetTheme(i))) n.Theme = i;
            n.Seed++;
            Var<NightManager.NightInfo>("_night").Value = n;
        }
        yield return Until(() => CityNavMesh.Ready && _night.Planned && _night.Hunter.Mode != HunterMode.None && _night.LootSpotsNow.Count > 0, 20f);
        yield return Wait(1f);
        var city = _night.City;
        Expect(LootTable.IsVillage(_night.Theme) && _night.Core, $"in {_night.Theme.displayName}, seed {city.Seed}");

        // Distances.
        float closest = float.MaxValue, home = float.MaxValue;
        foreach (var a in city.Bars)
        {
            home = Mathf.Min(home, (a.transform.position - city.Home.position).magnitude);
            foreach (var b in city.Bars) if (a != b) closest = Mathf.Min(closest, (a.transform.position - b.transform.position).magnitude);
        }
        Expect(city.Bars.Count == 5 && closest > 38f && home > 70f, $"{city.Bars.Count} bars, nearest two {closest:0} m apart, nearest to home {home:0} m");
        var spots = _night.LootSpotsNow;
        int risky = 0;
        foreach (var s in spots) if (s.Risky) risky++;
        Expect(spots.Count >= 6 && risky >= 2, $"{spots.Count} places to search, {risky} of them risky");
        _pc.Teleport(_night.House.At(HouseSpot.Map) + Vector3.up * 1.05f, Quaternion.LookRotation(Vector3.left));
        yield return Wait(.7f);
        Shot("village_map");
        yield return House(HouseSpot.Cameras, Vector3.back);
        Expect(_me.Kit.Hand == Loot.None, "nothing on the shelf: " + _night.HouseOffer(HouseSpot.Cameras, _me, out _));

        _night.StartRun();
        yield return Until(() => _night.CurrentPhase == NightPhase.Run, 3f);
        _night.HunterWakesOverride = 9999f;
        yield return Wait(.5f);
        Expect(Mathf.Abs(_night.LastCallMark - .75f) < .01f && Mathf.Abs(_night.ReturnLength - 180f) < 1f, $"last call at {_night.LastCallMark:0.00} of the night, {_night.ReturnLength:0} s after it");

        // Another round: no money, more drunk.
        _me.Cash = 200;
        var counter = _night.OrderPoint(0);
        _pc.Teleport(counter.position + Vector3.up * .2f, counter.rotation);
        yield return Wait(.6f);
        var drink = Drinks.MenuFor(_night.Night.Seed, 0)[0];
        _night.RequestBuy(drink, 0); yield return Wait(.4f);
        int earned = _night.Earnings(), cash = _me.Cash; float drunk = _pc.Drunkness.Drunk;
        _night.RequestBuy(drink, 0); yield return Wait(.4f);
        Expect(earned > 0 && _night.Earnings() == earned && _me.Cash < cash && _pc.Drunkness.Drunk > drunk, $"second round: earned ${earned} then ${_night.Earnings()}, cash {cash} to {_me.Cash}, alcohol {drunk:0.00} to {_pc.Drunkness.Drunk:0.00}");
        _me.SetSobrietyRpc(1f);

        // The statue on its plinth.
        var h = _night.Hunter;
        Vector3 front = Quaternion.Euler(0f, h.PlinthYaw, 0f) * Vector3.forward;
        View("village_plinth", h.Plinth + front * 5f + Vector3.up * 1.7f, h.Plinth + Vector3.up * 1.7f);
        Stand(h.Plinth + front * 5f, h.Plinth);
        yield return Wait(.6f);
        Expect(_me.SeesHunterNow, "I can see it from the path");
        _night.HunterWakesOverride = 0f;
        yield return Wait(1f);
        Expect(_night.Hunter.Mode == HunterMode.Plinth, "it stays put while I look");
        Stand(h.Plinth + front * 5f, h.Plinth + front * 50f);
        yield return Until(() => _night.HunterLoose, 3f);
        Expect(_night.HunterLoose, "looked away and it climbed down");

        // A straight walk: seen it stands, unseen it comes.
        Expect(Lane(city.MeetingDoor.position + city.MeetingDoor.forward * 3f, 14f, out var me, out var it), "a clear 14 m");
        _me.NoBlinking = true;
        PutHunter(it);
        Stand(me, it);
        yield return Wait(.5f);
        Vector3 was2 = _night.Hunter.Position;
        yield return Wait(1f);
        Expect((_night.Hunter.Position - was2).magnitude < .05f && _me.SeesHunterNow, $"watched: moved {(_night.Hunter.Position - was2).magnitude:0.00} m");
        Stand(me, me + (me - it));
        float from = Flat(_night.Hunter.Position - me).magnitude;
        yield return Wait(1.5f);
        float to = Flat(_night.Hunter.Position - me).magnitude;
        Expect(from - to > 2.5f && from - to < 9f, $"behind my back: {from:0.0} to {to:0.0} m in 1.5 s");
        Stand(me, _night.Hunter.Position);
        yield return Wait(.25f);
        Shot("village_statue");
        Expect((_night.HunterBody.Position - _night.Hunter.Position).magnitude < .3f, "it is where it looks to be");

        // Blinks: count them drunk and sober.
        _me.NoBlinking = false;
        foreach (float level in new[] { 0f, .95f })
        {
            _me.SetSobrietyRpc(1f - level);
            _night.HunterWatchedOverride = true;   // it holds still for the count
            float shut = 0f, t = 0f; int blinks = 0; bool was = false;
            Time.timeScale = 6f;
            while (t < 24f) { t += Time.deltaTime; bool now = _me.EyesShut > .9f; if (now) shut += Time.deltaTime; if (now && !was) blinks++; was = now; yield return null; }
            Time.timeScale = 1f;
            Expect(level < .1f ? blinks is >= 2 and <= 5 && shut < 1.5f : blinks >= 5 && shut > 3.5f, $"drunk {level:0.00}: {blinks} blinks, eyes shut {shut:0.0} s of 24");
        }
        _me.SetSobrietyRpc(1f);
        _night.HunterWatchedOverride = null;

        // The flash.
        _me.ServerTake(Loot.Camera); _me.ServerTake(Loot.Leash);
        PutHunter(Vector3.Lerp(me, it, .55f));
        Stand(me, it);
        yield return Wait(.5f);
        int flashes = 0; _me.Flashed += () => flashes++;
        yield return Use();
        Shot("village_flash");
        yield return Wait(.2f);
        Stand(me, me + (me - it));
        was2 = _night.Hunter.Position;
        yield return Wait(2f);
        Expect(flashes == 1 && _me.FlashWait > 0f && (_night.Hunter.Position - was2).magnitude < .05f, $"flashed: frozen with my back turned ({flashes} flash)");
        yield return Use();
        yield return Wait(.2f);
        Expect(flashes == 1, "the flash needs time to charge");
        _in.MenuOverride = 2; yield return null; _in.MenuOverride = -1; yield return Wait(.2f);
        Expect(_me.Kit.Hand == Loot.Leash && _me.Kit.Pocket == Loot.Camera, "swapped hand and pocket");

        // Caught, dragged off, everything dropped.
        PutHunter(it);
        int sacks = spots.Count;
        Stand(me, me + (me - it));
        yield return Until(() => _me.KnockedOut, 8f);
        Expect(_me.KnockedOut && _night.Hunter.Mode == HunterMode.Dragging, "caught from behind");
        yield return Wait(.3f);
        Expect(_me.Kit.Hand == Loot.None && _me.Kit.Pocket == Loot.None && spots.Count == sacks + 2, $"dropped both ({spots.Count - sacks} bundles)");
        Vector3 fell = _me.transform.position;
        yield return Wait(3f);
        View("village_dragged", _night.Hunter.Position + Vector3.up * 2f + Flat(fell - _night.Hunter.Position).normalized * 1.5f + Vector3.Cross(Vector3.up, Flat(fell - _night.Hunter.Position).normalized) * 4f, _night.Hunter.Position + Vector3.up * .8f);
        yield return Until(() => _night.Hunter.Mode != HunterMode.Dragging, 20f);
        float dragged = Flat(_me.transform.position - fell).magnitude;
        Expect(dragged > 8f, $"dragged {dragged:0} m");
        yield return Until(() => !_me.KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp, 12f);
        Expect(!_me.KnockedOut, "on my feet again");
        PutHunter(h.Plinth + front * 3f, HunterMode.Resting);
        typeof(NightManager).GetField("_hunterStill", Hidden).SetValue(_night, Time.time + 999f);

        // Pick my things up again and go through somebody's bin.
        for (int i = sacks; i < sacks + 2; i++) yield return Search(i, Flat(me - it).normalized);
        Expect(_me.Kit.Has(Loot.Camera) && _me.Kit.Has(Loot.Leash), "picked both up again");
        int fresh = (int)typeof(NightManager).GetField("_freshSpot", Hidden).GetValue(_night);
        var at = spots[fresh];
        View("village_loot", at.Position + Quaternion.Euler(0f, at.Yaw, 0f) * new Vector3(1.2f, 1.6f, 2.2f), at.Position + Vector3.up * .3f);
        _me.ServerLoseKit();
        string found = ""; _night.Found += (_, what, _) => found += what + "; ";
        yield return Search(fresh, Quaternion.Euler(0f, at.Yaw, 0f) * Vector3.forward);
        var kit = _me.Kit;
        Expect(spots[fresh].Used && (kit.Hand != Loot.None || kit.Hat != Loot.None), $"the sure spot had something new: {found}");
        for (int i = 0, n = 0; i < sacks && n < 1; i++) if (!spots[i].Used) { n++; yield return Search(i, Quaternion.Euler(0f, spots[i].Yaw, 0f) * Vector3.forward); Expect(spots[i].Used, "searched another: " + found); }

        // Everything you can wear, from the front, and the view from inside the head.
        _me.ServerLoseKit(); _me.ServerTake(Loot.Camera); _me.ServerTake(Loot.Leash);
        Stand(me, it);
        foreach (var hat in new[] { Loot.Beret, Loot.Pigeon, Loot.StatueHead })
        {
            _me.ServerTake(hat);
            if (_pc.CameraRig) _pc.CameraRig.FirstPerson = false;
            yield return Wait(.5f);
            var head = _pc.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head).position + Vector3.up * .1f;
            View("village_hat_" + hat, head + _pc.transform.forward * 1.15f + Vector3.up * .15f + _pc.transform.right * .4f, head - Vector3.up * .12f, 50f);
        }
        if (_pc.CameraRig) _pc.CameraRig.FirstPerson = true;
        yield return Wait(.6f);
        Shot("village_mask");
        typeof(NightManager).GetField("_hunterStill", Hidden).SetValue(_night, 0f);
        PutHunter(it);
        Stand(me, me + (me - it));
        yield return Wait(3f);
        Expect(!_me.KnockedOut && _me.Disguised, "with a stone head on, it leaves me alone");

        // Rolls: about what the table says.
        var roll = typeof(NightManager).GetMethod("Roll", Hidden);
        int tools = 0, wear = 0, rare = 0;
        for (int i = 0; i < 4000; i++) { var got = (Loot)roll.Invoke(_night, new object[] { false }); if (got == Loot.StatueHead) rare++; else if (got != Loot.None) { if (LootTable.Get(got).Worn) wear++; else tools++; } }
        Expect(rare is > 70 and < 180 && tools is > 1250 and < 1550 && wear is > 390 and < 580, $"4000 searches: {tools} tools, {wear} hats, {rare} heads");

        // Last call: dark street by street.
        PutHunter(h.Plinth + front * 3f, HunterMode.Resting);
        typeof(NightManager).GetField("_hunterStill", Hidden).SetValue(_night, Time.time + 999f);
        _me.ServerWear(Loot.None);
        var lights = _night.GetComponent<LightsOut>();
        Clock(541f);
        yield return Wait(.6f);
        int early = lights.Dead;
        Stand(me, it);
        yield return Wait(.6f);
        View("village_lit", me + Vector3.up * 5f + Flat(me - it).normalized * 6f, it);
        Clock(540f + 90f); yield return Wait(1.2f);
        int half = lights.Dead;
        Clock(540f + 155f); yield return Wait(1.4f);
        View("village_dark", me + Vector3.up * 5f + Flat(me - it).normalized * 6f, it);
        Shot("village_dark_eyes");
        Expect(early <= 6 && half > lights.Count * .4f && half < lights.Count * .8f && lights.Dead == lights.Count && lights.Count > 20, $"lamps out: {early} at last call, {half} halfway, {lights.Dead} of {lights.Count} at the end");

        // Home with it: on the shelf, on the stand, and a new night with it in hand.
        _me.ServerTake(Loot.Pigeon);
        _night.ServerPlayerReachedHome(_me.OwnerClientId);
        yield return Wait(1f);
        var now2 = _night.HouseNow;
        Expect(now2.HasFound(Loot.Camera) && now2.HasFound(Loot.Leash) && now2.HasFound(Loot.Pigeon) && !now2.HasFound(Loot.StatueHead) && _me.Kit.Hand == Loot.Camera, "all three are the crew's now");
        _night.CompleteHome(); yield return Wait(.3f); _night.StartNextNight();
        yield return Until(() => _night.CurrentPhase == NightPhase.Briefing && _night.City.Seed == _night.Night.Seed, 15f);
        yield return Wait(1f);
        Expect(_me.Kit.Hand == Loot.None && _me.Kit.Hat == Loot.Pigeon && _night.HouseNow.HasFound(Loot.Camera), $"crawl lost: hands empty, hat and finds kept ({_me.Kit.Hand}, {_me.Kit.Hat}, {_night.HouseNow.HasFound(Loot.Camera)})");
        _me.ServerTake(Loot.Camera); _me.ServerTake(Loot.Leash);
        yield return House(HouseSpot.Cameras, Vector3.back);
        yield return House(HouseSpot.Leashes, Vector3.back);
        Expect(_night.HouseNow.Count(Loot.Camera) == 1 && _night.HouseNow.Count(Loot.Leash) == 1 && _me.Kit.Hand == Loot.None, "both on the shelf");
        yield return Wait(.3f);
        View("village_shelf", _night.House.transform.position + new Vector3(-2.4f, 1.8f, -1.6f), _night.House.transform.position + new Vector3(-3.3f, 1.3f, -5f), 75f);
        View("village_hats", _night.House.transform.position + new Vector3(2.3f, 1.8f, -2.7f), _night.House.transform.position + new Vector3(2.85f, 1.3f, -4.5f));
        yield return House(HouseSpot.Leashes, Vector3.back);
        Expect(_night.HouseNow.Count(Loot.Leash) == 0 && _me.Kit.Hand == Loot.Leash, "leash taken again");
        yield return House(HouseSpot.Hats, Vector3.back);
        Expect(_me.Kit.Hat == Loot.None, "hat off");
        yield return House(HouseSpot.Hats, Vector3.back);
        Expect(_me.Kit.Hat == Loot.Pigeon, "and on again");
        NetworkManager.Singleton.Shutdown();
        yield return Wait(.5f);
    }
}
#endif
