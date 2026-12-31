using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>How a pedestrian got hit (the host uses it for validation).</summary>
public enum PedHitKind : byte { Body, Punch, Prop, Parry, Kick, Throw }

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
    [Tooltip("The weakest punch anyone reacts to. A fist that registers contact at all lands above this.")]
    [SerializeField] private float punchForce = 1.2f;
    [Tooltip("Shortest gap between two punches on the same person. Two fists can alternate faster than one reaction.")]
    [SerializeField] private float punchGap = 0.12f;
    [Tooltip("Punches in one flurry add up on ordinary people. This much floors them (a clean sober punch is about 7.5, hard ones count for less, see PunchPressure).")]
    [SerializeField] private float flurryForce = 20f;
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

    struct Event { public int id; public PedReaction reaction; public GuardDirection incoming; public PedestrianBody.PunchPlan plan; public Vector3 impulse, point; public ulong target; public float duration; public double time; public byte health, stun, damage; public bool thrown; }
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
    /// <summary>Every machine: this person took this much from this player (the HUD's numbers and bars).</summary>
    public static event System.Action<PedestrianBody, PedReaction, float, ulong> Damaged;
    /// <summary>Every machine: somebody's pockets (Frisk, Steal, Recover, Escape), how much, and whose.</summary>
    public static event System.Action<PedestrianBody, PedReaction, int, ulong> Mugged;
    /// <summary>Tests: one opponent at a time. No charges, friends, panic or muggings.</summary>
    public static bool Calm;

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
        if (cmm != null && cmm == _registered && nm.IsServer && Time.unscaledTime >= _nextPose) { _nextPose = Time.unscaledTime + 1f / (AnyFighting() ? Mathf.Max(poseRate, 12f) : poseRate); SendPoses(); }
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
        _turn.Clear();
        _nextRush.Clear();
        _nextRally.Clear();
        _nextHeavy.Clear();
        _boots.Clear();
        _spared.Clear();
        _nextHeard.Clear();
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
        if (NightManager.Instance != null) NightManager.Instance.Racket(point, radius);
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
                PedPersonality.Drunk when !Calm && Hash01(b.Id, _eventCount + 7) < 0.55f => PedReaction.Scatter,   // legs it, more or less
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

    bool AnyFighting()
    {
        if (_peds != null) foreach (var b in _peds.Bodies) if (b != null && b.Fighting) return true;
        return false;
    }

    void SendPoses()
    {
        var nm = NetworkManager.Singleton;
        if (_peds == null || nm.ConnectedClientsIds.Count < 2) return;
        _posing.Clear();
        // Keep active fights ahead of spectators when the packet is full.
        foreach (var b in _peds.Bodies) if (b != null && b.SyncsPosition && (b.Fighting || b.Loot > 0)) _posing.Add(b);
        foreach (var b in _peds.Bodies) if (b != null && b.SyncsPosition && !b.Fighting && b.Loot == 0) _posing.Add(b);
        if (_posing.Count == 0) return;
        int n = Mathf.Min(_posing.Count, Mathf.Clamp(maxPoses, 1, 32));
        using var w = new FastBufferWriter(16 + n * 33, Allocator.Temp);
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
            w.WriteValueSafe((byte)Mathf.Clamp(b.Loot, 0, 255));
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
            r.ReadValueSafe(out byte loot);
            var b = _peds.Find(id);
            if (b != null) b.NetPose(pos, new Vector3(v.x, 0f, v.y), age, pursuit, time, loot);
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
        if (incoming > (byte)GuardDirection.Low || kind > (byte)PedHitKind.Kick) return;   // throws come from the host itself
        Decide(sender, id, impulse, (PedHitKind)kind, (GuardDirection)incoming);
    }

    /// <summary>Host: something nobody wants to be near just happened here (a skin suit came apart). Not their own doing: <paramref name="notThem"/> stays as they are.</summary>
    internal void Fright(Vector3 point, ulong near, int notThem)
    {
        if (NetworkManager.Singleton.IsServer) Bystanders(point, 16f, near, notThem);
    }

    internal void ShotNoise(ulong shooter,Vector3 point)
    {
        if (NetworkManager.Singleton.IsServer) Bystanders(point,23f,shooter,-1);
    }

    internal void FireHit(ulong shooter, int id, Vector3 impulse)
    {
        if (NetworkManager.Singleton.IsServer) Decide(shooter, id, impulse, PedHitKind.Prop, GuardDirection.None);
    }

    internal void ThrowFromGrip(ulong owner, int id, Vector3 impulse)
    {
        if (!NetworkManager.Singleton.IsServer) return;
        Decide(owner, id, impulse, PedHitKind.Throw, GuardDirection.None);
        var body = _peds != null ? _peds.Find(id) : null;
        if (body != null && body.Hurt && impulse.magnitude > 6f) StartCoroutine(Bowl(owner, body, impulse.normalized));
    }

    // Host: whoever stands where a thrown person lands gets knocked back too. They don't pass it on.
    System.Collections.IEnumerator Bowl(ulong owner, PedestrianBody thrown, Vector3 direction)
    {
        Vector3 from = thrown.transform.position;
        var hit = new HashSet<Object> { thrown };
        for (float far = 0.5f; far < 3f; far += 5.5f * Time.deltaTime)
        {
            Vector3 at = from + direction * far;
            if (Physics.Linecast(from + Vector3.up, at + Vector3.up, out var wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                wall.rigidbody == null && PedestrianBody.From(wall.collider) == null) yield break;
            foreach (var b in _peds.Bodies)
                if (b != null && b.isActiveAndEnabled && (b.transform.position - at).sqrMagnitude < 0.75f && hit.Add(b))
                    Decide(owner, b.Id, direction * 5f, PedHitKind.Throw, GuardDirection.None);
            foreach (var p in NetworkPlayer.All)
                if (p != null && p.IsSpawned && p.OwnerClientId != owner && (p.transform.position - Vector3.up - at).sqrMagnitude < 0.75f && hit.Add(p))
                    p.ReceiveHitRpc(direction * 4f, false);
            yield return null;
        }
    }

    bool _runOver;
    /// <summary>Host: a car did that, and nobody stays up for a car. It's nobody's fight either, so no friends come.</summary>
    internal void RunOver(ulong culprit, int id, Vector3 impulse)
    {
        if (!NetworkManager.Singleton.IsServer) return;
        _runOver = true;
        try { Decide(culprit, id, impulse, PedHitKind.Throw, GuardDirection.None); } finally { _runOver = false; }
    }

    void Decide(ulong sender, int id, Vector3 impulse, PedHitKind kind, GuardDirection incoming)
    {
        var body = _peds != null ? _peds.Find(id) : null;
        if (body == null || !float.IsFinite(impulse.sqrMagnitude)) return;
        if (body.Current == PedestrianBody.State.Down || body.Current == PedestrianBody.State.GettingUp) return;

        if (kind == PedHitKind.Parry)
        {
            // Only the fighter who swung at them, and only while that swing is still fresh.
            if (body.Combat == null || body.Hurt || !body.Fighting && Time.time - body.LastEventTime > 2f || body.Opponent != sender) return;
            NetworkPlayer defender = PlayerOf(sender);
            if (defender == null || (defender.transform.position - body.transform.position).sqrMagnitude > maxReportDistance * maxReportDistance) return;
            float open = body.StaggerTime(true) * 1.5f;
            body.Combat.OpenUntil = Time.time + open + .2f;
            body.LastEventTime = Time.time;
            EndTurn(id, 1.1f);
            Broadcast(new Event { id = id, reaction = PedReaction.Stagger, point = defender.transform.position, target = sender,
                impulse = Vector3.ClampMagnitude(new Vector3(impulse.x, 0f, impulse.z), 3f), duration = open,
                health = Pack(body.Combat.Health(Time.time)), stun = Pack(body.Combat.Stun), time = NetworkManager.Singleton.ServerTime.Time });
            return;
        }

        bool guarded = false;
        // Body slams and punches happen next to the reporter's player.
        if (kind is not (PedHitKind.Prop or PedHitKind.Throw))
        {
            NetworkPlayer reporter = PlayerOf(sender);
            if (reporter == null || (reporter.transform.position - body.transform.position).sqrMagnitude > maxReportDistance * maxReportDistance) return;
            guarded = kind == PedHitKind.Punch && incoming != GuardDirection.None &&
                body.GuardSide != GuardDirection.None && body.Facing(reporter.transform.position);
            bool walled = kind == PedHitKind.Punch && body.Walled && body.Facing(reporter.transform.position);
            if (walled || guarded && body.GuardSide == incoming)
            {
                body.Combat?.Provoke(sender, 0f, Time.time);
                Broadcast(new Event { id = id, reaction = PedReaction.Block, point = reporter.transform.position,
                    target = sender, time = NetworkManager.Singleton.ServerTime.Time });
                if (body.Combat != null && body.Combat.Profile.pressesAfterBlock &&
                    body.Combat.Ready(Time.time) && body.CanRiposte(reporter))
                    TryCounter(body, reporter, PedestrianBody.MirrorSide(incoming == GuardDirection.None ? GuardDirection.Left : incoming), true);
                return;
            }
        }

        float force = new Vector2(impulse.x, impulse.z).magnitude;
        float ease = body.Drunk > 0.3f ? 0.75f : 1f;   // drunk people go over easier
        // Stepping into somebody with your fists up is part of the punch, not a tackle.
        if (kind == PedHitKind.Body && PlayerOf(sender) is NetworkPlayer boxer && boxer.FistUp) force = Mathf.Min(force, 3f);
        PedReaction reaction = force >= downForce * ease ? PedReaction.Down
                             : force >= (kind == PedHitKind.Punch ? punchForce : staggerForce * ease) ? PedReaction.Stagger : PedReaction.None;
        if (reaction == PedReaction.None) return;
        bool rocked = false;
        float health = reaction == PedReaction.Down ? 0f : 1f, stun = 0f, damage = force;
        bool started = body.Combat == null || !body.Combat.Engaged;
        bool upgrade = reaction == PedReaction.Down && body.Current == PedestrianBody.State.Stagger;
        if (body.Combat != null)
        {
            if (Time.time - body.LastImpactTime < (kind == PedHitKind.Body ? cooldown : kind == PedHitKind.Punch ? punchGap : .3f)) return;
            body.LastImpactTime = Time.time;
            reaction = body.Combat.Impact(sender, force, Time.time, kind == PedHitKind.Prop,
                body.Committed, body.Exposed);
            // Legs swept or thrown: no bracing against that. Fresh they stumble, worn down they go over.
            if (kind is PedHitKind.Kick or PedHitKind.Throw && reaction != PedReaction.Down)
            {
                reaction = body.Combat.Rocked ? PedReaction.Down : PedReaction.Stagger;
                if (reaction == PedReaction.Down) body.Combat.Floor();
            }
            // Taken low in the middle of a charge, or tackled with the money: nobody stays up for that.
            if (body.Rushing && kind is PedHitKind.Kick or PedHitKind.Throw or PedHitKind.Prop || body.Loot > 0 && force >= 2.5f || _runOver)
            {
                reaction = PedReaction.Down;
                body.Combat.Floor();
            }
            rocked = body.Combat.Rocked;
            health = body.Combat.Health(Time.time);
            stun = reaction == PedReaction.Down ? 1f : body.Combat.Stun;
            damage = body.Combat.LastPressure;
        }
        else if (kind is PedHitKind.Punch or PedHitKind.Kick)
        {
            if (Time.time - body.LastImpactTime < punchGap) return;
            body.LastImpactTime = Time.time;
            // One punch never floors anybody, however hard. The flurry does.
            float bruise = body.Bruise(NpcCombatAI.PunchPressure(force), Time.time), limit = flurryForce * ease;
            reaction = bruise >= limit * (kind == PedHitKind.Kick ? .62f : 1f) ? PedReaction.Down : PedReaction.Stagger;
            rocked = bruise >= limit * .62f;
            health = Mathf.Clamp01(1f - bruise / limit);
            damage = NpcCombatAI.PunchPressure(force);
        }
        else if (!guarded && !upgrade && Time.time - body.LastEventTime < cooldown) return;
        body.LastEventTime = Time.time;
        // Stopping the attacker ends that turn. The next one comes soon instead of waiting out the whole plan.
        if (reaction != PedReaction.Brace) EndTurn(body.Id, reaction == PedReaction.Down ? .55f : .4f);
        if (kind is PedHitKind.Punch or PedHitKind.Prop or PedHitKind.Kick or PedHitKind.Throw) NightManager.Instance?.ReportTrouble(sender,4,true);

        float t = Hash01(id, ++_eventCount);
        float down = Mathf.Lerp(downTime.x, downTime.y, t) * (body.Drunk > 0.3f ? 1.3f : 1f);
        if (body.Combat != null && body.Combat.Engaged) down = body.Combat.Profile.downSeconds;
        if (reaction == PedReaction.Stagger) down = body.StaggerTime(rocked || kind is PedHitKind.Kick or PedHitKind.Throw);
        // Where it came from: the culprit's player for body hits and punches, else back along the impulse.
        NetworkPlayer culprit = PlayerOf(sender);
        // Hurt and still swinging: a clean punch wins back some of what the last hit cost.
        if (body.Combat != null && culprit != null && kind is PedHitKind.Punch or PedHitKind.Kick or PedHitKind.Throw) culprit.ServerGrit(damage);
        Vector3 from = culprit != null && kind is not (PedHitKind.Prop or PedHitKind.Throw) ? culprit.transform.position
                     : body.transform.position - (force > 0.01f ? impulse / force : Vector3.zero) * 2f;
        Vector3 at = body.transform.position;
        Broadcast(new Event { id = id, reaction = reaction, thrown = kind == PedHitKind.Throw, incoming = kind == PedHitKind.Punch ? incoming : kind == PedHitKind.Kick ? GuardDirection.Low : GuardDirection.None, impulse = impulse, point = from, target = sender, duration = down,
                              health = Pack(health), stun = Pack(stun), damage = (byte)Mathf.Clamp(Mathf.RoundToInt(damage), 0, 255),
                              time = NetworkManager.Singleton.ServerTime.Time });
        if (body.Loot > 0 && reaction == PedReaction.Down) Recover(body);
        else if (!_runOver && kind != PedHitKind.Body && (reaction == PedReaction.Down || body.Combat != null && started)) Rally(body, sender);
        if (reaction == PedReaction.Down)
        {
            if (body.Combat != null) Unnerve(body, sender);
            NightManager.Instance?.ServerRivalDown(body);
            NightManager.Instance?.ServerFoeDown(body, sender);
            if (culprit != null) culprit.ServerFloored(at);
            Bystanders(at, knockdownRadius, sender, id);
        }
    }

    /// <summary>Host: a camera flash full in the face. Nobody goes down from it, everybody loses the thread.</summary>
    internal void Dazzle(PedestrianBody body, NetworkPlayer by)
    {
        if (body.Current is PedestrianBody.State.Down or PedestrianBody.State.GettingUp) return;
        float seconds = body.StaggerTime(true) * 1.4f;
        body.LastEventTime = Time.time;
        if (body.Combat != null) { body.Combat.OpenUntil = Time.time + seconds + .2f; EndTurn(body.Id, 1.2f); }
        Vector3 away = Vector3.ProjectOnPlane(body.transform.position - by.transform.position, Vector3.up).normalized;
        Broadcast(new Event { id = body.Id, reaction = PedReaction.Stagger, point = by.transform.position, target = by.OwnerClientId, impulse = away * 2.5f, duration = seconds,
            health = Pack(body.Combat != null ? body.Combat.Health(Time.time) : 1f), stun = Pack(body.Combat != null ? body.Combat.Stun : 0f), time = NetworkManager.Singleton.ServerTime.Time });
    }

    // Only the host commits a fighter. Give a player room to respond in a crowd.
    readonly Dictionary<ulong, float> _nextCounter = new();
    readonly Dictionary<ulong, int> _turn = new();   // whose exchange each player is in

    void EndTurn(int id, float breather)
    {
        ulong player = PedestrianBody.NoTarget;
        foreach (var turn in _turn) if (turn.Value == id) { player = turn.Key; break; }
        if (player == PedestrianBody.NoTarget) return;
        _turn.Remove(player);
        if (_nextCounter.TryGetValue(player, out float until)) _nextCounter[player] = Mathf.Min(until, Time.time + breather);
    }

    public void SendCombatAction(PedestrianBody body, PedReaction action, ulong target, Vector3 point, float duration = 1.2f)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer) return;
        if (action == PedReaction.StopCombo) EndTurn(body.Id, .4f);
        Broadcast(new Event { id = body.Id, reaction = action, target = target, point = point,
            duration = duration, time = nm.ServerTime.Time });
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

    internal bool HasOpening(ulong target) => !_nextCounter.TryGetValue(target, out float until) || Time.time >= until;

    public bool TryCounter(PedestrianBody body, NetworkPlayer player, GuardDirection side, bool riposte = false)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer || side == GuardDirection.None) return false;
        ulong target = player.OwnerClientId;
        if (!HasOpening(target) || player.Controller.IsFallen || player.Controller.IsGettingUp) return false;
        // Pick the entire exchange once on the host, including any fake.
        var plan = body.Armed
            ? new PedestrianBody.PunchPlan { First = body.NextWeaponSide() }
            : PedestrianBody.Plan(side, body.Dodging || riposte, unchecked(body.Id * 7919 + ++_eventCount * 104729));
        if (riposte) plan.Fake = GuardDirection.None;
        // Now and then it's the big one, and more often at somebody hiding behind their arms.
        if (!Calm && !body.Armed && !riposte && !body.Dodging && (!_nextHeavy.TryGetValue(target, out float rested) || Time.time >= rested))
        {
            bool hiding = player.BothFistsUp && player.ReadSwing == PlayerCombat.SwingRead.None;
            float chance = body.Combat.Profile.heavy * (body.Enraged ? 1.7f : 1f) + (hiding ? .4f : 0f);
            if (Hash01(body.Id, _eventCount) < chance) plan = Haymaker(body, target);
        }
        plan.Fast = body.Enraged;
        _nextCounter[target] = Time.time + body.ExchangeSeconds(plan) * (!Calm && Against(target) >= 3 ? .65f : 1f) + .25f;   // a gang doesn't wait its turn
        _turn[target] = body.Id;
        Broadcast(new Event { id = body.Id, reaction = PedReaction.Counter, plan = plan,
            point = player.transform.position, target = target, time = nm.ServerTime.Time });
        return true;
    }

    readonly Dictionary<ulong, float> _nextHeavy = new();
    PedestrianBody.PunchPlan Haymaker(PedestrianBody body, ulong target)
    {
        _nextHeavy[target] = Time.time + 3.4f;
        return new PedestrianBody.PunchPlan
        {
            First = Hash01(body.Id, _eventCount + 3) < .5f ? GuardDirection.High : GuardDirection.Left, Heavy = true, StepIn = true
        };
    }

    /// <summary>Tests: this one, now.</summary>
    public void ThrowHaymaker(PedestrianBody body, NetworkPlayer player)
    {
        var plan = Haymaker(body, player.OwnerClientId);
        _nextCounter[player.OwnerClientId] = Time.time + body.ExchangeSeconds(plan) + .25f;
        _turn[player.OwnerClientId] = body.Id;
        Broadcast(new Event { id = body.Id, reaction = PedReaction.Counter, plan = plan, point = player.transform.position,
            target = player.OwnerClientId, time = NetworkManager.Singleton.ServerTime.Time });
    }

    // ─────────────────────────── brawls (host) ───────────────────────────

    readonly Dictionary<ulong, float> _nextRush = new(), _nextRally = new();
    readonly List<PedestrianBody> _crew = new();
    static int Chaos => NightManager.Instance != null ? NightManager.Instance.ChaosLevel : 1;

    int Against(ulong target)
    {
        int n = 0;
        foreach (var b in _peds.Bodies) if (b != null && b.Combat != null && b.Combat.Engaged && b.Combat.Target == target) n++;
        return n;
    }

    /// <summary>Nobody swings at this player for a moment (they're on the floor).</summary>
    internal void Hold(ulong target, float seconds)
    {
        float until = Time.time + seconds;
        if (!_nextCounter.TryGetValue(target, out float now) || now < until) _nextCounter[target] = until;
    }

    // One boot at a time, two at most each time you go down, and none for a while after a knockout.
    struct Boot { public float since, seen, next, claimed; public int who, count; }
    readonly Dictionary<ulong, Boot> _boots = new();
    readonly Dictionary<ulong, float> _spared = new();

    internal bool CanStomp(NetworkPlayer p, PedestrianBody b)
    {
        ulong id = p.OwnerClientId;
        float now = Time.time;
        if (Calm || p.KnockedOut || !p.Controller.IsFallen || p.Controller.IsGettingUp || _spared.TryGetValue(id, out float until) && now < until) return false;
        if (!_boots.TryGetValue(id, out var s) || now - s.seen > .6f) s = new Boot { since = now, who = -1 };
        s.seen = now;
        bool mine = now >= s.since + .5f && now >= s.next && s.count < 2 && (s.who == b.Id || now - s.claimed > .4f);
        if (mine) { s.who = b.Id; s.claimed = now; }
        _boots[id] = s;
        return mine;
    }

    internal void StartStomp(PedestrianBody body, NetworkPlayer player)
    {
        var s = _boots[player.OwnerClientId];
        s.next = Time.time + 1.7f;
        s.seen = Time.time + 1.5f;   // nobody asks while the only one there is busy kicking: still the same fall
        s.count++;
        _boots[player.OwnerClientId] = s;
        SendCombatAction(body, PedReaction.Stomp, player.OwnerClientId, player.transform.position);
    }

    internal bool CanRush(ulong target) => !Calm && HasOpening(target) &&
        (!_nextRush.TryGetValue(target, out float next) || Time.time >= next);

    internal void StartRush(PedestrianBody body, NetworkPlayer player, float seconds)
    {
        ulong target = player.OwnerClientId;
        _nextRush[target] = Time.time + seconds + (Chaos >= 3 ? 2.5f : 4f);
        _nextCounter[target] = Time.time + seconds;
        _turn[target] = body.Id;
        SendCombatAction(body, PedReaction.Rush, target, player.transform.position);
    }

    internal void RushOver(PedestrianBody body, NetworkPlayer player, bool hit, bool trip, Vector3 direction)
    {
        if (!body.Rushing) return;   // blocked perfectly, or that was the knockout
        body.LastEventTime = Time.time;
        EndTurn(body.Id, hit ? .9f : .5f);
        if (trip) Trip(body, player.OwnerClientId, direction);
        else SendCombatAction(body, PedReaction.StopCombo, player.OwnerClientId, player.transform.position);
        if (hit && body.Combat != null && body.Combat.Profile.mugs) Snatch(body, player);
        if (hit) Bystanders(player.transform.position, punchRadius, player.OwnerClientId, body.Id);
    }

    // He ran you down for your money, and that's all he came for.
    void Snatch(PedestrianBody body, NetworkPlayer player)
    {
        var night = NightManager.Instance;
        if (Calm || night == null || night.CurrentPhase != NightPhase.Run || body.Loot > 0 || body.Hurt || player.Cash < 1 && night.Carried(player.OwnerClientId) < 1 || player.Has(BarGood.MoneyBelt)) return;
        body.Combat.Disengage();
        Steal(body, player);
    }

    /// <summary>Host: this one isn't a person any more.</summary>
    internal void Forget(PedestrianBody body)
    {
        EndTurn(body.Id, .5f);
        body.Combat?.Disengage();
        body.DropWeapon();
    }

    internal void Trip(PedestrianBody body, ulong target, Vector3 direction) =>
        Broadcast(new Event { id = body.Id, reaction = PedReaction.Trip, impulse = direction * 6f, target = target,
            point = body.transform.position + direction * 2f, duration = 1f, time = NetworkManager.Singleton.ServerTime.Time });

    /// <summary>You hit somebody. Rivals all come at once. Anybody else may have a friend or two close by.</summary>
    void Rally(PedestrianBody hurt, ulong culprit)
    {
        var player = PlayerOf(culprit);
        if (Calm || player == null || player.KnockedOut) return;
        bool gang = hurt.Id >= 20000;
        if (gang && hurt.Combat == null || !gang && _nextRally.TryGetValue(culprit, out float next) && Time.time < next) return;
        _crew.Clear();
        foreach (var b in _peds.Bodies)
        {
            if (b == null || b == hurt || b.Hurt || !b.CanJoin || b.Combat != null && (b.Combat.Engaged || b.Combat.Scared(Time.time))) continue;
            if ((b.transform.position - hurt.transform.position).sqrMagnitude > 100f) continue;
            bool join = gang ? b.Combat != null && b.Id / 4 == hurt.Id / 4 : b.Id < 20000 &&
                (b.Personality == PedPersonality.Grumpy || b.Personality is PedPersonality.Calm or PedPersonality.Drunk && Hash01(b.Id, 31) < 0.6f);
            if (join) _crew.Add(b);
        }
        if (_crew.Count == 0) return;
        Vector3 at = hurt.transform.position;
        _crew.Sort((a, b) => (a.transform.position - at).sqrMagnitude.CompareTo((b.transform.position - at).sqrMagnitude));
        int most = gang ? 4 : 1 + (Chaos >= 3 ? 1 : 0) + (NetworkPlayer.All.Count >= 3 ? 1 : 0);
        if (!gang) _nextRally[culprit] = Time.time + 16f;
        for (int i = 0; i < _crew.Count && i < most; i++)
        {
            var b = _crew[i];
            b.Recruit();
            b.Combat.Provoke(culprit, 0f, Time.time);
            b.LastEventTime = Time.time;
            SendCombatAction(b, PedReaction.Pursue, culprit, player.transform.position, CombatShouts.Friend);
        }
    }

    /// <summary>Host: somebody took something off the wall. Whoever is in there and can walk comes after them.</summary>
    internal void Robbed(ulong thief, Vector3 at)
    {
        var player = PlayerOf(thief);
        if (Calm || _peds == null || player == null || player.KnockedOut) return;
        _crew.Clear();
        foreach (var b in _peds.Bodies)
            if (b != null && b.Id < 20000 && !b.Hurt && b.CanJoin && (b.Combat == null || !b.Combat.Engaged && !b.Combat.Scared(Time.time)) &&
                (b.transform.position - at).sqrMagnitude < 18f * 18f) _crew.Add(b);
        _crew.Sort((a, b) => (a.transform.position - at).sqrMagnitude.CompareTo((b.transform.position - at).sqrMagnitude));
        int most = NetworkPlayer.All.Count >= 3 ? 3 : 2;
        for (int i = 0; i < _crew.Count && i < most; i++)
        {
            var b = _crew[i];
            b.Recruit();
            b.Combat.Provoke(thief, 0f, Time.time);
            b.LastEventTime = Time.time;
            SendCombatAction(b, PedReaction.Pursue, thief, player.transform.position, CombatShouts.Robbed);
        }
    }

    readonly Dictionary<ulong, float> _nextHeard = new();
    /// <summary>Host: somebody is walking off with something loud. Now and then one more person comes to have a word.</summary>
    internal void Overheard(ulong thief, Vector3 at)
    {
        if (Calm || _peds == null || Twists.Now == Twist.Storm || _nextHeard.TryGetValue(thief, out float next) && Time.time < next) return;
        var player = PlayerOf(thief);
        if (player == null || player.KnockedOut) return;
        PedestrianBody nearest = null;
        float best = 15f * 15f;
        int busy = 0;
        foreach (var b in _peds.Bodies)
        {
            if (b == null) continue;
            if (b.Combat != null && b.Combat.Engaged && b.Combat.Target == thief) busy++;
            if (b.Id >= 20000 || b.Hurt || !b.CanJoin || b.Combat != null && (b.Combat.Engaged || b.Combat.Scared(Time.time))) continue;
            float d = (b.transform.position - at).sqrMagnitude;
            if (d < best) { best = d; nearest = b; }
        }
        if (nearest == null || busy >= 3) return;
        _nextHeard[thief] = Time.time + 14f;
        nearest.Recruit();
        nearest.Combat.Provoke(thief, 0f, Time.time);
        nearest.LastEventTime = Time.time;
        SendCombatAction(nearest, PedReaction.Pursue, thief, player.transform.position, CombatShouts.Loud);
    }

    /// <summary>Host: they can't see you any more. Whoever was after this player gives up looking.</summary>
    internal int LoseTrack(ulong player, Vector3 at, float range)
    {
        if (_peds == null) return 0;
        int lost = 0;
        foreach (var b in _peds.Bodies)
        {
            if (b == null || b.Hurt || b.Combat == null || !b.Combat.Engaged || b.Combat.Target != player || (b.transform.position - at).sqrMagnitude > range * range) continue;
            EndTurn(b.Id, .4f);
            b.Combat.Disengage();
            SendCombatAction(b, PedReaction.Disengage, player, at, 4f);
            lost++;
        }
        return lost;
    }

    /// <summary>One of theirs just hit the pavement. Somebody may decide it isn't worth it.</summary>
    void Unnerve(PedestrianBody down, ulong culprit)
    {
        if (Calm) return;
        foreach (var b in _peds.Bodies)
        {
            if (b == null || b == down || b.Hurt || b.Combat == null || !b.Combat.Engaged || b.Combat.Target != culprit) continue;
            if ((b.transform.position - down.transform.position).sqrMagnitude > 144f) continue;
            if (Hash01(b.Id, ++_eventCount) >= b.Combat.Profile.panic * (1.4f - b.Combat.Health(Time.time))) continue;
            b.Combat.Break(Time.time);
            NightManager.Instance?.ServerFoeDown(b, culprit);   // ran for it: that counts
            SendCombatAction(b, PedReaction.Retreat, culprit, down.transform.position);
            return;
        }
    }

    /// <summary>A player just got knocked out in the street. Whoever did it wants paying.</summary>
    internal void KnockedOut(NetworkPlayer player)
    {
        var night = NightManager.Instance;
        _spared[player.OwnerClientId] = Time.time + player.KnockoutLength + 4f;
        if (Calm || _peds == null || night == null || night.CurrentPhase != NightPhase.Run || player.Cash < 1 && night.Carried(player.OwnerClientId) < 1 || player.Has(BarGood.MoneyBelt)) return;
        PedestrianBody thief = null;
        float best = 64f;
        foreach (var b in _peds.Bodies)
        {
            if (b == null || b.Hurt || b.Loot > 0 || b.Combat == null || !b.Combat.Engaged || b.Combat.Target != player.OwnerClientId) continue;
            float d = (b.transform.position - player.transform.position).sqrMagnitude;
            if (d < best) { best = d; thief = b; }
        }
        if (thief == null) return;
        thief.Combat.Disengage();
        SendCombatAction(thief, PedReaction.Frisk, player.OwnerClientId, player.transform.position);
    }

    internal void Steal(PedestrianBody thief, NetworkPlayer player)
    {
        int cash = Mathf.Min(player.Cash, player.Wears(Ware.FannyPack) ? player.Cash : Mathf.Clamp(Mathf.RoundToInt(player.Cash * 0.4f), 5, 40)), bar = 0;
        if (player.Level(Perk.Sock) > 0) cash = Mathf.RoundToInt(cash * PerkTable.SockShare);
        int haul = NightManager.Instance != null ? NightManager.Instance.ServerTakeHaul(player.OwnerClientId, out bar) : 0;
        int amount = cash + haul;
        if (amount <= 0)
        {
            SendCombatAction(thief, PedReaction.Disengage, player.OwnerClientId, player.transform.position);
            return;
        }
        player.Cash -= cash;
        thief.LootHaul = haul;
        thief.LootBar = bar;
        SendCombatAction(thief, PedReaction.Steal, player.OwnerClientId, player.transform.position, amount);
    }

    // Only what was taken, only to whoever lost it: a fight never pays.
    void Recover(PedestrianBody thief)
    {
        var owner = PlayerOf(thief.LootOwner);
        if (owner != null)
        {
            owner.Cash += thief.Loot - thief.LootHaul;
            NightManager.Instance?.ServerReturnHaul(owner, thief.LootBar, thief.LootHaul);
        }
        thief.LootHaul = 0;
        SendCombatAction(thief, PedReaction.Recover, thief.LootOwner, thief.transform.position, thief.Loot);
    }

    internal void Escaped(PedestrianBody thief) =>
        SendCombatAction(thief, PedReaction.Escape, thief.LootOwner, thief.transform.position, thief.Loot);

    void Broadcast(Event e)
    {
        if (e.reaction is not (PedReaction.SeekWeapon or PedReaction.StopCombo or PedReaction.Dodge
            or PedReaction.Rush or PedReaction.Stomp or PedReaction.Enrage or PedReaction.Trip or PedReaction.Block or PedReaction.Brace or PedReaction.Counter)) _recent.Add(e);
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

    static bool HasSide(PedReaction r) => r is PedReaction.Stagger or PedReaction.Down or PedReaction.Brace;

    static byte Pack(float x) => (byte)Mathf.RoundToInt(Mathf.Clamp01(x) * 255f);

    static FastBufferWriter Write(Event e)
    {
        var w = new FastBufferWriter(96, Allocator.Temp);
        w.WriteValueSafe(e.id);
        w.WriteValueSafe((byte)e.reaction);
        w.WriteValueSafe(e.impulse);
        w.WriteValueSafe(e.point);
        w.WriteValueSafe(e.target);
        w.WriteValueSafe(e.duration);
        w.WriteValueSafe(e.time);
        if (HasSide(e.reaction))
        {
            w.WriteValueSafe((byte)e.incoming);
            w.WriteValueSafe(e.health);
            w.WriteValueSafe(e.stun);
            w.WriteValueSafe(e.damage);
            w.WriteValueSafe(e.thrown);
        }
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
        if (HasSide(e.reaction))
        {
            r.ReadValueSafe(out byte side);
            e.incoming = (GuardDirection)side;
            r.ReadValueSafe(out e.health);
            r.ReadValueSafe(out e.stun);
            r.ReadValueSafe(out e.damage);
            r.ReadValueSafe(out e.thrown);
        }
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
        if (body.Combat != null && e.reaction == PedReaction.Stagger)
            body.RememberPunch(e.incoming, e.time);
        // A late copy shortens the time on the ground; the follow-up timings stay seeded from the original value.
        float duration = e.reaction == PedReaction.Down ? Mathf.Max(0.5f, e.duration - late) : e.duration;
        if (e.reaction == PedReaction.Counter)
            body.StartCounter(e.target, e.point, e.plan, late);
        else body.Play(e.reaction, e.impulse, e.point, e.target, duration, e.duration, e.incoming, e.thrown);
        var local = NetworkPlayer.Local;
        if (e.reaction == PedReaction.Down && e.incoming != GuardDirection.None && late < 0.5f && local && local.OwnerClientId == e.target &&
            local.TryGetComponent<PlayerCombat>(out var fists)) fists.OnKnockdown();
        if (HasSide(e.reaction)) body.ShowCondition(e.health / 255f, e.stun / 255f);
        if (late < 0.5f && (HasSide(e.reaction) || e.reaction == PedReaction.Block)) Damaged?.Invoke(body, e.reaction, e.damage, e.target);
        if (e.reaction is PedReaction.Frisk or PedReaction.Steal or PedReaction.Recover or PedReaction.Escape)
            Mugged?.Invoke(body, e.reaction, Mathf.RoundToInt(e.duration), e.target);
        if (late < 0.5f) CombatShouts.React(body, e.reaction, e.target, e.duration);
        Played?.Invoke(body, e.reaction);
    }

    static float Hash01(int a, int b)
    {
        uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663);
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return (h & 0xFFFFFF) / (float)0x1000000;
    }
}
