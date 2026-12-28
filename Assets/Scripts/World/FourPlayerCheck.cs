#if BARCRAWL_SPAWN_CHECK
using System.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

// Standalone test only. Run one -spawnHost and three -spawnClient processes on loopback.
public class FourPlayerCheck : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod]
    static void Launch()
    {
        var args = System.Environment.GetCommandLineArgs();
        bool host = System.Array.IndexOf(args, "-spawnHost") >= 0;
        if (!host && System.Array.IndexOf(args, "-spawnClient") < 0) return;
        var check = new GameObject("Spawn check").AddComponent<FourPlayerCheck>();
        DontDestroyOnLoad(check);
        check.StartCoroutine(check.Run(host));
    }

    // -port N lets separate checks run side by side.
    static ushort Port()
    {
        var args = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(args, "-port");
        return i >= 0 && i + 1 < args.Length && ushort.TryParse(args[i + 1], out ushort port) ? port : (ushort)27652;
    }

    void Update()
    {
        if (Time.realtimeSinceStartup > 150) { Debug.LogError("SpawnCheck timeout"); Application.Quit(2); }
    }

    // Run one host first, then one client after the host reports its claimed cart.
    IEnumerator EncounterCheck(bool host,NetworkManager nm)
    {
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity) yield return null;
        var p=NetworkPlayer.Local;
        var night=NightManager.Instance;
        var list=night.ReviewStops;
        if (host)
        {
            while (!night.Planned) yield return null;
            night.StartRun();
        }
        while (list.Count<5 || night.CurrentPhase!=NightPhase.Run) yield return null;
        bool fighters=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-fighters")>=0;
        int food=0,dealer=0,dice=0,rivals=-1;
        for (int i=0;i<list.Count;i++)
        {
            if (list[i].Kind==NightManager.StreetKind.Dice) dice=i;
            if (rivals<0 && list[i].Kind==NightManager.StreetKind.Rivals) rivals=i;
            if (list[i].Kind==NightManager.StreetKind.Food) food=i;
            if (list[i].Kind==NightManager.StreetKind.Dealer) dealer=i;
        }
        Debug.Log($"EncounterCheck seed={night.Night.Seed} count={list.Count} dealer={list[dealer].Position}");
        int rivalId=NightManager.RivalId(rivals);
        bool stagger=false;
        void Reaction(PedestrianBody npc,PedReaction action)
        {
            if (npc.Id==rivalId && action==PedReaction.Stagger) stagger=true;
        }
        if (fighters) PedestrianNet.Played+=Reaction;
        void Approach(int index)
        {
            var s=list[index];
            p.Controller.Teleport(s.Position+Vector3.up*1.03f+s.Facing*.94f+Vector3.Cross(Vector3.up,s.Facing)*1.3f,
                Quaternion.LookRotation(-s.Facing));
        }
        if (host)
        {
            yield return new WaitForSecondsRealtime(1);
            Approach(food);
            yield return new WaitForSecondsRealtime(.6f);
            night.UseStop(food);
            night.ReportTrouble(p.OwnerClientId,40);
            yield return null;
            Debug.Log("EncounterCheck claimed="+list[food].Used);
            while (NetworkPlayer.All.Count<2) yield return null;
            var guest=NetworkPlayer.All.Find(other=>!other.IsOwner);
            // Wait for the server's late-join wallet and mix reset before seeding a test drink.
            while (guest.Cash==0) yield return null;
            guest.ServerSetMix(default(DrinkMix).Pour(Drinks.Get(DrinkType.Fireball)));
            int cash=guest.Cash;
            while (!list[dealer].Used && guest && guest.IsSpawned)
            {
                yield return new WaitForSecondsRealtime(1);
                if (guest && guest.IsSpawned) Debug.Log($"EncounterCheck remote pos={guest.transform.position} near={night.NearbyStop(guest,out _)} fallen={guest.Controller.IsFallen} cash={guest.Cash}");
            }
            yield return new WaitForSecondsRealtime(.4f);
            bool ok=list[food].Used && guest && guest.Cash==cash-3 && guest.Mix.Additive==list[dealer].Offer;
            while (NetworkPlayer.All.Count>1) yield return null;
            ok &= list[dealer].Used && list[food].Used && list[dice].Used && list[dice].Roll is >=1 and <=6;
            ok &= night.Chaos>=43 && list[dice].Tier>=3;
            if (fighters)
            {
                yield return new WaitForSecondsRealtime(1);
                var npc=PedestrianSystem.Instance.Find(rivalId);
                ok &= stagger && npc && !npc.Combat.Engaged;
                Debug.Log($"EncounterCheck host stagger={stagger} disengaged={npc && !npc.Combat.Engaged}");
            }
            Debug.Log($"EncounterCheck host roll={list[dice].Roll} chaos={night.Chaos}");
            Debug.Log("EncounterCheck host pass="+ok);
            Application.Quit(ok ? 0 : 1);
        }
        else
        {
            while (p.Cash==0 || p.Mix.Empty) yield return null;
            bool ok=list[food].Used && !list[dealer].Used && night.ChaosLevel>=3 && list[dice].Jackpot>=20;
            int cash=p.Cash;
            night.UseStop(dealer);
            yield return new WaitForSecondsRealtime(1);
            ok &= !list[dealer].Used && cash==p.Cash;
            Debug.Log($"EncounterCheck sync and range check={ok} cash={cash} used={list[food].Used}");
            float limit=Time.realtimeSinceStartup+25;
            while (night.NearbyStop(p,out _)!=dealer && Time.realtimeSinceStartup<limit)
            {
                if (!p.Controller.IsFallen && !p.Controller.IsGettingUp) Approach(dealer);
                yield return new WaitForSecondsRealtime(1);
                Debug.Log($"EncounterCheck approach pos={p.transform.position} near={night.NearbyStop(p,out _)} fallen={p.Controller.IsFallen}");
            }
            yield return new WaitForSecondsRealtime(.35f);
            night.UseStop(dealer);
            night.UseStop(dealer);
            yield return new WaitForSecondsRealtime(2);
            ok &= list[dealer].Used && p.Cash==cash-3 && p.Mix.Additive==list[dealer].Offer;
            limit=Time.realtimeSinceStartup+20;
            while (night.NearbyStop(p,out _)!=dice && Time.realtimeSinceStartup<limit)
            {
                if (!p.Controller.IsFallen && !p.Controller.IsGettingUp) Approach(dice);
                yield return new WaitForSecondsRealtime(1);
            }
            night.UseStop(dice);
            night.UseStop(dice);
            yield return new WaitForSecondsRealtime(1.5f);
            ok &= list[dice].Used && list[dice].Roll is >=1 and <=6 && p.Cash==cash-3-5+list[dice].Payout;
            ok &= night.Chaos>=43 && list[dice].Tier>=3;
            if (fighters)
            {
                var s=list[rivals];
                var side=Vector3.Cross(Vector3.up,s.Facing);
                p.Controller.Teleport(s.Position+Vector3.up*1.03f+s.Facing*.9f+side*3.6f, Quaternion.LookRotation(-side));
                yield return new WaitForSecondsRealtime(.38f);
                var npc=PedestrianSystem.Instance.Find(rivalId);
                var incoming=npc.GuardSide==GuardDirection.High ? GuardDirection.Low : GuardDirection.High;
                PedestrianNet.ReportHit(rivalId,-side*5,PedHitKind.Punch,incoming);
                yield return new WaitForSecondsRealtime(.65f);
                ok &= stagger && list[rivals].Used;
                Debug.Log($"EncounterCheck guest stagger={stagger} engaged={list[rivals].Used}");
            }
            Debug.Log($"EncounterCheck guest roll={list[dice].Roll} chaos={night.Chaos}");
            Debug.Log($"EncounterCheck guest pass={ok} cash={p.Cash} used={list[dealer].Used} mixer={p.Mix.Additive}");
            nm.Shutdown();
            yield return new WaitForSecondsRealtime(.6f);
            Application.Quit(ok ? 0 : 1);
        }
    }

    // Join after the host has taken the bat. Hand it over, strike a host-only
    // rigidbody, then disconnect while holding it and recover the dropped bat.
    IEnumerator BatCheck(bool host, NetworkManager nm)
    {
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity) yield return null;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        if (host)
        {
            while (!night.Planned) yield return null;
            night.StartRun();
        }
        while (night.CurrentPhase != NightPhase.Run) yield return null;
        var input = me.GetComponent<PlayerInputReader>();
        input.MoveOverride = Vector2.zero;
        input.GearTestInput = true;
        input.LookDegreesOverride = Vector2.zero;
        void Place(Vector3 position, Quaternion rotation)
        {
            me.Controller.Teleport(position, rotation);
            me.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(position, rotation, me.transform.localScale);
        }
        IEnumerator Swap()
        {
            input.MenuOverride = 2;
            yield return null;
            input.MenuOverride = -1;
            yield return new WaitForSecondsRealtime(.5f);
            Debug.Log($"BatCheck gear={me.Gear.Kind} near={night.Nearby(me).Kind} pos={me.transform.position} ready={me.ReadyForGear} fallen={me.Controller.IsFallen}");
        }
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = Vector3.up * 300;
        floor.transform.localScale = new Vector3(10,1,10);
        var pad = floor.transform.position + Vector3.up * 1.6f;
        var door = night.City.MeetingDoor;
        yield return new WaitForSecondsRealtime(1);
        if (host)
        {
            Place(door.TransformPoint(-1.03f,.05f,1.28f), Quaternion.LookRotation(-door.forward));
            yield return new WaitForSecondsRealtime(.7f);
            yield return Swap();
            if (me.Gear.Kind != WeaponKind.Bat) { Application.Quit(1); yield break; }
            Place(pad, Quaternion.identity);
            Debug.Log("BatCheck ready");
            while (NetworkPlayer.All.Count < 2) yield return null;
            yield return new WaitForSecondsRealtime(5);
            yield return Swap();
            Place(pad + Vector3.left * 4, Quaternion.identity);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.position = pad + Vector3.up * .22f + Vector3.forward * 1.45f;
            var body = cube.AddComponent<Rigidbody>();
            body.useGravity = false;
            bool sawSwing = false;
            while (NetworkPlayer.All.Count > 1)
            {
                foreach (var p in NetworkPlayer.All) if (!p.IsOwner && p.BatBusy) sawSwing = true;
                yield return null;
            }
            Place(pad, Quaternion.identity);
            yield return new WaitForSecondsRealtime(.6f);
            yield return Swap();
            bool ok = sawSwing && body.linearVelocity.x < -3 && me.Gear.Kind == WeaponKind.Bat &&
                night.Nearby(me).Kind == WeaponKind.None;
            Debug.Log($"BatCheck host pass={ok} swing={sawSwing} velocity={body.linearVelocity}");
            Application.Quit(ok ? 0 : 1);
        }
        else
        {
            var other = NetworkPlayer.All.Find(p => !p.IsOwner);
            bool joined = other && other.Gear.Kind == WeaponKind.Bat && me.ReadyForGear &&
                Vector3.Distance(me.transform.position, night.City.SpawnPoints[1].position) < 1f;
            Debug.Log($"BatCheck joined armed={other && other.Armed} position={me.transform.position} slot={night.City.SpawnPoints[1].position}");
            while (other && other.Armed) yield return null;
            while (other && Vector3.Distance(other.transform.position, pad) < 3f) yield return null;
            Place(pad, Quaternion.identity);
            yield return new WaitForSecondsRealtime(1);
            yield return Swap();
            yield return new WaitForSecondsRealtime(1);
            me.Controller.CameraRig.enabled = false;
            Camera.main.transform.LookAt(pad + Vector3.up * .22f + Vector3.forward * 1.45f);
            input.PunchOverride = true;
            input.GearAttackOverride = true;
            yield return null;
            input.GearAttackOverride = false;
            yield return new WaitForSecondsRealtime(.35f);
            bool drew = me.BatBusy;
            me.SteerBat(Vector2.left * 42);
            yield return new WaitForSecondsRealtime(.25f);
            input.PunchOverride = null;
            yield return new WaitForSecondsRealtime(.7f);
            bool ok = joined && drew && !me.BatBusy && me.Gear.Kind == WeaponKind.Bat;
            Debug.Log($"BatCheck guest pass={ok} drew={drew}");
            nm.Shutdown();
            yield return new WaitForSecondsRealtime(.6f);
            Application.Quit(ok ? 0 : 1);
        }
    }

    // Host and one guest who joins mid-run (-bars): the host empties a shelf before the guest arrives; the guest must see
    // it sold, be refused, then buy the special and something else. Each side checks what the other one carries.
    IEnumerator BarsCheck(bool host, NetworkManager nm)
    {
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity) yield return null;
        PedestrianNet.Calm = true;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        me.GetComponent<PlayerInputReader>().MoveOverride = Vector2.zero;
        void At(int venue)
        {
            var spot = night.City.Bars[venue].OrderPoint;
            var turn = Quaternion.LookRotation(-spot.forward);
            Vector3 at = spot.position + Vector3.up * .06f;
            me.Controller.Teleport(at, turn);
            me.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(at, turn, me.transform.localScale);
        }
        // The first two bars selling something you keep, one of a kind.
        (int bar, int slot) Find(int from)
        {
            for (int b = from; b < night.City.Bars.Count; b++)
                for (int s = 0; s < 2; s++)
                {
                    var g = BarGoods.Get(night.Concept(b).Goods[s]);
                    if (g.Kept && g.Single) return (b, s);
                }
            return (-1, 0);
        }
        bool ok = true;
        if (host)
        {
            while (!night.Planned) yield return null;
            night.StartRun();
            yield return new WaitForSecondsRealtime(1f);
        }
        while (night.CurrentPhase != NightPhase.Run || me.Cash == 0) yield return null;
        yield return new WaitForSecondsRealtime(1f);
        var first = Find(0); var second = Find(first.bar + 1);
        var mine = night.Concept(first.bar).Goods[first.slot]; var theirs = night.Concept(second.bar).Goods[second.slot];
        if (host)
        {
            me.Cash = 100;
            At(first.bar);
            yield return new WaitForSecondsRealtime(.8f);
            night.RequestGood(first.bar, first.slot);
            yield return new WaitForSecondsRealtime(.3f);
            ok &= me.Has(mine) && night.Sold(first.bar, first.slot) && me.Cash == 100 - BarGoods.Get(mine).Price;
            Debug.Log($"BarsCheck host bought {mine} ok={ok}");
            while (NetworkPlayer.All.Count < 2) yield return null;
            var guest = NetworkPlayer.All.Find(p => !p.IsOwner);
            while (guest.Cash == 0) yield return null;   // the late-join wallet comes first
            yield return new WaitForSecondsRealtime(1f);
            guest.Cash = 100;
            float until = Time.realtimeSinceStartup + 25f;
            while (!guest.Has(theirs) && Time.realtimeSinceStartup < until) yield return null;
            ok &= guest.Has(theirs) && night.Sold(second.bar, second.slot) && guest.Mix.Can(Drinks.Get(night.Concept(first.bar).Special).Move);
            Debug.Log($"BarsCheck host pass={ok} guest carries [{BarGoods.List(guest.Goods)}] cash={guest.Cash} move={guest.Mix.Move}");
            while (nm.ConnectedClientsIds.Count > 1) yield return null;
        }
        else
        {
            var other = NetworkPlayer.All.Find(p => !p.IsOwner);
            ok &= night.Sold(first.bar, first.slot) && other && other.Has(mine);
            bool late = ok;
            while (me.Cash != 100) yield return null;
            At(first.bar);
            yield return new WaitForSecondsRealtime(1.2f);
            night.RequestGood(first.bar, first.slot);
            yield return new WaitForSecondsRealtime(.6f);
            bool refused = me.Cash == 100 && !me.Has(mine);
            var special = night.Concept(first.bar).Special;
            int price = night.Price(special, first.bar, me.OwnerClientId, Mixer.Plain);
            night.RequestBuy(special, first.bar);
            yield return new WaitForSecondsRealtime(.8f);
            bool drank = me.Cash == 100 - price + BarConcept.Tip && me.Mix.Can(Drinks.Get(special).Move);
            int left = me.Cash;
            At(second.bar);
            yield return new WaitForSecondsRealtime(1.2f);
            night.RequestGood(second.bar, second.slot);
            yield return new WaitForSecondsRealtime(.8f);
            bool got = me.Has(theirs) && night.Sold(second.bar, second.slot) && me.Cash == left - BarGoods.Get(theirs).Price;
            ok &= refused && drank && got;
            Debug.Log($"BarsCheck guest pass={ok} lateJoin={late} refused={refused} drank={drank} got={got} cash={me.Cash} carries [{BarGoods.List(me.Goods)}]");
            yield return new WaitForSecondsRealtime(1f);
        }
        nm.Shutdown();
        yield return new WaitForSecondsRealtime(.6f);
        Application.Quit(ok ? 0 : 1);
    }

    // Host and one guest (-boxing): HP, block, a click punch, a perfect block on a real fighter and a knockout,
    // each checked on the machine that didn't do it.
    IEnumerator BoxingCheck(bool host, NetworkManager nm)
    {
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity) yield return null;
        PedestrianNet.Calm = true;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        if (host)
        {
            while (!night.Planned) yield return null;
            night.StartRun();
        }
        while (night.CurrentPhase != NightPhase.Run || NetworkPlayer.All.Count < 2 || !PedestrianSystem.Instance) yield return null;
        var other = NetworkPlayer.All.Find(p => !p.IsOwner);
        var input = me.GetComponent<PlayerInputReader>();
        var combat = me.GetComponent<PlayerCombat>();
        input.MoveOverride = Vector2.zero;
        input.LookDegreesOverride = Vector2.zero;
        input.PunchOverride = input.RightPunchOverride = input.CoverOverride = false;
        me.Controller.CameraRig.FirstPerson = true;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, 299.5f, 0f);
        floor.transform.localScale = new Vector3(30f, 1f, 30f);
        void Place(Vector3 at, float yaw)
        {
            var turn = Quaternion.Euler(0f, yaw, 0f);
            me.Controller.Teleport(at, turn);
            me.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(at, turn, me.transform.localScale);
        }
        yield return new WaitForSecondsRealtime(2f);
        PedestrianBody npc = null;
        foreach (var b in PedestrianSystem.Instance.Bodies)
            if (b && b.Combat != null && b.Id < 10000 && (!npc || b.Id < npc.Id)) npc = b;
        void Pin()
        {
            if (!npc.Busy) npc.Play(PedReaction.Watch, Vector3.zero, npc.transform.position + Vector3.back, 1, 60f, 60f);
            npc.transform.SetPositionAndRotation(new Vector3(6f, 300f, 1.3f), Quaternion.Euler(0f, 180f, 0f));
        }
        // Somebody else for the slide kick.
        PedestrianBody second = null;
        foreach (var b in PedestrianSystem.Instance.Bodies)
            if (b && b.Combat != null && b != npc && b.Id < 10000 && (!second || b.Id < second.Id)) second = b;
        void PinSecond()
        {
            if (!second.Busy) second.Play(PedReaction.Watch, Vector3.zero, second.transform.position + Vector3.back, 1, 60f, 60f);
            second.transform.SetPositionAndRotation(new Vector3(11f, 300f, -3f), Quaternion.Euler(0f, 180f, 0f));
        }
        Debug.Log($"BoxingCheck fighter={(npc ? npc.Id : -1)}");
        if (host)
        {
            Place(new Vector3(0f, 301.12f, 1.2f), 180f);
            bool hurt = false, cover = false, fist = false, bruised = false, stagger = false, swung = false, out_ = false, down = false, awake = false;
            float attackAt = 0f;
            bool grabbed = false, thrown = false, slid = false, kicked = false;
            // Once hit, the fighter may swing before we ask it to: follow the attack event, whoever started it.
            PedestrianNet.Played += (b, r) =>
            {
                if (b == second && slid && (r == PedReaction.Stagger || r == PedReaction.Down)) kicked = true;
                if (b != npc) return;
                Debug.Log($"BoxingCheck event {r} at {Time.time:0.00}");
                if (swung && r == PedReaction.Stagger) stagger = true;
                if (r == PedReaction.Counter) swung = true;
            };
            while (NetworkPlayer.All.Count > 1)
            {
                hurt |= Mathf.Approximately(other.Health, 80f);
                cover |= other.BothFistsUp;
                fist |= other.FistUp && !other.BothFistsUp;
                if (other.transform.position.x > 5f && other.transform.position.y > 290f && !swung)
                {
                    Pin();
                    bruised |= npc.ShownHealth < 0.99f;
                    if (bruised && attackAt == 0f) attackAt = Time.time + 2.5f;
                    if (attackAt > 0f && Time.time > attackAt) PedestrianNet.Instance.TryCounter(npc, other, GuardDirection.Left, true);
                }
                grabbed |= NetworkPlayer.HolderOf(me.transform) == other;
                thrown |= grabbed && combat.LastTakenImpulse > 6f;
                slid |= other.Controller.SlideKicking;
                // Only once the guest is up here: placed early, this one joins the first fight as a friend.
                if (other.transform.position.x > 9f && other.transform.position.y > 290f && !kicked) PinSecond();
                out_ |= other.KnockedOut;
                down |= other.KnockedOut && other.Controller.IsFallen;
                awake |= out_ && !other.KnockedOut && !other.Controller.IsFallen && Mathf.Approximately(other.Health, NetworkPlayer.WakeHealth);
                yield return null;
            }
            bool ok = hurt && cover && fist && bruised && swung && stagger && grabbed && thrown && slid && kicked && out_ && down && awake && Mathf.Approximately(me.Health, 100f);
            Debug.Log($"BoxingCheck host pass={ok} hurt={hurt} cover={cover} fist={fist} bruised={bruised} swung={swung} stagger={stagger} grabbed={grabbed} thrown={thrown} slid={slid} kicked={kicked} out={out_} down={down} awake={awake} own={me.Health:0}");
            Application.Quit(ok ? 0 : 1);
        }
        else
        {
            int hits = 0; var result = PlayerCombat.BlockResult.None;
            combat.Landed += (t, p, power, guarded, fin) => hits++;
            combat.Took += (r, damage, push) => result = r;
            Place(new Vector3(0f, 301.12f, 0f), 0f);
            yield return new WaitForSecondsRealtime(1.5f);
            me.TakeDamage(20f);
            yield return new WaitForSecondsRealtime(1f);
            bool hurt = Mathf.Approximately(me.Health, 80f);
            input.RightTapOverride = true;
            yield return new WaitForSecondsRealtime(1f);
            bool friend = hits > 0 && Mathf.Approximately(other.Health, 100f);
            input.CoverOverride = true;
            yield return new WaitForSecondsRealtime(1f);
            input.CoverOverride = false;
            Place(new Vector3(6f, 301.12f, 0f), 0f);
            float limit = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < limit) { Pin(); yield return null; }
            hits = 0;
            input.LeftTapOverride = true;
            limit = Time.realtimeSinceStartup + 0.5f;
            while (hits == 0 && Time.realtimeSinceStartup < limit) { Pin(); yield return null; }
            yield return new WaitForSecondsRealtime(0.5f);
            bool bruised = hits > 0 && npc.ShownHealth < 0.99f;
            result = PlayerCombat.BlockResult.None;
            limit = Time.realtimeSinceStartup + 8f;
            while (npc.Telegraph < 0.8f && Time.realtimeSinceStartup < limit) yield return null;
            input.CoverOverride = true;
            limit = Time.realtimeSinceStartup + 1f;
            while (result == PlayerCombat.BlockResult.None && Time.realtimeSinceStartup < limit) yield return null;
            bool parry = result == PlayerCombat.BlockResult.Parried;
            yield return new WaitForSecondsRealtime(0.5f);
            input.CoverOverride = false;
            // Grab the host (wherever the punch left them) and throw them to the right.
            Place(new Vector3(other.transform.position.x, 301.12f, other.transform.position.z - 1.3f), 0f);
            yield return new WaitForSecondsRealtime(1f);
            input.GrabOverride = true;
            limit = Time.realtimeSinceStartup + 2f;
            while (!me.Grappling && Time.realtimeSinceStartup < limit) yield return null;
            bool held = me.Grappling;
            Debug.Log($"BoxingCheck event grab held={held} target={(combat.GrabTarget ? combat.GrabTarget.name : "none")} gap={other.transform.position - me.transform.position:F2} hand={combat.FistWorld - me.transform.position:F2} fist={me.FistUp}");
            yield return new WaitForSecondsRealtime(0.3f);
            input.RightPunchOverride = true; input.RightTapOverride = true;
            for (int i = 0; i < 4; i++) { input.LookDegreesOverride = new Vector2(9f, 0f); yield return null; }
            input.LookDegreesOverride = Vector2.zero;
            yield return new WaitForSecondsRealtime(0.5f);
            bool threw = held && !me.Grappling && combat.LastMove == PlayerCombat.Move.Throw;
            input.RightPunchOverride = false;
            input.GrabOverride = false;
            // Slide into the second fighter.
            Place(new Vector3(11f, 301.12f, -8f), 0f);
            limit = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < limit) { PinSecond(); yield return null; }
            hits = 0;
            input.MoveOverride = Vector2.up; input.SprintOverride = true;
            limit = Time.realtimeSinceStartup + 0.45f;
            while (Time.realtimeSinceStartup < limit) { PinSecond(); yield return null; }
            input.DodgeOverride = true;
            yield return null;
            yield return null;
            input.DodgeOverride = false;
            yield return new WaitForSecondsRealtime(0.25f);
            input.MoveOverride = Vector2.zero; input.SprintOverride = false;
            yield return new WaitForSecondsRealtime(0.8f);
            bool slide = hits > 0 && combat.LastMove == PlayerCombat.Move.Slide;
            Place(new Vector3(-6f, 301.12f, 0f), 0f);
            yield return new WaitForSecondsRealtime(1f);
            me.TakeDamage(60f); me.TakeDamage(60f);
            yield return new WaitForSecondsRealtime(2f);
            bool ko = me.KnockedOut && me.Controller.IsFallen;
            limit = Time.realtimeSinceStartup + 16f;
            while ((me.KnockedOut || me.Controller.IsFallen) && Time.realtimeSinceStartup < limit) yield return null;
            yield return new WaitForSecondsRealtime(1f);
            bool awake = !me.KnockedOut && !me.Controller.IsFallen && Mathf.Approximately(me.Health, NetworkPlayer.WakeHealth);
            bool ok = hurt && friend && bruised && parry && threw && slide && ko && awake;
            Debug.Log($"BoxingCheck guest pass={ok} hurt={hurt} friend={friend} bruised={bruised} block={result} threw={threw} slide={slide} ko={ko} awake={awake} health={me.Health:0}");
            nm.Shutdown();
            yield return new WaitForSecondsRealtime(.6f);
            Application.Quit(ok ? 0 : 1);
        }
    }

    // Host and one guest (-brawl): a fighter charges the guest, knocks them out, takes their money, and the host gets
    // it back. The guest checks that it saw all of it from its own side.
    IEnumerator BrawlCheck(bool host, NetworkManager nm)
    {
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity) yield return null;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        if (host)
        {
            while (!night.Planned) yield return null;
            night.StartRun();
        }
        while (night.CurrentPhase != NightPhase.Run || NetworkPlayer.All.Count < 2 || !PedestrianSystem.Instance || !CityNavMesh.Ready) yield return null;
        var seen = new System.Collections.Generic.HashSet<PedReaction>();
        PedestrianBody npc = null;
        foreach (var b in PedestrianSystem.Instance.Bodies)
            if (b && b.Combat != null && b.Id < 10000 && (!npc || b.Id < npc.Id)) npc = b;
        PedestrianNet.Played += (b, r) => { if (b != npc) return; seen.Add(r); Debug.Log($"BrawlCheck event {r} at {Time.time:0.00} from {npc.transform.position} players {string.Join(" ", NetworkPlayer.All.ConvertAll(p => p.transform.position.ToString()))}"); };
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, 299.5f, 0f);
        floor.transform.localScale = new Vector3(160f, 1f, 160f);
        void Place(Vector3 at, float yaw)
        {
            var turn = Quaternion.Euler(0f, yaw, 0f);
            me.Controller.Teleport(at, turn);
            me.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(at, turn, me.transform.localScale);
        }
        // The host may still be sending the guest to its spawn point: move only once that has settled.
        yield return new WaitForSecondsRealtime(3f);
        Place(new Vector3(host ? 6f : 0f, 301.03f, 0f), 180f);
        yield return new WaitForSecondsRealtime(host ? 4f : 1f);
        float limit = Time.realtimeSinceStartup + 40f;
        if (host)
        {
            var guest = NetworkPlayer.All.Find(p => !p.IsOwner);
            while (guest.Cash == 0) yield return null;
            guest.Cash = 40;
            npc.transform.SetPositionAndRotation(new Vector3(0f, 300f, -5f), Quaternion.identity);
            npc.Combat.Provoke(guest.OwnerClientId, 0f, Time.time);
            PedestrianNet.Instance.SendCombatAction(npc, PedReaction.Pursue, guest.OwnerClientId, guest.transform.position);
            while (guest.Health > 99f && Time.realtimeSinceStartup < limit) yield return null;
            float hurt = guest.Health;
            // The guest finishes itself off (only the victim's owner reports damage).
            while (npc.Loot == 0 && Time.realtimeSinceStartup < limit) yield return null;
            int taken = npc.Loot, left = guest.Cash;
            // Pull them up long before they'd come round by themselves.
            bool out_ = guest.KnockedOut;
            Place(guest.transform.position + Vector3.right * 1.3f, 270f);
            var hands = me.GetComponent<PlayerInputReader>();
            hands.InteractOverride = true;
            float helping = Time.realtimeSinceStartup;
            while (guest.KnockedOut && Time.realtimeSinceStartup < helping + 5f) yield return null;
            helping = Time.realtimeSinceStartup - helping;
            hands.InteractOverride = false;
            yield return new WaitForSecondsRealtime(1f);
            while (npc.Hurt && Time.realtimeSinceStartup < limit) yield return null;
            Place(npc.transform.position + Vector3.up * 1.03f - npc.transform.forward * 1.1f, npc.transform.eulerAngles.y);
            yield return null;
            PedestrianNet.ReportHit(npc.Id, npc.transform.forward * 7f, PedHitKind.Punch, GuardDirection.Left);
            yield return new WaitForSecondsRealtime(.5f);
            bool ok = seen.Contains(PedReaction.Rush) && hurt < 99f && taken == 16 && left == 24 && guest.Cash == 40 && npc.Loot == 0 && out_ && helping < 2.5f && !guest.KnockedOut;
            Debug.Log($"BrawlCheck host pass={ok} helped up in {helping:0.0} s, charge took HP to {hurt:0} stolen={taken} left={left} returned={guest.Cash}");
            limit = Time.realtimeSinceStartup + 15f;
            while (NetworkPlayer.All.Count > 1 && Time.realtimeSinceStartup < limit) yield return null;
            Application.Quit(ok ? 0 : 1);
        }
        else
        {
            bool fell = false, broke = false, loot = false;
            float apart = 0f;
            int hits = 0;
            while (me.Health > 99f && Time.realtimeSinceStartup < limit) { fell |= me.Controller.IsFallen; yield return null; }
            while (!me.Controller.IsFallen && hits++ < 25) yield return null;
            fell |= me.Controller.IsFallen;
            me.TakeDamage(60f); me.TakeDamage(60f);
            while (!seen.Contains(PedReaction.Recover) && Time.realtimeSinceStartup < limit)
            {
                broke |= me.Cash == 24;
                loot |= npc.Loot == 16;
                if (npc.Panicking) apart = Mathf.Max(apart, Vector3.ProjectOnPlane(npc.transform.position - me.transform.position, Vector3.up).magnitude);
                yield return null;
            }
            yield return new WaitForSecondsRealtime(.5f);
            bool ok = fell && broke && loot && me.Cash == 40 && npc.Loot == 0 && apart > 5f && seen.Contains(PedReaction.Rush) &&
                seen.Contains(PedReaction.Frisk) && seen.Contains(PedReaction.Steal);
            Debug.Log($"BrawlCheck guest pass={ok} fell={fell} robbed={broke} sawLoot={loot} thiefRan={apart:0.0} cash={me.Cash} events={string.Join(",", seen)}");
            nm.Shutdown();
            yield return new WaitForSecondsRealtime(.6f);
            Application.Quit(ok ? 0 : 1);
        }
    }

    // Host and one guest (-drag). The guest is knocked out three times: helped up the first time, out cold after that.
    // The host drags them over a kerb sober and blackout drunk, they get up by themselves, and at last go in at home.
    // Without -nographics the host saves Logs/drag_*.png. With -core the host waits for the guest and switches Core Mode on:
    // the target counts both, a body pays what its owner would have earned walking in, and the target drops when they leave.
    IEnumerator DragCheck(bool host, NetworkManager nm)
    {
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity) yield return null;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        bool core = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-core") >= 0;
        if (host)
        {
            if (core)
            {
                while (NetworkPlayer.All.Count < 2) yield return null;
                yield return new WaitForSecondsRealtime(1f);
                int was = night.Night.Seed;
                night.SetCoreMode(true);
                while (night.Night.Seed == was || night.City.Seed != night.Night.Seed) yield return null;
                yield return new WaitForSecondsRealtime(1f);
            }
            // -seed N walks the same streets again.
            var args = System.Environment.GetCommandLineArgs();
            int s = System.Array.IndexOf(args, "-seed");
            if (s >= 0)
            {
                var state = (NetworkVariable<NightManager.NightInfo>)typeof(NightManager).GetField("_night", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(night);
                var n = night.Night; n.Seed = int.Parse(args[s + 1]); n.Theme = int.Parse(args[s + 2]); state.Value = n;
                while (night.City.Seed != n.Seed) yield return null;
                yield return new WaitForSecondsRealtime(1f);
            }
            while (!night.Planned) yield return null;
            night.StartRun();
        }
        while (night.CurrentPhase != NightPhase.Run || NetworkPlayer.All.Count < 2 || !CityNavMesh.Ready) yield return null;
        int bothGoal = night.MoneyGoal;
        bool agreed = CoreMode.On == core && (!core || night.Crew == 2 && bothGoal == 2 * NightManager.Target(night.Night.Quota));
        Debug.Log($"DragCheck {(agreed ? "ok  " : "FAIL")} core={CoreMode.On} crew={night.Crew} target=${bothGoal} menu={string.Join(",", BarConcept.At(night.Night.Seed, 0).Menu)}");
        void Slab(Vector3 at, Vector3 size)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.transform.position = at; c.transform.localScale = size;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.sharedMaterial && r.sharedMaterial.shader.name == "Universal Render Pipeline/Lit" && r.gameObject != c) { c.GetComponent<MeshRenderer>().sharedMaterial = r.sharedMaterial; break; }
        }
        Slab(new Vector3(0f, 299.5f, 0f), new Vector3(120f, 1f, 120f));
        Slab(new Vector3(0f, 300.075f, 8f), new Vector3(120f, .15f, 6f));   // a pavement across the way
        void Place(Vector3 at, float yaw)
        {
            var turn = Quaternion.Euler(0f, yaw, 0f);
            me.Controller.Teleport(at, turn);
            me.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(at, turn, me.transform.localScale);
        }
        var input = me.GetComponent<PlayerInputReader>();
        var drunk = me.GetComponent<DrunkPhysics>();
        void Walk(Vector3 way)
        {
            var yaw = me.Controller.CameraRig ? me.Controller.CameraRig.YawRotation : me.transform.rotation;
            var v = Quaternion.Inverse(yaw) * way;
            input.MoveOverride = new Vector2(v.x, v.z);
        }
        yield return new WaitForSecondsRealtime(3f);
        Place(new Vector3(host ? 1.2f : 0f, 301.03f, 0f), 0f);
        drunk.SetSobriety(1f);
        yield return new WaitForSecondsRealtime(1f);
        var home = FindFirstObjectByType<RunFinishTrigger>();
        Vector3 door = home.transform.TransformPoint(home.GetComponent<SphereCollider>().center), start = door;
        float edge = home.GetComponent<SphereCollider>().radius * home.transform.lossyScale.x;
        for (int a = 0; a < 360; a += 15)   // the same open spot on both machines
        {
            Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward, at = door + dir * (edge + 3.5f) + Vector3.down;
            if (!CityNavMesh.Sample(at, .5f, out var ground)) continue;
            Vector3 zone = new Vector3(door.x, ground.y + .75f, door.z) + dir * (edge * .7f);
            // Both ways: a sweep that starts inside a house passes out through its walls.
            Vector3 from = ground + Vector3.up * .75f, inner = new Vector3(door.x, from.y, door.z);
            if (Physics.SphereCast(from, .4f, -dir, out _, Vector3.Distance(from, zone), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            if (Physics.Linecast(inner, from, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            start = ground; break;
        }
        Debug.Log($"DragCheck home={door} edge={edge:0.0} start={start}");
        float limit = Time.realtimeSinceStartup + 95f;
        if (host)
        {
            var guest = NetworkPlayer.All.Find(p => !p.IsOwner);
            var rag = guest.GetComponentInChildren<CharacterRagdoll>();
            bool ok = agreed;
            void Expect(bool good, string what) { ok &= good; Debug.Log($"DragCheck {(good ? "ok  " : "FAIL")} {what}"); }
            Camera eye = null; RenderTexture rt = null;
            var view = FindFirstObjectByType<ThirdPersonCamera>();
            void Shot(string name, Vector3 from, bool eyes = false)
            {
                if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
                if (!eye) { eye = new GameObject("eye").AddComponent<Camera>(); eye.enabled = false; rt = new RenderTexture(1100, 700, 24); eye.targetTexture = rt; eye.fieldOfView = 50f; var l = new GameObject("sun").AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.2f; l.transform.rotation = Quaternion.Euler(50f, 30f, 0f); }
                Vector3 mid = (me.transform.position + rag.HipsPosition) * .5f;
                eye.transform.position = mid + from; eye.transform.LookAt(mid + Vector3.down * .3f);
                eye.fieldOfView = eyes ? 75f : 50f;
                if (eyes) eye.transform.SetPositionAndRotation(view.transform.position, view.transform.rotation);
                eye.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                RenderTexture.active = null;
                System.IO.File.WriteAllBytes($"Logs/drag_{name}.png", tex.EncodeToPNG());
                Destroy(tex);
            }
            foreach (var a in FindObjectsByType<Animator>(FindObjectsSortMode.None)) a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            IEnumerator Until(System.Func<bool> done, float most) { float end = Time.realtimeSinceStartup + most; while (!done() && Time.realtimeSinceStartup < end) yield return null; }

            // Down once: a friend can shake you awake.
            yield return Until(() => guest.KnockedOut, 15f);
            yield return new WaitForSecondsRealtime(1f);
            bool first = guest.KnockedOut && !guest.OutCold;
            Place(guest.transform.position + Vector3.right * 1.2f, 270f);
            input.InteractOverride = true;
            yield return Until(() => !guest.KnockedOut, 4f);
            input.InteractOverride = false;
            Expect(first && !guest.KnockedOut, $"first knockout: helped up {!guest.KnockedOut}");
            {
                // How it looks from here: worked up off the floor in one piece, no snaps, and standing where they are.
                var body = guest.GetComponentInChildren<Animator>();
                body.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var parts = new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot };
                var last = new Vector3[parts.Length];
                float fast = 0f, low = 9f, sees = 0f, until = Time.realtimeSinceStartup + 8f;
                bool primed = false;
                while (guest.Controller.IsFallen && Time.realtimeSinceStartup < until)
                {
                    yield return new WaitForEndOfFrame();
                    if (!rag.Rising) { primed = false; continue; }
                    sees += Time.deltaTime;
                    for (int i = 0; i < parts.Length; i++)
                    {
                        Vector3 p = body.GetBoneTransform(parts[i]).position;
                        if (primed) fast = Mathf.Max(fast, (p - last[i]).magnitude / Mathf.Max(Time.deltaTime, 1f / 60f));
                        last[i] = p;
                    }
                    low = Mathf.Min(low, last[0].y - 300f);
                    primed = true;
                }
                yield return new WaitForSecondsRealtime(.35f);
                float tall = body.GetBoneTransform(HumanBodyBones.Head).position.y - 300f;
                float apart = Vector3.ProjectOnPlane(body.GetBoneTransform(HumanBodyBones.Hips).position - guest.transform.position, Vector3.up).magnitude;
                Expect(sees > 1f && low < .4f && fast < 8f && tall > 1.1f && apart < .35f,
                    $"their get-up seen from here: {sees:0.0} s, from {low:0.00} m, fastest {fast:0.0} m/s, head {tall:0.00} m, {apart:0.00} m off their root");
            }

            // Down again: out cold. Nobody wakes you, but they can take you along.
            yield return Until(() => guest.KnockedOut, 15f);
            float since = Time.realtimeSinceStartup;
            yield return new WaitForSecondsRealtime(1.2f);
            Place(new Vector3(guest.transform.position.x + 1.1f, 301.03f, guest.transform.position.z), 0f);
            yield return new WaitForSecondsRealtime(.3f);
            input.InteractOverride = true;
            yield return new WaitForSecondsRealtime(2f);
            input.InteractOverride = false;
            Expect(guest.OutCold, "second knockout: out cold, shaking them does nothing");
            foreach (float sobriety in new[] { 1f, 0f })
            {
                drunk.SetSobriety(sobriety);
                if (view) view.FirstPerson = false;
                Vector3 from = guest.transform.position;
                input.GrabOverride = true;
                yield return Until(() => me.Dragging, 1.5f);
                bool got = me.Dragging;
                float apart = 0f, astray = 0f, reach = 0f, top = 0f, hitch = 0f; int drops = 0; bool held = got;
                for (float t = 0f, shot = 1.6f; t < 6.5f; t += Time.deltaTime)
                {
                    Walk(sobriety > 0f ? Vector3.forward : Vector3.back);
                    if (held && !me.Dragging) { drops++; input.GrabOverride = false; yield return null; input.GrabOverride = true; }
                    held = me.Dragging; hitch = Mathf.Max(hitch, Time.unscaledDeltaTime);
                    if (t > 1f) { float off = Vector3.ProjectOnPlane(rag.HipsPosition - guest.transform.position, Vector3.up).magnitude; apart = Mathf.Max(apart, off); if (off > 1.2f) astray += Time.deltaTime; top = Mathf.Max(top, me.Controller.Velocity.magnitude); }
                    if (me.DragPoint is Vector3 limb) reach = Mathf.Max(reach, Vector3.Distance(limb, me.transform.position));
                    if (t > shot) { Shot($"{(sobriety > 0f ? "sober" : "wasted")}_{shot:0}", new Vector3(3.4f, 1.6f, sobriety > 0f ? .6f : -.6f), shot > 4f); shot += 1.7f; if (shot > 4f && view) view.FirstPerson = true; }
                    yield return null;
                }
                input.MoveOverride = Vector2.zero;
                float moved = Vector3.ProjectOnPlane(guest.transform.position - from, Vector3.up).magnitude;
                Expect(got && moved > (sobriety > 0f ? 6f : 3.5f) && apart < 2.2f && astray < 1f && guest.KnockedOut,
                    $"dragged {(sobriety > 0f ? "sober" : "blackout drunk")}: {moved:0.0} m in 6.5 s, top {top:0.0} m/s, let go {drops}x, my copy of the body up to {apart:0.0} m off ({astray:0.0} s past 1.2 m), arm {reach:0.0} m, longest frame {hitch * 1000f:0} ms");
                input.GrabOverride = false;
                yield return new WaitForSecondsRealtime(.4f);
                Expect(!me.Dragging && me.Controller.Burden > .99f, "let go");
            }
            drunk.SetSobriety(1f);
            Place(new Vector3(guest.transform.position.x + 1.1f, 301.03f, guest.transform.position.z), 0f);
            yield return new WaitForSecondsRealtime(.3f);
            input.GrabOverride = true;
            yield return Until(() => Time.realtimeSinceStartup > since + NetworkPlayer.ColdSeconds - .6f, 30f);
            bool under = guest.KnockedOut && me.Dragging;
            yield return Until(() => !guest.KnockedOut, 6f);   // the guest presses jump once they may
            float outFor = Time.realtimeSinceStartup - since;
            yield return new WaitForSecondsRealtime(.4f);
            Expect(under && !guest.KnockedOut && !me.Dragging && outFor > NetworkPlayer.ColdSeconds - 1f, $"got up by themselves after {outFor:0} s, in tow until then {under}");
            input.GrabOverride = false;

            // In at the front door, unconscious.
            yield return Until(() => guest.KnockedOut && (guest.transform.position - start).sqrMagnitude < 25f, 15f);
            var ledger = (NetworkList<NightManager.DrinkRecord>)typeof(NightManager).GetField("_drinks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(night);
            ledger.Add(new NightManager.DrinkRecord { Client = guest.OwnerClientId, Bar = 900, Reward = 100 });
            yield return new WaitForSecondsRealtime(1.3f);
            Vector3 outward = Vector3.ProjectOnPlane(start - door, Vector3.up).normalized;
            Place(guest.transform.position - outward * 1.1f, Quaternion.LookRotation(-outward).eulerAngles.y);
            int bank = guest.Bank, tier = core ? Sloshed.Tier(guest.Controller.Drunkness.Drunk) : 0, due = Sloshed.Pay(100, tier);
            if (core) Expect(tier > 0 && night.Worth(guest) == due, $"the body is worth ${night.Worth(guest)} ({Sloshed.Name(tier)})");
            yield return new WaitForSecondsRealtime(.3f);
            input.GrabOverride = true;
            float began = Time.realtimeSinceStartup; bool shotDoor = false;
            float said = 0f;
            while (!night.IsHome(guest.OwnerClientId) && Time.realtimeSinceStartup < began + 14f)
            {
                if (Time.realtimeSinceStartup > said) { said = Time.realtimeSinceStartup + 1f; Debug.Log($"DragCheck host step seed={night.Night.Seed} theme={night.Night.Theme} me={me.transform.position} root={guest.transform.position} hips={rag.HipsPosition} head={rag.HeadPosition} limp={rag.Active} hand={me.DragPoint} burden={me.Controller.Burden:0.00} v={me.Controller.Velocity.magnitude:0.0}");
                    if (said < began + 1.5f || me.Controller.Burden < .3f)
                        foreach (var c in Physics.OverlapBox(guest.transform.position + Vector3.down * .5f, new Vector3(1.5f, .8f, 1.8f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                            if (!c.attachedRigidbody) Debug.Log($"DragCheck host near {c.name} ({c.GetType().Name}, in {(c.transform.parent ? c.transform.parent.name : "")}) {c.bounds.min}..{c.bounds.max}"); }
                Vector3 to = Vector3.ProjectOnPlane(door - me.transform.position, Vector3.up);
                Walk(to.magnitude > .5f ? to.normalized : -outward);
                if (!shotDoor && Time.realtimeSinceStartup > began + 1.5f) { shotDoor = true; Shot("home", outward * 3f + Vector3.up * 2f + Vector3.Cross(outward, Vector3.up) * 2.5f); }
                yield return null;
            }
            input.MoveOverride = Vector2.zero; input.GrabOverride = false;
            yield return new WaitForSecondsRealtime(.3f);
            Expect(night.IsHome(guest.OwnerClientId) && guest.HauledHome && guest.HomeTier == tier && guest.Bank - bank == due,
                $"dragged home in {Time.realtimeSinceStartup - began:0.0} s: home {night.IsHome(guest.OwnerClientId)}, hauled {guest.HauledHome}, paid ${guest.Bank - bank} of $100");
            limit = Time.realtimeSinceStartup + 12f;
            while (NetworkPlayer.All.Count > 1 && Time.realtimeSinceStartup < limit) yield return null;
            if (core)
            {
                yield return new WaitForSecondsRealtime(.3f);
                Expect(night.CurrentPhase != NightPhase.Run || night.Crew == 1 && night.MoneyGoal == bothGoal / 2, $"they left: crew {night.Crew}, target ${night.MoneyGoal}, {night.CurrentPhase}");
            }
            Debug.Log($"DragCheck host pass={ok}");
            Application.Quit(ok ? 0 : 1);
        }
        else
        {
            var other = NetworkPlayer.All.Find(p => !p.IsOwner);
            bool towed = false, stuck = false; float off = 0f, hitch = 0f;
            var rag = me.GetComponentInChildren<CharacterRagdoll>();
            void Out() { me.TakeDamage(60f); me.TakeDamage(60f); }
            yield return new WaitForSecondsRealtime(2f);
            Out();
            while (!me.KnockedOut && Time.realtimeSinceStartup < limit) yield return null;
            while ((me.KnockedOut || me.Controller.IsFallen) && Time.realtimeSinceStartup < limit) yield return null;
            yield return new WaitForSecondsRealtime(.5f);
            Out();
            while (!me.KnockedOut && Time.realtimeSinceStartup < limit) yield return null;
            while (me.KnockedOut && Time.realtimeSinceStartup < limit)
            {
                towed |= other.Dragging && other.DragVictim == me && me.DraggedBy == other && rag.Towed;
                if (towed) hitch = Mathf.Max(hitch, Time.unscaledDeltaTime);
                stuck |= !me.Controller.IsFallen || me.Controller.IsGettingUp;
                off = Mathf.Max(off, Vector3.ProjectOnPlane(rag.HipsPosition - me.transform.position, Vector3.up).magnitude);
                if (me.CanComeTo) input.JumpOverride = true;
                yield return null;
            }
            float woke = Time.realtimeSinceStartup;
            while (me.Controller.IsFallen && Time.realtimeSinceStartup < limit) yield return null;
            float up = Time.realtimeSinceStartup - woke;
            yield return new WaitForSecondsRealtime(.5f);
            Place(start + Vector3.up * 1.03f, 0f);
            yield return new WaitForSecondsRealtime(.6f);
            drunk.SetSobriety(.2f);   // walking in like this would have paid double
            Out();
            float said = 0f;
            while (!night.IsHome(me.OwnerClientId) && Time.realtimeSinceStartup < limit)
            {
                if (Time.realtimeSinceStartup > said) { said = Time.realtimeSinceStartup + 1f; Debug.Log($"DragCheck guest step root={me.transform.position} hips={rag.HipsPosition} head={rag.HeadPosition} limp={rag.Active} towed={rag.Towed} fallen={me.Controller.IsFallen} rag={me.Controller.FallRagdolls}"); }
                yield return null;
            }
            yield return new WaitForSecondsRealtime(.8f);
            bool ok = towed && !stuck && off < 1.7f && up < 6f && me.HauledHome && (core ? me.HomeTier > 0 : me.HomeTier == 0) && agreed;
            Debug.Log($"DragCheck guest pass={ok} towed={towed} gotUpEarly={stuck} bodyOff={off:0.0} upAfter={up:0.0} s hauled={me.HauledHome} tier={me.HomeTier} longestFrame={hitch * 1000f:0} ms");
            nm.Shutdown();
            yield return new WaitForSecondsRealtime(.6f);
            Application.Quit(ok ? 0 : 1);
        }
    }

    // Host and two guests (-drag2): both guests drag the host, a limb each. The host waits until both are here.
    IEnumerator DragTogetherCheck(bool host, NetworkManager nm)
    {
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity) yield return null;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        float limit = Time.realtimeSinceStartup + 60f;
        while (NetworkPlayer.All.Count < 3 && Time.realtimeSinceStartup < limit) yield return null;
        if (host) night.StartRun();
        while (night.CurrentPhase != NightPhase.Run && Time.realtimeSinceStartup < limit) yield return null;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, 299.5f, 0f);
        floor.transform.localScale = new Vector3(120f, 1f, 120f);
        yield return new WaitForSecondsRealtime(3f);
        var at = new Vector3(host ? 0f : me.OwnerClientId == 1 ? 1.2f : -1.2f, 301.03f, 0f);
        me.Controller.Teleport(at, Quaternion.identity);
        me.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(at, Quaternion.identity, me.transform.localScale);
        yield return new WaitForSecondsRealtime(1f);
        var victim = NetworkPlayer.All.Find(p => p.OwnerClientId == NetworkManager.ServerClientId);
        if (host) { me.TakeDamage(60f); me.TakeDamage(60f); }
        while (!victim.KnockedOut && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(1.3f);
        var input = me.GetComponent<PlayerInputReader>();
        Vector3 from = victim.transform.position;
        int both = 0, clash = 0, frames = 0; bool alive = true; float held = 0f;
        for (float t = 0f; t < 6.5f; t += Time.deltaTime)
        {
            if (!host)
            {
                input.GrabOverride = true;
                var yaw = me.Controller.CameraRig ? me.Controller.CameraRig.YawRotation : me.transform.rotation;
                var v = Quaternion.Inverse(yaw) * Vector3.forward;
                input.MoveOverride = t > .8f ? new Vector2(v.x, v.z) : Vector2.zero;
            }
            var hold = NetworkPlayer.All.FindAll(p => p.DragVictim == victim);
            if (hold.Count == 2) { both++; held += Time.deltaTime; }
            if (both > 0) frames++;   // from when both have hold: the machines start at different moments
            if (hold.Count == 2 && hold[0].DragPoint is Vector3 a && hold[1].DragPoint is Vector3 b && (a - b).sqrMagnitude < .0001f) clash++;
            alive &= victim.KnockedOut;
            yield return null;
        }
        input.MoveOverride = Vector2.zero; input.GrabOverride = false;
        float moved = Vector3.ProjectOnPlane(victim.transform.position - from, Vector3.up).magnitude;
        bool ok = both > frames * .9f && held > 4f && clash == 0 && alive && moved > held * 1.6f;
        Debug.Log($"DragTogetherCheck {(host ? "host" : "guest")} pass={ok} both held {100 * both / Mathf.Max(1, frames)}% of the time once on ({held:0.0} s), same limb {clash}x, moved {moved:0.0} m");
        yield return new WaitForSecondsRealtime(host ? 4f : 1.5f);
        nm.Shutdown();
        yield return new WaitForSecondsRealtime(.6f);
        Application.Quit(ok ? 0 : 1);
    }

    // Host and one guest (-house), about 40 s. The guest wakes up in the house, has the one drink, sees the garage repaired,
    // builds a plunger gun, pulls the host over with it, leaves the moose at the door and is pulled in out cold.
    IEnumerator HouseCheck(bool host, NetworkManager nm)
    {
        float limit = Time.realtimeSinceStartup + 75f;
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity || NetworkPlayer.All.Count < 2) yield return null;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        var input = me.GetComponent<PlayerInputReader>();
        PedestrianNet.Calm = true;
        input.MoveOverride = Vector2.zero; input.LookDegreesOverride = Vector2.zero;
        bool good = true; string role = host ? "host" : "guest";
        void Expect(bool ok, string what) { good &= ok; Debug.Log($"HouseCheck {role} {(ok ? "ok  " : "FAIL")} {what}"); }
        yield return new WaitForSecondsRealtime(1.5f);
        if (host) night.SetCoreMode(true);
        while ((!night.Core || night.House == null || night.City.Seed != night.Night.Seed) && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(1.5f);
        Expect(night.House != null && NetworkPlayer.All.TrueForAll(p => night.House.Contains(p.transform.position)), $"both in the house, moose bar {night.MooseBar}, seed {night.Night.Seed}");
        Expect((NetworkPlayer.All[0].transform.position - NetworkPlayer.All[1].transform.position).magnitude > 1f, "each on their own spot");
        void At(HouseSpot spot, Vector3 look) => me.Controller.Teleport(night.House.At(spot) + Vector3.up * 1.05f, Quaternion.LookRotation(look));

        var guest = NetworkPlayer.All.Find(p => p.OwnerClientId != NetworkManager.ServerClientId);
        var first = NetworkPlayer.All.Find(p => p.OwnerClientId == NetworkManager.ServerClientId);
        if (!host)
        {
            At(HouseSpot.Door, Vector3.back);
            yield return new WaitForSecondsRealtime(.6f);
            night.UseHouse(HouseSpot.Door);
            yield return new WaitForSecondsRealtime(.4f);
            Expect(night.CurrentPhase == NightPhase.Briefing, "a guest can't start the night");
            At(HouseSpot.Keg, Vector3.left);
            yield return new WaitForSecondsRealtime(.6f);
            night.UseHouse(HouseSpot.Keg); night.UseHouse(HouseSpot.Keg);
        }
        while (!guest.Pregamed && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(1f);
        Expect(guest.Pregamed && !first.Pregamed && guest.Controller.Drunkness.Drunk < .3f, $"one drink for the guest, drunk {guest.Controller.Drunkness.Drunk:0.00}");

        if (host)
        {
            // As after a good first night.
            var state = (NetworkVariable<NightManager.HouseState>)typeof(NightManager).GetField("_house", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(night);
            state.Value = new NightManager.HouseState { Fund = 200, Trophies = 1 };
            At(HouseSpot.Bench, Vector3.forward);
            yield return new WaitForSecondsRealtime(.6f);
            night.UseHouse(HouseSpot.Bench);
        }
        while (!night.HouseNow.Garage && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(.5f);
        Expect(night.HouseNow.Garage && night.HouseNow.Fund == 100, $"garage repaired for two, ${night.HouseNow.Fund} left");
        if (!host)
        {
            At(HouseSpot.Bench, Vector3.forward);
            yield return new WaitForSecondsRealtime(.6f);
            night.UseHouse(HouseSpot.Bench);
        }
        while (!guest.CarriesPlunger && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(.3f);
        Expect(guest.CarriesPlunger && !first.OwnsPlunger && night.HouseNow.Fund == 40, $"the guest has a plunger gun, ${night.HouseNow.Fund} left");
        if (host)
        {
            At(HouseSpot.Door, Vector3.back);
            yield return new WaitForSecondsRealtime(.6f);
            night.UseHouse(HouseSpot.Door);
        }
        while (night.CurrentPhase != NightPhase.Run && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(.8f);
        Expect(NetworkPlayer.All.TrueForAll(p => !night.House.Contains(p.transform.position)) && !night.HouseNow.Has((Trophy)1), "both in the city");

        // The guest pulls the host in, standing and then out cold.
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, 299.5f, 0f); floor.transform.localScale = new Vector3(60f, 1f, 60f);
        var stuck = new System.Collections.Generic.List<NetworkPlayer.Stuck>();
        guest.Plunged += w => stuck.Add(w);
        yield return new WaitForSecondsRealtime(.5f);
        me.Controller.Teleport(new Vector3(0f, 301.03f, host ? 9f : 0f), Quaternion.Euler(0f, host ? 180f : 0f, 0f));
        yield return new WaitForSecondsRealtime(1.2f);
        float Apart() => Vector3.ProjectOnPlane(first.transform.position - guest.transform.position, Vector3.up).magnitude;
        var plunge = typeof(NetworkPlayer).GetMethod("Plunge", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (!host) plunge.Invoke(me, new object[] { (first.transform.position - me.transform.position - Vector3.up * .3f).normalized });
        while (stuck.Count < 1 && Time.realtimeSinceStartup < limit) yield return null;
        Expect(guest.PlungerAim.HasValue, "the gun is up on this screen");
        yield return new WaitForSecondsRealtime(1.6f);
        Expect(stuck.Count == 1 && stuck[0] == NetworkPlayer.Stuck.Friend && Apart() < 3f, $"a standing friend from 9 m to {Apart():0.0} m");
        if (host)
        {
            me.Controller.Teleport(new Vector3(0f, 301.03f, 9f), Quaternion.Euler(0f, 180f, 0f));
            yield return new WaitForSecondsRealtime(.4f);
            me.TakeDamage(60f); me.TakeDamage(60f);
        }
        while (!first.KnockedOut && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(1.8f);
        float from = Apart();
        if (!host)
        {
            while (me.PlungeWait > 0f) yield return null;
            var body = first.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips).position;
            plunge.Invoke(me, new object[] { (body - me.transform.position - Vector3.up * .45f).normalized });
        }
        while (stuck.Count < 2 && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(1.6f);
        Expect(stuck.Count == 2 && stuck[1] == NetworkPlayer.Stuck.Friend && Apart() < from - 2.5f, $"out cold, slid from {from:0.0} m to {Apart():0.0} m ({string.Join(",", stuck)})");

        // Through the door like that, then the guest: the night ends and both are on their feet at home.
        if (host) { night.ServerPlayerReachedHome(me.OwnerClientId); yield return new WaitForSecondsRealtime(1f); night.ServerPlayerReachedHome(guest.OwnerClientId); }
        while (night.CurrentPhase == NightPhase.Run && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(1.2f);
        bool up = true;
        foreach (var p in NetworkPlayer.All)
        {
            var hips = p.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips).position;
            bool ok = night.House.Contains(p.transform.position) && !p.Controller.IsFallen && !p.KnockedOut && (hips - p.transform.position).magnitude < 1f;
            if (!ok) Debug.Log($"HouseCheck {role} player {p.OwnerClientId}: at {p.transform.position}, fallen {p.Controller.IsFallen}, out {p.KnockedOut}, hips {(hips - p.transform.position).magnitude:0.0} m off");
            up &= ok;
        }
        Expect(up, "both on their feet at home");
        if (host) { night.CompleteHome(); yield return new WaitForSecondsRealtime(.5f); night.StartNextNight(); }
        while (night.CurrentPhase != NightPhase.Briefing && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(1.5f);
        Expect(night.Night.Number == 1 && !guest.OwnsPlunger && !guest.Pregamed && night.HouseNow.Fund == 0 && night.HouseNow.Garage && night.HouseNow.Plunger, "crawl lost: money and gun gone, garage and recipe kept");
        Debug.Log($"HouseCheck {role} pass={good}");
        yield return new WaitForSecondsRealtime(host ? 3f : .5f);
        nm.Shutdown();
        yield return new WaitForSecondsRealtime(.6f);
        Application.Quit(good ? 0 : 1);
    }

    IEnumerator Run(bool host)
    {
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 25;
        yield return null;
        var nm = NetworkManager.Singleton;
        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", Port(), "127.0.0.1");
        NightManager.ThrowawayHouse = true;
        bool started = host ? nm.StartHost() : nm.StartClient();
        Debug.Log($"SpawnCheck started={started} host={host}");
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-bat")>=0)
        {
            yield return BatCheck(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-bars")>=0)
        {
            yield return BarsCheck(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-house")>=0)
        {
            yield return HouseCheck(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-drag2")>=0)
        {
            yield return DragTogetherCheck(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-drag")>=0)
        {
            yield return DragCheck(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-boxing")>=0)
        {
            yield return BoxingCheck(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-brawl")>=0)
        {
            yield return BrawlCheck(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-encounters")>=0)
        {
            yield return EncounterCheck(host,nm);
            yield break;
        }
        int last = 0;
        bool passed = true;
        for (int round = 0; round < 4; round++)
        {
            while (NetworkPlayer.All.Count != 4 || !NetworkPlayer.Local ||
                   !NightManager.Instance || !NightManager.Instance.City.HasCity ||
                   NightManager.Instance.City.Seed == last) yield return null;
            var night = NightManager.Instance;
            var city = night.City;
            last = city.Seed;
            yield return new WaitForSecondsRealtime(host ? 6 : 3);
            Physics.SyncTransforms();
            int mask = 0;
            foreach (var player in NetworkPlayer.All)
            {
                Vector3 p = player.transform.position;
                int slot = -1;
                for (int i = 0; i < city.SpawnPoints.Count; i++)
                {
                    Vector3 d = p - city.SpawnPoints[i].position;
                    if (Mathf.Abs(d.y) < .3f && new Vector2(d.x,d.z).magnitude < .25f) slot = i;
                }
                Debug.Log($"SpawnCheck owner={player.OwnerClientId} slot={slot} pos={p} local={player.IsOwner}");
                if (slot < 0) Debug.LogError($"SpawnCheck expected {city.SpawnPoints[(int)player.OwnerClientId % 4].position}");
                if (slot < 0 || host && night.ServerClaimSpawnPoint(player.OwnerClientId) != city.SpawnPoints[slot]) continue;
                bool clear = true;
                foreach (var col in Physics.OverlapCapsule(p-Vector3.up*.45f,p+Vector3.up*.45f,.33f,~0,QueryTriggerInteraction.Ignore))
                    if (!col.transform.IsChildOf(player.transform))
                    {
                        Debug.LogError($"SpawnCheck blocked by {col.name}");
                        clear = false;
                    }
                if (clear) mask |= 1 << slot;
            }
            Debug.Log($"SpawnCheck round={round} seed={last} theme={city.Theme.name} mask={mask}");
            // Same town on every screen: the buildings now, then cars and walkers at one shared moment.
            double solid = 0; int solids = 0;
            foreach (var col in city.CityRoot.GetComponentsInChildren<Collider>())
            {
                if (col.isTrigger || col.GetComponentInParent<PedestrianBody>() || col.attachedRigidbody) continue;
                var at = col.bounds.center; solids++;
                solid += at.x*1.7 + at.y*2.3 + at.z*3.1;
            }
            Debug.Log($"SameCity seed={last} solids={solids} sum={solid:F0}");
            double moment = System.Math.Floor(nm.ServerTime.Time/4)*4 + 4;
            while (nm.ServerTime.Time < moment) yield return null;
            var line = new System.Text.StringBuilder($"SameMoment seed={last} t={moment:F0} sky={WeatherSystem.Now}");
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name.StartsWith("Walker_") || t.name.StartsWith("TrafficCar_")) line.Append($"|{t.name},{t.position.x:F2},{t.position.z:F2}");
            Debug.Log(line);
            if (mask != 15) passed = false;
            if (host && round < 3)
            {
                var state = (NetworkVariable<NightManager.NightInfo>)typeof(NightManager)
                    .GetField("_night",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(night);
                var n = night.Night;
                n.Seed = 12345 + round;
                n.Theme = round;
                state.Value = n;
            }
        }
        Debug.Log(passed ? "SpawnCheck PASS" : "SpawnCheck FAILED");
        if (!host) yield return new WaitForSecondsRealtime(6);
        Application.Quit(passed ? 0 : 1);
    }
}
#endif
