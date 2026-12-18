using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>How a pedestrian got hit (the host uses it for validation).</summary>
public enum PedHitKind : byte { Body, Punch, Prop }

/// <summary>
/// The network side of reactive pedestrians (added next to PedestrianSystem on Managers).
///
/// Ownership: whoever detects a hit reports it (a player's owner for body slams and punches, a prop's owner
/// for thrown props) → host (<c>BC.PedHit</c>). The host validates it (the pedestrian exists, isn't down,
/// cooldown, the reporter's player is close for body / punch hits), decides the reaction and sends it to
/// everyone (<c>BC.PedEvent</c>), itself included. Every machine then plays it on its PedestrianBody.
/// Late joiners get the last few seconds of events (<c>BC.PedSnap</c>); everyone else is clock scenery.
///
/// Bystanders: when someone goes down, or a punch is thrown (the puncher's machine reports it,
/// <c>BC.PedCommotion</c>), the host picks the nearest idle people around it and sends each a reaction by
/// personality: calm / grumpy / drunk watch, timid scatter, filmers film. Every event carries the culprit's
/// client id, so follow-ups (a glare, a grumpy shove back) target the right player on every machine.
///
/// Off the loop: while people flee, confront or walk home (NavMesh paths, simulated on every machine), the host
/// streams their positions at <see cref="poseRate"/> Hz (<c>BC.PedPose</c>, unreliable, one packet) and clients
/// ease toward them, so everyone agrees where a fleeing pedestrian ends up.
///
/// Uses NGO named messages, so this is a plain MonoBehaviour: no scene NetworkObject changes needed.
/// </summary>
public class PedestrianNet : MonoBehaviour
{
    const string HitMsg = "BC.PedHit", EventMsg = "BC.PedEvent", SnapMsg = "BC.PedSnap", CommotionMsg = "BC.PedCommotion", PoseMsg = "BC.PedPose";

    [Tooltip("Hit force (player hit units: jab 3.5, haymaker 7) from which a pedestrian staggers / goes down. Drunk pedestrians go down easier.")]
    [SerializeField] private float staggerForce = 2.5f;
    [SerializeField] private float downForce = 7f;
    [Tooltip("Seconds after a reaction before the same person reacts again (a stagger can still turn into a knockdown).")]
    [SerializeField] private float cooldown = 1.2f;
    [Tooltip("Body / punch hits are only accepted when the reporter's player is this close (m).")]
    [SerializeField] private float maxReportDistance = 6f;
    [Tooltip("Seconds on the ground after a knockdown: min / max (drunk pedestrians stay down longer).")]
    [SerializeField] private Vector2 downTime = new(2.2f, 3.6f);
    [Tooltip("Position updates per second for people off their loop (host → clients).")]
    [SerializeField] private float poseRate = 5f;
    [Tooltip("At most this many people in one position update.")]
    [SerializeField] private int maxPoses = 24;
    [Header("Bystanders")]
    [Tooltip("People this close to a knockdown react to it (m).")]
    [SerializeField] private float knockdownRadius = 9f;
    [Tooltip("People this close to a thrown punch react to it (m).")]
    [SerializeField] private float punchRadius = 8f;
    [Tooltip("At most this many bystanders react to one incident (nearest first).")]
    [SerializeField] private int maxBystanders = 8;
    [Tooltip("Seconds between punch commotions from the same player.")]
    [SerializeField] private float punchCommotionCooldown = 2.5f;
    [Tooltip("How long bystanders watch / film: min / max (s).")]
    [SerializeField] private Vector2 watchTime = new(2.5f, 5f);

    public static PedestrianNet Instance { get; private set; }

    struct Event { public int id; public PedReaction reaction; public PedestrianBody.PunchPlan plan; public Vector3 impulse, point; public ulong target; public float duration; public double time; }
    readonly List<Event> _recent = new();   // host: for late joiners
    CustomMessagingManager _registered;
    PedestrianSystem _peds;
    int _eventCount;
    readonly Dictionary<ulong, float> _lastCommotion = new();
    readonly List<PedestrianBody> _near = new();
    readonly List<PedestrianBody> _posing = new();
    float _nextPose;

    /// <summary>Raised on every machine for every event it plays (tests, debugging).</summary>
    public static event System.Action<PedestrianBody, PedReaction> Played;

    void Awake()
    {
        Instance = this;
        _peds = GetComponent<PedestrianSystem>();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        Unregister();
    }

    void Update()
    {
        // The messaging manager is recreated each time networking starts: (re)register when it changes.
        var nm = NetworkManager.Singleton;
        var cmm = nm != null && nm.IsListening ? nm.CustomMessagingManager : null;
        if (cmm != null && cmm == _registered && nm.IsServer && Time.unscaledTime >= _nextPose) { _nextPose = Time.unscaledTime + 1f / poseRate; SendPoses(); }
        if (cmm == _registered) return;
        Unregister();
        if (cmm == null) return;
        _registered = cmm;
        cmm.RegisterNamedMessageHandler(HitMsg, OnHit);
        cmm.RegisterNamedMessageHandler(EventMsg, OnEvent);
        cmm.RegisterNamedMessageHandler(SnapMsg, OnEvent);
        cmm.RegisterNamedMessageHandler(CommotionMsg, OnCommotion);
        cmm.RegisterNamedMessageHandler(PoseMsg, OnPoses);
        if (nm.IsServer) nm.OnClientConnectedCallback += SendSnapshot;
        _recent.Clear();
        _lastCommotion.Clear();
        _nextCounter.Clear();
    }

    void Unregister()
    {
        if (_registered == null) return;
        try
        {
            _registered.UnregisterNamedMessageHandler(HitMsg);
            _registered.UnregisterNamedMessageHandler(EventMsg);
            _registered.UnregisterNamedMessageHandler(SnapMsg);
            _registered.UnregisterNamedMessageHandler(CommotionMsg);
            _registered.UnregisterNamedMessageHandler(PoseMsg);
        }
        catch { /* the manager may already be shut down */ }
        var nm = NetworkManager.Singleton;
        if (nm != null) nm.OnClientConnectedCallback -= SendSnapshot;
        _registered = null;
    }

    // ─────────────────────────── reporting (any machine) ───────────────────────────

    /// <summary>Report that something on this machine hit pedestrian <paramref name="id"/>.
    /// <paramref name="impulse"/> = direction × force, in player hit units.</summary>
    public static void ReportHit(int id, Vector3 impulse, PedHitKind kind, GuardDirection incoming = GuardDirection.None)
    {
        var nm = NetworkManager.Singleton;
        if (Instance == null || nm == null || !nm.IsListening) return;
        impulse.y = 0f;
        if (nm.IsServer) { Instance.Decide(nm.LocalClientId, id, impulse, kind, incoming); return; }
        using var w = new FastBufferWriter(32, Allocator.Temp);
        w.WriteValueSafe(id);
        w.WriteValueSafe(impulse);
        w.WriteValueSafe((byte)kind);
        w.WriteValueSafe((byte)incoming);
        nm.CustomMessagingManager.SendNamedMessage(HitMsg, NetworkManager.ServerClientId, w, NetworkDelivery.Reliable);
    }

    /// <summary>Report that this machine's player threw a punch at <paramref name="point"/>: bystanders react.</summary>
    public static void ReportCommotion(Vector3 point)
    {
        var nm = NetworkManager.Singleton;
        if (Instance == null || nm == null || !nm.IsListening) return;
        if (nm.IsServer) { Instance.PunchCommotion(nm.LocalClientId, point); return; }
        using var w = new FastBufferWriter(16, Allocator.Temp);
        w.WriteValueSafe(point);
        nm.CustomMessagingManager.SendNamedMessage(CommotionMsg, NetworkManager.ServerClientId, w, NetworkDelivery.Reliable);
    }

    // ─────────────────────────── host ───────────────────────────

    void OnCommotion(ulong sender, FastBufferReader r)
    {
        if (!NetworkManager.Singleton.IsServer) return;
        r.ReadValueSafe(out Vector3 point);
        PunchCommotion(sender, point);
    }

    void PunchCommotion(ulong sender, Vector3 point)
    {
        // Validate against the sender's player (punches happen where you stand) and rate-limit.
        NetworkPlayer p = PlayerOf(sender);
        if (p == null || (p.transform.position - point).sqrMagnitude > 9f) return;
        if (_lastCommotion.TryGetValue(sender, out float last) && Time.time - last < punchCommotionCooldown) return;
        _lastCommotion[sender] = Time.time;
        Bystanders(point, punchRadius, sender, -1);
    }

    /// <summary>Host: the nearest idle people around <paramref name="point"/> react by personality.</summary>
    void Bystanders(Vector3 point, float radius, ulong culprit, int exclude)
    {
        if (_peds == null) return;
        _near.Clear();
        float r2 = radius * radius;
        foreach (var b in _peds.Bodies)
        {
            if (b == null || b.Id == exclude || b.Hurt) continue;
            if (b.Current != PedestrianBody.State.Scenery && b.Current != PedestrianBody.State.Returning) continue;
            if (Time.time - b.LastEventTime < cooldown) continue;
            if ((b.transform.position - point).sqrMagnitude > r2) continue;
            _near.Add(b);
        }
        _near.Sort((a, c) => (a.transform.position - point).sqrMagnitude.CompareTo((c.transform.position - point).sqrMagnitude));
        double now = NetworkManager.Singleton.ServerTime.Time;
        for (int i = 0; i < _near.Count && i < maxBystanders; i++)
        {
            var b = _near[i];
            PedReaction reaction = b.Personality switch
            {
                PedPersonality.Timid => PedReaction.Scatter,
                PedPersonality.Filmer => PedReaction.Film,
                _ => PedReaction.Watch,
            };
            // Calm people right next to it back off rather than stand and stare.
            if (reaction == PedReaction.Watch && b.Personality == PedPersonality.Calm && (b.transform.position - point).sqrMagnitude < 3.5f * 3.5f)
                reaction = PedReaction.Scatter;
            float t = Hash01(b.Id, ++_eventCount);
            float duration = Mathf.Lerp(watchTime.x, watchTime.y, t) * (reaction == PedReaction.Film ? 1.4f : 1f);
            b.LastEventTime = Time.time;
            Broadcast(new Event { id = b.Id, reaction = reaction, point = point, target = culprit, duration = duration, time = now });
        }
    }

    void SendPoses()
    {
        var nm = NetworkManager.Singleton;
        if (_peds == null || nm.ConnectedClientsIds.Count < 2) return;
        _posing.Clear();
        // Keep active fights ahead of spectators when the packet is full.
        foreach (var b in _peds.Bodies) if (b != null && b.SyncsPosition && b.Fighting) _posing.Add(b);
        foreach (var b in _peds.Bodies) if (b != null && b.SyncsPosition && !b.Fighting) _posing.Add(b);
        if (_posing.Count == 0) return;
        int n = Mathf.Min(_posing.Count, Mathf.Clamp(maxPoses, 1, 32));
        using var w = new FastBufferWriter(16 + n * 32, Allocator.Temp);
        w.WriteValueSafe(nm.ServerTime.Time);
        w.WriteValueSafe((byte)n);
        for (int i = 0; i < n; i++)
        {
            var b = _posing[i];
            Vector3 v = b.Velocity;
            w.WriteValueSafe(b.Id);
            w.WriteValueSafe(b.PursuitTarget);
            w.WriteValueSafe(b.transform.position);
            w.WriteValueSafe(new Vector2(v.x, v.z));
        }
        foreach (var client in nm.ConnectedClientsIds)
            if (client != NetworkManager.ServerClientId)
                nm.CustomMessagingManager.SendNamedMessage(PoseMsg, client, w, NetworkDelivery.UnreliableSequenced);
    }

    void OnPoses(ulong sender, FastBufferReader r)
    {
        var nm = NetworkManager.Singleton;
        if (sender != NetworkManager.ServerClientId || nm == null || nm.IsServer || _peds == null) return;
        r.ReadValueSafe(out double time);
        r.ReadValueSafe(out byte n);
        float age = Mathf.Clamp((float)(nm.ServerTime.Time - time), 0f, 0.5f);
        for (int i = 0; i < n; i++)
        {
            r.ReadValueSafe(out int id);
            r.ReadValueSafe(out ulong pursuit);
            r.ReadValueSafe(out Vector3 pos);
            r.ReadValueSafe(out Vector2 v);
            var b = _peds.Find(id);
            if (b != null) b.NetPose(pos, new Vector3(v.x, 0f, v.y), age, pursuit, time);
        }
    }

    static NetworkPlayer PlayerOf(ulong client)
    {
        foreach (var p in NetworkPlayer.All) if (p != null && p.OwnerClientId == client) return p;
        return null;
    }

    void OnHit(ulong sender, FastBufferReader r)
    {
        if (!NetworkManager.Singleton.IsServer) return;
        r.ReadValueSafe(out int id);
        r.ReadValueSafe(out Vector3 impulse);
        r.ReadValueSafe(out byte kind);
        r.ReadValueSafe(out byte incoming);
        if (incoming > (byte)GuardDirection.Low || kind > (byte)PedHitKind.Prop) return;
        Decide(sender, id, impulse, (PedHitKind)kind, (GuardDirection)incoming);
    }

    internal void ThrowFromGrip(ulong owner, int id, Vector3 impulse)
    {
        if (NetworkManager.Singleton.IsServer) Decide(owner, id, impulse, PedHitKind.Body, GuardDirection.None);
    }

    void Decide(ulong sender, int id, Vector3 impulse, PedHitKind kind, GuardDirection incoming)
    {
        var body = _peds != null ? _peds.Find(id) : null;
        if (body == null || !float.IsFinite(impulse.sqrMagnitude)) return;
        if (body.Current == PedestrianBody.State.Down || body.Current == PedestrianBody.State.GettingUp) return;

        bool guarded = false;
        // Body slams and punches happen next to the reporter's player.
        if (kind != PedHitKind.Prop)
        {
            NetworkPlayer reporter = PlayerOf(sender);
            if (reporter == null || (reporter.transform.position - body.transform.position).sqrMagnitude > maxReportDistance * maxReportDistance) return;
            guarded = kind == PedHitKind.Punch && incoming != GuardDirection.None &&
                body.GuardSide != GuardDirection.None && body.Facing(reporter.transform.position);
            if (guarded && body.GuardSide == incoming)
            {
                body.Combat?.Provoke(sender, 0f, Time.time);
                Broadcast(new Event { id = id, reaction = PedReaction.Block, point = reporter.transform.position,
                    target = sender, time = NetworkManager.Singleton.ServerTime.Time });
                return;
            }
        }

        float force = new Vector2(impulse.x, impulse.z).magnitude;
        float ease = body.Drunk > 0.3f ? 0.75f : 1f;   // drunk people go over easier
        PedReaction reaction = force >= downForce * ease ? PedReaction.Down
                             : force >= staggerForce * ease ? PedReaction.Stagger : PedReaction.None;
        if (reaction == PedReaction.None) return;
        bool upgrade = reaction == PedReaction.Down && body.Current == PedestrianBody.State.Stagger;
        if (!guarded && !upgrade && Time.time - body.LastEventTime < cooldown) return;
        body.LastEventTime = Time.time;

        body.Combat?.Provoke(sender, force, Time.time);
        float t = Hash01(id, ++_eventCount);
        float down = Mathf.Lerp(downTime.x, downTime.y, t) * (body.Drunk > 0.3f ? 1.3f : 1f);
        // Where it came from: the culprit's player for body hits and punches, else back along the impulse.
        NetworkPlayer culprit = PlayerOf(sender);
        Vector3 from = culprit != null && kind != PedHitKind.Prop ? culprit.transform.position
                     : body.transform.position - (force > 0.01f ? impulse / force : Vector3.zero) * 2f;
        Vector3 at = body.transform.position;
        Broadcast(new Event { id = id, reaction = reaction, impulse = impulse, point = from, target = sender, duration = down,
                              time = NetworkManager.Singleton.ServerTime.Time });
        if (reaction == PedReaction.Down) Bystanders(at, knockdownRadius, sender, id);
    }

    // Only the host commits a fighter. Give a player room to respond in a crowd.
    readonly Dictionary<ulong, float> _nextCounter = new();
    public void SendCombatAction(PedestrianBody body, PedReaction action, ulong target, Vector3 point)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer) return;
        Broadcast(new Event { id = body.Id, reaction = action, target = target, point = point,
            duration = 1.2f, time = nm.ServerTime.Time });
    }

    public void Engage(PedestrianBody body, NetworkPlayer player)
    {
        Broadcast(new Event { id = body.Id, reaction = PedReaction.Watch, point = player.transform.position,
            target = player.OwnerClientId, duration = 3f, time = NetworkManager.Singleton.ServerTime.Time });
    }

    public void StartDodge(PedestrianBody body, NetworkPlayer player)
    {
        Broadcast(new Event { id = body.Id, reaction = PedReaction.Dodge, point = player.transform.position,
            target = player.OwnerClientId, time = NetworkManager.Singleton.ServerTime.Time });
    }

    public bool TryCounter(PedestrianBody body, NetworkPlayer player, GuardDirection side)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer || side == GuardDirection.None) return false;
        ulong target = player.OwnerClientId;
        if (_nextCounter.TryGetValue(target, out float until) && Time.time < until) return false;
        // Pick the entire exchange once on the host, including any fake.
        var plan = body.Armed
            ? new PedestrianBody.PunchPlan { First = body.NextWeaponSide() }
            : PedestrianBody.Plan(side, body.Dodging, unchecked(body.Id * 7919 + ++_eventCount * 104729));
        _nextCounter[target] = Time.time + 1.45f + (plan.Count - 1) * 0.92f +
            (plan.Fake == GuardDirection.None ? 0f : 0.53f);
        Broadcast(new Event { id = body.Id, reaction = PedReaction.Counter, plan = plan,
            point = player.transform.position, target = target, time = nm.ServerTime.Time });
        return true;
    }

    void Broadcast(Event e)
    {
        if (e.reaction is not (PedReaction.SeekWeapon or PedReaction.StopCombo or PedReaction.Dodge
            or PedReaction.Block or PedReaction.Counter)) _recent.Add(e);
        if (_recent.Count > 48) _recent.RemoveAt(0);
        Apply(e, 0f);
        var nm = NetworkManager.Singleton;
        foreach (var client in nm.ConnectedClientsIds)
        {
            if (client == NetworkManager.ServerClientId) continue;
            using var w = Write(e);
            nm.CustomMessagingManager.SendNamedMessage(EventMsg, client, w, NetworkDelivery.ReliableSequenced);
        }
    }

    void SendSnapshot(ulong client)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer || client == NetworkManager.ServerClientId) return;
        double now = nm.ServerTime.Time;
        foreach (var e in _recent)
        {
            if (now - e.time > 2.0) continue;   // older reactions are nearly over: skip
            using var w = Write(e);
            nm.CustomMessagingManager.SendNamedMessage(SnapMsg, client, w, NetworkDelivery.Reliable);
        }
    }

    static FastBufferWriter Write(Event e)
    {
        var w = new FastBufferWriter(72, Allocator.Temp);
        w.WriteValueSafe(e.id);
        w.WriteValueSafe((byte)e.reaction);
        w.WriteValueSafe(e.impulse);
        w.WriteValueSafe(e.point);
        w.WriteValueSafe(e.target);
        w.WriteValueSafe(e.duration);
        w.WriteValueSafe(e.time);
        if (e.reaction == PedReaction.Counter)
        {
            w.WriteValueSafe(e.plan);
        }
        return w;
    }

    // ─────────────────────────── every machine ───────────────────────────

    void OnEvent(ulong sender, FastBufferReader r)
    {
        if (sender != NetworkManager.ServerClientId) return;
        r.ReadValueSafe(out int id);
        r.ReadValueSafe(out byte reaction);
        r.ReadValueSafe(out Vector3 impulse);
        r.ReadValueSafe(out Vector3 point);
        r.ReadValueSafe(out ulong target);
        r.ReadValueSafe(out float duration);
        r.ReadValueSafe(out double time);
        var e = new Event { id = id, reaction = (PedReaction)reaction, impulse = impulse, point = point, target = target, duration = duration, time = time };
        var nm = NetworkManager.Singleton;
        if (e.reaction == PedReaction.Counter)
        {
            r.ReadValueSafe(out e.plan);
        }
        float late = nm != null ? (float)(nm.ServerTime.Time - time) : 0f;
        Apply(e, Mathf.Max(0f, late));
    }

    void Apply(Event e, float late)
    {
        var body = _peds != null ? _peds.Find(e.id) : null;
        if (body == null) return;
        if (!NetworkManager.Singleton.IsServer && !body.AcceptEvent(e.time)) return;
        // A late copy shortens the time on the ground; the follow-up timings stay seeded from the original value.
        float duration = e.reaction == PedReaction.Down ? Mathf.Max(0.5f, e.duration - late) : e.duration;
        if (e.reaction == PedReaction.Counter)
            body.StartCounter(e.target, e.point, e.plan, late);
        else body.Play(e.reaction, e.impulse, e.point, e.target, duration, e.duration);
        Played?.Invoke(body, e.reaction);
    }

    static float Hash01(int a, int b)
    {
        uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663);
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return (h & 0xFFFFFF) / (float)0x1000000;
    }
}
