#if BARCRAWL_SPAWN_CHECK
using System.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Two copies of the real game on one machine, from the moment they start: each wakes up in its own house, the guest calls a
/// number nobody answers, then joins the host's house, they go out and come home twice, and the host hangs up.
/// Check.exe -batchmode -nographics -wakeHost -wakePort N, and the same with -wakeGuest. (-port would be read by the transport itself.) About 60 s; each logs WakeCheck host|guest pass=True.
/// </summary>
public class WakeCheck : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod]
    static void Launch()
    {
        var args = System.Environment.GetCommandLineArgs();
        bool host = System.Array.IndexOf(args, "-wakeHost") >= 0;
        if (!host && System.Array.IndexOf(args, "-wakeGuest") < 0) return;
        bool keep = System.Array.IndexOf(args, "-saveName") >= 0;   // ShoppingCheck: a save of its own (never the player's)
        NightManager.ThrowawayHouse = !keep;
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 30;
        AudioListener.volume = 0f;
        int i = System.Array.IndexOf(args, "-wakePort");
        var check = new GameObject("Wake check").AddComponent<WakeCheck>();
        DontDestroyOnLoad(check);
        check._host = host;
        check._role = host ? "host" : "guest";
        check._port = i >= 0 ? ushort.Parse(args[i + 1]) : (ushort)27660;
        check.StartCoroutine(keep ? check.Shopping(System.Array.IndexOf(args, "-again") >= 0, System.Array.IndexOf(args, "-late") >= 0) : check.Body());
    }

    bool _host, _good = true;
    string _role;
    ushort _port;

    void Update()
    {
        if (Time.realtimeSinceStartup > 140f) { Debug.Log($"WakeCheck {_role} pass=False timeout"); Application.Quit(2); }
    }

    void Expect(bool ok, string what) { _good &= ok; Debug.Log($"WakeCheck {_role} {Time.realtimeSinceStartup:0.0} {(ok ? "ok  " : "FAIL")} {what}"); }

    static IEnumerator Until(System.Func<bool> done, float seconds)
    {
        float limit = Time.realtimeSinceStartup + seconds;
        while (!done() && Time.realtimeSinceStartup < limit) yield return null;
    }

    /// <summary>
    /// -saveName NAME: buy, quit, start again (-again): everything is still owned and worn, on the machine that bought it, and the
    /// other sees it. The host's house keeps its upgrade. -wakeGuest -late: joins about 25 s after the others and reads what's there.
    /// </summary>
    IEnumerator Shopping(bool again, bool late)
    {
        var line = FindAnyObjectByType<ConnectionMenu>();
        if (late) _role = "late";
        yield return Until(() => AtHome, 20f);
        yield return new WaitForSecondsRealtime(1f);
        var mine = new Outfit { Hat = _host ? Ware.TopHat : Ware.Viking, Colour = Ware.HotPink };
        Expect(AtHome && Me.Shown.Equals(again ? mine : default) && Me.Level(Perk.Skin) == (again && !_host ? 1 : 0) && Purse.Caps == (again ? _host ? 440 : 400 : 0), $"woke up {(again ? "with everything from last time" : "with nothing")}: {Purse.Caps} caps, hat {Me.Shown.Hat}, skin {Me.Level(Perk.Skin)}");
        if (_host) Expect(Night.HouseLevel(Perk.Kitty) == (again ? 1 : 0) && Night.HouseNow.Fund == (again ? 100 : 0), $"the house: kitty {Night.HouseLevel(Perk.Kitty)}, ${Night.HouseNow.Fund}");
        if (_host) line.HostLan(_port); else { yield return new WaitForSecondsRealtime(3f); line.JoinLan("127.0.0.1", _port); }
        yield return null;
        yield return Until(() => !line.Busy && AtHome, 30f);
        yield return Until(() => NetworkPlayer.All.Count >= 2, 40f);
        yield return new WaitForSecondsRealtime(3f);
        if (!again && !late)
        {
            Purse.Earn(500, CapsFor.Haul);
            Purse.Buy(mine.Hat); Purse.Buy(Ware.HotPink);
            if (!_host) { Expect(Purse.Buy(Perk.Skin, 0) && !Purse.Buy(Perk.Skin, 0), "a level, once, however often I click"); Purse.Earn(0, CapsFor.Haul); }
            Me.PutOn(Purse.Worn); Me.Report(Purse.Perks);
            if (_host)
            {
                Night.SetFund(300);
                Me.Controller.Teleport(Night.House.At(HouseSpot.Machine) + Vector3.up * 1.05f, Quaternion.identity);
                yield return new WaitForSecondsRealtime(1f);
                Night.BuyForHouse(Perk.Kitty, 0); Night.BuyForHouse(Perk.Kitty, 0);
                yield return new WaitForSecondsRealtime(.5f);
                Expect(Night.HouseLevel(Perk.Kitty) == 1 && Night.HouseNow.Fund == 100, $"two clicks, one level: kitty {Night.HouseLevel(Perk.Kitty)}, ${Night.HouseNow.Fund}");
            }
        }
        yield return new WaitForSecondsRealtime(4f);
        var host = NetworkPlayer.All.Find(p => p.OwnerClientId == NetworkManager.ServerClientId);
        var guest = NetworkPlayer.All.Find(p => p.OwnerClientId == 1);
        string seen = "";
        foreach (var p in NetworkPlayer.All) seen += $"#{p.OwnerClientId} hat {p.Shown.Hat} colour {p.Shown.Colour} skin {p.Level(Perk.Skin)} health {p.Health:0}/{p.HealthMax:0} ${p.Cash}; ";
        bool gear = host && guest && host.GetComponent<GearView>() && guest.GetComponent<GearView>();
        Expect(gear && host.Shown.Hat == Ware.TopHat && guest.Shown.Hat == Ware.Viking && guest.Level(Perk.Skin) == 1 && Mathf.Approximately(guest.Health, 115f) && Night.HouseLevel(Perk.Kitty) == 1, "what everybody has on here: " + seen);
        Expect(Me.Cash == Night.StartingCash + Me.WalletBonus + PerkTable.KittyCash, $"the kitty is in my pocket, once: ${Me.Cash}");
        if (!late) yield return new WaitForSecondsRealtime(_host ? 34f : 30f);   // the late one looks round
        Debug.Log($"ShoppingCheck {_role} pass={_good}");
        Application.Quit(_good ? 0 : 1);
    }

    static NightManager Night => NightManager.Instance;
    static NetworkPlayer Me => NetworkPlayer.Local;
    static bool AtHome => Night && Night.IsSpawned && Night.InHouse && Night.City.HasCity && Night.City.Seed == Night.Night.Seed && Me && Night.House.Contains(Me.transform.position);
    static bool Everybody(System.Func<NetworkPlayer, bool> f) => NetworkPlayer.All.TrueForAll(p => f(p));

    IEnumerator Body()
    {
        var line = FindAnyObjectByType<ConnectionMenu>();
        var nm = NetworkManager.Singleton;
        yield return Until(() => AtHome, 20f);
        Expect(AtHome && nm.IsHost && NetworkPlayer.All.Count == 1 && !PlayTest.Running, $"woke up at home, alone, after {Time.realtimeSinceStartup:0.0} s, no menu");
        yield return new WaitForSecondsRealtime(1f);

        if (_host)
        {
            Night.SetFund(70);
            line.HostLan(_port);
            yield return null;
            yield return Until(() => !line.Busy && AtHome, 25f);
            Expect(nm.IsHost && AtHome && Night.HouseNow.Fund == 70, $"house open to friends, still ${Night.HouseNow.Fund}");
        }
        else
        {
            line.JoinLan("127.0.0.1", (ushort)(_port + 500));
            yield return null;
            yield return Until(() => !line.Busy, 35f);
            Expect(AtHome && nm.IsHost && ConnectionMenu.Open && line.Status.Length > 0, $"nobody answers: back at my own place ({line.Status})");
            ConnectionMenu.Open = false;
            line.JoinLan("127.0.0.1", _port);
            yield return null;
            yield return Until(() => !line.Busy, 35f);
            Expect(AtHome && !nm.IsServer && nm.IsConnectedClient, $"joined: status '{line.Status}'");
            var at = Night.House.transform.InverseTransformPoint(Me.transform.position);
            Expect(at.z < -2.8f, $"came in by the front door, at {at}");
        }
        yield return Until(() => NetworkPlayer.All.Count == 2 && AtHome && Everybody(p => Night.House.Contains(p.transform.position)), 60f);
        Expect(NetworkPlayer.All.Count == 2 && Everybody(p => Night.House.Contains(p.transform.position)), "both in the house");
        yield return new WaitForSecondsRealtime(2f);

        for (int round = 1; round <= 2; round++)
        {
            int number = round;   // both copies count along: one can be a second or two behind
            yield return Until(() => AtHome && Night.Night.Number == number, 15f);
            if (_host) Night.ServerNextCity();
            yield return Until(() => Night.Chosen == 1 && AtHome, 15f);
            Expect(AtHome && Night.Chosen == 1 && Night.Night.Number == number, $"night {number}: the host picked {Night.Theme.displayName}, still at home");
            if (!_host) { Night.LeaveHouse(); yield return new WaitForSecondsRealtime(.7f); Expect(Night.InHouse, "a guest can't lead the way"); }
            if (_host) { yield return new WaitForSecondsRealtime(4f); Night.LeaveHouse(); }   // the other copy can be a second or two behind
            yield return Until(() => Night.CurrentPhase == NightPhase.Briefing && Everybody(p => !Night.House.Contains(p.transform.position)), 10f);
            Expect(Night.CurrentPhase == NightPhase.Briefing && Everybody(p => !Night.House.Contains(p.transform.position)), "left together, both in the city");
            if (_host) { yield return new WaitForSecondsRealtime(3f); Night.StartRun(); }
            yield return Until(() => Night.CurrentPhase == NightPhase.Run, 10f);
            yield return new WaitForSecondsRealtime(1f);
            var guest = NetworkPlayer.All.Find(p => p.OwnerClientId != NetworkManager.ServerClientId);
            if (_host)
            {
                Night.TestEarn(guest.OwnerClientId, 50);
                Night.TestEarn(Me.OwnerClientId, 75);
                Night.ServerPlayerReachedHome(guest.OwnerClientId);
                yield return new WaitForSecondsRealtime(1f);
                if (round == 1) Night.ServerPlayerReachedHome(Me.OwnerClientId); else Night.ServerSetPhase(NightPhase.Home);   // the second time the sun comes up on the host
            }
            yield return Until(() => Night.CurrentPhase == NightPhase.Home, 10f);
            yield return new WaitForSecondsRealtime(.2f);
            string rows = ""; int home = 0;
            for (int i = 0; i < Night.Results.Count; i++) { var r = Night.Results[i]; if (r.Home) home++; rows += $"{r.Name} {(r.Home ? "home" : "out")} {r.Stops} stop +${r.Banked} -${r.Lost}; "; }
            Expect(Night.Results.Count == 2 && home == (round == 1 ? 2 : 1), "results here: " + rows);
            yield return Until(() => AtHome && Night.Night.Number == number + 1, 25f);
            yield return new WaitForSecondsRealtime(1f);
            Expect(AtHome && Night.Night.Number == number + 1 && NetworkPlayer.All.Count == 2 && Everybody(p => Night.House.Contains(p.transform.position) && !p.Controller.IsFallen), $"both back in the house, night {Night.Night.Number}");
            yield return new WaitForSecondsRealtime(1.5f);
        }

        int fund = Night.HouseNow.Fund, night = Night.Night.Number;
        if (_host)
        {
            line.Leave();
            yield return null;
            yield return Until(() => !line.Busy && AtHome, 25f);
            Expect(AtHome && NetworkPlayer.All.Count == 1 && Night.Night.Number == night && Night.HouseNow.Fund == fund && fund > 70, $"alone again: night {Night.Night.Number}, ${Night.HouseNow.Fund}");
        }
        else
        {
            yield return Until(() => nm.IsHost && !line.Busy && AtHome, 45f);
            Expect(AtHome && nm.IsHost && NetworkPlayer.All.Count == 1 && Night.HouseNow.Fund == 0 && Night.Night.Number == 1, $"the host is gone: my own house, night {Night.Night.Number}, ${Night.HouseNow.Fund}");
        }
        yield return new WaitForSecondsRealtime(1f);
        Debug.Log($"WakeCheck {_role} pass={_good}");
        Application.Quit(_good ? 0 : 1);
    }
}
#endif
