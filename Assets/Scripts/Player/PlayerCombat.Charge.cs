using UnityEngine;

public partial class PlayerCombat
{
    [Header("Punch controls")]
    [Tooltip("Alternate controls: hold Punch or empty Grab and swing directly, with separate directional cover.")]
    public bool FreeSwing;
    [SerializeField, Min(0.2f)] float fullChargeTime = 0.75f;
    [SerializeField, Range(0.05f, 0.3f)] float tapTime = 0.15f;

    bool _charging, _released, _wasHeld;
    float _heldTime, _strokeTime, _snap;
    Vector2 _previousAim, _flick, _whip;
    public bool Charging => _charging;
    public float Charge => _charging || _released ? Mathf.InverseLerp(tapTime, fullChargeTime, _heldTime) : 0f;
    public Vector2 WhipDirection => _whip;

    void HandlePunchInput(bool ready)
    {
        bool held = _input != null && _input.PunchHeld;
        bool pressed = !_wasHeld && (held || (_input != null && _input.PunchPressed));
        _wasHeld = held;
        if (!ready || (_input.GrabHeld && !_released))
        {
            LowerFists();
            return;
        }

        // Once the fist leaves the shoulder the player must carry the swing through.
        if (_released)
        {
            AdvanceStroke();
            return;
        }
        if (_input.CoverHeld)
        {
            if (_charging) LowerFists();
            _cover = true;
            _leftFree = _rightFree = false;
            if (!_fistsUp) RaiseFists();
            FistsUpdate();
            return;
        }
        if (_cover) { LowerFists(); _cover = false; }
        if (Time.time < _fistRecoverUntil) return;
        if (_input.ShovePressed && !_charging) { Begin(haymaker); return; }
        if (pressed && !_charging)
        {
            _rightFree = true;
            _leftFree = false;
            RaiseFists();
            _charging = true;
            _heldTime = 0f;
            _flick = _whip = Vector2.zero;
            _previousAim = InputAngles();
        }
        if (!_charging) return;

        UpdateAim();
        _pc.HoldFacing(_aimYaw, 0.2f);
        float dt = Time.deltaTime;
        // Use the player's intended view, before drunk camera lag and shake. A slow
        // re-aim decays away; a last-moment flick survives a short pause on release.
        Vector2 aim = InputAngles();
        Vector2 delta = new Vector2(Mathf.DeltaAngle(_previousAim.x, aim.x), aim.y - _previousAim.y);
        _previousAim = aim;
        _flick = Vector2.ClampMagnitude(_flick * Mathf.Exp(-dt / 0.11f) + delta, 45f);
        if (!held)
        {
            ReleasePunch();
            return;
        }

        _heldTime += dt;
        float load = Smooth(Charge);
        _bigSwing = Charge > 0.65f;
        _rightDraw = load * 55f;
        Quaternion frame = Frame();
        Vector3 wind = new Vector3(0.22f + 0.15f * load, -0.16f + 0.075f * load, 0.42f - 0.17f * load);
        PullHand(ref _fistRel, ref _fistVel, frame * wind, frame * Vector3.forward, dt);
        PullHand(ref _otherRel, ref _otherVel, frame * new Vector3(-0.19f, -0.16f, 0.39f), frame * Vector3.forward, dt);
        HookPose = new Vector3(-3f, 23f, -6f) * load;
        FistTurn = -0.35f * load;
    }

    Vector2 InputAngles() => _pc.CameraRig != null ? _pc.CameraRig.PendingAim : GripAngles();

    void ReleasePunch()
    {
        _charging = false;
        _released = true;
        _strokeTime = 0f;
        _snap = _heldTime <= tapTime ? 0f : Mathf.InverseLerp(4f, 25f, _flick.magnitude);
        _whip = _snap > 0f ? _flick.normalized : Vector2.zero;
        // Swing across the torso. Swap actual hand masses, never the hit segment.
        if (_whip.x > 0.3f) SelectHand(false);
        CaptureStance();
        if (_heldTime > tapTime && LastHook == HookStyle.Quick) LastHook = HookStyle.Planted;
        _bigSwing = Charge > 0.65f;
        _rightDraw = _leftDraw = 0f;
        _peakSpeed = 0f;
        LastHitName = "";
        _pc.HoldFacing(_aimYaw, 0.28f);
        PedestrianNet.ReportCommotion(transform.position);
    }

    void AdvanceStroke()
    {
        if (_anim != null && _anim.HitStopped) return;
        UpdateAim();
        float charge = Charge;
        float travelTime = Mathf.Lerp(0.20f, 0.27f, charge) - 0.055f * _snap;
        float recovery = Mathf.Lerp(0.15f, 0.32f, charge);
        float side = _right ? 1f : -1f;
        Quaternion frame = Frame();
        Vector3 forward = frame * Vector3.forward;
        Vector3 arc = frame * new Vector3(_whip.x, _whip.y, 0f);
        Vector3 rest = frame * new Vector3(side * 0.2f, -0.17f, 0.39f);
        // The moving anchor pulls the fist through an arc. The mass trails the
        // anchor and keeps its world velocity as the player turns or stops.
        for (float remaining = Time.deltaTime; remaining > 0f; remaining -= 1f / 120f)
        {
            float dt = Mathf.Min(remaining, 1f / 120f);
            _strokeTime += dt;
            float t = Mathf.Clamp01(_strokeTime / travelTime);
            float back = Smooth((_strokeTime - travelTime) / recovery);
            float angle = Mathf.Lerp(-1.1f, 1.1f, Smooth(t)) * Mathf.Lerp(0.55f, 1f, _snap);
            float radius = Mathf.Lerp(0.66f, fistMaxReach, charge);
            Vector3 target = (forward * Mathf.Cos(angle) + arc * Mathf.Sin(angle)) * radius;
            target += frame * new Vector3(side * 0.065f, -0.075f, 0f);
            Vector3 prev = _fistRel;
            Spring(Vector3.Lerp(target, rest, back), 25f + 7f * _snap, 0.63f, dt);
            Vector3 moved = _fistRel - prev;
            _fistSpeed = moved.magnitude / dt;
            _peakSpeed = Mathf.Max(_peakSpeed, _fistSpeed);
            // The initial backswing can already overlap a close target. Only the
            // part travelling into the chosen cut is allowed to transfer momentum.
            bool outbound = _whip == Vector2.zero || Vector3.Dot(moved, arc) > 0.32f * moved.magnitude;
            if (_armed && outbound && _strokeTime < travelTime + 0.05f && _fistSpeed >= contactSpeed
                && Vector3.Dot(_fistRel, forward) > 0.35f && Vector3.Dot(moved, forward) > -0.5f * moved.magnitude)
            {
                if (!_whooshed && _fistSpeed > whooshSpeed)
                {
                    _whooshed = true;
                    CombatFX.Whoosh(FistWorld, charge > 0.55f);
                }
                Vector3 eye = Origin();
                Sweep(eye + prev, eye + _fistRel, moved, _fistSpeed,
                    Mathf.Lerp(jab.knock, haymaker.knock, charge), false, fistsRadius, true);
            }
            if (_anim != null && _anim.HitStopped) break;
        }
        PullHand(ref _otherRel, ref _otherVel, frame * new Vector3(-side * 0.19f, -0.16f, 0.39f), forward, Time.deltaTime);
        float fade = 1f - Smooth((_strokeTime - travelTime) / recovery);
        FistTurn = Mathf.Lerp(-0.35f * charge, 1f, Smooth(_strokeTime / travelTime)) * fade;
        var stance = Profile;
        HookPose = new Vector3(stance.pitch - _whip.y * 10f, -side * stance.twist, side * 5f) * FistTurn;
        if (_strokeTime < travelTime + recovery) return;
        if (!_touched)
        {
            LastFistSpeed = _peakSpeed;
            if (charge > 0f) _drunk.ApplyImpulse(AimDirection * (whiffLurch * _drunk.Drunk * charge), false);
        }
        LowerFists();
        FistTurn = 0f;
    }
}
