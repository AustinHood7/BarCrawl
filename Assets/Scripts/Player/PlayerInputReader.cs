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
    private InputAction _move, _look, _sprint, _jump, _rightPunch, _leftPunch, _focusOpponent, _dodge, _shove, _grab, _interact, _ping;
    private InputAction _toggleView, _cursor, _wardrobe;
    private readonly InputAction[] _menu = new InputAction[4];
    private InputAction _soberUp, _soberDown;

#if UNITY_EDITOR
    public bool LabPressed(Key key) => Keyboard.current != null && Keyboard.current[key].wasPressedThisFrame;
#endif

    // ── Movement ──
    public Vector2 Move => MoveOverride ?? Read2(_move);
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
    public bool JumpHeld => IsHeld(_jump);

    // ── Actions (wired up as combat / carry / interaction systems land) ──
    public bool? PunchOverride { get; set; }
    public bool? CoverOverride { get; set; }
    public bool? RightPunchOverride { get; set; }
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
    internal bool OrderConfirmPressed => Pressed(_leftPunch);
    public bool PunchHeld => PunchOverride ?? IsHeld(_leftPunch);
    public bool PunchPressed => !PunchOverride.HasValue && !RightPunchOverride.HasValue && (Pressed(_leftPunch) || Pressed(_rightPunch));
    public bool ShoveOverride { get; set; }
    public bool ShovePressed => ShoveOverride || Pressed(_shove);
    public bool GrabPressed => Pressed(_grab);
    public bool GrabHeld => GrabOverride ?? IsHeld(_grab);
    public bool InteractPressed => Pressed(_interact);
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
