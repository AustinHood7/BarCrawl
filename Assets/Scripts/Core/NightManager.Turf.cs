using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a night's kind and danger level put into the streets (Core Mode; the table is <see cref="NightPlan"/>). Host only,
/// except for what two crews at war look like from outside: that is a function of the shared clock on every machine, so
/// nothing about it is sent and late joiners see the same blows. All dice are private: the city itself never changes.
/// </summary>
public partial class NightManager
{
    int _blackoutsHad;

    // ── the three cards ──

    /// <summary>Host: every deal has a stalker night and a turf night in it, and three different things to do.</summary>
    void DealNights(ref CityOffers offers, int number)
    {
        var kinds = new List<NightKind> { NightKind.Stalker, NightKind.Turf, UnityEngine.Random.Range(0, 2) == 0 ? NightKind.Stalker : NightKind.Turf };
        for (int i = kinds.Count - 1; i > 0; i--) { int j = UnityEngine.Random.Range(0, i + 1); (kinds[i], kinds[j]) = (kinds[j], kinds[i]); }
        if (offers.Count == 2 && kinds[0] == kinds[1]) kinds[1] = kinds[2];
        var h = _house.Value;
        var used = new HashSet<NightGoal>();
        for (int i = 0; i < offers.Count; i++)
        {
            var o = offers[i];
            var theme = city.GetTheme(o.Theme);
            o.Kind = kinds[i];
            var table = LootTable.Of(theme);
            var finds = new List<Loot>();
            for (int k = 0; k < table.Length - 1; k++) if (!h.HasFound(table[k])) finds.Add(table[k]);   // what the crew has could just be carried round the block
            var pool = new List<NightGoal> { NightGoal.Bank };
            if (!h.Has(TrophyOf(theme))) pool.Add(NightGoal.Trophy);
            if (finds.Count > 0) pool.Add(NightGoal.Find);
            if (o.Kind == NightKind.Turf) pool.Add(NightGoal.Crew);
            else
            {
                pool.Add(NightGoal.Survive);
                if (LootTable.IsVillage(theme) || h.Count(Loot.Camera) > 0) pool.Add(NightGoal.Photo);
            }
            if (number == 1 && i == 0 && pool.Contains(NightGoal.Trophy)) o.Goal = NightGoal.Trophy;
            else
            {
                var fresh = pool.FindAll(g => !used.Contains(g));
                if (fresh.Count == 0) fresh = pool;
                o.Goal = fresh[UnityEngine.Random.Range(0, fresh.Count)];
            }
            used.Add(o.Goal);
            o.GoalItem = o.Goal == NightGoal.Find ? finds[UnityEngine.Random.Range(0, finds.Count)] : Loot.None;
            // The lights are the stalker's. A crew likes to see who it's hitting.
            if (o.Kind == NightKind.Turf && o.Twist == Twist.PowerCut)
                foreach (var t in new[] { Twist.Storm, Twist.DrunkTown, Twist.BinDay })
                    if (offers.A.Twist != t && offers.B.Twist != t && offers.C.Twist != t) { o.Twist = t; break; }
            offers[i] = o;
        }
    }

    // Host: what tonight is about is out there, in the place that always holds something good.
    Loot? GoalFind() => Night.Goal == NightGoal.Find ? Night.GoalItem :
        Night.Goal == NightGoal.Photo && LootTable.IsVillage(Theme) && _house.Value.Count(Loot.Camera) == 0 ? Loot.Camera : null;

    // ── who stands where ──

    void PlanCrews(CityLayout layout)
    {
        var sites = EncounterRoutes.Plan(city, layout, 3, out RouteCount, out RoutesCovered, out RouteStops, _reserves);
        // On a stalker night nobody waits right outside the first bar.
        if (Kind == NightKind.Stalker && sites.Count > 1) { var first = sites[0]; sites.RemoveAt(0); sites.Insert(Mathf.Min(sites.Count, 3), first); }
        sites.AddRange(_reserves);
        _reserves.Clear();
        bool Clutter(EncounterRoutes.Site s) { for (int i = 0; i < _loot.Count; i++) if ((_loot[i].Position - s.position).sqrMagnitude < 12f) return true; return false; }
        var messy = sites.FindAll(Clutter);
        sites.RemoveAll(Clutter);
        sites.AddRange(messy);

        void Food(EncounterRoutes.Site s)
        {
            sites.Remove(s);
            _encounters.Add(new StreetStop { Seed = Night.Seed, Tier = 1, Position = s.position, Facing = s.facing, Kind = StreetKind.Food });
        }
        var crews = RulesNow.Crews;
        int food = 0;
        // A food court feeds people. Two places at most, and never at the price of a crew.
        for (int i = sites.Count - 1; i >= 0 && food < 2 && sites.Count > crews.Length + 1; i--) if (sites[i].kind == (int)StreetKind.Food) { Food(sites[i]); food++; }
        int placed = 0;
        foreach (var role in crews)
        {
            for (int i = 0; i < sites.Count; i++)
            {
                var s = sites[i];
                Vector3 along = Vector3.Cross(Vector3.up, s.facing).normalized;
                byte size = (byte)NightPlan.Size(role, Danger);
                // He waits where the good finds are and the light isn't.
                if (role == CrewRole.Mugger && AlleyCorner(layout, out var dark, out var way))
                {
                    placed++;
                    _encounters.Add(new StreetStop { Seed = Night.Seed, Tier = 1, Position = dark, Facing = way, Kind = StreetKind.Rivals, Role = role, Size = size });
                    break;
                }
                if (role != CrewRole.War)
                {
                    sites.RemoveAt(i); placed++;
                    _encounters.Add(new StreetStop { Seed = Night.Seed, Tier = 1, Position = s.position, Facing = s.facing, Kind = StreetKind.Rivals, Role = role, Size = size });
                    break;
                }
                // Two crews face to face along the pavement: both have to have somewhere to stand.
                if (!CityNavMesh.Sample(s.position - along * 1.5f, .5f, out var one) || !CityNavMesh.Sample(s.position + along * 1.5f, .5f, out var two)) continue;
                sites.RemoveAt(i); placed++;
                _encounters.Add(new StreetStop { Seed = Night.Seed, Tier = 1, Position = one, Facing = along, Kind = StreetKind.Rivals, Role = role, Size = size, Side = 1 });
                _encounters.Add(new StreetStop { Seed = Night.Seed, Tier = 1, Position = two, Facing = -along, Kind = StreetKind.Rivals, Role = role, Size = size, Side = 2 });
                break;
            }
        }
        while (food < 2 && sites.Count > 0) { Food(sites[0]); food++; }
        if (placed < crews.Length) Debug.LogWarning($"NightManager: room for only {placed} of {crews.Length} crews, seed {Night.Seed}");
        Debug.Log($"NightManager: {Kind} at danger {Danger}: {string.Join(", ", crews)} and {food} places to eat");
    }

    // Somewhere down an alley, well away from where the night starts, that he can walk out of.
    bool AlleyCorner(CityLayout L, out Vector3 at, out Vector3 facing)
    {
        at = facing = default;
        var rnd = new System.Random(L.seed ^ 0xA11E);
        var path = new UnityEngine.AI.NavMeshPath();
        var corners = new Vector3[64];
        foreach (var b in Shuffle(L.blocks, rnd))
        {
            if (!b.hasAlley) continue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 flat = b.center + b.alleyDir * (((float)rnd.NextDouble() - .5f) * b.HalfAlong(b.alleyDir));
                flat.y = L.sidewalkHeight;
                Vector3 world = L.World(flat);
                if (!L.ClearAt(flat, .9f) || Flat(world - city.MeetingDoor.position).magnitude < 28f || !CityNavMesh.Sample(world, .7f, out var on)) continue;
                bool taken = false;
                for (int k = 0; k < _encounters.Count; k++) taken |= (_encounters[k].Position - on).sqrMagnitude < 144f;
                if (taken || CityNavMesh.Path(city.MeetingDoor.position, on, path, corners, out _) == 0) continue;
                at = on; facing = L.WorldDir(flat, b.alleyDir);
                return true;
            }
        }
        return false;
    }

    // Host: he came with something in his hand.
    void ArmRival(PedestrianBody who, int k)
    {
        if (who == null || !TryGetComponent<PropSpawner>(out var props)) return;
        who.Hand(props.SpawnWeapon((k + Night.Seed & 1) == 0 ? PropKind.Bottle : PropKind.Pipe, who.transform.position + Vector3.up));
    }

    // ── a war (every machine) ──

    const float WarBeat = 1.6f;

    void ShowWar(int i, StreetStop s, PedestrianSystem crowd)
    {
        if (s.Side != 1 || s.Used || i + 1 >= _encounters.Count || _encounters[i + 1].Used || _encounters[i + 1].Side != 2) return;
        var one = crowd.Find(RivalId(i) + 2);
        var two = crowd.Find(RivalId(i + 1) + 2);
        if (one == null || two == null || one.Busy || two.Busy) return;
        double t = NetworkManager.ServerTime.Time + (s.Seed & 15) * .1;
        long beat = (long)(t / WarBeat);
        float at = (float)(t - beat * WarBeat);
        bool first = ((beat * 2654435761L ^ s.Seed) >> 7 & 1) == 0;
        var side = (GuardDirection)(1 + (int)((beat * 7 + s.Seed & 0xFFFF) & 3));
        (first ? one : two).Scrap(side, at, first ? two : one);
        (first ? two : one).Scrap(GuardDirection.None, at, first ? one : two);
    }

    // ── the boss (host) ──

    void TickBoss(int i, StreetStop s, PedestrianSystem crowd)
    {
        int id = RivalId(i) + 3;
        var body = crowd.Find(id);
        if (body == null || body.Combat == null || body.Hurt || body.Loot > 0) return;
        bool losing = body.Combat.Scared(Time.time) || body.Combat.Health(Time.time) < .55f || _floored.TryGetValue(i, out var down) && down.Count >= 2;
        if (!losing) return;
        NetworkPlayer prey = null;
        float near = 22f;
        foreach (var p in NetworkPlayer.All)
        {
            if (p == null || !p.IsSpawned || IsHome(p.OwnerClientId)) continue;
            float d = Flat(p.transform.position - body.transform.position).magnitude;
            if (d < near) { near = d; prey = p; }
        }
        if (prey == null) return;   // not without somebody to see it
        Vector3 at = body.transform.position;
        if (CityNavMesh.Sample(at, 2f, out var ground)) at = ground;
        PedestrianNet.Instance.Forget(body);
        var m = new SkinSim { Position = at, Yaw = Facing(at, prey.transform.position, body.transform.eulerAngles.y) };
        var state = new SkinState { Seed = Night.Seed, Ped = id, Mode = SkinMode.Turning, Prey = prey.OwnerClientId + 1, Since = NetworkManager.ServerTime.Time, Position = at, Yaw = m.Yaw };
        _skinSims.Add(m);
        _skins.Add(state);
        PedestrianNet.Instance.Fright(at, prey.OwnerClientId, id);
        Debug.Log("NightManager: the boss wasn't a person");
    }

    // ── the dark (host) ──

    // True = settled here. False = one blackout, planned as on any night.
    bool PlanBlackouts()
    {
        var rules = RulesNow;
        var dice = new System.Random(Night.Seed ^ 0x5A12);
        if (Kind == NightKind.Turf) return dice.NextDouble() >= rules.Surprise;
        if (rules.Blackouts < 2) return false;
        double start = _runStart.Value + 110.0 + dice.NextDouble() * 40.0;
        _blackout.Value = new BlackoutState { Seed = city.Seed, Start = start, End = start + HuntAt + blackoutHunt };
        Debug.Log($"NightManager: the first of two blackouts comes {start - _runStart.Value:0} s into the run");
        return true;
    }

    // The lights have been back for a moment. Sometimes that wasn't it.
    bool NextBlackout()
    {
        if (_blackoutsHad > 0 || Kind != NightKind.Stalker || RulesNow.Blackouts < 2 || BlackoutOver < ReturnTakes + 8f) return false;
        _blackoutsHad = 1;
        float from = RunSeconds + 45f, latest = CrawlSeconds - (HuntAt + blackoutHunt + ReturnTakes + 6f);
        if (from > latest) return false;
        float lost = StoodStill;
        ClearStalker();
        _blackoutStep = 0;
        double start = _runStart.Value + from + new System.Random(Night.Seed ^ 0x2B1A).NextDouble() * (latest - from);
        _blackout.Value = new BlackoutState { Seed = city.Seed, Start = start, End = start + HuntAt + blackoutHunt, Lost = lost };
        Debug.Log($"NightManager: the power goes again {start - _runStart.Value:0} s into the run");
        return true;
    }

    // Host: it has pulled people out of places like that before. Near whoever it's after, and only where it can walk to.
    bool Remembered(SkinSim m, StalkMind k, out Vector3 at)
    {
        at = default;
        if (Kind == NightKind.None || !RulesNow.Remembers || _stalkDice.Next(100) >= 45) return false;
        var who = Somebody();
        Vector3 round = who != null ? who.transform.position : m.Position;
        int total = 0, pick = -1;
        for (int h = 0; h < _hides.Count; h++)
        {
            int weight = _case.Value.HidIn(_hides[h].Kind);
            if (weight == 0 || Flat(_hides[h].Stand - round).magnitude > 30f || Flat(_hides[h].Stand - m.Position).magnitude > 45f ||
                k.Checked.TryGetValue(h, out float when) && Time.time - when < 40f) continue;
            total += weight;
            if (_stalkDice.Next(total) < weight) pick = h;
        }
        if (pick < 0) return false;
        SkinAim(m, _hides[pick].Stand);
        if (m.Corners == 0) return false;
        at = _hides[pick].Stand;
        StalkRemembered++;
        return true;
    }
    /// <summary>Host, tests: how often it went to look into the kind of place somebody has hidden in before.</summary>
    internal int StalkRemembered;
}
