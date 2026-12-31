using UnityEngine;

/// <summary>
/// A bar's doorway (trigger on the sidewalk in front of the door, built by <see cref="CityGenerator"/>).
/// Stand in it and press Interact to open the drinks menu (CrawlHUD); purchases cost money.
///
/// Ownership: the doorway itself is local scenery on every machine. Each machine only watches its OWN
/// player (owner-simulated, so its position is exact) and exposes it as <see cref="LocalCurrent"/>.
/// The purchase goes to the host (<see cref="NightManager.RequestBuy"/>), which validates it (open,
/// in range, one alcoholic drink per bar per player, enough cash), records the visit and tells the
/// owner to get drunker.
/// </summary>
public class BarVenue : MonoBehaviour
{
    public int Index { get; private set; }
    public string BarName { get; private set; }
    public Color NeonColor { get; private set; }
    /// <summary>Where you stand at the counter to be served (the doorway if the room has none).</summary>
    public Transform OrderPoint { get => _orderPoint ? _orderPoint : transform; internal set => _orderPoint = value; }
    Transform _orderPoint;
    /// <summary>The drinks and goods behind the counter.</summary>
    public DiveDrinkShelf Shelf { get; internal set; }
    /// <summary>Core Mode pubs: where the moose head hangs (front = into the room).</summary>
    public Transform TrophyWall { get; internal set; }

    /// <summary>Core Mode: clear floor just inside, where a jukebox would stand (front = into the room). The first free one is used.</summary>
    public readonly System.Collections.Generic.List<Transform> TrophyFloor = new();

    /// <summary>The doorway the local player is standing in (null if none).</summary>
    public static BarVenue LocalCurrent { get; private set; }
    int _localInside;

    public void Init(int index, string barName, Color neon)
    {
        Index = index;
        BarName = barName;
        NeonColor = neon;
    }

    void OnTriggerEnter(Collider other)
    {
        if (IsLocalPlayer(other)) _localInside++;
    }

    void OnTriggerExit(Collider other)
    {
        if (IsLocalPlayer(other)) _localInside = Mathf.Max(0, _localInside - 1);
    }

    static bool IsLocalPlayer(Collider c)
    {
        var p = c.GetComponentInParent<NetworkPlayer>();
        return p != null && p.IsSpawned && p.IsOwner;
    }

    void OnDisable()
    {
        _localInside = 0;
        if (LocalCurrent == this) LocalCurrent = null;
    }

    void Update()
    {
        // A teleport can skip OnTriggerExit: drop out if the local player is clearly elsewhere.
        var local = NetworkPlayer.Local;
        if (_localInside > 0 && (local == null || (local.transform.position - transform.position).sqrMagnitude > 16f))
            _localInside = 0;

        if (_localInside > 0 && local != null) LocalCurrent = this;
        else if (LocalCurrent == this) LocalCurrent = null;
    }
}
