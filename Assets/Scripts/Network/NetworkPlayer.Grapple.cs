using Unity.Netcode;
using UnityEngine;

// Host grants one short-lived grip per participant. No remote transform writes:
// the victim owner integrates the pull; pedestrians use their host movement path.
public partial class NetworkPlayer
{
    struct Grip : INetworkSerializeByMemcpy
    {
        public ulong Client;
        public int Ped;
        public byte Kind; // 0 free, 1 pedestrian, 2 player
        public bool Right;
    }

    readonly NetworkVariable<Grip> _grip = new();
    float _releaseAt, _nextGrip, _requestAt;
    bool _mustRelease;
    public bool Grappling => IsSpawned && _grip.Value.Kind != 0;
    public bool GripRight => _grip.Value.Right;
    PedestrianBody HeldPed => _grip.Value.Kind == 1 ? PedestrianSystem.Instance?.Find(_grip.Value.Ped) : null;
    public Transform GripTarget => !Grappling ? null : _grip.Value.Kind == 1
        ? HeldPed?.transform : FindByClient(_grip.Value.Client)?.transform;

    public static NetworkPlayer HolderOf(Transform person)
    {
        foreach (var p in All) if (p != null && p.Grappling && p.GripTarget == person) return p;
        return null;
    }

    public Vector3 GripPoint
    {
        get
        {
            Transform other = GripTarget;
            if (other == null) return FistWorld;
            Vector3 chest = other.position + Vector3.up * (_grip.Value.Kind == 1 ? 1.35f : 0.35f);
            Vector3 back = Vector3.ProjectOnPlane(transform.position - chest, Vector3.up).normalized;
            return chest + back * 0.27f + Vector3.Cross(back, Vector3.up) * (GripRight ? 0.13f : -0.13f);
        }
    }

    bool ClearGrip(Transform other, Vector3 chest)
    {
        Vector3 start = transform.position + Vector3.up * 0.36f;
        return !Physics.Linecast(start, chest, out var hit, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(other) || hit.transform.IsChildOf(transform);
    }

    [Rpc(SendTo.Server)]
    void RequestGripRpc(bool right, RpcParams args = default)
    {
        if (args.Receive.SenderClientId != OwnerClientId || Time.time < _nextGrip ||
            Armed || Grappling || _pc.IsFallen || !FistUp || HolderOf(transform) != null ||
            (!BothFistsUp && FistRightHand != right)) return;
        _nextGrip = Time.time + 0.16f;
        Vector3 hand = right == FistRightHand ? FistWorld : OffHandGuard;
        Vector3 origin = transform.position + Vector3.up * 0.4f;
        if ((hand - origin).sqrMagnitude > 1.44f) return;
        float best = 0.63f;
        Grip chosen = default;
        bool Near(Transform other, float height)
        {
            Vector3 chest = other.position + Vector3.up * height;
            Vector3 offset = chest - origin;
            if (offset.sqrMagnitude > 1.45f * 1.45f || Vector3.Dot(offset.normalized, transform.forward) < 0.2f)
                return false;
            float distance = Vector3.Distance(hand, chest);
            if (distance >= best || HolderOf(other) != null || !ClearGrip(other, chest)) return false;
            best = distance;
            return true;
        }

        foreach (var p in All)
            if (p != null && p != this && p.IsSpawned && !p.Grappling && !p.Controller.IsFallen && Near(p.transform, 0.35f))
                chosen = new Grip { Kind = 2, Client = p.OwnerClientId, Right = right };
        if (PedestrianSystem.Instance != null)
            foreach (var b in PedestrianSystem.Instance.Bodies)
                if (b != null && b.isActiveAndEnabled && !b.Hurt && !b.Dodging && Near(b.transform, 1.35f))
                    chosen = new Grip { Kind = 1, Ped = b.Id, Right = right };
        if (chosen.Kind == 0) return;
        _grip.Value = chosen;
        // A fresh fighter shakes you off quickly. Anybody else, or one who is worn down, you can drag about.
        _releaseAt = Time.time + (HeldPed?.Combat is { Rocked: false } ? 1.5f : 3f);
        if (chosen.Kind == 1) PedestrianNet.Instance.Engage(HeldPed, this);
    }

    [Rpc(SendTo.Server)]
    void ReleaseGripRpc(bool shove, RpcParams args = default)
    {
        if (args.Receive.SenderClientId != OwnerClientId || !Grappling) return;
        Transform other = GripTarget;
        if (!shove || other == null) { DropGrip(); return; }
        Vector3 away = Vector3.ProjectOnPlane(other.position - transform.position, Vector3.up).normalized;
        Toss((away + transform.forward * 0.85f).normalized, 5f);
    }

    /// <summary>Owner: throw whoever you hold the way the view was whipped (x right, y up). No whip = a push.</summary>
    internal bool Throw(Vector2 whip, float strength)
    {
        if (!IsOwner || !Grappling) return false;
        Quaternion yaw = _pc.CameraRig != null ? _pc.CameraRig.YawRotation : transform.rotation;
        Vector2 way = strength > 0f ? whip.normalized : Vector2.zero;
        Vector3 direction = yaw * new Vector3(way.x, 0f, 0.6f + 0.4f * Mathf.Abs(way.y)).normalized;
        ThrowGripRpc(new Vector2(direction.x, direction.z), strength);
        _mustRelease = true;
        return true;
    }

    [Rpc(SendTo.Server)]
    void ThrowGripRpc(Vector2 way, float strength, RpcParams args = default)
    {
        if (args.Receive.SenderClientId != OwnerClientId || !Grappling || !float.IsFinite(way.sqrMagnitude) ||
            way.sqrMagnitude < 0.1f || !float.IsFinite(strength)) return;
        Toss(new Vector3(way.x, 0f, way.y).normalized, Mathf.Lerp(5f, 10.5f, strength));
    }

    // Host. Drink costs you aim and strength, moving into it adds some.
    void Toss(Vector3 direction, float power)
    {
        Transform other = GripTarget;
        Grip held = _grip.Value;
        bool valid = other != null && GripValid(other);
        DropGrip();
        if (!valid) return;
        direction = _drunk.SwayAim(direction, 16f);
        direction.y = 0f;
        direction.Normalize();
        power = power * (1f - 0.35f * _drunk.Impaired) + Mathf.Clamp(Vector3.Dot(SyncedVelocity, direction), 0f, 3.5f) * 0.6f;
        if (held.Kind == 1) PedestrianNet.Instance.ThrowFromGrip(OwnerClientId, held.Ped, direction * power);
        else if (FindByClient(held.Client) is NetworkPlayer friend) { friend.ServerBlame(OwnerClientId); friend.ReceiveHitRpc(direction * power, power >= 7f); }
    }

    bool GripValid(Transform other)
    {
        if (_pc.IsFallen || !FistUp || Time.time >= _releaseAt || !other.gameObject.activeInHierarchy ||
            (!BothFistsUp && FistRightHand != GripRight)) return false;
        if (_grip.Value.Kind == 1 ? HeldPed.Hurt : FindByClient(_grip.Value.Client).Controller.IsFallen) return false;
        Vector3 chest = other.position + Vector3.up * (_grip.Value.Kind == 1 ? 1.35f : 0.35f);
        return Vector3.Distance(chest, transform.position + Vector3.up * 0.4f) < 1.75f && ClearGrip(other, chest);
    }

    void DropGrip()
    {
        _grip.Value = default;
        _nextGrip = Time.time + 0.65f;
    }

    void TickGrip()
    {
        if (IsServer && Grappling && (GripTarget == null || !GripValid(GripTarget))) DropGrip();
        if (!IsOwner || _combat == null || _input == null) return;
        bool want = _input.GrabHeld && _combat.PhysicalFists && !_pc.InputBlocked &&
            !_pc.Dodging && !_pc.IsFallen && !_combat.Reeling;
        if (!_input.GrabHeld) _mustRelease = false;
        if (Grappling)
        {
            _mustRelease = _input.GrabHeld;
            if (!want || _input.ShovePressed) ReleaseGripRpc(want && _input.ShovePressed);
        }
        else if (want && !_mustRelease && Time.time >= _requestAt)
        {
            _requestAt = Time.time + 0.20f;
            RequestGripRpc(_combat.FistRight);
        }
    }

    public Vector3 PullFor(Vector3 position)
    {
        Vector3 hand = FistRightHand == GripRight ? FistWorld : OffHandGuard;
        Vector3 reach = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(hand - transform.position, Vector3.up), 1f);
        Vector3 desired = transform.position + Vector3.Lerp(transform.forward * 0.87f,
            reach + transform.forward * 0.27f, 0.35f);
        return Vector3.ClampMagnitude(Vector3.ProjectOnPlane(desired - position, Vector3.up) * 7f, 3.5f);
    }
}
