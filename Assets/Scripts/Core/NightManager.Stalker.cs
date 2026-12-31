using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What hunts in the blackout. It is one more entry in the skin suits' list (NightManager.Skins.cs), so it is drawn, catches,
/// carries, cowers and lets go exactly like them; only what it does in between is its own, and all of that is decided here on
/// the host. Its state is replicated as a <see cref="SkinMode"/> with a point it has in mind (<see cref="SkinState.Mind"/>).
/// <para><b>Smell</b>: everybody out there leaves a trail that lasts <see cref="stalkTrail"/> seconds, longer the drunker
/// they are and shorter in the rain. With nothing better to do it follows the freshest one it is standing in.
/// <b>Hearing</b>: <see cref="Racket"/>, with a reach for every kind of noise. It freezes, turns its head, goes and looks.
/// <b>Sight</b>: short in the dark, and only ahead of it. Seen from afar it creeps up; seen close, or running, it runs.</para>
/// <para>Losing it: it goes to where it last saw you, and from there it only has your trail. A sober sprint in a straight line
/// just about outruns it. In a hiding place (NightManager.Hides.cs) it can only find you by having seen you get in, or by
/// hearing you breathe while it has its nose at the lid.</para>
/// </summary>
public partial class NightManager
{
    [Header("Blackout: the hunt")]
    [Tooltip("How far it sees in the dark (m), and half the angle it sees in (degrees). Running is seen from further off, standing still from closer.")]
    [SerializeField] private float stalkSees = 10f, stalkCone = 62f;
    [Tooltip("How far off it can pick up a trail (m) and how long one lasts (s).")]
    [SerializeField] private float stalkSmells = 6f, stalkTrail = 25f;
    [Tooltip("Seconds it rears up and stares at whoever it has just seen before it runs (half that after creeping up): your head start.")]
    [SerializeField] private float stalkWarns = 1.2f;
    [Tooltip("Seconds it prowls round you when the hunt begins before it bothers with a trail. Seeing or hearing you ends that.")]
    [SerializeField] private float stalkProwls = 10f;
    [Tooltip("How much faster (m/s) it chases somebody blind drunk: sober you can just about outrun it.")]
    [SerializeField] private float stalkThirst = 2.6f;
    [Tooltip("Sniffing about / going to look at a noise / creeping up on you / running (m/s). A sober sprint is 6.")]
    [SerializeField] private float stalkSniffs = 2.5f, stalkLooks = 3.9f, stalkCreeps = 2.1f, stalkRuns = 5.6f;
    [Tooltip("Seconds it stands still when it hears something / keeps its nose at a hiding place / may hear you breathe there before it has you.")]
    [SerializeField] private float stalkListens = 1.1f, stalkChecks = 3.6f, stalkHearsBreath = 1.1f;

    struct Scent { public ulong Who; public Vector3 At; public float Time, Until; }

    // Host only.
    sealed class StalkMind
    {
        public Vector3 Known, Goal, Heard, From;
        public float Shy = -99f, Burnt = -99f, KnownAt = -99f, See, HeardAt = -99f, Answered = -99f, ModeAt, Pause, Follow, Lost = -99f, Bored = -99f, Nose, Breath, Next, Stare = -99f;
        public bool Going, Saw, Roams;
        public ulong Prey, Trail;
        public int Spot = -1, Round;
        public readonly Dictionary<int, float> Checked = new();
    }

    /// <summary>Somebody who joins while it's out there can't be taken for this long (s): it may well be standing at the door they come in by.</summary>
    const float NewcomerSafe = 8f;
    readonly Dictionary<ulong, float> _outSince = new();
    readonly List<Scent> _scents = new();
    readonly Dictionary<ulong, (Vector3 at, bool down, float step)> _walked = new();
    StalkMind _mind;
    int _stalker = -1;

    /// <summary>Which of <see cref="SkinsNow"/> is the blackout's (-1 = it isn't here).</summary>
    public int Stalker
    {
        get
        {
            for (int i = _skins.Count - 1; i >= 0; i--) if (_skins[i].Ped == StrangerId && _skins[i].Mode != SkinMode.None) return i;
            return -1;
        }
    }
    /// <summary>Host, tests: how many bits of trail are lying about, and the last thing it heard.</summary>
    internal int Scents => _scents.Count;
    internal string StalkThinks
    {
        get
        {
            if (_mind == null || _stalker < 0) return "nothing";
            var m = _skinSims[_stalker]; var k = _mind; float now = Time.time;
            bool on = CityNavMesh.Sample(m.Position, 1.5f, out var at);
            return $"{_skins[_stalker].Mode} for {now - k.ModeAt:0.0} s at {m.Position:0.0}, ground {(on ? (at - m.Position).magnitude.ToString("0.00") : "none")}, going {k.Going} roams {k.Roams} to {k.Goal:0.0}, corner {m.Corner}/{m.Corners}, bored in {k.Bored - now:0.0}, pause in {k.Pause - now:0.0}, next in {k.Next - now:0.0}, trail {k.Trail}, spot {k.Spot}, side {k.Round}";
        }
    }
    internal Vector3 StalkHeard => _mind != null ? _mind.Heard : default;

    void ClearStalker()
    {
        _scents.Clear();
        _walked.Clear();
        _outSince.Clear();
        _mind = null;
        if (IsSpawned && IsServer && _stalker >= 0 && _stalker < _skins.Count) { var s = _skins[_stalker]; s.Mode = SkinMode.None; _skins[_stalker] = s; }
        _stalker = -1;
    }

    // Every machine: somebody stands under the last lamp. Same person everywhere, from the replicated state alone.
    void TickStranger()
    {
        int i = Stalker;
        var crowd = PedestrianSystem.Instance;
        if (i < 0 || _skins[i].Mode != SkinMode.Wearing || _skins[i].Seed != city.Seed || crowd == null || crowd.Layout == null || crowd.Layout.seed != city.Seed || crowd.Find(StrangerId) != null) return;
        crowd.AddEncounterPerson(StrangerId, StrangerId, _skins[i].Position, Quaternion.Euler(0f, _skins[i].Yaw, 0f) * Vector3.forward, false, solid: true);
    }

    void ServerStranger(Vector3 at)
    {
        var p = Somebody();
        float yaw = p != null ? Facing(at, p.transform.position, 0f) : 0f;
        _stalker = _skins.Count;
        _skins.Add(new SkinState { Seed = city.Seed, Ped = StrangerId, Mode = SkinMode.Wearing, Position = at, Yaw = yaw });
        _skinSims.Add(new SkinSim { Position = at, Yaw = yaw });
        _mind = new StalkMind { From = at, Goal = at };
    }

    void ServerReveal()
    {
        if (_stalker < 0 || _stalker >= _skins.Count) return;
        var s = _skins[_stalker];
        var p = Somebody();
        s.Mode = SkinMode.Turning; s.Since = NetworkManager.ServerTime.Time; s.Prey = p != null ? p.OwnerClientId + 1 : 0;
        SkinWrite(_stalker, s, _skinSims[_stalker], true);
        if (PedestrianNet.Instance != null) PedestrianNet.Instance.Fright(s.Position, p != null ? p.OwnerClientId : 0, StrangerId);
        Debug.Log("NightManager: the one under the last lamp wasn't a person");
    }

    // ── what there is to smell and hear ──

    /// <summary>Host: something made a noise that carries this far (m).</summary>
    internal void Racket(Vector3 at, float reach)
    {
        if (!IsServer || _mind == null || _stalker < 0 || Blackout != BlackoutPhase.Hunt) return;
        if (WeatherSystem.Now is WeatherSystem.Sky.Rain or WeatherSystem.Sky.Storm) reach *= .65f;
        if (Flat(at - _skinSims[_stalker].Position).sqrMagnitude > reach * reach) return;
        _mind.Heard = at; _mind.HeardAt = Time.time;
    }

    void ServerSenses(float t)
    {
        if (t < DarkAt) return;
        bool wet = WeatherSystem.Now is WeatherSystem.Sky.Rain or WeatherSystem.Sky.Storm or WeatherSystem.Sky.Drizzle;
        foreach (var p in NetworkPlayer.All)
        {
            if (p == null || !p.IsSpawned || IsHome(p.OwnerClientId)) continue;
            _outSince.TryAdd(p.OwnerClientId, Time.time);   // from the moment it goes dark, so long over when the hunt starts
            Vector3 at = p.transform.position;
            _walked.TryGetValue(p.OwnerClientId, out var w);
            bool down = Lying(p);
            if (p.Hidden) { _walked[p.OwnerClientId] = (at, down, 0f); continue; }
            float drunk = p.Controller.Drunkness.Drunk, speed = Flat(p.SyncedVelocity).magnitude;
            if (down && !w.down) Racket(at, 17f);
            if (Time.time >= w.step && speed > 4.4f && !down) { w.step = Time.time + .45f; Racket(at, Mathf.Lerp(11f, 16f, drunk)); }
            if (Flat(at - w.at).sqrMagnitude > 1.44f)
            {
                w.at = at;
                if (!p.Scentless)
                _scents.Add(new Scent { Who = p.OwnerClientId, At = at - Vector3.up, Time = Time.time, Until = Time.time + stalkTrail * (1f + .5f * drunk) * (wet ? .55f : 1f) });
            }
            _walked[p.OwnerClientId] = (w.at, down, w.step);
        }
        _scents.RemoveAll(s => Time.time > s.Until);
    }

    /// <summary>Host: nothing of this one is left to follow.</summary>
    internal void ServerForgetScent(ulong who) => _scents.RemoveAll(s => s.Who == who);

    // ── the hunt ──

    bool Fair(NetworkPlayer p) => p != null && p.IsSpawned && !IsHome(p.OwnerClientId) && !Taken(p) && _outSince.TryGetValue(p.OwnerClientId, out float since) && Time.time - since > NewcomerSafe && !(_skinSpared.TryGetValue(p.OwnerClientId, out float until) && Time.time < until);

    bool Sees(SkinSim m, NetworkPlayer p)
    {
        if (!Fair(p) || p.Hidden) return false;
        Vector3 at = p.transform.position, way = Flat(at - m.Position);
        float d = way.magnitude, speed = Flat(p.SyncedVelocity).magnitude;
        float range = stalkSees * (speed > 4.4f ? 1.45f : speed < .4f ? .7f : 1f);
        if (p.LightOn) range *= 1.6f;
        if (d > range || Mathf.Abs(at.y - 1f - m.Position.y) > 3f) return false;
        if (d > 2.4f && Vector3.Angle(Quaternion.Euler(0f, m.Yaw, 0f) * Vector3.forward, way) > stalkCone) return false;
        return NetworkPlayer.Clear(m.Position + Vector3.up * 1.5f, Chest(p, Lying(p)));
    }

    void Mood(ref SkinState s, SkinMode mode, Vector3 mind)
    {
        if (s.Mode != mode) { s.Mode = mode; s.Since = NetworkManager.ServerTime.Time; _mind.ModeAt = Time.time; }
        s.Mind = mind;
        s.Prey = mode is SkinMode.Stalking or SkinMode.Chasing ? _mind.Prey : 0;
    }

    /// <summary>Host: one step of the blackout's own. False = the skin suits' code goes on with it (coming apart, carrying, cowering).</summary>
    bool ServerStalk(int i, SkinState s, SkinSim m)
    {
        if (s.Mode is SkinMode.Turning or SkinMode.Carrying or SkinMode.Cowed) return false;
        if (s.Mode is SkinMode.Wearing or SkinMode.None) return true;
        var k = _mind;
        float dt = Time.deltaTime;
        var was = s.Mode;
        if (s.Mode == SkinMode.Leaving) { ServerLeave(i, s, m); return true; }
        if (BlackoutOver >= 0f)
        {
            Mood(ref s, SkinMode.Leaving, default);
            // As far from everybody as it can get.
            Vector3 best = m.Position; float far = -1f;
            for (int n = 0; n < 16; n++)
                if (CityNavMesh.Sample(m.Position + Quaternion.Euler(0f, n * 22.5f, 0f) * Vector3.forward * (n % 2 == 0 ? 45f : 28f), 4f, out var at) && Nearest(at) is var d && d > far) { far = d; best = at; }
            SkinAim(m, best);
            SkinWrite(i, s, m, true);
            return true;
        }
        if (s.Mode == SkinMode.Loose)
        {
            // Just out of its skin, or it has just let somebody go.
            m.Speed = 0f;
            if (Time.time < m.Until - (skinRests - 5f)) { SkinWrite(i, s, m); return true; }
            k.Going = k.Roams = false; k.Spot = -1; k.See = 0f; k.KnownAt = -99f; k.Pause = Time.time + 5f; k.Follow = 0f; k.Trail = 0;
            if (k.Round == 0) { k.Round = _stalkDice.Next(2) * 2 - 1; k.Bored = Time.time + stalkProwls; }   // it takes its time: round you first, then it picks a trail up
            Mood(ref s, SkinMode.Sniffing, m.Position);
        }

        // ── eyes ──
        NetworkPlayer seen = null;
        float near = 99f;
        foreach (var p in NetworkPlayer.All)
        {
            if (p == null || !Sees(m, p)) continue;
            float d = Flat(p.transform.position - m.Position).magnitude - (p.OwnerClientId + 1 == k.Prey ? 3f : 0f);
            if (d < near) { near = d; seen = p; }
        }
        k.See = seen != null ? k.See + dt : Mathf.Max(0f, k.See - 2f * dt);
        if (seen != null && k.See > (near < 4f ? .2f : .45f) && s.Mode is not (SkinMode.Stalking or SkinMode.Chasing))
        {
            k.Prey = seen.OwnerClientId + 1; k.KnownAt = Time.time; k.Known = seen.transform.position - Vector3.up;
            k.Spot = -1; k.Going = false; m.Repath = m.Grab = 0f;
            Mood(ref s, near > 6f && Flat(seen.SyncedVelocity).magnitude < 4.4f ? SkinMode.Stalking : SkinMode.Chasing, k.Known);
            if (s.Mode == SkinMode.Chasing) k.Stare = Time.time + stalkWarns;
        }
        // ── ears ── (whoever it can see, or is about to have, is more interesting)
        bool heard = k.HeardAt > k.Answered && Time.time - k.HeardAt < 1.5f;
        if (heard && s.Mode is SkinMode.Sniffing or SkinMode.Listening || heard && s.Mode == SkinMode.Searching && !k.Saw && Flat(k.Heard - m.Position).sqrMagnitude > 9f)
        {
            bool still = s.Mode == SkinMode.Listening || k.Going && k.Roams == false && Time.time - k.ModeAt < 2.5f;
            k.Answered = Time.time;
            k.Goal = Toward(m, k.Heard); k.Going = true; k.Roams = false; k.Spot = -1; m.Repath = 0f;
            if (!still) Mood(ref s, SkinMode.Listening, k.Heard + Vector3.up); else s.Mind = k.Heard + Vector3.up;
        }

        switch (s.Mode)
        {
            case SkinMode.Listening:
                m.Speed = 0f;
                m.Yaw = Mathf.MoveTowardsAngle(m.Yaw, Facing(m.Position, s.Mind, m.Yaw), 90f * dt);
                if (Time.time - k.ModeAt > stalkListens) { k.Pause = Time.time + Pick(5f, 8.5f); Mood(ref s, SkinMode.Sniffing, k.Goal); }
                break;
            case SkinMode.Sniffing: StalkSniff(ref s, m, k); break;
            case SkinMode.Searching: if (StalkSearch(i, ref s, m, k)) return true; break;
            case SkinMode.Stalking:
            case SkinMode.Chasing: if (StalkChase(i, ref s, m, k)) return true; break;
        }
        SkinWrite(i, s, m, s.Mode != was);
        return true;
    }

    readonly System.Random _stalkDice = new();
    float Pick(float a, float b) => a + (float)_stalkDice.NextDouble() * (b - a);

    /// <summary>Where it goes for a noise: there, or as near as it can walk. A bottle on a roof or behind a fence still draws it away.</summary>
    Vector3 Toward(SkinSim m, Vector3 heard)
    {
        SkinAim(m, heard);
        if (m.Corners > 0) return heard;
        Vector3 best = heard; float near = Flat(heard - m.Position).magnitude - 2f;
        for (int ring = 1; ring <= 3; ring++)
            for (int i = 0; i < 8; i++)
            {
                Vector3 at = heard + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * (ring * 3f);
                at.y = m.Position.y;
                float d = Flat(at - heard).magnitude;
                if (d >= near || !CityNavMesh.Sample(at, 1.5f, out var on)) continue;
                SkinAim(m, on);
                if (m.Corners > 0) { best = on; near = d; }
            }
        return best;
    }

    float Nearest(Vector3 at)
    {
        float d = 999f;
        foreach (var p in NetworkPlayer.All) if (p != null && p.IsSpawned && !IsHome(p.OwnerClientId)) d = Mathf.Min(d, Flat(p.transform.position - at).magnitude);
        return d;
    }

    void StalkSniff(ref SkinState s, SkinSim m, StalkMind k)
    {
        // Off to look at something it heard, or just somewhere else: straight there.
        if (k.Going)
        {
            if (Time.time >= m.Repath) { m.Repath = Time.time + .8f; SkinAim(m, k.Goal); }
            s.Mind = k.Goal;
            float step = SkinWalk(m, k.Roams ? stalkSniffs * 1.25f : stalkLooks, .4f, true);
            bool there = Flat(k.Goal - m.Position).sqrMagnitude < 1.2f || m.Corner >= m.Corners - 1 && step < .001f;   // a way may end up to a metre short of it: as near as it gets is there
            if (!there && !(k.Roams && Time.time > k.Bored && Trail(m, k, out _))) return;
            k.Going = false;
            if (there && !k.Roams) { k.Lost = Time.time; if (LookIn(ref s, m, k, 0)) return; }
        }
        if (Time.time > k.Pause)
        {
            // Every so often it stops dead and listens to the street.
            Mood(ref s, SkinMode.Listening, m.Position + Quaternion.Euler(0f, m.Yaw + Pick(-110f, 110f), 0f) * Vector3.forward * 6f + Vector3.up);
            return;
        }
        if (Time.time > k.Bored && Trail(m, k, out var next))
        {
            k.Goal = next.At; k.Trail = next.Who + 1; k.Lost = Time.time;
            if (Time.time >= m.Repath) { m.Repath = Time.time + .3f; SkinAim(m, next.At); }
            s.Mind = next.At;
            float step = SkinWalk(m, stalkSniffs, .1f, true);
            if (Flat(next.At - m.Position).sqrMagnitude < 1f || m.Corner >= m.Corners || m.Corner == m.Corners - 1 && step < .001f) { k.Follow = next.Time; m.Repath = 0f; }
            return;
        }
        // The trail stops here. Is there something here to be inside of?
        if (Time.time - k.Lost < 2f && LookIn(ref s, m, k, k.Trail)) return;
        // Somewhere it can't get to? Think again, but not every frame: a search for a way that isn't there goes through the whole city.
        if (Time.time < k.Next) { m.Speed = 0f; return; }
        k.Next = Time.time + .6f;
        // Nothing. Somewhere round where people are, it will find something: never right on top of them.
        if (Time.time > k.Bored && Remembered(m, k, out var known)) { k.Going = true; k.Roams = false; k.Goal = known; k.Follow = 0f; k.Trail = 0; m.Repath = 0f; return; }
        k.Going = k.Roams = true; k.Goal = m.Position; k.Follow = 0f; k.Trail = 0; m.Repath = 0f;
        var p = Somebody();
        Vector3 round = p != null ? p.transform.position - Vector3.up : k.From;
        // On round them, in and out of what they can make out: that's what you hear going about in the dark.
        Vector3 from = Flat(m.Position - round);
        if (from.sqrMagnitude < 1f) from = Vector3.forward;
        // Only where it can walk to: half of what lies behind the houses is yards nobody gets into, and it would stand there wanting to.
        // While it still takes its time it goes wide: a way that cuts past somebody would have it on them in the first seconds.
        bool early = Time.time < k.Bored;
        int asked = 0;   // a way that isn't there costs a search of the whole city
        bool Walks(Vector3 to)
        {
            if (asked >= 4) return false;
            asked++;
            SkinAim(m, to);
            if (m.Corners == 0) return false;
            float keep = Mathf.Min(stalkSees * .8f, Flat(m.Position - round).magnitude - .5f);
            for (int c = 1; early && c < m.Corners; c++)
            {
                Vector3 way = Flat(m.Path[c] - m.Path[c - 1]), off = Flat(round - m.Path[c - 1]);
                float along = Mathf.Clamp01(Vector3.Dot(off, way) / Mathf.Max(way.sqrMagnitude, .01f));
                if ((off - way * along).magnitude < keep) return false;
            }
            return true;
        }
        for (int n = 0; n < 6 && k.Goal == m.Position; n++)
            if (CityNavMesh.Sample(round + Quaternion.Euler(0f, k.Round * Pick(40f, 95f), 0f) * from.normalized * Pick(early ? 11f : 8f, 15f), 2.5f, out var on) && Flat(on - m.Position).magnitude is > 5f and < 45f && Walks(on)) k.Goal = on;
        if (k.Goal == m.Position || _stalkDice.Next(4) == 0) k.Round = -k.Round;   // shut on this side: the other way round
        asked = Mathf.Min(asked, 2);
        for (int n = 0; n < 10 && k.Goal == m.Position; n++)
            if (CityNavMesh.Sample(round + Quaternion.Euler(0f, Pick(0f, 360f), 0f) * Vector3.forward * Pick(9f, 17f), 2.5f, out var spot) && Flat(spot - m.Position).magnitude is > 6f and < 45f && Walks(spot)) k.Goal = spot;
        if (k.Goal == m.Position) { k.Going = false; k.Pause = 0f; m.Corners = 0; }
    }

    // The freshest bit of a trail in reach of its nose that is newer than where it has already been.
    bool Trail(SkinSim m, StalkMind k, out Scent best)
    {
        best = default;
        foreach (var s in _scents)
        {
            if (s.Time <= (s.Who + 1 == k.Trail ? k.Follow + .05f : 0f) || Flat(s.At - m.Position).sqrMagnitude > stalkSmells * stalkSmells || Mathf.Abs(s.At.y - m.Position.y) > 1.5f) continue;
            if (_skinSpared.TryGetValue(s.Who, out float until) && Time.time < until) continue;
            // One it is already on: the next step of it. A new one: wherever it smells strongest.
            bool on = s.Who + 1 == k.Trail;
            if (best.Until == 0f || (on && best.Who + 1 == k.Trail ? s.Time < best.Time : on || best.Who + 1 != k.Trail && s.Time > best.Time)) best = s;
        }
        return best.Until > 0f;
    }

    // Nose to whatever stands here that somebody could be in, the one the trail goes into first.
    bool LookIn(ref SkinState s, SkinSim m, StalkMind k, ulong who)
    {
        int pick = -1; float near = 3.6f;
        for (int h = 0; h < _hides.Count; h++)
        {
            if (k.Checked.TryGetValue(h, out float when) && Time.time - when < 25f) continue;
            float d = Flat(_hides[h].Stand - m.Position).magnitude;
            if (d > 3.6f) continue;
            if (who != 0 && ServerPlayer(who - 1) is NetworkPlayer p && p.HideIndex == h) d = 0f;
            if (d < near) { near = d; pick = h; }
        }
        if (pick < 0) return false;
        Search(ref s, m, k, pick, false);
        return true;
    }

    void Search(ref SkinState s, SkinSim m, StalkMind k, int spot, bool saw)
    {
        k.Spot = spot; k.Saw = saw; k.Nose = k.Breath = 0f; k.Going = false; m.Repath = 0f;
        Mood(ref s, SkinMode.Searching, _hides[spot].Position + Vector3.up * .6f);
        SkinAim(m, _hides[spot].Stand);
    }

    bool StalkSearch(int i, ref SkinState s, SkinSim m, StalkMind k)
    {
        if (k.Spot < 0 || k.Spot >= _hides.Count) { Mood(ref s, SkinMode.Sniffing, m.Position); return false; }
        var h = _hides[k.Spot];
        s.Mind = h.Position + Vector3.up * .6f;
        if (k.Nose <= 0f && Flat(h.Stand - m.Position).sqrMagnitude > .5f && m.Corner < m.Corners) { SkinWalk(m, k.Saw ? stalkRuns : stalkSniffs, .5f, true); if (Time.time - k.ModeAt < 9f) return false; }
        if (k.Nose <= 0f && Time.time - k.ModeAt < 9f && StalkStraight(m, h.Stand, k.Saw ? stalkRuns : stalkSniffs, .7f)) return false;
        m.Speed = 0f;
        m.Yaw = Mathf.MoveTowardsAngle(m.Yaw, Facing(m.Position, h.Position, m.Yaw), 240f * Time.deltaTime);
        k.Nose += Time.deltaTime;
        NetworkPlayer inside = null;
        foreach (var p in NetworkPlayer.All) if (p != null && p.HideIndex == k.Spot && Fair(p) && (inside == null || !p.HoldsBreath)) inside = p;
        if (inside != null && k.Nose > .5f)
        {
            if (!inside.HoldsBreath) k.Breath += Time.deltaTime;
            if (k.Saw && k.Nose > .8f || k.Breath > stalkHearsBreath) { PullOut(i, s, m, inside); return true; }
        }
        if (k.Nose < stalkChecks) return false;
        // Nobody. It forgets about this corner for a while.
        k.Checked[k.Spot] = Time.time;
        Vector3 here = h.Stand;
        _scents.RemoveAll(x => Flat(x.At - here).sqrMagnitude < 64f);
        k.Spot = -1; k.Trail = 0; k.Lost = -99f; k.Bored = Time.time + 4f; k.Pause = Time.time + 6f;
        k.Going = k.Roams = true; k.Goal = m.Position; m.Repath = 0f;
        for (int n = 0; n < 12; n++)
            if (CityNavMesh.Sample(here + Quaternion.Euler(0f, Pick(0f, 360f), 0f) * Vector3.forward * Pick(15f, 24f), 2.5f, out var spot)) { k.Goal = spot; break; }
        Mood(ref s, SkinMode.Sniffing, k.Goal);
        return false;
    }

    void PullOut(int i, SkinState s, SkinSim m, NetworkPlayer p)
    {
        Debug.Log($"NightManager: it pulls {p.DisplayName} out");
        p.ServerUnhide();
        _mind.Spot = -1;
        Seize(i, s, m, p);
    }

    /// <summary>Host: somebody hidden just made a noise only something close by would hear.</summary>
    internal void HeardInside(NetworkPlayer p)
    {
        if (_mind == null || _stalker < 0 || Blackout != BlackoutPhase.Hunt || p.HideIndex < 0 || p.HideIndex >= _hides.Count) return;
        var s = _skins[_stalker];
        var m = _skinSims[_stalker];
        if (s.Mode is not (SkinMode.Sniffing or SkinMode.Listening or SkinMode.Searching) || Flat(m.Position - _hides[p.HideIndex].Stand).magnitude > 9f) return;
        Search(ref s, m, _mind, p.HideIndex, true);
        SkinWrite(_stalker, s, m, true);
    }

    // There's no way to walk there, but nothing tall in between either: planters and bollards don't stop something with legs like that.
    // Without this, anywhere off the walkable ground would be a safe place to stand and watch it.
    bool StalkStraight(SkinSim m, Vector3 to, float speed, float stop)
    {
        Vector3 way = to - m.Position;
        float far = Flat(way).magnitude;
        if (m.Corners > 0 || far <= stop || !NetworkPlayer.Clear(m.Position + Vector3.up * 1.5f, to + Vector3.up * 1.4f)) return false;
        float go = Mathf.Min(speed * Time.deltaTime, far - stop);
        m.Position += way * (go / far);
        m.Yaw = Mathf.MoveTowardsAngle(m.Yaw, Facing(Vector3.zero, way, m.Yaw), 300f * Time.deltaTime);
        m.Speed = speed;
        return true;
    }

    bool StalkChase(int i, ref SkinState s, SkinSim m, StalkMind k)
    {
        var p = ServerPlayer(k.Prey - 1);
        bool fair = Fair(p), sees = fair && Sees(m, p);
        float dt = Time.deltaTime;
        if (sees || fair && !p.Hidden && Time.time - k.KnownAt < .8f) { k.Known = p.transform.position - Vector3.up; if (sees) k.KnownAt = Time.time; }
        if (fair && p.Hidden && Time.time - k.KnownAt < 1.8f) { Search(ref s, m, k, p.HideIndex, true); return false; }   // it watched you get in
        float far = Flat(k.Known - m.Position).magnitude;
        s.Mind = k.Known + Vector3.up;
        if (!fair || !sees && (far < 1.1f || Time.time - k.KnownAt > 9f || m.Corner >= m.Corners && Time.time - k.KnownAt > 1f))
        {
            // Lost you. It stands there with its head up, and then its nose goes down.
            k.Prey = 0; k.Lost = Time.time; k.Follow = 0f; k.Going = false; m.Repath = 0f; k.Pause = Time.time + 7f;
            Mood(ref s, SkinMode.Listening, m.Position + Quaternion.Euler(0f, m.Yaw, 0f) * Vector3.forward * 5f + Vector3.up);
            return false;
        }
        bool runs = s.Mode == SkinMode.Chasing;
        // A drunk throws himself down the street faster than he can run, and it follows the smell of that better than anything.
        float pace = stalkRuns + (fair ? p.Controller.Drunkness.Drunk * stalkThirst : 0f);
        if (!runs && (far < 5f || Time.time - k.ModeAt > 4.5f || fair && Flat(p.SyncedVelocity).magnitude > 4.4f)) { Mood(ref s, SkinMode.Chasing, k.Known + Vector3.up); runs = true; k.Stare = Time.time + stalkWarns * .5f; }
        // Fire in its face: once it backs off a few steps. Then it knows what a torch is, for a while.
        if (sees && p.TorchLit && far < 3.6f && Time.time > k.Burnt) { k.Burnt = Time.time + 16f; k.Shy = Time.time + 2.6f; p.TorchShooedRpc(); }
        if (Time.time < k.Shy)
        {
            Vector3 off = m.Position + Flat(m.Position - k.Known).normalized * (skinCloseSpeed * dt);
            if (CityNavMesh.Sample(off, .4f, out off)) m.Position = off;
            m.Speed = skinCloseSpeed; m.Grab = 0f; m.Repath = 0f;
            m.Yaw = Mathf.MoveTowardsAngle(m.Yaw, Facing(m.Position, k.Known, m.Yaw), 300f * dt);
            return false;
        }
        if (Time.time < k.Stare)
        {
            m.Speed = 0f; m.Grab = 0f;
            m.Yaw = Mathf.MoveTowardsAngle(m.Yaw, Facing(m.Position, k.Known, m.Yaw), 300f * dt);
            return false;
        }
        pace *= Mathf.Lerp(.6f, 1f, (Time.time - k.Stare) / .9f);
        if (Time.time >= m.Repath) { m.Repath = Time.time + (far < 5f ? .08f : .25f); SkinAim(m, k.Known); }   // close up: at you, not at where you just were
        if (far < 1.3f && sees)
        {
            Vector3 back = m.Position + Flat(m.Position - k.Known).normalized * (skinCloseSpeed * dt);
            if (CityNavMesh.Sample(back, .4f, out back)) m.Position = back;
            m.Speed = skinCloseSpeed;
        }
        else if (!sees || !StalkStraight(m, k.Known, runs ? pace * .82f : stalkCreeps, 1.1f)) SkinWalk(m, runs ? far < 3.2f ? pace * .82f : pace : stalkCreeps, sees ? 1.1f : .3f, true);
        if (sees && far < 7f) m.Yaw = Mathf.MoveTowardsAngle(m.Yaw, Facing(m.Position, k.Known, m.Yaw), 300f * dt);
        bool reach = sees && Flat(p.transform.position - m.Position).magnitude < SkinCatch && Mathf.Abs(p.transform.position.y - 1f - m.Position.y) < 1.6f;
        m.Grab = reach ? m.Grab + dt : Mathf.Max(0f, m.Grab - 2f * dt);
        if (m.Grab < skinGrabs) return false;
        Seize(i, s, m, p);
        return true;
    }

    // The lights are coming back. It runs for the dark, and is gone the moment nobody is looking.
    void ServerLeave(int i, SkinState s, SkinSim m)
    {
        SkinWalk(m, 7.5f, .2f, true);
        float gone = Time.time - _mind.ModeAt;
        bool seen = false;
        foreach (var p in NetworkPlayer.All)
            seen |= p != null && p.IsSpawned && !IsHome(p.OwnerClientId) && Flat(p.transform.position - m.Position).magnitude < 60f && NetworkPlayer.Clear(p.transform.position + Vector3.up * .6f, m.Position + Vector3.up * 1.8f);
        if (gone > 14f || !seen && gone > 1.5f && Nearest(m.Position) > 9f)
        {
            s.Mode = SkinMode.None;
            SkinWrite(i, s, m, true);
            _mind = null; _stalker = -1;
            Debug.Log($"NightManager: it is gone {gone:0.0} s after the power came back");
            return;
        }
        SkinWrite(i, s, m);
    }

    /// <summary>Host, tests: what it makes of this player right now.</summary>
    internal string StalkWhy(NetworkPlayer p)
    {
        if (_mind == null || _stalker < 0) return "nothing here";
        var m = _skinSims[_stalker];
        return $"{_skins[_stalker].Mode}, {Flat(p.transform.position - m.Position).magnitude:0.00} m, {p.transform.position.y - 1f - m.Position.y:0.0} up, fair {Fair(p)}, sees {Sees(m, p)}, line {NetworkPlayer.Clear(m.Position + Vector3.up * 1.5f, Chest(p, Lying(p)))}, grab {m.Grab:0.00}, corner {m.Corner}/{m.Corners}, speed {m.Speed:0.0}, stares {_mind.Stare - Time.time:0.0}";
    }

    /// <summary>Host, tests: it stands here now, nose down, knowing nothing.</summary>
    internal void StalkerPut(Vector3 at, float yaw)
    {
        if (!IsServer || _stalker < 0) return;
        var s = _skins[_stalker];
        var m = _skinSims[_stalker];
        m.Position = at; m.Yaw = yaw; m.Speed = m.Repath = m.Grab = m.Until = 0f; m.Corners = 0;
        _mind = new StalkMind { From = at, Goal = at, ModeAt = Time.time, Pause = Time.time + 60f };
        _scents.Clear(); _walked.Clear(); _skinSpared.Clear();
        s.Mode = SkinMode.Sniffing; s.Prey = 0; s.Mind = at; s.Since = NetworkManager.ServerTime.Time;
        SkinWrite(_stalker, s, m, true);
    }
}
