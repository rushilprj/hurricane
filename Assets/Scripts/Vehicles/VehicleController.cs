using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using Hurricane.World;

namespace Hurricane.Vehicles
{
    /// <summary>
    /// GTA-style drivable vehicle controller supporting Unity 6 WheelCollider physics
    /// (with an automatic Rigidbody arcade fallback if WheelColliders are not assigned),
    /// seamless PC (Input System 1.19.0) + Mobile touch inputs, enter/exit,
    /// stealing parked or NPC-driven cars with NPC ejection, and health/damage/destruction.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleController : MonoBehaviour
    {
        public enum DriveType
        {
            AllWheelDrive,
            RearWheelDrive,
            FrontWheelDrive
        }

        [Header("Vehicle Identity")]
        [SerializeField] private string vehicleName = "Sedan";
        [SerializeField] private bool isPoliceVehicle = false;

        [Header("Wheel Colliders (Optional - uses Arcade Rigidbody fallback if unassigned)")]
        [SerializeField] private WheelCollider frontLeftWheel;
        [SerializeField] private WheelCollider frontRightWheel;
        [SerializeField] private WheelCollider rearLeftWheel;
        [SerializeField] private WheelCollider rearRightWheel;

        [Header("Wheel Meshes (Optional)")]
        [SerializeField] private Transform frontLeftMesh;
        [SerializeField] private Transform frontRightMesh;
        [SerializeField] private Transform rearLeftMesh;
        [SerializeField] private Transform rearRightMesh;

        [Header("Driving Physics")]
        [SerializeField] private DriveType driveType = DriveType.RearWheelDrive;
        [SerializeField] private float motorTorque = 1600f;
        [SerializeField] private float brakeTorque = 3200f;
        [SerializeField] private float handbrakeTorque = 5000f;
        [SerializeField] private float maxSpeedKmh = 140f;
        [SerializeField] private float maxReverseSpeedKmh = 45f;
        [SerializeField] private float maxSteerAngle = 32f;
        [SerializeField] private float highSpeedSteerAngle = 12f;
        [SerializeField] private float steerResponseSpeed = 8f;
        [SerializeField] private float downforce = 60f;
        [SerializeField] private float antiRollStiffness = 5000f;
        [SerializeField] private Vector3 centerOfMassOffset = new Vector3(0f, -0.45f, 0f);

        [Header("Arcade Fallback (Used when WheelColliders are not assigned)")]
        [SerializeField] private float arcadeAcceleration = 22f;
        [SerializeField] private float arcadeReverseAcceleration = 14f;
        [SerializeField] private float arcadeTurnSpeed = 110f;
        [SerializeField] private float arcadeBrakeDrag = 4f;

        [Header("Seats & Enter/Exit")]
        [SerializeField] private Transform driverSeatPoint;
        [SerializeField] private Transform leftExitPoint;
        [SerializeField] private Transform rightExitPoint;
        [SerializeField] private float exitObstacleCheckRadius = 0.45f;
        [SerializeField] private LayerMask exitObstacleMask = ~0;
        [SerializeField] private bool hideDriverModelWhileInside = true;
        [SerializeField] private float npcEjectImpulse = 4.5f;

        [Header("NPC Occupant (Optional)")]
        [SerializeField] private GameObject initialNpcDriver;

        [Header("Health & Damage")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float minImpactSpeedForDamage = 7f;
        [SerializeField] private float impactDamageMultiplier = 2.2f;
        [SerializeField] private float lowHealthSmokeThreshold = 35f;
        [SerializeField] private bool explodeOnDestroy = true;
        [SerializeField] private float explosionRadius = 6f;
        [SerializeField] private float explosionForce = 700f;
        [SerializeField] private GameObject damageSmokeEffect;
        [SerializeField] private GameObject fireEffect;
        [SerializeField] private GameObject explosionEffect;

        [Header("Input System (Optional - Keyboard/Gamepad fallback always active)")]
        [SerializeField] private InputActionReference driveMoveAction;
        [SerializeField] private InputActionReference handbrakeAction;
        [SerializeField] private InputActionReference exitVehicleAction;

        [Header("Visuals & Audio (Optional)")]
        [SerializeField] private Transform cameraFollowTarget;
        [SerializeField] private GameObject[] brakeLights;
        [SerializeField] private GameObject[] headlights;
        [SerializeField] private AudioSource engineAudioSource;
        [SerializeField] private float minEnginePitch = 0.8f;
        [SerializeField] private float maxEnginePitch = 2.1f;

        [Header("Unity Events")]
        public UnityEvent<GameObject> onVehicleEnteredUnity;
        public UnityEvent<GameObject> onVehicleExitedUnity;
        public UnityEvent<GameObject> onNpcEjectedUnity;
        public UnityEvent<VehicleController> onVehicleDestroyedUnity;

        // Static convenience event so Camera/HUD/PlayerController can hook any vehicle without per-car wiring
        public static event Action<VehicleController, GameObject, bool> OnAnyVehicleEnterExit;

        // Instance C# Events
        /// <summary>Fired when a driver enters (true) or exits (false): (vehicle, driver, entered).</summary>
        public event Action<VehicleController, GameObject, bool> OnEnterExitVehicle;

        /// <summary>Fired when an NPC driver is forcibly ejected during a carjacking: (vehicle, npcDriver).</summary>
        public event Action<VehicleController, GameObject> OnNpcEjected;

        /// <summary>Fired when this vehicle is stolen (e.g., carjacked): (vehicle, thief).</summary>
        public event Action<VehicleController, GameObject> OnVehicleStolen;

        /// <summary>Fired when a crime occurs involving this vehicle (e.g. CarTheft).</summary>
        public event Action<CrimeEventData> OnCrimeCommitted;

        /// <summary>Fired when vehicle health changes: (currentHealth, maxHealth).</summary>
        public event Action<float, float> OnHealthChanged;

        /// <summary>Fired when vehicle health reaches 0.</summary>
        public event Action<VehicleController> OnVehicleDestroyed;

        [Header("Suspension & Surface Grip")]
        [SerializeField] private bool autoAddSuspensionPhysics = true;

        private Rigidbody _rb;
        private VehicleSuspensionPhysics _suspensionPhysics;
        private float _surfaceGripMultiplier = 1.0f;
        private float _currentHealth;
        private float _currentSteerInput;
        private float _smoothedSteerAngle;
        private float _currentThrottleInput;
        private float _currentBrakeInput;
        private bool _isHandbraking;

        // Mobile inputs
        private float _mobileSteer;
        private float _mobileThrottle;
        private float _mobileBrake;
        private bool _mobileHandbrake;
        private bool _exitRequestedThisFrame;

        /// <summary>Fired when a tire skids or sprays mud/snow: (wheelWorldPos, slipIntensity).</summary>
        public event Action<Vector3, float> OnTireSkidOrSpray;

        /// <summary>Global event for any vehicle's tire skid/spray: (vehicle, wheelWorldPos, slipIntensity).</summary>
        public static event Action<VehicleController, Vector3, float> OnAnyTireSkidOrSpray;

        /// <summary>Display name of this vehicle.</summary>
        public string VehicleName => vehicleName;

        /// <summary>True if this is a police vehicle.</summary>
        public bool IsPoliceVehicle => isPoliceVehicle;

        /// <summary>Current driver GameObject (player or NPC), or null if parked/empty.</summary>
        public GameObject CurrentDriver { get; private set; }

        /// <summary>True if the current driver is the player.</summary>
        public bool IsPlayerDriving { get; private set; }

        /// <summary>True if an NPC is currently driving this vehicle.</summary>
        public bool HasNpcDriver => CurrentDriver != null && !IsPlayerDriving;

        /// <summary>True if any driver (player or NPC) is inside.</summary>
        public bool IsOccupied => CurrentDriver != null;

        /// <summary>Current vehicle health.</summary>
        public float CurrentHealth => _currentHealth;

        /// <summary>Maximum vehicle health.</summary>
        public float MaxHealth => maxHealth;

        /// <summary>Normalized health in [0, 1].</summary>
        public float HealthNormalized => maxHealth > 0f ? Mathf.Clamp01(_currentHealth / maxHealth) : 0f;

        /// <summary>True if the vehicle has been destroyed.</summary>
        public bool IsDestroyed { get; private set; }

        /// <summary>Current forward/total speed in km/h.</summary>
        public float CurrentSpeedKmh => _rb != null ? _rb.linearVelocity.magnitude * 3.6f : 0f;

        /// <summary>Signed forward speed in m/s.</summary>
        public float ForwardSpeedMs => _rb != null ? Vector3.Dot(_rb.linearVelocity, transform.forward) : 0f;

        /// <summary>Preferred camera follow target.</summary>
        public Transform CameraTarget => cameraFollowTarget != null ? cameraFollowTarget : transform;

        /// <summary>True if all 4 WheelColliders are assigned.</summary>
        public bool HasWheelColliders =>
            frontLeftWheel != null && frontRightWheel != null &&
            rearLeftWheel != null && rearRightWheel != null;

        /// <summary>Current surface grip multiplier (1.0 Summer, 0.65 Monsoon, 0.50 Winter).</summary>
        public float SurfaceGripMultiplier => _surfaceGripMultiplier;

        /// <summary>Current smoothed front steering angle in degrees.</summary>
        public float CurrentSteerAngle => _smoothedSteerAngle;

        /// <summary>Current throttle input in [-1, 1].</summary>
        public float CurrentThrottleInput => _currentThrottleInput;

        /// <summary>True if handbrake is currently applied.</summary>
        public bool IsHandbraking => _isHandbraking;

        public WheelCollider[] GetWheelColliders() => new[] { frontLeftWheel, frontRightWheel, rearLeftWheel, rearRightWheel };
        public Transform[] GetWheelMeshes() => new[] { frontLeftMesh, frontRightMesh, rearLeftMesh, rearRightMesh };

        /// <summary>
        /// Sets the surface grip multiplier (e.g. 1.0 in Summer, 0.65 in Monsoon, 0.50 in Winter).
        /// </summary>
        public void SetSurfaceGripMultiplier(float grip)
        {
            _surfaceGripMultiplier = Mathf.Clamp(grip, 0.1f, 2.0f);
            if (_suspensionPhysics != null)
            {
                _suspensionPhysics.SetSurfaceGripMultiplier(_surfaceGripMultiplier);
            }
        }

        /// <summary>
        /// Sets surface grip multiplier on all active VehicleController instances in the scene.
        /// </summary>
        public static void SetGlobalSurfaceGripMultiplier(float grip)
        {
            VehicleController[] all = FindObjectsByType<VehicleController>(FindObjectsSortMode.None);
            foreach (VehicleController vc in all)
            {
                if (vc != null) vc.SetSurfaceGripMultiplier(grip);
            }
        }

        internal void NotifyTireSkidOrSpray(Vector3 wheelPos, float slipIntensity)
        {
            OnTireSkidOrSpray?.Invoke(wheelPos, slipIntensity);
            OnAnyTireSkidOrSpray?.Invoke(this, wheelPos, slipIntensity);
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.centerOfMass += centerOfMassOffset;
            _currentHealth = maxHealth;

            _suspensionPhysics = GetComponent<VehicleSuspensionPhysics>();
            if (_suspensionPhysics == null && autoAddSuspensionPhysics)
            {
                _suspensionPhysics = gameObject.AddComponent<VehicleSuspensionPhysics>();
            }

            UpdateDamageVisuals();
            SetLightsActive(brakeLights, false);
            SetLightsActive(headlights, false);
        }

        private void Start()
        {
            if (initialNpcDriver != null && !IsOccupied)
            {
                SetNpcDriver(initialNpcDriver);
            }
        }

        private void OnEnable()
        {
            driveMoveAction?.action?.Enable();
            handbrakeAction?.action?.Enable();
            exitVehicleAction?.action?.Enable();
        }

        private void OnDisable()
        {
            driveMoveAction?.action?.Disable();
            handbrakeAction?.action?.Disable();
            exitVehicleAction?.action?.Disable();
        }

        private void Update()
        {
            if (IsDestroyed) return;

            if (IsPlayerDriving)
            {
                ReadPlayerInputs();

                if (WasExitPressedThisFrame())
                {
                    ExitVehicle();
                }
            }
            else if (!HasNpcDriver)
            {
                _currentSteerInput = 0f;
                _currentThrottleInput = 0f;
                _currentBrakeInput = 0.25f; // gentle parking brake
                _isHandbraking = true;
            }

            _exitRequestedThisFrame = false;
            UpdateAudioAndLights();
        }

        private void FixedUpdate()
        {
            if (IsDestroyed) return;

            if (HasWheelColliders)
            {
                ApplyWheelColliderPhysics();
                ApplyAntiRoll(frontLeftWheel, frontRightWheel);
                ApplyAntiRoll(rearLeftWheel, rearRightWheel);
                SyncAllWheelVisuals();
            }
            else
            {
                ApplyArcadePhysics();
            }

            // Extra downforce for GTA-style grip at high speeds
            if (_rb.linearVelocity.sqrMagnitude > 1f)
            {
                _rb.AddForce(-transform.up * (downforce * _rb.linearVelocity.magnitude), ForceMode.Force);
            }
        }

        #region Input Handling (PC + Mobile)

        /// <summary>
        /// Sets all mobile driving inputs at once. Values are combined with PC inputs.
        /// </summary>
        public void SetMobileInput(float steer, float throttle, float brake, bool handbrake)
        {
            _mobileSteer = Mathf.Clamp(steer, -1f, 1f);
            _mobileThrottle = Mathf.Clamp01(throttle);
            _mobileBrake = Mathf.Clamp01(brake);
            _mobileHandbrake = handbrake;
        }

        public void SetMobileSteer(float steer) => _mobileSteer = Mathf.Clamp(steer, -1f, 1f);
        public void SetMobileThrottle(float throttle) => _mobileThrottle = Mathf.Clamp01(throttle);
        public void SetMobileBrake(float brake) => _mobileBrake = Mathf.Clamp01(brake);
        public void SetMobileHandbrake(bool handbrake) => _mobileHandbrake = handbrake;

        /// <summary>
        /// Triggers vehicle exit from a mobile UI button.
        /// </summary>
        public void RequestExitFromUI()
        {
            _exitRequestedThisFrame = true;
        }

        private void ReadPlayerInputs()
        {
            float pcSteer = 0f;
            float pcVertical = 0f;
            bool pcHandbrake = false;

            if (driveMoveAction != null && driveMoveAction.action != null)
            {
                Vector2 move = driveMoveAction.action.ReadValue<Vector2>();
                pcSteer = move.x;
                pcVertical = move.y;
            }
            else
            {
                Keyboard kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) pcSteer -= 1f;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) pcSteer += 1f;
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) pcVertical += 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) pcVertical -= 1f;
                    if (kb.spaceKey.isPressed) pcHandbrake = true;
                }

                Gamepad gp = Gamepad.current;
                if (gp != null)
                {
                    Vector2 stick = gp.leftStick.ReadValue();
                    if (Mathf.Abs(stick.x) > 0.1f) pcSteer = stick.x;
                    float rt = gp.rightTrigger.ReadValue();
                    float lt = gp.leftTrigger.ReadValue();
                    if (rt > 0.05f || lt > 0.05f) pcVertical = rt - lt;
                    if (gp.buttonSouth.isPressed) pcHandbrake = true;
                }
            }

            if (handbrakeAction != null && handbrakeAction.action != null)
            {
                pcHandbrake |= handbrakeAction.action.IsPressed();
            }

            float combinedSteer = Mathf.Clamp(pcSteer + _mobileSteer, -1f, 1f);
            float combinedThrottle = Mathf.Clamp(pcVertical + _mobileThrottle - _mobileBrake, -1f, 1f);

            _currentSteerInput = combinedSteer;

            // Separate throttle vs brake based on current travel direction
            float forwardSpeed = ForwardSpeedMs;
            if (combinedThrottle > 0.05f)
            {
                if (forwardSpeed < -1f)
                {
                    _currentThrottleInput = 0f;
                    _currentBrakeInput = combinedThrottle;
                }
                else
                {
                    _currentThrottleInput = combinedThrottle;
                    _currentBrakeInput = 0f;
                }
            }
            else if (combinedThrottle < -0.05f)
            {
                if (forwardSpeed > 1f)
                {
                    _currentThrottleInput = 0f;
                    _currentBrakeInput = Mathf.Abs(combinedThrottle);
                }
                else
                {
                    _currentThrottleInput = combinedThrottle; // reverse
                    _currentBrakeInput = 0f;
                }
            }
            else
            {
                _currentThrottleInput = 0f;
                _currentBrakeInput = 0f;
            }

            _isHandbraking = pcHandbrake || _mobileHandbrake;
        }

        private bool WasExitPressedThisFrame()
        {
            if (_exitRequestedThisFrame) return true;

            if (exitVehicleAction != null && exitVehicleAction.action != null &&
                exitVehicleAction.action.WasPressedThisFrame())
            {
                return true;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && (kb.fKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame))
            {
                return true;
            }

            Gamepad gp = Gamepad.current;
            if (gp != null && gp.buttonNorth.wasPressedThisFrame)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Allows an external NPC AI script to steer and drive this vehicle.
        /// </summary>
        public void SetNpcDriveInput(float steer, float throttle, float brake, bool handbrake = false)
        {
            if (!HasNpcDriver || IsDestroyed) return;
            _currentSteerInput = Mathf.Clamp(steer, -1f, 1f);
            _currentThrottleInput = Mathf.Clamp(throttle, -1f, 1f);
            _currentBrakeInput = Mathf.Clamp01(brake);
            _isHandbraking = handbrake;
        }

        #endregion

        #region Driving Physics

        private void ApplyWheelColliderPhysics()
        {
            float speedKmh = CurrentSpeedKmh;
            float speedFactor = Mathf.Clamp01(speedKmh / Mathf.Max(1f, maxSpeedKmh));
            float targetSteer = _currentSteerInput * Mathf.Lerp(maxSteerAngle, highSpeedSteerAngle, speedFactor);
            _smoothedSteerAngle = Mathf.Lerp(_smoothedSteerAngle, targetSteer, Time.fixedDeltaTime * steerResponseSpeed);

            frontLeftWheel.steerAngle = _smoothedSteerAngle;
            frontRightWheel.steerAngle = _smoothedSteerAngle;

            // Speed limit check
            float appliedTorque = 0f;
            if (_currentThrottleInput > 0.01f && speedKmh < maxSpeedKmh)
            {
                appliedTorque = _currentThrottleInput * motorTorque;
            }
            else if (_currentThrottleInput < -0.01f && speedKmh < maxReverseSpeedKmh)
            {
                appliedTorque = _currentThrottleInput * motorTorque;
            }

            float frontTorque = 0f;
            float rearTorque = 0f;
            switch (driveType)
            {
                case DriveType.AllWheelDrive:
                    frontTorque = appliedTorque * 0.5f;
                    rearTorque = appliedTorque * 0.5f;
                    break;
                case DriveType.FrontWheelDrive:
                    frontTorque = appliedTorque;
                    break;
                case DriveType.RearWheelDrive:
                    rearTorque = appliedTorque;
                    break;
            }

            frontLeftWheel.motorTorque = frontTorque;
            frontRightWheel.motorTorque = frontTorque;
            rearLeftWheel.motorTorque = rearTorque;
            rearRightWheel.motorTorque = rearTorque;

            float appliedBrake = _currentBrakeInput * brakeTorque;
            float rearBrake = _isHandbraking ? Mathf.Max(appliedBrake, handbrakeTorque) : appliedBrake;

            frontLeftWheel.brakeTorque = appliedBrake;
            frontRightWheel.brakeTorque = appliedBrake;
            rearLeftWheel.brakeTorque = rearBrake;
            rearRightWheel.brakeTorque = rearBrake;
        }

        private void ApplyAntiRoll(WheelCollider leftWheel, WheelCollider rightWheel)
        {
            if (leftWheel == null || rightWheel == null) return;

            float travelL = 1.0f;
            float travelR = 1.0f;

            bool groundedL = leftWheel.GetGroundHit(out WheelHit hitL);
            if (groundedL)
            {
                travelL = (-leftWheel.transform.InverseTransformPoint(hitL.point).y - leftWheel.radius) / leftWheel.suspensionDistance;
            }

            bool groundedR = rightWheel.GetGroundHit(out WheelHit hitR);
            if (groundedR)
            {
                travelR = (-rightWheel.transform.InverseTransformPoint(hitR.point).y - rightWheel.radius) / rightWheel.suspensionDistance;
            }

            float antiRollForce = (travelL - travelR) * antiRollStiffness;
            if (groundedL)
            {
                _rb.AddForceAtPosition(leftWheel.transform.up * -antiRollForce, leftWheel.transform.position);
            }
            if (groundedR)
            {
                _rb.AddForceAtPosition(rightWheel.transform.up * antiRollForce, rightWheel.transform.position);
            }
        }

        private void SyncAllWheelVisuals()
        {
            SyncWheelPose(frontLeftWheel, frontLeftMesh);
            SyncWheelPose(frontRightWheel, frontRightMesh);
            SyncWheelPose(rearLeftWheel, rearLeftMesh);
            SyncWheelPose(rearRightWheel, rearRightMesh);
        }

        private static void SyncWheelPose(WheelCollider col, Transform mesh)
        {
            if (col == null || mesh == null) return;
            col.GetWorldPose(out Vector3 pos, out Quaternion rot);
            mesh.SetPositionAndRotation(pos, rot);
        }

        private void ApplyArcadePhysics()
        {
            float speedKmh = CurrentSpeedKmh;
            float forwardSpeed = ForwardSpeedMs;
            float grip = Mathf.Clamp(_surfaceGripMultiplier, 0.1f, 2f);

            float speedFactor = Mathf.Clamp01(speedKmh / Mathf.Max(1f, maxSpeedKmh));
            float targetSteer = _currentSteerInput * Mathf.Lerp(maxSteerAngle, highSpeedSteerAngle, speedFactor);
            _smoothedSteerAngle = Mathf.Lerp(_smoothedSteerAngle, targetSteer, Time.fixedDeltaTime * steerResponseSpeed);

            if (_currentThrottleInput > 0.01f && speedKmh < maxSpeedKmh)
            {
                _rb.AddForce(transform.forward * (_currentThrottleInput * arcadeAcceleration * Mathf.Lerp(0.65f, 1f, grip)), ForceMode.Acceleration);
            }
            else if (_currentThrottleInput < -0.01f && speedKmh < maxReverseSpeedKmh)
            {
                _rb.AddForce(transform.forward * (_currentThrottleInput * arcadeReverseAcceleration * Mathf.Lerp(0.65f, 1f, grip)), ForceMode.Acceleration);
            }

            if (_currentBrakeInput > 0.01f || _isHandbraking)
            {
                Vector3 horizVel = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);
                float dragFactor = (_isHandbraking ? arcadeBrakeDrag * 1.5f : arcadeBrakeDrag * _currentBrakeInput) * grip;
                _rb.AddForce(-horizVel * dragFactor, ForceMode.Acceleration);
            }

            // Lateral tire grip damping (lower grip = more drift/slide in Monsoon & Winter)
            float lateralVel = Vector3.Dot(_rb.linearVelocity, transform.right);
            float lateralGripFactor = _isHandbraking ? 1.2f : (5.5f * grip);
            _rb.AddForce(-transform.right * (lateralVel * lateralGripFactor), ForceMode.Acceleration);

            if (Mathf.Abs(forwardSpeed) > 0.5f && Mathf.Abs(_currentSteerInput) > 0.01f)
            {
                float dir = forwardSpeed >= 0f ? 1f : -1f;
                float turnScale = Mathf.Lerp(0.55f, 1f, grip);
                float turnAmount = _currentSteerInput * dir * arcadeTurnSpeed * turnScale * Time.fixedDeltaTime;
                Quaternion turnRot = Quaternion.Euler(0f, turnAmount, 0f);
                _rb.MoveRotation(_rb.rotation * turnRot);
            }
        }

        #endregion

        #region Enter / Exit / Steal / NPC Ejection

        /// <summary>
        /// Returns true if a driver can currently enter or steal this vehicle.
        /// </summary>
        public bool CanEnter(GameObject requester)
        {
            if (IsDestroyed || requester == null) return false;
            if (IsPlayerDriving) return false;
            return true;
        }

        /// <summary>
        /// Assigns an NPC driver to this vehicle (e.g., ambient traffic).
        /// </summary>
        public void SetNpcDriver(GameObject npcDriver)
        {
            if (IsDestroyed || npcDriver == null) return;
            CurrentDriver = npcDriver;
            IsPlayerDriving = false;
            AttachDriverToSeat(npcDriver);
            SetLightsActive(headlights, true);
        }

        /// <summary>
        /// Enters a parked vehicle or steals an NPC-driven vehicle (ejecting the NPC driver).
        /// </summary>
        public bool TryEnterOrSteal(GameObject requester, bool isPlayer = true)
        {
            if (!CanEnter(requester)) return false;

            if (HasNpcDriver)
            {
                EjectNpcDriver(requester);
            }

            return EnterVehicle(requester, isPlayer);
        }

        /// <summary>
        /// Places the given driver into this vehicle.
        /// </summary>
        public bool EnterVehicle(GameObject driver, bool isPlayer = true)
        {
            if (IsDestroyed || driver == null || IsOccupied) return false;

            CurrentDriver = driver;
            IsPlayerDriving = isPlayer;

            AttachDriverToSeat(driver);
            SetLightsActive(headlights, true);

            OnEnterExitVehicle?.Invoke(this, driver, true);
            OnAnyVehicleEnterExit?.Invoke(this, driver, true);
            onVehicleEnteredUnity?.Invoke(driver);
            return true;
        }

        /// <summary>
        /// Exits the current driver safely to the side of the vehicle.
        /// </summary>
        public bool ExitVehicle()
        {
            if (!IsOccupied) return false;

            GameObject exitingDriver = CurrentDriver;
            Vector3 exitPos = FindSafeExitPosition();

            DetachDriverFromSeat(exitingDriver, exitPos);

            CurrentDriver = null;
            IsPlayerDriving = false;
            _currentThrottleInput = 0f;
            _currentSteerInput = 0f;
            _mobileSteer = 0f;
            _mobileThrottle = 0f;
            _mobileBrake = 0f;
            _mobileHandbrake = false;

            SetLightsActive(headlights, false);
            SetLightsActive(brakeLights, false);

            OnEnterExitVehicle?.Invoke(this, exitingDriver, false);
            OnAnyVehicleEnterExit?.Invoke(this, exitingDriver, false);
            onVehicleExitedUnity?.Invoke(exitingDriver);
            return true;
        }

        /// <summary>
        /// Forcibly ejects the current NPC driver and raises car-theft crime events.
        /// </summary>
        public GameObject EjectNpcDriver(GameObject thief = null)
        {
            if (!HasNpcDriver) return null;

            GameObject npc = CurrentDriver;
            Vector3 ejectPos = FindSafeExitPosition();
            DetachDriverFromSeat(npc, ejectPos);

            if (npc.TryGetComponent<Rigidbody>(out var npcRb))
            {
                Vector3 ejectDir = (ejectPos - transform.position).normalized + Vector3.up * 0.35f;
                npcRb.AddForce(ejectDir.normalized * npcEjectImpulse, ForceMode.Impulse);
            }

            CurrentDriver = null;
            IsPlayerDriving = false;

            OnNpcEjected?.Invoke(this, npc);
            onNpcEjectedUnity?.Invoke(npc);

            if (thief != null)
            {
                OnVehicleStolen?.Invoke(this, thief);
                CityId city = CityManager.Instance != null ? CityManager.Instance.CurrentCity : CityId.SmallTown;
                var crimeData = new CrimeEventData(
                    CrimeType.CarTheft,
                    transform.position,
                    city,
                    offender: thief,
                    victim: npc,
                    suggestedWantedStars: isPoliceVehicle ? 2 : 1,
                    description: $"Stole {vehicleName}"
                );
                OnCrimeCommitted?.Invoke(crimeData);
                WorldCrimeEvents.RaiseCrimeCommitted(crimeData);
            }

            return npc;
        }

        private void AttachDriverToSeat(GameObject driver)
        {
            Transform seat = driverSeatPoint != null ? driverSeatPoint : transform;

            if (driver.TryGetComponent<CharacterController>(out var cc))
            {
                cc.enabled = false;
            }

            driver.transform.SetParent(seat);
            driver.transform.localPosition = Vector3.zero;
            driver.transform.localRotation = Quaternion.identity;

            if (hideDriverModelWhileInside)
            {
                foreach (var r in driver.GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = false;
                }
            }
        }

        private void DetachDriverFromSeat(GameObject driver, Vector3 worldExitPos)
        {
            if (driver == null) return;

            driver.transform.SetParent(null);
            driver.transform.position = worldExitPos;

            Vector3 flatForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (flatForward.sqrMagnitude > 0.01f)
            {
                driver.transform.rotation = Quaternion.LookRotation(flatForward.normalized, Vector3.up);
            }

            if (hideDriverModelWhileInside)
            {
                foreach (var r in driver.GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = true;
                }
            }

            if (driver.TryGetComponent<CharacterController>(out var cc))
            {
                cc.enabled = true;
            }
        }

        private Vector3 FindSafeExitPosition()
        {
            Vector3[] candidates =
            {
                leftExitPoint != null ? leftExitPoint.position : transform.position - transform.right * 2.1f + Vector3.up * 0.5f,
                rightExitPoint != null ? rightExitPoint.position : transform.position + transform.right * 2.1f + Vector3.up * 0.5f,
                transform.position + Vector3.up * 2.2f
            };

            foreach (Vector3 candidate in candidates)
            {
                if (!Physics.CheckSphere(candidate, exitObstacleCheckRadius, exitObstacleMask, QueryTriggerInteraction.Ignore))
                {
                    return candidate;
                }
            }

            return candidates[0];
        }

        #endregion

        #region Health & Damage

        /// <summary>
        /// Applies damage to the vehicle. Destroys it if health reaches 0.
        /// </summary>
        public void TakeDamage(float amount, GameObject attacker = null)
        {
            if (IsDestroyed || amount <= 0f) return;

            _currentHealth = Mathf.Max(0f, _currentHealth - amount);
            OnHealthChanged?.Invoke(_currentHealth, maxHealth);
            UpdateDamageVisuals();

            if (_currentHealth <= 0f)
            {
                DestroyVehicle();
            }
        }

        /// <summary>
        /// Repairs the vehicle by the given amount.
        /// </summary>
        public void Repair(float amount)
        {
            if (amount <= 0f) return;
            IsDestroyed = false;
            _currentHealth = Mathf.Min(maxHealth, _currentHealth + amount);
            OnHealthChanged?.Invoke(_currentHealth, maxHealth);
            UpdateDamageVisuals();
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (IsDestroyed) return;

            float impactSpeed = collision.relativeVelocity.magnitude;
            if (impactSpeed >= minImpactSpeedForDamage)
            {
                float dmg = (impactSpeed - minImpactSpeedForDamage) * impactDamageMultiplier;
                TakeDamage(dmg);
            }
        }

        private void DestroyVehicle()
        {
            if (IsDestroyed) return;
            IsDestroyed = true;

            if (IsOccupied)
            {
                ExitVehicle();
            }

            if (fireEffect != null) fireEffect.SetActive(true);

            if (explodeOnDestroy)
            {
                if (explosionEffect != null)
                {
                    Instantiate(explosionEffect, transform.position, Quaternion.identity);
                }

                Collider[] hits = Physics.OverlapSphere(transform.position, explosionRadius);
                foreach (Collider hit in hits)
                {
                    if (hit.attachedRigidbody != null && hit.attachedRigidbody != _rb)
                    {
                        hit.attachedRigidbody.AddExplosionForce(explosionForce, transform.position, explosionRadius, 1.0f);
                    }
                }

                _rb.AddForce(Vector3.up * 5f, ForceMode.VelocityChange);
            }

            OnVehicleDestroyed?.Invoke(this);
            onVehicleDestroyedUnity?.Invoke(this);
        }

        private void UpdateDamageVisuals()
        {
            bool showSmoke = _currentHealth <= lowHealthSmokeThreshold && !IsDestroyed;
            if (damageSmokeEffect != null) damageSmokeEffect.SetActive(showSmoke);
            if (fireEffect != null) fireEffect.SetActive(IsDestroyed);
        }

        #endregion

        #region Audio & Lights

        private void UpdateAudioAndLights()
        {
            bool isBraking = (_currentBrakeInput > 0.05f || _isHandbraking) && IsOccupied;
            SetLightsActive(brakeLights, isBraking);

            if (engineAudioSource != null)
            {
                if (IsOccupied && !engineAudioSource.isPlaying)
                {
                    engineAudioSource.Play();
                }
                else if (!IsOccupied && engineAudioSource.isPlaying)
                {
                    engineAudioSource.Stop();
                }

                float speedNorm = Mathf.Clamp01(CurrentSpeedKmh / Mathf.Max(1f, maxSpeedKmh));
                engineAudioSource.pitch = Mathf.Lerp(minEnginePitch, maxEnginePitch, speedNorm);
            }
        }

        private static void SetLightsActive(GameObject[] lights, bool active)
        {
            if (lights == null) return;
            foreach (GameObject go in lights)
            {
                if (go != null && go.activeSelf != active)
                {
                    go.SetActive(active);
                }
            }
        }

        #endregion
    }
}
