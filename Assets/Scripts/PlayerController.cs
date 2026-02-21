using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    [Header("Lean Settings")]
    [SerializeField] private float leanSpeed = 3f;
    [SerializeField] private float leanRecovery = 2f;
    [SerializeField] private float maxLeanAngle = 35f;
    [SerializeField] private float leanInertia = 0.85f;

    [Header("Movement")]
    [SerializeField] private float maxSpeed = 6f;
    [SerializeField] private float turnLeanMultiplier = 1.5f;

    [Header("Mouse Look")]
    [SerializeField] private float mouseSensitivity = 2f;

    [Header("Fall")]
    [SerializeField] private float fallRecoveryTime = 2f;
    [SerializeField] private float comedyFallForce = 8f;

    [Header("Sobriety (0=wasted, 1=sober)")]
    [SerializeField][Range(0f, 1f)] private float sobriety = 0f;

    private Rigidbody _rb;
    private Camera _cam;

    private Vector2 _leanAngle;
    private Vector2 _leanVelocity;

    private float _xRotation;

    private bool _isFallen;
    private float _fallTimer;

    private Transform _visualBody;

    void Start()
    {
        _rb = GetComponent<Rigidbody>();
        _rb.freezeRotation = true;
        _cam = GetComponentInChildren<Camera>();

        _visualBody = transform.Find("Capsule");

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        if (_isFallen)
        {
            HandleFallRecovery();
            return;
        }

        HandleMouseLook();
        HandleLean();
        ApplyVisualLean();
        CheckFallThreshold();
    }

    void FixedUpdate()
    {
        if (_isFallen) return;
        ApplyMovementFromLean();
    }

    void HandleMouseLook()
    {
        Vector2 mouseDelta = Mouse.current.delta.ReadValue();

        float mouseX = mouseDelta.x * mouseSensitivity * Time.deltaTime * 100f;
        float mouseY = mouseDelta.y * mouseSensitivity * Time.deltaTime * 100f;

        _xRotation -= mouseY;
        _xRotation = Mathf.Clamp(_xRotation, -80f, 80f);
        _cam.transform.localRotation = Quaternion.Euler(_xRotation, 0f, 0f);

        transform.Rotate(Vector3.up * mouseX);

        float currentSpeed = new Vector2(_rb.linearVelocity.x, _rb.linearVelocity.z).magnitude;
        float turnLeanSpike = -mouseX * (currentSpeed / maxSpeed) * turnLeanMultiplier;

        turnLeanSpike *= (1f - sobriety * 0.7f);
        _leanVelocity.x += turnLeanSpike;
    }

    void HandleLean()
    {
        float inputX = 0f;
        float inputY = 0f;

        if (Keyboard.current.dKey.isPressed) inputX += 1f;
        if (Keyboard.current.aKey.isPressed) inputX -= 1f;
        if (Keyboard.current.wKey.isPressed) inputY += 1f;
        if (Keyboard.current.sKey.isPressed) inputY -= 1f;

        float drunkMultiplier = 1f + (1f - sobriety) * 1.5f;

        _leanVelocity.x += inputX * leanSpeed * drunkMultiplier * Time.deltaTime;
        _leanVelocity.y += inputY * leanSpeed * drunkMultiplier * Time.deltaTime;

        _leanVelocity *= leanInertia;

        _leanAngle += _leanVelocity * Time.deltaTime * 60f;

        float recovery = leanRecovery * (0.5f + sobriety * 0.5f);
        _leanAngle = Vector2.Lerp(_leanAngle, Vector2.zero, recovery * Time.deltaTime);
    }

    void ApplyMovementFromLean()
    {
        float forwardLeanNormalized = _leanAngle.y / maxLeanAngle;
        float lateralLeanNormalized = _leanAngle.x / maxLeanAngle;

        Vector3 moveDirection = transform.forward * forwardLeanNormalized
                              + transform.right * lateralLeanNormalized;

        Vector3 targetVelocity = moveDirection * maxSpeed;
        targetVelocity.y = _rb.linearVelocity.y;

        float velocityLerp = 0.1f + sobriety * 0.2f;
        _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, targetVelocity, velocityLerp);
    }

    void ApplyVisualLean()
    {
        if (_visualBody == null) return;

        Quaternion targetTilt = Quaternion.Euler(_leanAngle.y, 0f, -_leanAngle.x);
        _visualBody.localRotation = Quaternion.Lerp(
            _visualBody.localRotation,
            targetTilt,
            10f * Time.deltaTime
        );
    }

    void CheckFallThreshold()
    {
        float totalLean = _leanAngle.magnitude;

        if (totalLean >= maxLeanAngle)
        {
            TriggerFall();
        }
    }

    void TriggerFall()
    {
        _isFallen = true;
        _fallTimer = fallRecoveryTime;

        Vector3 fallDirection = transform.forward * _leanAngle.y
                              + transform.right * _leanAngle.x;
        fallDirection.Normalize();

        _rb.constraints = RigidbodyConstraints.None;

        _rb.AddForce(fallDirection * comedyFallForce + Vector3.up * 2f, ForceMode.Impulse);

        Vector3 torqueDirection = new Vector3(
            fallDirection.z,
            Random.Range(-1f, 1f),
            -fallDirection.x
        );
        _rb.AddTorque(torqueDirection * comedyFallForce * 2f, ForceMode.Impulse);

        _leanAngle = Vector2.zero;
        _leanVelocity = Vector2.zero;

        Debug.Log("Timber!");
    }

    void HandleFallRecovery()
    {
        _fallTimer -= Time.deltaTime;

        if (_fallTimer <= 0f)
        {
            RecoverFromFall();
        }
    }

    void RecoverFromFall()
    {
        _isFallen = false;

        _rb.constraints = RigidbodyConstraints.FreezeRotationX
                        | RigidbodyConstraints.FreezeRotationY
                        | RigidbodyConstraints.FreezeRotationZ;

        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        _rb.angularVelocity = Vector3.zero;

        if (_visualBody != null)
            _visualBody.localRotation = Quaternion.identity;
    }

    public void SetSobriety(float value)
    {
        sobriety = Mathf.Clamp01(value);
    }

    public void AddLeanForce(Vector2 force)
    {
        _leanVelocity += force;
    }
}
