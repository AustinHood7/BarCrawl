using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Two subway trains on the elevated line (one per track, opposite directions). Position is a function
/// of the shared server clock, so every machine sees them in the same place; nothing is networked.
/// Double-ended shuttles brake, dwell and reverse inside the buffers.
/// Built from primitives at runtime; no colliders (they run 7 m up).
/// </summary>
public class ElevatedTrain : MonoBehaviour
{
    [SerializeField] private float speed = 13f;
    [SerializeField] private int cars = 4;
    [SerializeField] private float carLength = 11f, gap = 0.7f;

    float _x, _y, _z0, _z1;
    readonly Transform[] _trains = new Transform[2];
    readonly System.Collections.Generic.List<(Transform t, float z)>[] _cars = { new(), new() };
    float _phase;
    readonly MeshRenderer[,] _lights = new MeshRenderer[2,4];
    readonly bool[] _reversing = new bool[2];
    Material _head, _tail;
    public const float StopClearance = 2.5f;

    float TrainLength => cars * carLength + (cars - 1) * gap;

    public void Init(float x, float deckTop, float z0, float z1, int seed)
    {
        // Custom short grids can fit fewer cars. Never put a partial car beyond the track.
        cars = Mathf.Min(cars, Mathf.FloorToInt((z1 - z0 - 2f * StopClearance + gap) / (carLength + gap)));
        if (cars < 1) { enabled = false; return; }
        _x = x; _y = deckTop; _z0 = z0; _z1 = z1;
        _phase = (seed & 0xFFFF) * 0.37f;
        var body = Lit(new Color(0.62f, 0.64f, 0.67f), 0.75f, null, 0.6f);
        var roof = Lit(new Color(0.35f, 0.36f, 0.38f), 0.5f);
        var windows = Lit(new Color(0.2f, 0.18f, 0.12f), 0.9f, new Color(1.6f, 1.35f, 0.9f));
        var stripe = Lit(new Color(0.75f, 0.1f, 0.08f), 0.5f);
        _head = Lit(Color.white, 0.5f, new Color(3f, 2.9f, 2.5f));
        _tail = Lit(new Color(0.4f, 0.02f, 0.02f), 0.5f, new Color(2.5f, 0.1f, 0.05f));
        for (int k = 0; k < 2; k++)
        {
            var t = new GameObject(k == 0 ? "Train_North" : "Train_South").transform;
            t.SetParent(transform, false);
            for (int c = 0; c < cars; c++)
            {
                float z = -c * (carLength + gap) - carLength * 0.5f;   // cars trail behind the head (local -z)
                var car = new GameObject("Car").transform;   // each car follows the track on its own
                car.SetParent(t, false);
                car.localPosition = new Vector3(0f, 0f, z);
                _cars[k].Add((car, z));
                z = 0f;
                Part(car, new Vector3(0f, 1.6f, z), new Vector3(2.9f, 2.9f, carLength), body);
                Part(car, new Vector3(0f, 3.12f, z), new Vector3(2.7f, 0.18f, carLength - 0.3f), roof);
                Part(car, new Vector3(0f, 2.05f, z), new Vector3(2.96f, 0.85f, carLength - 1.2f), windows);
                Part(car, new Vector3(0f, 1.15f, z), new Vector3(2.94f, 0.18f, carLength - 0.2f), stripe);
            }
            for (int j=0; j<4; j++)
            {
                bool front = j < 2;
                var pos = new Vector3(j % 2 == 0 ? -.8f : .8f,1f,front ? .02f : -TrainLength-.02f);
                pos.z -= front ? _cars[k][0].z : _cars[k][cars-1].z;
                _lights[k,j] = Part(front ? _cars[k][0].t : _cars[k][cars-1].t,pos,new(.35f,.25f,.06f),front ? _head : _tail);
            }
            _trains[k] = t;
        }
        Update();
    }

    void Update()
    {
        if (_trains[0] == null) return;
        var nm = NetworkManager.Singleton;
        float clock = nm != null && nm.IsListening ? (float)nm.ServerTime.Time : Time.time;
        if (NightManager.Instance != null) clock -= NightManager.Instance.StoodStill;   // no power, no trains
        float travel = _z1 - _z0 - TrainLength - 2f * StopClearance;
        for (int k = 0; k < 2; k++)
        {
            float d = Shuttle(clock + _phase / speed, travel, speed, k, out bool back);
            bool north = k == 0;
            float z = north ? _z0 + StopClearance + TrainLength + d : _z1 - StopClearance - TrainLength - d;
            var warp = CityGenerator.Instance != null ? CityGenerator.Instance.Warp : null;
            foreach (var (car, behind) in _cars[k])
            {
                var at = new Vector3(_x + (north ? -1.6f : 1.6f), _y, z + (north ? behind : -behind));
                var way = north ? Vector3.forward : Vector3.back;
                car.localPosition = warp != null ? warp.Street(at) : at;
                car.localRotation = Quaternion.LookRotation(warp != null ? warp.Along(at, way) : way);
            }
            if (back == _reversing[k]) continue;
            _reversing[k] = back;
            for (int j=0; j<4; j++) _lights[k,j].sharedMaterial = (j < 2) != back ? _head : _tail;
        }
    }

    // Integrate a trapezoidal speed curve analytically so late joiners see the same position.
    public static float Shuttle(float clock, float travel, float speed, int lane, out bool back)
    {
        back = false;
        if (travel <= 0 || speed <= 0) return 0;
        float ramp = Mathf.Min(2.5f, travel / speed);
        float run = travel / speed + ramp, leg = run + 2f;
        float t = Mathf.Repeat(clock + lane * leg * .45f, 2f * leg);
        back = t >= leg;
        if (back) t -= leg;
        float remaining = Mathf.Max(0, run - t);
        float d = t < ramp ? .5f * speed * t * t / ramp :
            remaining < ramp ? travel - .5f * speed * remaining * remaining / ramp :
            speed * (t - .5f * ramp);
        return Mathf.Clamp(back ? travel - d : d, 0f, travel);
    }

    static MeshRenderer Part(Transform parent, Vector3 pos, Vector3 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var collider = go.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return r;
    }

    readonly System.Collections.Generic.List<Material> _mats = new();

    Material Lit(Color c, float smooth, Color? emission = null, float metal = 0f)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Train" };
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); CityPower.Follow(m); }
        _mats.Add(m);
        return m;
    }

    void OnDestroy() { foreach (var m in _mats) if (m != null) Destroy(m); }
}
