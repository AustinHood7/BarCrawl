using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>What you can climb into. Wire values: append only.</summary>
public enum HideKind : byte { Skip, Car, Bush, Table, Loo }

/// <summary>
/// Hiding places for the blackout: things the city already has. The host picks them once the city stands (nothing is added to
/// it), spread out, each with a spot in front you can really walk to. Getting in is asked of the host, who knows how many fit;
/// who is where lives on the player (NetworkPlayer.Hide.cs), so somebody who drops out leaves no lid shut behind them.
/// </summary>
public partial class NightManager
{
    public struct HideSpot : INetworkSerializeByMemcpy, IEquatable<HideSpot>
    {
        public int Seed;
        public HideKind Kind;
        public Vector3 Position, Stand, Eye;   // the thing (at ground level), where you step out, where you look out from
        public bool Equals(HideSpot o) => Seed == o.Seed && Kind == o.Kind && Position == o.Position && Stand == o.Stand && Eye == o.Eye;
        public readonly int Room => Kind == HideKind.Car ? 2 : 1;
        public readonly string Name => Kind switch { HideKind.Skip => "in the skip", HideKind.Car => "in the car", HideKind.Bush => "in the bush", HideKind.Loo => "in the loo", _ => "behind the table" };
    }

    const float HideReach = 1.7f;
    const int HidesMost = 40;
    NetworkList<HideSpot> _hides;
    bool _hidesPlanned;
    internal NetworkList<HideSpot> HidesNow => _hides;

    /// <summary>From the first omen until the power is back.</summary>
    public bool HidingOpen => Blackout != BlackoutPhase.None;

    void ClearHides()
    {
        _hidesPlanned = false;
        if (IsSpawned && IsServer) _hides.Clear();
    }

    /// <summary>The hiding place this player could get into from here (-1 = none).</summary>
    internal int NearbyHide(NetworkPlayer p, out HideSpot spot, float slack = 0f)
    {
        spot = default;
        if (!HidingOpen || p == null || IsHome(p.OwnerClientId)) return -1;
        int best = -1;
        float near = HideReach + slack;
        for (int i = 0; i < _hides.Count; i++)
        {
            var h = _hides[i];
            if (h.Seed != city.Seed) continue;
            float d = Mathf.Min(Flat(h.Stand - p.transform.position).magnitude, Flat(h.Position - p.transform.position).magnitude - .5f);
            if (d < near && Mathf.Abs(p.transform.position.y - 1f - h.Stand.y) < 1.3f) { near = d; best = i; spot = h; }
        }
        return best;
    }

    /// <summary>Is there room for one more?</summary>
    internal bool HideFull(int index)
    {
        int n = 0;
        foreach (var p in NetworkPlayer.All) if (p != null && p.HideIndex == index) n++;
        return index < 0 || index >= _hides.Count || n >= _hides[index].Room;
    }

    // Host, once per city.
    void PlanHides()
    {
        var L = PedestrianSystem.Instance != null ? PedestrianSystem.Instance.Layout : null;
        if (_hidesPlanned || !_planned || L == null || L.seed != Night.Seed || !CityNavMesh.Ready || city.MeetingDoor == null) return;
        _hidesPlanned = true;
        var found = new List<(HideKind kind, Vector3 at, float half, float eye, int order)>();
        foreach (var t in L.root.GetComponentsInChildren<Transform>())
        {
            string n = t.name;
            HideKind? kind = n switch { "Dumpster" => HideKind.Skip, "ParkedCar" => HideKind.Car, "Bush" => HideKind.Bush, "A_PortaLoo" => HideKind.Loo, _ => null };
            if (kind is not HideKind k) continue;
            found.Add(k switch
            {
                HideKind.Skip => (k, t.position, .55f, 1.25f, 0),
                HideKind.Loo => (k, t.position, .5f, 1.5f, 0),
                HideKind.Bush => (k, t.position, .4f, .62f, 2),
                _ => (k, t.position, .9f, 1.12f, 3),
            });
        }
        foreach (var (at, pool) in L.tables) found.Add((HideKind.Table, at, pool ? .8f : .35f, .5f, 1));
        // The odd ones first, cars to fill the gaps. A private order: nothing here touches the city's own dice.
        var rnd = new System.Random(L.seed ^ 0x41DE);
        found = Shuffle(found, rnd);
        found.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : 0);
        var path = new UnityEngine.AI.NavMeshPath();
        var corners = new Vector3[64];
        float ground = L.root.position.y + L.sidewalkHeight * .5f;
        foreach (var (kind, at, half, eye, order) in found)
        {
            if (_hides.Count >= HidesMost) break;
            bool close = false;
            float room = kind == HideKind.Car ? 13f : 5f;
            foreach (var h in _hides) if (Flat(h.Position - at).sqrMagnitude < room * room) { close = true; break; }
            if (close) continue;
            for (int i = 0; i < 16; i++)
            {
                Vector3 way = Quaternion.Euler(0f, (i % 8) * 45f, 0f) * Vector3.forward;
                if (!CityNavMesh.Sample(new Vector3(at.x, ground, at.z) + way * (half + (i < 8 ? .75f : 1.7f)), .7f, out var stand)) continue;
                if (!Fits(stand) || Flat(stand - at).magnitude < half + .2f || CityNavMesh.Path(city.MeetingDoor.position, stand, path, corners, out _) == 0) continue;
                // Nobody orders a drink and climbs under a table with the same button.
                if (kind == HideKind.Table && Counter(stand)) continue;
                Vector3 floor = new(at.x, stand.y, at.z), off = Flat(stand - floor).normalized;
                _hides.Add(new HideSpot { Seed = L.seed, Kind = kind, Position = floor, Stand = stand, Eye = floor + Vector3.up * eye + off * (half * .55f) });
                break;
            }
        }
        Debug.Log($"NightManager: {_hides.Count} hiding places from {found.Count} things");

        // Walkable isn't enough: somebody standing there mustn't be inside a planter. People don't count, they walk on.
        static bool Fits(Vector3 at)
        {
            foreach (var c in Physics.OverlapCapsule(at + Vector3.up * .55f, at + Vector3.up * 1.55f, .4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!c.CompareTag("Player") && c.GetComponentInParent<PedestrianBody>() == null) return false;
            return true;
        }

        bool Counter(Vector3 at)
        {
            foreach (var bar in city.Bars) if (bar != null && bar.OrderPoint != null && Flat(bar.OrderPoint.position - at).magnitude < 2.9f) return true;
            return city.MeetingOrderPoint != null && Flat(city.MeetingOrderPoint.position - at).magnitude < 2.9f;
        }
    }
}
