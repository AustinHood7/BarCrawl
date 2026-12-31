using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Dragging a knocked-out friend: hold Grab beside them and walk. Two friends can take a limb each and go faster.
/// The host grants and ends every hold (<see cref="_haul"/>, so late joiners see it too). Every machine pulls its own
/// copy of the limp body toward the dragger's hand; the victim's owner has the real one, and the player root follows it.
/// The weight slows the dragger and tugs at their balance, on their own machine. Losing your footing lets go.
/// Being dragged keeps you under. Once your time is up you can get up yourself (<see cref="CanComeTo"/>).
/// </summary>
public partial class NetworkPlayer
{
    public const float DragReach = 2.2f;
    const float DragSpeed = 0.55f, DragSpeedTwo = 0.8f, LeashSpeed = 0.9f, DragBreak = 4.2f;

    struct Haul : INetworkSerializeByMemcpy
    {
        public ulong Client;
        public byte Limb;
        public bool On, Leash;   // leash: no hand needed (NetworkPlayer.Kit.cs)
    }

    readonly NetworkVariable<Haul> _haul = new();
    readonly HashSet<NetworkPlayer> _passing = new();   // draggers whose bodies currently ignore ours
    CharacterRagdoll _limp;
    bool _dragHeld, _dragWanted;   // wanted: Grab is held and hasn't caught anybody yet
    float _nextDragAsk, _outSince;

    internal CharacterRagdoll Body => _limp != null ? _limp : _limp = GetComponentInChildren<CharacterRagdoll>();

    public bool Dragging => IsSpawned && _haul.Value.On;
    /// <summary>Who this player is dragging.</summary>
    public NetworkPlayer DragVictim => Dragging ? FindByClient(_haul.Value.Client) : null;
    /// <summary>Who is dragging this player (the first of them).</summary>
    public NetworkPlayer DraggedBy
    {
        get
        {
            foreach (var p in All) if (p != null && p != this && p.Dragging && p._haul.Value.Client == OwnerClientId) return p;
            return null;
        }
    }
    /// <summary>The wrist or ankle this player is holding, on this machine's copy of the body.</summary>
    public Vector3? DragPoint
    {
        get
        {
            var victim = DragVictim;
            return victim != null && victim.Body != null && victim.Body.Active ? victim.Body.LimbEnd(_haul.Value.Limb) : null;
        }
    }
    /// <summary>Owner: out for long enough to get up by yourself, but somebody has you in tow.</summary>
    public bool CanComeTo => KnockedOut && Time.time >= _outSince + KnockoutLength && DraggedBy != null;
    /// <summary>Owner: hands free to drag somebody.</summary>
    public bool CanDrag => !Dragging && !Armed && !Grappling && !KnockedOut && !_pc.IsFallen && !_pc.InputBlocked && !_drunk.IsStaggering &&
        !(_propGrab != null && (_propGrab.IsHolding || _propGrab.Target != null));
    PlayerGrab _propGrab;

    // Low at their side, on whichever side the body is, so it trails behind and never blocks the way.
    Vector3 TowHand(Vector3 limb)
    {
        Vector3 to = Vector3.ProjectOnPlane(limb - transform.position, Vector3.up);
        return transform.position + Vector3.down * 0.2f + to.normalized * 0.42f;
    }

    void TickDrag()
    {
        if (IsServer && Dragging && !HaulValid()) _haul.Value = default;
        if (!IsOwner || _input == null) return;
        if (_propGrab == null) _propGrab = GetComponent<PlayerGrab>();
        _pc.HeldDown = KnockedOut;
        if (CanComeTo && _input.JumpPressed) ComeToRpc();

        bool held = _input.GrabHeld, pressed = held && !_dragHeld;
        _dragHeld = held;
        _dragWanted = held && (pressed || _dragWanted);
        if (Dragging)
        {
            _dragWanted = false;   // once lost, a grip takes a new press
            if (!held && !_haul.Value.Leash || _pc.IsFallen || _pc.InputBlocked || _drunk.IsStaggering || Armed) DropDragRpc();
        }
        else if (_dragWanted && HelpTarget != null && CanDrag && Time.time >= _nextDragAsk)
        {
            _nextDragAsk = Time.time + 0.2f;
            DragRpc(HelpTarget.OwnerClientId, (byte)HelpTarget.NearestLimb(transform.position));
        }
    }

    int NearestLimb(Vector3 from)
    {
        int best = 0;
        float near = float.MaxValue;
        for (int i = 0; i < CharacterRagdoll.Limbs && Body != null; i++)
        {
            float d = (Body.LimbEnd(i) - from).sqrMagnitude;
            if (d < near && !LimbTaken(i)) { near = d; best = i; }
        }
        return best;
    }

    bool LimbTaken(int limb)
    {
        foreach (var p in All) if (p != null && p.Dragging && p._haul.Value.Client == OwnerClientId && p._haul.Value.Limb == limb) return true;
        return false;
    }

    int Haulers()
    {
        int n = 0;
        foreach (var p in All) if (p != null && p.Dragging && p._haul.Value.Client == OwnerClientId) n++;
        return n;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void DragRpc(ulong friend, byte limb)
    {
        var p = FindByClient(friend);
        if (p == null || p == this || limb >= CharacterRagdoll.Limbs || Dragging || !p._knockedOut.Value || p.LimbTaken(limb) || p.Haulers() >= 2 ||
            _knockedOut.Value || _pc.IsFallen || Armed || Grappling ||
            (p.transform.position - transform.position).sqrMagnitude > (HelpRange + 1f) * (HelpRange + 1f)) return;
        _haul.Value = new Haul { Client = friend, Limb = limb, On = true };
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void DropDragRpc() => _haul.Value = default;

    // Host.
    bool HaulValid()
    {
        var p = DragVictim;
        return p != null && p._knockedOut.Value && !_knockedOut.Value && !_pc.IsFallen &&
            (p.transform.position - transform.position).sqrMagnitude < DragBreak * DragBreak;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void ComeToRpc()
    {
        if (!_knockedOut.Value || Time.time < _outAt + KnockoutLength - 0.4f) return;
        foreach (var p in All) if (p != null && p.Dragging && p._haul.Value.Client == OwnerClientId) p._haul.Value = default;
        _wakeAt = 0f;
    }

    // Every physics step (the FixedUpdate in NetworkPlayer.Fireball.cs).
    void StepDrag()
    {
        StepTowed();
        if (IsOwner) { StepBurden(); StepLeash(); }
    }

    // Every machine, for the body being dragged.
    void StepTowed()
    {
        bool towed = false;
        foreach (var p in All)
        {
            if (p == null || p == this) continue;
            bool on = p.Dragging && p._haul.Value.Client == OwnerClientId && Body != null && Body.Active;
            if (on)
            {
                towed = true;
                if (_passing.Add(p)) Pass(p, true);
                Body.Pull(p.OwnerClientId, p._haul.Value.Limb, p.TowHand(Body.LimbEnd(p._haul.Value.Limb)), Mathf.Lerp(900f, 650f, p._drunk.Impaired));
            }
            else if (_passing.Contains(p) && Vector3.ProjectOnPlane(p.transform.position - transform.position, Vector3.up).sqrMagnitude > 0.75f)
            {
                _passing.Remove(p);
                Pass(p, false);
            }
        }
        _passing.RemoveWhere(p => p == null);
        // The statue has you by the wrist (NightManager.Hunter.cs), or an alien does (NightManager.Skins.cs).
        if (Body != null && Body.Active && NightManager.Instance != null && NightManager.Instance.MonsterHand(this, Body.LimbEnd(0)) is Vector3 stone)
        {
            towed = true;
            Body.Pull(ulong.MaxValue, 0, stone, 900f);
        }
        if (towed && !IsOwner) Body.Follow(transform.position);
    }

    // The dragger walks through the friend they have in tow, limbs and all.
    void Pass(NetworkPlayer p, bool ignore)
    {
        foreach (var theirs in p.GetComponents<Collider>())
        {
            foreach (var mine in GetComponents<Collider>()) Physics.IgnoreCollision(theirs, mine, ignore);
            if (Body != null) foreach (var limb in Body.Colliders) if (limb != null) Physics.IgnoreCollision(theirs, limb, ignore);
        }
    }

    // Owner, for the one doing the dragging: dead weight.
    void StepBurden()
    {
        var victim = DragVictim;
        if (victim == null || !(DragPoint is Vector3 limb)) { _pc.Burden = 1f; return; }
        Vector3 pull = Vector3.ProjectOnPlane(limb - TowHand(limb), Vector3.up);
        float taut = Mathf.Clamp01(pull.magnitude / 1.2f);
        // Snagged on something, you hardly get anywhere until it comes loose.
        _pc.Burden = Mathf.Lerp(_haul.Value.Leash ? LeashSpeed : Mathf.Min(LeashSpeed, (victim.Haulers() > 1 ? DragSpeedTwo : DragSpeed) + PerkTable.BackSpeed * Level(Perk.Back)), 0.12f, Mathf.InverseLerp(0.3f, 1f, taut));
        Vector3 back = Vector3.ProjectOnPlane(limb - transform.position, Vector3.up).normalized;
        _drunk.ApplyImpulse(back * ((0.25f + taut) * (0.5f + 1.6f * _drunk.Impaired) * Time.fixedDeltaTime), false);
    }
}
