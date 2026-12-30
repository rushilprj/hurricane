using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Combines Mobile Touch HUD controls (VirtualJoystick, Fire, Sprint, Interact/EnterCar,
/// WeaponSwitch, Jump, Touch Look) seamlessly with PC Keyboard/Mouse and Gamepad via
/// UnityEngine.InputSystem (1.19.0).
/// </summary>
public class MobileTouchHUD : MonoBehaviour
{
    public static MobileTouchHUD Instance { get; private set; }

    [Header("Input System")]
    [Tooltip("Reference to Assets/InputSystem_Actions.inputactions. If unassigned, default fallback bindings are created.")]
    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private string playerActionMapName = "Player";

    [Header("Mobile HUD Root & Visibility")]
    [SerializeField] private GameObject touchHudRoot;
    [SerializeField] private bool autoHideOnDesktop = true;
    [SerializeField] private bool forceShowMobileHUD = false;

    [Header("Mobile Touch Controls")]
    [SerializeField] private VirtualJoystick moveJoystick;
    [SerializeField] private VirtualJoystick lookJoystick;
    [SerializeField] private RectTransform touchLookZone;
    [SerializeField] private float touchLookSensitivity = 0.25f;

    [Header("Mobile Action Buttons")]
    [SerializeField] private Button fireButton;
    [SerializeField] private Button sprintButton;
    [SerializeField] private Button interactButton;
    [SerializeField] private Button weaponNextButton;
    [SerializeField] private Button weaponPrevButton;
    [SerializeField] private Button jumpButton;

    // Input Actions
    private InputAction _moveAction;
    private InputAction _lookAction;
    private InputAction _attackAction;
    private InputAction _sprintAction;
    private InputAction _interactAction;
    private InputAction _nextWeaponAction;
    private InputAction _prevWeaponAction;
    private InputAction _jumpAction;
    private bool _ownsFallbackActions;

    // Touch button hold/tap states
    private HoldButtonListener _fireHold;
    private HoldButtonListener _sprintHold;
    private TouchLookListener _touchLookListener;

    private bool _mobileFirePressedFrame;
    private bool _mobileInteractPressedFrame;
    private bool _mobileNextWeaponPressedFrame;
    private bool _mobilePrevWeaponPressedFrame;
    private bool _mobileJumpPressedFrame;
    private bool _mobileSprintToggled;
    private Vector2 _touchLookDelta;
    private bool _isTouchHudVisible;

    // Public Combined Input Properties
    public bool IsTouchHudVisible => touchHudRoot != null ? touchHudRoot.activeSelf : _isTouchHudVisible;
    public Vector2 MoveInput { get; private set; }
    public Vector2 LookInput { get; private set; }
    public bool IsSprinting { get; private set; }
    public bool IsFiring { get; private set; }
    public bool FirePressedThisFrame { get; private set; }
    public bool InteractPressedThisFrame { get; private set; }
    public bool NextWeaponPressedThisFrame { get; private set; }
    public bool PrevWeaponPressedThisFrame { get; private set; }
    public bool JumpPressedThisFrame { get; private set; }

    // Events for decoupled listeners
    public event Action OnFirePressed;
    public event Action OnInteractPressed;
    public event Action OnWeaponNextPressed;
    public event Action OnWeaponPrevPressed;
    public event Action OnJumpPressed;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        InitializeInputActions();
        InitializeMobileButtons();
        UpdateHudVisibility();
    }

    private void Start()
    {
        UpdateHudVisibility();
    }

    private void OnEnable()
    {
        EnableActions(true);
    }

    private void OnDisable()
    {
        EnableActions(false);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        if (_ownsFallbackActions)
        {
            _moveAction?.Dispose();
            _lookAction?.Dispose();
            _attackAction?.Dispose();
            _sprintAction?.Dispose();
            _interactAction?.Dispose();
            _nextWeaponAction?.Dispose();
            _prevWeaponAction?.Dispose();
            _jumpAction?.Dispose();
        }
    }

    private void InitializeInputActions()
    {
        if (inputActions != null)
        {
            InputActionMap map = inputActions.FindActionMap(playerActionMapName, throwIfNotFound: false);
            if (map != null)
            {
                _moveAction = map.FindAction("Move", false);
                _lookAction = map.FindAction("Look", false);
                _attackAction = map.FindAction("Attack", false);
                _sprintAction = map.FindAction("Sprint", false);
                _interactAction = map.FindAction("Interact", false);
                _nextWeaponAction = map.FindAction("Next", false);
                _prevWeaponAction = map.FindAction("Previous", false);
                _jumpAction = map.FindAction("Jump", false);
                _ownsFallbackActions = false;
                return;
            }
        }

        // Fallback InputActions matching Assets/InputSystem_Actions.inputactions
        _ownsFallbackActions = true;
        _moveAction = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
        _moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w")
            .With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a")
            .With("Right", "<Keyboard>/d");
        _moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/upArrow")
            .With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/leftArrow")
            .With("Right", "<Keyboard>/rightArrow");
        _moveAction.AddBinding("<Gamepad>/leftStick");

        _lookAction = new InputAction("Look", InputActionType.Value, expectedControlType: "Vector2");
        _lookAction.AddBinding("<Pointer>/delta");
        _lookAction.AddBinding("<Gamepad>/rightStick");

        _attackAction = new InputAction("Attack", InputActionType.Button);
        _attackAction.AddBinding("<Mouse>/leftButton");
        _attackAction.AddBinding("<Gamepad>/buttonWest");

        _sprintAction = new InputAction("Sprint", InputActionType.Button);
        _sprintAction.AddBinding("<Keyboard>/leftShift");
        _sprintAction.AddBinding("<Gamepad>/leftStickPress");

        _interactAction = new InputAction("Interact", InputActionType.Button);
        _interactAction.AddBinding("<Keyboard>/e");
        _interactAction.AddBinding("<Gamepad>/buttonNorth");

        _nextWeaponAction = new InputAction("Next", InputActionType.Button);
        _nextWeaponAction.AddBinding("<Keyboard>/2");
        _nextWeaponAction.AddBinding("<Gamepad>/dpad/right");

        _prevWeaponAction = new InputAction("Previous", InputActionType.Button);
        _prevWeaponAction.AddBinding("<Keyboard>/1");
        _prevWeaponAction.AddBinding("<Gamepad>/dpad/left");

        _jumpAction = new InputAction("Jump", InputActionType.Button);
        _jumpAction.AddBinding("<Keyboard>/space");
        _jumpAction.AddBinding("<Gamepad>/buttonSouth");
    }

    private void EnableActions(bool enable)
    {
        if (inputActions != null && !_ownsFallbackActions)
        {
            InputActionMap map = inputActions.FindActionMap(playerActionMapName, false);
            if (map != null)
            {
                if (enable) map.Enable();
                else map.Disable();
                return;
            }
        }

        if (enable)
        {
            _moveAction?.Enable();
            _lookAction?.Enable();
            _attackAction?.Enable();
            _sprintAction?.Enable();
            _interactAction?.Enable();
            _nextWeaponAction?.Enable();
            _prevWeaponAction?.Enable();
            _jumpAction?.Enable();
        }
        else
        {
            _moveAction?.Disable();
            _lookAction?.Disable();
            _attackAction?.Disable();
            _sprintAction?.Disable();
            _interactAction?.Disable();
            _nextWeaponAction?.Disable();
            _prevWeaponAction?.Disable();
            _jumpAction?.Disable();
        }
    }

    private void InitializeMobileButtons()
    {
        if (fireButton != null)
        {
            _fireHold = fireButton.GetComponent<HoldButtonListener>() ?? fireButton.gameObject.AddComponent<HoldButtonListener>();
            _fireHold.OnDown += () => _mobileFirePressedFrame = true;
        }

        if (sprintButton != null)
        {
            _sprintHold = sprintButton.GetComponent<HoldButtonListener>() ?? sprintButton.gameObject.AddComponent<HoldButtonListener>();
            sprintButton.onClick.AddListener(ToggleMobileSprint);
        }

        if (interactButton != null)
            interactButton.onClick.AddListener(() => _mobileInteractPressedFrame = true);

        if (weaponNextButton != null)
            weaponNextButton.onClick.AddListener(() => _mobileNextWeaponPressedFrame = true);

        if (weaponPrevButton != null)
            weaponPrevButton.onClick.AddListener(() => _mobilePrevWeaponPressedFrame = true);

        if (jumpButton != null)
            jumpButton.onClick.AddListener(() => _mobileJumpPressedFrame = true);

        if (touchLookZone != null)
        {
            _touchLookListener = touchLookZone.GetComponent<TouchLookListener>() ?? touchLookZone.gameObject.AddComponent<TouchLookListener>();
            _touchLookListener.OnDragDelta += delta => _touchLookDelta += delta;
        }
    }

    private void UpdateHudVisibility()
    {
        if (forceShowMobileHUD)
        {
            SetTouchHudVisible(true);
            return;
        }

        if (autoHideOnDesktop)
            SetTouchHudVisible(Application.isMobilePlatform);
        else
            SetTouchHudVisible(true);
    }

    private void Update()
    {
        // 1. Move (PC + VirtualJoystick)
        Vector2 pcMove = _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;
        Vector2 joyMove = (IsTouchHudVisible && moveJoystick != null) ? moveJoystick.InputVector : Vector2.zero;
        Vector2 combinedMove = pcMove + joyMove;
        if (combinedMove.sqrMagnitude > 1f)
            combinedMove.Normalize();
        MoveInput = combinedMove;

        // 2. Look (PC Mouse/Gamepad + TouchLookZone or LookJoystick)
        // Avoid double-counting touch drag when TouchLookZone handles touch input or dragging over HUD controls
        bool usingTouch = Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed;
        Vector2 pcLook = Vector2.zero;
        if (_lookAction != null)
        {
            bool skipTouchPointerDelta = usingTouch && (IsPointerOverHudControl() || (IsTouchHudVisible && touchLookZone != null));
            if (!skipTouchPointerDelta)
                pcLook = _lookAction.ReadValue<Vector2>();
        }

        Vector2 touchJoyLook = (IsTouchHudVisible && lookJoystick != null) ? lookJoystick.InputVector * 12f : Vector2.zero;
        Vector2 touchZoneLook = IsTouchHudVisible ? _touchLookDelta * touchLookSensitivity : Vector2.zero;
        LookInput = pcLook + touchJoyLook + touchZoneLook;
        _touchLookDelta = Vector2.zero;

        // 3. Sprint (Hold on PC or Hold/Toggle on Mobile)
        bool pcSprint = _sprintAction != null && _sprintAction.IsPressed();
        bool mobileSprintHeld = IsTouchHudVisible && _sprintHold != null && _sprintHold.IsHeld;
        IsSprinting = pcSprint || mobileSprintHeld || (IsTouchHudVisible && _mobileSprintToggled);

        // 4. Fire (prevent <Touchscreen>/primaryTouch/tap from firing when Touch HUD is active or pointer is over UI)
        bool pointerOverUi = EventSystem.current != null && (usingTouch
            ? EventSystem.current.IsPointerOverGameObject(Touchscreen.current.primaryTouch.touchId.ReadValue())
            : EventSystem.current.IsPointerOverGameObject());
        bool allowPcAttack = !usingTouch && !pointerOverUi;

        bool pcFireHeld = allowPcAttack && _attackAction != null && _attackAction.IsPressed();
        bool mobileFireHeld = IsTouchHudVisible && _fireHold != null && _fireHold.IsHeld;
        IsFiring = pcFireHeld || mobileFireHeld;

        bool pcFireDown = allowPcAttack && _attackAction != null && _attackAction.WasPressedThisFrame();
        FirePressedThisFrame = pcFireDown || _mobileFirePressedFrame;
        if (FirePressedThisFrame) OnFirePressed?.Invoke();

        // 5. Interact / EnterCar
        bool pcInteract = _interactAction != null && _interactAction.WasPressedThisFrame();
        InteractPressedThisFrame = pcInteract || _mobileInteractPressedFrame;
        if (InteractPressedThisFrame) OnInteractPressed?.Invoke();

        // 6. Weapon Switch
        bool pcNext = _nextWeaponAction != null && _nextWeaponAction.WasPressedThisFrame();
        NextWeaponPressedThisFrame = pcNext || _mobileNextWeaponPressedFrame;
        if (NextWeaponPressedThisFrame) OnWeaponNextPressed?.Invoke();

        bool pcPrev = _prevWeaponAction != null && _prevWeaponAction.WasPressedThisFrame();
        PrevWeaponPressedThisFrame = pcPrev || _mobilePrevWeaponPressedFrame;
        if (PrevWeaponPressedThisFrame) OnWeaponPrevPressed?.Invoke();

        // 7. Jump
        bool pcJump = _jumpAction != null && _jumpAction.WasPressedThisFrame();
        JumpPressedThisFrame = pcJump || _mobileJumpPressedFrame;
        if (JumpPressedThisFrame) OnJumpPressed?.Invoke();

        // Reset per-frame mobile triggers
        _mobileFirePressedFrame = false;
        _mobileInteractPressedFrame = false;
        _mobileNextWeaponPressedFrame = false;
        _mobilePrevWeaponPressedFrame = false;
        _mobileJumpPressedFrame = false;
    }

    private void ToggleMobileSprint()
    {
        _mobileSprintToggled = !_mobileSprintToggled;
    }

    public void ToggleTouchHud()
    {
        SetTouchHudVisible(!IsTouchHudVisible);
    }

    public void SetTouchHudVisible(bool visible)
    {
        _isTouchHudVisible = visible;
        if (touchHudRoot != null)
            touchHudRoot.SetActive(visible);

        if (!visible)
        {
            moveJoystick?.ResetJoystick();
            lookJoystick?.ResetJoystick();
            _touchLookDelta = Vector2.zero;
            _mobileSprintToggled = false;
            _mobileFirePressedFrame = false;
            _mobileInteractPressedFrame = false;
            _mobileNextWeaponPressedFrame = false;
            _mobilePrevWeaponPressedFrame = false;
            _mobileJumpPressedFrame = false;
        }
    }

    public void SetVehicleMode(bool inVehicle)
    {
        if (jumpButton != null)
            jumpButton.gameObject.SetActive(!inVehicle);
    }

    private bool IsPointerOverHudControl()
    {
        return (moveJoystick != null && moveJoystick.IsPressed)
            || (_fireHold != null && _fireHold.IsHeld)
            || (_sprintHold != null && _sprintHold.IsHeld);
    }

    /// <summary>Helper attached automatically to UI Buttons that need hold state.</summary>
    private class HoldButtonListener : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public bool IsHeld { get; private set; }
        public event Action OnDown;

        public void OnPointerDown(PointerEventData eventData)
        {
            IsHeld = true;
            OnDown?.Invoke();
        }

        public void OnPointerUp(PointerEventData eventData) => IsHeld = false;
        public void OnPointerExit(PointerEventData eventData) => IsHeld = false;
        private void OnDisable() => IsHeld = false;
    }

    /// <summary>Helper attached to a dedicated screen zone for touch-drag camera orbiting.</summary>
    private class TouchLookListener : MonoBehaviour, IDragHandler
    {
        public event Action<Vector2> OnDragDelta;

        public void OnDrag(PointerEventData eventData)
        {
            OnDragDelta?.Invoke(eventData.delta);
        }
    }
}
