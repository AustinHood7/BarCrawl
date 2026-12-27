using UnityEngine;

/// <summary>
/// Keeps a standing or strolling person alive on top of the clips: breathing, shifting weight from one leg to the
/// other over planted feet, glances, talking hands, nods, and an own way of standing (hand on hip, thumb in a pocket,
/// checking a phone). Local and cosmetic on every machine; nothing here is synced and nothing moves the body.
///
/// On the Animator's object, added by <see cref="PedestrianSystem"/>, which says who has the floor (<see cref="Chat"/>).
/// Hands off while <see cref="PedestrianBody.Busy"/>: reactions, fights and ragdolls own the pose then.
/// </summary>
[DefaultExecutionOrder(20)]   // after PedestrianSystem picked who to look at, before DivePatron's own poses
public sealed class CrowdLife : MonoBehaviour
{
    public enum Stance : byte { Loose, Hip, Pocket, Phone }

    static readonly int SpeedId = Animator.StringToHash("Speed");
    static Material _case, _glow;

    Animator _anim;
    PedestrianBody _body;
    PaintedOutfit _outfit;
    Renderer _skin;
    DivePatron _patron;
    Transform _hips, _spine, _chest, _neck, _head, _phone;
    readonly Transform[] _arm = new Transform[2], _fore = new Transform[2], _hand = new Transform[2];
    float _seed, _drunk, _calm, _still, _shift, _shiftVel, _shiftTo, _nextShift, _armWeight, _speak, _slouch;
    Vector2 _glance, _glanceTo;
    float _nextGlance, _nod, _nextNod;
    bool _social, _talking, _leftHanded;
    float _turnT;
    Stance _stance;

    /// <summary>Head turn toward whoever they're listening to.</summary>
    public Quaternion Turn { get; set; } = Quaternion.identity;
    public Stance Pose => _stance;

    /// <summary>In company? Talking right now? <paramref name="t"/> = progress of this turn, 0..1.</summary>
    public void Chat(bool social, bool talking, float t) { _social = social; _talking = talking; _turnT = t; }

    public void Init(int seed, float drunk, PedestrianBody body)
    {
        var rng = new System.Random(seed ^ 0x11fe);
        _seed = (float)rng.NextDouble() * 100f;
        _drunk = drunk;
        _body = body;
        _leftHanded = rng.Next(4) == 0;
        _slouch = Mathf.Lerp(-3f, 7f, (float)rng.NextDouble()) + 5f * drunk;
        int r = rng.Next(100);
        _stance = r < 36 ? Stance.Loose : r < 58 ? Stance.Hip : r < 82 ? Stance.Pocket : Stance.Phone;
        Force(_stance);
        _shiftTo = _shift = rng.Next(2) == 0 ? -1f : 1f;
    }

    /// <summary>A chosen way of standing, if this body can do it.</summary>
    public void Force(Stance stance) => _stance = stance == Stance.Hip && _outfit && _outfit.Stout ? Stance.Pocket : stance;

    void Awake()
    {
        _anim = GetComponent<Animator>();
        Transform Bone(HumanBodyBones b) => _anim.GetBoneTransform(b);
        _hips = Bone(HumanBodyBones.Hips);
        _spine = Bone(HumanBodyBones.Spine);
        _chest = Bone(HumanBodyBones.UpperChest); if (!_chest) _chest = Bone(HumanBodyBones.Chest); if (!_chest) _chest = _spine;
        _neck = Bone(HumanBodyBones.Neck);
        _head = Bone(HumanBodyBones.Head);
        _arm[0] = Bone(HumanBodyBones.LeftUpperArm); _arm[1] = Bone(HumanBodyBones.RightUpperArm);
        _fore[0] = Bone(HumanBodyBones.LeftLowerArm); _fore[1] = Bone(HumanBodyBones.RightLowerArm);
        _hand[0] = Bone(HumanBodyBones.LeftHand); _hand[1] = Bone(HumanBodyBones.RightHand);
        _skin = GetComponentInChildren<SkinnedMeshRenderer>();
        _outfit = GetComponent<PaintedOutfit>();
    }
    void Start() => _patron = _body ? _body.GetComponent<DivePatron>() : null;

    bool Free => _anim.enabled && (_body == null || !_body.Busy);

    void Update()
    {
        float dt = Time.deltaTime, now = Time.time + _seed;
        float speed = _anim.GetFloat(SpeedId);
        _calm = Mathf.MoveTowards(_calm, Free ? 1f : 0f, dt * (Free ? 1.6f : 6f));
        _still = Mathf.MoveTowards(_still, Free && speed < .12f ? 1f : 0f, dt * (speed < .12f ? 2f : 5f));
        if (now > _nextShift)
        {
            // Mostly swap legs, now and then stand evenly.
            _shiftTo = Mathf.Abs(_shiftTo) < .3f || Random.value < .75f ? -Mathf.Sign(_shiftTo + .001f) * Random.Range(.7f, 1f) : Random.Range(-.2f, .2f);
            _nextShift = now + Random.Range(4f, 10f);
        }
        _shift = Mathf.SmoothDamp(_shift, _shiftTo, ref _shiftVel, .55f, Mathf.Infinity, dt);
        if (now > _nextGlance)
        {
            bool wander = !_social || Random.value < .3f;
            _glanceTo = wander ? new Vector2(Random.Range(-32f, 32f), Random.Range(-7f, 9f)) : new Vector2(Random.Range(-7f, 7f), Random.Range(-4f, 5f));
            _nextGlance = now + Random.Range(1.2f, 4.5f);
        }
        _glance = Vector2.Lerp(_glance, _glanceTo, 1f - Mathf.Exp(-7f * dt));
        if (_social && !_talking && now > _nextNod) { _nod = 1f; _nextNod = now + Random.Range(2.5f, 7f); }
        _nod = Mathf.MoveTowards(_nod, 0f, dt * 1.3f);
        _speak = Mathf.MoveTowards(_speak, _talking && Free ? 1f : 0f, dt * 2.2f);
        if (_outfit) _outfit.Droop = _body && _body.Current == PedestrianBody.State.Down ? 1f : Mathf.Clamp01((_drunk - .3f) * .75f);
    }

    void OnAnimatorIK(int layer)
    {
        if (layer != 0 || _still < .01f || _patron) return;
        // The feet stay where the clip planted them while the hips travel over one of them.
        float w = Mathf.SmoothStep(0f, 1f, _still), size = _anim.humanScale;
        float sway = Mathf.Sin((Time.time + _seed) * .9f) * (.12f + .5f * _drunk);
        float s = Mathf.Clamp(_shift + sway, -1.3f, 1.3f) * w;
        Plant(AvatarIKGoal.LeftFoot, w, -1f, s);
        Plant(AvatarIKGoal.RightFoot, w, 1f, s);
        _anim.bodyPosition += size * (transform.right * (.050f * s) - Vector3.up * (.006f + .010f * Mathf.Abs(s)) * w);
        _anim.bodyRotation = Quaternion.AngleAxis(3.6f * s, transform.forward) * Quaternion.AngleAxis(-5f * s, Vector3.up) * _anim.bodyRotation;
    }

    void Plant(AvatarIKGoal goal, float w, float side, float s)
    {
        // The unloaded foot rests a little forward and turned out.
        float loose = Mathf.Clamp01(-side * s);
        _anim.SetIKPositionWeight(goal, w);
        _anim.SetIKRotationWeight(goal, w);
        _anim.SetIKPosition(goal, _anim.GetIKPosition(goal) + (transform.forward * .055f + transform.right * side * .02f) * loose);
        _anim.SetIKRotation(goal, Quaternion.AngleAxis(side * 14f * loose, Vector3.up) * _anim.GetIKRotation(goal));
    }

    void LateUpdate()
    {
        bool seen = _skin && _skin.isVisible && !_skin.forceRenderingOff;
        bool phone = seen && _stance == Stance.Phone && !_social && !_patron && _armWeight > .6f;
        if (_phone && _phone.gameObject.activeSelf != phone) _phone.gameObject.SetActive(phone);
        if (!seen || !_anim.enabled) return;
        float now = Time.time + _seed, w = _calm;
        _armWeight = Mathf.MoveTowards(_armWeight, _patron ? 0f : _still, Time.deltaTime * 1.8f);
        if (w < .01f) return;

        float breath = Mathf.Sin(now * 1.55f);
        float s = Mathf.Clamp(_shift, -1f, 1f) * _still * (_patron ? 0f : 1f);
        bool reading = _stance == Stance.Phone && !_social && !_patron;
        // Shoulders tip against the hips, so the weight reads from head to toe.
        Bend(_spine, _slouch * .45f + .5f * breath, 3f * s, -3.2f * s, w);
        Bend(_chest, _slouch * .55f + 1.1f * breath + 1.5f * _speak * Mathf.Sin(now * 2.3f), 3f * s + 4f * _speak * Mathf.Sin(now * 1.1f), -2.6f * s, w);
        float beat = _speak * (Mathf.Sin(now * 5.1f) + .6f * Mathf.Sin(now * 8.3f + 1f));
        float nod = _nod * Mathf.Sin((1f - _nod) * Mathf.PI * 4f) * 8f;
        float down = reading ? 24f * _armWeight : 0f, look = reading ? .15f : 1f;
        float yaw = _glance.x * look, pitch = -.75f * _slouch + _glance.y * look + 2.2f * beat + nod + down;
        Bend(_neck, pitch * .4f, yaw * .35f, 1.5f * s, w);
        if (_head)
        {
            _head.rotation = Quaternion.Slerp(Quaternion.identity, Turn, w) * _head.rotation;
            Bend(_head, pitch * .6f, yaw * .65f, 1.2f * s + 3f * Mathf.Sin(now * .37f) + 2f * _speak * Mathf.Sin(now * 1.7f), w);
        }

        float a = Mathf.SmoothStep(0f, 1f, _armWeight) * w;
        if (a < .01f) return;
        int main = _leftHanded ? 0 : 1, other = 1 - main;
        float talk = Mathf.SmoothStep(0f, 1f, _speak) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Sin(_turnT * Mathf.PI) * 2.2f));
        // Small drift so hanging hands are never frozen.
        for (int i = 0; i < 2; i++) Bend(_arm[i], 1.5f * Mathf.Sin(now * .8f + i * 2f), 0f, (i == 0 ? -1f : 1f) * (.8f + .8f * breath), a);
        bool resting = _stance == Stance.Hip || _stance == Stance.Pocket;
        if (resting) Rest(other, a);
        if (reading) Read(main, a);
        else if (talk > .01f)
        {
            Gesture(main, a * talk, now);
            if (!resting) Gesture(other, a * talk * Mathf.Clamp01(.5f + Mathf.Sin(now * .7f)), now + 3.1f);
        }
    }

    float Reach(int i) => Vector3.Distance(_arm[i].position, _fore[i].position) + Vector3.Distance(_fore[i].position, _hand[i].position);

    void Rest(int i, float w)
    {
        float side = i == 0 ? -1f : 1f;
        // Wide shoulders come with a wide waist.
        float wide = Mathf.Abs(transform.InverseTransformPoint(_arm[i].position).x) * .78f + .062f;
        Vector3 p = _hips.position + (_stance == Stance.Hip
            ? transform.TransformDirection(new Vector3(side * wide, .10f, .06f))
            : transform.TransformDirection(new Vector3(side * .195f, -.045f, .055f)));
        Solve(i, p, new Vector3(side * 1f, -.15f, _stance == Stance.Hip ? -.45f : -.9f), w);
        // Fingers point down the thigh, or forward over the belt.
        Vector3 fingers = _stance == Stance.Hip ? new Vector3(-side * .45f, -.45f, .75f) : new Vector3(-side * .12f, -1f, .22f);
        AimHand(i, fingers, w * .85f);
    }

    void Gesture(int i, float w, float t)
    {
        float side = i == 0 ? -1f : 1f, L = Reach(i);
        // Open hands beating time in front of the ribs, never the same loop twice.
        Vector3 to = new Vector3(side * (.04f + .11f * Mathf.PerlinNoise(t * .9f, 1f)),
            -.62f + .42f * Mathf.PerlinNoise(t * 1.3f, 5f) + .05f * Mathf.Sin(t * 5.1f), .50f + .16f * Mathf.PerlinNoise(t * 1.1f, 9f)) * L;
        Solve(i, _arm[i].position + transform.TransformDirection(to), new Vector3(side * .7f, -1f, -.35f), w);
        AimHand(i, new Vector3(-side * .15f, .25f + .35f * Mathf.Sin(t * 5.1f + 1f), 1f), w * .6f);
    }

    void Read(int i, float w)
    {
        float side = i == 0 ? -1f : 1f;
        Vector3 at = _head.position + transform.TransformDirection(new Vector3(side * .07f, -.37f + .006f * Mathf.Sin(Time.time * 2f), .29f));
        Solve(i, at, new Vector3(side * .6f, -1f, -.2f), w);
        AimHand(i, new Vector3(-side * .25f, .75f, .6f), w * .8f);
        if (!_phone) MakePhone();
        Vector3 palm = _hand[i].position + (_fore[i].position - _hand[i].position).normalized * -.07f;
        palm += transform.up * .035f;
        Vector3 view = palm - _head.position;
        _phone.SetPositionAndRotation(palm - view.normalized * .025f, Quaternion.LookRotation(view, transform.up));
    }

    /// <summary>Two-bone reach toward a world point; <paramref name="bend"/> (body space) = where the elbow goes.</summary>
    void Solve(int i, Vector3 target, Vector3 bend, float w)
    {
        Transform a = _arm[i], b = _fore[i], c = _hand[i];
        float upper = Vector3.Distance(a.position, b.position), lower = Vector3.Distance(b.position, c.position);
        Vector3 ray = target - a.position;
        float d = Mathf.Clamp(ray.magnitude, Mathf.Abs(upper - lower) + .01f, (upper + lower) * .985f);
        Vector3 axis = ray.normalized, across = Vector3.ProjectOnPlane(transform.TransformDirection(bend), axis).normalized;
        float along = (upper * upper - lower * lower + d * d) / (2f * d);
        Vector3 elbow = a.position + axis * along + across * Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
        Vector3 wrist = a.position + axis * d;
        Quaternion hand = Quaternion.Inverse(b.rotation) * c.rotation;
        a.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(b.position - a.position, elbow - a.position), w) * a.rotation;
        b.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(c.position - b.position, wrist - b.position), w) * b.rotation;
        c.rotation = b.rotation * hand;
    }

    void AimHand(int i, Vector3 fingers, float w)
    {
        Transform h = _hand[i];
        var knuckle = _anim.GetBoneTransform(i == 0 ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
        if (!knuckle) return;
        var turn = Quaternion.FromToRotation(knuckle.position - h.position, transform.TransformDirection(fingers));
        // A wrist only bends so far.
        turn = Quaternion.RotateTowards(Quaternion.identity, turn, 55f);
        h.rotation = Quaternion.Slerp(Quaternion.identity, turn, w) * h.rotation;
    }

    void Bend(Transform bone, float x, float y, float z, float w)
    {
        if (!bone) return;
        Quaternion r = transform.rotation;
        bone.rotation = r * Quaternion.Euler(x * w, y * w, z * w) * Quaternion.Inverse(r) * bone.rotation;
    }

    void MakePhone()
    {
        if (!_case)
        {
            _case = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "CrowdPhone" };
            _case.SetColor("_BaseColor", new Color(.05f, .05f, .06f));
            _glow = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "CrowdPhoneScreen" };
            _glow.SetColor("_BaseColor", new Color(.75f, .9f, 1.4f));
        }
        GameObject Part(PrimitiveType type, Transform parent, Vector3 at, Vector3 size, Material m)
        {
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>();
            if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at; go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
        _phone = new GameObject("Phone").transform;
        _phone.SetParent(transform, false);
        Part(PrimitiveType.Cube, _phone, Vector3.zero, new Vector3(.070f, .142f, .010f), _case);
        Part(PrimitiveType.Quad, _phone, new Vector3(0f, 0f, -.0056f), new Vector3(.062f, .128f, 1f), _glow);
    }
}
