#if UNITY_EDITOR
using System.Collections;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Solo host, about 40 s: everything the machine sells, worn, from the front and the back, close up and lying down.
/// Logs/gear_review.txt ("Finished: passed"), Logs/gear_*.png.
/// </summary>
public sealed class GearReview : ReviewStage
{
    protected override string LogName => "gear_review";
    [MenuItem("BarCrawl/Test/Gear Review")]
    static void Run() => Begin<GearReview>();

    protected override IEnumerator Body()
    {
        yield return Until(() => _night.House && _night.House.Contains(_me.transform.position), 5f);
        Vector3 h = _night.House.transform.position, at = h + new Vector3(-1.5f, 1.05f, -2.4f);
        _pc.Teleport(at, Quaternion.Euler(0f, 180f, 0f));
        _pc.CameraRig.FirstPerson = false;
        yield return Wait(.8f);
        (string name, Outfit o)[] sets =
        {
            ("skates", new Outfit { Feet = Ware.Skates, Back = Ware.FannyPack, Hat = Ware.PartyHat, Face = Ware.ClownNose }),
            ("slippers", new Outfit { Feet = Ware.Slippers, Back = Ware.DuckRing, Hat = Ware.Propeller, Face = Ware.EyePatch }),
            ("moon", new Outfit { Feet = Ware.MoonBoots, Back = Ware.KegPack, Hat = Ware.ChefHat, Face = Ware.Disguise }),
            ("pink", new Outfit { Hat = Ware.TopHat, Face = Ware.Snorkel, Colour = Ware.HotPink }),
            ("lime", new Outfit { Hat = Ware.Viking, Colour = Ware.Lime }),
            ("gold", new Outfit { Hat = Ware.Halo, Colour = Ware.Gold }),
            ("disco", new Outfit { Hat = Ware.DiscoBall, Back = Ware.KegPack, Colour = Ware.Gold }),
        };
        var own = _me.Appearance;
        foreach (var (name, o) in sets)
        {
            _me.PutOn(o);
            yield return Wait(.35f);
            var p = _me.transform.position; var f = _me.transform.forward; var r = _me.transform.right;
            View("gear_" + name, p + f * 2.1f + r * .9f + Vector3.up * .35f, p - Vector3.up * .08f, 48f);
            View("gear_" + name + "_back", p - f * 2f + r * 1.1f + Vector3.up * .45f, p - Vector3.up * .08f, 48f);
            var head = _me.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head).position + Vector3.up * .1f;
            View("gear_" + name + "_face", head + f * .85f + r * .35f + Vector3.up * .08f, head, 42f);
            View("gear_" + name + "_nape", head - f * .85f + r * .6f + Vector3.up * .15f, head, 46f);
            if (o.Feet != Ware.None) View("gear_" + name + "_feet", p + f * .75f + r * .55f - Vector3.up * .45f, p - Vector3.up * .82f, 48f);
            int parts = 0;
            foreach (var g in _me.GetComponents<GearView>()) parts++;
            Expect(parts == 1 && _me.Wears(o.Hat), $"{name}: on");
        }
        // A find goes over it, and off again.
        foreach (var find in new[] { Loot.StatueHead, Loot.Pot, Loot.DogHead })
        {
            _me.ServerWear(find);
            yield return Wait(.3f);
            var top = _me.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head).position + Vector3.up * .1f;
            View("gear_find_" + find, top + _me.transform.forward * .9f + _me.transform.right * .4f + Vector3.up * .1f, top, 48f);
            View("gear_find_" + find + "_back", top - _me.transform.forward * .9f + _me.transform.right * .6f + Vector3.up * .2f, top, 48f);
        }
        _me.ServerWear(Loot.None);

        // On the floor, with everything that comes off you.
        foreach (var falls in new[] { Ware.Confetti, Ware.Feathers, Ware.CashShower })
        {
            _me.PutOn(new Outfit { Feet = Ware.Skates, Back = falls == Ware.Feathers ? Ware.KegPack : Ware.DuckRing, Hat = Ware.Viking, Falls = falls });
            yield return Until(() => !_pc.IsFallen && !_pc.IsGettingUp, 5f);
            yield return Wait(.3f);
            _pc.Teleport(at, Quaternion.identity);
            yield return Wait(.2f);
            _pc.Drunkness.ForceFall(_me.transform.forward * 5f, true);
            yield return Wait(.6f);
            var p = _me.transform.position;
            View("gear_fall_" + falls.ToString().ToLowerInvariant(), p + new Vector3(-1.4f, 1.5f, 2.2f), p - Vector3.up * .3f, 62f);
        }
        _me.PutOn(default);
        yield return Wait(.3f);
        Expect(_me.Appearance.Equals(own), "my own clothes are still my own");
    }
}

/// <summary>
/// Solo host, about 60 s: caps, the machine's panel, what each piece of gear does, dares, last orders and what gets home.
/// Never touches the saved caps. Logs/shop_review.txt ("Finished: passed"), Logs/shop_*.png.
/// </summary>
public sealed class ShopReview : ReviewStage
{
    protected override string LogName => "shop_review";
    [MenuItem("BarCrawl/Test/Shop Review")]
    static void Run() => Begin<ShopReview>();

    void Deal(Dare d)
    {
        _night.DareOverride = d;
        typeof(NightManager).GetMethod("ServerDeal", Hidden).Invoke(_night, new object[] { _me });
    }

    // Top speed on a straight run, and how far it takes to stop.
    IEnumerator Sprint(Vector3 from, Vector3 to, float[] result)
    {
        Stand(from, to);
        yield return Wait(.3f);
        _in.MoveOverride = Vector2.up; _in.SprintOverride = true;
        yield return Wait(1.3f);
        result[0] = Flat(_pc.Velocity).magnitude;
        _in.MoveOverride = Vector2.zero; _in.SprintOverride = false;
        var let = _me.transform.position;
        yield return Until(() => Flat(_pc.Velocity).magnitude < .3f, 3f);
        result[1] = Flat(_me.transform.position - let).magnitude;
    }

    IEnumerator Leap(float[] result, bool twice = false)
    {
        yield return Until(() => _pc.IsGrounded && !_pc.IsFallen && !_pc.IsGettingUp, 4f);
        float floor = _me.transform.position.y, top = floor;
        _in.HoldJumpOverride = true; _in.JumpOverride = true;
        for (float t = 0f; t < 1.5f; t += Time.deltaTime)
        {
            if (twice && t > .35f) { _in.JumpOverride = true; twice = false; }
            top = Mathf.Max(top, _me.transform.position.y);
            yield return null;
        }
        _in.HoldJumpOverride = false;
        result[0] = top - floor;
    }

    protected override IEnumerator Body()
    {
        yield return Until(() => _night.House && _night.House.Contains(_me.transform.position), 5f);
        yield return Wait(.6f);
        Expect(Purse.Caps == 0 && _me.Shown.Equals(default), "a pretend purse, empty");
        Expect(_me.Cash == _night.StartingCash, $"the night starts on ${_me.Cash}: no bonus from other nights");
        Vector3 h = _night.House.transform.position;
        View("shop_machine", h + new Vector3(3.6f, 1.75f, 1.2f), h + new Vector3(7f, 1.2f, 2.5f), 62f);

        // The panel.
        yield return House(HouseSpot.Machine, Vector3.right);
        var shop = FindAnyObjectByType<ShopView>();
        Expect(shop && shop.Open && _pc.InputBlocked && _pc.CameraRig.Showcase, "E opens the machine");
        yield return Wait(1.2f);
        shop.Pick(Ware.MoonBoots);
        yield return Wait(.3f);
        shop.Act();
        Expect(!Purse.Owns(Ware.MoonBoots) && _me.Shown.Feet == Ware.MoonBoots && !_me.Wears(Ware.MoonBoots), "no caps: I can try them on, not have them");
        Shot("shop_short"); yield return null;
        _me.ServerCaps(500, CapsFor.Dare);
        yield return Wait(.2f);
        Expect(Purse.Caps == 500, $"{Purse.Caps} caps");
        shop.Pick(Ware.MoonBoots); shop.Act();
        yield return Wait(.2f);
        Expect(Purse.Caps == 410 && _me.Wears(Ware.MoonBoots), "bought, and on straight away");
        yield return Wait(.4f);   // a double click on Buy doesn't take it off again
        shop.Act();
        yield return Wait(.1f);
        Expect(!_me.Wears(Ware.MoonBoots) && Purse.Owns(Ware.MoonBoots), "off again, still mine");
        foreach (var (slot, pick) in new[] { (WareSlot.Back, Ware.KegPack), (WareSlot.Hat, Ware.Viking), (WareSlot.Face, Ware.Disguise), (WareSlot.Colour, Ware.Gold), (WareSlot.Falls, Ware.Confetti) })
        {
            shop.Show(slot); shop.Pick(pick);
            yield return Wait(slot == WareSlot.Falls ? .35f : .9f);
            Shot("shop_" + slot.ToString().ToLowerInvariant()); yield return null;
        }
        yield return Press(); yield return Wait(.4f);
        Expect(!shop.Open && !_pc.InputBlocked && _me.Shown.Equals(default), "closed: what I only tried on is gone");

        // Out there: what the gear does.
        yield return Go(ThemeOf(LootTable.IsVillage), 777);
        TrafficSystem.Harmless = true;
        _night.HunterWakesOverride = 9999f;
        _me.PutOn(new Outfit { Back = Ware.FannyPack });
        yield return Wait(.2f);
        int cash = _me.Cash;
        _night.StartRun();
        yield return Until(() => _night.CurrentPhase == NightPhase.Run, 3f);
        yield return Wait(.8f);
        Expect(_me.Cash == cash + WareTable.FannyCash, $"fanny pack: ${_me.Cash} instead of ${cash}");
        Expect(_me.Challenge.Kind != Dare.None && !_me.Challenge.Done, $"tonight's dare: {Dares.Text(_me.Challenge, _night)}");
        Shot("shop_run"); yield return null;
        _me.SetSobrietyRpc(1f);
        var lane = Lane(_night.City.SpawnPoints[0].position, 13f, out var a, out var b);
        Expect(lane, "a straight bit of sidewalk");
        float[] plain = new float[2], quick = new float[2], jump = new float[1], high = new float[1], boost = new float[1];
        _me.PutOn(default); yield return Sprint(a, b, plain);
        yield return Leap(jump);
        _me.PutOn(new Outfit { Feet = Ware.Skates }); yield return Sprint(a, b, quick);
        Expect(quick[0] > plain[0] * 1.12f && quick[1] > plain[1] * 1.6f, $"skates: {quick[0]:0.0} m/s and {quick[1]:0.0} m to stop, without {plain[0]:0.0} and {plain[1]:0.0}");
        Stand(a, b);
        _me.PutOn(new Outfit { Feet = Ware.MoonBoots }); yield return Wait(.2f); yield return Leap(high);
        _me.PutOn(new Outfit { Back = Ware.KegPack }); yield return Wait(.2f); yield return Leap(boost, true);
        Expect(high[0] > jump[0] * 1.8f, $"moon boots: {high[0]:0.0} m up, without {jump[0]:0.0}");
        Expect(boost[0] > jump[0] + .8f && _pc.BoostWait > 0f, $"keg pack: {boost[0]:0.0} m up");
        float Hurt() { _me.ServerResetHealth(); float full = _me.Health; _me.GetComponent<PlayerCombat>().TakeHit(_me.transform.right * 4f, false, false, hurts: true); return full - _me.Health; }
        _me.PutOn(default); yield return Wait(.2f);
        float bare = Hurt(); yield return Wait(1f);
        float shoved = _me.GetComponent<PlayerCombat>().LastTakenImpulse;
        _me.PutOn(new Outfit { Back = Ware.DuckRing }); yield return Wait(.2f);
        float duck = Hurt();
        Expect(duck < bare * .7f && duck > 0f && _me.GetComponent<PlayerCombat>().LastTakenImpulse > shoved * 1.4f, $"duck: {duck:0} damage instead of {bare:0}, shoved {_me.GetComponent<PlayerCombat>().LastTakenImpulse:0.0} instead of {shoved:0.0}");
        yield return Wait(1f);

        // Dares, each by really doing it.
        int caps = Purse.Caps;
        Deal(Dare.Car); _me.TellCar(); yield return Wait(.2f);
        Expect(_me.Challenge.Done && Purse.Caps == caps + Purse.ForDare, "hit by a car: paid on the spot");
        _me.TellCar(); yield return Wait(.2f);
        Expect(Purse.Caps == caps + Purse.ForDare, "only once");
        Shot("shop_dare"); yield return null;
        Deal(Dare.Falls);
        yield return Until(() => !_pc.IsFallen, 5f); yield return Wait(.2f);
        _pc.Drunkness.ForceFall(_me.transform.forward * 3f, false); yield return Wait(.3f);
        Expect(_me.Challenge.Count == 1 && !_me.Challenge.Done, "one fall of four");
        yield return Until(() => !_pc.IsFallen && !_pc.IsGettingUp, 6f);
        Deal(Dare.Special);
        int bar = _me.Challenge.Bar;
        _pc.Teleport(_night.OrderPoint(bar).position + Vector3.up * 1.05f, Quaternion.identity); yield return Wait(.3f);
        _night.RequestBuy(_night.Concept(bar).Special, bar, Mixer.Plain); yield return Wait(.3f);
        Expect(_me.Challenge.Done, $"{Dares.Text(_me.Challenge, _night)}");
        Deal(Dare.Search);
        int spots = 0;
        for (int i = 0; i < _night.LootSpotsNow.Count && spots < 4; i++)
        {
            var s = _night.LootSpotsNow[i];
            if (s.Used || s.Kind == LootKind.Sack) continue;
            _pc.Teleport(s.Position + Vector3.up * 1.2f + Vector3.right * .4f, Quaternion.identity); yield return Wait(.12f);
            _night.RequestSearch(i); spots++; yield return Wait(.12f);
        }
        Expect(_me.Challenge.Done && spots == 4, $"{spots} bins: {_me.Challenge.Count}/4");
        Deal(Dare.Floor);
        PedestrianBody victim = null;
        foreach (var body in PedestrianSystem.Instance.Bodies) if (body && body.isActiveAndEnabled && !body.Hurt && body.Id < 10000) { victim = body; break; }
        if (victim) { PedestrianNet.ReportHit(victim.Id, Vector3.forward * 12f, PedHitKind.Prop); yield return Wait(.3f); }
        Expect(victim && _me.Challenge.Count == 1, "one stranger of two on the floor");

        // Last orders.
        int one = _night.NextReward(_me.OwnerClientId, Mixer.Plain);
        Clock(500f); yield return Wait(.4f);
        Expect(_night.LastOrders && _night.NextReward(_me.OwnerClientId, Mixer.Plain) == one * 2, $"last orders: ${_night.NextReward(_me.OwnerClientId, Mixer.Plain)} instead of ${one}");
        Shot("shop_orders"); yield return null;
        Clock(545f); yield return Wait(.3f);
        Expect(!_night.LastOrders, "over at last call");

        // Home.
        Deal(Dare.Hammered);
        _me.SetSobrietyRpc(.1f); yield return Wait(.3f);
        int before = Purse.Caps, tonight = Purse.TonightAll;
        _night.ServerPlayerReachedHome(_me.OwnerClientId);
        yield return Wait(1.2f);
        int banked = _night.Earnings(_me.OwnerClientId);
        Expect(_me.Challenge.Done && Purse.Caps == before + banked / Purse.DollarsPerCap + Purse.ForDare, $"home with ${banked}: {Purse.Caps - before} caps, dare included");
        Expect(Purse.Tonight(CapsFor.Haul) == banked / 10 && Purse.TonightAll > tonight, $"the receipt says {Purse.TonightAll}");
        Shot("shop_results"); yield return null;
        caps = Purse.Caps;
        _night.CompleteHome(); yield return Wait(.3f); _night.StartNextNight();
        yield return Until(() => _night.CurrentPhase == NightPhase.Briefing && _night.City.Seed == _night.Night.Seed, 15f);
        yield return Wait(.8f);
        Expect(Purse.Caps == caps && Purse.Owns(Ware.MoonBoots) && _me.Cash == _night.StartingCash, $"next morning: {Purse.Caps} caps, ${_me.Cash}");
        // What would be saved, read back.
        Purse.Wear(Ware.MoonBoots, true);
        string saved = Purse.Pack();
        Purse.Open();
        bool empty = Purse.Caps == 0 && !Purse.Owns(Ware.MoonBoots);
        Purse.Unpack(saved);
        Expect(empty && Purse.Caps == caps && Purse.Worn.Feet == Ware.MoonBoots && Purse.Owns(Ware.MoonBoots), $"saved and read back: {saved}");
        TrafficSystem.Harmless = false;
    }
}
/// <summary>
/// Solo host, about 40 s: the upgrades, bought in the panel and at work, in Core Mode and the full game; clothes from the wardrobe.
/// Pretend caps only. Logs/upgrade_review.txt ("Finished: passed"), Logs/upgrade_*.png.
/// </summary>
public sealed class UpgradeReview : ReviewStage
{
    protected override string LogName => "upgrade_review";
    [MenuItem("BarCrawl/Test/Upgrade Review")]
    static void Run() => Begin<UpgradeReview>();

    protected override IEnumerator Body()
    {
        yield return Until(() => _night.House && _night.House.Contains(_me.transform.position), 5f);
        yield return Wait(.6f);
        float plain = _pc.GetUpTime;
        int cash = _me.Cash;
        yield return House(HouseSpot.Machine, Vector3.right);
        var shop = FindAnyObjectByType<ShopView>();
        Expect(shop && shop.Open && !shop.Clothes, "the machine");
        shop.ShowUpgrades(false); shop.Pick(Perk.Pockets); shop.Act();
        Expect(Purse.Perks[Perk.Pockets] == 0, "no caps, no upgrade");
        _me.ServerCaps(63, CapsFor.Haul);
        yield return Wait(.9f);
        shop.Pick(Perk.Pockets);
        Shot("upgrade_you"); yield return null;
        shop.Act(); shop.Act();
        yield return Wait(.6f);
        Expect(Purse.Perks[Perk.Pockets] == 1 && Purse.Caps == 38 && _me.Cash == cash + PerkTable.PocketCash, $"deep pockets, one level for two clicks, ${cash} to ${_me.Cash}");
        _me.ServerCaps(2000, CapsFor.Haul);
        yield return Wait(.2f);
        foreach (var p in new[] { Perk.Skin, Perk.Skin, Perk.Skin, Perk.Riser, Perk.Riser, Perk.Riser, Perk.FirstRound, Perk.Salts, Perk.Burp, Perk.Party })
        {
            shop.Pick(p); shop.Act();
            yield return Wait(.5f);
        }
        Expect(_me.HealthMax == 145f && _me.Health == 145f, $"thick skin: {_me.Health}/{_me.HealthMax}");
        Expect(_pc.GetUpTime < plain * .62f && _pc.GetUpTime > plain * .5f, $"quick riser: {_pc.GetUpTime:0.00} s, was {plain:0.00}");
        Expect(_me.Has(BarGood.Salts), "salts in my pocket already");
        shop.Pick(Perk.Skin);
        Shot("upgrade_you_owned"); yield return null;

        // The crew's money.
        _night.SetFund(390);
        shop.ShowUpgrades(true); shop.Pick(Perk.Kitty);
        cash = _me.Cash;
        yield return Wait(.2f);
        shop.Act(); shop.Act();
        yield return Wait(.6f);
        Expect(_night.HouseLevel(Perk.Kitty) == 1 && _night.HouseNow.Fund == 190 && _me.Cash == cash + PerkTable.KittyCash, $"the kitty, once: ${_night.HouseNow.Fund} left");
        shop.Pick(Perk.Keg); shop.Act();
        yield return Wait(.5f);
        Shot("upgrade_house"); yield return null;
        // Stick or keys.
        var from = shop.PickedPerk;
        shop.Nav(new Vector2Int(0, 1));
        Expect(shop.PickedPerk != from, "down goes one down");
        shop.Nav(new Vector2Int(1, 0));
        Expect(shop.PickedPerk == null && shop.Slot == WareSlot.Feet, "right turns the page");
        yield return Press(); yield return Wait(.4f);
        Expect(!shop.Open, "closed");
        for (int i = 0; i < 3; i++) { yield return House(HouseSpot.Keg, new Vector3(-1f, 0f, .6f)); yield return Wait(.6f); }
        Expect(_me.Pregames == 2, $"bigger keg: {_me.Pregames} on the house, not three");

        // The wardrobe, and through to the special pieces.
        yield return House(HouseSpot.Wardrobe, Vector3.back);
        yield return Wait(1f);
        Shot("upgrade_wardrobe"); yield return null;
        FindAnyObjectByType<WardrobeView>().transform.Find("Wardrobe/Special").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        yield return Wait(.6f);
        Expect(shop.Open && shop.Clothes, "special pieces");
        foreach (var w in new[] { Ware.Cowboy, Ware.BeerHelmet, Ware.Monocle, Ware.Royal })
        {
            shop.Show(WareTable.Get(w).Slot); shop.Pick(w);
            yield return Wait(.9f);
            Shot("upgrade_wear_" + w.ToString().ToLowerInvariant()); yield return null;
        }
        shop.Show(WareSlot.Hat); shop.Pick(Ware.Cowboy); shop.Act();
        yield return Press(); yield return Wait(.4f);
        Expect(_me.Wears(Ware.Cowboy) && _me.Shown.Hat == Ware.Cowboy && _me.Shown.Colour == Ware.None, "bought the hat, only tried the rest");

        // The full game keeps all of it.
        int seed = _night.Night.Seed;
        _night.SetCoreMode(false);
        yield return Until(() => _night.Night.Seed != seed && _night.City.Seed == _night.Night.Seed && CityNavMesh.Ready, 25f);
        yield return Wait(1f);
        Expect(!CoreMode.On && _me.Wears(Ware.Cowboy) && _me.HealthMax == 145f && _me.Has(BarGood.Salts), "same hat, same skin, salts again in the full game");
        Expect(_me.Cash == _night.StartingCash + _me.WalletBonus + PerkTable.PocketCash + PerkTable.KittyCash, $"starts on ${_me.Cash}");
        _night.StartRun();
        yield return Until(() => _night.CurrentPhase == NightPhase.Run, 3f);
        int bar = 0;
        for (int i = 0; i < _night.City.Bars.Count; i++) if (_night.Concept(i).Night is not (HouseNight.HappyHour or HouseNight.OnTheHouse)) { bar = i; break; }
        var drink = _night.Concept(bar).Special;
        int full = Drinks.Get(drink).Price;
        Expect(_night.Price(drink, bar, _me.OwnerClientId) == Mathf.Max(1, full / 2), $"first round: ${_night.Price(drink, bar, _me.OwnerClientId)} instead of ${full}");
        _pc.Teleport(_night.OrderPoint(bar).position + Vector3.up * 1.05f, Quaternion.identity); yield return Wait(.3f);
        _night.RequestBuy(drink, bar, Mixer.Plain);
        yield return Wait(1.6f);
        Expect(_night.Price(drink, bar, _me.OwnerClientId) >= full, "the next one costs what it costs");
        int caps = Purse.Caps;
        _night.TestEarn(_me.OwnerClientId, 200);
        _night.ServerPlayerReachedHome(_me.OwnerClientId);
        yield return Wait(.8f);
        Expect(Purse.Caps >= caps + 20, $"full game pays caps too: +{Purse.Caps - caps}");
        Shot("upgrade_results"); yield return null;
    }
}
#endif
