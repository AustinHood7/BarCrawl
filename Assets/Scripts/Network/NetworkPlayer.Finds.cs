using System;
using System.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Core Mode: what Midtown's and Brooklyn's finds do. Same rules as the camera and the leash (NetworkPlayer.Kit.cs): the owner
/// aims and asks, the host checks what's in their hand and the wait, and rules on strangers. A friend's own machine
/// moves the friend. None of it ever costs a friend health.
///   whistle: a cab drives down the nearest street, through wherever you were looking (<see cref="WildCab"/>).
///   finger:  slaps whoever stands in front of you off their feet.
///   horn:    strangers flinch, drunk friends lose their balance, and everything in town hears it.
///   extinguisher: pushes you backwards, whites out friends' eyes, and whoever was after you loses you in the cloud.
/// Worn: the taxi sign lights the way and shows you to rivals, the dog head keeps rivals off and barks.
/// </summary>
public partial class NetworkPlayer
{
    public const float HailCooldown = 40f, SlapCooldown = 4f, HornCooldown = 12f, FoamCooldown = 5f;
    public const float HailRange = 30f, SlapRange = 2.7f, HornRange = 10f, FoamRange = 5f, FoamSeconds = 6f;
    const float SlapCone = .45f, FoamCone = .75f, LoseTrackRange = 8f;

    /// <summary>When each of them works again (server time).</summary>
    struct Waits : INetworkSerializeByMemcpy, IEquatable<Waits>
    {
        public double Hail, Slap, Horn, Foam, Bought;
        public double this[Loot item]
        {
            readonly get => item switch { Loot.Whistle => Hail, Loot.Finger => Slap, Loot.Horn => Horn, Loot.Extinguisher => Foam, _ => LootTable.Spent(item) ? Bought : 0 };
            set { switch (item) { case Loot.Whistle: Hail = value; break; case Loot.Finger: Slap = value; break; case Loot.Horn: Horn = value; break; case Loot.Extinguisher: Foam = value; break; default: Bought = value; break; } }
        }
        public readonly bool Equals(Waits o) => Hail == o.Hail && Slap == o.Slap && Horn == o.Horn && Foam == o.Foam && Bought == o.Bought;
    }
    readonly NetworkVariable<Waits> _waits = new();
    /// <summary>Seconds until the thing in your hand works again (camera and plunger keep their own).</summary>
    public float FindWait => IsSpawned ? Mathf.Max(0f, (float)(_waits.Value[_kit.Value.Hand] - NetworkManager.ServerTime.Time)) : 0f;
    /// <summary>Every machine: somebody used one of these (tests, camera roll).</summary>
    internal event Action<Loot> FindUsed;
    float _barkAt;

    /// <summary>Owner: seconds until what's in your hand can be used.</summary>
    public float HandWait => _kit.Value.Hand switch { Loot.Plunger => PlungeWait, Loot.Camera => FlashWait, Loot.None or Loot.Leash => 0f, _ => FindWait };

    // Owner, on Q / LB.
    void UseFind(Loot item)
    {
        if (FindWait > 0f) return;
        var cam = Camera.main.transform;
        switch (item)
        {
            case Loot.Whistle:
                HailRpc(Physics.Raycast(cam.position, cam.forward, out var hit, HailRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(transform)
                    ? hit.point : cam.position + cam.forward * HailRange * .6f);
                break;
            case Loot.Finger: SlapRpc(_drunk.SwayAim(cam.forward, 12f)); break;
            case Loot.Horn: HornRpc(); break;
            case Loot.Extinguisher: FoamRpc(_drunk.SwayAim(cam.forward, 9f)); break;
        }
    }

    // Owner. You're a dog now.
    void TickDog()
    {
        if (_kit.Value.Hat != Loot.DogHead || KnockedOut || NightManager.Instance == null) { _barkAt = 0f; return; }
        if (_barkAt <= 0f) _barkAt = Time.time + 4f;
        if (Time.time < _barkAt) return;
        _barkAt = Time.time + Mathf.Lerp(14f, 6f, _drunk.Drunk) * UnityEngine.Random.Range(.7f, 1.3f);
        BarkRpc();
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Owner)]
    void BarkRpc()
    {
        if (_kit.Value.Hat != Loot.DogHead) return;
        CombatFX.Bark(transform.position + Vector3.up * .7f);
        if (IsServer && NightManager.Instance != null) NightManager.Instance.HearNoise(transform.position);
    }

    // Host. Everybody asks the same first question.
    bool ServerUses(Loot item, float wait)
    {
        if (!CoreMode.On || _kit.Value.Hand != item || FindWait > .1f || KnockedOut || _pc.IsFallen) return false;
        var w = _waits.Value;
        w[item] = NetworkManager.ServerTime.Time + wait;
        _waits.Value = w;
        return true;
    }

    static bool Aimed(ref Vector3 aim)
    {
        if (!float.IsFinite(aim.sqrMagnitude) || aim.sqrMagnitude < .5f) return false;
        aim.Normalize();
        return true;
    }

    // Every machine: it comes up in the hand for a moment.
    void Raise(Loot item, Vector3 aim, float seconds)
    {
        _plungePoint = ShotOrigin + aim * 6f;
        _plungeShown = Time.time + seconds;
        if (_kitView == null) _kitView = KitView.Attach(this);
        _kitView.Use(item, aim, seconds);
        FindUsed?.Invoke(item);
    }

    // ── whistle ──

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void HailRpc(Vector3 at)
    {
        var night = NightManager.Instance;
        if (!float.IsFinite(at.sqrMagnitude) || (at - transform.position).sqrMagnitude > (HailRange + 3f) * (HailRange + 3f) || night == null || night.CurrentPhase != NightPhase.Run) return;
        var layout = PedestrianSystem.Instance != null ? PedestrianSystem.Instance.Layout : null;
        if (!WildCab.Plan(layout, at, out var drive) || !ServerUses(Loot.Whistle, HailCooldown)) return;
        drive.Start = night.CarsOut ? NetworkManager.ServerTime.Time + .9 : 0.0;   // in a blackout nobody comes. Something else may have heard it
        night.HearNoise(transform.position);
        HailedRpc(drive, at);
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void HailedRpc(WildCab.Drive drive, Vector3 at)
    {
        Raise(Loot.Whistle, (at - ShotOrigin).normalized, .9f);
        CombatFX.Whistle(ShotOrigin);
        if (drive.Start > 0.0) WildCab.Send(drive, OwnerClientId);
    }

    // ── foam finger ──

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void SlapRpc(Vector3 aim)
    {
        if (!Aimed(ref aim) || !ServerUses(Loot.Finger, SlapCooldown)) return;
        Vector3 flat = Vector3.ProjectOnPlane(aim, Vector3.up).normalized, from = ShotOrigin;
        bool hit = false;
        foreach (var p in All)
            if (p != null && p != this && !p._pc.IsFallen && InFront(from, flat, p.transform.position, SlapRange, SlapCone)) { p.ServerBlame(OwnerClientId); p.SlappedRpc(flat); hit = true; }
        var crowd = PedestrianSystem.Instance;
        if (crowd != null && PedestrianNet.Instance != null)
            foreach (var b in crowd.Bodies)
                if (b != null && b.isActiveAndEnabled && !b.Hurt && InFront(from, flat, b.transform.position + Vector3.up, SlapRange, SlapCone))
                {
                    PedestrianNet.Instance.ThrowFromGrip(OwnerClientId, b.Id, flat * 13f);
                    hit = true;
                }
        SwungRpc(aim, hit);
    }

    static bool InFront(Vector3 from, Vector3 flat, Vector3 at, float range, float cone)
    {
        Vector3 to = Vector3.ProjectOnPlane(at - from, Vector3.up);
        float far = to.magnitude;
        return far <= range && Mathf.Abs(at.y - from.y) < 1.6f && (far < .3f || Vector3.Dot(to / far, flat) > cone) && Clear(from, at);
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void SwungRpc(Vector3 aim, bool hit)
    {
        Raise(Loot.Finger, aim, .7f);
        CombatFX.Whoosh(ShotOrigin, true);
        if (hit) CombatFX.Slap(ShotOrigin + aim);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void SlappedRpc(Vector3 way) => StartCoroutine(Fly(way * 9f + Vector3.up * 3.2f));

    // Owner: off your feet and away, once the body is limp enough to throw.
    IEnumerator Fly(Vector3 velocity)
    {
        _drunk.ForceFall(velocity.normalized, true);
        for (float t = 0f; t < .4f; t += Time.deltaTime)
        {
            if (Body != null && Body.Active) { Body.Roll(velocity); yield break; }
            yield return null;
        }
    }

    // ── air horn ──

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void HornRpc()
    {
        if (!ServerUses(Loot.Horn, HornCooldown)) return;
        foreach (var p in All)
            if (p != null && p != this && !p._pc.IsFallen && (p.transform.position - transform.position).sqrMagnitude < HornRange * HornRange) { p.ServerBlame(OwnerClientId); p.StartledRpc(transform.position); }
        var crowd = PedestrianSystem.Instance;
        if (crowd != null && PedestrianNet.Instance != null)
            foreach (var b in crowd.Bodies)
                if (b != null && b.isActiveAndEnabled && (b.transform.position - transform.position).sqrMagnitude < 64f) PedestrianNet.Instance.Dazzle(b, this);
        if (NightManager.Instance != null) NightManager.Instance.HearNoise(transform.position);
        BlewRpc();
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void BlewRpc()
    {
        Raise(Loot.Horn, (transform.forward + Vector3.up * .5f).normalized, 1f);
        CombatFX.AirHorn(ShotOrigin);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void StartledRpc(Vector3 from)
    {
        // Sober you jump. Drunk, your legs had other plans.
        Vector3 away = Vector3.ProjectOnPlane(transform.position - from, Vector3.up).normalized;
        if (away == Vector3.zero) away = -transform.forward;
        if (_drunk.Impaired > .75f) _drunk.ForceFall(away);
        else if (_drunk.Impaired > .3f) _drunk.ImpactStagger(away, 1f);
        else _drunk.ApplyImpulse(away * 1.6f, false);
    }

    // ── fire extinguisher ──

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void FoamRpc(Vector3 aim)
    {
        if (!Aimed(ref aim) || !ServerUses(Loot.Extinguisher, FoamCooldown)) return;
        Vector3 from = ShotOrigin;
        foreach (var p in All)
        {
            if (p == null || p == this) continue;
            Vector3 to = p.transform.position + Vector3.up * .6f - from;
            if (to.magnitude < FoamRange && Vector3.Dot(to.normalized, aim) > FoamCone && Clear(from, from + to)) p.BlindedRpc(from);
        }
        if (PedestrianNet.Instance != null) PedestrianNet.Instance.LoseTrack(OwnerClientId, transform.position, LoseTrackRange);
        FoamedRpc(aim);
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void FoamedRpc(Vector3 aim)
    {
        Raise(Loot.Extinguisher, aim, 1.2f);
        CombatFX.Spray(ShotOrigin);
        FoamCloud.Burst(ShotOrigin + aim * .5f, aim, FoamSeconds);
        if (IsOwner && !_pc.IsFallen) _pc.StepIn(-Vector3.ProjectOnPlane(aim, Vector3.up).normalized, 4.2f, .8f);
    }
}
