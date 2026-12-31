using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Hiding from what hunts in the blackout (NightManager.Hides.cs has the places, NightManager.Stalker.cs does the looking).
/// Interact gets you in and out; the host says whether there's room. Inside you see out through a gap, nobody sees or bumps
/// into you, and you can hold your breath for a while (Jump). Run out and you gasp. Drunk, sooner or later, you hiccup:
/// that carries further than breathing does.
/// </summary>
public partial class NetworkPlayer
{
    // Host-written: hiding place + 1. Owner-written: is it quiet in there.
    readonly NetworkVariable<int> _hide = new();
    readonly NetworkVariable<bool> _breathHeld = new(writePerm: NetworkVariableWritePermission.Owner);

    public int HideIndex => IsSpawned ? _hide.Value - 1 : -1;
    public bool Hidden => HideIndex >= 0;
    public bool HoldsBreath => IsSpawned && Hidden && _breathHeld.Value;
    /// <summary>Owner: 1 = lungs full.</summary>
    public float Breath { get; private set; } = 1f;
    /// <summary>Owner: out of breath, and it has to come in again before you can hold it.</summary>
    public bool Gasping => Time.time < _gaspUntil;
    /// <summary>Every machine: this player gave themselves away (tests, HUD). True = a hiccup, false = a gasp.</summary>
    internal event Action<bool> GaveAway;
    /// <summary>Seconds you can hold it at this drunkenness; seconds between two hiccups (0 = sober enough not to).</summary>
    public static float BreathFor(float drunk) => Mathf.Lerp(9f, 4.6f, drunk);
    public static float HiccupEvery(float drunk) => drunk < .3f ? 0f : Mathf.Lerp(17f, 6f, Mathf.InverseLerp(.3f, 1f, drunk));
    /// <summary>Tests: seconds to the next hiccup.</summary>
    internal float HiccupIn { set => _hiccupAt = Time.time + value; }

    /// <summary>Holding something that lights them up.</summary>
    public bool LightOn => TorchLit;

    float _gaspUntil, _hiccupAt = -1f, _askedAt = -9f, _nextVeil;
    int _was = -1;

    void TickHide()
    {
        int now = HideIndex;
        if (now != _was) { Veil(now >= 0); if (IsOwner) Tuck(now); _was = now; }
        else if (now >= 0 && Time.time >= _nextVeil) Veil(true);   // whatever they put on or picked up since
        if (!IsOwner || _input == null) return;
        var night = NightManager.Instance;
        if (now < 0)
        {
            Breath = Mathf.MoveTowards(Breath, 1f, Time.deltaTime / 3f);
            if (_input.InteractPressed && Time.time - _askedAt > .3f && CanHide && night.NearbyHide(this, out _) is var near and >= 0) { _askedAt = Time.time; HideRpc(near); }
            return;
        }
        if (night == null || night.CurrentPhase != NightPhase.Run || _input.InteractPressed && Time.time - _askedAt > .3f) { _askedAt = Time.time; ComeOutRpc(); }
        float drunk = _drunk.Drunk;
        bool hold = _input.JumpHeld && !Gasping && Breath > 0f;
        Breath = Mathf.MoveTowards(Breath, hold ? 0f : 1f, Time.deltaTime / (hold ? BreathFor(drunk) : 5f));
        if (hold && Breath <= 0f) { hold = false; _gaspUntil = Time.time + 1.8f; GiveAwayRpc(false); }
        if (_breathHeld.Value != hold) _breathHeld.Value = hold;
        float every = HiccupEvery(drunk);
        if (_hiccupAt < 0f) _hiccupAt = every > 0f ? Time.time + every * UnityEngine.Random.Range(.6f, 1.3f) : -1f;
        else if (Time.time >= _hiccupAt) { _hiccupAt = -1f; GiveAwayRpc(true); }
    }

    /// <summary>Owner: could you get into something right now?</summary>
    public bool CanHide => HandsFree && !Hidden && !Dragging && !_drunk.IsStaggering && NightManager.Instance != null && NightManager.Instance.HidingOpen && HelpTarget == null;

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void HideRpc(int index)
    {
        var night = NightManager.Instance;
        if (night == null || Hidden || KnockedOut || _pc.IsFallen || night.CurrentPhase != NightPhase.Run || night.HideFull(index) || night.NearbyHide(this, out _, 1f) < 0) return;
        if ((night.HidesNow[index].Stand + Vector3.up - transform.position).sqrMagnitude > 16f) return;
        _hide.Value = index + 1;
        night.ServerHidIn(night.HidesNow[index].Kind);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void ComeOutRpc() => ServerUnhide();

    /// <summary>Host: out of there, whether they like it or not.</summary>
    internal void ServerUnhide() { if (IsServer && _hide.Value != 0) _hide.Value = 0; }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Owner)]
    void GiveAwayRpc(bool hiccup)
    {
        if (hiccup) CombatFX.Hiccup(transform.position); else CombatFX.Gasp(transform.position);
        GaveAway?.Invoke(hiccup);
        if (IsServer && NightManager.Instance != null) NightManager.Instance.HeardInside(this);
    }

    // Every machine: nothing to see.
    void Veil(bool on)
    {
        _nextVeil = Time.time + .5f;
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = on;
        foreach (var c in GetComponents<Collider>()) c.enabled = !on;
    }

    Rigidbody _bodyRb;
    Rigidbody _body => _bodyRb != null ? _bodyRb : _bodyRb = GetComponent<Rigidbody>();
    NightManager.HideSpot _inside;

    // Owner: into the thing, eyes at the gap; or back out where you got in.
    void Tuck(int index)
    {
        var night = NightManager.Instance;
        if (index >= 0 && night != null && index < night.HidesNow.Count)
        {
            _inside = night.HidesNow[index];
            _hiccupAt = -1f; _gaspUntil = 0f;
            _pc.Hidden = true;
            Vector3 way = _inside.Stand - _inside.Position; way.y = 0f;
            _pc.Teleport(_inside.Eye - Vector3.up * (_pc.CameraRig != null ? _pc.CameraRig.Eyes : .68f), Quaternion.LookRotation(way));
            _body.isKinematic = true;
            CombatFX.Rustle(_inside.Eye);
            return;
        }
        if (!_pc.Hidden) return;
        _pc.Hidden = false;
        _body.isKinematic = false;
        if (_breathHeld.Value) _breathHeld.Value = false;
        if (night == null || night.CurrentPhase != NightPhase.Run || (transform.position - _inside.Eye).sqrMagnitude > 9f) return;   // already somewhere else
        Vector3 to = _inside.Stand - _inside.Position; to.y = 0f;
        _pc.Teleport(_inside.Stand + Vector3.up * 1.05f, Quaternion.Euler(0f, _pc.CameraRig != null ? _pc.CameraRig.Yaw : Quaternion.LookRotation(to).eulerAngles.y, 0f));
        CombatFX.Rustle(_inside.Stand);
    }
}
