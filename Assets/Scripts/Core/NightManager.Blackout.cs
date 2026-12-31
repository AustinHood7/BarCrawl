using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>Where the blackout has got to. Worked out from the shared clock, never sent.</summary>
public enum BlackoutPhase : byte { None, Omens, Cut, Dark, Arrival, Hunt, Returning }

/// <summary>
/// The blackout (Core Mode, every city, once a night): the town goes wrong for a while, the power dies block by block towards
/// the crew, one lamp comes back on with somebody standing under it, and that somebody isn't a person. Then it hunts by smell,
/// hearing and sight (NightManager.Stalker.cs) until the lights come back. You run or you hide (NightManager.Hides.cs).
/// <para>The host decides when, and at the right moments where; all of it is one small <see cref="BlackoutState"/>. Everything
/// else is a function of the shared clock (<see cref="BlackoutNow"/>), so every machine and every late joiner is at the same
/// second of the same event. What it looks and sounds like is <see cref="BlackoutLook"/>.</para>
/// </summary>
public partial class NightManager
{
    public struct BlackoutState : INetworkSerializeByMemcpy, IEquatable<BlackoutState>
    {
        public int Seed;
        public double Start, End;        // server time: the first omen, the first block to get its power back
        public Vector3 Centre, Lamp;     // what the dark closes in on; foot of the last lamp
        public Vector3 RoofA, RoofB;     // where something walks along a roof edge (zero = nowhere)
        public float Lost;               // seconds the trains stood still in an earlier one tonight
        public bool Equals(BlackoutState o) => Seed == o.Seed && Start == o.Start && End == o.End && Centre == o.Centre && Lamp == o.Lamp && RoofA == o.RoofA && RoofB == o.RoofB && Lost == o.Lost;
    }

    /// <summary>Seconds after the first omen: the power starts to go, the last block goes, the last lamp comes back, its skin splits, it hunts.</summary>
    public const float CutAt = 20f, DarkAt = 28f, LampAt = 29.6f, SplitAt = 32.2f, HuntAt = SplitAt + SkinSplit + SkinUnfold + .3f;
    /// <summary>Seconds the power takes to come back, block by block.</summary>
    public const float ReturnTakes = 8f;
    /// <summary>The stranger under the lamp, in the crowd's numbering.</summary>
    internal const int StrangerId = 15151;

    [Header("Blackout")]
    [Tooltip("Off = only in Core Mode. On = the ordinary game gets it too.")]
    [SerializeField] private bool blackoutInEveryMode;
    [Tooltip("The first omen comes somewhere between these (s into the run). Never so late that it runs into last call.")]
    [SerializeField] private Vector2 blackoutBetween = new(255f, 400f);
    [Tooltip("Seconds it hunts before the power comes back.")]
    [SerializeField] private float blackoutHunt = 90f;

    [Tooltip("HOW DARK IT GETS. What's left of an ordinary night's light: sky, moon, fog and the few metres you can make out around you. 0 = black, 1 = as if the power were on.")]
    [SerializeField, Range(0f, 1f)] private float blackoutLight = .07f;

    /// <summary>What's left of the light in the dark: the one number for how dark it gets.</summary>
    public float BlackoutLight { get => blackoutLight; internal set => blackoutLight = value; }

    readonly NetworkVariable<BlackoutState> _blackout = new();
    bool _blackoutSet;
    int _blackoutStep;

    /// <summary>The one switch: does the blackout belong to this kind of night?</summary>
    public bool BlackoutTonight => Core || blackoutInEveryMode;
    public BlackoutState BlackoutNow => _blackout.Value;
    /// <summary>Seconds since the first omen (below 0 = not yet, or not tonight).</summary>
    public float BlackoutAge
    {
        get
        {
            var b = _blackout.Value;
            if (!IsSpawned || b.Start == 0.0 || _phase.Value != NightPhase.Run || city == null || b.Seed != city.Seed) return -1f;
            return (float)(NetworkManager.ServerTime.Time - b.Start);
        }
    }
    /// <summary>Seconds since the power started to come back (below 0 = it hasn't).</summary>
    public float BlackoutOver => BlackoutAge < 0f ? -1f : (float)(NetworkManager.ServerTime.Time - _blackout.Value.End);
    public BlackoutPhase Blackout
    {
        get
        {
            float t = BlackoutAge, over = BlackoutOver;
            if (t < 0f || over >= ReturnTakes) return BlackoutPhase.None;
            if (over >= 0f) return BlackoutPhase.Returning;
            return t < CutAt ? BlackoutPhase.Omens : t < DarkAt ? BlackoutPhase.Cut : t < LampAt ? BlackoutPhase.Dark : t < HuntAt ? BlackoutPhase.Arrival : BlackoutPhase.Hunt;
        }
    }
    /// <summary>How wrong the night has got: 0 = it's just a night out .. 1 = the power is about to go, 2 = it's back on again.</summary>
    public float Uneasy
    {
        get
        {
            if (BlackoutAge >= 0f) return BlackoutOver >= 0f ? 2f : 1f;
            var b = _blackout.Value;
            // Nothing is coming on a turf night: it's just a town with something wrong in it.
            if (b.Start == 0.0 && Kind == NightKind.Turf) return Mathf.Clamp01(RunSeconds / 330f) * .35f;
            return Mathf.Clamp01(RunSeconds / (b.Start == 0.0 ? 330f : Mathf.Max(60f, (float)(b.Start - _runStart.Value))));
        }
    }
    /// <summary>The lights are out and it's about.</summary>
    public bool Hunted => Blackout is BlackoutPhase.Arrival or BlackoutPhase.Hunt;

    /// <summary>Cars go about as usual. From the first omen they make for the kerb or for somewhere else, and they come back with the light.</summary>
    public bool CarsOut => Blackout == BlackoutPhase.None || Blackout == BlackoutPhase.Returning && BlackoutOver > 2f;
    /// <summary>Seconds of running the trains have lost to the blackout so far: they roll to a stop as the power goes and pull away when it's back.</summary>
    public float StoodStill
    {
        get
        {
            const float Rolls = 4f, Pulls = 5f;
            float t = BlackoutAge - (CutAt + 2f), back = BlackoutOver - 2f;
            float before = _blackout.Value.Lost;
            if (t <= 0f) return before;
            float x = back > 0f ? t - back : t, lost = x < Rolls ? x * x / (2f * Rolls) : x - Rolls * .5f;
            return before + (back <= 0f ? lost : lost + (back < Pulls ? back - back * back / (2f * Pulls) : Pulls * .5f));
        }
    }

    void ClearBlackout()
    {
        _blackoutSet = false;
        _blackoutStep = _blackoutsHad = 0;
        ClearStalker();
        ClearHides();
        if (IsSpawned && IsServer) _blackout.Value = default;
    }

    void TickBlackout()
    {
        if (!BlackoutTonight || city == null || !city.HasCity) return;
        if (IsServer) ServerTickBlackout();
        TickStranger();
    }

    /// <summary>Host: the power goes this many seconds from now, whatever was planned (tests, and the Test menu).</summary>
    internal void BlackoutIn(float seconds, float hunt = -1f)
    {
        if (!IsServer || _phase.Value != NightPhase.Run) return;
        ClearStalker();
        _blackoutSet = true;
        _blackoutStep = 0;
        double start = NetworkManager.ServerTime.Time + seconds;
        _blackout.Value = new BlackoutState { Seed = city.Seed, Start = start, End = start + HuntAt + (hunt > 0f ? hunt : blackoutHunt) };
    }

    /// <summary>Host, tests: skip ahead to this many seconds after the first omen, or let the power come back now.</summary>
    internal void BlackoutSkip(float to) { var b = _blackout.Value; double by = NetworkManager.ServerTime.Time - to - b.Start; b.Start += by; b.End += by; _blackout.Value = b; }
    internal void BlackoutEnd() { var b = _blackout.Value; b.End = NetworkManager.ServerTime.Time; _blackout.Value = b; }

    // ── host ──

    void ServerTickBlackout()
    {
        PlanHides();
        if (_phase.Value != NightPhase.Run) return;
        if (!_blackoutSet)
        {
            _blackoutSet = true;
            if (Kind != NightKind.None && PlanBlackouts()) return;
            float all = HuntAt + blackoutHunt + ReturnTakes + 6f, latest = CrawlSeconds - all;
            if (latest < 60f) return;   // no room for it before last call
            float from = Mathf.Min(blackoutBetween.x, latest), to = Mathf.Min(blackoutBetween.y, latest);
            double start = _runStart.Value + from + new System.Random(Night.Seed ^ 0xB1AC).NextDouble() * (to - from);
            _blackout.Value = new BlackoutState { Seed = city.Seed, Start = start, End = start + HuntAt + blackoutHunt };
            Debug.Log($"NightManager: the power goes {start - _runStart.Value:0} s into the run");
        }
        float t = BlackoutAge;
        if (t < 0f || NextBlackout()) return;
        var b = _blackout.Value;
        ServerSenses(t);
        if (_blackoutStep == 0) { _blackoutStep = 1; if (FindRoof(out b.RoofA, out b.RoofB)) _blackout.Value = b; }
        if (_blackoutStep == 1 && t >= CutAt - .6f)
        {
            _blackoutStep = 2;
            // It closes in on home: the lamps in that street go last, so whoever looks up sees which way it is.
            var p = Somebody();
            b.Centre = city.Home != null ? city.Home.position + city.Home.forward * 4f : p != null ? p.transform.position : city.SpawnPoints[0].position;
            _blackout.Value = b;
        }
        if (_blackoutStep == 2 && t >= DarkAt)
        {
            _blackoutStep = 3;
            b.Centre = b.Lamp = LastLamp(Somebody());
            _blackout.Value = b;
        }
        if (_blackoutStep == 3 && t >= LampAt - .2f) { _blackoutStep = 4; ServerStranger(b.Lamp); }
        if (_blackoutStep == 4 && t >= SplitAt) { _blackoutStep = 5; ServerReveal(); }
    }

    /// <summary>Host: whoever this night is about right now: out in the streets, on their feet if anybody is.</summary>
    NetworkPlayer Somebody()
    {
        NetworkPlayer best = null;
        int score = -1;
        foreach (var p in NetworkPlayer.All)
        {
            if (p == null || !p.IsSpawned || IsHome(p.OwnerClientId)) continue;
            int s = (p.KnockedOut ? 0 : 4) + (BarDoorOf(p.transform.position) == null ? 2 : 0) + ((int)p.OwnerClientId + Night.Seed & 1);
            if (s > score) { score = s; best = p; }
        }
        return best;
    }

    // Host: a lamp the player can see, in front of them if possible, near enough to matter and far enough to run from.
    Vector3 LastLamp(NetworkPlayer p)
    {
        Vector3 me = p != null ? p.transform.position : city.SpawnPoints[0].position, best = default;
        Vector3 eye = me + Vector3.up * .6f, ahead = p != null ? p.transform.forward : Vector3.forward;
        // From inside a bar: what stands outside its door.
        if (BarDoorOf(me) is Transform door) { eye = door.position + door.forward * 2f + Vector3.up * 1.6f; ahead = door.forward; me = eye; }
        float top = float.MinValue;
        var path = new UnityEngine.AI.NavMeshPath();
        var corners = new Vector3[64];
        var root = PedestrianSystem.Instance != null && PedestrianSystem.Instance.Layout != null ? PedestrianSystem.Instance.Layout.root : null;
        if (root != null)
            foreach (var l in root.GetComponentsInChildren<Light>(true))
            {
                if (l.name is not ("LampLight" or "ParkLampLight")) continue;
                Vector3 at = l.transform.position, way = Flat(at - me);
                float d = way.magnitude;
                if (d > 60f || !Foot(at, out var foot)) continue;
                bool clear = NetworkPlayer.Clear(eye, foot + Vector3.up * 1.5f);
                float s = (clear ? 60f : 0f) + 14f * Vector3.Dot(way / Mathf.Max(.1f, d), ahead) - Mathf.Abs(d - 15f) * 1.5f - (d < 9f ? 40f : 0f);
                if (s > top && CityNavMesh.Path(city.MeetingDoor.position, foot, path, corners, out _) > 0) { top = s; best = foot; }   // it has to be able to walk away from there
            }
        if (top > float.MinValue) return best;
        // Not a lamp for miles (a park, a square): it finds one of its own to stand under.
        for (int i = 0; i < 24; i++)
            if (CityNavMesh.Sample(me + Quaternion.Euler(0f, i * 30f, 0f) * ahead * (i < 12 ? 14f : 9f) - Vector3.up, 1.5f, out var at) && (i > 11 || NetworkPlayer.Clear(eye, at + Vector3.up * 1.5f))) return at;
        return me - Vector3.up;

        static bool Foot(Vector3 lamp, out Vector3 at)
        {
            at = lamp;
            return Physics.Raycast(lamp + Vector3.down * .5f, Vector3.down, out var hit, 12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && CityNavMesh.Sample(hit.point, 1.2f, out at);
        }
    }

    // Host: a roof edge somebody down here can see something walk along.
    bool FindRoof(out Vector3 a, out Vector3 b)
    {
        a = b = default;
        var p = Somebody();
        var L = PedestrianSystem.Instance != null ? PedestrianSystem.Instance.Layout : null;
        if (p == null || L == null) return false;
        Vector3 eye = p.transform.position + Vector3.up * .6f;
        float top = float.MinValue;
        foreach (var f in L.frontages)
        {
            if (f.width < 7f) continue;
            Vector3 along = Vector3.Cross(Vector3.up, f.normal), mid = f.front - f.normal * .45f;
            Vector3 one = L.World(mid - along * (f.width * .5f - 1f)), two = L.World(mid + along * (f.width * .5f - 1f));
            float d = Flat(one - eye).magnitude;
            if (d < 10f || d > 65f || !Up(ref one) || !Up(ref two) || Mathf.Abs(one.y - two.y) > .4f || one.y - eye.y > d * 1.2f) continue;
            // Most of the walk has to show against the sky; awnings and signs may take a bite out of it.
            int seen = 0;
            for (int i = 0; i < 4; i++) if (NetworkPlayer.Clear(eye, Vector3.Lerp(one, two, i / 3f) + Vector3.up * 1.7f)) seen++;
            if (seen < 3) continue;
            float s = Vector3.Dot(Flat(one - eye).normalized, p.transform.forward) * 14f - Mathf.Abs(d - 21f) * 1.5f;
            if (s > top) { top = s; a = one; b = two; }
        }
        return top > float.MinValue;

        static bool Up(ref Vector3 at)
        {
            if (!Physics.Raycast(at + Vector3.up * 90f, Vector3.down, out var hit, 95f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            at = hit.point;
            return at.y > 5f;
        }
    }
}
