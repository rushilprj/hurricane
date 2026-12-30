using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

namespace Hurricane.Police
{
    /// <summary>
    /// AI behavior states for police officers and patrol vehicles.
    /// </summary>
    public enum PoliceState
    {
        Patrol,
        Investigate,
        ChaseOnFoot,
        ChaseInVehicle,
        CombatShoot,
        ArrestOrBribe,
        Dead
    }

    /// <summary>
    /// Dynamic Police AI supporting waypoint patrol, foot and vehicle pursuit,
    /// threat-level-aware shooting vs. arrest/bribe triggers, and VPN stealth evasion.
    /// </summary>
    public class PoliceAI : MonoBehaviour
    {
        [Header("Officer / Unit Configuration")]
        [SerializeField] private bool isPatrolVehicle = false;
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float respawnDelay = 20f;

        [Header("Patrol & Movement")]
        [SerializeField] private Transform[] patrolWaypoints;
        [SerializeField] private float patrolWanderRadius = 15f;
        [SerializeField] private float patrolSpeed = 2.8f;
        [SerializeField] private float chaseFootSpeed = 5.8f;
        [SerializeField] private float chaseVehicleSpeed = 14f;
        [SerializeField] private float vehicleEngageDistance = 24f;
        [SerializeField] private float rotationSpeed = 8f;
        [SerializeField] private float waypointArrivalThreshold = 1.6f;

        [Header("Detection & Combat")]
        [SerializeField] private float sightRange = 28f;
        [SerializeField, Range(10f, 360f)] private float sightAngle = 120f;
        [SerializeField] private float shootRange = 18f;
        [SerializeField] private float arrestRange = 2.4f;
        [SerializeField] private float fireRate = 1.5f;
        [SerializeField] private float bulletDamage = 10f;
        [SerializeField] private float bulletSpread = 0.04f;
        [SerializeField] private LayerMask lineOfSightMask = ~0;
        [SerializeField] private Transform firePoint;
        [SerializeField] private GameObject projectilePrefab;
        [SerializeField] private float projectileSpeed = 45f;

        [Header("Threat Level Behavior")]
        [SerializeField] private bool useOverrideThreatLevel = false;
        [SerializeField] private RegionThreatLevel overrideThreatLevel = RegionThreatLevel.Low;
        [SerializeField] private int smallTownShootStarThreshold = 3;
        [SerializeField] private int midTierShootStarThreshold = 2;
        [SerializeField] private int galaxyCityShootStarThreshold = 1;

        [Header("Visual & Audio Hooks")]
        [SerializeField] private Animator animator;
        [SerializeField] private GameObject sirenObject;
        [SerializeField] private ParticleSystem muzzleFlash;
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip shootClip;
        [SerializeField] private AudioClip sirenClip;

        [Header("References")]
        [SerializeField] private Transform playerTransform;
        [SerializeField] private WantedSystem wantedSystem;

        [Header("Unity Events")]
        public UnityEvent<PoliceState> onStateChanged;
        public UnityEvent onShotFired;
        public UnityEvent onArrestTriggered;
        public UnityEvent onOfficerDefeated;

        public event Action<PoliceState, PoliceState> OnStateChanged;
        public event Action OnShotFired;
        public event Action OnArrestTriggered;
        public event Action<PoliceAI> OnOfficerDefeated;

        private NavMeshAgent navAgent;
        private CharacterController charController;
        private PoliceState currentState = PoliceState.Patrol;
        private float currentHealth;
        private int currentWaypointIndex = 0;
        private Vector3 spawnPosition;
        private Quaternion spawnRotation;
        private Vector3 wanderTarget;
        private float fireCooldown = 0f;
        private float arrestCooldown = 0f;
        private float respawnTimer = 0f;
        private bool provokedByPlayer = false;

        private static readonly int AnimSpeedHash = Animator.StringToHash("Speed");
        private static readonly int AnimAimingHash = Animator.StringToHash("IsAiming");

        public PoliceState CurrentState => currentState;
        public float CurrentHealth => currentHealth;
        public bool IsAlive => currentState != PoliceState.Dead;
        public bool IsPatrolVehicle => isPatrolVehicle;

        private void Awake()
        {
            navAgent = GetComponent<NavMeshAgent>();
            charController = GetComponent<CharacterController>();
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }

            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            currentHealth = maxHealth;
            PickNextWanderTarget();
        }

        private void Start()
        {
            if (wantedSystem == null)
            {
                wantedSystem = WantedSystem.Instance;
            }

            if (playerTransform == null)
            {
                GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
                if (playerObj != null)
                {
                    playerTransform = playerObj.transform;
                }
            }

            UpdateSiren(false);
        }

        private void Update()
        {
            if (currentState == PoliceState.Dead)
            {
                respawnTimer -= Time.deltaTime;
                if (respawnTimer <= 0f)
                {
                    ResetOfficer();
                }
                return;
            }

            if (fireCooldown > 0f)
            {
                fireCooldown -= Time.deltaTime;
            }

            if (arrestCooldown > 0f)
            {
                arrestCooldown -= Time.deltaTime;
            }

            if (wantedSystem == null)
            {
                wantedSystem = WantedSystem.Instance;
            }

            EvaluateState();
            ExecuteState();
        }

        /// <summary>
        /// Applies damage to this police unit (compatible with SendMessage("TakeDamage", float)).
        /// </summary>
        public void TakeDamage(float amount)
        {
            if (currentState == PoliceState.Dead || amount <= 0f)
            {
                return;
            }

            currentHealth = Mathf.Max(0f, currentHealth - amount);
            provokedByPlayer = true;

            if (wantedSystem != null)
            {
                wantedSystem.AddCrime(1, "Assaulted Police Officer");
            }

            if (currentHealth <= 0f)
            {
                HandleDefeated();
            }
        }

        /// <summary>
        /// Alerts this officer to investigate a specific world position.
        /// </summary>
        public void AlertToPosition(Vector3 worldPosition)
        {
            if (currentState == PoliceState.Dead)
            {
                return;
            }

            wanderTarget = worldPosition;
            if (currentState == PoliceState.Patrol)
            {
                SetState(PoliceState.Investigate);
            }
        }

        /// <summary>
        /// Overrides or clears the region threat level for this officer.
        /// </summary>
        public void SetThreatLevelOverride(bool enabled, RegionThreatLevel level = RegionThreatLevel.Low)
        {
            useOverrideThreatLevel = enabled;
            overrideThreatLevel = level;
        }

        /// <summary>
        /// Resets officer health, position, and state to Patrol.
        /// </summary>
        public void ResetOfficer()
        {
            currentHealth = maxHealth;
            provokedByPlayer = false;
            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            if (navAgent != null && navAgent.enabled)
            {
                navAgent.Warp(spawnPosition);
            }
            SetState(PoliceState.Patrol);
            UpdateSiren(false);
        }

        private void EvaluateState()
        {
            bool playerValid = playerTransform != null;
            bool isWanted = wantedSystem != null && wantedSystem.IsWanted;
            bool isJailed = wantedSystem != null && wantedSystem.IsJailed;
            bool isImmune = wantedSystem != null && wantedSystem.IsArrestImmune;
            bool hiddenByVpn = wantedSystem != null && wantedSystem.IsLocationHiddenByVpn;

            if (!playerValid || !isWanted || isJailed || hiddenByVpn)
            {
                if (currentState != PoliceState.Patrol)
                {
                    provokedByPlayer = false;
                    SetState(PoliceState.Patrol);
                }
                return;
            }

            float distanceToPlayer = Vector3.Distance(transform.position, playerTransform.position);
            bool hasLos = HasLineOfSightToPlayer(distanceToPlayer);

            if (hasLos && wantedSystem != null)
            {
                wantedSystem.ReportPoliceSighting(playerTransform.position);
            }

            // Arrest / Bribe trigger when within close range and not immune
            if (distanceToPlayer <= arrestRange && !isImmune && arrestCooldown <= 0f)
            {
                SetState(PoliceState.ArrestOrBribe);
                return;
            }

            // Shoot if threat level / star threshold permits and within range with LOS
            if (ShouldShootPlayer() && distanceToPlayer <= shootRange && hasLos)
            {
                SetState(PoliceState.CombatShoot);
                return;
            }

            // Chase on foot or in vehicle
            if (hasLos || distanceToPlayer <= sightRange * 1.25f)
            {
                if (isPatrolVehicle && distanceToPlayer > vehicleEngageDistance * 0.5f)
                {
                    SetState(PoliceState.ChaseInVehicle);
                }
                else
                {
                    SetState(PoliceState.ChaseOnFoot);
                }
                return;
            }

            // Otherwise investigate last known crime position
            SetState(PoliceState.Investigate);
        }

        private void ExecuteState()
        {
            switch (currentState)
            {
                case PoliceState.Patrol:
                    UpdateSiren(false);
                    SetAnimatorState(patrolSpeed * 0.5f, false);
                    ExecutePatrol();
                    break;

                case PoliceState.Investigate:
                    UpdateSiren(true);
                    SetAnimatorState(patrolSpeed, false);
                    Vector3 investigateTarget = wantedSystem != null
                        ? wantedSystem.LastKnownCrimePosition
                        : wanderTarget;
                    MoveTowards(investigateTarget, patrolSpeed * 1.25f);
                    if (Vector3.Distance(transform.position, investigateTarget) <= waypointArrivalThreshold)
                    {
                        SetState(PoliceState.Patrol);
                    }
                    break;

                case PoliceState.ChaseOnFoot:
                    UpdateSiren(true);
                    SetAnimatorState(chaseFootSpeed, false);
                    if (playerTransform != null)
                    {
                        MoveTowards(playerTransform.position, chaseFootSpeed);
                    }
                    break;

                case PoliceState.ChaseInVehicle:
                    UpdateSiren(true);
                    SetAnimatorState(chaseVehicleSpeed, false);
                    if (playerTransform != null)
                    {
                        MoveTowards(playerTransform.position, chaseVehicleSpeed);
                    }
                    break;

                case PoliceState.CombatShoot:
                    UpdateSiren(true);
                    SetAnimatorState(0f, true);
                    StopMovement();
                    if (playerTransform != null)
                    {
                        LookAtTarget(playerTransform.position);
                        TryShootAtPlayer();
                    }
                    break;

                case PoliceState.ArrestOrBribe:
                    UpdateSiren(true);
                    SetAnimatorState(0f, false);
                    StopMovement();
                    TriggerArrestOrBribe();
                    break;
            }
        }

        private void ExecutePatrol()
        {
            if (patrolWaypoints != null && patrolWaypoints.Length > 0)
            {
                Transform wp = patrolWaypoints[currentWaypointIndex];
                if (wp != null)
                {
                    MoveTowards(wp.position, patrolSpeed);
                    if (Vector3.Distance(transform.position, wp.position) <= waypointArrivalThreshold)
                    {
                        currentWaypointIndex = (currentWaypointIndex + 1) % patrolWaypoints.Length;
                    }
                }
            }
            else
            {
                MoveTowards(wanderTarget, patrolSpeed);
                if (Vector3.Distance(transform.position, wanderTarget) <= waypointArrivalThreshold)
                {
                    PickNextWanderTarget();
                }
            }
        }

        private void TryShootAtPlayer()
        {
            if (fireCooldown > 0f || playerTransform == null)
            {
                return;
            }

            fireCooldown = 1f / Mathf.Max(0.1f, fireRate);

            Vector3 origin = firePoint != null ? firePoint.position : transform.position + Vector3.up * 1.4f;
            Vector3 targetCenter = playerTransform.position + Vector3.up * 1.0f;
            Vector3 direction = (targetCenter - origin).normalized;
            direction += new Vector3(
                UnityEngine.Random.Range(-bulletSpread, bulletSpread),
                UnityEngine.Random.Range(-bulletSpread * 0.5f, bulletSpread * 0.5f),
                UnityEngine.Random.Range(-bulletSpread, bulletSpread)
            );
            direction.Normalize();

            if (muzzleFlash != null)
            {
                muzzleFlash.Play();
            }

            if (audioSource != null && shootClip != null)
            {
                audioSource.PlayOneShot(shootClip);
            }

            if (projectilePrefab != null)
            {
                GameObject proj = Instantiate(projectilePrefab, origin, Quaternion.LookRotation(direction));
                Rigidbody rb = proj.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.linearVelocity = direction * projectileSpeed;
                }
            }
            else if (Physics.Raycast(origin, direction, out RaycastHit hit, shootRange + 4f, lineOfSightMask))
            {
                float scaledDamage = bulletDamage * GetThreatDamageMultiplier();
                HealthSystem health = hit.collider.GetComponentInParent<HealthSystem>();
                if (health != null)
                {
                    health.TakeDamage(scaledDamage, gameObject);
                }
                else
                {
                    Hurricane.Vehicles.VehicleController vehicle = hit.collider.GetComponentInParent<Hurricane.Vehicles.VehicleController>();
                    if (vehicle != null)
                    {
                        vehicle.TakeDamage(scaledDamage, gameObject);
                    }
                }
            }

            OnShotFired?.Invoke();
            onShotFired?.Invoke();
        }

        private void TriggerArrestOrBribe()
        {
            arrestCooldown = 2.5f;
            OnArrestTriggered?.Invoke();
            onArrestTriggered?.Invoke();

            if (wantedSystem != null)
            {
                wantedSystem.HandlePlayerCaught(this);
            }
        }

        private bool ShouldShootPlayer()
        {
            if (provokedByPlayer)
            {
                return true;
            }

            int stars = wantedSystem != null ? wantedSystem.WantedStars : 0;
            RegionThreatLevel threat = GetEffectiveThreatLevel();

            switch (threat)
            {
                case RegionThreatLevel.Low:
                    return stars >= smallTownShootStarThreshold;
                case RegionThreatLevel.Medium:
                    return stars >= midTierShootStarThreshold;
                case RegionThreatLevel.High:
                    return stars >= galaxyCityShootStarThreshold;
                default:
                    return stars >= 2;
            }
        }

        private RegionThreatLevel GetEffectiveThreatLevel()
        {
            if (useOverrideThreatLevel)
            {
                return overrideThreatLevel;
            }

            return wantedSystem != null ? wantedSystem.CurrentThreatLevel : RegionThreatLevel.Low;
        }

        private float GetThreatDamageMultiplier()
        {
            switch (GetEffectiveThreatLevel())
            {
                case RegionThreatLevel.Low: return 0.75f;
                case RegionThreatLevel.Medium: return 1.0f;
                case RegionThreatLevel.High: return 1.35f;
                default: return 1.0f;
            }
        }

        private bool HasLineOfSightToPlayer(float distanceToPlayer)
        {
            if (playerTransform == null || distanceToPlayer > sightRange)
            {
                return false;
            }

            Vector3 eyeOrigin = transform.position + Vector3.up * 1.5f;
            Vector3 targetPos = playerTransform.position + Vector3.up * 1.0f;
            Vector3 toPlayer = targetPos - eyeOrigin;

            float angle = Vector3.Angle(transform.forward, new Vector3(toPlayer.x, 0f, toPlayer.z));
            if (angle > sightAngle * 0.5f && distanceToPlayer > 5f)
            {
                return false;
            }

            if (Physics.Raycast(eyeOrigin, toPlayer.normalized, out RaycastHit hit, distanceToPlayer, lineOfSightMask))
            {
                return hit.transform == playerTransform || hit.transform.IsChildOf(playerTransform);
            }

            return true;
        }

        private void MoveTowards(Vector3 destination, float speed)
        {
            if (navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
            {
                navAgent.isStopped = false;
                navAgent.speed = speed;
                navAgent.SetDestination(destination);
                return;
            }

            Vector3 flatDir = destination - transform.position;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude > 0.01f)
            {
                LookAtTarget(destination);
                Vector3 move = flatDir.normalized * (speed * Time.deltaTime);
                if (charController != null && charController.enabled)
                {
                    move.y = -9.81f * Time.deltaTime;
                    charController.Move(move);
                }
                else
                {
                    transform.position += move;
                }
            }
        }

        private void StopMovement()
        {
            if (navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
            {
                navAgent.isStopped = true;
            }
        }

        private void LookAtTarget(Vector3 targetPosition)
        {
            Vector3 dir = targetPosition - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(dir.normalized);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);
            }
        }

        private void PickNextWanderTarget()
        {
            Vector2 rnd = UnityEngine.Random.insideUnitCircle * patrolWanderRadius;
            wanderTarget = spawnPosition + new Vector3(rnd.x, 0f, rnd.y);
        }

        private void HandleDefeated()
        {
            StopMovement();
            UpdateSiren(false);
            SetAnimatorState(0f, false);
            respawnTimer = respawnDelay;
            SetState(PoliceState.Dead);

            if (wantedSystem != null)
            {
                wantedSystem.AddCrime(1, "Eliminated Police Officer");
            }

            OnOfficerDefeated?.Invoke(this);
            onOfficerDefeated?.Invoke();
        }

        private void SetState(PoliceState nextState)
        {
            if (currentState == nextState)
            {
                return;
            }

            PoliceState previous = currentState;
            currentState = nextState;
            OnStateChanged?.Invoke(previous, nextState);
            onStateChanged?.Invoke(nextState);
        }

        private void UpdateSiren(bool active)
        {
            if (sirenObject != null && sirenObject.activeSelf != active)
            {
                sirenObject.SetActive(active);
            }

            if (audioSource != null && sirenClip != null)
            {
                if (active && !audioSource.isPlaying)
                {
                    audioSource.clip = sirenClip;
                    audioSource.loop = true;
                    audioSource.Play();
                }
                else if (!active && audioSource.isPlaying && audioSource.clip == sirenClip)
                {
                    audioSource.Stop();
                }
            }
        }

        private void SetAnimatorState(float speed, bool aiming)
        {
            if (animator == null)
            {
                return;
            }

            animator.SetFloat(AnimSpeedHash, speed);
            animator.SetBool(AnimAimingHash, aiming);
        }
    }
}
