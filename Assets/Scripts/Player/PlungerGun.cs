using UnityEngine;

/// <summary>
/// The plunger gun as you see it: slung on the back, in the right hand while it fires, and the plunger going out on its rope
/// and coming back with whatever it caught. Local on every machine, driven by <see cref="NetworkPlayer.PlungerAim"/> and the
/// shot everybody hears about. Runs after the arms are posed. The local player in first person only sees it while it's up.
/// </summary>
[DefaultExecutionOrder(210)]
public sealed class PlungerGun : MonoBehaviour
{
    const float Out = .13f, Hang = .42f, Back = .24f;
    NetworkPlayer _net;
    Transform _gun, _head, _hand, _chest, _target;
    LineRenderer _rope;
    static Material _ropeMat;
    Vector3 _end;
    float _fired = -9f;
    bool _popped;
    NetworkPlayer.Stuck _what;

    public static PlungerGun Attach(NetworkPlayer player)
    {
        var view = player.gameObject.AddComponent<PlungerGun>();
        view._net = player;
        var body = player.GetComponentInChildren<Animator>();
        if (body != null && body.isHuman) { view._hand = body.GetBoneTransform(HumanBodyBones.RightHand); view._chest = body.GetBoneTransform(HumanBodyBones.UpperChest); if (view._chest == null) view._chest = body.GetBoneTransform(HumanBodyBones.Spine); }
        view._gun = CrewHouse.Model("Interior/Int_HPlungerGun", null);
        view._head = CrewHouse.Model("Interior/Int_HPlungerHead", null);
        view._rope = view._head.gameObject.AddComponent<LineRenderer>();
        if (_ropeMat == null) _ropeMat = PaintedLook.Make("Plunger rope", new Color(.86f, .74f, .5f), .1f);
        view._rope.sharedMaterial = _ropeMat;
        view._rope.widthMultiplier = .022f;
        view._rope.positionCount = 12;
        view._rope.useWorldSpace = true;
        view._rope.enabled = false;
        return view;
    }

    void OnDestroy()
    {
        if (_gun != null) Destroy(_gun.gameObject);
        if (_head != null) Destroy(_head.gameObject);
    }

    public void Fire(Vector3 end, NetworkPlayer.Stuck what, Transform target)
    {
        _end = end; _what = what; _target = target;
        _fired = Time.time;
        _popped = false;
    }

    void LateUpdate()
    {
        bool up = _net.PlungerAim.HasValue && Time.time - _fired < 1f, own = _net.CarriesPlunger;
        var rig = _net.IsOwner ? _net.Controller.CameraRig : null;
        bool eyes = rig != null && rig.FirstPerson && !_net.Controller.IsFallen;
        bool show = (own || up) && (up || !eyes) && _hand != null && _chest != null;
        if (_gun.gameObject.activeSelf != show) _gun.gameObject.SetActive(show);
        if (_head.gameObject.activeSelf != show) _head.gameObject.SetActive(show);
        if (!show) return;

        if (up)
        {
            Vector3 aim = _net.PlungerAim.Value - _hand.position;
            if (aim.sqrMagnitude < .04f) aim = _net.transform.forward;
            float kick = Mathf.Exp(-(Time.time - _fired) * 14f);
            var turn = Quaternion.LookRotation(aim) * Quaternion.Euler(-16f * kick, 0f, 0f);
            _gun.SetPositionAndRotation(_hand.position + turn * new Vector3(0f, -.005f, .07f - .07f * kick), turn);
        }
        else
        {
            // Across the back, muzzle up over the left shoulder.
            var t = _net.transform;
            _gun.SetPositionAndRotation(_chest.position - t.forward * .2f - t.up * .04f, t.rotation * Quaternion.Euler(-58f, -90f, 90f));
        }

        Vector3 muzzle = _gun.TransformPoint(new Vector3(0f, .05f, .43f));
        float age = Time.time - _fired;
        bool flying = age < Out + Hang + Back;
        _rope.enabled = flying;
        if (!flying) { _head.SetPositionAndRotation(muzzle, _gun.rotation); return; }

        if (_target != null && age > Out) _end = _target.position;
        float reach = age < Out ? age / Out : age < Out + Hang ? 1f : 1f - (age - Out - Hang) / Back;
        if (age >= Out && !_popped)
        {
            _popped = true;
            if (_what != NetworkPlayer.Stuck.Nothing) CombatFX.Hit(transform, _end, .5f, false, true);
        }
        Vector3 at = Vector3.Lerp(muzzle, _end, reach), way = _end - muzzle;
        if (way.sqrMagnitude < .01f) way = _gun.forward;
        _head.SetPositionAndRotation(at - way.normalized * .12f, Quaternion.LookRotation(way));
        // Tight going out, slack once it has let go.
        Vector3 tail = _head.TransformPoint(new Vector3(0f, 0f, -.33f));
        float sag = age < Out + Hang ? .04f : .3f, wave = Mathf.Exp(-age * 5f) * .22f;
        for (int i = 0; i < _rope.positionCount; i++)
        {
            float k = i / (_rope.positionCount - 1f), belly = Mathf.Sin(k * Mathf.PI);
            _rope.SetPosition(i, Vector3.Lerp(muzzle, tail, k) + Vector3.down * (sag * belly) + _gun.right * (wave * belly * Mathf.Sin(k * 14f - age * 40f)));
        }
    }
}
