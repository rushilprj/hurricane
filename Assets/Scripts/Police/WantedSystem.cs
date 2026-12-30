using System;
using UnityEngine;
using UnityEngine.Events;

namespace Hurricane.Police
{
    /// <summary>
    /// Threat level of the current city region, governing police aggression and bribe vs. jail rules.
    /// </summary>
    public enum RegionThreatLevel
    {
        Low = 0,    // Small Town (Gavn) - Bribes allowed, low aggression
        Medium = 1, // Mid-Tier City - Standard pursuit
        High = 2    // Galaxy City (Big City) - Shoot-on-sight at low stars, strict Jail
    }

    /// <summary>
    /// Outcome when police catch the player.
    /// </summary>
    public enum CatchResolution
    {
        None,
        BribePaid,
        BribeFailedSentToJail,
        Jailed,
        RobinRescueOffered,
        ImmuneOrAlreadyJailed
    }

    /// <summary>
    /// Manages the 0-5 Star Wanted system, Small Town Bribe mechanic, Galaxy City Jail system,
    /// and the $300 5-Star VPN Border Escape mechanic.
    /// </summary>
    public class WantedSystem : MonoBehaviour
    {
        public static WantedSystem Instance { get; private set; }

        [Header("Singleton")]
        [SerializeField] private bool persistAcrossScenes = false;

        [Header("Wanted Level (0-5 Stars)")]
        [SerializeField, Range(0, 5)] private int wantedStars = 0;
        [SerializeField] private int maxStars = 5;
        [SerializeField] private float heatPerStar = 100f;
        [SerializeField] private float heatDecayPerSecond = 8f;
        [SerializeField] private float outOfSightDelayBeforeDecay = 12f;
        [SerializeField] private float arrestImmunityDuration = 4f;

        [Header("Region & Threat Configuration")]
        [SerializeField] private string currentRegionName = "Small Town";
        [SerializeField] private RegionThreatLevel currentThreatLevel = RegionThreatLevel.Low;

        [Header("Small Town Bribe System")]
        [SerializeField] private bool allowBribeInLowThreat = true;
        [SerializeField] private bool allowBribeInMediumThreat = false;
        [SerializeField] private bool allowBribeInHighThreat = false;
        [SerializeField] private bool autoPayBribeWhenAffordable = true;
        [SerializeField] private int bribeBaseCost = 200;
        [SerializeField] private int bribeCostPerStar = 150;

        [Header("Galaxy City Jail System")]
        [SerializeField] private float baseJailDurationSeconds = 12f;
        [SerializeField] private float jailSecondsPerStar = 5f;
        [SerializeField] private int bailCostPerStar = 400;
        [SerializeField] private Transform galaxyCityJailSpawn;
        [SerializeField] private Transform galaxyCityJailReleasePoint;

        [Header("5-Star VPN Escape Mechanic")]
        [SerializeField] private int vpnCost = 300;
        [SerializeField] private int minimumStarsForVpnEscape = 5;
        [SerializeField] private bool isVpnActive = false;

        [Header("Player Reference")]
        [SerializeField] private Transform playerTransform;

        [Header("Unity Events (Inspector Wiring)")]
        public UnityEvent<int> onWantedStarsChanged;
        public UnityEvent<string> onCrimeReported;
        public UnityEvent<int> onBribePaid;
        public UnityEvent<float> onPlayerJailed;
        public UnityEvent onPlayerReleasedFromJail;
        public UnityEvent onVpnActivated;
        public UnityEvent onVpnDeactivated;
        public UnityEvent<string> onVpnEscapeSucceeded;
        public UnityEvent<string> onVpnEscapeFailed;

        // C# Events for code subscribers
        public event Action<int, int, string> OnWantedLevelChanged;
        public event Action<int, string> OnPlayerCaught;
        public event Action<int> OnBribePaid;
        public event Action<float> OnPlayerJailed;
        public event Action OnPlayerReleasedFromJail;
        public event Action OnVpnActivated;
        public event Action OnVpnDeactivated;
        public event Action<string> OnVpnEscapeSucceeded;
        public event Action<string> OnVpnEscapeFailed;

        // Decoupled economy callbacks (bound by GameManager)
        public Func<int> GetPlayerCashCallback;
        public Func<int, string, bool> TrySpendCashCallback;
        public Action<int, string> AddCashCallback;

        // Optional arrest interception hook (used by RobinNetworkMission for $50k Helicopter Rescue)
        public Func<PoliceAI, bool> ArrestInterceptHandler;

        // Internal state
        private float currentHeat = 0f;
        private float timeSinceLastSighting = 0f;
        private float arrestImmunityTimer = 0f;
        private bool isJailed = false;
        private float jailTimeRemaining = 0f;
        private int jailedFromStars = 0;
        private Vector3 lastKnownCrimePosition;
        private bool pendingRescueDecision = false;

        // Public Properties
        public int WantedStars => wantedStars;
        public int MaxStars => maxStars;
        public float CurrentHeat => currentHeat;
        public bool IsWanted => wantedStars > 0;
        public bool IsJailed => isJailed;
        public float JailTimeRemaining => jailTimeRemaining;
        public bool IsVpnActive => isVpnActive;
        public bool IsLocationHiddenByVpn => isVpnActive;
        public bool IsArrestImmune => arrestImmunityTimer > 0f;
        public bool IsPendingRescueDecision => pendingRescueDecision;
        public RegionThreatLevel CurrentThreatLevel => currentThreatLevel;
        public string CurrentRegionName => currentRegionName;
        public Vector3 LastKnownCrimePosition => lastKnownCrimePosition;
        public int VpnCost => vpnCost;
        public int MinimumStarsForVpnEscape => minimumStarsForVpnEscape;
        public int CurrentBribeCost => bribeBaseCost + (Mathf.Max(1, wantedStars) * bribeCostPerStar);
        public int CurrentBailCost => Mathf.Max(1, jailedFromStars > 0 ? jailedFromStars : wantedStars) * bailCostPerStar;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            if (persistAcrossScenes)
            {
                DontDestroyOnLoad(gameObject);
            }

            if (playerTransform == null)
            {
                GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
                if (playerObj != null)
                {
                    playerTransform = playerObj.transform;
                }
            }
        }

        private void Update()
        {
            if (arrestImmunityTimer > 0f)
            {
                arrestImmunityTimer = Mathf.Max(0f, arrestImmunityTimer - Time.deltaTime);
            }

            if (isJailed)
            {
                jailTimeRemaining -= Time.deltaTime;
                if (jailTimeRemaining <= 0f)
                {
                    ReleaseFromJail();
                }
                return;
            }

            if (pendingRescueDecision || wantedStars <= 0)
            {
                return;
            }

            // Decay heat if police have lost sight of the player for long enough
            timeSinceLastSighting += Time.deltaTime;
            if (timeSinceLastSighting >= outOfSightDelayBeforeDecay && currentHeat > 0f)
            {
                currentHeat = Mathf.Max(0f, currentHeat - heatDecayPerSecond * Time.deltaTime);
                int recalculatedStars = Mathf.Clamp(Mathf.CeilToInt(currentHeat / heatPerStar), 0, maxStars);
                if (recalculatedStars < wantedStars)
                {
                    SetWantedLevelInternal(recalculatedStars, "Police lost visual");
                }
            }
        }

        /// <summary>
        /// Binds GameManager economy delegates so WantedSystem can check/deduct cash without hard assembly coupling.
        /// </summary>
        public void BindEconomyCallbacks(
            Func<int> getCash,
            Func<int, string, bool> trySpendCash,
            Action<int, string> addCash = null)
        {
            GetPlayerCashCallback = getCash;
            TrySpendCashCallback = trySpendCash;
            AddCashCallback = addCash;
        }

        /// <summary>
        /// Updates the current city region and threat level (called by CityManager / TollBorderGate).
        /// </summary>
        public void SetCurrentRegion(string regionName, RegionThreatLevel threatLevel)
        {
            currentRegionName = string.IsNullOrWhiteSpace(regionName) ? "Unknown Region" : regionName;
            currentThreatLevel = threatLevel;
        }

        /// <summary>
        /// Integer overload for UnityEvents or external callers without referencing RegionThreatLevel.
        /// 0 = Low (Small Town), 1 = Medium (Mid-Tier), 2 = High (Galaxy City).
        /// </summary>
        public void SetCurrentRegionByInt(string regionName, int threatLevelIndex)
        {
            RegionThreatLevel clamped = (RegionThreatLevel)Mathf.Clamp(threatLevelIndex, 0, 2);
            SetCurrentRegion(regionName, clamped);
        }

        /// <summary>
        /// Raises the wanted level by the given number of stars (clamped 0-5).
        /// </summary>
        public void AddCrime(int starsToAdd, string reason = "Crime committed")
        {
            if (isJailed || starsToAdd <= 0)
            {
                return;
            }

            if (playerTransform != null)
            {
                lastKnownCrimePosition = playerTransform.position;
            }

            timeSinceLastSighting = 0f;
            int targetStars = Mathf.Clamp(wantedStars + starsToAdd, 0, maxStars);
            currentHeat = Mathf.Max(currentHeat, targetStars * heatPerStar);
            SetWantedLevelInternal(targetStars, reason);
            onCrimeReported?.Invoke(reason);
        }

        /// <summary>
        /// Adds raw heat; crosses into a new star when heat exceeds multiples of heatPerStar.
        /// </summary>
        public void AddHeat(float heatAmount, string reason = "Suspicious activity")
        {
            if (isJailed || heatAmount <= 0f)
            {
                return;
            }

            if (playerTransform != null)
            {
                lastKnownCrimePosition = playerTransform.position;
            }

            timeSinceLastSighting = 0f;
            currentHeat = Mathf.Clamp(currentHeat + heatAmount, 0f, maxStars * heatPerStar);
            int targetStars = Mathf.Clamp(Mathf.CeilToInt(currentHeat / heatPerStar), 0, maxStars);
            if (targetStars != wantedStars)
            {
                SetWantedLevelInternal(targetStars, reason);
            }
        }

        /// <summary>
        /// Sets the wanted level directly (0-5).
        /// </summary>
        public void SetWantedLevel(int stars, string reason = "")
        {
            int clamped = Mathf.Clamp(stars, 0, maxStars);
            currentHeat = clamped * heatPerStar;
            timeSinceLastSighting = 0f;
            SetWantedLevelInternal(clamped, reason);
        }

        /// <summary>
        /// Clears all wanted stars and heat.
        /// </summary>
        public void ClearWantedLevel(string reason = "Wanted cleared")
        {
            currentHeat = 0f;
            timeSinceLastSighting = 0f;
            pendingRescueDecision = false;
            SetWantedLevelInternal(0, reason);
        }

        /// <summary>
        /// Called by PoliceAI when an officer has active visual on the player.
        /// </summary>
        public void ReportPoliceSighting(Vector3 position)
        {
            if (isVpnActive)
            {
                return;
            }

            lastKnownCrimePosition = position;
            timeSinceLastSighting = 0f;
        }

        /// <summary>
        /// Returns whether bribery is permitted in the current region.
        /// </summary>
        public bool CanBribeInCurrentRegion()
        {
            switch (currentThreatLevel)
            {
                case RegionThreatLevel.Low:
                    return allowBribeInLowThreat;
                case RegionThreatLevel.Medium:
                    return allowBribeInMediumThreat;
                case RegionThreatLevel.High:
                    return allowBribeInHighThreat;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Invoked by PoliceAI when an officer reaches arrest range and catches the player.
        /// Checks Robin Network Rescue intercept first, then Small Town Bribe, then Galaxy City Jail.
        /// </summary>
        public CatchResolution HandlePlayerCaught(PoliceAI catchingOfficer = null)
        {
            if (isJailed || IsArrestImmune || pendingRescueDecision || wantedStars <= 0)
            {
                return CatchResolution.ImmuneOrAlreadyJailed;
            }

            OnPlayerCaught?.Invoke(wantedStars, currentRegionName);

            // 1. High-stakes mission intercept (e.g., Robin Network $50,000 Helicopter Rescue)
            if (ArrestInterceptHandler != null && ArrestInterceptHandler.Invoke(catchingOfficer))
            {
                pendingRescueDecision = true;
                return CatchResolution.RobinRescueOffered;
            }

            return ExecuteStandardCatchResolution();
        }

        /// <summary>
        /// Called by RobinNetworkMission if the player declines or cannot afford the Helicopter Rescue.
        /// </summary>
        public CatchResolution ResumeArrestAfterDeclinedRescue()
        {
            pendingRescueDecision = false;
            if (wantedStars <= 0 || isJailed)
            {
                return CatchResolution.None;
            }

            return ExecuteStandardCatchResolution();
        }

        /// <summary>
        /// Attempts to pay the Small Town bribe to clear wanted stars and release the player.
        /// </summary>
        public bool TryPayBribe()
        {
            if (!CanBribeInCurrentRegion() || wantedStars <= 0)
            {
                return false;
            }

            int cost = CurrentBribeCost;
            if (!TrySpendCash(cost, $"Police Bribe ({currentRegionName})"))
            {
                return false;
            }

            GrantArrestImmunity(arrestImmunityDuration);
            ClearWantedLevel("Bribed police");
            OnBribePaid?.Invoke(cost);
            onBribePaid?.Invoke(cost);
            return true;
        }

        /// <summary>
        /// Sends the player to Galaxy City Jail for a star-scaled sentence.
        /// </summary>
        public void SendToGalaxyCityJail(float customDuration = -1f)
        {
            pendingRescueDecision = false;
            jailedFromStars = Mathf.Max(1, wantedStars);
            float duration = customDuration > 0f
                ? customDuration
                : baseJailDurationSeconds + (jailedFromStars * jailSecondsPerStar);

            isJailed = true;
            jailTimeRemaining = duration;

            if (playerTransform != null && galaxyCityJailSpawn != null)
            {
                TeleportPlayer(galaxyCityJailSpawn.position, galaxyCityJailSpawn.rotation);
            }

            ClearWantedLevel("Arrested - Galaxy City Jail");
            OnPlayerJailed?.Invoke(duration);
            onPlayerJailed?.Invoke(duration);
        }

        /// <summary>
        /// Allows the player to pay bail to exit Galaxy City Jail immediately.
        /// </summary>
        public bool TryPayJailBail()
        {
            if (!isJailed)
            {
                return false;
            }

            int bail = CurrentBailCost;
            if (!TrySpendCash(bail, "Galaxy City Jail Bail"))
            {
                return false;
            }

            ReleaseFromJail();
            return true;
        }

        /// <summary>
        /// Releases the player from Galaxy City Jail and moves them to the release point.
        /// </summary>
        public void ReleaseFromJail()
        {
            if (!isJailed)
            {
                return;
            }

            isJailed = false;
            jailTimeRemaining = 0f;
            jailedFromStars = 0;
            GrantArrestImmunity(arrestImmunityDuration);

            if (playerTransform != null && galaxyCityJailReleasePoint != null)
            {
                TeleportPlayer(galaxyCityJailReleasePoint.position, galaxyCityJailReleasePoint.rotation);
            }

            OnPlayerReleasedFromJail?.Invoke();
            onPlayerReleasedFromJail?.Invoke();
        }

        /// <summary>
        /// Purchases and activates the $300 VPN to hide the player's location from police.
        /// </summary>
        public bool TryActivateVpn()
        {
            if (isVpnActive)
            {
                return true;
            }

            if (!TrySpendCash(vpnCost, "VPN Escape Activation"))
            {
                onVpnEscapeFailed?.Invoke("Insufficient funds for $300 VPN.");
                OnVpnEscapeFailed?.Invoke("Insufficient funds for $300 VPN.");
                return false;
            }

            isVpnActive = true;
            OnVpnActivated?.Invoke();
            onVpnActivated?.Invoke();
            return true;
        }

        /// <summary>
        /// Checks if the 5-star VPN escape option is applicable at a border gate.
        /// </summary>
        public bool CanCrossBorderWithVpn()
        {
            return isVpnActive || wantedStars >= minimumStarsForVpnEscape;
        }

        /// <summary>
        /// Called by TollBorderGate when crossing a border while at 5 stars (or with VPN active).
        /// Hides player location, clears wanted stars for safe entry, and turns VPN off upon entry.
        /// </summary>
        public bool TryCrossBorderWithVpn(string targetCityName, bool autoPurchaseIfInactive = true)
        {
            if (wantedStars < minimumStarsForVpnEscape && !isVpnActive)
            {
                // Not at 5 stars; normal border crossing rules apply
                return true;
            }

            if (!isVpnActive)
            {
                if (!autoPurchaseIfInactive || !TryActivateVpn())
                {
                    string reason = $"5-Star Wanted! Purchase ${vpnCost} VPN to hide location and cross into {targetCityName}.";
                    OnVpnEscapeFailed?.Invoke(reason);
                    onVpnEscapeFailed?.Invoke(reason);
                    return false;
                }
            }

            // Safely enter new city, hide location, clear pursuit, and turn VPN off upon entry
            GrantArrestImmunity(arrestImmunityDuration);
            ClearWantedLevel($"5-Star VPN Escape into {targetCityName}");
            DeactivateVpn();

            OnVpnEscapeSucceeded?.Invoke(targetCityName);
            onVpnEscapeSucceeded?.Invoke(targetCityName);
            return true;
        }

        /// <summary>
        /// Explicitly completes border entry into a new city and turns off any active VPN.
        /// </summary>
        public void CompleteBorderEntry(string targetCityName, RegionThreatLevel newThreatLevel)
        {
            SetCurrentRegion(targetCityName, newThreatLevel);
            if (isVpnActive)
            {
                DeactivateVpn();
            }
        }

        /// <summary>
        /// Turns off the VPN manually or after border entry.
        /// </summary>
        public void DeactivateVpn()
        {
            if (!isVpnActive)
            {
                return;
            }

            isVpnActive = false;
            OnVpnDeactivated?.Invoke();
            onVpnDeactivated?.Invoke();
        }

        /// <summary>
        /// Grants temporary immunity from being arrested (used after bribes, jail release, or helicopter rescue).
        /// </summary>
        public void GrantArrestImmunity(float seconds)
        {
            arrestImmunityTimer = Mathf.Max(arrestImmunityTimer, seconds);
        }

        /// <summary>
        /// Restores saved wanted/jail/VPN state from GameSaveData.
        /// </summary>
        public void RestoreSavedState(
            int stars,
            bool jailed,
            bool vpnActive,
            string regionName,
            RegionThreatLevel threatLevel)
        {
            SetCurrentRegion(regionName, threatLevel);
            isVpnActive = vpnActive;
            isJailed = jailed;
            SetWantedLevel(stars, "Loaded save state");
        }

        private CatchResolution ExecuteStandardCatchResolution()
        {
            if (CanBribeInCurrentRegion() && autoPayBribeWhenAffordable)
            {
                if (TryPayBribe())
                {
                    return CatchResolution.BribePaid;
                }

                // Could not afford bribe -> send to jail
                SendToGalaxyCityJail();
                return CatchResolution.BribeFailedSentToJail;
            }

            SendToGalaxyCityJail();
            return CatchResolution.Jailed;
        }

        private void SetWantedLevelInternal(int newStars, string reason)
        {
            int oldStars = wantedStars;
            wantedStars = Mathf.Clamp(newStars, 0, maxStars);
            if (oldStars != wantedStars)
            {
                OnWantedLevelChanged?.Invoke(wantedStars, oldStars, reason);
                onWantedStarsChanged?.Invoke(wantedStars);
            }
        }

        private bool TrySpendCash(int amount, string reason)
        {
            if (amount <= 0)
            {
                return true;
            }

            if (TrySpendCashCallback != null)
            {
                return TrySpendCashCallback.Invoke(amount, reason);
            }

            Debug.LogWarning($"[WantedSystem] No TrySpendCashCallback bound! Allowing '{reason}' (${amount}) in standalone mode.");
            return true;
        }

        private void TeleportPlayer(Vector3 position, Quaternion rotation)
        {
            if (playerTransform == null)
            {
                return;
            }

            CharacterController cc = playerTransform.GetComponent<CharacterController>();
            if (cc != null)
            {
                cc.enabled = false;
                playerTransform.SetPositionAndRotation(position, rotation);
                cc.enabled = true;
            }
            else
            {
                playerTransform.SetPositionAndRotation(position, rotation);
            }
        }
    }
}
