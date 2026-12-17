using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Sizes a chip to its label.</summary>
[ExecuteAlways]
public class ChipSizer : MonoBehaviour
{
    public TextMeshProUGUI label;
    public float height = 30f;

    public void Refresh()
    {
        if (label == null) return;
        var rt = (RectTransform)transform;
        rt.sizeDelta = new Vector2(label.GetPreferredValues(label.text).x + 26f, height);
    }

    void LateUpdate() => Refresh();
}
