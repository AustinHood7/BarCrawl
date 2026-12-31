#if BARCRAWL_SPAWN_CHECK
using System.Collections;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The first bar, the found bars and the bars' own things on three machines: Check.exe -batchmode -nographics -spawnHost -goods, a
/// guest with -spawnClient -goods a few seconds later, a third with -spawnClient -goods -late about 25 s after that. The guest
/// opens the night, finds a bar, buys there, leaves a trail and throws firecrackers; the late one has to see all of it, then
/// drops out with something in its hand and the night goes on. Each logs "GoodsCheck host|guest|late pass=True".
/// </summary>
public static class GoodsCheck
{
    const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

    public static IEnumerator Go(bool host, NetworkManager nm)
    {
        float limit = Time.realtimeSinceStartup + 110f;
        bool late = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-late") >= 0, good = true;
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity || NetworkPlayer.All.Count < 2) yield return null;
        var me = NetworkPlayer.Local; var night = NightManager.Instance; var input = me.GetComponent<PlayerInputReader>();
        PedestrianNet.Calm = true;
        input.MoveOverride = Vector2.zero; input.LookDegreesOverride = Vector2.zero;
        string role = host ? "host" : late ? "late" : "guest";
        void Expect(bool ok, string what) { good &= ok; Debug.Log($"GoodsCheck {role} {(ok ? "ok  " : "FAIL")} {what}"); }
        IEnumerator Until(System.Func<bool> done, float most) { float end = Mathf.Min(limit, Time.realtimeSinceStartup + most); while (!done() && Time.realtimeSinceStartup < end) yield return null; }
        WaitForSecondsRealtime Wait(float s) => new(s);
        void Stand(Vector3 at, Vector3 look) { look -= at; look.y = 0f; me.Controller.Teleport(at, Quaternion.LookRotation(look + Vector3.forward * .001f)); }
        IEnumerator Press() { input.CoverOverride = true; yield return null; yield return null; input.CoverOverride = false; yield return new WaitForSecondsRealtime(.7f); }
        const int Seed = 5331;   // Arcade, Tiki, Lounge, Lab, Biker
        int Bar(BarKind k) { for (int i = 0; i < night.City.Bars.Count; i++) if (night.Concept(i).Kind == k) return i; return -1; }

        if (host)
        {
            yield return Wait(2f);
            night.SetCoreMode(true);
            yield return Wait(.5f);
            var n = night.Night;
            n.Theme = 0; n.Seed = Seed; n.Twist = Twist.None; n.Kind = NightKind.Turf; n.Goal = NightGoal.None; n.GoalItem = Loot.None;
            ((NetworkVariable<NightManager.NightInfo>)typeof(NightManager).GetField("_night", Hidden).GetValue(night)).Value = n;
            yield return Until(() => night.City.Seed == Seed && CityNavMesh.Ready && night.Planned, 40f);
            yield return Wait(4f);
            night.ServerSetPhase(NightPhase.FirstBar);
        }
        yield return Until(() => night.Core && night.City.Seed == Seed && CityNavMesh.Ready && night.CurrentPhase is NightPhase.FirstBar or NightPhase.Run, 60f);
        yield return Wait(1f);
        int lab = Bar(BarKind.Lab), tiki = Bar(BarKind.Tiki);
        if (late)
        {
            Expect(night.CurrentPhase == NightPhase.Run && !night.House.Contains(me.transform.position), "in, and out in the city");
            Expect(night.BarFound(lab) && !night.BarFound(tiki), $"knows which bars were found ({night.BarsFound})");
            Expect(night.GlowsNow.Count == 4, $"{night.GlowsNow.Count} glow sticks on the ground already");
            var guest = NetworkPlayer.All.FirstOrDefault(p => p.OwnerClientId != NetworkManager.ServerClientId && !p.IsOwner);
            Expect(guest != null && guest.Kit.Hand == Loot.Spray && guest.Kit.HandLeft == 2, $"the guest carries {(guest != null ? $"{guest.Kit.Hand} x{guest.Kit.HandLeft}" : "?")}");
            yield return Until(() => me.Kit.Hand == Loot.Torch, 20f);
            Expect(me.Kit.Hand == Loot.Torch && me.TorchLit, "handed a torch");
            yield return Until(() => Firecrackers.Pops > 8, 20f);
            Expect(Firecrackers.Pops > 8, $"heard {Firecrackers.Pops} bangs");
            Debug.Log($"GoodsCheck late pass={good}");
            nm.Shutdown();   // with the torch in its hand
            yield return Wait(.6f);
            Application.Quit(good ? 0 : 1);
            yield break;
        }

        // The first bar: together, one drink each, and the guest opens the night.
        Expect(night.CurrentPhase == NightPhase.FirstBar && night.ClockMinutes == 0f && NetworkPlayer.All.All(p => !night.OutsideFirstBar(p.transform.position)), "both in the first bar, no clock yet");
        if (host) { yield return Until(() => night.CurrentPhase == NightPhase.Run, 15f); }
        else
        {
            yield return Wait(1.5f);
            var door = night.City.MeetingDoor;
            Stand(door.position + door.forward * .9f + Vector3.up * .05f, door.position + door.forward * 9f);
        }
        yield return Until(() => night.CurrentPhase == NightPhase.Run, 15f);
        Expect(night.CurrentPhase == NightPhase.Run && night.OutsideFirstBar(me.transform.position) == !host, "the guest's step outside started it for both; the host is still inside");
        yield return Wait(1f);

        if (host)
        {
            var guest = NetworkPlayer.All.First(p => !p.IsOwner);
            guest.Cash = 60;
            guest.ServerTake(Loot.GlowSticks);
            yield return Until(() => night.GlowsNow.Count == 4 && night.BarFound(lab), 25f);
            guest.ServerLoseKit();   // empty hands for the shop
            yield return Until(() => night.GlowsNow.Count == 4 && guest.Kit.Hand == Loot.Spray, 25f);
            Expect(night.GlowsNow.Count == 4 && guest.Kit.Hand == Loot.Spray && guest.Cash == 60 - BarGoods.Get(BarGood.Spray).Price, $"{night.GlowsNow.Count} sticks lie there, the guest bought {guest.Kit.Hand}, ${guest.Cash} left");
            Expect(night.BarFound(lab), "the guest found the laboratory for both of us");
            yield return Until(() => NetworkPlayer.All.Count >= 3, 60f);
            Expect(NetworkPlayer.All.Count == 3, "somebody came in late");
            yield return Wait(4f);
            var third = NetworkPlayer.All.First(p => !p.IsOwner && p != guest);
            Expect(third.ServerTake(Loot.Torch), "a torch for the late one");
            yield return Wait(1f);
            Expect(third.TorchLit, "burning here too");
            guest.ServerLoseKit(); guest.ServerTake(Loot.Firecrackers);
        }
        else
        {
            yield return Until(() => me.Cash == 60, 8f);
            // A trail.
            var door = night.City.MeetingDoor;
            CityNavMesh.Sample(door.position + door.forward * 3f, 2f, out var a);
            me.Controller.Teleport(a + Vector3.up * 1.05f, door.rotation);
            yield return Until(() => me.Kit.Hand == Loot.GlowSticks, 10f);
            for (int i = 0; i < 4; i++) yield return Press();
            Expect(me.Kit.Hand == Loot.GlowSticks && me.Kit.HandLeft == 2 && night.GlowsNow.Count == 4, $"dropped four: {night.GlowsNow.Count} lie there, {me.Kit.HandLeft} left");
            // The laboratory.
            var bar = night.City.Bars[lab];
            me.Controller.Teleport(bar.OrderPoint.position + Vector3.up * .05f, Quaternion.LookRotation(bar.Shelf.transform.position - bar.OrderPoint.position));
            yield return Until(() => night.BarFound(lab), 5f);
            yield return Wait(.6f);
            int slot = System.Array.IndexOf(night.Concept(lab).Goods, BarGood.Spray);
            yield return Until(() => me.Kit.Hand == Loot.None, 8f);
            night.RequestGood(lab, slot);
            yield return Until(() => me.Kit.Hand == Loot.Spray, 4f);
            Expect(me.Kit.Hand == Loot.Spray && me.Kit.HandLeft == 2 && night.BarFound(lab) && !night.BarFound(tiki), $"bought {me.Kit.Hand} x{me.Kit.HandLeft}, ${me.Cash} left");
            yield return Until(() => me.Kit.Hand == Loot.Firecrackers, 90f);
            yield return Wait(.5f);
            CityNavMesh.Sample(door.position + door.forward * 3f, 2f, out a);
            me.Controller.Teleport(a + Vector3.up * 1.05f, door.rotation);
            yield return Wait(.8f);
            yield return Press();
        }
        yield return Until(() => Firecrackers.Pops > 8, 20f);
        Expect(Firecrackers.Pops > 8, $"heard {Firecrackers.Pops} bangs");
        yield return Until(() => NetworkPlayer.All.Count == 2, 25f);
        yield return Wait(1f);
        Expect(NetworkPlayer.All.Count == 2 && night.CurrentPhase == NightPhase.Run && night.GlowsNow.Count == 4 && night.BarFound(lab), "the late one dropped out, everything else is as it was");
        Debug.Log($"GoodsCheck {role} pass={good}");
        if (host) yield return Wait(3f);
        nm.Shutdown();
        yield return Wait(.6f);
        Application.Quit(good ? 0 : 1);
    }
}
#endif
