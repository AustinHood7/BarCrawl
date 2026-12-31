using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

/// <summary>What the statue is up to. Wire values: append only.</summary>
public enum HunterMode : byte { None, Plinth, Loose, Dragging, Resting }

/// <summary>
/// The founder's statue (Core Mode, The Village): it moves only while nobody is looking, and it's coming for you.
/// The host moves it along the city's paths and decides who is caught. <see cref="_hunter"/> is replicated, so late joiners
/// find it where it stands. Every player says whether they can see it (<see cref="NetworkPlayer.SeesHunter"/>, their own
/// camera and eyelids decide), and a machine never shows it moving while its own player looks: the new place waits for a blink.
/// Catching knocks you out through the ordinary knockout. Then it drags you away from home; every machine pulls its own limp
/// copy toward the stone hand, like a friend dragging. Watching it closely, a flash or a friend grabbing you makes it let go.
/// If its victim leaves the game it goes back to hunting. A new city puts it back on a plinth, or nowhere.
/// </summary>
public partial class NightManager
{
    public struct HunterState : INetworkSerializeByMemcpy, IEquatable<HunterState>
    {
        public int Seed;
        public HunterMode Mode;
        public byte Pose;          // 0 toasting, 1 stalking, 2 reaching
        public Vector3 Position, Plinth;
        public float Yaw, PlinthYaw;
        public ulong Victim;       // client id + 1
        public bool Equals(HunterState o) => Seed == o.Seed && Mode == o.Mode && Pose == o.Pose && Position == o.Position && Plinth == o.Plinth && Yaw == o.Yaw && PlinthYaw == o.PlinthYaw && Victim == o.Victim;
    }

    [Header("Statue (Core Mode)")]
    [Tooltip("Seconds into the run before it climbs down. The first night it waits for last call.")]
    [SerializeField] private float hunterWakes = 420f;
    [SerializeField] private float hunterSpeed = 3.2f, hunterLateSpeed = 4.6f, hunterDragSpeed = 2.4f;
    [Tooltip("How far it drags somebody before it loses interest.")]
    [SerializeField] private float hunterDrags = 25f;
    [Tooltip("Seconds it stands still after a flash / after letting somebody go.")]
    [SerializeField] private float hunterFrozen = 6f, hunterRests = 15f;
    public const float PlinthHeight = 1.05f, CatchRange = 1.15f, HunterNear = 38f;

    readonly NetworkVariable<HunterState> _hunter = new();
    HunterView _hunterView;
    readonly Vector3[] _hunterPath = new Vector3[64];
    NavMeshPath _hunterNav;
    int _hunterCorners, _hunterCorner;
    float _hunterRepath, _hunterStill, _hunterHush, _hunterDragged, _hunterStared;
    Vector3 _hunterGoal, _noiseAt;
    float _noiseUntil = -1f;
    bool _hunterPlaced;

    public HunterState Hunter => _hunter.Value;
    /// <summary>It's off its plinth, somewhere out there.</summary>
    public bool HunterLoose => _phase.Value == NightPhase.Run && _hunter.Value.Seed == Night.Seed && _hunter.Value.Mode >= HunterMode.Loose;
    /// <summary>Where it stands on this machine right now (what the local player sees).</summary>
    public HunterView HunterBody => _hunterView;
    /// <summary>Host, tests: nobody counts as looking, or everybody does.</summary>
    internal bool? HunterWatchedOverride;
    /// <summary>Host, tests: seconds into the run at which it wakes.</summary>
    internal float? HunterWakesOverride;
    /// <summary>Raised on every machine when it leaves its plinth.</summary>
    public event Action HunterGone;

    /// <summary>The hand that has this player by the wrist, on this machine (null = nobody's).</summary>
    public Vector3? HunterHand(NetworkPlayer p) =>
        _hunterView != null && _hunter.Value.Mode == HunterMode.Dragging && p != null && _hunter.Value.Victim == p.OwnerClientId + 1 ? _hunterView.Hand : null;

    /// <summary>Host: something rattled. It hears that, and too much of it wakes it early.</summary>
    internal void HearNoise(Vector3 at)
    {
        Racket(at, 24f);
        if (!IsServer || !Core || _phase.Value != NightPhase.Run || _night.Value.Twist == Twist.Storm) return;   // nothing carries in this weather
        _noiseAt = at;
        _noiseUntil = Time.time + 9f;
        if (_hunter.Value.Mode == HunterMode.Plinth) _hunterHush = Mathf.Min(_hunterHush + 1.5f, 90f);
    }

    void ClearHunter()
    {
        if (_hunterView != null) { Destroy(_hunterView.gameObject); _hunterView = null; }
        _hunterPlaced = false;
        _hunterHush = 0f;
        _noiseUntil = -1f;
        if (IsSpawned && IsServer) _hunter.Value = default;
    }

    void TickHunter()
    {
        if (!Core || city == null || !city.HasCity) return;
        if (IsServer) ServerTickHunter();
        var s = _hunter.Value;
        if (s.Mode == HunterMode.None || s.Seed != city.Seed) return;
        if (_hunterView == null) _hunterView = HunterView.Build(s, transform);
        var before = _hunterView.Mode;
        _hunterView.Show(s, NetworkPlayer.Local);
        if (before == HunterMode.Plinth && s.Mode >= HunterMode.Loose) HunterGone?.Invoke();
    }

    // ── host ──

    void ServerTickHunter()
    {
        var layout = PedestrianSystem.Instance != null ? PedestrianSystem.Instance.Layout : null;
        if (!_hunterPlaced)
        {
            if (!_planned || layout == null || layout.seed != Night.Seed) return;
            _hunterPlaced = true;
            if (LootTable.IsVillage(Theme)) PlaceHunter(layout);
        }
        var s = _hunter.Value;
        if (s.Mode == HunterMode.None || _phase.Value != NightPhase.Run) return;

        bool watched = HunterWatchedOverride ?? false;
        float nearestEye = float.MaxValue;
        if (HunterWatchedOverride == null)
            foreach (var p in NetworkPlayer.All)
            {
                if (p == null || !p.SeesHunter || IsHome(p.OwnerClientId)) continue;
                watched = true;
                nearestEye = Mathf.Min(nearestEye, (p.transform.position - s.Position).magnitude);
            }

        if (s.Mode == HunterMode.Plinth)
        {
            float wakes = HunterWakesOverride ?? (Night.Number == 1 || Kind == NightKind.Turf ? CrawlSeconds : hunterWakes) - _hunterHush;
            if (RunSeconds < wakes || watched) return;
            // Down it climbs, on the side away from the brass plate.
            if (!CityNavMesh.Sample(s.Plinth - Quaternion.Euler(0f, s.PlinthYaw, 0f) * Vector3.forward * 1.6f, 2f, out var down)) return;
            s.Position = down; s.Mode = HunterMode.Loose; s.Pose = 1;
            _hunterRepath = 0f;
            _hunter.Value = s;
            Debug.Log("NightManager: the statue is off its plinth");
            return;
        }

        if (s.Mode == HunterMode.Dragging) { ServerDrag(s, watched, nearestEye); return; }
        if (watched || Time.time < _hunterStill) return;
        if (s.Mode == HunterMode.Resting) s.Mode = HunterMode.Loose;

        var prey = Prey(s.Position, out Vector3 goal);
        if (Time.time >= _hunterRepath) { _hunterRepath = Time.time + .4f; Aim(s.Position, goal); }
        float speed = BarsOpen ? hunterSpeed : hunterLateSpeed;
        Walk(ref s, speed, prey != null ? .8f : 1.5f);
        float left = prey != null ? Flat(prey.transform.position - s.Position).magnitude : 99f;
        if (left < 6f) s.Yaw = Quaternion.LookRotation(Flat(prey.transform.position - s.Position) + Vector3.forward * .001f).eulerAngles.y;
        s.Pose = (byte)(left < 4.5f ? 2 : left < 16f ? 1 : 0);
        if (prey != null && left < CatchRange && Mathf.Abs(prey.transform.position.y - 1f - s.Position.y) < 1.4f) Catch(ref s, prey);
        if (!s.Equals(_hunter.Value)) _hunter.Value = s;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    void PlaceHunter(CityLayout L)
    {
        foreach (var b in L.blocks)
        {
            if (b.kind != CityLayout.BlockKind.Park) continue;
            // Beside a path, facing it.
            for (float out_ = 3.2f; out_ < 14f; out_ += .8f)
                for (int k = 0; k < 8; k++)
                {
                    float side = (k & 1) * 2 - 1, half = (k & 2) - 1;
                    bool along = (k & 4) != 0;
                    Vector3 at = b.center + (along ? new Vector3(out_ * half, 0f, 2.7f * side) : new Vector3(2.7f * side, 0f, out_ * half));
                    Vector3 face = along ? Vector3.back * side : Vector3.left * side;
                    if (Mathf.Abs(at.x - b.center.x) > b.size.x * .5f - 2f || Mathf.Abs(at.z - b.center.z) > b.size.y * .5f - 2f || !L.ClearAt(at, 1.15f)) continue;
                    at.y = L.sidewalkHeight;
                    Vector3 world = L.World(at);
                    if (!CityNavMesh.Sample(world, 1f, out var ground)) continue;
                    ground.x = world.x; ground.z = world.z;
                    bool free = true;
                    foreach (var c in Physics.OverlapBox(ground + Vector3.up * 1.7f, new Vector3(.95f, 1.4f, .95f), Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        free &= c.attachedRigidbody != null;
                    if (!free) continue;
                    float yaw = Quaternion.LookRotation(L.WorldDir(at, face)).eulerAngles.y;
                    _hunter.Value = new HunterState { Seed = L.seed, Mode = HunterMode.Plinth, Plinth = ground, PlinthYaw = yaw, Position = ground + Vector3.up * PlinthHeight, Yaw = yaw };
                    return;
                }
        }
        Debug.LogWarning("NightManager: no room for the statue");
    }

    /// <summary>Somebody it can go for, and where to walk. Inside a bar you're safe while the bar is open: it waits outside.</summary>
    NetworkPlayer Prey(Vector3 from, out Vector3 goal)
    {
        NetworkPlayer best = null;
        float near = float.MaxValue;
        goal = from;
        bool heard = Time.time < _noiseUntil;
        foreach (var p in NetworkPlayer.All)
        {
            if (p == null || !p.IsSpawned || IsHome(p.OwnerClientId) || p.KnockedOut || p.Disguised) continue;
            Vector3 at = p.transform.position;
            var door = BarsOpen ? BarDoorOf(at) : null;
            float d = (at - from).magnitude * (heard && (at - _noiseAt).sqrMagnitude < 25f ? .4f : 1f) + (door != null ? 40f : 0f);
            if (d >= near) continue;
            near = d;
            best = door != null ? null : p;
            goal = door != null ? door.position + door.forward * 7f : at - Vector3.up;
        }
        return best;
    }

    /// <summary>The door of the bar this place is inside of (null = out in the street).</summary>
    internal Transform BarDoorOf(Vector3 at)
    {
        static bool In(Transform door, Transform order, Vector3 at)
        {
            if (door == null || order == null) return false;
            Vector3 deep = Flat(order.position - door.position), p = Flat(at - door.position);
            float d = deep.magnitude, along = d > .1f ? Vector3.Dot(p, deep / d) : -1f;
            return along > .6f && along < d + 5f && (p - deep / d * along).magnitude < 6.5f;
        }
        foreach (var bar in city.Bars) if (bar != null && In(bar.transform, bar.OrderPoint, at)) return bar.transform;
        return In(city.MeetingDoor, city.MeetingOrderPoint, at) ? city.MeetingDoor : null;
    }

    void Aim(Vector3 from, Vector3 goal)
    {
        _hunterGoal = goal;
        _hunterNav ??= new NavMeshPath();
        _hunterCorners = CityNavMesh.Path(from, goal, _hunterNav, _hunterPath, out _);
        _hunterCorner = 1;
    }

    void Walk(ref HunterState s, float speed, float stop)
    {
        float left = speed * Time.deltaTime;
        while (left > 0f && _hunterCorner < _hunterCorners)
        {
            Vector3 to = _hunterPath[_hunterCorner] - s.Position;
            float far = to.magnitude, room = _hunterCorner == _hunterCorners - 1 ? Mathf.Max(0f, far - stop) : far;
            if (far > .05f) s.Yaw = Quaternion.LookRotation(Flat(to) + Vector3.forward * .0001f).eulerAngles.y;
            float go = Mathf.Min(left, room);
            if (far > .001f) s.Position += to / far * go;
            left -= go;
            if (go < room || room < far) break;
            _hunterCorner++;
        }
    }

    void Catch(ref HunterState s, NetworkPlayer prey)
    {
        _hunterRepath = 0f;
        if (prey.ServerSlip() || !prey.ServerGoDown())
        {
            // A mask in its hand and nobody in it, or an extra life: it has to start over.
            _hunterStill = Time.time + hunterRests;
            s.Mode = HunterMode.Resting;
            return;
        }
        ReportTrouble(prey.OwnerClientId, 4);
        s.Mode = HunterMode.Dragging;
        s.Victim = prey.OwnerClientId + 1;
        s.Pose = 1;
        _hunterDragged = _hunterStared = 0f;
        _hunterStill = Time.time + 1.1f;   // let them hit the floor first
        // Anywhere but home.
        Vector3 home = city.Home != null ? city.Home.position : s.Position, best = s.Position;
        float score = float.MinValue;
        _hunterNav ??= new NavMeshPath();
        for (int i = 0; i < 12; i++)
        {
            Vector3 way = Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * (hunterDrags * (i % 2 == 0 ? 1f : .75f));
            if (!CityNavMesh.Sample(s.Position + way, 4f, out var at) || CityNavMesh.Path(s.Position, at, _hunterNav, _hunterPath, out float length) == 0 || length > hunterDrags * 2f) continue;
            float x = (at - home).magnitude - length * .3f;
            if (x > score) { score = x; best = at; }
        }
        Aim(s.Position, best);
        Debug.Log($"NightManager: the statue has {prey.DisplayName}");
    }

    void ServerDrag(HunterState s, bool watched, float nearestEye)
    {
        var victim = ServerPlayer(s.Victim - 1);
        _hunterStared = watched && nearestEye < 4.5f ? _hunterStared + Time.deltaTime : 0f;
        bool over = victim == null || IsHome(victim.OwnerClientId) || !victim.KnockedOut || victim.DraggedBy != null || _hunterDragged >= hunterDrags || _hunterStared > 1.2f ||
            _hunterCorner >= _hunterCorners || Flat(victim.transform.position - s.Position).sqrMagnitude > 36f;
        if (over)
        {
            Debug.Log($"NightManager: the statue lets go after {_hunterDragged:0.0} m ({(victim == null ? "they left" : IsHome(victim.OwnerClientId) ? "home" : !victim.KnockedOut ? "awake" : victim.DraggedBy != null ? "a friend took hold" : _hunterStared > 1.2f ? "stared at" : _hunterDragged >= hunterDrags ? "far enough" : _hunterCorner >= _hunterCorners ? "end of the way" : $"the body is {Flat(victim.transform.position - s.Position).magnitude:0.0} m behind")})");
            s.Mode = HunterMode.Resting;
            s.Victim = 0;
            _hunterStill = Time.time + hunterRests;
            _hunter.Value = s;
            return;
        }
        if (watched || Time.time < _hunterStill) return;
        Vector3 was = s.Position;
        Walk(ref s, hunterDragSpeed, .2f);
        float step = (s.Position - was).magnitude;
        _hunterDragged += step;
        if (step < .0001f) _hunterDragged = hunterDrags;   // arrived
        _hunter.Value = s;
    }

    /// <summary>Host: a camera went off. In the beam it stands still for a while, whatever it was doing.</summary>
    internal void FlashHunter(Vector3 from, Vector3 aim)
    {
        var s = _hunter.Value;
        if (s.Mode < HunterMode.Loose || !NetworkPlayer.Lit(from, aim, s.Position + Vector3.up * 1.5f)) return;
        _hunterStill = Mathf.Max(_hunterStill, Time.time + hunterFrozen);
        if (s.Mode != HunterMode.Dragging) return;
        s.Mode = HunterMode.Resting;
        s.Victim = 0;
        _hunter.Value = s;
    }
}
