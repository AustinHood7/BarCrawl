using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Two subway trains on the elevated line (one per track, opposite directions). Position is a function
/// of the shared server clock, so every machine sees them in the same place; nothing is networked.
/// Off either end of the line they are inside the boundary buildings, where they wrap around.
/// Built from primitives at runtime; no colliders (they run 7 m up).
/// </summary>
public class ElevatedTrain : MonoBehaviour
{
    [SerializeField] private float speed = 13f;
    [SerializeField] private int cars = 4;
    [SerializeField] private float carLength = 11f, gap = 0.7f;

    float _x, _y, _z0, _z1;
    readonly Transform[] _trains = new Transform[2];
    float _phase;

    float TrainLength => cars * carLength + (cars - 1) * gap;

    public void Init(float x, float deckTop, float z0, float z1, int seed)
    {
        _x = x; _y = deckTop; _z0 = z0; _z1 = z1;
        _phase = (seed & 0xFFFF) * 0.37f;
        var body = Lit(new Color(0.62f, 0.64f, 0.67f), 0.75f, null, 0.6f);
        var roof = Lit(new Color(0.35f, 0.36f, 0.38f), 0.5f);
        var windows = Lit(new Color(0.2f, 0.18f, 0.12f), 0.9f, new Color(1.6f, 1.35f, 0.9f));
        var stripe = Lit(new Color(0.75f, 0.1f, 0.08f), 0.5f);
        var head = Lit(Color.white, 0.5f, new Color(3f, 2.9f, 2.5f));
        var tail = Lit(new Color(0.4f, 0.02f, 0.02f), 0.5f, new Color(2.5f, 0.1f, 0.05f));
        for (int k = 0; k < 2; k++)
        {
            var t = new GameObject(k == 0 ? "Train_North" : "Train_South").transform;
            t.SetParent(transform, false);
            for (int c = 0; c < cars; c++)
            {
                float z = -c * (carLength + gap) - carLength * 0.5f;   // cars trail behind the head (local -z)
                Part(t, new Vector3(0f, 1.6f, z), new Vector3(2.9f, 2.9f, carLength), body);
                Part(t, new Vector3(0f, 3.12f, z), new Vector3(2.7f, 0.18f, carLength - 0.3f), roof);
                Part(t, new Vector3(0f, 2.05f, z), new Vector3(2.96f, 0.85f, carLength - 1.2f), windows);
                Part(t, new Vector3(0f, 1.15f, z), new Vector3(2.94f, 0.18f, carLength - 0.2f), stripe);
            }
            Part(t, new Vector3(-0.8f, 1.0f, 0.02f), new Vector3(0.35f, 0.25f, 0.06f), head);
            Part(t, new Vector3(0.8f, 1.0f, 0.02f), new Vector3(0.35f, 0.25f, 0.06f), head);
            float back = -TrainLength - 0.02f;
            Part(t, new Vector3(-0.8f, 1.0f, back), new Vector3(0.35f, 0.25f, 0.06f), tail);
            Part(t, new Vector3(0.8f, 1.0f, back), new Vector3(0.35f, 0.25f, 0.06f), tail);
            _trains[k] = t;
        }
        Update();
    }

    void Update()
    {
        if (_trains[0] == null) return;
        var nm = NetworkManager.Singleton;
        float clock = nm != null && nm.IsListening ? (float)nm.ServerTime.Time : Time.time;
        float len = _z1 - _z0, loop = len + TrainLength;
        for (int k = 0; k < 2; k++)
        {
            float s = Mathf.Repeat(clock * speed + _phase + k * loop * 0.5f, loop);
            bool north = k == 0;
            // The head runs from one end to TrainLength past the other, so the whole train clears the line.
            float zHead = north ? _z0 + s : _z1 - s;
            float x = _x + (north ? -1.6f : 1.6f);
            _trains[k].localPosition = new Vector3(x, _y, zHead);
            _trains[k].localRotation = Quaternion.LookRotation(north ? Vector3.forward : Vector3.back);
        }
    }

    static void Part(Transform parent, Vector3 pos, Vector3 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    readonly System.Collections.Generic.List<Material> _mats = new();

    Material Lit(Color c, float smooth, Color? emission = null, float metal = 0f)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Train" };
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); }
        _mats.Add(m);
        return m;
    }

    void OnDestroy() { foreach (var m in _mats) if (m != null) Destroy(m); }
}
