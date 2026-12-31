using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

/// <summary>What a skin suit is up to. Wire values: append only.</summary>
public enum SkinMode : byte { None, Wearing, Turning, Loose, Hunting, Carrying, Cowed, Sniffing, Listening, Searching, Stalking, Chasing, Leaving }

/// <summary>
/// Skin suits (Core Mode; how many is up to the night, <see cref="NightPlan"/>): a few of the people walking round the blocks aren't people. The rule is
/// "don't be alone". The host picks who wears a skin when the city is built, decides when one comes apart, walks the
/// alien along the city's paths and rules on who is caught; <see cref="_skins"/> is replicated, so late joiners find
/// each one where and as it is. Every machine draws them (<see cref="SkinSuitView"/>), and shows the seams on somebody
/// still wearing a skin only as far as its own player is drunk.
/// <para><b>Alone</b> = no other player who is out in the streets within <see cref="skinAlone"/> metres with nothing
/// solid in between (a friend on the floor still counts). A suit comes apart when somebody alone has been within
/// <see cref="skinNotices"/> metres and in its sight for <see cref="skinPatience"/> seconds. A loose alien goes for
/// whoever is alone and stops the moment a friend turns up. With only one player in the streets nobody can help being
/// alone, so then the rule is "don't stop": a suit turns on, and an alien goes for, somebody who has stood still for
/// <see cref="skinStill"/> seconds or is on the floor; that hunt ends when you get <see cref="skinLoses"/> metres away,
/// out of sight for <see cref="skinBlind"/> seconds or it tires. Inside a bar that's open you are safe.</para>
/// <para>Caught = the ordinary knockout, then it carries you off, away from home; every machine pulls its own limp
/// copy to the claw, like a friend dragging. A friend grabbing you or a flash makes it let go and cower. Otherwise it
/// drops you after <see cref="skinCarries"/> metres and leaves you alone for a while.</para>
/// </summary>
public partial class NightManager
{
    public struct SkinState : INetworkSerializeByMemcpy, IEquatable<SkinState>
    {
        public int Seed, Ped;      // the city, and which walker wears it
        public SkinMode Mode;
        public Vector3 Position;
        public float Yaw, Speed;
        public ulong Prey;         // client id + 1: who it's after, or has
        public double Since;       // server time this mode began
        public Vector3 Mind;       // the blackout's: what it's after right now (a smell, a noise, a lid, where it saw you)
        public bool Equals(SkinState o) => Seed == o.Seed && Ped == o.Ped && Mode == o.Mode && Position == o.Position && Yaw == o.Yaw && Speed == o.Speed && Prey == o.Prey && Since == o.Since && Mind == o.Mind;
    }

    /// <summary>Seconds a skin takes to split, and the alien to stand up out of it. Metres at which it has you.</summary>
    public const float SkinSplit = 1.3f, SkinUnfold = 2.6f, SkinCatch = 1.9f;

    [Header("Skin suits (Core Mode)")]
    [SerializeField] private int skinSuits = 3;
    [Tooltip("Seconds into the run before any of them turns.")]
    [SerializeField] private float skinGrace = 75f;
    [Tooltip("How close a suit has to be to turn on you / how far a loose one senses somebody alone (m).")]
    [SerializeField] private float skinNotices = 9f, skinSenses = 40f;
    [Tooltip("A friend further off than this, or out of sight, is no company (m).")]
    [SerializeField] private float skinAlone = 12f;
    [Tooltip("Seconds near a suit before it turns / seconds within reach before it has you.")]
    [SerializeField] private float skinPatience = 1.5f, skinGrabs = .7f;
    [Tooltip("One player in the streets: standing still this long (s) makes you fair game.")]
    [SerializeField] private float skinStill = 3f;
    [Tooltip("One player in the streets: the hunt ends this far away (m), this long out of sight (s), or after this long (s).")]
    [SerializeField] private float skinLoses = 30f, skinBlind = 6f, skinTires = 45f;
    [SerializeField] private float skinSpeed = 4.8f, skinLateSpeed = 5.6f, skinCloseSpeed = 3.4f, skinCarrySpeed = 2.6f, skinRetreatSpeed = 3f;
    [Tooltip("How far it carries somebody before it drops them (m).")]
    [SerializeField] private float skinCarries = 40f;
    [Tooltip("Seconds it does nothing after dropping somebody / cowers after a flash or a rescue / leaves whoever it had alone.")]
    [SerializeField] private float skinRests = 15f, skinCowed = 8f, skinSpares = 20f;

    // Host only: where it really is (the replicated copy is written ten times a second) and how it gets there.
    sealed class SkinSim
    {
        public readonly Vector3[] Path = new Vector3[64];
        public NavMeshPath Nav;
        public int Corners, Corner;
        public Vector3 Position;
        public float Yaw, Speed, Repath, Linger, Grab, Until, Lost, Blind, Began, Carried, Sent;
    }

    NetworkList<SkinState> _skins;
    readonly List<SkinSuitView> _skinViews = new();
    readonly List<SkinSim> _skinSims = new();
    readonly Dictionary<ulong, (Vector3 at, float since)> _skinStood = new();
    readonly Dictionary<ulong, float> _skinSpared = new();
    bool _skinsDealt;

    /// <summary>Is this a night with skin suits in it?</summary>
    public bool SkinsTonight => Core && SkinsWanted > 0;
    int SkinsWanted => Kind == NightKind.None ? LootTable.IsVillage(Theme) ? skinSuits : 0 : RulesNow.Skins;
    internal NetworkList<SkinState> SkinsNow => _skins;
    /// <summary>What this machine shows for one of them (null until it has been seen).</summary>
    public SkinSuitView SkinBody(int index) => index >= 0 && index < _skinViews.Count ? _skinViews[index] : null;
    /// <summary>Host, tests: everybody counts as alone, or nobody does (and the one-player rule is off).</summary>
    internal bool? SkinAloneOverride;
    /// <summary>Host, tests: seconds into the run before they turn.</summary>
    internal float? SkinGraceOverride;
    /// <summary>Raised on every machine that sees one come apart. True = the one-player rule is on.</summary>
    public event Action<SkinState, bool> SkinTurned;

    /// <summary>Somebody has this player and won't let go because they woke up: the statue, or an alien.</summary>
    public bool Taken(NetworkPlayer p)
    {
        if (p == null) return false;
        ulong who = p.OwnerClientId + 1;
        if (_hunter.Value.Mode == HunterMode.Dragging && _hunter.Value.Victim == who) return true;
        for (int i = 0; i < _skins.Count; i++) if (_skins[i].Mode == SkinMode.Carrying && _skins[i].Prey == who) return true;
        return false;
    }

    /// <summary>The hand that has this player by a limb, on this machine (null = nobody's).</summary>
    public Vector3? MonsterHand(NetworkPlayer p) => MonsterHand(p, null);

    /// <summary>The same for pulling a limb that lies at <paramref name="from"/>: an alien's pull follows where it walked, so the body comes round corners after it.</summary>
    public Vector3? MonsterHand(NetworkPlayer p, Vector3? from)
    {
        if (p == null) return null;
        if (HunterHand(p) is Vector3 stone) return stone;
        for (int i = 0; i < _skins.Count && i < _skinViews.Count; i++)
            if (_skins[i].Mode == SkinMode.Carrying && _skins[i].Prey == p.OwnerClientId + 1 && _skinViews[i] != null && _skinViews[i].Body != null)
                return from is Vector3 limb ? _skinViews[i].TowPoint(limb) : _skinViews[i].Hand;
        return null;
    }

    void ClearSkins()
    {
        foreach (var v in _skinViews) if (v != null) Destroy(v.gameObject);
        _skinViews.Clear();
        _skinSims.Clear();
        _skinStood.Clear();
        _skinSpared.Clear();
        _skinsDealt = false;
        if (IsSpawned && IsServer) _skins.Clear();
    }

    void TickSkins()
    {
        if (!Core && !BlackoutTonight || city == null || !city.HasCity) return;
        if (IsServer) ServerTickSkins();
        var me = NetworkPlayer.Local;
        for (int i = _skinViews.Count - 1; i >= _skins.Count; i--) { if (_skinViews[i] != null) Destroy(_skinViews[i].gameObject); _skinViews.RemoveAt(i); }   // dealt again at another danger level
        for (int i = 0; i < _skins.Count; i++)
        {
            var s = _skins[i];
            if (s.Seed != city.Seed || s.Mode == SkinMode.None)
            {
                if (i < _skinViews.Count && _skinViews[i] != null) { Destroy(_skinViews[i].gameObject); _skinViews[i] = null; }
                continue;
            }
            while (_skinViews.Count <= i) _skinViews.Add(null);
            if (_skinViews[i] == null) _skinViews[i] = SkinSuitView.Build(transform);
            var before = _skinViews[i].Mode;
            _skinViews[i].Show(s, me);
            if ((before == SkinMode.Wearing && s.Mode >= SkinMode.Turning || before == SkinMode.None && s.Mode == SkinMode.Turning) && s.Ped != StrangerId) SkinTurned?.Invoke(s, SkinAloneOverride == null && Outside() <= 1);
        }
    }

    // ── host ──

    int Outside()
    {
        int n = 0;
        foreach (var p in NetworkPlayer.All) if (p != null && p.IsSpawned && !IsHome(p.OwnerClientId)) n++;
        return n;
    }

    void ServerTickSkins()
    {
        var crowd = PedestrianSystem.Instance;
        if (!_skinsDealt)
        {
            var layout = crowd != null ? crowd.Layout : null;
            if (!_planned || layout == null || layout.seed != Night.Seed) return;
            _skinsDealt = true;
            if (SkinsTonight) DealSkins(crowd, layout.seed);
        }
        if (_skins.Count == 0 || _skinSims.Count != _skins.Count || _phase.Value != NightPhase.Run) return;

        // Who has been standing about. Swaying on the spot doesn't count as going anywhere.
        foreach (var p in NetworkPlayer.All)
        {
            if (p == null) continue;
            Vector3 at = p.transform.position;
            if (!_skinStood.TryGetValue(p.OwnerClientId, out var stood) || Flat(at - stood.at).sqrMagnitude > 1.2f * 1.2f) _skinStood[p.OwnerClientId] = (at, Time.time);
        }
        bool solo = SkinAloneOverride == null && Outside() <= 1;
        for (int i = 0; i < _skins.Count; i++)
        {
            var s = _skins[i];
            var m = _skinSims[i];
            if (i == _stalker) { if (ServerStalk(i, s, m)) continue; }
            else if (Blackout >= BlackoutPhase.Dark)
            {
                // One of them at a time.
                if (s.Mode == SkinMode.Wearing) continue;
                m.Until = Mathf.Max(m.Until, Time.time + 2f);
            }
            switch (s.Mode)
            {
                case SkinMode.Wearing: ServerWear(i, s, m, crowd); break;
                case SkinMode.Turning:
                    if (NetworkManager.ServerTime.Time - s.Since < SkinSplit + SkinUnfold + .3f) break;
                    s.Mode = SkinMode.Loose; m.Until = 0f;
                    SkinWrite(i, s, m, true);
                    break;
                case SkinMode.Cowed:
                    if (Time.time < m.Until) break;
                    s.Mode = SkinMode.Loose; m.Until = Time.time + 2f;
                    SkinWrite(i, s, m, true);
                    break;
                case SkinMode.Loose: ServerLurk(i, s, m, solo); break;
                case SkinMode.Hunting: ServerHunt(i, s, m, solo); break;
                case SkinMode.Carrying: ServerCarry(i, s, m); break;
            }
        }
    }

    // A few of the walkers, picked with a private RNG: the crowd itself is the same on every machine.
    void DealSkins(PedestrianSystem crowd, int seed)
    {
        var ids = new List<int>();
        foreach (var b in crowd.Bodies)
            if (b != null && b.Id < 10000 && b.Personality != PedPersonality.Grumpy && b.GetComponentInChildren<Animator>() is Animator a && a.isHuman) ids.Add(b.Id);
        ids.Sort();
        var rng = new System.Random(seed ^ 0x51C1);
        for (int n = 0; n < SkinsWanted && ids.Count > 0; n++)
        {
            int k = rng.Next(ids.Count);
            _skins.Add(new SkinState { Seed = seed, Ped = ids[k], Mode = SkinMode.Wearing });
            _skinSims.Add(new SkinSim());
            ids.RemoveAt(k);
        }
        Debug.Log($"NightManager: {_skins.Count} skin suits among {ids.Count + _skins.Count} walkers");
    }

    bool Lying(NetworkPlayer p) => p.KnockedOut || p.Controller != null && p.Controller.IsFallen;
    // A player's position is the middle of the capsule, a metre up.
    static Vector3 Chest(NetworkPlayer p, bool lying) => p.transform.position + Vector3.up * (lying ? 0f : .4f);

    /// <summary>Host: nobody else out here close enough, and in sight, to count as company.</summary>
    internal bool Alone(NetworkPlayer p)
    {
        if (SkinAloneOverride is bool forced) return forced;
        Vector3 at = Chest(p, Lying(p));
        foreach (var q in NetworkPlayer.All)
        {
            if (q == null || q == p || !q.IsSpawned || IsHome(q.OwnerClientId)) continue;
            if (Flat(q.transform.position - p.transform.position).sqrMagnitude < skinAlone * skinAlone && NetworkPlayer.Clear(at, Chest(q, Lying(q)))) return false;
        }
        return true;
    }

    /// <summary>Host: may one of them go for this player right now?</summary>
    bool FairGame(NetworkPlayer p, bool solo)
    {
        if (p == null || !p.IsSpawned || IsHome(p.OwnerClientId) || Taken(p)) return false;
        if (_skinSpared.TryGetValue(p.OwnerClientId, out float until) && Time.time < until) return false;
        if (BarsOpen && BarDoorOf(p.transform.position) != null) return false;
        if (!solo) return Alone(p);
        return Lying(p) || _skinStood.TryGetValue(p.OwnerClientId, out var stood) && Time.time - stood.since >= skinStill;
    }

    NetworkPlayer Mark(Vector3 from, float range, bool sight, bool solo)
    {
        NetworkPlayer best = null;
        float near = range;
        foreach (var p in NetworkPlayer.All)
        {
            if (!FairGame(p, solo)) continue;
            Vector3 at = p.transform.position;
            float d = Flat(at - from).magnitude;
            if (d >= near || Mathf.Abs(at.y - 1f - from.y) > 3f) continue;
            if (sight && !NetworkPlayer.Clear(from + Vector3.up * 1.5f, Chest(p, Lying(p)))) continue;
            near = d; best = p;
        }
        return best;
    }

    static float Facing(Vector3 from, Vector3 to, float otherwise)
    {
        Vector3 way = Flat(to - from);
        return way.sqrMagnitude > .0004f ? Quaternion.LookRotation(way).eulerAngles.y : otherwise;
    }

    void ServerWear(int i, SkinState s, SkinSim m, PedestrianSystem crowd)
    {
        var body = crowd != null ? crowd.Find(s.Ped) : null;
        if (body == null || RunSeconds < (SkinGraceOverride ?? skinGrace)) return;
        Vector3 at = body.transform.position;
        bool solo = SkinAloneOverride == null && Outside() <= 1;
        var prey = Mark(at, skinNotices, true, solo);
        m.Linger = prey != null ? m.Linger + Time.deltaTime : 0f;
        if (prey == null || m.Linger < skinPatience || body.Busy) return;
        if (CityNavMesh.Sample(at, 2f, out var ground)) at = ground;
        m.Position = at; m.Yaw = Facing(at, prey.transform.position, body.transform.eulerAngles.y); m.Speed = 0f;
        s.Mode = SkinMode.Turning; s.Prey = prey.OwnerClientId + 1; s.Since = NetworkManager.ServerTime.Time;
        SkinWrite(i, s, m, true);
        if (PedestrianNet.Instance != null) PedestrianNet.Instance.Fright(at, prey.OwnerClientId, s.Ped);   // people nearby stare, film or leg it
        Debug.Log($"NightManager: a skin suit came apart next to {prey.DisplayName} ({(solo ? "standing about" : "alone")})");
    }

    void ServerLurk(int i, SkinState s, SkinSim m, bool solo)
    {
        if (Time.time >= m.Until)
        {
            // It smells somebody on their own from a long way off. One player has to be careless close by, where it can see.
            var prey = Mark(m.Position, solo ? skinNotices * 1.8f : skinSenses, solo, solo);
            if (prey != null)
            {
                s.Mode = SkinMode.Hunting; s.Prey = prey.OwnerClientId + 1; s.Since = NetworkManager.ServerTime.Time;
                m.Began = Time.time; m.Lost = m.Blind = m.Grab = m.Repath = 0f;
                SkinWrite(i, s, m, true);
                return;
            }
        }
        // Nobody to take. It keeps its distance from people who stick together, and watches them.
        NetworkPlayer near = null;
        float d = 30f;
        foreach (var p in NetworkPlayer.All)
        {
            if (p == null || !p.IsSpawned || IsHome(p.OwnerClientId)) continue;
            float far = Flat(p.transform.position - m.Position).magnitude;
            if (far < d) { d = far; near = p; }
        }
        m.Speed = 0f;
        if (near != null)
        {
            if (d < 8f)
            {
                if (Time.time >= m.Repath)
                {
                    m.Repath = Time.time + .6f;
                    // Whichever way gets it furthest from them: straight back if it can, along the wall if it can't.
                    Vector3 away = Flat(m.Position - near.transform.position).normalized, goal = m.Position;
                    float best = d + 1f;
                    foreach (float turn in new[] { 0f, 35f, -35f, 70f, -70f, 100f, -100f })
                        foreach (float far in new[] { 9f, 5f })
                        {
                            if (!CityNavMesh.Sample(m.Position + Quaternion.Euler(0f, turn, 0f) * away * far, 1.5f, out var spot)) continue;
                            float gain = Flat(spot - near.transform.position).magnitude - Mathf.Abs(turn) * .01f;
                            if (gain > best) { best = gain; goal = spot; }
                        }
                    SkinAim(m, goal);
                }
                SkinWalk(m, skinRetreatSpeed, .1f, false);
            }
            m.Yaw = Mathf.MoveTowardsAngle(m.Yaw, Facing(m.Position, near.transform.position, m.Yaw), 200f * Time.deltaTime);   // backing off, never turning its back
        }
        SkinWrite(i, s, m);
    }

    void ServerHunt(int i, SkinState s, SkinSim m, bool solo)
    {
        var p = ServerPlayer(s.Prey - 1);
        bool on = p != null && p.IsSpawned && !IsHome(p.OwnerClientId) && !Taken(p) && !(BarsOpen && BarDoorOf(p.transform.position) != null) &&
            !(_skinSpared.TryGetValue(p.OwnerClientId, out float spared) && Time.time < spared);
        float far = on ? Flat(p.transform.position - m.Position).magnitude : 999f;
        if (on && !solo)
        {
            // A friend turned up.
            m.Lost = Alone(p) ? 0f : m.Lost + Time.deltaTime;
            on = m.Lost < .8f;
        }
        else if (on)
        {
            m.Blind = NetworkPlayer.Clear(m.Position + Vector3.up * 1.6f, Chest(p, Lying(p))) ? 0f : m.Blind + Time.deltaTime;
            on = far < skinLoses && m.Blind < skinBlind && Time.time - m.Began < skinTires;
        }
        if (!on)
        {
            s.Mode = SkinMode.Loose; s.Prey = 0;
            m.Speed = 0f; m.Repath = 0f;
            m.Until = Time.time + (solo ? skinRests : 1.5f);
            SkinWrite(i, s, m, true);
            return;
        }
        if (Time.time >= m.Repath) { m.Repath = Time.time + .35f; SkinAim(m, p.transform.position - Vector3.up); }
        if (far < 1.3f)
        {
            // Right on top of them (it came out of its skin there, or they ran into it): a step back, so it can bend over them.
            Vector3 back = m.Position + Flat(m.Position - p.transform.position).normalized * (skinCloseSpeed * Time.deltaTime);
            if (CityNavMesh.Sample(back, .4f, out back)) m.Position = back;
            m.Speed = skinCloseSpeed;
        }
        else SkinWalk(m, far < 5f ? skinCloseSpeed : BarsOpen ? skinSpeed : skinLateSpeed, 1.4f, true);
        if (far < 7f) m.Yaw = Mathf.MoveTowardsAngle(m.Yaw, Facing(m.Position, p.transform.position, m.Yaw), 300f * Time.deltaTime);
        bool reach = far < SkinCatch && Mathf.Abs(p.transform.position.y - 1f - m.Position.y) < 1.6f;
        m.Grab = reach ? m.Grab + Time.deltaTime : Mathf.Max(0f, m.Grab - 2f * Time.deltaTime);
        if (m.Grab >= skinGrabs) { Seize(i, s, m, p); return; }
        SkinWrite(i, s, m);
    }

    void Seize(int i, SkinState s, SkinSim m, NetworkPlayer prey)
    {
        m.Grab = 0f; m.Speed = 0f; m.Repath = 0f;
        if (!prey.KnockedOut && (prey.ServerSlip() || !prey.ServerGoDown()))
        {
            // An empty mask in its claws, or an extra life: it shrinks back from whatever that was.
            _skinSpared[prey.OwnerClientId] = Time.time + skinCowed + 4f;
            Cow(i, s, m);
            return;
        }
        ReportTrouble(prey.OwnerClientId, 4);
        s.Mode = SkinMode.Carrying; s.Prey = prey.OwnerClientId + 1; s.Since = NetworkManager.ServerTime.Time;
        m.Carried = m.Lost = 0f;
        m.Until = Time.time + 1.1f;   // let them hit the floor first
        // Anywhere but home.
        Vector3 home = city.Home != null ? city.Home.position : m.Position, best = m.Position;
        float score = float.MinValue;
        m.Nav ??= new NavMeshPath();
        for (int k = 0; k < 12; k++)
        {
            Vector3 way = Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward * (skinCarries * (k % 2 == 0 ? 1f : .75f));
            if (!CityNavMesh.Sample(m.Position + way, 4f, out var at) || CityNavMesh.Path(m.Position, at, m.Nav, m.Path, out float length) == 0 || length > skinCarries * 2f) continue;
            float x = (at - home).magnitude - length * .3f;
            if (x > score) { score = x; best = at; }
        }
        SkinAim(m, best);
        SkinWrite(i, s, m, true);
        Debug.Log($"NightManager: an alien has {prey.DisplayName}");
    }

    void ServerCarry(int i, SkinState s, SkinSim m)
    {
        var victim = ServerPlayer(s.Prey - 1);
        bool freed = victim != null && victim.DraggedBy != null;
        // The body catches on things. It slows down and pulls, and if that doesn't free it, it lets go.
        float behind = victim != null ? Flat(victim.transform.position - m.Position).magnitude : 0f;
        m.Lost = behind > 3.2f && Time.time >= m.Until ? m.Lost + Time.deltaTime : 0f;
        bool over = victim == null || freed || IsHome(victim.OwnerClientId) || !victim.KnockedOut || m.Carried >= skinCarries || m.Corner >= m.Corners || m.Lost > 3f || behind > 9f;
        if (over)
        {
            Debug.Log($"NightManager: an alien lets go after {m.Carried:0.0} m ({(victim == null ? "they left" : freed ? "a friend took hold" : IsHome(victim.OwnerClientId) ? "home" : !victim.KnockedOut ? "awake" : m.Carried >= skinCarries ? "far enough" : m.Corner >= m.Corners ? "end of the way" : $"the body caught, {behind:0.0} m behind")})");
            if (victim != null) _skinSpared[victim.OwnerClientId] = Time.time + skinSpares;
            m.Speed = 0f; m.Repath = 0f;
            if (freed) { Cow(i, s, m); return; }
            s.Mode = SkinMode.Loose; s.Prey = 0;
            m.Until = Time.time + skinRests;
            SkinWrite(i, s, m, true);
            return;
        }
        if (Time.time < m.Until) return;
        float pull = Mathf.InverseLerp(4f, 2.2f, behind);
        float step = SkinWalk(m, skinCarrySpeed * pull, .2f, true);
        m.Carried += step;
        if (pull > .5f && step < .0001f) m.Carried = skinCarries;   // arrived
        SkinWrite(i, s, m);
    }

    void Cow(int i, SkinState s, SkinSim m)
    {
        s.Mode = SkinMode.Cowed; s.Prey = 0; s.Since = NetworkManager.ServerTime.Time;
        m.Speed = 0f;
        m.Until = Time.time + skinCowed;
        SkinWrite(i, s, m, true);
    }

    /// <summary>Host: a camera went off. One caught in the beam drops whoever it has and cowers.</summary>
    internal void FlashSkins(Vector3 from, Vector3 aim, ulong by)
    {
        for (int i = 0; i < _skins.Count && i < _skinSims.Count; i++)
        {
            var s = _skins[i];
            if (s.Mode < SkinMode.Loose || !NetworkPlayer.Lit(from, aim, _skinSims[i].Position + Vector3.up * 1.8f)) continue;
            if (s.Mode == SkinMode.Carrying && s.Prey != 0) _skinSpared[s.Prey - 1] = Time.time + skinSpares;
            if (i == _stalker) { ServerGoal(NightGoal.Photo); ServerMet(by, Foe.Stalker, true); }
            else ServerMet(by, s.Ped >= 20000 ? Foe.Boss : Foe.SkinSuit, true);
            Cow(i, s, _skinSims[i]);
        }
    }

    /// <summary>Host, tests: one of them stands here, loose, whatever it was doing.</summary>
    internal void SkinPut(int index, Vector3 at, float rests = 0f)
    {
        if (!IsServer || index < 0 || index >= _skins.Count) return;
        var s = _skins[index];
        var m = _skinSims[index];
        if (s.Mode < SkinMode.Loose) { s.Since = NetworkManager.ServerTime.Time - 60.0; }
        s.Mode = SkinMode.Loose; s.Prey = 0;
        m.Position = at; m.Speed = 0f; m.Repath = 0f; m.Corners = 0; m.Until = Time.time + rests;
        SkinWrite(index, s, m, true);
    }

    /// <summary>Host, tests: how often anything in a skin has looked for a way somewhere.</summary>
    internal int PathsAsked { get; private set; }

    void SkinAim(SkinSim m, Vector3 goal)
    {
        PathsAsked++;
        m.Nav ??= new NavMeshPath();
        m.Corners = CityNavMesh.Path(m.Position, goal, m.Nav, m.Path, out _);
        m.Corner = 1;
    }

    float SkinWalk(SkinSim m, float speed, float stop, bool turn)
    {
        float dt = Time.deltaTime, left = speed * dt;
        Vector3 was = m.Position;
        while (left > 0f && m.Corner < m.Corners)
        {
            Vector3 to = m.Path[m.Corner] - m.Position;
            float far = to.magnitude, room = m.Corner == m.Corners - 1 ? Mathf.Max(0f, far - stop) : far;
            if (turn && far > .05f) m.Yaw = Mathf.MoveTowardsAngle(m.Yaw, Facing(Vector3.zero, to, m.Yaw), 300f * dt);
            float go = Mathf.Min(left, room);
            if (far > .001f) m.Position += to / far * go;
            left -= go;
            if (go < room || room < far) break;
            m.Corner++;
        }
        float moved = (m.Position - was).magnitude;
        m.Speed = dt > 0f ? moved / dt : 0f;
        return moved;
    }

    // Changes of mind go out at once, the walk ten times a second: every machine eases its own copy along.
    void SkinWrite(int i, SkinState s, SkinSim m, bool now = false)
    {
        s.Position = m.Position; s.Yaw = m.Yaw; s.Speed = m.Speed;
        if (!now && Time.time < m.Sent) return;
        m.Sent = Time.time + .1f;
        if (!s.Equals(_skins[i])) _skins[i] = s;
    }
}
