using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Linear vertex-colour gradient over a graphic (horizontal or vertical), multiplied with its colour.</summary>
public class UIGradient : BaseMeshEffect
{
    public Color from = Color.white, to = Color.white;
    public bool vertical;

    public void Set(Color a, Color b, bool isVertical)
    {
        from = a; to = b; vertical = isVertical;
        if (graphic != null) graphic.SetVerticesDirty();
    }

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || vh.currentVertCount == 0) return;
        var rect = graphic.rectTransform.rect;
        var v = new UIVertex();
        for (int i = 0; i < vh.currentVertCount; i++)
        {
            vh.PopulateUIVertex(ref v, i);
            float t = vertical ? Mathf.InverseLerp(rect.yMax, rect.yMin, v.position.y) : Mathf.InverseLerp(rect.xMin, rect.xMax, v.position.x);
            v.color *= Color.Lerp(from, to, t);
            vh.SetUIVertex(v, i);
        }
    }
}
