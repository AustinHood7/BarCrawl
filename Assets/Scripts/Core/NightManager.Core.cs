using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Core Mode's rules for the night (see <see cref="CoreMode"/>). The host owns the switch, the crew size and the outcome.
/// Crew size is counted live in the briefing and only shrinks once the run is on: joining late never raises the target,
/// and somebody leaving lowers it. It's replicated, so late joiners see the same target.
/// </summary>
public partial class NightManager
{
    [Header("Core Mode")]
    [Tooltip("Stops per player the target is worth, per night. After the last one the target keeps growing by coreRaise.")]
    [SerializeField] private int[] coreQuotaByNight = { 2, 3, 4, 5, 6 };
    [Tooltip("Dollars per player added for every night past the end of that list.")]
    [SerializeField] private int coreRaise = 100;
    [SerializeField, Min(1)] private float coreBarSeconds = 540f;
    [SerializeField, Min(1)] private float coreHomeSeconds = 180f;
    [Tooltip("Bars in town, every night: three are a night's work, five leave a choice.")]
    [SerializeField, Min(1)] private int coreBars = 5;

    readonly NetworkVariable<int> _crew = new(1);

    public bool Core => _night.Value.Core;
    public int Crew => Mathf.Max(1, _crew.Value);
    float CrawlSeconds => Core ? coreBarSeconds : crawlSeconds;
    float ReturnSeconds => Core ? coreHomeSeconds : returnSeconds;
    /// <summary>Seconds from last call to sunrise.</summary>
    public float ReturnLength => ReturnSeconds;

    int CoreGoal => Crew * (Target(Night.Quota) + coreRaise * Mathf.Max(0, Night.Number - coreQuotaByNight.Length));

    /// <summary>The night is over and the crew came up short: the next one is a new crawl.</summary>
    public bool CrawlOver => Core && _phase.Value is NightPhase.Home or NightPhase.Score && !QuotaMet;

    /// <summary>The switch is offered at home (and, where a test skips the house, before the first night).</summary>
    public bool CanSwitchCore => useGeneratedCity && (InHouse || !HasHouse && _phase.Value == NightPhase.Briefing && _night.Value.Number == 1);

    /// <summary>What this player's haul would pay if their body crossed the door right now (banked money counts as it is).</summary>
    public int Worth(NetworkPlayer player)
    {
        int sum = 0, tier = Sloshed.Tier(player.Controller.Drunkness.Drunk);
        foreach (var d in _drinks)
            if (d.Client == player.OwnerClientId) sum += d.Secured ? d.Reward : Sloshed.Pay(d.Reward, tier);
        return sum;
    }

    /// <summary>The same for everybody. Money of somebody who left counts only if it was banked.</summary>
    public int CrewWorth
    {
        get
        {
            int sum = 0;
            foreach (var d in _drinks)
            {
                int tier = 0;
                if (!d.Secured)
                    foreach (var p in NetworkPlayer.All)
                        if (p != null && p.OwnerClientId == d.Client) { tier = Sloshed.Tier(p.Controller.Drunkness.Drunk); break; }
                sum += d.Secured ? d.Reward : Sloshed.Pay(d.Reward, tier);
            }
            return sum;
        }
    }

    /// <summary>Host only, before a night: switch Core Mode. Deals a fresh city, because the bars stock other things.</summary>
    public void SetCoreMode(bool on)
    {
        if (IsSpawned) CoreModeRpc(on);
    }

    [Rpc(SendTo.Server)]
    void CoreModeRpc(bool on, RpcParams args = default)
    {
        if (args.Receive.SenderClientId != NetworkManager.ServerClientId || !CanSwitchCore || on == Core) return;
        ServerPutAway();
        // At home either way, only the name of the phase differs.
        _phase.Value = !on && StartInHouse ? NightPhase.House : NightPhase.Briefing;
        _night.Value = MakeNight(_night.Value.Number, _night.Value.Theme, keepTheme: true, core: on);
        TickCrew();
    }

    // Host.
    void TickCrew()
    {
        if (!HasHouse) return;
        int here = NetworkManager.ConnectedClientsIds.Count;
        if (_phase.Value is NightPhase.Briefing or NightPhase.House) _crew.Value = Mathf.Max(1, here);
        else if (_phase.Value == NightPhase.Run) _crew.Value = Mathf.Clamp(here, 1, Crew);
    }
}
