using UnityEngine;

/// <summary>
/// One kind of city to crawl through (the "moons" of BarCrawl): palette, building scale, lamp and
/// neon colours, bar names and how often parks/alleys appear. <see cref="CityGenerator"/> reads it.
/// Built-in presets live in <see cref="BuiltInPresets"/>; BarCrawl → City → Create Theme Assets saves
/// them as editable assets in Assets/Resources/Cities.
/// </summary>
[CreateAssetMenu(menuName = "BarCrawl/City Theme", fileName = "CityTheme")]
public class CityTheme : ScriptableObject
{
    [Header("Identity")]
    public string displayName = "City";
    [TextArea] public string tagline = "";

    [Header("Ground")]
    public Color roadColor = new Color(0.07f, 0.07f, 0.08f);
    [Range(0f, 1f)] public float roadSmoothness = 0.75f;   // legacy: the road now uses Look → wetness / puddles (CityLook.WetRoad)
    public Color sidewalkColor = new Color(0.35f, 0.34f, 0.33f);
    public Color grassColor = new Color(0.07f, 0.16f, 0.06f);

    [Header("Buildings")]
    public Color[] facadeColors = { new Color(0.26f, 0.13f, 0.1f), new Color(0.3f, 0.3f, 0.31f), new Color(0.2f, 0.24f, 0.26f) };
    public Color trimColor = new Color(0.11f, 0.11f, 0.12f);
    public Vector2 buildingHeight = new Vector2(12f, 28f);
    [Tooltip("Added to buildingHeight for the boundary rows that wall the city in.")]
    public Vector2 boundaryExtraHeight = new Vector2(4f, 10f);
    public Vector2 lotWidth = new Vector2(6f, 10f);
    [Range(0f, 1f)] public float windowLitChance = 0.4f;
    public Color windowLitColor = new Color(1f, 0.78f, 0.45f);
    [Range(0f, 1f)] public float storefrontChance = 0.45f;

    [Header("Building kit (Resources/CityProps/Building)")]
    [Tooltip("Window styles picked per building: Classic, Twin, Modern, Arch. Repeat a name to weight it.")]
    public string[] windowStyles = { "Classic", "Twin", "Arch", "Sash", "Shutter" };
    [Tooltip("Relative odds of brick / concrete / plaster walls.")]
    public Vector3 wallMix = new Vector3(0.5f, 0.3f, 0.2f);
    [Tooltip("Chance that a building of 8+ floors steps back for its top floors.")]
    [Range(0f, 1f)] public float setbackChance = 0.3f;
    [Range(0f, 1f)] public float fireEscapeChance = 0.3f;
    [Range(0f, 1f)] public float rooftopChance = 0.6f;
    [Range(0f, 1f)] public float waterTowerChance = 0.25f;

    [Header("Lighting")]
    public Color lampColor = new Color(1f, 0.62f, 0.3f);
    public float lampIntensity = 60f;
    public Color[] neonColors = { new Color(1f, 0.2f, 0.7f), new Color(0.2f, 0.9f, 1f), new Color(0.7f, 0.3f, 1f) };
    public bool overrideAtmosphere = true;
    public Color ambientColor = new Color(0.08f, 0.08f, 0.14f);
    public Color fogColor = new Color(0.06f, 0.05f, 0.1f);
    [Range(0f, 0.1f)] public float fogDensity = 0.02f;

    [Header("Look")]
    [Tooltip("Clean flat-colour style (Schedule I-ish): walls are the facade colour with only a faint relief from the brick/concrete/plaster normal map, matte.")]
    public bool flatLook = true;
    [Range(0f, 1f)] public float wallRelief = 0.4f;
    [Tooltip("Post-processing grade (CityLook): bloom makes neon, bulbs and windows glow.")]
    public float bloomIntensity = 1.4f;
    public float bloomThreshold = 0.9f;
    [Tooltip("Split toning: shadows lean toward this colour, highlights toward the other.")]
    public Color shadowTint = new Color(0.35f, 0.45f, 0.75f);
    public Color highlightTint = new Color(1f, 0.75f, 0.5f);
    [Range(-100f, 100f)] public float splitBalance = 10f;
    [Range(-100f, 100f)] public float contrast = 15f;
    [Range(-100f, 100f)] public float saturation = 15f;
    public float postExposure = 0.4f;
    [Tooltip("Night sky: zenith colour, the city's light-pollution glow at the horizon, its height, stars.")]
    public Color skyZenith = new Color(0.01f, 0.012f, 0.03f);
    public Color skyGlow = new Color(0.35f, 0.18f, 0.25f);
    [Range(0.03f, 1f)] public float skyGlowHeight = 0.18f;
    [Range(0f, 1f)] public float stars = 0.5f;
    [Tooltip("Wet streets: how damp the asphalt is, and how much of it is puddles (they mirror the lights).")]
    [Range(0f, 1f)] public float wetness = 0.5f;
    [Range(0f, 1f)] public float puddles = 0.35f;
    [Tooltip("Soft cones of light under street lamps (0 = off).")]
    [Range(0f, 1f)] public float lampCones = 0.3f;

    [Header("Layout")]
    [Tooltip("Blocks across x and z (2..7). More blocks = a bigger, denser city; the ring road and boundary grow with it.")]
    public Vector2Int grid = new Vector2Int(4, 4);
    [Tooltip("Lot-area width of each block column (x), metres, random per column. Equal min/max = a uniform grid.")]
    public Vector2 blockWidth = new Vector2(26f, 26f);
    [Tooltip("Lot-area depth of each block row (z), metres, random per row. Min 18.")]
    public Vector2 blockDepth = new Vector2(26f, 26f);
    [Range(0, 4)] public int maxParks = 2;
    [Range(0f, 1f)] public float parkChance = 0.12f;
    [Range(0f, 1f)] public float alleyChance = 0.4f;
    [Range(0f, 1f)] public float parkedCarChance = 0.5f;
    [Tooltip("NPC cars driving the streets (host-simulated, synced).")]
    [Range(0, 40)] public int trafficCars = 16;
    [Tooltip("People walking the block sidewalks (cosmetic; groups outside bars come on top).")]
    [Range(0, 80)] public int pedestrians = 36;
    [Tooltip("Pedestrian personality weights: x calm, y timid, z grumpy (shove back), w filmer. Drunk people are always the drunk type.")]
    public Vector4 pedestrianMix = new Vector4(0.55f, 0.2f, 0.15f, 0.1f);
    [Range(0f, 1f)] public float taxiChance = 0.12f;
    public Color[] carColors = { new Color(0.9f, 0.22f, 0.5f), new Color(0.12f, 0.68f, 0.85f), new Color(0.55f, 0.3f, 0.9f), new Color(0.55f, 0.85f, 0.2f), new Color(0.88f, 0.88f, 0.9f), new Color(0.98f, 0.48f, 0.12f) };

    [Header("Variety")]
    [Tooltip("Skyline: lots near a random 'downtown core' are taller, far ones lower (0 = no clustering).")]
    [Range(0f, 1f)] public float heightClustering = 0.5f;
    [Tooltip("Chance a lot becomes a tower well above the height range (punches through the skyline).")]
    [Range(0f, 0.3f)] public float towerChance = 0.04f;
    [Tooltip("Chance a lot is a low 2-4 storey walk-up wedged between the others.")]
    [Range(0f, 0.5f)] public float lowriseChance = 0.12f;
    [Tooltip("Chance a lot is extra wide (a big building).")]
    [Range(0f, 0.5f)] public float wideLotChance = 0.1f;
    [Tooltip("Chance a tall building gets a stepped crown and spire.")]
    [Range(0f, 1f)] public float crownChance = 0.25f;
    [Tooltip("Chance a building block becomes an open plaza with one tower standing in it.")]
    [Range(0f, 0.5f)] public float plazaChance = 0.0f;

    [Header("Landmarks")]
    [Tooltip("One art-deco supertower with setbacks, a lit crown and a spire, on its own block (Midtown).")]
    public bool decoTower = false;
    [Tooltip("A billboard-covered intersection: huge glowing ad screens on the buildings around one corner.")]
    public bool billboardSquare = false;
    [Tooltip("An elevated subway line on steel columns down one street, with trains running on it.")]
    public bool elevatedTrain = false;
    [Tooltip("A triumphal arch in the first park.")]
    public bool parkArch = false;

    [Header("Street life")]
    [Tooltip("Multiplies how much curb clutter (meters, newspaper boxes, bags, racks) the dressing places.")]
    [Range(0f, 2f)] public float streetClutter = 1f;
    [Range(0f, 1f)] public float steamVentChance = 0.12f;
    [Tooltip("Subway entrances on street corners (railings + green globe lamps).")]
    [Range(0, 8)] public int subwayEntrances = 0;
    [Tooltip("Bumped when the built-in presets change: Create Theme Assets refreshes older saved assets.")]
    public int presetVersion = 0;
    public const int PresetVersion = 6;

    [Header("Bars")]
    public string[] barNames = { "THE BAR" };
    [Tooltip("The meeting-point bar by the taxi drop-off, where the crew gathers before the crawl.")]
    public string meetingBarName = "THE LOCAL";
    [Tooltip("Optional interior kit name for one distinctive stool, second from the right.")]
    public string accentStool;
    [Tooltip("Repeat these interior kit names from right to left, skipping the accent stool. Empty uses the stock stool.")]
    public string[] stoolVariants;

    // ─────────────────────────── presets ───────────────────────────


    // Three New York neighbourhoods. Names are generic (no real venues). Saved assets older than
    // PresetVersion are refreshed from these by BarCrawl → City → Create Theme Assets.
    public static CityTheme[] BuiltInPresets() => new[] { Midtown(), Brooklyn(), TheVillage() };

    static CityTheme Make(string name)
    {
        var t = CreateInstance<CityTheme>();
        t.name = name.Replace(" ", "");
        t.displayName = name;
        t.presetVersion = PresetVersion;
        return t;
    }

    /// <summary>Manhattan towers: tall, packed, setbacks, water towers, yellow cabs everywhere, steam from the street.</summary>
    public static CityTheme Midtown()
    {
        var t = Make("Midtown");
        t.tagline = "Towers to the clouds, steam from the street and a yellow cab on every corner.";
        t.roadColor = new Color(0.12f, 0.12f, 0.13f);
        t.roadSmoothness = 0.6f;
        t.sidewalkColor = new Color(0.5f, 0.49f, 0.48f);
        t.facadeColors = new[]
        {
            new Color(0.7f, 0.65f, 0.55f),  // limestone
            new Color(0.5f, 0.52f, 0.55f),  // grey stone
            new Color(0.36f, 0.42f, 0.52f), // steel-blue glass tower
            new Color(0.58f, 0.34f, 0.27f), // red brick
            new Color(0.34f, 0.35f, 0.39f), // dark granite
            new Color(0.78f, 0.74f, 0.64f), // cream terracotta
        };
        t.trimColor = new Color(0.3f, 0.3f, 0.32f);
        t.buildingHeight = new Vector2(20f, 50f);
        t.boundaryExtraHeight = new Vector2(8f, 20f);
        t.lotWidth = new Vector2(5.5f, 9f);
        t.windowStyles = new[] { "Modern", "Classic", "Ribbon", "Sash", "Twin", "Modern", "Classic" };
        t.wallMix = new Vector3(0.35f, 0.5f, 0.15f);
        t.setbackChance = 0.6f;
        t.fireEscapeChance = 0.35f;
        t.rooftopChance = 0.8f;
        t.waterTowerChance = 0.5f;
        t.windowLitChance = 0.5f;
        t.windowLitColor = new Color(1f, 0.92f, 0.75f);
        t.storefrontChance = 0.8f;
        t.lampColor = new Color(0.98f, 0.9f, 0.76f);   // LED street lights
        t.lampIntensity = 60f;
        t.neonColors = new[] { new Color(1f, 0.2f, 0.25f), new Color(1f, 0.85f, 0.3f), new Color(0.2f, 0.85f, 1f), new Color(1f, 0.25f, 0.75f), new Color(1f, 0.95f, 0.85f) };
        t.ambientColor = new Color(0.22f, 0.2f, 0.28f);
        t.fogColor = new Color(0.2f, 0.17f, 0.24f);
        t.fogDensity = 0.008f;                  // thin enough to see the supertower from across town
        // Look: cool blue shadows, warm-pink highlights, a magenta city glow, slick streets.
        t.bloomIntensity = 1.6f; t.bloomThreshold = 0.85f;
        t.shadowTint = new Color(0.3f, 0.4f, 0.8f); t.highlightTint = new Color(1f, 0.7f, 0.62f); t.splitBalance = 5f;
        t.contrast = 18f; t.saturation = 18f; t.postExposure = 0.45f;
        t.skyZenith = new Color(0.012f, 0.012f, 0.035f); t.skyGlow = new Color(0.4f, 0.19f, 0.32f); t.skyGlowHeight = 0.22f; t.stars = 0.25f;
        t.wetness = 0.6f; t.puddles = 0.4f; t.lampCones = 0.28f;
        t.grid = new Vector2Int(4, 6);           // long east-west blocks, short north-south streets
        t.blockWidth = new Vector2(34f, 46f);
        t.blockDepth = new Vector2(18f, 24f);
        t.heightClustering = 0.75f;
        t.towerChance = 0.08f;
        t.lowriseChance = 0.1f;
        t.wideLotChance = 0.18f;
        t.crownChance = 0.4f;
        t.plazaChance = 0.08f;
        t.decoTower = true;
        t.billboardSquare = true;
        t.maxParks = 1;
        t.parkChance = 0.05f;
        t.alleyChance = 0.3f;
        t.parkedCarChance = 0.6f;
        t.trafficCars = 32;
        t.pedestrians = 64;
        t.pedestrianMix = new Vector4(0.5f, 0.3f, 0.1f, 0.1f);   // busy, keeps its head down
        t.taxiChance = 0.5f;
        t.carColors = new[] { new Color(0.9f, 0.9f, 0.92f), new Color(0.62f, 0.64f, 0.68f), new Color(0.25f, 0.36f, 0.7f), new Color(0.8f, 0.16f, 0.14f), new Color(0.38f, 0.38f, 0.42f), new Color(0.2f, 0.55f, 0.6f) };
        t.streetClutter = 1.5f;
        t.steamVentChance = 0.45f;
        t.subwayEntrances = 4;
        t.barNames = new[] { "THE MARQUEE", "SKYLINE", "RUSH HOUR", "THE PENTHOUSE", "PIANO BAR", "THE TICKER", "NEON 42", "EXPRESS", "UPTOWN", "THE SPEAKEASY", "BIG APPLE", "STEAM ROOM" };
        t.meetingBarName = "THE CORNER";
        return t;
    }

    /// <summary>Brick walk-ups and old warehouses by the water: fire escapes, water towers, fog, bodegas.</summary>
    public static CityTheme Brooklyn()
    {
        var t = Make("Brooklyn");
        t.tagline = "Brick walk-ups, fire escapes and fog rolling off the river.";
        t.roadColor = new Color(0.14f, 0.13f, 0.13f);
        t.roadSmoothness = 0.5f;
        t.sidewalkColor = new Color(0.48f, 0.45f, 0.42f);
        t.facadeColors = new[]
        {
            new Color(0.6f, 0.3f, 0.23f),   // red brick
            new Color(0.46f, 0.3f, 0.23f),  // brownstone
            new Color(0.66f, 0.55f, 0.4f),  // warehouse tan
            new Color(0.34f, 0.46f, 0.45f), // painted teal
            new Color(0.74f, 0.68f, 0.56f), // cream
            new Color(0.52f, 0.24f, 0.22f), // dark brick
        };
        t.trimColor = new Color(0.66f, 0.62f, 0.55f);
        t.buildingHeight = new Vector2(11f, 22f);
        t.boundaryExtraHeight = new Vector2(4f, 10f);
        t.lotWidth = new Vector2(5f, 8.5f);
        t.windowStyles = new[] { "Arch", "Sash", "Classic", "Shutter", "Twin", "Sash" };
        t.wallMix = new Vector3(0.85f, 0.05f, 0.1f);
        t.setbackChance = 0.05f;
        t.fireEscapeChance = 0.65f;
        t.rooftopChance = 0.65f;
        t.waterTowerChance = 0.55f;
        t.windowLitChance = 0.42f;
        t.windowLitColor = new Color(1f, 0.74f, 0.42f);
        t.storefrontChance = 0.6f;
        t.lampColor = new Color(1f, 0.68f, 0.34f);    // sodium
        t.lampIntensity = 50f;
        t.neonColors = new[] { new Color(0.3f, 1f, 0.45f), new Color(1f, 0.6f, 0.15f), new Color(0.95f, 0.25f, 0.2f), new Color(0.3f, 0.6f, 1f) };
        t.ambientColor = new Color(0.18f, 0.2f, 0.26f);
        t.fogColor = new Color(0.2f, 0.22f, 0.27f);
        t.fogDensity = 0.013f;
        // Look: sodium-orange lamps over teal shadows, an orange haze, puddly streets, hazy lamp cones.
        t.bloomIntensity = 1.4f; t.bloomThreshold = 0.9f;
        t.shadowTint = new Color(0.28f, 0.5f, 0.55f); t.highlightTint = new Color(1f, 0.72f, 0.42f); t.splitBalance = 12f;
        t.contrast = 16f; t.saturation = 14f; t.postExposure = 0.4f;
        t.skyZenith = new Color(0.015f, 0.014f, 0.03f); t.skyGlow = new Color(0.42f, 0.25f, 0.13f); t.skyGlowHeight = 0.2f; t.stars = 0.35f;
        t.wetness = 0.5f; t.puddles = 0.45f; t.lampCones = 0.4f;
        t.grid = new Vector2Int(5, 4);
        t.blockWidth = new Vector2(18f, 32f);
        t.blockDepth = new Vector2(20f, 32f);
        t.heightClustering = 0.35f;
        t.towerChance = 0.02f;
        t.lowriseChance = 0.22f;
        t.wideLotChance = 0.22f;               // old warehouses
        t.crownChance = 0.05f;
        t.elevatedTrain = true;
        t.maxParks = 1;
        t.parkChance = 0.1f;
        t.alleyChance = 0.5f;
        t.parkedCarChance = 0.6f;
        t.trafficCars = 20;
        t.pedestrians = 44;
        t.pedestrianMix = new Vector4(0.4f, 0.15f, 0.35f, 0.1f);  // won't take a shove lying down
        t.taxiChance = 0.3f;
        t.carColors = new[] { new Color(0.15f, 0.6f, 0.58f), new Color(0.22f, 0.42f, 0.8f), new Color(0.78f, 0.26f, 0.18f), new Color(0.92f, 0.86f, 0.72f), new Color(0.55f, 0.56f, 0.6f), new Color(0.5f, 0.82f, 0.66f) };
        t.streetClutter = 1.4f;
        t.steamVentChance = 0.25f;
        t.subwayEntrances = 2;
        t.barNames = new[] { "THE NAVY YARD", "BODEGA BAR", "PIER 9", "BRICK HOUSE", "THE WAREHOUSE", "WATER TOWER", "THE STOOP", "BOARDWALK", "THE G LINE", "DIVE", "RIVERSIDE" };
        t.meetingBarName = "THE DIVE";
        t.accentStool = "Int_TapedStool";
        t.stoolVariants = new[] { "Int_WornStool", "Int_IntactStool" };
        return t;
    }

    /// <summary>Brownstones and tree-lined streets: low walk-ups, cafés, jazz cellars and a square with an arch.</summary>
    public static CityTheme TheVillage()
    {
        var t = Make("The Village");
        t.tagline = "Brownstone stoops, jazz cellars and a square full of chess players.";
        t.roadColor = new Color(0.13f, 0.13f, 0.13f);
        t.roadSmoothness = 0.4f;
        t.sidewalkColor = new Color(0.52f, 0.5f, 0.47f);
        t.grassColor = new Color(0.08f, 0.2f, 0.07f);
        t.facadeColors = new[]
        {
            new Color(0.47f, 0.31f, 0.23f), // brownstone
            new Color(0.64f, 0.35f, 0.27f), // red brick
            new Color(0.8f, 0.74f, 0.62f),  // cream
            new Color(0.52f, 0.6f, 0.5f),   // sage
            new Color(0.56f, 0.62f, 0.7f),  // pale blue
        };
        t.trimColor = new Color(0.82f, 0.8f, 0.74f);
        t.buildingHeight = new Vector2(9f, 18f);
        t.boundaryExtraHeight = new Vector2(3f, 8f);
        t.lotWidth = new Vector2(5f, 8f);
        t.windowStyles = new[] { "Classic", "Sash", "Shutter", "Arch", "Twin", "Bay" };
        t.wallMix = new Vector3(0.7f, 0.05f, 0.25f);
        t.setbackChance = 0.05f;
        t.fireEscapeChance = 0.45f;
        t.rooftopChance = 0.45f;
        t.waterTowerChance = 0.35f;
        t.windowLitChance = 0.55f;
        t.windowLitColor = new Color(1f, 0.8f, 0.5f);
        t.storefrontChance = 0.5f;
        t.lampColor = new Color(1f, 0.76f, 0.46f);
        t.lampIntensity = 50f;
        t.neonColors = new[] { new Color(1f, 0.2f, 0.2f), new Color(0.25f, 0.45f, 1f), new Color(1f, 0.85f, 0.2f), new Color(0.8f, 0.35f, 1f) };
        t.ambientColor = new Color(0.2f, 0.22f, 0.3f);
        t.fogColor = new Color(0.17f, 0.18f, 0.24f);
        t.fogDensity = 0.012f;
        // Look: warm and cosy, soft blue-violet shadows, more stars, a little damp.
        t.bloomIntensity = 1.3f; t.bloomThreshold = 0.9f;
        t.shadowTint = new Color(0.4f, 0.42f, 0.65f); t.highlightTint = new Color(1f, 0.8f, 0.56f); t.splitBalance = 15f;
        t.contrast = 14f; t.saturation = 16f; t.postExposure = 0.4f;
        t.skyZenith = new Color(0.01f, 0.013f, 0.035f); t.skyGlow = new Color(0.3f, 0.2f, 0.27f); t.skyGlowHeight = 0.16f; t.stars = 0.6f;
        t.wetness = 0.35f; t.puddles = 0.25f; t.lampCones = 0.3f;
        t.grid = new Vector2Int(5, 4);
        t.blockWidth = new Vector2(18f, 30f);
        t.blockDepth = new Vector2(18f, 34f);
        t.heightClustering = 0.2f;
        t.towerChance = 0.01f;
        t.lowriseChance = 0.25f;
        t.wideLotChance = 0.06f;
        t.crownChance = 0.05f;
        t.parkArch = true;
        t.maxParks = 1;
        t.parkChance = 0.2f;                    // parkArch guarantees one square
        t.alleyChance = 0.3f;
        t.parkedCarChance = 0.55f;
        t.trafficCars = 18;
        t.pedestrians = 50;
        t.pedestrianMix = new Vector4(0.5f, 0.15f, 0.15f, 0.2f);  // phones out
        t.taxiChance = 0.35f;
        t.carColors = new[] { new Color(0.88f, 0.2f, 0.16f), new Color(0.22f, 0.38f, 0.88f), new Color(0.26f, 0.72f, 0.32f), new Color(0.92f, 0.92f, 0.92f), new Color(0.56f, 0.76f, 0.96f), new Color(0.6f, 0.6f, 0.64f) };
        t.streetClutter = 1.2f;
        t.steamVentChance = 0.15f;
        t.subwayEntrances = 2;
        t.barNames = new[] { "JAZZ CELLAR", "THE BASEMENT", "OPEN MIC", "BOHEMIA", "THE BROWNSTONE", "CHESS CLUB", "VINYL", "THE ARCH", "POETRY BAR", "LITTLE ITALY", "THE BEAT" };
        t.meetingBarName = "THE STOOP";
        return t;
    }
}
