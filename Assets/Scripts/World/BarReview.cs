#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Solo host, about 60 s: walks into every crawl bar of one city, points at the shelf and buys the special and both goods,
/// then tries each house special and each thing you can carry. Logs/bar_review.txt ("Finished: passed"), Logs/barplay_*.png.
/// </summary>
[InitializeOnLoad]
public sealed class BarReview : MonoBehaviour
{
    const string Key = "BarCrawl.BarReview";
    readonly StringBuilder _log = new();
    int _errors;

    static BarReview() => EditorApplication.playModeStateChanged += s =>
    {
        if (s != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
        SessionState.SetBool(Key, false);
        new GameObject("BarReview").AddComponent<BarReview>();
    };

    [MenuItem("BarCrawl/Test/Bar Review")]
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
        File.WriteAllText("Logs/bar_review.txt", _log.ToString());
        EditorApplication.ExitPlaymode();
    }

    IEnumerator Body()
    {
        yield return new WaitForSecondsRealtime(1.5f);
        var nm = NetworkManager.Singleton;
        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
        nm.StartHost();
        float limit = Time.realtimeSinceStartup + 30f;
        while (!(NightManager.Instance && NightManager.Instance.City && NightManager.Instance.City.HasCity && NetworkPlayer.Local) && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(2f);
        var night = NightManager.Instance; var city = night.City; var p = NetworkPlayer.Local; var pc = p.Controller; var input = p.GetComponent<PlayerInputReader>();
        p.SkipProfileSave = true;
        input.LookDegreesOverride = Vector2.zero;
        PedestrianNet.Calm = true;
        ulong me = p.OwnerClientId;
        if (night.WhyNot(0, 0, p) != "Not until the crawl starts") Bad("goods for sale in the briefing");
        night.StartRun();
        yield return new WaitForSecondsRealtime(.5f);
        var view = pc.CameraRig; var lens = Camera.main.transform;
        view.FirstPerson = true;
        Note($"{city.Theme.name} seed {night.Night.Seed}, {city.Bars.Count} bars, {city.PatronSpots.Count} patrons");
        int extras = 0;
        for (int i = 0; i < city.Bars.Count; i++)
        {
            var bar = city.Bars[i]; var c = night.Concept(i); var order = bar.OrderPoint;
            p.Cash = 200;
            pc.Teleport(bar.transform.position - bar.transform.forward * .9f, Quaternion.LookRotation(-bar.transform.forward));
            yield return new WaitForSecondsRealtime(.55f);
            if (BarVenue.LocalCurrent != bar) Bad($"doorway of {bar.BarName} not noticed");
            ScreenCapture.CaptureScreenshot($"Logs/barplay_{i}_{c.Kind}_in.png");
            // In through the door on your own feet.
            input.MoveOverride = Vector2.up;
            yield return new WaitForSecondsRealtime(.7f);
            input.MoveOverride = Vector2.zero;
            if (bar.transform.InverseTransformPoint(pc.transform.position).z > -1.8f) Bad($"couldn't walk into {bar.BarName}");
            pc.Teleport(order.position + Vector3.up * .06f, Quaternion.LookRotation(-order.forward));
            yield return new WaitForSecondsRealtime(.45f);
            if (BartenderNPC.LocalInRange == null || BartenderNPC.LocalInRange.Venue != i) { Bad($"no bartender at {bar.BarName}"); continue; }

            // Point at each slot.
            yield return new WaitForEndOfFrame();
            view.enabled = false;
            Vector3 eye = lens.position;
            for (int slot = 0; slot < bar.Shelf.Count; slot++)
            {
                lens.rotation = Quaternion.LookRotation(bar.Shelf.AimPoint(slot) - eye);
                yield return null;
                if (!pc.OrderPointingAt.HasValue) Bad($"{bar.BarName}: can't point at slot {slot}");
            }
            lens.rotation = Quaternion.LookRotation(bar.Shelf.transform.position - Vector3.up * .12f - eye);
            yield return new WaitForSecondsRealtime(.12f);
            ScreenCapture.CaptureScreenshot($"Logs/barplay_{i}_{c.Kind}_shelf.png");
            yield return null; yield return null;

            // Buy the special by pointing and clicking.
            int cash = p.Cash, price = night.Price(c.Special, i, me), earned = night.Earnings();
            lens.rotation = Quaternion.LookRotation(bar.Shelf.AimPoint(2) - eye);
            yield return null;
            input.PunchOverride = true; input.OrderPressOverride = true;
            yield return null;
            input.OrderPressOverride = false;
            yield return null;
            input.PunchOverride = null;
            yield return new WaitForSecondsRealtime(.1f);
            var info = Drinks.Get(c.Special);
            int want = NightManager.FirstReward + i * NightManager.StopIncrease + (c.Night == HouseNight.BigTipper ? 50 : 0);
            if (c.Night == HouseNight.HappyHour && price != info.Price / 2 || c.Night == HouseNight.OnTheHouse && price != 0) Bad($"{c.Night} price {price}");
            if (p.Cash != cash - price + BarConcept.Tip || p.Mix.Move != info.Move || night.Earnings() - earned != want)
                Bad($"{bar.BarName} special: cash {cash}->{p.Cash} price {price}, move {p.Mix.Move}, earned {night.Earnings() - earned} not {want}");
            if (night.WhyNot(c.Menu[0], i, p) == null) Bad("second alcoholic drink allowed");
            // The goods.
            for (int g = 0; g < c.Goods.Length; g++)
            {
                var good = c.Goods[g]; var what = BarGoods.Get(good);
                bool stocked = night.WhyNot(i, g, p) == null;
                cash = p.Cash;
                night.RequestGood(i, g);
                yield return null; yield return null;
                if (!stocked) { if (p.Cash != cash) Bad($"charged for {good}"); extras++; continue; }
                if (p.Cash != cash - what.Price) Bad($"{good} cost {cash - p.Cash}");
                if (what.Kept && !p.Has(good)) Bad($"{good} not handed over");
                if (what.Single && !night.Sold(i, g)) Bad($"{good} still on the shelf");
                if (good is BarGood.Bat or BarGood.Pistol && p.Gear.Kind != (good == BarGood.Bat ? WeaponKind.Bat : WeaponKind.Pistol)) Bad($"{good} not in hand");
                if (what.Single && night.WhyNot(i, g, p) != "Sold out") Bad($"{good} sold twice");
            }
            yield return new WaitForSecondsRealtime(.1f);
            view.enabled = true;
            input.InteractOverride = true;
            yield return null;
            input.InteractOverride = false;
            yield return new WaitForSecondsRealtime(.4f);
            if (i < 3) { ScreenCapture.CaptureScreenshot($"Logs/barplay_menu{i}.png"); yield return null; yield return null; }
            input.InteractOverride = true;
            yield return null;
            input.InteractOverride = false;
            Note($"{bar.BarName}: {c.Kind}, {c.Night}, bought {c.Special}, goods {string.Join(" + ", c.Goods)} -> carrying [{BarGoods.List(p.Goods)}] {p.Gear.Kind}");
            // Hands free again, pockets empty, sober.
            if (p.Gear.Kind != WeaponKind.None) { night.GetType().GetMethod("ResetGear", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(night, null); }
            p.ServerClearGoods();
            pc.Drunkness.SetSobriety(1f);
        }
        Note($"{extras} goods refused (hands full, no pistol)");
        yield return Moves(p, pc, input, night);
    }

    IEnumerator Moves(NetworkPlayer p, PlayerController pc, PlayerInputReader input, NightManager night)
    {
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.transform.position = new Vector3(0f, 300f, 0f);
        pad.transform.localScale = new Vector3(80f, 1f, 80f);
        Vector3 on = pad.transform.position + Vector3.up * 1.6f;
        var balance = pc.Drunkness;
        void Drink(DrinkType d) { p.ServerSetMix(default(DrinkMix).Pour(Drinks.Get(d))); balance.SetSobriety(1f); pc.Teleport(on, Quaternion.identity); input.MoveOverride = Vector2.zero; }
        IEnumerator Leap() { input.JumpOverride = true; yield return new WaitForSeconds(.2f); }

        // Moon Juice floats: time a normal jump and a low-gravity one.
        float[] air = new float[2];
        for (int k = 0; k < 2; k++)
        {
            Drink(k == 0 ? DrinkType.Water : DrinkType.MoonJuice);
            yield return new WaitForSeconds(.5f);
            input.HoldJumpOverride = true;
            float t = Time.time;
            yield return Leap();
            while (!pc.IsGrounded && Time.time - t < 5f) yield return null;
            air[k] = Time.time - t;
            input.HoldJumpOverride = false;
        }
        Note($"air time {air[0]:0.00} s, Moon Juice {air[1]:0.00} s");
        if (air[1] < air[0] * 1.6f || air[1] > 4f) Bad("Moon Juice doesn't float");

        // Volcano: slam.
        Drink(DrinkType.Volcano);
        yield return new WaitForSeconds(.5f);
        yield return Leap();
        input.DodgeOverride = true;
        float fastest = 0f, watch = Time.time + .3f;
        while (Time.time < watch) { yield return new WaitForFixedUpdate(); fastest = Mathf.Min(fastest, pc.GetComponent<Rigidbody>().linearVelocity.y); }
        input.DodgeOverride = false;
        Note($"Volcano slam {-fastest:0.0} m/s");
        if (fastest > -12f) Bad("Volcano didn't slam");

        // Disco Fever: dodge again inside the normal cooldown.
        int[] steps = new int[2];
        for (int k = 0; k < 2; k++)
        {
            Drink(k == 0 ? DrinkType.Water : DrinkType.DiscoFever);
            yield return new WaitForSeconds(.5f);
            input.MoveOverride = Vector2.right;
            bool was = false; float until = Time.time + 1.3f;
            while (Time.time < until)
            {
                input.DodgeOverride = !input.DodgeOverride;
                yield return null;
                if (pc.Dodging && !was) steps[k]++;
                was = pc.Dodging;
            }
            input.DodgeOverride = false; input.MoveOverride = Vector2.zero;
        }
        Note($"dodges in 1.3 s: {steps[0]}, Disco Fever {steps[1]}");
        if (steps[1] <= steps[0]) Bad("Disco Fever isn't quicker on its feet");

        // El Luchador: a dash in the air.
        Drink(DrinkType.ElLuchador);
        yield return new WaitForSeconds(.5f);
        yield return Leap();
        input.DodgeOverride = true; yield return null; yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate(); input.DodgeOverride = false;
        if (!pc.Dodging || pc.IsGrounded) Bad("El Luchador doesn't fly");

        // Running shoes: top speed.
        float[] top = new float[2];
        for (int k = 0; k < 2; k++)
        {
            Drink(DrinkType.Water);
            p.ServerClearGoods();
            if (k == 1) p.ServerGiveGood(BarGood.Shoes);
            yield return new WaitForSeconds(.4f);
            input.MoveOverride = Vector2.up; input.SprintOverride = true;
            yield return new WaitForSeconds(1.2f);
            top[k] = pc.Velocity.magnitude;
            input.MoveOverride = Vector2.zero; input.SprintOverride = null;
        }
        Note($"sprint {top[0]:0.0} m/s, shoes {top[1]:0.0}");
        if (top[1] < top[0] * 1.06f) Bad("shoes don't help");

        // Hits: jacket, Ironside.
        var combat = pc.GetComponent<PlayerCombat>();
        float Hurt() { float had = p.Health; combat.TakeHit(Vector3.back * 6f, false, false, null, GuardDirection.None, true); float d = had - p.Health; return d; }
        Drink(DrinkType.Water); p.ServerClearGoods(); p.ServerResetHealth();
        yield return new WaitForSeconds(.5f);
        float plain = Hurt(); float shove = combat.LastTakenImpulse;
        yield return new WaitForSeconds(.6f);
        Drink(DrinkType.Water); p.ServerGiveGood(BarGood.Jacket);
        yield return new WaitForSeconds(.4f);
        float padded = Hurt();
        Drink(DrinkType.Ironside); p.ServerClearGoods();
        yield return new WaitForSeconds(.4f);
        float iron = Hurt(); float ironShove = combat.LastTakenImpulse;
        Note($"a hit costs {plain:0.0} HP, jacket {padded:0.0}, Ironside {iron:0.0}; shove {shove:0.0} vs {ironShove:0.0}");
        if (plain <= 0f || padded > plain * .7f || ironShove > shove * .5f) Bad("jacket or Ironside don't work");

        // Extra Life, then the salts.
        Drink(DrinkType.ExtraLife); p.ServerClearGoods(); p.ServerResetHealth();
        yield return new WaitForSeconds(.3f);
        p.TakeDamage(60f); p.TakeDamage(60f);
        yield return new WaitForSeconds(.2f);
        if (p.KnockedOut || p.Health != NetworkPlayer.WakeHealth || p.Mix.Move != DrinkMove.None) Bad($"Extra Life: out={p.KnockedOut} hp={p.Health} move={p.Mix.Move}");
        p.ServerGiveGood(BarGood.Salts);
        p.TakeDamage(60f);
        yield return new WaitForSeconds(.3f);
        if (!p.KnockedOut) Bad("no knockout");
        yield return new WaitForSeconds(2.4f);
        if (p.KnockedOut || p.Health != NetworkPlayer.MaxHealth || p.Has(BarGood.Salts)) Bad($"Salts: out={p.KnockedOut} hp={p.Health}");
        while (pc.IsFallen || pc.IsGettingUp) yield return null;

        // Volcano in company: people around you go down.
        Destroy(pad);
        var spots = PedestrianSystem.Instance.Bodies; PedestrianBody near = null;
        foreach (var b in spots) if (b != null && b.Id >= 10000 && !b.Hurt && b.name.StartsWith("Patron")) { near = b; break; }
        if (near != null)
        {
            p.ServerSetMix(default(DrinkMix).Pour(Drinks.Get(DrinkType.Volcano)));
            pc.Teleport(near.transform.position + near.transform.forward * 1.1f + Vector3.up * 1.1f, Quaternion.LookRotation(-near.transform.forward));
            yield return new WaitForSeconds(.5f);
            yield return Leap();
            input.DodgeOverride = true; yield return null; yield return new WaitForFixedUpdate(); input.DodgeOverride = false;
            yield return new WaitForSeconds(.5f);
            int down = 0;
            foreach (var b in spots) if (b != null && b.Hurt && (b.transform.position - pc.transform.position).magnitude < 5f) down++;
            Note($"eruption hit {down} people");
            if (down == 0) Bad("the eruption touched nobody");
        }
        // A new night starts with empty pockets and full shelves.
        p.ServerGiveGood(BarGood.Dice);
        night.CompleteRun(); yield return null; night.CompleteHome(); yield return null; night.StartNextNight();
        yield return new WaitForSecondsRealtime(2.5f);
        if (p.Goods != 0 || night.Sold(0, 0) || night.Sold(1, 1)) Bad("goods carried over to the next night");
    }
}
#endif
