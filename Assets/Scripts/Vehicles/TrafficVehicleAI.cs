using System.Collections.Generic;
using UnityEngine;
using Hurricane.World;

namespace Hurricane.Vehicles
{
    /// <summary>
    /// Autonomous NPC traffic driver for VehicleController cars with an NPC driver.
    /// Follows road waypoint loops, yields to vehicles/pedestrians ahead and Red TrafficSignals
    /// in Galaxy City, and automatically disables itself when the NPC is ejected or the car is stolen.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VehicleController))]
    public class TrafficVehicleAI : MonoBehaviour
    {
        [Header("Waypoints")]
        [SerializeField] private List<Transform> waypointTransforms = new List<Transform>();
        [SerializeField] private bool loopWaypoints = true;
        [SerializeField, Min(1f)] private float waypointReachRadius = 5.5f;

        [Header("Driving Behavior")]
        [SerializeField, Min(5f)] private float cruiseSpeedKmh = 38f;
        [SerializeField, Min(5f)] private float corneringSpeedKmh = 20f;
        [SerializeField] private float fullSteerAngleDeg = 35f;
        [SerializeField] private float steerSmoothing = 6f;

        [Header("Obstacle & Traffic Signal Detection")]
        [SerializeField] private float obstacleDetectDistance = 12f;
        [SerializeField] private float hardStopDistance = 4.5f;
        [SerializeField] private float sensorRadius = 1.0f;
        [SerializeField] private float sensorHeightOffset = 0.85f;
        [SerializeField] private LayerMask obstacleMask = ~0;

        [SerializeField] private float signalDetectDistance = 16f;
        [SerializeField] private bool obeySignalsOnlyInGalaxyCity = true;

        private VehicleController _vehicle;
        private readonly List<Vector3> _waypoints = new List<Vector3>();
        private int _currentWaypointIndex;
        private float _smoothedSteer;
        private TrafficSignal[] _cachedSignals;
        private float _nextSignalCacheTime;

        public int CurrentWaypointIndex => _currentWaypointIndex;
        public IReadOnlyList<Vector3> Waypoints => _waypoints;

        private void Awake()
        {
            _vehicle = GetComponent<VehicleController>();
            RebuildWaypointsFromTransforms();
        }

        private void OnEnable()
        {
            if (_vehicle != null)
            {
                _vehicle.OnNpcEjected += HandleNpcEjected;
                _vehicle.OnVehicleStolen += HandleVehicleStolen;
                _vehicle.OnEnterExitVehicle += HandleEnterExit;
            }
        }

        private void OnDisable()
        {
            if (_vehicle != null)
            {
                _vehicle.OnNpcEjected -= HandleNpcEjected;
                _vehicle.OnVehicleStolen -= HandleVehicleStolen;
                _vehicle.OnEnterExitVehicle -= HandleEnterExit;
            }
        }

        private void Start()
        {
            RefreshSignalCache();
        }

        /// <summary>
        /// Assigns a list of world-space road waypoints for this traffic vehicle to follow.
        /// </summary>
        public void SetWaypoints(List<Vector3> points, bool loop = true)
        {
            _waypoints.Clear();
            if (points != null)
            {
                _waypoints.AddRange(points);
            }
            loopWaypoints = loop;
            _currentWaypointIndex = 0;
        }

        /// <summary>
        /// Assigns a list of Transform waypoints for this traffic vehicle to follow.
        /// </summary>
        public void SetWaypointTransforms(List<Transform> transforms, bool loop = true)
        {
            waypointTransforms = transforms ?? new List<Transform>();
            loopWaypoints = loop;
            RebuildWaypointsFromTransforms();
        }

        private void RebuildWaypointsFromTransforms()
        {
            if (waypointTransforms == null || waypointTransforms.Count == 0) return;

            _waypoints.Clear();
            foreach (Transform t in waypointTransforms)
            {
                if (t != null)
                {
                    _waypoints.Add(t.position);
                }
            }
            _currentWaypointIndex = 0;
        }

        private void FixedUpdate()
        {
            if (_vehicle == null || _vehicle.IsDestroyed) return;

            if (_vehicle.IsPlayerDriving)
            {
                enabled = false;
                return;
            }

            if (!_vehicle.HasNpcDriver)
            {
                _vehicle.SetNpcDriveInput(0f, 0f, 0.5f, handbrake: true);
                return;
            }

            if (_waypoints.Count == 0)
            {
                _vehicle.SetNpcDriveInput(0f, 0f, 0.5f, handbrake: true);
                return;
            }

            Vector3 targetPos = _waypoints[_currentWaypointIndex];
            Vector3 toTarget = targetPos - transform.position;
            toTarget.y = 0f;

            if (toTarget.magnitude <= waypointReachRadius)
            {
                AdvanceWaypoint();
                targetPos = _waypoints[_currentWaypointIndex];
                toTarget = targetPos - transform.position;
                toTarget.y = 0f;
            }

            // Compute steering
            float signedAngle = toTarget.sqrMagnitude > 0.01f
                ? Vector3.SignedAngle(transform.forward, toTarget.normalized, Vector3.up)
                : 0f;

            float targetSteer = Mathf.Clamp(signedAngle / Mathf.Max(5f, fullSteerAngleDeg), -1f, 1f);
            _smoothedSteer = Mathf.Lerp(_smoothedSteer, targetSteer, Time.fixedDeltaTime * steerSmoothing);

            // Base target speed (slower on sharp turns)
            float turnRatio = Mathf.Abs(_smoothedSteer);
            float desiredSpeedKmh = Mathf.Lerp(cruiseSpeedKmh, corneringSpeedKmh, turnRatio);

            // Check obstacles & red traffic lights
            bool mustStop = false;
            float speedLimitFactor = 1f;

            if (CheckObstacleAhead(out float obstacleDist))
            {
                if (obstacleDist <= hardStopDistance)
                {
                    mustStop = true;
                }
                else
                {
                    float t = Mathf.InverseLerp(hardStopDistance, obstacleDetectDistance, obstacleDist);
                    speedLimitFactor = Mathf.Min(speedLimitFactor, t);
                }
            }

            if (!mustStop && CheckRedTrafficSignalAhead(out float signalDist))
            {
                if (signalDist <= hardStopDistance + 2.5f)
                {
                    mustStop = true;
                }
                else
                {
                    float t = Mathf.InverseLerp(hardStopDistance + 2.5f, signalDetectDistance, signalDist);
                    speedLimitFactor = Mathf.Min(speedLimitFactor, t * 0.65f);
                }
            }

            if (mustStop)
            {
                _vehicle.SetNpcDriveInput(_smoothedSteer, 0f, 1f, handbrake: true);
                return;
            }

            desiredSpeedKmh *= speedLimitFactor;
            float currentSpeedKmh = _vehicle.CurrentSpeedKmh;

            float throttle = 0f;
            float brake = 0f;
            if (currentSpeedKmh < desiredSpeedKmh - 1.5f)
            {
                throttle = Mathf.Clamp01((desiredSpeedKmh - currentSpeedKmh) / 15f);
                throttle = Mathf.Max(throttle, 0.35f);
            }
            else if (currentSpeedKmh > desiredSpeedKmh + 3f)
            {
                brake = Mathf.Clamp01((currentSpeedKmh - desiredSpeedKmh) / 20f);
            }

            _vehicle.SetNpcDriveInput(_smoothedSteer, throttle, brake, handbrake: false);
        }

        private void AdvanceWaypoint()
        {
            if (_waypoints.Count == 0) return;

            if (_currentWaypointIndex + 1 < _waypoints.Count)
            {
                _currentWaypointIndex++;
            }
            else if (loopWaypoints)
            {
                _currentWaypointIndex = 0;
            }
        }

        private bool CheckObstacleAhead(out float closestDistance)
        {
            closestDistance = float.MaxValue;
            Vector3 origin = transform.position + Vector3.up * sensorHeightOffset + transform.forward * 1.6f;

            RaycastHit[] hits = Physics.SphereCastAll(origin, sensorRadius, transform.forward, obstacleDetectDistance, obstacleMask, QueryTriggerInteraction.Ignore);
            bool found = false;

            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == null) continue;
                if (hit.collider.transform.IsChildOf(transform)) continue;

                // React to other vehicles, player, or solid obstacles
                bool isVehicleOrPlayer = hit.collider.CompareTag("Player") ||
                                         hit.collider.GetComponentInParent<VehicleController>() != null ||
                                         hit.collider.GetComponentInParent<CharacterController>() != null;

                if (!isVehicleOrPlayer && hit.collider.isTrigger) continue;

                if (hit.distance < closestDistance)
                {
                    closestDistance = hit.distance;
                    found = true;
                }
            }

            return found;
        }

        private bool CheckRedTrafficSignalAhead(out float closestSignalDist)
        {
            closestSignalDist = float.MaxValue;

            if (obeySignalsOnlyInGalaxyCity && CityManager.Instance != null)
            {
                CityRegion region = CityManager.Instance.GetRegionAtPosition(transform.position);
                CityId activeCity = region != null ? region.CityId : CityManager.Instance.CurrentCity;
                if (activeCity != CityId.GalaxyCity) return false;
            }

            if (Time.time >= _nextSignalCacheTime)
            {
                RefreshSignalCache();
            }

            if (_cachedSignals == null || _cachedSignals.Length == 0) return false;

            bool foundRed = false;
            foreach (TrafficSignal signal in _cachedSignals)
            {
                if (signal == null || signal.CurrentState != TrafficLightState.Red) continue;

                Vector3 toSignal = signal.transform.position - transform.position;
                toSignal.y = 0f;
                float dist = toSignal.magnitude;

                if (dist > signalDetectDistance || dist < 0.5f) continue;

                float dot = Vector3.Dot(transform.forward, toSignal / dist);
                if (dot < 0.6f) continue;

                if (dist < closestSignalDist)
                {
                    closestSignalDist = dist;
                    foundRed = true;
                }
            }

            return foundRed;
        }

        private void RefreshSignalCache()
        {
            _cachedSignals = FindObjectsByType<TrafficSignal>(FindObjectsSortMode.None);
            _nextSignalCacheTime = Time.time + 5f;
        }

        private void HandleNpcEjected(VehicleController vc, GameObject npc)
        {
            enabled = false;
        }

        private void HandleVehicleStolen(VehicleController vc, GameObject thief)
        {
            enabled = false;
        }

        private void HandleEnterExit(VehicleController vc, GameObject driver, bool entered)
        {
            if (entered && vc != null && vc.IsPlayerDriving)
            {
                enabled = false;
            }
        }
    }
}
