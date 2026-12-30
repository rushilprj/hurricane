using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// GTA-style third-person player controller supporting camera-relative movement,
/// combined Mobile + PC InputSystem controls, weapon combat/aiming,
/// HealthSystem death/respawn, and vehicle enter/exit state.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [Header("Core References")]
    public CharacterController controller;
    public Animator animator;
    [SerializeField] private ThirdPersonCamera thirdPersonCamera;
    [SerializeField] private MobileTouchHUD touchHud;
    [SerializeField] private WeaponInventory weaponInventory;
    [SerializeField] private HealthSystem healthSystem;

    [Header("Movement")]
    public float walkSpeed = 3.5f;
    public float runSpeed = 7.5f;
    public float turnSpeed = 12f;
    public float jumpHeight = 1.4f;
    public float gravity = -19.62f;

    [Header("Combat & Aiming")]
    [SerializeField] private float aimRange = 120f;
    [SerializeField] private LayerMask aimLayerMask = ~0;
    [SerializeField] private float fireFaceHoldDuration = 0.35f;

    [Header("Vehicle Interaction")]
    [SerializeField] private float interactRadius = 3.2f;
    [SerializeField] private LayerMask vehicleLayerMask = ~0;
    [SerializeField] private Vector3 defaultExitOffset = new Vector3(-2.0f, 0.2f, 0f);

    private Vector3 _velocity;
    private float _lastFireTime = -10f;
    private Transform _vehicleSeat;
    private Renderer[] _playerRenderers;

    // Fallback InputActions if MobileTouchHUD is not present in scene
    private InputAction _fallbackMove;
    private InputAction _fallbackSprint;
    private InputAction _fallbackFire;
    private InputAction _fallbackJump;
    private InputAction _fallbackInteract;
    private InputAction _fallbackNextWeapon;
    private InputAction _fallbackPrevWeapon;

    public bool IsInVehicle { get; private set; }
    public GameObject CurrentVehicle { get; private set; }
    public WeaponInventory Weapons => weaponInventory;
    public HealthSystem Health => healthSystem;

    // Clean C# events for Vehicle / Mission / UI integration
    public event Action<PlayerController> OnInteractRequested;
    public event Action<GameObject> OnEnteredVehicle;
    public event Action<GameObject> OnExitedVehicle;

    private static readonly int AnimSpeedHash = Animator.StringToHash("Speed");

    private void Awake()
    {
        if (controller == null) controller = GetComponent<CharacterController>();
        if (animator == null) animator = GetComponent<Animator>();
        if (weaponInventory == null) weaponInventory = GetComponent<WeaponInventory>();
        if (healthSystem == null) healthSystem = GetComponent<HealthSystem>();

        _playerRenderers = GetComponentsInChildren<Renderer>(true);
        SetupFallbackInput();
    }

    private void Start()
    {
        if (touchHud == null)
            touchHud = MobileTouchHUD.Instance;

        if (thirdPersonCamera == null && Camera.main != null)
            thirdPersonCamera = Camera.main.GetComponent<ThirdPersonCamera>();

        if (healthSystem != null)
        {
            healthSystem.OnDeath += HandleDeath;
            healthSystem.OnRespawn += HandleRespawn;
        }
    }

    private void OnEnable()
    {
        EnableFallbackInput(true);
    }

    private void OnDisable()
    {
        EnableFallbackInput(false);
    }

    private void OnDestroy()
    {
        if (healthSystem != null)
        {
            healthSystem.OnDeath -= HandleDeath;
            healthSystem.OnRespawn -= HandleRespawn;
        }

        _fallbackMove?.Dispose();
        _fallbackSprint?.Dispose();
        _fallbackFire?.Dispose();
        _fallbackJump?.Dispose();
        _fallbackInteract?.Dispose();
        _fallbackNextWeapon?.Dispose();
        _fallbackPrevWeapon?.Dispose();
    }

    private void SetupFallbackInput()
    {
        _fallbackMove = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
        _fallbackMove.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w")
            .With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a")
            .With("Right", "<Keyboard>/d");
        _fallbackMove.AddBinding("<Gamepad>/leftStick");

        _fallbackSprint = new InputAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
        _fallbackFire = new InputAction("Fire", InputActionType.Button, "<Mouse>/leftButton");
        _fallbackJump = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
        _fallbackInteract = new InputAction("Interact", InputActionType.Button, "<Keyboard>/e");
        _fallbackNextWeapon = new InputAction("NextWeapon", InputActionType.Button, "<Keyboard>/2");
        _fallbackPrevWeapon = new InputAction("PrevWeapon", InputActionType.Button, "<Keyboard>/1");
    }

    private void EnableFallbackInput(bool enable)
    {
        if (enable)
        {
            _fallbackMove?.Enable();
            _fallbackSprint?.Enable();
            _fallbackFire?.Enable();
            _fallbackJump?.Enable();
            _fallbackInteract?.Enable();
            _fallbackNextWeapon?.Enable();
            _fallbackPrevWeapon?.Enable();
        }
        else
        {
            _fallbackMove?.Disable();
            _fallbackSprint?.Disable();
            _fallbackFire?.Disable();
            _fallbackJump?.Disable();
            _fallbackInteract?.Disable();
            _fallbackNextWeapon?.Disable();
            _fallbackPrevWeapon?.Disable();
        }
    }

    private void Update()
    {
        if (healthSystem != null && healthSystem.IsDead)
        {
            if (animator != null) animator.SetFloat(AnimSpeedHash, 0f);
            return;
        }

        if (touchHud == null)
            touchHud = MobileTouchHUD.Instance;

        HandleInteractInput();

        if (IsInVehicle)
        {
            SyncPositionToVehicleSeat();
            if (animator != null) animator.SetFloat(AnimSpeedHash, 0f);
            return;
        }

        HandleMovement();
        HandleCombat();
    }

    private void HandleMovement()
    {
        Vector2 moveInput = touchHud != null
            ? touchHud.MoveInput
            : (_fallbackMove != null ? _fallbackMove.ReadValue<Vector2>() : Vector2.zero);

        bool isSprinting = touchHud != null
            ? touchHud.IsSprinting
            : (_fallbackSprint != null && _fallbackSprint.IsPressed());

        bool jumpPressed = touchHud != null
            ? touchHud.JumpPressedThisFrame
            : (_fallbackJump != null && _fallbackJump.WasPressedThisFrame());

        // Camera-relative movement direction
        Vector3 camForward = Vector3.forward;
        Vector3 camRight = Vector3.right;
        if (thirdPersonCamera != null)
        {
            camForward = thirdPersonCamera.CameraForwardFlat;
            camRight = thirdPersonCamera.CameraRightFlat;
        }
        else if (Camera.main != null)
        {
            camForward = Camera.main.transform.forward;
            camForward.y = 0f;
            camForward.Normalize();
            camRight = Camera.main.transform.right;
            camRight.y = 0f;
            camRight.Normalize();
        }

        Vector3 moveDir = (camForward * moveInput.y + camRight * moveInput.x);
        if (moveDir.sqrMagnitude > 1f)
            moveDir.Normalize();

        float speed = isSprinting ? runSpeed : walkSpeed;
        float horizontalMagnitude = moveDir.magnitude;

        if (horizontalMagnitude >= 0.1f)
        {
            if (Time.time - _lastFireTime > fireFaceHoldDuration)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSpeed * Time.deltaTime);
            }

            controller.Move(moveDir * (speed * Time.deltaTime));
            if (animator != null)
                animator.SetFloat(AnimSpeedHash, speed * horizontalMagnitude);
        }
        else
        {
            if (animator != null)
                animator.SetFloat(AnimSpeedHash, 0f);
        }

        // Grounding & Jump
        if (controller.isGrounded && _velocity.y < 0f)
            _velocity.y = -2f;

        if (jumpPressed && controller.isGrounded)
            _velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);

        _velocity.y += gravity * Time.deltaTime;
        controller.Move(_velocity * Time.deltaTime);
    }

    private void HandleCombat()
    {
        if (weaponInventory == null) return;

        bool nextPressed = touchHud != null
            ? touchHud.NextWeaponPressedThisFrame
            : (_fallbackNextWeapon != null && _fallbackNextWeapon.WasPressedThisFrame());

        bool prevPressed = touchHud != null
            ? touchHud.PrevWeaponPressedThisFrame
            : (_fallbackPrevWeapon != null && _fallbackPrevWeapon.WasPressedThisFrame());

        if (nextPressed) weaponInventory.SwitchToNextWeapon();
        if (prevPressed) weaponInventory.SwitchToPreviousWeapon();

        WeaponData current = weaponInventory.CurrentWeaponData;
        if (current == null) return;

        bool wantsFire;
        if (current.fireMode == WeaponFireMode.FullAuto)
        {
            wantsFire = touchHud != null
                ? touchHud.IsFiring
                : (_fallbackFire != null && _fallbackFire.IsPressed());
        }
        else
        {
            wantsFire = touchHud != null
                ? touchHud.FirePressedThisFrame
                : (_fallbackFire != null && _fallbackFire.WasPressedThisFrame());
        }

        if (!wantsFire) return;

        Vector3 aimOrigin;
        Vector3 aimTarget;
        if (thirdPersonCamera != null)
        {
            aimOrigin = thirdPersonCamera.transform.position;
            aimTarget = thirdPersonCamera.GetAimPoint(aimRange, aimLayerMask);
        }
        else if (Camera.main != null)
        {
            aimOrigin = Camera.main.transform.position;
            aimTarget = aimOrigin + Camera.main.transform.forward * aimRange;
        }
        else
        {
            aimOrigin = transform.position + Vector3.up * 1.4f;
            aimTarget = aimOrigin + transform.forward * aimRange;
        }

        Vector3 fireOrigin = transform.position + Vector3.up * 1.4f + transform.forward * 0.4f;
        Vector3 fireDir = (aimTarget - fireOrigin).normalized;

        // Face aim direction on XZ plane
        Vector3 flatFace = new Vector3(fireDir.x, 0f, fireDir.z);
        if (flatFace.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(flatFace.normalized, Vector3.up);

        if (weaponInventory.TryFire(fireOrigin, fireDir, gameObject))
            _lastFireTime = Time.time;
    }

    private void HandleInteractInput()
    {
        bool interactPressed = touchHud != null
            ? touchHud.InteractPressedThisFrame
            : (_fallbackInteract != null && _fallbackInteract.WasPressedThisFrame());

        if (!interactPressed) return;

        if (IsInVehicle)
        {
            if (CurrentVehicle != null)
                CurrentVehicle.SendMessage("OnDriverExit", this, SendMessageOptions.DontRequireReceiver);
            ExitVehicle();
            return;
        }

        OnInteractRequested?.Invoke(this);

        // Search nearby vehicles
        Collider[] nearby = Physics.OverlapSphere(transform.position, interactRadius, vehicleLayerMask, QueryTriggerInteraction.Collide);
        float bestDist = float.MaxValue;
        GameObject bestVehicle = null;

        foreach (Collider col in nearby)
        {
            if (col == null || col.gameObject == gameObject) continue;
            if (col.CompareTag("Vehicle") || col.GetComponentInParent<Rigidbody>() != null)
            {
                float d = Vector3.SqrMagnitude(col.transform.position - transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestVehicle = col.transform.root.gameObject;
                }
            }
        }

        if (bestVehicle != null)
            bestVehicle.SendMessage("TryEnterVehicle", this, SendMessageOptions.DontRequireReceiver);
    }

    public void EnterVehicle(GameObject vehicle, Transform seatTransform = null)
    {
        if (vehicle == null || IsInVehicle) return;

        IsInVehicle = true;
        CurrentVehicle = vehicle;
        _vehicleSeat = seatTransform != null ? seatTransform : vehicle.transform;
        _velocity = Vector3.zero;

        if (controller != null) controller.enabled = false;
        SetPlayerRenderersVisible(false);

        if (thirdPersonCamera != null)
            thirdPersonCamera.EnterVehicleMode(vehicle.transform);

        if (touchHud != null)
            touchHud.SetVehicleMode(true);

        OnEnteredVehicle?.Invoke(vehicle);
    }

    public void ExitVehicle(Vector3? exitPosition = null)
    {
        if (!IsInVehicle) return;

        GameObject exitedVehicle = CurrentVehicle;
        Vector3 targetPos = exitPosition ?? (exitedVehicle != null
            ? exitedVehicle.transform.TransformPoint(defaultExitOffset)
            : transform.position);

        IsInVehicle = false;
        CurrentVehicle = null;
        _vehicleSeat = null;

        transform.position = targetPos;
        if (controller != null) controller.enabled = true;
        SetPlayerRenderersVisible(true);

        if (thirdPersonCamera != null)
            thirdPersonCamera.ExitVehicleMode(transform);

        if (touchHud != null)
            touchHud.SetVehicleMode(false);

        OnExitedVehicle?.Invoke(exitedVehicle);
    }

    private void SyncPositionToVehicleSeat()
    {
        if (_vehicleSeat != null)
            transform.SetPositionAndRotation(_vehicleSeat.position, _vehicleSeat.rotation);
    }

    private void SetPlayerRenderersVisible(bool visible)
    {
        if (_playerRenderers == null) return;
        foreach (Renderer r in _playerRenderers)
        {
            if (r != null) r.enabled = visible;
        }
    }

    private void HandleDeath(GameObject source)
    {
        if (IsInVehicle)
            ExitVehicle();

        if (controller != null)
            controller.enabled = false;
    }

    private void HandleRespawn()
    {
        _velocity = Vector3.zero;
        if (controller != null)
            controller.enabled = true;
    }
}