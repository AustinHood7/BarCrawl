using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Everything a fight has to tell you, on this machine only (the local player's NetworkPlayer creates it):
///   you:       HP (beside the cash, white part = what the last hit took), guard while it's in use, where a hit came from,
///              block / perfect block / guard broken, the knockout countdown
///   them:      a plate over the head of anyone you're fighting: HP, stun (full = they go down), a cyan bar on the side
///              they're guarding, and a red ring that closes as their punch lands
///   punches:   a hit marker, damage numbers, and the controls the first few times somebody comes at you
/// A pure reader: it never decides anything. Opponent numbers come from the host's events (PedestrianNet.Damaged).
/// </summary>
public class CombatHud : MonoBehaviour
{
    const float PlateRange = 9f, PlateHold = 4f;

    sealed class Bar
    {
        public RectTransform root;
        public Image fill, lag, pale;
        float _shown = 1f, _lag = 1f, _lagAt;

        public Bar(Transform parent, string name, Color color, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var back = UIKit.Img(parent, name, UIKit.Rounded(4), new Color(0.03f, 0.02f, 0.06f, 0.85f));
            root = back.rectTransform.At(anchor, pos, size);
            lag = Part("Lag", Color.white);
            pale = Part("Pale", new Color(1f, 0.76f, 0.28f, 0.6f));
            pale.enabled = false;
            fill = Part("Fill", color);
        }

        Image Part(string name, Color color)
        {
            var img = UIKit.Img(root, name, UIKit.Rounded(3), color);
            img.rectTransform.Fill(2f, 2f, 2f, 2f);
            return img;
        }

        public void Snap(float value) { _shown = _lag = value; Draw(); }

        public void Set(float value, float dt)
        {
            value = Mathf.Clamp01(value);
            if (value < _shown - 0.001f) _lagAt = Time.time + 0.35f;   // hold what was just lost, then drain it
            _shown = value;
            if (_lag < value) _lag = value;
            else if (Time.time >= _lagAt) _lag = Mathf.MoveTowards(_lag, value, dt * 1.6f);
            Draw();
        }

        /// <summary>A lighter stretch behind the bar, up to here.</summary>
        public void Pale(float value) => Width(pale, value);

        void Draw() { Width(fill, _shown); Width(lag, _lag); }

        void Width(Image img, float value)
        {
            img.enabled = value > 0.005f;
            img.rectTransform.anchorMax = new Vector2(value, 1f);
            img.rectTransform.offsetMax = new Vector2(value > 0.99f ? -2f : 0f, -2f);
        }
    }

    sealed class Plate
    {
        public RectTransform root;
        public CanvasGroup group;
        public TextMeshProUGUI name;
        public Bar health, stun;
        public Image left, right, high, low, ring, alert;
        public Object owner;
        public bool used;
    }

    struct Number { public TextMeshProUGUI text; public Vector3 world; public float born, life, size; public Vector2 drift; }

    Canvas _canvas;
    RectTransform _root;
    readonly List<Plate> _plates = new();
    readonly Number[] _numbers = new Number[14];
    int _nextNumber;
    RectTransform _self, _hint;
    Bar _hp, _guard;
    RectTransform _help;
    Bar _helpBar;
    TextMeshProUGUI _helpText, _gritText;
    PedestrianBody _hauling, _booting, _snapped;
    float _beatAt;
    TextMeshProUGUI _hpText, _callout, _hintText, _koText;
    RectTransform _calloutBack;
    CanvasGroup _guardGroup, _hintGroup, _koGroup, _calloutGroup;
    Image _flash;
    readonly Image[] _ticks = new Image[4];
    Image _dot, _from;
    float _markerAt = -9f, _markerSize, _calloutAt = -9f, _hurtAt = -9f, _hurtSize, _koAt, _hintLeft = 25f;
    Color _markerColor;
    Vector3 _hurtDir;
    bool _wasOut;

    // Things worth running across the street for: a friend in trouble, somebody's money getting away.
    sealed class Pointer { public RectTransform root, back; public Image arrow; public TextMeshProUGUI text; }
    readonly Pointer[] _pointers = new Pointer[4];
    PedestrianBody _charger;
    string _pocketNote = "";

    NetworkPlayer _me;
    PlayerCombat _combat;
    PlayerInputReader _input;
    static Texture2D _vignette;
    float _ceiling;   // the lowest edge of whatever is at the top of the screen

    public static CombatHud Attach(NetworkPlayer player)
    {
        var canvas = UIKit.MakeCanvas("Combat HUD", 11);
        canvas.GetComponent<GraphicRaycaster>().enabled = false;
        var hud = canvas.gameObject.AddComponent<CombatHud>();
        hud._canvas = canvas;
        hud._me = player;
        hud._combat = player.GetComponent<PlayerCombat>();
        hud._input = player.GetComponent<PlayerInputReader>();
        hud.Build();
        hud._combat.Landed += hud.OnLanded;
        hud._combat.Took += hud.OnTook;
        PedestrianNet.Damaged += hud.OnDamaged;
        PedestrianNet.Mugged += hud.OnMugged;
        return hud;
    }

    void OnDestroy()
    {
        PedestrianNet.Damaged -= OnDamaged;
        PedestrianNet.Mugged -= OnMugged;
        if (_combat == null) return;
        _combat.Landed -= OnLanded;
        _combat.Took -= OnTook;
    }

    // ─────────────────────────── build ───────────────────────────

    void Build()
    {
        _root = UIKit.Node("Root", transform).Fill();

        _flash = UIKit.Img(_root, "Hurt", Vignette(), Color.clear);
        _flash.type = Image.Type.Simple;
        _flash.preserveAspect = false;
        _flash.rectTransform.Fill();

        for (int i = 0; i < _pointers.Length; i++)
        {
            var node = UIKit.Node("Pointer", _root).At(UIKit.Center, Vector2.zero, new Vector2(560f, 74f));
            var p = _pointers[i] = new Pointer { root = node };
            var line = UIKit.Node("Line", node).At(UIKit.Center, new Vector2(0f, 18f), new Vector2(560f, 38f));
            p.back = Strip(line);
            p.text = UIKit.Label(line, "Text", "", UIKit.Face.Display, 30f, UIKit.Bad, TextAlignmentOptions.Center);
            p.text.rectTransform.Fill();
            p.arrow = UIKit.Img(node, "Arrow", UIKit.Arrow, UIKit.Bad);
            p.arrow.rectTransform.At(UIKit.Center, new Vector2(0f, -20f), new Vector2(30f, 30f));
            node.gameObject.SetActive(false);
        }
        for (int i = 0; i < 6; i++) _plates.Add(MakePlate());
        for (int i = 0; i < _numbers.Length; i++)
        {
            var t = UIKit.Label(_root, "Number", "", UIKit.Face.Display, 40f, UIKit.Text, TextAlignmentOptions.Center);
            t.rectTransform.At(UIKit.Center, Vector2.zero, new Vector2(420f, 80f));
            t.gameObject.SetActive(false);
            _numbers[i].text = t;
        }

        // You.
        _self = UIKit.Panel(_root, "Health", UIKit.Pink, 0.14f).At(UIKit.BottomLeft, new Vector2(296f, 28f), new Vector2(330f, 62f));
        UIKit.Label(_self, "Label", "HP", UIKit.Face.Display, 28f, UIKit.Muted).rectTransform.At(UIKit.Left, new Vector2(18f, 0f), new Vector2(40f, 40f));
        _hp = new Bar(_self, "Bar", UIKit.Good, UIKit.Left, new Vector2(58f, 0f), new Vector2(196f, 22f));
        _hpText = UIKit.Label(_self, "Value", "100", UIKit.Face.Display, 34f, UIKit.Text, TextAlignmentOptions.Right);
        _hpText.rectTransform.At(UIKit.Right, new Vector2(-16f, 0f), new Vector2(60f, 44f));
        _gritText = UIKit.Label(_self, "Grit", "HIT BACK TO RECOVER", UIKit.Face.Display, 24f, UIKit.Amber, TextAlignmentOptions.Left);
        _gritText.rectTransform.At(UIKit.TopLeft, new Vector2(18f, 32f), new Vector2(320f, 30f));

        _help = UIKit.Node("Help", _root).At(UIKit.Center, new Vector2(0f, -92f), new Vector2(900f, 60f));
        _helpText = UIKit.Label(_help, "Text", "", UIKit.Face.Display, 32f, UIKit.Good, TextAlignmentOptions.Center);
        _helpText.rectTransform.At(UIKit.Top, Vector2.zero, new Vector2(900f, 38f));
        _helpBar = new Bar(_help, "Bar", UIKit.Good, UIKit.Bottom, Vector2.zero, new Vector2(240f, 12f));
        _help.gameObject.SetActive(false);

        // Guard: under the crosshair, only while it matters.
        var guard = UIKit.Node("Guard", _root).At(UIKit.Center, new Vector2(0f, -92f), new Vector2(210f, 34f));
        _guardGroup = guard.gameObject.AddComponent<CanvasGroup>();
        _guard = new Bar(guard, "Bar", UIKit.Cyan, UIKit.Bottom, Vector2.zero, new Vector2(210f, 11f));
        UIKit.Label(guard, "Label", "GUARD", UIKit.Face.Display, 19f, UIKit.Cyan, TextAlignmentOptions.Center).rectTransform.At(UIKit.Top, Vector2.zero, new Vector2(200f, 22f));

        // Crosshair and hit marker.
        _dot = UIKit.Img(_root, "Dot", UIKit.Circle, new Color(1f, 1f, 1f, 0.7f));
        _dot.rectTransform.At(UIKit.Center, Vector2.zero, new Vector2(5f, 5f));
        for (int i = 0; i < 4; i++)
        {
            _ticks[i] = UIKit.Img(_root, "Tick", UIKit.Rounded(2), Color.clear);
            var rt = _ticks[i].rectTransform.At(UIKit.Center, Vector2.zero, new Vector2(18f, 4f));
            rt.localRotation = Quaternion.Euler(0f, 0f, 45f + 90f * i);
        }
        _from = UIKit.Img(_root, "Hit From", UIKit.Arrow, Color.clear);
        _from.rectTransform.At(UIKit.Center, Vector2.zero, new Vector2(54f, 54f));

        // On a dark strip: red and amber letters get lost against brick and lamplight.
        var call = UIKit.Node("Callout", _root).At(UIKit.Center, new Vector2(0f, -172f), new Vector2(700f, 62f));
        _calloutGroup = call.gameObject.AddComponent<CanvasGroup>();
        _calloutBack = Strip(call);
        _callout = UIKit.Label(call, "Text", "", UIKit.Face.Display, 46f, UIKit.Cyan, TextAlignmentOptions.Center);
        _callout.rectTransform.Fill();

        _hint = UIKit.Panel(_root, "Controls", UIKit.Amber, 0.16f).At(UIKit.Bottom, new Vector2(0f, 122f), new Vector2(860f, 46f));
        _hintGroup = _hint.gameObject.AddComponent<CanvasGroup>();
        _hintText = UIKit.Label(_hint, "Text", "", UIKit.Face.Bold, 23f, UIKit.Text, TextAlignmentOptions.Center);
        _hintText.rectTransform.Fill();

        var ko = UIKit.Img(_root, "Out", null, new Color(0.02f, 0f, 0.03f, 0.62f));
        ko.preserveAspect = false;
        ko.rectTransform.Fill();
        _koGroup = ko.gameObject.AddComponent<CanvasGroup>();
        _koText = UIKit.Label(ko.transform, "Text", "", UIKit.Face.Display, 96f, UIKit.Bad, TextAlignmentOptions.Center);
        _koText.rectTransform.At(UIKit.Center, new Vector2(0f, 60f), new Vector2(1200f, 260f));
        _koGroup.alpha = _guardGroup.alpha = _hintGroup.alpha = _calloutGroup.alpha = 0f;
    }

    static RectTransform Strip(Transform parent)
    {
        var img = UIKit.Img(parent, "Back", UIKit.Rounded(8), new Color(0.07f, 0.04f, 0.06f, 0.72f));
        return img.rectTransform.Fill();
    }

    /// <summary>Changes the words and fits the strip behind them.</summary>
    static void Write(TextMeshProUGUI label, RectTransform strip, string text)
    {
        if (label.text == text) return;
        label.text = text;
        float half = label.GetPreferredValues(text).x * 0.5f + 16f;
        strip.anchorMin = new Vector2(0.5f, 0f);
        strip.anchorMax = new Vector2(0.5f, 1f);
        strip.offsetMin = new Vector2(-half, 0f);
        strip.offsetMax = new Vector2(half, 0f);
    }

    Plate MakePlate()
    {
        var p = new Plate { root = UIKit.Node("Plate", _root).At(UIKit.Center, Vector2.zero, new Vector2(190f, 60f)) };
        p.root.pivot = new Vector2(0.5f, 0f);
        p.group = p.root.gameObject.AddComponent<CanvasGroup>();
        p.name = UIKit.Label(p.root, "Name", "", UIKit.Face.Display, 24f, UIKit.Text, TextAlignmentOptions.Center);
        p.name.rectTransform.At(UIKit.Bottom, new Vector2(0f, 27f), new Vector2(240f, 30f));
        p.health = new Bar(p.root, "HP", UIKit.Bad, UIKit.Bottom, new Vector2(0f, 12f), new Vector2(170f, 15f));
        p.stun = new Bar(p.root, "Stun", UIKit.Amber, UIKit.Bottom, new Vector2(0f, 3f), new Vector2(170f, 8f));
        p.left = Shield(p, new Vector2(7f, 104f));
        p.right = Shield(p, new Vector2(7f, 104f));
        p.high = Shield(p, new Vector2(104f, 7f));
        p.low = Shield(p, new Vector2(104f, 7f));
        p.ring = UIKit.Img(p.root, "Ring", UIKit.Outline(32, 4f), UIKit.Bad);
        p.ring.rectTransform.At(UIKit.Center, Vector2.zero, new Vector2(64f, 64f));
        p.alert = UIKit.Img(p.root, "Alert", UIKit.Circle, UIKit.Bad);
        p.alert.rectTransform.At(UIKit.Center, Vector2.zero, new Vector2(14f, 14f));
        p.root.gameObject.SetActive(false);
        return p;
    }

    static Image Shield(Plate p, Vector2 size)
    {
        var img = UIKit.Img(p.root, "Guard", UIKit.Rounded(3), UIKit.Cyan);
        img.rectTransform.At(UIKit.Center, Vector2.zero, size);
        return img;
    }

    static Sprite Vignette()
    {
        if (_vignette == null)
        {
            const int n = 64;
            _vignette = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "HurtVignette", hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 1.35f, Mathf.Sqrt(dx * dx + dy * dy)));
                    px[y * n + x] = new Color(1f, 1f, 1f, a);
                }
            _vignette.SetPixels32(px);
            _vignette.Apply(false, true);
        }
        return Sprite.Create(_vignette, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f));
    }

    // ─────────────────────────── events ───────────────────────────

    // Moves landed so far: the "do it now" prompt goes away once you know one.
    readonly int[] _learned = new int[System.Enum.GetValues(typeof(PlayerCombat.Move)).Length];
    static string MoveName(PlayerCombat.Move move) => move switch
    {
        PlayerCombat.Move.Superman => "SUPERMAN PUNCH",
        PlayerCombat.Move.Dash => "DASH PUNCH",
        PlayerCombat.Move.Counter => "COUNTER",
        PlayerCombat.Move.Slide => "SLIDE KICK",
        PlayerCombat.Move.Throw => "THROW",
        PlayerCombat.Move.Uppercut => "UPPERCUT FINISHER",
        PlayerCombat.Move.Overhand => "OVERHAND FINISHER",
        _ => "HOOK FINISHER",
    };

    void OnLanded(Transform target, Vector3 point, float power, bool guarded, bool finisher)
    {
        bool person = target.GetComponent<PedestrianBody>() != null || target.GetComponent<NetworkPlayer>() != null;
        if (!person) return;
        Marker(guarded ? UIKit.Cyan : finisher ? UIKit.Amber : Color.white, guarded ? 0.75f : finisher ? 1.6f : 1f);
        if (!guarded && _combat.LastMove != PlayerCombat.Move.None)
        {
            Call(MoveName(_combat.LastMove), UIKit.Amber);
            _learned[(int)_combat.LastMove]++;
        }
        if (guarded) Spawn("BLOCKED", target.position + Vector3.up * 1.7f, UIKit.Cyan, 34f, 0.6f);
    }

    void OnDamaged(PedestrianBody body, PedReaction reaction, float damage, ulong attacker)
    {
        if (_me == null || attacker != _me.OwnerClientId || body == null) return;
        Vector3 at = body.transform.position + Vector3.up * 1.75f;
        if (reaction == PedReaction.Block) return;   // shown from the contact itself
        if (Time.time - body.StoppedHeavyAt < 0.1f) Call("STOPPED THEM COLD", UIKit.Good, 1.1f);
        if (damage >= 1f)
        {
            float big = Mathf.InverseLerp(5f, 14f, damage);
            Spawn(Mathf.RoundToInt(damage).ToString(), at, Color.Lerp(UIKit.Text, UIKit.Amber, big), Mathf.Lerp(40f, 72f, big), 0.75f);
        }
        if (reaction != PedReaction.Down) return;
        bool beaten = body.Combat != null && body.ShownHealth <= 0.01f;
        Call(beaten ? "BEATEN" : "KNOCKDOWN", beaten ? UIKit.Pink : UIKit.Amber, 1.1f);   // one place for the news, clear of the plates
        Marker(UIKit.Bad, 1.9f);
    }

    void OnMugged(PedestrianBody body, PedReaction reaction, int amount, ulong victim)
    {
        if (_me == null || body == null) return;
        bool mine = victim == _me.OwnerClientId;
        string who = mine ? "YOU" : NameOf(victim);
        switch (reaction)
        {
            case PedReaction.Frisk:
                if (mine) _pocketNote = "SOMEBODY IS GOING THROUGH YOUR POCKETS";
                else Call($"{who} IS GETTING ROBBED  ·  STOP THEM", UIKit.Bad, 2.5f);
                break;
            case PedReaction.Steal:
                if (mine) _pocketNote = $"THEY TOOK ${amount}  ·  FLOOR THEM TO GET IT BACK";
                if (!mine || !_me.KnockedOut) Call(mine ? $"${amount} STOLEN  ·  GET THEM" : $"THIEF HAS {who}'S ${amount}  ·  GET THEM", UIKit.Bad, 3f);
                break;
            case PedReaction.Recover:
                Spawn($"+${amount}", body.transform.position + Vector3.up * 1.6f, UIKit.Good, 72f, 1.5f);
                Call(mine ? $"YOUR ${amount} IS BACK" : $"GOT {who}'S ${amount} BACK", UIKit.Good, 2.5f);
                break;
            case PedReaction.Escape:
                Call(mine ? $"YOUR ${amount} IS GONE" : $"{who}'S ${amount} IS GONE", UIKit.Muted, 2.5f);
                break;
        }
    }

    static string NameOf(ulong client)
    {
        foreach (var p in NetworkPlayer.All)
            if (p != null && p.OwnerClientId == client && p.DisplayName.Length > 0) return p.DisplayName.ToUpperInvariant();
        return "YOUR FRIEND";
    }

    /// <summary>A label on something in the world. Off screen it sticks to the edge and points the way.</summary>
    void Point(ref int used, Vector3 world, string text, Color color, Camera cam)
    {
        if (used >= _pointers.Length) return;
        var p = _pointers[used++];
        p.root.gameObject.SetActive(true);
        Vector3 at = Screen(cam, world);
        Vector2 spot = at;
        if (at.z < 0.1f) spot = new Vector2(-at.x, -Mathf.Abs(at.y) - 1f);
        float w = _root.rect.width * 0.5f - 300f, top = _ceiling - 30f, bottom = -_root.rect.height * 0.5f + 210f;
        bool off = at.z < 0.1f || Mathf.Abs(spot.x) > w || spot.y > top || spot.y < bottom;
        Vector2 way = off ? spot.normalized : Vector2.down;
        if (at.z < 0.1f) spot = new Vector2(Mathf.Sign(spot.x) * w, spot.y);   // behind you: to the nearer side
        spot = new Vector2(Mathf.Clamp(spot.x, -w, w), Mathf.Clamp(spot.y, bottom, top));
        p.root.anchoredPosition = spot;
        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 9f);
        Write(p.text, p.back, text);
        p.text.color = color;
        p.arrow.color = UIKit.A(color, pulse);
        p.arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Vector2.SignedAngle(Vector2.up, way));
    }

    void DrawPointers(Camera cam)
    {
        int used = 0;
        var peds = PedestrianSystem.Instance;
        if (peds != null)
        {
            PedestrianBody charger = null, hauling = null, booting = null, snapped = null;
            foreach (var b in peds.Bodies)
            {
                if (b == null) continue;
                if (b.Rushing && b.Opponent == _me.OwnerClientId) charger = b;
                if (b.Opponent == _me.OwnerClientId)
                {
                    if (b.LoadingHeavy) hauling = b;
                    if (b.Stomping && b.Telegraph > 0f) booting = b;
                    if (b.Roaring) snapped = b;
                }
                if (b.Loot <= 0 || _me.KnockedOut) continue;   // you'll see it when you wake up
                Vector3 at = b.transform.position + Vector3.up * 2.1f;
                Point(ref used, at, $"THIEF  ${b.Loot}  ·  {Vector3.Distance(at, _me.transform.position):0} M", UIKit.Amber, cam);
            }
            if (charger != null && charger != _charger) Call("CHARGE!  SIDESTEP", UIKit.Bad, 0.95f);
            _charger = charger;
            if (hauling != null && hauling != _hauling) Call("HAYMAKER  ·  HIT FIRST OR DODGE", UIKit.Bad, 0.95f);
            if (booting != null && booting != _booting && _me.Controller.IsFallen) Call("ROLL AWAY", UIKit.Bad, 0.75f);
            if (snapped != null && snapped != _snapped) Call("THEY SNAPPED", UIKit.Bad, 1f);
            _hauling = hauling;
            _booting = booting;
            _snapped = snapped;
            foreach (var p in NetworkPlayer.All)
            {
                if (p == null || p == _me || !p.IsSpawned) continue;
                int against = 0;
                bool robbed = false;
                foreach (var b in peds.Bodies)
                {
                    if (b == null || !b.Fighting || b.Opponent != p.OwnerClientId) continue;
                    if ((b.transform.position - p.transform.position).sqrMagnitude > 100f) continue;
                    against++;
                    robbed |= b.Frisking;
                }
                string trouble = robbed ? "IS GETTING ROBBED" : p.DraggedBy != null ? null : p.OutCold ? "IS OUT COLD  ·  DRAG THEM" : p.KnockedOut ? "IS DOWN  ·  GET THEM UP" : against >= 2 ? $"VS {against}" : null;
                float distance = Vector3.Distance(p.transform.position, _me.transform.position);
                // In Core Mode they are the loot: say what going back for them is worth.
                if (trouble != null && p.KnockedOut && CoreMode.On && NightManager.Instance.Worth(p) is > 0 and var worth) trouble += $"  ·  ${worth}";
                if (trouble != null && distance > 5f)
                    Point(ref used, p.transform.position + Vector3.up * 1.4f, $"{NameOf(p.OwnerClientId)} {trouble}  ·  {distance:0} M", UIKit.Bad, cam);
            }
        }
        for (int i = used; i < _pointers.Length; i++)
            if (_pointers[i].root.gameObject.activeSelf) _pointers[i].root.gameObject.SetActive(false);
    }

    void OnTook(PlayerCombat.BlockResult result, float damage, Vector3 push)
    {
        switch (result)
        {
            case PlayerCombat.BlockResult.Parried: Call("PERFECT BLOCK  ·  HIT THEM", UIKit.Good); return;
            case PlayerCombat.BlockResult.Blocked: Call("BLOCKED", UIKit.Cyan); return;
            case PlayerCombat.BlockResult.GuardBroken: Call("GUARD BROKEN", UIKit.Bad); break;
        }
        _hurtAt = Time.time;
        _hurtSize = Mathf.Lerp(0.2f, 0.5f, damage / 15f);
        _hurtDir = -push;
    }

    void Marker(Color color, float size) { _markerAt = Time.time; _markerColor = color; _markerSize = size; }

    float _calloutLife = 0.85f;
    void Call(string text, Color color, float life = 0.85f)
    {
        // Money news stays up through the punches that follow it.
        if (life < 1.5f && _calloutLife > 2f && Time.time - _calloutAt < 1.5f) return;
        Write(_callout, _calloutBack, text);
        _callout.color = color;
        _calloutAt = Time.time;
        _calloutLife = life;
    }

    void Spawn(string text, Vector3 world, Color color, float size, float life)
    {
        ref var n = ref _numbers[_nextNumber];
        _nextNumber = (_nextNumber + 1) % _numbers.Length;
        n.world = world;
        n.born = Time.time;
        n.life = life;
        n.size = size;
        n.drift = new Vector2(Random.Range(-34f, 34f), Random.Range(70f, 100f));
        n.text.text = text;
        n.text.color = color;
        n.text.fontSize = size;
        n.text.gameObject.SetActive(true);
    }

    // ─────────────────────────── every frame ───────────────────────────

    void LateUpdate()
    {
        var cam = Camera.main;
        var night = NightManager.Instance;
        bool on = _me != null && _me.IsSpawned && cam != null && (night == null || NightManager.Walking(night.CurrentPhase));
        if (_root.gameObject.activeSelf != on) _root.gameObject.SetActive(on);
        if (!on) return;
        float dt = Time.deltaTime, now = Time.time;
        _ceiling = _root.rect.height * 0.5f - (night != null && night.CurrentPhase == NightPhase.Briefing ? 500f : 290f);

        float hp = _me.Health / _me.HealthMax;
        _hp.Set(hp, dt);
        _hp.fill.color = hp > 0.5f ? Color.Lerp(UIKit.Amber, UIKit.Good, hp * 2f - 1f) : Color.Lerp(UIKit.Bad, UIKit.Amber, hp * 2f);
        _hpText.text = Mathf.CeilToInt(_me.Health).ToString();
        bool grit = _me.Grit > 1f && !_me.KnockedOut;
        _hp.Pale(grit ? Mathf.Clamp01(hp + _me.Grit / _me.HealthMax) : 0f);
        _gritText.enabled = grit;
        if (hp < 0.3f && !_me.KnockedOut && now >= _beatAt)
        {
            _beatAt = now + Mathf.Lerp(0.55f, 0.95f, hp / 0.3f);
            CombatFX.Heartbeat(cam.transform.position, Mathf.Lerp(0.8f, 0.4f, hp / 0.3f));
        }
        var towed = _me.DragVictim;
        var friend = towed != null ? towed : _me.HelpTarget;
        if (_help.gameObject.activeSelf != (friend != null)) _help.gameObject.SetActive(friend != null);
        if (friend != null)
        {
            bool y = _input.LookFromGamepad;
            string who = NameOf(friend.OwnerClientId), wake = $"HOLD {(y ? "Y" : "E")}  ·  GET {who} UP", drag = $"HOLD {(y ? "X" : "R")}  ·  DRAG";
            if (CoreMode.On && night != null && night.CurrentPhase == NightPhase.Run && night.Worth(friend) is > 0 and var haul) who += $" (${haul})";
            _helpText.text = towed != null ? $"DRAGGING {who}{(towed.OutCold ? "" : $"     {wake}")}"
                : !friend.OutCold ? _me.Armed ? wake : $"{wake}     {drag}"
                : $"{who} IS OUT COLD     {(_me.Armed ? "PUT YOUR WEAPON AWAY TO DRAG" : drag)}";
            if (_helpBar.root.gameObject.activeSelf == friend.OutCold) _helpBar.root.gameObject.SetActive(!friend.OutCold);
            _helpBar.Snap(_me.HelpProgress);
        }

        _guard.Set(_combat.Guard, dt);
        _guard.fill.color = _combat.GuardBroken ? UIKit.Bad : _combat.Guarding ? UIKit.Cyan : UIKit.A(UIKit.Cyan, 0.5f);
        Fade(_guardGroup, _combat.Covering || _combat.GuardBroken || _combat.Guard < 0.99f, dt, 12f);

        bool threatened = DrawPlates(cam, dt);
        DrawPointers(cam);
        DrawNumbers(cam, now);

        // Marker: snaps out, then closes.
        float age = (now - _markerAt) / 0.22f;
        for (int i = 0; i < 4; i++)
        {
            float a = 45f + 90f * i;
            var dir = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
            _ticks[i].color = age < 1f ? UIKit.A(_markerColor, 1f - age * age) : Color.clear;
            _ticks[i].rectTransform.anchoredPosition = dir * (Mathf.Lerp(26f, 17f, age) * _markerSize);
            _ticks[i].rectTransform.localScale = Vector3.one * _markerSize;
        }
        _dot.enabled = !_me.Armed && (_combat.FistsUp || threatened);

        float hurt = 1f - Mathf.Clamp01((now - _hurtAt) / 0.7f);
        float low = hp < 0.3f && !_me.KnockedOut ? 0.22f + 0.1f * Mathf.Sin(now * 5f) : 0f;
        _flash.color = new Color(0.9f, 0.04f, 0.08f, Mathf.Max(hurt * _hurtSize, low));
        _from.color = UIKit.A(UIKit.Bad, hurt);
        if (hurt > 0f)
        {
            Vector3 look = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            float angle = -Vector3.SignedAngle(look, Vector3.ProjectOnPlane(_hurtDir, Vector3.up), Vector3.up);
            _from.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
            _from.rectTransform.anchoredPosition = Quaternion.Euler(0f, 0f, angle) * Vector3.up * 170f;
        }

        float call = now - _calloutAt;
        _calloutGroup.alpha = Mathf.Clamp01((_calloutLife - call) * 4f);
        _calloutGroup.transform.localScale = Vector3.one * (1f + 0.35f * Mathf.Exp(-call * 16f));

        // Controls: until they've had a fair chance to sink in.
        if (threatened && _hintLeft > 0f) _hintLeft -= dt;
        bool pad = _input.LookFromGamepad;
        _hintText.text = pad ? "LT / RT + WHIP VIEW  PUNCH     LB  BLOCK     B  HEAVY     X  GRAB     RB  DODGE" : "LMB / RMB + WHIP VIEW  PUNCH     Q  BLOCK     F  HEAVY     R  GRAB     CTRL  DODGE";
        if (CoreMode.On) _hintText.text = pad ? "LT / RT  PUNCH     B  SHOVE     X  GRAB     RB  DODGE" : "LMB / RMB  PUNCH     F  SHOVE     R  GRAB     CTRL  DODGE";
        var opening = _combat.Opening;
        bool teach = threatened && opening != PlayerCombat.Move.None && _learned[(int)opening] < 2;
        if (teach) _hintText.text = opening == PlayerCombat.Move.Superman ? "PUNCH + WHIP DOWN     SUPERMAN PUNCH" : $"PUNCH + WHIP NOW     {MoveName(opening)}";
        else if (!CoreMode.On && threatened && !_me.Grappling && _me.Controller.IntendedSpeed > 4.5f && _learned[(int)PlayerCombat.Move.Slide] < 2)
        {
            teach = true;
            _hintText.text = pad ? "RB WHILE SPRINTING     SLIDE KICK" : "CTRL WHILE SPRINTING     SLIDE KICK";
        }
        bool floored = _me.Controller.CanRoll;
        if (floored) _hintText.text = pad ? "RB     ROLL AWAY AND GET UP" : "CTRL     ROLL AWAY AND GET UP";
        Fade(_hintGroup, floored || threatened && (_hintLeft > 0f || teach) && !_me.Armed && !_me.KnockedOut && !_me.Controller.IsFallen, dt, floored ? 14f : 6f);

        if (_me.KnockedOut && !_wasOut) _koAt = now;
        if (!_me.KnockedOut) _pocketNote = "";
        _wasOut = _me.KnockedOut;
        Fade(_koGroup, _me.KnockedOut, dt, 5f);
        if (_me.KnockedOut)
        {
            var by = _me.DraggedBy;
            int left = Mathf.Max(1, Mathf.CeilToInt(_me.KnockoutLength - (now - _koAt)));
            string what = _me.CanComeTo ? $"{(_input.LookFromGamepad ? "A" : "SPACE")} to get up, or enjoy the ride"
                : by != null ? $"{NameOf(by.OwnerClientId)} is dragging you"
                : _me.OutCold ? $"back up in {left}, unless a friend drags you home"
                : $"back up in {left}{(_me.KnockoutLength > NetworkPlayer.KnockoutSeconds ? ", sooner if a friend helps" : "")}";
            _koText.text = $"{(_me.OutCold ? "OUT COLD" : "KNOCKED OUT")}\n<size=44><color=#D4BA99>{what}</color></size>" +
                (_pocketNote.Length > 0 ? $"\n<size=40><color=#FFC247>{_pocketNote}</color></size>" : "");
        }
    }

    static void Fade(CanvasGroup g, bool on, float dt, float speed) => g.alpha = Mathf.MoveTowards(g.alpha, on ? 1f : 0f, dt * speed);

    bool DrawPlates(Camera cam, float dt)
    {
        foreach (var p in _plates) p.used = false;
        bool threatened = false;
        var peds = PedestrianSystem.Instance;
        if (peds != null)
        {
            foreach (var b in peds.Bodies)
            {
                if (b == null || !b.gameObject.activeInHierarchy) continue;
                float distance = (b.transform.position - _me.transform.position).sqrMagnitude;
                if (distance > PlateRange * PlateRange) continue;
                bool after = b.Fighting && b.Opponent == _me.OwnerClientId;
                threatened |= after;
                bool recent = Time.time - b.ShownAt < PlateHold;
                if (!after && !recent && b.GuardSide == GuardDirection.None) continue;
                var plate = Claim(b);
                if (plate == null) break;
                DrawOpponent(plate, b, cam, dt);
            }
        }
        foreach (var np in NetworkPlayer.All)
        {
            if (np == null || np == _me || np.Health >= np.HealthMax - 0.5f) continue;
            if ((np.transform.position - _me.transform.position).sqrMagnitude > 400f) continue;
            var plate = Claim(np);
            if (plate == null) break;
            plate.name.text = np.OutCold ? "OUT COLD" : np.KnockedOut ? "KNOCKED OUT" : "";
            plate.name.color = UIKit.Text;
            plate.health.fill.color = UIKit.Good;
            plate.health.Set(np.Health / np.HealthMax, dt);
            plate.stun.root.gameObject.SetActive(false);
            Guard(plate, GuardDirection.None, 0f);
            plate.ring.enabled = plate.alert.enabled = false;
            Place(plate, np.transform.position + Vector3.up * 1.6f, cam);
        }
        foreach (var p in _plates)
        {
            if (p.used) continue;
            p.owner = null;
            if (p.root.gameObject.activeSelf) p.root.gameObject.SetActive(false);
        }
        return threatened;
    }

    Plate Claim(Object owner)
    {
        Plate free = null;
        foreach (var p in _plates)
        {
            if (p.owner == owner) { p.used = true; return p; }
            if (p.owner == null && free == null) free = p;
        }
        if (free == null) return null;
        free.owner = owner;
        free.used = true;
        free.health.Snap(1f);
        free.stun.Snap(0f);
        return free;
    }

    void DrawOpponent(Plate p, PedestrianBody b, Camera cam, float dt)
    {
        bool known = Time.time - b.ShownAt < 14f;   // the host forgets a fight about as fast
        p.name.text = b.Loot > 0 ? "THIEF" : b.Id >= 20000 ? (b.Combat != null && b.Combat.Profile.poise > 30f ? "ENFORCER" : "RIVAL") : b.Personality.ToString().ToUpperInvariant();
        if (b.Loot == 0 && b.Id < 20000 && b.Combat != null && b.Personality != PedPersonality.Grumpy) p.name.text = "MATE";
        if (b.Enraged) p.name.text = "FURIOUS";
        p.name.color = b.Enraged ? Color.Lerp(UIKit.Bad, Color.white, 0.3f + 0.3f * Mathf.Sin(Time.time * 12f)) : UIKit.Text;
        p.health.fill.color = UIKit.Bad;
        p.health.Set(known ? b.ShownHealth : 1f, dt);
        bool fighter = b.Combat != null;
        p.stun.root.gameObject.SetActive(fighter);
        if (fighter)
        {
            // Their footing comes back after a pause without a clean hit, like on the host.
            float back = Mathf.Max(0f, Time.time - b.ShownAt - b.Combat.Profile.poiseRecoveryDelay) * b.Combat.Profile.poisePerSecond / b.Combat.Profile.poise;
            float stun = b.Current is PedestrianBody.State.Down or PedestrianBody.State.GettingUp ? 0f : Mathf.Max(0f, b.ShownStun - back);
            p.stun.Set(stun, dt);
            p.stun.fill.color = stun >= 0.62f ? Color.Lerp(UIKit.Amber, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.time * 18f)) : UIKit.Amber;
        }
        Vector3 head = b.transform.position + Vector3.up * 1.98f;
        Place(p, head, cam);

        // Guard sides are theirs: mirror them for whoever is looking.
        float chest = (Screen(cam, b.transform.position + Vector3.up * 1.3f) - Screen(cam, head)).y;
        Guard(p, PedestrianBody.MirrorSide(b.GuardSide), chest);

        float warn = b.Opponent == _me.OwnerClientId ? b.Telegraph : 0f;
        p.ring.enabled = p.alert.enabled = warn > 0f;
        if (warn <= 0f) return;
        // Up close the plate is already under the clock: the ring goes round their face instead.
        var at = new Vector2(0f, p.root.anchoredPosition.y > _ceiling - 1f ? -96f : 82f);
        Color c = Color.Lerp(UIKit.Amber, UIKit.Bad, warn);
        p.ring.rectTransform.anchoredPosition = p.alert.rectTransform.anchoredPosition = at;
        bool big = b.LoadingHeavy;   // the one you can't block looks nothing like the others
        if (big) c = Color.Lerp(Color.white, UIKit.Pink, 0.5f + 0.5f * Mathf.Sin(Time.time * 30f));
        p.ring.rectTransform.localScale = Vector3.one * (Mathf.Lerp(1.5f, 0.32f, warn) * (big ? 1.9f : 1f));
        p.alert.rectTransform.localScale = Vector3.one * (big ? 1.7f : 1f);
        p.ring.color = c;
        p.alert.color = c;
    }

    static void Guard(Plate p, GuardDirection seen, float chest)
    {
        p.left.enabled = seen == GuardDirection.Left;
        p.right.enabled = seen == GuardDirection.Right;
        p.high.enabled = seen == GuardDirection.High;
        p.low.enabled = seen == GuardDirection.Low;
        float half = Mathf.Clamp(-chest * 0.62f, 36f, 170f), y = chest - 30f;
        p.left.rectTransform.anchoredPosition = new Vector2(-half, y);
        p.right.rectTransform.anchoredPosition = new Vector2(half, y);
        p.high.rectTransform.anchoredPosition = new Vector2(0f, y + half * 0.8f);
        p.low.rectTransform.anchoredPosition = new Vector2(0f, y - half * 0.8f);
    }

    Vector3 Screen(Camera cam, Vector3 world)
    {
        Vector3 v = cam.WorldToViewportPoint(world);
        Rect r = _root.rect;
        return new Vector3((v.x - 0.5f) * r.width, (v.y - 0.5f) * r.height, v.z);
    }

    void Place(Plate p, Vector3 world, Camera cam)
    {
        Vector3 at = Screen(cam, world);
        bool visible = at.z > 0.1f;
        if (p.root.gameObject.activeSelf != visible) p.root.gameObject.SetActive(visible);
        if (!visible) return;
        // Up close the head leaves the top of the view. Keep the plate on screen, clear of the clock.
        at.y = Mathf.Min(at.y, _ceiling);
        p.root.anchoredPosition = at;
        p.root.localScale = Vector3.one * Mathf.Clamp(2.6f / Mathf.Max(1f, at.z), 0.6f, 1.15f);
    }

    void DrawNumbers(Camera cam, float now)
    {
        for (int i = 0; i < _numbers.Length; i++)
        {
            ref var n = ref _numbers[i];
            if (!n.text.gameObject.activeSelf) continue;
            float t = (now - n.born) / n.life;
            Vector3 at = Screen(cam, n.world);
            if (t >= 1f || at.z < 0.1f) { n.text.gameObject.SetActive(false); continue; }
            at.y = Mathf.Min(at.y, _ceiling - 70f);
            float ease = 1f - (1f - t) * (1f - t);
            n.text.rectTransform.anchoredPosition = (Vector2)at + n.drift * ease;
            n.text.rectTransform.localScale = Vector3.one * (1f + 0.7f * Mathf.Exp(-(now - n.born) * 22f));
            n.text.alpha = Mathf.Clamp01((1f - t) * 2.5f);
        }
    }
}
