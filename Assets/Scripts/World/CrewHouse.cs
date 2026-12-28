using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The crew's house as a place: one living room and the garage next door, far from the city. Every machine builds its own
/// when Core Mode comes on and redraws it from the host's replicated state (<see cref="NightManager.HouseNow"/>), so there
/// is nothing here to sync or to clean up when somebody leaves. The front door leads to the taxi, wherever that is tonight.
/// </summary>
public sealed class CrewHouse : MonoBehaviour
{
    static readonly Vector3 Origin = new(900f, -60f, 0f);
    const float W = 7f, D = 5f, H = 3.2f, G0 = 7.2f, G1 = 14.4f;   // half width / depth, ceiling, the garage's span along x

    NightManager _night;
    CityLayout _layout;
    readonly Transform[] _spawns = new Transform[4];
    readonly List<(HouseSpot spot, Vector3 at)> _spots = new();
    readonly List<Object> _made = new();
    GameObject _moose, _wanted, _wreck, _bench;
    readonly List<GameObject> _rack = new();
    Light _garage;
    LightFlicker _flicker;
    Transform _map, _pins;
    TextMeshPro _title, _bars, _goal, _door;
    float _next;
    string _shown;

    public static CrewHouse Build(NightManager night)
    {
        var house = new GameObject("Crew House").AddComponent<CrewHouse>();
        house.transform.position = Origin;
        house._night = night;
        house.Make();
        return house;
    }

    void OnEnable() => CityLayout.Built += OnCity;
    void OnDisable() => CityLayout.Built -= OnCity;
    void OnCity(CityLayout layout) { _layout = layout; _shown = null; _next = 0f; }
    void OnDestroy() { foreach (var o in _made) if (o != null) Destroy(o); }

    public Transform Spawn(int slot) => _spawns[slot % _spawns.Length];
    /// <summary>Where the crew would walk to, in world space.</summary>
    public Vector3 At(HouseSpot spot) { foreach (var s in _spots) if (s.spot == spot) return transform.TransformPoint(s.at); return transform.position; }
    public Transform TrophyWall => _moose.transform;

    public bool Contains(Vector3 world)
    {
        var p = transform.InverseTransformPoint(world);
        return p.x > -W - 1f && p.x < G1 + 1f && Mathf.Abs(p.z) < D + 1f && p.y > -1f && p.y < H + 1f;
    }

    public HouseSpot Near(Vector3 world, float range)
    {
        if (!Contains(world)) return HouseSpot.None;
        var p = transform.InverseTransformPoint(world);
        var best = HouseSpot.None;
        float near = range * range;
        foreach (var (spot, at) in _spots)
        {
            float d = new Vector2(p.x - at.x, p.z - at.z).sqrMagnitude;
            if (d < near) { near = d; best = spot; }
        }
        return best;
    }

    // ─────────────────────────── building ───────────────────────────

    /// <summary>A painted model by its CityProps path, without colliders.</summary>
    public static Transform Model(string key, Transform parent, System.Func<string, Material> slot = null)
    {
        var root = new GameObject(key.Substring(key.LastIndexOf('/') + 1)).transform;
        root.SetParent(parent, false);
        var prop = CityPropLibrary.Load(key);
        if (prop == null) { Debug.LogWarning("CrewHouse: no model " + key); return root; }
        var go = Instantiate(prop.prefab, root, false);
        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) prop.Apply(r, slot ?? CityDressing.PropMaterial);
        return root;
    }

    Material Paint(string name, Color color, float smooth = .2f, float patch = .5f, Color? glow = null)
    {
        var m = PaintedLook.Make("House " + name, color, smooth, glow, patch);
        _made.Add(m);
        return m;
    }

    void Block(string name, float x0, float x1, float y0, float y1, float z0, float z1, Material m, bool solid = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, (z0 + z1) * .5f);
        go.transform.localScale = new Vector3(x1 - x0, y1 - y0, z1 - z0);
        go.GetComponent<Renderer>().sharedMaterial = m;
        if (!solid) DestroyImmediate(go.GetComponent<Collider>());
    }

    /// <summary>Furniture: a model and, unless it hangs or lies flat, a box around it.</summary>
    Transform Put(string key, float x, float y, float z, float yaw = 0f, bool solid = true, float scale = 1f, System.Func<string, Material> slot = null, Transform parent = null)
    {
        var t = Model(key, parent != null ? parent : transform, slot);
        t.localPosition = new Vector3(x, y, z);
        t.localScale = Vector3.one * scale;
        if (solid)
        {
            var b = new Bounds();
            bool first = true;
            foreach (var f in t.GetComponentsInChildren<MeshFilter>())
                for (int i = 0; i < 8; i++)
                {
                    var c = f.sharedMesh.bounds.center + Vector3.Scale(f.sharedMesh.bounds.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i >> 1 & 2) - 1));
                    var p = t.InverseTransformPoint(f.transform.TransformPoint(c));
                    if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
                }
            var box = t.gameObject.AddComponent<BoxCollider>();
            box.center = b.center; box.size = b.size;
        }
        t.localRotation = Quaternion.Euler(0f, yaw, 0f);
        return t;
    }

    Light Lamp(float x, float y, float z, Color color, float intensity, float range)
    {
        var l = new GameObject("Lamp").AddComponent<Light>();
        l.transform.SetParent(transform, false);
        l.transform.localPosition = new Vector3(x, y, z);
        l.type = LightType.Point; l.color = color; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
        return l;
    }

    /// <summary>Flat text on a surface. <paramref name="parent"/>'s +x is the reader's right, its +z points into the wall.</summary>
    TextMeshPro Text(Transform parent, Vector3 at, Vector2 size, float height, Color color, TextAlignmentOptions align, UIKit.Face face = UIKit.Face.Display)
    {
        var t = new GameObject("Text").AddComponent<TextMeshPro>();
        t.transform.SetParent(parent, false);
        t.transform.localPosition = at;
        t.font = UIKit.Font(face);
        t.fontSize = height * 10f;
        t.color = color;
        t.alignment = align;
        t.rectTransform.sizeDelta = size;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.overflowMode = TextOverflowModes.Overflow;
        return t;
    }

    /// <summary>A frame on a wall: x right and y up for whoever faces it.</summary>
    Transform Facing(float x, float y, float z, float yaw)
    {
        var t = new GameObject("Face").transform;
        t.SetParent(transform, false);
        t.localPosition = new Vector3(x, y, z);
        t.localRotation = Quaternion.Euler(0f, yaw + 180f, 0f);
        return t;
    }

    void Make()
    {
        Color warm = new(1f, .72f, .42f);
        Material wall = Paint("wall", new Color(.38f, .22f, .20f)), low = Paint("panel", new Color(.23f, .12f, .07f), .3f), floor = Paint("floor", new Color(.42f, .26f, .14f), .35f, .8f),
            ceiling = Paint("ceiling", new Color(.20f, .15f, .13f), .1f), trim = Paint("trim", new Color(.50f, .30f, .15f), .35f),
            concrete = Paint("concrete", new Color(.30f, .32f, .33f), .15f, .9f), slab = Paint("slab", new Color(.25f, .25f, .25f), .3f, .9f);

        // Shell.
        Block("Floor", -W, G0, -.3f, 0f, -D, D, floor);
        Block("GarageFloor", G0, G1, -.3f, 0f, -D, D, slab);
        Block("Ceiling", -W - .3f, G1 + .3f, H, H + .3f, -D - .3f, D + .3f, ceiling);
        Block("WallW", -W - .3f, -W, 0f, H, -D, D, wall);
        Block("WallN", -W - .3f, G0, 0f, H, D, D + .3f, wall);
        Block("WallS", -W - .3f, G0, 0f, H, -D - .3f, -D, wall);
        Block("GarageN", G0, G1 + .3f, 0f, H, D, D + .3f, concrete);
        Block("GarageS", G0, G1 + .3f, 0f, H, -D - .3f, -D, concrete);
        Block("GarageE", G1, G1 + .3f, 0f, H, -D, D, concrete);
        // The way through to the garage.
        const float open = 1.5f, top = 2.5f;
        Block("Between1", W, G0, 0f, H, -D, -open, wall); Block("Between2", W, G0, 0f, H, open, D, wall); Block("Between3", W, G0, top, H, -open, open, wall);
        foreach (int s in new[] { -1, 1 }) Block("Jamb", W - .05f, G0 + .05f, 0f, top, s * open - .07f, s * open + .07f, trim, false);
        Block("Lintel", W - .05f, G0 + .05f, top - .07f, top + .07f, -open, open, trim, false);
        // Panelling round the living room.
        Block("PanelW", -W, -W + .05f, 0f, 1f, -D, D, low, false); Block("PanelN", -W, W, 0f, 1f, D - .05f, D, low, false); Block("PanelS", -W, W, 0f, 1f, -D, -D + .05f, low, false);
        Block("PanelE1", W - .05f, W, 0f, 1f, -D, -open, low, false); Block("PanelE2", W - .05f, W, 0f, 1f, open, D, low, false);
        Block("RailW", -W, -W + .08f, 1f, 1.07f, -D, D, trim, false); Block("RailN", -W, W, 1f, 1.07f, D - .08f, D, trim, false); Block("RailS", -W, W, 1f, 1.07f, -D, -D + .08f, trim, false);
        foreach (float x in new[] { -3.5f, 0f, 3.5f }) Block("Beam", x - .1f, x + .1f, H - .22f, H, -D, D, low, false);

        // Front door.
        System.Func<string, Material> doorPaint = s => s is "Copper" or "Brass" ? Slot("brass", new Color(.74f, .54f, .29f), .6f) : s == "Black" ? Slot("black", new Color(.09f, .08f, .08f), .4f) : s == "Teal" ? Slot("teal", new Color(.10f, .34f, .32f), .35f) : Slot("walnut", new Color(.34f, .18f, .09f), .35f);
        var door = Put("Interior/Int_DiveDoor", 0f, 0f, -D + .1f, 0f, slot: doorPaint);
        door.localScale = new Vector3(1.35f, 1.02f, 1f);
        foreach (int s in new[] { -1, 1 }) Block("DoorJamb", s * .66f - .07f, s * .66f + .07f, 0f, 2.5f, -D, -D + .16f, trim, false);
        Block("DoorTop", -.73f, .73f, 2.44f, 2.58f, -D, -D + .16f, trim, false);
        _door = Text(Facing(0f, 2.8f, -D + .06f, 0f), Vector3.zero, new Vector2(4f, .4f), .24f, UIKit.Good, TextAlignmentOptions.Center);
        Put("Interior/Int_PCoats", 1.75f, 1.8f, -D + .02f, 0f, false);
        Put("Painted/TrashBags", -1.7f, 0f, -D + .75f, 30f, scale: .8f);
        _spots.Add((HouseSpot.Door, new Vector3(0f, 0f, -D + .9f)));

        // Fireplace, with room for something big above it.
        Put("Interior/Int_PFireplace", 0f, 0f, D, 180f, scale: 1.15f);
        _moose = Put("Interior/Int_HMoose", 0f, 2.42f, D - .01f, 180f, false).gameObject;
        _wanted = new GameObject("Wanted");
        _wanted.transform.SetParent(transform, false);
        var empty = Facing(0f, 2.55f, D - .03f, 180f);
        empty.SetParent(_wanted.transform, true);
        Text(empty, Vector3.zero, new Vector2(2.4f, .7f), .17f, new Color(1f, .85f, .6f), TextAlignmentOptions.Center).text = "SOMETHING BIG\nGOES HERE";
        Put("Interior/Int_PTrophies", 2.05f, 1.9f, D - .02f, 180f, false);
        Put("Interior/Int_PFramesB", -2.1f, 2f, D - .03f, 180f, false);
        Put("Interior/Int_PRug", 0f, .012f, 2.35f, 0f, false, 1.15f);
        Put("Interior/Int_PSofa", 0f, 0f, .55f, 0f);
        Put("Interior/Int_PSofa", 2.55f, 0f, 2.4f, -90f);
        Put("Interior/Int_PBarrelTable", -2.1f, 0f, 2.3f);
        Put("Interior/Int_PPints", -2.1f, .955f, 2.3f, 40f, false);

        // Keg corner.
        Put("Interior/Int_PKegs", -W + .75f, 0f, D - .5f, 150f);
        Put("Interior/Int_PNeonMug", -W + .04f, 2.05f, 3.2f, 90f, false);
        Put("Interior/Int_PCrates", -W + .4f, 0f, 2.55f, 90f);
        _spots.Add((HouseSpot.Keg, new Vector3(-W + 1.35f, 0f, D - 1.2f)));

        // The map.
        Put("Interior/Int_HMapBoard", -W + .06f, 1.98f, -.9f, 90f, false);
        _map = Facing(-W + .14f, 1.98f, -.9f, 90f);
        _title = Text(_map, new Vector3(-.80f, .66f, 0f), new Vector2(1.55f, .36f), .22f, UIKit.Text, TextAlignmentOptions.TopLeft);
        _bars = Text(_map, new Vector3(-.80f, -.21f, 0f), new Vector2(1.55f, 1.26f), .078f, UIKit.Text, TextAlignmentOptions.TopLeft, UIKit.Face.Body);
        _bars.enableAutoSizing = true; _bars.fontSizeMin = .4f; _bars.fontSizeMax = .8f;
        _spots.Add((HouseSpot.Map, new Vector3(-W + 1.3f, 0f, -.9f)));

        // The rest of a house nobody cleans.
        Put("Interior/Int_PPoolTable", 4.4f, 0f, -2.6f, 90f);
        Put("Interior/Int_PJukebox", W - .4f, 0f, D - .8f, -90f);
        Put("Interior/Int_PDartboard", 4.4f, 1.75f, -D + .02f, 0f, false);
        Put("Interior/Int_PArcadeA", -W + 1.1f, 0f, -D + .45f, 0f);
        Put("Interior/Int_PNeonBolt", W - .06f, 2.3f, 3f, -90f, false);
        Put("Interior/Int_PPennants", -3.5f, H - .25f, -2.6f, 0f, false); Put("Interior/Int_PPennants", 3.5f, H - .25f, .9f, 0f, false);
        foreach (var p in new[] { new Vector2(-3.4f, 1.6f), new Vector2(4.4f, -2.6f) }) Put("Interior/Int_DivePendant", p.x, H, p.y, 0f, false, slot: LampPaint);
        Lamp(-3.4f, 2.3f, 1.4f, warm, 15f, 10f); Lamp(4.2f, 2.3f, -2.2f, warm, 15f, 10f); Lamp(-4.6f, 2.5f, -1.6f, new Color(1f, .86f, .66f), 9f, 7f);
        Lamp(-W + 1.5f, 2.4f, D - 1.6f, new Color(1f, .8f, .5f), 6f, 4.5f); Lamp(-.4f, 2.6f, -2.6f, new Color(1f, .8f, .58f), 9f, 7f);
        Lamp(0f, 1.1f, D - 1.2f, new Color(1f, .45f, .14f), 6f, 6.5f).gameObject.AddComponent<LightFlicker>();
        Lamp(0f, 2.4f, 2.9f, new Color(1f, .8f, .58f), 4f, 4f);

        // Garage.
        Material sheet = Slot("sheet", new Color(.42f, .44f, .45f), .4f);
        var shutter = Put("Painted/R_Shutter", G1 - .02f, 0f, -1.2f, -90f, false, slot: s => sheet);
        shutter.localScale = new Vector3(4.6f, 1f, 1f);
        _bench = Put("Interior/Int_HWorkbench", 10.8f, 0f, D - .02f, 180f).gameObject;
        _wreck = Put("Interior/Int_HWreck", 10.8f, 0f, D - .05f, 180f).gameObject;
        Put("Painted/A_TyreStack", G1 - 1f, 0f, D - .8f, 40f);
        Put("Painted/A_PalletStack", G0 + .9f, 0f, -D + .8f, 8f);
        Put("Interior/Int_PMotorbike", 11.2f, 0f, -2.9f, 20f);
        _goal = Text(Facing(10.8f, 2.68f, D - .04f, 180f), Vector3.zero, new Vector2(5.4f, .7f), .27f, UIKit.Amber, TextAlignmentOptions.Center);
        _garage = Lamp(10.8f, 2.7f, 2.2f, new Color(.80f, .92f, 1f), 10f, 9f);
        Lamp(11f, 2.5f, -2.4f, new Color(1f, .72f, .45f), 4f, 7f);
        _flicker = _garage.gameObject.AddComponent<LightFlicker>();
        _spots.Add((HouseSpot.Bench, new Vector3(10.8f, 0f, D - 1.5f)));
        for (int i = 0; i < 4; i++)
        {
            var gun = Put("Interior/Int_HPlungerGun", 10.35f + .0f * i, 1.18f + .22f * i, D - .16f, 90f, false);
            gun.gameObject.SetActive(false);
            _rack.Add(gun.gameObject);
        }

        // On your feet in front of the couch's back, looking at the wall that needs filling.
        for (int i = 0; i < 4; i++)
        {
            _spawns[i] = new GameObject("Spawn_" + i).transform;
            _spawns[i].SetParent(transform, false);
            _spawns[i].SetLocalPositionAndRotation(new Vector3(-2.1f + 1.4f * i, 1.05f, -2f), Quaternion.identity);
        }
        Physics.SyncTransforms();
    }

    readonly Dictionary<string, Material> _slots = new();
    Material Slot(string name, Color color, float smooth, Color? glow = null) =>
        _slots.TryGetValue(name, out var m) ? m : _slots[name] = Paint(name, color, smooth, .4f, glow);

    Material LampPaint(string slot) => slot switch
    {
        "Amber" => Slot("bulb", new Color(1f, .8f, .5f), .5f, new Color(2.6f, 1.7f, .8f)),
        "Brass" or "Copper" => Slot("brass", new Color(.74f, .54f, .29f), .6f),
        "Teal" or "Enamel" => Slot("teal", new Color(.10f, .34f, .32f), .35f),
        _ => Slot("black", new Color(.09f, .08f, .08f), .4f),
    };

    // ─────────────────────────── what it looks like tonight ───────────────────────────

    void Update()
    {
        if (Time.unscaledTime < _next || _night == null || !_night.IsSpawned) return;
        _next = Time.unscaledTime + .25f;
        var city = _night.City;
        if (city == null || !city.HasCity) return;
        int guns = 0;
        foreach (var p in NetworkPlayer.All) if (p != null && p.PlungerAtHome) guns++;
        var h = _night.HouseNow;
        bool host = Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsServer;
        string now = $"{city.Seed}|{_night.Night.Number}|{h.Fund}|{h.Trophies}|{h.Garage}|{h.Plunger}|{guns}|{_night.Crew}|{_night.CurrentPhase}|{_night.MooseBar}";
        if (now == _shown) return;
        _shown = now;

        bool moose = h.Has(Trophy.Moose);
        _moose.SetActive(moose);
        _wanted.SetActive(!moose);
        _bench.SetActive(h.Garage);
        _wreck.SetActive(!h.Garage);
        _flicker.enabled = !h.Garage;
        _garage.intensity = h.Garage ? 11f : 4.5f;
        for (int i = 0; i < _rack.Count; i++) _rack[i].SetActive(h.Garage && i < guns);
        _goal.text = !h.Garage
            ? $"THE GARAGE IS A WRECK\n<size=70%>{(moose ? "<color=#6BFF9E>MOOSE HEAD</color>" : "MOOSE HEAD")}   +   {(h.Fund >= _night.GarageCost ? "<color=#6BFF9E>" : "")}${_night.GarageCost}{(h.Fund >= _night.GarageCost ? "</color>" : "")}</size>"
            : $"PLUNGER GUN   ${_night.PlungerCost}\n<size=70%><color=#F7F2FF>YANKS THINGS AND PEOPLE   ·   CREW HAS ${h.Fund}</color></size>";
        _door.text = _night.CurrentPhase == NightPhase.Run ? "BACK FROM THE CRAWL" : host ? "OUT TO THE TAXI" : "THE HOST LEADS THE WAY";
        DrawMap(city);
    }

    void DrawMap(CityGenerator city)
    {
        _title.text = $"{city.Theme.displayName.ToUpperInvariant()}\n<size=45%><color=#FFC45C>NIGHT {_night.Night.Number}   ·   BRING HOME ${_night.MoneyGoal}</color></size>";
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < city.Bars.Count; i++)
        {
            var bar = _night.Concept(i);
            var special = Drinks.Get(bar.Special);
            string hint = Drinks.Hint(special.Move);
            text.Append($"<b><color=#{ColorUtility.ToHtmlStringRGB(Color.Lerp(city.Bars[i].NeonColor, Color.white, .35f))}>{i + 1}  {bar.Name}</color></b>");
            if (bar.Night != HouseNight.None) text.Append($"  <color=#FFC45C>{bar.NightRule}</color>");
            text.Append($"\n<color=#D8D0E6>{special.Name}, {char.ToLowerInvariant(hint[0])}{hint.Substring(1)}");
            foreach (var good in bar.Goods) text.Append("  ·  " + BarGoods.Get(good).Name);
            text.Append("</color>\n");
            if (i == _night.MooseBar) text.Append("<b><color=#FF7A5C>MOOSE HEAD ON THE WALL</color></b>\n");
        }
        _bars.text = text.ToString();

        if (_pins != null) Destroy(_pins.gameObject);
        _pins = new GameObject("Pins").transform;
        _pins.SetParent(_map, false);
        _pins.localPosition = new Vector3(.82f, 0f, 0f);
        if (_layout == null || _layout.root == null || _layout.seed != city.Seed) return;
        float scale = 1.42f / Mathf.Max(_layout.MaxX, _layout.MaxZ);
        Vector2 On(Vector3 world) { var p = _layout.Flat(world); return new Vector2((p.x - _layout.MaxX * .5f) * scale, (p.z - _layout.MaxZ * .5f) * scale); }
        Material road = Slot("road", new Color(.30f, .42f, .50f), .1f);
        void Line(Vector2 a, Vector2 b)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_pins, false);
            go.transform.localPosition = new Vector3((a.x + b.x) * .5f, (a.y + b.y) * .5f, .012f);
            go.transform.localScale = new Vector3(Mathf.Abs(b.x - a.x) + .022f, Mathf.Abs(b.y - a.y) + .022f, .006f);
            go.GetComponent<Renderer>().sharedMaterial = road;
        }
        float hx = _layout.MaxX * .5f * scale, hz = _layout.MaxZ * .5f * scale;
        foreach (float x in _layout.xs) { float at = x * scale - hx; Line(new Vector2(at, -hz), new Vector2(at, hz)); }
        foreach (float z in _layout.zs) { float at = z * scale - hz; Line(new Vector2(-hx, at), new Vector2(hx, at)); }
        void Pin(Vector3 world, string label, Color color, float size)
        {
            var p = On(world);
            Text(_pins, new Vector3(p.x, p.y, -.01f), new Vector2(.6f, .16f), size, color, TextAlignmentOptions.Center).text = label;
        }
        for (int i = 0; i < city.Bars.Count; i++) Pin(city.Bars[i].transform.position, (i + 1).ToString(), i == _night.MooseBar ? new Color(1f, .48f, .36f) : Color.Lerp(city.Bars[i].NeonColor, Color.white, .35f), .17f);
        if (city.Home != null) Pin(city.Home.position, "HOME", UIKit.Good, .105f);
        if (city.SpawnPoints.Count > 0) Pin(city.SpawnPoints[0].position, "TAXI", UIKit.Amber, .105f);
    }
}
