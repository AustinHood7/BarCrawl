#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

[InitializeOnLoad]
public sealed class DiveReview : MonoBehaviour
{
    const string Key = "BarCrawl.DiveReview";
    static DiveReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key,false))
            {
                SessionState.SetBool(Key,false);
                new GameObject("DiveReview").AddComponent<DiveReview>();
            }
        };
    }

    [MenuItem("BarCrawl/Test/Dive Review")]
    static void Run()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.isDirty || scene.path != "Assets/Scenes/Night_Greybox.unity") return;
        SessionState.SetBool(Key,true);
        PlayTest.Enter();
    }

    const string LoopKey = "BarCrawl.CrawlReview";
    [MenuItem("BarCrawl/Test/Crawl Rewards")]
    static void RunLoop()
    {
        Run();
        if (SessionState.GetBool(Key,false)) SessionState.SetBool(LoopKey,true);
    }

    const string GearKey = "BarCrawl.WeaponsReview";
    [MenuItem("BarCrawl/Test/Weapons")]
    static void RunWeapons()
    {
        Run();
        if (SessionState.GetBool(Key,false)) SessionState.SetBool(GearKey,true);
    }

    const string StreetKey = "BarCrawl.EncounterReview";
    [MenuItem("BarCrawl/Test/Street Encounters")]
    static void RunEncounters()
    {
        Run();
        if (SessionState.GetBool(Key,false)) SessionState.SetBool(StreetKey,true);
    }

    IEnumerator Encounters(NightManager night)
    {
        var p=NetworkPlayer.Local;
        p.SkipProfileSave=true;
        var pc=p.Controller;
        var input=p.GetComponent<PlayerInputReader>();
        view=pc.CameraRig;
        original=view.FirstPerson;
        restore=true;
        input.LookDegreesOverride=Vector2.zero;
        var state=(NetworkVariable<NightManager.NightInfo>)typeof(NightManager).GetField("_night",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(night);
        for (int theme=0;theme<3;theme++)
        {
            var n=night.Night; n.Kind = NightKind.None;
            n.Theme=theme;
            n.Seed=12345+theme;
            state.Value=n;
            float limit=Time.realtimeSinceStartup+25;
            while (!night.Planned && Time.realtimeSinceStartup<limit) yield return null;
            var stops=night.ReviewStops;
            Debug.Log($"Encounters seed={n.Seed} stops={stops.Count} routes={night.RoutesCovered}/{night.RouteCount} compassStops={night.RouteStops}");
            if (night.RouteStops<2) Debug.LogError("Fewer than two distinct encounters on the compass route");
            if (stops.Count<5 || night.RouteCount==0 || night.RoutesCovered*4<night.RouteCount*3)
                Debug.LogError("Encounters route coverage failed");
            if (stops.Count<5) yield break;
            for (int k=0;k<stops.Count;k++)
                if (stops[k].Used || stops[k].Seed!=n.Seed) Debug.LogError("Encounters stale city");
            view.FirstPerson=theme!=1;
            if (theme==0)
            {
                var first=stops[0];
                Vector3 foot=first.Position+Vector3.up*1.03f;
                Vector3 at=foot+first.Facing*.94f+Vector3.Cross(Vector3.up,first.Facing)*1.91f;
                pc.Teleport(at,Quaternion.LookRotation(foot-at));
                yield return new WaitForSeconds(.5f);
                ScreenCapture.CaptureScreenshot("Logs/encounter-before-0.png");
                yield return new WaitForSeconds(.3f);
                night.ReportTrouble(p.OwnerClientId,80);
                if (night.Chaos!=0) Debug.LogError("Chaos during briefing");
                night.StartRun();
            }
            yield return new WaitForSeconds(.5f);
            if (night.ChaosLevel!=1) Debug.LogError("Chaos stale after city reset");
            if (theme==1)
            {
                int before=stops.Count;
                // A crew only turns up out of sight: stand at the bar furthest from both spare sites.
                pc.Teleport(CityGenerator.Instance.Bars.OrderByDescending(b => night.ReviewReserves.Min(r => (r.position-b.OrderPoint.position).sqrMagnitude)).First().OrderPoint.position+Vector3.up*.06f,Quaternion.identity);
                yield return new WaitForSeconds(.2f);
                var start=(NetworkVariable<double>)typeof(NightManager).GetField("_runStart",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(night);
                double saved=start.Value;
                start.Value-=400; // passive chaos reaches Rowdy at 6:40
                yield return new WaitForSeconds(.3f);
                if (night.ChaosLevel!=3 || stops.Count!=before+1) Debug.LogError($"Chaos clock or first crew failed {night.Chaos} stops={stops.Count}/{before} spare sites={night.ReviewReserves.Count} nearest={night.ReviewReserves.ConvertAll(r => Vector3.Distance(r.position,pc.transform.position).ToString("0")).Aggregate("",(a,b)=>a+b+" ")}m");
                int points=night.Chaos;
                night.ReportTrouble(p.OwnerClientId,4,true);
                night.ReportTrouble(p.OwnerClientId,4,true);
                if (night.Chaos!=points+4) Debug.LogError("Chaos fight throttle failed");
                night.ReportTrouble(p.OwnerClientId,50);
                yield return new WaitForSeconds(.3f);
                Debug.Log($"Chaos level={night.ChaosLevel} stops={before}->{stops.Count}");
                if (night.Chaos!=80 || stops.Count!=before+2) Debug.LogError("Chaos max or reinforcements failed");
                start.Value=saved;
            }
            foreach (int kind in new[]{0,1,3,4,2})
            {
                int i=0;
                while (i<stops.Count && (int)stops[i].Kind!=kind) i++;
                if (i==stops.Count) { Debug.LogError("Encounters missing kind"); continue; }
                var s=stops[i];
                bool rival=s.Kind==NightManager.StreetKind.Rivals;
                if (s.Used) Debug.LogError("Encounters used before arrival");
                if (theme==1 && kind==3 && s.Jackpot!=28) Debug.LogError("Chaos jackpot failed");
                p.ServerSetMix(default(DrinkMix).Pour(Drinks.Get(DrinkType.Fireball)));
                pc.Drunkness.SetSobriety(.5f);
                int cash=p.Cash;
                Vector3 foot=s.Position+Vector3.up*1.03f;
                var side=Vector3.Cross(Vector3.up,s.Facing);
                // Come from whichever side is open: a crew may stand beside a wall or a heap of scrap.
                bool Blocked(Vector3 way) { foreach (var c in Physics.OverlapCapsule(foot+s.Facing*.9f+way*3.6f+Vector3.down*.4f,foot+s.Facing*.9f+way*3.6f+Vector3.up*.5f,.4f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) if (!PedestrianBody.From(c)) return true; return false; }
                if (rival && Blocked(side) && !Blocked(-side)) side=-side;
                Vector3 approach=foot+s.Facing*.94f+side*(rival ? s.AggroRange+2 : 1.91f);
                Quaternion rotation=Quaternion.LookRotation(foot-approach);
                pc.Teleport(approach,rotation);
                yield return new WaitForSeconds(.55f);
                ScreenCapture.CaptureScreenshot($"Logs/encounter-{theme}-{s.Kind}.png");
                yield return new WaitForSeconds(.25f);
                if (stops[i].Used) Debug.LogError("Encounters premature trigger "+s.Kind);
                if (rival)
                {
                    pc.Teleport(foot+s.Facing*.9f+side*3.6f,rotation);
                    yield return new WaitForSeconds(.35f);
                    var enemy=PedestrianSystem.Instance.Find(NightManager.RivalId(i));
                    if (theme==1 && (s.CrewSize!=4 || !PedestrianSystem.Instance.Find(NightManager.RivalId(i)+3)))
                        Debug.LogError("Chaos missing fourth rival");
                    if (theme==1 && enemy)
                    {
                        var elite=PedestrianSystem.Instance.Find(NightManager.RivalId(i)+3);
                        if (!elite || elite.Combat.Profile.poise<=enemy.Combat.Profile.poise)
                            Debug.LogError("Encounters missing enforcer tuning");
                    }
                    if (theme==0) yield return RivalExchange(NightManager.RivalId(i),s.CrewSize);
                    if (theme!=0 && (!enemy || !enemy.Fighting)) Debug.LogError($"Encounters pursuit failed state={enemy?.Current} range={Vector3.Distance(foot,pc.transform.position)} fallen={pc.IsFallen}");
                }
                else
                {
                    if (s.Kind==NightManager.StreetKind.Dealer)
                    {
                        var mix=p.Mix;
                        p.ServerSetMix(default);
                        night.UseStop(i);
                        if (stops[i].Used || p.Cash!=cash) Debug.LogError("Encounters traded without drink");
                        p.ServerSetMix(mix);
                        p.Cash=2;
                        night.UseStop(i);
                        if (stops[i].Used || p.Cash!=2) Debug.LogError("Encounters trade without cash");
                        p.Cash=cash;
                    }
                    byte roll=0;
                    if (s.Cost>0)
                    {
                        p.Cash=s.Cost-1;
                        night.UseStop(i);
                        if (stops[i].Used || p.Cash!=s.Cost-1) Debug.LogError("Encounters insufficient funds");
                        p.Cash=cash;
                        roll=(byte)(kind==3 ? new[]{6,2,4}[theme] : new[]{5,3,1}[theme]);
                        night.ReviewRoll=roll;
                    }
                    input.InteractOverride=true;
                    yield return null;
                    input.InteractOverride=false;
                    yield return new WaitForSeconds(.2f);
                    if (!stops[i].Used) Debug.LogError($"Encounters interaction failed {s.Kind} range={Vector3.Distance(foot,pc.transform.position)} fallen={pc.IsFallen} nearby={night.NearbyStop(p,out _)}");
                    night.UseStop(i);
                    if (s.Cost>0)
                    {
                        int delta=kind==4 ? -4 : theme==0 ? 9 : theme==1 ? -5 : 3;
                        if (stops[i].Roll!=roll || p.Cash!=cash+delta) Debug.LogError($"Encounters wrong settlement {s.Kind} {stops[i].Roll} cash={p.Cash} expected={cash+delta}");
                        if (kind==4 && (theme==0 && (p.Mix.Move!=DrinkMove.Fireball || p.Mix.Additive!=Mixer.SparkDust) ||
                            theme==1 && (p.Mix[Trait.Rowdy]!=4 || p.Mix.Move!=DrinkMove.Hops || p.Mix.Additive!=Mixer.Jellybeans) ||
                            theme==2 && !pc.IsFallen)) Debug.LogError("Encounters wrong vending effect");
                        yield return new WaitForSeconds(.65f);
                        ScreenCapture.CaptureScreenshot($"Logs/encounter-{theme}-{s.Kind}-result.png");
                        yield return new WaitForSeconds(.25f);
                        float until=Time.time+12;
                        while ((pc.IsFallen || pc.IsGettingUp) && Time.time<until) yield return null;
                    }
                    if (kind==0 && Mathf.Abs(pc.Drunkness.Sobriety-.7f)>.02f) Debug.LogError("Encounters food amount");
                    if (kind==1 && (p.Cash!=cash-3 || p.Mix.Additive!=s.Offer || p.Mix.Move!=DrinkMove.Fireball))
                        Debug.LogError("Encounters dealer trade");
                }
                Debug.Log($"Encounters {s.Kind} used={stops[i].Used} cash={p.Cash} sobriety={pc.Drunkness.Sobriety:F2}");
                if (!stops[i].Used || night.Earnings()!=0) Debug.LogError("Encounters resolution failed");
            }
            if (theme==0)
            {
                if (night.Chaos<9) Debug.LogError("Chaos missing encounter points");
                night.ReportTrouble(p.OwnerClientId,80);
                yield return null;
                for (int i=0;i<stops.Count;i++)
                    if (stops[i].Used && stops[i].Kind==NightManager.StreetKind.Dice && stops[i].Payout!=14)
                        Debug.LogError("Chaos changed a settled jackpot");
            }
            yield return new WaitForSeconds(.2f);
        }
        Debug.Log("Encounters review complete");
    }

    IEnumerator RivalExchange(int first,int count)
    {
        PedestrianBody attacker=null;
        bool landed=false;
        void Contact(PedestrianBody body) { if (body==attacker) landed=true; }
        PedestrianBody.Shoved+=Contact;
        try
        {
            float end=Time.time+6;
            while (!attacker && Time.time<end)
            {
                for (int k=0;k<count;k++)
                {
                    var rival=PedestrianSystem.Instance.Find(first+k);
                    if (rival && rival.Committed) { attacker=rival; break; }
                }
                if (!attacker) yield return null;
            }
            if (!attacker) { Debug.LogError("Encounters rivals never committed"); yield break; }
            PedestrianNet.ReportHit(attacker.Id,-attacker.transform.forward*5,PedHitKind.Punch);
            if (!attacker.Committed) Debug.LogError("Encounters jab cancelled swing");
            end=Time.time+1;
            while (!landed && Time.time<end) yield return null;
            if (!landed) { Debug.LogError("Encounters rival failed to land"); yield break; }
            yield return new WaitForSeconds(.06f);
            PedestrianNet.ReportHit(attacker.Id,-attacker.transform.forward*8,PedHitKind.Punch);
            if (attacker.Current==PedestrianBody.State.Down) Debug.LogError("Encounters one punish floored a rival");
            for (int k=0;k<2 && attacker.Current!=PedestrianBody.State.Down;k++)
            {
                yield return new WaitForSeconds(.3f);
                PedestrianNet.ReportHit(attacker.Id,-attacker.transform.forward*8,PedHitKind.Punch);
            }
            if (attacker.Current!=PedestrianBody.State.Down || !attacker.Combat.Engaged)
                Debug.LogError("Encounters recovery punish failed "+attacker.Current);
            else Debug.Log("Encounters rival traded through jab and lost footing on punish");
        }
        finally { PedestrianBody.Shoved-=Contact; }
    }

    IEnumerator Weapons(NightManager night)
    {
        var buyer = NetworkPlayer.Local;
        var input = buyer.GetComponent<PlayerInputReader>();
        var pc = buyer.Controller;
        var city = night.City;
        view = pc.CameraRig;
        original = view.FirstPerson;
        restore = true;
        buyer.SkipProfileSave = true;
        buyer.UseTestLocker();
        input.GearTestInput = true;
        input.LookDegreesOverride = Vector2.zero;
        var state = (NetworkVariable<NightManager.NightInfo>)typeof(NightManager).GetField("_night",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(night);
        var n = night.Night; n.Kind = NightKind.None; n.Goal = NightGoal.None;
        n.Seed = 12345;
        n.Theme = 0;
        state.Value = n;
        yield return new WaitForSeconds(2);
        night.StartRun();
        view.FirstPerson = true;
        yield return new WaitForSeconds(.65f);
        ScreenCapture.CaptureScreenshot("Logs/weapons-start.png");
        yield return new WaitForSeconds(.35f);
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.transform.position = new Vector3(0,80,0);
        pad.transform.localScale = new Vector3(10,1,30);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.localScale = new Vector3(4,3,.08f);
        var target = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var body = target.AddComponent<Rigidbody>();
        body.useGravity = false;
        IEnumerator Swap()
        {
            input.MenuOverride = 2;
            yield return null;
            input.MenuOverride = -1;
            yield return new WaitForSeconds(.25f);
        }
        IEnumerator Attack()
        {
            input.GearAttackOverride = true;
            yield return null;
            input.GearAttackOverride = false;
        }
        IEnumerator CaptureReload(string angle)
        {
            input.GearReloadOverride=true;
            yield return null;
            input.GearReloadOverride=false;
            yield return null;
            foreach (float frame in new[]{.23f,.36f,.49f,.64f,.77f,.91f})
            {
                while (buyer.Gear.ReloadUntil!=0 && buyer.ReloadProgress(buyer.Gear)<frame) yield return null;
                ScreenCapture.CaptureScreenshot($"Logs/reload-{angle}-{Mathf.RoundToInt(frame*100)}.png");
                yield return null;
            }
        }
        foreach (var kind in new[]{WeaponKind.Bat,WeaponKind.Pistol})
        {
            bool bat = kind == WeaponKind.Bat;
            var door = city.MeetingDoor;
            pc.Teleport(door.TransformPoint(bat?-1.03f:1.03f,.05f,1.28f),Quaternion.LookRotation(-door.forward));
            yield return new WaitForSeconds(.5f);
            yield return Swap();
            if (buyer.Gear.Kind != kind) { Debug.LogError($"Weapons pickup failed {kind} nearby={night.Nearby(buyer).Kind} held={buyer.Gear.Kind} fall={pc.IsFallen} position={door.InverseTransformPoint(pc.transform.position)}"); continue; }
            for(int mode=0;mode<2;mode++)
            {
                view.FirstPerson = mode==0;
                pc.Teleport(door.TransformPoint(0,.05f,1.25f),Quaternion.LookRotation(-door.forward));
                yield return new WaitForSeconds(.65f);
                ScreenCapture.CaptureScreenshot($"Logs/weapon-{kind}-{mode}.png");
                yield return new WaitForSeconds(.3f);
                pc.Teleport(pad.transform.position+Vector3.up*1.6f,Quaternion.identity);
                yield return new WaitForSeconds(.45f);
                view.enabled=false;
                Vector3 origin=pc.transform.position+Vector3.up*.38f;
                Vector3 at=origin+Vector3.forward*(bat?1.45f:8);
                Camera.main.transform.LookAt(at);
                for(int pass=0;pass<2;pass++)
                {
                    body.position=at;
                    body.rotation=Quaternion.identity;
                    body.linearVelocity=body.angularVelocity=Vector3.zero;
                    wall.transform.position=(origin+at)*.5f;
                    wall.SetActive(pass==0);
                    int points=night.Chaos;
                    int rounds=buyer.Gear.Rounds;
                    yield return new WaitForSeconds(.1f);
                    yield return Attack();
                    yield return Attack();
                    yield return new WaitForSeconds(.37f);
                    if (!bat && night.Chaos<points+6) Debug.LogError("Chaos missing pistol points");
                    float speed=body.linearVelocity.magnitude;
                    Debug.Log($"Weapons {kind} mode={mode} wall={pass==0} speed={speed:F1} rounds={buyer.Gear.Rounds}");
                    if ((pass==0 ? speed>.1f : speed<6f || speed>15f) || (!bat && buyer.Gear.Rounds!=rounds-1) ||
                        buyer.GetComponent<PlayerCombat>().FistActive) Debug.LogError("Weapons impact or cooldown failed "+kind);
                    yield return new WaitForSeconds(.47f);
                }
                if (mode == 0)
                {
                    // Wasted: slower between attacks, and the aim wanders off the reticle.
                    float sober = pc.Drunkness.Sobriety, off = 0f;
                    int loaded = buyer.Gear.Rounds;
                    wall.SetActive(false);
                    body.position = Vector3.up * 900f;
                    yield return new WaitForSeconds(.6f);
                    for (int i = 0; i < (bat ? 3 : 2); i++)
                    {
                        pc.Teleport(pad.transform.position+Vector3.up*1.6f,Quaternion.identity);
                        pc.Drunkness.SetSobriety(0f);
                        Camera.main.transform.rotation = Quaternion.identity;
                        yield return Attack();
                        yield return null;
                        off = Mathf.Max(off, Vector3.Angle(buyer.Gear.Aim, Vector3.forward));
                        if (buyer.Gear.Pace < 1.65f) Debug.LogError("Weapons drunk pace failed " + kind);
                        yield return new WaitForSeconds(.95f);
                    }
                    Debug.Log($"Weapons wasted {kind} aim off by {off:F1} degrees, pace {buyer.Gear.Pace:F2}");
                    if (off < 1f || off > 14f) Debug.LogError("Weapons drunk aim failed " + kind);
                    if (!bat) { night.SetTestRounds(buyer.OwnerClientId, loaded); }
                    pc.Drunkness.SetSobriety(sober);
                    pc.Teleport(pad.transform.position+Vector3.up*1.6f,Quaternion.identity);
                    Camera.main.transform.LookAt(at);
                    yield return new WaitForSeconds(.5f);
                }
                if (bat)
                {
                    // Mirror the grip, stop partway through the windup, draw back
                    // and whip across. Compare that with a deliberate slow push.
                    var combat = buyer.GetComponent<PlayerCombat>();
                    float sign = mode == 0 ? -1 : 1;
                    for (int fast = 0; fast < 2; ++fast)
                    {
                        body.position = at;
                        body.rotation = Quaternion.identity;
                        body.linearVelocity = body.angularVelocity = Vector3.zero;
                        input.PunchOverride = mode == 0;
                        input.RightPunchOverride = mode == 1;
                        yield return Attack();
                        yield return new WaitForSeconds(.22f);
                        combat.SteerFist(new Vector2(sign * 5, 4), Time.deltaTime);
                        yield return new WaitForSeconds(.15f);
                        combat.SteerFist(new Vector2(-sign * 6, -4), Time.deltaTime);
                        yield return new WaitForSeconds(.16f);
                        if (!buyer.BatBusy || body.linearVelocity.sqrMagnitude > .01f)
                            Debug.LogError("Bat struck during a held windup");
                        if (fast == 1)
                        {
                            var grip = buyer.WeaponPose(buyer.Gear);
                            var tip = WeaponModel.HandToPivot(grip) + grip.rotation * Vector3.up * .76f;
                            var screen = Camera.main.WorldToViewportPoint(tip);
                            Debug.Log($"Weapons draw mode={mode} tip={screen:F3}");
                            if (screen.z <= 0 || screen.x < .02f || screen.x > .98f || screen.y < .02f || screen.y > .98f)
                                Debug.LogError("Bat tip outside view at full draw");
                            ScreenCapture.CaptureScreenshot($"Logs/bat-draw-{mode}.png");
                            yield return null;
                            combat.SteerFist(Vector2.right * (sign * 44), Time.deltaTime);
                            yield return new WaitForSeconds(.084f);
                            ScreenCapture.CaptureScreenshot($"Logs/bat-impact-{mode}.png");
                        }
                        else
                        {
                            for (int k = 0; k < 24; ++k)
                            {
                                combat.SteerFist(Vector2.right * sign, Time.deltaTime);
                                yield return new WaitForSeconds(.035f);
                            }
                        }
                        input.PunchOverride = input.RightPunchOverride = null;
                        yield return new WaitForSeconds(.48f);
                        Vector3 v = body.linearVelocity;
                        Debug.Log($"Weapons drag mode={mode} fast={fast} velocity={v} speed={v.magnitude:F2}");
                        if (buyer.BatBusy || (fast == 0 ? v.magnitude > .1f : v.x * sign < 3 || v.magnitude < 7))
                            Debug.LogError("Bat speed or direction failed");
                    }
                }
                view.enabled=true;
            }
            pc.Teleport(pad.transform.position + Vector3.up*1.6f + Vector3.right*(bat?-3f:3f),Quaternion.identity);
            yield return new WaitForSeconds(.35f);
            yield return Swap();
            if (buyer.Armed) Debug.LogError("Weapons drop failed");
            yield return Swap();
            if (buyer.Gear.Kind!=kind || (!bat && buyer.Gear.Rounds!=2)) Debug.LogError("Weapons re-equip failed");
            if (!bat)
            {
                buyer.ServerSetMix(default(DrinkMix).Pour(Drinks.Get(DrinkType.Fireball),Mixer.SparkDust));
                input.ShoveOverride = true;
                yield return Attack(); // simultaneous inputs consume just one round
                input.ShoveOverride = false;
                yield return new WaitForSeconds(.1f);
                if (!buyer.FireInFlight || buyer.Gear.Rounds!=1 || buyer.FireCooldown <= 0 || buyer.FireCooldown > 1.3f)
                    Debug.LogError("Weapons fireball shot failed");
                yield return new WaitForSeconds(.4f);
                input.ShoveOverride = true;
                yield return null;
                input.ShoveOverride = false;
                if (buyer.Gear.Rounds!=1) Debug.LogError("Weapons fireball bypassed cooldown");
                yield return Attack();
                yield return new WaitForSeconds(.5f);
                double ready=buyer.Gear.Ready;
                yield return Attack();
                if (buyer.Gear.Rounds!=0 || buyer.Gear.Ready!=ready) Debug.LogError("Weapons empty pistol fired");
                view.FirstPerson = true;
                var bar = city.Bars[0].transform;
                pc.Teleport(bar.TransformPoint(1.02f,0,3.4f),Quaternion.LookRotation(-bar.forward));
                yield return new WaitForSeconds(.6f);
                ScreenCapture.CaptureScreenshot("Logs/ammo-box.png");
                yield return new WaitForSeconds(.3f);
                pc.Teleport(bar.TransformPoint(1.02f,0,1),Quaternion.LookRotation(-bar.forward));
                yield return new WaitForSeconds(.4f);
                if (buyer.Gear.Reserve!=6) Debug.LogError("Weapons ammo pickup failed");
                StartCoroutine(CaptureReload("first"));
                yield return new WaitForSeconds(.35f);
                yield return Attack();
                ScreenCapture.CaptureScreenshot("Logs/ammo-reload.png");
                if (buyer.Gear.ReloadUntil==0 || buyer.Gear.Rounds!=0) Debug.LogError("Weapons reload delay failed");
                yield return new WaitForSeconds(1);
                if (buyer.Gear.Rounds!=6 || buyer.Gear.Reserve!=0) Debug.LogError("Weapons transfer failed");
                var other = city.Bars[2].transform;
                pc.Teleport(other.TransformPoint(1.02f,0,1),Quaternion.LookRotation(other.forward));
                yield return new WaitForSeconds(.45f);
                if (buyer.Gear.Reserve != 6) Debug.LogError($"Weapons second box failed {other.InverseTransformPoint(pc.transform.position)}");
                pc.Teleport(pad.transform.position + Vector3.up*1.6f + Vector3.right*3f,Quaternion.identity);
                yield return new WaitForSeconds(.4f);
                yield return Attack();
                yield return new WaitForSeconds(.55f);
                yield return Swap();
                yield return Swap();
                if (buyer.Gear.Rounds!=5 || buyer.Gear.Reserve!=6) Debug.LogError("Weapons ammo handoff failed");
                pc.Teleport(city.Home.position,Quaternion.identity);
                yield return new WaitForSeconds(1);
                night.ServerPlayerReachedHome(buyer.OwnerClientId);
                buyer.UseTestLocker(); // reload persisted data
                if (buyer.Armed || buyer.Stash.Pistols!=1 || buyer.Stash.Loaded!=5 || buyer.Stash.Spare!=6)
                    Debug.LogError($"Weapons extraction failed {buyer.Stash.Pistols} guns {buyer.Stash.Loaded}+{buyer.Stash.Spare}");
                night.CompleteHome();
                night.StartNextNight();
                yield return new WaitForSeconds(2);
                buyer.CycleLoadout();
                yield return new WaitForSeconds(.4f);
                ScreenCapture.CaptureScreenshot("Logs/ammo-locker.png");
                yield return new WaitForSeconds(.4f);
                night.StartRun();
                yield return new WaitForSeconds(.5f);
                if (buyer.Gear.Rounds!=5 || buyer.Gear.Reserve!=6 || buyer.Stash.Pistols!=0)
                    Debug.LogError("Weapons withdrawal failed");
                view.FirstPerson = false;
                yield return new WaitForSeconds(.45f);
                yield return CaptureReload("third");
                yield return new WaitForSeconds(.4f);
                if (buyer.Gear.Rounds!=6 || buyer.Gear.Reserve!=5) Debug.LogError("Weapons partial reload failed");
                night.CompleteRun();
                night.CompleteHome();
                night.StartNextNight();
                yield return new WaitForSeconds(1);
                buyer.UseTestLocker();
                if (buyer.Armed || buyer.Stash.Pistols!=0) Debug.LogError("Weapons failed run duplicated gun");
                night.StartRun();
            }
            else yield return Swap();
        }
        // Regeneration replaces the shared pair and must release a previous holder.
        n.Seed = 7654;
        state.Value = n;
        yield return new WaitForSeconds(2);
        view.FirstPerson = false;
        yield return new WaitForSeconds(.5f);
        ScreenCapture.CaptureScreenshot("Logs/weapons-alternate.png");
        yield return new WaitForSeconds(.3f);
        if (buyer.Armed || night.Nearby(buyer).Kind == WeaponKind.None) Debug.LogError("Weapons reset failed");
        Debug.Log("Weapons review complete");
    }

    bool restore;
    bool original;
    ThirdPersonCamera view;
    void OnDisable()
    {
        if (restore && view) view.FirstPerson = original;
    }

    IEnumerator Rewards(NightManager night)
    {
        var buyer = NetworkPlayer.Local;
        buyer.SkipProfileSave = true;
        int lifetime = buyer.LifetimeEarnings;
        var input = buyer.GetComponent<PlayerInputReader>();
        var pc = buyer.Controller;
        var city = CityGenerator.Instance;
        view = pc.CameraRig;
        original = view.FirstPerson;
        restore = true;
        var state = (NetworkVariable<NightManager.NightInfo>)typeof(NightManager).GetField("_night",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(night);
        var n = night.Night; n.Kind = NightKind.None; n.Goal = NightGoal.None;
        n.Seed = 7654;
        n.Theme = 0;
        state.Value = n;
        yield return new WaitForSecondsRealtime(2);
        ScreenCapture.CaptureScreenshot("Logs/reward-briefing.png");
        yield return new WaitForSeconds(.4f);
        night.StartRun();
        yield return new WaitForSeconds(.5f);
        // Compare a real dash, a boosted dash and the compulsory rebound on an open pad.
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.transform.position = new Vector3(0,80,0);
        pad.transform.localScale = new Vector3(32,1,32);
        float baseline = 0;
        foreach (var additive in new[]{Mixer.Plain,Mixer.SparkDust,Mixer.Jellybeans})
        {
            var drink = additive == Mixer.Jellybeans ? DrinkType.Stout : DrinkType.Tequila;
            buyer.ServerSetMix(default(DrinkMix).Pour(Drinks.Get(drink),additive));
            pc.Teleport(pad.transform.position + Vector3.up*1.6f,Quaternion.identity);
            yield return new WaitForSeconds(.5f);
            input.JumpOverride = input.HoldJumpOverride = true;
            yield return new WaitForSeconds(.17f);
            input.DodgeOverride = true;
            yield return null;
            yield return new WaitForFixedUpdate();
            input.DodgeOverride = input.HoldJumpOverride = false;
            float distance = 0, upward = 0;
            for (int tick=0; tick<16; tick++)
            {
                yield return new WaitForFixedUpdate();
                distance = Mathf.Max(distance,Vector3.ProjectOnPlane(pc.transform.position-pad.transform.position,Vector3.up).magnitude);
                upward = Mathf.Max(upward,pc.Velocity.y);
            }
            if (additive==Mixer.Plain) baseline = distance;
            if (baseline < 2 || (additive==Mixer.SparkDust && distance < baseline*1.7f) ||
                (additive==Mixer.Jellybeans && upward < 6f)) Debug.LogError($"Rewards movement failed {additive}");
            Debug.Log($"Rewards movement {additive} range={distance:F2} upward={upward:F2}");
        }
        buyer.ServerSetMix(default);
        Destroy(pad);
        int initial = buyer.Cash, tips = 0, seen = 0;
        var stops = new List<int>();
        for (int i=0; i<3; i++)
        {
            view.FirstPerson = i != 1;
            var bar = city.Bars[i];
            var order = Drinks.MenuFor(n.Seed,i)[0];
            pc.Teleport(bar.OrderPoint.position + Vector3.up*.06f, Quaternion.LookRotation(-bar.OrderPoint.forward));
            int pays = BarConcept.Tip - night.Price(order,i,buyer.OwnerClientId,(Mixer)i);
            if (night.Concept(i).Night == HouseNight.BigTipper) tips += 50;
            yield return new WaitForSeconds(.6f);
            input.InteractOverride = true;
            yield return null;
            input.InteractOverride = false;
            yield return new WaitForSeconds(.3f);
            for (int press=0; press<i; press++)
            {
                input.ShoveOverride = true;
                yield return null;
                input.ShoveOverride = false;
                yield return null;
            }
            yield return new WaitForSeconds(.25f);
            ScreenCapture.CaptureScreenshot($"Logs/reward-menu-{i}.png");
            yield return new WaitForSeconds(.2f);
            night.RequestBuy(DrinkType.Water,i,Mixer.SparkDust);
            night.RequestBuy(order,i,(Mixer)99);
            input.MenuOverride = 0;
            yield return null;
            input.MenuOverride = -1;
            yield return new WaitForSeconds(.3f);
            night.RequestBuy(order,i);
            night.StartRun(); // stale duplicate request must not wipe the run
            yield return new WaitForSeconds(.3f);
            initial += pays;
            if ((i>0 && !buyer.Discovered(order,(Mixer)i)) || buyer.Cash != initial || buyer.Mix.Additive != (Mixer)i || night.Earnings() != new[]{50,150,275}[i] + tips)
                Debug.LogError($"Rewards failed stop {i} cash={buyer.Cash} mixer={buyer.Mix.Additive} total={night.Earnings()}");
            stops.Add(night.Earnings() - seen);
            seen = night.Earnings();
            ScreenCapture.CaptureScreenshot($"Logs/reward-run-{i}.png");
            yield return new WaitForSeconds(.3f);
        }
        if (night.Earnings(securedOnly:true) != 0 || buyer.Bank != 0) Debug.LogError("Rewards banked early");
        night.RequestBuy(DrinkType.Water,2);
        yield return new WaitForSeconds(.3f);
        if (buyer.Mix.Additive != Mixer.Plain || night.Earnings()!=275+tips) Debug.LogError("Rewards water failed");
        // Every stop pays more the drunker you get home.
        int paid = stops.Sum(r => Sloshed.Pay(r,Sloshed.Tier(pc.Drunkness.Drunk)));
        pc.Teleport(city.Home.position,Quaternion.identity);
        yield return new WaitForSeconds(1);
        night.ServerPlayerReachedHome(buyer.OwnerClientId);
        if (night.CurrentPhase != NightPhase.Home || buyer.Bank!=paid || buyer.LifetimeEarnings!=lifetime+paid)
            Debug.LogError($"Rewards extraction failed {night.CurrentPhase} bank={buyer.Bank}");
        ScreenCapture.CaptureScreenshot("Logs/reward-home.png");
        yield return new WaitForSeconds(.4f);
        night.CompleteHome();
        yield return new WaitForSeconds(.3f);
        night.StartNextNight();
        yield return new WaitForSeconds(2);
        if (night.Earnings()!=0 || buyer.Cash!=night.StartingCash+Mathf.Min(NetworkPlayer.WalletCap,paid/150*5) || !buyer.Mix.Empty)
            Debug.LogError("Rewards next night failed");
        night.StartRun();
        yield return new WaitForSeconds(.4f);
        pc.Teleport(city.Bars[0].OrderPoint.position + Vector3.up*.06f,Quaternion.identity);
        yield return new WaitForSeconds(.4f);
        night.RequestBuy(Drinks.MenuFor(night.Night.Seed,0)[0],0);
        yield return new WaitForSeconds(.3f);
        var start = (NetworkVariable<double>)typeof(NightManager).GetField("_runStart",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(night);
        start.Value = night.NetworkManager.ServerTime.Time - 719;
        if (!night.BarsOpen) Debug.LogError("Bars closed before minute 12");
        start.Value -= 1;
        if (night.BarsOpen || night.ClockMinutes < night.LastCallMinutes) Debug.LogError("Last call missed at minute 12");
        start.Value -= 179;
        if (night.ClockMinutes >= night.SunriseMinutes) Debug.LogError("Sunrise before minute 15");
        start.Value -= 1; // cross sunrise with the second haul still outside
        yield return new WaitForSeconds(.5f);
        if (night.CurrentPhase != NightPhase.Home || night.Earnings()!=(night.Concept(0).Night==HouseNight.BigTipper ? 100 : 50) || night.Earnings(securedOnly:true)!=0 || buyer.Bank!=paid || buyer.LifetimeEarnings!=lifetime+paid)
            Debug.LogError("Rewards unbanked loss failed");
        ScreenCapture.CaptureScreenshot("Logs/reward-loss.png");
        yield return new WaitForSeconds(.4f);
        Debug.Log($"Rewards complete bank={buyer.Bank} bonus={buyer.WalletBonus} forfeited={night.Earnings()}");
    }

    IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(2);
        var nm = NetworkManager.Singleton;
        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1",7777,"127.0.0.1");
        nm.StartHost();
        float deadline = Time.realtimeSinceStartup + 60;
        while ((!NetworkPlayer.Local || !CityGenerator.Instance || !CityGenerator.Instance.MeetingDoor) && Time.realtimeSinceStartup < deadline) yield return null;
        if (!NetworkPlayer.Local || !CityGenerator.Instance || !CityGenerator.Instance.MeetingDoor)
        {
            Debug.LogError("DiveReview failed to start a local city");
            EditorApplication.ExitPlaymode();
            yield break;
        }
        var night = NightManager.Instance;
        if (SessionState.GetBool(StreetKey,false))
        {
            SessionState.SetBool(StreetKey,false);
            yield return Encounters(night);
            EditorApplication.ExitPlaymode();
            yield break;
        }
        if (SessionState.GetBool(GearKey,false))
        {
            SessionState.SetBool(GearKey,false);
            yield return Weapons(night);
            EditorApplication.ExitPlaymode();
            yield break;
        }
        if (SessionState.GetBool(LoopKey,false))
        {
            SessionState.SetBool(LoopKey,false);
            yield return Rewards(night);
            EditorApplication.ExitPlaymode();
            yield break;
        }
        // Inspect the actual host spawn before the fixed-seed review overrides it.
        yield return new WaitForSecondsRealtime(1.5f);
        var opening = CityGenerator.Instance;
        var player = NetworkPlayer.Local.Controller.transform;
        Vector3 delta = opening.MeetingDoor.InverseTransformPoint(player.position);
        float facing = Vector3.Dot(player.forward, -opening.MeetingDoor.forward);
        Debug.Log($"DiveReview opening {opening.MeetingBarName} seed={night.Night.Seed} door offset={delta} facing={facing:F2}");
        if (opening.MeetingBarName != "THE DIVE" || Mathf.Abs(delta.x) > .4f || Mathf.Abs(delta.z-1.25f) > .4f || facing < .9f)
            Debug.LogError("DiveReview host did not spawn facing The Dive on the sidewalk");
        ScreenCapture.CaptureScreenshot("Logs/dive-spawn.png");
        yield return new WaitForSecondsRealtime(.4f);
        var state = (NetworkVariable<NightManager.NightInfo>)typeof(NightManager).GetField("_night",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(night);
        var n = night.Night; n.Kind = NightKind.None; n.Goal = NightGoal.None;
        n.Seed = 12345; n.Theme = 0;
        state.Value = n;
        yield return new WaitForSecondsRealtime(3);
        var city = CityGenerator.Instance;
        var door = city.MeetingDoor;
        var pc = NetworkPlayer.Local.Controller;
        view = FindAnyObjectByType<ThirdPersonCamera>();
        var input = pc.GetComponent<PlayerInputReader>();
        input.LookDegreesOverride = Vector2.zero;
        original = view.FirstPerson;
        restore = true;
        var lot = typeof(CityGenerator).GetField("_meetingLot",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(city);
        Debug.Log($"DiveReview {city.Theme.name} {city.MeetingBarName} width={lot.GetType().GetField("w").GetValue(lot)} spots={city.PatronSpots.Count} {Screen.width}x{Screen.height}");
        night.StartRun();
        for (int i=0;i<4;i++)
        {
            view.FirstPerson = i != 2;
            Vector3 pos = door.position - Vector3.up * .92f - door.forward * (i==0 ? 2.3f : i==1 ? 5.5f : i==2 ? 6.6f : 0);
            if (i==3) pos = city.MeetingOrderPoint.position + door.forward * 1.55f - Vector3.up * .92f;
            pc.Teleport(pos, Quaternion.LookRotation(-door.forward));
            yield return new WaitForSecondsRealtime(1.5f);
            ScreenCapture.CaptureScreenshot($"Logs/dive-{i}.png");
            if (i==3) Debug.Log($"DiveReview order in range={BartenderNPC.LocalInRange != null}");
            if (i==0)
            {
                var totals = new Dictionary<string,int>();
                foreach (var sk in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))
                {
                    if (!sk.isVisible || !sk.sharedMesh) continue;
                    var tag = sk.GetComponentInParent<DivePatron>() ? "guests" : "other";
                    totals.TryGetValue(tag,out int v);
                    totals[tag] = v + sk.sharedMesh.vertexCount;
                }
                foreach(var pair in totals) Debug.Log($"DiveReview visible {pair.Key} vertices={pair.Value}");
            }
            yield return new WaitForSecondsRealtime(.45f);
            var frames = new List<float>(1200);
            double batches=0, tris=0;
            float end = Time.realtimeSinceStartup + 4;
            while (Time.realtimeSinceStartup < end)
            {
                frames.Add(Time.unscaledDeltaTime*1000);
                batches += UnityStats.batches; tris += UnityStats.triangles;
                yield return null;
            }
            frames.Sort();
            int count = frames.Count;
            Debug.Log($"DiveReview {i} median={frames[count/2]:F2} p95={frames[count*95/100]:F2} ms batches={batches/count:F0} triangles={tris/count:F0}");
        }
        var path = new UnityEngine.AI.NavMeshPath();
        var a = door.position - .96f*Vector3.up;
        var b = city.MeetingOrderPoint.position - .96f*Vector3.up + door.forward*1.1f;
        UnityEngine.AI.NavMesh.CalculatePath(a,b,UnityEngine.AI.NavMesh.AllAreas,path);
        Debug.Log($"DiveReview navigation {path.status}");
        view.FirstPerson = true;
        pc.Teleport(b+Vector3.up*.05f,Quaternion.LookRotation(door.forward));
        yield return new WaitForSecondsRealtime(1.5f);
        ScreenCapture.CaptureScreenshot("Logs/dive-reverse.png");
        yield return new WaitForSecondsRealtime(.5f);
        pc.Teleport(a-door.forward*2.65f+door.right*.68f+Vector3.up*.06f,Quaternion.LookRotation(door.forward-door.right*.3f));
        yield return new WaitForSecondsRealtime(1.15f);
        ScreenCapture.CaptureScreenshot("Logs/dive-approach.png");
        yield return new WaitForSecondsRealtime(.3f);
        pc.Teleport(a+door.forward*2.2f+Vector3.up*.06f,Quaternion.LookRotation(-door.forward));
        yield return new WaitForSecondsRealtime(1.1f);
        ScreenCapture.CaptureScreenshot("Logs/dive-door.png");
        yield return new WaitForSecondsRealtime(.35f);
        foreach (int side in new[] { 1, -1 })
        {
            pc.Teleport(a-door.forward*5.19f+door.right*(side*2.26f)+Vector3.up*.06f,
                Quaternion.LookRotation(door.right*(side*.85f)+door.forward));
            yield return new WaitForSecondsRealtime(1.2f);
            ScreenCapture.CaptureScreenshot(side>0 ? "Logs/dive-league.png" : "Logs/dive-blues.png");
            yield return new WaitForSecondsRealtime(.4f);
        }
        pc.Teleport(b+Vector3.up*.06f,Quaternion.LookRotation(-door.forward));
        yield return new WaitForSecondsRealtime(1.1f);
        ScreenCapture.CaptureScreenshot("Logs/dive-close.png");
        yield return new WaitForSecondsRealtime(.3f);
        int sales = 0;
        void Bought(ulong buyer, DrinkType drink, int venue)
        {
            if (venue == NightManager.MeetingVenue) sales++;
        }
        night.Purchased += Bought;
        var shelf = city.DrinkShelf;
        var camera = Camera.main;
        for (int mode = 0; mode < 2; mode++)
        {
            view.FirstPerson = mode == 0;
            yield return new WaitForSecondsRealtime(.5f);
            yield return new WaitForEndOfFrame();
            view.enabled = false;
            Transform lens = camera.transform;
            Vector3 origin = lens.position;
            for (int slot = 0; slot < Drinks.Shelf.Length; slot++)
            {
                lens.rotation = Quaternion.LookRotation(shelf.AimPoint(slot) - origin);
                yield return null;
                int hit = shelf.Pick(new Ray(origin,lens.forward),pc.transform,out _);
                if (hit != slot || !pc.OrderPointingAt.HasValue)
                    Debug.LogError($"DiveReview shelf {mode}/{slot} picked {hit}, pointing={pc.OrderPointingAt.HasValue}");
            }
            lens.rotation = Quaternion.LookRotation(shelf.AimPoint(0) - origin);
            yield return new WaitForSecondsRealtime(.65f);
            ScreenCapture.CaptureScreenshot($"Logs/drinks-point-{mode}.png");
            yield return new WaitForSecondsRealtime(.35f);
            if (mode == 1)
            {
                // Exercise the shared order/punch button even when the Game view lacks OS focus.
                input.PunchOverride = true;
                input.OrderPressOverride = true;
                yield return null;
                input.OrderPressOverride = false;
                yield return new WaitForSecondsRealtime(.15f);
                if (pc.GetComponent<PlayerCombat>().FistActive)
                    Debug.LogError("DiveReview ordering click raised a fist");
                input.PunchOverride = null;
            }
            view.enabled = true;
        }
        view.FirstPerson = true;
        yield return new WaitForSecondsRealtime(.5f);
        night.Purchased -= Bought;
        Debug.Log($"DiveReview completed orders={sales}");
        if (sales != 1) Debug.LogError("DiveReview expected one shelf purchase");
        var balance = pc.Drunkness;
        var buyer = NetworkPlayer.Local;
        if (buyer.Mix[Trait.Fearless] != 2 || buyer.Mix[Trait.Social] != 1)
            Debug.LogError("DiveReview missing lager traits");
        buyer.Cash = 180;
        buyer.ServerSetMix(default);
        balance.SetSobriety(1);
        int beforeRejected = buyer.Cash;
        night.RequestBuy(DrinkType.Tequila,NightManager.MeetingVenue);
        yield return null;
        if (buyer.Cash != beforeRejected || !buyer.Mix.Empty) Debug.LogError("DiveReview accepted off-menu drink");
        foreach (var order in Drinks.Shelf)
        {
            int cash = buyer.Cash;
            var info = Drinks.Get(order);
            var expected = buyer.Mix.Pour(info);
            night.RequestBuy(order,NightManager.MeetingVenue);
            yield return null;
            if (buyer.Cash != cash-info.Price || !buyer.Mix.Equals(expected) || buyer.Mix.Move != info.Move)
                Debug.LogError($"DiveReview failed purchase {order}");
            if (order == DrinkType.Champagne)
            {
                yield return new WaitForSecondsRealtime(.6f);
                ScreenCapture.CaptureScreenshot("Logs/drinks-mix.png");
                yield return new WaitForSecondsRealtime(.3f);
            }
        }
        if (buyer.Mix[Trait.Fearless]!=2 || buyer.Mix[Trait.Social]!=2 || buyer.Mix[Trait.Wired]!=2)
            Debug.LogError("DiveReview water dilution");
        var turbo = default(DrinkMix).Pour(Drinks.Get(DrinkType.Tequila))
            .Pour(Drinks.Get(DrinkType.EspressoMartini)).Pour(Drinks.Get(DrinkType.Vodka));
        buyer.ServerSetMix(turbo);
        balance.SetSobriety(.53f);
        if (!balance.Combo(Trait.Rowdy,Trait.Wired) || turbo[Trait.Rowdy] != 4)
            Debug.LogError("DiveReview turbo or trait cap failed");
        buyer.ServerSetMix(turbo.Pour(Drinks.Get(DrinkType.Water)));
        balance.SetSobriety(.61f);
        if (balance.Combo(Trait.Rowdy,Trait.Wired)) Debug.LogError("DiveReview turbo threshold failed");

        var lists = new HashSet<string>();
        var kinds = new HashSet<BarKind>();
        for (int venue = 0; venue < 12; venue++)
        {
            var menu = Drinks.MenuFor(n.Seed, venue);
            // Two regulars, the house special and water. A special is poured in one kind of bar only.
            var concept = BarConcept.At(n.Seed, venue);
            if (!lists.Add(string.Join(",",menu)) && venue < 8 || menu.Length != 4 || menu[3] != DrinkType.Water ||
                menu[2] < DrinkType.Volcano || menu[0] >= DrinkType.Volcano || menu[1] >= DrinkType.Volcano || menu[0] == menu[1] ||
                (int)menu[2] - (int)DrinkType.Volcano != (int)concept.Kind || concept.Goods[0] == concept.Goods[1] ||
                venue < 8 && !kinds.Add(concept.Kind))
                Debug.LogError($"DiveReview invalid vendor menu {venue}");
        }
        var all = default(DrinkMix);
        for(int j=0;j<2;j++) all = all.Pour(Drinks.Get(DrinkType.LongIsland));
        buyer.ServerSetMix(all);
        balance.SetSobriety(.56f);
        if (!balance.Liability) Debug.LogError("DiveReview missing Liability");
        foreach(var c in DrinkMix.Combos)
            if (!balance.Combo(c.a,c.b)) Debug.LogError("DiveReview missing " + c.name);
        Debug.Log("DiveReview checked shelf and nine mixes");
        buyer.ServerSetMix(default);
        balance.SetSobriety(.9f);
        pc.Teleport(a-door.forward*7.7f+Vector3.up*.06f,Quaternion.LookRotation(-door.right));
        yield return new WaitForSecondsRealtime(1f);
        ScreenCapture.CaptureScreenshot("Logs/dive-dancing.png");
        yield return new WaitForSecondsRealtime(.7f);
        ScreenCapture.CaptureScreenshot("Logs/dive-dancing2.png");
        yield return new WaitForSecondsRealtime(.5f);
        // Observe the actual consist through a terminal reversal, including its last car.
        var deck = door.root.Find("ElevatedLine/Deck");
        var train = door.root.Find("ElevatedTrains/Train_North");
        if (deck && train)
        {
            view.enabled = false;
            // Static batching can expand renderer bounds. Use the original deck transform.
            float end = deck.position.z + deck.localScale.z * .5f;
            Vector3 stop = new(deck.position.x,deck.position.y,end);
            camera.transform.position = stop + new Vector3(5f,6f,-11f);
            camera.transform.LookAt(stop - Vector3.forward * 1.5f);
            float until = Time.realtimeSinceStartup + 46;
            bool reached = false;
            while (Time.realtimeSinceStartup < until)
            {
                float gap = end - train.position.z;
                if (gap < 2.49f || gap > deck.localScale.z - 46.1f - 2.49f)
                {
                    Debug.LogError($"DiveReview train out of bounds {gap}");
                    break;
                }
                if (!reached && gap < 2.51f)
                {
                    reached = true;
                    ScreenCapture.CaptureScreenshot("Logs/rail-stop.png");
                }
                if (reached && gap > 5f)
                {
                    Debug.Log("DiveReview train reversal passed");
                    break;
                }
                yield return null;
            }
            if (!reached || Time.realtimeSinceStartup >= until) Debug.LogError("DiveReview train missed reversal");
            view.enabled = true;
        }
        else Debug.LogError("DiveReview missing elevated line");
        n.Seed = 7654;
        state.Value = n;
        yield return new WaitForSecondsRealtime(3);
        door = city.MeetingDoor;
        pc.Teleport(door.position - Vector3.up*.92f - door.forward*2.3f,Quaternion.LookRotation(-door.forward));
        yield return new WaitForSecondsRealtime(1.5f);
        ScreenCapture.CaptureScreenshot("Logs/dive-7654.png");
        yield return new WaitForSecondsRealtime(.5f);
        Debug.Log($"DiveReview alternate spots={city.PatronSpots.Count}");
        // Test collision and cooldown in an isolated lane above the same city.
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.transform.position = new Vector3(0,80,0);
        pad.transform.localScale = new Vector3(10,1,30);
        var target = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var dummy = target.AddComponent<Rigidbody>();
        dummy.useGravity = false;
        target.transform.localScale = Vector3.one * 2;
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.localScale = new Vector3(5,4,.3f);
        buyer.ServerSetMix(default(DrinkMix).Pour(Drinks.Get(DrinkType.Fireball)));
        balance.SetSobriety(1);
        input.PunchOverride = false;
        for (int mode=0; mode<2; mode++)
        {
            view.FirstPerson = mode == 0;
            pc.Teleport(pad.transform.position + Vector3.up*1.6f,Quaternion.identity);
            yield return new WaitForSeconds(.6f);
            view.enabled = false;
            var lens = camera.transform;
            var aimAt = pc.transform.position + Vector3.up*.38f + Vector3.forward*10;
            lens.LookAt(aimAt);
            for (int pass=0; pass<2; pass++)
            {
                dummy.linearVelocity = dummy.angularVelocity = Vector3.zero;
                dummy.position = aimAt;
                wall.transform.position = aimAt - Vector3.forward*4;
                wall.SetActive(pass == 0);
                yield return new WaitForSeconds(.1f);
                input.ShoveOverride = true;
                yield return null;
                input.ShoveOverride = false;
                yield return new WaitForSeconds(.22f);
                if (!buyer.FireInFlight) Debug.LogError($"DiveReview missing projectile {mode}/{pass}");
                if (pass == 1) ScreenCapture.CaptureScreenshot($"Logs/fireball-{mode}.png");
                yield return new WaitForSeconds(.6f);
                input.ShoveOverride = true;
                yield return null;
                input.ShoveOverride = false;
                yield return new WaitForSeconds(.05f);
                if (buyer.FireInFlight || buyer.FireCooldown <= 0 || (pass == 0 ? dummy.linearVelocity.magnitude > .1f : dummy.linearVelocity.z < 8f))
                    Debug.LogError($"DiveReview fireball collision or cooldown {mode}/{pass}");
                Debug.Log($"DiveReview fireball mode={mode} blocked={pass==0} speed={dummy.linearVelocity.z:F1}");
                yield return new WaitForSeconds(1.7f);
            }
            view.enabled = true;
        }
        input.PunchOverride = null;
        Destroy(wall);
        Destroy(target);
        view.FirstPerson = original;
        restore = false;
        // Exercise each move on the pad with the same owner inputs as normal play.
        foreach (var drink in new[] { DrinkType.Tequila, DrinkType.Lager, DrinkType.Champagne, DrinkType.EspressoMartini, DrinkType.Stout, DrinkType.Absinthe, DrinkType.IPA, DrinkType.Margarita, DrinkType.LongIsland })
        {
            buyer.ServerSetMix(default(DrinkMix).Pour(Drinks.Get(drink)));
            balance.SetSobriety(1f);
            pc.Teleport(pad.transform.position + Vector3.up*1.6f,Quaternion.identity);
            yield return new WaitForSecondsRealtime(.5f);
            if (drink == DrinkType.Margarita)
            {
                input.DodgeOverride = true;
                yield return new WaitForSeconds(.05f);
                input.DodgeOverride = false;
                yield return new WaitForSeconds(.29f);
                if (!pc.Dodging || pc.Velocity.magnitude < 6f) Debug.LogError("DiveReview slide failed");
                Debug.Log($"DiveReview slide speed={pc.Velocity.magnitude:F1}");
                continue;
            }
            if (drink == DrinkType.LongIsland)
            {
                input.SprintOverride = true;
                input.MoveOverride = Vector2.up;
                yield return new WaitForSeconds(.75f);
            }
            float runSpeed = pc.Velocity.magnitude;
            input.HoldJumpOverride = true;
            input.JumpOverride = true;
            yield return new WaitForSeconds(.18f);
            if (pc.IsGrounded) Debug.LogError("DiveReview no takeoff " + drink);
            if (drink == DrinkType.Tequila || drink == DrinkType.Stout) input.DodgeOverride = true;
            if (drink == DrinkType.Lager || drink == DrinkType.EspressoMartini) input.JumpOverride = true;
            if (drink == DrinkType.Stout)
            {
                yield return null;
                yield return new WaitForFixedUpdate();
            }
            else yield return new WaitForSeconds(.07f);
            if (drink == DrinkType.Absinthe && pc.Velocity.y < 3f) Debug.LogError("DiveReview wings failed");
            if (drink == DrinkType.IPA)
            {
                bool landed = false;
                float deadlineBounce = Time.time + 1.2f;
                while (Time.time < deadlineBounce)
                {
                    if (pc.IsGrounded) landed = true;
                    if (landed && pc.Velocity.y > 2f) break;
                    yield return new WaitForFixedUpdate();
                }
                if (!landed || pc.Velocity.y < 2f) Debug.LogError("DiveReview hops failed");
            }
            if (drink == DrinkType.LongIsland)
            {
                input.SprintOverride = null;
                input.MoveOverride = null;
                if (pc.Velocity.magnitude < runSpeed + 1f) Debug.LogError("DiveReview long jump failed");
            }
            input.DodgeOverride = false;
            if (drink == DrinkType.Stout && pc.Velocity.y > -10f) Debug.LogError("DiveReview heavy drop failed");
            if (drink == DrinkType.EspressoMartini)
            {
                yield return new WaitForSeconds(.12f);
                input.JumpOverride = true;
                yield return new WaitForSeconds(.05f);
                if (pc.Velocity.y < 3f) Debug.LogError("DiveReview double shot failed");
            }
            if (drink == DrinkType.Tequila && !pc.Dodging) Debug.LogError("DiveReview air dash failed");
            if (drink == DrinkType.Lager && pc.Velocity.y < 2f) Debug.LogError("DiveReview double jump failed");
            if (drink == DrinkType.Champagne)
            {
                yield return new WaitForSeconds(.22f);
                if (pc.IsGrounded || pc.Velocity.y < -2.2f) Debug.LogError("DiveReview glide failed");
            }
            Debug.Log($"DiveReview move {drink} velocity={pc.Velocity}");
            input.HoldJumpOverride = false;
        }
        Destroy(pad);
        buyer.ServerSetMix(default);
        var bar = city.Bars[0];
        pc.Teleport(bar.OrderPoint.position + Vector3.up * .06f, Quaternion.LookRotation(-bar.OrderPoint.forward));
        yield return new WaitForSecondsRealtime(1f);
        input.MoveOverride = Vector2.zero;
        input.InteractOverride = true;
        yield return null;
        input.InteractOverride = false;
        yield return new WaitForSecondsRealtime(.5f);
        ScreenCapture.CaptureScreenshot("Logs/drinks-vendor.png");
        yield return new WaitForSecondsRealtime(.3f);
        int before = buyer.Cash;
        input.MenuOverride = 3;
        yield return null;
        input.MenuOverride = -1;
        input.MoveOverride = null;
        yield return new WaitForSecondsRealtime(.4f);
        if (buyer.Cash != before - Drinks.Get(DrinkType.Water).Price || night.HasDrunkAt(bar.Index,buyer.OwnerClientId))
            Debug.LogError("DiveReview vendor water purchase or quota failed");
        else Debug.Log("DiveReview vendor water passed");
        Debug.Log("DiveReview complete");
        EditorApplication.ExitPlaymode();
    }
}

#endif
