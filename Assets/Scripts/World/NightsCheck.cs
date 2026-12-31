#if BARCRAWL_SPAWN_CHECK
using System.Collections;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Night types, danger and the case on two or three machines: Check.exe -batchmode -nographics -spawnHost -nights, a guest with
/// -spawnClient -nights a few seconds later, and a third with -spawnClient -nights -late once the run is on (about 25 s after the
/// guest). A turf night at danger 5: everybody sees the same crews, the war, the boss coming apart and the goal; the late one
/// leaves again; the other two get home, the case fills up and pays, and the guest takes the clues home too.
/// Each logs "NightsCheck host|guest|late pass=True".
/// </summary>
public static class NightsCheck
{
    const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

    public static IEnumerator Go(bool host, NetworkManager nm)
    {
        float limit = Time.realtimeSinceStartup + 130f;
        bool late = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-late") >= 0, good = true;
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity || NetworkPlayer.All.Count < 2) yield return null;
        var me = NetworkPlayer.Local; var night = NightManager.Instance; var input = me.GetComponent<PlayerInputReader>();
        PedestrianNet.Calm = true;
        input.MoveOverride = Vector2.zero; input.LookDegreesOverride = Vector2.zero;
        string role = host ? "host" : late ? "late" : "guest";
        void Expect(bool ok, string what) { good &= ok; Debug.Log($"NightsCheck {role} {(ok ? "ok  " : "FAIL")} {what}"); }
        IEnumerator Until(System.Func<bool> done, float most) { float end = Mathf.Min(limit, Time.realtimeSinceStartup + most); while (!done() && Time.realtimeSinceStartup < end) yield return null; }
        WaitForSecondsRealtime Wait(float s) => new(s);
        NetworkVariable<T> Var<T>(string field) => (NetworkVariable<T>)typeof(NightManager).GetField(field, Hidden).GetValue(night);
        PedestrianSystem Crowd() => PedestrianSystem.Instance;
        static int Id(int stop, int k) => 20000 + stop * 4 + k;
        int Stop(CrewRole r) { for (int i = 0; i < night.ReviewStops.Count; i++) if (night.ReviewStops[i].Role == r) return i; return -1; }

        if (host)
        {
            yield return Wait(2f);
            night.SetCoreMode(true);
            yield return Wait(.5f);
            Expect(night.Offers.Count == 3 && night.Night.Kind == night.Offers.A.Kind && night.Night.Kind != NightKind.None, "three cards, the first one is on");
            night.SetOpen(5); night.ServerSetDanger(5); night.SetClues(1, 4);
            var n = night.Night;
            n.Theme = 1; n.Seed = 6305; n.Twist = Twist.None; n.Kind = NightKind.Turf; n.Goal = NightGoal.Crew; n.GoalItem = Loot.None;
            Var<NightManager.NightInfo>("_night").Value = n;
            yield return Until(() => night.City.Seed == n.Seed && CityNavMesh.Ready && night.Planned, 40f);
            yield return Wait(4f);
            night.StartRun();
        }
        yield return Until(() => night.Core && night.Night.Seed == 6305 && night.City.Seed == 6305 && night.CurrentPhase == NightPhase.Run && CityNavMesh.Ready && Stop(CrewRole.Boss) >= 0, 70f);
        yield return Wait(1.5f);
        Expect(night.Kind == NightKind.Turf && night.Danger == 5 && night.Night.Goal == NightGoal.Crew && night.GoalLine != null && !night.GoalDone, $"a turf night at danger {night.Danger}: {night.GoalLine}");
        Expect(night.CluesHere == 4 && night.Offers.Count == 3, $"the case: {night.CluesHere} clues");
        // The same line on every machine.
        var line = new System.Text.StringBuilder();
        bool all = true;
        for (int i = 0; i < night.ReviewStops.Count; i++)
        {
            var s = night.ReviewStops[i];
            line.Append($"|{s.Role}{s.Size}.{s.Side}");
            if (s.Role == CrewRole.Old) continue;
            for (int k = 0; k < s.CrewSize; k++)
            {
                var b = Crowd().Find(Id(i, k));
                if (b == null || b.Combat == null) { all = false; continue; }
                line.Append($",{b.HomeWorld.x:0.0},{b.HomeWorld.z:0.0}{(b.Combat.Profile.blocks ? "B" : "")}{(b.Combat.Profile.mugs ? "M" : "")}");
            }
        }
        Expect(all, "everybody is standing there");
        Debug.Log("NightsPlan " + line);
        int war = Stop(CrewRole.War), boss = Stop(CrewRole.Boss), looks = 0;
        for (int i = 0; i < 12; i++) { yield return Wait(.25f); var a = Crowd().Find(Id(war, 2)); var c = Crowd().Find(Id(war + 1, 2)); if (a && a.Scrapping || c && c.Scrapping) looks++; }
        Expect(looks >= 8, $"the war goes on ({looks} of 12 looks)");

        int suits = night.RulesNow.Skins;
        if (host)
        {
            yield return Until(() => NetworkPlayer.All.Count >= 3, 60f);
            Expect(NetworkPlayer.All.Count == 3, "somebody came in late");
            yield return Wait(12f);
            var b = Crowd().Find(Id(boss, 3));
            Vector3 at = b.transform.position + b.transform.forward * 3f;
            if (CityNavMesh.Sample(at, 1.5f, out var g)) at = g;
            Vector3 look = b.transform.position - at; look.y = 0f;
            me.Controller.Teleport(at + Vector3.up * 1.05f, Quaternion.LookRotation(look));
            yield return Until(() => night.ReviewStops[boss].Used, 5f);
            Expect(night.ReviewStops[boss].Used, "the boss's crew comes for the host");
            for (int k = 0; k < 2; k++) night.ServerFoeDown(Crowd().Find(Id(boss, k)), me.OwnerClientId);
        }
        yield return Until(() => night.SkinsNow.Count > suits, 70f);
        Expect(night.SkinsNow.Count == suits + 1 && night.SkinsNow[suits].Ped == Id(boss, 3), "the boss isn't a person");
        yield return Wait(4.5f);
        var it = night.SkinsNow.Count > suits ? night.SkinBody(suits) : null;
        Expect(it != null && Crowd().Find(Id(boss, 3)) == null, "an alien stands where he stood, and he's gone from the crowd");
        if (host) { yield return Wait(1f); night.ServerFoeDown(Crowd().Find(Id(boss, 2)), me.OwnerClientId); }
        yield return Until(() => night.GoalDone, 12f);
        Expect(night.GoalDone, "the goal is done");
        if (host || !late) Expect(!host || Purse.HasBeaten(Foe.Brawler), "the first one beaten is written down");
        if (late)
        {
            Debug.Log($"NightsCheck late pass={good}");
            nm.Shutdown();
            yield return Wait(.6f);
            Application.Quit(good ? 0 : 1);
            yield break;
        }
        yield return Until(() => NetworkPlayer.All.Count == 2, 20f);
        if (host)
        {
            yield return Wait(1f);
            var drinks = (NetworkList<NightManager.DrinkRecord>)typeof(NightManager).GetField("_drinks", Hidden).GetValue(night);
            foreach (var p in NetworkPlayer.All) drinks.Add(new NightManager.DrinkRecord { Client = p.OwnerClientId, Bar = 0, Reward = 100 });
            foreach (var p in NetworkPlayer.All.ToArray()) night.ServerPlayerReachedHome(p.OwnerClientId);
        }
        yield return Until(() => night.CurrentPhase == NightPhase.Home && night.LastTally.Id != 0, 20f);
        yield return Wait(1f);
        var t = night.LastTally;
        Expect(t.Counted && t.Goal == 3 && t.Home == 2 && t.Night == 1 && t.Before == 4 && t.After == 10 && t.PaidCase && night.CluesHere == 10, $"both home: {t.Before} to {t.After} clues, paid {t.PaidCase}");
        Expect(Purse.Tonight(CapsFor.Case) == NightPlan.CaseCaps, $"+{Purse.Tonight(CapsFor.Case)} caps for the case");
        int own = night.UnpackCase(SaveFile.GetString(NightManager.CaseKey, "")).Of(1);
        Expect(own == (host ? 10 : 6), $"in this machine's own save: {own} clues");
        Debug.Log($"NightsCheck {role} pass={good}");
        if (host) yield return Wait(4f);
        nm.Shutdown();
        yield return Wait(.6f);
        Application.Quit(good ? 0 : 1);
    }
}
#endif
