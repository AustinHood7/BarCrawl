using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Last night, one picture at a time (uGUI via <see cref="UIKit"/>, local only). CrawlHUD opens it in the morning and
/// at the fridge and feeds it the album. Saving writes the card exactly as it looks to this machine's own disk.
/// </summary>
public sealed class PhotoView : MonoBehaviour
{
    public event Action<Photo> Pin;
    public event Action Closed;

    CanvasGroup _group;
    RectTransform _card;
    RawImage _picture;
    TextMeshProUGUI _title, _sub, _caption, _stamp, _count, _note;
    UIKit.ButtonRefs _next, _pin, _save;
    readonly List<Photo> _photos = new();
    Func<Photo, bool> _pinned;
    int _at, _last;
    float _shown;
    bool _saving;

    public bool Open { get; private set; }
    public Photo Current => _at < _photos.Count ? _photos[_at] : null;
    static string Folder => Path.Combine(Application.persistentDataPath, "Photos");

    public static PhotoView Create()
    {
        UIKit.EnsureEventSystem();
        var canvas = UIKit.MakeCanvas("PhotoCanvas", 70);
        DontDestroyOnLoad(canvas.gameObject);
        var view = canvas.gameObject.AddComponent<PhotoView>();
        view.Build(canvas.transform);
        return view;
    }

    void Build(Transform root)
    {
        _group = root.gameObject.AddComponent<CanvasGroup>();
        UIKit.Img(root, "Dark", null, new Color(.07f, .035f, .05f, .985f), true).rectTransform.Fill();
        _title = UIKit.Label(root, "Title", "LAST NIGHT", UIKit.Face.Display, 76f, UIKit.Text, TextAlignmentOptions.Center);
        _title.rectTransform.At(UIKit.Top, new Vector2(0f, -34f), new Vector2(1200f, 84f));
        _sub = UIKit.Label(root, "Sub", "", UIKit.Face.Body, 26f, UIKit.Muted, TextAlignmentOptions.Center);
        _sub.rectTransform.At(UIKit.Top, new Vector2(0f, -116f), new Vector2(1200f, 34f));

        _card = UIKit.Node("Card", root).At(UIKit.Center, new Vector2(0f, 6f), new Vector2(860f, 760f));
        UIKit.Img(_card, "Shadow", UIKit.Glow(14, 20), new Color(0f, 0f, 0f, .7f)).rectTransform.Fill(-26f, -14f, -26f, -36f);
        UIKit.Img(_card, "Paper", null, new Color(.955f, .935f, .885f)).rectTransform.Fill();
        _picture = UIKit.Node("Picture", _card).gameObject.AddComponent<RawImage>();
        _picture.raycastTarget = false;
        _picture.rectTransform.At(UIKit.Top, new Vector2(0f, -34f), new Vector2(792f, 594f));
        // The date in the corner, the way cheap cameras do it.
        _stamp = UIKit.Label(_card, "Stamp", "", UIKit.Face.Display, 32f, new Color(1f, .62f, .20f), TextAlignmentOptions.Right);
        _stamp.rectTransform.At(UIKit.TopRight, new Vector2(-52f, -580f), new Vector2(420f, 40f));
        _caption = UIKit.Label(_card, "Caption", "", UIKit.Face.Body, 42f, UIKit.PaperInk, TextAlignmentOptions.Center, UIKit.Inked(UIKit.Face.Body));
        _caption.richText = false;
        _caption.enableAutoSizing = true; _caption.fontSizeMin = 22f; _caption.fontSizeMax = 42f;
        _caption.fontStyle = FontStyles.Italic;
        _caption.rectTransform.At(UIKit.Bottom, new Vector2(0f, 26f), new Vector2(780f, 82f));

        _pin = UIKit.MakeButton(root, "Pin", "PUT IT ON THE FRIDGE", UIKit.ButtonStyle.Secondary, () => { if (Current != null) Pin?.Invoke(Current); }, 28f);
        _pin.root.At(UIKit.Bottom, new Vector2(-330f, 46f), new Vector2(300f, 60f));
        _next = UIKit.MakeButton(root, "Next", "NEXT", UIKit.ButtonStyle.Primary, Next, 32f);
        _next.root.At(UIKit.Bottom, new Vector2(0f, 46f), new Vector2(300f, 60f));
        _save = UIKit.MakeButton(root, "Save", "SAVE PICTURE", UIKit.ButtonStyle.Secondary, Save, 28f);
        _save.root.At(UIKit.Bottom, new Vector2(330f, 46f), new Vector2(300f, 60f));
        _count = UIKit.Label(root, "Count", "", UIKit.Face.Display, 28f, UIKit.Dim, TextAlignmentOptions.Center);
        _count.rectTransform.At(UIKit.Bottom, new Vector2(0f, 110f), new Vector2(300f, 34f));
        _note = UIKit.Label(root, "Note", "", UIKit.Face.Body, 20f, UIKit.Muted, TextAlignmentOptions.Center);
        _note.rectTransform.At(UIKit.Bottom, new Vector2(0f, 12f), new Vector2(1500f, 28f));
        Hide();
    }

    /// <summary>Last night's pictures first (<paramref name="last"/> of them), then what else hangs on the fridge.</summary>
    public void Show(IReadOnlyList<Photo> roll, IReadOnlyList<Photo> fridge, string line, Func<Photo, bool> pinned)
    {
        _photos.Clear();
        _photos.AddRange(roll);
        _last = _photos.Count;
        foreach (var p in fridge) if (!_photos.Contains(p)) _photos.Add(p);
        if (_photos.Count == 0) return;
        _pinned = pinned;
        _sub.text = line;
        Open = true;
        _group.blocksRaycasts = _group.interactable = true;
        Turn(0);
    }

    /// <summary>In the morning only last night counts; the rest is for whoever stands at the fridge.</summary>
    public void OnlyLastNight() { if (_photos.Count > _last) _photos.RemoveRange(_last, _photos.Count - _last); Turn(0); }

    public void Next()
    {
        if (!Open || _saving) return;
        if (_at + 1 < _photos.Count) Turn(_at + 1); else Close();
    }

    public void Close()
    {
        if (!Open) return;
        Hide();
        Closed?.Invoke();
    }

    void Hide()
    {
        Open = false;
        _group.alpha = 0f;
        _group.blocksRaycasts = _group.interactable = false;
    }

    void Turn(int at)
    {
        _at = at;
        _shown = Time.unscaledTime;
        var p = _photos[at];
        _picture.texture = p.Texture;
        _caption.text = p.Info.Caption.ToString();
        string city = p.Info.City.ToString().ToUpperInvariant();
        int clock = (NightManager.Instance != null ? Mathf.RoundToInt(NightManager.Instance.StartMinutes) : 0) + p.Info.Clock;
        _stamp.text = $"{city}  {clock / 60 % 24:00}:{clock % 60:00}";
        _title.text = at < _last ? "LAST NIGHT" : "FROM THE FRIDGE";
        _note.text = "";
    }

    void Update()
    {
        if (!Open) return;
        float t = Mathf.Clamp01((Time.unscaledTime - _shown) / .28f), ease = 1f - Mathf.Pow(1f - t, 3f);
        _group.alpha = Mathf.MoveTowards(_group.alpha, 1f, Time.unscaledDeltaTime * 5f);
        var p = Current;
        float tilt = ((p.Info.Id * 53) % 9 - 4) * .7f;
        // Dropped on the pile.
        _card.localRotation = Quaternion.Euler(0f, 0f, _saving ? 0f : Mathf.Lerp(tilt * 4f, tilt, ease));
        _card.localScale = Vector3.one * (_saving ? 1f : Mathf.Lerp(1.12f, 1f, ease));
        _card.anchoredPosition = new Vector2(0f, Mathf.Lerp(60f, 6f, ease));
        _count.text = $"{_at + 1} / {_photos.Count}";
        _next.label.text = _at + 1 < _photos.Count ? "NEXT" : "DONE";
        bool up = _pinned != null && _pinned(p);
        _pin.button.interactable = _at < _last && !up;
        _pin.label.text = up ? "ON THE FRIDGE" : _at < _last ? "PUT IT ON THE FRIDGE" : "ON THE FRIDGE";
    }

    void Save() { if (Open && !_saving && Current != null) StartCoroutine(SaveCard()); }

    // What you see is what you get: the card, straight, cut out of the screen.
    IEnumerator SaveCard()
    {
        _saving = true;
        yield return null;
        yield return new WaitForEndOfFrame();
        var corners = new Vector3[4];
        _card.GetWorldCorners(corners);
        var from = Vector2.Max(corners[0], Vector2.zero);
        var to = Vector2.Min(corners[2], new Vector2(Screen.width, Screen.height));
        string note;
        try
        {
            var shot = new Texture2D(Mathf.Max(1, (int)(to.x - from.x)), Mathf.Max(1, (int)(to.y - from.y)), TextureFormat.RGB24, false);
            shot.ReadPixels(new Rect(from.x, from.y, shot.width, shot.height), 0, 0);
            shot.Apply();
            Directory.CreateDirectory(Folder);
            string file = Path.Combine(Folder, $"BarCrawl {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
            File.WriteAllBytes(file, shot.EncodeToPNG());
            Destroy(shot);
            note = "Saved to " + file;
        }
        catch (Exception e) { note = "Couldn't save it: " + e.Message; }
        _saving = false;
        _note.text = note;
    }
}
