using System;
using System.Collections.Generic;
using Hurricane.Audio;
using Hurricane.Graphics;
using Hurricane.Missions;
using Hurricane.Police;
using Hurricane.UI;
using Hurricane.Vehicles;
using Hurricane.VFX;
using Hurricane.World;
using UnityEngine;

namespace Hurricane.Core
{
    /// <summary>
    /// Central runtime integration bridge binding Economy/Progression (GameManager, PhoneAndPassportSystem),
    /// Player/Combat/Shop (PlayerController, WeaponInventory, ShopController, MobileTouchHUD, ThirdPersonCamera),
    /// World/Vehicles (CityManager, TollBorderGate, VehicleController, WorldCrimeEvents, SafehouseManager, NPCPedestrian),
    /// Police/Missions (WantedSystem, PoliceAI, MissionManager, RobinNetworkMission),
    /// Dynamic Weather / Procedural PBR / HDRI Sky / Post-Processing / Volumetrics / VFX / Terrain Deformation,
    /// and Procedural Audio + Minimap/World Map.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class HurricaneGameBridge : MonoBehaviour, IShopEconomyProvider
    {
        public static HurricaneGameBridge Instance { get; private set; }

        [Header("Core Systems (Auto-resolved if left unassigned)")]
        [SerializeField] private GameManager gameManager;
        [SerializeField] private PhoneAndPassportSystem phoneAndPassportSystem;
        [SerializeField] private PlayerController playerController;
        [SerializeField] private WeaponInventory weaponInventory;
        [SerializeField] private ShopController shopController;
        [SerializeField] private MobileTouchHUD mobileTouchHud;
        [SerializeField] private ThirdPersonCamera thirdPersonCamera;
        [SerializeField] private CityManager cityManager;
        [SerializeField] private WantedSystem wantedSystem;
        [SerializeField] private MissionManager missionManager;
        [SerializeField] private RobinNetworkMission robinNetworkMission;

        [Header("Weather, Graphics, VFX, Terrain, Safehouse, Audio & Map (Auto-resolved)")]
        [SerializeField] private WeatherSystem weatherSystem;
        [SerializeField] private ProceduralHDRISky proceduralSky;
        [SerializeField] private ProceduralPBRGenerator proceduralPbr;
        [SerializeField] private CinematicPostProcessing postProcessing;
        [SerializeField] private VolumetricLightingController volumetricLighting;
        [SerializeField] private ParticleSimulationManager particleManager;
        [SerializeField] private TerrainDeformationSystem terrainDeformation;
        [SerializeField] private SafehouseManager safehouseManager;
        [SerializeField] private ProceduralAudioManager audioManager;
        [SerializeField] private MinimapAndWorldMap minimapAndWorldMap;

        [Header("Interaction & Crime Settings")]
        [SerializeField] private float vehicleInteractRadius = 4.0f;
        [SerializeField] private float policeCrimeAlertRadius = 65.0f;

        private bool _isBound;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            ResolveReferences();
            BindAllSystems();
        }

        private void Start()
        {
            ResolveReferences();
            BindAllSystems();
            SyncInitialState();
        }

        private void Update()
        {
            bool inVehicle = playerController != null && playerController.IsInVehicle && playerController.CurrentVehicle != null;
            float speedNorm = 0f;

            if (inVehicle && playerController.CurrentVehicle.TryGetComponent<VehicleController>(out var vc))
            {
                Vector2 move = mobileTouchHud != null ? mobileTouchHud.MoveInput : Vector2.zero;
                bool handbrake = mobileTouchHud != null && mobileTouchHud.IsSprinting;
                float steer = move.x;
                float throttle = Mathf.Max(0f, move.y);
                float brake = Mathf.Max(0f, -move.y);
                vc.SetMobileInput(steer, throttle, brake, handbrake);

                speedNorm = Mathf.Clamp01(vc.CurrentSpeedKmh / 140f);
                if (postProcessing != null)
                {
                    postProcessing.SetDynamicSpeedMotionBlur(speedNorm);
                }
            }
            else if (postProcessing != null)
            {
                postProcessing.SetDynamicSpeedMotionBlur(0f);
            }

            if (audioManager != null)
            {
                audioManager.UpdateVehicleEngine(inVehicle, speedNorm);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            UnbindAllSystems();
        }

        public void ResolveReferences()
        {
            if (gameManager == null) gameManager = GameManager.Instance ?? FindFirstObjectByType<GameManager>();
            if (phoneAndPassportSystem == null) phoneAndPassportSystem = PhoneAndPassportSystem.Instance ?? FindFirstObjectByType<PhoneAndPassportSystem>();
            if (playerController == null) playerController = FindFirstObjectByType<PlayerController>();
            if (weaponInventory == null && playerController != null) weaponInventory = playerController.Weapons ?? playerController.GetComponent<WeaponInventory>();
            if (weaponInventory == null) weaponInventory = FindFirstObjectByType<WeaponInventory>();
            if (shopController == null) shopController = FindFirstObjectByType<ShopController>();
            if (mobileTouchHud == null) mobileTouchHud = MobileTouchHUD.Instance ?? FindFirstObjectByType<MobileTouchHUD>();
            if (thirdPersonCamera == null && Camera.main != null) thirdPersonCamera = Camera.main.GetComponent<ThirdPersonCamera>();
            if (thirdPersonCamera == null) thirdPersonCamera = FindFirstObjectByType<ThirdPersonCamera>();
            if (cityManager == null) cityManager = CityManager.Instance ?? FindFirstObjectByType<CityManager>();
            if (wantedSystem == null) wantedSystem = WantedSystem.Instance ?? FindFirstObjectByType<WantedSystem>();
            if (missionManager == null) missionManager = MissionManager.Instance ?? FindFirstObjectByType<MissionManager>();
            if (robinNetworkMission == null) robinNetworkMission = FindFirstObjectByType<RobinNetworkMission>();

            if (weatherSystem == null) weatherSystem = WeatherSystem.Instance ?? FindFirstObjectByType<WeatherSystem>();
            if (proceduralSky == null) proceduralSky = ProceduralHDRISky.Instance ?? FindFirstObjectByType<ProceduralHDRISky>();
            if (proceduralPbr == null) proceduralPbr = ProceduralPBRGenerator.Instance ?? FindFirstObjectByType<ProceduralPBRGenerator>();
            if (postProcessing == null) postProcessing = CinematicPostProcessing.Instance ?? FindFirstObjectByType<CinematicPostProcessing>();
            if (volumetricLighting == null) volumetricLighting = VolumetricLightingController.Instance ?? FindFirstObjectByType<VolumetricLightingController>();
            if (particleManager == null) particleManager = ParticleSimulationManager.Instance ?? FindFirstObjectByType<ParticleSimulationManager>();
            if (terrainDeformation == null) terrainDeformation = TerrainDeformationSystem.Instance ?? FindFirstObjectByType<TerrainDeformationSystem>();
            if (safehouseManager == null) safehouseManager = SafehouseManager.Instance ?? FindFirstObjectByType<SafehouseManager>();
            if (audioManager == null) audioManager = ProceduralAudioManager.Instance ?? ProceduralAudioManager.GetOrCreate();
            if (minimapAndWorldMap == null) minimapAndWorldMap = MinimapAndWorldMap.Instance ?? FindFirstObjectByType<MinimapAndWorldMap>();
        }

        private void BindAllSystems()
        {
            if (_isBound) return;
            _isBound = true;

            // 1. WantedSystem economy & state callbacks
            if (wantedSystem != null)
            {
                wantedSystem.BindEconomyCallbacks(
                    GetCashSafe,
                    TrySpendCashSafe,
                    AddCashSafe
                );

                wantedSystem.OnWantedLevelChanged += HandleWantedLevelChanged;
                wantedSystem.OnPlayerJailed += HandlePlayerJailed;
                wantedSystem.OnPlayerReleasedFromJail += HandlePlayerReleasedFromJail;
                wantedSystem.OnVpnActivated += HandleVpnActivated;
                wantedSystem.OnVpnDeactivated += HandleVpnDeactivated;
            }

            // 2. MissionManager economy callbacks
            if (missionManager != null)
            {
                missionManager.BindEconomyCallbacks(
                    AddCashSafe,
                    GetCashSafe,
                    TrySpendCashSafe
                );
            }

            // 3. ShopController delegates & IShopEconomyProvider
            if (shopController != null)
            {
                shopController.GetCashDelegate = GetCashSafe;
                shopController.TrySpendCashDelegate = amount => TrySpendCashSafe(amount, "Shop Purchase");
                shopController.HasPhoneDelegate = HasPhoneSafe;
                shopController.HasPassportDelegate = HasPassportSafe;
                shopController.IsVpnActiveDelegate = IsVpnActiveSafe;
                shopController.SetEconomyProvider(this);

                shopController.OnWeaponPurchased += HandleShopWeaponPurchased;
            }

            // 4. TollBorderGate static provider hooks
            TollBorderGate.HasPassportProvider = HasPassportSafe;
            TollBorderGate.WantedLevelProvider = GetWantedStarsSafe;
            TollBorderGate.HasActiveVpnProvider = IsVpnActiveSafe;
            TollBorderGate.TrySpendCashProvider = amount => TrySpendCashSafe(amount, "Border Toll");
            TollBorderGate.ConsumeVpnProvider = ConsumeVpnForBorderEscape;

            // 5. World Crime Events -> WantedSystem & nearby PoliceAI
            WorldCrimeEvents.OnCrimeCommitted += HandleWorldCrimeCommitted;

            // 6. CityManager -> WantedSystem, GameManager, RobinNetworkMission
            if (cityManager != null)
            {
                cityManager.OnCityChanged += HandleCityChanged;
            }

            // 7. PlayerController & VehicleController enter/exit & camera/HUD sync
            if (playerController != null)
            {
                playerController.OnInteractRequested += HandlePlayerInteractRequested;
                playerController.OnExitedVehicle += HandlePlayerExitedVehicle;
            }
            VehicleController.OnAnyVehicleEnterExit += HandleAnyVehicleEnterExit;

            // 8. WeaponInventory <-> GameManager sync + Audio
            if (weaponInventory != null)
            {
                weaponInventory.OnWeaponUnlocked += HandleWeaponInventoryUnlocked;
                weaponInventory.OnWeaponFired += HandleWeaponFiredAudio;
            }

            if (gameManager != null)
            {
                gameManager.OnGameLoaded += HandleGameLoaded;
                gameManager.OnPhonePurchased += RefreshShopSafe;
                gameManager.OnPassportObtained += RefreshShopSafe;
                gameManager.OnVpnStateChanged += HandleGameManagerVpnChanged;
                gameManager.OnCashChanged += HandleGameManagerCashChanged;
                gameManager.OnCashAdded += HandleCashAddedAudio;
            }

            // 9. Weather, Graphics, VFX & Terrain Deformation hooks
            if (weatherSystem != null)
            {
                weatherSystem.OnWeatherChanged += HandleWeatherChanged;
                weatherSystem.OnAtmosphereUpdated += HandleWeatherAtmosphereUpdated;
                weatherSystem.OnLightningFlash += HandleWeatherLightningFlash;
                weatherSystem.OnThunder += HandleWeatherThunderAudio;
            }

            VehicleController.OnAnyTireSkidOrSpray += HandleAnyTireSkidOrSpray;
            ProjectileAndExplosion.OnAnyExplosion += HandleAnyExplosion;
            WeaponInventory.OnAnyMuzzleFlash += HandleAnyMuzzleFlash;
            WeaponInventory.OnAnyBulletHit += HandleAnyBulletHit;

            // 10. Safehouses & Pedestrians
            if (safehouseManager != null)
            {
                safehouseManager.BindEconomyCallbacks(
                    GetCashSafe,
                    TrySpendCashSafe,
                    HealPlayerSafe,
                    SaveGameSafe,
                    ClearLowHeatSafe
                );
                safehouseManager.OnGarageVehicleSpawned += HandleGarageVehicleSpawned;
            }

            NPCPedestrian.OnAnyPedestrianKilled += HandlePedestrianKilled;
        }

        private void UnbindAllSystems()
        {
            if (!_isBound) return;
            _isBound = false;

            if (wantedSystem != null)
            {
                wantedSystem.OnWantedLevelChanged -= HandleWantedLevelChanged;
                wantedSystem.OnPlayerJailed -= HandlePlayerJailed;
                wantedSystem.OnPlayerReleasedFromJail -= HandlePlayerReleasedFromJail;
                wantedSystem.OnVpnActivated -= HandleVpnActivated;
                wantedSystem.OnVpnDeactivated -= HandleVpnDeactivated;
            }

            if (shopController != null)
            {
                shopController.OnWeaponPurchased -= HandleShopWeaponPurchased;
            }

            WorldCrimeEvents.OnCrimeCommitted -= HandleWorldCrimeCommitted;

            if (cityManager != null)
            {
                cityManager.OnCityChanged -= HandleCityChanged;
            }

            if (playerController != null)
            {
                playerController.OnInteractRequested -= HandlePlayerInteractRequested;
                playerController.OnExitedVehicle -= HandlePlayerExitedVehicle;
            }
            VehicleController.OnAnyVehicleEnterExit -= HandleAnyVehicleEnterExit;

            if (weaponInventory != null)
            {
                weaponInventory.OnWeaponUnlocked -= HandleWeaponInventoryUnlocked;
                weaponInventory.OnWeaponFired -= HandleWeaponFiredAudio;
            }

            if (gameManager != null)
            {
                gameManager.OnGameLoaded -= HandleGameLoaded;
                gameManager.OnPhonePurchased -= RefreshShopSafe;
                gameManager.OnPassportObtained -= RefreshShopSafe;
                gameManager.OnVpnStateChanged -= HandleGameManagerVpnChanged;
                gameManager.OnCashChanged -= HandleGameManagerCashChanged;
                gameManager.OnCashAdded -= HandleCashAddedAudio;
            }

            if (weatherSystem != null)
            {
                weatherSystem.OnWeatherChanged -= HandleWeatherChanged;
                weatherSystem.OnAtmosphereUpdated -= HandleWeatherAtmosphereUpdated;
                weatherSystem.OnLightningFlash -= HandleWeatherLightningFlash;
                weatherSystem.OnThunder -= HandleWeatherThunderAudio;
            }

            VehicleController.OnAnyTireSkidOrSpray -= HandleAnyTireSkidOrSpray;
            ProjectileAndExplosion.OnAnyExplosion -= HandleAnyExplosion;
            WeaponInventory.OnAnyMuzzleFlash -= HandleAnyMuzzleFlash;
            WeaponInventory.OnAnyBulletHit -= HandleAnyBulletHit;

            if (safehouseManager != null)
            {
                safehouseManager.OnGarageVehicleSpawned -= HandleGarageVehicleSpawned;
            }

            NPCPedestrian.OnAnyPedestrianKilled -= HandlePedestrianKilled;
        }

        private void HandleGameManagerVpnChanged(bool _) => RefreshShopSafe();
        private void HandleGameManagerCashChanged(int _, int __, string ___) => RefreshShopSafe();

        private void SyncInitialState()
        {
            if (gameManager != null && gameManager.CurrentSave != null)
            {
                gameManager.SyncPlayerNameFromPrefs();
                GameSaveData save = gameManager.CurrentSave;

                if (weaponInventory != null)
                {
                    weaponInventory.LoadOwnedWeapons(save.ownedWeapons);
                }

                if (Enum.TryParse(save.currentCity, true, out CityId savedCity) && cityManager != null)
                {
                    cityManager.SetCurrentCity(savedCity, forceNotify: true);
                }

                if (wantedSystem != null)
                {
                    RegionThreatLevel threat = cityManager != null
                        ? MapThreatLevel(cityManager.CurrentThreatLevel)
                        : MapCityNameToThreat(save.currentCity);

                    string regionName = cityManager != null
                        ? cityManager.GetCityDisplayName(cityManager.CurrentCity)
                        : save.currentCity;

                    wantedSystem.RestoreSavedState(save.wantedStars, save.isJailed, save.activeVpn, regionName, threat);
                }
            }

            if (thirdPersonCamera != null && playerController != null && !playerController.IsInVehicle)
            {
                thirdPersonCamera.SetTarget(playerController.transform, vehicleMode: false);
            }

            if (weatherSystem != null)
            {
                HandleWeatherChanged(weatherSystem.CurrentWeather);
                HandleWeatherAtmosphereUpdated(
                    weatherSystem.CurrentWeather,
                    weatherSystem.RoadWetness,
                    weatherSystem.SnowCoverage,
                    weatherSystem.CurrentFogDensity,
                    weatherSystem.CurrentFogColor,
                    weatherSystem.CurrentSunColor,
                    weatherSystem.CurrentSunIntensity);
            }

            if (audioManager != null)
            {
                audioManager.SetPoliceSirenActive(wantedSystem != null && wantedSystem.WantedStars > 0);
            }

            if (minimapAndWorldMap != null)
            {
                minimapAndWorldMap.RescanWorldTargets();
            }

            RefreshShopSafe();
        }

        #region Economy & Progression Callbacks

        private int GetCashSafe() => gameManager != null ? gameManager.Cash : 0;

        private bool TrySpendCashSafe(int amount, string reason)
        {
            return gameManager != null && gameManager.TrySpendCash(amount, reason);
        }

        private void AddCashSafe(int amount, string reason)
        {
            if (gameManager != null) gameManager.AddCash(amount, reason);
        }

        private bool HasPhoneSafe()
        {
            if (phoneAndPassportSystem != null) return phoneAndPassportSystem.HasPhone;
            return gameManager != null && gameManager.HasPhone;
        }

        private bool HasPassportSafe()
        {
            if (phoneAndPassportSystem != null) return phoneAndPassportSystem.HasPassport;
            return gameManager != null && gameManager.HasPassport;
        }

        private bool IsVpnActiveSafe()
        {
            if (wantedSystem != null && wantedSystem.IsVpnActive) return true;
            return gameManager != null && gameManager.ActiveVpn;
        }

        private int GetWantedStarsSafe()
        {
            if (wantedSystem != null) return wantedSystem.WantedStars;
            return gameManager != null ? gameManager.WantedStars : 0;
        }

        private void ConsumeVpnForBorderEscape()
        {
            if (wantedSystem != null)
            {
                wantedSystem.ClearWantedLevel("5-Star VPN Border Escape");
                wantedSystem.DeactivateVpn();
            }
            if (gameManager != null)
            {
                gameManager.SetActiveVpn(false);
            }
        }

        private void RefreshShopSafe()
        {
            if (shopController != null) shopController.RefreshShopUI();
        }

        #endregion

        #region IShopEconomyProvider Implementation

        int IShopEconomyProvider.GetCash() => GetCashSafe();
        bool IShopEconomyProvider.TrySpendCash(int amount) => TrySpendCashSafe(amount, "Shop Purchase");
        bool IShopEconomyProvider.HasPhone() => HasPhoneSafe();
        bool IShopEconomyProvider.HasPassport() => HasPassportSafe();
        bool IShopEconomyProvider.IsVpnActive() => IsVpnActiveSafe();

        void IShopEconomyProvider.GrantPhone()
        {
            if (gameManager != null && !gameManager.HasPhone)
            {
                gameManager.SetPhoneState(true, gameManager.PhoneNumber);
            }
            if (phoneAndPassportSystem != null) phoneAndPassportSystem.RefreshUI();
        }

        void IShopEconomyProvider.GrantPassport()
        {
            if (phoneAndPassportSystem != null)
            {
                phoneAndPassportSystem.GrantPassport();
            }
            else if (gameManager != null && !gameManager.HasPassport)
            {
                gameManager.SetPassportState(true);
            }
        }

        void IShopEconomyProvider.ActivateVpn()
        {
            if (gameManager != null)
            {
                gameManager.SetActiveVpn(true);
            }
            if (wantedSystem != null && !wantedSystem.IsVpnActive)
            {
                wantedSystem.RestoreSavedState(
                    wantedSystem.WantedStars,
                    wantedSystem.IsJailed,
                    true,
                    wantedSystem.CurrentRegionName,
                    wantedSystem.CurrentThreatLevel
                );
            }
        }

        #endregion

        #region Event Handlers

        private void HandleGameLoaded(GameSaveData save)
        {
            if (save == null) return;
            if (weaponInventory != null)
            {
                weaponInventory.LoadOwnedWeapons(save.ownedWeapons);
            }
        }

        private void HandleShopWeaponPurchased(WeaponType weaponType)
        {
            if (gameManager != null)
            {
                gameManager.UnlockWeapon(weaponType.ToString());
            }
        }

        private void HandleWeaponInventoryUnlocked(WeaponType weaponType)
        {
            if (gameManager != null)
            {
                gameManager.UnlockWeapon(weaponType.ToString());
            }
        }

        private void HandleWantedLevelChanged(int newStars, int oldStars, string reason)
        {
            if (gameManager != null)
            {
                gameManager.SetWantedStars(newStars);
            }
            if (audioManager != null)
            {
                audioManager.SetPoliceSirenActive(newStars > 0);
            }
        }

        private void HandlePlayerJailed(float duration)
        {
            if (gameManager != null)
            {
                gameManager.SetJailed(true);
            }
        }

        private void HandlePlayerReleasedFromJail()
        {
            if (gameManager != null)
            {
                gameManager.SetJailed(false);
            }
        }

        private void HandleVpnActivated()
        {
            if (gameManager != null)
            {
                gameManager.SetActiveVpn(true);
            }
        }

        private void HandleVpnDeactivated()
        {
            if (gameManager != null)
            {
                gameManager.SetActiveVpn(false);
            }
        }

        private void HandleWorldCrimeCommitted(CrimeEventData crime)
        {
            string desc = string.IsNullOrWhiteSpace(crime.description)
                ? crime.crimeType.ToString()
                : crime.description;

            if (wantedSystem != null)
            {
                wantedSystem.AddCrime(crime.suggestedWantedStars, desc);
            }

            // Alert nearby PoliceAI units
            PoliceAI[] officers = FindObjectsByType<PoliceAI>(FindObjectsSortMode.None);
            float sqrRadius = policeCrimeAlertRadius * policeCrimeAlertRadius;
            foreach (PoliceAI officer in officers)
            {
                if (officer == null || !officer.IsAlive) continue;
                if ((officer.transform.position - crime.location).sqrMagnitude <= sqrRadius)
                {
                    officer.AlertToPosition(crime.location);
                }
            }
        }

        private void HandleCityChanged(CityId previousCity, CityId newCity, ThreatLevel threatLevel)
        {
            if (wantedSystem != null)
            {
                string displayName = cityManager != null ? cityManager.GetCityDisplayName(newCity) : newCity.ToString();
                wantedSystem.SetCurrentRegion(displayName, MapThreatLevel(threatLevel));
            }

            if (gameManager != null)
            {
                gameManager.SetCurrentCity(newCity.ToString());
            }

            if (newCity == CityId.GalaxyCity && robinNetworkMission != null)
            {
                robinNetworkMission.NotifyEnteredGalaxyCity();
            }
        }

        private void HandlePlayerInteractRequested(PlayerController player)
        {
            if (player == null || player.IsInVehicle) return;

            VehicleController nearest = FindNearestEnterableVehicle(player.transform.position, vehicleInteractRadius, player.gameObject);
            if (nearest == null) return;

            if (nearest.TryEnterOrSteal(player.gameObject, isPlayer: true))
            {
                if (!player.IsInVehicle)
                {
                    player.EnterVehicle(nearest.gameObject, nearest.CameraTarget);
                }
                if (thirdPersonCamera != null)
                {
                    thirdPersonCamera.EnterVehicleMode(nearest.CameraTarget);
                }
                if (mobileTouchHud != null)
                {
                    mobileTouchHud.SetVehicleMode(true);
                }
            }
        }

        private void HandlePlayerExitedVehicle(GameObject vehicleObj)
        {
            if (vehicleObj != null && vehicleObj.TryGetComponent<VehicleController>(out var vc) && vc.IsPlayerDriving)
            {
                vc.ExitVehicle();
            }
            if (thirdPersonCamera != null && playerController != null)
            {
                thirdPersonCamera.ExitVehicleMode(playerController.transform);
            }
            if (mobileTouchHud != null)
            {
                mobileTouchHud.SetVehicleMode(false);
            }
        }

        private void HandleAnyVehicleEnterExit(VehicleController vehicle, GameObject driver, bool entered)
        {
            if (playerController == null || driver != playerController.gameObject) return;

            if (entered)
            {
                if (!playerController.IsInVehicle)
                {
                    playerController.EnterVehicle(vehicle.gameObject, vehicle.CameraTarget);
                }
                if (thirdPersonCamera != null)
                {
                    thirdPersonCamera.EnterVehicleMode(vehicle.CameraTarget);
                }
                if (mobileTouchHud != null)
                {
                    mobileTouchHud.SetVehicleMode(true);
                }
            }
            else
            {
                if (playerController.IsInVehicle)
                {
                    playerController.ExitVehicle(driver.transform.position);
                }
                if (thirdPersonCamera != null)
                {
                    thirdPersonCamera.ExitVehicleMode(playerController.transform);
                }
                if (mobileTouchHud != null)
                {
                    mobileTouchHud.SetVehicleMode(false);
                }
            }
        }

        private void HandleWeatherChanged(SeasonWeatherType weather)
        {
            if (proceduralSky != null)
            {
                proceduralSky.SetSeasonPreset(MapSkySeason(weather));
            }
            if (postProcessing != null)
            {
                postProcessing.ApplySeasonPreset(MapVisualSeason(weather));
            }
            if (volumetricLighting != null)
            {
                volumetricLighting.ApplySeasonPreset(MapVisualSeason(weather));
            }
            if (particleManager != null)
            {
                particleManager.SetWeatherParticles(MapWeatherVfx(weather), 0.75f);
            }
        }

        private void HandleWeatherAtmosphereUpdated(
            SeasonWeatherType weather,
            float wetness,
            float snow,
            float fogDensity,
            Color fogColor,
            Color sunColor,
            float sunIntensity)
        {
            if (proceduralPbr != null)
            {
                proceduralPbr.ApplyWeatherState(wetness, snow);
            }
            if (terrainDeformation != null)
            {
                terrainDeformation.SetWeatherState(wetness, snow);
            }
            if (weatherSystem != null)
            {
                VehicleController.SetGlobalSurfaceGripMultiplier(weatherSystem.RoadGripMultiplier);
            }
        }

        private void HandleWeatherLightningFlash(float intensity)
        {
            if (proceduralSky != null)
            {
                proceduralSky.TriggerLightningFlash(intensity);
            }
            if (postProcessing != null)
            {
                postProcessing.TriggerLightningFlash(intensity);
            }
        }

        private void HandleAnyTireSkidOrSpray(VehicleController vehicle, Vector3 wheelPos, float slipIntensity)
        {
            if (particleManager != null)
            {
                particleManager.PlaySurfaceTireSpray(wheelPos, slipIntensity);
            }
            if (terrainDeformation != null)
            {
                Vector3 fwd = vehicle != null ? vehicle.transform.forward : Vector3.forward;
                terrainDeformation.ImpressTireTrack(wheelPos, fwd, 0.35f, 0.04f * Mathf.Clamp01(slipIntensity));
            }
        }

        private void HandleAnyExplosion(Vector3 center, float radius)
        {
            if (particleManager != null)
            {
                particleManager.PlayExplosion(center, Mathf.Max(1f, radius * 0.25f));
            }
            if (terrainDeformation != null)
            {
                terrainDeformation.DeformCrater(center, radius, Mathf.Clamp(radius * 0.22f, 0.3f, 2.0f), paintScorch: true);
            }
            if (audioManager != null)
            {
                audioManager.PlayExplosion(center);
            }
        }

        private void HandleAnyMuzzleFlash(Vector3 pos, Vector3 dir)
        {
            if (particleManager != null)
            {
                particleManager.PlayMuzzleFlash(pos, dir);
            }
        }

        private void HandleAnyBulletHit(Vector3 pos, Vector3 normal)
        {
            if (particleManager != null)
            {
                particleManager.PlayBulletSpark(pos, normal);
            }
        }

        private void HandleWeaponFiredAudio(WeaponType weaponType)
        {
            if (audioManager == null) return;
            switch (weaponType)
            {
                case WeaponType.Pistol:
                    audioManager.PlayPistolShot();
                    break;
                case WeaponType.MachineGun:
                    audioManager.PlayMachineGunShot();
                    break;
                case WeaponType.RocketLauncher:
                    audioManager.PlayRocketLaunch();
                    break;
            }
        }

        private void HandleCashAddedAudio(int amount, string reason)
        {
            if (audioManager != null && amount > 0)
            {
                audioManager.PlayCashPickup();
            }
        }

        private void HandleWeatherThunderAudio()
        {
            if (audioManager != null)
            {
                audioManager.PlayThunder();
            }
        }

        private void HandlePedestrianKilled(Vector3 position, int cashReward)
        {
            if (gameManager != null && cashReward > 0)
            {
                gameManager.AddCash(cashReward, "Pedestrian Cash Drop");
            }
        }

        private void HandleGarageVehicleSpawned(SafehouseProperty safehouse, GameObject spawnedCar)
        {
            if (minimapAndWorldMap != null)
            {
                minimapAndWorldMap.RescanWorldTargets();
            }
        }

        private void HealPlayerSafe()
        {
            if (playerController == null) return;
            HealthSystem health = playerController.Health ?? playerController.GetComponent<HealthSystem>();
            if (health != null)
            {
                health.ResetHealth();
            }
        }

        private void SaveGameSafe()
        {
            if (gameManager != null)
            {
                gameManager.SaveGame();
            }
        }

        private void ClearLowHeatSafe()
        {
            if (wantedSystem != null && wantedSystem.WantedStars <= 1)
            {
                wantedSystem.ClearWantedLevel("Laid low at Safehouse");
            }
        }

        private static SkySeasonPreset MapSkySeason(SeasonWeatherType weather) => weather switch
        {
            SeasonWeatherType.Winter => SkySeasonPreset.Winter,
            SeasonWeatherType.Monsoon => SkySeasonPreset.Monsoon,
            _ => SkySeasonPreset.Summer
        };

        private static SeasonVisualPreset MapVisualSeason(SeasonWeatherType weather) => weather switch
        {
            SeasonWeatherType.Winter => SeasonVisualPreset.Winter,
            SeasonWeatherType.Monsoon => SeasonVisualPreset.Monsoon,
            _ => SeasonVisualPreset.Summer
        };

        private static ParticleSimulationManager.WeatherVFXType MapWeatherVfx(SeasonWeatherType weather) => weather switch
        {
            SeasonWeatherType.Winter => ParticleSimulationManager.WeatherVFXType.Snow,
            SeasonWeatherType.Monsoon => ParticleSimulationManager.WeatherVFXType.Rain,
            _ => ParticleSimulationManager.WeatherVFXType.SummerDust
        };

        #endregion

        #region Helpers

        private VehicleController FindNearestEnterableVehicle(Vector3 origin, float radius, GameObject requester)
        {
            VehicleController[] allVehicles = FindObjectsByType<VehicleController>(FindObjectsSortMode.None);
            float bestSqr = radius * radius;
            VehicleController best = null;

            foreach (VehicleController v in allVehicles)
            {
                if (v == null || !v.CanEnter(requester)) continue;
                float dSqr = (v.transform.position - origin).sqrMagnitude;
                if (dSqr <= bestSqr)
                {
                    bestSqr = dSqr;
                    best = v;
                }
            }

            return best;
        }

        private static RegionThreatLevel MapThreatLevel(ThreatLevel level)
        {
            return level switch
            {
                ThreatLevel.Low => RegionThreatLevel.Low,
                ThreatLevel.Medium => RegionThreatLevel.Medium,
                ThreatLevel.High => RegionThreatLevel.High,
                _ => RegionThreatLevel.Low
            };
        }

        private static RegionThreatLevel MapCityNameToThreat(string cityName)
        {
            if (string.Equals(cityName, CityId.GalaxyCity.ToString(), StringComparison.OrdinalIgnoreCase))
                return RegionThreatLevel.High;
            if (string.Equals(cityName, CityId.MidTierCity.ToString(), StringComparison.OrdinalIgnoreCase))
                return RegionThreatLevel.Medium;
            return RegionThreatLevel.Low;
        }

        #endregion
    }
}
