using System;
using UnityEngine;
using UnityEngine.Events;
using Hurricane.Vehicles;

namespace Hurricane.World
{
    /// <summary>
    /// Outcome of a player's attempt to cross a city border gate.
    /// </summary>
    public enum BorderDenyReason
    {
        None = 0,
        NoPassport = 1,
        WantedFiveStarsNeedsVpn = 2,
        InsufficientFundsForToll = 3
    }

    /// <summary>
    /// Detailed result payload emitted by TollBorderGate on every crossing attempt.
    /// </summary>
    [Serializable]
    public struct BorderCrossAttemptResult
    {
        public bool allowed;
        public BorderDenyReason denyReason;
        public CityId fromCity;
        public CityId toCity;
        public int tollCharged;
        public bool usedVpnEscape;
        public int wantedStars;
        public string message;
    }

    /// <summary>
    /// Border checkpoint between two cities.
    /// Enforces passport ownership, deducts automatic toll tax, and performs a 5-star VPN escape check.
    /// </summary>
    [DisallowMultipleComponent]
    public class TollBorderGate : MonoBehaviour
    {
        [Header("Border Route")]
        [SerializeField] private CityId fromCity = CityId.SmallTown;
        [SerializeField] private CityId destinationCity = CityId.MidTierCity;
        [SerializeField, Min(0)] private int tollTaxAmount = 50;
        [SerializeField, Min(1)] private int vpnRequiredWantedStars = 5;

        [Header("Gate Physical Setup (Optional)")]
        [Tooltip("Rotating barrier arm transform (rotates around local Z or X when opened).")]
        [SerializeField] private Transform barrierArm;
        [SerializeField] private Vector3 barrierOpenEulerOffset = new Vector3(0f, 0f, -80f);
        [SerializeField] private float barrierMoveSpeed = 6f;
        [SerializeField] private float autoCloseDelay = 4f;

        [Tooltip("Solid collider that physically blocks passage when the gate is closed.")]
        [SerializeField] private Collider physicalBlockerCollider;

        [Tooltip("Trigger collider that detects approaching player or player-driven vehicle.")]
        [SerializeField] private Collider approachTriggerCollider;

        [SerializeField] private float attemptCooldownSeconds = 1.5f;

        [Header("Standalone Fallback Overrides (Used only if external providers are not bound)")]
        [SerializeField] private bool fallbackHasPassport = false;
        [SerializeField, Range(0, 5)] private int fallbackWantedStars = 0;
        [SerializeField] private bool fallbackHasActiveVpn = false;
        [SerializeField] private bool fallbackAllowTollPayment = true;

        [Header("Unity Events")]
        public UnityEvent<BorderCrossAttemptResult> onBorderCrossAttemptUnity;
        public UnityEvent onGateOpenedUnity;
        public UnityEvent<string> onGateBlockedUnity;
        public UnityEvent onVpnEscapeRequiredUnity;
        public UnityEvent onVpnEscapeSucceededUnity;

        // External system hooks (wired by GameManager / WantedSystem / PhoneAndPassportSystem)
        public static Func<bool> HasPassportProvider;
        public static Func<int> WantedLevelProvider;
        public static Func<bool> HasActiveVpnProvider;
        public static Func<int, bool> TrySpendCashProvider;
        public static Action ConsumeVpnProvider;

        /// <summary>Global event raised whenever any TollBorderGate evaluates a crossing attempt.</summary>
        public static event Action<TollBorderGate, BorderCrossAttemptResult> OnAnyBorderCrossAttempt;

        /// <summary>Instance event raised when a crossing attempt is evaluated at this gate.</summary>
        public event Action<BorderCrossAttemptResult> OnBorderCrossAttempt;

        /// <summary>Raised when a 5-star player tries to cross without an active VPN.</summary>
        public event Action<TollBorderGate, CityId> OnVpnEscapeRequired;

        /// <summary>Raised when a 5-star player successfully escapes across the border using an active VPN.</summary>
        public event Action<TollBorderGate, CityId> OnVpnEscapeSucceeded;

        public CityId FromCity => fromCity;
        public CityId DestinationCity => destinationCity;
        public int TollTaxAmount => tollTaxAmount;
        public bool IsOpen { get; private set; }

        private Quaternion _closedRotation;
        private Quaternion _openRotation;
        private float _closeTimer;
        private float _lastAttemptTime = -10f;

        private void Awake()
        {
            if (barrierArm != null)
            {
                _closedRotation = barrierArm.localRotation;
                _openRotation = _closedRotation * Quaternion.Euler(barrierOpenEulerOffset);
            }

            SetGateOpen(false, immediate: true);
        }

        private void Update()
        {
            if (barrierArm != null)
            {
                Quaternion target = IsOpen ? _openRotation : _closedRotation;
                barrierArm.localRotation = Quaternion.Slerp(barrierArm.localRotation, target, Time.deltaTime * barrierMoveSpeed);
            }

            if (IsOpen && autoCloseDelay > 0f)
            {
                _closeTimer -= Time.deltaTime;
                if (_closeTimer <= 0f)
                {
                    SetGateOpen(false);
                }
            }
        }

        /// <summary>
        /// Evaluates passport, 5-star VPN escape, and toll tax for crossing this border.
        /// Can be called directly by UI/Missions or automatically via the approach trigger.
        /// </summary>
        public BorderCrossAttemptResult TryCrossBorder(GameObject traveler = null)
        {
            bool hasPassport = HasPassportProvider != null ? HasPassportProvider() : fallbackHasPassport;
            int wantedStars = WantedLevelProvider != null ? WantedLevelProvider() : fallbackWantedStars;
            bool hasVpn = HasActiveVpnProvider != null ? HasActiveVpnProvider() : fallbackHasActiveVpn;

            BorderCrossAttemptResult result = new BorderCrossAttemptResult
            {
                fromCity = fromCity,
                toCity = destinationCity,
                wantedStars = wantedStars,
                tollCharged = 0,
                usedVpnEscape = false
            };

            // 1. Passport check
            if (!hasPassport)
            {
                result.allowed = false;
                result.denyReason = BorderDenyReason.NoPassport;
                result.message = "Entry denied: A valid Passport is required to cross the city border.";
                EmitAttempt(result);
                SetGateOpen(false);
                onGateBlockedUnity?.Invoke(result.message);
                return result;
            }

            // 2. 5-Star Wanted Level -> VPN escape check
            bool usedVpn = false;
            if (wantedStars >= vpnRequiredWantedStars)
            {
                if (!hasVpn)
                {
                    result.allowed = false;
                    result.denyReason = BorderDenyReason.WantedFiveStarsNeedsVpn;
                    result.message = "Entry blocked: 5-Star Wanted! Activate a $300 VPN to mask your location and escape.";
                    EmitAttempt(result);
                    SetGateOpen(false);
                    OnVpnEscapeRequired?.Invoke(this, destinationCity);
                    onVpnEscapeRequiredUnity?.Invoke();
                    onGateBlockedUnity?.Invoke(result.message);
                    return result;
                }

                usedVpn = true;
            }

            // 3. Automatic toll tax deduction
            if (tollTaxAmount > 0)
            {
                bool paid = TrySpendCashProvider != null
                    ? TrySpendCashProvider(tollTaxAmount)
                    : fallbackAllowTollPayment;

                if (!paid)
                {
                    result.allowed = false;
                    result.denyReason = BorderDenyReason.InsufficientFundsForToll;
                    result.message = $"Entry denied: Insufficient cash for ${tollTaxAmount} border toll.";
                    EmitAttempt(result);
                    SetGateOpen(false);
                    onGateBlockedUnity?.Invoke(result.message);
                    return result;
                }

                result.tollCharged = tollTaxAmount;
            }

            // 4. Allowed! Consume VPN if used for 5-star escape and update city
            if (usedVpn)
            {
                ConsumeVpnProvider?.Invoke();
                result.usedVpnEscape = true;
                OnVpnEscapeSucceeded?.Invoke(this, destinationCity);
                onVpnEscapeSucceededUnity?.Invoke();
            }

            result.allowed = true;
            result.denyReason = BorderDenyReason.None;
            result.message = usedVpn
                ? $"VPN Escape active! Toll ${result.tollCharged} paid. Entering {destinationCity}."
                : $"Passport verified. Toll ${result.tollCharged} paid. Welcome to {destinationCity}.";

            SetGateOpen(true);
            if (CityManager.Instance != null)
            {
                CityManager.Instance.SetCurrentCity(destinationCity);
            }

            EmitAttempt(result);
            onGateOpenedUnity?.Invoke();
            return result;
        }

        private void EmitAttempt(BorderCrossAttemptResult result)
        {
            OnBorderCrossAttempt?.Invoke(result);
            OnAnyBorderCrossAttempt?.Invoke(this, result);
            onBorderCrossAttemptUnity?.Invoke(result);
        }

        /// <summary>
        /// Opens or closes the physical gate blocker and resets the auto-close timer.
        /// </summary>
        public void SetGateOpen(bool open, bool immediate = false)
        {
            IsOpen = open;
            if (open)
            {
                _closeTimer = autoCloseDelay;
            }

            if (physicalBlockerCollider != null)
            {
                physicalBlockerCollider.enabled = !open;
            }

            if (immediate && barrierArm != null)
            {
                barrierArm.localRotation = open ? _openRotation : _closedRotation;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (Time.time - _lastAttemptTime < attemptCooldownSeconds) return;
            if (!IsPlayerOrPlayerVehicle(other, out GameObject traveler)) return;

            _lastAttemptTime = Time.time;
            TryCrossBorder(traveler);
        }

        private static bool IsPlayerOrPlayerVehicle(Collider other, out GameObject traveler)
        {
            traveler = null;
            if (other == null) return false;

            if (other.CompareTag("Player"))
            {
                traveler = other.gameObject;
                return true;
            }

            VehicleController vehicle = other.GetComponentInParent<VehicleController>();
            if (vehicle != null && vehicle.IsPlayerDriving)
            {
                traveler = vehicle.CurrentDriver != null ? vehicle.CurrentDriver : vehicle.gameObject;
                return true;
            }

            return false;
        }
    }
}
