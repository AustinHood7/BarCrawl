using UnityEngine;

/// <summary>
/// Is there electricity here? The same sum as Resources/CityProps/Power.hlsl (change both): glowing materials ask the shader
/// side, real lights ask <see cref="At"/>. Written every frame by <see cref="BlackoutLook"/> from the shared clock, so nothing is
/// synced. Off = everything on. Cars, the crew's house (far below the city) and torches are not on the grid.
/// </summary>
public static class CityPower
{
    static readonly int Main = Shader.PropertyToID("_Blackout"), Last = Shader.PropertyToID("_LastLamp");
    /// <summary>How far round the last lamp counts as that lamp (m).</summary>
    public const float LampReach = 3.2f;
    const float Block = 18f;
    static Vector4 _main, _last;

    public static bool Off => _main.z <= 0f;

    /// <summary>Power within <paramref name="radius"/> of a centre, dipping by <paramref name="dip"/> (0..1) in a slow wave. One lamp may differ.</summary>
    public static void Set(Vector3 centre, float radius, float dip, Vector3 lamp, float lampLevel)
    {
        _main = new Vector4(centre.x, centre.z, Mathf.Max(.001f, radius), dip);
        _last = new Vector4(lamp.x, lamp.z, lampLevel, lampLevel >= 0f ? LampReach : 0f);
        Shader.SetGlobalVector(Main, _main);
        Shader.SetGlobalVector(Last, _last);
    }

    public static void Clear()
    {
        _main = _last = Vector4.zero;
        Shader.SetGlobalVector(Main, _main);
        Shader.SetGlobalVector(Last, _last);
    }

    /// <summary>0 = dead, 1 = as built.</summary>
    public static float At(Vector3 p)
    {
        if (_main.z <= 0f || p.y < -25f) return 1f;
        float dx = p.x - _last.x, dz = p.z - _last.y;
        if (_last.w > 0f && dx * dx + dz * dz < _last.w * _last.w) return _last.z;
        float cx = (Mathf.Floor(p.x / Block) + .5f) * Block - _main.x, cz = (Mathf.Floor(p.z / Block) + .5f) * Block - _main.y;
        if (cx * cx + cz * cz >= _main.z * _main.z) return 0f;
        if (_main.w <= 0f) return 1f;
        float far = new Vector2(p.x - _main.x, p.z - _main.y).magnitude;
        return 1f - _main.w * (.5f + .5f * Mathf.Sin(far * .045f - Shader.GetGlobalVector(TimeId).y * 2.4f));
    }
    static readonly int TimeId = Shader.PropertyToID("_Time");
}
