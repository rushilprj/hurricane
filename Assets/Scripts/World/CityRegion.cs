using System;
using UnityEngine;

namespace Hurricane.World
{
    /// <summary>
    /// Identifiers for the three main regions in the game world.
    /// </summary>
    public enum CityId
    {
        SmallTown = 0,   // Gavn (Low Threat)
        MidTierCity = 1, // Mid-Tier City (Medium Threat)
        GalaxyCity = 2   // Big City / London-style (High Threat)
    }

    /// <summary>
    /// Regional law-enforcement and crime threat level.
    /// </summary>
    public enum ThreatLevel
    {
        Low = 0,
        Medium = 1,
        High = 2
    }

    /// <summary>
    /// Defines a city region volume and its metadata (threat level, police response, traffic rules).
    /// Attach to a GameObject with a trigger Collider (e.g., BoxCollider) covering the region's bounds.
    /// </summary>
    [DisallowMultipleComponent]
    public class CityRegion : MonoBehaviour
    {
        [Header("Region Identity")]
        [SerializeField] private CityId cityId = CityId.SmallTown;
        [SerializeField] private string displayName = "Gavn";
        [SerializeField] private string regionSubtitle = "Small Town";
        [SerializeField] private ThreatLevel threatLevel = ThreatLevel.Low;

        [Header("Law & World Rules")]
        [Tooltip("Multiplier for police spawn rate and chase aggressiveness in this region.")]
        [SerializeField, Min(0.1f)] private float policeResponseMultiplier = 1.0f;

        [Tooltip("Whether traffic signals are active and enforced in this region (true for Galaxy City).")]
        [SerializeField] private bool enforceTrafficSignals = false;

        [Tooltip("Whether bribery is available when caught by police in this region (true for Small Town).")]
        [SerializeField] private bool allowsPoliceBribe = true;

        [Tooltip("Default toll fee charged when entering this city via a TollBorderGate.")]
        [SerializeField, Min(0)] private int entryTollFee = 50;

        [Header("Spawn & Bounds")]
        [Tooltip("Optional default player/vehicle spawn point inside this region.")]
        [SerializeField] private Transform defaultSpawnPoint;

        [Tooltip("Trigger collider defining this region's area. Auto-resolved if left null.")]
        [SerializeField] private Collider regionCollider;

        /// <summary>Unique identifier of this city region.</summary>
        public CityId CityId => cityId;

        /// <summary>Human-readable city name (e.g., Gavn, Mid-Tier City, Galaxy City).</summary>
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? cityId.ToString() : displayName;

        /// <summary>Descriptive subtitle (e.g., Small Town, London-Style Metropolis).</summary>
        public string RegionSubtitle => regionSubtitle;

        /// <summary>Configured threat level for this region.</summary>
        public ThreatLevel ThreatLevel => threatLevel;

        /// <summary>Police response multiplier in this region.</summary>
        public float PoliceResponseMultiplier => policeResponseMultiplier;

        /// <summary>True if red-light traffic enforcement is active here.</summary>
        public bool EnforceTrafficSignals => enforceTrafficSignals;

        /// <summary>True if police bribery is permitted here.</summary>
        public bool AllowsPoliceBribe => allowsPoliceBribe;

        /// <summary>Default toll fee to enter this city.</summary>
        public int EntryTollFee => entryTollFee;

        /// <summary>Optional spawn point for this region.</summary>
        public Transform DefaultSpawnPoint => defaultSpawnPoint != null ? defaultSpawnPoint : transform;

        /// <summary>Collider representing this region's bounds.</summary>
        public Collider RegionCollider => regionCollider;

        /// <summary>Fired when the player or player-driven vehicle enters this region trigger.</summary>
        public event Action<CityRegion> OnPlayerEnteredRegion;

        /// <summary>Fired when the player or player-driven vehicle exits this region trigger.</summary>
        public event Action<CityRegion> OnPlayerExitedRegion;

        private void Awake()
        {
            if (regionCollider == null)
            {
                regionCollider = GetComponent<Collider>();
            }
        }

        private void Reset()
        {
            regionCollider = GetComponent<Collider>();
            if (regionCollider != null)
            {
                regionCollider.isTrigger = true;
            }
            ApplyDefaultsForCity(cityId);
        }

        /// <summary>
        /// Applies canonical defaults for the given CityId.
        /// </summary>
        public void ApplyDefaultsForCity(CityId targetCity)
        {
            cityId = targetCity;
            switch (targetCity)
            {
                case CityId.SmallTown:
                    displayName = "Gavn";
                    regionSubtitle = "Small Town";
                    threatLevel = ThreatLevel.Low;
                    policeResponseMultiplier = 0.75f;
                    enforceTrafficSignals = false;
                    allowsPoliceBribe = true;
                    entryTollFee = 25;
                    break;

                case CityId.MidTierCity:
                    displayName = "Mid-Tier City";
                    regionSubtitle = "Industrial & Commercial Hub";
                    threatLevel = ThreatLevel.Medium;
                    policeResponseMultiplier = 1.25f;
                    enforceTrafficSignals = false;
                    allowsPoliceBribe = false;
                    entryTollFee = 50;
                    break;

                case CityId.GalaxyCity:
                    displayName = "Galaxy City";
                    regionSubtitle = "London-Style Metropolis";
                    threatLevel = ThreatLevel.High;
                    policeResponseMultiplier = 2.0f;
                    enforceTrafficSignals = true;
                    allowsPoliceBribe = false;
                    entryTollFee = 100;
                    break;
            }
        }

        /// <summary>
        /// Returns true if the given world position lies within this region's collider bounds.
        /// </summary>
        public bool ContainsPoint(Vector3 worldPosition)
        {
            if (regionCollider == null) return false;
            return regionCollider.bounds.Contains(worldPosition);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsPlayerOrPlayerVehicle(other)) return;

            OnPlayerEnteredRegion?.Invoke(this);
            if (CityManager.Instance != null)
            {
                CityManager.Instance.NotifyRegionEntered(this);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (!IsPlayerOrPlayerVehicle(other)) return;
            OnPlayerExitedRegion?.Invoke(this);
        }

        private static bool IsPlayerOrPlayerVehicle(Collider other)
        {
            if (other == null) return false;
            if (other.CompareTag("Player")) return true;

            var vehicle = other.GetComponentInParent<Hurricane.Vehicles.VehicleController>();
            return vehicle != null && vehicle.IsPlayerDriving;
        }
    }
}
