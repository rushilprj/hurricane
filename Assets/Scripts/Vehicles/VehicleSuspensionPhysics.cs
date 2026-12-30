using System;
using UnityEngine;

namespace Hurricane.Vehicles
{
    /// <summary>
    /// Full spring-damper suspension physics, anti-roll stabilization, dynamic chassis
    /// pitch/roll/squat/dive, weather-driven surface grip scaling, and tire skid/spray events.
    /// Works with both WheelCollider setups and Arcade raycast suspension fallback.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VehicleController))]
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleSuspensionPhysics : MonoBehaviour
    {
        [Header("Spring-Damper Suspension")]
        [SerializeField] private float suspensionRestLength = 0.35f;
        [SerializeField] private float springStiffness = 28000f;
        [SerializeField] private float damperStrength = 3800f;
        [SerializeField] private float wheelRadius = 0.36f;
        [SerializeField] private LayerMask groundMask = ~0;

        [Header("Anti-Roll Stabilization")]
        [SerializeField] private float frontAntiRollStiffness = 6000f;
        [SerializeField] private float rearAntiRollStiffness = 5000f;

        [Header("Dynamic Chassis Pitch / Roll / Squat / Dive")]
        [Tooltip("Optional visual body root tilted by G-forces without tilting physics colliders.")]
        [SerializeField] private Transform chassisVisualRoot;
        [SerializeField] private float maxPitchAngle = 4.5f;
        [SerializeField] private float maxRollAngle = 5.5f;
        [SerializeField] private float longitudinalPitchGain = 0.32f;
        [SerializeField] private float lateralRollGain = 0.42f;
        [SerializeField] private float chassisTiltResponse = 8f;

        [Header("Surface Grip & Drag")]
        [SerializeField, Range(0.1f, 2f)] private float surfaceGripMultiplier = 1.0f;
        [SerializeField] private float wetOrSnowExtraDrag = 0.35f;

        [Header("Tire Skid / Spray Events")]
        [SerializeField, Range(0.05f, 1.5f)] private float skidSlipThreshold = 0.32f;
        [SerializeField, Min(0.02f)] private float skidEmitInterval = 0.06f;

        [Header("Raycast Suspension Mount Offsets (Used when WheelColliders are unassigned)")]
        [SerializeField] private Vector3 frontLeftOffset = new Vector3(-0.85f, 0.35f, 1.35f);
        [SerializeField] private Vector3 frontRightOffset = new Vector3(0.85f, 0.35f, 1.35f);
        [SerializeField] private Vector3 rearLeftOffset = new Vector3(-0.85f, 0.35f, -1.35f);
        [SerializeField] private Vector3 rearRightOffset = new Vector3(0.85f, 0.35f, -1.35f);

        /// <summary>Fired when a wheel slips/skids or sprays mud/snow: (wheelWorldPos, slipIntensity).</summary>
        public event Action<Vector3, float> OnTireSkidOrSpray;

        /// <summary>Global event for any vehicle's tire skid/spray: (vehicle, wheelWorldPos, slipIntensity).</summary>
        public static event Action<VehicleController, Vector3, float> OnAnyTireSkidOrSpray;

        public float SurfaceGripMultiplier => surfaceGripMultiplier;
        public float CurrentChassisPitch { get; private set; }
        public float CurrentChassisRoll { get; private set; }

        private VehicleController _vehicle;
        private Rigidbody _rb;

        private readonly float[] _prevCompression = new float[4];
        private readonly float[] _compression = new float[4];
        private readonly bool[] _wheelGrounded = new bool[4];
        private readonly Vector3[] _wheelHitPoints = new Vector3[4];
        private readonly float[] _lastSkidTime = new float[4];

        private Vector3 _prevVelocity;
        private float _wheelSpinAngleDeg;
        private Quaternion _chassisInitialLocalRot = Quaternion.identity;
        private float[] _baseWheelColliderForwardStiffness;
        private float[] _baseWheelColliderSidewaysStiffness;

        private void Awake()
        {
            _vehicle = GetComponent<VehicleController>();
            _rb = GetComponent<Rigidbody>();

            if (chassisVisualRoot != null)
            {
                _chassisInitialLocalRot = chassisVisualRoot.localRotation;
            }

            CacheBaseWheelColliderFriction();
        }

        private void OnEnable()
        {
            _prevVelocity = _rb != null ? _rb.linearVelocity : Vector3.zero;
        }

        private void FixedUpdate()
        {
            if (_vehicle == null || _rb == null || _vehicle.IsDestroyed) return;

            if (_vehicle.HasWheelColliders)
            {
                UpdateWheelColliderSuspension();
            }
            else
            {
                SimulateRaycastSuspension();
            }

            UpdateDynamicChassisTilt();
            ApplySurfaceDrag();
        }

        /// <summary>
        /// Sets the surface grip multiplier (e.g. 1.0 Summer, 0.65 Monsoon wet, 0.50 Winter snow/ice).
        /// </summary>
        public void SetSurfaceGripMultiplier(float grip)
        {
            surfaceGripMultiplier = Mathf.Clamp(grip, 0.1f, 2.0f);
            ApplyWheelColliderFriction();
        }

        /// <summary>
        /// Sets surface grip on all active VehicleSuspensionPhysics components in the scene.
        /// </summary>
        public static void SetGlobalSurfaceGripMultiplier(float grip)
        {
            VehicleSuspensionPhysics[] all = FindObjectsByType<VehicleSuspensionPhysics>(FindObjectsSortMode.None);
            foreach (var susp in all)
            {
                if (susp != null) susp.SetSurfaceGripMultiplier(grip);
            }
        }

        private void CacheBaseWheelColliderFriction()
        {
            if (_vehicle == null || !_vehicle.HasWheelColliders) return;

            WheelCollider[] cols = _vehicle.GetWheelColliders();
            _baseWheelColliderForwardStiffness = new float[cols.Length];
            _baseWheelColliderSidewaysStiffness = new float[cols.Length];

            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] == null) continue;
                _baseWheelColliderForwardStiffness[i] = cols[i].forwardFriction.stiffness;
                _baseWheelColliderSidewaysStiffness[i] = cols[i].sidewaysFriction.stiffness;
            }
        }

        private void ApplyWheelColliderFriction()
        {
            if (_vehicle == null || !_vehicle.HasWheelColliders) return;
            if (_baseWheelColliderForwardStiffness == null) CacheBaseWheelColliderFriction();

            WheelCollider[] cols = _vehicle.GetWheelColliders();
            for (int i = 0; i < cols.Length; i++)
            {
                WheelCollider col = cols[i];
                if (col == null) continue;

                WheelFrictionCurve fwd = col.forwardFriction;
                fwd.stiffness = _baseWheelColliderForwardStiffness[i] * surfaceGripMultiplier;
                col.forwardFriction = fwd;

                WheelFrictionCurve side = col.sidewaysFriction;
                side.stiffness = _baseWheelColliderSidewaysStiffness[i] * surfaceGripMultiplier;
                col.sidewaysFriction = side;
            }
        }

        private void UpdateWheelColliderSuspension()
        {
            WheelCollider[] cols = _vehicle.GetWheelColliders();
            for (int i = 0; i < cols.Length; i++)
            {
                WheelCollider col = cols[i];
                if (col == null) continue;

                bool grounded = col.GetGroundHit(out WheelHit hit);
                _wheelGrounded[i] = grounded;

                if (grounded)
                {
                    _wheelHitPoints[i] = hit.point;
                    float travel = (-col.transform.InverseTransformPoint(hit.point).y - col.radius) /
                                   Mathf.Max(0.01f, col.suspensionDistance);
                    _compression[i] = 1f - Mathf.Clamp01(travel);

                    float slip = Mathf.Abs(hit.forwardSlip) + Mathf.Abs(hit.sidewaysSlip);
                    if (_vehicle.IsHandbraking && i >= 2) slip = Mathf.Max(slip, 0.85f);
                    TryEmitSkid(i, hit.point, slip);
                }
                else
                {
                    _compression[i] = 0f;
                }
            }
        }

        private void SimulateRaycastSuspension()
        {
            Vector3[] offsets = { frontLeftOffset, frontRightOffset, rearLeftOffset, rearRightOffset };
            Transform[] meshes = _vehicle.GetWheelMeshes();

            float rayLength = suspensionRestLength + wheelRadius;
            float forwardSpeed = _vehicle.ForwardSpeedMs;
            float spinDelta = (forwardSpeed / Mathf.Max(0.1f, wheelRadius)) * Mathf.Rad2Deg * Time.fixedDeltaTime;
            _wheelSpinAngleDeg = (_wheelSpinAngleDeg + spinDelta) % 360f;

            for (int i = 0; i < 4; i++)
            {
                Vector3 anchorWorld = transform.TransformPoint(offsets[i]);
                bool grounded = Physics.Raycast(anchorWorld, -transform.up, out RaycastHit hit, rayLength, groundMask, QueryTriggerInteraction.Ignore);
                _wheelGrounded[i] = grounded;

                float currentComp = 0f;
                if (grounded)
                {
                    float currentLength = hit.distance - wheelRadius;
                    currentComp = Mathf.Clamp(suspensionRestLength - currentLength, 0f, suspensionRestLength);
                    float compVelocity = (currentComp - _prevCompression[i]) / Time.fixedDeltaTime;
                    float springForce = (currentComp * springStiffness) + (compVelocity * damperStrength);

                    if (springForce > 0f)
                    {
                        _rb.AddForceAtPosition(transform.up * springForce, anchorWorld, ForceMode.Force);
                    }

                    _wheelHitPoints[i] = hit.point;
                }

                _prevCompression[i] = _compression[i];
                _compression[i] = currentComp / Mathf.Max(0.01f, suspensionRestLength);

                // Update visual wheel mesh travel, steering, and spin
                if (meshes != null && i < meshes.Length && meshes[i] != null)
                {
                    float visualTravel = grounded ? (hit.distance - wheelRadius) : suspensionRestLength;
                    Vector3 wheelLocalPos = offsets[i] - new Vector3(0f, visualTravel, 0f);
                    meshes[i].localPosition = wheelLocalPos;

                    float steerAngle = (i < 2) ? _vehicle.CurrentSteerAngle : 0f;
                    meshes[i].localRotation = Quaternion.Euler(_wheelSpinAngleDeg, steerAngle, 0f);
                }
            }

            // Anti-roll bars (front 0-1, rear 2-3)
            ApplyRaycastAntiRoll(0, 1, offsets[0], offsets[1], frontAntiRollStiffness);
            ApplyRaycastAntiRoll(2, 3, offsets[2], offsets[3], rearAntiRollStiffness);

            // Slip estimation for tire skid/spray events in arcade mode
            if (_vehicle.IsOccupied)
            {
                Vector3 localVel = transform.InverseTransformDirection(_rb.linearVelocity);
                float lateralSlip = Mathf.Abs(localVel.x) * 0.14f / Mathf.Max(0.25f, surfaceGripMultiplier);
                float throttleSlip = (_vehicle.IsHandbraking && _vehicle.CurrentSpeedKmh > 8f) ? 0.9f : 0f;
                float accelSlip = (Mathf.Abs(_vehicle.CurrentThrottleInput) > 0.8f && _vehicle.CurrentSpeedKmh < 20f && surfaceGripMultiplier < 0.8f) ? 0.55f : 0f;
                float totalSlip = Mathf.Max(lateralSlip, Mathf.Max(throttleSlip, accelSlip));

                for (int i = 0; i < 4; i++)
                {
                    if (_wheelGrounded[i])
                    {
                        float wheelSlip = (i >= 2 && _vehicle.IsHandbraking) ? Mathf.Max(totalSlip, 0.95f) : totalSlip;
                        TryEmitSkid(i, _wheelHitPoints[i], wheelSlip);
                    }
                }
            }
        }

        private void ApplyRaycastAntiRoll(int leftIdx, int rightIdx, Vector3 leftOffset, Vector3 rightOffset, float stiffness)
        {
            if (!_wheelGrounded[leftIdx] && !_wheelGrounded[rightIdx]) return;

            float diff = _compression[leftIdx] - _compression[rightIdx];
            float force = diff * stiffness;

            if (_wheelGrounded[leftIdx])
            {
                _rb.AddForceAtPosition(transform.up * -force, transform.TransformPoint(leftOffset), ForceMode.Force);
            }
            if (_wheelGrounded[rightIdx])
            {
                _rb.AddForceAtPosition(transform.up * force, transform.TransformPoint(rightOffset), ForceMode.Force);
            }
        }

        private void UpdateDynamicChassisTilt()
        {
            Vector3 currentVel = _rb.linearVelocity;
            Vector3 accelWorld = (currentVel - _prevVelocity) / Time.fixedDeltaTime;
            _prevVelocity = currentVel;

            float forwardAccel = Vector3.Dot(accelWorld, transform.forward);
            float lateralAccel = Vector3.Dot(accelWorld, transform.right);

            // Squat (nose up -> negative X pitch) on acceleration, Dive (nose down -> positive X pitch) on braking
            float targetPitch = Mathf.Clamp(-forwardAccel * longitudinalPitchGain, -maxPitchAngle, maxPitchAngle);
            // Roll outward when cornering
            float targetRoll = Mathf.Clamp(lateralAccel * lateralRollGain, -maxRollAngle, maxRollAngle);

            CurrentChassisPitch = Mathf.Lerp(CurrentChassisPitch, targetPitch, Time.fixedDeltaTime * chassisTiltResponse);
            CurrentChassisRoll = Mathf.Lerp(CurrentChassisRoll, targetRoll, Time.fixedDeltaTime * chassisTiltResponse);

            if (chassisVisualRoot != null)
            {
                chassisVisualRoot.localRotation = _chassisInitialLocalRot * Quaternion.Euler(CurrentChassisPitch, 0f, CurrentChassisRoll);
            }
        }

        private void ApplySurfaceDrag()
        {
            if (surfaceGripMultiplier < 0.99f && _rb.linearVelocity.sqrMagnitude > 0.5f)
            {
                float extraDrag = (1f - surfaceGripMultiplier) * wetOrSnowExtraDrag;
                Vector3 horizVel = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);
                _rb.AddForce(-horizVel * extraDrag, ForceMode.Acceleration);
            }
        }

        private void TryEmitSkid(int wheelIndex, Vector3 worldPos, float slipIntensity)
        {
            if (slipIntensity < skidSlipThreshold) return;
            if (Time.time - _lastSkidTime[wheelIndex] < skidEmitInterval) return;

            _lastSkidTime[wheelIndex] = Time.time;
            float clampedSlip = Mathf.Clamp01(slipIntensity);

            OnTireSkidOrSpray?.Invoke(worldPos, clampedSlip);
            OnAnyTireSkidOrSpray?.Invoke(_vehicle, worldPos, clampedSlip);
            _vehicle.NotifyTireSkidOrSpray(worldPos, clampedSlip);
        }
    }
}
