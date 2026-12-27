using UnityEngine;

/// <summary>Stops drawing a bar's furniture from far down the street (the walls, floor and lights stay). Local, play mode only.</summary>
public class BarInterior : MonoBehaviour
{
    public static float Detail = 42f;
    Transform _door;
    Renderer[] _parts;
    bool _shown = true;
    float _next;

    internal void Init(Transform door) => _door = door;

    void Start()   // after the city has been merged and batched
    {
        _parts = GetComponentsInChildren<Renderer>(true);
        _next = Time.time + Random.value * .3f;
    }

    void Update()
    {
        if (Time.time < _next || _door == null) return;
        _next = Time.time + .3f;
        var cam = Camera.main;
        if (cam == null) return;
        bool show = (cam.transform.position - _door.position).magnitude < Detail + (_shown ? 3f : 0f);
        if (show == _shown) return;
        _shown = show;
        foreach (var r in _parts) if (r != null) r.forceRenderingOff = !show;
    }
}
