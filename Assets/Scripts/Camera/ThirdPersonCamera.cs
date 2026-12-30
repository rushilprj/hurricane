using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Smooth GTA-style third-person orbit/follow camera with mouse/touch look,
/// collision avoidance, aiming zoom, and vehicle mode.
/// </summary>
[RequireComponent(typeof(Camera))]
public class ThirdPersonCamera : MonoBehaviour
{
    [Header("Targets")]
    [SerializeField] private Transform target;
    [SerializeField] private MobileTouchHUD touchHud;

    [Header("Orbit & Sensitivity")]
    [SerializeField] private float mouseSensitivity = 0.15f;
    [SerializeField] private float minPitch = -35f;
    [SerializeField] private float maxPitch = 70f;
    [SerializeField] private bool invertY = false;
    [SerializeField] private bool lockCursorOnDesktop = false;

    [Header("On-Foot Camera")]
    [SerializeField] private Vector3 footTargetOffset = new Vector3(0f, 1.55f, 0f);
    [SerializeField] private float footDistance = 4.2f;
    [SerializeField] private Vector3 aimShoulderOffset = new Vector3(0.55f, 1.6f, 0f);
    [SerializeField] private float aimDistance = 2.6f;

    [Header("Vehicle Camera")]
    [SerializeField] private Vector3 vehicleTargetOffset = new Vector3(0f, 1.4f, 0f);
    [SerializeField] private float vehicleDistance = 6.5f;
    [SerializeField] private float vehicleAutoAlignSpeed = 1.5f;

    [Header("Smoothing & FOV")]
    [SerializeField] private float followSmoothTime = 0.08f;
    [SerializeField] private float rotationSmoothTime = 0.05f;
    [SerializeField] private float defaultFov = 60f;
    [SerializeField] private float aimFov = 48f;
    [SerializeField] private float vehicleFov = 70f;
    [SerializeField] private float fovLerpSpeed = 8f;

    [Header("Collision Avoidance")]
    [SerializeField] private LayerMask collisionMask = ~0;
    [SerializeField] private float collisionRadius = 0.25f;
    [SerializeField] private float minCollisionDistance = 0.6f;

    private Camera _cam;
    private float _yaw;
    private float _pitch = 15f;
    private float _currentYaw;
    private float _currentPitch = 15f;
    private float _yawVelocity;
    private float _pitchVelocity;
    private Vector3 _smoothedPivot;
    private Vector3 _pivotVelocity;
    private float _currentDistance;
    private bool _isVehicleMode;
    private bool _isAiming;
    private Transform _playerTarget;
    private Transform _vehicleTarget;
    private float _lastLookInputTime;

    private InputAction _fallbackLookAction;

    public bool IsVehicleMode => _isVehicleMode;
    public bool IsAiming => _isAiming;
    public Transform CurrentTarget => target;

    /// <summary>Flattened camera forward on XZ plane for camera-relative character movement.</summary>
    public Vector3 CameraForwardFlat
    {
        get
        {
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            return fwd.sqrMagnitude > 0.0001f ? fwd.normalized : Vector3.forward;
        }
    }

    /// <summary>Flattened camera right on XZ plane for camera-relative character movement.</summary>
    public Vector3 CameraRightFlat
    {
        get
        {
            Vector3 right = transform.right;
            right.y = 0f;
            return right.sqrMagnitude > 0.0001f ? right.normalized : Vector3.right;
        }
    }

    private void Awake()
    {
        _cam = GetComponent<Camera>();
        _playerTarget = target;
        _currentDistance = footDistance;

        if (target != null)
        {
            _yaw = target.eulerAngles.y;
            _currentYaw = _yaw;
            _smoothedPivot = target.position + footTargetOffset;
        }

        if (touchHud == null)
            touchHud = MobileTouchHUD.Instance;

        if (lockCursorOnDesktop && !Application.isMobilePlatform)
            SetCursorLocked(true);

        _fallbackLookAction = new InputAction("FallbackLook", InputActionType.Value, expectedControlType: "Vector2");
        _fallbackLookAction.AddBinding("<Pointer>/delta");
        _fallbackLookAction.AddBinding("<Gamepad>/rightStick");
    }

    private void OnEnable()
    {
        _fallbackLookAction?.Enable();
    }

    private void OnDisable()
    {
        _fallbackLookAction?.Disable();
    }

    private void OnDestroy()
    {
        _fallbackLookAction?.Dispose();
    }

    private void LateUpdate()
    {
        if (target == null) return;

        if (touchHud == null)
            touchHud = MobileTouchHUD.Instance;

        Vector2 lookDelta = ReadLookDelta();
        if (lookDelta.sqrMagnitude > 0.0001f)
        {
            _yaw += lookDelta.x * mouseSensitivity;
            float ySign = invertY ? 1f : -1f;
            _pitch = Mathf.Clamp(_pitch + lookDelta.y * mouseSensitivity * ySign, minPitch, maxPitch);
            _lastLookInputTime = Time.time;
        }
        else if (_isVehicleMode && Time.time - _lastLookInputTime > 1.5f)
        {
            // Gently align camera behind vehicle when player isn't actively orbiting
            float targetYaw = target.eulerAngles.y;
            _yaw = Mathf.LerpAngle(_yaw, targetYaw, vehicleAutoAlignSpeed * Time.deltaTime);
        }

        _currentYaw = Mathf.SmoothDampAngle(_currentYaw, _yaw, ref _yawVelocity, rotationSmoothTime);
        _currentPitch = Mathf.SmoothDamp(_currentPitch, _pitch, ref _pitchVelocity, rotationSmoothTime);

        Quaternion orbitRotation = Quaternion.Euler(_currentPitch, _currentYaw, 0f);

        Vector3 desiredOffset = _isVehicleMode
            ? vehicleTargetOffset
            : (_isAiming ? aimShoulderOffset : footTargetOffset);

        // Rotate shoulder offset by yaw so aim offset stays relative to camera view
        Vector3 worldOffset = Quaternion.Euler(0f, _currentYaw, 0f) * new Vector3(desiredOffset.x, 0f, desiredOffset.z)
                              + Vector3.up * desiredOffset.y;

        Vector3 desiredPivot = target.position + worldOffset;
        _smoothedPivot = Vector3.SmoothDamp(_smoothedPivot, desiredPivot, ref _pivotVelocity, followSmoothTime);

        float targetDist = _isVehicleMode
            ? vehicleDistance
            : (_isAiming ? aimDistance : footDistance);

        Vector3 camDir = orbitRotation * Vector3.back;
        float resolvedDist = ResolveCollisionDistance(_smoothedPivot, camDir, targetDist);
        _currentDistance = Mathf.Lerp(_currentDistance, resolvedDist, Time.deltaTime * 15f);

        transform.position = _smoothedPivot + camDir * _currentDistance;
        transform.rotation = orbitRotation;

        // Smooth FOV
        if (_cam != null)
        {
            float targetFov = _isVehicleMode ? vehicleFov : (_isAiming ? aimFov : defaultFov);
            _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, targetFov, Time.deltaTime * fovLerpSpeed);
        }
    }

    private Vector2 ReadLookDelta()
    {
        if (touchHud != null)
            return touchHud.LookInput;

        return _fallbackLookAction != null ? _fallbackLookAction.ReadValue<Vector2>() : Vector2.zero;
    }

    private float ResolveCollisionDistance(Vector3 pivot, Vector3 direction, float desiredDistance)
    {
        if (Physics.SphereCast(pivot, collisionRadius, direction, out RaycastHit hit, desiredDistance, collisionMask, QueryTriggerInteraction.Ignore))
        {
            // Ignore hits on the target itself
            if (target != null && !hit.transform.IsChildOf(target))
                return Mathf.Clamp(hit.distance - 0.1f, minCollisionDistance, desiredDistance);
        }
        return desiredDistance;
    }

    public void SetTarget(Transform newTarget, bool vehicleMode = false)
    {
        target = newTarget;
        _isVehicleMode = vehicleMode;
        if (!vehicleMode)
            _playerTarget = newTarget;
        else
            _vehicleTarget = newTarget;
    }

    public void EnterVehicleMode(Transform vehicleTransform)
    {
        if (vehicleTransform == null) return;
        _vehicleTarget = vehicleTransform;
        target = vehicleTransform;
        _isVehicleMode = true;
        _isAiming = false;
    }

    public void ExitVehicleMode(Transform playerTransform = null)
    {
        if (playerTransform != null)
            _playerTarget = playerTransform;

        target = _playerTarget;
        _isVehicleMode = false;
    }

    public void SetAiming(bool aiming)
    {
        _isAiming = !_isVehicleMode && aiming;
    }

    public void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    /// <summary>
    /// Computes the world-space aim point from the center of the camera viewport.
    /// </summary>
    public Vector3 GetAimPoint(float maxDistance, LayerMask hitMask)
    {
        Ray ray = new Ray(transform.position, transform.forward);
        if (Physics.Raycast(ray, out RaycastHit hit, maxDistance, hitMask, QueryTriggerInteraction.Ignore))
        {
            if (target == null || !hit.transform.IsChildOf(target))
                return hit.point;
        }
        return ray.origin + ray.direction * maxDistance;
    }
}
