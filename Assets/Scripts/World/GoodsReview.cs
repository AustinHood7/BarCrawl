#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

/// <summary>What the two reviews of the bars' own things share.</summary>
public abstract class GoodsStage : ReviewStage
{
    protected readonly List<string> _told = new();
    protected void Listen() => _night.StreetResult += (line, _) => _told.Add(line);
    protected bool Told(string part) => _told.Any(t => t.Contains(part));

    protected IEnumerator Press()
    {
        _in.CoverOverride = true; yield return null; yield return null; _in.CoverOverride = false; yield return Wait(.25f);
    }
    protected IEnumerator Out()
    {
        _night.StartRun();
        yield return Until(() => _night.CurrentPhase == NightPhase.Run, 4f);
        yield return Wait(.4f);
    }
}

/// <summary>
/// Every kind of bar and everything it sells (Core Mode, solo host, about 40 s): nothing is sold in two kinds, each thing is on
/// its shelf, can be bought, does what it says and runs out. Then the rumours, and how much there is to find between two bars.
/// Logs/goods.txt, Logs/goods_*.png.
/// </summary>
public sealed class GoodsReview : GoodsStage
{
    protected override string LogName => "goods";
    [MenuItem("BarCrawl/Test/Goods Review")]
    static void Menu() => Begin<GoodsReview>();

    protected override IEnumerator Body()
    {
        Listen();
        var sellers = new Dictionary<BarGood, HashSet<BarKind>>();
        foreach (BarKind k in System.Enum.GetValues(typeof(BarKind))) foreach (var g in BarConcept.GoodsOf(k)) { if (!sellers.TryGetValue(g, out var who)) sellers[g] = who = new(); who.Add(k); }
        Expect(sellers.Values.All(w => w.Count == 1) && sellers.Keys.All(CoreMode.Sells), $"{sellers.Count} things, each in one kind of bar only");
        int bad = 0;
        for (int i = 0; i < 400; i++) { int seed = 1000 + i * 977; if (!BarConcept.Any(seed, 5, BarConcept.Heard(seed, 5))) bad++; }
        Expect(bad == 0, "400 rumours, all true");

        var left = new HashSet<BarKind>((BarKind[])System.Enum.GetValues(typeof(BarKind)));
        int city = 0;
        var between = new List<int>();
        for (int seed = 6100; left.Count > 0 && city < 4; seed++)
        {
            int fresh = left.Count(k => BarConcept.Any(seed, 5, k));
            if (fresh < Mathf.Min(left.Count, city == 0 ? 5 : 3)) continue;
            yield return Go(city++ % _night.City.ThemeCount, seed);
            yield return Out();
            Between(between);
            for (int b = 0; b < _night.City.Bars.Count; b++)
                if (left.Remove(_night.Concept(b).Kind)) yield return Shop(b);
            _night.CompleteRun(); yield return Wait(.3f); _night.CompleteHome(); yield return Wait(.3f);
            int was = _night.Night.Seed;
            _night.StartNextNight();
            yield return Until(() => _night.InHouse && _night.Night.Seed != was && _night.City.Seed == _night.Night.Seed && CityNavMesh.Ready, 20f);
            Expect(_me.Goods == 0 && Enumerable.Range(0, 5).All(b => !_night.Sold(b, 0) && !_night.Sold(b, 1)), "next night: empty pockets, full shelves");
        }
        Expect(left.Count == 0, "every kind visited");
        between.Sort();
        Expect(between[between.Count / 2] >= 2, $"places to search within 12 m of the way to the nearest bar: {string.Join(" ", between)} (middle {between[between.Count / 2]})");
    }

    void Between(List<int> counts)
    {
        var path = new UnityEngine.AI.NavMeshPath(); var c = new Vector3[128];
        var bars = _night.City.Bars;
        foreach (var bar in bars)
        {
            var next = bars.Where(o => o != bar).OrderBy(o => Flat(o.transform.position - bar.transform.position).magnitude).First();
            int n = CityNavMesh.Path(bar.transform.position, next.transform.position, path, c, out _), found = 0;
            for (int i = 0; i < _night.LootSpotsNow.Count; i++)
            {
                Vector3 at = _night.LootSpotsNow[i].Position; float near = 99f;
                for (int k = 1; k < n; k++) { Vector3 a = c[k - 1], d = c[k] - a; near = Mathf.Min(near, Flat(at - a - d * Mathf.Clamp01(Vector3.Dot(at - a, d) / Mathf.Max(.01f, d.sqrMagnitude))).magnitude); }
                if (near < 12f) found++;
            }
            counts.Add(found);
        }
        int risky = 0, sure = 0; for (int i = 0; i < _night.LootSpotsNow.Count; i++) { if (_night.LootSpotsNow[i].Risky) risky++; if (_night.LootSpotsNow[i].Item != Loot.None) sure++; }
        Note($"{_night.Theme.displayName}: {_night.LootSpotsNow.Count} places to search, {risky} down alleys and such, {sure} with something that belongs there");
    }

    IEnumerator Shop(int b)
    {
        var bar = _night.City.Bars[b]; var c = _night.Concept(b);
        Stand(bar.OrderPoint.position - Vector3.up, bar.Shelf.transform.position);
        yield return Wait(.5f);
        View($"goods_{c.Kind}", bar.OrderPoint.position + Vector3.up * .55f, bar.Shelf.transform.position - Vector3.up * .3f, 58f);
        for (int g = 0; g < c.Goods.Length; g++)
        {
            var good = c.Goods[g]; var info = BarGoods.Get(good);
            _me.ServerLoseKit(); _me.ServerWear(Loot.None); _me.ServerClearGoods();
            _me.Cash = 100; float hp = _me.Health;
            if (good == BarGood.Pie) { _me.TakeDamage(40f); hp = _me.Health; }
            if (good == BarGood.Buyer)
            {
                string nothing = _night.WhyNot(b, g, _me);
                _me.ServerTake(Loot.Torch); string torch = _night.WhyNot(b, g, _me); _me.ServerLoseKit();
                _me.ServerTake(Loot.Leash);
                _night.RequestGood(b, g); yield return Wait(.3f);
                Expect(nothing != null && torch != null && _me.Kit.Hand == Loot.None && _me.Cash == 100 + 2 * LootTable.Worth(Loot.Leash), $"{c.Kind}: the buyer paid ${_me.Cash - 100} for a leash; empty hands: \"{nothing}\", a torch: \"{torch}\"");
                continue;
            }
            Expect(_night.WhyNot(b, g, _me) == null, $"{c.Kind}: {info.Name} for ${info.Price} {_night.WhyNot(b, g, _me)}");
            _night.RequestGood(b, g);
            yield return Wait(.3f);
            bool got = good switch
            {
                BarGood.Pie => _me.Health > hp + 25f, BarGood.Prize => LootTable.Prizes.Contains(_me.Kit.Hand),
                BarGood.Bat => _me.Gear.Kind == WeaponKind.Bat && _me.Gear.Rounds == CoreMode.BatHits,
                _ => info.Tool != Loot.None ? _me.Kit.Hand == info.Tool && _me.Kit.HandLeft == LootTable.Uses(info.Tool) : _me.Has(good),
            };
            Expect(got && _me.Cash == 100 - info.Price && _night.Sold(b, g) == info.Single, $"    got it: hand {_me.Kit.Hand} x{_me.Kit.HandLeft}, [{BarGoods.List(_me.Goods)}] {_me.Gear.Kind}, sold out {_night.Sold(b, g)}");
            if (good == BarGood.Bat)
            {
                Expect(_me.ServerTake(Loot.Camera) && _me.Kit.Hand == Loot.None && _me.Kit.Pocket == Loot.Camera, "    a find goes in the pocket, the bat is a handful");
                for (int i = 0; i < CoreMode.BatHits; i++) _night.ServerWearBat(_me.OwnerClientId);
                yield return Wait(.2f);
                Expect(_me.Gear.Kind == WeaponKind.None && Told("BAT BROKE"), $"    broken after {CoreMode.BatHits} hits");
            }
            if (info.Tool != Loot.None)
            {
                _me.ServerLoseKit(); _me.ServerTake(Loot.Camera); _me.ServerTake(Loot.Leash);
                if (!info.Single) Expect(_night.WhyNot(b, g, _me) == "Hands and pocket full", "    hands and pocket full: refused");
            }
        }
        _me.ServerLoseKit(); _me.ServerClearGoods(); _me.ServerResetHealth();
    }
}

/// <summary>
/// The bars' own things out in the dark (Core Mode, solo host, about a minute): a trail of glow sticks, the torch, the mask,
/// the spray and the firecrackers against what hunts in the blackout. Logs/goods_dark.txt, Logs/goodsdark_*.png.
/// </summary>
public sealed class GoodsDarkReview : GoodsStage
{
    protected override string LogName => "goods_dark";
    [MenuItem("BarCrawl/Test/Goods In The Dark Review")]
    static void Menu() { _only = false; Begin<GoodsDarkReview>(); }
    [MenuItem("BarCrawl/Test/Goods In The Dark Review (firecrackers only)")]
    static void MenuOnly() { _only = true; Begin<GoodsDarkReview>(); }
    static bool _only { get => SessionState.GetBool("GoodsDark.only", false); set => SessionState.SetBool("GoodsDark.only", value); }

    NightManager.SkinState It => _night.Stalker >= 0 ? _night.SkinsNow[_night.Stalker] : default;
    float Far => Flat(It.Position - _me.transform.position).magnitude;

    IEnumerator Fresh() { _me.ServerResetHealth(); yield return Until(() => !_me.KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp, 8f); _me.ServerLoseKit(); _me.ServerClearGoods(); _told.Clear(); }

    IEnumerator Bang(Vector3 b, Vector3 along)
    {
        // Firecrackers, thrown past it.
        yield return Fresh();
        // Somewhere it can walk from, and can't see me straight away.
        Vector3 beyond = b; var way = new UnityEngine.AI.NavMeshPath(); var c = new Vector3[128];
        for (int i = 0; i < 48 && beyond == b; i++)
            if (CityNavMesh.Sample(b + Quaternion.Euler(0f, i * 30f, 0f) * along * (20f + i / 12 * 4f), 2f, out var on) && CityNavMesh.Path(on, b, way, c, out float far) > 0 && far < 45f && !NetworkPlayer.Clear(on + Vector3.up * 1.6f, b + Vector3.up * 1.6f)) beyond = on;
        _night.StalkerPut(beyond, 0f);
        Stand(b, b - along); yield return Wait(.5f);
        _me.ServerTake(Loot.Firecrackers); yield return Wait(.2f);
        int pops = Firecrackers.Pops;
        yield return Press();
        Vector3 me = _me.transform.position;
        yield return Until(() => Firecrackers.Pops > pops && Flat(_night.StalkHeard - me).magnitude < 25f, 6f);
        Vector3 heard = _night.StalkHeard;
        // And off round the corner while it looks.
        for (int i = 0; i < 48; i++)
            if (CityNavMesh.Sample(me + Quaternion.Euler(0f, i * 30f, 0f) * along * (24f + i / 12 * 5f), 2f, out var on) && Flat(on - It.Position).magnitude > 24f && !NetworkPlayer.Clear(on + Vector3.up * 1.6f, heard + Vector3.up * 1.6f) && !NetworkPlayer.Clear(on + Vector3.up * 1.6f, It.Position + Vector3.up * 1.6f)) { Stand(on, on + along); break; }
        float began = Flat(It.Position - heard).magnitude, nearest = began;
        float until = Time.time + 12f;
        string trace = ""; var last = (SkinMode)255;
        while (Time.time < until && nearest > 4f) { if (It.Mode != last) { last = It.Mode; trace += $" {last}@{12f - (until - Time.time):0.0}s/{Flat(It.Position - heard).magnitude:0}m"; } nearest = Mathf.Min(nearest, Flat(It.Position - heard).magnitude); yield return null; }
        Expect(Flat(heard - me).magnitude is > 4f and < 25f && Firecrackers.Pops > pops + 5 && _me.Kit.HandLeft == 2 && began > 8f && nearest < 5f,
            $"firecrackers: {Firecrackers.Pops - pops} bangs {Flat(heard - me).magnitude:0} m from me; it heard them {began:0} m off and came to {nearest:0.0} m;{trace}; way there {CityNavMesh.Path(It.Position, heard, new UnityEngine.AI.NavMeshPath(), new Vector3[128], out float long_)} corners {long_:0} m, me out {_me.KnockedOut}");
    }

    protected override IEnumerator Body()
    {
        Listen();
        yield return Go(0, 5331);
        yield return Out();
        if (!Lane(_night.City.MeetingDoor.position + _night.City.MeetingDoor.forward * 4f, 16f, out var a, out var b)) { Bad("no lane"); yield break; }
        Vector3 along = Flat(b - a).normalized;

        // A trail.
        Stand(a, b); yield return Wait(.4f);
        _me.ServerTake(Loot.GlowSticks);
        for (int i = 0; i < 6; i++) { Stand(Vector3.Lerp(a, b, i / 6f), b); yield return Wait(.45f); yield return Press(); }
        Expect(_night.GlowsNow.Count == 6 && _me.Kit.Hand == Loot.None, $"{_night.GlowsNow.Count} glow sticks down, hand {_me.Kit.Hand}");
        _me.ServerTake(Loot.Flare); Stand(b, a); yield return Wait(.5f); yield return Press();
        Expect(_night.GlowsNow.Count == 7 && _night.GlowsNow[6].Colour == NightManager.FlareColour, "a flare burns");

        _night.BlackoutIn(.1f, 3600f);
        yield return Wait(.3f);
        foreach (float to in new[] { NightManager.CutAt - .4f, NightManager.DarkAt - .2f, NightManager.SplitAt - .6f }) { _night.BlackoutSkip(to); yield return Wait(.9f); }
        yield return Until(() => _night.Blackout == BlackoutPhase.Hunt && _night.Stalker >= 0, 12f);
        yield return Wait(1f);
        CityNavMesh.Sample(b + along * 40f, 12f, out var away);
        _night.StalkerPut(away, 0f);
        View("goodsdark_trail", a - along * 3f + Vector3.up * 1.65f, b, 62f);
        yield return Fresh();
        if (_only) { yield return Bang(b, along); yield break; }

        // The torch: it comes, it shies once, and then it comes again.
        _me.ServerTake(Loot.Torch);
        Stand(b, a); yield return Wait(.6f);
        Shot("goodsdark_torch");
        yield return Wait(8.2f);   // nobody can be taken in their first seconds out there
        Stand(b, a);
        _night.StalkerPut(a, Quaternion.LookRotation(along).eulerAngles.y);
        float closest = 99f, back = 0f; bool shy = false; float t0 = Time.time, shied = 0f;
        while (Time.time - t0 < 14f && !_me.KnockedOut)
        {
            if (!shy) closest = Mathf.Min(closest, Far);
            if (!shy && Told("FIRE")) { shy = true; shied = Time.time; View("goodsdark_shy", b - along * 1.2f + Vector3.up * 1.9f + Vector3.Cross(Vector3.up, along) * 2.2f, It.Position + Vector3.up, 70f); }
            if (shy && Time.time - shied < 2.6f) back = Mathf.Max(back, Far);
            yield return null;
        }
        Expect(shy && back > closest + 2f, $"torch: seen from {Flat(a - b).magnitude:0} m, at {closest:0.0} m it shies away to {back:0.0} m");
        Expect(_me.KnockedOut && Time.time - shied > 2.6f, $"stand there anyway and it has you {Time.time - shied:0.0} s later");
        yield return Until(() => It.Mode != SkinMode.Carrying, 30f);
        yield return Fresh();

        // The mask.
        Stand(b, a); yield return Wait(.4f);
        _me.ServerGiveGood(BarGood.Mask);
        yield return Wait(.3f);
        _night.StalkerPut(a, Quaternion.LookRotation(along).eulerAngles.y);
        yield return Until(() => Told("MASK") || _me.KnockedOut, 14f);
        Expect(Told("MASK") && !_me.KnockedOut && !_me.Has(BarGood.Mask) && It.Mode == SkinMode.Cowed, $"mask: out {_me.KnockedOut}, it is {It.Mode}");
        yield return Fresh();

        // The spray.
        _night.StalkerPut(away, 0f);
        for (int i = 0; i < 6; i++) { Stand(Vector3.Lerp(a, b, i / 6f), b); yield return Wait(.12f); }
        int trail = _night.Scents;
        _me.ServerTake(Loot.Spray); yield return Wait(.3f); yield return Press();
        int after = _night.Scents;
        for (int i = 0; i < 6; i++) { Stand(Vector3.Lerp(b, a, i / 6f), a); yield return Wait(.12f); }
        Expect(trail >= 4 && after == 0 && _night.Scents == 0 && _me.Scentless && _me.Kit.HandLeft == 1, $"spray: trail {trail}, then {after}, still {_night.Scents} after walking on; {_me.ScentlessFor:0} s left, {_me.Kit.HandLeft} use left");

        yield return Bang(b, along);

        // The light comes back, the sticks stay, the flare is out in the end.
        _night.BlackoutEnd();
        yield return Wait(.5f);
        Expect(_night.GlowsNow.Count == 7, "the trail is still there");
        _night.ServerSetPhase(NightPhase.Home); yield return Wait(.3f); _night.CompleteHome(); yield return Wait(.3f);
        int was = _night.Night.Seed;
        _night.StartNextNight();
        yield return Until(() => _night.InHouse && _night.Night.Seed != was && _night.City.Seed == _night.Night.Seed, 20f);
        Expect(_night.GlowsNow.Count == 0 && _me.Kit.Hand == Loot.None && !_me.Scentless, "a new night: swept clean, nothing kept");
    }
}
#endif
