using UnityEngine;

/// <summary>
/// Local cosmetic on a dressing traffic light (added by CityDressing): lights the red / amber / green lamps
/// from <see cref="TrafficSystem.TryGetLight"/>, whose phases come from the shared server clock, so every
/// machine shows the same light without syncing anything. <see cref="axis"/> is the road this head signals
/// (0 = traffic along the city's X, 1 = along Z). With no TrafficSystem the light keeps its fixed initial state.
/// Material swaps only (works on statically batched renderers).
/// </summary>
public class TrafficLightProp : MonoBehaviour
{
    public int axis;

    Renderer[] _renderers;
    int[][] _red, _amber, _green;
    Material _redOn, _redOff, _amberOn, _amberOff, _greenOn, _greenOff;
    int _state = -1;     // 0 red, 1 amber, 2 green, 3 no power
    /// <summary>One of its lamps is lit (tests).</summary>
    internal bool Lit => _state is >= 0 and < 3;
    float _next;

    public void Init(int signalAxis, Material redOn, Material redOff, Material amberOn, Material amberOff, Material greenOn, Material greenOff, bool initiallyGreen)
    {
        axis = signalAxis;
        _redOn = redOn; _redOff = redOff; _amberOn = amberOn; _amberOff = amberOff; _greenOn = greenOn; _greenOff = greenOff;
        _renderers = GetComponentsInChildren<Renderer>();
        _red = new int[_renderers.Length][]; _amber = new int[_renderers.Length][]; _green = new int[_renderers.Length][];
        for (int r = 0; r < _renderers.Length; r++)
        {
            var mats = _renderers[r].sharedMaterials;
            var red = new System.Collections.Generic.List<int>();
            var amber = new System.Collections.Generic.List<int>();
            var green = new System.Collections.Generic.List<int>();
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == redOn || mats[i] == redOff) red.Add(i);
                else if (mats[i] == amberOn || mats[i] == amberOff) amber.Add(i);
                else if (mats[i] == greenOn || mats[i] == greenOff) green.Add(i);
            }
            _red[r] = red.ToArray(); _amber[r] = amber.ToArray(); _green[r] = green.ToArray();
        }
        _state = initiallyGreen ? 2 : 0;
        _next = Random.value * 0.25f;   // cosmetic: spread the polling over frames
    }

    void Update()
    {
        if (_renderers == null || Time.time < _next) return;
        _next = Time.time + 0.2f;
        if (!TrafficSystem.TryGetLight(transform.position, out int greenAxis, out bool yellow)) return;
        int s = CityPower.At(transform.position) < .05f ? 3 : greenAxis != axis ? 0 : yellow ? 1 : 2;
        if (s != _state) Show(s);
    }

    void Show(int s)
    {
        _state = s;
        for (int r = 0; r < _renderers.Length; r++)
        {
            if (_renderers[r] == null) continue;
            var mats = _renderers[r].sharedMaterials;
            foreach (int i in _red[r]) mats[i] = s == 0 ? _redOn : _redOff;
            foreach (int i in _amber[r]) mats[i] = s == 1 ? _amberOn : _amberOff;
            foreach (int i in _green[r]) mats[i] = s == 2 ? _greenOn : _greenOff;
            _renderers[r].sharedMaterials = mats;
        }
    }
}
