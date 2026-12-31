using UnityEngine;

/// <summary>
/// The goose, on every machine. Whoever simulates it (the host while it's loose, then whoever holds it) makes it hop away from
/// people and honk. The others see where it goes and flap its wings. It tires after a few hops, so it can be caught.
/// </summary>
public sealed class GooseLife : MonoBehaviour
{
    const float Shy = 4.2f, Roam = 14f;
    GrabbableProp _prop;
    Wings _wings;
    Vector3 _home;
    int _hops = 5;
    float _next, _honkAt, _flapUntil;
    /// <summary>Hops so far (tests).</summary>
    public int Hops { get; private set; }

    void Start()
    {
        _prop = GetComponent<GrabbableProp>();
        _wings = new Wings(transform.Find("Visual"));
        _home = transform.position;
        _honkAt = Time.time + 3f;
    }

    public void Honked() => _flapUntil = Time.time + .8f;

    void Update()
    {
        bool held = _prop.HolderId != GrabbableProp.NoHolder;
        _wings.Pose(held || Time.time < _flapUntil ? 1f : 0f);
        if (!_prop.IsSpawned || !_prop.IsOwner || _prop.Body.isKinematic) return;
        if (held)
        {
            _prop.Body.constraints = RigidbodyConstraints.None;
            if (Time.time < _honkAt) return;
            _honkAt = Time.time + Random.Range(3.5f, 6f);
            _prop.Body.AddForce((Vector3.up + Random.insideUnitSphere * .8f) * 5f, ForceMode.VelocityChange);   // it has not agreed to this
            _prop.HonkRpc();
            return;
        }
        var body = _prop.Body;
        body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        Vector3 look = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (Vector3.Dot(transform.up, Vector3.up) < .98f && look.sqrMagnitude > .01f) body.MoveRotation(Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look), Time.deltaTime * 8f));
        if (transform.position.y < _home.y - 6f) { body.position = _home + Vector3.up; body.linearVelocity = Vector3.zero; return; }   // geese float. This one gets back out

        NetworkPlayer near = null;
        float best = float.MaxValue;
        foreach (var p in NetworkPlayer.All)
        {
            float d = p == null ? float.MaxValue : (p.transform.position - transform.position).sqrMagnitude;
            if (d < best) { best = d; near = p; }
        }
        if (near == null) return;
        if (Time.time > _honkAt && best < 26f * 26f) { _honkAt = Time.time + Random.Range(5f, 10f); _prop.HonkRpc(); }
        if (Time.time < _next || best > Shy * Shy) return;
        if (_hops-- <= 0) { _hops = 4; _next = Time.time + 2.6f; return; }   // out of breath
        _next = Time.time + .62f;
        Hops++;
        Vector3 away = Vector3.ProjectOnPlane(transform.position - near.transform.position, Vector3.up).normalized, back = Vector3.ProjectOnPlane(_home - transform.position, Vector3.up);
        away = Quaternion.Euler(0f, Random.Range(-35f, 35f), 0f) * away;
        if (back.magnitude > Roam) away = (away + back.normalized * 1.5f).normalized;
        // Not into a wall it can see.
        for (int i = 0; i < 4 && Physics.Raycast(transform.position + Vector3.up * .4f, away, 1.8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore); i++) away = Quaternion.Euler(0f, 70f, 0f) * away;
        body.MoveRotation(Quaternion.LookRotation(away));
        body.angularVelocity = Vector3.zero;
        body.linearVelocity = away * 4.1f + Vector3.up * 2.6f;
        Honked();
    }

    /// <summary>Two wings on a goose, folded or beating.</summary>
    public sealed class Wings
    {
        readonly Transform[] _w = new Transform[2];
        float _up;
        public Wings(Transform goose)
        {
            for (int i = 0; i < 2; i++)
            {
                _w[i] = CrewHouse.Model("Interior/Int_HGooseWing", goose);
                _w[i].localPosition = new Vector3(i == 0 ? .10f : -.10f, .37f, .02f);
            }
            Pose(0f);
        }
        public void Pose(float up)
        {
            _up = Mathf.MoveTowards(_up, up, Time.deltaTime * 6f);
            float beat = Mathf.Sin(Time.time * 26f) * 42f * _up;
            for (int i = 0; i < 2; i++)
            {
                int s = i == 0 ? 1 : -1;
                // Folded: tip back along the body, flat against it.
                var folded = Quaternion.Euler(0f, 80f * s, 0f) * Quaternion.Euler(s * 78f, 0f, 0f);
                var open = Quaternion.Euler(0f, 0f, (12f + beat) * s);
                _w[i].localRotation = Quaternion.Slerp(folded, open, _up) * Quaternion.Euler(0f, s > 0 ? 0f : 180f, 0f);
                _w[i].localScale = new Vector3(1f, 1f, s);
            }
        }
    }
}

/// <summary>
/// The jukebox, on every machine. Quiet until somebody takes it (<see cref="GrabbableProp.Taken"/>, replicated), then it plays and
/// can't be stopped. The host lets the street hear it while it's being carried.
/// </summary>
public sealed class JukeboxLife : MonoBehaviour
{
    GrabbableProp _prop;
    AudioSource _music;
    Light _glow;
    float _next;
    public bool Playing => _music != null && _music.isPlaying;

    public static AudioSource Music(Transform on, float volume)
    {
        var a = on.gameObject.AddComponent<AudioSource>();
        a.clip = CombatFX.Tune(); a.loop = true; a.spatialBlend = 1f; a.volume = volume; a.minDistance = 2f; a.maxDistance = 45f; a.dopplerLevel = 0f; a.playOnAwake = false;
        return a;
    }

    void Start()
    {
        _prop = GetComponent<GrabbableProp>();
        _music = Music(transform, .55f);
        _glow = new GameObject("Glow").AddComponent<Light>();
        _glow.transform.SetParent(transform, false);
        _glow.transform.localPosition = new Vector3(0f, .5f, .5f);
        _glow.type = LightType.Point; _glow.range = 3.2f; _glow.shadows = LightShadows.None;
    }

    void Update()
    {
        if (!_prop.IsSpawned) return;
        double clock = Unity.Netcode.NetworkManager.Singleton.ServerTime.Time;
        _glow.color = Color.HSVToRGB(Mathf.Repeat((float)(clock * .13), 1f), .55f, 1f);
        _glow.intensity = _prop.Taken ? 3f + 1.2f * Mathf.Sin((float)(clock * Mathf.PI * 4.0)) : 2f;
        _glow.intensity *= CityPower.At(transform.position);
        if (!_prop.Taken) return;
        if (!_music.isPlaying)
        {
            _music.time = (float)(clock % _music.clip.length);   // the same bar of the same song everywhere
            _music.Play();
        }
        if (_prop.IsServer && _prop.HolderId != GrabbableProp.NoHolder && Time.time > _next) { _next = Time.time + 4f; _prop.ServerHeard(); }
    }
}

/// <summary>The goose at home, waddling round the living room like it owns the place. Local on every machine.</summary>
public sealed class HouseGoose : MonoBehaviour
{
    public Vector3[] Path;
    GooseLife.Wings _wings;
    int _to = 1;
    float _wait, _flap;

    void Start() => _wings = new GooseLife.Wings(transform);

    void Update()
    {
        _wings.Pose(Time.time < _flap ? 1f : 0f);
        if (Path == null || Path.Length < 2 || Time.time < _wait) return;
        Vector3 to = Path[_to] - transform.localPosition;
        if (to.magnitude < .1f)
        {
            _to = (_to + 1) % Path.Length;
            _wait = Time.time + Random.Range(.5f, 4f);
            if (Random.value < .35f) { _flap = Time.time + .8f; CombatFX.Honk(transform.position); }
            return;
        }
        float yaw = Quaternion.LookRotation(to).eulerAngles.y;
        float now = Mathf.MoveTowardsAngle(transform.localEulerAngles.y, yaw, Time.deltaTime * 160f);
        transform.localRotation = Quaternion.Euler(0f, now, 7f * Mathf.Sin(Time.time * 9f));
        if (Mathf.Abs(Mathf.DeltaAngle(now, yaw)) < 30f) transform.localPosition += to.normalized * (Time.deltaTime * .55f);
    }
}
