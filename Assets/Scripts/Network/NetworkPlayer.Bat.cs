using Unity.Netcode;
using UnityEngine;

public partial class NetworkPlayer
{
    // The owner predicts the same damped angular motor as the host. Only the
    // host queries the world and resolves contact. Observers need just the pose.
    struct BatMotor
    {
        public ushort Id;
        public Vector3 Aim;
        public Vector2 Goal, Angle, Speed;
        public float Side, Age, ReleaseTime, ReturnTime;
        public float Impaired;   // fixed when the swing starts, so owner and host run the same motor
        public bool Manual, Released;
        public bool Active => Side != 0;
        public bool Returning => ReturnTime > 0;
        public bool Driving => Age >= Windup && (Manual || Released) && !Returning;
        public Vector3 Pose => new(Angle.x, Angle.y, Mathf.Min(1, Age / Windup) *
            (Returning ? Mathf.Clamp01(1 - (Age - ReturnTime) / .16f) : 1));

        // Drunk: slower to draw, slower through, and it swings past where you wanted it.
        public float Windup => .105f * (1f + Impaired);
        float Pace => 1f - .3f * Impaired;
        public void Guide(Vector2 goal, bool release)
        {
            Goal = goal;
            Manual |= Mathf.Abs(goal.x - Side * 58) > 8;
            if (!release) return;
            Released = true;
            ReleaseTime = Mathf.Max(Age, Windup);
        }

        public void Step(float dt)
        {
            Age += dt;
            if (Returning)
            {
                Angle += Speed * dt;
                Speed *= Mathf.Exp(-28 * dt);
                if (Age - ReturnTime >= .16f) this = default;
                return;
            }
            bool quick = Driving && !Manual;
            Vector2 target = Age < Windup ? new Vector2(Side * 58, Goal.y) :
                quick ? new Vector2(-Side * 64, Goal.y) : Goal;
            float frequency = (quick ? 22 : 35) * Pace;
            Speed += ((target - Angle) * frequency - (1.55f - .7f * Impaired) * Speed) * (frequency * dt);
            Speed = Vector2.ClampMagnitude(Speed, quick ? 660 : 920);
            Angle += Speed * dt;
            if (Released && Age - ReleaseTime >= (Manual ? .11f : .25f) / Pace)
                ReturnTime = Age;
        }
    }

    BatMotor _bat;
    ushort _batId;
    Vector2 _sentGoal;
    float _nextGuide, _batMissUntil;
    bool _batWhoosh;
    readonly NetworkVariable<Vector3> _batPose = new();
    Collider[] _batContacts;

    internal bool BatBusy => _bat.Active;
    internal PlayerCombat.SwingRead BatRead => Time.time < _batMissUntil ? PlayerCombat.SwingRead.Miss :
        _bat.Active && !_bat.Returning && _bat.Age >= .13f ? PlayerCombat.SwingRead.BigSwing : PlayerCombat.SwingRead.None;

    void StartBat(Vector3 aim, bool left)
    {
        ++_batId;
        float impaired = _drunk.Impaired;
        if (!IsServer) SetBat(_batId, aim, left, impaired);
        StartBatRpc(_batId, aim, left, impaired);
    }

    void SetBat(ushort id, Vector3 aim, bool left, float impaired)
    {
        float side = left ? -1 : 1;
        _sentGoal = new Vector2(side * 58, 0);
        _bat = new BatMotor { Id = id, Aim = aim, Side = side, Goal = _sentGoal, Impaired = impaired };
        _nextGuide = _batMissUntil = 0;
        _batWhoosh = false;
    }

    [Rpc(SendTo.Server)]
    void StartBatRpc(ushort id, Vector3 aim, bool left, float impaired, RpcParams args = default)
    {
        if (args.Receive.SenderClientId != OwnerClientId) return;
        if (_bat.Active || !ReadyForGear || !float.IsFinite(aim.sqrMagnitude) ||
            !float.IsFinite(impaired) || Mathf.Abs(aim.sqrMagnitude - 1) > .01f ||
            !NightManager.Instance.BeginAttack(OwnerClientId, WeaponKind.Bat, aim))
        {
            RejectBatRpc(id);
            return;
        }
        SetBat(id, aim, left, Mathf.Clamp01(impaired));
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    void RejectBatRpc(ushort id)
    {
        if (!IsServer && _bat.Id == id) _bat = default;
    }

    // Called with PlayerInputReader's look delta before the camera consumes it.
    internal Vector2 SteerBat(Vector2 delta)
    {
        if (!_bat.Active || _bat.Released || _bat.Returning) return delta;
        _bat.Goal.x = Mathf.Clamp(_bat.Goal.x + delta.x * 3, -78, 78);
        _bat.Goal.y = Mathf.Clamp(_bat.Goal.y + delta.y * 1.5f, -34, 34);
        return Vector2.zero;
    }

    void GuideBat(bool controls)
    {
        if (!controls)
        {
            GuideBatRpc(_bat.Id, default, false, true);
            _bat = default;
            return;
        }
        if (_bat.Released || _bat.Returning) return;
        bool release = !_input.PunchHeld && !_input.RightPunchHeld;
        if (!release && (_sentGoal == _bat.Goal || Time.time < _nextGuide)) return;
        _nextGuide = Time.time + .03f;
        _sentGoal = _bat.Goal;
        if (!IsServer) _bat.Guide(_sentGoal, release);
        GuideBatRpc(_bat.Id, _sentGoal, release, false);
    }

    [Rpc(SendTo.Server)]
    void GuideBatRpc(ushort id, Vector2 goal, bool release, bool cancel, RpcParams args = default)
    {
        if (args.Receive.SenderClientId != OwnerClientId || !_bat.Active || _bat.Id != id) return;
        if (cancel) { _bat = default; return; }
        if (_bat.Released || _bat.Returning || !float.IsFinite(goal.sqrMagnitude) ||
            Mathf.Abs(goal.x) > 78 || Mathf.Abs(goal.y) > 34) return;
        _bat.Guide(goal, release);
    }

    Pose BatGrip(Vector3 aim, Vector2 angle)
    {
        // The hands travel a shorter arc than the barrel. Keep both moving
        // through contact so speed changes smoothly across the swing.
        Quaternion frame = Quaternion.LookRotation(aim);
        // Cock the barrel up beside the shoulder on a wide draw. The wrist
        // straightens before contact, leaving the central stroke unchanged.
        float wide = Mathf.Max(0f, Mathf.Abs(angle.x) - 42f);
        float yaw = Mathf.Sign(angle.x) * (Mathf.Min(42f, Mathf.Abs(angle.x)) + 6f * (1f - Mathf.Exp(-wide / 6f)));
        float lift = Mathf.SmoothStep(0f, 36f, wide / 19f);
        Quaternion arm = frame * Quaternion.Euler(-angle.y, yaw * .48f, 0);
        Quaternion shaft = frame * Quaternion.Euler(-angle.y - lift, yaw * 1.25f, 0);
        return new Pose(ShotOrigin + arm * new Vector3(.025f, .035f, .59f), shaft * Quaternion.Euler(90, 0, 0));
    }

    Pose BatPose(Pose rest, Vector3 replicatedAim)
    {
        bool simulate = IsOwner || IsServer;
        Vector3 pose = simulate ? _bat.Pose : _batPose.Value;
        if (pose.z <= 0 || !simulate && replicatedAim.sqrMagnitude < .1f) return rest;
        var grip = BatGrip(simulate ? _bat.Aim : replicatedAim, pose);
        return new Pose(Vector3.Lerp(rest.position, grip.position, pose.z),
            Quaternion.Slerp(rest.rotation, grip.rotation, pose.z));
    }

    void TickBat()
    {
        if (!_bat.Active)
        {
            if (IsServer && _batPose.Value != Vector3.zero) _batPose.Value = default;
            return;
        }
        if (!ReadyForGear || Gear.Kind != WeaponKind.Bat) _bat = default;
        // Even at maximum speed the tip advances less than a barrel diameter per substep.
        int steps = Mathf.CeilToInt(Time.fixedDeltaTime / .0025f);
        float dt = Time.fixedDeltaTime / steps;
        for (int i = 0; i < steps && _bat.Active; i++)
        {
            Vector2 before = _bat.Angle;
            _bat.Step(dt);
            if (!IsServer) continue;
            if (_bat.Driving)
            {
                if (!_batWhoosh && _bat.Speed.sqrMagnitude > 280 * 280)
                {
                    _batWhoosh = true;
                    SwingRpc();
                }
                BatContact(before, dt);
            }
            else if (_bat.Returning && _bat.Age == _bat.ReturnTime && _batWhoosh)
            {
                _batMissUntil = Time.time + .42f;
                if (Vector3.Dot(SyncedVelocity, _bat.Aim) > 4) OverstepRpc(_bat.Aim);
            }
        }
        if (IsServer) _batPose.Value = _bat.Pose;
    }

    void BatContact(Vector2 before, float dt)
    {
        Pose grip = BatGrip(_bat.Aim, _bat.Angle);
        Vector3 pivot = WeaponModel.HandToPivot(grip);
        Vector3 shaft = grip.rotation * Vector3.up;
        _batContacts ??= new Collider[16];
        int count = Physics.OverlapCapsuleNonAlloc(pivot, pivot + shaft * .76f, .065f,
            _batContacts, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        Collider target = null;
        Vector3 point = default;
        float nearest = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            var c = _batContacts[i];
            if (c.transform.IsChildOf(transform)) continue;
            Vector3 p = c.ClosestPoint(pivot + shaft * .5f);
            float distance = (p - ShotOrigin).sqrMagnitude;
            if (distance >= nearest) continue;
            target = c;
            point = p;
            nearest = distance;
        }
        if (!target) return;
        var blocker = FirstObstacle(ShotOrigin, (point - ShotOrigin).normalized, Mathf.Sqrt(nearest));
        if (blocker.collider && blocker.collider != target)
        {
            target = blocker.collider;
            point = blocker.point;
        }
        // The handle travels less than the barrel. Sample the actual contact
        // radius, then add the attacker's run and subtract the target's motion.
        float along = Mathf.Clamp(Vector3.Dot(point - pivot, shaft), 0, .76f);
        Pose previous = BatGrip(_bat.Aim, before);
        Vector3 old = WeaponModel.HandToPivot(previous) + previous.rotation * Vector3.up * along;
        Vector3 swing = (pivot + shaft * along - old) / dt;
        Vector3 relative = SyncedVelocity;
        var body = target.attachedRigidbody;
        if (body) relative -= body.GetPointVelocity(point);
        float speed = swing.magnitude;
        float forward = Vector3.Dot(relative, _bat.Aim);
        float power = Mathf.Clamp((speed - 2) * .88f + forward * .45f, 0, 13);
        power *= 1 + .45f * _drunk.Level(Trait.Rowdy);
        bool solid = speed >= 4 && power >= 2.5f;
        if (solid)
        {
            Vector3 push = (swing.normalized + _bat.Aim * .65f).normalized;
            ApplyImpact(target, point, push * power, power * 1.25f);
            if (body) NightManager.Instance.ServerWearBat(OwnerClientId);
        }
        _bat.Angle = before;
        _bat.Speed *= solid && body && !body.isKinematic ? -.15f : -.36f;
        _bat.ReturnTime = _bat.Age;
        BatContactRpc(_bat.Id, point, _bat.Angle, _bat.Speed, solid ? power : 0);
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void BatContactRpc(ushort id, Vector3 point, Vector2 angle, Vector2 speed, float power)
    {
        if (IsOwner && !IsServer && _bat.Active && _bat.Id == id)
        {
            _bat.Angle = angle;
            _bat.Speed = speed;
            _bat.ReturnTime = Mathf.Max(_bat.Age, .001f);
        }
        if (power > 0) CombatFX.Hit(null, point, Mathf.Clamp01(power / 11), power >= 7);
    }
}
