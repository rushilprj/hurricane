using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Hurricane.World
{
    /// <summary>
    /// Central manager tracking the player's current city region (SmallTown/Gavn, MidTierCity, GalaxyCity)
    /// and active threat level. Provides lookup helpers and events for Police, Economy, and UI systems.
    /// </summary>
    [DisallowMultipleComponent]
    public class CityManager : MonoBehaviour
    {
        public static CityManager Instance { get; private set; }

        [Header("Initial State")]
        [SerializeField] private CityId startingCity = CityId.SmallTown;
        [SerializeField] private bool dontDestroyOnLoad = true;
        [SerializeField] private bool autoDiscoverRegionsInScene = true;

        [Header("Registered Regions")]
        [SerializeField] private List<CityRegion> regions = new List<CityRegion>();

        [Header("Unity Events")]
        public UnityEvent<CityId> onCityChangedUnity;
        public UnityEvent<ThreatLevel> onThreatLevelChangedUnity;

        private readonly Dictionary<CityId, CityRegion> _regionLookup = new Dictionary<CityId, CityRegion>();

        /// <summary>Currently active city ID.</summary>
        public CityId CurrentCity { get; private set; }

        /// <summary>Currently active ThreatLevel derived from the current city.</summary>
        public ThreatLevel CurrentThreatLevel { get; private set; }

        /// <summary>Currently active CityRegion component (may be null if no region object is in the scene).</summary>
        public CityRegion CurrentRegion { get; private set; }

        /// <summary>All registered CityRegion instances.</summary>
        public IReadOnlyList<CityRegion> Regions => regions;

        /// <summary>
        /// Fired when the player transitions to a new city: (previousCity, newCity, newThreatLevel).
        /// </summary>
        public event Action<CityId, CityId, ThreatLevel> OnCityChanged;

        /// <summary>
        /// Fired when the current threat level changes.
        /// </summary>
        public event Action<ThreatLevel> OnThreatLevelChanged;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            if (dontDestroyOnLoad)
            {
                DontDestroyOnLoad(gameObject);
            }

            RefreshRegions();
            SetCurrentCity(startingCity, forceNotify: true);
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// Rebuilds the internal region lookup from serialized regions and (optionally) scene discovery.
        /// </summary>
        public void RefreshRegions()
        {
            _regionLookup.Clear();

            if (autoDiscoverRegionsInScene)
            {
                CityRegion[] found = FindObjectsByType<CityRegion>(FindObjectsSortMode.None);
                foreach (CityRegion region in found)
                {
                    if (region != null && !regions.Contains(region))
                    {
                        regions.Add(region);
                    }
                }
            }

            for (int i = regions.Count - 1; i >= 0; i--)
            {
                CityRegion region = regions[i];
                if (region == null)
                {
                    regions.RemoveAt(i);
                    continue;
                }

                _regionLookup[region.CityId] = region;
            }
        }

        /// <summary>
        /// Registers a CityRegion at runtime.
        /// </summary>
        public void RegisterRegion(CityRegion region)
        {
            if (region == null) return;
            if (!regions.Contains(region))
            {
                regions.Add(region);
            }
            _regionLookup[region.CityId] = region;
        }

        /// <summary>
        /// Called by CityRegion triggers when the player or player-driven vehicle enters a region.
        /// </summary>
        public void NotifyRegionEntered(CityRegion region)
        {
            if (region == null) return;
            RegisterRegion(region);
            SetCurrentCity(region.CityId);
        }

        /// <summary>
        /// Sets the active city and updates CurrentThreatLevel, raising events if changed.
        /// </summary>
        public void SetCurrentCity(CityId newCity, bool forceNotify = false)
        {
            CityId previousCity = CurrentCity;
            ThreatLevel previousThreat = CurrentThreatLevel;

            CurrentCity = newCity;
            CurrentRegion = GetRegion(newCity);
            CurrentThreatLevel = CurrentRegion != null ? CurrentRegion.ThreatLevel : GetDefaultThreatLevel(newCity);

            if (forceNotify || previousCity != CurrentCity)
            {
                OnCityChanged?.Invoke(previousCity, CurrentCity, CurrentThreatLevel);
                onCityChangedUnity?.Invoke(CurrentCity);
            }

            if (forceNotify || previousThreat != CurrentThreatLevel)
            {
                OnThreatLevelChanged?.Invoke(CurrentThreatLevel);
                onThreatLevelChangedUnity?.Invoke(CurrentThreatLevel);
            }
        }

        /// <summary>
        /// Returns the registered CityRegion for a given CityId, or null if not present in the scene.
        /// </summary>
        public CityRegion GetRegion(CityId cityId)
        {
            _regionLookup.TryGetValue(cityId, out CityRegion region);
            return region;
        }

        /// <summary>
        /// Finds the CityRegion containing the given world position, or null if none match.
        /// </summary>
        public CityRegion GetRegionAtPosition(Vector3 worldPosition)
        {
            foreach (CityRegion region in regions)
            {
                if (region != null && region.ContainsPoint(worldPosition))
                {
                    return region;
                }
            }
            return null;
        }

        /// <summary>
        /// Returns the threat level for a given CityId (from the scene region if present, else canonical default).
        /// </summary>
        public ThreatLevel GetThreatLevel(CityId cityId)
        {
            if (_regionLookup.TryGetValue(cityId, out CityRegion region) && region != null)
            {
                return region.ThreatLevel;
            }
            return GetDefaultThreatLevel(cityId);
        }

        /// <summary>
        /// Returns the canonical threat level for a CityId.
        /// </summary>
        public static ThreatLevel GetDefaultThreatLevel(CityId cityId)
        {
            return cityId switch
            {
                CityId.SmallTown => ThreatLevel.Low,
                CityId.MidTierCity => ThreatLevel.Medium,
                CityId.GalaxyCity => ThreatLevel.High,
                _ => ThreatLevel.Low
            };
        }

        /// <summary>
        /// Returns the display name for a CityId.
        /// </summary>
        public string GetCityDisplayName(CityId cityId)
        {
            if (_regionLookup.TryGetValue(cityId, out CityRegion region) && region != null)
            {
                return region.DisplayName;
            }

            return cityId switch
            {
                CityId.SmallTown => "Gavn (Small Town)",
                CityId.MidTierCity => "Mid-Tier City",
                CityId.GalaxyCity => "Galaxy City",
                _ => cityId.ToString()
            };
        }
    }
}
