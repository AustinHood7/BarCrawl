using UnityEngine;

/// <summary>
/// The things you found, as everybody sees them: camera round your neck (up in your hand while it flashes), leash on your
/// hip and its line to whoever is on it, and whatever sits on your head. Local on every machine, drawn from the replicated
/// <see cref="NetworkPlayer.Kit"/> after the body is posed. In first person your own only show while they're in use.
/// </summary>
[DefaultExecutionOrder(211)]
public sealed class KitView : MonoBehaviour
{
    NetworkPlayer _net;
    Transform _hand, _chest, _hips, _head, _camera, _leash, _collar, _hat, _tool;
    Loot _held, _used;
    float _usedAt = -9f, _usedFor = 1f;
    Vector3 _usedAim = Vector3.forward;
    Light _sign;
    Loot _worn;
    LineRenderer _line;
    Light _bulb;
    float _flashed = -9f;
    static Material _lineMat;
    // The head as it was modelled, in its bone's space.
    Vector3 _crown, _middle;
    Quaternion _upright = Quaternion.identity;
    float _wide = .2f;

    public static KitView Attach(NetworkPlayer player)
    {
        var view = player.gameObject.AddComponent<KitView>();
        view._net = player;
        var body = player.GetComponentInChildren<Animator>();
        if (body != null && body.isHuman)
        {
            view._hand = body.GetBoneTransform(HumanBodyBones.RightHand);
            view._hips = body.GetBoneTransform(HumanBodyBones.Hips);
            view._head = body.GetBoneTransform(HumanBodyBones.Head);
            view._chest = body.GetBoneTransform(HumanBodyBones.UpperChest);
            if (view._chest == null) view._chest = body.GetBoneTransform(HumanBodyBones.Chest);
            if (view._chest == null) view._chest = body.GetBoneTransform(HumanBodyBones.Spine);
            view._body = body;
            view.Measure();
        }
        view._bulb = new GameObject("Flash").AddComponent<Light>();
        view._bulb.type = LightType.Spot; view._bulb.spotAngle = 95f; view._bulb.innerSpotAngle = 60f; view._bulb.range = 22f; view._bulb.color = new Color(.95f, .97f, 1f); view._bulb.shadows = LightShadows.None;
        view._bulb.enabled = false;
        return view;
    }

    void OnDestroy()
    {
        foreach (var t in new[] { _camera, _leash, _collar, _hat, _tool, _sign != null ? _sign.transform : null, _fire != null ? _fire.transform : null, _mask, _bulb != null ? _bulb.transform : null, _line != null ? _line.transform : null }) if (t != null) Destroy(t.gameObject);
    }

    Animator _body;
    Vector3 _hatSize = Vector3.one, _headSize = Vector3.one;
    void Measure()
    {
        BodyTape.Head(_body, out var crown, out var middle, out _wide);
        _crown = crown.At; _middle = middle.At; _upright = crown.Turn; _hatSize = crown.Size; _headSize = middle.Size;
    }

    public void Flash(Vector3 at, Vector3 aim)
    {
        _flashed = Time.time;
        _bulb.transform.SetPositionAndRotation(at, Quaternion.LookRotation(aim));
    }

    /// <summary>One of the tools of NetworkPlayer.Finds.cs went off.</summary>
    public void Use(Loot item, Vector3 aim, float seconds) { _used = item; _usedAim = aim; _usedAt = Time.time; _usedFor = seconds; }

    // Whistle, finger, horn, extinguisher: up in the hand while it goes off, on you where it fits the rest of the time.
    void PoseTool(Loot item, bool eyes, Transform root)
    {
        float age = Time.time - _usedAt;
        bool up = age < _usedFor && _used != Loot.None;
        if (up) item = _used;
        if (item is not (Loot.Whistle or Loot.Finger or Loot.Horn or Loot.Extinguisher) && !LootTable.Spent(item)) item = Loot.None;
        if (item != _held)
        {
            if (_tool != null) Destroy(_tool.gameObject);
            _held = item;
            _tool = item == Loot.None ? null : GoodModels.Find(item, null);
        }
        if (_tool == null) return;
        if (item == Loot.Torch) { PoseTorch(eyes, root); return; }
        Show(_tool, up || !eyes);
        if (up)
        {
            float k = age / _usedFor;
            var aim = Quaternion.LookRotation(_usedAim);
            switch (item)
            {
                case Loot.Finger:   // from over the right shoulder, flat across, and out the other side
                    float swing = Mathf.Lerp(75f, -65f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k * 2.6f)));
                    _tool.SetPositionAndRotation(_hand.position, aim * Quaternion.Euler(0f, swing, 0f) * Quaternion.Euler(0f, 0f, -80f));
                    break;
                case Loot.GlowSticks: case Loot.Firecrackers: case Loot.Spray: case Loot.Flare: _tool.SetPositionAndRotation(_hand.position, root.rotation); break;
                case Loot.Extinguisher: _tool.SetPositionAndRotation(_hand.position + Random.insideUnitSphere * .008f, aim); break;
                case Loot.Horn: _tool.SetPositionAndRotation(_hand.position + Random.insideUnitSphere * .010f, aim); break;
                default: _tool.SetPositionAndRotation(eyes ? _hand.position : _head.TransformPoint(_middle) + root.forward * (_wide * .62f) - root.up * (_wide * .28f), root.rotation * Quaternion.Euler(0f, 180f, 0f)); break;
            }
            return;
        }
        switch (item)
        {
            case Loot.Finger: _tool.SetPositionAndRotation(_hand.position, _hand.rotation * Quaternion.Inverse(_hand.rotation) * Quaternion.LookRotation(root.forward * .35f - root.up, root.forward)); break;
            case Loot.Extinguisher: _tool.SetPositionAndRotation(_chest.position - root.forward * .24f + root.up * .22f, root.rotation * Quaternion.Euler(0f, 180f, 8f)); break;
            case Loot.GlowSticks: case Loot.Firecrackers: case Loot.Spray: case Loot.Flare: _tool.SetPositionAndRotation(_hips.position + root.right * .20f - root.up * .08f, root.rotation * Quaternion.Euler(0f, 90f, 6f)); break;
            case Loot.Horn: _tool.SetPositionAndRotation(_hips.position + root.right * .21f + root.up * .06f, root.rotation * Quaternion.Euler(0f, 0f, -8f)); break;
            default: _tool.SetPositionAndRotation(_chest.position + root.forward * .19f - root.up * .02f, root.rotation); break;
        }
    }

    // Held up in front of you, lit as long as you're on your feet. Needs no electricity.
    void PoseTorch(bool eyes, Transform root)
    {
        bool lit = _net.TorchLit;
        Show(_tool, true);
        var cam = eyes ? Camera.main : null;
        if (cam != null) _tool.SetPositionAndRotation(cam.transform.position + cam.transform.forward * .62f + cam.transform.right * .34f - cam.transform.up * .46f, Quaternion.LookRotation(Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up) + Vector3.up * .001f) * Quaternion.Euler(6f, 0f, -7f));
        else _tool.SetPositionAndRotation(_hand.position - root.up * .08f, root.rotation * Quaternion.Euler(8f, 0f, -6f));
        if (_fire == null)
        {
            _fire = new GameObject("Torch light").AddComponent<Light>();
            _fire.type = LightType.Point; _fire.color = new Color(1f, .58f, .22f); _fire.range = 8.5f; _fire.shadows = LightShadows.None;
        }
        float flicker = .8f + .4f * Mathf.PerlinNoise(Time.time * 7f, _net.OwnerClientId);
        var flame = _tool.Find("Flame");
        if (flame != null) { flame.localScale = new Vector3(.085f, .15f * flicker, .085f); if (flame.gameObject.activeSelf != lit) flame.gameObject.SetActive(lit); }
        _fire.enabled = lit;
        _fire.intensity = 4.5f * flicker;
        _fire.transform.position = _tool.TransformPoint(new Vector3(0f, .55f, 0f)) + root.forward * .15f;
    }
    Light _fire;
    Transform _mask;

    /// <summary>One picture from outside: what's on your head belongs in it.</summary>
    internal void ForPhoto(bool on) { if (_hat != null) { if (on) PoseHat(_net.transform); Show(_hat, on || !Eyes); } }
    bool Eyes { get { var rig = _net.IsOwner ? _net.Controller.CameraRig : null; return rig != null && rig.FirstPerson && !_net.Controller.IsFallen; } }

    static void Show(Transform t, bool on) { if (t != null && t.gameObject.activeSelf != on) t.gameObject.SetActive(on); }

    void LateUpdate()
    {
        float age = Time.time - _flashed;
        _bulb.enabled = age < .22f;
        if (_bulb.enabled) _bulb.intensity = 420f * Mathf.Exp(-age * 16f);

        var kit = _net.Kit;
        var rig = _net.IsOwner ? _net.Controller.CameraRig : null;
        bool eyes = rig != null && rig.FirstPerson && !_net.Controller.IsFallen, up = kit.Hand == Loot.Camera && _net.PlungerAim.HasValue && age < 1f;
        if (_hand == null || _chest == null) return;

        bool camera = kit.Has(Loot.Camera) && (up || !eyes);
        if (camera && _camera == null) _camera = CrewHouse.Model("Interior/Int_VCamera", null);
        Show(_camera, camera);
        var root = _net.transform;
        if (camera)
        {
            if (up)
            {
                Vector3 aim = _net.PlungerAim.Value - _hand.position;
                _camera.SetPositionAndRotation(_hand.position + aim.normalized * .06f, Quaternion.LookRotation(aim));
            }
            else _camera.SetPositionAndRotation(_chest.position + _chest.rotation * Quaternion.Inverse(_chest.rotation) * (root.forward * .17f - root.up * .12f), root.rotation * Quaternion.Euler(12f, 0f, 0f));
        }

        PoseTool(kit.Hand, eyes, root);
        if (kit.Hand != Loot.Torch && _fire != null) _fire.enabled = false;
        bool mask = _net.Has(BarGood.Mask) && _head != null;
        if (mask && _mask == null) _mask = GoodModels.Mask(null, false);
        Show(_mask, mask && !eyes);
        if (mask) { _mask.SetPositionAndRotation(_head.TransformPoint(_middle), _head.rotation * _upright); _mask.localScale = Vector3.one * (_wide / .2f); }

        var friend = _net.Leashed;
        var limp = _net.Kit.Hand == Loot.Leash && friend == null ? _net.DragVictim : null;
        bool line = friend != null || limp != null, leash = kit.Has(Loot.Leash) && (line || !eyes);
        if (leash && _leash == null) _leash = CrewHouse.Model("Interior/Int_VLeash", null);
        Show(_leash, leash);
        if (leash)
        {
            if (line) _leash.SetPositionAndRotation(_hand.position, _hand.rotation);
            else _leash.SetPositionAndRotation(_hips.position - root.right * .19f + root.up * .02f, root.rotation * Quaternion.Euler(0f, 90f, 0f));
        }
        if (line && _line == null)
        {
            _line = new GameObject("Leash line").AddComponent<LineRenderer>();
            if (_lineMat == null) _lineMat = PaintedLook.Make("Leash", new Color(.80f, .13f, .12f), .3f);
            _line.sharedMaterial = _lineMat; _line.widthMultiplier = .024f; _line.positionCount = 10; _line.useWorldSpace = true;
            _collar = CrewHouse.Model("Interior/Int_VCollar", null);
        }
        if (_line != null) _line.enabled = line;
        Show(_collar, friend != null);
        if (line)
        {
            Vector3 to;
            if (friend != null)
            {
                var neck = friend.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Neck);
                to = neck != null ? neck.position : friend.transform.position + Vector3.up * .45f;
                _collar.SetPositionAndRotation(to, friend.transform.rotation);
            }
            else to = _net.DragPoint ?? limp.transform.position;
            float slack = Mathf.Max(0f, 4f - (to - _hand.position).magnitude) * .22f;
            for (int i = 0; i < _line.positionCount; i++)
            {
                float k = i / (_line.positionCount - 1f);
                _line.SetPosition(i, Vector3.Lerp(_hand.position, to, k) + Vector3.down * (slack * Mathf.Sin(k * Mathf.PI)));
            }
        }

        if (_worn != kit.Hat)
        {
            _worn = kit.Hat;
            Measure();   // the hair just changed
            if (_hat != null) Destroy(_hat.gameObject);
            _hat = _worn != Loot.None ? CrewHouse.Model(LootTable.Get(_worn).Model, null) : null;
        }
        bool sign = _worn == Loot.TaxiSign;
        if (sign && _sign == null)
        {
            _sign = new GameObject("Taxi light").AddComponent<Light>();
            _sign.type = LightType.Point; _sign.color = new Color(1f, .78f, .32f); _sign.range = 11f; _sign.intensity = 9f; _sign.shadows = LightShadows.None;
        }
        if (_sign != null) { _sign.enabled = sign && CityPower.Dark < 1f; _sign.intensity = 9f * CityPower.Battery; _sign.transform.position = _head.TransformPoint(_crown) + Vector3.up * .45f + root.forward * .35f; }
        if (_hat == null) return;
        Show(_hat, !eyes);
        PoseHat(root);
    }

    void PoseHat(Transform root)
    {
        bool whole = _worn is Loot.StatueHead or Loot.DogHead;
        var turn = _head.rotation * _upright;
        _hat.SetPositionAndRotation(_head.TransformPoint(whole ? _middle : _crown) + turn * Vector3.up * (whole ? 0f : _worn is Loot.Beret or Loot.Pot ? .018f : -.004f), turn);
        _hat.localScale = whole ? _headSize : _hatSize * (_worn == Loot.Beret ? 1.12f : 1f);
    }
}
