using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

/// <summary>
/// The way into and between sessions. Lives on the NetworkManager object; the look is MenuView (uGUI).
///
///   • The game starts at home: a solo session in your own house, no menu first. The title picture (TitleView) covers the
///     loading and leaves by itself.
///   • From the phone by the front door you open your house to friends or go to theirs. Either way the session restarts
///     behind a short fade. If joining fails, or the host is gone, you're back in your own house with what you had.
///   • The menu only fills the screen when there is no session at all.
///
///   • Host online / Join with code — Unity Relay via Multiplayer Services Sessions. Works across
///     the internet without port forwarding. Needs the project linked to Unity Gaming Services.
///   • LAN host / join by IP — direct Unity Transport connection (same network, or port-forwarded).
///   • Solo — a local host nobody else can join.
///
/// The server approves connections (max 4) and places each player on a free spawn point.
/// </summary>
[RequireComponent(typeof(NetworkManager))]
public class ConnectionMenu : MonoBehaviour
{
    public const int MaxPlayers = 4;

    [SerializeField] private ushort lanPort = 7777;

    /// <summary>Name the local player shows to others.</summary>
    public static string PlayerName { get; private set; } = "Player";

    /// <summary>On the phone: the connection card is up over the house. CrawlHUD opens it and gives it the mouse.</summary>
    public static bool Open { get; set; }

    /// <summary>Join code of the current online session (null for LAN/solo).</summary>
    public static string SessionCode { get; private set; }

    private NetworkManager _nm;
    private ISession _session;
    private string _nameField;
    private string _codeField = "";
    private string _ipField = "127.0.0.1";
    private string _status = "";
    private bool _busy;
    private bool _servicesReady;
    private MenuView _view;
    private bool _wasConnected, _solo;
    private string _lost;
    internal bool Busy => _busy;
    internal string Status => _status;

    void Awake()
    {
        _nm = GetComponent<NetworkManager>();
        _nameField = PlayerPrefs.GetString("PlayerName", "Player" + UnityEngine.Random.Range(10, 99));

        _nm.NetworkConfig.ConnectionApproval = true;
        _nm.ConnectionApprovalCallback = ApproveConnection;
        _nm.OnClientDisconnectCallback += OnClientDisconnect;
    }

    // The game starts at home: a solo session in your own house, on any free port so that two copies fit on one machine.
    void Start()
    {
        Open = false;
        SessionCode = null;
        if (PlayTest.Running) return;
        SaveName();
        if (Application.isBatchMode) StartSolo();
        else WithTitle();
    }

    // The picture has to be on screen before the city gets built, or loading is a black window.
    async void WithTitle()
    {
        _busy = true;
        var title = TitleView.Create();
        try
        {
            for (int i = 0; i < 2; i++) await Awaitable.NextFrameAsync(destroyCancellationToken);
            try { StartSolo(); } finally { _busy = false; }
            for (float until = Time.realtimeSinceStartup + 20f; _nm.IsListening && !Placed && Time.realtimeSinceStartup < until;)
                await Awaitable.NextFrameAsync(destroyCancellationToken);
            if (title) title.SetReady(true);
            if (title && !Placed) title.Leave();   // whatever went wrong is behind it
        }
        catch (OperationCanceledException) { }   // the game is closing
    }

    void OnDestroy()
    {
        if (_nm != null)
        {
            _nm.ConnectionApprovalCallback = null;
            _nm.OnClientDisconnectCallback -= OnClientDisconnect;
        }
        if (_view != null) Destroy(_view.gameObject);
    }

    // ─────────────────────────── server rules ───────────────────────────

    void ApproveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        // The host approves itself too (before ConnectedClientsIds includes it).
        if (_nm.ConnectedClientsIds.Count >= MaxPlayers)
        {
            response.Approved = false;
            response.Reason = "The crawl is full (4 players).";
            return;
        }

        response.Approved = true;
        response.CreatePlayerObject = true;
        if (NightManager.Instance != null)
        {
            Transform sp = NightManager.Instance.ServerClaimSpawnPoint(request.ClientNetworkId);
            if (sp != null)
            {
                response.Position = sp.position;
                response.Rotation = sp.rotation;
            }
        }
    }

    void OnClientDisconnect(ulong clientId)
    {
        // We got kicked / lost the host. Update takes it from here.
        if (!_nm.IsServer && clientId == _nm.LocalClientId)
            _lost = string.IsNullOrEmpty(_nm.DisconnectReason) ? "The host is gone" : _nm.DisconnectReason;
    }

    // ─────────────────────────── actions ───────────────────────────

    async Task EnsureServicesAsync()
    {
        if (_servicesReady) return;
        if (UnityServices.State == ServicesInitializationState.Uninitialized)
        {
            var options = new InitializationOptions();
#if UNITY_EDITOR
            // Multiplayer Play Mode / several editors on one PC would otherwise share one
            // anonymous account and kick each other out of the session.
            options.SetProfile("dev" + UnityEngine.Random.Range(0, 1000000));
#endif
            await UnityServices.InitializeAsync(options);
        }
        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
        _servicesReady = true;
    }

    void HostOnline()
    {
        if (SessionCode != null) { _status = "You're online already. Your code is " + SessionCode; return; }
        Move("Opening your house to friends…", async () =>
        {
            await EnsureServicesAsync();
            NightManager.StartInHouse = true;
            var options = new SessionOptions { MaxPlayers = MaxPlayers, IsPrivate = true }.WithRelayNetwork();
            _session = await MultiplayerService.Instance.CreateSessionAsync(options);
            SessionCode = _session.Code;
        });
    }

    void JoinOnline()
    {
        string code = _codeField.Trim().ToUpperInvariant();
        if (code.Length == 0) { _status = "Enter the host's join code."; return; }
        Move("Off to your friends…", async () =>
        {
            await EnsureServicesAsync();
            _session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
            SessionCode = _session.Code;
        });
    }

    internal void HostLan(ushort? port = null) => Move("Opening your house to friends…", () =>
    {
        Transport.SetConnectionData("127.0.0.1", port ?? lanPort, "0.0.0.0");
        NightManager.StartInHouse = true;
        if (!_nm.StartHost()) throw new Exception("couldn't host (is port " + (port ?? lanPort) + " in use?)");
        return Task.CompletedTask;
    });

    internal void JoinLan(string address, ushort? port = null) => Move("Off to your friends…", () =>
    {
        Transport.SetConnectionData(address, port ?? lanPort);
        if (!_nm.StartClient()) throw new Exception("couldn't start");
        return Task.CompletedTask;
    });

    /// <summary>Back to your own house, alone.</summary>
    internal void Leave() => Move("Back to your own house…", null);

    bool StartSolo()
    {
        Transport.SetConnectionData("127.0.0.1", 0, "127.0.0.1");
        NightManager.StartInHouse = true;
        if (_nm.StartHost()) return _solo = true;
        _status = "Couldn't start.";
        return false;
    }

    // ── from one session to the next ──

    const float FadeSeconds = .35f, JoinSeconds = 12f;

    /// <summary>Fade out, end this session, start the next. Null = your own house, which is also where it ends if the start fails.</summary>
    async void Move(string message, Func<Task> start, float read = 0f)
    {
        if (_busy) return;
        _busy = true;
        Open = false;
        _status = "";
        try
        {
            EnsureView();
            _view.Fade(true, message);
            await Awaitable.WaitForSecondsAsync(FadeSeconds + read, destroyCancellationToken);
            await EndSession();
            string wrong = null;
            if (start != null)
            {
                try { _lost = null; await start(); await Arrived(); }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    wrong = _lost ?? e.Message;
                    Debug.LogWarning("ConnectionMenu: " + wrong);
                    _view.Fade(true, "That didn't work. Back to your own house");
                    await EndSession();
                }
            }
            if ((start == null || wrong != null) && StartSolo()) await Arrived();
            if (wrong != null) { _status = "That didn't work: " + wrong; Open = _nm.IsListening; }
        }
        catch (OperationCanceledException) { return; }   // the game is closing
        catch (Exception e) { Debug.LogWarning("ConnectionMenu: " + e.Message); _status = e.Message; }
        finally
        {
            _busy = false;
            _lost = null;
            _wasConnected = _nm != null && _nm.IsListening;
            if (_view != null) _view.Fade(false);
        }
    }

    async Task EndSession()
    {
        if (_nm.IsServer && NightManager.Instance) NightManager.Instance.ServerKeep();
        _solo = false;
        var session = _session;
        _session = null;
        SessionCode = null;
        if (session != null)
        {
            try { await session.LeaveAsync(); }
            catch (Exception e) { Debug.LogWarning("ConnectionMenu: leaving session failed: " + e.Message); }
        }
        if (_nm.IsListening) _nm.Shutdown();
        for (float t = 0f; t < 5f && (_nm.IsListening || _nm.ShutdownInProgress); t += Time.unscaledDeltaTime) await Awaitable.NextFrameAsync(destroyCancellationToken);
        await Awaitable.NextFrameAsync(destroyCancellationToken);
    }

    // In tonight's city, and wherever the host put us.
    static bool Placed
    {
        get
        {
            var me = NetworkPlayer.Local;
            var night = NightManager.Instance;
            return me && night && night.IsSpawned && night.City && night.City.HasCity && night.City.Seed == night.Night.Seed &&
                   !me.SpawnPending && (!night.InHouse || night.House.Contains(me.transform.position));
        }
    }

    // Connected, with a body, in a city that stands.
    async Task Arrived()
    {
        float limit = Time.realtimeSinceStartup + JoinSeconds;
        while (!_nm.IsConnectedClient)
        {
            if (!_nm.IsListening) throw new Exception("nobody there");
            if (Time.realtimeSinceStartup > limit) throw new Exception("no answer");
            await Awaitable.NextFrameAsync(destroyCancellationToken);
        }
        limit = Time.realtimeSinceStartup + 20f;
        while (!Placed)
        {
            if (!_nm.IsListening) throw new Exception("the host is gone");
            if (Time.realtimeSinceStartup > limit) throw new Exception("couldn't get in");
            await Awaitable.NextFrameAsync(destroyCancellationToken);
        }
        await Awaitable.WaitForSecondsAsync(.3f, destroyCancellationToken);
    }

    UnityTransport Transport => (UnityTransport)_nm.NetworkConfig.NetworkTransport;

    void SaveName()
    {
        string n = string.IsNullOrWhiteSpace(_nameField) ? "Player" : _nameField.Trim();
        if (n.Length > 16) n = n.Substring(0, 16);
        PlayerName = n;
        PlayerPrefs.SetString("PlayerName", n);
    }

    // ─────────────────────────── UI ───────────────────────────

    void EnsureView()
    {
        if (_view != null) return;
        _view = MenuView.Create();
        DontDestroyOnLoad(_view.gameObject);
        _view.NameField.text = _nameField;
        _view.CodeField.text = _codeField;
        _view.IpField.text = _ipField;
        _view.SetLanPort(lanPort);
        _view.HostOnline += () => { if (_busy) return; ReadFields(); SaveName(); HostOnline(); };
        _view.JoinOnline += () => { if (_busy) return; ReadFields(); SaveName(); JoinOnline(); };
        _view.HostLan += () => { if (_busy) return; ReadFields(); SaveName(); HostLan(); };
        _view.JoinLan += () => { if (_busy) return; ReadFields(); SaveName(); JoinLan(_ipField.Trim()); };
        _view.Solo += () => { if (_busy) return; ReadFields(); SaveName(); if (_nm.IsListening) Open = false; else StartSolo(); };
#if UNITY_EDITOR
        _view.Playground += () =>
        {
            if (_busy || FindAnyObjectByType<CombatPlayground>()) return;
            ReadFields();
            SaveName();
            Move("Combat playground…", () =>
            {
                Transport.SetConnectionData("127.0.0.1", 0, "127.0.0.1");
                NightManager.StartInHouse = false;
                if (!_nm.StartHost()) throw new Exception("couldn't start");
                CombatPlayground.AttachToSolo();
                return Task.CompletedTask;
            });
        };
#endif
        _view.Leave += Leave;
        _view.CopyCode += () => { if (SessionCode != null) GUIUtility.systemCopyBuffer = SessionCode; };
    }

    void ReadFields()
    {
        _nameField = _view.NameField.text;
        _codeField = _view.CodeField.text;
        _ipField = _view.IpField.text;
    }

    void Update()
    {
        EnsureView();
        bool connected = _nm.IsListening || _nm.IsClient;
        if (!_busy && !PlayTest.Running)
        {
            if (_wasConnected && !connected) { _wasConnected = false; Move((_lost ?? "The connection is gone") + ". Back to your own house", null, 1.5f); return; }
            _wasConnected = connected;
        }
        _view.ShowMenu(!_busy && (!connected || Open), connected);
        _view.SetBusy(_busy);
        _view.SetStatus(_status);
        if (connected)
        {
            int players = _nm.IsServer ? _nm.ConnectedClientsIds.Count : CountPlayers();
            string role = _solo ? "At home" : _nm.IsHost ? "Host" : _nm.IsServer ? "Server" : _nm.IsConnectedClient ? "Client" : "Connecting…";
            _view.ShowSession(true, SessionCode, role, players, !_solo);
        }
        else
        {
            _view.ShowSession(false, null, "", 0);
            if (_busy) return;
            // The menu needs the mouse (CrawlHUD owns the cursor once a night is running).
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    static int CountPlayers() => FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).Length;
}
