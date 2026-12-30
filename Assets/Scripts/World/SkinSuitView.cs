using Unity.Netcode;
using UnityEngine;

/// <summary>
/// One skin suit on this machine, drawn from <see cref="NightManager.SkinState"/>: the seams on the walker who wears
/// it (as far as the local player is drunk enough to notice), the moment it comes apart, the skin left on the floor and
/// the alien, eased along behind the place the host gives it. Late joiners get the alien without the show. Local.
/// </summary>
public sealed class SkinSuitView : MonoBehaviour
{
    public SkinMode Mode { get; private set; }
    public AlienBody Body { get; private set; }
    /// <summary>Where it is on this machine: the walker while it wears the skin, then the alien.</summary>
    public Vector3 Position => Body != null ? Body.transform.position : _person != null ? _person.position : transform.position;
    /// <summary>The claw that has somebody.</summary>
    public Vector3 Hand => Body != null ? Body.Hand(true) : Position;

    readonly TowTrail _trail = new();

    /// <summary>Where to pull a carried limb to from where it lies: the claw, or the way it walked if something stands between.</summary>
    public Vector3 TowPoint(Vector3 from) => _trail.Point(from, Hand, transform);
    /// <summary>How much of the disguise shows to the local player right now (0..1).</summary>
    public float Seam => _tell != null ? _tell.Seam : 0f;
    /// <summary>The empty skin, if this machine saw it come off.</summary>
    public Transform Husk => _tell != null ? _tell.Husk : null;

    static readonly int SpeedId = Animator.StringToHash("Speed");
    SkinTell _tell;
    Transform _person;
    bool _took, _missing;
    Vector3 _at;
    float _yaw, _chitter = 2f, _beat, _sniff = 1f;

    public static SkinSuitView Build(Transform parent)
    {
        var view = new GameObject("Skin Suit").AddComponent<SkinSuitView>();
        view.transform.SetParent(parent, false);
        return view;
    }

    /// <summary>Sober you see people. From tipsy on, close up, something about this one is off.</summary>
    public static float SeamFor(NetworkPlayer me, Vector3 at)
    {
        if (me == null || me.Controller == null || me.Controller.Drunkness == null) return 0f;
        return Mathf.InverseLerp(.25f, .6f, me.Controller.Drunkness.Drunk) * Mathf.InverseLerp(20f, 11f, (at - me.transform.position).magnitude);
    }

    public void Show(NightManager.SkinState s, NetworkPlayer me)
    {
        var crowd = PedestrianSystem.Instance;
        var net = NetworkManager.Singleton;
        float age = net != null ? (float)(net.ServerTime.Time - s.Since) : 99f;
        if (s.Mode == SkinMode.Wearing)
        {
            Mode = s.Mode;
            if (_tell == null && crowd != null && crowd.Find(s.Ped) is PedestrianBody body && body != null)
            {
                _person = body.transform;
                _tell = SkinTell.On(body.GetComponentInChildren<Animator>());
            }
            if (_tell != null) _tell.Seam = SeamFor(me, _person.position);
            return;
        }

        // It has turned: whoever wore it is out of the crowd for good.
        if (!_took && crowd != null && crowd.Layout != null && crowd.Layout.seed == s.Seed)
        {
            _took = true;
            var person = crowd.Take(s.Ped);
            if (person != null && age > NightManager.SkinSplit + 1f) { Destroy(person.gameObject); person = null; _tell = null; }   // long gone when we got here
            _person = person;
            if (person != null)
            {
                foreach (var part in person.GetComponentsInChildren<MonoBehaviour>())
                    if (part is CrowdLife || part is PedestrianIK) part.enabled = false;
                var anim = person.GetComponentInChildren<Animator>();
                _tell = SkinTell.On(anim);
                if (anim != null) { anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; anim.SetFloat(SpeedId, 0f); }
                foreach (var r in person.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = false;
                person.SetParent(transform, true);
            }
        }
        if (s.Mode == SkinMode.Chasing && Mode is (SkinMode.Sniffing or SkinMode.Listening or SkinMode.Searching)) _chitter = 0f;   // and says so
        Mode = s.Mode;
        if (Body == null && _person != null && _tell != null && age < NightManager.SkinSplit)
        {
            // Arms and neck suddenly far too long, head back, shaking: this everybody sees.
            _tell.Seam = 0f;
            _tell.Split = age / NightManager.SkinSplit;
            _person.rotation = Quaternion.RotateTowards(_person.rotation, Quaternion.Euler(0f, s.Yaw, 0f), 240f * Time.deltaTime);
            return;
        }
        if (Body == null)
        {
            if (_missing) return;
            var prefab = Resources.Load<GameObject>("Monsters/Alien");
            if (prefab == null) { _missing = true; Debug.LogError("SkinSuitView: no Resources/Monsters/Alien (run BarCrawl/Art/Build Alien)"); return; }
            bool shown = _person != null && _tell != null;
            _at = shown ? _person.position : s.Position;
            _yaw = shown ? _person.eulerAngles.y : s.Yaw;
            Body = Instantiate(prefab, transform).GetComponent<AlienBody>();
            Body.Place(_at, _yaw);
            float left = NightManager.SkinSplit + NightManager.SkinUnfold - age;
            if (left > .4f)
            {
                Body.Unfold(left);
                CombatFX.Tear(_at + Vector3.up);
            }
            Body.Stepped += (at, hard) => CombatFX.AlienStep(at, hard);
            if (shown) _tell.Shed(_person, transform);
            // Something to run into, not through.
            var col = Body.gameObject.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.15f, 0f); col.height = 2.3f; col.radius = .3f;
            Body.gameObject.AddComponent<Rigidbody>().isKinematic = true;
        }

        float dt = Time.deltaTime;
        if (s.Mode != SkinMode.Turning)
        {
            float lag = (s.Position - _at).magnitude;
            _at = lag > 9f ? s.Position : Vector3.MoveTowards(_at, s.Position, Mathf.Max(s.Speed * 1.1f, lag * 3f, .5f) * dt);
            _yaw = Mathf.MoveTowardsAngle(_yaw, s.Yaw, 280f * dt);
        }
        Body.transform.SetPositionAndRotation(_at, Quaternion.Euler(0f, _yaw, 0f));
        if (s.Mode == SkinMode.Carrying) _trail.Add(_at); else _trail.Clear();

        NetworkPlayer prey = null, near = null;
        float nearest = 30f;
        var night = NightManager.Instance;
        foreach (var p in NetworkPlayer.All)
        {
            if (p == null) continue;
            if (s.Prey != 0 && p.OwnerClientId == s.Prey - 1) prey = p;
            float d = (p.transform.position - _at).magnitude;
            if (d < nearest && (night == null || !night.IsHome(p.OwnerClientId))) { nearest = d; near = p; }
        }
        static Vector3 Face(NetworkPlayer p) => p.transform.position + Vector3.up * (p.KnockedOut || p.Controller != null && p.Controller.IsFallen ? -.5f : .6f);
        Vector3? look = null;
        float tall = .72f, reach = 0f;
        float? cock = null;
        Vector3 ahead = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward, right = Quaternion.Euler(0f, _yaw, 0f) * Vector3.right;
        switch (s.Mode)
        {
            case SkinMode.Turning:
                tall = 1f;
                if ((prey ?? near) is NetworkPlayer first) look = Face(first);
                break;
            case SkinMode.Hunting:
                tall = .8f;
                if (prey != null)
                {
                    Vector3 to = prey.transform.position - _at; to.y = 0f;
                    float far = to.magnitude;
                    look = Face(prey);
                    Body.Grab = Face(prey) - Vector3.up * .35f;
                    tall = Mathf.Lerp(1f, .8f, Mathf.InverseLerp(3.5f, 5.5f, far));
                    reach = Mathf.InverseLerp(4.4f, NightManager.SkinCatch, far);
                }
                break;
            case SkinMode.Sniffing:
                // On all fours but for the hands, its nose going from side to side over what you walked on.
                tall = .4f; cock = 0f;
                look = _at + ahead * 1.9f + right * (Mathf.Sin(age * 2.3f) * 1.25f) + Vector3.up * (.12f + .25f * Mathf.PerlinNoise(age * .7f, 3f));
                break;
            case SkinMode.Listening:
                // Straight up, dead still, an ear towards it.
                tall = 1f; cock = Vector3.Dot(s.Mind - _at, right) > 0f ? -34f : 34f;
                look = s.Mind;
                break;
            case SkinMode.Searching:
                bool at = s.Speed < .3f;
                tall = at ? .26f : .45f; cock = at ? 16f * Mathf.Sin(age * 1.9f) : 0f;
                look = s.Mind + right * (Mathf.Sin(age * 3.1f) * .35f);
                Body.Grab = s.Mind + Vector3.up * .3f; reach = at ? .45f : 0f;
                break;
            case SkinMode.Stalking:
                tall = .52f; cock = 0f;
                look = prey != null ? Face(prey) : s.Mind;
                break;
            case SkinMode.Chasing:
                tall = .8f; look = s.Mind;
                if (prey != null)
                {
                    float far = Vector3.ProjectOnPlane(prey.transform.position - _at, Vector3.up).magnitude;
                    look = Face(prey); Body.Grab = Face(prey) - Vector3.up * .35f;
                    if (age < 1.3f && s.Speed < .3f) { tall = 1f; break; }   // it has seen you: all the way up first
                    tall = Mathf.Lerp(1f, .8f, Mathf.InverseLerp(3.5f, 5.5f, far));
                    reach = Mathf.InverseLerp(4.4f, NightManager.SkinCatch, far);
                }
                break;
            case SkinMode.Leaving: tall = .78f; break;
            case SkinMode.Carrying: tall = .5f; break;
            case SkinMode.Cowed:
                tall = .08f;
                if (near != null) look = Face(near);
                break;
            default:
                if (near != null) look = Face(near);
                break;
        }
        Body.Tall = tall; Body.Reach = reach; Body.Look = look; Body.Cock = cock;
        Body.Hauling = s.Mode == SkinMode.Carrying;

        // What you hear of it.
        var cam = Camera.main;
        Vector3 ear = cam != null ? cam.transform.position : _at;
        if (s.Mode is SkinMode.Sniffing or SkinMode.Searching)
        {
            if ((_sniff -= dt) < 0f) { _sniff = s.Mode == SkinMode.Searching ? 1.25f : Random.Range(1.5f, 2.6f); if ((ear - _at).sqrMagnitude < 24f * 24f) CombatFX.Sniff(Body.Eyes, Random.Range(.8f, 1f)); }
        }
        else if ((_chitter -= dt) < 0f && s.Mode is not (SkinMode.Turning or SkinMode.Listening))
        {
            _chitter = s.Mode is SkinMode.Hunting or SkinMode.Chasing ? Random.Range(1.6f, 3.6f) : Random.Range(4f, 9f);
            if ((ear - _at).sqrMagnitude < 26f * 26f) CombatFX.Chitter(Body.Eyes, s.Mode == SkinMode.Cowed ? 1.5f : Random.Range(.85f, 1.2f));
        }
        // Your heart: when it's after you, and when it's close by in the dark and hasn't got you yet.
        bool mineNow = s.Mode is SkinMode.Hunting or SkinMode.Chasing or SkinMode.Stalking && prey == me || s.Mode is SkinMode.Sniffing or SkinMode.Listening or SkinMode.Searching;
        if (me == null || !mineNow || Time.time < _beat) return;
        float mine = (me.transform.position - _at).magnitude;
        if (mine > 18f) return;
        _beat = Time.time + Mathf.Lerp(.45f, 1.1f, mine / 18f);
        CombatFX.Heartbeat(ear, Mathf.Lerp(.8f, .2f, mine / 18f));
    }
}
