using UnityEngine;

/// <summary>
/// A pedestrian's head look-at and a phone held up to film (on the clone's Character, next to its Animator;
/// added by PedestrianBody). Local and cosmetic on every machine.
///
/// Callers ask every frame (<see cref="Look"/>, <see cref="Film"/>); when nobody asks, the weights ease back
/// to zero, so a missed frame never leaves a head stuck. Uses the base layer's IK pass (PlayerCharacter.controller).
/// </summary>
[RequireComponent(typeof(Animator))]
public class PedestrianIK : MonoBehaviour
{
    static Material _phoneMat, _screenMat;

    Animator _anim;
    Vector3 _lookWant, _look;
    float _lookWeightWant, _lookWeight;
    int _lookFrame = -10, _filmFrame = -10;
    float _film;
    GuardDirection _guard;
    int _guardFrame = -10;
    float _guardWeight;

    float _switchStarted;
    Vector3 _leftGuard, _rightGuard;
    public bool Guard(GuardDirection direction)
    {
        if (_guard != direction || _guardFrame < Time.frameCount - 1) _switchStarted = Time.time;
        _guard = direction;
        _guardFrame = Time.frameCount;
        return Time.time - _switchStarted >= 0.16f;
    }
    Transform _phone, _hand;
    float _filmReach = 0.48f, _filmPalm = 0.05f;   // how far out the phone is held, and how far up the palm it sits

    /// <summary>Current head look weight (0 = the clip's own head).</summary>
    public float LookWeight => _lookWeight;

    void Awake() => _anim = GetComponent<Animator>();

    /// <summary>Look at a world point this frame (weight 0..1).</summary>
    public void Look(Vector3 world, float weight = 1f)
    {
        if (_lookFrame == Time.frameCount && weight < _lookWeightWant) return;   // the stronger request wins
        _lookWant = world;
        _lookWeightWant = weight;
        _lookFrame = Time.frameCount;
    }

    /// <summary>Hold a phone up toward <paramref name="world"/> this frame.</summary>
    public void Film(Vector3 world)
    {
        Look(world, 1f);
        _filmFrame = Time.frameCount;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        _guardWeight = Mathf.MoveTowards(_guardWeight, _guardFrame >= Time.frameCount - 1 ? 1f : 0f, dt * 10f);
        bool looking = _lookFrame >= Time.frameCount - 1;
        _lookWeight = Mathf.MoveTowards(_lookWeight, looking ? _lookWeightWant : 0f, 2.5f * dt);
        if (looking) _look = _lookWeight < 0.01f ? _lookWant : Vector3.Lerp(_look, _lookWant, 1f - Mathf.Exp(-10f * dt));
        bool filming = _filmFrame >= Time.frameCount - 1;
        _film = Mathf.MoveTowards(_film, filming ? 1f : 0f, 2.5f * dt);
        if (_film > 0.01f && _phone == null) MakePhone();
        if (_phone != null) _phone.gameObject.SetActive(_film > 0.35f);
    }

    GuardDirection _attack;
    float _attackTime;
    int _attackFrame = -10;

    bool _chainIn, _chainOut, _bigOne;
    public void Punch(GuardDirection side, float time, bool chainIn, bool chainOut, bool heavy = false)
    {
        _bigOne = heavy;
        _chainIn = chainIn;
        _chainOut = chainOut;
        _attack = side;
        _attackTime = time;
        _attackFrame = Time.frameCount;
    }

    static float Ease(float start, float end, float time) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, time));

    void PosePunch()
    {
        // A facing opponent's right hand appears on the player's left.
        bool high = _attack == GuardDirection.High, low = _attack == GuardDirection.Low;
        bool right = high || _attack == GuardDirection.Left;
        float side = right ? 1f : -1f;
        float t = _attackTime;
        float load = Ease(0f, 0.34f, t);
        float drive = Ease(PedestrianBody.PunchRelease, PedestrianBody.PunchContact, t);
        float carry = Ease(PedestrianBody.PunchContact, 1.01f, t);
        float recover = Ease(1.01f, PedestrianBody.PunchEnd, t);
        // Meet at a shared ready pose so the hands never drop between punches.
        float weight = (_chainIn ? 1f : Ease(0f, 0.14f, t)) * (_chainOut ? 1f : 1f - recover);
        Vector3 head = _anim.GetBoneTransform(HumanBodyBones.Head).position;
        Vector3 ready = new Vector3(side * 0.19f, -0.12f, 0.31f);
        Vector3 back = high ? new Vector3(0.24f, 0.31f, 0.14f)
                     : low ? new Vector3(-0.30f, -0.53f, 0.23f)
                     : new Vector3(side * 0.51f, -0.04f, 0.16f);
        if (_bigOne)
        {
            // Hauled back behind the shoulder and shaking there, so it reads from across the street.
            back = high ? new Vector3(0.36f, 0.46f, -0.22f) : new Vector3(side * 0.66f, 0.06f, -0.26f);
            back += new Vector3(0f, 0.02f, 0.02f) * (Mathf.Sin(Time.time * 42f) * load * (1f - drive));
        }
        Vector3 hit = new Vector3(side * 0.045f, low ? -0.23f : -0.08f, 0.94f);
        Vector3 follow = high ? new Vector3(-0.12f, -0.43f, 0.56f)
                       : low ? new Vector3(0.07f, 0.14f, 0.50f)
                       : new Vector3(-side * 0.36f, -0.12f, 0.55f);
        Vector3 fist = Vector3.Lerp(ready, back, load);
        fist = Vector3.Lerp(fist, hit, drive);
        // Bow the path outward before it cuts across the target.
        fist += new Vector3(high || low ? 0f : side * 0.13f, high ? 0.12f : low ? -0.14f : 0f, 0.18f)
              * (4f * drive * (1f - drive));
        fist = Vector3.Lerp(Vector3.Lerp(fist, follow, carry), ready, recover);
        float bodyWeight = weight * (1f - recover);
        float twist = side * (load * (_bigOne ? 52f : 24f) - drive * (_bigOne ? 92f : 48f) - carry * (_bigOne ? 20f : 7f)) * bodyWeight;
        _anim.bodyRotation = Quaternion.AngleAxis(twist, Vector3.up) * _anim.bodyRotation;
        _anim.bodyPosition += bodyWeight * (transform.forward * ((_bigOne ? 0.26f : 0.12f) * drive - (_bigOne ? 0.14f : 0.045f) * load)
            + Vector3.up * (low ? -0.10f * load * (1f - drive) : 0f));
        Hand(right ? AvatarIKGoal.RightHand : AvatarIKGoal.LeftHand, fist);
        Hand(right ? AvatarIKGoal.LeftHand : AvatarIKGoal.RightHand, new Vector3(-ready.x, ready.y, ready.z));

        var elbow = right ? AvatarIKHint.RightElbow : AvatarIKHint.LeftElbow;
        _anim.SetIKHintPositionWeight(elbow, weight * load * (1f - drive));
        _anim.SetIKHintPosition(elbow, head + transform.rotation *
            new Vector3(side * 0.62f, high ? 0.04f : low ? -0.69f : -0.25f, -0.21f));

        void Hand(AvatarIKGoal goal, Vector3 offset)
        {
            _anim.SetIKPositionWeight(goal, weight);
            _anim.SetIKPosition(goal, head + transform.rotation * offset);
        }
    }

    Vector3 _pickup;
    float _bend;
    int _pickupFrame = -1;

    public void ReachDown(Vector3 point, float amount)
    {
        _pickupFrame = Time.frameCount;
        _pickup = point;
        _bend = Mathf.SmoothStep(0f, 1f, amount);
    }

    float _wind, _run, _flail;
    int _chargeFrame = -1, _flailFrame = -1;

    /// <summary>Winding up to charge (0..1), then leaning into the run with both arms out (0..1).</summary>
    public void Charge(float wind, float run) { _wind = wind; _run = run; _chargeFrame = Time.frameCount; }

    /// <summary>Running for it with no control over the arms.</summary>
    public void Flail(float phase) { _flail = phase; _flailFrame = Time.frameCount; }

    float _boot, _bootBack;
    int _bootFrame = -1;

    /// <summary>A foot going up (0..0.75) and coming down (1), then back under them (0..1).</summary>
    public void Boot(float time, float back) { _boot = time; _bootBack = back; _bootFrame = Time.frameCount; }

    void PoseBoot()
    {
        float up = Ease(0f, 0.62f, _boot), down = Ease(0.8f, 1f, _boot), rest = Mathf.SmoothStep(0f, 1f, _bootBack), hold = 1f - rest;
        _anim.bodyPosition += transform.forward * ((-0.10f * up + 0.24f * down) * hold) - Vector3.up * (0.12f * down * hold);
        _anim.bodyRotation = Quaternion.AngleAxis((-14f * up + 36f * down) * hold, transform.right) * _anim.bodyRotation;
        float weight = Mathf.Clamp01(_boot * 5f) * hold;
        Vector3 raised = new Vector3(0.12f, 0.78f, 0.36f), planted = new Vector3(0.08f, 0.14f, 0.58f);
        _anim.SetIKPositionWeight(AvatarIKGoal.RightFoot, weight);
        _anim.SetIKPosition(AvatarIKGoal.RightFoot, transform.position + transform.rotation *
            Vector3.Lerp(Vector3.Lerp(new Vector3(0.12f, 0.1f, 0f), raised, up), planted, down));
        _anim.SetIKHintPositionWeight(AvatarIKHint.RightKnee, weight);
        _anim.SetIKHintPosition(AvatarIKHint.RightKnee, transform.position + transform.rotation * new Vector3(0.16f, 1.0f, 0.9f));
        Arms(0.8f * hold, new Vector3(-0.52f, -0.12f + 0.16f * up, 0.10f), new Vector3(0.52f, -0.18f + 0.22f * up, -0.05f));
    }

    void PoseCharge()
    {
        float rock = Mathf.Sin(Time.time * 26f) * 2.5f * _wind;   // shaking with it
        _anim.bodyPosition -= Vector3.up * (0.13f * Mathf.Max(_wind, 0.6f * _run));
        _anim.bodyRotation = Quaternion.AngleAxis(-9f * _wind + 27f * _run + rock, transform.right) * _anim.bodyRotation;
        Arms(Mathf.Max(_wind, _run),
            Vector3.Lerp(new Vector3(-0.46f, -0.30f, 0.02f), new Vector3(-0.30f, -0.22f, 0.58f), _run),
            Vector3.Lerp(new Vector3(0.46f, -0.30f, 0.02f), new Vector3(0.30f, -0.22f, 0.58f), _run));
    }

    void PoseFlail()
    {
        float t = Time.time * 10f + _flail;
        _anim.bodyRotation = Quaternion.AngleAxis(Mathf.Sin(t * 0.31f) * 13f, transform.forward)
            * Quaternion.AngleAxis(11f, transform.right) * _anim.bodyRotation;
        Arms(0.9f, new Vector3(-0.42f, 0.22f + 0.24f * Mathf.Sin(t), 0.12f + 0.16f * Mathf.Cos(t)),
            new Vector3(0.42f, 0.22f - 0.24f * Mathf.Sin(t), 0.12f - 0.16f * Mathf.Cos(t)));
    }

    void Arms(float weight, Vector3 left, Vector3 right)
    {
        Vector3 head = _anim.GetBoneTransform(HumanBodyBones.Head).position;
        _anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, weight);
        _anim.SetIKPositionWeight(AvatarIKGoal.RightHand, weight);
        _anim.SetIKPosition(AvatarIKGoal.LeftHand, head + transform.rotation * left);
        _anim.SetIKPosition(AvatarIKGoal.RightHand, head + transform.rotation * right);
    }

    void OnAnimatorIK(int layer)
    {
        if (layer != 0 || _anim == null) return;
        if (_lookWeight > 0.001f)
        {
            _anim.SetLookAtWeight(_lookWeight, 0.15f, 0.85f, 0f, 0.55f);
            _anim.SetLookAtPosition(_look);
        }
        if (_pickupFrame == Time.frameCount)
        {
            _anim.bodyPosition -= Vector3.up * (0.38f * _bend);
            _anim.bodyRotation = Quaternion.AngleAxis(48f * _bend, transform.right) * _anim.bodyRotation;
            _anim.SetIKPositionWeight(AvatarIKGoal.RightHand, _bend);
            _anim.SetIKPosition(AvatarIKGoal.RightHand, _pickup + Vector3.up * 0.06f);
        }
        else if (_bootFrame == Time.frameCount) PoseBoot();
        else if (_chargeFrame == Time.frameCount) PoseCharge();
        else if (_flailFrame == Time.frameCount) PoseFlail();
        else if (_attackFrame == Time.frameCount) PosePunch();
        else if (_guardWeight > 0.001f)
        {
            Vector3 head = _anim.GetBoneTransform(HumanBodyBones.Head).position;
            bool left = _guard == GuardDirection.Left, right = _guard == GuardDirection.Right;
            Vector3 cover = new Vector3(0.14f, _guard == GuardDirection.High ? 0.07f : -0.47f, 0.32f);
            Vector3 shield = new Vector3(0.24f, -0.02f, 0.40f);
            Vector3 loaded = new Vector3(0.34f, -0.22f, 0.17f);
            Vector3 l = left ? shield : right ? loaded : cover;
            Vector3 r = right ? shield : left ? loaded : cover;
            l.x = -l.x;
            float step = Time.deltaTime * 3.9f;
            _leftGuard = Vector3.MoveTowards(_leftGuard, l, step);
            _rightGuard = Vector3.MoveTowards(_rightGuard, r, step);
            _anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, _guardWeight);
            _anim.SetIKPositionWeight(AvatarIKGoal.RightHand, _guardWeight);
            _anim.SetIKPosition(AvatarIKGoal.LeftHand, head + transform.rotation * _leftGuard);
            _anim.SetIKPosition(AvatarIKGoal.RightHand, head + transform.rotation * _rightGuard);
        }
        else if (_film > 0.001f)
        {
            // Phone held out in front of the face, a little to the right, screen toward the eyes.
            Transform head = _anim.GetBoneTransform(HumanBodyBones.Head);
            Transform root = transform;
            Vector3 aim = _look - (head != null ? head.position : root.position + Vector3.up * 1.6f);
            aim.y = Mathf.Clamp(aim.y, -0.5f, 0.5f);
            Vector3 fwd = aim.sqrMagnitude > 0.01f ? aim.normalized : root.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            Vector3 at = (head != null ? head.position : root.position + Vector3.up * 1.6f) + fwd * _filmReach + right * 0.07f - Vector3.up * 0.1f;   // out in front, held up to film
            float w = Mathf.SmoothStep(0f, 1f, _film);
            _anim.SetIKPositionWeight(AvatarIKGoal.RightHand, w);
            _anim.SetIKRotationWeight(AvatarIKGoal.RightHand, w * 0.7f);
            _anim.SetIKPosition(AvatarIKGoal.RightHand, at);
            _anim.SetIKRotation(AvatarIKGoal.RightHand, Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(0f, 0f, -90f));
            _anim.SetIKHintPositionWeight(AvatarIKHint.RightElbow, w * 0.6f);
            _anim.SetIKHintPosition(AvatarIKHint.RightElbow, at - fwd * 0.25f + right * 0.25f - Vector3.up * 0.3f);
        }
    }

    Vector3 _recoilAxis;
    float _recoilTurn, _recoil, _recoilAt = -10f, _daze;
    Transform _headBone, _chestBone;

    /// <summary>Knock the head and chest along <paramref name="push"/> (world) on top of whatever they're doing.
    /// Cosmetic: a fighter who trades through a punch keeps swinging but still visibly takes it.</summary>
    public void Recoil(Vector3 push, float strength, GuardDirection incoming, float daze = 0f)
    {
        push.y = 0f;
        if (push.sqrMagnitude < 0.0001f || !_anim.isHuman) return;
        push.Normalize();
        if (_headBone == null)
        {
            _headBone = _anim.GetBoneTransform(HumanBodyBones.Head);
            _chestBone = _anim.GetBoneTransform(HumanBodyBones.Chest);
            if (_chestBone == null) _chestBone = _anim.GetBoneTransform(HumanBodyBones.Spine);
        }
        float side = Vector3.Dot(push, transform.right);
        // Overhands drive the head down, uppercuts snap it back.
        _recoilAxis = Vector3.Cross(Vector3.up, push) * (incoming == GuardDirection.High ? -0.8f : incoming == GuardDirection.Low ? 1.35f : 1f);
        _recoilTurn = side * 1.3f;
        _recoil = Mathf.Lerp(0.55f, 1.15f, strength);
        _recoilAt = Time.time;
        _daze = daze;
    }

    void ApplyRecoil()
    {
        float t = Time.time - _recoilAt;
        if (t > Mathf.Max(0.7f, _daze) || _headBone == null || !_anim.enabled) return;
        // Full deflection within three frames, then a quick settle.
        float k = _recoil * (t < 0.05f ? t / 0.05f : Mathf.Exp(-(t - 0.05f) * 6f));
        Bend(_chestBone, 24f * k);
        Bend(_headBone, 30f * k);
        if (_daze > 0f && t < _daze)
        {
            // Out on their feet: the upper body rolls around until they find their balance.
            float loose = Mathf.Clamp01(t / 0.15f) * Mathf.Clamp01((_daze - t) / 0.25f);
            Quaternion roll = Quaternion.AngleAxis(Mathf.Sin(t * 9f) * 13f * loose, transform.forward)
                * Quaternion.AngleAxis((9f + Mathf.Cos(t * 9f) * 8f) * loose, transform.right);
            if (_chestBone != null) _chestBone.rotation = roll * _chestBone.rotation;
            _headBone.rotation = roll * _headBone.rotation;
        }

        void Bend(Transform bone, float degrees)
        {
            if (bone == null) return;
            bone.rotation = Quaternion.AngleAxis(_recoilTurn * degrees, Vector3.up)
                * Quaternion.AngleAxis(_recoilAxis.magnitude * degrees, _recoilAxis.normalized) * bone.rotation;
        }
    }

    void LateUpdate()
    {
        ApplyRecoil();
        if (_phone == null || !_phone.gameObject.activeSelf || _hand == null) return;
        // In the palm, facing where we film (screen toward the face).
        Vector3 fwd = _look - _hand.position; fwd.y *= 0.3f;
        if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
        _phone.SetPositionAndRotation(_hand.position + fwd.normalized * _filmPalm + Vector3.up * 0.03f, Quaternion.LookRotation(fwd.normalized, Vector3.up));
    }

    void MakePhone()
    {
        _hand = _anim != null && _anim.isHuman ? _anim.GetBoneTransform(HumanBodyBones.RightHand) : null;
        if (_hand == null) { _film = 0f; _filmFrame = -10; return; }
        // Short arms hold it nearer (or the elbow locks straight), big hands further up the palm.
        Transform upper = _anim.GetBoneTransform(HumanBodyBones.RightUpperArm), lower = _anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform knuckle = _anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        if (upper != null && lower != null)
            _filmReach = Mathf.Min(0.48f, 0.82f * (Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, _hand.position)));
        if (knuckle != null) _filmPalm = Mathf.Max(0.05f, 0.62f * Vector3.Distance(_hand.position, knuckle.position));
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (_phoneMat == null && lit != null) { _phoneMat = new Material(lit) { name = "PedPhone" }; _phoneMat.SetColor("_BaseColor", new Color(0.05f, 0.05f, 0.06f)); }
        if (_screenMat == null) _screenMat = FlatLook.Make("PedPhoneScreen", new Color(0.75f, 0.9f, 1.4f));

        var phone = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(phone.GetComponent<Collider>());
        phone.name = "Phone";
        phone.transform.SetParent(transform, false);
        phone.transform.localScale = new Vector3(0.075f, 0.15f, 0.012f);
        if (_phoneMat != null) phone.GetComponent<Renderer>().sharedMaterial = _phoneMat;
        // The screen faces the filmer (back of the phone points at the subject).
        var screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(screen.GetComponent<Collider>());
        screen.name = "Screen";
        screen.transform.SetParent(phone.transform, false);
        screen.transform.localPosition = new Vector3(0f, 0f, -0.55f);
        screen.transform.localScale = new Vector3(0.88f, 0.9f, 1f);
        if (_screenMat != null) screen.GetComponent<Renderer>().sharedMaterial = _screenMat;
        _phone = phone.transform;
        _phone.gameObject.SetActive(false);
    }
}
