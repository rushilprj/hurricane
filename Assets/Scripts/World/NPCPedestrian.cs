using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Hurricane.World
{
    public enum PedestrianState
    {
        Idle,
        Walking,
        Panicking,
        Dead
    }

    /// <summary>
    /// Ambient city pedestrian AI that walks along sidewalk waypoints or wanders near its spawn city,
    /// panics and sprints away from gunshots/explosions, supports damage & ragdoll/fall-over death,
    /// drops a cash reward event, and reports assaults via WorldCrimeEvents.
    /// </summary>
    public class NPCPedestrian : MonoBehaviour
    {
        /// <summary>
        /// Fired whenever any pedestrian is killed: (worldPosition, cashReward).
        /// </summary>
        public static event Action<Vector3, int> OnAnyPedestrianKilled;

        /// <summary>
        /// Fired when this specific pedestrian is killed: (pedestrian, killer).
        /// </summary>
        public event Action<NPCPedestrian, GameObject> OnKilled;

        [Header("Health & Rewards")]
        [SerializeField] private float maxHealth = 50f;
        [SerializeField] private int minCashDrop = 15;
        [SerializeField] private int maxCashDrop = 60;
        [SerializeField] private float despawnDelay = 12f;

        [Header("Movement & Waypoints")]
        [SerializeField] private List<Transform> sidewalkWaypoints = new List<Transform>();
        [SerializeField] private float walkSpeed = 1.8f;
        [SerializeField] private float panicRunSpeed = 6.2f;
        [SerializeField] private float turnSpeed = 9f;
        [SerializeField] private float wanderRadius = 18f;
        [SerializeField] private float waypointArrivalDistance = 1.2f;
        [SerializeField] private float idlePauseMin = 0.5f;
        [SerializeField] private float idlePauseMax = 2.5f;
        [SerializeField] private float obstacleAvoidDistance = 1.4f;
        [SerializeField] private LayerMask groundLayerMask = ~0;
        [SerializeField] private LayerMask obstacleLayerMask = ~0;

        [Header("Danger & Panic")]
        [SerializeField] private float gunshotHearingRadius = 28f;
        [SerializeField] private float explosionHearingRadius = 42f;
        [SerializeField] private float panicDuration = 7f;
        [SerializeField] private float crimeReportCooldown = 5f;

        [Header("City & Crime")]
        [SerializeField] private bool useCityManagerForCityId = true;
        [SerializeField] private CityId fallbackCityId = CityId.SmallTown;

        [Header("Optional References")]
        [SerializeField] private Animator animator;
        [SerializeField] private HealthSystem healthSystem;
        [SerializeField] private bool buildProceduralVisualIfMissing = true;

        private readonly List<Vector3> _customWaypointPositions = new List<Vector3>();

        private NavMeshAgent _navAgent;
        private CharacterController _charController;
        private Collider _mainCollider;
        private Rigidbody _rootRigidbody;
        private Rigidbody[] _ragdollBodies;
        private Collider[] _ragdollColliders;

        private Vector3 _spawnPosition;
        private Vector3 _currentTarget;
        private int _waypointIndex;
        private float _currentHealth;
        private float _idleTimer;
        private float _panicTimer;
        private float _lastCrimeReportTime = -100f;
        private float _verticalVelocity;
        private bool _isDead;
        private bool _hasProceduralVisual;
        private float _proceduralWalkPhase;

        // Procedural limbs for simple animation when no Animator is present
        private Transform _leftLegPivot;
        private Transform _rightLegPivot;
        private Transform _leftArmPivot;
        private Transform _rightArmPivot;
        private Transform _visualRoot;

        private static readonly int AnimSpeedHash = Animator.StringToHash("Speed");
        private static readonly int AnimPanicHash = Animator.StringToHash("IsPanicking");

        public PedestrianState CurrentState { get; private set; } = PedestrianState.Walking;
        public bool IsDead => _isDead;
        public float CurrentHealth => healthSystem != null ? healthSystem.CurrentHealth : _currentHealth;

        private void Awake()
        {
            _spawnPosition = transform.position;
            _currentHealth = maxHealth;

            _navAgent = GetComponent<NavMeshAgent>();
            _charController = GetComponent<CharacterController>();
            _mainCollider = GetComponent<Collider>();
            _rootRigidbody = GetComponent<Rigidbody>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (healthSystem == null) healthSystem = GetComponent<HealthSystem>();

            CacheRagdollParts();

            if (buildProceduralVisualIfMissing && GetComponentInChildren<Renderer>() == null)
            {
                BuildProceduralPedestrianVisual();
            }

            if (_mainCollider == null && _charController == null)
            {
                CapsuleCollider cap = gameObject.AddComponent<CapsuleCollider>();
                cap.center = new Vector3(0f, 0.9f, 0f);
                cap.height = 1.8f;
                cap.radius = 0.32f;
                _mainCollider = cap;
            }

            if (healthSystem != null)
            {
                healthSystem.SetMaxHealth(maxHealth, healToFull: true);
                healthSystem.OnDamaged += HandleHealthSystemDamaged;
                healthSystem.OnDeath += HandleHealthSystemDeath;
            }

            PickNextWalkTarget();
        }

        private void OnEnable()
        {
            WeaponInventory.OnAnyMuzzleFlash += HandleAnyGunshot;
            ProjectileAndExplosion.OnAnyExplosion += HandleAnyExplosion;
        }

        private void OnDisable()
        {
            WeaponInventory.OnAnyMuzzleFlash -= HandleAnyGunshot;
            ProjectileAndExplosion.OnAnyExplosion -= HandleAnyExplosion;
        }

        private void OnDestroy()
        {
            if (healthSystem != null)
            {
                healthSystem.OnDamaged -= HandleHealthSystemDamaged;
                healthSystem.OnDeath -= HandleHealthSystemDeath;
            }
        }

        private void Update()
        {
            if (_isDead)
            {
                return;
            }

            switch (CurrentState)
            {
                case PedestrianState.Idle:
                    UpdateIdle();
                    break;
                case PedestrianState.Walking:
                    UpdateWalking();
                    break;
                case PedestrianState.Panicking:
                    UpdatePanicking();
                    break;
            }

            UpdateVisualAnimation();
        }

        /// <summary>
        /// Assigns world-space sidewalk waypoints at runtime.
        /// </summary>
        public void SetWaypoints(List<Vector3> waypoints)
        {
            _customWaypointPositions.Clear();
            if (waypoints != null)
            {
                for (int i = 0; i < waypoints.Count; i++)
                {
                    _customWaypointPositions.Add(waypoints[i]);
                }
            }
            _waypointIndex = 0;
            if (!_isDead && CurrentState != PedestrianState.Panicking)
            {
                PickNextWalkTarget();
            }
        }

        /// <summary>
        /// Assigns Transform sidewalk waypoints at runtime.
        /// </summary>
        public void SetWaypoints(Transform[] waypoints)
        {
            sidewalkWaypoints.Clear();
            if (waypoints != null)
            {
                for (int i = 0; i < waypoints.Length; i++)
                {
                    if (waypoints[i] != null)
                        sidewalkWaypoints.Add(waypoints[i]);
                }
            }
            _waypointIndex = 0;
            if (!_isDead && CurrentState != PedestrianState.Panicking)
            {
                PickNextWalkTarget();
            }
        }

        /// <summary>
        /// Alerts this pedestrian to a nearby threat (gunshot, explosion, assault) so they sprint away.
        /// </summary>
        public void AlertToDanger(Vector3 dangerPos)
        {
            if (_isDead) return;

            CurrentState = PedestrianState.Panicking;
            _panicTimer = panicDuration;

            Vector3 away = transform.position - dangerPos;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
            {
                away = UnityEngine.Random.insideUnitSphere;
                away.y = 0f;
            }
            away.Normalize();

            float angleJitter = UnityEngine.Random.Range(-30f, 30f);
            Vector3 fleeDir = Quaternion.Euler(0f, angleJitter, 0f) * away;
            float fleeDist = UnityEngine.Random.Range(18f, 30f);
            _currentTarget = transform.position + fleeDir * fleeDist;

            if (CanUseNavAgent())
            {
                _navAgent.speed = panicRunSpeed;
                if (NavMesh.SamplePosition(_currentTarget, out NavMeshHit hit, 8f, NavMesh.AllAreas))
                {
                    _currentTarget = hit.position;
                }
                _navAgent.SetDestination(_currentTarget);
            }
        }

        /// <summary>
        /// Overload compatible with SendMessage("TakeDamage", float).
        /// </summary>
        public void TakeDamage(float amount)
        {
            TakeDamage(amount, null);
        }

        /// <summary>
        /// Applies damage from a weapon, explosion, or vehicle impact.
        /// </summary>
        public void TakeDamage(float amount, GameObject source)
        {
            if (_isDead || amount <= 0f) return;

            if (healthSystem != null)
            {
                healthSystem.TakeDamage(amount, source);
                return;
            }

            _currentHealth = Mathf.Max(0f, _currentHealth - amount);
            OnAttackedInternal(source);

            if (_currentHealth <= 0f)
            {
                Die(source);
            }
        }

        private void HandleHealthSystemDamaged(float amount, GameObject source)
        {
            if (_isDead) return;
            OnAttackedInternal(source);
        }

        private void HandleHealthSystemDeath(GameObject source)
        {
            Die(source);
        }

        private void OnAttackedInternal(GameObject source)
        {
            Vector3 dangerPos = source != null ? source.transform.position : transform.position - transform.forward;
            AlertToDanger(dangerPos);
            RaiseAssaultCrime(source, "Assaulted Civilian");
        }

        private void Die(GameObject source)
        {
            if (_isDead) return;
            _isDead = true;
            CurrentState = PedestrianState.Dead;

            RaiseAssaultCrime(source, "Killed Civilian");

            if (_navAgent != null && _navAgent.enabled)
            {
                _navAgent.isStopped = true;
                _navAgent.enabled = false;
            }

            if (_charController != null && _charController.enabled)
            {
                _charController.enabled = false;
            }

            if (animator != null)
            {
                animator.enabled = false;
            }

            ActivateRagdollOrFallOver(source);

            int cashReward = UnityEngine.Random.Range(minCashDrop, Mathf.Max(minCashDrop, maxCashDrop) + 1);
            OnAnyPedestrianKilled?.Invoke(transform.position, cashReward);
            OnKilled?.Invoke(this, source);

            if (despawnDelay > 0f)
            {
                Destroy(gameObject, despawnDelay);
            }
        }

        private void RaiseAssaultCrime(GameObject source, string description)
        {
            if (Time.time - _lastCrimeReportTime < crimeReportCooldown && !_isDead)
                return;

            _lastCrimeReportTime = Time.time;

            CityId city = fallbackCityId;
            if (useCityManagerForCityId && CityManager.Instance != null)
            {
                city = CityManager.Instance.CurrentCity;
            }

            WorldCrimeEvents.RaiseCrimeCommitted(new CrimeEventData(
                CrimeType.Assault,
                transform.position,
                city,
                source,
                gameObject,
                1,
                description));
        }

        private void HandleAnyGunshot(Vector3 origin, Vector3 direction)
        {
            if (_isDead) return;
            if ((transform.position - origin).sqrMagnitude <= gunshotHearingRadius * gunshotHearingRadius)
            {
                AlertToDanger(origin);
            }
        }

        private void HandleAnyExplosion(Vector3 origin, float radius)
        {
            if (_isDead) return;
            float hearDist = Mathf.Max(explosionHearingRadius, radius * 4f);
            if ((transform.position - origin).sqrMagnitude <= hearDist * hearDist)
            {
                AlertToDanger(origin);
            }
        }

        private void UpdateIdle()
        {
            _idleTimer -= Time.deltaTime;
            if (_idleTimer <= 0f)
            {
                CurrentState = PedestrianState.Walking;
                PickNextWalkTarget();
            }
        }

        private void UpdateWalking()
        {
            if (CanUseNavAgent())
            {
                _navAgent.speed = walkSpeed;
                if (!_navAgent.pathPending && _navAgent.remainingDistance <= waypointArrivalDistance)
                {
                    EnterIdleOrNextWaypoint();
                }
                return;
            }

            MoveTowardTarget(walkSpeed);
            Vector3 flatDelta = _currentTarget - transform.position;
            flatDelta.y = 0f;
            if (flatDelta.magnitude <= waypointArrivalDistance)
            {
                EnterIdleOrNextWaypoint();
            }
        }

        private void UpdatePanicking()
        {
            _panicTimer -= Time.deltaTime;
            if (_panicTimer <= 0f)
            {
                CurrentState = PedestrianState.Walking;
                PickNextWalkTarget();
                return;
            }

            if (CanUseNavAgent())
            {
                _navAgent.speed = panicRunSpeed;
                if (!_navAgent.pathPending && _navAgent.remainingDistance <= waypointArrivalDistance)
                {
                    // Keep running further away while panic timer remains
                    Vector3 forward = transform.forward;
                    _currentTarget = transform.position + forward * 16f;
                    if (NavMesh.SamplePosition(_currentTarget, out NavMeshHit hit, 6f, NavMesh.AllAreas))
                    {
                        _currentTarget = hit.position;
                    }
                    _navAgent.SetDestination(_currentTarget);
                }
                return;
            }

            MoveTowardTarget(panicRunSpeed);
            Vector3 flatDelta = _currentTarget - transform.position;
            flatDelta.y = 0f;
            if (flatDelta.magnitude <= waypointArrivalDistance)
            {
                _currentTarget = transform.position + transform.forward * 14f;
            }
        }

        private void EnterIdleOrNextWaypoint()
        {
            if (HasWaypoints())
            {
                PickNextWalkTarget();
            }
            else
            {
                CurrentState = PedestrianState.Idle;
                _idleTimer = UnityEngine.Random.Range(idlePauseMin, idlePauseMax);
            }
        }

        private bool HasWaypoints()
        {
            return _customWaypointPositions.Count > 0 || sidewalkWaypoints.Count > 0;
        }

        private void PickNextWalkTarget()
        {
            if (_customWaypointPositions.Count > 0)
            {
                _waypointIndex = _waypointIndex % _customWaypointPositions.Count;
                _currentTarget = _customWaypointPositions[_waypointIndex];
                _waypointIndex = (_waypointIndex + 1) % _customWaypointPositions.Count;
            }
            else if (sidewalkWaypoints.Count > 0)
            {
                _waypointIndex = _waypointIndex % sidewalkWaypoints.Count;
                Transform wp = sidewalkWaypoints[_waypointIndex];
                _currentTarget = wp != null ? wp.position : _spawnPosition;
                _waypointIndex = (_waypointIndex + 1) % sidewalkWaypoints.Count;
            }
            else
            {
                Vector2 randomCircle = UnityEngine.Random.insideUnitCircle * wanderRadius;
                _currentTarget = _spawnPosition + new Vector3(randomCircle.x, 0f, randomCircle.y);
            }

            if (CanUseNavAgent())
            {
                _navAgent.speed = walkSpeed;
                if (NavMesh.SamplePosition(_currentTarget, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                {
                    _currentTarget = hit.position;
                }
                _navAgent.SetDestination(_currentTarget);
            }
        }

        private void MoveTowardTarget(float speed)
        {
            Vector3 toTarget = _currentTarget - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.001f) return;

            Vector3 dir = toTarget.normalized;

            // Simple obstacle avoidance so ambient pedestrians steer around buildings/cars
            Vector3 rayOrigin = transform.position + Vector3.up * 0.9f;
            if (Physics.Raycast(rayOrigin, dir, obstacleAvoidDistance, obstacleLayerMask, QueryTriggerInteraction.Ignore))
            {
                Vector3 right = Quaternion.Euler(0f, 65f, 0f) * dir;
                if (!Physics.Raycast(rayOrigin, right, obstacleAvoidDistance, obstacleLayerMask, QueryTriggerInteraction.Ignore))
                {
                    dir = right;
                }
                else
                {
                    dir = Quaternion.Euler(0f, -65f, 0f) * dir;
                }
                _currentTarget = transform.position + dir * 6f;
            }

            Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSpeed * Time.deltaTime);

            Vector3 horizontalMove = dir * (speed * Time.deltaTime);
            if (_charController != null && _charController.enabled)
            {
                if (_charController.isGrounded && _verticalVelocity < 0f)
                    _verticalVelocity = -2f;
                _verticalVelocity += -19.62f * Time.deltaTime;
                Vector3 move = horizontalMove + Vector3.up * (_verticalVelocity * Time.deltaTime);
                _charController.Move(move);
            }
            else
            {
                Vector3 nextPos = transform.position + horizontalMove;
                if (Physics.Raycast(nextPos + Vector3.up * 2f, Vector3.down, out RaycastHit groundHit, 5f, groundLayerMask, QueryTriggerInteraction.Ignore))
                {
                    nextPos.y = groundHit.point.y;
                }
                transform.position = nextPos;
            }
        }

        private bool CanUseNavAgent()
        {
            return _navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh;
        }

        private void UpdateVisualAnimation()
        {
            float currentSpeed = 0f;
            if (CurrentState == PedestrianState.Walking) currentSpeed = walkSpeed;
            else if (CurrentState == PedestrianState.Panicking) currentSpeed = panicRunSpeed;

            if (animator != null)
            {
                animator.SetFloat(AnimSpeedHash, currentSpeed);
                animator.SetBool(AnimPanicHash, CurrentState == PedestrianState.Panicking);
            }

            if (_hasProceduralVisual && _leftLegPivot != null && _rightLegPivot != null)
            {
                if (currentSpeed > 0.1f)
                {
                    float freq = CurrentState == PedestrianState.Panicking ? 12f : 6f;
                    float amp = CurrentState == PedestrianState.Panicking ? 42f : 26f;
                    _proceduralWalkPhase += Time.deltaTime * freq;
                    float swing = Mathf.Sin(_proceduralWalkPhase) * amp;

                    _leftLegPivot.localRotation = Quaternion.Euler(swing, 0f, 0f);
                    _rightLegPivot.localRotation = Quaternion.Euler(-swing, 0f, 0f);
                    if (_leftArmPivot != null)
                        _leftArmPivot.localRotation = Quaternion.Euler(-swing * 0.75f, 0f, 0f);
                    if (_rightArmPivot != null)
                        _rightArmPivot.localRotation = Quaternion.Euler(swing * 0.75f, 0f, 0f);
                }
                else
                {
                    _leftLegPivot.localRotation = Quaternion.Slerp(_leftLegPivot.localRotation, Quaternion.identity, 10f * Time.deltaTime);
                    _rightLegPivot.localRotation = Quaternion.Slerp(_rightLegPivot.localRotation, Quaternion.identity, 10f * Time.deltaTime);
                    if (_leftArmPivot != null)
                        _leftArmPivot.localRotation = Quaternion.Slerp(_leftArmPivot.localRotation, Quaternion.identity, 10f * Time.deltaTime);
                    if (_rightArmPivot != null)
                        _rightArmPivot.localRotation = Quaternion.Slerp(_rightArmPivot.localRotation, Quaternion.identity, 10f * Time.deltaTime);
                }
            }
        }

        private void CacheRagdollParts()
        {
            Rigidbody[] allBodies = GetComponentsInChildren<Rigidbody>(true);
            var ragdollList = new List<Rigidbody>();
            for (int i = 0; i < allBodies.Length; i++)
            {
                if (allBodies[i] != _rootRigidbody)
                {
                    allBodies[i].isKinematic = true;
                    ragdollList.Add(allBodies[i]);
                }
            }
            _ragdollBodies = ragdollList.ToArray();

            Collider[] allCols = GetComponentsInChildren<Collider>(true);
            var colList = new List<Collider>();
            for (int i = 0; i < allCols.Length; i++)
            {
                if (allCols[i] != _mainCollider)
                {
                    colList.Add(allCols[i]);
                }
            }
            _ragdollColliders = colList.ToArray();
        }

        private void ActivateRagdollOrFallOver(GameObject source)
        {
            Vector3 knockDir = source != null ? (transform.position - source.transform.position) : -transform.forward;
            knockDir.y = 0f;
            if (knockDir.sqrMagnitude < 0.001f) knockDir = -transform.forward;
            knockDir.Normalize();

            if (_ragdollBodies != null && _ragdollBodies.Length > 0)
            {
                if (_mainCollider != null) _mainCollider.enabled = false;
                for (int i = 0; i < _ragdollColliders.Length; i++)
                {
                    if (_ragdollColliders[i] != null) _ragdollColliders[i].enabled = true;
                }
                for (int i = 0; i < _ragdollBodies.Length; i++)
                {
                    Rigidbody rb = _ragdollBodies[i];
                    if (rb != null)
                    {
                        rb.isKinematic = false;
                        rb.AddForce((knockDir + Vector3.up * 0.35f) * 4.5f, ForceMode.Impulse);
                    }
                }
                return;
            }

            // Fallback: enable physics fall-over on root Rigidbody
            Rigidbody rootRb = _rootRigidbody;
            if (rootRb == null)
            {
                rootRb = gameObject.AddComponent<Rigidbody>();
                rootRb.mass = 65f;
            }
            rootRb.isKinematic = false;
            rootRb.constraints = RigidbodyConstraints.None;
            rootRb.AddForce((knockDir + Vector3.up * 0.3f) * 5f, ForceMode.Impulse);
            rootRb.AddTorque(transform.right * 4f + transform.forward * UnityEngine.Random.Range(-2f, 2f), ForceMode.Impulse);
        }

        private void BuildProceduralPedestrianVisual()
        {
            _hasProceduralVisual = true;
            _visualRoot = new GameObject("PedestrianVisual").transform;
            _visualRoot.SetParent(transform, false);

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            Color[] shirtPalette =
            {
                new Color(0.18f, 0.42f, 0.72f),
                new Color(0.75f, 0.22f, 0.22f),
                new Color(0.22f, 0.58f, 0.34f),
                new Color(0.82f, 0.62f, 0.18f),
                new Color(0.45f, 0.28f, 0.58f),
                new Color(0.85f, 0.85f, 0.85f)
            };
            Color[] pantsPalette =
            {
                new Color(0.15f, 0.18f, 0.26f),
                new Color(0.24f, 0.22f, 0.20f),
                new Color(0.10f, 0.10f, 0.12f),
                new Color(0.32f, 0.28f, 0.22f)
            };
            Color[] skinPalette =
            {
                new Color(0.90f, 0.73f, 0.60f),
                new Color(0.78f, 0.58f, 0.44f),
                new Color(0.55f, 0.37f, 0.26f),
                new Color(0.95f, 0.82f, 0.72f)
            };

            Material shirtMat = CreateMat(shader, shirtPalette[UnityEngine.Random.Range(0, shirtPalette.Length)], 0.15f);
            Material pantsMat = CreateMat(shader, pantsPalette[UnityEngine.Random.Range(0, pantsPalette.Length)], 0.1f);
            Material skinMat = CreateMat(shader, skinPalette[UnityEngine.Random.Range(0, skinPalette.Length)], 0.2f);
            Material hairMat = CreateMat(shader, new Color(0.12f, 0.09f, 0.07f), 0.2f);

            // Torso
            CreateBodyPart("Torso", PrimitiveType.Cube, _visualRoot, new Vector3(0f, 1.15f, 0f), new Vector3(0.42f, 0.55f, 0.24f), shirtMat);

            // Head & Hair
            CreateBodyPart("Head", PrimitiveType.Sphere, _visualRoot, new Vector3(0f, 1.62f, 0f), new Vector3(0.28f, 0.30f, 0.28f), skinMat);
            CreateBodyPart("Hair", PrimitiveType.Sphere, _visualRoot, new Vector3(0f, 1.68f, -0.02f), new Vector3(0.29f, 0.22f, 0.29f), hairMat);

            // Legs
            _leftLegPivot = new GameObject("LeftLegPivot").transform;
            _leftLegPivot.SetParent(_visualRoot, false);
            _leftLegPivot.localPosition = new Vector3(-0.11f, 0.88f, 0f);
            CreateBodyPart("LeftLeg", PrimitiveType.Cube, _leftLegPivot, new Vector3(0f, -0.44f, 0f), new Vector3(0.16f, 0.88f, 0.18f), pantsMat);

            _rightLegPivot = new GameObject("RightLegPivot").transform;
            _rightLegPivot.SetParent(_visualRoot, false);
            _rightLegPivot.localPosition = new Vector3(0.11f, 0.88f, 0f);
            CreateBodyPart("RightLeg", PrimitiveType.Cube, _rightLegPivot, new Vector3(0f, -0.44f, 0f), new Vector3(0.16f, 0.88f, 0.18f), pantsMat);

            // Arms
            _leftArmPivot = new GameObject("LeftArmPivot").transform;
            _leftArmPivot.SetParent(_visualRoot, false);
            _leftArmPivot.localPosition = new Vector3(-0.28f, 1.38f, 0f);
            CreateBodyPart("LeftArm", PrimitiveType.Cube, _leftArmPivot, new Vector3(0f, -0.30f, 0f), new Vector3(0.13f, 0.60f, 0.14f), shirtMat);

            _rightArmPivot = new GameObject("RightArmPivot").transform;
            _rightArmPivot.SetParent(_visualRoot, false);
            _rightArmPivot.localPosition = new Vector3(0.28f, 1.38f, 0f);
            CreateBodyPart("RightArm", PrimitiveType.Cube, _rightArmPivot, new Vector3(0f, -0.30f, 0f), new Vector3(0.13f, 0.60f, 0.14f), shirtMat);
        }

        private static GameObject CreateBodyPart(string partName, PrimitiveType primitive, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject part = GameObject.CreatePrimitive(primitive);
            part.name = partName;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localScale = scale;

            Collider col = part.GetComponent<Collider>();
            if (col != null) Destroy(col);

            Renderer r = part.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return part;
        }

        private static Material CreateMat(Shader shader, Color color, float smoothness)
        {
            Material mat = new Material(shader);
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
            return mat;
        }
    }
}
