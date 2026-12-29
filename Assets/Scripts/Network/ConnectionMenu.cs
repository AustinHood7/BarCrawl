using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

/// <summary>
/// Connection screen + session plumbing. Lives on the NetworkManager object; the look is MenuView (uGUI).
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
        if (!PlayTest.Running) PlaySolo();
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
        // We got kicked / lost the host.
        if (!_nm.IsServer && clientId == _nm.LocalClientId)
        {
            _status = string.IsNullOrEmpty(_nm.DisconnectReason) ? "Disconnected." : _nm.DisconnectReason;
            SessionCode = null;
            _session = null;
        }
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

    async void HostOnline()
    {
        await Run("Creating online crawl…", async () =>
        {
            await EnsureServicesAsync();
            NightManager.StartInHouse = true;
            var options = new SessionOptions { MaxPlayers = MaxPlayers, IsPrivate = true }.WithRelayNetwork();
            _session = await MultiplayerService.Instance.CreateSessionAsync(options);
            SessionCode = _session.Code;
        });
    }

    async void JoinOnline()
    {
        string code = _codeField.Trim().ToUpperInvariant();
        if (code.Length == 0) { _status = "Enter the host's join code."; return; }
        await Run("Joining " + code + "…", async () =>
        {
            await EnsureServicesAsync();
            _session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
            SessionCode = _session.Code;
        });
    }

    void HostLan()
    {
        Transport.SetConnectionData("127.0.0.1", lanPort, "0.0.0.0");
        NightManager.StartInHouse = true;
        if (!_nm.StartHost()) _status = "Couldn't host (is port " + lanPort + " in use?).";
    }

    void JoinLan()
    {
        Transport.SetConnectionData(_ipField.Trim(), lanPort);
        if (!_nm.StartClient()) _status = "Couldn't start client.";
        else _status = "Connecting to " + _ipField.Trim() + "…";
    }

    void PlaySolo()
    {
        Transport.SetConnectionData("127.0.0.1", 0, "127.0.0.1");
        NightManager.StartInHouse = true;
        if (!_nm.StartHost()) _status = "Couldn't start.";
    }

    async void Leave()
    {
        var session = _session;
        _session = null;
        SessionCode = null;
        if (session != null)
        {
            try { await session.LeaveAsync(); }
            catch (Exception e) { Debug.LogWarning("ConnectionMenu: leaving session failed: " + e.Message); }
        }
        if (_nm.IsListening) _nm.Shutdown();
        _status = "";
    }

    async Task Run(string message, Func<Task> action)
    {
        _busy = true;
        _status = message;
        try
        {
            await action();
            _status = "";
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            _status = "Failed: " + e.Message;
            if (_nm.IsListening) _nm.Shutdown();
        }
        finally { _busy = false; }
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
        _view.JoinLan += () => { if (_busy) return; ReadFields(); SaveName(); JoinLan(); };
        _view.Solo += () => { if (_busy) return; ReadFields(); SaveName(); PlaySolo(); };
#if UNITY_EDITOR
        _view.Playground += () =>
        {
            if (_busy || _nm.IsListening || FindAnyObjectByType<CombatPlayground>()) return;
            ReadFields();
            SaveName();
            PlaySolo();
            if (_nm.IsHost) CombatPlayground.AttachToSolo();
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
        _view.ShowMenu(!connected);
        _view.SetBusy(_busy);
        _view.SetStatus(_status);
        if (connected)
        {
            int players = _nm.IsServer ? _nm.ConnectedClientsIds.Count : CountPlayers();
            string role = _nm.IsHost ? "Host" : _nm.IsServer ? "Server" : _nm.IsConnectedClient ? "Client" : "Connecting…";
            _view.ShowSession(true, SessionCode, role, players);
        }
        else
        {
            _view.ShowSession(false, null, "", 0);
            // The menu needs the mouse (CrawlHUD owns the cursor once a night is running).
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    static int CountPlayers() => FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).Length;
}
