using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Core Mode: the plunger gun, the first thing the garage builds. Q / LB fires it: a plunger on a rope sticks to a loose
/// thing, a stranger or a friend and yanks them to you. Aim sways with drink like every other weapon.
/// The owner aims and asks. The host checks the gun, the cooldown and the line, and rules on what comes back: props fly as
/// if thrown, strangers go through the ordinary throw rules, a friend's own machine moves them (out cold they slide along).
/// Who has a gun, and the next shot, are replicated, so late joiners see both. The rope is drawn locally (<see cref="PlungerGun"/>).
/// You keep it from night to night. Miss the sunrise or lose the crawl with it on you and it's gone, left at home it's safe.
/// </summary>
public partial class NetworkPlayer
{
    public const float PlungeRange = 14f;
    const float PlungeCooldown = 2.4f, PlungeSpeed = 11f;
    enum Kit : byte { None, Carried, AtHome }
    /// <summary>What the plunger found. Wire values.</summary>
    public enum Stuck : byte { Nothing, Wall, Prop, Person, Friend }

    readonly NetworkVariable<Kit> _plunger = new();
    readonly NetworkVariable<double> _plungeAt = new();
    readonly NetworkVariable<bool> _pregamed = new();

    /// <summary>Had the one drink you get before the crawl (host-written, a new night clears it).</summary>
    public bool Pregamed { get => _pregamed.Value; internal set { if (IsServer) _pregamed.Value = value; } }
    public bool OwnsPlunger => _plunger.Value != Kit.None;
    public bool CarriesPlunger => _plunger.Value == Kit.Carried;
    public bool PlungerAtHome => _plunger.Value == Kit.AtHome;
    /// <summary>Seconds until it can fire again.</summary>
    public float PlungeWait => IsSpawned ? Mathf.Max(0f, (float)(_plungeAt.Value - NetworkManager.ServerTime.Time)) : 0f;
    /// <summary>Every machine: where the gun points while it's up (null = put away).</summary>
    public Vector3? PlungerAim => Time.time < _plungeShown ? _plungePoint : null;

    internal void ServerGivePlunger() { if (IsServer) _plunger.Value = Kit.Carried; }
    internal void ServerMovePlunger() { if (IsServer && OwnsPlunger) _plunger.Value = CarriesPlunger ? Kit.AtHome : Kit.Carried; }
    internal void ServerLosePlunger() { if (IsServer && CarriesPlunger) _plunger.Value = Kit.None; }

    bool _plungeHeld;
    float _plungeShown = -1f;
    Vector3 _plungePoint;
    PlungerGun _gunView;
    /// <summary>Every machine: a shot landed (tests).</summary>
    internal event System.Action<Stuck> Plunged;

    void TickPlunger()
    {
        if (OwnsPlunger && _gunView == null) _gunView = PlungerGun.Attach(this);
        if (!IsOwner || _input == null) return;
        bool held = _input.BlockHeld, pressed = held && !_plungeHeld;
        _plungeHeld = held;
        if (pressed && CanPlunge && !_pc.InputBlocked && Camera.main != null)
            Plunge(_drunk.SwayAim(ViewAim(Camera.main, PlungeRange), 9f));
        if (PlungerAim is Vector3 at && !_pc.OrderPointingAt.HasValue) _pc.OrderPointingAt = at;   // the arm comes up like for ordering
    }

    // Host and owner.
    bool CanPlunge => CoreMode.On && CarriesPlunger && PlungeWait <= 0f && !KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp && !Dragging && !HoldsProp();

    bool HoldsProp()
    {
        foreach (var p in GrabbableProp.All) if (p != null && p.HolderId == OwnerClientId) return true;
        return false;
    }

    // Owner. Limp bodies have no collider a ray would find, and every machine's copy lies a little differently: what counts
    // is the one the shooter sees, so they say whose it is and the host only checks that it can be true.
    void Plunge(Vector3 aim)
    {
        ulong id = ulong.MaxValue;
        float near = PlungeRange;
        foreach (var p in All)
        {
            if (p == null || p == this || !p._pc.IsFallen) continue;
            Vector3 at = p.Lying - ShotOrigin;
            float along = Vector3.Dot(at, aim);
            if (along <= 0f || along > near || (at - aim * along).sqrMagnitude > .5f || !InSight(p)) continue;
            near = along; id = p.OwnerClientId;
        }
        PlungeRpc(aim, id);
    }

    bool InSight(NetworkPlayer p)
    {
        foreach (var h in Physics.RaycastAll(ShotOrigin, p.Lying + Vector3.up * .25f - ShotOrigin, Vector3.Distance(ShotOrigin, p.Lying) - .4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(transform) && !Pullable(h.collider)) return false;
        return true;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void PlungeRpc(Vector3 aim, ulong limpId)
    {
        if (!CanPlunge || !float.IsFinite(aim.sqrMagnitude) || aim.sqrMagnitude < .5f) return;
        aim.Normalize();
        _plungeAt.Value = NetworkManager.ServerTime.Time + PlungeCooldown;
        Vector3 from = ShotOrigin, end = from + aim * PlungeRange;
        var what = Stuck.Nothing;
        // Walls stop a thin line. What can be pulled is caught a little wider, so drunk people get something for their money.
        float wall = PlungeRange;
        foreach (var h in Physics.RaycastAll(from, aim, PlungeRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (h.distance < wall && !h.collider.transform.IsChildOf(transform) && !Pullable(h.collider)) { wall = h.distance; end = h.point; what = Stuck.Wall; }
        Collider caught = null;
        float near = wall + .25f;
        foreach (var h in Physics.SphereCastAll(from, .32f, aim, wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (h.distance >= near || h.collider.transform.IsChildOf(transform) || !Pullable(h.collider)) continue;
            near = h.distance; caught = h.collider;
        }
        // Somebody standing in the way is caught first.
        var limp = FindByClient(limpId);
        if (limp != null)
        {
            Vector3 at = limp.Lying - from;
            float along = Vector3.Dot(at, aim);
            if (limp == this || !limp._pc.IsFallen || at.magnitude > PlungeRange + 1.5f || caught != null && near < along - 1f ||
                (at - aim * along).sqrMagnitude > 2.25f || !InSight(limp)) limp = null;
        }
        ulong id = 0;
        if (limp != null)
        {
            end = limp.Lying; what = Stuck.Friend; id = limp.OwnerClientId;
            limp.YankedRpc(Vector3.ProjectOnPlane(transform.position - end, Vector3.up));
        }
        else if (caught != null)
        {
            end = caught.bounds.center;
            Vector3 to = transform.position - end, flat = Vector3.ProjectOnPlane(to, Vector3.up);
            if (caught.GetComponentInParent<GrabbableProp>() is GrabbableProp prop)
            {
                what = Stuck.Prop; id = prop.NetworkObjectId;
                // An arc that comes down in front of the chest.
                Vector3 hands = transform.position + Vector3.up * .35f - flat.normalized * .75f, way = hands - prop.transform.position;
                float time = Mathf.Clamp(way.magnitude / PlungeSpeed, .22f, 1.1f);
                prop.Yank(OwnerClientId, way / time - Physics.gravity * (.5f * time));
            }
            else if (PedestrianBody.From(caught) is PedestrianBody ped)
            {
                what = Stuck.Person; id = (ulong)ped.Id;
                if (PedestrianNet.Instance != null) PedestrianNet.Instance.ThrowFromGrip(OwnerClientId, ped.Id, flat.normalized * Mathf.Lerp(7.5f, 11f, flat.magnitude / PlungeRange));
            }
            else if (caught.GetComponentInParent<NetworkPlayer>() is NetworkPlayer friend)
            {
                what = Stuck.Friend; id = friend.OwnerClientId;
                friend.YankedRpc(flat);
            }
        }
        PlungedRpc(end, what, id);
    }

    // The root stays at standing height, the body is what lies there.
    Vector3 Lying => Body != null && Body.Active ? Body.HipsPosition : transform.position + Vector3.down * .7f;

    static bool Pullable(Collider c) => c.GetComponentInParent<GrabbableProp>() != null || c.GetComponentInParent<NetworkPlayer>() != null || PedestrianBody.From(c) != null;

    /// <summary>Host → owner: a friend has you on a rope. <paramref name="way"/> = flat, from you to them.</summary>
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void YankedRpc(Vector3 way)
    {
        float far = Mathf.Max(0f, way.magnitude - 1.3f);
        Vector3 dir = way.normalized;
        if (_pc.IsFallen)
        {
            if (Body != null && Body.Active) Body.Roll(dir * Mathf.Min(4f + far * .9f, 12f));
            return;
        }
        _pc.StepIn(dir, far, Mathf.Clamp(far / PlungeSpeed, .15f, 1.1f));
        _drunk.ApplyImpulse(dir * 1.6f, false);
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void PlungedRpc(Vector3 end, Stuck what, ulong id)
    {
        _plungePoint = end;
        _plungeShown = Time.time + .85f;
        if (_gunView == null) _gunView = PlungerGun.Attach(this);
        _gunView.Fire(end, what, Find(what, id));
        CombatFX.Whoosh(ShotOrigin, true);
        Plunged?.Invoke(what);
    }

    Transform Find(Stuck what, ulong id)
    {
        switch (what)
        {
            case Stuck.Prop: return NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out var prop) ? prop.transform : null;
            case Stuck.Person: var ped = PedestrianSystem.Instance != null ? PedestrianSystem.Instance.Find((int)id) : null; return ped != null ? ped.transform : null;
            case Stuck.Friend: var friend = FindByClient(id); return friend == null ? null : friend.Body != null && friend.Body.Active ? friend.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips) : friend.transform;
            default: return null;
        }
    }

    // ── through the front door ──

    /// <summary>Host → everyone: this player is in the house now, on their feet, whatever state they arrived in.</summary>
    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    internal void BringInRpc(Vector3 position, Quaternion rotation, int seed)
    {
        if (Body != null) Body.Snap();
        if (!IsOwner) return;
        _pendingSpawn = (position, rotation, seed);
        ApplySpawnWhenReady();
    }
}
