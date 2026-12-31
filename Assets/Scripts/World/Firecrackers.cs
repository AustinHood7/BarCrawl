using UnityEngine;

/// <summary>A string of firecrackers in the air and going off, on every machine. Only looks and sound: the host decides what hears them.</summary>
public sealed class Firecrackers : MonoBehaviour
{
    Vector3 _from, _at;
    float _start, _fuse, _bang, _next;
    Light _flash;

    /// <summary>How many have gone off on this machine (tests).</summary>
    internal static int Pops;

    public static void Throw(Vector3 from, Vector3 at, float fuse, float bang)
    {
        var f = new GameObject("Firecrackers").AddComponent<Firecrackers>();
        GoodModels.Of(Loot.Firecrackers, f.transform).localScale = Vector3.one * .8f;
        f._from = from; f._at = at; f._fuse = fuse; f._bang = bang; f._start = Time.time;
        f._flash = f.gameObject.AddComponent<Light>();
        f._flash.type = LightType.Point; f._flash.color = new Color(1f, .75f, .35f); f._flash.range = 12f; f._flash.intensity = 0f; f._flash.shadows = LightShadows.None;
        f.transform.position = from;
    }

    void Update()
    {
        float t = Time.time - _start, fly = Mathf.Min(1f, _fuse * .6f);
        if (t < fly)
        {
            float k = t / fly;
            transform.SetPositionAndRotation(Vector3.Lerp(_from, _at, k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * 1.4f), Quaternion.Euler(t * 700f, t * 300f, 0f));
        }
        else if (t < _fuse) transform.SetPositionAndRotation(_at, Quaternion.Euler(90f, 40f, 0f));
        else if (t < _fuse + _bang)
        {
            if (t >= _next)
            {
                _next = t + Random.Range(.05f, .19f);
                Pops++;
                transform.position = _at + new Vector3(Random.Range(-.25f, .25f), Random.Range(0f, .3f), Random.Range(-.25f, .25f));
                CombatFX.Cracker(transform.position, Random.Range(.8f, 1.25f));
                _flash.intensity = 14f;
            }
        }
        else { Destroy(gameObject, .3f); _flash.intensity = 0f; enabled = false; return; }
        _flash.intensity *= Mathf.Exp(-22f * Time.deltaTime);
    }
}
