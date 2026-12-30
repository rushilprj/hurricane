using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Hurricane.Missions
{
    /// <summary>
    /// Lifecycle state of a mission.
    /// </summary>
    public enum MissionState
    {
        NotStarted,
        Active,
        Completed,
        Failed
    }

    /// <summary>
    /// Individual objective inside a mission.
    /// </summary>
    [Serializable]
    public class MissionObjective
    {
        public string objectiveId;
        public string description;
        public int targetCount = 1;
        public int currentCount = 0;
        public Transform waypoint;
        public bool isCompleted = false;

        public void ResetProgress()
        {
            currentCount = 0;
            isCompleted = false;
        }
    }

    /// <summary>
    /// Definition of a playable mission or side task with real-time cash rewards.
    /// </summary>
    [Serializable]
    public class MissionDefinition
    {
        public string missionId;
        public string title;
        [TextArea(2, 4)] public string description;
        public int cashReward = 1000;
        public bool isHighStakes = false;
        public bool repeatable = false;
        public List<MissionObjective> objectives = new List<MissionObjective>();
    }

    /// <summary>
    /// Central task/mission manager supporting multiple missions, objective tracking,
    /// and immediate real-time cash rewards.
    /// </summary>
    public class MissionManager : MonoBehaviour
    {
        public static MissionManager Instance { get; private set; }

        [Header("Registered Missions")]
        [SerializeField] private List<MissionDefinition> missions = new List<MissionDefinition>();

        [Header("Unity Events")]
        public UnityEvent<string> onMissionStarted;
        public UnityEvent<string> onObjectiveUpdated;
        public UnityEvent<string> onMissionCompleted;
        public UnityEvent<string> onMissionFailed;
        public UnityEvent<int> onCashRewardGranted;

        public event Action<MissionDefinition> OnMissionStarted;
        public event Action<MissionDefinition, MissionObjective> OnObjectiveUpdated;
        public event Action<MissionDefinition> OnMissionCompleted;
        public event Action<MissionDefinition, string> OnMissionFailed;
        public event Action<int, string> OnCashRewardGranted;

        // Decoupled economy callbacks (bound by GameManager)
        public Action<int, string> AddCashCallback;
        public Func<int> GetCashCallback;
        public Func<int, string, bool> TrySpendCashCallback;

        private MissionDefinition activeMission;
        private MissionState activeMissionState = MissionState.NotStarted;
        private readonly HashSet<string> completedMissionIds = new HashSet<string>();

        public MissionDefinition ActiveMission => activeMission;
        public MissionState ActiveMissionState => activeMissionState;
        public bool HasActiveMission => activeMission != null && activeMissionState == MissionState.Active;
        public IReadOnlyList<MissionDefinition> Missions => missions;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        /// <summary>
        /// Binds GameManager economy delegates for real-time cash payouts and mission costs.
        /// </summary>
        public void BindEconomyCallbacks(
            Action<int, string> addCash,
            Func<int> getCash = null,
            Func<int, string, bool> trySpendCash = null)
        {
            AddCashCallback = addCash;
            GetCashCallback = getCash;
            TrySpendCashCallback = trySpendCash;
        }

        /// <summary>
        /// Registers a mission definition at runtime if not already present.
        /// </summary>
        public void RegisterMission(MissionDefinition mission)
        {
            if (mission == null || string.IsNullOrWhiteSpace(mission.missionId))
            {
                return;
            }

            int existingIndex = missions.FindIndex(m => m.missionId == mission.missionId);
            if (existingIndex >= 0)
            {
                missions[existingIndex] = mission;
            }
            else
            {
                missions.Add(mission);
            }
        }

        /// <summary>
        /// Returns true if the mission exists and can currently be started.
        /// </summary>
        public bool CanStartMission(string missionId)
        {
            if (HasActiveMission)
            {
                return false;
            }

            MissionDefinition def = FindMission(missionId);
            if (def == null)
            {
                return false;
            }

            return def.repeatable || !completedMissionIds.Contains(def.missionId);
        }

        /// <summary>
        /// Starts a registered mission by its missionId.
        /// </summary>
        public bool StartMission(string missionId)
        {
            MissionDefinition def = FindMission(missionId);
            return def != null && StartMission(def);
        }

        /// <summary>
        /// Starts the given mission definition.
        /// </summary>
        public bool StartMission(MissionDefinition mission)
        {
            if (mission == null || HasActiveMission)
            {
                return false;
            }

            if (!mission.repeatable && completedMissionIds.Contains(mission.missionId))
            {
                return false;
            }

            RegisterMission(mission);

            if (mission.objectives != null)
            {
                foreach (MissionObjective obj in mission.objectives)
                {
                    obj?.ResetProgress();
                }
            }

            activeMission = mission;
            activeMissionState = MissionState.Active;

            OnMissionStarted?.Invoke(activeMission);
            onMissionStarted?.Invoke(activeMission.missionId);
            return true;
        }

        /// <summary>
        /// Advances an objective's progress and auto-completes the mission if all objectives finish.
        /// </summary>
        public bool UpdateObjectiveProgress(string objectiveId, int delta = 1)
        {
            if (!HasActiveMission || activeMission.objectives == null)
            {
                return false;
            }

            MissionObjective obj = activeMission.objectives.Find(o => o.objectiveId == objectiveId);
            if (obj == null || obj.isCompleted)
            {
                return false;
            }

            obj.currentCount = Mathf.Clamp(obj.currentCount + delta, 0, Mathf.Max(1, obj.targetCount));
            if (obj.currentCount >= obj.targetCount)
            {
                obj.isCompleted = true;
            }

            OnObjectiveUpdated?.Invoke(activeMission, obj);
            onObjectiveUpdated?.Invoke(obj.objectiveId);

            if (AreAllObjectivesCompleted(activeMission))
            {
                CompleteActiveMission();
            }

            return true;
        }

        /// <summary>
        /// Marks a specific objective as completed immediately.
        /// </summary>
        public bool CompleteObjective(string objectiveId)
        {
            if (!HasActiveMission || activeMission.objectives == null)
            {
                return false;
            }

            MissionObjective obj = activeMission.objectives.Find(o => o.objectiveId == objectiveId);
            if (obj == null)
            {
                return false;
            }

            return UpdateObjectiveProgress(objectiveId, Mathf.Max(1, obj.targetCount - obj.currentCount));
        }

        /// <summary>
        /// Completes the active mission and grants its real-time cash reward immediately.
        /// </summary>
        public void CompleteActiveMission()
        {
            if (!HasActiveMission)
            {
                return;
            }

            MissionDefinition finished = activeMission;
            activeMissionState = MissionState.Completed;
            completedMissionIds.Add(finished.missionId);
            activeMission = null;

            if (finished.cashReward > 0)
            {
                GrantRealTimeCashReward(finished.cashReward, $"Mission Completed: {finished.title}");
            }

            OnMissionCompleted?.Invoke(finished);
            onMissionCompleted?.Invoke(finished.missionId);
        }

        /// <summary>
        /// Fails the currently active mission.
        /// </summary>
        public void FailActiveMission(string reason = "Mission failed")
        {
            if (!HasActiveMission)
            {
                return;
            }

            MissionDefinition failed = activeMission;
            activeMissionState = MissionState.Failed;
            activeMission = null;

            OnMissionFailed?.Invoke(failed, reason);
            onMissionFailed?.Invoke(reason);
        }

        /// <summary>
        /// Awards cash immediately in real time (used for mission completions and stage bonuses).
        /// </summary>
        public void GrantRealTimeCashReward(int amount, string sourceLabel)
        {
            if (amount <= 0)
            {
                return;
            }

            AddCashCallback?.Invoke(amount, sourceLabel);
            OnCashRewardGranted?.Invoke(amount, sourceLabel);
            onCashRewardGranted?.Invoke(amount);
        }

        public bool IsMissionCompleted(string missionId)
        {
            return completedMissionIds.Contains(missionId);
        }

        public MissionDefinition FindMission(string missionId)
        {
            return missions.Find(m => m.missionId == missionId);
        }

        private static bool AreAllObjectivesCompleted(MissionDefinition mission)
        {
            if (mission.objectives == null || mission.objectives.Count == 0)
            {
                return true;
            }

            for (int i = 0; i < mission.objectives.Count; i++)
            {
                if (!mission.objectives[i].isCompleted)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
