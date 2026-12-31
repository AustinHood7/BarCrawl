using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>Where something is lying. Wire values: append only.</summary>
public enum LootKind : byte { Bin, Box, Case, Sack }

/// <summary>
/// Core Mode: places to go through and what's in them. The host picks the spots once the city's paths are ready, rolls what
/// a search turns up and hands it over (<see cref="NetworkPlayer.Kit"/>). <see cref="_loot"/> is replicated, so late joiners
/// see the same spots, and what somebody dropped is one more entry in it. Each machine builds its own boxes and bins.
/// The searcher's own machine times the search (like helping a friend up), the host checks place and state.
/// Leaving costs the crew what that player carried. A new city clears the list.
/// </summary>
public partial class NightManager
{
    public struct LootSpot : INetworkSerializeByMemcpy, IEquatable<LootSpot>
    {
        public int Seed;
        public LootKind Kind;
        public Vector3 Position;
        public float Yaw;
        public bool Used, Risky;   // risky: down an alley or somewhere worse, with better odds
        public Loot Item;          // sacks: what was dropped. Anything else: what's sure to be in it
        public byte Left;          // sacks: how many of it
        public bool Equals(LootSpot o) => Seed == o.Seed && Kind == o.Kind && Position == o.Position && Yaw == o.Yaw && Used == o.Used && Risky == o.Risky && Item == o.Item && Left == o.Left;
    }

    public const float SearchSeconds = 3f, SackSeconds = .35f, SearchRange = 1.9f;
    const int LootSpots = 16;   // a walk between two bars passes about two
    int SpotsTonight => _night.Value.Twist == Twist.BinDay ? LootSpots * 2 : LootSpots;

    NetworkList<LootSpot> _loot;
    readonly List<GameObject> _lootViews = new();
    readonly List<bool> _lootShown = new();
    readonly System.Random _luck = new();
    bool _lootPlanned;
    int _freshSpot = -1;   // host: the one that always holds something the crew has never had

    internal NetworkList<LootSpot> LootSpotsNow => _loot;
    /// <summary>Raised on every machine: somebody found something (client, line, is it worth a fuss).</summary>
    public event Action<ulong, string, bool> Found;

    void ClearLoot()
    {
        foreach (var v in _lootViews) if (v != null) Destroy(v);
        _lootViews.Clear();
        _lootShown.Clear();
        _lootPlanned = false;
        _freshSpot = -1;
        if (IsSpawned && IsServer) _loot.Clear();
    }

    void TickLoot()
    {
        if (!Core || city == null || !city.HasCity) return;
        var layout = PedestrianSystem.Instance != null ? PedestrianSystem.Instance.Layout : null;
        if (IsServer && !_lootPlanned && _planned && layout != null && layout.seed == Night.Seed) { _lootPlanned = true; PlanLoot(layout); }
        for (int i = 0; i < _loot.Count; i++)
        {
            var s = _loot[i];
            if (s.Seed != city.Seed) return;
            if (i == _lootViews.Count) { _lootViews.Add(BuildLoot(s)); _lootShown.Add(true); }
            if (_lootShown[i] != s.Used || _lootViews[i] == null) continue;
            _lootShown[i] = !s.Used;
            if (s.Kind == LootKind.Sack) _lootViews[i].SetActive(!s.Used);
            else _lootViews[i].transform.Find("Glint").gameObject.SetActive(!s.Used);   // gone through: it stays, but nothing shines in it
        }
    }

    static readonly string[] LootModels = { "Interior/Int_LBin", "Interior/Int_LBox", "Interior/Int_LCase", "Interior/Int_LSack" };
    static Material _glint;

    GameObject BuildLoot(LootSpot s)
    {
        var t = CrewHouse.Model(LootModels[(int)s.Kind], transform);
        t.SetPositionAndRotation(s.Position, Quaternion.Euler(0f, s.Yaw, 0f));
        if (s.Kind != LootKind.Sack)
        {
            var box = t.gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, .3f, 0f);
            box.size = s.Kind == LootKind.Case ? new Vector3(.8f, .3f, .5f) : new Vector3(.58f, .62f, .5f);
            if (s.Kind == LootKind.Case) box.center = new Vector3(0f, .15f, 0f);
        }
        // Something catches the light in there.
        var glint = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
        glint.name = "Glint";
        DestroyImmediate(glint.GetComponent<Collider>());
        glint.SetParent(t, false);
        glint.localPosition = s.Kind switch { LootKind.Bin => new Vector3(.02f, .72f, .1f), LootKind.Box => new Vector3(.03f, .5f, .12f), LootKind.Case => new Vector3(.06f, .33f, .08f), _ => new Vector3(0f, .28f, .06f) };
        glint.localScale = Vector3.one * .055f;
        if (_glint == null) _glint = PaintedLook.Make("Glint", new Color(1f, .85f, .4f), .8f, new Color(5f, 3.4f, 1.1f));
        if (_glint.HasProperty("_Battery")) _glint.SetFloat("_Battery", 1f);
        glint.GetComponent<Renderer>().sharedMaterial = _glint;
        var l = glint.gameObject.AddComponent<Light>();
        l.type = LightType.Point; l.color = new Color(1f, .8f, .45f); l.intensity = .8f; l.range = 2.3f; l.shadows = LightShadows.None;
        CityLightCuller.Register(l, mains: false);
        return t.gameObject;
    }

    /// <summary>The nearest thing worth going through within reach (-1 = none).</summary>
    internal int NearbyLoot(NetworkPlayer p, out LootSpot spot, float slack = 0f)
    {
        spot = default;
        if (!Core || _phase.Value != NightPhase.Run || p == null || IsHome(p.OwnerClientId)) return -1;
        int best = -1;
        float near = (SearchRange + slack) * (SearchRange + slack);
        for (int i = 0; i < _loot.Count; i++)
        {
            var s = _loot[i];
            if (s.Used || s.Seed != Night.Seed) continue;
            float d = (s.Position + Vector3.up - p.transform.position).sqrMagnitude;
            if (d < near) { near = d; best = i; spot = s; }
        }
        return best;
    }

    // ── host ──

    void PlanLoot(CityLayout L)
    {
        var rnd = new System.Random(L.seed ^ 0x100F);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        var path = new UnityEngine.AI.NavMeshPath();
        var corners = new Vector3[64];
        bool Add(LootKind kind, Vector3 flat, Vector3 facing, bool risky, Loot sure = Loot.None)
        {
            flat.y = L.sidewalkHeight;
            if (!L.ClearAt(flat, .5f)) return false;
            Vector3 at = L.World(flat);
            foreach (var s in _loot) if ((s.Position - at).sqrMagnitude < 11f * 11f) return false;
            for (int i = 0; i < _encounters.Count; i++) if ((_encounters[i].Position - at).sqrMagnitude < 16f) return false;
            if (!CityNavMesh.Sample(at, .6f, out var ground) || CityNavMesh.Path(city.MeetingDoor.position, ground, path, corners, out _) == 0) return false;
            foreach (var c in Physics.OverlapBox(ground + Vector3.up * .7f, new Vector3(.45f, .5f, .4f), Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (c.attachedRigidbody == null) return false;
            _loot.Add(new LootSpot { Seed = L.seed, Kind = kind, Position = ground, Yaw = Quaternion.LookRotation(L.WorldDir(flat, facing)).eulerAngles.y + R(-14f, 14f), Risky = risky, Item = sure });
            return true;
        }

        // Places that have what belongs there: a camera somebody left on a park bench, a flare at the petrol station, pipes on the scrap heap.
        foreach (var b in L.blocks)
        {
            if (b.kind != CityLayout.BlockKind.Park) continue;
            bool left = false;
            for (int i = 0; i < 14 && !left; i++) { float turn = R(0f, Mathf.PI * 2f); Vector3 way = new(Mathf.Cos(turn), 0f, Mathf.Sin(turn)); left = Add(LootKind.Case, b.center + way * R(4f, 11f), -way, false, Loot.Camera); }
            break;
        }
        foreach (var a in L.areas)
        {
            if (a.name == "Petrol station")
                for (int i = 0; i < 10; i++) { float turn = R(0f, Mathf.PI * 2f); Vector3 way = new(Mathf.Cos(turn), 0f, Mathf.Sin(turn)); if (Add(LootKind.Box, a.spot + way * R(3f, 6f), -way, false, Loot.Flare)) break; }
            if (a.name == "Scrapyard" && TryGetComponent<PropSpawner>(out var props))
                for (int i = 0, n = 0; i < 12 && n < 3; i++)
                {
                    float turn = R(0f, Mathf.PI * 2f);
                    Vector3 flat = a.spot + new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * R(2.5f, 5f);
                    flat.y = L.sidewalkHeight;
                    if (L.ClearAt(flat, .7f) && CityNavMesh.Sample(L.World(flat), .6f, out var on) && !Physics.CheckSphere(on + Vector3.up * .8f, .5f) && props.SpawnWeapon(PropKind.Pipe, on + Vector3.up * .35f) != null) n++;
                }
        }

        // Down the alleys and beside the odd places first: that's where the good stuff is.
        int want = SpotsTonight / 2;
        foreach (var b in Shuffle(L.blocks, rnd))
        {
            if (want == 0) break;
            if (!b.hasAlley) continue;
            Vector3 side = Vector3.Cross(Vector3.up, b.alleyDir);
            for (int i = 0; i < 6; i++)
            {
                float s = rnd.Next(2) * 2 - 1;
                if (Add(LootKind.Bin, b.center + b.alleyDir * (R(-.6f, .6f) * b.HalfAlong(b.alleyDir)) + side * (s * (L.alleyWidth * .5f - .55f)), side * -s, true)) { want--; break; }
            }
        }
        foreach (var a in Shuffle(L.areas, rnd))
        {
            if (want == 0) break;
            for (int i = 0; i < 8; i++)
            {
                float turn = R(0f, Mathf.PI * 2f);
                Vector3 way = new(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
                if (Add(rnd.Next(2) == 0 ? LootKind.Bin : LootKind.Case, a.spot + way * R(3f, 6f), -way, true)) { want--; break; }
            }
        }
        // Lost property outside the bars, suitcases along the walls.
        int boxes = SpotsTonight / 3;
        foreach (var f in Shuffle(L.frontages, rnd))
        {
            if (!f.isBar || boxes == 0) continue;
            Vector3 along = Vector3.Cross(Vector3.up, f.normal);
            for (int i = 0; i < 6; i++)
                if (Add(LootKind.Box, f.front + f.normal * .5f + along * (f.doorOffset + (rnd.Next(2) * 2 - 1) * R(1.5f, Mathf.Max(1.6f, f.width * .45f))), f.normal, false)) { boxes--; break; }
        }
        foreach (var f in Shuffle(L.frontages, rnd))
        {
            if (_loot.Count >= SpotsTonight) break;
            if (f.usable && !f.isBar && !f.isHome && !f.isMeeting)
                Add(LootKind.Case, f.front + f.normal * .55f + Vector3.Cross(Vector3.up, f.normal) * R(-.4f, .4f) * f.width, f.normal, false);
        }
        _freshSpot = _loot.Count > 0 ? rnd.Next(_loot.Count) : -1;
        Debug.Log($"NightManager: {_loot.Count} places to search");
    }

    static List<T> Shuffle<T>(List<T> from, System.Random rnd)
    {
        var list = new List<T>(from);
        for (int i = list.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); (list[i], list[j]) = (list[j], list[i]); }
        return list;
    }

    internal void RequestSearch(int index) { if (IsSpawned) SearchRpc(Night.Seed, index); }

    [Rpc(SendTo.Server)]
    void SearchRpc(int seed, int index, RpcParams args = default)
    {
        ulong id = args.Receive.SenderClientId;
        var player = ServerPlayer(id);
        if (!Core || seed != Night.Seed || _phase.Value != NightPhase.Run || index < 0 || index >= _loot.Count || player == null ||
            player.KnockedOut || player.Controller.IsFallen || IsHome(id)) return;
        var s = _loot[index];
        if (s.Used || (s.Position + Vector3.up - player.transform.position).sqrMagnitude > (SearchRange + 1f) * (SearchRange + 1f)) return;
        if (s.Kind == LootKind.Sack)
        {
            if (!player.ServerTake(s.Item, s.Left)) { PurchaseRejectedRpc("Hands and pocket full", RpcTarget.Single(id, RpcTargetUse.Temp)); return; }
            s.Used = true;
            _loot[index] = s;
            FoundRpc(id, LootTable.Get(s.Item).Name, true);
            return;
        }
        s.Used = true;
        _loot[index] = s;
        if (!player.Wears(Ware.Slippers)) HearNoise(s.Position);
        Dared(id, Dare.Search);
        Loot item = s.Item != Loot.None ? s.Item : index == _freshSpot ? GoalFind() ?? Fresh() : Roll(s.Risky);
        if (item != Loot.None)
        {
            FoundRpc(id, LootTable.Get(item).Name, true);
            if (!player.ServerTake(item)) ServerDropLoot(item, player.transform.position + player.transform.forward * .6f);
            return;
        }
        // Not this city's: cash, something for your pockets, or somebody's rubbish.
        double luck = _luck.NextDouble();
        var useful = new[] { BarGood.Salts, BarGood.Shoes, BarGood.Jacket, BarGood.Knuckles };
        var good = useful[_luck.Next(useful.Length)];
        if (s.Risky && luck < (LootTable.Of(Theme).Length == 0 ? .4 : .12) && !player.Has(good))
        {
            player.ServerGiveGood(good);
            FoundRpc(id, BarGoods.Get(good).Name, true);
        }
        else if (luck < .9)
        {
            int cash = _luck.Next(s.Risky ? 10 : 5, s.Risky ? 26 : 14);
            player.Cash += cash;
            FoundRpc(id, $"${cash}", false);
        }
        else FoundRpc(id, LootTable.Junk[_luck.Next(LootTable.Junk.Length)], false);
    }

    // 35% something for your hands, 12% something to wear, 3% the city's rare one. Better where you'd rather not be.
    internal Loot Roll(bool risky)
    {
        var table = LootTable.Of(Theme);
        if (table.Length == 0) return Loot.None;
        double x = _luck.NextDouble() / (risky ? 1.35 : 1);
        if (x < .03) return table[^1];
        bool worn = x < .15;
        if (x >= .5) return Loot.None;
        var pool = new List<Loot>();
        for (int i = 0; i < table.Length - 1; i++) if (LootTable.Get(table[i]).Worn == worn) pool.Add(table[i]);
        return pool.Count > 0 ? pool[_luck.Next(pool.Count)] : Loot.None;
    }

    // Something the crew has never brought home, the rare one last. Nothing left: an ordinary roll.
    Loot Fresh()
    {
        var pool = new List<Loot>();
        var table = LootTable.Of(Theme);
        for (int i = 0; i < table.Length - 1; i++) if (!HouseNow.HasFound(table[i])) pool.Add(table[i]);
        return pool.Count > 0 ? pool[_luck.Next(pool.Count)] : table.Length > 0 && !HouseNow.HasFound(table[^1]) ? table[^1] : Roll(true);
    }

    /// <summary>Host: it's lying in the street now, for whoever gets there first.</summary>
    internal void ServerDropLoot(Loot item, Vector3 near, byte left = 0)
    {
        if (!IsServer || !Core || item == Loot.None || _phase.Value != NightPhase.Run || _loot.Count >= 50) return;
        var at = near + new Vector3((float)_luck.NextDouble() - .5f, 0f, (float)_luck.NextDouble() - .5f);
        if (Physics.Raycast(at + Vector3.up * .3f, Vector3.down, out var floor, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) at = floor.point;
        _loot.Add(new LootSpot { Seed = Night.Seed, Kind = LootKind.Sack, Position = at, Yaw = (float)_luck.NextDouble() * 360f, Item = item, Left = left });
    }

    /// <summary>Host: a rival hit the pavement for the first time. One in four had something on them.</summary>
    internal void ServerRivalDown(PedestrianBody rival)
    {
        if (!Core || rival == null || rival.Id < 20000 || !_emptied.Add(rival.Id) || _luck.NextDouble() > .25) return;
        ServerDropLoot(Roll(true), rival.transform.position + Vector3.up);
    }
    readonly HashSet<int> _emptied = new();

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void FoundRpc(ulong client, FixedString64Bytes what, bool good) => Found?.Invoke(client, what.ToString(), good);

    /// <summary>Host: through the front door with it. Things for your hands stay in them, hats and first finds are the crew's.</summary>
    void ServerLootHome(NetworkPlayer player)
    {
        var h = _house.Value;
        var kit = player.Kit;
        foreach (var item in new[] { kit.Hand, kit.Pocket, kit.Hat })
        {
            if (item is Loot.None or Loot.Plunger || LootTable.Spent(item) || h.HasFound(item)) continue;
            h.Found |= 1 << (int)item;
            HouseNewsRpc($"NEW: {LootTable.Get(item).Name.ToUpperInvariant()}");
        }
        player.ServerKeepHat();
        if (!h.Equals(_house.Value)) SetHouse(h, true);
    }
}
