using System;
using System.Collections;
using System.Collections.Generic;
using Hurricane.Police;
using UnityEngine;
using UnityEngine.Events;

namespace Hurricane.Missions
{
    /// <summary>
    /// Phases of the high-stakes Robin Network mission.
    /// </summary>
    public enum RobinMissionPhase
    {
        Inactive,
        PickupInSmallTown,
        TransportToGalaxyCity,
        DeliverToRobin,
        PoliceIntercepted_RescueOffered,
        HelicopterRescuing,
        Completed,
        Failed
    }

    /// <summary>
    /// High-stakes 'The Robin Network' mission:
    /// Transport drug bags from Small Town to Mafia Boss 'Robin' in Galaxy City.
    /// If caught by police during the mission, offers Robin Helicopter Rescue for $50,000!
    /// </summary>
    public class RobinNetworkMission : MonoBehaviour
    {
        private const string ObjPickupBags = "robin_pickup_bags";
        private const string ObjDeliverRobin = "robin_deliver_galaxy";

        [Header("Mission Configuration")]
        [SerializeField] private string missionId = "robin_network";
        [SerializeField] private string missionTitle = "The Robin Network";
        [SerializeField] private int requiredDrugBags = 3;
        [SerializeField] private int missionRewardCash = 25000;
        [SerializeField] private int helicopterRescueCost = 50000;
        [SerializeField] private int wantedStarsOnPickup = 2;
        [SerializeField] private float helicopterExtractionDuration = 3.0f;

        [Header("World Waypoints")]
        [SerializeField] private Transform[] smallTownPickupPoints;
        [SerializeField] private float pickupTriggerRadius = 3.5f;
        [SerializeField] private Transform robinDropoffPoint;
        [SerializeField] private float dropoffTriggerRadius = 4.0f;
        [SerializeField] private Transform rescueDropoffPoint;
        [SerializeField] private Transform rescueHelicopterTransform;

        [Header("References")]
        [SerializeField] private Transform playerTransform;
        [SerializeField] private WantedSystem wantedSystem;
        [SerializeField] private MissionManager missionManager;

        [Header("Unity Events")]
        public UnityEvent onMissionStarted;
        public UnityEvent<int, int> onDrugBagCollected; // collected, required
        public UnityEvent<int> onHelicopterRescueOffered; // rescue cost ($50,000)
        public UnityEvent onHelicopterRescueAccepted;
        public UnityEvent<string> onHelicopterRescueFailed;
        public UnityEvent<int> onMissionCompleted; // cash reward
        public UnityEvent<string> onMissionFailed;

        public event Action<RobinMissionPhase> OnPhaseChanged;
        public event Action<int, int> OnDrugBagCollected;
        public event Action<int> OnHelicopterRescueOffered;
        public event Action OnHelicopterRescueCompleted;
        public event Action<string> OnHelicopterRescueFailed;

        private RobinMissionPhase currentPhase = RobinMissionPhase.Inactive;
        private int collectedBags = 0;
        private bool isRegistered = false;

        public RobinMissionPhase CurrentPhase => currentPhase;
        public int CollectedBags => collectedBags;
        public int RequiredDrugBags => requiredDrugBags;
        public int MissionRewardCash => missionRewardCash;
        public int HelicopterRescueCost => helicopterRescueCost;
        public bool IsMissionActive =>
            currentPhase == RobinMissionPhase.PickupInSmallTown ||
            currentPhase == RobinMissionPhase.TransportToGalaxyCity ||
            currentPhase == RobinMissionPhase.DeliverToRobin ||
            currentPhase == RobinMissionPhase.PoliceIntercepted_RescueOffered ||
            currentPhase == RobinMissionPhase.HelicopterRescuing;

        private void Start()
        {
            if (wantedSystem == null)
            {
                wantedSystem = WantedSystem.Instance;
            }

            if (missionManager == null)
            {
                missionManager = MissionManager.Instance;
            }

            if (playerTransform == null)
            {
                GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
                if (playerObj != null)
                {
                    playerTransform = playerObj.transform;
                }
            }

            EnsureMissionRegistered();
        }

        private void OnDestroy()
        {
            UnhookWantedIntercept();
        }

        private void Update()
        {
            if (playerTransform == null)
            {
                return;
            }

            if (currentPhase == RobinMissionPhase.PickupInSmallTown)
            {
                CheckPickupProximity();
            }
            else if (currentPhase == RobinMissionPhase.TransportToGalaxyCity ||
                     currentPhase == RobinMissionPhase.DeliverToRobin)
            {
                CheckDropoffProximity();
            }
        }

        /// <summary>
        /// Starts 'The Robin Network' high-stakes mission.
        /// </summary>
        public bool StartRobinMission()
        {
            if (IsMissionActive)
            {
                return false;
            }

            EnsureMissionRegistered();

            if (missionManager != null && !missionManager.StartMission(missionId))
            {
                return false;
            }

            collectedBags = 0;
            HookWantedIntercept();
            SetPhase(RobinMissionPhase.PickupInSmallTown);
            onMissionStarted?.Invoke();
            return true;
        }

        /// <summary>
        /// Collects one drug bag in Small Town (called automatically on waypoint proximity or manually by trigger).
        /// </summary>
        public bool CollectDrugBag()
        {
            if (currentPhase != RobinMissionPhase.PickupInSmallTown)
            {
                return false;
            }

            collectedBags = Mathf.Clamp(collectedBags + 1, 0, requiredDrugBags);
            missionManager?.UpdateObjectiveProgress(ObjPickupBags, 1);

            OnDrugBagCollected?.Invoke(collectedBags, requiredDrugBags);
            onDrugBagCollected?.Invoke(collectedBags, requiredDrugBags);

            if (collectedBags >= requiredDrugBags)
            {
                if (wantedSystem != null && wantedStarsOnPickup > 0)
                {
                    wantedSystem.AddCrime(wantedStarsOnPickup, "Robin Network Contraband Pickup");
                }
                SetPhase(RobinMissionPhase.TransportToGalaxyCity);
            }

            return true;
        }

        /// <summary>
        /// Notifies the mission that the player has entered Galaxy City with the contraband.
        /// </summary>
        public void NotifyEnteredGalaxyCity()
        {
            if (currentPhase == RobinMissionPhase.TransportToGalaxyCity)
            {
                SetPhase(RobinMissionPhase.DeliverToRobin);
            }
        }

        /// <summary>
        /// Completes delivery to Mafia Boss 'Robin' in Galaxy City and awards real-time cash.
        /// </summary>
        public bool DeliverBagsToRobin()
        {
            if (currentPhase != RobinMissionPhase.TransportToGalaxyCity &&
                currentPhase != RobinMissionPhase.DeliverToRobin)
            {
                return false;
            }

            UnhookWantedIntercept();
            SetPhase(RobinMissionPhase.Completed);

            if (missionManager != null && missionManager.HasActiveMission)
            {
                missionManager.CompleteObjective(ObjDeliverRobin);
            }
            else
            {
                wantedSystem?.AddCashCallback?.Invoke(missionRewardCash, "The Robin Network Completed");
            }

            onMissionCompleted?.Invoke(missionRewardCash);
            return true;
        }

        /// <summary>
        /// Returns true if the player has enough cash for the $50,000 Robin Helicopter Rescue.
        /// </summary>
        public bool CanAffordHelicopterRescue()
        {
            if (wantedSystem != null && wantedSystem.GetPlayerCashCallback != null)
            {
                return wantedSystem.GetPlayerCashCallback.Invoke() >= helicopterRescueCost;
            }

            if (missionManager != null && missionManager.GetCashCallback != null)
            {
                return missionManager.GetCashCallback.Invoke() >= helicopterRescueCost;
            }

            return true;
        }

        /// <summary>
        /// Accepts the $50,000 Robin Helicopter Rescue when caught by police during the mission.
        /// </summary>
        public bool AcceptHelicopterRescue()
        {
            if (currentPhase != RobinMissionPhase.PoliceIntercepted_RescueOffered)
            {
                return false;
            }

            if (!TrySpendRescueCash(helicopterRescueCost))
            {
                string msg = $"Insufficient cash for Robin Helicopter Rescue (${helicopterRescueCost:N0} required).";
                OnHelicopterRescueFailed?.Invoke(msg);
                onHelicopterRescueFailed?.Invoke(msg);
                return false;
            }

            onHelicopterRescueAccepted?.Invoke();
            StartCoroutine(HelicopterRescueRoutine());
            return true;
        }

        /// <summary>
        /// Declines the Robin Helicopter Rescue; fails the mission and resumes normal police arrest.
        /// </summary>
        public void DeclineHelicopterRescue()
        {
            if (currentPhase != RobinMissionPhase.PoliceIntercepted_RescueOffered)
            {
                return;
            }

            FailRobinMission("Arrested during Robin Network - Rescue declined");
            wantedSystem?.ResumeArrestAfterDeclinedRescue();
        }

        /// <summary>
        /// Fails the Robin Network mission and cleans up state.
        /// </summary>
        public void FailRobinMission(string reason = "Mission failed")
        {
            if (!IsMissionActive && currentPhase != RobinMissionPhase.PoliceIntercepted_RescueOffered)
            {
                return;
            }

            UnhookWantedIntercept();
            SetPhase(RobinMissionPhase.Failed);
            missionManager?.FailActiveMission(reason);
            onMissionFailed?.Invoke(reason);
        }

        private void EnsureMissionRegistered()
        {
            if (isRegistered || missionManager == null)
            {
                return;
            }

            MissionDefinition def = new MissionDefinition
            {
                missionId = missionId,
                title = missionTitle,
                description = "Transport drug bags from Small Town to Mafia Boss 'Robin' in Galaxy City.",
                cashReward = missionRewardCash,
                isHighStakes = true,
                repeatable = true,
                objectives = new List<MissionObjective>
                {
                    new MissionObjective
                    {
                        objectiveId = ObjPickupBags,
                        description = "Collect drug bags in Small Town",
                        targetCount = Mathf.Max(1, requiredDrugBags),
                        waypoint = smallTownPickupPoints != null && smallTownPickupPoints.Length > 0 ? smallTownPickupPoints[0] : null
                    },
                    new MissionObjective
                    {
                        objectiveId = ObjDeliverRobin,
                        description = "Deliver bags to Mafia Boss 'Robin' in Galaxy City",
                        targetCount = 1,
                        waypoint = robinDropoffPoint
                    }
                }
            };

            missionManager.RegisterMission(def);
            isRegistered = true;
        }

        private void HookWantedIntercept()
        {
            if (wantedSystem != null)
            {
                wantedSystem.ArrestInterceptHandler = TryInterceptPoliceArrest;
            }
        }

        private void UnhookWantedIntercept()
        {
            if (wantedSystem != null && wantedSystem.ArrestInterceptHandler == TryInterceptPoliceArrest)
            {
                wantedSystem.ArrestInterceptHandler = null;
            }
        }

        private bool TryInterceptPoliceArrest(PoliceAI catchingOfficer)
        {
            if (currentPhase != RobinMissionPhase.PickupInSmallTown &&
                currentPhase != RobinMissionPhase.TransportToGalaxyCity &&
                currentPhase != RobinMissionPhase.DeliverToRobin)
            {
                return false;
            }

            SetPhase(RobinMissionPhase.PoliceIntercepted_RescueOffered);
            OnHelicopterRescueOffered?.Invoke(helicopterRescueCost);
            onHelicopterRescueOffered?.Invoke(helicopterRescueCost);
            return true;
        }

        private IEnumerator HelicopterRescueRoutine()
        {
            SetPhase(RobinMissionPhase.HelicopterRescuing);

            if (rescueHelicopterTransform != null && playerTransform != null)
            {
                rescueHelicopterTransform.gameObject.SetActive(true);
                rescueHelicopterTransform.position = playerTransform.position + Vector3.up * 12f;
            }

            if (wantedSystem != null)
            {
                wantedSystem.GrantArrestImmunity(helicopterExtractionDuration + 4f);
                wantedSystem.ClearWantedLevel("Robin Helicopter Rescue ($50,000)");
            }

            float elapsed = 0f;
            while (elapsed < helicopterExtractionDuration)
            {
                elapsed += Time.deltaTime;
                if (rescueHelicopterTransform != null && playerTransform != null)
                {
                    rescueHelicopterTransform.position = Vector3.Lerp(
                        rescueHelicopterTransform.position,
                        playerTransform.position + Vector3.up * 8f,
                        Time.deltaTime * 3f);
                }
                yield return null;
            }

            if (playerTransform != null && rescueDropoffPoint != null)
            {
                TeleportPlayer(rescueDropoffPoint.position, rescueDropoffPoint.rotation);
            }

            if (rescueHelicopterTransform != null)
            {
                rescueHelicopterTransform.gameObject.SetActive(false);
            }

            RobinMissionPhase resumedPhase = collectedBags >= requiredDrugBags
                ? RobinMissionPhase.TransportToGalaxyCity
                : RobinMissionPhase.PickupInSmallTown;

            SetPhase(resumedPhase);
            OnHelicopterRescueCompleted?.Invoke();
        }

        private void CheckPickupProximity()
        {
            if (smallTownPickupPoints == null || smallTownPickupPoints.Length == 0)
            {
                return;
            }

            int idx = Mathf.Clamp(collectedBags, 0, smallTownPickupPoints.Length - 1);
            Transform target = smallTownPickupPoints[idx];
            if (target != null && Vector3.Distance(playerTransform.position, target.position) <= pickupTriggerRadius)
            {
                CollectDrugBag();
            }
        }

        private void CheckDropoffProximity()
        {
            if (robinDropoffPoint == null)
            {
                return;
            }

            if (Vector3.Distance(playerTransform.position, robinDropoffPoint.position) <= dropoffTriggerRadius)
            {
                DeliverBagsToRobin();
            }
        }

        private bool TrySpendRescueCash(int cost)
        {
            if (wantedSystem != null && wantedSystem.TrySpendCashCallback != null)
            {
                return wantedSystem.TrySpendCashCallback.Invoke(cost, "Robin Helicopter Rescue");
            }

            if (missionManager != null && missionManager.TrySpendCashCallback != null)
            {
                return missionManager.TrySpendCashCallback.Invoke(cost, "Robin Helicopter Rescue");
            }

            Debug.LogWarning("[RobinNetworkMission] No TrySpendCashCallback bound! Allowing $50,000 rescue in standalone mode.");
            return true;
        }

        private void SetPhase(RobinMissionPhase nextPhase)
        {
            if (currentPhase == nextPhase)
            {
                return;
            }

            currentPhase = nextPhase;
            OnPhaseChanged?.Invoke(currentPhase);
        }

        private void TeleportPlayer(Vector3 position, Quaternion rotation)
        {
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
