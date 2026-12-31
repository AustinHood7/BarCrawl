using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Core Mode: the night starts inside the first bar. Out of the house's front door the whole crew stands at the counter
/// (<see cref="NightPhase.FirstBar"/>): one drink each on the house, no clock, nobody after you. The first one to step out
/// into the street starts the night for everybody; whoever wants another minute can take it, the clock doesn't wait.
/// The host owns the phase and watches the door. Whoever joins now joins at the bar, later on the pavement outside.
/// Which bars the crew has walked into is replicated too: they get drawn on the map at home, until the next city.
/// </summary>
public partial class NightManager
{
    readonly NetworkVariable<int> _found = new();
    readonly List<Transform> _barStands = new();
    int _standsFor;
    float _nextLook;

    /// <summary>In the first bar, before anybody has gone out.</summary>
    public bool InFirstBar => _phase.Value == NightPhase.FirstBar;
    /// <summary>Has anybody in the crew been inside this bar tonight?</summary>
    public bool BarFound(int bar) => bar >= 0 && bar < 32 && (_found.Value & (1 << bar)) != 0;
    public int BarsFound => _found.Value;
    /// <summary>Drinks before the night starts, at home and in the first bar together.</summary>
    public int PregamesAllowed => 1 + _house.Value.Perks[Perk.Keg];

    // ── host ──

    /// <summary>Is this point out in the street in front of the first bar? Far away (still in the house, not here yet) doesn't count.</summary>
    internal bool OutsideFirstBar(Vector3 at)
    {
        var door = city != null ? city.MeetingDoor : null;
        if (door == null) return true;
        // The door marker stands 1.2 m outside the front wall and looks into the street.
        Vector3 p = door.InverseTransformPoint(at);
        return p.z > -.75f && p.magnitude < 40f && Mathf.Abs(p.y) < 6f;
    }

    void TickFirstBar()
    {
        if (!IsServer || !Core || city == null || !city.HasCity) return;
        if (_phase.Value == NightPhase.FirstBar)
            foreach (var player in ServerPlayers())
                if (OutsideFirstBar(player.transform.position))
                {
                    Debug.Log($"NightManager: {player.DisplayName} stepped out, the night is on");
                    ServerSetPhase(NightPhase.Run);
                    return;
                }
        if (_phase.Value != NightPhase.Run || Time.time < _nextLook) return;
        _nextLook = Time.time + .25f;
        int found = _found.Value;
        foreach (var player in ServerPlayers())
            foreach (var bar in city.Bars)
                if (bar != null && (found & (1 << bar.Index)) == 0 && InsideBar(bar, player.transform.position)) found |= 1 << bar.Index;
        if (found != _found.Value) _found.Value = found;
    }

    /// <summary>Through the door, not just in front of it.</summary>
    internal static bool InsideBar(BarVenue bar, Vector3 at)
    {
        Vector3 p = bar.transform.InverseTransformPoint(at);   // the doorway trigger: 1.3 m outside the wall, looking into the street
        return p.z < -1.5f && p.z > -10.5f && Mathf.Abs(p.x) < 6f && Mathf.Abs(p.y) < 2.5f;
    }

    /// <summary>Four places to stand between the door and the counter, found by feeling for the furniture.</summary>
    Transform FirstBarStand(int slot)
    {
        if (city == null || !city.HasCity || city.MeetingDoor == null || city.MeetingOrderPoint == null) return null;
        if (_standsFor != city.Seed || _barStands.Count == 0 || _barStands[0] == null)
        {
            _barStands.Clear();
            _standsFor = city.Seed;
            Physics.SyncTransforms();
            Transform door = city.MeetingDoor;
            Vector3 counter = door.InverseTransformPoint(city.MeetingOrderPoint.position);
            var free = new List<Vector3>();
            for (float z = counter.z + .9f; z < -2f; z += .45f)
                foreach (float x in new[] { 0f, .75f, -.75f, 1.5f, -1.5f, 2.25f, -2.25f })
                {
                    Vector3 at = door.TransformPoint(new Vector3(x, .05f, z));
                    if (!Physics.CheckCapsule(at + Vector3.down * .55f, at + Vector3.up * .55f, .38f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        && free.TrueForAll(f => (f - at).sqrMagnitude > .8f * .8f)) free.Add(at);
                }
            if (free.Count == 0) free.Add(door.TransformPoint(new Vector3(0f, .05f, Mathf.Min(-2.2f, counter.z + 1.2f))));
            foreach (var at in free)
            {
                if (_barStands.Count == 4) break;
                var t = new GameObject("FirstBarStand").transform;
                t.SetParent(door.parent, true);
                Vector3 look = city.MeetingOrderPoint.position - at;
                look.y = 0f;
                if (look.sqrMagnitude < .04f) look = -door.forward;
                t.SetPositionAndRotation(at, Quaternion.LookRotation(look));
                _barStands.Add(t);
            }
        }
        return _barStands[slot % _barStands.Count];
    }
}
