using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Host only: scatters grabbable props (<see cref="GrabbableProp"/>) around each new city: a handful by the
/// meeting bar's door (so the briefing has something to mess about with), a couple outside every crawl bar,
/// crates / planks / pipes down alleys and odd bits along the sidewalks. Clears the last city's props first.
/// Added to <c>Managers</c> by NightManager. Spawned props replicate to everyone (late joiners too).
/// </summary>
public class PropSpawner : MonoBehaviour
{
    [SerializeField] private int maxProps = 45;
    [SerializeField] private int meetingBarProps = 6;
    [SerializeField] private int propsPerBar = 2;
    [SerializeField] private int propsPerAlley = 2;
    [SerializeField] private int sidewalkProps = 14;

    readonly List<NetworkObject> _spawned = new();
    CityLayout _pending;
    GameObject _prefab;

    void OnEnable() => CityLayout.Built += OnCityBuilt;
    void OnDisable() => CityLayout.Built -= OnCityBuilt;
    void OnCityBuilt(CityLayout layout) => _pending = layout;   // spawn on the next Update, after the generator is done

    // PedestrianSystem reserves groups during Update on every peer.
    void LateUpdate()
    {
        if (_pending == null) return;
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening) return;
        var crowd = PedestrianSystem.Instance;
        if (nm.IsServer && _pending.root && crowd && crowd.isActiveAndEnabled && !crowd.HasBuilt(_pending)) return;
        var layout = _pending;
        _pending = null;
        if (!nm.IsServer || !Application.isPlaying || layout.root == null) return;
        Clear();
        Spawn(layout);
    }

    /// <summary>Host: something to hit people with, for somebody who shows up with it. Gone with the city, like everything else.</summary>
    internal GrabbableProp SpawnWeapon(PropKind kind, Vector3 at)
    {
        var prefab = Prefab();
        if (prefab == null) return null;
        var prop = Instantiate(prefab, at, Quaternion.identity).GetComponent<GrabbableProp>();
        prop.Setup(kind);
        var no = prop.GetComponent<NetworkObject>();
        no.Spawn(true);
        _spawned.Add(no);
        return prop;
    }

    void Clear()
    {
        foreach (var no in _spawned) if (no != null && no.IsSpawned) no.Despawn(true);
        _spawned.Clear();
    }

    GameObject Prefab()
    {
        if (_prefab != null) return _prefab;
        var nm = NetworkManager.Singleton;
        foreach (var p in nm.NetworkConfig.Prefabs.Prefabs)
            if (p.Prefab != null && p.Prefab.GetComponent<GrabbableProp>() != null) return _prefab = p.Prefab;
        Debug.LogWarning("PropSpawner: no GrabbableProp network prefab registered (BarCrawl → Combat → Build Grabbable Prefab).");
        return null;
    }

    // Core Mode: the trophy the crew doesn't have yet. The moose on the wall of tonight's pub, the jukebox on the floor of its
    // bar, the goose loose at the place it has made its own.
    void SpawnTrophy(GameObject prefab, CityLayout L)
    {
        var night = NightManager.Instance;
        if (night == null || !night.TrophyOut) return;
        Physics.SyncTransforms();
        bool Free(Vector3 at, Quaternion turn, Vector3 half)
        {
            foreach (var c in Physics.OverlapBox(at + Vector3.up * (half.y + .06f), half, turn, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return c == null;
            return true;
        }
        Vector3 spot; Quaternion way;
        var kind = night.TonightsTrophy;
        if (night.GooseHome is { } home)
        {
            var rnd = new System.Random(L.seed ^ 0x6005E);
            spot = L.World(home.spot + Vector3.up * L.sidewalkHeight); way = Quaternion.identity;
            for (int i = 0; i < 40; i++)
            {
                float turn = (float)rnd.NextDouble() * Mathf.PI * 2f, far = 2.4f + 3.5f * (float)rnd.NextDouble();
                Vector3 at = L.World(home.spot + new Vector3(Mathf.Cos(turn) * far, L.sidewalkHeight, Mathf.Sin(turn) * far));
                if (!Physics.Raycast(at + Vector3.up * 1.4f, Vector3.down, out var ground, 2.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || Mathf.Abs(ground.point.y - at.y) > .3f || !Free(ground.point, Quaternion.identity, new Vector3(.45f, .4f, .45f))) continue;
                spot = ground.point; way = Quaternion.Euler(0f, turn * Mathf.Rad2Deg, 0f);
                break;
            }
            spot += Vector3.up * .05f;
        }
        else
        {
            if (night.TrophyBar < 0) return;
            var bar = night.City.Bars[night.TrophyBar];
            Transform at = bar.TrophyWall;
            if (kind == Trophy.Jukebox)
            {
                if (bar.TrophyFloor.Count == 0) return;
                at = bar.TrophyFloor.Find(t => Free(t.position, t.rotation, new Vector3(.32f, .4f, .22f)));
                if (at == null) { at = bar.TrophyFloor[0]; Debug.LogWarning($"PropSpawner: no clear floor for the jukebox in bar {bar.Index}, seed {L.seed}"); }
            }
            spot = at.position; way = at.rotation;
        }
        var go = Instantiate(prefab, spot, way);
        var prop = go.GetComponent<GrabbableProp>();
        prop.Setup(kind switch { Trophy.Moose => PropKind.MooseHead, Trophy.Jukebox => PropKind.Jukebox, _ => PropKind.Goose });
        var no = go.GetComponent<NetworkObject>();
        no.Spawn(true);
        if (kind != Trophy.Goose) prop.HangUp();
        _spawned.Add(no);
    }

    void Spawn(CityLayout L)
    {
        var prefab = Prefab();
        if (prefab == null) return;
        var rnd = new System.Random(L.seed ^ 0x6A8B);
        float walk = L.sidewalkHeight;
        PropKind Pick(params PropKind[] kinds) => kinds[rnd.Next(kinds.Length)];
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        var people = L.root.GetComponentsInChildren<PedestrianBody>();
        var loose = new List<(Vector3 at, float radius)>();
        bool Place(Vector3 local, PropKind kind, float yaw)
        {
            if (_spawned.Count >= maxProps) return false;
            float radius = kind switch
            {
                PropKind.Plank or PropKind.Pipe => .71f,
                PropKind.Bottle => .2f,
                _ => .48f
            };
            if (!L.ClearAt(local,radius)) return false;
            foreach (var other in loose)
                if ((local-other.at).sqrMagnitude < Mathf.Pow(radius+other.radius+.05f,2)) return false;
            foreach (var body in people)
                if ((L.Flat(body.transform.position)-local).sqrMagnitude < Mathf.Pow(radius+.42f,2)) return false;
            loose.Add((local,radius));
            var pos = L.World(local + Vector3.up * 0.35f);
            var rot = L.root.rotation * Quaternion.Euler(0f, yaw, 0f);
            var go = Instantiate(prefab, pos, rot);
            go.GetComponent<GrabbableProp>().Setup(kind);
            var no = go.GetComponent<NetworkObject>();
            no.Spawn(true);
            _spawned.Add(no);
            return true;
        }

        foreach (var f in L.frontages)
        {
            if (!f.usable) continue;
            Vector3 along = Vector3.Cross(Vector3.up, f.normal);
            float door = f.hasDoor ? f.doorOffset : 0f;
            if (f.isMeeting)
            {
                // Something for everyone in the briefing, beside the door (not in the way of it).
                int before = _spawned.Count;
                for (int i = 0; i < meetingBarProps * 4 && _spawned.Count-before < meetingBarProps; i++)
                {
                    float side = (i % 2 == 0 ? 1f : -1f) * R(1.8f, Mathf.Max(2f, f.width * 0.45f));
                    Vector3 p = f.front + f.normal * R(0.8f, L.sidewalkWidth - 0.8f) + along * (door + side) + Vector3.up * walk;
                    Place(p, _spawned.Count-before == 0 ? PropKind.Plank : _spawned.Count-before == 1 ? PropKind.Pipe : Pick(PropKind.Bottle, PropKind.Bottle, PropKind.TrafficCone, PropKind.CafeChair, PropKind.Crate), R(0f, 360f));
                }
            }
            else if (f.isBar)
            {
                for (int i = 0; i < propsPerBar; i++)
                {
                    float side = (i % 2 == 0 ? 1f : -1f) * R(1.6f, 3.5f);
                    Vector3 p = f.front + f.normal * R(0.6f, 1.4f) + along * (door + side) + Vector3.up * walk;
                    Place(p, Pick(PropKind.Bottle, PropKind.Bottle, PropKind.Stool, PropKind.CafeChair, PropKind.Crate), R(0f, 360f));
                }
            }
        }

        foreach (var b in L.blocks)
        {
            if (!b.hasAlley) continue;
            float half = b.HalfAlong(b.alleyDir) * 0.7f;
            for (int i = 0; i < propsPerAlley; i++)
            {
                Vector3 p = b.center + b.alleyDir * R(-half, half) + Vector3.Cross(Vector3.up, b.alleyDir) * (i%2==0 ? 1.3f : -1.3f);
                Place(p, Pick(PropKind.Crate, PropKind.Plank, PropKind.Pipe, PropKind.Bottle), R(0f, 360f));
            }
        }

        for (int i = 0, tries = 0; i < sidewalkProps && tries < sidewalkProps * 4 && L.frontages.Count > 0; tries++)
        {
            var f = L.frontages[rnd.Next(L.frontages.Count)];
            if (!f.usable || f.isMeeting || f.isHome) continue;
            Vector3 along = Vector3.Cross(Vector3.up, f.normal);
            Vector3 p = f.front + f.normal * R(L.sidewalkWidth * 0.55f, L.sidewalkWidth - 0.5f) + along * R(-f.width * 0.4f, f.width * 0.4f) + Vector3.up * walk;
            if (Place(p, Pick(PropKind.TrafficCone, PropKind.Plank, PropKind.Bottle, PropKind.Crate, PropKind.CafeChair, PropKind.Pipe), R(0f, 360f))) i++;
        }
        SpawnTrophy(prefab, L);
        Debug.Log($"PropSpawner: {_spawned.Count} grabbable props");
    }
}
