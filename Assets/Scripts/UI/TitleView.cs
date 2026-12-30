using TMPro;
using UnityEngine;

/// <summary>
/// The picture you see while the game starts: the crew falling out of the Dive, under the sign. It covers the loading and
/// nothing else. As soon as you stand in your house any button takes it away, and after a moment it goes by itself, so
/// there is never a menu between you and the game. ConnectionMenu shows it once; tests and headless runs never do.
/// The picture is two layers in the same frame (street, crew) that sway apart a little. ArtSource/UI/title.py, logo.py.
/// </summary>
public sealed class TitleView : MonoBehaviour
{
    const float AtLeast = 2.2f, ByItself = 4.5f, FadeOut = .55f;

    CanvasGroup _group;
    RectTransform _street, _crew, _logo;
    TextMeshProUGUI _line;
    float _t, _ready = -1f, _out = -1f;

    public static TitleView Create(Camera previewCamera = null)
    {
        UIKit.EnsureEventSystem();
        var canvas = UIKit.MakeCanvas("Title", 90, previewCamera);
        var view = canvas.gameObject.AddComponent<TitleView>();
        view.Build(canvas.transform);
        return view;
    }

    void Build(Transform root)
    {
        _group = root.gameObject.AddComponent<CanvasGroup>();
        UIKit.Img(root, "Dark", null, new Color(.05f, .025f, .04f, 1f), true).rectTransform.Fill();
        (_street, _crew) = Picture(root);
        _logo = UIKit.Img(root, "Logo", UIKit.Art("UI/Logo"), Color.white).rectTransform;
        _logo.At(UIKit.TopLeft, new Vector2(78f, -44f), new Vector2(800f, 500f));
        _logo.pivot = new Vector2(.5f, .9f);     // it hangs from its bolts
        _logo.anchoredPosition = new Vector2(478f, -94f);
        _line = UIKit.Label(root, "Line", "", UIKit.Face.Display, 34f, UIKit.Text, TextAlignmentOptions.BottomLeft, UIKit.Painted(UIKit.Face.Display));
        _line.rectTransform.At(UIKit.BottomLeft, new Vector2(64f, 30f), new Vector2(900f, 44f));
        Pose(0f);
        SetReady(false);
    }

    /// <summary>The two layers, filling the screen whatever its shape. Also the wall behind the menu when there is no session.</summary>
    public static (RectTransform street, RectTransform crew) Picture(Transform parent)
    {
        RectTransform Layer(string name)
        {
            var img = UIKit.Img(parent, name, UIKit.Art("UI/" + name), Color.white);
            var fit = img.gameObject.AddComponent<UnityEngine.UI.AspectRatioFitter>();
            fit.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = 16f / 9f;
            return img.rectTransform;
        }
        return (Layer("TitleStreet"), Layer("TitleCrew"));
    }

    /// <summary>You're in your house: from now on any button ends it.</summary>
    public void SetReady(bool ready)
    {
        if (ready && _ready < 0f) _ready = _t;
        _line.text = ready ? "PRESS ANYTHING" : "FINDING YOUR KEYS…";
    }

    public void Leave() { if (_out < 0f) _out = _t; }

    void Update()
    {
        _t += Mathf.Min(Time.unscaledDeltaTime, .05f);   // loading hitches don't make it jump
        Pose(_t);
        if (_ready >= 0f && _t > AtLeast && (PlayerInputReader.AnythingPressed || _t > Mathf.Max(AtLeast, _ready) + ByItself)) Leave();
        if (_out < 0f) return;
        float k = (_t - _out) / FadeOut;
        _group.blocksRaycasts = false;
        _group.alpha = 1f - k;
        if (k >= 1f) Destroy(gameObject);
    }

    // Slow noise, never a beat: the street and the crew drift apart, the sign hangs a little loose.
    void Pose(float t)
    {
        float N(float speed, float seed) => Mathf.PerlinNoise(t * speed, seed) * 2f - 1f;
        _street.localScale = Vector3.one * 1.045f;
        _street.localRotation = Quaternion.Euler(0f, 0f, .35f * N(.16f, 3f));
        _street.anchoredPosition = new Vector2(9f * N(.19f, 7f), 5f * N(.15f, 11f));
        _crew.localScale = Vector3.one * 1.045f;
        _crew.localRotation = Quaternion.Euler(0f, 0f, .55f * N(.22f, 17f));
        _crew.anchoredPosition = new Vector2(-14f * N(.21f, 23f), 4f * N(.17f, 29f));
        _logo.localRotation = Quaternion.Euler(0f, 0f, 1.1f * N(.33f, 31f));
        var c = _line.color;
        c.a = .72f + .22f * N(.6f, 37f);
        _line.color = c;
    }
}
