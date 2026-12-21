using UnityEngine;

// Cache a fitted boxing fist once per rig. Only finger rotations are applied at runtime,
// so closing the hand cannot move an IK target or change punch reach.
internal sealed class BoxingHands
{
    readonly Transform[] joints = new Transform[30];
    readonly Quaternion[] shield = new Quaternion[30];
    readonly Quaternion[] clinch = new Quaternion[30];
    readonly Quaternion[] indexRest = new Quaternion[3];
    readonly Quaternion[] closed = new Quaternion[30];

    public BoxingHands(Animator animator)
    {
        for (int i = 0; i < joints.Length; i++)
            joints[i] = animator.GetBoneTransform(HumanBodyBones.LeftThumbProximal + i);
        if (!joints[3] && !joints[18]) return; // Fingerless characters.

        for (int i = 0; i < indexRest.Length; i++)
            if (joints[18+i]) indexRest[i] = joints[18+i].localRotation;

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
                bool thumb = finger % 5 == 0;
                pose.muscles[m] = thumb ? -0.4f : -0.94f;
                pose.muscles[m + 1] = thumb ? -0.72f : 0f;
                pose.muscles[m + 2] = thumb ? -0.42f : -0.96f;
                pose.muscles[m + 3] = thumb ? -0.4f : -0.48f;
            }
            handler.SetHumanPose(ref pose);
            WrapThumb(0, animator.GetBoneTransform(HumanBodyBones.LeftHand), -1f);
            WrapThumb(15, animator.GetBoneTransform(HumanBodyBones.RightHand), 1f);
            Sample(false, shield);
            Sample(true, closed);
            Sample(false, clinch);

            void Sample(bool strike, Quaternion[] target)
            {
                FitFingers(0, animator.GetBoneTransform(HumanBodyBones.LeftHand), -1f, strike, target == clinch);
                FitFingers(15, animator.GetBoneTransform(HumanBodyBones.RightHand), 1f, strike, target == clinch);
                for (int i = 0; i < joints.Length; i++)
                    if (joints[i]) target[i] = joints[i].localRotation;
            }
        }
        finally
        {
            for (int i = 0; i < bones.Length; i++)
                bones[i].SetLocalPositionAndRotation(original[i].position, original[i].rotation);
        }
    }

    internal void PointRight(Transform hand, Vector3 target)
    {
        for (int i = 15; i < joints.Length; i++)
            if (joints[i])
                joints[i].localRotation = i >= 18 && i <= 20 ? indexRest[i-18] : closed[i];
        if (hand && joints[18] && joints[20])
            hand.rotation = Quaternion.FromToRotation(joints[20].position - joints[18].position,
                target - joints[18].position) * hand.rotation;
    }

    // Fit the fingers in a common palm plane. Independent muscle limits alone
    // leave gaps between the fingers and bend the index away from the thumb.
    void FitFingers(int offset, Transform hand, float side, bool strike, bool gripping)
    {
        var index = joints[offset + 3];
        var middle = joints[offset + 6];
        var little = joints[offset + 12];
        if (!hand || !index || !middle || !little) return;
        Vector3 along = (middle.position - hand.position).normalized;
        Vector3 across = (index.position - little.position).normalized;
        Vector3 palm = side * Vector3.Cross(along, across).normalized;
        for (int digit = 0; digit < 4; digit++)
        {
            Vector3 axis = Vector3.up;
            for (int joint = 0; joint < 3; joint++)
            {
                int i = offset + 3 + digit * 3 + joint;
                var bone = joints[i];
                if (!bone) break;
                if (joint < 2 && joints[i + 1]) axis = joints[i + 1].localPosition.normalized;
                // Absolute angles from the palm, not cumulative joint rotations.
                float degrees = joint == 0 ? (strike ? 88f : 81f) : joint == 1 ? (strike ? 176f : 170f) : 230f;
                if (gripping) degrees = joint == 0 ? 39f : joint == 1 ? 104f : 149f;
                float angle = degrees * Mathf.Deg2Rad;
                Vector3 dir = Mathf.Cos(angle) * along + Mathf.Sin(angle) * palm
                    + across * ((digit - 1.5f) * 0.105f + (digit == 3 ? 0.18f : 0f));
                bone.rotation = Quaternion.FromToRotation(bone.TransformDirection(axis), dir) * bone.rotation;
            }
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
        // Clear the fitted index fingertip before folding over the middle finger.
        thumb.rotation = Quaternion.AngleAxis(-15f * side, across)
            * Quaternion.AngleAxis(8f, Vector3.Cross(along, across))
            * Quaternion.AngleAxis(18f * side, along)
            * Quaternion.AngleAxis(-16f * side, across)
            * Quaternion.AngleAxis(-30f, Vector3.Cross(along, across)) * thumb.rotation;
    }

    public void Apply(float weight, float left, float right)
    {
        for (int i = 0; i < joints.Length; i++)
        {
            float grip = i < 15 ? left : right;
            if (joints[i])
                joints[i].localRotation = Quaternion.Slerp(joints[i].localRotation,
                    grip < 0f ? Quaternion.Slerp(shield[i], clinch[i], -grip)
                              : Quaternion.Slerp(shield[i], closed[i], grip), weight);
        }
    }
}
