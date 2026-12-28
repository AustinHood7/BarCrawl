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
/// Solo host, about 50 s: switches Core Mode on, off and on again in the briefing, checks what the bars, streets and gear
/// hold, drinks, punches, shoves, then loses a crawl and wins a night. Logs/core_review.txt ("Finished: passed"), Logs/core_*.png.
/// Two machines: Check.exe -spawnHost -drag -core and -spawnClient -drag -core.
/// </summary>
[InitializeOnLoad]
public sealed class CoreReview : MonoBehaviour
{
    const string Key = "BarCrawl.CoreReview";
    readonly StringBuilder _log = new();
    int _errors;

    static CoreReview() => EditorApplication.playModeStateChanged += s =>
    {
        if (s != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
        SessionState.SetBool(Key, false);
        new GameObject("CoreReview").AddComponent<CoreReview>();
    };

    [MenuItem("BarCrawl/Test/Core Mode Review")]
    static void Run()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.isDirty || scene.path != "Assets/Scenes/Night_Greybox.unity") return;
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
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
        while (true)
        {
            object now;
            try { if (!run.MoveNext()) break; now = run.Current; }
            catch (System.Exception e) { Bad(e.ToString()); break; }
            yield return now;
        }
        _log.AppendLine($"Finished: {(_errors == 0 ? "passed" : _errors + " problems")}");
        File.WriteAllText("Logs/core_review.txt", _log.ToString());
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

    static T Field<T>(object of, string name) => (T)of.GetType().GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(of);

    IEnumerator City(NightManager night, int not)
    {
        float limit = Time.realtimeSinceStartup + 20f;
        while ((night.Night.Seed == not || night.City.Seed != night.Night.Seed) && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(1.2f);
    }

    static string Shelves(NightManager night) => string.Join(" ", Enumerable.Range(0, night.Night.Bars).Select(i => string.Join(",", BarConcept.At(night.Night.Seed, i).Menu)));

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
        var night = NightManager.Instance; var p = NetworkPlayer.Local; var pc = p.Controller;
        var input = p.GetComponent<PlayerInputReader>(); var combat = p.GetComponent<PlayerCombat>();
        p.SkipProfileSave = true;
        input.LookDegreesOverride = Vector2.zero; input.MoveOverride = Vector2.zero;
        PedestrianNet.Calm = true;
        Shot("core_off_briefing");
        yield return null;

        // The switch.
        Expect(!CoreMode.On && night.MoneyGoal == NightManager.Target(night.Night.Quota), $"starts as the full game, target ${night.MoneyGoal}");
        string fullMenus = Shelves(night);
        int seed = night.Night.Seed;
        night.SetCoreMode(true);
        yield return City(night, seed);
        Expect(CoreMode.On && night.Night.Number == 1 && night.Night.Quota == 2 && night.MoneyGoal == NightManager.Target(2), $"on: night {night.Night.Number}, quota {night.Night.Quota}, target ${night.MoneyGoal} for {night.Crew}");
        Shot("core_briefing");
        yield return null;
        seed = night.Night.Seed;
        night.SetCoreMode(false);
        yield return City(night, seed);
        Expect(!CoreMode.On && Shelves(night).Length > 0, "off again");
        seed = night.Night.Seed;
        night.SetCoreMode(true);
        yield return City(night, seed);

        // What there is to buy, over many cities.
        var pours = new System.Collections.Generic.HashSet<DrinkType>(); var goods = new System.Collections.Generic.HashSet<BarGood>(); int doubles = 0, bad = 0;
        for (int s = 1; s < 60; s++)
            for (int v = 0; v < 6; v++)
            {
                var c = BarConcept.At(s, v);
                foreach (var d in c.Menu) pours.Add(d);
                foreach (var g in c.Goods) goods.Add(g);
                if (c.Night == HouseNight.Doubles) doubles++;
                if (c.Menu.Distinct().Count() != 4 || c.Goods.Distinct().Count() != c.Goods.Length || c.Goods.Length != 2 || c.Menu[3] != DrinkType.Water) bad++;
            }
        foreach (var d in Drinks.MenuFor(night.Night.Seed, NightManager.MeetingVenue)) pours.Add(d);
        Expect(pours.Count == 15 && doubles == 0 && bad == 0 && !goods.Any(g => !CoreMode.Sells(g)), $"{pours.Count} drinks ({string.Join(", ", pours)}), goods {string.Join(", ", goods)}, {bad} odd shelves, {doubles} doubles nights");

        // Out.
        night.StartRun();
        limit = Time.realtimeSinceStartup + 15f;
        while (!night.Planned && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(.8f);
        Expect(night.CurrentPhase == NightPhase.Run && night.Night.Quota == 2, "run started");
        var stops = Enumerable.Range(0, night.ReviewStops.Count).Select(i => night.ReviewStops[i].Kind).ToList();
        Expect(stops.Count > 0 && stops.All(CoreMode.Has), $"street stops: {string.Join(", ", stops)}");
        var gear = Field<NetworkList<NightManager.Gear>>(night, "_gear"); int lying = 0;
        for (int i = 0; i < gear.Count; i++) if (gear[i].Kind != WeaponKind.None) lying++;
        Expect(lying == 0, $"{lying} weapons in the street");
        night.SetCoreMode(false);
        yield return new WaitForSecondsRealtime(.2f);
        Expect(CoreMode.On, "can't be switched during the run");

        // As if three had set out and two dropped: the target follows whoever is left.
        Field<NetworkVariable<int>>(night, "_crew").Value = 3;
        int three = night.MoneyGoal;
        yield return null; yield return null;
        Expect(three == 3 * NightManager.Target(2) && night.Crew == 1 && night.MoneyGoal == NightManager.Target(2), $"three set out for ${three}, one left: ${night.MoneyGoal}");

        // A bar: the menu, a mixer that must be refused, a drink with one effect.
        var bar = night.City.Bars[0]; var concept = night.Concept(0); var order = bar.OrderPoint;
        pc.Teleport(order.position + Vector3.up * .06f, Quaternion.LookRotation(-order.forward));
        yield return new WaitForSecondsRealtime(.6f);
        input.InteractOverride = true; yield return null; input.InteractOverride = false;
        yield return new WaitForSecondsRealtime(.5f);
        Shot("core_menu");
        yield return null; yield return null;
        input.InteractOverride = true; yield return null; input.InteractOverride = false;
        p.Cash = 300;
        var pick = concept.Menu[2]; var info = Drinks.Get(pick);
        night.RequestBuy(pick, 0, Mixer.SparkDust);
        yield return null; yield return null;
        Expect(p.Cash == 300 && night.Earnings() == 0, "a mixer is refused");
        night.RequestBuy(pick, 0);
        yield return new WaitForSecondsRealtime(.3f);
        Expect(night.Earnings() > 0 && p.Mix.Can(info.Move) && p.Mix.Additive == Mixer.Plain && p.Mix.Empty, $"{pick}: earned ${night.Earnings()}, move {info.Move}, mix '{p.Mix.Summary(0f)}'");
        Expect(night.Chaos == 0 && night.ChaosLevel == 1, "no chaos");
        pc.Drunkness.SetSobriety(.1f);
        yield return null;
        int tier = Sloshed.Tier(pc.Drunkness.Drunk);
        Expect(night.Worth(p) == Sloshed.Pay(night.Earnings(), tier) && night.Worth(p) > night.Earnings(), $"drunk you're worth ${night.Worth(p)} of ${night.Earnings()}");
        pc.Teleport(bar.transform.position + bar.transform.forward * 1.5f + Vector3.up * .2f, Quaternion.LookRotation(bar.transform.right));
        pc.Drunkness.SetSobriety(.7f);
        yield return new WaitForSecondsRealtime(1.5f);
        Shot("core_run");
        yield return null; yield return null;
        yield return Fight(p, pc, input, combat);

        // Home short of the target: the crawl is over and the next one starts from nothing.
        pc.Drunkness.SetSobriety(1f);
        night.ServerPlayerReachedHome(p.OwnerClientId);
        yield return new WaitForSecondsRealtime(.3f);
        int banked = p.Bank;
        Expect(night.CurrentPhase == NightPhase.Home && !night.QuotaMet && night.CrawlOver, $"home with ${banked} of ${night.MoneyGoal}: crawl over {night.CrawlOver}");
        night.CompleteHome();
        yield return new WaitForSecondsRealtime(.8f);
        Shot("core_over");
        yield return null; yield return null;
        seed = night.Night.Seed;
        night.StartNextNight();
        yield return City(night, seed);
        Expect(night.Night.Number == 1 && CoreMode.On && p.Bank == 0 && p.Mix.Move == DrinkMove.None && Field<NetworkVariable<int>>(night, "_crewBonus").Value == 0, $"new crawl: night {night.Night.Number}, bank ${p.Bank}, bonus ${Field<NetworkVariable<int>>(night, "_crewBonus").Value}");

        // Enough, blackout drunk: on to night 2, still in Core Mode, with the powers and the bank.
        night.StartRun();
        yield return new WaitForSecondsRealtime(.4f);
        Field<NetworkList<NightManager.DrinkRecord>>(night, "_drinks").Add(new NightManager.DrinkRecord { Client = p.OwnerClientId, Bar = 900, Reward = night.MoneyGoal / 2 });
        p.ServerSetMix(default(DrinkMix).Pour(Drinks.Get(DrinkType.Volcano)));
        pc.Drunkness.SetSobriety(0f);
        yield return null;
        night.ServerPlayerReachedHome(p.OwnerClientId);
        yield return new WaitForSecondsRealtime(.3f);
        Expect(night.QuotaMet && !night.CrawlOver && p.HomeTier == 4, $"half the target got home as ${p.Bank} of ${night.MoneyGoal}");
        night.CompleteHome();
        yield return new WaitForSecondsRealtime(.8f);
        Shot("core_met");
        yield return null; yield return null;
        banked = p.Bank; seed = night.Night.Seed;
        night.StartNextNight();
        yield return City(night, seed);
        Expect(night.Night.Number == 2 && CoreMode.On && night.Night.Quota == 3 && p.Bank == banked && p.Mix.Can(DrinkMove.Eruption) && !night.CanSwitchCore, $"night {night.Night.Number}, target ${night.MoneyGoal}, bank ${p.Bank}, woke with '{p.Mix.Summary(0f)}'");
    }

    IEnumerator Fight(NetworkPlayer p, PlayerController pc, PlayerInputReader input, PlayerCombat combat)
    {
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.transform.position = new Vector3(0f, 299.5f, 0f); pad.transform.localScale = new Vector3(40f, 1f, 40f);
        Vector3 stand = new(0f, 301.12f, 0f);
        if (pc.CameraRig) pc.CameraRig.FirstPerson = true;
        input.PunchOverride = input.RightPunchOverride = false; input.CoverOverride = false;
        pc.Drunkness.SetSobriety(1f);
        p.ServerSetMix(default);
        var b = PedestrianSystem.Instance.Bodies.First(x => x && !x.Busy && x.Id < 10000 && x.IK != null && x.Combat == null && x.Drunk < .3f);
        b.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var home = b.HomeWorld;
        int hits = 0; float power = 0f;
        combat.Landed += (t, at, force, guarded, fin) => { hits++; power = force; };
        void Pin()
        {
            if (!b.Busy) b.Play(PedReaction.Watch, Vector3.zero, pc.transform.position, p.OwnerClientId, 60f, 60f);
            b.transform.SetPositionAndRotation(new Vector3(0f, 300f, stand.z + 1.4f), Quaternion.Euler(0f, 180f, 0f));
            Physics.SyncTransforms();
        }

        // Clicks: every one a full punch, no finishers, no block, holding does nothing.
        int landed = 0; float total = 0f;
        for (int i = 0; i < 6; i++)
        {
            pc.Teleport(stand, Quaternion.identity); Pin();
            yield return new WaitForSeconds(.15f);
            hits = 0;
            if (i % 2 == 0) input.LeftTapOverride = true; else input.RightTapOverride = true;
            for (float end = Time.time + .6f; Time.time < end && hits == 0;) { Pin(); yield return null; }
            if (hits > 0) { landed++; total += power; }
            if (combat.LastMove != PlayerCombat.Move.None) Bad($"a click was a {combat.LastMove}");
            yield return new WaitForSeconds(.25f);
            b.ResetNow();
        }
        b.HomeWorld = home;
        float mean = total / Mathf.Max(1, landed);
        Expect(landed >= 5 && mean is > 5f and < 13f, $"clicks: {landed}/6 land, power {mean:0.0}");
        input.CoverOverride = true;
        yield return new WaitForSeconds(.3f);
        Expect(!combat.Guarding, "no block");
        input.CoverOverride = false;
        input.PunchOverride = true; input.LeftTapOverride = true;
        yield return new WaitForSeconds(1.4f);
        Expect(!p.FistUp, "holding the button doesn't keep a fist up");
        input.PunchOverride = false;
        yield return new WaitForSeconds(.4f);

        // The shove: moves people, repeatable, doesn't floor a bystander by itself.
        var seen = new System.Collections.Generic.List<PedReaction>();
        void Saw(PedestrianBody who, PedReaction r) { if (who == b) seen.Add(r); }
        PedestrianNet.Played += Saw;
        int shoved = 0; float push = 0f;
        for (int i = 0; i < 4; i++)
        {
            pc.Teleport(stand, Quaternion.identity); Pin();
            yield return new WaitForSeconds(.15f);
            hits = 0;
            input.ShoveOverride = true;
            yield return null; yield return null;
            input.ShoveOverride = false;
            for (float end = Time.time + .5f; Time.time < end && hits == 0;) { Pin(); yield return null; }
            if (hits > 0) { shoved++; push += power; }
            yield return new WaitForSeconds(.5f);
            b.ResetNow();
        }
        b.HomeWorld = home;
        PedestrianNet.Played -= Saw;
        Expect(shoved >= 3, $"shoves: {shoved}/4 land, power {push / Mathf.Max(1, shoved):0.0}, reactions {string.Join(",", seen)}");

        // Fireball stays loaded although the mix has no traits.
        p.ServerSetMix(default(DrinkMix).Pour(Drinks.Get(DrinkType.Fireball)));
        yield return null;
        Expect(p.Mix.Move == DrinkMove.Fireball, "Fireball in hand");
        p.ServerSetMix(p.Mix.Pour(Drinks.Get(DrinkType.Water)));
        yield return null;
        Expect(p.Mix.Move == DrinkMove.Fireball, "water leaves it there");
        input.PunchOverride = input.RightPunchOverride = null; input.CoverOverride = null;
        Destroy(pad);
    }
}
#endif
