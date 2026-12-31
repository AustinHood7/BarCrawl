using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The crew's house as a place: one big room with a kitchen, a dressing corner and a shop corner, and the garage next door, far from the city. Every machine builds its own
/// when a night with a house begins and redraws it from the host's replicated state (<see cref="NightManager.HouseNow"/>), so there
/// is nothing here to sync or to clean up when somebody leaves. The front door leads to the taxi, wherever that is tonight.
/// </summary>
public sealed partial class CrewHouse : MonoBehaviour
{
    static readonly Vector3 Origin = new(900f, -60f, 0f);
    const float W = 8f, D = 5.8f, H = 3.4f, G0 = 8.2f, G1 = 15.4f;   // half width / depth, ceiling, the garage's span along x

    NightManager _night;
    CityLayout _layout;
    readonly Transform[] _spawns = new Transform[4], _arrivals = new Transform[4];
    readonly List<(HouseSpot spot, Vector3 at)> _spots = new();
    readonly List<Object> _made = new();
    GameObject _moose, _wanted, _wreck, _bench;
    readonly List<GameObject> _rack = new();
    static readonly HouseSpot[] Tools = { HouseSpot.Cameras, HouseSpot.Leashes, HouseSpot.Whistles, HouseSpot.Fingers, HouseSpot.Horns, HouseSpot.Extinguishers };
    readonly List<(Loot item, int place, GameObject go)> _tools = new();
    readonly Transform[] _cards = new Transform[3];
    readonly List<GameObject> _dealt = new();
    GameObject _jukebox, _goose;
    AudioSource _music;
    readonly Dictionary<Loot, Transform> _hats = new();
    TextMeshPro _shelf;
    Light _garage;
    LightFlicker _flicker;
    Transform _map, _pins;
    TextMeshPro _title, _bars, _goal, _door;
    float _next;
    string _shown;
    const float FridgeX = -3.45f, BenchX = 11.8f;
    const float HatA = 6.15f, HatB = 7.2f, ShopZ = 3.3f;
    Transform _fridge;
    int _hung = -1;
    readonly List<Object> _prints = new();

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
    void OnDestroy() { foreach (var o in _made) if (o != null) Destroy(o); foreach (var o in _prints) if (o != null) Destroy(o); foreach (var o in _drawn) if (o != null) Destroy(o); }

    public Transform Spawn(int slot) => _spawns[slot % _spawns.Length];
    /// <summary>Just inside the front door: friends who come over.</summary>
    public Transform Arrival(int slot) => _arrivals[slot % _arrivals.Length];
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

    Renderer Block(string name, float x0, float x1, float y0, float y1, float z0, float z1, Material m, bool solid = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, (z0 + z1) * .5f);
        go.transform.localScale = new Vector3(x1 - x0, y1 - y0, z1 - z0);
        go.GetComponent<Renderer>().sharedMaterial = m;
        if (!solid) DestroyImmediate(go.GetComponent<Collider>());
        return go.GetComponent<Renderer>();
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

    // Down until its lowest point is at this height.
    void Rest(Transform t, float y)
    {
        float low = float.MaxValue;
        foreach (var r in t.GetComponentsInChildren<Renderer>()) low = Mathf.Min(low, r.bounds.min.y);
        t.position += Vector3.up * (transform.position.y + y - low);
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
    TextMeshPro Text(Transform parent, Vector3 at, Vector2 size, float height, Color color, TextAlignmentOptions align, UIKit.Face face = UIKit.Face.Sign)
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
        Block("Floor", -W, G0, -.3f, -.012f, -D, D, floor);
        Put("Interior/Int_HBoards", 0f, 0f, 0f, 0f, false);
        Block("FloorTop", -W, W, -.04f, 0f, -D, D, floor).enabled = false;   // the boards are only for the eye
        Block("Sill", W, G0, -.04f, .004f, -1.5f, 1.5f, trim, false);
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
        void Panels(float x, float z, float yaw, float length)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(length));
            var along = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            for (int i = 0; i < n; i++)
            {
                var at = new Vector3(x, 0f, z) + along * (length * ((i + .5f) / n - .5f));
                Put("Interior/Int_HPanel", at.x, 0f, at.z, yaw, false).localScale = new Vector3(length / n, 1f, 1f);
            }
        }
        Panels(-W, 0f, 90f, 2f * D); Panels(0f, D, 180f, 2f * W);
        Panels((-W - .73f) * .5f, -D, 0f, W - .73f); Panels((W + .73f) * .5f, -D, 0f, W - .73f);
        Panels(W, (-D - open - .07f) * .5f, -90f, D - open - .07f); Panels(W, (D + open + .07f) * .5f, -90f, D - open - .07f);
        foreach (float x in new[] { -4f, 0f, 4f }) Block("Beam", x - .1f, x + .1f, H - .22f, H, -D, D, low, false);
        Block("CrownW", -W, -W + .09f, H - .12f, H, -D, D, trim, false); Block("CrownE", W - .09f, W, H - .12f, H, -D, D, trim, false);
        Block("CrownN", -W, W, H - .12f, H, D - .09f, D, trim, false); Block("CrownS", -W, W, H - .12f, H, -D, -D + .09f, trim, false);

        // A corner of its own for what happens there: short walls and a change of floor, nothing you could get stuck behind.
        void Divider(float x, float z0, float z1, bool south)
        {
            Block("Divider", x - .08f, x + .08f, 0f, H, z0, z1, wall);
            float end = south ? z1 : z0;
            Block("DividerPost", x - .12f, x + .12f, 0f, H, end - .10f, end + .10f, trim, false);
            float length = z1 - z0 - .12f, middle = (z0 + z1) * .5f + (south ? -.05f : .05f);
            Panels(x - .08f, middle, -90f, length); Panels(x + .08f, middle, 90f, length);
        }
        Divider(2.75f, -D, -3.9f, true);    // the dressing corner
        Divider(4.35f, 4.4f, D, false);     // the machine's
        Put("Interior/Int_HTiles", -W + 2.5f, 0f, D - 1.9f, 0f, false);
        Block("KitchenBeam", -W, -2.92f, H - .42f, H - .02f, D - 3.88f, D - 3.70f, trim, false);
        Block("KitchenPost", -3.08f, -2.90f, 0f, H, D - 3.88f, D - 3.70f, trim);
        void Window(float x, float y, float z, float yaw) { Put("Interior/Int_HWindow", x, y, z, yaw, false); }
        Window(1.76f, 2.02f, -D, 0f); Window(-W, 2.02f, 3.75f, 90f);

        // Front door.
        System.Func<string, Material> doorPaint = s => s is "Copper" or "Brass" ? Slot("brass", new Color(.74f, .54f, .29f), .6f) : s == "Black" ? Slot("black", new Color(.09f, .08f, .08f), .4f) : s == "Teal" ? Slot("teal", new Color(.10f, .34f, .32f), .35f) : Slot("walnut", new Color(.34f, .18f, .09f), .35f);
        var door = Put("Interior/Int_DiveDoor", 0f, 0f, -D + .1f, 0f, slot: doorPaint);
        door.localScale = new Vector3(1.35f, 1.02f, 1f);
        foreach (int s in new[] { -1, 1 }) Block("DoorJamb", s * .66f - .07f, s * .66f + .07f, 0f, 2.5f, -D, -D + .16f, trim, false);
        Block("DoorTop", -.73f, .73f, 2.44f, 2.58f, -D, -D + .16f, trim, false);
        _door = Text(Facing(0f, 2.8f, -D + .06f, 0f), Vector3.zero, new Vector2(4f, .4f), .24f, UIKit.Good, TextAlignmentOptions.Center);
        Put("Interior/Int_HMat", 0f, 0f, -D + .62f, 180f, false);
        Put("Painted/TrashBags", G0 + .9f, 0f, D - .9f, 30f, scale: .9f);
        _spots.Add((HouseSpot.Door, new Vector3(0f, 0f, -D + .9f)));
        Text(Facing(4.35f, 2.86f, -D + .06f, 0f), Vector3.zero, new Vector2(1.8f, .3f), .22f, UIKit.Amber, TextAlignmentOptions.Center).text = "WARDROBE";
        _spots.Add((HouseSpot.Wardrobe, new Vector3(4.35f, 0f, -D + 1.35f)));
        Put("Interior/Int_HRail", 4.35f, 0f, -D + .04f, 0f);
        Put("Interior/Int_HRunner", 5.1f, 0f, -D + 1.75f, 0f, false);
        Put("Interior/Int_HMirror", W - .03f, 0f, -D + 2.05f, -90f);
        Lamp(4.6f, 2.5f, -D + 1.7f, new Color(1f, .82f, .62f), 9f, 5f); Lamp(W - .9f, 1.6f, -D + 2.05f, new Color(1f, .85f, .62f), 3f, 2.6f);

        // The phone: friends in, or off to theirs.
        Material red = Paint("phone", new Color(.62f, .10f, .09f), .5f), dark = Slot("black", new Color(.09f, .08f, .08f), .4f), pale = Paint("dial", new Color(.80f, .74f, .60f), .4f);
        Block("Phone", -1.31f, -1.05f, 1.30f, 1.66f, -D, -D + .10f, red, false);
        Block("Dial", -1.24f, -1.12f, 1.36f, 1.50f, -D + .10f, -D + .115f, pale, false);
        Block("Handset", -1.36f, -1.00f, 1.60f, 1.66f, -D + .10f, -D + .17f, dark, false);
        Block("Earpiece", -1.37f, -1.28f, 1.54f, 1.66f, -D + .09f, -D + .17f, dark, false);
        Block("Mouthpiece", -1.08f, -.99f, 1.54f, 1.66f, -D + .09f, -D + .17f, dark, false);
        Text(Facing(-1.18f, 1.84f, -D + .06f, 0f), Vector3.zero, new Vector2(1.2f, .2f), .13f, UIKit.Amber, TextAlignmentOptions.Center).text = "CALL FRIENDS";
        _spots.Add((HouseSpot.Phone, new Vector3(-1.3f, 0f, -D + 1f)));

        // Fireplace, with room for something big above it.
        Put("Interior/Int_PFireplace", 0f, 0f, D, 180f, scale: 1.15f);
        _moose = Put("Interior/Int_HMoose", 0f, 2.42f, D - .01f, 180f, false).gameObject;
        _wanted = new GameObject("Wanted");
        _wanted.transform.SetParent(transform, false);
        var empty = Facing(0f, 2.55f, D - .03f, 180f);
        empty.SetParent(_wanted.transform, true);
        Text(empty, Vector3.zero, new Vector2(2.4f, .7f), .17f, new Color(1f, .85f, .6f), TextAlignmentOptions.Center).text = "SOMETHING BIG\nGOES HERE";
        // The other two don't hang on walls.
        _jukebox = Put("Interior/Int_HJukebox", 1.9f, 0f, D - .42f, 180f).gameObject;
        _music = JukeboxLife.Music(_jukebox.transform, .16f);
        _music.maxDistance = 14f;
        _goose = Put("Interior/Int_HGoose", -1.2f, 0f, -1f, 0f, false).gameObject;
        _goose.AddComponent<HouseGoose>().Path = new[] { new Vector3(-1.2f, 0f, -1f), new Vector3(1.6f, 0f, -1.1f), new Vector3(2.4f, 0f, -3.1f), new Vector3(.2f, 0f, -3f), new Vector3(-2.5f, 0f, -3.2f), new Vector3(-2.3f, 0f, -.4f), new Vector3(-2.2f, 0f, 1.2f) };
        _jukebox.SetActive(false); _goose.SetActive(false);
        Put("Interior/Int_PTrophies", -1.55f, 1.5f, D - .02f, 180f, false);
        Put("Interior/Int_PFramesB", -1.75f, 2.25f, D - .03f, 180f, false);
        // The late film. After a night when something showed itself there's nothing on but snow.
        var tv = Put("Interior/Int_PTV", 2.62f, 2.72f, D - .5f, 188f, false);
        tv.gameObject.AddComponent<HouseTV>();
        Put("Interior/Int_PRug", 0f, .004f, 3f, 0f, false, 1.25f);
        Put("Interior/Int_PSofa", 0f, 0f, 1.15f, 0f);
        Put("Interior/Int_HArmchair", 2.35f, 0f, 3.15f, -100f);
        Put("Interior/Int_HArmchair", -2.05f, 0f, 3.35f, 108f);
        Put("Interior/Int_HCoffee", .1f, 0f, 2.75f, 6f);
        Put("Interior/Int_HFloorLamp", 3.75f, 0f, 3.95f);
        Lamp(3.6f, 1.75f, 3.75f, new Color(1f, .74f, .40f), 7f, 4.2f);
        foreach (var at in new[] { new Vector2(-2f, .4f), new Vector2(2f, .4f), new Vector2(2f, -3.6f) })   // from beam to beam
            Put("Interior/Int_HBulbs", at.x, H - .2f, at.y, 0f, false).localScale = new Vector3(3.84f / 3.6f, 1f, 1f);

        // Keg corner.
        Put("Interior/Int_PKegs", -W + .72f, 0f, D - .55f, 150f);
        Put("Interior/Int_HKitchen", -5.33f, 0f, D, 180f);
        Put("Interior/Int_HIsland", -5.15f, 0f, D - 2.55f, 180f);
        foreach (float x in new[] { -5.6f, -4.7f }) Put("Interior/Int_Stool", x, 0f, D - 3.2f, 20f * x);
        Put("Interior/Int_PNeonMug", -W + .72f, 2.15f, D - .04f, 180f, false);
        Put("Interior/Int_PCrates", -W + .4f, 0f, 3.1f, 90f);
        _spots.Add((HouseSpot.Keg, new Vector3(-W + 1.35f, 0f, D - 1.2f)));

        // The map.
        Put("Interior/Int_HMapBoard", -W + .06f, 1.98f, -.9f, 90f, false);
        _map = Facing(-W + .14f, 1.98f, -.9f, 90f);
        _title = Text(_map, new Vector3(-.80f, .66f, 0f), new Vector2(1.55f, .36f), .22f, UIKit.Text, TextAlignmentOptions.TopLeft);
        _bars = Text(_map, new Vector3(-.80f, -.21f, 0f), new Vector2(1.55f, 1.26f), .078f, UIKit.Text, TextAlignmentOptions.TopLeft, UIKit.Face.SignBody);
        _bars.enableAutoSizing = true; _bars.fontSizeMin = .4f; _bars.fontSizeMax = .8f;
        _spots.Add((HouseSpot.Map, new Vector3(-W + 1.3f, 0f, .1f)));

        // A steel locker for what came home in one piece.
        Material steel = Paint("locker", new Color(.20f, .33f, .35f), .45f, .8f), seam = Slot("black", new Color(.09f, .08f, .08f), .4f);
        Block("Locker", -W, -W + .52f, 0f, 1.95f, -4.05f, -3.1f, steel);
        Block("LockerSeam", -W + .52f, -W + .525f, .08f, 1.87f, -3.585f, -3.565f, seam, false);
        foreach (float z in new[] { -3.81f, -3.34f })
            for (int k = 0; k < 3; k++) Block("LockerVent", -W + .52f, -W + .525f, 1.56f + .08f * k, 1.59f + .08f * k, z - .12f, z + .12f, seam, false);
        foreach (float z in new[] { -3.66f, -3.49f }) Block("LockerHandle", -W + .52f, -W + .56f, .95f, 1.12f, z - .015f, z + .015f, Slot("brass", new Color(.74f, .54f, .29f), .6f), false);
        Text(Facing(-W + .12f, 2.14f, -3.575f, 90f), Vector3.zero, new Vector2(1.2f, .24f), .17f, UIKit.Amber, TextAlignmentOptions.Center).text = "LOCKER";
        Put("Interior/Int_HBookcase", 3.3f, 0f, D - .02f, 180f);
        _spots.Add((HouseSpot.Locker, new Vector3(-W + 1.4f, 0f, -3.575f)));

        // Where to go tonight: one card per city, the chosen one lit.
        for (int i = 0; i < 3; i++)
        {
            _cards[i] = Facing(-W + .05f, 2.68f - .62f * i, 1.52f, 90f);
            _cards[i].name = "Card" + i;
        }

        MakeCase();

        // What the crew found out there: things to take along, a place for each kind, two boards for spares. Hats to keep.
        Put("Interior/Int_HShelf", -3.6f, 1.12f, -D + .02f, 0f, false).localScale = new Vector3(1.32f, 1f, 1f);
        _shelf = Text(Facing(-3.6f, 2.45f, -D + .06f, 0f), Vector3.zero, new Vector2(3.4f, .4f), .13f, UIKit.Amber, TextAlignmentOptions.Center);
        for (int i = 0; i < Tools.Length; i++)
        {
            float x = -4.8f + .48f * i;
            for (int k = 0; k < 2; k++)
            {
                float y = 1.12f + (k == 0 ? .52f : 0f);
                var tool = Put(LootTable.Get(NightManager.OnShelf(Tools[i])).Model, x, y + .1f, -D + .19f, 0f, false);
                // Too long to lie across the board: stood up against the wall.
                if (Tools[i] == HouseSpot.Fingers) { tool.localRotation = Quaternion.Euler(-82f, 0f, 0f); tool.localScale = Vector3.one * .62f; }
                if (Tools[i] == HouseSpot.Extinguishers) tool.localScale = Vector3.one * .82f;
                Rest(tool, y + .025f);
                tool.gameObject.SetActive(false);
                _tools.Add((NightManager.OnShelf(Tools[i]), k, tool.gameObject));
            }
            _spots.Add((Tools[i], new Vector3(x, 0f, -D + 1f)));
        }
        foreach (float x in new[] { HatA, HatB }) Put("Interior/Int_HHats", x, 0f, -D + .5f);
        int arm = 0;
        for (int i = 1; i < LootTable.Count; i++)
        {
            if (!LootTable.Get((Loot)i).Worn) continue;
            // The two whole heads on top, everything else on the arms.
            bool whole = (Loot)i is Loot.StatueHead or Loot.DogHead;
            float a = Mathf.PI * (.25f + .5f * (arm / 2)), reach = whole ? 0f : .25f, x = whole ? (Loot)i == Loot.StatueHead ? HatA : HatB : arm % 2 == 0 ? HatA : HatB;
            var hat = Put(LootTable.Get((Loot)i).Model, x + reach * Mathf.Cos(a), whole ? 2.0f : 1.61f, -D + .5f + reach * Mathf.Sin(a), 0f, false);
            hat.gameObject.SetActive(false);
            _hats[(Loot)i] = hat;
            if (!whole) arm++;
        }
        _spots.Add((HouseSpot.Hats, new Vector3((HatA + HatB) * .5f, 0f, -D + 1.35f)));

        // The fridge, with the best of every night on it.
        Put("Interior/Int_HFridge", FridgeX, 0f, D - .02f, 180f);
        _fridge = Facing(FridgeX, 0f, D - .745f, 180f);
        _spots.Add((HouseSpot.Fridge, new Vector3(FridgeX, 0f, D - 1.5f)));

        // What bottle caps are for.
        Put("Interior/Int_HVending", W - .02f, 0f, ShopZ, -90f);
        Lamp(W - 1.1f, 1.7f, ShopZ, new Color(1f, .45f, .75f), 5f, 3.8f);
        _spots.Add((HouseSpot.Machine, new Vector3(W - 1.7f, 0f, ShopZ)));
        Put("Interior/Int_HSign", W, 2.72f, ShopZ, -90f, false);
        Text(Facing(W - .115f, 2.72f, ShopZ, -90f), Vector3.zero, new Vector2(1.7f, .4f), .30f, new Color(1f, .86f, .55f), TextAlignmentOptions.Center).text = "UPGRADES";
        Put("Interior/Int_HRunner", W - 1.75f, 0f, ShopZ, 90f, false);

        // The rest of a house nobody cleans.
        Put("Interior/Int_PPoolTable", -4.6f, 0f, -1.55f, 90f);
        Put("Interior/Int_PCueRack", 2.63f, 1.45f, -4.75f, -90f, false);
        Put("Interior/Int_PJukebox", 5.4f, 0f, D - .42f, 180f);
        Put("Interior/Int_PPinball", W - 1.0f, 0f, D - .85f, 180f);
        Put("Interior/Int_PDartboard", -W + .02f, 1.75f, -4.62f, 90f, false);
        Put("Interior/Int_PArcadeA", -W + 1.1f, 0f, -D + .45f, 0f);
        Put("Interior/Int_PNeonBolt", 4.43f, 2.2f, 5.1f, 90f, false);
        Put("Interior/Int_PPennants", -5.9f, H - .25f, -3.6f, 0f, false); Put("Interior/Int_PPennants", 6f, H - .25f, .3f, 0f, false);
        foreach (var p in new[] { new Vector2(-5.15f, D - 2.5f), new Vector2(-4.6f, -1.55f), new Vector2(5.2f, -.6f) }) Put("Interior/Int_DivePendant", p.x, H, p.y, 0f, false, slot: LampPaint);
        Lamp(-5.15f, 2.4f, D - 2.4f, new Color(1f, .84f, .60f), 11f, 7.5f); Lamp(5.2f, 2.4f, -.6f, warm, 12f, 8.5f); Lamp(-4.9f, 2.4f, -1.5f, new Color(1f, .82f, .58f), 14f, 9f);
        Lamp(-.4f, 2.6f, -2.8f, new Color(1f, .8f, .58f), 9f, 7f);
        Lamp(0f, 1.1f, D - 1.2f, new Color(1f, .45f, .14f), 6f, 6.5f).gameObject.AddComponent<LightFlicker>();
        Lamp(0f, 2.4f, 2.9f, new Color(1f, .8f, .58f), 4f, 4f);

        // Garage.
        Material sheet = Slot("sheet", new Color(.42f, .44f, .45f), .4f);
        var shutter = Put("Painted/R_Shutter", G1 - .02f, 0f, -1.2f, -90f, false, slot: s => sheet);
        shutter.localScale = new Vector3(4.6f, 1.05f, 1f);
        _bench = Put("Interior/Int_HWorkbench", BenchX, 0f, D - .02f, 180f).gameObject;
        _wreck = Put("Interior/Int_HWreck", BenchX, 0f, D - .05f, 180f).gameObject;
        Put("Painted/A_TyreStack", G1 - 1f, 0f, D - .8f, 40f);
        Put("Painted/A_PalletStack", G0 + .9f, 0f, -D + .8f, 8f);
        Put("Interior/Int_PMotorbike", 12.2f, 0f, -2.9f, 20f);
        _goal = Text(Facing(BenchX, 2.68f, D - .04f, 180f), Vector3.zero, new Vector2(5.4f, .7f), .27f, UIKit.Amber, TextAlignmentOptions.Center);
        _garage = Lamp(BenchX, 2.7f, 2.2f, new Color(.80f, .92f, 1f), 10f, 10f);
        Lamp(BenchX + .2f, 2.5f, -2.4f, new Color(1f, .72f, .45f), 4f, 7f);
        _flicker = _garage.gameObject.AddComponent<LightFlicker>();
        _spots.Add((HouseSpot.Bench, new Vector3(BenchX, 0f, D - 1.5f)));
        for (int i = 0; i < 4; i++)
        {
            var gun = Put("Interior/Int_HPlungerGun", BenchX - .45f, 1.18f + .22f * i, D - .16f, 90f, false);
            gun.gameObject.SetActive(false);
            _rack.Add(gun.gameObject);
        }

        // On your feet in front of the couch's back, looking at the wall that needs filling.
        for (int i = 0; i < 4; i++)
        {
            _spawns[i] = new GameObject("Spawn_" + i).transform;
            _spawns[i].SetParent(transform, false);
            _spawns[i].SetLocalPositionAndRotation(new Vector3(-2.1f + 1.4f * i, 1.05f, -2f), Quaternion.identity);
            _arrivals[i] = new GameObject("Arrival_" + i).transform;
            _arrivals[i].SetParent(transform, false);
            _arrivals[i].SetLocalPositionAndRotation(new Vector3(-1.5f + .85f * i, 1.05f, -D + 1.45f), Quaternion.identity);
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
        if (_hung != _night.PhotoVersion) { _hung = _night.PhotoVersion; HangPhotos(); _shown = null; }
        var city = _night.City;
        if (city == null || !city.HasCity) return;
        int guns = 0;
        foreach (var p in NetworkPlayer.All) if (p != null && p.PlungerAtHome) guns++;
        var h = _night.HouseNow;
        bool host = Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsServer;
        string now = $"{_night.Core}|{city.Seed}|{_night.Night.Number}|{h.Fund}|{h.Trophies}|{h.Garage}|{h.Plunger}|{guns}|{h.Found}|{h.Shelf}|{_night.Crew}|{_night.CurrentPhase}|{_night.BarsFound}|{_night.TrophyBar}|{_night.Offers.A.Seed}|{_night.Offers.B.Seed}|{_night.Offers.C.Seed}|{_night.GooseHome.HasValue}|{PlanStamp()}";
        if (now == _shown) return;
        _shown = now;

        bool moose = h.Has(Trophy.Moose);
        _moose.SetActive(moose);
        _wanted.SetActive(!moose);
        _goose.SetActive(h.Has(Trophy.Goose));
        bool music = h.Has(Trophy.Jukebox);
        if (_jukebox.activeSelf != music) _jukebox.SetActive(music);
        if (music && !_music.isPlaying) _music.Play();
        _bench.SetActive(h.Garage);
        _wreck.SetActive(!h.Garage);
        _flicker.enabled = !h.Garage;
        _garage.intensity = h.Garage ? 11f : 4.5f;
        for (int i = 0; i < _rack.Count; i++) _rack[i].SetActive(h.Garage && i < guns);
        foreach (var (item, place, go) in _tools) go.SetActive(place < h.Count(item));
        foreach (var hat in _hats) hat.Value.gameObject.SetActive(h.HasFound(hat.Key));
        _shelf.text = h.Shelf != 0 ? "TAKE WHAT YOU NEED" : System.Array.Exists(Tools, t => _night.HouseNow.HasFound(NightManager.OnShelf(t))) ? "SOMEBODY LOST IT ALL" : "FINDS GO HERE";
        _goal.text = !h.Garage
            ? $"THE GARAGE IS A WRECK\n<size=70%>{(_night.AnyTrophy ? "<color=#A8D661>SOMETHING STOLEN</color>" : "SOMETHING STOLEN")}   +   {(h.Fund >= _night.GarageCost ? "<color=#A8D661>" : "")}${_night.GarageCost}{(h.Fund >= _night.GarageCost ? "</color>" : "")}</size>"
            : $"PLUNGER GUN   ${_night.PlungerCost}\n<size=70%><color=#FFF1D5>YANKS THINGS AND PEOPLE   ·   CREW HAS ${h.Fund}</color></size>";
        _door.text = _night.CurrentPhase == NightPhase.Run ? "BACK FROM THE CRAWL" : host ? _night.Core ? "OUT TO THE FIRST BAR" : "OUT TO THE TAXI" : "THE HOST LEADS THE WAY";
        DrawMap(city);
        DealCards(city);
        DrawPlan();
    }

    Material _secret;
    // Painted models bring their own colour, so this has to be a plain one.
    Material Secret
    {
        get
        {
            if (_secret != null) return _secret;
            _secret = FlatLook.Make("Secret", new Color(.006f, .006f, .010f));
            _made.Add(_secret);
            return _secret;
        }
    }

    Material Card(string name, Color color) => Slot("card " + name, color, .15f);
    // What the city cards and the danger plate are written on. The room is dim over there, so it brings a little light of its own.
    Material Board(bool lit)
    {
        var wood = lit ? new Color(.40f, .23f, .14f) : new Color(.27f, .16f, .11f);
        return Slot(lit ? "card paper lit" : "card paper", wood, .15f, wood * .12f);
    }

    // City, twist, what there is to steal and what turns up in the streets. Nobody has seen it: just the shape of it.
    void DealCards(CityGenerator city)
    {
        foreach (var go in _dealt) if (go != null) Destroy(go);
        _dealt.Clear();
        var offers = _night.Offers;
        var h = _night.HouseNow;
        Material secret = Secret;
        for (int i = 0; i < offers.Count; i++)
        {
            var offer = offers[i];
            var theme = city.GetTheme(offer.Theme);
            bool on = i == _night.Chosen;
            var card = new GameObject("Deal").transform;
            card.SetParent(_cards[i], false);
            card.localRotation = Quaternion.Euler(0f, 0f, on ? 0f : i % 2 == 0 ? -1.2f : 1.4f);
            _dealt.Add(card.gameObject);
            if (_night.Core && offer.Kind != NightKind.None) { FillCard(card, offer, theme, on); continue; }
            Print(card, new Vector3(0f, 0f, .004f), new Vector2(1.05f, .605f), on ? Slot("card lit", UIKit.Amber, .2f, UIKit.Amber * 1.1f) : Card("edge", new Color(.52f, .35f, .21f)));
            Print(card, Vector3.zero, new Vector2(1.01f, .565f), Board(on));
            Text(card, new Vector3(-.02f, .215f, -.004f), new Vector2(.92f, .14f), .13f, on ? UIKit.Text : new Color(.82f, .72f, .60f), TextAlignmentOptions.Left).text = theme.displayName.ToUpperInvariant();
            if (!_night.Core) { Text(card, new Vector3(-.02f, .02f, -.004f), new Vector2(.92f, .16f), .052f, UIKit.Muted, TextAlignmentOptions.Left, UIKit.Face.SignBody).text = theme.tagline; continue; }
            Text(card, new Vector3(-.02f, .125f, -.004f), new Vector2(.92f, .07f), .062f, offer.Twist == Twist.None ? UIKit.Muted : UIKit.Amber, TextAlignmentOptions.Left).text = Twists.Name(offer.Twist);
            Text(card, new Vector3(-.02f, .070f, -.004f), new Vector2(.92f, .05f), .036f, new Color(.88f, .80f, .68f), TextAlignmentOptions.Left, UIKit.Face.SignBody).text = Twists.Does(offer.Twist);
            var trophy = NightManager.TrophyOf(theme);
            bool have = h.Has(trophy);
            Text(card, new Vector3(-.02f, .018f, -.004f), new Vector2(.92f, .05f), .036f, have ? UIKit.Good : new Color(1f, .48f, .36f), TextAlignmentOptions.Left, UIKit.Face.SignBody).text =
                have ? $"You have the {NightManager.TrophyName(trophy)}" : $"Steal the {NightManager.TrophyName(trophy)}: {NightManager.TrophyGives(trophy)}";
            var finds = LootTable.Of(theme);
            for (int k = 0; k < finds.Length; k++)
            {
                bool known = h.HasFound(finds[k]);
                var item = Model(LootTable.Get(finds[k]).Model, card);
                if (!known)
                    foreach (var r in item.GetComponentsInChildren<Renderer>())
                    {
                        var mats = r.sharedMaterials;
                        for (int m = 0; m < mats.Length; m++) mats[m] = secret;
                        r.sharedMaterials = mats;
                    }
                item.localRotation = Quaternion.Euler(0f, 180f, 0f) * Quaternion.Euler(finds[k] is Loot.Finger ? -80f : 12f, finds[k] is Loot.Finger ? 0f : 24f, 0f);
                Print(card, new Vector3(-.38f + .19f * k, -.14f, -.002f), new Vector2(.17f, .20f), Card(k == finds.Length - 1 ? "rare" : "slot", k == finds.Length - 1 ? new Color(.42f, .30f, .10f) : new Color(.24f, .24f, .33f)));
                Fit(item, card.TransformPoint(new Vector3(-.38f + .19f * k, -.14f, -.05f)), .145f);
            }
        }
    }

    // As big as fits, in the middle of there.
    static void Fit(Transform item, Vector3 at, float size)
    {
        Bounds Box()
        {
            var b = new Bounds(); bool first = true;
            foreach (var r in item.GetComponentsInChildren<Renderer>()) if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
            return b;
        }
        var box = Box();
        item.localScale *= size / Mathf.Max(.01f, box.size.y, box.size.z);
        item.position += at - Box().center;
    }

    // Tonight's pick big on the freezer door, the older ones below it.
    void HangPhotos()
    {
        foreach (var o in _prints) if (o != null) Destroy(o);
        _prints.Clear();
        for (int i = 0; i < _night.Fridge.Count && i < 6; i++)
        {
            var photo = _night.Fridge[i];
            float w = i == 0 ? .50f : .335f;
            var at = i == 0 ? new Vector3(-.04f, 1.63f, 0f) : new Vector3(i % 2 == 1 ? -.23f : .15f, 1.14f - .31f * ((i - 1) / 2), 0f);
            var card = new GameObject("Print").transform;
            card.SetParent(_fridge, false);
            card.localPosition = at + Vector3.back * (.002f * i);
            card.localRotation = Quaternion.Euler(0f, 0f, ((photo.Info.Id * 37) % 13 - 6) * .9f);
            _prints.Add(card.gameObject);
            Print(card, new Vector3(0f, -.03f * w, 0f), new Vector2(w, w * .87f), Paper);
            var m = FlatLook.Make("Photo", new Color(.82f, .80f, .76f), photo.Texture);
            _prints.Add(m);
            Print(card, new Vector3(0f, .03f * w, -.002f), new Vector2(w * .92f, w * .69f), m);
            Print(card, new Vector3(0f, w * .41f, -.004f), new Vector2(.035f, .035f), Slot("magnet" + i % 3, i % 3 == 0 ? new Color(.85f, .2f, .2f) : i % 3 == 1 ? new Color(.95f, .75f, .2f) : new Color(.2f, .6f, .8f), .5f));
            if (i == 0) Text(card, new Vector3(0f, -w * .385f, -.004f), new Vector2(w * .95f, .08f), .026f, new Color(.16f, .13f, .20f), TextAlignmentOptions.Center, UIKit.Face.SignBody).text = $"<noparse>{photo.Info.Caption}</noparse>";
        }
    }

    Material _paper;
    Material Paper
    {
        get
        {
            if (_paper != null) return _paper;
            _paper = FlatLook.Make("Photo paper", new Color(.80f, .77f, .70f));
            _made.Add(_paper);
            return _paper;
        }
    }

    void Print(Transform card, Vector3 at, Vector2 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(card, false);
        go.transform.localPosition = at;
        go.transform.localScale = new Vector3(size.x, size.y, 1f);
        go.GetComponent<Renderer>().sharedMaterial = m;
        go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void DrawMap(CityGenerator city)
    {
        _title.text = $"{city.Theme.displayName.ToUpperInvariant()}\n<size=45%><color=#FFC45C>NIGHT {_night.Night.Number}{(_night.Night.Twist == Twist.None ? "" : "   ·   " + Twists.Name(_night.Night.Twist))}</color></size>";
        var text = new System.Text.StringBuilder();
        // Core Mode: you find out by walking in. Bars the crew has been in tonight get written down, for the rest of that night.
        if (_night.Core && _night.BarsFound == 0) text.Append(_night.InHouse ? "<b><color=#FFC45C>NOBODY'S WRITTEN ANY BARS DOWN YET</color></b>\n<color=#E0CCAE>Follow the lights and the music. Ask the barkeep</color>\n" : "<b>NO BARS FOUND</b>\n");
        for (int i = 0; i < city.Bars.Count; i++)
        {
            if (_night.Core && !_night.BarFound(i)) continue;
            var bar = _night.Concept(i);
            var special = Drinks.Get(bar.Special);
            string hint = Drinks.Hint(special.Move);
            text.Append($"<b><color=#{ColorUtility.ToHtmlStringRGB(Color.Lerp(city.Bars[i].NeonColor, Color.white, .35f))}>{i + 1}  {bar.Name}</color></b>");
            if (bar.Night != HouseNight.None) text.Append($"  <color=#FFC45C>{bar.NightRule}</color>");
            text.Append($"\n<color=#E0CCAE>{special.Name}, {char.ToLowerInvariant(hint[0])}{hint.Substring(1)}");
            foreach (var good in bar.Goods) text.Append("  ·  " + BarGoods.Get(good).Name);
            text.Append("</color>\n");
            if (i == _night.TrophyBar) text.Append(_night.TonightsTrophy == Trophy.Moose ? "<b><color=#FF7A5C>MOOSE HEAD ON THE WALL</color></b>\n" : "<b><color=#FF7A5C>JUKEBOX BY THE DOOR. IT WON'T STOP PLAYING</color></b>\n");
        }
        if (_night.Core) {
        // What only turns up here. What the crew hasn't had yet stays a secret.
        var finds = LootTable.Of(city.Theme);
        if (finds.Length > 0)
        {
            text.Append("<b><color=#A8D661>IN THESE STREETS</color></b>  ");
            for (int i = 0; i < finds.Length; i++) text.Append((i > 0 ? "  ·  " : "") + (_night.HouseNow.HasFound(finds[i]) ? LootTable.Get(finds[i]).Name : i == finds.Length - 1 ? "??? (rare)" : "???"));
            text.Append("\n");
        }
        if (_night.GooseHome is { } goose) text.Append($"<b><color=#FF7A5C>A GOOSE LIVES BY THE {goose.name.ToUpperInvariant().Replace("THE ", "")}. IT GIVES YOU AWAY</color></b>\n");
        if (LootTable.IsVillage(city.Theme)) text.Append("<b><color=#FF7A5C>THE FOUNDER'S STATUE WALKS HERE</color></b>\n");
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
            // Words stay inside the map and off its outermost streets.
            float half = label.Length * size * .2f, rim = label.Length > 2 ? .07f : .09f;
            p.x = Mathf.Clamp(p.x, half + .035f - hx, hx - half - .035f); p.y = Mathf.Clamp(p.y, rim - hz, hz - rim);
            Text(_pins, new Vector3(p.x, p.y, -.01f), new Vector2(.6f, .16f), size, color, TextAlignmentOptions.Center).text = label;
        }
        for (int i = 0; i < city.Bars.Count; i++) if (!_night.Core || _night.BarFound(i)) Pin(city.Bars[i].transform.position, (i + 1).ToString(), i == _night.TrophyBar ? new Color(1f, .48f, .36f) : Color.Lerp(city.Bars[i].NeonColor, Color.white, .35f), .17f);
        if (!_night.Core && _night.GooseHome is { } nest) Pin(_layout.World(nest.spot), "GOOSE", new Color(1f, .48f, .36f), .095f);
        if (city.Home != null) Pin(city.Home.position, "HOME", UIKit.Good, .085f);
        if (city.SpawnPoints.Count > 0) Pin(city.SpawnPoints[0].position, _night.Core ? "FIRST BAR" : "TAXI", UIKit.Amber, .105f);
    }
}
