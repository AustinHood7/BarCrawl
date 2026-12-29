using UnityEngine;

/// <summary>
/// What gives a skin suit away, on one crowd body: arms and neck a little too long and a head that jerks
/// (<see cref="Seam"/>, 0..1, set by each machine from how drunk its own player is, so two friends can see different
/// things), and the moment it comes apart for everybody (<see cref="Split"/>). <see cref="Shed"/> leaves the empty skin
/// on the floor. Bone lengths and scales are written from the rest pose every frame, so at zero the body is untouched.
/// Local and cosmetic: who wears a skin and when it turns is the host's business (NightManager.Skins.cs).
/// </summary>
[DefaultExecutionOrder(60)]   // after the Animator and CrowdLife (20)
public sealed class SkinTell : MonoBehaviour
{
    /// <summary>How much a drunk eye notices (0 = an ordinary person).</summary>
    public float Seam;
    /// <summary>Coming apart, 0..1.</summary>
    public float Split;
    /// <summary>The empty skin, once it has been shed.</summary>
    public Transform Husk { get; private set; }

    Animator _anim;
    Transform[] _long, _hands;
    Vector3[] _longRest, _handRest;
    Transform _neck, _spine;
    Vector3 _neckScale;
    Quaternion _neckBase, _neckWrote, _spineBase, _spineWrote;
    float _t, _jerk = -9f, _nextJerk, _jerkSide = 1f, _shed = -1f;
    Transform _person;

    public static SkinTell On(Animator person)
    {
        if (person == null || !person.isHuman) return null;
        var tell = person.GetComponent<SkinTell>();
        if (tell != null) return tell;
        tell = person.gameObject.AddComponent<SkinTell>();
        tell._anim = person;
        static Transform[] Some(Animator a, params HumanBodyBones[] bones)
        {
            var list = new System.Collections.Generic.List<Transform>();
            foreach (var b in bones) { var t = a.GetBoneTransform(b); if (t != null) list.Add(t); }
            return list.ToArray();
        }
        tell._long = Some(person, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand);
        tell._hands = Some(person, HumanBodyBones.LeftHand, HumanBodyBones.RightHand);
        tell._longRest = System.Array.ConvertAll(tell._long, t => t.localPosition);
        tell._handRest = System.Array.ConvertAll(tell._hands, t => t.localScale);
        tell._neck = person.GetBoneTransform(HumanBodyBones.Neck);
        tell._spine = person.GetBoneTransform(HumanBodyBones.Spine);
        if (tell._neck != null) tell._neckScale = tell._neck.localScale;
        tell._nextJerk = Time.time + 2f + (person.GetInstanceID() & 255) / 64f;
        return tell;
    }

    void LateUpdate()
    {
        if (_anim == null || Husk != null) return;
        float dt = Time.deltaTime;
        _t += dt;
        float k = Mathf.SmoothStep(0f, 1f, Split), s = Mathf.Clamp01(Seam) * (1f - k);
        // Longer, not bigger: forearm and hand slide out along the arm and the sleeve stretches after them.
        float stretch = 1f + 1.25f * k + s * (.45f + .07f * Mathf.Sin(_t * 1.7f));
        for (int i = 0; i < _long.Length; i++) _long[i].localPosition = _longRest[i] * stretch;
        for (int i = 0; i < _hands.Length; i++) _hands[i].localScale = _handRest[i] * (1f + .18f * k + .12f * s);

        // Every few seconds the head goes somewhere a head doesn't go, and comes back.
        if (s > .02f && Time.time >= _nextJerk)
        {
            _jerk = Time.time; _jerkSide = Random.value < .5f ? -1f : 1f;
            _nextJerk = Time.time + Random.Range(2.5f, 6.5f);
        }
        float j = Time.time - _jerk, snap = j < .9f ? Mathf.Sin(Mathf.Clamp01(j / .12f) * Mathf.PI * .5f) * (1f - Mathf.SmoothStep(.45f, .9f, j)) : 0f;
        if (_neck != null)
        {
            _neck.localScale = _neckScale * (1f + .3f * k + .1f * s);
            Turn(_neck, ref _neckBase, ref _neckWrote, Quaternion.Euler(-38f * k, 0f, 14f * Mathf.Sin(_t * 31f) * k + 24f * _jerkSide * snap * s));
        }
        if (_spine != null && k > 0f)
            Turn(_spine, ref _spineBase, ref _spineWrote, Quaternion.Euler(-12f * k + 5f * Mathf.Sin(_t * 47f) * k, 6f * Mathf.Sin(_t * 39f) * k, 0f));
    }

    // An Animator that is culled doesn't pose the bone again, and then this must not add up frame after frame.
    static void Turn(Transform bone, ref Quaternion basePose, ref Quaternion wrote, Quaternion by)
    {
        if (bone.localRotation != wrote) basePose = bone.localRotation;
        bone.localRotation = wrote = basePose * by;
    }

    // Taken off again (a new city): the body goes back to how it was made.
    void OnDisable()
    {
        if (Husk != null || _long == null) return;
        for (int i = 0; i < _long.Length; i++) if (_long[i] != null) _long[i].localPosition = _longRest[i];
        for (int i = 0; i < _hands.Length; i++) if (_hands[i] != null) _hands[i].localScale = _handRest[i];
        if (_neck != null) _neck.localScale = _neckScale;
    }

    /// <summary>The skin is left where it stood, and goes down flat like something let the air out.</summary>
    public Transform Shed(Transform person, Transform keepUnder = null)
    {
        if (Husk != null) return Husk;
        _person = person;
        Husk = new GameObject("Shed Skin").transform;
        Husk.SetParent(keepUnder, false);
        Husk.SetPositionAndRotation(person.position, Quaternion.Euler(0f, person.eulerAngles.y, 0f));
        person.SetParent(Husk, true);
        if (_anim != null) _anim.enabled = false;
        _shed = 0f;
        return Husk;
    }

    void Update()
    {
        if (_shed < 0f || _shed >= 1f || Husk == null || _person == null) return;
        _shed = Mathf.Min(1f, _shed + Time.deltaTime / .7f);
        float k = _shed * _shed * (3f - 2f * _shed);
        _person.localRotation = Quaternion.Euler(-86f * k, 0f, 0f);
        _person.localPosition = new Vector3(0f, .06f * k, -.25f * k);
        Husk.localScale = new Vector3(1f + .12f * k, Mathf.Lerp(1f, .16f, k), 1f + .12f * k);
    }
}
