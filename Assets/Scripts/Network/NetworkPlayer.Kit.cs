using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Core Mode: what you carry. One thing in your hands (Q / LB uses it), one in your pocket (3 / d-pad right swaps them) and
/// maybe something on your head. The host owns all of it and rules on every use, so late joiners see the same gear. Knocked
/// out you drop everything that isn't the crew's yet, for whoever picks it up. Miss the sunrise and it's gone.
///   camera: a flash in front of you. The statue freezes, strangers stagger, friends who look see nothing for a while.
///   leash:  clips onto a friend. Out cold they come along at a jog and leave your hands free, awake they get yanked.
/// Blinding and yanking happen on the friend's own machine. Searching is timed by the searcher (<see cref="SearchProgress"/>).
/// </summary>
public partial class NetworkPlayer
{
    public struct Pack : INetworkSerializeByMemcpy, IEquatable<Pack>
    {
        public Loot Hand, Pocket, Hat;
        public bool NewHat;   // found tonight: only the crew's once it's home
        public byte HandLeft, PocketLeft;   // how often it still works (0 = for ever)
        public bool Equals(Pack o) => Hand == o.Hand && Pocket == o.Pocket && Hat == o.Hat && NewHat == o.NewHat && HandLeft == o.HandLeft && PocketLeft == o.PocketLeft;
        public bool Has(Loot item) => Hand == item || Pocket == item || Hat == item;
    }

    public const float FlashRange = 12f, FlashCooldown = 7f, BlindSeconds = 2.6f;
    const float FlashCone = .8f, ClipRange = 4.5f, LeashLength = 4f, LeashSeconds = 14f, YankCooldown = 1.6f;

    readonly NetworkVariable<Pack> _kit = new();
    readonly NetworkVariable<double> _flashAt = new();
    readonly NetworkVariable<ulong> _leashed = new();   // client id + 1, 0 = nobody
    float _leashUntil, _yankAt;   // host

    public Pack Kit => _kit.Value;
    /// <summary>The statue leaves you alone.</summary>
    public bool Disguised => _kit.Value.Hat == Loot.StatueHead;
    public float FlashWait => IsSpawned ? Mathf.Max(0f, (float)(_flashAt.Value - NetworkManager.ServerTime.Time)) : 0f;
    /// <summary>The friend on the other end of the leash (awake ones only, a limp one is <see cref="DragVictim"/>).</summary>
    public NetworkPlayer Leashed => IsSpawned && _leashed.Value != 0 ? FindByClient(_leashed.Value - 1) : null;

    // ── host ──

    /// <summary>Host: hands first, then the pocket. A hat goes straight on.</summary>
    internal bool ServerTake(Loot item, byte left = 0)
    {
        if (left == 0) left = LootTable.Uses(item);
        if (!IsServer || item == Loot.None) return false;
        var k = _kit.Value;
        if (LootTable.Get(item).Worn)
        {
            if (k.Hat != Loot.None && k.NewHat) NightManager.Instance.ServerDropLoot(k.Hat, transform.position);
            k.Hat = item;
            k.NewHat = !NightManager.Instance.HouseNow.HasFound(item);
        }
        else if (k.Hand == Loot.None && !(CoreMode.On && Armed)) { k.Hand = item; k.HandLeft = left; }   // a bat is a handful
        else if (k.Pocket == Loot.None) { k.Pocket = item; k.PocketLeft = left; }
        else return false;
        _kit.Value = k;
        return true;
    }

    internal bool ServerPutDown(Loot item)
    {
        var k = _kit.Value;
        if (k.Hand == item) { k.Hand = k.Pocket; k.HandLeft = k.PocketLeft; k.Pocket = Loot.None; k.PocketLeft = 0; }
        else if (k.Pocket == item) { k.Pocket = Loot.None; k.PocketLeft = 0; }
        else return false;
        _kit.Value = k;
        return true;
    }

    internal void ServerWear(Loot hat) { var k = _kit.Value; k.Hat = hat; k.NewHat = false; _kit.Value = k; }
    internal void ServerKeepHat() { var k = _kit.Value; k.NewHat = false; _kit.Value = k; }

    /// <summary>Host: the night or the crawl went wrong with it on you.</summary>
    internal void ServerLoseKit()
    {
        if (!IsServer) return;
        var k = _kit.Value;
        k.Hand = k.Pocket = Loot.None;
        k.HandLeft = k.PocketLeft = 0;
        if (k.NewHat) { k.Hat = Loot.None; k.NewHat = false; }
        _kit.Value = k;
        _leashed.Value = 0;
    }

    // Host: knocked out. It rolls out of your pockets.
    void ServerSpillKit()
    {
        var night = NightManager.Instance;
        if (night == null || !night.Core || night.CurrentPhase != NightPhase.Run) return;
        var k = _kit.Value;
        night.ServerDropLoot(k.Hand, transform.position, k.HandLeft);
        night.ServerDropLoot(k.Pocket, transform.position, k.PocketLeft);
        if (k.NewHat) night.ServerDropLoot(k.Hat, transform.position);
        ServerLoseKit();
    }

    // ── owner ──

    bool _kitHeld;
    int _searching = -1;
    float _searched, _rustled;
    /// <summary>Owner: how far through somebody's rubbish you are (0..1).</summary>
    public float SearchProgress { get; private set; }

    bool HandsFree => CoreMode.On && !KnockedOut && !_pc.IsFallen && !_pc.IsGettingUp && !_pc.InputBlocked;

    void TickKit()
    {
        if ((_kit.Value.Hand != Loot.None || _kit.Value.Pocket != Loot.None || _kit.Value.Hat != Loot.None || _leashed.Value != 0 || Has(BarGood.Mask)) && _kitView == null) _kitView = KitView.Attach(this);
        if (_kit.Value.Hat != _dressedHat) { _dressedHat = _kit.Value.Hat; ApplyAppearance(); }
        if (IsServer) TickLeash();
        if (!IsOwner || _input == null) return;
        bool held = _input.BlockHeld, pressed = held && !_kitHeld;
        _kitHeld = held;
        if (pressed && HandsFree && Camera.main != null)
            switch (_kit.Value.Hand)
            {
                case Loot.Plunger: if (CanPlunge) Plunge(_drunk.SwayAim(ViewAim(Camera.main, PlungeRange), 9f)); break;
                case Loot.Camera: if (FlashWait <= 0f) FlashRpc(Camera.main.transform.forward); break;
                case Loot.Leash: UseLeash(); break;
                default: if (FindWait <= 0f && !UseBarTool(_kit.Value.Hand)) UseFind(_kit.Value.Hand); break;
            }
        if (HandsFree && _input.WeaponSwapPressed && !Armed && (_kit.Value.Hand != Loot.None || _kit.Value.Pocket != Loot.None)) SwapKitRpc();
        TickSearch();
        TickDog();
    }

    KitView _kitView;
    Loot _dressedHat;

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void SwapKitRpc()
    {
        if (Armed) return;
        var k = _kit.Value;
        (k.Hand, k.Pocket) = (k.Pocket, k.Hand);
        (k.HandLeft, k.PocketLeft) = (k.PocketLeft, k.HandLeft);
        _kit.Value = k;
    }

    void TickSearch()
    {
        var night = NightManager.Instance;
        NightManager.LootSpot spot = default;
        int at = night != null && HandsFree && HelpTarget == null && !Dragging && _input.InteractHeld && !_drunk.IsStaggering ? night.NearbyLoot(this, out spot) : -1;
        if (at < 0 || at != _searching) { _searched = _rustled = 0f; _searching = at; SearchProgress = 0f; if (at < 0) return; }
        float need = spot.Kind == LootKind.Sack ? NightManager.SackSeconds : NightManager.SearchSeconds;
        bool done = _searched >= need;
        _searched += Time.deltaTime;
        SearchProgress = Mathf.Clamp01(_searched / need);
        if (spot.Kind != LootKind.Sack && !done && !Wears(Ware.Slippers) && _searched >= _rustled) { _rustled = _searched + .75f; RustleRpc(spot.Position); }
        if (!done && _searched >= need) night.RequestSearch(at);
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Owner)]
    void RustleRpc(Vector3 at)
    {
        CombatFX.Rustle(at);
        if (IsServer && NightManager.Instance != null && (at - transform.position).sqrMagnitude < 16f) NightManager.Instance.HearNoise(at);
    }

    // ── camera ──

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void FlashRpc(Vector3 aim)
    {
        if (!CoreMode.On || _kit.Value.Hand != Loot.Camera || FlashWait > .1f || KnockedOut || _pc.IsFallen || !float.IsFinite(aim.sqrMagnitude) || aim.sqrMagnitude < .5f) return;
        aim.Normalize();
        _flashAt.Value = NetworkManager.ServerTime.Time + FlashCooldown;
        FlashedRpc(aim);
        Vector3 from = ShotOrigin;
        var night = NightManager.Instance;
        if (night != null) { night.FlashHunter(from, aim); night.FlashSkins(from, aim, OwnerClientId); }
        foreach (var p in All)
            if (p != null && p != this && !p._pc.IsFallen && Lit(from, aim, p.transform.position + Vector3.up * .6f)) p.BlindedRpc(from);
        var crowd = PedestrianSystem.Instance;
        if (crowd == null || PedestrianNet.Instance == null) return;
        foreach (var b in crowd.Bodies)
            if (b != null && b.isActiveAndEnabled && Lit(from, aim, b.transform.position + Vector3.up * 1.6f)) PedestrianNet.Instance.Dazzle(b, this);
    }

    /// <summary>In the beam, with nothing solid in between.</summary>
    internal static bool Lit(Vector3 from, Vector3 aim, Vector3 at)
    {
        Vector3 to = at - from;
        float far = to.magnitude;
        if (far > FlashRange || far > .3f && Vector3.Dot(to / far, aim) < FlashCone) return false;
        return Clear(from, at);
    }

    /// <summary>Nothing but people and loose things between two points.</summary>
    internal static bool Clear(Vector3 from, Vector3 at)
    {
        Vector3 to = at - from;
        foreach (var h in Physics.RaycastAll(from, to.normalized, to.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (!Pullable(h.collider) && !h.collider.CompareTag("Player") && h.collider.GetComponentInParent<HunterView>() == null && h.collider.GetComponentInParent<SkinSuitView>() == null) return false;
        return true;
    }

    /// <summary>Every machine: a flash went off here (tests).</summary>
    internal event Action Flashed;

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void FlashedRpc(Vector3 aim)
    {
        _plungePoint = ShotOrigin + aim * 6f;
        _plungeShown = Time.time + .7f;
        if (_kitView == null) _kitView = KitView.Attach(this);
        _kitView.Flash(ShotOrigin + aim * .5f, aim);
        CombatFX.Shutter(ShotOrigin);
        Flashed?.Invoke();
    }

    float _blindUntil;
    /// <summary>Owner: 1 = white, 0 = you can see again.</summary>
    public float Blinded => Mathf.Clamp01((_blindUntil - Time.time) / (BlindSeconds * .55f));

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void BlindedRpc(Vector3 from)
    {
        // Looking the other way saves most of it.
        var eyes = Camera.main != null ? Camera.main.transform : transform;
        bool facing = Vector3.Dot(eyes.forward, (from - eyes.position).normalized) > .1f;
        _blindUntil = Mathf.Max(_blindUntil, Time.time + BlindSeconds * (facing ? 1f : .3f));
        if (facing) _drunk.ApplyImpulse(Vector3.ProjectOnPlane(transform.position - from, Vector3.up).normalized * 2.4f, false);
    }

    // ── leash ──

    void UseLeash()
    {
        if (Dragging) { DropDragRpc(); return; }
        if (Leashed != null) { YankRpc(); return; }
        if (HelpTarget != null) { ClipRpc(HelpTarget.OwnerClientId, (byte)HelpTarget.NearestLimb(transform.position)); return; }
        NetworkPlayer pick = null;
        float best = .8f;
        Vector3 eye = Camera.main.transform.position, view = Camera.main.transform.forward;
        foreach (var p in All)
        {
            if (p == null || p == this || p.KnockedOut || (p.transform.position - transform.position).sqrMagnitude > ClipRange * ClipRange) continue;
            float d = Vector3.Dot((p.transform.position + Vector3.up * .3f - eye).normalized, view);
            if (d > best) { best = d; pick = p; }
        }
        if (pick != null) ClipRpc(pick.OwnerClientId, 0);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void ClipRpc(ulong friend, byte limb)
    {
        var p = FindByClient(friend);
        if (!CoreMode.On || _kit.Value.Hand != Loot.Leash || p == null || p == this || KnockedOut || _pc.IsFallen || Dragging || limb >= CharacterRagdoll.Limbs ||
            (p.transform.position - transform.position).sqrMagnitude > (ClipRange + 1f) * (ClipRange + 1f)) return;
        if (p._knockedOut.Value)
        {
            if (!p.LimbTaken(limb) && p.Haulers() < 2) _haul.Value = new Haul { Client = friend, Limb = limb, On = true, Leash = true };
            return;
        }
        _leashed.Value = friend + 1;
        _leashUntil = Time.time + LeashSeconds;
        ClickedRpc();
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void ClickedRpc() => CombatFX.Shutter(transform.position, 1.9f);

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void YankRpc()
    {
        var p = Leashed;
        if (p == null || Time.time < _yankAt || KnockedOut || _pc.IsFallen) return;
        _yankAt = Time.time + YankCooldown;
        p.JerkedRpc(Vector3.ProjectOnPlane(transform.position - p.transform.position, Vector3.up));
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void JerkedRpc(Vector3 way)
    {
        if (_pc.IsFallen) return;
        float far = Mathf.Max(0f, way.magnitude - 1.2f);
        _pc.StepIn(way.normalized, far, Mathf.Clamp(far / 7f, .15f, .6f));
        _drunk.ApplyImpulse(way.normalized * Mathf.Lerp(3f, 6.5f, _drunk.Impaired));   // sober you stumble, drunk you go over
    }

    // Host.
    void TickLeash()
    {
        if (_leashed.Value == 0) return;
        var p = Leashed;
        var night = NightManager.Instance;
        if (p == null || Time.time > _leashUntil || _kit.Value.Hand != Loot.Leash || KnockedOut || _pc.IsFallen || p._knockedOut.Value || night == null || night.IsHome(p.OwnerClientId) ||
            (p.transform.position - transform.position).sqrMagnitude > 121f) _leashed.Value = 0;
    }

    // Owner of the one on the leash, every physics step: you can go where you like, within four metres.
    void StepLeash()
    {
        if (_pc.IsFallen) return;
        foreach (var p in All)
        {
            if (p == null || p == this || p.Leashed != this) continue;
            Vector3 to = Vector3.ProjectOnPlane(p.transform.position - transform.position, Vector3.up);
            float over = to.magnitude - LeashLength;
            if (over <= 0f) continue;
            _drunk.ApplyImpulse(to.normalized * (Mathf.Min(over, 2f) * 5f * Time.fixedDeltaTime), false);
            if (over > .4f) _pc.StepIn(to.normalized, over, Mathf.Clamp(over / 5f, .08f, .3f));
        }
    }
}
