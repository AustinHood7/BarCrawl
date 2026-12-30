using UnityEngine;

/// <summary>
/// What a player bought and has on, as everybody sees it: shoes, back or waist, hat and face. Local on every machine, drawn
/// from the replicated <see cref="NetworkPlayer.Shown"/> after the body is posed. A hat you found goes over one you bought.
/// In first person your own stay out of the way, except in photos and at the machine.
/// </summary>
[DefaultExecutionOrder(212)]
public sealed class GearView : MonoBehaviour
{
    NetworkPlayer _net;
    Animator _body;
    PaintedOutfit _clothes;
    Outfit _on;
    BodyTape.Place _crown, _middle, _eyes, _nose, _waist, _back, _left, _right;
    float _wide = .2f;
    Transform _shoeL, _shoeR, _pack, _hat, _blades, _face;
    float _sole, _spin;
    Light _disco;
    bool _photo;

    public static GearView Attach(NetworkPlayer player)
    {
        var body = player.GetComponentInChildren<Animator>();
        if (body == null || !body.isHuman) return null;
        var view = player.gameObject.AddComponent<GearView>();
        view._net = player;
        view._body = body;
        view._clothes = player.AppearanceTarget as PaintedOutfit;
        return view;
    }

    void OnDestroy() { foreach (var t in new[] { _shoeL, _shoeR, _pack, _hat, _face, _disco != null ? _disco.transform : null }) Drop(t); }
    static void Drop(Transform t) { if (t != null) Destroy(t.gameObject); }
    static Transform Make(Ware w) => WareTable.Get(w).Model is string key ? CrewHouse.Model(key, null) : null;

    /// <summary>Half the width of the foot each shoe was modelled round (gear.py).</summary>
    static float Last(Ware w) => w switch { Ware.Skates => .064f, Ware.Slippers => .076f, Ware.MoonBoots => .080f, _ => 0f };

    /// <summary>Measures again every time: other clothes, another shape.</summary>
    public void Dress(Outfit o)
    {
        BodyTape.Head(_body, out _crown, out _middle, out _wide);
        _eyes = BodyTape.Eyes(_body); _nose = BodyTape.Nose(_body, _wide);
        _waist = BodyTape.Waist(_body); _back = BodyTape.Back(_body);
        _left = BodyTape.Foot(_body, true, Last(o.Feet)); _right = BodyTape.Foot(_body, false, Last(o.Feet));
        if (o.Feet != _on.Feet)
        {
            Drop(_shoeL); Drop(_shoeR);
            _shoeL = Make(o.Feet); _shoeR = Make(o.Feet);
            // Wheels and springs hang below the sole: lift it until they stand on the ground.
            _sole = 0f;
            if (_shoeL != null) foreach (var r in _shoeL.GetComponentsInChildren<Renderer>()) _sole = Mathf.Max(_sole, _shoeL.position.y - r.bounds.min.y);
            if (_clothes != null) _clothes.Shod = _shoeL != null;
        }
        if (o.Back != _on.Back) { Drop(_pack); _pack = Make(o.Back); }
        if (o.Hat != _on.Hat)
        {
            Drop(_hat);
            _hat = Make(o.Hat);
            _blades = o.Hat == Ware.Propeller ? CrewHouse.Model("Interior/Int_GBlades", _hat) : null;
            if (o.Hat == Ware.DiscoBall && _disco == null)
            {
                _disco = new GameObject("Disco light").AddComponent<Light>();
                _disco.type = LightType.Point; _disco.range = 7f; _disco.intensity = 5f; _disco.shadows = LightShadows.None;
            }
        }
        if (o.Face != _on.Face) { Drop(_face); _face = Make(o.Face); }
        _on = o;
    }

    /// <summary>One picture from outside.</summary>
    internal void ForPhoto(bool on) { _photo = on; Pose(); }

    static void Show(Transform t, bool on) { if (t != null && t.gameObject.activeSelf != on) t.gameObject.SetActive(on); }

    void LateUpdate()
    {
        if (_disco != null) { _disco.intensity = 5f * CityPower.Battery; if (CityPower.Dark >= 1f) _disco.intensity = 0f; }
        _spin += (90f + 240f * Vector3.ProjectOnPlane(_net.SyncedVelocity, Vector3.up).magnitude) * Time.deltaTime;
        Pose();
    }

    void Pose()
    {
        var rig = _net.IsOwner ? _net.Controller.CameraRig : null;
        bool seen = _photo || rig == null || !rig.FirstPerson || rig.Showcase || _net.Controller.IsFallen;
        if (_shoeL != null && _left.Ok && _right.Ok)
        {
            bool on = seen || _net.Controller.SlideKicking;
            Show(_shoeL, on); Show(_shoeR, on);
            _left.Hold(_shoeL, Vector3.up * (_sole * _left.Size.y));
            _right.Hold(_shoeR, Vector3.up * (_sole * _right.Size.y));
        }
        if (_pack != null)
        {
            var at = _on.Back == Ware.KegPack ? _back : _waist;
            Show(_pack, seen && at.Ok);
            if (at.Ok) at.Hold(_pack);
        }
        bool hat = seen && _net.Kit.Hat == Loot.None;
        if (_hat != null)
        {
            Show(_hat, hat);
            bool whole = _on.Hat == Ware.DiscoBall;
            var at = whole ? _middle : _crown;
            if (_on.Hat == Ware.Halo) at.Size = Vector3.one * (_wide / .235f);
            else if (whole) at.Size = Vector3.one * (at.Size.z * 1.16f);
            at.Hold(_hat, Vector3.up * (_on.Hat == Ware.Halo ? .012f * Mathf.Sin(Time.time * 2.2f) : whole ? -.045f : -.022f));
            if (whole) _hat.rotation *= Quaternion.Euler(0f, Time.time * 40f, 0f);
            if (_blades != null) _blades.SetLocalPositionAndRotation(Vector3.up * .105f, Quaternion.Euler(0f, _spin, 0f));
        }
        if (_disco != null)
        {
            _disco.enabled = _on.Hat == Ware.DiscoBall && _net.Kit.Hat == Loot.None;
            _disco.transform.position = _middle.Bone.position + Vector3.up * .55f;
            _disco.color = Color.HSVToRGB(Mathf.Repeat(Time.time * .22f, 1f), .65f, 1f);
        }
        if (_face != null)
        {
            var at = _on.Face == Ware.ClownNose ? _nose : _eyes;
            Show(_face, seen && at.Ok && !(hat && _on.Hat == Ware.DiscoBall) && _net.Kit.Hat is not (Loot.StatueHead or Loot.DogHead));
            if (at.Ok) at.Hold(_face);
        }
    }
}
