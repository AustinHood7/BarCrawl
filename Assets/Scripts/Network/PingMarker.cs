using UnityEngine;

/// <summary>
/// "Over here!" marker: a glowing beam + ring at a point, in the pinging player's colour,
/// with their name. Purely local visuals; <see cref="NetworkPlayer"/> sends the ping to everyone.
/// </summary>
public class PingMarker : MonoBehaviour
{
    private const float Lifetime = 4f;
    private static Material _sharedMat;

    private float _age;
    private Material _mat;
    private Color _color;
    private Transform _beam, _ring;
    private TMPro.TextMeshPro _label;

    public static void Spawn(Vector3 point, Color color, string playerName)
    {
        var go = new GameObject("Ping");
        go.transform.position = point;
        go.AddComponent<PingMarker>().Init(color, playerName);
    }

    void Init(Color color, string playerName)
    {
        _color = color;
        if (_sharedMat == null)
        {
            _sharedMat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            _sharedMat.SetFloat("_Surface", 1f); // transparent
            _sharedMat.SetFloat("_Blend", 1f);   // additive
            _sharedMat.SetOverrideTag("RenderType", "Transparent");
            _sharedMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _sharedMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            _sharedMat.SetInt("_ZWrite", 0);
            _sharedMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            _sharedMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        _mat = new Material(_sharedMat);

        _beam = MakePart(PrimitiveType.Cylinder, new Vector3(0.12f, 2.5f, 0.12f), Vector3.up * 2.5f);
        _ring = MakePart(PrimitiveType.Cylinder, new Vector3(1.2f, 0.02f, 1.2f), Vector3.up * 0.03f);

        var labelGo = new GameObject("Label");
        labelGo.transform.SetParent(transform, false);
        labelGo.transform.localPosition = Vector3.up * 5.4f;
        _label = labelGo.AddComponent<TMPro.TextMeshPro>();
        _label.text = string.IsNullOrEmpty(playerName) ? "!" : playerName + "!";
        _label.alignment = TMPro.TextAlignmentOptions.Center;
        _label.fontSize = 3f;
        _label.color = color;
        _label.rectTransform.sizeDelta = new Vector2(6f, 1.2f);

        var light = new GameObject("Light").AddComponent<Light>();
        light.transform.SetParent(transform, false);
        light.transform.localPosition = Vector3.up * 1f;
        light.type = LightType.Point;
        light.color = color;
        light.range = 5f;
        light.intensity = 4f;
        light.shadows = LightShadows.None;
    }

    Transform MakePart(PrimitiveType type, Vector3 scale, Vector3 localPos)
    {
        var go = GameObject.CreatePrimitive(type);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localScale = scale;
        go.transform.localPosition = localPos;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = _mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    void Update()
    {
        _age += Time.deltaTime;
        float t = _age / Lifetime;
        if (t >= 1f) { Destroy(gameObject); return; }

        float fade = 1f - t * t;
        float pulse = 0.75f + 0.25f * Mathf.Sin(_age * 8f);
        _mat.SetColor("_BaseColor", new Color(_color.r, _color.g, _color.b, 0.6f * fade * pulse) * 2f);
        _ring.localScale = new Vector3(1.2f + _age * 0.6f, 0.02f, 1.2f + _age * 0.6f);

        Camera cam = Camera.main;
        if (cam != null && _label != null)
        {
            _label.alpha = fade;
            Vector3 toCam = _label.transform.position - cam.transform.position;
            if (toCam.sqrMagnitude > 0.01f) _label.transform.rotation = Quaternion.LookRotation(toCam, Vector3.up);
        }
    }

    void OnDestroy()
    {
        if (_mat != null) Destroy(_mat);
    }
}
