using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where a monster has walked while it had somebody by the arm, on this machine. A limp body pulled straight at the
/// hand catches on every corner the monster went round; pulled along this it comes round after it. Local, never synced.
/// </summary>
public sealed class TowTrail
{
    readonly List<Vector3> _trail = new();   // on the ground, oldest first
    static readonly RaycastHit[] Hits = new RaycastHit[12];

    public void Clear() => _trail.Clear();

    public void Add(Vector3 ground)
    {
        if (_trail.Count > 0 && (_trail[^1] - ground).sqrMagnitude < .09f) return;
        if (_trail.Count >= 40) _trail.RemoveAt(0);
        _trail.Add(ground);
    }

    /// <summary>Where to pull a limb lying at <paramref name="from"/>: the hand if nothing stands between, else the last place walked that it can reach.</summary>
    public Vector3 Point(Vector3 from, Vector3 hand, Transform self)
    {
        float floor = _trail.Count > 0 ? _trail[^1].y : hand.y - .6f;
        from.y = Mathf.Max(from.y, floor + .3f);
        if (Open(from, hand, self)) return hand;
        for (int i = _trail.Count - 1; i >= 0; i--)
        {
            Vector3 at = _trail[i] + Vector3.up * .6f;
            if (Open(from, at, self)) return at;
        }
        return _trail.Count > 0 ? _trail[0] + Vector3.up * .6f : hand;
    }

    // Only what stands still counts: people, loose props and the monster itself don't hold a body back for long.
    static bool Open(Vector3 from, Vector3 to, Transform self)
    {
        Vector3 way = to - from;
        float far = way.magnitude;
        if (far < .05f) return true;
        int n = Physics.SphereCastNonAlloc(from, .1f, way / far, Hits, far, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Hits[i].collider;
            if (Hits[i].distance <= 0f || c.attachedRigidbody != null || self != null && c.transform.IsChildOf(self)) continue;
            if (Hits[i].normal.y > .7f) continue;   // the ground it lies on
            return false;
        }
        return true;
    }
}
