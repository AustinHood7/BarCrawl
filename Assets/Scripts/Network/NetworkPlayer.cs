using System.Collections.Generic;
using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Networked player. Movement is owner-authoritative: each machine simulates its OWN player
/// (PlayerController + DrunkPhysics) and shares the result. NetworkTransform (Owner mode) syncs
/// the body; this component syncs the drunk state everyone else needs to draw it: lean, sobriety,
/// sway phase, stagger, falls, speed. Remote copies feed that into PlayerController/DrunkPhysics'
/// remote mode, so DrunkCharacterAnimator plays the same lean, head loll and falls on every screen.
///
/// Also handles: binding the camera for the local player, player-vs-player bumps, name tags,
/// pings, and owner-side teleports requested by the host.
/// </summary>
[RequireComponent(typeof(PlayerController), typeof(DrunkPhysics))]
public partial class NetworkPlayer : NetworkBehaviour
{
    [Header("Bumps")]
    [Tooltip("Relative speed (m/s) below which bumping into another player does nothing.")]
    [SerializeField] private float bumpThreshold = 1.2f;
    [Tooltip("Balance impulse per m/s of impact above the threshold.")]
    [SerializeField] private float bumpImpulse = 0.45f;

    [Header("Name tag")]
    [SerializeField] private float nameTagHeight = 1.35f;

    [Header("Ping")]
    [SerializeField] private float pingRange = 60f;

    // ── Synced state ──
    public struct DrunkState : INetworkSerializeByMemcpy, IEquatable<DrunkState>
    {
        public Vector2 Lean;          // world XZ, 1 = falling over
        public Vector2 Velocity;      // planar m/s
        public float Sobriety;
        public float SwayPhase;       // radians, wrapped to [0, 2π)
        public float IntendedSpeed;
        public byte Flags, DashPhase, DashYaw, SlidePhase;
        public GuardDirection ExposedSide;
        public PlayerCombat.SwingRead Swing;
        public sbyte HookPitch, HookTwist, HookBank; // whole degrees, packed beside Flags
        public Vector3 OtherFist;
        public Vector3 Fist;          // fists up: the held fist, local to the player root

        public bool Equals(DrunkState o) =>
            SlidePhase == o.SlidePhase && DashPhase == o.DashPhase && DashYaw == o.DashYaw && Lean == o.Lean && Velocity == o.Velocity && Sobriety == o.Sobriety &&
            SwayPhase == o.SwayPhase && IntendedSpeed == o.IntendedSpeed && Flags == o.Flags && Swing == o.Swing && ExposedSide == o.ExposedSide && Fist == o.Fist && OtherFist == o.OtherFist &&
            HookPitch == o.HookPitch && HookTwist == o.HookTwist && HookBank == o.HookBank;
    }

    private const byte FlagFallen = 1, FlagGettingUp = 2, FlagStaggering = 4, FlagGrounded = 8, FlagRagdoll = 16, FlagFists = 32, FlagFistLeft = 64, FlagBothFists = 128;
    private const float TwoPi = Mathf.PI * 2f;

    private readonly NetworkVariable<DrunkState> _state = new(default,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<FixedString32Bytes> _name = new(default,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // Host-authoritative: only the host spends or grants money (NightManager validates every purchase).
    private readonly NetworkVariable<int> _cash = new(0,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    /// <summary>Money left tonight (dollars). Written by the host only.</summary>
    // Look: chosen in the wardrobe, saved locally, written by the owner; every machine dresses the model.
    private readonly NetworkVariable<PlayerAppearance> _appearance = new(default,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private int _applyAppearanceFrame = -1;

    /// <summary>This player's look (valid = false until the owner has sent theirs).</summary>
    public PlayerAppearance Appearance => _appearance.Value;

    /// <summary>The character's dressing component, if the model has one.</summary>
    public IAppearanceTarget AppearanceTarget
    {
        get
        {
            if (_appearanceTarget is UnityEngine.Object o && o != null) return _appearanceTarget;
            _appearanceTarget = GetComponentInChildren<IAppearanceTarget>(true);
            return _appearanceTarget;
        }
    }
    private IAppearanceTarget _appearanceTarget;

    /// <summary>Owner only: change and save this player's look; it syncs to everyone.</summary>
    public void SetAppearance(PlayerAppearance a)
    {
        if (!IsOwner) return;
        a.valid = true;
        a.Save();
        _appearance.Value = a;
        ApplyAppearance();
    }

    void ApplyAppearance()
    {
        var a = _appearance.Value;
        if (!a.valid) return;
        if (_kit.Value.Hat != Loot.None) { a.hat = 0; a.hair = 3; }   // a find on your head: nothing under it but a buzz cut
        DressFor(ref a);
        AppearanceTarget?.Apply(a);
    }

    void OnAppearanceChanged(PlayerAppearance _, PlayerAppearance __) => ApplyAppearance();

    readonly NetworkVariable<DrinkMix> _mix = new(default, NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);
    public DrinkMix Mix => _mix.Value;
    public void ServerSetMix(DrinkMix value)
    {
        if (!IsServer) return;
        _mix.Value = value;
        if (value.Empty && !(CoreMode.On && value.Move != DrinkMove.None))   // Core Mode drinks carry no traits
        {
            _shot.Value = default;
            _reloadAt.Value = 0;
        }
    }

    // Session progression is server-owned. The lifetime record is local and never grants cash.
    readonly NetworkVariable<int> _bank = new();
    public int Bank => _bank.Value;
    public const int WalletCap = 60;
    public int WalletBonus => Mathf.Min(WalletCap, Bank / 150 * 5);

    // How sloshed you were at your front door (Sloshed.Tier + 1, 0 = not home). Decides the pay and what you keep.
    readonly NetworkVariable<byte> _homeTier = new();
    public int HomeTier => _homeTier.Value >= Hauled ? _homeTier.Value - Hauled : _homeTier.Value - 1;
    /// <summary>House powers you'll wake up with. Everyone can read it off the replicated mix and tier.</summary>
    public DrinkMix Tomorrow => HomeTier < 0 ? default : Mix.Morning(Sloshed.Kept(HomeTier));
    DrinkMix _wokeWith;   // host only: survives a city reroll during the briefing
    internal DrinkMix ServerWake()
    {
        if (HomeTier >= 0) { _wokeWith = Tomorrow; _homeTier.Value = 0; }
        return _wokeWith;
    }
    internal void ServerHome(int tier, bool hauled = false) => _homeTier.Value = (byte)(hauled ? Hauled + tier : tier + 1);
    const byte Hauled = 200;   // + tier (always 0 outside Core Mode)
    /// <summary>Dragged through the front door by a friend: paid, but no bonus and no powers (Core Mode: paid in full).</summary>
    public bool HauledHome => _homeTier.Value >= Hauled;
    /// <summary>The night is on: what you woke up with is only yours again if you make it home again.</summary>
    internal void ServerSetOut() { _wokeWith = default; _homeTier.Value = 0; }
    const string BankKey = "BarCrawl.LifetimeEarnings.v1";
    public int LifetimeEarnings { get; private set; }
    // Stable drink and mixer IDs keep discoveries independent from menu and recipe order.
    readonly HashSet<(DrinkType,Mixer)> _recipes = new();
    public bool Discovered(DrinkType drink, Mixer mixer) => _recipes.Contains((drink,mixer));
    static string RecipeKey(DrinkType drink, Mixer mixer) => $"BarCrawl.Recipe.v1.{(byte)drink}.{(byte)mixer}";
    void Discover(DrinkType drink, Mixer mixer)
    {
        if (mixer == Mixer.Plain || !_recipes.Add((drink,mixer))) return;
#if UNITY_EDITOR
        if (SkipProfileSave) return;
#endif
        SaveFile.SetInt(RecipeKey(drink,mixer),1);
    }
#if UNITY_EDITOR
    internal bool SkipProfileSave;
#endif
    internal void ServerBank(int amount)
    {
        if (!IsServer || amount <= 0) return;
        _bank.Value += amount;
        RecordEarningsRpc(amount);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void RecordEarningsRpc(int amount)
    {
        LifetimeEarnings += amount;
#if UNITY_EDITOR
        if (SkipProfileSave) return;
#endif
        SaveFile.SetInt(BankKey,LifetimeEarnings);
    }

    public int Cash
    {
        get => _cash.Value;
        set { if (IsServer) _cash.Value = Mathf.Max(0, value); }
    }

    /// <summary>The player this machine controls (null until spawned).</summary>
    public static NetworkPlayer Local { get; private set; }
    /// <summary>Every spawned player on this machine (local and remote copies).</summary>
    public static readonly List<NetworkPlayer> All = new();
    public static event Action<NetworkPlayer> LocalPlayerSpawned;

    public string DisplayName => _name.Value.ToString();
    public PlayerController Controller => _pc;

    /// <summary>Planar velocity: real for the local player, synced for remote ones.</summary>
    public Vector3 SyncedVelocity
    {
        get
        {
            if (IsOwner || !IsSpawned) return _pc.Velocity;
            Vector2 v = _state.Value.Velocity;
            return new Vector3(v.x, 0f, v.y);
        }
    }

    private PlayerController _pc;
    private DrunkPhysics _drunk;
    private PlayerInputReader _input;

    // Remote smoothing
    private Vector3 _lean;
    private float _phase, _phaseRate, _lastPhaseTime;
    private TMPro.TextMeshPro _tag;

    private DrunkCharacterAnimator _anim;
    private PlayerCombat _combat;
    CombatHud _combatHud;

    void Awake()
    {
        _pc = GetComponent<PlayerController>();
        _drunk = GetComponent<DrunkPhysics>();
        _input = GetComponent<PlayerInputReader>();
        _anim = GetComponent<DrunkCharacterAnimator>();
        _combat = GetComponent<PlayerCombat>();
        if (GetComponent<PlayerGrab>() == null) gameObject.AddComponent<PlayerGrab>();   // physics grabbing (owner-side)
    }

    // ─────────────────────────── actions & hits ───────────────────────────

    void OnLocalActionPlayed(CharacterAction action) => ActionRpc(action);

    /// <summary>Owner → everyone else: play a one-shot (jump, punch, hit reaction).</summary>
    [Rpc(SendTo.NotOwner)]
    void ActionRpc(CharacterAction action)
    {
        if (_anim != null) _anim.PlayAction(action, broadcast: false);
    }

    /// <summary>Attacker → victim's owner: you got hit. The owner applies it to its own simulation.</summary>
    /// <summary>Owner only: a hit detected on this machine (e.g. a traffic car), applied like ReceiveHitRpc.</summary>
    public void ApplyHitLocal(Vector3 impulse, bool heavy, bool hurts = false)
    {
        if (!IsOwner || Hidden) return;
        if (_combat != null) _combat.TakeHit(impulse, heavy, blockable: false, hurts: hurts);   // cars can't be blocked
        else _drunk.ApplyImpulse(impulse);
    }

    // The host confirms NPC contact. Only the victim simulates guard and balance.
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    public void NpcStrikeRpc(int id, Vector3 impulse, GuardDirection incoming, bool heavy, bool crush, RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != Unity.Netcode.NetworkManager.ServerClientId ||
            !IsOwner || _pc == null || _pc.IsFallen) return;
        if (_combat != null)
        {
            _combat.TakeHit(impulse, heavy, true, null, incoming, hurts: true, crush: crush);
            // A perfect block throws their arm away. The host turns that into an opening.
            if (_combat.LastBlock == PlayerCombat.BlockResult.Parried)
                PedestrianNet.ReportHit(id, -impulse, PedHitKind.Parry);
        }
        else _drunk.ApplyImpulse(impulse);
        var body = PedestrianSystem.Instance?.Find(id);
        if (body != null) PedestrianBody.Shoved?.Invoke(body);
    }

    [Rpc(SendTo.Owner)]
    public void ReceiveHitRpc(Vector3 impulse, bool heavy, GuardDirection incoming = GuardDirection.None, RpcParams rpcParams = default)
    {
        if (_combat != null) _combat.TakeHit(impulse, heavy, true, FindByClient(rpcParams.Receive.SenderClientId), incoming);
        else _drunk.ApplyImpulse(impulse);
    }

    /// <summary>Victim → attacker's owner: your hit was blocked (fist bounces) or parried (you reel).
    /// push = flat direction from the victim toward the attacker.</summary>
    [Rpc(SendTo.Owner)]
    public void BlockedRpc(bool parry, Vector3 push)
    {
        if (_combat != null) _combat.OnBlocked(parry, push);
    }

    static NetworkPlayer FindByClient(ulong clientId)
    {
        foreach (var p in All) if (p != null && p.IsSpawned && p.OwnerClientId == clientId) return p;
        return null;
    }

    public override void OnNetworkSpawn()
    {
        if (AppearanceTarget == null) _appearanceTarget = PaintedOutfit.Attach(GetComponentInChildren<Animator>());
        if (!All.Contains(this)) All.Add(this);
        _appearance.OnValueChanged += OnAppearanceChanged;
        _applyAppearanceFrame = Time.frameCount + 1; // again next frame, after the model's own Start
        if (IsOwner && IsServer) { _bank.Value = NightManager.KeptBank; _plungerHome.Value = NightManager.KeptGun; }
        if (IsOwner)
        {
            _appearance.Value = PlayerAppearance.Load();
            Local = this;
            Purse.Open();
            _outfit.Value = Purse.Worn;
            _perks.Value = Purse.Perks;
            OpenLocker();
            LifetimeEarnings = SaveFile.GetInt(BankKey,0);
            foreach (DrinkType drink in Enum.GetValues(typeof(DrinkType)))
                foreach (Mixer mixer in new[]{Mixer.SparkDust,Mixer.Jellybeans})
                    if (SaveFile.HasKey(RecipeKey(drink,mixer))) _recipes.Add((drink,mixer));
            if (_anim != null) _anim.ActionPlayed += OnLocalActionPlayed;
            _name.Value = new FixedString32Bytes(ConnectionMenu.PlayerName);
            _pc.BindCamera(null);
            if (NightManager.Instance != null) NightManager.Instance.OnLocalPlayerSpawned(this);
            if (!Application.isBatchMode && _combat != null) _combatHud = CombatHud.Attach(this);
            LocalPlayerSpawned?.Invoke(this);
        }
        else
        {
            // Someone else simulates this player: we only draw it.
            _pc.enabled = false;
            if (_input != null) _input.enabled = false;
            _drunk.ShowDebugHud = false;
            _state.OnValueChanged += OnRemoteStateChanged;
            _lean = ToWorld(_state.Value.Lean);
            _phase = _state.Value.SwayPhase;
            _lastPhaseTime = Time.time;
            CreateNameTag();
        }
        name = $"Player ({(IsOwner ? "local" : DisplayName)} #{OwnerClientId})";
    }

    public override void OnNetworkDespawn()
    {
        _bat = default;
        _state.OnValueChanged -= OnRemoteStateChanged;
        _appearance.OnValueChanged -= OnAppearanceChanged;
        _pendingSpawn = null;
#if UNITY_EDITOR
        if (testLocker) SaveFile.SetString(lockerKey, "{}");
#endif
        All.Remove(this);
        if (_anim != null) _anim.ActionPlayed -= OnLocalActionPlayed;
        if (Local == this) Local = null;
        if (_combatHud != null) Destroy(_combatHud.gameObject);
    }

    void Update()
    {
        if (!IsSpawned) return;
        if (_applyAppearanceFrame >= 0 && Time.frameCount >= _applyAppearanceFrame) { _applyAppearanceFrame = -1; ApplyAppearance(); }
        if (_pendingSpawn.HasValue) ApplySpawnWhenReady();
        TickHealth();
        TickGear();
        TickGrip();
        TickDrag();
        TickPlunger();
        TickKit();
        TickWares();
        TickPerks();
        TickBurp();
        TickEyes();
        TickHide();
        if (FireInFlight) DrawFireball();
        if (IsOwner) OwnerUpdate();
        else RemoteUpdate();
    }

    // ─────────────────────────── owner ───────────────────────────

    void OwnerUpdate()
    {
        Vector3 v = _pc.Velocity;
        Vector3 lean = _drunk.LeanWorld;
        byte flags = 0;
        if (_pc.IsFallen) flags |= FlagFallen;
        if (_pc.IsGettingUp) flags |= FlagGettingUp;
        if (_drunk.IsStaggering) flags |= FlagStaggering;
        if (_pc.IsGrounded) flags |= FlagGrounded;
        if (_pc.IsFallen && _pc.FallRagdolls) flags |= FlagRagdoll;
        bool fist = _combat != null && _combat.FistActive;
        if (fist) flags |= FlagFists;
        if (fist && _combat.BothUp) flags |= FlagBothFists;
        if (fist && !_combat.FistRight) flags |= FlagFistLeft;

        // Only actually sent at the network tick rate, and only when it changed.
        Vector3 pose = fist ? _combat.HookPose : Vector3.zero;
        _state.Value = new DrunkState
        {
            Lean = new Vector2(lean.x, lean.z),
            Velocity = new Vector2(v.x, v.z),
            Sobriety = _drunk.Sobriety,
            SwayPhase = Mathf.Repeat(_drunk.SwayPhase, TwoPi),
            IntendedSpeed = _pc.IntendedSpeed,
            Flags = flags,
            DashPhase = (byte)Mathf.RoundToInt(_pc.DashPhase * 255),
            SlidePhase = (byte)Mathf.RoundToInt(_pc.SlidePhase * 255),
            DashYaw = _pc.Dashing ? (byte)Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(_pc.DashDirection.x,
                _pc.DashDirection.z) * Mathf.Rad2Deg, 360) * (255f / 360)) : (byte)0,
            Swing = _combat != null ? _combat.ReadSwing : PlayerCombat.SwingRead.None,
            ExposedSide = fist ? _combat.ExposedSide : GuardDirection.None,
            HookPitch = (sbyte)Mathf.RoundToInt(pose.x),
            HookTwist = (sbyte)Mathf.RoundToInt(pose.y),
            HookBank = (sbyte)Mathf.RoundToInt(pose.z),
            OtherFist = fist && _combat.BothUp ? transform.InverseTransformPoint(_combat.OtherFistWorld) : Vector3.zero,
            Fist = fist ? transform.InverseTransformPoint(_combat.FistWorld) : Vector3.zero,
        };

        if (_input != null && _input.PingPressed) TryPing();
    }

    void TryPing()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        // Ignore our own body.
        RaycastHit[] hits = Physics.RaycastAll(ray, pingRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        Vector3 point = ray.GetPoint(15f);
        foreach (var h in hits)
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.distance < best) { best = h.distance; point = h.point; }
        }
        PingRpc(point);
    }

    [Rpc(SendTo.Everyone)]
    void PingRpc(Vector3 point)
    {
        PingMarker.Spawn(point, PlayerColor(OwnerClientId), DisplayName);
        // Pointing something out means shouting about it.
        if (IsServer && NightManager.Instance != null) { if (Hidden) NightManager.Instance.HeardInside(this); else NightManager.Instance.Racket(transform.position, 24f); }
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    internal void BadCanRpc()
    {
        _drunk.ForceFall(-transform.forward,true);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    internal void EatStreetFoodRpc()
    {
        _drunk.SetSobriety(_drunk.Sobriety + .2f);
        _drunk.ResetBalance();
    }

    /// <summary>Host → owner: start the night at this sobriety.</summary>
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    public void SetSobrietyRpc(float sobriety)
    {
        _drunk.SetSobriety(sobriety);
    }

    /// <summary>Host → owner: you had a drink. Get drunker (negative = sober up), and wobble as it goes down.</summary>
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    public void DrinkRpc(DrinkType drink, Mixer mixer)
    {
        Discover(drink,mixer);
        var info = Drinks.Get(drink);
        float strength = info.Strength;
        _drunk.SetSobriety(_drunk.Sobriety - strength);
        if (strength <= 0f) return; // water: no wobble
        if (Level(Perk.Burp) > 0) _burpAt = Time.time + 1.1f;
        Vector2 dir = UnityEngine.Random.insideUnitCircle.normalized;
        _drunk.ApplyImpulse(new Vector3(dir.x, 0f, dir.y) * Mathf.Lerp(0.8f, 2f, Mathf.Clamp01(strength / 0.2f)));
    }

    (Vector3 position, Quaternion rotation, int seed)? _pendingSpawn;

    /// <summary>Host → owner: move to a spawn point (owner-authoritative, so the owner does it).</summary>
    [Rpc(SendTo.Owner)]
    public void TeleportRpc(Vector3 position, Quaternion rotation, int seed)
    {
        // An RPC can precede the replicated night. Never resolve a new spawn
        // against the old city's collision geometry. Latest reroll wins.
        _pendingSpawn = (position, rotation, seed);
        ApplySpawnWhenReady();
    }

    /// <summary>Owner: told where to stand, but that city isn't up here yet.</summary>
    internal bool SpawnPending => _pendingSpawn.HasValue;

    void ApplySpawnWhenReady()
    {
        var spawn = _pendingSpawn.Value;
        var city = NightManager.Instance ? NightManager.Instance.City : null;
        if (spawn.seed != 0 && (!city || !city.HasCity || city.Seed != spawn.seed)) return;
        _pendingSpawn = null;
        if (NightManager.Instance && NightManager.Instance.HasHouse) _pc.StandUp();
        _pc.Teleport(spawn.position, spawn.rotation);
        // Snap replicas as well. Interpolating the previous city's position
        // across the sidewalk can physically sweep a teammate out of a slot.
        var sync = GetComponent<Unity.Netcode.Components.NetworkTransform>();
        if (sync && sync.CanCommitToTransform)
            sync.Teleport(spawn.position, spawn.rotation, transform.localScale);
    }

    // ─────────────────────────── remote ───────────────────────────

    void OnRemoteStateChanged(DrunkState previous, DrunkState current)
    {
        // Estimate how fast the owner's sway phase advances, so we can run it smoothly between updates.
        float now = Time.time;
        float elapsed = now - _lastPhaseTime;
        if (elapsed > 0.001f && elapsed < 0.5f)
        {
            float delta = Mathf.Repeat(current.SwayPhase - previous.SwayPhase, TwoPi);
            if (delta > Mathf.PI) delta = 0f; // wrapped backwards / reset: ignore
            _phaseRate = Mathf.Lerp(_phaseRate, delta / elapsed, 0.5f);
        }
        _lastPhaseTime = now;
    }

    /// <summary>Fist up / swinging (fists up or a punch): every machine reaches the arm to <see cref="FistWorld"/> (GrabHandIK).</summary>
    public bool FistUp => IsSpawned && (IsOwner ? _combat != null && _combat.FistActive : (_state.Value.Flags & FlagFists) != 0);
    /// <summary>The fist's world position (owner: simulated; remote: synced, smoothed).</summary>
    public Vector3 FistWorld => IsOwner ? (_combat != null ? _combat.FistWorld : transform.position) : transform.TransformPoint(_remoteFist);
    /// <summary>The fist is the right hand (else the left).</summary>
    public PlayerCombat.SwingRead ReadSwing => IsServer && Gear.Kind == WeaponKind.Bat ? BatRead :
        IsOwner && _combat != null ? _combat.ReadSwing : _state.Value.Swing;
    public GuardDirection ExposedSide => !FistUp ? GuardDirection.None :
        IsOwner ? _combat.ExposedSide : _state.Value.ExposedSide;
    public bool FistRightHand => IsOwner ? _combat == null || _combat.FistRight : (_state.Value.Flags & FlagFistLeft) == 0;
    public Vector3 HookPose => IsOwner ? _combat.HookPose :
        new Vector3(_state.Value.HookPitch, _state.Value.HookTwist, _state.Value.HookBank);
    public bool BothFistsUp => IsOwner ? _combat != null && _combat.BothUp : (_state.Value.Flags & FlagBothFists) != 0;
    public Vector3 OffHandGuard => IsOwner ? _combat.OtherFistWorld :
        transform.TransformPoint(_remoteOtherFist);
    private bool _remoteRight;
    private Vector3 _remoteFist, _remoteOtherFist;

    void RemoteUpdate()
    {
        Vector3 f = _state.Value.Fist;
        bool sameHand = _remoteRight == FistRightHand;
        _remoteRight = FistRightHand;
        var other = _state.Value.OtherFist;
        _remoteOtherFist = sameHand && BothFistsUp && _remoteOtherFist != Vector3.zero
            ? Vector3.Lerp(_remoteOtherFist, other, 1f - Mathf.Exp(-Time.deltaTime * 20f)) : other;
        _remoteFist = sameHand && (_state.Value.Flags & FlagFists) != 0 && _remoteFist != Vector3.zero ? Vector3.Lerp(_remoteFist, f, 1f - Mathf.Exp(-Time.deltaTime * 20f)) : f;
        float dt = Time.deltaTime;
        DrunkState s = _state.Value;

        _lean = Vector3.Lerp(_lean, ToWorld(s.Lean), 1f - Mathf.Exp(-15f * dt));

        _phase += _phaseRate * dt;
        float err = Mathf.DeltaAngle(_phase * Mathf.Rad2Deg, s.SwayPhase * Mathf.Rad2Deg) * Mathf.Deg2Rad;
        _phase = Mathf.Repeat(_phase + err * Mathf.Clamp01(6f * dt), TwoPi);

        bool fallen = (s.Flags & FlagFallen) != 0;
        _drunk.ApplyRemoteState(_lean, s.Sobriety, (s.Flags & FlagStaggering) != 0, _phase);
        _pc.ApplyRemoteState(fallen, (s.Flags & FlagGettingUp) != 0, s.IntendedSpeed,
                             new Vector3(s.Velocity.x, 0f, s.Velocity.y), (s.Flags & FlagGrounded) != 0, (s.Flags & FlagRagdoll) != 0,
                             s.DashPhase / 255f, Quaternion.Euler(0, s.DashYaw * (360f / 255), 0) * Vector3.forward, s.SlidePhase / 255f);

        UpdateNameTag();
    }

    static Vector3 ToWorld(Vector2 v) => new Vector3(v.x, 0f, v.y);

    // ─────────────────────────── bumps ───────────────────────────

    void OnCollisionEnter(Collision collision)
    {
        // Each machine handles bumps for its own player only; the other player does the same on theirs.
        if (!IsSpawned || !IsOwner || _pc.IsFallen) return;
        var other = collision.rigidbody != null ? collision.rigidbody.GetComponent<NetworkPlayer>() : null;
        if (other == null) return;

        Vector3 mine = _pc.Velocity, theirs = other.SyncedVelocity;
        mine.y = theirs.y = 0f;
        float impact = (theirs - mine).magnitude;
        if (impact < bumpThreshold) return;

        Vector3 away = transform.position - other.transform.position;
        away.y = 0f;
        if (away.sqrMagnitude < 1e-4f) away = -transform.forward;
        away.Normalize();

        // Whoever was moving faster into the collision knocks the other one more.
        float theirShare = theirs.magnitude / (theirs.magnitude + mine.magnitude + 0.01f);
        float strength = (impact - bumpThreshold) * bumpImpulse * Mathf.Lerp(0.4f, 1.2f, theirShare);
        // The victim uses the same replicated dash and velocity as the visible collision.
        if (theirShare > .5f && other.Controller.Dashing && other._drunk.Combo(Trait.Fearless,Trait.Wobbly))
            strength *= 1.65f;
        else if (theirShare > .5f && theirs.magnitude > other.Controller.SprintSpeed &&
                 other._drunk.Combo(Trait.Fearless,Trait.Wired))
            strength *= 1.35f;
        _drunk.ApplyImpulse(away * strength);
    }

    // ─────────────────────────── name tag ───────────────────────────

    internal Renderer NameTag => _tag != null ? _tag.renderer : null;

    void CreateNameTag()
    {
        var go = new GameObject("NameTag");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = Vector3.up * nameTagHeight;
        _tag = go.AddComponent<TMPro.TextMeshPro>();
        _tag.alignment = TMPro.TextAlignmentOptions.Center;
        _tag.fontSize = 2.2f;
        _tag.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        _tag.color = PlayerColor(OwnerClientId);
        _tag.outlineWidth = 0.2f;
        _tag.outlineColor = new Color32(0, 0, 0, 200);
        _tag.rectTransform.sizeDelta = new Vector2(4f, 1f);
    }

    void UpdateNameTag()
    {
        if (_tag == null) return;
        string n = DisplayName;
        if (_tag.text != n) _tag.text = n;
        Camera cam = Camera.main;
        if (cam != null)
        {
            // Billboard: face the camera, stay upright.
            Vector3 toCam = _tag.transform.position - cam.transform.position;
            if (toCam.sqrMagnitude > 0.01f) _tag.transform.rotation = Quaternion.LookRotation(toCam, Vector3.up);
        }
    }

    /// <summary>A distinct colour per player slot (tags, pings).</summary>
    public static Color PlayerColor(ulong clientId)
    {
        Color[] palette =
        {
            new Color(1f, 0.35f, 0.7f),  // pink
            new Color(0.3f, 0.9f, 1f),   // cyan
            new Color(1f, 0.8f, 0.25f),  // amber
            new Color(0.55f, 1f, 0.4f),  // lime
        };
        return palette[(int)(clientId % (ulong)palette.Length)];
    }
}
