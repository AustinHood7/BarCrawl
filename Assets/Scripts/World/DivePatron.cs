using UnityEngine;

// Presentation only. PedestrianBody still owns movement, reactions, fights and ragdolls.
[DefaultExecutionOrder(90)]
public sealed class DivePatron : MonoBehaviour
{
    PedestrianBody body;
    Animator actor;
    Renderer skin, pint;
    Transform hips, chest, head, left, right, elbow, wrist, otherElbow, otherWrist;
    bool dancer, drinking;
    float phase;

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
        a.left = Bone(HumanBodyBones.LeftUpperArm);
        a.right = Bone(HumanBodyBones.RightUpperArm);
        a.elbow = Bone(HumanBodyBones.RightLowerArm);
        a.wrist = Bone(HumanBodyBones.RightHand);
        a.otherElbow = Bone(HumanBodyBones.LeftLowerArm);
        a.otherWrist = Bone(HumanBodyBones.LeftHand);
        if (!a.drinking) return;
        var cup = new GameObject("Pint");
        cup.transform.SetParent(ped.transform,false);
        cup.transform.localScale = new Vector3(.079f,.074f,.079f);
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

        if (!drinking)
        {
            float talk = Mathf.SmoothStep(0,1,.5f+.73f*Mathf.Sin(time*1.22f + phase));
            Aim(right,elbow,new(.38f,-1,.48f),talk);
            Aim(elbow,wrist,new(-.34f,.35f+.42f*sway,1),talk);
            head.rotation = Quaternion.AngleAxis(talk*5*sway,transform.right)*head.rotation;
            return;
        }

        float sip = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.48f,.97f,Mathf.Sin(time*.89f+phase)));
        Aim(right,elbow,new(.29f,-1+.53f*sip,.32f+.71f*sip),1);
        Vector3 mouth = head.position + transform.rotation*new Vector3(.025f,.005f,.19f);
        Vector3 toward = transform.InverseTransformDirection(mouth-elbow.position).normalized;
        Aim(elbow,wrist,Vector3.Lerp(new(-.14f,.27f,1),toward,sip),1);
        head.rotation = Quaternion.AngleAxis(-9*sip,transform.right)*head.rotation;
        pint.transform.SetPositionAndRotation(wrist.position+transform.rotation*new Vector3(-.035f,.052f,.04f),
            transform.rotation*Quaternion.Euler(-53*sip,0,0));
    }
}
