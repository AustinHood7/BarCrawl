using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Hover feel for buttons: a slight grow and a brighter glow.</summary>
public class UIHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public Image glow;
    bool _over;
    float _t;
    float _glowBase = -1f;
    Selectable _sel;

    void Awake() => _sel = GetComponent<Selectable>();
    public void OnPointerEnter(PointerEventData e) => _over = true;
    public void OnPointerExit(PointerEventData e) => _over = false;
    void OnDisable() { _over = false; _t = 0f; transform.localScale = Vector3.one; }

    void Update()
    {
        bool on = _over && (_sel == null || _sel.IsInteractable());
        _t = UIKit.Damp(_t, on ? 1f : 0f, 18f, Time.unscaledDeltaTime);
        transform.localScale = Vector3.one * (1f + 0.035f * _t);
        if (glow != null)
        {
            if (_glowBase < 0f) _glowBase = glow.color.a;
            var c = glow.color;
            c.a = _glowBase + 0.35f * _t;
            glow.color = c;
        }
    }
}
