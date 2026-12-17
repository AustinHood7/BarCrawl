using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Highlights a text field's border while it has focus.</summary>
public class UIFieldFocus : MonoBehaviour
{
    public TMP_InputField field;
    public Image border;

    void Update()
    {
        if (field == null || border == null) return;
        border.color = field.isFocused ? UIKit.A(UIKit.Pink, 0.9f) : new Color(1f, 1f, 1f, 0.16f);
    }
}
