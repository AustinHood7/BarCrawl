#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Solo host, two tests of about 80 s: what getting drunk looks like and pays (Drunk Review), and does to your walk (Drunk Control). Pictures from sober to blackout in both
/// views, sway standing still and walking, house powers stacking, the pay at every level, what is kept overnight.
/// Logs/drunk_review.txt ("Finished: passed"), Logs/drunk_*.png.
/// </summary>
[InitializeOnLoad]
public sealed class DrunkReview : MonoBehaviour
{
    const string Key = "BarCrawl.DrunkReview", ControlKey = "BarCrawl.DrunkControl";
    bool _control;
    readonly StringBuilder _log = new();
    int _errors;

    static DrunkReview() => EditorApplication.playModeStateChanged += s =>
    {
        bool control = SessionState.GetBool(ControlKey, false);
        if (s != PlayModeStateChange.EnteredPlayMode || !control && !SessionState.GetBool(Key, false)) return;
        SessionState.SetBool(Key, false);
        SessionState.SetBool(ControlKey, false);
        new GameObject("DrunkReview").AddComponent<DrunkReview>()._control = control;
    };

    [MenuItem("BarCrawl/Test/Drunk Review")]
    static void Run() => Begin(Key);
    /// <summary>Only the walking: how far off line drink and drugs put you, and whether you can fight it.</summary>
    [MenuItem("BarCrawl/Test/Drunk Control")]
    static void RunControl() => Begin(ControlKey);
    static void Begin(string key)
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.isDirty || scene.path != "Assets/Scenes/Night_Greybox.unity") return;
        SessionState.SetBool(key, true);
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
        File.WriteAllText(_control ? "Logs/drunk_control.txt" : "Logs/drunk_review.txt", _log.ToString());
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
        var night = NightManager.Instance; var p = NetworkPlayer.Local; var pc = p.Controller; var input = p.GetComponent<PlayerInputReader>();
        var balance = pc.Drunkness; var view = pc.CameraRig;
        p.SkipProfileSave = true;
        input.LookDegreesOverride = Vector2.zero;
        input.MoveOverride = Vector2.zero;
        PedestrianNet.Calm = true;
        night.StartRun();
        yield return new WaitForSecondsRealtime(.5f);

        // 1. The look, from the pavement by the spawn.
        Vector3 spot = pc.transform.position; Quaternion facing = pc.transform.rotation;
        if (!_control) foreach (float drunk in new[] { .1f, .5f, .7f, .9f, 1f })
            foreach (bool first in new[] { true, false })
            {
                balance.SetSobriety(1f - drunk);
                view.FirstPerson = first;
                pc.Teleport(spot, facing);
                yield return new WaitForSeconds(1.6f);
                float roll = 0f, split = 0f; Vector3 stood = pc.transform.position;
                for (float t = 0f; t < 1.2f; t += Time.deltaTime) { roll = Mathf.Max(roll, Mathf.Abs(Mathf.DeltaAngle(0f, view.transform.eulerAngles.z))); split = Mathf.Max(split, balance.LeanAmount); yield return null; }
                ScreenCapture.CaptureScreenshot($"Logs/drunk_{drunk * 100f:000}_{(first ? "fp" : "tp")}.png");
                yield return null; yield return null;
                Note($"{drunk:P0} {(first ? "first" : "third")} person: view rolled up to {roll:0.0} deg, lean up to {split:0.00}, shuffled {(pc.transform.position - stood).magnitude:0.0} m, {1f / Time.smoothDeltaTime:0} fps");
                if (first && drunk >= 1f && roll < 5f) Bad("blackout view barely tilts");
                if (drunk <= .1f && roll > 3f) Bad("sober view tilts");
            }
        // 2. Walking a straight line on an empty pad: how far off it do you end up? And how fast does the game run?
        view.FirstPerson = true;
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.transform.position = new Vector3(0f, 300f, 0f);
        pad.transform.localScale = new Vector3(160f, 1f, 160f);
        Vector3 on = pad.transform.position + Vector3.up * 1.6f;
        if (_control)
        {
            // Drift is luck, so several walks each: hands off, then fighting it the way a player does.
            float[] far = new float[2];
            IEnumerator Walks(string what, float drunk, Mixer mixer, int count, float[] result)
            {
                balance.SetSobriety(1f - drunk);
                p.ServerSetMix(mixer == Mixer.Plain ? default : default(DrinkMix).Pour(Drinks.Get(DrinkType.Lager), mixer));
                if (mixer != Mixer.Plain) yield return new WaitForSeconds(6f);
                result[0] = result[1] = 0f;
                string each = "";
                for (int go = 0; go < count * 2; go++)
                {
                    bool fight = go % 2 == 1;
                    pc.Teleport(on, Quaternion.identity);
                    yield return new WaitForSeconds(.35f);
                    Vector3 dir = view.YawRotation * Vector3.forward, right = Vector3.Cross(Vector3.up, dir), from = pc.transform.position;
                    float worst = 0f, heading = view.YawRotation.eulerAngles.y;
                    input.MoveOverride = Vector2.up;
                    for (float t = 0f; t < 3.5f; t += Time.deltaTime)
                    {
                        float side = Vector3.Dot(pc.transform.position - from, right);
                        worst = Mathf.Max(worst, Mathf.Abs(side));
                        if (pc.IsFallen) { Bad($"fell over walking on an empty pad: {what}"); break; }
                        if (fight)
                        {
                            input.LookDegreesOverride = new Vector2(Mathf.Clamp(Mathf.DeltaAngle(view.YawRotation.eulerAngles.y, heading) * 3f, -90f, 90f) * Time.deltaTime, 0f);
                            input.MoveOverride = new Vector2(Mathf.Clamp(-side * .8f - Vector3.Dot(balance.LeanWorld, right) * 1.6f, -1f, 1f), 1f).normalized;
                        }
                        yield return null;
                    }
                    input.MoveOverride = Vector2.zero;
                    input.LookDegreesOverride = Vector2.zero;
                    result[go % 2] += worst / count;
                    each += $" {worst:0.0}{(fight ? "," : "/")}";
                }
                Note($"{what}: 10 m walk ends {result[0]:0.0} m off line hands off, {result[1]:0.0} fighting it  ({each.Trim(' ', ',')})  dust {balance.Dust:0.00} trip {balance.Trip:0.00} impaired {balance.Impaired:0.00}");
            }
            yield return Walks("sober", 0f, Mixer.Plain, 1, far);
            if (far[0] > .3f) Bad("sober walking wanders");
            yield return Walks("half drunk", .5f, Mixer.Plain, 2, far);
            yield return Walks("blackout", 1f, Mixer.Plain, 5, far);
            if (far[0] < 2f) Bad("blackout walking isn't wild enough");
            if (far[1] > 2.5f || far[1] > far[0] * .65f) Bad("blackout can't be fought");
            yield return Walks("Spark Dust, sober", .15f, Mixer.SparkDust, 2, far);
            if (far[0] < .25f) Bad("Spark Dust does nothing to your walk");
            yield return Walks("Jellybeans, sober", .15f, Mixer.Jellybeans, 2, far);
            if (far[0] < .6f || far[1] > 1.5f) Bad("Jellybeans: too weak or can't be fought");
            Destroy(pad);
            yield break;
        }

        // 3. House powers stack.
        p.ServerSetMix(default);
        foreach (var d in new[] { DrinkType.Volcano, DrinkType.Fireball, DrinkType.Ironside, DrinkType.VelvetHammer, DrinkType.DiscoFever, DrinkType.RoadRash, DrinkType.ExtraLife, DrinkType.ElLuchador, DrinkType.MoonJuice, DrinkType.Volcano })
            p.ServerSetMix(p.Mix.Pour(Drinks.Get(d)));
        if (p.Mix.PowerCount != 8 || p.Mix.Move != DrinkMove.Fireball || p.Mix.Power(0) != DrinkMove.Eruption || p.Mix.Power(1) != DrinkMove.LowGravity) Bad($"stack: {p.Mix.PowerCount} powers, move {p.Mix.Move}, newest {p.Mix.Power(0)}");
        p.ServerSetMix(p.Mix.Pour(Drinks.Get(DrinkType.Water)));
        if (p.Mix.PowerCount != 8 || p.Mix.Move != DrinkMove.None) Bad("water washed the powers away");
        if (balance.AirDodge(true) != DrinkMove.FlyingPress || balance.AirDodge(false) != DrinkMove.Eruption) Bad("both air powers don't share Dodge");
        balance.SetSobriety(.02f);
        yield return new WaitForSeconds(.4f);
        ScreenCapture.CaptureScreenshot("Logs/drunk_powers.png");
        yield return new WaitForSeconds(.3f);
        p.TakeDamage(60f); p.TakeDamage(60f);
        yield return new WaitForSeconds(.2f);
        if (p.KnockedOut || p.Mix.Can(DrinkMove.ExtraLife) || p.Mix.PowerCount != 7) Bad($"Extra Life: out {p.KnockedOut}, powers {p.Mix.PowerCount}");
        Destroy(pad);

        // 4. Getting home at every level: the pay, what stays, and the next night. The last round never makes it.
        for (int tier = 0; tier <= Sloshed.Top + 1; tier++)
        {
            bool home = tier <= Sloshed.Top;
            int bar = 0;
            if (night.CurrentPhase != NightPhase.Run) { night.StartRun(); yield return new WaitForSecondsRealtime(.4f); }
            p.Cash = 100;
            p.ServerSetMix(default);
            foreach (var d in new[] { DrinkType.Ironside, DrinkType.VelvetHammer, DrinkType.MoonJuice }) p.ServerSetMix(p.Mix.Pour(Drinks.Get(d)));
            pc.Teleport(night.City.Bars[bar].OrderPoint.position + Vector3.up * .06f, Quaternion.identity);
            yield return new WaitForSecondsRealtime(.4f);
            night.RequestBuy(night.Concept(bar).Menu[0], bar);
            yield return new WaitForSecondsRealtime(.2f);
            int before = night.Earnings(), bank = p.Bank;
            var had = p.Mix;
            balance.SetSobriety(1f - Mathf.Min(1f, (home ? Sloshed.Start(tier) : 1f) + .02f));
            yield return new WaitForSecondsRealtime(.3f);
            if (home) night.ServerPlayerReachedHome(p.OwnerClientId); else night.CompleteRun();
            yield return new WaitForSecondsRealtime(.4f);
            int want = home ? Sloshed.Pay(before, tier) : 0, keep = home ? Mathf.Min(had.PowerCount, Sloshed.Kept(tier)) : 0;
            if (p.Bank - bank != want || p.HomeTier != (home ? tier : -1) || p.Tomorrow.PowerCount != keep || home && night.Earnings(securedOnly: true) != want)
                Bad($"level {tier}: banked {p.Bank - bank} not {want}, tier {p.HomeTier}, keeps {p.Tomorrow.PowerCount} not {keep}");
            if (tier is 0 or 3 or 4 or 5) { yield return new WaitForSecondsRealtime(.5f); ScreenCapture.CaptureScreenshot($"Logs/drunk_home{tier}.png"); yield return null; yield return null; }
            night.CompleteHome();
            yield return new WaitForSecondsRealtime(.2f);
            night.StartNextNight();
            yield return new WaitForSecondsRealtime(2.4f);
            var woke = p.Mix;
            if (woke.PowerCount != keep || keep > 0 && woke.Power(0) != had.Power(0) || !woke.Empty || balance.Drunk > .2f) Bad($"level {tier}: woke up with {woke.PowerCount} powers, {balance.Drunk:P0} drunk");
            if (tier == 3)
            {
                // A new layout in the briefing doesn't take them away.
                night.RerollCity(false);
                yield return new WaitForSecondsRealtime(2.4f);
                if (p.Mix.PowerCount != keep) Bad("a reroll lost the powers");
            }
            Note($"{(home ? "home " + Sloshed.Name(tier) : "never home")}: ${before} paid ${want}, woke up with {woke.PowerCount} of {had.PowerCount} powers, wallet {p.Cash}");
        }
    }
}
#endif
