using System;
using System.Collections.Generic;
using Hurricane.Police;
using UnityEngine;

namespace Hurricane.World
{
    /// <summary>
    /// Central singleton managing all SafehouseProperty instances, ownership persistence via PlayerPrefs JSON,
    /// economy/health/save/wanted callbacks, resting/laying low, and garage vehicle spawning.
    /// </summary>
    [DisallowMultipleComponent]
    public class SafehouseManager : MonoBehaviour
    {
        public static SafehouseManager Instance { get; private set; }

        [Serializable]
        private class SafehouseSaveData
        {
            public List<string> ownedPropertyIds = new List<string>();
            public string lastSafehouseId = "";
        }

        [Header("Lifecycle & Persistence")]
        [SerializeField] private bool persistAcrossScenes = true;
        [SerializeField] private bool autoDiscoverInScene = true;
        [SerializeField] private string playerPrefsKey = "Hurricane_SafehouseData_v1";

        [Header("Optional Default Garage Prefab")]
        [SerializeField] private GameObject defaultGarageVehiclePrefab;

        private readonly List<SafehouseProperty> _safehouses = new List<SafehouseProperty>();
        private readonly HashSet<string> _ownedPropertyIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string _lastSafehouseId = "";

        // Bound callbacks
        private Func<int> _getCash;
        private Func<int, string, bool> _trySpendCash;
        private Action _healPlayer;
        private Action _saveGame;
        private Action _clearLowHeat;

        /// <summary>All registered safehouse properties.</summary>
        public IReadOnlyList<SafehouseProperty> Safehouses => _safehouses;

        /// <summary>Safehouse the player is currently standing/driving inside, if any.</summary>
        public SafehouseProperty CurrentActiveSafehouse { get; private set; }

        /// <summary>ID of the most recently used safehouse.</summary>
        public string LastSafehouseId => _lastSafehouseId;

        // Events
        public event Action<SafehouseProperty> OnSafehouseRegistered;
        public event Action<SafehouseProperty> OnSafehousePurchased;
        public event Action<SafehouseProperty, string> OnSafehousePurchaseFailed;
        public event Action<SafehouseProperty> OnPlayerRestedAtSafehouse;
        public event Action<SafehouseProperty, GameObject> OnGarageVehicleSpawned;

        public static SafehouseManager GetOrCreate()
        {
            if (Instance != null) return Instance;

            var existing = FindFirstObjectByType<SafehouseManager>();
            if (existing != null) return existing;

            var go = new GameObject("SafehouseManager");
            return go.AddComponent<SafehouseManager>();
        }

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

            LoadOwnershipState();

            if (autoDiscoverInScene)
            {
                RefreshSafehouses();
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _safehouses.Count; i++)
            {
                UnhookSafehouseEvents(_safehouses[i]);
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// Binds external economy, player health, save, and wanted-heat callbacks.
        /// </summary>
        public void BindEconomyCallbacks(
            Func<int> getCash,
            Func<int, string, bool> trySpendCash,
            Action healPlayer,
            Action saveGame,
            Action clearLowHeat)
        {
            _getCash = getCash;
            _trySpendCash = trySpendCash;
            _healPlayer = healPlayer;
            _saveGame = saveGame;
            _clearLowHeat = clearLowHeat;
        }

        /// <summary>
        /// Discovers all SafehouseProperty components in the active scene and syncs ownership.
        /// </summary>
        public void RefreshSafehouses()
        {
            var found = FindObjectsByType<SafehouseProperty>(FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                RegisterSafehouse(found[i]);
            }
        }

        /// <summary>
        /// Registers a safehouse with the manager and applies persisted ownership state.
        /// </summary>
        public void RegisterSafehouse(SafehouseProperty safehouse)
        {
            if (safehouse == null) return;

            if (!_safehouses.Contains(safehouse))
            {
                _safehouses.Add(safehouse);
                HookSafehouseEvents(safehouse);
                OnSafehouseRegistered?.Invoke(safehouse);
            }

            bool shouldOwn = safehouse.IsStarterHome ||
                             safehouse.PurchasePrice <= 0 ||
                             _ownedPropertyIds.Contains(safehouse.PropertyId);
            safehouse.SetOwned(shouldOwn);

            if (shouldOwn && _ownedPropertyIds.Add(safehouse.PropertyId))
            {
                SaveOwnershipState();
            }
        }

        /// <summary>
        /// Unregisters a safehouse (e.g., when destroyed on scene unload).
        /// </summary>
        public void UnregisterSafehouse(SafehouseProperty safehouse)
        {
            if (safehouse == null) return;

            UnhookSafehouseEvents(safehouse);
            _safehouses.Remove(safehouse);

            if (CurrentActiveSafehouse == safehouse)
            {
                CurrentActiveSafehouse = null;
            }
        }

        /// <summary>
        /// Attempts to purchase the specified safehouse using bound economy callbacks (or GameManager fallback).
        /// </summary>
        public bool TryBuySafehouse(SafehouseProperty safehouse)
        {
            if (safehouse == null) return false;

            RegisterSafehouse(safehouse);

            if (safehouse.IsOwned)
            {
                OnSafehousePurchaseFailed?.Invoke(safehouse, "Already owned");
                return false;
            }

            int price = safehouse.PurchasePrice;
            if (price > 0)
            {
                int currentCash = GetCashSafe();
                if (currentCash < price)
                {
                    OnSafehousePurchaseFailed?.Invoke(safehouse, "Insufficient funds");
                    return false;
                }

                if (!TrySpendCashSafe(price, $"Buy Safehouse: {safehouse.PropertyName}"))
                {
                    OnSafehousePurchaseFailed?.Invoke(safehouse, "Payment declined");
                    return false;
                }
            }

            safehouse.SetOwned(true);
            _ownedPropertyIds.Add(safehouse.PropertyId);
            _lastSafehouseId = safehouse.PropertyId;
            SaveOwnershipState();
            SaveGameSafe();

            safehouse.NotifyPurchased();
            OnSafehousePurchased?.Invoke(safehouse);
            return true;
        }

        /// <summary>
        /// Rests at an owned safehouse: heals player to 100%, clears 1-star wanted heat (laying low),
        /// records it as the last safehouse, and saves the game.
        /// </summary>
        public bool RestAtSafehouse(SafehouseProperty safehouse)
        {
            if (safehouse == null) return false;

            RegisterSafehouse(safehouse);
            if (!safehouse.IsOwned) return false;

            HealPlayerSafe();
            ClearLowHeatSafe(safehouse);

            _lastSafehouseId = safehouse.PropertyId;
            SaveOwnershipState();
            SaveGameSafe();

            safehouse.NotifyRested();
            OnPlayerRestedAtSafehouse?.Invoke(safehouse);
            return true;
        }

        /// <summary>
        /// Spawns (or replaces) a garage vehicle at the owned safehouse's garage spawn point.
        /// </summary>
        public GameObject SpawnGarageCar(SafehouseProperty safehouse)
        {
            if (safehouse == null) return null;

            RegisterSafehouse(safehouse);
            if (!safehouse.IsOwned) return null;

            Vector3 spawnPos = safehouse.GetGarageWorldPosition();
            Quaternion spawnRot = safehouse.GarageSpawnPoint.rotation;

            if (safehouse.ActiveGarageVehicle != null)
            {
                Destroy(safehouse.ActiveGarageVehicle);
            }

            GameObject prefab = safehouse.GarageVehiclePrefab != null
                ? safehouse.GarageVehiclePrefab
                : defaultGarageVehiclePrefab;

            GameObject spawned = prefab != null
                ? Instantiate(prefab, spawnPos, spawnRot)
                : SafehouseProperty.CreateFallbackGarageCar(spawnPos, spawnRot);

            safehouse.NotifyGarageVehicleSpawned(spawned);
            OnGarageVehicleSpawned?.Invoke(safehouse, spawned);
            return spawned;
        }

        public bool IsPropertyOwned(string propertyId)
        {
            return !string.IsNullOrWhiteSpace(propertyId) && _ownedPropertyIds.Contains(propertyId);
        }

        public SafehouseProperty GetSafehouseById(string propertyId)
        {
            if (string.IsNullOrWhiteSpace(propertyId)) return null;

            for (int i = 0; i < _safehouses.Count; i++)
            {
                SafehouseProperty prop = _safehouses[i];
                if (prop != null && string.Equals(prop.PropertyId, propertyId, StringComparison.OrdinalIgnoreCase))
                {
                    return prop;
                }
            }
            return null;
        }

        public SafehouseProperty GetNearestOwnedSafehouse(Vector3 worldPosition)
        {
            SafehouseProperty nearest = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < _safehouses.Count; i++)
            {
                SafehouseProperty prop = _safehouses[i];
                if (prop == null || !prop.IsOwned) continue;

                float distSq = (prop.SpawnPoint.position - worldPosition).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    nearest = prop;
                }
            }
            return nearest;
        }

        public void SaveOwnershipState()
        {
            var data = new SafehouseSaveData
            {
                ownedPropertyIds = new List<string>(_ownedPropertyIds),
                lastSafehouseId = _lastSafehouseId ?? ""
            };

            string json = JsonUtility.ToJson(data);
            PlayerPrefs.SetString(playerPrefsKey, json);
            PlayerPrefs.Save();
        }

        public void LoadOwnershipState()
        {
            _ownedPropertyIds.Clear();
            _lastSafehouseId = "";

            if (!PlayerPrefs.HasKey(playerPrefsKey)) return;

            string json = PlayerPrefs.GetString(playerPrefsKey, "");
            if (string.IsNullOrWhiteSpace(json)) return;

            try
            {
                var data = JsonUtility.FromJson<SafehouseSaveData>(json);
                if (data != null)
                {
                    if (data.ownedPropertyIds != null)
                    {
                        for (int i = 0; i < data.ownedPropertyIds.Count; i++)
                        {
                            if (!string.IsNullOrWhiteSpace(data.ownedPropertyIds[i]))
                            {
                                _ownedPropertyIds.Add(data.ownedPropertyIds[i]);
                            }
                        }
                    }
                    _lastSafehouseId = data.lastSafehouseId ?? "";
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SafehouseManager] Failed to parse saved safehouse data: {ex.Message}");
            }
        }

        public void ClearSavedOwnership()
        {
            _ownedPropertyIds.Clear();
            _lastSafehouseId = "";
            PlayerPrefs.DeleteKey(playerPrefsKey);
            PlayerPrefs.Save();

            for (int i = 0; i < _safehouses.Count; i++)
            {
                if (_safehouses[i] != null)
                {
                    _safehouses[i].SetOwned(_safehouses[i].IsStarterHome || _safehouses[i].PurchasePrice <= 0);
                }
            }
        }

        private void HookSafehouseEvents(SafehouseProperty safehouse)
        {
            if (safehouse == null) return;
            safehouse.OnPlayerEnteredSafehouseZone += HandleSafehouseEntered;
            safehouse.OnPlayerExitedSafehouseZone += HandleSafehouseExited;
        }

        private void UnhookSafehouseEvents(SafehouseProperty safehouse)
        {
            if (safehouse == null) return;
            safehouse.OnPlayerEnteredSafehouseZone -= HandleSafehouseEntered;
            safehouse.OnPlayerExitedSafehouseZone -= HandleSafehouseExited;
        }

        private void HandleSafehouseEntered(SafehouseProperty safehouse)
        {
            CurrentActiveSafehouse = safehouse;
        }

        private void HandleSafehouseExited(SafehouseProperty safehouse)
        {
            if (CurrentActiveSafehouse == safehouse)
            {
                CurrentActiveSafehouse = null;
            }
        }

        private int GetCashSafe()
        {
            if (_getCash != null) return _getCash.Invoke();
            if (GameManager.Instance != null) return GameManager.Instance.Cash;
            return 0;
        }

        private bool TrySpendCashSafe(int amount, string reason)
        {
            if (_trySpendCash != null) return _trySpendCash.Invoke(amount, reason);
            if (GameManager.Instance != null) return GameManager.Instance.TrySpendCash(amount, reason);
            return false;
        }

        private void HealPlayerSafe()
        {
            if (_healPlayer != null)
            {
                _healPlayer.Invoke();
                return;
            }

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

        private void SaveGameSafe()
        {
            if (_saveGame != null)
            {
                _saveGame.Invoke();
                return;
            }

            if (GameManager.Instance != null)
            {
                GameManager.Instance.SaveGame();
            }
        }

        private void ClearLowHeatSafe(SafehouseProperty safehouse)
        {
            if (_clearLowHeat != null)
            {
                _clearLowHeat.Invoke();
                return;
            }

            if (WantedSystem.Instance != null && WantedSystem.Instance.WantedStars == 1)
            {
                WantedSystem.Instance.ClearWantedLevel($"Laid low at {safehouse.PropertyName}");
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.WantedStars == 1)
            {
                GameManager.Instance.SetWantedStars(0);
            }
        }
    }
}
