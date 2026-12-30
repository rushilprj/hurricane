using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Hurricane.Vehicles;

namespace Hurricane.World
{
    /// <summary>
    /// Traffic light signal phases.
    /// </summary>
    public enum TrafficLightState
    {
        Green = 0,
        Yellow = 1,
        Red = 2
    }

    /// <summary>
    /// Controls a Red/Yellow/Green traffic light cycle (primarily in Galaxy City)
    /// and detects player-driven vehicles running a red light, raising crime/wanted events.
    /// </summary>
    [DisallowMultipleComponent]
    public class TrafficSignal : MonoBehaviour
    {
        [Header("Signal Timing (Seconds)")]
        [SerializeField] private TrafficLightState startingState = TrafficLightState.Green;
        [SerializeField, Min(1f)] private float greenDuration = 10f;
        [SerializeField, Min(0.5f)] private float yellowDuration = 3f;
        [SerializeField, Min(1f)] private float redDuration = 10f;
        [SerializeField, Min(0f)] private float initialCycleOffset = 0f;

        [Header("Galaxy City Enforcement")]
        [Tooltip("If true, red-light violations are only enforced when the player is in Galaxy City.")]
        [SerializeField] private bool enforceOnlyInGalaxyCity = true;
        [SerializeField] private float minViolationSpeedMs = 2.0f;
        [SerializeField] private float violationCooldownSeconds = 5.0f;
        [SerializeField] private int redLightWantedStars = 1;

        [Tooltip("Optional: if true, only triggers when vehicle travels roughly in this transform's forward direction.")]
        [SerializeField] private bool checkTravelDirection = false;
        [SerializeField, Range(0f, 1f)] private float minForwardDot = 0.25f;

        [Header("Visual Indicators (Optional)")]
        [SerializeField] private GameObject redLightObject;
        [SerializeField] private GameObject yellowLightObject;
        [SerializeField] private GameObject greenLightObject;
        [SerializeField] private Light signalPointLight;

        [Header("Unity Events")]
        public UnityEvent<TrafficLightState> onSignalStateChangedUnity;
        public UnityEvent<VehicleController> onRedLightRunUnity;

        /// <summary>Fired whenever the signal changes phase.</summary>
        public event Action<TrafficSignal, TrafficLightState> OnSignalStateChanged;

        /// <summary>Fired when a player-driven vehicle runs a red light at this signal.</summary>
        public event Action<TrafficSignal, VehicleController> OnRedLightRun;

        /// <summary>Crime event raised when a red light is run.</summary>
        public event Action<CrimeEventData> OnCrimeCommitted;

        /// <summary>Current phase of this traffic signal.</summary>
        public TrafficLightState CurrentState { get; private set; }

        private float _stateTimer;
        private readonly Dictionary<int, float> _lastViolationByVehicleId = new Dictionary<int, float>();

        private void Start()
        {
            CurrentState = startingState;
            _stateTimer = GetDurationForState(CurrentState);

            if (initialCycleOffset > 0f)
            {
                AdvanceCycle(initialCycleOffset);
            }

            ApplyVisuals();
            OnSignalStateChanged?.Invoke(this, CurrentState);
            onSignalStateChangedUnity?.Invoke(CurrentState);
        }

        private void Update()
        {
            AdvanceCycle(Time.deltaTime);
        }

        private void AdvanceCycle(float deltaTime)
        {
            _stateTimer -= deltaTime;
            while (_stateTimer <= 0f)
            {
                TrafficLightState next = CurrentState switch
                {
                    TrafficLightState.Green => TrafficLightState.Yellow,
                    TrafficLightState.Yellow => TrafficLightState.Red,
                    TrafficLightState.Red => TrafficLightState.Green,
                    _ => TrafficLightState.Green
                };

                CurrentState = next;
                _stateTimer += GetDurationForState(next);
                ApplyVisuals();
                OnSignalStateChanged?.Invoke(this, CurrentState);
                onSignalStateChangedUnity?.Invoke(CurrentState);
            }
        }

        /// <summary>
        /// Forces the signal to a specific state immediately (useful for missions or synchronization).
        /// </summary>
        public void SetState(TrafficLightState newState)
        {
            CurrentState = newState;
            _stateTimer = GetDurationForState(newState);
            ApplyVisuals();
            OnSignalStateChanged?.Invoke(this, CurrentState);
            onSignalStateChangedUnity?.Invoke(CurrentState);
        }

        private float GetDurationForState(TrafficLightState state)
        {
            return state switch
            {
                TrafficLightState.Green => greenDuration,
                TrafficLightState.Yellow => yellowDuration,
                TrafficLightState.Red => redDuration,
                _ => greenDuration
            };
        }

        private void ApplyVisuals()
        {
            if (redLightObject != null) redLightObject.SetActive(CurrentState == TrafficLightState.Red);
            if (yellowLightObject != null) yellowLightObject.SetActive(CurrentState == TrafficLightState.Yellow);
            if (greenLightObject != null) greenLightObject.SetActive(CurrentState == TrafficLightState.Green);

            if (signalPointLight != null)
            {
                signalPointLight.color = CurrentState switch
                {
                    TrafficLightState.Red => Color.red,
                    TrafficLightState.Yellow => Color.yellow,
                    TrafficLightState.Green => Color.green,
                    _ => Color.white
                };
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (CurrentState != TrafficLightState.Red) return;

            if (enforceOnlyInGalaxyCity && CityManager.Instance != null &&
                CityManager.Instance.CurrentCity != CityId.GalaxyCity)
            {
                return;
            }

            VehicleController vehicle = other.GetComponentInParent<VehicleController>();
            if (vehicle == null || !vehicle.IsPlayerDriving) return;

            if (vehicle.ForwardSpeedMs < minViolationSpeedMs && vehicle.CurrentSpeedKmh < minViolationSpeedMs * 3.6f)
            {
                return;
            }

            if (checkTravelDirection)
            {
                float dot = Vector3.Dot(vehicle.transform.forward, transform.forward);
                if (dot < minForwardDot) return;
            }

            int id = vehicle.GetInstanceID();
            if (_lastViolationByVehicleId.TryGetValue(id, out float lastTime) &&
                Time.time - lastTime < violationCooldownSeconds)
            {
                return;
            }

            _lastViolationByVehicleId[id] = Time.time;

            OnRedLightRun?.Invoke(this, vehicle);
            onRedLightRunUnity?.Invoke(vehicle);

            CityId city = CityManager.Instance != null ? CityManager.Instance.CurrentCity : CityId.GalaxyCity;
            var crime = new CrimeEventData(
                CrimeType.RedLightViolation,
                transform.position,
                city,
                offender: vehicle.CurrentDriver != null ? vehicle.CurrentDriver : vehicle.gameObject,
                victim: null,
                suggestedWantedStars: redLightWantedStars,
                description: "Ran a red traffic light in Galaxy City"
            );

            OnCrimeCommitted?.Invoke(crime);
            WorldCrimeEvents.RaiseCrimeCommitted(crime);
        }
    }
}
