using System;
using System.Collections.Generic;
using Hurricane.Police;
using Hurricane.Vehicles;
using UnityEngine;
using UnityEngine.Events;

namespace Hurricane.World
{
    /// <summary>
    /// Trigger-based 3D Player Home / Safehouse component.
    /// Supports purchasing the property, healing the player to 100%, saving the game,
    /// clearing 1-star wanted heat (laying low), and spawning a garage vehicle.
    /// </summary>
    [DisallowMultipleComponent]
    public class SafehouseProperty : MonoBehaviour
    {
        [Header("Property Identity")]
        [SerializeField] private string propertyId = "";
        [SerializeField] private string propertyName = "Gavn Safehouse";
        [SerializeField] private CityId cityId = CityId.SmallTown;

        [Header("Ownership & Economy")]
        [SerializeField, Min(0)] private int purchasePrice = 1500;
        [SerializeField] private bool isStarterHome = false;

        [Header("Spawn & Garage")]
        [Tooltip("Where the player spawns when resting/loading at this safehouse. Defaults to this transform.")]
        [SerializeField] private Transform spawnPoint;

        [Tooltip("Where the garage vehicle spawns. Defaults to an offset beside this safehouse.")]
        [SerializeField] private Transform garageSpawnPoint;

        [Tooltip("Optional vehicle prefab to spawn in the garage. If null, a procedural drivable car is created.")]
        [SerializeField] private GameObject garageVehiclePrefab;

        [Header("Trigger Zone")]
        [Tooltip("Trigger collider for the safehouse zone. Auto-resolved if left unassigned.")]
        [SerializeField] private Collider zoneCollider;

        [Header("Unity Events")]
        public UnityEvent<SafehouseProperty> onPlayerEnteredSafehouseZoneUnity;
        public UnityEvent<SafehouseProperty> onPlayerExitedSafehouseZoneUnity;
        public UnityEvent<SafehouseProperty> onSafehousePurchasedUnity;
        public UnityEvent<SafehouseProperty> onPlayerRestedUnity;
        public UnityEvent<GameObject> onGarageVehicleSpawnedUnity;

        // Instance C# Events
        public event Action<SafehouseProperty> OnPlayerEnteredSafehouseZone;
        public event Action<SafehouseProperty> OnPlayerExitedSafehouseZone;
        public event Action<SafehouseProperty> OnSafehousePurchased;
        public event Action<SafehouseProperty> OnPlayerRested;
        public event Action<SafehouseProperty, GameObject> OnGarageVehicleSpawned;

        // Static convenience events
        public static event Action<SafehouseProperty> OnAnyPlayerEnteredSafehouseZone;
        public static event Action<SafehouseProperty> OnAnyPlayerExitedSafehouseZone;

        private readonly HashSet<Collider> _occupantsInside = new HashSet<Collider>();
        private GameObject _activeGarageVehicle;

        /// <summary>Unique identifier for persistence.</summary>
        public string PropertyId
        {
            get
            {
                if (string.IsNullOrWhiteSpace(propertyId))
                {
                    propertyId = $"{cityId}_{gameObject.name}".Replace(" ", "_").ToLowerInvariant();
                }
                return propertyId;
            }
        }

        public string PropertyName => string.IsNullOrWhiteSpace(propertyName) ? gameObject.name : propertyName;
        public CityId CityId => cityId;
        public int PurchasePrice => isStarterHome ? 0 : Mathf.Max(0, purchasePrice);
        public bool IsStarterHome => isStarterHome;
        public Transform SpawnPoint => spawnPoint != null ? spawnPoint : transform;
        public Transform GarageSpawnPoint => garageSpawnPoint != null ? garageSpawnPoint : transform;
        public GameObject GarageVehiclePrefab => garageVehiclePrefab;
        public bool IsOwned { get; private set; }
        public bool IsPlayerInside { get; private set; }
        public GameObject ActiveGarageVehicle => _activeGarageVehicle;

        private void Awake()
        {
            if (zoneCollider == null)
            {
                zoneCollider = GetComponent<Collider>();
            }

            if (zoneCollider != null && !zoneCollider.isTrigger)
            {
                zoneCollider.isTrigger = true;
            }

            if (isStarterHome || purchasePrice <= 0)
            {
                IsOwned = true;
            }
        }

        private void Start()
        {
            if (SafehouseManager.Instance != null)
            {
                SafehouseManager.Instance.RegisterSafehouse(this);
            }
        }

        private void OnDestroy()
        {
            if (SafehouseManager.Instance != null)
            {
                SafehouseManager.Instance.UnregisterSafehouse(this);
            }
        }

        private void Reset()
        {
            zoneCollider = GetComponent<Collider>();
            if (zoneCollider != null)
            {
                zoneCollider.isTrigger = true;
            }

            if (string.IsNullOrWhiteSpace(propertyId))
            {
                propertyId = $"{cityId}_{gameObject.name}".Replace(" ", "_").ToLowerInvariant();
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsPlayerOrPlayerVehicle(other)) return;

            bool wasInside = IsPlayerInside;
            _occupantsInside.Add(other);
            IsPlayerInside = _occupantsInside.Count > 0;

            if (!wasInside && IsPlayerInside)
            {
                OnPlayerEnteredSafehouseZone?.Invoke(this);
                OnAnyPlayerEnteredSafehouseZone?.Invoke(this);
                onPlayerEnteredSafehouseZoneUnity?.Invoke(this);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (!_occupantsInside.Remove(other)) return;

            // Prune destroyed colliders if any
            _occupantsInside.RemoveWhere(c => c == null);

            bool wasInside = IsPlayerInside;
            IsPlayerInside = _occupantsInside.Count > 0;

            if (wasInside && !IsPlayerInside)
            {
                OnPlayerExitedSafehouseZone?.Invoke(this);
                OnAnyPlayerExitedSafehouseZone?.Invoke(this);
                onPlayerExitedSafehouseZoneUnity?.Invoke(this);
            }
        }

        /// <summary>
        /// Updates ownership state (typically called by SafehouseManager when loading or purchasing).
        /// </summary>
        public void SetOwned(bool owned)
        {
            IsOwned = owned || isStarterHome;
        }

        /// <summary>
        /// Attempts to purchase this safehouse via SafehouseManager (or locally if no manager exists).
        /// </summary>
        public bool TryBuy()
        {
            if (SafehouseManager.Instance != null)
            {
                return SafehouseManager.Instance.TryBuySafehouse(this);
            }

            if (IsOwned) return false;
            if (GameManager.Instance != null && PurchasePrice > 0)
            {
                if (!GameManager.Instance.TrySpendCash(PurchasePrice, $"Buy Safehouse: {PropertyName}"))
                {
                    return false;
                }
            }

            SetOwned(true);
            NotifyPurchased();
            return true;
        }

        /// <summary>
        /// Heals the player to 100%, saves the game, and clears 1-star wanted heat (laying low).
        /// </summary>
        public bool RestAndSave()
        {
            if (SafehouseManager.Instance != null)
            {
                return SafehouseManager.Instance.RestAtSafehouse(this);
            }

            if (!IsOwned) return false;

            HealPlayerFallback();
            ClearLowWantedHeat();
            if (GameManager.Instance != null)
            {
                GameManager.Instance.SaveGame();
            }

            NotifyRested();
            return true;
        }

        /// <summary>
        /// Clears 1-star wanted heat when laying low at an owned safehouse.
        /// Returns true if heat was cleared (or already 0).
        /// </summary>
        public bool ClearLowWantedHeat()
        {
            if (!IsOwned) return false;

            if (WantedSystem.Instance != null)
            {
                if (WantedSystem.Instance.WantedStars == 1)
                {
                    WantedSystem.Instance.ClearWantedLevel($"Laid low at {PropertyName}");
                    return true;
                }

                return WantedSystem.Instance.WantedStars == 0;
            }

            if (GameManager.Instance != null && GameManager.Instance.WantedStars == 1)
            {
                GameManager.Instance.SetWantedStars(0);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Spawns (or respawns) the garage vehicle at this safehouse's garage spawn point.
        /// </summary>
        public GameObject SpawnGarageVehicle()
        {
            if (SafehouseManager.Instance != null)
            {
                return SafehouseManager.Instance.SpawnGarageCar(this);
            }

            if (!IsOwned) return null;

            Vector3 spawnPos = GetGarageWorldPosition();
            Quaternion spawnRot = GarageSpawnPoint.rotation;

            if (_activeGarageVehicle != null)
            {
                Destroy(_activeGarageVehicle);
            }

            GameObject spawned = garageVehiclePrefab != null
                ? Instantiate(garageVehiclePrefab, spawnPos, spawnRot)
                : CreateFallbackGarageCar(spawnPos, spawnRot);

            NotifyGarageVehicleSpawned(spawned);
            return spawned;
        }

        internal void NotifyPurchased()
        {
            OnSafehousePurchased?.Invoke(this);
            onSafehousePurchasedUnity?.Invoke(this);
        }

        internal void NotifyRested()
        {
            OnPlayerRested?.Invoke(this);
            onPlayerRestedUnity?.Invoke(this);
        }

        internal void NotifyGarageVehicleSpawned(GameObject vehicle)
        {
            _activeGarageVehicle = vehicle;
            OnGarageVehicleSpawned?.Invoke(this, vehicle);
            onGarageVehicleSpawnedUnity?.Invoke(vehicle);
        }

        internal Vector3 GetGarageWorldPosition()
        {
            if (garageSpawnPoint != null)
            {
                return garageSpawnPoint.position;
            }

            return SpawnPoint.position + (SpawnPoint.right * 4.5f) + (Vector3.up * 0.25f);
        }

        internal static GameObject CreateFallbackGarageCar(Vector3 position, Quaternion rotation)
        {
            var car = new GameObject("SafehouseGarageCar");
            car.transform.SetPositionAndRotation(position, rotation);

            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Chassis";
            body.transform.SetParent(car.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            body.transform.localScale = new Vector3(1.9f, 0.7f, 4.1f);

            var cabin = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cabin.name = "Cabin";
            cabin.transform.SetParent(car.transform, false);
            cabin.transform.localPosition = new Vector3(0f, 1.1f, -0.2f);
            cabin.transform.localScale = new Vector3(1.65f, 0.55f, 2.0f);

            var rb = car.AddComponent<Rigidbody>();
            rb.mass = 1250f;

            car.AddComponent<VehicleController>();
            return car;
        }

        private static void HealPlayerFallback()
        {
            var player = FindFirstObjectByType<PlayerController>();
            if (player != null && player.Health != null)
            {
                player.Health.Heal(player.Health.MaxHealth);
                return;
            }

            if (player != null && player.TryGetComponent<HealthSystem>(out var health))
            {
                health.Heal(health.MaxHealth);
            }
        }

        private static bool IsPlayerOrPlayerVehicle(Collider other)
        {
            if (other == null) return false;
            if (other.CompareTag("Player")) return true;
            if (other.GetComponentInParent<PlayerController>() != null) return true;

            var vehicle = other.GetComponentInParent<VehicleController>();
            return vehicle != null && vehicle.IsPlayerDriving;
        }
    }
}
