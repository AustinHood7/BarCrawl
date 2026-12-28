using Unity.Netcode;
using UnityEngine;

// One live projectile per shooter. Only the host sweeps the path and resolves hits.
// Replicate the launch once so a late joiner can draw the remaining flight.
public partial class NetworkPlayer
{
    struct FireShot : INetworkSerializeByMemcpy
    {
        public Vector3 Start, Direction;
        public double Launched;
        public bool Active => Direction.sqrMagnitude > .5f;
    }

    const float ShotSpeed = 15f, ShotRange = 18f, ShotRadius = .19f;
    const double Reload = 2.5;
    readonly NetworkVariable<FireShot> _shot = new();
    readonly NetworkVariable<double> _reloadAt = new();
    float _travelled, _nextFlame;
    readonly RaycastHit[] _shotHits = new RaycastHit[24];
    public float FireCooldown => IsSpawned ? Mathf.Max(0f,(float)(_reloadAt.Value - NetworkManager.ServerTime.Time)) : 0f;
    internal bool FireInFlight => _shot.Value.Active;

    internal void AimFireball(Camera view)
    {
        if (!IsOwner || !view || FireCooldown > 0 || FireInFlight) return;
        CastFireRpc(_drunk.SwayAim(ViewAim(view,ShotRange), Armed ? PistolSway : 10f),Armed);
    }

    Vector3 ViewAim(Camera view,float range)
    {
        var ray = view.ViewportPointToRay(new Vector3(.5f,.5f,0));
        Vector3 start = ShotOrigin;
        float nearest = range + Vector3.Distance(start,ray.origin);
        // Converge on the reticle from the body, including over-the-shoulder views.
        foreach (var h in Physics.RaycastAll(ray,nearest,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(transform) && h.distance < nearest &&
                Vector3.Dot(h.point - start,ray.direction) > 0f) nearest = h.distance;
        return (ray.GetPoint(nearest) - start).normalized;
    }

    Vector3 ShotOrigin => transform.position + Vector3.up * .38f;

    [Rpc(SendTo.Server)]
    void CastFireRpc(Vector3 aim, bool fromPistol, RpcParams args = default)
    {
        if (args.Receive.SenderClientId != OwnerClientId || Mix.Move != DrinkMove.Fireball ||
            FireInFlight || FireCooldown > 0 || Armed != fromPistol || Grappling || _pc.IsFallen || _pc.IsGettingUp ||
            !float.IsFinite(aim.sqrMagnitude) || aim.sqrMagnitude < .9f) return;
        if (fromPistol)
        {
            if (!ReadyForGear || !NightManager.Instance.BeginAttack(OwnerClientId,WeaponKind.Pistol,aim)) return;
            PedestrianNet.Instance?.ShotNoise(OwnerClientId,ShotOrigin);
            PistolRpc(ShotOrigin,ShotOrigin+aim*.8f,false);
        }
        else NightManager.Instance?.ReportTrouble(OwnerClientId,4);
        double now = NetworkManager.ServerTime.Time;
        _reloadAt.Value = now + (Mix.Additive == Mixer.SparkDust ? 1.3 : Reload);
        _travelled = 0;
        _shot.Value = new FireShot { Start = ShotOrigin, Direction = aim.normalized, Launched = now };
        FireLaunchRpc(ShotOrigin);
        // Sphere casts skip colliders that already contain the start.
        foreach (var c in Physics.OverlapSphere(ShotOrigin,ShotRadius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            if (!c.transform.IsChildOf(transform)) { FinishShot(c, ShotOrigin); break; }
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void FireLaunchRpc(Vector3 point)
    {
        CombatFX.Whoosh(point,true);
        if (IsOwner && _anim && !Armed) _anim.PlayAction(CharacterAction.Jab);
    }

    void FixedUpdate()
    {
        if (!IsSpawned) return;
        TickBat();
        StepDrag();
        if (!IsServer || !FireInFlight) return;
        var shot = _shot.Value;
        float step = Mathf.Min(ShotRange - _travelled, ShotSpeed * Time.fixedDeltaTime);
        var from = shot.Start + shot.Direction * _travelled;
        int count = Physics.SphereCastNonAlloc(from, ShotRadius, shot.Direction, _shotHits, step,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        int first = -1;
        for (int i=0; i<count; i++)
            if (!_shotHits[i].collider.transform.IsChildOf(transform) &&
                (first < 0 || _shotHits[i].distance < _shotHits[first].distance)) first = i;
        if (first >= 0)
        {
            var hit = _shotHits[first];
            FinishShot(hit.collider, from + shot.Direction * hit.distance);
            return;
        }
        _travelled += step;
        if (_travelled >= ShotRange) FinishShot(null, shot.Start + shot.Direction * ShotRange);
    }

    void FinishShot(Collider target, Vector3 point)
    {
        Vector3 force = _shot.Value.Direction * 12f;
        _shot.Value = default;
        FireBurstRpc(point);
        ApplyImpact(target,point,force);
    }

    void ApplyImpact(Collider target,Vector3 point,Vector3 force,float wear = 14f)
    {
        if (!target) return;
        var player = target.GetComponentInParent<NetworkPlayer>();
        if (player && player != this)
        {
            player.FireHitRpc(force);
            return;
        }
        var ped = PedestrianBody.From(target);
        if (ped != null)
        {
            PedestrianNet.Instance?.FireHit(OwnerClientId,ped.Id,force);
            return;
        }
        var body = target.attachedRigidbody;
        if (body && !body.isKinematic) body.AddForceAtPosition(force,point,ForceMode.Impulse);
        var prop = target.GetComponentInParent<GrabbableProp>();
        if (prop && prop.IsSpawned) prop.DamageRpc(wear);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void FireHitRpc(Vector3 force) => ApplyHitLocal(force,true);

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void FireBurstRpc(Vector3 point) => CombatFX.Hit(null,point,1f,true);

    void DrawFireball()
    {
        var shot = _shot.Value;
        float distance = Mathf.Clamp((float)(NetworkManager.ServerTime.Time - shot.Launched) * ShotSpeed,0,ShotRange);
        if ((distance < .8f && IsOwner) || Time.time < _nextFlame) return;
        _nextFlame = Time.time + .012f;
        CombatFX.Flame(shot.Start + shot.Direction * distance,shot.Direction);
    }
}
