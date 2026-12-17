using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Dresses the player model (on the model root, next to its Animator) and drives its face.
///
/// The model (Assets/Characters/Lanky/Lanky.fbx, built by ArtSource/character.py) holds two bodies on one
/// rig (Body_Man, Body_Woman), a textured Face patch and every clothing piece as its own skinned mesh:
/// Hair_*, Top_*_M/_W, Bottom_*_M/_W, Shoes_*, Hat_*, Glasses_*, Acc_*[_M/_W]. A _M/_W suffix is a
/// variant fitted to that body; a piece without a suffix fits both. Dressing only toggles them with
/// SetActive (the first-person camera collects every renderer, inactive ones included, when it binds),
/// and colours go through MaterialPropertyBlocks matched by material (slot) name.
///
/// <see cref="IAppearanceTarget"/>: NetworkPlayer calls <see cref="Apply"/> with the owner's synced look;
/// the wardrobe asks <see cref="OptionCount"/> / <see cref="OptionName"/>. Until a valid appearance
/// arrives, the character wears a default picked from a seed (the owner's client id on players,
/// <c>seed</c> on NPCs), so every machine shows the same thing with nothing synced.
///
/// Face: an atlas of 4 expressions × 2 bodies with open and closed eyes (FaceAtlas.png). Each frame it picks sober / tipsy /
/// wasted from DrunkPhysics.Drunk, and KO while PlayerController.IsFallen (read-only; remote copies
/// get both from NetworkPlayer's synced state), unless <see cref="SetFaceOverride"/> pins one.
/// </summary>
[DisallowMultipleComponent]
public class CharacterOutfit : MonoBehaviour, IAppearanceTarget
{
    [Tooltip("Before a synced appearance arrives: dress from the owning player's client id (players). Off: use 'seed' (NPCs, previews).")]
    [SerializeField] private bool seedFromOwner = true;
    [SerializeField] private int seed = 0;
    [Tooltip("Drive the face from the player's drunkenness / falls.")]
    [SerializeField] private bool driveFace = true;

    public enum Face { Sober = 0, Tipsy = 1, Wasted = 2, KO = 3 }

    /// <summary>The look currently worn (a seeded default until <see cref="HasAppearance"/>).</summary>
    public PlayerAppearance Current { get; private set; }
    /// <summary>True once a valid appearance has been applied (from the network or the wardrobe).</summary>
    public bool HasAppearance { get; private set; }
    public Face FaceState => (Face)Mathf.Max(0, _face);
    public int Seed { get; private set; }

    // ─────────────────────────── options ───────────────────────────
    // Labels for the wardrobe and the mesh names they switch on. Order = the synced index: append only.

    static readonly string[] BodyNames = { "Man", "Woman" };
    static readonly string[] BodyKeys = { "M", "W" };
    static readonly string[] HairNames = { "Bald", "Buzz", "Short", "Messy", "Long", "Ponytail", "Bun", "Bob" };
    static readonly string[] HairMeshes = { null, "Hair_Buzz", "Hair_Short", "Hair_Messy", "Hair_Long", "Hair_Ponytail", "Hair_Bun", "Hair_Bob" };
    static readonly bool[] HairTall = { false, false, false, true, false, false, true, false };   // swapped for Short under a hat
    static readonly string[] TopNames = { "Tee", "Long Sleeve", "Hoodie", "Tank Top", "Shirt", "Jacket" };
    static readonly string[] TopMeshes = { "Top_Tee", "Top_LongSleeve", "Top_Hoodie", "Top_Tank", "Top_Shirt", "Top_Jacket" };
    static readonly string[] BottomNames = { "Jeans", "Joggers", "Shorts", "Skirt" };
    static readonly string[] BottomMeshes = { "Bottom_Jeans", "Bottom_Joggers", "Bottom_Shorts", "Bottom_Skirt" };
    static readonly string[] ShoeNames = { "White Sneakers", "Black Sneakers", "Red Sneakers", "Boots", "Loafers" };
    static readonly string[] ShoeMeshes = { "Shoes_Sneakers", "Shoes_Sneakers", "Shoes_Sneakers", "Shoes_Boots", "Shoes_Loafers" };
    static readonly Color[] ShoeColors = { C(0.9f, 0.9f, 0.88f), C(0.12f, 0.12f, 0.13f), C(0.7f, 0.2f, 0.16f), C(0.55f, 0.38f, 0.22f), C(0.2f, 0.13f, 0.09f) };
    static readonly Color[] SoleColors = { C(0.85f, 0.84f, 0.8f), C(0.85f, 0.84f, 0.8f), C(0.88f, 0.87f, 0.83f), C(0.14f, 0.12f, 0.1f), C(0.12f, 0.1f, 0.09f) };
    static readonly string[] HatNames = { "None", "Beanie", "Cap", "Bucket Hat", "Party Hat" };
    static readonly string[] HatMeshes = { null, "Hat_Beanie", "Hat_Cap", "Hat_Bucket", "Hat_Party" };
    static readonly string[] GlassesNames = { "None", "Round", "Square", "Shades" };
    static readonly string[] GlassesMeshes = { null, "Glasses_Round", "Glasses_Square", "Glasses_Shades" };
    static readonly string[] AccessoryNames = { "None", "Backpack", "Scarf", "Tie", "Chain", "Headphones" };
    static readonly string[] AccessoryMeshes = { null, "Acc_Backpack", "Acc_Scarf", "Acc_Tie", "Acc_Chain", "Acc_Headphones" };

    // Muted, matte palettes (simple flat colours; nothing neon on the body).
    static readonly (string name, Color color)[] SkinTones =
    {
        ("Porcelain", C(0.96f, 0.8f, 0.69f)), ("Fair", C(0.92f, 0.72f, 0.58f)), ("Warm", C(0.84f, 0.62f, 0.47f)),
        ("Olive", C(0.74f, 0.56f, 0.4f)), ("Tan", C(0.62f, 0.43f, 0.29f)), ("Brown", C(0.47f, 0.31f, 0.2f)), ("Deep", C(0.33f, 0.21f, 0.14f)),
    };
    static readonly (string name, Color color)[] HairColors =
    {
        ("Black", C(0.07f, 0.06f, 0.05f)), ("Dark Brown", C(0.2f, 0.12f, 0.07f)), ("Brown", C(0.36f, 0.22f, 0.12f)),
        ("Auburn", C(0.5f, 0.2f, 0.1f)), ("Ginger", C(0.75f, 0.38f, 0.15f)), ("Blonde", C(0.85f, 0.7f, 0.4f)),
        ("Grey", C(0.6f, 0.6f, 0.6f)), ("Pink", C(0.85f, 0.5f, 0.6f)), ("Blue", C(0.3f, 0.45f, 0.75f)),
    };
    static readonly (string name, Color color)[] TopColors =
    {
        ("Brick", C(0.62f, 0.27f, 0.24f)), ("Mustard", C(0.8f, 0.62f, 0.25f)), ("Olive", C(0.45f, 0.5f, 0.28f)),
        ("Teal", C(0.22f, 0.5f, 0.5f)), ("Navy", C(0.17f, 0.22f, 0.4f)), ("Sky", C(0.5f, 0.66f, 0.8f)),
        ("Plum", C(0.45f, 0.28f, 0.45f)), ("Pink", C(0.85f, 0.55f, 0.6f)), ("White", C(0.9f, 0.9f, 0.87f)),
        ("Grey", C(0.5f, 0.5f, 0.52f)), ("Black", C(0.12f, 0.12f, 0.13f)), ("Orange", C(0.85f, 0.45f, 0.2f)),
    };
    static readonly (string name, Color color)[] BottomColors =
    {
        ("Denim", C(0.22f, 0.3f, 0.48f)), ("Dark Denim", C(0.12f, 0.15f, 0.26f)), ("Black", C(0.1f, 0.1f, 0.11f)),
        ("Khaki", C(0.62f, 0.55f, 0.4f)), ("Grey", C(0.42f, 0.42f, 0.44f)), ("Brown", C(0.36f, 0.25f, 0.16f)),
        ("Olive", C(0.32f, 0.36f, 0.22f)), ("Red", C(0.55f, 0.18f, 0.16f)),
    };
    static readonly Color[] AccentColors =
    {
        C(0.62f, 0.3f, 0.27f), C(0.3f, 0.42f, 0.58f), C(0.75f, 0.6f, 0.3f), C(0.36f, 0.52f, 0.38f),
        C(0.48f, 0.36f, 0.55f), C(0.72f, 0.45f, 0.26f), C(0.2f, 0.2f, 0.23f), C(0.8f, 0.78f, 0.72f),
    };
    static readonly Color[] PackColors = { C(0.35f, 0.33f, 0.25f), C(0.22f, 0.25f, 0.2f), C(0.45f, 0.2f, 0.15f), C(0.2f, 0.22f, 0.3f), C(0.6f, 0.5f, 0.3f) };

    static Color C(float r, float g, float b) => new Color(r, g, b, 1f);

    public int OptionCount(AppearanceSlot slot) => slot switch
    {
        AppearanceSlot.Body => BodyNames.Length,
        AppearanceSlot.Skin => SkinTones.Length,
        AppearanceSlot.Hair => HairNames.Length,
        AppearanceSlot.HairColor => HairColors.Length,
        AppearanceSlot.Top => TopNames.Length,
        AppearanceSlot.TopColor => TopColors.Length,
        AppearanceSlot.Bottom => BottomNames.Length,
        AppearanceSlot.BottomColor => BottomColors.Length,
        AppearanceSlot.Shoes => ShoeNames.Length,
        AppearanceSlot.Hat => HatNames.Length,
        AppearanceSlot.Glasses => GlassesNames.Length,
        AppearanceSlot.Accessory => AccessoryNames.Length,
        _ => 0,
    };

    public string OptionName(AppearanceSlot slot, int index)
    {
        int n = OptionCount(slot);
        if (n == 0) return "";
        int i = Wrap(index, n);
        return slot switch
        {
            AppearanceSlot.Body => BodyNames[i],
            AppearanceSlot.Skin => SkinTones[i].name,
            AppearanceSlot.Hair => HairNames[i],
            AppearanceSlot.HairColor => HairColors[i].name,
            AppearanceSlot.Top => TopNames[i],
            AppearanceSlot.TopColor => TopColors[i].name,
            AppearanceSlot.Bottom => BottomNames[i],
            AppearanceSlot.BottomColor => BottomColors[i].name,
            AppearanceSlot.Shoes => ShoeNames[i],
            AppearanceSlot.Hat => HatNames[i],
            AppearanceSlot.Glasses => GlassesNames[i],
            _ => AccessoryNames[i],
        };
    }

    /// <summary>The swatch colour of a colour slot's option (for the wardrobe UI); white for other slots.</summary>
    public Color OptionColor(AppearanceSlot slot, int index)
    {
        int n = OptionCount(slot);
        if (n == 0) return Color.white;
        int i = Wrap(index, n);
        return slot switch
        {
            AppearanceSlot.Skin => SkinTones[i].color,
            AppearanceSlot.HairColor => HairColors[i].color,
            AppearanceSlot.TopColor => TopColors[i].color,
            AppearanceSlot.BottomColor => BottomColors[i].color,
            AppearanceSlot.Shoes => ShoeColors[i],
            _ => Color.white,
        };
    }

    static int Wrap(int v, int n) => n <= 0 ? 0 : ((v % n) + n) % n;

    // ─────────────────────────── runtime ───────────────────────────

    NetworkPlayer _player;
    DrunkPhysics _drunk;
    PlayerController _controller;
    ulong _dressedFor = ulong.MaxValue;
    MaterialPropertyBlock _block;
    Dictionary<string, GameObject> _pieces;
    Renderer _faceRenderer;
    int _face = -1, _faceOverride = -1, _body;
    bool _worn;
    bool _blinking;
    float _nextBlink, _openEyes;
    System.Random _blinkRandom;
    Color? _topOverride;

    void Awake() => Collect();

    void Start()
    {
        _player = GetComponentInParent<NetworkPlayer>();
        _drunk = GetComponentInParent<DrunkPhysics>();
        _controller = GetComponentInParent<PlayerController>();
        if (!HasAppearance) Dress();
    }

    void Update()
    {
        // The owner id is only known once the player is spawned; re-dress the default when it arrives.
        if (!HasAppearance && seedFromOwner && _player != null && _player.IsSpawned && _player.OwnerClientId != _dressedFor) Dress();
    }

    void LateUpdate()
    {
        if (!driveFace) return;
        int f = _faceOverride >= 0 ? _faceOverride : ComputeFace();
        bool blink = false;
        if (f != (int)Face.KO && Application.isPlaying)
        {
            // Independent timing keeps crowds out of sync without consuming gameplay RNG.
            if (_blinkRandom == null)
            {
                _blinkRandom = new System.Random(GetInstanceID());
                _nextBlink = Time.time + 0.6f + 3f * (float)_blinkRandom.NextDouble();
            }
            if (Time.time >= _nextBlink)
            {
                _openEyes = Time.time + 0.11f + 0.04f * f;
                _nextBlink = Time.time + 2.2f + 3.2f * (float)_blinkRandom.NextDouble();
            }
            blink = Time.time < _openEyes;
        }
        if (f != _face || blink != _blinking)
        {
            _blinking = blink;
            SetFace(f);
        }
    }

    int ComputeFace()
    {
        if (_controller != null && _controller.IsFallen) return (int)Face.KO;
        float d = _drunk != null ? _drunk.Drunk : 0f;
        return d < 0.3f ? (int)Face.Sober : d < 0.65f ? (int)Face.Tipsy : (int)Face.Wasted;
    }

    /// <summary>Pins the face to one expression (NPCs, previews); pass null to go back to automatic.</summary>
    public void SetFaceOverride(Face? face)
    {
        _faceOverride = face.HasValue ? (int)face.Value : -1;
        SetFace(face.HasValue ? (int)face.Value : ComputeFace());
    }

    /// <summary>Applies a synced / chosen look. An invalid one (the NetworkVariable's default) keeps the seeded default.</summary>
    public void Apply(PlayerAppearance a)
    {
        if (!a.valid)
        {
            if (!HasAppearance && !_worn) Dress();
            return;
        }
        HasAppearance = true;
        _topOverride = null;
        Wear(a);
    }

    /// <summary>The default look: from the owner id (players) or the serialized seed. Ignored once a real appearance is set.</summary>
    public void Dress()
    {
        if (HasAppearance) return;
        if (seedFromOwner && _player != null && _player.IsSpawned)
        {
            _dressedFor = _player.OwnerClientId;
            Dress((int)_player.OwnerClientId, NetworkPlayer.PlayerColor(_player.OwnerClientId));
        }
        else Dress(seed, null);
    }

    /// <summary>A seeded default look; the top takes the accent colour when given (players' tag colour).</summary>
    public void Dress(int seed, Color? accent)
    {
        Seed = seed;
        _topOverride = accent.HasValue ? Color.Lerp(accent.Value, new Color(0.45f, 0.45f, 0.45f), 0.35f) * 0.85f : (Color?)null;
        Wear(PlayerAppearance.Random(seed * 7919 + 1013));
    }

    void Wear(PlayerAppearance a)
    {
        Collect();
        _worn = true;
        Current = a;
        int body = Wrap(a.body, BodyNames.Length);
        int hair = Wrap(a.hair, HairNames.Length);
        int top = Wrap(a.top, TopNames.Length);
        int bottom = Wrap(a.bottom, BottomNames.Length);
        int shoes = Wrap(a.shoes, ShoeNames.Length);
        int hat = Wrap(a.hat, HatNames.Length);
        int glasses = Wrap(a.glasses, GlassesNames.Length);
        int acc = Wrap(a.accessory, AccessoryNames.Length);
        if (hat != 0 && HairTall[hair]) hair = 2;          // tall styles poke through hats: short hair under a hat
        _body = body;
        string key = BodyKeys[body];

        var on = new HashSet<GameObject>();
        void Want(string baseName)
        {
            var go = Resolve(baseName, key);
            if (go != null) on.Add(go);
        }
        Want("Body_" + BodyNames[body]);
        if (HairMeshes[hair] != null) Want(HairMeshes[hair]);
        Want(TopMeshes[top]);
        Want(BottomMeshes[bottom]);
        Want(ShoeMeshes[shoes]);
        if (HatMeshes[hat] != null) Want(HatMeshes[hat]);
        if (GlassesMeshes[glasses] != null) Want(GlassesMeshes[glasses]);
        if (AccessoryMeshes[acc] != null) Want(AccessoryMeshes[acc]);
        foreach (var go in _pieces.Values) go.SetActive(on.Contains(go));
        if (_faceRenderer != null) _faceRenderer.gameObject.SetActive(true);

        int tc = Wrap(a.topColor, TopColors.Length);
        var topColor = _topOverride ?? TopColors[tc].color;
        var off = new Color(0.9f, 0.89f, 0.85f);
        Paint(new (string slot, Color color, float smooth)[]
        {
            ("Skin", SkinTones[Wrap(a.skin, SkinTones.Length)].color, 0.1f),
            ("Hair", HairColors[Wrap(a.hairColor, HairColors.Length)].color, 0.15f),
            ("Top", topColor, 0.05f),
            ("Under", off, 0.05f),
            ("Trim", off, 0.1f),
            ("Bottom", BottomColors[Wrap(a.bottomColor, BottomColors.Length)].color, 0.05f),
            ("Shoe", ShoeColors[shoes], 0.2f),
            ("Sole", SoleColors[shoes], 0.1f),
            ("Hat", AccentColors[Wrap(tc + 3 * hat + 2, AccentColors.Length)], 0.05f),
            ("Frame", new Color(0.06f, 0.06f, 0.06f), 0.4f),
            ("Glass", new Color(0.55f, 0.65f, 0.7f), 0.8f),
            ("Shade", new Color(0.04f, 0.04f, 0.05f), 0.85f),
            ("Pack", PackColors[Wrap(a.bottomColor + acc, PackColors.Length)], 0.05f),
            ("Strap", new Color(0.11f, 0.11f, 0.11f), 0.1f),
            ("Scarf", AccentColors[Wrap(tc + 5, AccentColors.Length)], 0.05f),
            ("Tie", AccentColors[Wrap(tc + 1, AccentColors.Length)], 0.2f),
            ("Chain", new Color(0.85f, 0.7f, 0.32f), 0.65f),
            ("Phones", new Color(0.12f, 0.12f, 0.13f), 0.3f),
            ("Face", Color.white, 0.1f),
        });
        SetFace(_faceOverride >= 0 ? _faceOverride : ComputeFace());
    }

    GameObject Resolve(string baseName, string key)
    {
        if (_pieces.TryGetValue(baseName + "_" + key, out var go)) return go;   // fitted to this body
        if (_pieces.TryGetValue(baseName, out go)) return go;                   // fits every body
        foreach (var kv in _pieces) if (kv.Key.StartsWith(baseName + "_")) return kv.Value;  // any variant
        return null;
    }

    static readonly string[] PiecePrefixes = { "Body_", "Hair_", "Top_", "Bottom_", "Shoes_", "Hat_", "Glasses_", "Acc_" };

    void Collect()
    {
        if (_pieces != null) return;
        _pieces = new Dictionary<string, GameObject>();
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            string n = r.gameObject.name;
            if (n == "Face") { _faceRenderer = r; continue; }
            foreach (var p in PiecePrefixes)
                if (n.StartsWith(p)) { _pieces[n] = r.gameObject; break; }
        }
    }

    void SetFace(int f)
    {
        _face = f;
        Collect();
        if (_faceRenderer == null) return;
        _block ??= new MaterialPropertyBlock();
        // Atlas: 4 columns (expressions) × 4 rows (man, woman, closed man, closed woman); the mesh UVs sit in the top-left cell.
        _faceRenderer.GetPropertyBlock(_block, 0);
        _block.SetVector("_BaseMap_ST", new Vector4(1f, 1f, 0.25f * Mathf.Clamp(f, 0, 3), -0.25f * (_body + (_blinking && f != (int)Face.KO ? 2 : 0))));
        _faceRenderer.SetPropertyBlock(_block, 0);
    }

    void Paint((string slot, Color color, float smooth)[] colors)
    {
        _block ??= new MaterialPropertyBlock();
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                string mn = mats[i].name;
                foreach (var (slot, color, smooth) in colors)
                {
                    // Exact slot name (Unity may append " (Instance)" or an import suffix).
                    if (!(mn == slot || mn.StartsWith(slot + " ") || mn.StartsWith(slot + "."))) continue;
                    r.GetPropertyBlock(_block, i);
                    _block.SetColor("_BaseColor", color);
                    _block.SetColor("_Color", color);
                    _block.SetFloat("_Smoothness", smooth);
                    r.SetPropertyBlock(_block, i);
                    break;
                }
            }
        }
    }
}
