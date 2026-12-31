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
    // the crew counts both, a body pays what its owner would have earned walking in, and the crew shrinks when they leave.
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
                var n = night.Night; n.Kind = NightKind.None; n.Goal = NightGoal.None; n.Seed = int.Parse(args[s + 1]); n.Theme = int.Parse(args[s + 2]); state.Value = n;
                while (night.City.Seed != n.Seed) yield return null;
                yield return new WaitForSecondsRealtime(1f);
            }
            while (!night.Planned) yield return null;
            night.DareOverride = Dare.Drag;
            night.StartRun();
        }
        while (night.CurrentPhase != NightPhase.Run || NetworkPlayer.All.Count < 2 || !CityNavMesh.Ready) yield return null;
        bool agreed = CoreMode.On == core && (!core || night.Crew == 2);
        Debug.Log($"DragCheck {(agreed ? "ok  " : "FAIL")} core={CoreMode.On} crew={night.Crew} menu={string.Join(",", BarConcept.At(night.Night.Seed, 0).Menu)}");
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
            if (core) Expect(me.Challenge.Done && Purse.Tonight(CapsFor.Dare) == Purse.ForDare, $"dared to: {Purse.Caps} caps");
            limit = Time.realtimeSinceStartup + 12f;
            while (NetworkPlayer.All.Count > 1 && Time.realtimeSinceStartup < limit) yield return null;
            if (core)
            {
                yield return new WaitForSecondsRealtime(.3f);
                Expect(night.CurrentPhase != NightPhase.Run || night.Crew == 1, $"they left: crew {night.Crew}, {night.CurrentPhase}");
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
        for (float t = 0f; t < 8f && !NetworkPlayer.All.TrueForAll(p => night.House.Contains(p.transform.position)); t += Time.unscaledDeltaTime) yield return null;   // the other one may still be building the city
        Expect(night.House != null && NetworkPlayer.All.TrueForAll(p => night.House.Contains(p.transform.position)), $"both in the house, trophy bar {night.TrophyBar}, seed {night.Night.Seed}");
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
        while (night.CurrentPhase != NightPhase.FirstBar && Time.realtimeSinceStartup < limit) yield return null;
        yield return new WaitForSecondsRealtime(1.2f);
        Expect(night.CurrentPhase == NightPhase.FirstBar && NetworkPlayer.All.TrueForAll(p => !night.OutsideFirstBar(p.transform.position)) &&
            (NetworkPlayer.All[0].transform.position - NetworkPlayer.All[1].transform.position).magnitude > .7f, "both in the first bar, each on their own spot");
        if (!host)   // whoever goes first starts it, guest or not; the other one can stay for a minute
        {
            var out_ = night.City.MeetingDoor;
            me.Controller.Teleport(out_.position + out_.forward * .8f + Vector3.up * .05f, out_.rotation);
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
        Expect(night.Night.Number == 2 && guest.OwnsPlunger && !guest.Pregamed && night.HouseNow.Fund == 40 && night.HouseNow.Garage && night.HouseNow.Plunger, $"next night: ${night.HouseNow.Fund}, gun, garage and recipe kept");
        Debug.Log($"HouseCheck {role} pass={good}");
        yield return new WaitForSecondsRealtime(host ? 3f : .5f);
        nm.Shutdown();
        yield return new WaitForSecondsRealtime(.6f);
        Application.Quit(good ? 0 : 1);
    }

    // The camera roll between machines (-photos), about 40 s, with made-up pictures since there's no graphics card here. A guest
    // started later with -late as well only looks at what it was sent when it joined.
    IEnumerator PhotosCheck(bool host, NetworkManager nm)
    {
        float limit = Time.realtimeSinceStartup + 90f;
        bool late = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-late") >= 0, good = true;
        string role = host ? "host" : late ? "late" : "guest";
        void Expect(bool ok, string what) { good &= ok; Debug.Log($"PhotosCheck {role} {(ok ? "ok  " : "FAIL")} {what}"); }
        CameraRoll.Blank = true;
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity || NetworkPlayer.All.Count < 2) yield return null;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        var input = me.GetComponent<PlayerInputReader>();
        PedestrianNet.Calm = true;
        input.MoveOverride = Vector2.zero; input.LookDegreesOverride = Vector2.zero;
        WaitForSecondsRealtime Wait(float s) => new(s);
        int Sum() { int sum = 17; foreach (var p in night.LastNight) { sum = sum * 31 + p.Info.Id; foreach (var b in p.Jpg) sum = unchecked(sum * 31 + b); } return sum; }
        if (!late)
        {
            yield return Wait(1.5f);
            if (host) night.SetCoreMode(true);
            while ((!night.Core || night.City.Seed != night.Night.Seed) && Time.realtimeSinceStartup < limit) yield return null;
            yield return Wait(host ? 5f : 1f);
            if (host) night.StartRun();
            while (night.CurrentPhase != NightPhase.Run && Time.realtimeSinceStartup < limit) yield return null;
            yield return Wait(3f);
            if (host) foreach (var p in NetworkPlayer.All) p.SetSobrietyRpc(.4f);   // drunk enough for it to be worth a picture
            yield return Wait(1f);
            me.Controller.Drunkness.ForceFall(me.transform.forward, true);   // flat on the pavement, both of us
            yield return Wait(6f);
            var roll = night.GetComponent<CameraRoll>();
            Expect(roll.Count >= 1, $"{roll.Count} pictures on this camera");
            if (host) { yield return Wait(1f); night.ServerSetPhase(NightPhase.Home); }
        }
        while (!night.RollReady && Time.realtimeSinceStartup < limit) yield return null;
        yield return Wait(late ? 1f : 2.5f);
        int mine = 0, theirs = 0;
        foreach (var p in night.LastNight) if (p.Info.Client == NetworkManager.ServerClientId) mine++; else theirs++;
        Expect(night.RollReady && mine > 0 && theirs > 0 && night.Fridge.Count >= 1, $"{mine} of the host's and {theirs} of the guest's arrived, {night.Fridge.Count} on the fridge, sum {Sum()}");
        if (!late)
        {
            Photo other = null;
            foreach (var p in night.LastNight) if (!night.OnFridge(p) && (other == null || p.Info.Id < other.Info.Id)) other = p;
            Expect(other != null, "one that isn't up yet");
            if (!host && other != null) night.PinPhoto(other);
            for (float t = 0f; t < 6f && other != null && !night.OnFridge(other); t += Time.unscaledDeltaTime) yield return null;
            yield return Wait(.6f);
            Expect(other != null && night.OnFridge(other) && night.Fridge.Count == 1, $"the guest's pick is up here too, in place of the best one: {night.Fridge.Count} from tonight");
        }
        Debug.Log($"PhotosCheck {role} pass={good}");
        // Somebody may still be on their way in.
        yield return Wait(host ? 22f : late ? .5f : 20f);
        nm.Shutdown();
        yield return Wait(.6f);
        Application.Quit(good ? 0 : 1);
    }

    // Core Mode: what the guest wears on both machines, dares that stay secret until they're done, caps to the right person. About
    // 25 s. A third one started with -late as well only checks what it can see of the others.
    IEnumerator CapsCheck(bool host, NetworkManager nm)
    {
        float limit = Time.realtimeSinceStartup + 70f;
        bool late = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-late") >= 0, good = true;
        string role = host ? "host" : late ? "late" : "guest";
        void Expect(bool ok, string what) { good &= ok; Debug.Log($"CapsCheck {role} {(ok ? "ok  " : "FAIL")} {what}"); }
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity || NetworkPlayer.All.Count < (late ? 3 : 2)) yield return null;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        var input = me.GetComponent<PlayerInputReader>();
        PedestrianNet.Calm = true; TrafficSystem.Harmless = true;
        input.MoveOverride = Vector2.zero; input.LookDegreesOverride = Vector2.zero;
        WaitForSecondsRealtime Wait(float s) => new(s);
        ulong hostId = NetworkManager.ServerClientId;
        var first = NetworkPlayer.All.Find(p => p.OwnerClientId == hostId);
        var worn = new Outfit { Feet = Ware.MoonBoots, Back = Ware.KegPack, Hat = Ware.Viking, Face = Ware.EyePatch, Colour = Ware.Gold };
        if (late)
        {
            yield return Wait(2f);
            var them = NetworkPlayer.All.Find(p => p.Shown.Equals(worn));
            Expect(them != null && them.GetComponent<GearView>() != null, "somebody here wears the lot");
            Expect(NetworkPlayer.All.TrueForAll(p => p.IsOwner || p.Challenge.Kind == Dare.None), "I can't read anybody's dare");
            Expect(me.Challenge.Kind != Dare.None && Purse.Caps == 0, $"mine: {Dares.Text(me.Challenge, night)}");
            Debug.Log($"CapsCheck {role} pass={good}");
            yield return Wait(.5f);
            nm.Shutdown(); yield return Wait(.6f); Application.Quit(good ? 0 : 1);
            yield break;
        }
        var guest = NetworkPlayer.All.Find(p => p.OwnerClientId != hostId);
        yield return Wait(1.5f);
        if (host) night.SetCoreMode(true);
        while ((!night.Core || night.City.Seed != night.Night.Seed) && Time.realtimeSinceStartup < limit) yield return null;
        if (!host) me.PutOn(worn);
        yield return Wait(host ? 5f : 1f);
        Expect(guest.Shown.Equals(worn) && guest.GetComponent<GearView>() != null && !first.Wears(Ware.MoonBoots), "the guest is dressed up here too");
        var told = new System.Collections.Generic.List<string>();
        night.DareDone += (id, what) => told.Add($"{(id == hostId ? "host" : "guest")}: {what}");
        if (host) { night.DareOverride = Dare.Friend; night.StartRun(); }
        while (night.CurrentPhase != NightPhase.Run && Time.realtimeSinceStartup < limit) yield return null;
        yield return Wait(1.5f);
        Expect(me.Challenge.Kind == Dare.Friend && !me.Challenge.Done && (host || first.Challenge.Kind == Dare.None), $"my dare: {Dares.Text(me.Challenge, night)}; the other one's is none of my business");

        // Somewhere flat, face to face. The guest floors the host, then the other way round.
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, 299.5f, 0f); floor.transform.localScale = new Vector3(60f, 1f, 60f);
        yield return Wait(.3f);
        me.Controller.Teleport(new Vector3(0f, 301.03f, host ? 3f : 0f), Quaternion.LookRotation(host ? Vector3.back : Vector3.forward));
        yield return Wait(host ? 2f : 2.5f);
        if (!host) { first.BlameRpc(); first.ReceiveHitRpc(Vector3.forward * 14f, true); }
        yield return Wait(1.5f);
        Expect(told.Count == 1 && told[0].StartsWith("guest") && Purse.Caps == (host ? 0 : Purse.ForDare), $"{string.Join(", ", told)}; {Purse.Caps} caps here");
        yield return Wait(4f);
        if (host) { guest.BlameRpc(); guest.ReceiveHitRpc(Vector3.back * 14f, true); }
        yield return Wait(host ? 1.5f : 2f);
        Expect(told.Count == 2 && told[1].StartsWith("host") && Purse.Caps == Purse.ForDare && me.Challenge.Done, $"{string.Join(", ", told)}; {Purse.Caps} caps here");

        // The keg pack, as the host sees it.
        yield return Wait(host ? 4f : 4.5f);
        float top = 0f;
        if (!host) { input.HoldJumpOverride = true; input.JumpOverride = true; yield return Wait(.45f); input.JumpOverride = true; }
        for (float t = 0f; t < 2.5f; t += Time.unscaledDeltaTime) { top = Mathf.Max(top, guest.transform.position.y - 301f); yield return null; }
        input.HoldJumpOverride = false;
        Expect(top > 2.2f, $"the guest took off: {top:0.0} m up");
        // Home: the haul in caps, to whoever carried it.
        if (host)
        {
            var list = (NetworkList<NightManager.DrinkRecord>)typeof(NightManager).GetField("_drinks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(night);
            list.Add(new NightManager.DrinkRecord { Client = guest.OwnerClientId, Bar = 0, Reward = 120 });
            night.ServerPlayerReachedHome(guest.OwnerClientId);
        }
        yield return Wait(1f);
        int haul = night.Earnings(guest.OwnerClientId) / Purse.DollarsPerCap;
        Expect(haul >= 12 && Purse.Caps == Purse.ForDare + (host ? 0 : haul), $"guest home with ${night.Earnings(guest.OwnerClientId)}: {Purse.Caps} caps here");
        Debug.Log($"CapsCheck {role} pass={good}");
        // Somebody may still be on their way in.
        yield return Wait(host ? 26f : 24f);
        nm.Shutdown();
        yield return Wait(.6f);
        Application.Quit(good ? 0 : 1);
    }

    // Host alone, about 50 s: a new city every few frames or so, often in the middle of the last one's NavMesh bake.
    IEnumerator RerollCheck(NetworkManager nm)
    {
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity) yield return null;
        var night = NightManager.Instance;
        yield return new WaitForSecondsRealtime(1f);
        night.SetCoreMode(true);
        yield return new WaitForSecondsRealtime(1f);
        float end = Time.realtimeSinceStartup + 45f;
        int cities = 0, during = 0;
        while (Time.realtimeSinceStartup < end)
        {
            if (!CityNavMesh.Ready) during++;
            night.ServerNextCity(); cities++;
            float wait = Time.realtimeSinceStartup + Random.Range(0f, .22f);
            do yield return null; while (Time.realtimeSinceStartup < wait);
        }
        for (float t = 0f; t < 10f && !CityNavMesh.Ready; t += Time.unscaledDeltaTime) yield return null;
        Debug.Log($"RerollCheck host pass={CityNavMesh.Ready && during > 3} {cities} cities, {during} of them during a bake");
        nm.Shutdown();
        yield return new WaitForSecondsRealtime(.6f);
        Application.Quit(0);
    }

    // Core Mode in Brooklyn: the same three cards on both machines, the goose in a guest's arms, and every new tool used by the
    // guest on the host. About 60 s. None of it may cost the host health.
    IEnumerator CitiesCheck(bool host, NetworkManager nm)
    {
        float limit = Time.realtimeSinceStartup + 100f;
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity || NetworkPlayer.All.Count < 2) yield return null;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        var input = me.GetComponent<PlayerInputReader>();
        PedestrianNet.Calm = true;
        input.MoveOverride = Vector2.zero; input.LookDegreesOverride = Vector2.zero;
        bool good = true; string role = host ? "host" : "guest";
        void Expect(bool ok, string what) { good &= ok; Debug.Log($"CitiesCheck {role} {(ok ? "ok  " : "FAIL")} {what}"); }
        WaitForSecondsRealtime Wait(float s) => new(s);
        static Vector3 Level(Vector3 v) { v.y = 0f; return v; }
        void Stand(Vector3 at, Vector3 look) { me.Controller.Teleport(at, Quaternion.LookRotation(Level(look) + Vector3.forward * .001f)); if (me.Controller.CameraRig) me.Controller.CameraRig.Snap(); }
        yield return Wait(1f);
        if (me.Controller.CameraRig) me.Controller.CameraRig.FirstPerson = true;
        if (host)
        {
            night.SetCoreMode(true);
            yield return Wait(.5f);
            for (int i = 0; i < 3 && night.Night.Twist == Twist.None; i++) night.ServerNextCity();
            // A stormy Brooklyn, whichever card it was.
            var v = (NetworkVariable<NightManager.NightInfo>)typeof(NightManager).GetField("_night", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(night);
            var n = v.Value; n.Kind = NightKind.None; n.Goal = NightGoal.None;
            for (int i = 0; i < night.City.ThemeCount; i++) if (night.City.GetTheme(i).displayName == "Brooklyn") n.Theme = i;
            n.Twist = Twist.Storm; n.Seed = 4711 + 7919;
            v.Value = n;
        }
        while ((!night.Core || night.Night.Twist != Twist.Storm || night.City.Seed != night.Night.Seed || night.LootSpotsNow.Count == 0) && Time.realtimeSinceStartup < limit) yield return null;
        var guest = NetworkPlayer.All.Find(p => p.OwnerClientId != NetworkManager.ServerClientId);
        var first = NetworkPlayer.All.Find(p => p.OwnerClientId == NetworkManager.ServerClientId);
        IEnumerator Stage(int n) { if (host) guest.Cash = 9000 + n; while (guest.Cash != 9000 + n && Time.realtimeSinceStartup < limit) yield return null; }
        yield return Wait(host ? 6f : 1f);
        var o = night.Offers;
        Expect(o.Count == 3 && Twists.Now == Twist.Storm && night.TonightsTrophy == Trophy.Goose && night.GooseHome != null, $"cards {o.A.Theme}/{o.A.Seed}/{o.A.Twist} {o.B.Theme}/{o.B.Seed}/{o.B.Twist} {o.C.Theme}/{o.C.Seed}/{o.C.Twist}");
        if (host) night.StartRun();
        while (night.CurrentPhase != NightPhase.Run && Time.realtimeSinceStartup < limit) yield return null;
        yield return Wait(1f);

        // A flat place above town. The goose comes too, and the guest takes it.
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, 299.5f, 0f); floor.transform.localScale = new Vector3(60f, 1f, 60f);
        yield return Wait(.3f);
        Stand(new Vector3(0f, 301.03f, host ? 14f : 0f), host ? Vector3.back : Vector3.forward);
        yield return Wait(1f);
        var goose = GrabbableProp.All.Find(p => p && p.Kind == PropKind.Goose);
        Expect(goose != null, "a goose here too");
        if (goose != null)
        {
            if (host) { goose.Body.linearVelocity = Vector3.zero; goose.Body.position = goose.transform.position = new Vector3(0f, 300.05f, 1.3f); }
            yield return Wait(.3f);
            if (!host) goose.RequestGrabRpc();
            for (float t = 0f; t < 5f && goose.HolderId != guest.OwnerClientId; t += Time.unscaledDeltaTime) yield return null;
            Expect(goose.Taken && goose.HolderId == guest.OwnerClientId && goose.IsOwner == !host, "in the guest's hands");
            yield return Wait(1f);
            if (host)
            {
                night.ServerTrophyHome(goose);
            }
            for (float t = 0f; t < 5f && !night.HouseNow.Has(Trophy.Goose); t += Time.unscaledDeltaTime) yield return null;
            Expect(night.HouseNow.Has(Trophy.Goose), "and home");
        }

        // One tool after the other.
        IEnumerator Press() { input.CoverOverride = true; yield return Wait(.15f); input.CoverOverride = false; yield return Wait(.1f); }
        int used = 0; guest.FindUsed += _ => used++;
        float health = first.Health;
        IEnumerator Ready(int stage, Loot item, float apart, float sobriety)
        {
            while ((first.Controller.IsFallen || first.Controller.IsGettingUp) && Time.realtimeSinceStartup < limit) yield return null;
            if (host) { guest.ServerLoseKit(); guest.ServerTake(item); me.SetSobrietyRpc(sobriety); }
            Stand(new Vector3(0f, 301.03f, host ? apart : 0f), host ? Vector3.back : Vector3.forward);
            yield return Wait(2f);   // nobody falls again right after getting up
            yield return Stage(stage);
            yield return Wait(.3f);
            if (!host) yield return Press();
        }
        bool down = false;
        IEnumerator Watch(float seconds) { down = false; for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) { down |= first.Controller.IsFallen; yield return null; } }
        yield return Ready(1, Loot.Finger, 1.8f, 1f);
        yield return Watch(1.8f);
        float far = Level(first.transform.position - guest.transform.position).magnitude;
        Expect(used == 1 && down && far > 3f && first.Health >= health, $"slapped: down {down}, {far:0.0} m away, health {first.Health:0}");
        yield return Ready(2, Loot.Horn, 5f, .05f);
        yield return Watch(1.5f);
        Expect(used == 2 && down && first.Health >= health, $"air horn and a wasted friend: down {down}, health {first.Health:0}");
        yield return Ready(3, Loot.Extinguisher, 3f, 1f);
        float white = 0f, from = guest.transform.position.z;
        for (float t = 0f; t < 1.4f; t += Time.unscaledDeltaTime) { white = Mathf.Max(white, me.Blinded); yield return null; }
        Expect(used == 3 && (host ? white > .9f : white == 0f) && first.Health >= health, $"foam: white {white:0.0} on this screen, used {used}, health {first.Health:0}, the guest slid to {guest.transform.position.z:0.0}");

        // The cab: the host stands in the road, the guest on the pavement asks for it. Ordinary cars do hurt, so not those.
        TrafficSystem.Harmless = true;
        var layout = PedestrianSystem.Instance.Layout;
        Vector3 walk = night.City.MeetingDoor.position + night.City.MeetingDoor.forward * 2f;
        bool planned = WildCab.Plan(layout, walk, out var drive);
        Vector3 road = layout.World(drive.AlongZ ? new Vector3(drive.Line, 0f, drive.Target) : new Vector3(drive.Target, 0f, drive.Line));
        if (host) { guest.ServerLoseKit(); guest.ServerTake(Loot.Whistle); }
        Stand((host ? road : walk) + Vector3.up * 1.1f, host ? walk - road : road - walk);
        yield return Wait(1f);
        yield return Stage(4);
        yield return Wait(.3f);
        if (!host) typeof(NetworkPlayer).GetMethod("HailRpc", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(me, new object[] { road });
        int cabs = 0; down = false; Vector3 at = default;
        for (float t = 0f; t < 6f; t += Time.unscaledDeltaTime) { cabs = Mathf.Max(cabs, WildCab.Count); down |= first.Controller.IsFallen; yield return null; }
        Expect(planned && used == 4 && cabs == 1 && down && first.Health >= health, $"one cab on this screen, host down {down}, health {first.Health:0}");
        Debug.Log($"CitiesCheck {role} pass={good}");
        yield return Wait(host ? 3f : .5f);
        nm.Shutdown();
        yield return Wait(.6f);
        Application.Quit(good ? 0 : 1);
    }

    // Core Mode in The Village: the statue as two machines see it, and what the finds do to a friend. About 50 s.
    // The host leads through the stages with the guest's cash, which is replicated anyway.
    IEnumerator StatueCheck(bool host, NetworkManager nm)
    {
        float limit = Time.realtimeSinceStartup + 100f;
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity || NetworkPlayer.All.Count < 2) yield return null;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        var input = me.GetComponent<PlayerInputReader>();
        PedestrianNet.Calm = true;
        input.MoveOverride = Vector2.zero; input.LookDegreesOverride = Vector2.zero;
        bool good = true; string role = host ? "host" : "guest";
        void Expect(bool ok, string what) { good &= ok; Debug.Log($"StatueCheck {role} {(ok ? "ok  " : "FAIL")} {what}"); }
        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        NetworkVariable<T> Var<T>(string field) => (NetworkVariable<T>)typeof(NightManager).GetField(field, Hidden).GetValue(night);
        static Vector3 Level(Vector3 v) { v.y = 0f; return v; }
        void Stand(Vector3 at, Vector3 look) { me.Controller.Teleport(at, Quaternion.LookRotation(Level(look) + Vector3.forward * .001f)); if (me.Controller.CameraRig) me.Controller.CameraRig.Snap(); }
        WaitForSecondsRealtime Wait(float s) => new(s);
        yield return Wait(1f);
        if (me.Controller.CameraRig) me.Controller.CameraRig.FirstPerson = true;
        me.NoBlinking = true;
        if (host)
        {
            night.SetCoreMode(true);
            yield return Wait(.5f);
            var n = night.Night; n.Kind = NightKind.None; n.Goal = NightGoal.None;
            for (int i = 0; i < night.City.ThemeCount; i++) if (LootTable.IsVillage(night.City.GetTheme(i))) n.Theme = i;
            n.Seed++;
            Var<NightManager.NightInfo>("_night").Value = n;
        }
        while ((!night.Core || !LootTable.IsVillage(night.Theme) || night.City.Seed != night.Night.Seed || night.HunterBody == null || night.LootSpotsNow.Count == 0) && Time.realtimeSinceStartup < limit) yield return null;
        var guest = NetworkPlayer.All.Find(p => p.OwnerClientId != NetworkManager.ServerClientId);
        var first = NetworkPlayer.All.Find(p => p.OwnerClientId == NetworkManager.ServerClientId);
        IEnumerator Stage(int n) { if (host) guest.Cash = 9000 + n; while (guest.Cash != 9000 + n && Time.realtimeSinceStartup < limit) yield return null; }
        yield return Wait(host ? 6f : 1f);   // the guest may still be building the city
        var hunter = night.Hunter;
        Expect(hunter.Mode == HunterMode.Plinth && (night.HunterBody.Position - hunter.Position).magnitude < .01f && night.LootSpotsNow.Count >= 6, $"statue on its plinth, {night.LootSpotsNow.Count} places to search");
        if (host) { night.HunterWakesOverride = 9999f; night.StartRun(); }
        while (night.CurrentPhase != NightPhase.Run && Time.realtimeSinceStartup < limit) yield return null;
        yield return Wait(.8f);

        // The host picks a straight line. The statue at the far end, both players at the near one, the host with a stone head on.
        Vector3 a = default, b = default;
        if (host)
        {
            bool lane = false;
            for (float r = 0f; r < 40f && !lane; r += 2.5f)
                for (int i = 0; i < 144 && !lane; i++)
                    lane = CityNavMesh.Sample(night.City.MeetingDoor.position + Quaternion.Euler(0f, i / 12 * 30f, 0f) * Vector3.forward * r, 1f, out a) &&
                        CityNavMesh.Sample(a + Quaternion.Euler(0f, i % 12 * 30f, 0f) * Vector3.forward * 14f, .5f, out b) &&
                        !UnityEngine.AI.NavMesh.Raycast(a, b, out _, UnityEngine.AI.NavMesh.AllAreas) && NetworkPlayer.Clear(a + Vector3.up * 1.6f, b + Vector3.up * 1.6f);
            Expect(lane, "a clear 14 m");
            me.ServerTake(Loot.StatueHead);
            Stand(a + Vector3.up * 1.05f - (b - a).normalized * 1.2f, a - b);
            night.HunterWatchedOverride = true;
            var s = night.Hunter; s.Mode = HunterMode.Loose; s.Position = b; Var<NightManager.HunterState>("_hunter").Value = s;
            yield return Wait(1f);
        }
        yield return Stage(1);
        if (!host) Stand(first.transform.position + Level(night.Hunter.Position - first.transform.position).normalized * 1.2f, night.Hunter.Position - first.transform.position);
        yield return Wait(1.2f);
        if (host) night.HunterWatchedOverride = null;
        yield return Wait(.3f);
        Vector3 was = night.Hunter.Position;
        yield return Wait(1.5f);
        Expect(guest.SeesHunter && first.Disguised && (night.Hunter.Position - was).magnitude < .05f, $"the guest watches it: moved {(night.Hunter.Position - was).magnitude:0.00} m");
        yield return Stage(2);
        was = night.Hunter.Position;
        if (!host) Stand(me.transform.position, me.transform.position - night.Hunter.Position);
        yield return Wait(1.8f);
        Expect((night.Hunter.Position - was).magnitude > 2f && (night.HunterBody.Position - night.Hunter.Position).magnitude < .6f, $"back turned: it came {(night.Hunter.Position - was).magnitude:0.0} m");
        while (!guest.KnockedOut && Time.realtimeSinceStartup < limit) yield return null;
        if (host) night.HunterWatchedOverride = false;   // the host may end up looking at it, which would stop it
        yield return Wait(.4f);
        Expect(night.Hunter.Mode == HunterMode.Dragging && !first.KnockedOut, "it took the guest, not the one with the stone head");
        Vector3 fell = guest.transform.position;
        yield return Wait(6f);
        var hips = guest.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips).position;
        Expect(Level(guest.transform.position - fell).magnitude > 3f && Level(hips - guest.transform.position).magnitude < 1.5f, $"dragged {Level(guest.transform.position - fell).magnitude:0.0} m, body {Level(hips - guest.transform.position).magnitude:0.0} m from the player on this screen");
        yield return Stage(3);
        if (host)
        {
            night.HearNoise(me.transform.position);
            night.FlashHunter(night.Hunter.Position + Vector3.up * 1.5f - Vector3.forward * .2f, Vector3.forward);
            Expect(night.Hunter.Mode == HunterMode.Resting, "a flash makes it let go");
            night.HunterWatchedOverride = true;
            me.ServerWear(Loot.None);
            me.ServerTake(Loot.Leash);
        }
        while ((guest.KnockedOut || guest.Controller.IsFallen || guest.Controller.IsGettingUp) && Time.realtimeSinceStartup < limit) yield return null;
        yield return Wait(.8f);

        // On the pad: a leash, a flash, a dropped thing.
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, 299.5f, 0f); floor.transform.localScale = new Vector3(60f, 1f, 60f);
        yield return Wait(.3f);
        Stand(new Vector3(0f, 301.03f, host ? 0f : 3.6f), host ? Vector3.forward : Vector3.back);
        yield return Wait(1.2f);
        float Apart() => Level(first.transform.position - guest.transform.position).magnitude;
        IEnumerator Press() { input.CoverOverride = true; yield return Wait(.15f); input.CoverOverride = false; yield return Wait(.1f); }
        if (host) yield return Press(); else yield return Wait(.25f);
        yield return Wait(.6f);
        Expect(first.Leashed == guest, "the host has the guest on the leash");
        float from = Apart();
        yield return Stage(4);
        if (host) yield return Press();
        yield return Wait(1.6f);
        Expect(Apart() < from - 1f, $"yanked from {from:0.0} to {Apart():0.0} m");
        yield return Stage(5);
        if (host) { me.ServerLoseKit(); guest.ServerTake(Loot.Camera); }
        while ((guest.Controller.IsFallen || guest.Controller.IsGettingUp) && Time.realtimeSinceStartup < limit) yield return null;
        Stand(new Vector3(0f, 301.03f, host ? 0f : 5f), host ? Vector3.forward : Vector3.back);
        yield return Wait(1f);
        int flashes = 0; float white = 0f;
        guest.Flashed += () => flashes++;
        if (!host) yield return Press();
        for (float t = 0f; t < 1.2f; t += Time.unscaledDeltaTime) { white = Mathf.Max(white, me.Blinded); yield return null; }
        Expect(flashes == 1 && (host ? white > .9f : white == 0f), $"one flash, white {white:0.0} on this screen");
        yield return Stage(6);
        int things = night.LootSpotsNow.Count;
        yield return Wait(.5f);
        if (!host) { me.TakeDamage(60f); me.TakeDamage(60f); }
        while (!guest.KnockedOut && Time.realtimeSinceStartup < limit) yield return null;
        yield return Wait(.6f);
        Expect(guest.Kit.Hand == Loot.None && night.LootSpotsNow.Count == things + 1 && night.LootSpotsNow[things].Item == Loot.Camera, "knocked out, the camera lies there");
        if (host)
        {
            Stand(night.LootSpotsNow[things].Position + new Vector3(0f, 1.03f, -1f), Vector3.forward);
            yield return Wait(.4f);
            night.RequestSearch(things);
        }
        yield return Wait(1.2f);
        Expect(first.Kit.Hand == Loot.Camera && night.LootSpotsNow[things].Used, "and the host has it now");
        Debug.Log($"StatueCheck {role} pass={good}");
        yield return Wait(host ? 3f : .5f);
        nm.Shutdown();
        yield return Wait(.6f);
        Application.Quit(good ? 0 : 1);
    }

    // Core Mode in The Village: skin suits as two machines see them. Together, apart, together again, caught, carried, pulled free. About 50 s.
    // The host leads through the stages with the guest's cash, which is replicated anyway.
    /// <summary>
    /// -blackout: the host is alone in a dead city with it already loose when the guest joins (start that copy ~20 s later).
    /// Same darkness, same hunter, same hiding places; hiding, a full skip, being pulled out, a rescue, a noise that saves
    /// somebody, and somebody whose game stops while they sit in a skip.
    /// </summary>
    IEnumerator BlackoutCheck(bool host, NetworkManager nm)
    {
        float limit = Time.realtimeSinceStartup + 120f;
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity) yield return null;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        var input = me.GetComponent<PlayerInputReader>();
        PedestrianNet.Calm = true;
        input.MoveOverride = Vector2.zero; input.LookDegreesOverride = Vector2.zero;
        bool good = true; string role = host ? "host" : "guest";
        void Expect(bool ok, string what) { good &= ok; Debug.Log($"BlackoutCheck {role} {(ok ? "ok  " : "FAIL")} {what}"); }
        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        static Vector3 Level(Vector3 v) { v.y = 0f; return v; }
        void Stand(Vector3 ground, Vector3 look) { me.Controller.Teleport(ground + Vector3.up * 1.05f, Quaternion.LookRotation(Level(look) + Vector3.forward * .001f)); if (me.Controller.CameraRig) me.Controller.CameraRig.Snap(); }
        WaitForSecondsRealtime Wait(float s) => new(s);
        IEnumerator Until(System.Func<bool> done, float most) { float end = Mathf.Min(limit, Time.realtimeSinceStartup + most); while (!done() && Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Press() { input.InteractOverride = true; yield return null; input.InteractOverride = false; }
        NightManager.SkinState It() => night.Stalker >= 0 ? night.SkinsNow[night.Stalker] : default;
        if (host)
        {
            night.SetCoreMode(true);
            yield return Wait(.5f);
            var v = (NetworkVariable<NightManager.NightInfo>)typeof(NightManager).GetField("_night", Hidden).GetValue(night);
            var n = v.Value; n.Kind = NightKind.None; n.Goal = NightGoal.None;
            for (int i = 0; i < night.City.ThemeCount; i++) if (LootTable.IsVillage(night.City.GetTheme(i))) n.Theme = i;
            n.Seed++;
            var args = System.Environment.GetCommandLineArgs(); int same = System.Array.IndexOf(args, "-seed");
            if (same >= 0) n.Seed = int.Parse(args[same + 1]);   // the same streets again
            v.Value = n;
            yield return Until(() => night.Core && LootTable.IsVillage(night.Theme) && night.City.Seed == night.Night.Seed && night.HidesNow.Count > 0, 40f);
            night.HunterWakesOverride = 9999f; night.SkinGraceOverride = 9999f; night.StartRun();
            yield return Until(() => night.CurrentPhase == NightPhase.Run, 8f);
            Stand(night.HidesNow[0].Stand, Vector3.forward);
            night.BlackoutIn(.1f, 400f);
            yield return Wait(.4f);
            foreach (float to in new[] { NightManager.CutAt - .4f, NightManager.DarkAt - .2f, NightManager.SplitAt - .6f }) { night.BlackoutSkip(to); yield return Wait(.9f); }
            yield return Until(() => night.Blackout == BlackoutPhase.Hunt && It().Mode == SkinMode.Sniffing, 12f);
            Expect(night.Blackout == BlackoutPhase.Hunt && night.Stalker >= 0, $"dark, and it is loose ({It().Mode}); the guest may come");
            night.StalkerPut(night.City.MeetingDoor.position + Vector3.right, 0f);
            yield return Until(() => NetworkPlayer.All.Count > 1, 60f);
        }
        else yield return Until(() => night.CurrentPhase == NightPhase.Run && night.City.Seed == night.Night.Seed && night.Stalker >= 0 && night.HidesNow.Count > 0 && PedestrianSystem.Instance && PedestrianSystem.Instance.HasBuilt(PedestrianSystem.Instance.Layout), 50f);
        yield return Wait(host ? 5f : 1.5f);
        Expect(NetworkPlayer.All.Count == 2, $"two of us, city {night.City.Seed}");
        if (NetworkPlayer.All.Count < 2) { Debug.Log($"BlackoutCheck {role} pass=False"); Application.Quit(1); yield break; }
        var guest = NetworkPlayer.All.Find(p => p.OwnerClientId != NetworkManager.ServerClientId);
        var first = NetworkPlayer.All.Find(p => p.OwnerClientId == NetworkManager.ServerClientId);
        IEnumerator Stage(int n) { if (host) guest.Cash = 9000 + n; while (guest && guest.Cash != 9000 + n && Time.realtimeSinceStartup < limit) yield return null; }
        Expect(!night.Taken(guest) && !guest.KnockedOut, $"it stands at the door the guest came in by, and leaves them a moment ({It().Mode})");
        yield return Stage(1);
        Expect(night.Blackout == BlackoutPhase.Hunt && !CityPower.Off && CityPower.At(night.City.MeetingDoor.position + Vector3.up * 3f) < .05f, $"the same phase and the same dark ({night.Blackout}, {night.BlackoutAge:0} s in)");
        var fleet = TrafficSystem.Where;
        Expect(CityPower.Dark >= 1f && TrafficSystem.Moving == 0 && fleet.gone + fleet.kerb > 0, $"nothing is lit and nothing drives: {fleet.lane} cars in the lane, {fleet.kerb} at the kerb, {fleet.gone} gone");
        var body = night.SkinBody(night.Stalker);
        Expect(body != null && body.Body != null && Level(body.Position - It().Position).magnitude < 1.5f && night.HidesNow.Count >= 8, $"the same hunter ({It().Mode}), the same {night.HidesNow.Count} hiding places");

        // Into a skip; the other one can't get in.
        int hide = -1;
        for (int i = 0; i < night.HidesNow.Count && hide < 0; i++) if (night.HidesNow[i].Kind == HideKind.Skip) hide = i;
        var spot = night.HidesNow[hide];
        Vector3 far = default, by = spot.Stand;
        if (host)
        {
            foreach (var h in night.HidesNow) if (Level(h.Stand - spot.Stand).magnitude > Level(far - spot.Stand).magnitude || far == default) far = h.Stand;
            for (int i = 0; i < 16; i++) if (CityNavMesh.Sample(spot.Stand + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * (i < 8 ? 3f : 1.8f), .5f, out by) && NetworkPlayer.Clear(by + Vector3.up, spot.Stand + Vector3.up)) break;
            night.StalkerPut(far, 0f);
        }
        yield return Stage(2);
        // Somebody walking past may be standing exactly there: then you land on their head. Wait for them to move on.
        IEnumerator Reach()
        {
            for (int i = 0; i < 8; i++)
            {
                Stand(spot.Stand, spot.Position - spot.Stand); yield return Wait(.4f);
                Vector3 off = me.transform.position - spot.Stand;
                if (Level(off).magnitude < 1f && off.y < 1.4f) yield break;
            }
        }
        IEnumerator Climb() { me.HiccupIn = 999f; yield return Reach(); Debug.Log($"BlackoutCheck {role} at the lid: open {night.HidingOpen}, blocked {me.Controller.InputBlocked}, core {CoreMode.On}, fallen {me.Controller.IsFallen}, can {me.CanHide}, near {night.NearbyHide(me, out _)} of {hide}, {Level(me.transform.position - spot.Stand).magnitude:0.0} m and {me.transform.position.y - spot.Stand.y:0.0} up, help {me.HelpTarget}, home {night.IsHome(me.OwnerClientId)}"); yield return Press(); yield return Until(() => me.Hidden, 2f); }
        if (!host) yield return Climb();
        yield return Until(() => guest.Hidden, 8f);
        yield return Wait(.4f);
        bool drawn = false;
        foreach (var r in guest.GetComponentsInChildren<SkinnedMeshRenderer>()) drawn |= r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy;
        Expect(guest.Hidden && guest.HideIndex == hide && night.HideFull(hide) && (host ? !drawn : true), $"the guest is in the skip, on this screen too (seen: {drawn})");
        if (host)
        {
            yield return Reach(); yield return Press(); yield return Wait(.8f);
            Expect(!me.Hidden, "there is no room for two in it");
            Stand(far, Vector3.forward);
            yield return Wait(.5f);
        }

        // A noise somewhere else while its nose is at the lid.
        yield return Stage(3);
        Vector3 loud = default;
        if (host)
        {
            night.StalkerPut(by, 0f);
            night.Racket(spot.Stand, 30f);
            yield return Until(() => It().Mode == SkinMode.Searching, 7f);
            Expect(It().Mode == SkinMode.Searching, $"it is at the skip ({It().Mode})");
            for (int i = 0; i < 24; i++) if (CityNavMesh.Sample(It().Position + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * (12f - i / 8 * 2f), 1f, out loud)
                && CityNavMesh.Path(It().Position, loud, new UnityEngine.AI.NavMeshPath(), new Vector3[64], out float round) is var turns && (turns == 0 || round < 22f)) break;   // not behind a wall it takes half a minute to walk round
            int legs = CityNavMesh.Path(It().Position, loud, new UnityEngine.AI.NavMeshPath(), new Vector3[64], out float way);
            // Where it can't walk to, as near as it gets will do, so long as it leaves the lid.
            bool Drawn() => Level(It().Position - loud).magnitude < (legs > 0 ? 4f : 10f) && Level(It().Position - spot.Stand).magnitude > 4f;
            night.HearNoise(loud);
            yield return Until(() => Drawn() || guest.KnockedOut, 9f);
            Debug.Log($"BlackoutCheck {role} the bottle: {legs} corners, {way:0.0} m to walk, now {Level(It().Position - loud).magnitude:0.0} m from it, {It().Mode}, guest hidden {guest.Hidden}, out {guest.KnockedOut}");
            Expect(!guest.KnockedOut && guest.Hidden && Drawn(), $"a bottle goes off {Level(loud - spot.Stand).magnitude:0} m away: it leaves the guest alone");
        }
        yield return Stage(4);
        if (host) { night.StalkerPut(by, 0f); night.Racket(spot.Stand, 30f); }
        yield return Until(() => guest.KnockedOut, 14f);
        yield return Wait(1f);
        Expect(guest.KnockedOut && !guest.Hidden && night.Taken(guest) && It().Mode == SkinMode.Carrying, $"breathing in there: pulled out and carried off ({It().Mode})");

        // The host comes and takes hold of the guest.
        yield return Stage(5);
        if (host)
            for (int tries = 0; tries < 5 && !me.Dragging; tries++)
            {
                Vector3 side = Vector3.Cross(Vector3.up, Level(guest.transform.position - It().Position).normalized) * (tries % 2 == 0 ? 1.1f : -1.1f);
                Stand(guest.transform.position - Vector3.up * 1.05f + side, -side);
                yield return Wait(.2f);
                input.GrabOverride = true;
                yield return Until(() => me.Dragging, 1.5f);
                if (!me.Dragging) { input.GrabOverride = false; yield return Wait(.2f); }
            }
        yield return Until(() => !night.Taken(guest), 10f);
        Expect(!night.Taken(guest) && It().Mode == SkinMode.Cowed, $"a friend takes hold: it lets go and cowers ({It().Mode})");
        yield return Wait(.5f);
        input.GrabOverride = false;
        yield return Until(() => !guest.KnockedOut && !guest.Controller.IsFallen && !guest.Controller.IsGettingUp, 20f);
        Expect(!guest.KnockedOut, "the guest is up again");
        yield return Stage(6);

        // Gone, in the middle of hiding.
        if (host) night.StalkerPut(far, 0f);
        yield return Wait(.5f);
        if (!host)
        {
            yield return Climb();
            Expect(me.Hidden, "in again, and then the game stops");
            Debug.Log($"BlackoutCheck {role} pass={good}");
            yield return Wait(1.5f);
            Application.Quit(good ? 0 : 1);
            yield break;
        }
        yield return Until(() => guest.Hidden, 6f);
        Expect(guest.Hidden, "the guest hides again");
        yield return Until(() => NetworkPlayer.All.Count == 1 || !guest, 14f);
        yield return Wait(.5f);
        Expect(!night.HideFull(hide) && night.Stalker >= 0 && night.Blackout == BlackoutPhase.Hunt, "they're gone: the skip is free, the hunt goes on");
        yield return Climb();
        Expect(me.Hidden, "and I fit in it");
        night.BlackoutEnd();
        yield return Until(() => night.Blackout == BlackoutPhase.None, 14f);
        Expect(CityPower.Off && night.Blackout == BlackoutPhase.None, "the power is back");
        Debug.Log($"BlackoutCheck {role} pass={good}");
        yield return Wait(.4f);
        Application.Quit(good ? 0 : 1);
    }

    IEnumerator SkinsCheck(bool host, NetworkManager nm)
    {
        float limit = Time.realtimeSinceStartup + 110f;
        while (!NetworkPlayer.Local || !NightManager.Instance || !NightManager.Instance.City.HasCity || NetworkPlayer.All.Count < 2) yield return null;
        var me = NetworkPlayer.Local;
        var night = NightManager.Instance;
        var input = me.GetComponent<PlayerInputReader>();
        PedestrianNet.Calm = true;
        input.MoveOverride = Vector2.zero; input.LookDegreesOverride = Vector2.zero;
        bool good = true; string role = host ? "host" : "guest";
        void Expect(bool ok, string what) { good &= ok; Debug.Log($"SkinsCheck {role} {(ok ? "ok  " : "FAIL")} {what}"); }
        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        NetworkVariable<T> Var<T>(string field) => (NetworkVariable<T>)typeof(NightManager).GetField(field, Hidden).GetValue(night);
        static Vector3 Level(Vector3 v) { v.y = 0f; return v; }
        void Stand(Vector3 ground, Vector3 look) { me.Controller.Teleport(ground + Vector3.up * 1.05f, Quaternion.LookRotation(Level(look) + Vector3.forward * .001f)); if (me.Controller.CameraRig) me.Controller.CameraRig.Snap(); }
        WaitForSecondsRealtime Wait(float s) => new(s);
        IEnumerator Until(System.Func<bool> done, float most) { float end = Mathf.Min(limit, Time.realtimeSinceStartup + most); while (!done() && Time.realtimeSinceStartup < end) yield return null; }
        yield return Wait(1f);
        if (host)
        {
            night.SetCoreMode(true);
            yield return Wait(.5f);
            var n = night.Night; n.Kind = NightKind.None; n.Goal = NightGoal.None;
            for (int i = 0; i < night.City.ThemeCount; i++) if (LootTable.IsVillage(night.City.GetTheme(i))) n.Theme = i;
            n.Seed++;
            Var<NightManager.NightInfo>("_night").Value = n;
        }
        yield return Until(() => night.Core && LootTable.IsVillage(night.Theme) && night.City.Seed == night.Night.Seed && night.SkinsNow.Count == 3 && night.SkinBody(2) != null, 60f);
        var guest = NetworkPlayer.All.Find(p => p.OwnerClientId != NetworkManager.ServerClientId);
        var first = NetworkPlayer.All.Find(p => p.OwnerClientId == NetworkManager.ServerClientId);
        IEnumerator Stage(int n) { if (host) guest.Cash = 9000 + n; while (guest.Cash != 9000 + n && Time.realtimeSinceStartup < limit) yield return null; }
        yield return Wait(host ? 6f : 1f);   // the guest may still be building the city
        var skins = night.SkinsNow;
        NightManager.SkinState Skin() => skins[0];
        bool same = skins.Count == 3;
        for (int i = 0; same && i < 3; i++) same &= skins[i].Mode == SkinMode.Wearing && PedestrianSystem.Instance.Find(skins[i].Ped) != null && night.SkinBody(i) != null;
        Expect(same, $"three walkers wear a skin, and they are in this machine's crowd too ({(skins.Count == 3 ? $"{skins[0].Ped}, {skins[1].Ped}, {skins[2].Ped}" : skins.Count.ToString())})");
        if (host) { night.HunterWakesOverride = 9999f; night.SkinGraceOverride = 9999f; night.StartRun(); }
        yield return Until(() => night.CurrentPhase == NightPhase.Run, 10f);
        yield return Wait(.8f);

        // The host picks a straight line: the alien at one end, the two of us together 20 m along it.
        Vector3 a = default, b = default;
        if (host)
        {
            bool lane = false;
            for (float r = 0f; r < 40f && !lane; r += 2.5f)
                for (int i = 0; i < 144 && !lane; i++)
                    lane = CityNavMesh.Sample(night.City.MeetingDoor.position + Quaternion.Euler(0f, i / 12 * 30f, 0f) * Vector3.forward * r, 1f, out a) &&
                        CityNavMesh.Sample(a + Quaternion.Euler(0f, i % 12 * 30f, 0f) * Vector3.forward * 22f, .5f, out b) &&
                        !UnityEngine.AI.NavMesh.Raycast(a, b, out _, UnityEngine.AI.NavMesh.AllAreas) && NetworkPlayer.Clear(a + Vector3.up * 1.6f, b + Vector3.up * 1.6f);
            Expect(lane, "a clear 22 m");
            Stand(a + (b - a).normalized * 20f, a - b);
            yield return Wait(.3f);
        }
        yield return Stage(1);
        if (!host) Stand(first.transform.position - Vector3.up * 1.05f + Vector3.Cross(Vector3.up, first.transform.forward) * 1.5f, first.transform.forward);
        yield return Wait(1f);
        if (host) night.SkinPut(0, a);
        yield return Until(() => Skin().Mode == SkinMode.Loose && night.SkinBody(0).Body != null, 5f);
        yield return Wait(3f);
        var view = night.SkinBody(0);
        Expect(Skin().Mode == SkinMode.Loose && !night.Alone(first) && !night.Alone(guest), "side by side: it leaves us be");
        Expect(view.Body != null && Level(view.Position - Skin().Position).magnitude < 1f && PedestrianSystem.Instance.Find(Skin().Ped) == null,
            $"the alien stands where the host says on this screen ({Level(view.Position - Skin().Position).magnitude:0.0} m off), its walker is gone from the crowd");
        Vector3 lair = Skin().Position, along = Level(first.transform.position - lair).normalized;

        // The guest wanders off toward it: more than twelve metres from the host.
        yield return Stage(2);
        if (!host) Stand(lair + along * 7f, -along);
        yield return Until(() => Skin().Mode == SkinMode.Hunting, 4f);
        Expect(Skin().Mode == SkinMode.Hunting && Skin().Prey == guest.OwnerClientId + 1, $"the guest walks off alone: it goes for the guest ({Skin().Mode}, prey {Skin().Prey})");
        yield return Stage(3);
        if (!host) Stand(first.transform.position - Vector3.up * 1.05f + Vector3.Cross(Vector3.up, first.transform.forward) * 1.5f, first.transform.forward);
        yield return Until(() => Skin().Mode == SkinMode.Loose, 4f);
        Expect(Skin().Mode == SkinMode.Loose, "back with the host: it stops");

        // Off again, and this time it gets there.
        yield return Stage(4);
        if (host) night.SkinPut(0, lair);
        yield return Wait(.4f);
        if (!host) Stand(lair + along * 3f, -along);
        yield return Until(() => guest.KnockedOut, 12f);
        yield return Wait(.3f);
        Expect(guest.KnockedOut && !first.KnockedOut && Skin().Mode == SkinMode.Carrying && Skin().Prey == guest.OwnerClientId + 1, "caught: the guest is out and it has them");
        Vector3 fell = guest.transform.position;
        yield return Wait(4f);
        var hips = guest.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips).position;
        Vector3 claw = night.MonsterHand(guest) ?? Vector3.zero;
        Expect(night.Taken(guest) && Level(guest.transform.position - fell).magnitude > 2f && (hips - claw).magnitude < 2f,
            $"carried {Level(guest.transform.position - fell).magnitude:0.0} m, the body {(hips - claw).magnitude:0.0} m from the claw on this screen");

        // The host comes and takes hold of the guest.
        yield return Stage(5);
        if (host)
        {
            for (int tries = 0; tries < 4 && !me.Dragging; tries++)
            {
                Stand(guest.transform.position - Vector3.up * 1.05f + Vector3.Cross(Vector3.up, along) * 1.1f, guest.transform.position - me.transform.position);
                yield return Wait(.2f);
                input.GrabOverride = true;
                yield return Until(() => me.Dragging, 1.5f);
                if (!me.Dragging) { input.GrabOverride = false; yield return Wait(.2f); }
            }
        }
        yield return Until(() => Skin().Mode == SkinMode.Cowed, 12f);
        Expect(Skin().Mode == SkinMode.Cowed && !night.Taken(guest), "a friend takes hold of you: it lets go and cowers");
        yield return Wait(1.5f);
        Expect(view.Body.Height < 2.4f, $"it is down to {view.Body.Height:0.0} m on this screen");
        if (host) input.GrabOverride = false;
        yield return Until(() => !guest.KnockedOut && !guest.Controller.IsFallen && !guest.Controller.IsGettingUp, 20f);
        Expect(!guest.KnockedOut, "the guest is up again");
        yield return Stage(6);
        Debug.Log($"SkinsCheck {role} pass={good}");
        yield return Wait(.6f);
        Application.Quit(good ? 0 : 1);
    }

    IEnumerator Run(bool host)
    {
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 25;
        AudioListener.volume = 0f;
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
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-photos")>=0)
        {
            yield return PhotosCheck(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-reroll")>=0)
        {
            yield return RerollCheck(nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-caps")>=0)
        {
            yield return CapsCheck(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-cities")>=0)
        {
            yield return CitiesCheck(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-nights")>=0)
        {
            yield return NightsCheck.Go(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-goods")>=0)
        {
            yield return GoodsCheck.Go(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-skins")>=0)
        {
            yield return SkinsCheck(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-blackout")>=0)
        {
            yield return BlackoutCheck(host,nm);
            yield break;
        }
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-statue")>=0)
        {
            yield return StatueCheck(host,nm);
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
                var n = night.Night; n.Kind = NightKind.None; n.Goal = NightGoal.None;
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
