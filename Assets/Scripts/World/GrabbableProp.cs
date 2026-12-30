using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>What a grabbable prop is. The byte value is synced: only append.</summary>
public enum PropKind : byte { Bottle, Plank, Pipe, TrafficCone, Crate, CafeChair, Stool, MooseHead, Jukebox, Goose }

/// <summary>
/// A loose physics prop you can grab, swing around and smash things with (R.E.P.O.-style).
/// One network prefab (<c>Assets/Prefabs/GrabbableProp.prefab</c>, built by GrabbableSetup) for every kind:
/// the synced <see cref="Kind"/> picks the look, collider, mass and toughness when it spawns.
///
/// Who owns this? The host spawns props (<see cref="PropSpawner"/>) and owns them until someone grabs one:
/// grabbing asks the host for ownership (<see cref="RequestGrabRpc"/>), so the holder simulates it with no
/// lag (NetworkTransform in owner mode + NetworkRigidbody: everyone else sees a kinematic copy). The holder
/// keeps ownership after letting go, so a throw flies smoothly. Impacts are detected by the owner only:
/// a player it hits gets <see cref="NetworkPlayer.ReceiveHitRpc"/> (their owner applies the knock: hard
/// hits ragdoll), damage goes to the host (<see cref="DamageRpc"/>), which breaks the prop at 0 health.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class GrabbableProp : NetworkBehaviour
{
    public const ulong NoHolder = ulong.MaxValue;

    struct Spec
    {
        public string name, model;   // model: Resources/CityProps path, or null for a primitive build
        public float mass, health, hitScale, fragility;
    }

    // hitScale: knock per (m/s · √kg). fragility: how much of an impact the prop itself takes.
    static readonly Spec[] Specs =
    {
        new Spec { name = "Bottle",       mass = 0.6f, health = 4f,    hitScale = 1.5f, fragility = 1f },
        new Spec { name = "Plank",        mass = 2.5f, health = 45f,   hitScale = 1.15f, fragility = 0.5f },
        new Spec { name = "Pipe",         mass = 3.5f, health = 9999f, hitScale = 1.2f, fragility = 0f },
        new Spec { name = "Traffic cone", model = "Street/TrafficCone", mass = 2f, health = 60f, hitScale = 0.7f, fragility = 0.2f },
        new Spec { name = "Crate",        model = "Street/Crate", mass = 6f, health = 28f, hitScale = 0.9f, fragility = 0.6f },
        new Spec { name = "Chair",        model = "Street/CafeChair", mass = 5f, health = 40f, hitScale = 1f, fragility = 0.45f },
        new Spec { name = "Bar stool",    model = "Interior/Int_Stool", mass = 4.5f, health = 50f, hitScale = 1f, fragility = 0.4f },
        new Spec { name = "Moose head",   model = "Interior/Int_HMoose", mass = 7f, health = 9999f, hitScale = 1.1f, fragility = 0f },
        new Spec { name = "Jukebox",      model = "Interior/Int_HJukebox", mass = 11f, health = 9999f, hitScale = 1.1f, fragility = 0f },
        new Spec { name = "Goose",        model = "Interior/Int_HGoose", mass = 4f, health = 9999f, hitScale = .8f, fragility = 0f },
    };

    /// <summary>Stolen for the house, not for hitting people with.</summary>
    public static bool IsTrophy(PropKind kind) => kind is PropKind.MooseHead or PropKind.Jukebox or PropKind.Goose;

    [Header("Impacts")]
    [Tooltip("Relative speed (m/s) below which an impact does nothing.")]
    [SerializeField] private float minImpactSpeed = 3.5f;
    [Tooltip("A knock at least this strong (world force) is a heavy hit (big hit reaction; ragdolls at the victim's knock-down threshold).")]
    [SerializeField] private float heavyHitForce = 6f;
    [Tooltip("Seconds after being let go that the prop still counts as a weapon.")]
    [SerializeField] private float activeAfterRelease = 3f;

    readonly NetworkVariable<byte> _kind = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    readonly NetworkVariable<float> _health = new(1f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    readonly NetworkVariable<ulong> _holder = new(NoHolder, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    readonly NetworkVariable<Vector3> _grabLocal = new(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    public static readonly List<GrabbableProp> All = new();

    public PropKind Kind => (PropKind)_kind.Value;
    public string DisplayName => Specs[Mathf.Clamp(_kind.Value, 0, Specs.Length - 1)].name;
    public float Mass => Body != null ? Body.mass : 1f;
    public ulong HolderId => _holder.Value;
    // Pedestrian IDs are city-local, distinct from NGO client IDs (both can be zero).
    readonly NetworkVariable<int> _npcHolder = new(-1);
    public bool IsHeld => _holder.Value != NoHolder || _npcHolder.Value >= 0;
    public int NpcHolder => _npcHolder.Value;
    public NpcWeapon WeaponKind => Kind switch
    {
        PropKind.Bottle => NpcWeapon.Bottle,
        PropKind.Pipe => NpcWeapon.Pipe,
        PropKind.Plank => NpcWeapon.Plank,
        _ => NpcWeapon.None
    };
    Transform _visual;
    /// <summary>The grab point in the prop's local space (synced from the holder; for hand IK).</summary>
    public Vector3 GrabLocal => _grabLocal.Value;
    public Rigidbody Body { get; private set; }
    public Collider[] Colliders { get; private set; } = new Collider[0];
    public bool Broken { get; private set; }

    Spec _spec;
    bool _built;
    float _lastHeldTime = -99f;
    ulong _lastHolder = NoHolder;
    readonly Dictionary<ulong, float> _hitCooldown = new();
    float _selfDamageCooldown;

    void Awake()
    {
        Body = GetComponent<Rigidbody>();
        Body.interpolation = RigidbodyInterpolation.Interpolate;
        Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;   // fast swings shouldn't tunnel
    }

    /// <summary>Host only, before Spawn: what this prop is.</summary>
    public void Setup(PropKind kind)
    {
        // Initial values are part of the spawn snapshot. Dirty writes need a spawned owner.
        _kind.Reset((byte)kind);
        _health.Reset(Specs[(int)kind].health);
    }

    public override void OnNetworkSpawn()
    {
        if (!All.Contains(this)) All.Add(this);
        Build();
        _npcHolder.OnValueChanged += HolderChanged;
        HolderChanged(-1, NpcHolder);
    }

    public override void OnNetworkDespawn()
    {
        _npcHolder.OnValueChanged -= HolderChanged;
        All.Remove(this);
    }

    void HolderChanged(int previous, int current)
    {
        if (Broken) return;
        foreach (var c in Colliders) if (c != null) c.enabled = current < 0;
        if (current < 0 && _visual != null)
            _visual.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }

    readonly NetworkVariable<bool> _taken = new();
    /// <summary>A trophy somebody has had their hands on tonight (host-written).</summary>
    public bool Taken => _taken.Value;

    bool _hung;   // host: still on the wall it was made for

    /// <summary>Host, right after Spawn: hang it up. It stays put until somebody takes it.</summary>
    internal void HangUp()
    {
        _hung = true;
        Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
        Body.isKinematic = true;
    }

    internal bool Hung => _hung;

    /// <summary>Owner: this thing is making a noise. Everybody hears it, and the host lets it matter.</summary>
    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Owner)]
    internal void HonkRpc()
    {
        CombatFX.Honk(transform.position);
        if (TryGetComponent<GooseLife>(out var goose)) goose.Honked();
        ServerHeard();
    }

    /// <summary>Host: whoever is holding this gives themselves away.</summary>
    internal void ServerHeard()
    {
        if (!IsServer) return;
        if (NightManager.Instance != null) NightManager.Instance.HearNoise(transform.position);
        if (HolderId != NoHolder && PedestrianNet.Instance != null) PedestrianNet.Instance.Overheard(HolderId, transform.position);
    }

    // Host: off the wall, and everybody in the room saw who did it.
    void TakeDown(ulong who)
    {
        if (IsTrophy(Kind) && !_taken.Value) _taken.Value = true;
        if (!_hung) return;
        _hung = false;
        Body.isKinematic = false;
        Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        if (PedestrianNet.Instance != null) PedestrianNet.Instance.Robbed(who, transform.position);
    }

    /// <summary>Host: something pulled this out of wherever it was (the plunger gun). Flies as if that player had thrown it.</summary>
    internal void Yank(ulong who, Vector3 velocity)
    {
        if (!IsServer || !IsSpawned || Broken) return;
        TakeDown(who);
        if (NpcHolder >= 0) DropFromNpc();
        _holder.Value = NoHolder;
        if (!IsOwner) NetworkObject.RemoveOwnership();
        Body.isKinematic = false;
        Body.WakeUp();
        Body.linearVelocity = velocity;
        Body.angularVelocity = Random.insideUnitSphere * 4f;
        _lastHolder = who;
        _lastHeldTime = Time.time;
    }

    internal bool TryEquip(PedestrianBody fighter)
    {
        if (!IsSpawned || !IsServer || IsHeld || Broken || !fighter.CanReachWeapon(this)) return false;
        return GiveTo(fighter.Id);
    }

    /// <summary>Host: into the hand of this person in the crowd.</summary>
    internal bool GiveTo(int person)
    {
        if (!IsSpawned || !IsServer || IsHeld || Broken) return false;
        if (!IsOwner) NetworkObject.RemoveOwnership();
        _lastHeldTime = -99f;
        _lastHolder = NoHolder;
        Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
        Body.isKinematic = true;
        _npcHolder.Value = person;
        return true;
    }

    internal void DropFromNpc()
    {
        if (!IsServer || !IsSpawned || NpcHolder < 0 || Broken) return;
        _npcHolder.Value = -1;
        Body.isKinematic = false;
        Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        Body.linearVelocity = Vector3.zero;
        Body.angularVelocity = Vector3.zero;
        Body.WakeUp();
    }

    void LateUpdate()
    {
        if (!IsSpawned || NpcHolder < 0 || Broken) return;
        var system = PedestrianSystem.Instance;
        var fighter = system != null ? system.Find(NpcHolder) : null;
        if (fighter == null || !fighter.WeaponPose(this, out Vector3 at, out Quaternion rot))
        {
            if (IsServer) DropFromNpc();
            return;
        }
        // Keep the network root under server authority. Clients fit only the mesh
        // to their animated hand, avoiding interpolation lag without reparenting.
        if (IsServer) transform.SetPositionAndRotation(at, rot);
        _visual.SetPositionAndRotation(at, rot);
    }
    public override void OnDestroy() { All.Remove(this); base.OnDestroy(); }

    // ─────────────────────────── look ───────────────────────────

    void Build()
    {
        if (_built) return;
        _built = true;
        _spec = Specs[Mathf.Clamp(_kind.Value, 0, Specs.Length - 1)];
        Body.mass = _spec.mass;
        Body.linearDamping = 0.05f;
        Body.angularDamping = 0.3f;
        gameObject.name = "Grabbable_" + _spec.name;

        var visual = new GameObject("Visual").transform;
        visual.SetParent(transform, false);
        _visual = visual;
        var model = _spec.model != null ? CityPropLibrary.Load(_spec.model) : null;
        if (model != null)
        {
            var go = Instantiate(model.prefab, visual, false);
            foreach (var r in go.GetComponentsInChildren<Renderer>(model.Authored))
                model.Apply(r, CityDressing.PropMaterial);
            // One box around the model (keeps the physics cheap and stable).
            if (!model.OwnsCollision)
            {
                var b = LocalBounds(go);
                var box = gameObject.AddComponent<BoxCollider>();
                box.center = b.center;
                box.size = b.size;
            }
        }
        else BuildPrimitive(visual, (PropKind)_kind.Value);
        // Primitive visuals discard their temporary colliders at end of frame.
        Colliders = _spec.model == null ? GetComponents<Collider>() : GetComponentsInChildren<Collider>();
        var phys = new PhysicsMaterial("Prop") { bounciness = 0.15f, dynamicFriction = 0.5f, staticFriction = 0.6f };
        foreach (var c in Colliders) c.sharedMaterial = phys;
        if (Kind == PropKind.Goose) gameObject.AddComponent<GooseLife>();
        if (Kind == PropKind.Jukebox) gameObject.AddComponent<JukeboxLife>();
    }

    void BuildPrimitive(Transform visual, PropKind kind)
    {
        switch (kind)
        {
            case PropKind.Bottle:
            {
                var glass = Mat("BottleGlass", new Color(0.08f, 0.35f, 0.12f), 0.92f, new Color(0.01f, 0.06f, 0.02f));
                Part(PrimitiveType.Cylinder, visual, new Vector3(0f, 0.12f, 0f), new Vector3(0.08f, 0.12f, 0.08f), glass);
                Part(PrimitiveType.Cylinder, visual, new Vector3(0f, 0.29f, 0f), new Vector3(0.03f, 0.06f, 0.03f), glass);
                var cap = gameObject.AddComponent<CapsuleCollider>();
                cap.center = new Vector3(0f, 0.17f, 0f); cap.radius = 0.045f; cap.height = 0.36f;
                break;
            }
            case PropKind.Plank:
            {
                var wood = Mat("PlankWood", new Color(0.55f, 0.4f, 0.24f), 0.15f);
                Part(PrimitiveType.Cube, visual, Vector3.zero, new Vector3(0.09f, 0.045f, 1.25f), wood);
                var box = gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(0.09f, 0.045f, 1.25f);
                break;
            }
            case PropKind.Pipe:
            {
                var metal = Mat("PipeMetal", new Color(0.32f, 0.33f, 0.35f), 0.7f, null, 0.8f);
                Part(PrimitiveType.Cylinder, visual, Vector3.zero, new Vector3(0.05f, 0.55f, 0.05f), metal, Quaternion.Euler(90f, 0f, 0f));
                var cap = gameObject.AddComponent<CapsuleCollider>();
                cap.direction = 2; cap.radius = 0.03f; cap.height = 1.1f;
                break;
            }
            default:
            {
                var crate = Mat("CrateWood", new Color(0.4f, 0.27f, 0.15f), 0.2f);
                Part(PrimitiveType.Cube, visual, new Vector3(0f, 0.25f, 0f), Vector3.one * 0.5f, crate);
                var box = gameObject.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.25f, 0f); box.size = Vector3.one * 0.5f;
                break;
            }
        }
    }

    static void Part(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material m, Quaternion? rot = null)
    {
        var go = GameObject.CreatePrimitive(type);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot ?? Quaternion.identity;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = m;
    }

    static readonly Dictionary<string, Material> _mats = new();
    static Material Mat(string name, Color c, float smooth, Color? emission = null, float metallic = 0f)
    {
        if (_mats.TryGetValue(name, out var m) && m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metallic);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); CityPower.Follow(m); }
        return _mats[name] = m;
    }

    static Bounds LocalBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<MeshFilter>();
        var b = new Bounds(Vector3.zero, Vector3.zero);
        bool first = true;
        Transform root = go.transform.parent.parent;   // the prop
        foreach (var mf in rs)
        {
            if (mf.sharedMesh == null) continue;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = root.InverseTransformPoint(mf.transform.TransformPoint(corner));
                if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
            }
        }
        if (first) b = new Bounds(new Vector3(0f, 0.25f, 0f), Vector3.one * 0.5f);
        b.size = Vector3.Max(b.size, Vector3.one * 0.05f);
        return b;
    }

    // ─────────────────────────── grabbing ───────────────────────────

    /// <summary>Any client: ask the host to let me hold this (it hands me ownership).</summary>
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void RequestGrabRpc(RpcParams rpc = default)
    {
        ulong who = rpc.Receive.SenderClientId;
        if (Broken || NpcHolder >= 0 || (NightManager.Instance &&
            NightManager.Instance.Equipped(who).Kind != global::WeaponKind.None)) return;
        if (_holder.Value != NoHolder && _holder.Value != who && NetworkManager.ConnectedClients.ContainsKey(_holder.Value)) return;
        TakeDown(who);
        if (OwnerClientId != who) NetworkObject.ChangeOwnership(who);
        _holder.Value = who;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void ReleaseRpc(RpcParams rpc = default)
    {
        if (_holder.Value == rpc.Receive.SenderClientId) _holder.Value = NoHolder;
    }

    /// <summary>Holder only: where on the prop the hand is (for everyone's hand IK).</summary>
    public void SetGrabPoint(Vector3 local) { if (IsOwner) _grabLocal.Value = local; }

    /// <summary>Holder only: call every physics step while holding (keeps it "active" as a weapon).</summary>
    public void MarkHeld() { _lastHeldTime = Time.time; if (_holder.Value != NoHolder) _lastHolder = _holder.Value; }

    bool Active => IsHeld || Time.time - _lastHeldTime < activeAfterRelease;

    // ─────────────────────────── impacts ───────────────────────────

    void OnCollisionEnter(Collision c)
    {
        if (!IsSpawned || !IsOwner || Broken || NpcHolder >= 0) return;
        if (c.contactCount == 0) return;
        var contact = c.GetContact(0);
        Vector3 rel = c.relativeVelocity;
        float speed = Mathf.Abs(Vector3.Dot(rel, contact.normal));   // head-on part: scrapes don't count
        if (speed < minImpactSpeed) return;

        float over = speed - minImpactSpeed;
        float massFactor = Mathf.Sqrt(Mathf.Clamp(Body.mass, 0.4f, 8f));

        // A player: knock them (their owner applies it; big enough knocks ragdoll them).
        var victim = c.collider.GetComponentInParent<NetworkPlayer>();
        if (victim != null && Active)
        {
            // Never your own: not while holding it, nor the throw coming back at you.
            if (victim.OwnerClientId == _holder.Value || victim.OwnerClientId == _lastHolder) return;
            if (_hitCooldown.TryGetValue(victim.OwnerClientId, out float until) && Time.time < until) return;
            _hitCooldown[victim.OwnerClientId] = Time.time + 0.4f;
            Vector3 v = Body.GetPointVelocity(contact.point);
            Vector3 dir = new Vector3(v.x, 0f, v.z);
            if (dir.sqrMagnitude < 0.01f) dir = victim.transform.position - transform.position;
            dir.y = 0f;
            dir = dir.normalized;
            float power = speed * massFactor * _spec.hitScale;
            if (victim.IsOwner) victim.ApplyHitLocal(dir * power, power >= heavyHitForce);
            else { victim.BlameRpc(); victim.ReceiveHitRpc(dir * power, power >= heavyHitForce); }
            Shake(0.12f + 0.02f * power);
        }
        else if (Active && PedestrianBody.From(c.collider) is PedestrianBody ped)
        {
            // A pedestrian: the host decides how they react (a bottle staggers, a swung plank floors them).
            if (_hitCooldown.TryGetValue(1000000UL + (ulong)ped.Id, out float until) && Time.time < until) return;
            _hitCooldown[1000000UL + (ulong)ped.Id] = Time.time + 0.4f;
            Vector3 v = Body.GetPointVelocity(contact.point);
            Vector3 dir = new Vector3(v.x, 0f, v.z);
            if (dir.sqrMagnitude < 0.01f) dir = ped.transform.position - transform.position;
            dir.y = 0f;
            PedestrianNet.ReportHit(ped.Id, dir.normalized * (speed * massFactor * _spec.hitScale), PedHitKind.Prop);
            DamageRpc(over * massFactor * 2.5f * _spec.fragility);
        }
        else if (Active)
        {
            // Another prop takes a share of the hit.
            var other = c.collider.GetComponentInParent<GrabbableProp>();
            if (other != null && other != this) other.DamageRpc(over * massFactor * 2.5f * other._spec.fragility);
            Shake(0.04f + 0.01f * over);
        }

        // The prop itself takes damage (fragile things more), once per short window.
        if (_spec.fragility > 0f && Time.time >= _selfDamageCooldown)
        {
            _selfDamageCooldown = Time.time + 0.1f;
            DamageRpc(over * massFactor * 2.5f * _spec.fragility);
        }
    }

    void Shake(float amount)
    {
        if (!IsHeld && Time.time - _lastHeldTime > 1f) return;
        var cam = Object.FindFirstObjectByType<ThirdPersonCamera>();
        if (cam != null) cam.AddShake(Mathf.Min(amount, 0.5f));
    }

    // ─────────────────────────── damage / breaking (host) ───────────────────────────

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void DamageRpc(float amount)
    {
        if (NpcHolder >= 0) return;
        ApplyWear(amount);
    }

    internal void ApplyWear(float amount)
    {
        if (!IsServer || Broken || amount <= 0f) return;
        _health.Value -= amount;
        if (_health.Value > 0f) return;
        Broken = true;
        BreakRpc(transform.position, Body.linearVelocity);
        if (NightManager.Instance != null) NightManager.Instance.Racket(transform.position, 30f);
        StartCoroutine(DespawnSoon());
    }

    System.Collections.IEnumerator DespawnSoon()
    {
        yield return new WaitForSeconds(0.15f);
        if (IsSpawned) NetworkObject.Despawn(true);
    }

    /// <summary>Everyone: smash it into pieces (local debris, gone in a few seconds).</summary>
    [Rpc(SendTo.Everyone)]
    void BreakRpc(Vector3 at, Vector3 velocity)
    {
        Broken = true;
        var mats = new List<Material>();
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r.sharedMaterial != null) mats.Add(r.sharedMaterial);
            r.enabled = false;
        }
        foreach (var col in Colliders) if (col != null) col.enabled = false;
        if (mats.Count == 0) return;

        var b = new Bounds(at, Vector3.one * 0.3f);
        foreach (var col in Colliders) if (col != null) b.Encapsulate(col.bounds);
        int pieces = Mathf.Clamp(Mathf.RoundToInt(b.size.magnitude * 8f), 5, 12);
        float size = Mathf.Clamp(b.size.magnitude * 0.18f, 0.04f, 0.18f);
        var rnd = new System.Random(NetworkObjectId.GetHashCode());
        for (int i = 0; i < pieces; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Debris";
            go.transform.position = b.center + new Vector3((float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() - 0.5f) * b.size.magnitude * 0.5f;
            go.transform.rotation = Quaternion.Euler((float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 360f, 0f);
            float s = size * (0.5f + (float)rnd.NextDouble());
            go.transform.localScale = new Vector3(s, s * (0.3f + (float)rnd.NextDouble() * 0.7f), s * (0.5f + (float)rnd.NextDouble()));
            go.GetComponent<Renderer>().sharedMaterial = mats[i % mats.Count];
            go.layer = 2;   // Ignore Raycast: no grabbing, no ground checks
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.1f;
            rb.linearVelocity = velocity * 0.6f + (go.transform.position - b.center).normalized * (1.5f + (float)rnd.NextDouble() * 2f) + Vector3.up;
            rb.angularVelocity = Random.insideUnitSphere * 10f;
            Destroy(go, 3.5f + (float)rnd.NextDouble());
        }
    }
}
