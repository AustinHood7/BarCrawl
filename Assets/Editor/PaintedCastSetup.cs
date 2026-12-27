using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// After ArtSource/Wardrobe/natural.py: rebuilds the avatars for the reshaped skeletons and writes the two standing poses
/// (feet flat, arms hanging) that Locomotion blends from. CrowdLife and the drunk layer move on top of them.
/// </summary>
static class PaintedCastSetup
{
    const string Clips = "Assets/Characters/Mixamo/Animations/";
    static readonly string[] Models = { "Assets/Characters/Frat21/Frat21.fbx", "Assets/Characters/NightPeople/Denim.fbx", "Assets/Characters/NightPeople/Bomber.fbx",
        "Assets/Characters/NightPeople/Regular.fbx", "Assets/Characters/NightPeople/Barkeep.fbx" };

    [MenuItem("BarCrawl/Art/Refresh painted cast")]
    static void Run()
    {
        if (EditorApplication.isPlaying) return;
        foreach (string path in Models)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            var d = importer.humanDescription;
            // A saved skeleton would put the bones back where they were before the reshape.
            d.human = Array.Empty<HumanBone>(); d.skeleton = Array.Empty<SkeletonBone>();
            importer.humanDescription = d;
            importer.SaveAndReimport();
            var avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
            if (!avatar || !avatar.isValid || !avatar.isHuman) { Debug.LogError("PaintedCast: invalid humanoid " + path); return; }
        }
        Pose("Idle_SoberPose", 0);
        Pose("Idle_DrunkPose", 1);
        AssetDatabase.SaveAssets();
        Debug.Log("PaintedCast: done");
    }

    static void Pose(string file, float drunk)
    {
        var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Models[2]));
        try
        {
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var anim = go.GetComponent<Animator>();
            Transform B(HumanBodyBones b) => anim.GetBoneTransform(b);
            void Aim(Transform a, Transform b, Vector3 to) => a.rotation = Quaternion.FromToRotation(b.position - a.position, to) * a.rotation;
            void Turn(Transform t, float x, float y, float z) { if (t) t.rotation = Quaternion.Euler(x, y, z) * t.rotation; }
            float ankle = Mathf.Min(B(HumanBodyBones.LeftFoot).position.y, B(HumanBodyBones.RightFoot).position.y);

            foreach (var (left, side) in new[] { (true, -1f), (false, 1f) })
            {
                var upper = B(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var lower = B(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = B(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                Aim(upper, lower, new Vector3(side * .17f, -1f, -.02f + .05f * drunk));
                Aim(lower, hand, new Vector3(side * (.01f + .08f * drunk), -1f, .22f));
                var knuckle = B(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                if (knuckle) Aim(hand, knuckle, new Vector3(-side * .06f, -1f, .16f));
                var thigh = B(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                var shin = B(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                var foot = B(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                Quaternion flat = foot.rotation;
                Aim(thigh, shin, new Vector3(side * (.055f + .035f * drunk), -1f, .05f + .09f * drunk));
                Aim(shin, foot, new Vector3(side * (.03f + .02f * drunk), -1f, -.09f - .08f * drunk));
                foot.rotation = Quaternion.Euler(0, side * -2f, 0) * flat;
            }
            Turn(B(HumanBodyBones.Spine), 1 + 5 * drunk, 0, 0);
            Turn(B(HumanBodyBones.Chest), 1 + 5 * drunk, 0, 0);
            Turn(B(HumanBodyBones.Head), -1 + 3 * drunk, 0, 0);
            B(HumanBodyBones.Hips).position += Vector3.up * (ankle - Mathf.Min(B(HumanBodyBones.LeftFoot).position.y, B(HumanBodyBones.RightFoot).position.y));

            var pose = new HumanPose();
            using (var reader = new HumanPoseHandler(anim.avatar, go.transform)) reader.GetHumanPose(ref pose);
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Clips + file + ".anim");
            clip.ClearCurves();
            void Key(string property, float value) => AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), property), AnimationCurve.Constant(0, 1, value));
            void TQ(string name, Vector3 t, Quaternion q)
            {
                Key(name + "T.x", t.x); Key(name + "T.y", t.y); Key(name + "T.z", t.z);
                Key(name + "Q.x", q.x); Key(name + "Q.y", q.y); Key(name + "Q.z", q.z); Key(name + "Q.w", q.w);
            }
            // Fingers half curled, thumb resting against them.
            for (int i = 0; i < HumanTrait.MuscleCount; i++)
            {
                string m = HumanTrait.MuscleName[i];
                float v = pose.muscles[i];
                string finger = new[] { "Thumb", "Index", "Middle", "Ring", "Little" }.FirstOrDefault(f => m.Contains(f));
                if (finger != null)
                {
                    v = m.Contains("Spread") ? (finger == "Thumb" ? -.2f : -.35f)
                        : finger == "Thumb" ? .15f :   .38f - .12f * Array.IndexOf(new[] { "Index", "Middle", "Ring", "Little" }, finger) - (m.Contains("1 ") ? 0f : .15f);
                    m = m.Replace("Left ", "LeftHand.").Replace("Right ", "RightHand.").Replace(finger + " ", finger + ".");
                }
                Key(m, v);
            }
            TQ("Root", pose.bodyPosition, pose.bodyRotation);
            float size = anim.humanScale;
            const BindingFlags Inner = BindingFlags.Instance | BindingFlags.NonPublic;
            var length = typeof(Avatar).GetMethod("GetAxisLength", Inner); var post = typeof(Avatar).GetMethod("GetPostRotation", Inner);
            foreach (var (name, bone, isFoot) in new[] { ("LeftFoot", HumanBodyBones.LeftFoot, true), ("RightFoot", HumanBodyBones.RightFoot, true),
                ("LeftHand", HumanBodyBones.LeftHand, false), ("RightHand", HumanBodyBones.RightHand, false) })
            {
                var t = B(bone); object[] id = { (int)bone };
                Quaternion q = t.rotation * (Quaternion)post.Invoke(anim.avatar, id);
                Vector3 p = t.position;
                if (isFoot) p += q * new Vector3((float)length.Invoke(anim.avatar, id), 0, 0);
                var inverse = Quaternion.Inverse(pose.bodyRotation);
                TQ(name, inverse * (p - pose.bodyPosition * size) / size, inverse * q);
            }
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true; settings.stopTime = 1;
            settings.loopBlendOrientation = settings.loopBlendPositionY = settings.loopBlendPositionXZ = true;
            settings.keepOriginalOrientation = settings.keepOriginalPositionY = settings.keepOriginalPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
        }
        finally { Object.DestroyImmediate(go); }
    }
}
