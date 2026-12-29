using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// The statue and its plinth on this machine. It takes a new place only while the local player isn't looking, so nobody
/// ever sees it move, whatever the network does. Local, rebuilt from <see cref="NightManager.Hunter"/>.
/// </summary>
public sealed class HunterView : MonoBehaviour
{
    readonly Transform[] _poses = new Transform[3];
    Transform _statue;
    float _scraped, _beat;
    bool _placed;

    public HunterMode Mode { get; private set; }
    public Vector3 Position => _statue.position;
    public byte Pose { get; private set; }
    /// <summary>Low behind it, where a wrist would be.</summary>
    public Vector3 Hand => _statue.TransformPoint(new Vector3(.28f, .85f, -.45f));

    public static HunterView Build(NightManager.HunterState s, Transform parent)
    {
        var view = new GameObject("Statue").AddComponent<HunterView>();
        view.transform.SetParent(parent, false);
        var plinth = CrewHouse.Model("Interior/Int_VPlinth", view.transform);
        plinth.SetPositionAndRotation(s.Plinth, Quaternion.Euler(0f, s.PlinthYaw, 0f));
        var box = plinth.gameObject.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, NightManager.PlinthHeight * .5f, 0f); box.size = new Vector3(1.6f, NightManager.PlinthHeight, 1.6f);
        var hole = plinth.gameObject.AddComponent<NavMeshObstacle>();   // paths go round it from now on
        hole.shape = NavMeshObstacleShape.Box; hole.center = box.center; hole.size = new Vector3(1.9f, 1.2f, 1.9f); hole.carving = true;
        view._statue = new GameObject("Founder").transform;
        view._statue.SetParent(view.transform, false);
        for (int i = 0; i < 3; i++) view._poses[i] = CrewHouse.Model("Interior/Int_VStatue" + i, view._statue);
        var body = view._statue.gameObject.AddComponent<CapsuleCollider>();
        body.center = new Vector3(0f, 1.05f, 0f); body.height = 2.1f; body.radius = .3f;
        var rb = view._statue.gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        return view;
    }

    public void Show(NightManager.HunterState s, NetworkPlayer me)
    {
        Mode = s.Mode;
        if (!_placed || me == null || !me.SeesHunterNow)
        {
            float moved = (_statue.position - s.Position).magnitude;
            if (moved > .001f || !_placed) _statue.SetPositionAndRotation(s.Position, Quaternion.Euler(0f, s.Yaw, 0f));
            else _statue.rotation = Quaternion.Euler(0f, s.Yaw, 0f);
            Pose = s.Pose;
            for (int i = 0; i < 3; i++) if (_poses[i].gameObject.activeSelf != (i == s.Pose)) _poses[i].gameObject.SetActive(i == s.Pose);
            // Stone on stone. You hear it before you know where it is.
            if (_placed && s.Mode >= HunterMode.Loose && moved > .005f && Time.time > _scraped)
            {
                _scraped = Time.time + .42f;
                CombatFX.Scrape(s.Position);
            }
            _placed = true;
        }
        if (me == null || s.Mode < HunterMode.Loose || me.KnockedOut || me.Disguised) return;
        float far = (me.transform.position - _statue.position).magnitude;
        if (far > 16f || Time.time < _beat || NightManager.Instance.IsHome(me.OwnerClientId)) return;
        _beat = Time.time + Mathf.Lerp(.5f, 1.2f, far / 16f);
        CombatFX.Heartbeat(Camera.main != null ? Camera.main.transform.position : me.transform.position, Mathf.Lerp(.75f, .15f, far / 16f));
    }
}
