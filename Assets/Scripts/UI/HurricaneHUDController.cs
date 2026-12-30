using System;
using System.Collections;
using Hurricane.Audio;
using Hurricane.Core;
using Hurricane.Missions;
using Hurricane.Police;
using Hurricane.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hurricane.UI
{
    /// <summary>
    /// Manages the in-game HUD top bar and all interactive GDD popups/modals:
    /// - Top Bar: Cash, City + Threat Level, 0-5 Wanted Stars, Phone/Passport/VPN badges, Active Weapon & Ammo
    /// - Phone & Passport Setup Panel
    /// - Shop Panel
    /// - Safehouse Action Panel (Buy / Rest & Heal / Clear 1-Star Heat / Spawn Garage Car)
    /// - World Map Toggle Button & Touch/PC Control Toggle
    /// - Small Town Bribe Popup
    /// - Galaxy City Jail Overlay (countdown + Pay Bail)
    /// - 5-Star Border VPN Escape Prompt ($300 VPN)
    /// - Robin Network Mission Tracker + $50,000 Helicopter Rescue Prompt
    /// - Toast / Notification Banner
    /// </summary>
    public class HurricaneHUDController : MonoBehaviour
    {
        public static HurricaneHUDController Instance { get; private set; }

        [Header("Core System References (Auto-resolved if unassigned)")]
        [SerializeField] private GameManager gameManager;
        [SerializeField] private PhoneAndPassportSystem phonePassportSystem;
        [SerializeField] private ShopController shopController;
        [SerializeField] private WeaponInventory weaponInventory;
        [SerializeField] private CityManager cityManager;
        [SerializeField] private WantedSystem wantedSystem;
        [SerializeField] private MissionManager missionManager;
        [SerializeField] private RobinNetworkMission robinMission;
        [SerializeField] private WeatherSystem weatherSystem;
        [SerializeField] private SafehouseManager safehouseManager;
        [SerializeField] private MinimapAndWorldMap minimapAndWorldMap;
        [SerializeField] private ProceduralAudioManager audioManager;
        [SerializeField] private MobileTouchHUD mobileTouchHud;
        [SerializeField] private PlatformRuntimeConfig platformConfig;

        [Header("Top HUD Bar")]
        [SerializeField] private TMP_Text cashText;
        [SerializeField] private TMP_Text cityThreatText;
        [SerializeField] private Image[] wantedStarIcons;
        [SerializeField] private TMP_Text wantedStarsText;
        [SerializeField] private Color activeStarColor = new Color(1f, 0.8f, 0.1f, 1f);
        [SerializeField] private Color inactiveStarColor = new Color(0.25f, 0.25f, 0.25f, 0.55f);
        [SerializeField] private TMP_Text phoneBadgeText;
        [SerializeField] private TMP_Text passportBadgeText;
        [SerializeField] private TMP_Text vpnBadgeText;
        [SerializeField] private TMP_Text activeWeaponText;

        [Header("Top Bar Quick Buttons")]
        [SerializeField] private Button openPhonePassportButton;
        [SerializeField] private Button openShopButton;
        [SerializeField] private Button openMapButton;
        [SerializeField] private Button toggleTouchPcButton;
        [SerializeField] private TMP_Text toggleTouchPcLabel;
        [SerializeField] private Button startRobinMissionButton;

        [Header("Weather HUD Controls")]
        [SerializeField] private TMP_Text weatherStatusText;
        [SerializeField] private Button weatherSummerButton;
        [SerializeField] private Button weatherWinterButton;
        [SerializeField] private Button weatherMonsoonButton;
        [SerializeField] private Button weatherAutoButton;

        [Header("Phone & Passport Setup Panel")]
        [SerializeField] private GameObject phonePassportPanel;
        [SerializeField] private Button closePhonePassportButton;

        [Header("Shop Panel")]
        [SerializeField] private GameObject shopPanel;
        [SerializeField] private Button closeShopButton;

        [Header("Safehouse Action Panel")]
        [SerializeField] private GameObject safehousePanel;
        [SerializeField] private TMP_Text safehouseTitleText;
        [SerializeField] private TMP_Text safehouseStatusText;
        [SerializeField] private Button buySafehouseButton;
        [SerializeField] private Button restSafehouseButton;
        [SerializeField] private Button clearHeatSafehouseButton;
        [SerializeField] private Button spawnGarageCarButton;
        [SerializeField] private Button closeSafehouseButton;

        [Header("Small Town Bribe Popup")]
        [SerializeField] private GameObject bribePopupPanel;
        [SerializeField] private TMP_Text bribeMessageText;
        [SerializeField] private Button bribeConfirmButton;

        [Header("Galaxy City Jail Overlay")]
        [SerializeField] private GameObject jailOverlayPanel;
        [SerializeField] private TMP_Text jailTimerText;
        [SerializeField] private TMP_Text jailBailCostText;
        [SerializeField] private Button payBailButton;

        [Header("5-Star Border VPN Escape Prompt")]
        [SerializeField] private GameObject vpnEscapePanel;
        [SerializeField] private TMP_Text vpnEscapeMessageText;
        [SerializeField] private Button activateVpnButton;
        [SerializeField] private Button cancelVpnButton;

        [Header("Robin Network Mission Tracker & Rescue")]
        [SerializeField] private TMP_Text robinTrackerText;
        [SerializeField] private GameObject robinRescuePanel;
        [SerializeField] private TMP_Text robinRescueMessageText;
        [SerializeField] private Button acceptRescueButton;
        [SerializeField] private Button declineRescueButton;

        [Header("Toast Notification Banner")]
        [SerializeField] private GameObject toastBannerObject;
        [SerializeField] private TMP_Text toastBannerText;
        [SerializeField] private float defaultToastDuration = 3.5f;

        private Coroutine _toastCoroutine;
        private bool _isSubscribed;
        private SafehouseProperty _activeSafehouse;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            ResolveReferences();
            WireButtons();
            SubscribeEvents();
            HideAllPopups();
            RefreshAllHUD();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            UnsubscribeEvents();
        }

        private void Update()
        {
            if (jailOverlayPanel != null && jailOverlayPanel.activeSelf && wantedSystem != null && wantedSystem.IsJailed)
            {
                UpdateJailOverlay();
            }
        }

        private void ResolveReferences()
        {
            if (gameManager == null) gameManager = GameManager.Instance ?? FindFirstObjectByType<GameManager>();
            if (phonePassportSystem == null) phonePassportSystem = PhoneAndPassportSystem.Instance ?? FindFirstObjectByType<PhoneAndPassportSystem>();
            if (shopController == null) shopController = FindFirstObjectByType<ShopController>();
            if (weaponInventory == null) weaponInventory = FindFirstObjectByType<WeaponInventory>();
            if (cityManager == null) cityManager = CityManager.Instance ?? FindFirstObjectByType<CityManager>();
            if (wantedSystem == null) wantedSystem = WantedSystem.Instance ?? FindFirstObjectByType<WantedSystem>();
            if (missionManager == null) missionManager = MissionManager.Instance ?? FindFirstObjectByType<MissionManager>();
            if (robinMission == null) robinMission = FindFirstObjectByType<RobinNetworkMission>();
            if (weatherSystem == null) weatherSystem = WeatherSystem.Instance ?? FindFirstObjectByType<WeatherSystem>();
            if (safehouseManager == null) safehouseManager = SafehouseManager.Instance ?? FindFirstObjectByType<SafehouseManager>();
            if (minimapAndWorldMap == null) minimapAndWorldMap = MinimapAndWorldMap.Instance ?? FindFirstObjectByType<MinimapAndWorldMap>();
            if (audioManager == null) audioManager = ProceduralAudioManager.Instance ?? ProceduralAudioManager.GetOrCreate();
            if (mobileTouchHud == null) mobileTouchHud = MobileTouchHUD.Instance ?? FindFirstObjectByType<MobileTouchHUD>();
            if (platformConfig == null) platformConfig = PlatformRuntimeConfig.Instance ?? PlatformRuntimeConfig.GetOrCreate();
        }

        private void WireButtons()
        {
            if (openPhonePassportButton != null)
                openPhonePassportButton.onClick.AddListener(() => { PlayUiClick(); TogglePhonePassportPanel(); });
            if (closePhonePassportButton != null)
                closePhonePassportButton.onClick.AddListener(() => { PlayUiClick(); SetPanelActive(phonePassportPanel, false); });

            if (toggleTouchPcButton != null)
                toggleTouchPcButton.onClick.AddListener(OnToggleTouchPcClicked);

            if (openShopButton != null)
                openShopButton.onClick.AddListener(() => { PlayUiClick(); ToggleShopPanel(); });
            if (closeShopButton != null)
                closeShopButton.onClick.AddListener(() =>
                {
                    PlayUiClick();
                    if (shopController != null) shopController.CloseShop();
                    else SetPanelActive(shopPanel, false);
                });

            if (openMapButton != null)
                openMapButton.onClick.AddListener(OnOpenMapClicked);

            if (startRobinMissionButton != null)
                startRobinMissionButton.onClick.AddListener(() => { PlayUiClick(); OnStartRobinMissionClicked(); });

            if (weatherSummerButton != null)
                weatherSummerButton.onClick.AddListener(() => { PlayUiClick(); SetManualWeather(SeasonWeatherType.Summer); });
            if (weatherWinterButton != null)
                weatherWinterButton.onClick.AddListener(() => { PlayUiClick(); SetManualWeather(SeasonWeatherType.Winter); });
            if (weatherMonsoonButton != null)
                weatherMonsoonButton.onClick.AddListener(() => { PlayUiClick(); SetManualWeather(SeasonWeatherType.Monsoon); });
            if (weatherAutoButton != null)
                weatherAutoButton.onClick.AddListener(() => { PlayUiClick(); OnWeatherAutoClicked(); });

            if (buySafehouseButton != null)
                buySafehouseButton.onClick.AddListener(() => { PlayUiClick(); OnBuySafehouseClicked(); });
            if (restSafehouseButton != null)
                restSafehouseButton.onClick.AddListener(() => { PlayUiClick(); OnRestSafehouseClicked(); });
            if (clearHeatSafehouseButton != null)
                clearHeatSafehouseButton.onClick.AddListener(() => { PlayUiClick(); OnClearHeatSafehouseClicked(); });
            if (spawnGarageCarButton != null)
                spawnGarageCarButton.onClick.AddListener(() => { PlayUiClick(); OnSpawnGarageCarClicked(); });
            if (closeSafehouseButton != null)
                closeSafehouseButton.onClick.AddListener(() => { PlayUiClick(); SetPanelActive(safehousePanel, false); });

            if (bribeConfirmButton != null)
                bribeConfirmButton.onClick.AddListener(() => { PlayUiClick(); SetPanelActive(bribePopupPanel, false); });

            if (payBailButton != null)
                payBailButton.onClick.AddListener(() => { PlayUiClick(); OnPayBailClicked(); });

            if (activateVpnButton != null)
                activateVpnButton.onClick.AddListener(() => { PlayUiClick(); OnActivateVpnClicked(); });
            if (cancelVpnButton != null)
                cancelVpnButton.onClick.AddListener(() => { PlayUiClick(); SetPanelActive(vpnEscapePanel, false); });

            if (acceptRescueButton != null)
                acceptRescueButton.onClick.AddListener(() => { PlayUiClick(); OnAcceptRescueClicked(); });
            if (declineRescueButton != null)
                declineRescueButton.onClick.AddListener(() => { PlayUiClick(); OnDeclineRescueClicked(); });
        }

        private void SubscribeEvents()
        {
            if (_isSubscribed) return;
            _isSubscribed = true;

            if (gameManager != null)
            {
                gameManager.OnCashChanged += HandleCashChanged;
                gameManager.OnPhonePurchased += RefreshBadges;
                gameManager.OnPhoneNumberAssigned += HandlePhoneNumberAssigned;
                gameManager.OnPassportObtained += RefreshBadges;
                gameManager.OnVpnStateChanged += HandleVpnStateChanged;
                gameManager.OnInsufficientFunds += HandleInsufficientFunds;
                gameManager.OnGameLoaded += HandleGameLoaded;
            }

            if (cityManager != null)
            {
                cityManager.OnCityChanged += HandleCityChanged;
            }

            if (weaponInventory != null)
            {
                weaponInventory.OnWeaponEquipped += HandleWeaponEquipped;
                weaponInventory.OnAmmoChanged += HandleAmmoChanged;
            }

            if (wantedSystem != null)
            {
                wantedSystem.OnWantedLevelChanged += HandleWantedLevelChanged;
                wantedSystem.OnBribePaid += HandleBribePaid;
                wantedSystem.OnPlayerJailed += HandlePlayerJailed;
                wantedSystem.OnPlayerReleasedFromJail += HandlePlayerReleasedFromJail;
                wantedSystem.OnVpnActivated += RefreshBadges;
                wantedSystem.OnVpnDeactivated += RefreshBadges;
                wantedSystem.OnVpnEscapeSucceeded += HandleVpnEscapeSucceeded;
                wantedSystem.OnVpnEscapeFailed += HandleVpnEscapeFailed;
            }

            if (phonePassportSystem != null)
            {
                phonePassportSystem.OnTravelBlocked += HandleTravelBlocked;
            }

            TollBorderGate.OnAnyBorderCrossAttempt += HandleBorderCrossAttempt;
            WorldCrimeEvents.OnCrimeCommitted += HandleCrimeCommitted;

            if (missionManager != null)
            {
                missionManager.OnCashRewardGranted += HandleMissionCashReward;
            }

            if (robinMission != null)
            {
                robinMission.OnPhaseChanged += HandleRobinPhaseChanged;
                robinMission.OnDrugBagCollected += HandleRobinDrugBagCollected;
                robinMission.OnHelicopterRescueOffered += HandleRobinRescueOffered;
                robinMission.OnHelicopterRescueCompleted += HandleRobinRescueCompleted;
                robinMission.OnHelicopterRescueFailed += HandleRobinRescueFailed;
            }

            if (weatherSystem != null)
            {
                weatherSystem.OnWeatherChanged += HandleWeatherChanged;
            }

            SafehouseProperty.OnAnyPlayerEnteredSafehouseZone += HandleEnteredSafehouseZone;
            SafehouseProperty.OnAnyPlayerExitedSafehouseZone += HandleExitedSafehouseZone;
        }

        private void UnsubscribeEvents()
        {
            if (!_isSubscribed) return;
            _isSubscribed = false;

            if (gameManager != null)
            {
                gameManager.OnCashChanged -= HandleCashChanged;
                gameManager.OnPhonePurchased -= RefreshBadges;
                gameManager.OnPhoneNumberAssigned -= HandlePhoneNumberAssigned;
                gameManager.OnPassportObtained -= RefreshBadges;
                gameManager.OnVpnStateChanged -= HandleVpnStateChanged;
                gameManager.OnInsufficientFunds -= HandleInsufficientFunds;
                gameManager.OnGameLoaded -= HandleGameLoaded;
            }
            if (cityManager != null)
            {
                cityManager.OnCityChanged -= HandleCityChanged;
            }
            if (weaponInventory != null)
            {
                weaponInventory.OnWeaponEquipped -= HandleWeaponEquipped;
                weaponInventory.OnAmmoChanged -= HandleAmmoChanged;
            }
            if (wantedSystem != null)
            {
                wantedSystem.OnWantedLevelChanged -= HandleWantedLevelChanged;
                wantedSystem.OnBribePaid -= HandleBribePaid;
                wantedSystem.OnPlayerJailed -= HandlePlayerJailed;
                wantedSystem.OnPlayerReleasedFromJail -= HandlePlayerReleasedFromJail;
                wantedSystem.OnVpnActivated -= RefreshBadges;
                wantedSystem.OnVpnDeactivated -= RefreshBadges;
                wantedSystem.OnVpnEscapeSucceeded -= HandleVpnEscapeSucceeded;
                wantedSystem.OnVpnEscapeFailed -= HandleVpnEscapeFailed;
            }
            if (phonePassportSystem != null)
            {
                phonePassportSystem.OnTravelBlocked -= HandleTravelBlocked;
            }
            TollBorderGate.OnAnyBorderCrossAttempt -= HandleBorderCrossAttempt;
            WorldCrimeEvents.OnCrimeCommitted -= HandleCrimeCommitted;
            if (missionManager != null)
            {
                missionManager.OnCashRewardGranted -= HandleMissionCashReward;
            }
            if (robinMission != null)
            {
                robinMission.OnPhaseChanged -= HandleRobinPhaseChanged;
                robinMission.OnDrugBagCollected -= HandleRobinDrugBagCollected;
                robinMission.OnHelicopterRescueOffered -= HandleRobinRescueOffered;
                robinMission.OnHelicopterRescueCompleted -= HandleRobinRescueCompleted;
                robinMission.OnHelicopterRescueFailed -= HandleRobinRescueFailed;
            }
            if (weatherSystem != null)
            {
                weatherSystem.OnWeatherChanged -= HandleWeatherChanged;
            }

            SafehouseProperty.OnAnyPlayerEnteredSafehouseZone -= HandleEnteredSafehouseZone;
            SafehouseProperty.OnAnyPlayerExitedSafehouseZone -= HandleExitedSafehouseZone;
        }

        private void HandlePhoneNumberAssigned(string _) => RefreshBadges();
        private void HandleVpnStateChanged(bool _) => RefreshBadges();
        private void HandleGameLoaded(GameSaveData _) => RefreshAllHUD();
        private void HandleWeaponEquipped(WeaponType _) => RefreshWeaponDisplay();
        private void HandleAmmoChanged(WeaponType _, int __) => RefreshWeaponDisplay();
        private void HandleVpnEscapeSucceeded(string target) => ShowToast($"VPN Escape succeeded! Welcome to {target}.");
        private void HandleVpnEscapeFailed(string reason) => ShowToast(reason);
        private void HandleTravelBlocked(string _, string reason) => ShowToast(reason);
        private void HandleMissionCashReward(int amount, string label) => ShowToast($"+${amount:N0} — {label}");
        private void HandleRobinPhaseChanged(RobinMissionPhase _) => RefreshRobinTracker();
        private void HandleRobinDrugBagCollected(int _, int __) => RefreshRobinTracker();
        private void HandleRobinRescueFailed(string msg) => ShowToast(msg);
        private void HandleWeatherChanged(SeasonWeatherType weather) => RefreshWeatherDisplay();

        private void PlayUiClick()
        {
            if (audioManager != null)
            {
                audioManager.PlayUiClick();
            }
        }

        private void OnOpenMapClicked()
        {
            PlayUiClick();
            if (minimapAndWorldMap == null)
            {
                minimapAndWorldMap = MinimapAndWorldMap.Instance ?? FindFirstObjectByType<MinimapAndWorldMap>();
            }
            minimapAndWorldMap?.ToggleWorldMap();
        }

        private void HandleEnteredSafehouseZone(SafehouseProperty safehouse)
        {
            _activeSafehouse = safehouse;
            RefreshSafehousePanel();
            SetPanelActive(safehousePanel, true);
        }

        private void HandleExitedSafehouseZone(SafehouseProperty safehouse)
        {
            if (_activeSafehouse == safehouse)
            {
                _activeSafehouse = null;
                SetPanelActive(safehousePanel, false);
            }
        }

        private void RefreshSafehousePanel()
        {
            if (_activeSafehouse == null) return;
            if (safehouseTitleText != null)
            {
                safehouseTitleText.text = $"{_activeSafehouse.PropertyName} ({_activeSafehouse.CityId})";
            }
            if (safehouseStatusText != null)
            {
                safehouseStatusText.text = _activeSafehouse.IsOwned
                    ? "STATUS: OWNED — Rest, Save, Lay Low, or Spawn Garage Car"
                    : $"FOR SALE: ${_activeSafehouse.PurchasePrice:N0}";
            }
            if (buySafehouseButton != null)
            {
                buySafehouseButton.gameObject.SetActive(!_activeSafehouse.IsOwned);
            }
            if (restSafehouseButton != null)
            {
                restSafehouseButton.interactable = _activeSafehouse.IsOwned;
            }
            if (clearHeatSafehouseButton != null)
            {
                clearHeatSafehouseButton.interactable = _activeSafehouse.IsOwned;
            }
            if (spawnGarageCarButton != null)
            {
                spawnGarageCarButton.interactable = _activeSafehouse.IsOwned;
            }
        }

        private void OnBuySafehouseClicked()
        {
            if (_activeSafehouse == null) return;
            bool bought = safehouseManager != null
                ? safehouseManager.TryBuySafehouse(_activeSafehouse)
                : _activeSafehouse.TryBuy();
            if (bought)
            {
                ShowToast($"Purchased {_activeSafehouse.PropertyName}!");
                RefreshSafehousePanel();
                minimapAndWorldMap?.RescanWorldTargets();
            }
            else
            {
                ShowToast($"Insufficient funds! Need ${_activeSafehouse.PurchasePrice:N0}.");
            }
        }

        private void OnRestSafehouseClicked()
        {
            if (_activeSafehouse == null) return;
            bool rested = safehouseManager != null
                ? safehouseManager.RestAtSafehouse(_activeSafehouse)
                : _activeSafehouse.RestAndSave();
            if (rested)
            {
                ShowToast($"Rested at {_activeSafehouse.PropertyName}! Health 100% & Game Saved.");
            }
        }

        private void OnClearHeatSafehouseClicked()
        {
            if (_activeSafehouse == null) return;
            if (_activeSafehouse.ClearLowWantedHeat())
            {
                ShowToast("Laid low! 1-Star Wanted heat cleared.");
                RefreshWantedStars();
            }
            else
            {
                ShowToast("Can only lay low when Wanted <= 1 Star (or must own home).");
            }
        }

        private void OnSpawnGarageCarClicked()
        {
            if (_activeSafehouse == null) return;
            GameObject spawned = safehouseManager != null
                ? safehouseManager.SpawnGarageCar(_activeSafehouse)
                : _activeSafehouse.SpawnGarageVehicle();
            if (spawned != null)
            {
                ShowToast("Garage vehicle spawned outside!");
                minimapAndWorldMap?.RescanWorldTargets();
            }
            else
            {
                ShowToast("Own this safehouse first to use the garage.");
            }
        }

        public void HideAllPopups()
        {
            SetPanelActive(phonePassportPanel, false);
            SetPanelActive(shopPanel, false);
            SetPanelActive(safehousePanel, false);
            SetPanelActive(bribePopupPanel, false);
            SetPanelActive(jailOverlayPanel, false);
            SetPanelActive(vpnEscapePanel, false);
            SetPanelActive(robinRescuePanel, false);
            SetPanelActive(toastBannerObject, false);
        }

        public void RefreshAllHUD()
        {
            RefreshCashDisplay();
            RefreshCityDisplay();
            RefreshWantedStars();
            RefreshBadges();
            RefreshWeaponDisplay();
            RefreshRobinTracker();
            RefreshWeatherDisplay();
            RefreshTouchPcLabel();
        }

        private void OnToggleTouchPcClicked()
        {
            PlayUiClick();
            if (mobileTouchHud == null) mobileTouchHud = MobileTouchHUD.Instance ?? FindFirstObjectByType<MobileTouchHUD>();
            if (platformConfig == null) platformConfig = PlatformRuntimeConfig.Instance ?? PlatformRuntimeConfig.GetOrCreate();

            if (mobileTouchHud != null)
            {
                mobileTouchHud.ToggleTouchHud();
                if (platformConfig != null)
                {
                    platformConfig.SetUseTouchControls(mobileTouchHud.IsTouchHudVisible);
                }
            }
            else if (platformConfig != null)
            {
                platformConfig.ToggleTouchControls();
            }

            RefreshTouchPcLabel();
            bool isTouch = mobileTouchHud != null ? mobileTouchHud.IsTouchHudVisible : (platformConfig != null && platformConfig.UseTouchControls);
            ShowToast(isTouch ? "Controls: TOUCH HUD" : "Controls: PC KEYBOARD / MOUSE");
        }

        private void RefreshTouchPcLabel()
        {
            if (toggleTouchPcLabel == null) return;
            bool isTouch = mobileTouchHud != null ? mobileTouchHud.IsTouchHudVisible : (platformConfig != null && platformConfig.UseTouchControls);
            toggleTouchPcLabel.text = isTouch ? "TOUCH" : "PC";
        }

        private void RefreshWeatherDisplay()
        {
            if (weatherStatusText == null || weatherSystem == null) return;
            string mode = weatherSystem.AutoCycleEnabled ? "AUTO" : "MANUAL";
            weatherStatusText.text = $"WEATHER: {weatherSystem.CurrentWeather.ToString().ToUpperInvariant()} ({mode}) | GRIP {weatherSystem.RoadGripMultiplier:0.00}x";
        }

        private void SetManualWeather(SeasonWeatherType weather)
        {
            if (weatherSystem == null) return;
            weatherSystem.AutoCycleEnabled = false;
            weatherSystem.SetWeather(weather, instant: false);
            RefreshWeatherDisplay();
            ShowToast($"Season/Weather set to {weather} (Grip {weatherSystem.RoadGripMultiplier:0.00}x).");
        }

        private void OnWeatherAutoClicked()
        {
            if (weatherSystem == null) return;
            weatherSystem.AutoCycleEnabled = !weatherSystem.AutoCycleEnabled;
            if (weatherSystem.AutoCycleEnabled)
            {
                weatherSystem.CycleWeather();
            }
            RefreshWeatherDisplay();
            ShowToast(weatherSystem.AutoCycleEnabled ? "Dynamic Weather Auto-Cycle: ON" : "Dynamic Weather Auto-Cycle: OFF");
        }

        #region Top Bar Refreshers

        private void RefreshCashDisplay()
        {
            if (cashText == null) return;
            int cash = gameManager != null ? gameManager.Cash : 0;
            cashText.text = $"${cash:N0}";
        }

        private void RefreshCityDisplay()
        {
            if (cityThreatText == null) return;
            if (cityManager != null)
            {
                string name = cityManager.GetCityDisplayName(cityManager.CurrentCity);
                string threat = cityManager.CurrentThreatLevel.ToString().ToUpperInvariant();
                cityThreatText.text = $"{name} | {threat} THREAT";
            }
            else if (gameManager != null)
            {
                cityThreatText.text = gameManager.CurrentCity;
            }
        }

        private void RefreshWantedStars()
        {
            int stars = wantedSystem != null ? wantedSystem.WantedStars : (gameManager != null ? gameManager.WantedStars : 0);

            if (wantedStarIcons != null)
            {
                for (int i = 0; i < wantedStarIcons.Length; i++)
                {
                    if (wantedStarIcons[i] != null)
                    {
                        wantedStarIcons[i].color = i < stars ? activeStarColor : inactiveStarColor;
                    }
                }
            }

            if (wantedStarsText != null)
            {
                wantedStarsText.text = $"WANTED: {stars}/5";
            }
        }

        private void RefreshBadges()
        {
            bool hasPhone = phonePassportSystem != null ? phonePassportSystem.HasPhone : (gameManager != null && gameManager.HasPhone);
            string phoneNum = phonePassportSystem != null ? phonePassportSystem.PhoneNumber : (gameManager != null ? gameManager.PhoneNumber : "");
            bool hasPassport = phonePassportSystem != null ? phonePassportSystem.HasPassport : (gameManager != null && gameManager.HasPassport);
            bool vpnActive = (wantedSystem != null && wantedSystem.IsVpnActive) || (gameManager != null && gameManager.ActiveVpn);

            if (phoneBadgeText != null)
            {
                if (!hasPhone) phoneBadgeText.text = "PHONE: NONE";
                else if (string.IsNullOrEmpty(phoneNum)) phoneBadgeText.text = "PHONE: NO #";
                else phoneBadgeText.text = $"PHONE: {phoneNum}";
            }

            if (passportBadgeText != null)
            {
                passportBadgeText.text = hasPassport ? "PASSPORT: OK" : "PASSPORT: NO";
            }

            if (vpnBadgeText != null)
            {
                vpnBadgeText.text = vpnActive ? "VPN: ON" : "VPN: OFF";
            }
        }

        private void RefreshWeaponDisplay()
        {
            if (activeWeaponText == null || weaponInventory == null) return;
            WeaponType wt = weaponInventory.CurrentWeaponType;
            int ammo = weaponInventory.GetAmmo(wt);
            string ammoStr = ammo < 0 ? "INF" : ammo.ToString();
            activeWeaponText.text = $"{wt} [{ammoStr}]";
        }

        private void RefreshRobinTracker()
        {
            if (robinTrackerText == null || robinMission == null) return;

            robinTrackerText.text = robinMission.CurrentPhase switch
            {
                RobinMissionPhase.Inactive => "Robin Network: Ready (Click 'Start Robin' to begin)",
                RobinMissionPhase.PickupInSmallTown => $"Robin Network: Collect Drug Bags in Small Town ({robinMission.CollectedBags}/{robinMission.RequiredDrugBags})",
                RobinMissionPhase.TransportToGalaxyCity => "Robin Network: Cross border to Galaxy City!",
                RobinMissionPhase.DeliverToRobin => "Robin Network: Deliver bags to Mafia Boss Robin ($25,000)",
                RobinMissionPhase.PoliceIntercepted_RescueOffered => "Robin Network: POLICE INTERCEPT! Decide Helicopter Rescue!",
                RobinMissionPhase.HelicopterRescuing => "Robin Network: Helicopter Extraction in progress...",
                RobinMissionPhase.Completed => "Robin Network: Completed (+$25,000)!",
                RobinMissionPhase.Failed => "Robin Network: Failed",
                _ => "Robin Network"
            };
        }

        #endregion

        #region Panel Toggles & Actions

        public void TogglePhonePassportPanel()
        {
            if (phonePassportPanel == null) return;
            bool next = !phonePassportPanel.activeSelf;
            SetPanelActive(phonePassportPanel, next);
            if (next && phonePassportSystem != null)
            {
                phonePassportSystem.RefreshUI();
            }
        }

        public void ToggleShopPanel()
        {
            if (shopPanel == null) return;
            bool next = !shopPanel.activeSelf;
            if (shopController != null)
            {
                if (next) shopController.OpenShop();
                else shopController.CloseShop();
            }
            else
            {
                SetPanelActive(shopPanel, next);
            }
        }

        public void ShowBribePopup(int bribeCost)
        {
            if (bribeMessageText != null)
            {
                bribeMessageText.text = $"Caught by Small Town Police!\nYou paid a ${bribeCost:N0} Bribe to walk free.";
            }
            SetPanelActive(bribePopupPanel, true);
        }

        public void ShowToast(string message, float duration = -1f)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            if (toastBannerObject == null || toastBannerText == null)
            {
                Debug.Log($"[HUD Toast] {message}");
                return;
            }

            if (_toastCoroutine != null)
            {
                StopCoroutine(_toastCoroutine);
            }
            _toastCoroutine = StartCoroutine(ToastRoutine(message, duration > 0f ? duration : defaultToastDuration));
        }

        private IEnumerator ToastRoutine(string message, float duration)
        {
            toastBannerText.text = message;
            toastBannerObject.SetActive(true);
            yield return new WaitForSecondsRealtime(duration);
            toastBannerObject.SetActive(false);
            _toastCoroutine = null;
        }

        private void OnStartRobinMissionClicked()
        {
            if (robinMission == null) return;
            if (robinMission.StartRobinMission())
            {
                ShowToast("The Robin Network started! Collect 3 Drug Bags in Small Town.");
                RefreshRobinTracker();
            }
            else
            {
                ShowToast("Robin Network mission is already active.");
            }
        }

        private void OnPayBailClicked()
        {
            if (wantedSystem == null) return;
            if (wantedSystem.TryPayJailBail())
            {
                SetPanelActive(jailOverlayPanel, false);
                ShowToast("Bail paid! Released from Galaxy City Jail.");
            }
            else
            {
                ShowToast($"Insufficient cash for ${wantedSystem.CurrentBailCost:N0} bail.");
            }
        }

        private void OnActivateVpnClicked()
        {
            if (wantedSystem == null) return;
            if (wantedSystem.TryActivateVpn())
            {
                SetPanelActive(vpnEscapePanel, false);
                RefreshBadges();
                ShowToast("VPN Activated ($300)! Cross the border gate safely.");
            }
            else
            {
                ShowToast($"Insufficient cash for ${wantedSystem.VpnCost:N0} VPN.");
            }
        }

        private void OnAcceptRescueClicked()
        {
            if (robinMission == null) return;
            if (robinMission.AcceptHelicopterRescue())
            {
                SetPanelActive(robinRescuePanel, false);
                ShowToast("Robin Helicopter Rescue en route! (-$50,000)");
            }
            else
            {
                ShowToast($"Insufficient cash! Need ${robinMission.HelicopterRescueCost:N0} for Helicopter Rescue.");
            }
        }

        private void OnDeclineRescueClicked()
        {
            SetPanelActive(robinRescuePanel, false);
            robinMission?.DeclineHelicopterRescue();
        }

        #endregion

        #region Event Handlers

        private void HandleCashChanged(int newCash, int delta, string reason)
        {
            RefreshCashDisplay();
        }

        private void HandleInsufficientFunds(int amount, string reason)
        {
            ShowToast($"Insufficient funds (${amount:N0} needed for {reason}).");
        }

        private void HandleCityChanged(CityId prev, CityId next, ThreatLevel threat)
        {
            RefreshCityDisplay();
            ShowToast($"Entered {cityManager.GetCityDisplayName(next)} ({threat} Threat).");
        }

        private void HandleWantedLevelChanged(int newStars, int oldStars, string reason)
        {
            RefreshWantedStars();
            if (newStars > oldStars && !string.IsNullOrWhiteSpace(reason))
            {
                ShowToast($"Wanted {newStars}★ — {reason}");
            }
        }

        private void HandleCrimeCommitted(CrimeEventData crime)
        {
            if (crime.crimeType == CrimeType.RedLightViolation)
            {
                ShowToast("Red Light Violation in Galaxy City! (+1★ Wanted)");
            }
        }

        private void HandleBorderCrossAttempt(TollBorderGate gate, BorderCrossAttemptResult result)
        {
            if (result.denyReason == BorderDenyReason.WantedFiveStarsNeedsVpn)
            {
                if (vpnEscapeMessageText != null)
                {
                    vpnEscapeMessageText.text =
                        $"5-STAR WANTED!\nBorder locked to {result.toCity}.\n" +
                        "Activate $300 VPN to hide your location and cross safely (turns off on entry).";
                }
                SetPanelActive(vpnEscapePanel, true);
                return;
            }

            if (result.denyReason == BorderDenyReason.NoPassport)
            {
                ShowToast("Border Blocked: Buy a Phone, create a 6-digit number, and buy a Passport!");
                return;
            }

            ShowToast(result.message);
            RefreshBadges();
        }

        private void HandleBribePaid(int cost)
        {
            ShowBribePopup(cost);
        }

        private void HandlePlayerJailed(float duration)
        {
            SetPanelActive(jailOverlayPanel, true);
            UpdateJailOverlay();
            ShowToast("Arrested! Sent to Galaxy City Jail.");
        }

        private void HandlePlayerReleasedFromJail()
        {
            SetPanelActive(jailOverlayPanel, false);
            ShowToast("Released from Galaxy City Jail.");
        }

        private void UpdateJailOverlay()
        {
            if (wantedSystem == null) return;
            if (jailTimerText != null)
            {
                jailTimerText.text = $"GALAXY CITY JAIL\nTime Remaining: {Mathf.CeilToInt(wantedSystem.JailTimeRemaining)}s";
            }
            if (jailBailCostText != null)
            {
                jailBailCostText.text = $"Pay Bail: ${wantedSystem.CurrentBailCost:N0}";
            }
        }

        private void HandleRobinRescueOffered(int cost)
        {
            if (robinRescueMessageText != null)
            {
                robinRescueMessageText.text =
                    $"BUSTED DURING ROBIN NETWORK!\n\n" +
                    $"Call Robin's Helicopter Rescue for ${cost:N0} to escape police and keep your contraband?";
            }
            SetPanelActive(robinRescuePanel, true);
        }

        private void HandleRobinRescueCompleted()
        {
            ShowToast("Helicopter extraction complete! Deliver the bags to Robin.");
            RefreshRobinTracker();
        }

        private static void SetPanelActive(GameObject panel, bool active)
        {
            if (panel != null) panel.SetActive(active);
        }

        #endregion
    }
}
