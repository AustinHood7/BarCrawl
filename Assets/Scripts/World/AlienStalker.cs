using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One skin suit, to look at: somebody who follows a player, splits, and the alien that unfolds out of them and
/// comes after you. A stand-in for rules that aren't written yet (GDD, "some of them aren't people"): it lives on
/// this machine only, touches nobody, has no collider and belongs to no mode. Start one with <see cref="Unleash"/>
/// (BarCrawl/Test/Alien Stalks Me, and the Alien Review). The real monster will be host-written state feeding the same
/// <see cref="AlienBody"/>: a place, a heading, who it's after and how tall it stands.
/// </summary>
public sealed class AlienStalker : MonoBehaviour
{
    public enum Phase { Disguised, Splitting, Unfolding, Hunting }

    [SerializeField] float followSpeed = 1.5f, stalkSpeed = 2.1f, closeSpeed = 1.2f, chaseSpeed = 5.4f;
    [Tooltip("It stops this far off and stands over you.")]
    [SerializeField] float standOff = 2.3f;
    [SerializeField] float splitTime = 1.3f, unfoldTime = 2.6f;

    public Phase Now { get; private set; }
    public AlienBody Body { get; private set; }
    public Transform Prey { get; private set; }
    /// <summary>The empty skin, once it has been shed.</summary>
    public Transform Husk { get; private set; }
    /// <summary>Tests: stand still and do as told.</summary>
    public bool Hold;

    Animator _person;
    SkinTell _tell;
    Transform _personRoot;
    readonly Vector3[] _path = new Vector3[48];
    NavMeshPath _nav;
    int _corners, _corner;
    float _repath, _pretend, _t, _speed, _chitter, _yaw;
    Vector3 _preyWas, _preyVel;

    /// <summary>Somebody appears at this spot, follows the prey for a while and then comes apart.</summary>
    public static AlienStalker Unleash(Transform prey, Vector3 at, float yaw, float pretend = 6f, string wearing = "Jock", int seed = 4127)
    {
        var s = new GameObject("Skin Suit").AddComponent<AlienStalker>();
        s.Prey = prey; s._pretend = pretend; s._yaw = yaw;
        s.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
        var prefab = Resources.Load<GameObject>("NPC/" + wearing);
        if (prefab != null)
        {
            s._personRoot = Instantiate(prefab, s.transform).transform;
            s._personRoot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            s._person = s._personRoot.GetComponentInChildren<Animator>();
            if (s._person != null)
            {
                s._person.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                PaintedOutfit.DressCrowd(s._person, seed);
                s._person.SetFloat("Drunk", .15f);
                s._tell = SkinTell.On(s._person);
            }
        }
        if (prey != null) s._preyWas = prey.position;
        return s;
    }

    /// <summary>The same, somewhere out of sight behind the prey.</summary>
    public static AlienStalker Unleash(Transform prey, float pretend = 6f)
    {
        Vector3 best = prey.position - prey.forward * 12f;
        float score = float.MinValue;
        for (int i = 0; i < 12; i++)
        {
            Vector3 way = Quaternion.Euler(0f, 120f + i * 11f, 0f) * prey.forward;      // the half circle behind them
            if (!CityNavMesh.Sample(prey.position + way * (13f + i % 3 * 3f), 3f, out var p)) continue;
            float x = -Vector3.Dot(way, prey.forward) - Mathf.Abs(p.y - prey.position.y);
            if (x > score) { score = x; best = p; }
        }
        Vector3 to = prey.position - best; to.y = 0f;
        return Unleash(prey, best, Quaternion.LookRotation(to.sqrMagnitude > .01f ? to : Vector3.forward).eulerAngles.y, pretend);
    }

    /// <summary>Tests: stop pretending now.</summary>
    public void Split() { if (Now == Phase.Disguised) { Now = Phase.Splitting; _t = 0f; } }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 here = transform.position, prey = Prey != null ? Prey.position : here + transform.forward * 5f;
        _preyVel = Vector3.Lerp(_preyVel, (prey - _preyWas) / dt, 1f - Mathf.Exp(-4f * dt)); _preyWas = prey;
        Vector3 to = prey - here; to.y = 0f;
        float far = to.magnitude;
        _t += dt;
        switch (Now)
        {
            case Phase.Disguised:
            {
                // Just somebody going the same way as you. Stops when you look like stopping.
                float want = Hold || far < 7.5f ? 0f : followSpeed;
                _speed = Mathf.MoveTowards(_speed, want, 3f * dt);
                Go(prey, _speed, dt, far < 7.5f ? to : Vector3.zero);
                if (_person != null) _person.SetFloat("Speed", _speed);
                if (!Hold && _t >= _pretend && far < 16f) Split();
                break;
            }
            case Phase.Splitting:
            {
                if (_person != null) _person.SetFloat("Speed", 0f);
                if (_t < splitTime) break;
                CombatFX.Tear(here + Vector3.up);
                var prefab = Resources.Load<GameObject>("Monsters/Alien");
                if (prefab == null) { Debug.LogError("AlienStalker: no Resources/Monsters/Alien (run BarCrawl/Art/Build Alien)"); enabled = false; break; }
                Body = Instantiate(prefab).GetComponent<AlienBody>();
                Body.Place(here, transform.eulerAngles.y);
                Body.Unfold(unfoldTime);
                Body.Stepped += (at, hard) => CombatFX.AlienStep(at, hard);
                Shed();
                Now = Phase.Unfolding; _t = 0f; _speed = 0f;
                break;
            }
            case Phase.Unfolding:
                Body.Look = prey + Vector3.up * 1.5f;
                Body.Tall = 1f;
                if (_t >= unfoldTime + .5f) { Now = Phase.Hunting; _t = 0f; _chitter = 1f; }
                break;
            case Phase.Hunting:
            {
                float fleeing = Vector3.Dot(_preyVel, to.normalized);
                float want, tall = .8f, reach = 0f;
                if (Hold) want = 0f;
                else if (far > 12f || (fleeing > 3.2f && far > 4.5f)) want = chaseSpeed;         // you ran: it lopes after you
                else if (far > 5.5f) want = stalkSpeed;
                else if (far > standOff) { want = closeSpeed; tall = Mathf.Lerp(1f, .8f, Mathf.InverseLerp(3.5f, 5.5f, far)); reach = Mathf.InverseLerp(4.2f, standOff, far); }
                else { want = far < standOff - .6f ? -1f : 0f; tall = 1f; reach = 1f; }       // towering over you; gives ground if you push in
                _speed = Mathf.MoveTowards(_speed, want, (want > _speed ? 3.5f : 7f) * dt);
                if (_speed >= 0f) Go(prey, _speed, dt, far < 6f ? to : Vector3.zero);
                else { transform.position -= to.normalized * (-_speed * dt); Face(to, dt); }
                Body.transform.SetPositionAndRotation(transform.position, transform.rotation);
                if (!Hold) { Body.Tall = tall; Body.Reach = reach; }
                Body.Look = prey + Vector3.up * 1.5f;
                Body.Grab = prey + Vector3.up * 1.25f;
                if ((_chitter -= dt) < 0f && far < 22f)
                {
                    _chitter = Random.Range(2.2f, 5.5f);
                    CombatFX.Chitter(Body.Eyes, Random.Range(.85f, 1.2f));
                }
                break;
            }
        }
    }

    void LateUpdate()
    {
        // The tell: arms and neck that are suddenly too long, head back, the whole body shaking (SkinTell).
        if (Now == Phase.Splitting && _tell != null) _tell.Split = _t / splitTime;
    }

    /// <summary>The skin is left where it stood.</summary>
    void Shed()
    {
        if (_personRoot == null || _tell == null) return;
        Husk = _tell.Shed(_personRoot);
    }

    void Face(Vector3 way, float dt)
    {
        way.y = 0f;
        if (way.sqrMagnitude < .0004f) return;
        _yaw = Mathf.MoveTowardsAngle(_yaw, Quaternion.LookRotation(way).eulerAngles.y, 190f * dt);
        transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
    }

    /// <summary>A step along the way to the goal, by the city's paths where there are any.</summary>
    void Go(Vector3 goal, float speed, float dt, Vector3 face)
    {
        Vector3 here = transform.position;
        if (CityNavMesh.Ready)
        {
            if (Time.time >= _repath)
            {
                _repath = Time.time + .4f;
                _nav ??= new NavMeshPath();
                _corners = CityNavMesh.Path(here, goal, _nav, _path, out _);
                _corner = 1;
            }
        }
        else { _path[0] = here; _path[1] = goal; _corners = 2; _corner = 1; }
        Vector3 way = Vector3.zero;
        float left = speed * dt;
        while (_corner < _corners)
        {
            Vector3 to = _path[_corner] - here;
            float d = to.magnitude;
            if (d > .05f) way = to;
            if (left <= 0f) break;
            float go = Mathf.Min(left, d);
            if (d > .001f) here += to / d * go;
            left -= go;
            if (go < d) break;
            _corner++;
        }
        transform.position = here;
        Face(face.sqrMagnitude > .01f ? face : way, dt);
    }

    void OnDestroy()
    {
        if (Body != null) Destroy(Body.gameObject);
        if (Husk != null) Destroy(Husk.gameObject);
    }
}
