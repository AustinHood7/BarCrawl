using UnityEngine;

/// <summary>A moored boat riding the swell. Local scenery.</summary>
public class Afloat : MonoBehaviour
{
    public float phase;
    Vector3 _at; Quaternion _rot; bool _set;

    void Update()
    {
        if (!_set) { _at = transform.localPosition; _rot = transform.localRotation; _set = true; }
        float t = Time.time * .7f + phase;
        transform.localPosition = _at + Vector3.up * (.09f * Mathf.Sin(t) + .04f * Mathf.Sin(t * 1.7f));
        transform.localRotation = _rot * Quaternion.Euler(1.0f * Mathf.Sin(t * .8f), 0f, 1.6f * Mathf.Sin(t * 1.1f + .6f));
    }
}
