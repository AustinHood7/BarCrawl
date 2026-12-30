using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The one place a player's input is read. Everything else (movement, camera, combat) asks this
/// component instead of touching Keyboard/Mouse/Gamepad directly, so:
///   • gamepads and remapping work everywhere at once (bindings live in BarCrawlControls.inputactions)
///   • each player owns its own copy of the actions, ready for local/online co-op
///
/// If the GameObject also has a <see cref="PlayerInput"/> component (local split-screen later),
/// its per-player actions are used; otherwise this clones <see cref="actions"/> for itself.
/// In multiplayer, only the locally-owned player should have this enabled.
/// </summary>
public class PlayerInputReader : MonoBehaviour
{
    [Tooltip("Assets/Input/BarCrawlControls.inputactions")]
    [SerializeField] private InputActionAsset actions;
    [Tooltip("Enable the Debug map ([ / ] sobriety) in the editor and development builds.")]
    [SerializeField] private bool enableDebugActions = true;

    [Header("Gamepad Look")]
    [Tooltip("Degrees per second at full right-stick deflection.")]
    [SerializeField] private float stickLookSpeed = 180f;
    [Tooltip("Response curve exponent for the right stick (1 = linear, 2 = fine aim near center).")]
    [SerializeField] private float stickLookExponent = 2f;

    private InputActionAsset _asset;
    private InputAction _move, _look, _sprint, _jump, _rightPunch, _leftPunch, _focusOpponent, _block, _dodge, _shove, _grab, _interact, _ping;
    private InputAction _toggleView, _cursor, _wardrobe;
    private readonly InputAction[] _menu = new InputAction[4];
    private InputAction _soberUp, _soberDown;

#if UNITY_EDITOR
    public bool LabPressed(Key key) => Keyboard.current != null && Keyboard.current[key].wasPressedThisFrame;
#endif

    // ── Movement ──
    public Vector2 Move => MoveOverride ?? Read2(_move);
    public bool SprintPressed => !SprintOverride.HasValue && Pressed(_sprint);
    public bool SprintHeld => SprintOverride ?? IsHeld(_sprint);
    /// <summary>Test hook (editor play tests): when set, replaces the move stick / sprint button.</summary>
    public Vector2? MoveOverride { get; set; }
    public bool? SprintOverride { get; set; }
    /// <summary>Tests: hold Grab.</summary>
    public bool? GrabOverride { get; set; }
    public bool JumpOverride { get; set; }
    public bool JumpPressed
    {
        get
        {
            if (!JumpOverride) return Pressed(_jump);
            JumpOverride = false;
            return true;
        }
    }
    internal bool HoldJumpOverride { get; set; }
    public bool JumpHeld => HoldJumpOverride || IsHeld(_jump);

    /// <summary>Any key, mouse button or gamepad button went down this frame. For the title picture, which is up before there is a player.</summary>
    public static bool AnythingPressed
    {
        get
        {
            if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) return true;
            if (Mouse.current != null && (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame)) return true;
            if (Gamepad.current == null) return false;
            foreach (var c in Gamepad.current.allControls)
                if (c is UnityEngine.InputSystem.Controls.ButtonControl b && !b.synthetic && b.wasPressedThisFrame) return true;
            return false;
        }
    }

    float _navNext;
    Vector2Int _navWas;
    /// <summary>Menus: one step per push of the stick, WASD or D-pad, repeating while held. x right, y down. Ask once a frame.</summary>
    public Vector2Int MenuStep()
    {
        Vector2 v = Move;
        if (Gamepad.current != null) v += Gamepad.current.dpad.ReadValue();
        Vector2Int now = v.magnitude < .55f ? default : Mathf.Abs(v.x) > Mathf.Abs(v.y) ? new Vector2Int(v.x > 0f ? 1 : -1, 0) : new Vector2Int(0, v.y > 0f ? -1 : 1);
        if (now == _navWas && (now == default || Time.unscaledTime < _navNext)) return default;
        _navNext = Time.unscaledTime + (now == _navWas ? .13f : .38f);
        _navWas = now;
        return now;
    }

    // ── Actions (wired up as combat / carry / interaction systems land) ──
    public bool? PunchOverride { get; set; }
    public bool? CoverOverride { get; set; }
    public bool? RightPunchOverride { get; set; }
    /// <summary>Tests: tap a fist button once.</summary>
    public bool LeftTapOverride { get; set; }
    public bool RightTapOverride { get; set; }
    /// <summary>A fist button went down this frame. Tests that only drive the held hand never tap.</summary>
    public bool PunchTapped(bool right)
    {
        bool tapped = right ? RightTapOverride : LeftTapOverride;
        if (right) RightTapOverride = false; else LeftTapOverride = false;
        return tapped || !PunchOverride.HasValue && !RightPunchOverride.HasValue && Pressed(right ? _rightPunch : _leftPunch);
    }
    public bool BlockHeld => CoverOverride ?? IsHeld(_block);
    public bool RightPunchHeld => RightPunchOverride ?? IsHeld(_rightPunch);
    public Vector2? LookDegreesOverride { get; set; }
    public bool FocusOverride { get; set; }
    public bool FocusPressed
    {
        get
        {
            if (!FocusOverride) return Pressed(_focusOpponent);
            FocusOverride = false;
            return true;
        }
    }
    public bool DodgeOverride { get; set; }
    public bool DodgePressed => DodgeOverride || Pressed(_dodge);
#if UNITY_EDITOR
    internal bool OrderPressOverride { get; set; }
    internal bool OrderConfirmPressed => OrderPressOverride || Pressed(_leftPunch);
#else
    internal bool OrderConfirmPressed => Pressed(_leftPunch);
#endif
    public bool PunchHeld => PunchOverride ?? IsHeld(_leftPunch);
    // The existing Menu3 binding doubles as equip/drop outside menus.
#if UNITY_EDITOR || BARCRAWL_SPAWN_CHECK
    internal bool GearTestInput, GearAttackOverride, GearReloadOverride;
    internal bool WeaponReloadPressed => GearReloadOverride || GrabPressed;
    internal bool WeaponControlsActive => GearTestInput || Cursor.lockState == CursorLockMode.Locked;
    internal bool WeaponAttackPressed => GearAttackOverride || PunchPressed;
#else
    internal bool WeaponControlsActive => Cursor.lockState == CursorLockMode.Locked;
    internal bool WeaponReloadPressed => GrabPressed;
    internal bool WeaponAttackPressed => PunchPressed;
#endif
    internal bool WeaponSwapPressed => MenuPressed == 2;
    public bool PunchPressed => !PunchOverride.HasValue && !RightPunchOverride.HasValue && (Pressed(_leftPunch) || Pressed(_rightPunch));
    public bool ShoveOverride { get; set; }
    public bool ShovePressed => ShoveOverride || Pressed(_shove);
    internal bool GrabPressOverride { get; set; }
    public bool GrabPressed => GrabPressOverride || Pressed(_grab);
    public bool GrabHeld => GrabOverride ?? IsHeld(_grab);
#if UNITY_EDITOR || BARCRAWL_SPAWN_CHECK
    internal bool InteractOverride { get; set; }
    internal int MenuOverride { get; set; } = -1;
    public bool InteractPressed => InteractOverride || Pressed(_interact);
    public bool InteractHeld => InteractOverride || IsHeld(_interact);
#else
    public bool InteractPressed => Pressed(_interact);
    public bool InteractHeld => IsHeld(_interact);
#endif
    public bool PingPressed => Pressed(_ping);

    // ── View & UI ──
    /// <summary>Switch first / third person (V, R3).</summary>
    public bool ToggleViewPressed => Pressed(_toggleView);
    /// <summary>Free the mouse cursor for UI (Tab, Select).</summary>
    public bool CursorPressed => Pressed(_cursor);
    /// <summary>Open / close the wardrobe (C, d-pad up).</summary>
    public bool WardrobePressed => Pressed(_wardrobe);
    /// <summary>Menu item 1–4 pressed this frame (keys 1–4, d-pad left/down/right), or -1.</summary>
    public int MenuPressed
    {
        get
        {
#if UNITY_EDITOR || BARCRAWL_SPAWN_CHECK
            if (MenuOverride >= 0) return MenuOverride;
#endif
            for (int i = 0; i < _menu.Length; i++) if (Pressed(_menu[i])) return i;
            return -1;
        }
    }

    // ── Debug ──
    public bool SoberUpPressed => Pressed(_soberUp);
    public bool SoberDownPressed => Pressed(_soberDown);

    /// <summary>True if the last look input came from a gamepad stick (not the mouse).</summary>
    public bool LookFromGamepad => _look != null && _look.activeControl != null && !(_look.activeControl.device is Pointer);

    /// <summary>
    /// Look input this frame in degrees (x = yaw, y = pitch). Mouse delta is already per-frame;
    /// the stick is a rate, so it's scaled by <paramref name="dt"/>.
    /// </summary>
    public Vector2 ReadLookDegrees(float dt, float mouseDegreesPerCount)
    {
        if (LookDegreesOverride.HasValue)
        {
            Vector2 step = LookDegreesOverride.Value;
            LookDegreesOverride = Vector2.zero;
            return step;
        }
        Vector2 v = Read2(_look);
        if (v == Vector2.zero) return Vector2.zero;
        if (!LookFromGamepad) return v * mouseDegreesPerCount;

        float mag = Mathf.Clamp01(v.magnitude);
        return v / Mathf.Max(mag, 1e-4f) * Mathf.Pow(mag, stickLookExponent) * stickLookSpeed * dt;
    }

    void Awake()
    {
        var playerInput = GetComponent<PlayerInput>();
        if (playerInput != null && playerInput.actions != null)
            _asset = playerInput.actions;              // already per-player
        else if (actions != null)
            _asset = Instantiate(actions);             // own copy, so players don't share state
        else
        {
            Debug.LogError("PlayerInputReader: assign the BarCrawlControls input actions asset.", this);
            enabled = false;
            return;
        }

        var player = _asset.FindActionMap("Player", true);
        _move     = player.FindAction("Move", true);
        _look     = player.FindAction("Look", true);
        _sprint   = player.FindAction("Sprint", true);
        _jump     = player.FindAction("Jump", true);
        _rightPunch = player.FindAction("RightPunch", true);
        _focusOpponent = player.FindAction("FocusOpponent", true);
        _dodge = player.FindAction("Dodge", true);
        _block = player.FindAction("Block", true);
        _leftPunch = player.FindAction("LeftPunch", true);
        _shove    = player.FindAction("Shove");
        _grab     = player.FindAction("Grab");
        _interact = player.FindAction("Interact");
        _ping     = player.FindAction("Ping");
        _toggleView = player.FindAction("ToggleView");
        _cursor   = player.FindAction("Cursor");
        _wardrobe = player.FindAction("Wardrobe");
        for (int i = 0; i < _menu.Length; i++) _menu[i] = player.FindAction($"Menu{i + 1}");

        var debug = _asset.FindActionMap("Debug");
        if (debug != null)
        {
            _soberUp   = debug.FindAction("SoberUp");
            _soberDown = debug.FindAction("SoberDown");
        }
    }

    void OnEnable()
    {
        if (_asset == null) return;
        _asset.FindActionMap("Player")?.Enable();
        if (enableDebugActions && (Application.isEditor || Debug.isDebugBuild))
            _asset.FindActionMap("Debug")?.Enable();
    }

    void OnDisable()
    {
        if (_asset != null) _asset.Disable();
    }

    void OnDestroy()
    {
        // Only destroy the clone we made, never a PlayerInput's or the project asset.
        if (_asset != null && _asset != actions && GetComponent<PlayerInput>() == null) Destroy(_asset);
    }

    static Vector2 Read2(InputAction a) => a != null && a.enabled ? a.ReadValue<Vector2>() : Vector2.zero;
    static bool IsHeld(InputAction a) => a != null && a.enabled && a.IsPressed();
    static bool Pressed(InputAction a) => a != null && a.enabled && a.WasPressedThisFrame();
}
