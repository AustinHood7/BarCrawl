using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Measures a dressed body once, in the pose it was modelled in, so whatever is bought or found sits right on every body
/// without a table per character. All places are in the space of the bone they ride on.
/// </summary>
public static class BodyTape
{
    /// <summary>A spot on the body: ride this bone, stand like this, this many times the size it was modelled for.</summary>
    public struct Place
    {
        public Transform Bone;
        public Vector3 At, Size;
        public Quaternion Turn;
        public readonly bool Ok => Bone != null;
        public readonly void Hold(Transform thing, Vector3 shift = default)
        {
            var turn = Bone.rotation * Turn;
            thing.SetPositionAndRotation(Bone.TransformPoint(At) + turn * shift, turn);
            thing.localScale = Size;
        }
    }

    /// <summary>Vertices that hang on these bones, in the body's own space. <paramref name="toBone"/>: from there to the first bone.</summary>
    static List<Vector3> Cloud(Animator body, IEnumerable<SkinnedMeshRenderer> layers, float share, out Matrix4x4 toBone, params Transform[] bones)
    {
        var points = new List<Vector3>();
        toBone = Matrix4x4.identity;
        foreach (var r in layers)
        {
            var mesh = r != null ? r.sharedMesh : null;
            if (mesh == null || !mesh.isReadable) continue;
            var on = Array.ConvertAll(bones, b => b == null ? -9 : Array.IndexOf(r.bones, b));
            if (on[0] < 0) continue;
            var toBody = body.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
            toBone = mesh.bindposes[on[0]] * toBody.inverse;
            var verts = mesh.vertices;
            var weights = mesh.boneWeights;
            for (int i = 0; i < weights.Length; i++)
            {
                var w = weights[i];
                float sum = 0f;
                foreach (int b in on) sum += (w.boneIndex0 == b ? w.weight0 : 0f) + (w.boneIndex1 == b ? w.weight1 : 0f) + (w.boneIndex2 == b ? w.weight2 : 0f);
                if (sum >= share) points.Add(toBody.MultiplyPoint3x4(verts[i]));
            }
        }
        return points;
    }

    static Bounds Box(List<Vector3> points)
    {
        if (points.Count == 0) return default;
        var b = new Bounds(points[0], Vector3.zero);
        foreach (var p in points) b.Encapsulate(p);
        return b;
    }

    static Place At(Transform bone, Matrix4x4 toBone, Vector3 at, Vector3 size, Vector3? forward = null) => new()
    {
        Bone = bone, At = toBone.MultiplyPoint3x4(at), Size = size,
        Turn = Quaternion.LookRotation(toBone.MultiplyVector(forward ?? Vector3.forward), toBone.MultiplyVector(Vector3.up)),
    };

    static bool IsHair(Renderer r) => r.name.Contains("Hat") || r.name.Contains("Hair") || r.name.StartsWith(FirstPersonBody.ArmsPrefix);

    /// <summary>
    /// The head with the hair it has right now, so ask again after a haircut. Crown: on top, sized for hats modelled for a
    /// head .235 across, longer than wide where the head is. Middle: for whole heads (modelled .27). Wide: the bare face.
    /// </summary>
    public static void Head(Animator body, out Place crown, out Place middle, out float wide)
    {
        var head = body.GetBoneTransform(HumanBodyBones.Head);
        var all = body.GetComponentsInChildren<SkinnedMeshRenderer>();
        var points = Cloud(body, Array.FindAll(all, r => !IsHair(r)), .9f, out var toBone, head);
        if (points.Count == 0)
        {
            wide = .2f;
            var upright = Quaternion.Inverse(head.rotation) * body.transform.rotation;
            crown = new Place { Bone = head, At = head.InverseTransformPoint(head.position + Vector3.up * .22f), Turn = upright, Size = Vector3.one };
            middle = new Place { Bone = head, At = head.InverseTransformPoint(head.position + Vector3.up * .1f), Turn = upright, Size = Vector3.one };
            return;
        }
        var face = Box(points);
        wide = body.TryGetComponent(out FixedOutfit whole) ? whole.Face : Mathf.Min(face.size.x, face.size.z);
        points.AddRange(Cloud(body, Array.FindAll(all, r => r.name == "Hairstyle"), .9f, out _, head));
        // What a hat goes over: the upper half, without nose and chin.
        float top = Box(points).max.y;
        points.RemoveAll(p => p.y < top - .55f * face.size.y);
        var skull = Box(points);
        float x = skull.size.x / .235f, z = skull.size.z / .235f;
        crown = At(head, toBone, new Vector3(skull.center.x, top, skull.center.z), new Vector3(x, (x + z) * .5f, z) * 1.02f);
        // A whole head has to swallow the lot, nose included.
        float back = Mathf.Min(skull.min.z, face.min.z), deep = face.max.z - back;
        middle = At(head, toBone, new Vector3(face.center.x, top - wide * .62f, (face.max.z + back) * .5f), new Vector3(x * .235f / .27f, x * .235f / .27f, Mathf.Max(x * .235f, deep) / .27f));
    }

    /// <summary>One piece of clothing. A body that comes in one piece answers with all of itself.</summary>
    static SkinnedMeshRenderer Layer(Animator body, string name) =>
        Array.Find(body.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name == name) is { } piece ? piece
        : body.TryGetComponent(out FixedOutfit whole) ? whole.Body : null;

    /// <summary>Both eyes in one box, in the body's own space. Painted eyes have no mesh: the body says where they are.</summary>
    static bool Lids(Animator body, Transform head, out Bounds box, out Matrix4x4 toBone)
    {
        if (body.TryGetComponent(out FixedOutfit whole))
        {
            box = default; toBone = Matrix4x4.identity;
            var r = whole.Body;
            int bone = r != null && r.sharedMesh != null ? Array.IndexOf(r.bones, head) : -1;
            if (bone < 0) return false;
            toBone = r.sharedMesh.bindposes[bone] * (body.transform.worldToLocalMatrix * r.transform.localToWorldMatrix).inverse;
            var e = whole.Eyes;
            box = new Bounds(toBone.inverse.MultiplyPoint3x4(Vector3.zero) + new Vector3(0f, e.x, e.y - .005f), new Vector3(e.z, e.w, .01f));
            return true;
        }
        var points = Cloud(body, new[] { Array.Find(body.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name == "Eyelids") }, .5f, out toBone, head);
        box = Box(points);
        return points.Count > 0;
    }

    /// <summary>Between the eyes, sized by how far apart they are (modelled .12 from corner to corner).</summary>
    public static Place Eyes(Animator body)
    {
        var head = body.GetBoneTransform(HumanBodyBones.Head);
        if (!Lids(body, head, out var box, out var toBone)) return default;
        return At(head, toBone, new Vector3(box.center.x, box.center.y, box.max.z), Vector3.one * (box.size.x / .12f));
    }

    /// <summary>The tip of the nose: whatever sticks out furthest between eyes and chin.</summary>
    public static Place Nose(Animator body, float wide)
    {
        var head = body.GetBoneTransform(HumanBodyBones.Head);
        Lids(body, head, out var lids, out _);
        var skin = Array.FindAll(body.GetComponentsInChildren<SkinnedMeshRenderer>(), r => !IsHair(r) && r.name is not ("Eyelids" or "Glasses" or "Collar" or "Jacket"));
        var tip = new Vector3(0f, 0f, float.MinValue);
        var face = Cloud(body, skin, .5f, out var toBone, head);
        foreach (var p in face)
            if (p.z > tip.z && Mathf.Abs(p.x - lids.center.x) < .035f && p.y < lids.min.y && p.y > lids.min.y - wide * .3f) tip = p;
        return tip.z == float.MinValue ? default : At(head, toBone, tip, Vector3.one * (wide / .235f));
    }

    /// <summary>Round the middle, over the clothes (modelled .19 to the sides and .15 deep).</summary>
    public static Place Waist(Animator body)
    {
        var hips = body.GetBoneTransform(HumanBodyBones.Hips);
        var legs = Layer(body, "Legwear"); var jacket = Layer(body, "Jacket");
        var points = Cloud(body, legs == jacket ? new[] { legs } : new[] { legs, jacket }, .6f, out var toBone, hips, body.GetBoneTransform(HumanBodyBones.Spine));
        if (points.Count == 0) return default;
        float y = toBone.inverse.MultiplyPoint3x4(Vector3.zero).y + .055f;
        points.RemoveAll(p => Mathf.Abs(p.y - y) > .045f);
        var box = Box(points);
        if (points.Count < 6) return default;
        return At(hips, toBone, new Vector3(box.center.x, y, box.center.z), new Vector3(box.extents.x / .19f, (box.extents.x / .19f + 1f) * .5f, box.extents.z / .15f) * 1.03f);
    }

    /// <summary>Between the shoulder blades.</summary>
    public static Place Back(Animator body)
    {
        var chest = body.GetBoneTransform(HumanBodyBones.UpperChest);
        if (chest == null) chest = body.GetBoneTransform(HumanBodyBones.Chest);
        if (chest == null) chest = body.GetBoneTransform(HumanBodyBones.Spine);
        var points = Cloud(body, new[] { Layer(body, "Jacket") }, .5f, out var toBone, chest, body.GetBoneTransform(HumanBodyBones.Chest), body.GetBoneTransform(HumanBodyBones.Spine));
        if (points.Count == 0) return default;
        // Below the bone: the straps go over the shoulders, not round the neck. As deep as the chest is.
        float y = toBone.inverse.MultiplyPoint3x4(Vector3.zero).y - .09f, back = float.MaxValue, front = float.MinValue;
        foreach (var p in points) if (Mathf.Abs(p.y - y) < .12f && Mathf.Abs(p.x) < .13f) { back = Mathf.Min(back, p.z); front = Mathf.Max(front, p.z); }
        return back == float.MaxValue ? default : At(chest, toBone, new Vector3(0f, y, back), new Vector3(1f, 1f, Mathf.Max(.8f, (front - back + .012f) / .21f)));
    }

    /// <summary>
    /// Under the sole, pointing where the shoe points, sized by its length (modelled .30). <paramref name="last"/>: half the
    /// width of the foot the new shoe was modelled round. A body that can't take its own shoes off gets it wide enough to go over them.
    /// </summary>
    public static Place Foot(Animator body, bool left, float last = 0f)
    {
        var foot = body.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
        var toes = body.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
        var points = Cloud(body, new[] { Layer(body, "Shoes") }, .5f, out var toBone, foot, toes);
        if (points.Count == 0) return default;
        var box = Box(points);
        // The heel is behind the ankle, the toe ahead of it: the way from the ankle to the furthest point in front.
        Vector3 ankle = toBone.inverse.MultiplyPoint3x4(Vector3.zero), tip = ankle;
        foreach (var p in points) if (p.z > tip.z) tip = p;
        var way = Vector3.ProjectOnPlane(tip - ankle, Vector3.up).normalized;
        float from = float.MaxValue, to = float.MinValue;
        foreach (var p in points) { float d = Vector3.Dot(p - ankle, way); from = Mathf.Min(from, d); to = Mathf.Max(to, d); }
        var middle = ankle + way * ((from + to) * .5f);
        var size = Vector3.one * ((to - from) / .30f * 1.04f);
        if (last > 0f && body.TryGetComponent(out FixedOutfit _))
        {
            var across = Vector3.Cross(Vector3.up, way);
            float near = float.MaxValue, far = float.MinValue;
            foreach (var p in points) { float d = Vector3.Dot(p - ankle, across); near = Mathf.Min(near, d); far = Mathf.Max(far, d); }
            middle += across * ((near + far) * .5f);
            size.z *= 1.06f;
            size.x = Mathf.Max(size.x, (far - near + .016f) * .5f / last);
            size.y = (size.x + size.z) * .5f;
        }
        return At(foot, toBone, new Vector3(middle.x, box.min.y, middle.z), size, way);
    }
}
