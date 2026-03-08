using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    [Header("Lean Settings")]
    [SerializeField] private float leanSpeed = 2f;
    [SerializeField] private float leanRecovery = 0.8f;
    [SerializeField] private float maxLeanAngle = 35f;
    [SerializeField] private float leanInertia = 0.96f;

    [Header("Movement")]
    [SerializeField] private float maxSpeed = 8f;
    [SerializeField] private float turnLeanMultiplier = 1.2f;
    [SerializeField] private float lookLeanMultiplier = 1.5f;

    [Header("Mouse Look")]
    [SerializeField] private float mouseSensitivity = 2f;

    [Header("Head Bob")]
    [SerializeField] private float bobFrequency = 3.2f;
    [SerializeField] private float bobVerticalAmount = 0.04f;
    [SerializeField] private float bobHorizontalAmount = 0.02f;
    [SerializeField] private float bobSpeedScale = 0.2f;

    [Header("Jump")]
    [SerializeField] private float jumpForce = 7f;
    [SerializeField] private float groundCheckDistance = 0.15f;
    [SerializeField] private float fallGravityMultiplier = 2.5f;
    [SerializeField] private float lowJumpGravityMultiplier = 2f;

    [Header("Sprint")]
    [SerializeField] private float sprintSpeedMultiplier = 1.8f;
    [SerializeField] private float sprintLeanMultiplier = 1.5f;
    [SerializeField] private float sprintRecoveryPenalty = 0.5f;
    [SerializeField] private float sprintTransitionSpeed = 3f;

    [Header("Acceleration")]
    [SerializeField] private float accelerationRate = 2f;

    [Header("Camera Roll")]
    [SerializeField] private float maxCameraRoll = 8f;
    [SerializeField] private float cameraRollSmoothing = 5f;

    [Header("Fall Over / Ragdoll")]
    [SerializeField] private float fallAngle = 55f;
    [SerializeField] private float fallTorqueForce = 30f;
    [SerializeField] private float fallPushForce = 4f;
    [SerializeField] private float ragdollAngularDrag = 2f;
    [SerializeField] private float ragdollSettleTime = 2.5f;
    [SerializeField] private float getUpDuration = 1.2f;
    [SerializeField] private float cameraShakeIntensity = 0.06f;
    [SerializeField] private float thirdPersonDistance = 3f;
    [SerializeField] private float thirdPersonHeight = 2f;
    [SerializeField] private float thirdPersonTransitionSpeed = 4f;
    [SerializeField] private float thirdPersonWallOffset = 0.2f;

    [Header("Sobriety (0=wasted, 1=sober)")]
    [SerializeField][Range(0f, 1f)] private float sobriety = 0f;

    private Rigidbody _rb;
    private Camera _cam;
    private Vector3 _camDefaultLocalPos;

    private Vector2 _leanAngle;
    private Vector2 _leanVelocity;

    private float _xRotation;
    private float _bobTimer;
    private float _currentCameraRoll;

    private Transform _visualBody;
    private CapsuleCollider _capsule;
    private bool _isGrounded;
    private Vector3 _collisionNormal;

    // Ragdoll fall state
    private bool _isFallen;
    private bool _isGettingUp;
    private float _fallTimer;
    private float _savedAngularDrag;
    private float _savedDrag;
    private Quaternion _getUpStartRot;
    private Vector3 _getUpStartCamPos;
    private Quaternion _getUpStartCamRot;
    private float _lastImpactTime;
    private float _cameraShakeAmount;
    private Transform _camParent;
    private Vector3 _fallDirection; // world-space direction the player fell toward
    private Renderer _bodyRenderer;
    private int _playerLayer;
    private BoxCollider _ragdollBox;

    private Vector2 _externalLeanForce; // from collisions/whips, bypasses the normal clamp
    private bool _isSprinting;
    private float _currentSprintFactor = 1f;
    private float _currentSpeed; // smoothed speed for gradual acceleration

    // Debug
    private float _debugLogTimer;

    void Start()
    {
        _rb = GetComponent<Rigidbody>();
        _rb.freezeRotation = true;
        _cam = GetComponentInChildren<Camera>();

        _capsule = GetComponent<CapsuleCollider>();
        // Zero-friction material so the player slides along walls instead of sticking
        var frictionless = new PhysicsMaterial("PlayerFrictionless")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum
        };
        _capsule.material = frictionless;

        _visualBody = transform.Find("Capsule");
        _camDefaultLocalPos = _cam.transform.localPosition;
        _playerLayer = gameObject.layer;

        // Cache the body renderer and hide it for first-person view
        if (_visualBody != null)
        {
            _bodyRenderer = _visualBody.GetComponent<Renderer>();
            if (_bodyRenderer != null)
                _bodyRenderer.enabled = false;
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        if (_isFallen)
        {
            UpdateFallen();
            return;
        }

        HandleMouseLook();
        HandleLean();
        CheckFallOver();
        HandleHeadBob();
        ApplyCameraEffects();
        ApplyVisualLean();
    }

    void FixedUpdate()
    {
        if (_isFallen)
        {
            CheckGrounded();
            return;
        }

        CheckGrounded();
        ApplyMovementFromLean();
        HandleJump();
    }

    void HandleMouseLook()
    {
        Vector2 mouseDelta = Mouse.current.delta.ReadValue();

        float mouseX = mouseDelta.x * mouseSensitivity * Time.deltaTime * 100f;
        float mouseY = mouseDelta.y * mouseSensitivity * Time.deltaTime * 100f;

        _xRotation -= mouseY;
        _xRotation = Mathf.Clamp(_xRotation, -80f, 80f);

        transform.Rotate(Vector3.up * mouseX);

        // Camera pitch continuously pushes lean — looking down = lean forward, looking up = lean back
        float pitchInfluence = (_xRotation / 80f) * lookLeanMultiplier * (1f - sobriety * 0.5f);
        _leanVelocity.y += pitchInfluence * Time.deltaTime;

        // Yaw rotation pushes lateral lean — turning right = lean right, turning left = lean left
        // Scales quadratically with mouse speed so fast whips hit much harder than gentle turns
        float yawInfluence = mouseX * turnLeanMultiplier * (1f - sobriety * 0.7f);
        _leanVelocity.x += yawInfluence * Time.deltaTime;

        // Extreme mouse whips push directly into the fall danger zone
        if (Mathf.Abs(mouseX) > 15f)
        {
            float whipForce = Mathf.Sign(mouseX) * (Mathf.Abs(mouseX) - 15f) * 0.15f * (1f + (1f - sobriety));
            Debug.Log($"[Whip] mouseX={mouseX:F1} whipForce={whipForce:F2}");
            _externalLeanForce.x += whipForce;
        }
    }

    void HandleLean()
    {
        float inputX = 0f;
        float inputY = 0f;

        if (Keyboard.current.dKey.isPressed) inputX += 1f;
        if (Keyboard.current.aKey.isPressed) inputX -= 1f;
        if (Keyboard.current.wKey.isPressed) inputY += 1f;
        if (Keyboard.current.sKey.isPressed) inputY -= 1f;

        _isSprinting = Keyboard.current.leftShiftKey.isPressed && (inputX != 0f || inputY != 0f);

        float drunkMultiplier = 1f + (1f - sobriety) * 1.5f;
        float sprintBlend = Mathf.InverseLerp(1f, sprintSpeedMultiplier, _currentSprintFactor);
        float sprintLean = Mathf.Lerp(1f, sprintLeanMultiplier, sprintBlend);

        _leanVelocity.x += inputX * leanSpeed * drunkMultiplier * sprintLean * Time.deltaTime;
        _leanVelocity.y += inputY * leanSpeed * drunkMultiplier * sprintLean * Time.deltaTime;

        _leanVelocity *= Mathf.Pow(leanInertia, Time.deltaTime * 60f);

        _leanAngle += _leanVelocity * Time.deltaTime * 60f;

        // Normal input is hard-clamped at maxLeanAngle — regular walking can never cause a fall.
        _leanAngle = Vector2.ClampMagnitude(_leanAngle, maxLeanAngle);

        // Apply external forces (collisions, whips) — these CAN push past maxLeanAngle toward fallAngle
        bool hasExternalForce = _externalLeanForce.sqrMagnitude > 0.01f;
        if (hasExternalForce)
        {
            _leanAngle += _externalLeanForce;
            _externalLeanForce = Vector2.zero;
        }

        // Clamp at the absolute max (fall triggers at 95% of this)
        _leanAngle = Vector2.ClampMagnitude(_leanAngle, fallAngle);

        float leanMag = _leanAngle.magnitude;
        float recovery = leanRecovery * (0.5f + sobriety * 0.5f);
        if (_isSprinting) recovery *= sprintRecoveryPenalty;

        // Skip recovery on the frame you get hit — let the stumble actually register
        if (!hasExternalForce)
        {
            // Gentle recovery when past the normal zone
            if (leanMag > maxLeanAngle)
            {
                float overshoot = (leanMag - maxLeanAngle) / (fallAngle - maxLeanAngle);
                recovery += overshoot * 1f;
            }

            _leanAngle = Vector2.Lerp(_leanAngle, Vector2.zero, recovery * Time.deltaTime);
        }

        // Debug: log lean state periodically
        _debugLogTimer -= Time.deltaTime;
        if (_debugLogTimer <= 0f)
        {
            _debugLogTimer = 0.5f;
            float pct = (_leanAngle.magnitude / fallAngle) * 100f;
            string zone = _leanAngle.magnitude > maxLeanAngle ? "DANGER" : "normal";
            Debug.Log($"[Lean] angle={_leanAngle.magnitude:F1}/{fallAngle} ({pct:F0}%) vel={_leanVelocity.magnitude:F2} recovery={recovery:F2} zone={zone}");
        }
    }

    void CheckFallOver()
    {
        if (_leanAngle.magnitude >= fallAngle * 0.95f)
        {
            Debug.Log($"[FALL] Triggered! leanAngle={_leanAngle.magnitude:F1} threshold={fallAngle * 0.95f:F1}");
            TriggerFall();
        }
    }

    void TriggerFall()
    {
        _isFallen = true;
        _isGettingUp = false;
        _fallTimer = 0f;
        _cameraShakeAmount = 0f;
        _lastImpactTime = -1f;

        // Save physics state
        _savedAngularDrag = _rb.angularDamping;
        _savedDrag = _rb.linearDamping;

        // Unfreeze rotation so the body can physically topple
        _rb.freezeRotation = false;
        _rb.angularDamping = ragdollAngularDrag;
        _rb.linearDamping = 1f;

        // Swap capsule for a box collider — capsules have rounded bottoms that
        // resist toppling (they just wobble/spin). A box has flat faces and
        // can actually fall over and stay down.
        _capsule.enabled = false;
        _ragdollBox = gameObject.AddComponent<BoxCollider>();
        _ragdollBox.center = _capsule.center;
        _ragdollBox.size = new Vector3(_capsule.radius * 2f, _capsule.height, _capsule.radius * 2f);

        // Raise center of mass so the body is top-heavy and gravity helps topple it
        _rb.centerOfMass = new Vector3(0f, _capsule.height * 0.3f, 0f);

        // Apply force at the top of the body in the lean direction — this creates
        // a natural toppling moment instead of just spinning
        Vector3 pushDir = (transform.forward * _leanAngle.y + transform.right * _leanAngle.x).normalized;
        Vector3 topOfBody = transform.position + Vector3.up * _capsule.height * 0.8f;
        _rb.AddForceAtPosition(pushDir * fallPushForce, topOfBody, ForceMode.Impulse);

        // Also add some torque for extra rotational kick
        Vector3 torqueDir = (transform.right * _leanAngle.y - transform.forward * _leanAngle.x).normalized;
        _rb.AddTorque(torqueDir * fallTorqueForce, ForceMode.Impulse);

        // Remember which direction we fell for camera placement
        _fallDirection = pushDir;

        // Show the player body for the third-person view
        if (_bodyRenderer != null)
            _bodyRenderer.enabled = true;

        // Unparent camera so it doesn't tumble with the rigidbody
        _camParent = _cam.transform.parent;
        _cam.transform.SetParent(null, true);

        Debug.Log($"[RAGDOLL] Triggered! torqueDir={torqueDir} pushDir={pushDir}");
    }

    void UpdateFallen()
    {
        _fallTimer += Time.deltaTime;

        // Decay camera shake over time
        _cameraShakeAmount = Mathf.Lerp(_cameraShakeAmount, 0f, 3f * Time.deltaTime);

        if (!_isGettingUp)
        {
            // === RAGDOLL PHASE: third-person camera watches the body tumble ===
            Vector3 bodyPos = transform.position + Vector3.up * 0.5f; // aim at body center, not feet

            // Camera orbits behind the fall direction (opposite side of where they fell)
            Vector3 camOffset = -_fallDirection * thirdPersonDistance + Vector3.up * thirdPersonHeight;
            Vector3 targetCamPos = bodyPos + camOffset;

            // Raycast to prevent clipping through walls — ignore the player's own layer
            int layerMask = ~(1 << _playerLayer);
            Vector3 rayDir = targetCamPos - bodyPos;
            if (Physics.Raycast(bodyPos, rayDir.normalized, out RaycastHit hit,
                rayDir.magnitude, layerMask, QueryTriggerInteraction.Ignore))
            {
                targetCamPos = hit.point + hit.normal * thirdPersonWallOffset;
            }

            // Add shake from impacts
            Vector3 shake = Vector3.zero;
            if (_cameraShakeAmount > 0.01f)
            {
                shake = new Vector3(
                    Random.Range(-1f, 1f) * _cameraShakeAmount,
                    Random.Range(-1f, 1f) * _cameraShakeAmount,
                    0f
                );
            }

            // Smoothly move camera to third-person position
            _cam.transform.position = Vector3.Lerp(
                _cam.transform.position,
                targetCamPos + shake,
                thirdPersonTransitionSpeed * Time.deltaTime
            );

            // Look at the body
            Quaternion targetLook = Quaternion.LookRotation(bodyPos - _cam.transform.position);
            _cam.transform.rotation = Quaternion.Slerp(
                _cam.transform.rotation,
                targetLook,
                thirdPersonTransitionSpeed * Time.deltaTime
            );

            // Check if the body has settled (low angular velocity and enough time has passed)
            bool hasSettled = _rb.angularVelocity.magnitude < 0.5f && _fallTimer > 1.0f;
            bool timedOut = _fallTimer >= ragdollSettleTime;

            if (hasSettled || timedOut)
            {
                BeginGetUp();
            }
        }
        else
        {
            // === GET UP PHASE: lerp camera back to first-person ===
            float getUpProgress = Mathf.Clamp01(_fallTimer / getUpDuration);
            float smoothed = getUpProgress * getUpProgress * (3f - 2f * getUpProgress);

            // Lerp the body rotation back to upright
            transform.rotation = Quaternion.Slerp(
                _getUpStartRot,
                Quaternion.Euler(0f, _getUpStartRot.eulerAngles.y, 0f),
                smoothed
            );

            // Target first-person position in world space (where the camera should end up)
            Vector3 firstPersonWorldPos = transform.TransformPoint(_camDefaultLocalPos);
            Quaternion firstPersonWorldRot = transform.rotation * Quaternion.Euler(_xRotation, 0f, 0f);

            // Smoothly move from third-person back to first-person
            _cam.transform.position = Vector3.Lerp(_getUpStartCamPos, firstPersonWorldPos, smoothed);
            _cam.transform.rotation = Quaternion.Slerp(_getUpStartCamRot, firstPersonWorldRot, smoothed);

            if (getUpProgress >= 1f)
            {
                FinishGetUp();
            }
        }
    }

    void BeginGetUp()
    {
        _isGettingUp = true;
        _fallTimer = 0f;

        // Freeze rotation again for the get-up animation
        _rb.freezeRotation = true;
        _rb.angularVelocity = Vector3.zero;
        _rb.linearVelocity = new Vector3(0f, _rb.linearVelocity.y, 0f);

        // Save current state as starting point for the lerp (world space since camera is unparented)
        _getUpStartRot = transform.rotation;
        _getUpStartCamPos = _cam.transform.position;
        _getUpStartCamRot = _cam.transform.rotation;

        Debug.Log("[RAGDOLL] Settling... beginning get-up");
    }

    void FinishGetUp()
    {
        _isFallen = false;
        _isGettingUp = false;

        // Reparent camera back to the player
        _cam.transform.SetParent(_camParent, false);
        _cam.transform.localPosition = _camDefaultLocalPos;
        _cam.transform.localRotation = Quaternion.Euler(_xRotation, 0f, 0f);

        // Hide the body again for first-person view
        if (_bodyRenderer != null)
            _bodyRenderer.enabled = false;

        // Restore physics state
        _rb.angularDamping = _savedAngularDrag;
        _rb.linearDamping = _savedDrag;

        // Swap back to capsule collider
        if (_ragdollBox != null)
        {
            Destroy(_ragdollBox);
            _ragdollBox = null;
        }
        _capsule.enabled = true;
        _rb.ResetCenterOfMass();

        // Snap to upright, preserving Y rotation
        transform.rotation = Quaternion.Euler(0f, transform.rotation.eulerAngles.y, 0f);

        // Reset lean and camera
        _leanAngle = Vector2.zero;
        _leanVelocity = Vector2.zero;
        _currentCameraRoll = 0f;

        Debug.Log("[RAGDOLL] Got back up!");
    }

    void HandleHeadBob()
    {
        float speed = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z).magnitude;
        float drunkFactor = 1f - sobriety;

        if (speed > 0.2f)
        {
            // Step frequency scales with speed, drunk = slower lumbering steps
            float freqMultiplier = 1f - drunkFactor * 0.3f;
            _bobTimer += Time.deltaTime * (bobFrequency * freqMultiplier + speed * bobSpeedScale);
        }
        else
        {
            // Idle sway when drunk — slow, subtle drift so the camera is never perfectly still
            _bobTimer += Time.deltaTime * bobFrequency * 0.3f * drunkFactor;
        }

        // Uneven gait: drunk characters have asymmetric left/right steps
        // The second harmonic at 0.73x creates a limp-like rhythm that gets stronger when wasted
        float unevenness = drunkFactor * 0.5f;
        float verticalBob = Mathf.Sin(_bobTimer * 2f) + unevenness * Mathf.Sin(_bobTimer * 2f * 0.73f);
        float horizontalBob = Mathf.Sin(_bobTimer) + unevenness * Mathf.Cos(_bobTimer * 0.73f);

        // Scale amplitude: more drunk = bigger head movement
        float ampScale = 1f + drunkFactor * 1.5f;
        float speedAmp = Mathf.Clamp01(speed / maxSpeed);

        // Blend between idle sway (small) and walking bob (full)
        float movingBlend = Mathf.Clamp01(speed / 1f);
        float idleAmp = drunkFactor * 0.4f;
        float amp = Mathf.Lerp(idleAmp, ampScale * speedAmp, movingBlend);

        Vector3 bobOffset = new Vector3(
            horizontalBob * bobHorizontalAmount * amp,
            verticalBob * bobVerticalAmount * amp,
            0f
        );

        _cam.transform.localPosition = Vector3.Lerp(
            _cam.transform.localPosition,
            _camDefaultLocalPos + bobOffset,
            10f * Time.deltaTime
        );
    }

    void ApplyCameraEffects()
    {
        float drunkFactor = 1f - sobriety;

        // Camera roll from lean — tilting left/right rolls the view
        float leanRoll = (-_leanAngle.x / maxLeanAngle) * maxCameraRoll;

        // Extra roll from velocity changes (stumble feel when you shift direction)
        float velocityRoll = -_leanVelocity.x * 2f * drunkFactor;

        float targetRoll = leanRoll + velocityRoll;
        _currentCameraRoll = Mathf.Lerp(_currentCameraRoll, targetRoll, cameraRollSmoothing * Time.deltaTime);

        _cam.transform.localRotation = Quaternion.Euler(_xRotation, 0f, _currentCameraRoll);
    }

    void ApplyMovementFromLean()
    {
        float forwardLeanNormalized = _leanAngle.y / maxLeanAngle;
        float lateralLeanNormalized = _leanAngle.x / maxLeanAngle;

        float leanMagnitude = Mathf.Clamp01(_leanAngle.magnitude / maxLeanAngle);

        // Camera pitch directly scales speed:
        // pitchFactor: -1 (looking full up) to +1 (looking full down)
        float pitchFactor = _xRotation / 80f;

        // Speed multiplier: looking straight = 1x, looking down = up to 3x, looking up = down to 0.5x (and can reverse)
        float pitchSpeedMultiplier = 1f + pitchFactor * 2f;

        float targetSprintFactor = _isSprinting ? sprintSpeedMultiplier : 1f;
        _currentSprintFactor = Mathf.MoveTowards(_currentSprintFactor, targetSprintFactor, sprintTransitionSpeed * Time.fixedDeltaTime);
        float currentMaxSpeed = maxSpeed * leanMagnitude * pitchSpeedMultiplier * _currentSprintFactor;

        Vector3 moveDirection = transform.forward * forwardLeanNormalized
                              + transform.right * lateralLeanNormalized;

        Vector3 targetVelocity = moveDirection * Mathf.Abs(currentMaxSpeed);

        // If pitch multiplier went negative (looking way up), reverse the direction
        if (currentMaxSpeed < 0f)
            targetVelocity = -targetVelocity;

        targetVelocity.y = _rb.linearVelocity.y;

        // If touching a wall, remove velocity component pushing into it
        if (_collisionNormal.sqrMagnitude > 0.01f)
        {
            float dot = Vector3.Dot(targetVelocity, _collisionNormal);
            if (dot < 0f)
                targetVelocity -= _collisionNormal * dot;
            _collisionNormal = Vector3.zero;
        }

        float accel = accelerationRate * (0.5f + sobriety * 0.5f) * Time.fixedDeltaTime;
        Vector3 currentHorizontal = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);
        Vector3 targetHorizontal = new Vector3(targetVelocity.x, 0f, targetVelocity.z);
        Vector3 newHorizontal = Vector3.MoveTowards(currentHorizontal, targetHorizontal, accel * Mathf.Max(targetHorizontal.magnitude, 1f));
        _rb.linearVelocity = new Vector3(newHorizontal.x, targetVelocity.y, newHorizontal.z);
    }

    void CheckGrounded()
    {
        float radius = _capsule.radius;
        float halfHeight = _capsule.height * 0.5f;
        Vector3 origin = transform.position + _capsule.center;
        _isGrounded = Physics.SphereCast(origin, radius * 0.9f, Vector3.down, out _, halfHeight - radius + groundCheckDistance);
    }

    void HandleJump()
    {
        if (_isGrounded && Keyboard.current.spaceKey.isPressed)
        {
            // Drunk jumping: slight random lateral impulse when wasted
            float drunkFactor = 1f - sobriety;
            Vector3 jumpVelocity = _rb.linearVelocity;
            jumpVelocity.y = jumpForce;
            jumpVelocity.x += Random.Range(-drunkFactor, drunkFactor) * 1.5f;
            jumpVelocity.z += Random.Range(-drunkFactor, drunkFactor) * 1.5f;
            _rb.linearVelocity = jumpVelocity;
        }

        // Apply extra gravity for snappier, less floaty jumps
        if (!_isGrounded)
        {
            float extraGravity;
            if (_rb.linearVelocity.y < 0f)
            {
                // Falling — pull down hard for a fast, weighty descent
                extraGravity = (fallGravityMultiplier - 1f);
            }
            else if (!Keyboard.current.spaceKey.isPressed)
            {
                // Rising but released jump key — cut the arc short for tap-jump control
                extraGravity = (lowJumpGravityMultiplier - 1f);
            }
            else
            {
                extraGravity = 0f;
            }

            if (extraGravity > 0f)
            {
                _rb.linearVelocity += Vector3.up * Physics.gravity.y * extraGravity * Time.fixedDeltaTime;
            }
        }
    }

    void ApplyVisualLean()
    {
        if (_visualBody == null) return;

        if (_isFallen && !_isGettingUp)
        {
            // During ragdoll, the visual body just stays at identity — the parent
            // rigidbody is physically rotating, so the capsule follows naturally
            _visualBody.localRotation = Quaternion.identity;
            return;
        }

        Quaternion targetTilt;
        if (_isGettingUp)
        {
            // During get-up, lerp visual body back to identity
            targetTilt = Quaternion.identity;
        }
        else
        {
            targetTilt = Quaternion.Euler(_leanAngle.y, 0f, -_leanAngle.x);
        }

        _visualBody.localRotation = Quaternion.Lerp(
            _visualBody.localRotation,
            targetTilt,
            10f * Time.deltaTime
        );
    }

    public void SetSobriety(float value)
    {
        sobriety = Mathf.Clamp01(value);
    }

    public void AddLeanForce(Vector2 force)
    {
        _leanVelocity += force;
    }

    void OnCollisionStay(Collision collision)
    {
        // Track the wall normal so movement can avoid pushing into it
        foreach (ContactPoint contact in collision.contacts)
        {
            // Only care about side collisions, not floor
            if (contact.normal.y < 0.5f)
            {
                _collisionNormal = contact.normal;
                return;
            }
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        // Add camera shake when ragdolling and hitting something
        if (_isFallen && !_isGettingUp)
        {
            float impactSpeed = collision.relativeVelocity.magnitude;
            if (impactSpeed > 1f)
            {
                _cameraShakeAmount = Mathf.Min(_cameraShakeAmount + impactSpeed * cameraShakeIntensity, 0.3f);
                Debug.Log($"[RAGDOLL] Impact! speed={impactSpeed:F1} shake={_cameraShakeAmount:F2}");
            }
            return;
        }

        if (_isFallen) return;

        foreach (ContactPoint contact in collision.contacts)
        {
            if (contact.normal.y < 0.5f)
            {
                float impactSpeed = collision.relativeVelocity.magnitude;

                Debug.Log($"[Collision] impactSpeed={impactSpeed:F1} obj={collision.gameObject.name}");

                // Ignore gentle bumps — only stumble from real impacts
                if (impactSpeed < 3f) return;

                float drunkFactor = 1f + (1f - sobriety);
                float excessSpeed = impactSpeed - 3f;

                // Stumble in the direction you're ALREADY leaning — hitting a wall
                // while off-balance makes you lose it further, not recover
                Vector2 stumbleDir;
                if (_leanAngle.sqrMagnitude > 1f)
                {
                    stumbleDir = _leanAngle.normalized;
                }
                else
                {
                    // If barely leaning, stumble sideways randomly
                    stumbleDir = Random.value > 0.5f ? Vector2.right : Vector2.left;
                }

                Vector2 angleForce = stumbleDir * excessSpeed * 3f * drunkFactor;
                Debug.Log($"[Collision] STUMBLE! excess={excessSpeed:F1} angleAdded={angleForce.magnitude:F1} leanDir={stumbleDir}");
                _externalLeanForce += angleForce;
                _leanVelocity += stumbleDir * excessSpeed * 0.5f * drunkFactor;
                return;
            }
        }
    }
}
