using UnityEngine;

// Reuses the same pursuit and attack timeline as bare fists. The host chooses
// a prop but leaves it free until the reaching hand actually arrives.
public partial class PedestrianBody
{
    GrabbableProp _candidate, _weapon;
    Vector3 _pickupPoint;
    float _seekUntil, _nextSearch, _bend;
    int _swingIndex;
    Transform _weaponHand;
    internal bool Armed => _weapon != null && _weapon.IsSpawned && !_weapon.Broken && _weapon.NpcHolder == Id;
    bool SeekingWeapon => Current == State.Confront && !Armed && Time.time < _seekUntil;
    NpcWeaponStats WeaponStats => NpcWeaponStats.For(Armed ? _weapon.WeaponKind : NpcWeapon.None);
    // Both directions animate the right hand. Commit one swing at a time since
    // the weapon can break on contact.
    internal GuardDirection NextWeaponSide() =>
        (_swingIndex++ & 1) == 0 ? GuardDirection.High : GuardDirection.Left;

    internal void DropWeapon() => ReleaseWeapon();
    void ReleaseWeapon()
    {
        if (Armed && Host) _weapon.DropFromNpc();
        _weapon = _candidate = null;
        _seekUntil = _bend = 0f;
    }

    /// <summary>Host: he came with it.</summary>
    internal void Hand(GrabbableProp prop) { if (prop != null && prop.GiveTo(Id)) _weapon = prop; }

    void UpdateEquipment()
    {
        if (Combat == null) return;
        if (!Fighting && _weapon == null && _candidate == null && _bend <= 0f) return;
        bool holding = Combat.Profile.carries && Current == State.Scenery;
        if (Host && (!Combat.Engaged && !holding || Current == State.Down || Current == State.GettingUp))
        {
            if (Armed || _candidate != null) ReleaseWeapon();
            return;
        }
        if (_weapon != null && !Armed) _weapon = null;
        if (holding) return;
        if (Current != State.Confront || Armed)
        {
            _candidate = null;
            _seekUntil = 0f;
            _bend = Mathf.MoveTowards(_bend, 0f, Time.deltaTime * 4f);
            if (_bend > 0f && !Hurt) _ik?.ReachDown(_pickupPoint, _bend);
            return;
        }
        if (!Host || SeekingWeapon || Time.time < _nextSearch || Combat.Profile.allowedWeapons == NpcWeapon.None) return;
        _nextSearch = Time.time + 0.65f;
        _candidate = null;
        float nearest = float.PositiveInfinity;
        foreach (var prop in GrabbableProp.All)
        {
            if (prop == null || !prop.IsSpawned) continue;
            float distance = (prop.transform.position - transform.position).magnitude;
            if (distance >= nearest || !Available(prop, distance)) continue;
            nearest = distance;
            _candidate = prop;
        }
        if (_candidate == null) return;
        _bend = 0f;
        _nextSearch = Time.time + 2.6f;
        PedestrianNet.Instance.SendCombatAction(this, PedReaction.SeekWeapon, _target, _candidate.transform.position);
    }

    bool Available(GrabbableProp prop, float distance)
    {
        if (!Combat.Profile.CanPickUp(prop.WeaponKind, distance, prop.IsHeld, prop.Broken) ||
            prop.Body.linearVelocity.sqrMagnitude > 4f) return false;
        Vector3 at = prop.transform.position;
        if (Mathf.Abs(at.y - transform.position.y) > 1.05f) return false;
        return !Physics.Linecast(transform.position + Vector3.up, at + Vector3.up * 0.08f,
            out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
            hit.rigidbody == prop.Body;
    }

    internal bool CanReachWeapon(GrabbableProp prop)
    {
        float d = Vector3.Distance(transform.position, prop.transform.position);
        return Combat != null && Combat.Engaged && SeekingWeapon && prop == _candidate &&
            d <= 1.15f && Available(prop, d);
    }

    bool SeekWeapon(float dt)
    {
        if (!SeekingWeapon) return false;
        if (Host && (_candidate == null || !_candidate.IsSpawned || _candidate.IsHeld || _candidate.Broken ||
            (_candidate.transform.position - _pickupPoint).sqrMagnitude > 0.16f))
        {
            CancelSearch();
            return false;
        }
        Vector3 delta = Flat(_pickupPoint - transform.position);
        _ik?.Look(_pickupPoint);
        if (delta.magnitude > 0.65f)
        {
            MoveFlat(delta, Combat.Profile.chaseSpeed, dt);
            return true;
        }
        Face(delta, dt, 15f);
        SetSpeed(0f);
        _bend = Mathf.MoveTowards(_bend, 1f, dt / 0.32f);
        _ik?.ReachDown(_pickupPoint, _bend);
        if (Host && _bend >= 1f)
        {
            if (_candidate.TryEquip(this))
            {
                _weapon = _candidate;
                _seekUntil = 0f;
                Combat.Rest(Time.time);
            }
            else CancelSearch();
        }
        return true;
    }

    void CancelSearch()
    {
        _candidate = null;
        _seekUntil = _bend = 0f;
        PedestrianNet.Instance.SendCombatAction(this, PedReaction.Pursue, _target, _source);
    }

    int _comboHits;
    void Strike(NetworkPlayer victim, Vector3 direction)
    {
        var stats = WeaponStats;
        var profile = Combat.Profile;
        float force = Armed
            ? profile.punchForce * stats.ForceScale * profile.weaponForceScale
            : _heavy ? profile.heavyForce : profile.FistForce(_comboHits, _followUp == GuardDirection.None);
        victim.NpcStrikeRpc(Id, direction * force, CounterSide, force >= 6f, _heavy);
        if (Armed) _weapon.ApplyWear(stats.Wear);
    }

    internal bool WeaponPose(GrabbableProp prop, out Vector3 position, out Quaternion rotation)
    {
        position = transform.position;
        rotation = transform.rotation;
        if (Combat == null || _anim == null || !_anim.isHuman) return false;
        if (_weaponHand == null) _weaponHand = _anim.GetBoneTransform(HumanBodyBones.RightHand);
        if (_weaponHand == null) return false;
        if (!Host) _weapon = prop;

        // Lead with the far end, then sweep past contact as the hand follows through.
        Vector3 ready = new(0.32f, 0.88f, 0.32f);
        Vector3 axis = ready;
        if (Current == State.Shove)
        {
            bool high = CounterSide == GuardDirection.High;
            Vector3 back = high ? new(0.2f, 0.9f, -0.5f) : new(1f, 0.25f, -0.1f);
            Vector3 finish = high ? new(0f, -0.8f, 0.55f) : new(-0.85f, 0f, 0.5f);
            axis = Vector3.Slerp(ready, back, Mathf.InverseLerp(0f, 0.45f, _t));
            axis = Vector3.Slerp(axis, Vector3.forward, Mathf.InverseLerp(PunchRelease, PunchContact, _t));
            axis = Vector3.Slerp(axis, finish, Mathf.InverseLerp(PunchContact, 1.06f, _t));
            axis = Vector3.Slerp(axis, ready, Mathf.InverseLerp(1.06f, PunchEnd, _t));
        }
        axis = transform.TransformDirection(axis.normalized);
        bool bottle = prop.Kind == PropKind.Bottle;
        position = _weaponHand.position + axis * (bottle ? 0.29f : prop.Kind == PropKind.Pipe ? 0.37f : 0.44f);
        rotation = Quaternion.LookRotation(axis, transform.up);
        if (bottle) rotation *= Quaternion.Euler(-90f, 0f, 0f);
        return true;
    }
}
