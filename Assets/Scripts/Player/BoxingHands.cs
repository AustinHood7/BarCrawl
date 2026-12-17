using UnityEngine;

// Cache a fitted boxing fist once per rig. Only finger rotations are applied at runtime,
// so closing the hand cannot move an IK target or change punch reach.
internal sealed class BoxingHands
{
    readonly Transform[] joints = new Transform[30];
    readonly Quaternion[] closed = new Quaternion[30];

    public BoxingHands(Animator animator)
    {
        for (int i = 0; i < joints.Length; i++)
            joints[i] = animator.GetBoneTransform(HumanBodyBones.LeftThumbProximal + i);
        if (!joints[3] && !joints[18]) return; // Fingerless characters.

        // Sample Unity's humanoid muscles before the first animation frame. A human pose
        // round trip is lossy, so restore the exact bind transforms, including twist bones.
        var bones = animator.GetComponentsInChildren<Transform>(true);
        var original = new (Vector3 position, Quaternion rotation)[bones.Length];
        for (int i = 0; i < bones.Length; i++)
            original[i] = (bones[i].localPosition, bones[i].localRotation);
        try
        {
            using var handler = new HumanPoseHandler(animator.avatar, animator.transform);
            var pose = new HumanPose();
            handler.GetHumanPose(ref pose);
            for (int finger = 0; finger < 10; finger++)
            {
                int bone = (int)HumanBodyBones.LeftThumbProximal + finger * 3;
                int m = HumanTrait.MuscleFromBone(bone, 2);
                if (m < 0) continue;
                // Unity orders each digit as stretch, spread, stretch, stretch.
                bool thumb = finger % 5 == 0;
                pose.muscles[m] = thumb ? -0.52f : -0.95f;
                pose.muscles[m + 1] = thumb ? -0.55f : 0f;
                pose.muscles[m + 2] = thumb ? -0.55f : -1f;
                pose.muscles[m + 3] = thumb ? -0.65f : -0.88f;
            }
            handler.SetHumanPose(ref pose);
            WrapThumb(0, animator.GetBoneTransform(HumanBodyBones.LeftHand), -1f);
            WrapThumb(15, animator.GetBoneTransform(HumanBodyBones.RightHand), 1f);
            for (int i = 0; i < joints.Length; i++)
                if (joints[i]) closed[i] = joints[i].localRotation;
        }
        finally
        {
            for (int i = 0; i < bones.Length; i++)
                bones[i].SetLocalPositionAndRotation(original[i].position, original[i].rotation);
        }
    }

    // The default humanoid curl tucks this rig's thumb under the index finger.
    // Fit it across the outside of the fingers in a mirrored palm frame.
    void WrapThumb(int offset, Transform hand, float side)
    {
        var thumb = joints[offset];
        var index = joints[offset + 3];
        var middle = joints[offset + 6];
        var little = joints[offset + 12];
        if (!hand || !thumb || !index || !middle || !little) return;
        Vector3 along = (middle.position - hand.position).normalized;
        Vector3 across = (index.position - little.position).normalized;
        thumb.rotation = Quaternion.AngleAxis(22f * side, along)
            * Quaternion.AngleAxis(-20f * side, across)
            * Quaternion.AngleAxis(-35f, Vector3.Cross(along, across)) * thumb.rotation;
    }

    public void Apply(float left, float right)
    {
        for (int i = 0; i < joints.Length; i++)
        {
            float grip = i < 15 ? left : right;
            if (joints[i] && grip > 0f)
                joints[i].localRotation = Quaternion.Slerp(joints[i].localRotation, closed[i], grip);
        }
    }
}
