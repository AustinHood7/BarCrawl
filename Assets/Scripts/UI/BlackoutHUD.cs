using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The blackout's own bit of screen, apart from the rest of the HUD: "get in" when something to hide in is in reach, the gap
/// you look out through while you're in it, how much breath you have, and two short lines (run or hide / the power's back).
/// Local, reads everything from <see cref="NetworkPlayer"/> and <see cref="NightManager"/>. Added to Managers by NightManager.
/// </summary>
public sealed class BlackoutHUD : MonoBehaviour
{
    Canvas _canvas;
    RectTransform _prompt, _lungs, _fill;
    TextMeshProUGUI _what, _state, _line, _key, _keyOut, _keyHold, _out;
    Image _air;
    RawImage _gap;
    readonly Texture2D[] _gaps = new Texture2D[2];
    float _lineUntil;
    BlackoutPhase _was;
    /// <summary>What the prompt says now (tests).</summary>
    public string Prompt => _prompt != null && _prompt.gameObject.activeSelf ? _what.text : null;
    public string Line => _line != null && Time.time < _lineUntil ? _line.text : null;

    void OnDestroy()
    {
        if (_canvas != null) Destroy(_canvas.gameObject);
        foreach (var t in _gaps) if (t != null) Destroy(t);
    }

    void Build()
    {
        _canvas = UIKit.MakeCanvas("Blackout HUD", 9);
        DontDestroyOnLoad(_canvas.gameObject);
        var root = _canvas.transform;

        _gap = UIKit.Node("Gap", root).gameObject.AddComponent<RawImage>();
        _gap.raycastTarget = false; _gap.rectTransform.Fill();

        _prompt = UIKit.Panel(root, "Hide", UIKit.Amber);
        _prompt.At(UIKit.Bottom, new Vector2(0f, 250f), new Vector2(430f, 66f));
        (_key, _) = Cap(_prompt, "E", 22f);
        _what = UIKit.Label(_prompt, "What", "", UIKit.Face.Bold, 27f, UIKit.Text);
        _what.rectTransform.Fill(82f, 0f, 16f, 0f); _what.alignment = TextAlignmentOptions.Left;

        _lungs = UIKit.Panel(root, "Breath", UIKit.Cyan);
        _lungs.At(UIKit.Bottom, new Vector2(0f, 122f), new Vector2(620f, 104f));
        (_keyHold, _) = Cap(_lungs, "SPACE", 22f, 20f);
        _state = UIKit.Label(_lungs, "State", "", UIKit.Face.Bold, 25f, UIKit.Text);
        _state.rectTransform.Fill(148f, 10f, 200f, 52f); _state.alignment = TextAlignmentOptions.Left;
        (_keyOut, _) = Cap(_lungs, "E", 454f, 20f);
        _out = UIKit.Label(_lungs, "Out", "Get out", UIKit.Face.Bold, 25f, UIKit.Muted);
        _out.rectTransform.Fill(504f, 10f, 8f, 52f); _out.alignment = TextAlignmentOptions.Left;
        var trough = UIKit.Img(_lungs, "Trough", UIKit.Rounded(8), new Color(0f, 0f, 0f, .55f));
        trough.rectTransform.Fill(22f, 68f, 22f, 18f);
        _air = UIKit.Img(trough.transform, "Air", UIKit.Rounded(8), UIKit.Cyan);
        _fill = _air.rectTransform; _fill.Fill();

        _line = UIKit.Label(root, "Line", "", UIKit.Face.Display, 58f, UIKit.Bad, TextAlignmentOptions.Center);
        _line.rectTransform.At(UIKit.Center, new Vector2(0f, 210f), new Vector2(1400f, 80f));
    }

    static (TextMeshProUGUI label, RectTransform cap) Cap(Transform parent, string key, float x, float y = 0f)
    {
        var cap = UIKit.KeyCap(parent, key, 38f);
        cap.anchorMin = cap.anchorMax = UIKit.Left; cap.pivot = new Vector2(0f, .5f);
        cap.anchoredPosition = new Vector2(x, y);
        return (cap.GetComponentInChildren<TextMeshProUGUI>(), cap);
    }

    void LateUpdate()
    {
        var night = NightManager.Instance;
        var me = NetworkPlayer.Local;
        var phase = night != null && night.IsSpawned ? night.Blackout : BlackoutPhase.None;
        bool inside = me != null && me.Hidden;
        if (phase == BlackoutPhase.None && !inside && Time.time > _lineUntil && _was == BlackoutPhase.None)
        {
            if (_canvas != null && _canvas.enabled) _canvas.enabled = false;
            return;
        }
        if (_canvas == null) Build();
        _canvas.enabled = true;

        if (phase != _was)
        {
            if (phase == BlackoutPhase.Hunt && _was == BlackoutPhase.Arrival) Say("RUN OR HIDE", UIKit.Bad, 3.2f);
            else if (phase == BlackoutPhase.None && _was == BlackoutPhase.Returning && night != null && night.CurrentPhase == NightPhase.Run) Say("THE LIGHTS ARE BACK", UIKit.Good, 3f);
            _was = phase;
        }
        _line.gameObject.SetActive(Time.time < _lineUntil);
        if (Time.time < _lineUntil) _line.alpha = Mathf.Clamp01((_lineUntil - Time.time) * 1.5f);

        bool pad = me != null && me.TryGetComponent<PlayerInputReader>(out var input) && input.LookFromGamepad;
        NightManager.HideSpot spot = default;
        int near = me != null && me.CanHide && phase is not (BlackoutPhase.None or BlackoutPhase.Returning) ? night.NearbyHide(me, out spot) : -1;
        _prompt.gameObject.SetActive(near >= 0);
        if (near >= 0)
        {
            bool full = night.HideFull(near);
            _what.text = full ? "No room " + spot.Name : "Hide " + spot.Name;
            _what.color = full ? UIKit.Muted : UIKit.Text;
            _key.text = pad ? "Y" : "E";
        }

        _lungs.gameObject.SetActive(inside);
        _gap.enabled = inside;
        if (!inside) return;
        var where = me.HideIndex < night.HidesNow.Count ? night.HidesNow[me.HideIndex].Kind : HideKind.Skip;
        _gap.texture = Gap(where == HideKind.Bush ? 1 : 0);
        _keyHold.text = pad ? "A" : "SPACE"; _keyOut.text = pad ? "Y" : "E";
        _state.text = me.Gasping ? "Catching your breath" : me.HoldsBreath ? "Not a sound" : "Hold your breath";
        _state.color = me.Gasping ? UIKit.Bad : me.HoldsBreath ? UIKit.Cyan : UIKit.Text;
        _fill.anchorMax = new Vector2(Mathf.Max(.02f, me.Breath), 1f);
        _air.color = me.Gasping || me.Breath < .25f ? UIKit.Bad : UIKit.Cyan;
    }

    void Say(string line, Color color, float seconds) { _line.text = line; _line.color = color; _lineUntil = Time.time + seconds; }

    // What's between you and the street: a lid held open a hand's width, or leaves.
    Texture2D Gap(int kind)
    {
        if (_gaps[kind] != null) return _gaps[kind];
        const int W = 256, H = 144;
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = (x + .5f) / W * 2f - 1f, v = (y + .5f) / H * 2f - 1f, a;
                if (kind == 0)
                {
                    float edge = .50f + .03f * Mathf.PerlinNoise(u * 5f + 7f, 2f), side = .90f;
                    a = Mathf.Max(Mathf.SmoothStep(0f, 1f, (Mathf.Abs(v) - edge) / .16f), Mathf.SmoothStep(0f, 1f, (Mathf.Abs(u) - side) / .1f));
                }
                else
                {
                    float leaf = Mathf.PerlinNoise(u * 9f + 3f, v * 6f + 5f) * .6f + Mathf.PerlinNoise(u * 21f + 9f, v * 14f) * .4f;
                    a = Mathf.SmoothStep(0f, 1f, (new Vector2(u * .95f, v * 1.05f).magnitude + leaf * .75f - .98f) / .1f);
                }
                px[y * W + x] = new Color(kind == 0 ? .012f : .012f, kind == 0 ? .012f : .022f, kind == 0 ? .016f : .014f, a * .985f);
            }
        var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        t.SetPixels32(px); t.Apply(false, true);
        return _gaps[kind] = t;
    }
}
