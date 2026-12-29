using UnityEngine;

// Presentation only. PedestrianBody still owns movement, reactions, fights and ragdolls.
[DefaultExecutionOrder(90)]
public sealed class DivePatron : MonoBehaviour
{
    public const int PoolTableGroup = 110, BluesTableGroup = 111;

    /// <summary>Tests: everybody drinks now.</summary>
    public static bool ForceSip;

    PedestrianBody body;
    Animator actor;
    Renderer skin, pint;
    Transform hips, chest, head, left, right, elbow, wrist, otherElbow, otherWrist;
    Transform thighL, shinL, footL, thighR, shinR, footR;
    bool dancer, drinking, seated, leaning;
    const float GlassRadius = .029f;
    float phase, palmLength;
    Vector3 faceLocal = Vector3.forward;
    Vector2 lipAt = new(-.045f, .155f);   // where the glass goes, up and forward of the head joint
    readonly Transform[,] knuckles = new Transform[4,3];   // right index to little finger

    public static void Dress(Animator anim, PedestrianBody ped, int group, int id, Material ale)
    {
        if (!anim || !anim.isHuman || !ped) return;
        var a = ped.gameObject.AddComponent<DivePatron>();
        // The room is roofed and its local lights don't cast shadows. Avoid
        // drawing every outfit layer into the outdoor sun cascades.
        foreach (var mesh in anim.GetComponentsInChildren<Renderer>(true))
            mesh.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        a.body = ped;
        a.actor = anim;
        a.skin = anim.GetComponentInChildren<SkinnedMeshRenderer>();
        a.phase = Mathf.Repeat(id * 2.39996f, 6.283f);
        a.dancer = group == 201;
        a.drinking = group == 100 || (!a.dancer && id % 2 == 0);
        Transform Bone(HumanBodyBones bone) => anim.GetBoneTransform(bone);
        a.hips = Bone(HumanBodyBones.Hips);
        a.chest = Bone(HumanBodyBones.Chest) ?? Bone(HumanBodyBones.Spine);
        a.head = Bone(HumanBodyBones.Head);
        if (a.head) a.faceLocal = Quaternion.Inverse(a.head.rotation) * ped.transform.forward;   // dressed before the first pose
        // Bodies that know where their mouth is: the glass sits a little under and in front of the lips.
        if (anim.TryGetComponent(out FixedOutfit own)) a.lipAt = own.Mouth + new Vector2(-.035f, .03f);
        a.left = Bone(HumanBodyBones.LeftUpperArm);
        a.right = Bone(HumanBodyBones.RightUpperArm);
        a.elbow = Bone(HumanBodyBones.RightLowerArm);
        a.wrist = Bone(HumanBodyBones.RightHand);
        a.otherElbow = Bone(HumanBodyBones.LeftLowerArm);
        a.otherWrist = Bone(HumanBodyBones.LeftHand);
        if (group == PoolTableGroup || group == BluesTableGroup)
        {
            a.seated = Mathf.Abs((ped.transform.localRotation * Vector3.forward).z) > .75f;
            a.leaning = !a.seated;
            a.drinking = a.seated || group == BluesTableGroup;
            a.thighL = Bone(HumanBodyBones.LeftUpperLeg);
            a.shinL = Bone(HumanBodyBones.LeftLowerLeg);
            a.footL = Bone(HumanBodyBones.LeftFoot);
            a.thighR = Bone(HumanBodyBones.RightUpperLeg);
            a.shinR = Bone(HumanBodyBones.RightLowerLeg);
            a.footR = Bone(HumanBodyBones.RightFoot);
        }
        if (!a.drinking) return;
        for (int f = 0; f < 4; f++)
            for (int j = 0; j < 3; j++) a.knuckles[f,j] = Bone(HumanBodyBones.RightIndexProximal + f * 3 + j);
        if (a.wrist && a.knuckles[0,0] && a.knuckles[1,0] && a.knuckles[3,0])
            a.palmLength = Vector3.Distance(a.wrist.position, a.knuckles[1,0].position);
        var cup = new GameObject("Pint");
        cup.transform.SetParent(ped.transform,false);
        cup.transform.localScale = new Vector3(.058f,.068f,.058f);
        cup.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
        a.pint = cup.AddComponent<MeshRenderer>();
        a.pint.sharedMaterial = ale;
        a.pint.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        a.pint.enabled = false;
    }

    // Rotate the animated bones in body space. No root motion or physics writes.
    void Aim(Transform joint, Transform end, Vector3 local, float weight)
    {
        var delta = Quaternion.FromToRotation(end.position-joint.position, transform.rotation*local);
        joint.rotation = Quaternion.Slerp(Quaternion.identity, delta, weight)*joint.rotation;
    }

    // Solve a two-bone chain toward a body-space contact point.
    void Reach(Transform root, Transform middle, Transform tip, Vector3 target, Vector3 bend)
    {
        if (!root || !middle || !tip) return;
        Vector3 ray = target - root.position;
        float upper = Vector3.Distance(root.position, middle.position);
        float lower = Vector3.Distance(middle.position, tip.position);
        if (upper < .001f || lower < .001f || ray.sqrMagnitude < .000001f) return;
        float distance = Mathf.Clamp(ray.magnitude, Mathf.Abs(upper - lower) + .001f, upper + lower - .001f);
        Vector3 axis = ray.normalized;
        float along = (upper * upper - lower * lower + distance * distance) / (2f * distance);
        Vector3 across = Vector3.ProjectOnPlane(transform.TransformDirection(bend), axis).normalized;
        Vector3 joint = axis * along + across * Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
        Aim(root, middle, transform.InverseTransformDirection(joint), 1f);
        Aim(middle, tip, transform.InverseTransformDirection(root.position + axis * distance - middle.position), 1f);
    }

    void SitLeg(Transform thigh, Transform shin, Transform foot, float side)
    {
        if (!foot) return;
        Quaternion flat = foot.rotation;
        Reach(thigh, shin, foot, transform.TransformPoint(new Vector3(side * .17f,.10f,.26f)),
            new Vector3(side * .15f,0f,1f));
        foot.rotation = flat;
    }

    void LateUpdate()
    {
        bool visible = actor && actor.enabled && skin && skin.isVisible && !skin.forceRenderingOff && !body.Busy;
        if (pint && pint.enabled != visible) pint.enabled = visible;
        if (!visible) return;
        float time = Time.time;
        float beat = time * 5.55f + phase;
        float sway = Mathf.Sin(beat);
        if (dancer)
        {
            float lift = .5f + .5f*Mathf.Sin(beat*.25f + phase);
            hips.position += transform.right * (.065f*sway) - Vector3.up*(.04f+.04f*Mathf.Cos(beat*2));
            chest.rotation = transform.rotation * Quaternion.Euler(5,16*sway,-9*sway) *
                Quaternion.Inverse(transform.rotation)*chest.rotation;
            Aim(right,elbow,new(.65f,1.5f*lift-.75f,.34f),.89f);
            Aim(elbow,wrist,new(-.25f+.32f*sway,1,.54f),.93f);
            Aim(left,otherElbow,new(-.78f,.45f-1.3f*lift,.2f),.86f);
            Aim(otherElbow,otherWrist,new(.36f,1,.57f-.35f*sway),.93f);
            return;
        }

        if (seated || leaning)
        {
            float breath = Mathf.Sin(time * 1.7f + phase);
            if (seated)
            {
                hips.position = transform.TransformPoint(new Vector3(.012f * breath,.55f,-.02f));
                SitLeg(thighL, shinL, footL, -1f);
                SitLeg(thighR, shinR, footR, 1f);
            }
            chest.rotation = Quaternion.AngleAxis((seated ? 11f : 21f) + 2f * breath, transform.right) * chest.rotation;
            head.rotation = Quaternion.AngleAxis(seated ? -9f : -16f, transform.right) * head.rotation;
            Vector3 support = transform.TransformPoint(new Vector3(-.19f,.80f,seated ? .37f : .41f));
            Reach(left, otherElbow, otherWrist, support, new Vector3(-.7f,-1f,0f));
        }

        if (!drinking)
        {
            float talk = Mathf.SmoothStep(0,1,.5f+.73f*Mathf.Sin(time*1.22f + phase));
            Aim(right,elbow,new(.38f,-1,.48f),talk);
            Aim(elbow,wrist,new(-.34f,.35f+.42f*sway,1),talk);
            head.rotation = Quaternion.AngleAxis(talk*5*sway,transform.right)*head.rotation;
            return;
        }

        float cycle = Mathf.Repeat(time + phase * 1.8f, 11.5f);
        float sip = Mathf.SmoothStep(0,1,Mathf.Min(Mathf.InverseLerp(6f,7f,cycle),Mathf.InverseLerp(9.5f,8.2f,cycle)));
        if (ForceSip) sip = 1f;
        // The hand closes around the glass, so the glass follows the palm of whichever body this is.
        // Whoever they were looking at waits while they drink.
        Vector3 facing = Vector3.ProjectOnPlane(head.rotation * faceLocal, transform.up).normalized;
        head.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(facing, transform.forward), .85f * sip) * head.rotation;
        head.rotation = Quaternion.AngleAxis(-9f * sip, transform.right) * head.rotation;
        facing = Vector3.ProjectOnPlane(head.rotation * faceLocal, transform.up).normalized;
        Quaternion glass = transform.rotation * Quaternion.Euler(-38f * sip, 0, 0);
        Vector3 fingers = glass * new Vector3(-.5f,0f,.866f), up = glass * Vector3.up;
        Vector3 palm = Vector3.Cross(fingers, up);
        Vector3 grip = fingers * (palmLength * .85f) + palm * (GlassRadius + .014f);
        Vector3 rest = seated || leaning
            ? transform.TransformPoint(new Vector3(.19f,seated ? .88f : .96f,seated ? .28f : .34f))
            : right.position + transform.TransformDirection(new Vector3(-.02f,-.27f,.33f));
        Vector3 lip = head.position + transform.up * lipAt.x + facing * lipAt.y;
        Reach(right, elbow, wrist, Vector3.Lerp(rest,lip,sip) - grip, new Vector3(.7f,-1f,0f));
        Hold(fingers, up, palm);
        pint.transform.SetPositionAndRotation(wrist.position + grip, glass);
    }

    void Hold(Vector3 fingers, Vector3 up, Vector3 palm)
    {
        if (palmLength <= 0f) return;
        Vector3 along = knuckles[1,0].position - wrist.position, across = knuckles[0,0].position - knuckles[3,0].position;
        wrist.rotation = Quaternion.LookRotation(fingers, up) * Quaternion.Inverse(Quaternion.LookRotation(along, across)) * wrist.rotation;
        for (int f = 0; f < 4; f++)
            for (int j = 0; j < 2; j++)
            {
                Transform a = knuckles[f,j], b = knuckles[f,j + 1];
                if (!a || !b) break;
                float curl = (j == 0 ? 38f : 112f) * Mathf.Deg2Rad;
                a.rotation = Quaternion.FromToRotation(b.position - a.position, fingers * Mathf.Cos(curl) + palm * Mathf.Sin(curl)) * a.rotation;
            }
    }
}
