using System;
using System.Collections.Generic;
using Hurricane.Missions;
using Hurricane.Police;
using Hurricane.Vehicles;
using Hurricane.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Hurricane.UI
{
    /// <summary>
    /// Categories of world blips rendered on the Minimap and Full-Screen World Map.
    /// </summary>
    public enum MapBlipType
    {
        Player,
        Police,
        Vehicle,
        Safehouse,
        ShopPhonePassport,
        TollBorder,
        DrugBagOrRobinHQ,
        GpsWaypoint
    }

    /// <summary>
    /// Manages the GTA-style Minimap, Full-Screen World Map (toggled via M key or button),
    /// top-down orthographic RenderTexture camera, dynamic world blips, and GPS Waypoint navigation
    /// with live distance and directional arrow.
    /// </summary>
    public class MinimapAndWorldMap : MonoBehaviour
    {
        public static MinimapAndWorldMap Instance { get; private set; }

        [Header("Singleton & Auto-Build")]
        [SerializeField] private bool dontDestroyOnLoad = false;
        [SerializeField] private bool autoCreateUIWhenUnassigned = true;

        [Header("Top-Down Minimap Camera & RenderTexture")]
        [SerializeField] private Camera minimapCamera;
        [SerializeField] private RenderTexture minimapTexture;
        [SerializeField] private int renderTextureSize = 512;
        [SerializeField] private float minimapCameraHeight = 140f;
        [SerializeField] private float minimapOrthoSize = 55f;
        [SerializeField] private LayerMask minimapCullingMask = ~0;
        [SerializeField] private Color minimapBackgroundColor = new Color(0.08f, 0.11f, 0.14f, 1f);

        [Header("Full-Screen World Map Camera & Bounds")]
        [SerializeField] private Camera worldMapCamera;
        [SerializeField] private RenderTexture worldMapTexture;
        [SerializeField] private Vector2 worldBoundsMin = new Vector2(-120f, -95f);
        [SerializeField] private Vector2 worldBoundsMax = new Vector2(120f, 545f);

        [Header("Minimap UI References (Optional - Auto-created if null)")]
        [SerializeField] private RectTransform minimapContainer;
        [SerializeField] private RawImage minimapRawImage;
        [SerializeField] private RectTransform minimapBlipsRoot;
        [SerializeField] private RectTransform minimapPlayerArrow;
        [SerializeField] private RectTransform minimapGpsArrow;
        [SerializeField] private TMP_Text minimapGpsDistanceText;
        [SerializeField] private Button toggleWorldMapButton;

        [Header("Full-Screen World Map UI References (Optional - Auto-created if null)")]
        [SerializeField] private GameObject worldMapPanel;
        [SerializeField] private RawImage worldMapRawImage;
        [SerializeField] private RectTransform worldMapBlipsRoot;
        [SerializeField] private RectTransform worldMapPlayerArrow;
        [SerializeField] private TMP_Text worldMapHeaderText;
        [SerializeField] private TMP_Text worldMapGpsInfoText;
        [SerializeField] private Button worldMapCloseButton;
        [SerializeField] private Button clearGpsWaypointButton;

        [Header("Blip Colors")]
        [SerializeField] private Color playerColor = new Color(1f, 0.96f, 0.82f, 1f);
        [SerializeField] private Color policeBlueColor = new Color(0.18f, 0.52f, 1f, 1f);
        [SerializeField] private Color policeRedColor = new Color(1f, 0.2f, 0.22f, 1f);
        [SerializeField] private Color vehicleColor = new Color(1f, 0.85f, 0.15f, 1f);
        [SerializeField] private Color safehouseColor = new Color(0.2f, 0.92f, 0.35f, 1f);
        [SerializeField] private Color shopColor = new Color(0.1f, 0.92f, 1f, 1f);
        [SerializeField] private Color tollBorderColor = new Color(1f, 0.55f, 0.1f, 1f);
        [SerializeField] private Color drugAndRobinColor = new Color(0.95f, 0.2f, 0.9f, 1f);
        [SerializeField] private Color gpsWaypointColor = new Color(0.35f, 1f, 0.65f, 1f);

        [Header("Blip Sizes & Refresh")]
        [SerializeField] private float minimapBlipSize = 11f;
        [SerializeField] private float worldMapBlipSize = 16f;
        [SerializeField] private float dynamicRescanInterval = 1.0f;
        [SerializeField] private float gpsArrivalClearDistance = 6.0f;

        // Public properties
        public RenderTexture MinimapTexture => minimapTexture;
        public RenderTexture WorldMapTexture => worldMapTexture;
        public Camera MinimapCamera => minimapCamera;
        public bool IsWorldMapOpen { get; private set; }
        public bool HasActiveWaypoint { get; private set; }
        public Vector3 ActiveWaypointPosition { get; private set; }
        public string ActiveWaypointLabel { get; private set; } = string.Empty;

        // Events
        public event Action<bool> OnWorldMapToggled;
        public event Action<Vector3, string> OnGpsWaypointSet;
        public event Action OnGpsWaypointCleared;

        private struct TrackedBlipTarget
        {
            public Transform target;
            public MapBlipType type;
            public PoliceAI policeRef;
            public VehicleController vehicleRef;
            public string label;
        }

        private class BlipVisualPair
        {
            public Image minimapIcon;
            public RectTransform minimapRect;
            public Image worldMapIcon;
            public RectTransform worldMapRect;
        }

        private readonly List<TrackedBlipTarget> _trackedTargets = new List<TrackedBlipTarget>(64);
        private readonly List<BlipVisualPair> _blipPool = new List<BlipVisualPair>(64);

        private Transform _playerTransform;
        private PlayerController _playerController;
        private float _rescanTimer;
        private float _policeFlashTimer;
        private bool _policeFlashPhase;

        private BlipVisualPair _gpsWaypointBlip;
        private Canvas _ownedCanvas;

        // Procedural UI sprites
        private Sprite _circleSprite;
        private Sprite _arrowSprite;
        private Sprite _houseSprite;
        private Sprite _diamondSprite;
        private Sprite _squareSprite;

        public static MinimapAndWorldMap GetOrCreate()
        {
            if (Instance != null) return Instance;
            MinimapAndWorldMap existing = FindFirstObjectByType<MinimapAndWorldMap>();
            if (existing != null) return existing;

            GameObject go = new GameObject("MinimapAndWorldMap");
            return go.AddComponent<MinimapAndWorldMap>();
        }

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

            GenerateProceduralSprites();
            EnsureCamerasAndTextures();

            if (autoCreateUIWhenUnassigned)
            {
                EnsureUIHierarchy();
            }

            WireButtons();
            SetWorldMapOpen(false);
        }

        private void Start()
        {
            ResolvePlayer();
            RescanWorldTargets();
            RenderWorldMapSnapshot();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            if (minimapTexture != null && minimapTexture.name == "Hurricane_Minimap_RT")
            {
                minimapTexture.Release();
                Destroy(minimapTexture);
            }

            if (worldMapTexture != null && worldMapTexture.name == "Hurricane_WorldMap_RT")
            {
                worldMapTexture.Release();
                Destroy(worldMapTexture);
            }
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
            {
                ToggleWorldMap();
            }

            if (_playerTransform == null)
            {
                ResolvePlayer();
            }

            _rescanTimer -= Time.deltaTime;
            if (_rescanTimer <= 0f)
            {
                _rescanTimer = dynamicRescanInterval;
                RescanWorldTargets();
            }

            _policeFlashTimer += Time.deltaTime;
            if (_policeFlashTimer >= 0.32f)
            {
                _policeFlashTimer = 0f;
                _policeFlashPhase = !_policeFlashPhase;
            }

            Transform focus = GetActiveFocusTransform();
            UpdateMinimapCamera(focus);
            UpdatePlayerArrows(focus);
            UpdateTrackedBlips(focus);
            UpdateGpsNavigation(focus);
        }

        /// <summary>
        /// Toggles the Full-Screen World Map open/closed.
        /// </summary>
        public void ToggleWorldMap()
        {
            SetWorldMapOpen(!IsWorldMapOpen);
        }

        /// <summary>
        /// Explicitly opens or closes the Full-Screen World Map.
        /// </summary>
        public void SetWorldMapOpen(bool open)
        {
            IsWorldMapOpen = open;
            if (worldMapPanel != null)
            {
                worldMapPanel.SetActive(open);
            }

            if (open)
            {
                RescanWorldTargets();
                RenderWorldMapSnapshot();
            }

            OnWorldMapToggled?.Invoke(open);
        }

        /// <summary>
        /// Sets the active GPS waypoint in world space and displays live distance + directional arrow.
        /// </summary>
        public void SetGpsWaypoint(Vector3 worldPos, string label = "GPS Waypoint")
        {
            HasActiveWaypoint = true;
            ActiveWaypointPosition = worldPos;
            ActiveWaypointLabel = string.IsNullOrWhiteSpace(label) ? "GPS Waypoint" : label;

            OnGpsWaypointSet?.Invoke(ActiveWaypointPosition, ActiveWaypointLabel);
        }

        /// <summary>
        /// Clears the active GPS waypoint.
        /// </summary>
        public void ClearGpsWaypoint()
        {
            if (!HasActiveWaypoint) return;

            HasActiveWaypoint = false;
            ActiveWaypointPosition = Vector3.zero;
            ActiveWaypointLabel = string.Empty;

            if (_gpsWaypointBlip != null)
            {
                if (_gpsWaypointBlip.minimapRect != null) _gpsWaypointBlip.minimapRect.gameObject.SetActive(false);
                if (_gpsWaypointBlip.worldMapRect != null) _gpsWaypointBlip.worldMapRect.gameObject.SetActive(false);
            }

            if (minimapGpsArrow != null) minimapGpsArrow.gameObject.SetActive(false);
            if (minimapGpsDistanceText != null) minimapGpsDistanceText.text = string.Empty;
            if (worldMapGpsInfoText != null) worldMapGpsInfoText.text = "GPS: Click map to set waypoint";

            OnGpsWaypointCleared?.Invoke();
        }

        /// <summary>
        /// Forces an immediate rescan of all scene blips (police, vehicles, safehouses, shops, borders, mission items).
        /// </summary>
        public void RescanWorldTargets()
        {
            _trackedTargets.Clear();

            // 1. Police units (blue/red)
            PoliceAI[] policeUnits = FindObjectsByType<PoliceAI>(FindObjectsSortMode.None);
            for (int i = 0; i < policeUnits.Length; i++)
            {
                PoliceAI p = policeUnits[i];
                if (p == null) continue;
                _trackedTargets.Add(new TrackedBlipTarget
                {
                    target = p.transform,
                    type = MapBlipType.Police,
                    policeRef = p,
                    label = p.IsPatrolVehicle ? "Police Cruiser" : "Police Officer"
                });
            }

            // 2. Vehicles (yellow)
            VehicleController[] vehicles = FindObjectsByType<VehicleController>(FindObjectsSortMode.None);
            for (int i = 0; i < vehicles.Length; i++)
            {
                VehicleController v = vehicles[i];
                if (v == null) continue;
                _trackedTargets.Add(new TrackedBlipTarget
                {
                    target = v.transform,
                    type = MapBlipType.Vehicle,
                    vehicleRef = v,
                    label = v.VehicleName
                });
            }

            // 3. Toll Borders (orange)
            TollBorderGate[] borders = FindObjectsByType<TollBorderGate>(FindObjectsSortMode.None);
            for (int i = 0; i < borders.Length; i++)
            {
                TollBorderGate gate = borders[i];
                if (gate == null) continue;
                _trackedTargets.Add(new TrackedBlipTarget
                {
                    target = gate.transform,
                    type = MapBlipType.TollBorder,
                    label = "Toll Border"
                });
            }

            // 4. Safehouses (green house) - discovered without hard compile-time coupling
            MonoBehaviour[] allBehaviours = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
            for (int i = 0; i < allBehaviours.Length; i++)
            {
                MonoBehaviour mb = allBehaviours[i];
                if (mb == null) continue;
                string typeName = mb.GetType().Name;
                if (typeName == "SafehouseProperty")
                {
                    _trackedTargets.Add(new TrackedBlipTarget
                    {
                        target = mb.transform,
                        type = MapBlipType.Safehouse,
                        label = "Safehouse"
                    });
                }
            }

            // 5. Shop / Phone / Passport (cyan)
            AddNamedOrTypedTargets(typeof(ShopController), MapBlipType.ShopPhonePassport, "Shop");
            AddNamedOrTypedTargets(typeof(PhoneAndPassportSystem), MapBlipType.ShopPhonePassport, "Phone & Passport");
            AddObjectsByNameKeywords(new[] { "ShopBooth", "ShopAndPhoneBooth", "PhoneBooth", "Passport" }, MapBlipType.ShopPhonePassport, "Shop / Phone");

            // 6. Drug Bags & Robin HQ (magenta)
            AddObjectsByNameKeywords(new[] { "DrugBag", "Robin_Mafia_HQ", "RobinHQ_DropoffPoint" }, MapBlipType.DrugBagOrRobinHQ, "Robin Network");
        }

        private void AddNamedOrTypedTargets(Type componentType, MapBlipType blipType, string label)
        {
            UnityEngine.Object[] objs = FindObjectsByType(componentType, FindObjectsSortMode.None);
            for (int i = 0; i < objs.Length; i++)
            {
                Component c = objs[i] as Component;
                if (c == null) continue;
                // Avoid placing a blip at (0,0,0) if the manager lives on a non-world UI/GameManager object
                if (c.transform.position.sqrMagnitude < 0.01f && c.GetComponent<Renderer>() == null && c.GetComponent<Collider>() == null)
                    continue;

                AddUniqueTarget(c.transform, blipType, label);
            }
        }

        private void AddObjectsByNameKeywords(string[] keywords, MapBlipType blipType, string label)
        {
            Transform[] allTransforms = FindObjectsByType<Transform>(FindObjectsSortMode.None);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null) continue;
                string objName = t.name;
                for (int k = 0; k < keywords.Length; k++)
                {
                    if (objName.IndexOf(keywords[k], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        AddUniqueTarget(t, blipType, label);
                        break;
                    }
                }
            }
        }

        private void AddUniqueTarget(Transform t, MapBlipType blipType, string label)
        {
            for (int i = 0; i < _trackedTargets.Count; i++)
            {
                if (_trackedTargets[i].target == t && _trackedTargets[i].type == blipType)
                {
                    return;
                }
            }

            _trackedTargets.Add(new TrackedBlipTarget
            {
                target = t,
                type = blipType,
                label = label
            });
        }

        private void ResolvePlayer()
        {
            if (_playerController == null)
            {
                _playerController = FindFirstObjectByType<PlayerController>();
            }

            if (_playerController != null)
            {
                _playerTransform = _playerController.transform;
                return;
            }

            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
            {
                _playerTransform = playerObj.transform;
            }
        }

        private Transform GetActiveFocusTransform()
        {
            if (_playerController != null && _playerController.IsInVehicle && _playerController.CurrentVehicle != null)
            {
                return _playerController.CurrentVehicle.transform;
            }
            return _playerTransform;
        }

        private void EnsureCamerasAndTextures()
        {
            if (minimapTexture == null)
            {
                minimapTexture = new RenderTexture(renderTextureSize, renderTextureSize, 16, RenderTextureFormat.ARGB32)
                {
                    name = "Hurricane_Minimap_RT",
                    filterMode = FilterMode.Bilinear
                };
                minimapTexture.Create();
            }

            if (minimapCamera == null)
            {
                GameObject camObj = new GameObject("MinimapCamera");
                camObj.transform.SetParent(transform);
                minimapCamera = camObj.AddComponent<Camera>();
            }

            minimapCamera.orthographic = true;
            minimapCamera.orthographicSize = minimapOrthoSize;
            minimapCamera.nearClipPlane = 0.5f;
            minimapCamera.farClipPlane = 350f;
            minimapCamera.cullingMask = minimapCullingMask;
            minimapCamera.clearFlags = CameraClearFlags.SolidColor;
            minimapCamera.backgroundColor = minimapBackgroundColor;
            minimapCamera.targetTexture = minimapTexture;
            minimapCamera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            minimapCamera.enabled = true;

            if (worldMapTexture == null)
            {
                worldMapTexture = new RenderTexture(1024, 1024, 16, RenderTextureFormat.ARGB32)
                {
                    name = "Hurricane_WorldMap_RT",
                    filterMode = FilterMode.Bilinear
                };
                worldMapTexture.Create();
            }

            if (worldMapCamera == null)
            {
                GameObject worldCamObj = new GameObject("WorldMapCamera");
                worldCamObj.transform.SetParent(transform);
                worldMapCamera = worldCamObj.AddComponent<Camera>();
            }

            Vector2 center = (worldBoundsMin + worldBoundsMax) * 0.5f;
            Vector2 size = worldBoundsMax - worldBoundsMin;
            float orthoHalfHeight = Mathf.Max(size.y * 0.5f, size.x * 0.5f);

            worldMapCamera.orthographic = true;
            worldMapCamera.orthographicSize = orthoHalfHeight;
            worldMapCamera.nearClipPlane = 1f;
            worldMapCamera.farClipPlane = 500f;
            worldMapCamera.cullingMask = minimapCullingMask;
            worldMapCamera.clearFlags = CameraClearFlags.SolidColor;
            worldMapCamera.backgroundColor = minimapBackgroundColor;
            worldMapCamera.targetTexture = worldMapTexture;
            worldMapCamera.transform.position = new Vector3(center.x, 260f, center.y);
            worldMapCamera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            worldMapCamera.enabled = false; // Rendered on-demand when opening World Map
        }

        private void RenderWorldMapSnapshot()
        {
            if (worldMapCamera != null && worldMapTexture != null)
            {
                worldMapCamera.Render();
            }
        }

        private void UpdateMinimapCamera(Transform focus)
        {
            if (minimapCamera == null) return;

            Vector3 targetPos = focus != null ? focus.position : Vector3.zero;
            minimapCamera.transform.position = new Vector3(targetPos.x, targetPos.y + minimapCameraHeight, targetPos.z);
            minimapCamera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        }

        private void UpdatePlayerArrows(Transform focus)
        {
            if (focus == null) return;

            float yaw = focus.eulerAngles.y;

            if (minimapPlayerArrow != null)
            {
                minimapPlayerArrow.anchoredPosition = Vector2.zero;
                minimapPlayerArrow.localRotation = Quaternion.Euler(0f, 0f, -yaw);
            }

            if (IsWorldMapOpen && worldMapPlayerArrow != null && worldMapBlipsRoot != null)
            {
                Vector2 norm = WorldToNormalizedWorldMap(focus.position);
                worldMapPlayerArrow.anchoredPosition = NormalizedToRectPos(norm, worldMapBlipsRoot);
                worldMapPlayerArrow.localRotation = Quaternion.Euler(0f, 0f, -yaw);
            }
        }

        private void UpdateTrackedBlips(Transform focus)
        {
            Vector3 centerPos = focus != null ? focus.position : Vector3.zero;

            EnsurePoolSize(_trackedTargets.Count);

            for (int i = 0; i < _trackedTargets.Count; i++)
            {
                TrackedBlipTarget item = _trackedTargets[i];
                BlipVisualPair pair = _blipPool[i];

                bool visible = item.target != null && item.target.gameObject.activeInHierarchy;

                if (visible && item.type == MapBlipType.Police && item.policeRef != null && !item.policeRef.IsAlive)
                {
                    visible = false;
                }

                if (visible && item.type == MapBlipType.Vehicle && item.vehicleRef != null &&
                    (item.vehicleRef.IsDestroyed || item.vehicleRef.IsPlayerDriving || item.vehicleRef.IsPoliceVehicle))
                {
                    visible = false;
                }

                if (!visible)
                {
                    if (pair.minimapRect != null) pair.minimapRect.gameObject.SetActive(false);
                    if (pair.worldMapRect != null) pair.worldMapRect.gameObject.SetActive(false);
                    continue;
                }

                Color blipColor = GetBlipColor(item);
                Sprite blipSprite = GetBlipSprite(item.type);

                // Minimap projection
                if (pair.minimapRect != null && minimapBlipsRoot != null)
                {
                    Vector2 normMinimap = WorldToNormalizedMinimap(item.target.position, centerPos);
                    bool inMinimapBounds = Mathf.Abs(normMinimap.x) <= 0.5f && Mathf.Abs(normMinimap.y) <= 0.5f;
                    pair.minimapRect.gameObject.SetActive(inMinimapBounds);
                    if (inMinimapBounds)
                    {
                        pair.minimapRect.anchoredPosition = NormalizedToRectPos(normMinimap, minimapBlipsRoot);
                        pair.minimapIcon.color = blipColor;
                        pair.minimapIcon.sprite = blipSprite;
                    }
                }

                // World Map projection
                if (pair.worldMapRect != null && worldMapBlipsRoot != null)
                {
                    pair.worldMapRect.gameObject.SetActive(IsWorldMapOpen);
                    if (IsWorldMapOpen)
                    {
                        Vector2 normWorld = WorldToNormalizedWorldMap(item.target.position);
                        pair.worldMapRect.anchoredPosition = NormalizedToRectPos(normWorld, worldMapBlipsRoot);
                        pair.worldMapIcon.color = blipColor;
                        pair.worldMapIcon.sprite = blipSprite;
                    }
                }
            }

            // Hide any surplus pooled blips
            for (int i = _trackedTargets.Count; i < _blipPool.Count; i++)
            {
                if (_blipPool[i].minimapRect != null) _blipPool[i].minimapRect.gameObject.SetActive(false);
                if (_blipPool[i].worldMapRect != null) _blipPool[i].worldMapRect.gameObject.SetActive(false);
            }
        }

        private void UpdateGpsNavigation(Transform focus)
        {
            if (!HasActiveWaypoint)
            {
                if (minimapGpsArrow != null && minimapGpsArrow.gameObject.activeSelf)
                    minimapGpsArrow.gameObject.SetActive(false);
                if (minimapGpsDistanceText != null && !string.IsNullOrEmpty(minimapGpsDistanceText.text))
                    minimapGpsDistanceText.text = string.Empty;
                return;
            }

            Vector3 origin = focus != null ? focus.position : Vector3.zero;
            Vector3 flatDelta = ActiveWaypointPosition - origin;
            flatDelta.y = 0f;
            float distance = flatDelta.magnitude;

            if (distance <= gpsArrivalClearDistance)
            {
                ClearGpsWaypoint();
                return;
            }

            if (minimapGpsDistanceText != null)
            {
                minimapGpsDistanceText.text = $"{ActiveWaypointLabel}: {Mathf.RoundToInt(distance)} m";
            }

            if (worldMapGpsInfoText != null)
            {
                worldMapGpsInfoText.text = $"GPS: {ActiveWaypointLabel} ({Mathf.RoundToInt(distance)} m)";
            }

            // Directional arrow pointing toward waypoint
            float angleDeg = Mathf.Atan2(flatDelta.x, flatDelta.z) * Mathf.Rad2Deg;
            if (minimapGpsArrow != null && minimapBlipsRoot != null)
            {
                minimapGpsArrow.gameObject.SetActive(true);
                minimapGpsArrow.localRotation = Quaternion.Euler(0f, 0f, -angleDeg);

                Vector2 dirNorm = new Vector2(flatDelta.x, flatDelta.z).normalized;
                float edgeRadius = Mathf.Min(minimapBlipsRoot.rect.width, minimapBlipsRoot.rect.height) * 0.44f;
                if (edgeRadius <= 1f) edgeRadius = 80f;
                minimapGpsArrow.anchoredPosition = dirNorm * edgeRadius;
            }

            // Waypoint blip on Minimap + World Map
            if (_gpsWaypointBlip == null)
            {
                _gpsWaypointBlip = CreateBlipPair("Blip_GPS_Waypoint", minimapBlipSize * 1.35f, worldMapBlipSize * 1.35f);
            }

            if (_gpsWaypointBlip.minimapRect != null && minimapBlipsRoot != null)
            {
                Vector2 normMinimap = WorldToNormalizedMinimap(ActiveWaypointPosition, origin);
                Vector2 clamped = new Vector2(Mathf.Clamp(normMinimap.x, -0.47f, 0.47f), Mathf.Clamp(normMinimap.y, -0.47f, 0.47f));
                _gpsWaypointBlip.minimapRect.gameObject.SetActive(true);
                _gpsWaypointBlip.minimapRect.anchoredPosition = NormalizedToRectPos(clamped, minimapBlipsRoot);
                _gpsWaypointBlip.minimapIcon.sprite = _diamondSprite;
                _gpsWaypointBlip.minimapIcon.color = gpsWaypointColor;
            }

            if (_gpsWaypointBlip.worldMapRect != null && worldMapBlipsRoot != null)
            {
                _gpsWaypointBlip.worldMapRect.gameObject.SetActive(IsWorldMapOpen);
                if (IsWorldMapOpen)
                {
                    Vector2 normWorld = WorldToNormalizedWorldMap(ActiveWaypointPosition);
                    _gpsWaypointBlip.worldMapRect.anchoredPosition = NormalizedToRectPos(normWorld, worldMapBlipsRoot);
                    _gpsWaypointBlip.worldMapIcon.sprite = _diamondSprite;
                    _gpsWaypointBlip.worldMapIcon.color = gpsWaypointColor;
                }
            }
        }

        private Vector2 WorldToNormalizedMinimap(Vector3 worldPos, Vector3 centerPos)
        {
            float halfHeight = minimapOrthoSize;
            float aspect = minimapCamera != null ? minimapCamera.aspect : 1f;
            float halfWidth = halfHeight * aspect;

            float nx = (worldPos.x - centerPos.x) / (halfWidth * 2f);
            float ny = (worldPos.z - centerPos.z) / (halfHeight * 2f);
            return new Vector2(nx, ny);
        }

        private Vector2 WorldToNormalizedWorldMap(Vector3 worldPos)
        {
            Vector2 center = (worldBoundsMin + worldBoundsMax) * 0.5f;
            float halfHeight = worldMapCamera != null ? worldMapCamera.orthographicSize : (worldBoundsMax.y - worldBoundsMin.y) * 0.5f;
            float halfWidth = halfHeight * (worldMapCamera != null ? worldMapCamera.aspect : 1f);

            float nx = Mathf.Clamp((worldPos.x - center.x) / (halfWidth * 2f), -0.49f, 0.49f);
            float ny = Mathf.Clamp((worldPos.z - center.y) / (halfHeight * 2f), -0.49f, 0.49f);
            return new Vector2(nx, ny);
        }

        private static Vector2 NormalizedToRectPos(Vector2 normalizedCentered, RectTransform root)
        {
            Rect rect = root.rect;
            return new Vector2(normalizedCentered.x * rect.width, normalizedCentered.y * rect.height);
        }

        private Color GetBlipColor(TrackedBlipTarget item)
        {
            switch (item.type)
            {
                case MapBlipType.Player: return playerColor;
                case MapBlipType.Police:
                    if (item.policeRef != null &&
                        (item.policeRef.CurrentState == PoliceState.ChaseOnFoot ||
                         item.policeRef.CurrentState == PoliceState.ChaseInVehicle ||
                         item.policeRef.CurrentState == PoliceState.CombatShoot))
                    {
                        return _policeFlashPhase ? policeRedColor : policeBlueColor;
                    }
                    return policeBlueColor;
                case MapBlipType.Vehicle: return vehicleColor;
                case MapBlipType.Safehouse: return safehouseColor;
                case MapBlipType.ShopPhonePassport: return shopColor;
                case MapBlipType.TollBorder: return tollBorderColor;
                case MapBlipType.DrugBagOrRobinHQ: return drugAndRobinColor;
                case MapBlipType.GpsWaypoint: return gpsWaypointColor;
                default: return Color.white;
            }
        }

        private Sprite GetBlipSprite(MapBlipType type)
        {
            switch (type)
            {
                case MapBlipType.Player: return _arrowSprite;
                case MapBlipType.Safehouse: return _houseSprite;
                case MapBlipType.TollBorder: return _squareSprite;
                case MapBlipType.GpsWaypoint: return _diamondSprite;
                case MapBlipType.DrugBagOrRobinHQ: return _diamondSprite;
                default: return _circleSprite;
            }
        }

        private void EnsurePoolSize(int needed)
        {
            while (_blipPool.Count < needed)
            {
                _blipPool.Add(CreateBlipPair($"Blip_{_blipPool.Count}", minimapBlipSize, worldMapBlipSize));
            }
        }

        private BlipVisualPair CreateBlipPair(string blipName, float miniSize, float worldSize)
        {
            BlipVisualPair pair = new BlipVisualPair();

            if (minimapBlipsRoot != null)
            {
                GameObject miniGo = new GameObject(blipName + "_Mini");
                miniGo.transform.SetParent(minimapBlipsRoot, false);
                pair.minimapIcon = miniGo.AddComponent<Image>();
                pair.minimapIcon.raycastTarget = false;
                pair.minimapRect = pair.minimapIcon.rectTransform;
                pair.minimapRect.sizeDelta = new Vector2(miniSize, miniSize);
                miniGo.SetActive(false);
            }

            if (worldMapBlipsRoot != null)
            {
                GameObject worldGo = new GameObject(blipName + "_World");
                worldGo.transform.SetParent(worldMapBlipsRoot, false);
                pair.worldMapIcon = worldGo.AddComponent<Image>();
                pair.worldMapIcon.raycastTarget = false;
                pair.worldMapRect = pair.worldMapIcon.rectTransform;
                pair.worldMapRect.sizeDelta = new Vector2(worldSize, worldSize);
                worldGo.SetActive(false);
            }

            return pair;
        }

        private void WireButtons()
        {
            if (toggleWorldMapButton != null)
                toggleWorldMapButton.onClick.AddListener(ToggleWorldMap);

            if (worldMapCloseButton != null)
                worldMapCloseButton.onClick.AddListener(() => SetWorldMapOpen(false));

            if (clearGpsWaypointButton != null)
                clearGpsWaypointButton.onClick.AddListener(ClearGpsWaypoint);
        }

        private void EnsureUIHierarchy()
        {
            if (minimapContainer != null && worldMapPanel != null) return;

            Canvas targetCanvas = FindFirstObjectByType<Canvas>();
            if (targetCanvas == null)
            {
                GameObject canvasGo = new GameObject("MinimapWorldMapCanvas");
                canvasGo.transform.SetParent(transform);
                targetCanvas = canvasGo.AddComponent<Canvas>();
                targetCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                targetCanvas.sortingOrder = 50;
                CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                canvasGo.AddComponent<GraphicRaycaster>();
                _ownedCanvas = targetCanvas;
            }

            if (minimapContainer == null)
            {
                BuildMinimapUI(targetCanvas.transform);
            }

            if (worldMapPanel == null)
            {
                BuildWorldMapUI(targetCanvas.transform);
            }
        }

        private void BuildMinimapUI(Transform parent)
        {
            GameObject frame = new GameObject("MinimapContainer");
            frame.transform.SetParent(parent, false);
            Image bg = frame.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.08f, 0.11f, 0.92f);

            minimapContainer = bg.rectTransform;
            minimapContainer.anchorMin = new Vector2(0f, 0f);
            minimapContainer.anchorMax = new Vector2(0f, 0f);
            minimapContainer.pivot = new Vector2(0f, 0f);
            minimapContainer.anchoredPosition = new Vector2(22f, 22f);
            minimapContainer.sizeDelta = new Vector2(236f, 236f);

            GameObject rawGo = new GameObject("MinimapFeed");
            rawGo.transform.SetParent(minimapContainer, false);
            minimapRawImage = rawGo.AddComponent<RawImage>();
            minimapRawImage.texture = minimapTexture;
            RectTransform rawRect = minimapRawImage.rectTransform;
            rawRect.anchorMin = Vector2.zero;
            rawRect.anchorMax = Vector2.one;
            rawRect.offsetMin = new Vector2(6f, 6f);
            rawRect.offsetMax = new Vector2(-6f, -6f);

            // Mask for blips
            rawGo.AddComponent<RectMask2D>();

            GameObject blipsGo = new GameObject("MinimapBlipsRoot");
            blipsGo.transform.SetParent(rawRect, false);
            minimapBlipsRoot = blipsGo.AddComponent<RectTransform>();
            minimapBlipsRoot.anchorMin = Vector2.zero;
            minimapBlipsRoot.anchorMax = Vector2.one;
            minimapBlipsRoot.offsetMin = Vector2.zero;
            minimapBlipsRoot.offsetMax = Vector2.zero;

            // Player arrow
            GameObject pArrowGo = new GameObject("PlayerArrow");
            pArrowGo.transform.SetParent(minimapBlipsRoot, false);
            Image pImg = pArrowGo.AddComponent<Image>();
            pImg.sprite = _arrowSprite;
            pImg.color = playerColor;
            pImg.raycastTarget = false;
            minimapPlayerArrow = pImg.rectTransform;
            minimapPlayerArrow.sizeDelta = new Vector2(18f, 18f);

            // GPS directional arrow
            GameObject gpsArrowGo = new GameObject("GpsDirectionalArrow");
            gpsArrowGo.transform.SetParent(minimapBlipsRoot, false);
            Image gpsImg = gpsArrowGo.AddComponent<Image>();
            gpsImg.sprite = _arrowSprite;
            gpsImg.color = gpsWaypointColor;
            gpsImg.raycastTarget = false;
            minimapGpsArrow = gpsImg.rectTransform;
            minimapGpsArrow.sizeDelta = new Vector2(16f, 16f);
            gpsArrowGo.SetActive(false);

            // GPS distance label above minimap
            GameObject distGo = new GameObject("GpsDistanceText");
            distGo.transform.SetParent(minimapContainer, false);
            minimapGpsDistanceText = distGo.AddComponent<TextMeshProUGUI>();
            minimapGpsDistanceText.fontSize = 15f;
            minimapGpsDistanceText.alignment = TextAlignmentOptions.Left;
            minimapGpsDistanceText.color = gpsWaypointColor;
            RectTransform distRect = minimapGpsDistanceText.rectTransform;
            distRect.anchorMin = new Vector2(0f, 1f);
            distRect.anchorMax = new Vector2(1f, 1f);
            distRect.pivot = new Vector2(0.5f, 0f);
            distRect.anchoredPosition = new Vector2(0f, 4f);
            distRect.sizeDelta = new Vector2(0f, 24f);

            // Small [M] Map toggle button in corner of minimap
            toggleWorldMapButton = CreateSimpleButton("ToggleWorldMapBtn", minimapContainer,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, -16f), new Vector2(52f, 24f),
                "MAP [M]", 11f, new Color(0.14f, 0.22f, 0.34f, 0.92f));
        }

        private void BuildWorldMapUI(Transform parent)
        {
            worldMapPanel = new GameObject("WorldMapPanel");
            worldMapPanel.transform.SetParent(parent, false);
            Image backdrop = worldMapPanel.AddComponent<Image>();
            backdrop.color = new Color(0.03f, 0.05f, 0.08f, 0.95f);
            RectTransform panelRect = backdrop.rectTransform;
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;

            // Header
            GameObject headerGo = new GameObject("WorldMapHeader");
            headerGo.transform.SetParent(panelRect, false);
            worldMapHeaderText = headerGo.AddComponent<TextMeshProUGUI>();
            worldMapHeaderText.text = "HURRICANE WORLD MAP  —  Small Town  |  Mid-Tier City  |  Galaxy City";
            worldMapHeaderText.fontSize = 24f;
            worldMapHeaderText.alignment = TextAlignmentOptions.Center;
            worldMapHeaderText.color = Color.white;
            RectTransform headerRect = worldMapHeaderText.rectTransform;
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.anchoredPosition = new Vector2(0f, -16f);
            headerRect.sizeDelta = new Vector2(0f, 40f);

            // Map RawImage area
            GameObject mapFrame = new GameObject("WorldMapViewport");
            mapFrame.transform.SetParent(panelRect, false);
            worldMapRawImage = mapFrame.AddComponent<RawImage>();
            worldMapRawImage.texture = worldMapTexture;
            RectTransform mapRect = worldMapRawImage.rectTransform;
            mapRect.anchorMin = new Vector2(0.12f, 0.1f);
            mapRect.anchorMax = new Vector2(0.88f, 0.88f);
            mapRect.offsetMin = Vector2.zero;
            mapRect.offsetMax = Vector2.zero;

            // Clickable GPS Waypoint placement on World Map
            WorldMapClickHandler clickHandler = mapFrame.AddComponent<WorldMapClickHandler>();
            clickHandler.Initialize(this, mapRect);

            GameObject blipsGo = new GameObject("WorldMapBlipsRoot");
            blipsGo.transform.SetParent(mapRect, false);
            worldMapBlipsRoot = blipsGo.AddComponent<RectTransform>();
            worldMapBlipsRoot.anchorMin = Vector2.zero;
            worldMapBlipsRoot.anchorMax = Vector2.one;
            worldMapBlipsRoot.offsetMin = Vector2.zero;
            worldMapBlipsRoot.offsetMax = Vector2.zero;

            // Player arrow on World Map
            GameObject pArrowGo = new GameObject("WorldMapPlayerArrow");
            pArrowGo.transform.SetParent(worldMapBlipsRoot, false);
            Image pImg = pArrowGo.AddComponent<Image>();
            pImg.sprite = _arrowSprite;
            pImg.color = playerColor;
            pImg.raycastTarget = false;
            worldMapPlayerArrow = pImg.rectTransform;
            worldMapPlayerArrow.sizeDelta = new Vector2(24f, 24f);

            // GPS Info Footer
            GameObject gpsInfoGo = new GameObject("WorldMapGpsInfo");
            gpsInfoGo.transform.SetParent(panelRect, false);
            worldMapGpsInfoText = gpsInfoGo.AddComponent<TextMeshProUGUI>();
            worldMapGpsInfoText.text = "GPS: Click map to set waypoint";
            worldMapGpsInfoText.fontSize = 18f;
            worldMapGpsInfoText.alignment = TextAlignmentOptions.Left;
            worldMapGpsInfoText.color = gpsWaypointColor;
            RectTransform gpsRect = worldMapGpsInfoText.rectTransform;
            gpsRect.anchorMin = new Vector2(0.12f, 0.03f);
            gpsRect.anchorMax = new Vector2(0.65f, 0.08f);
            gpsRect.offsetMin = Vector2.zero;
            gpsRect.offsetMax = Vector2.zero;

            clearGpsWaypointButton = CreateSimpleButton("ClearGpsBtn", panelRect,
                new Vector2(0.75f, 0.055f), new Vector2(0.75f, 0.055f), Vector2.zero, new Vector2(150f, 38f),
                "CLEAR GPS", 14f, new Color(0.35f, 0.28f, 0.14f, 0.95f));

            worldMapCloseButton = CreateSimpleButton("CloseWorldMapBtn", panelRect,
                new Vector2(0.86f, 0.055f), new Vector2(0.86f, 0.055f), Vector2.zero, new Vector2(130f, 38f),
                "CLOSE [M]", 14f, new Color(0.65f, 0.2f, 0.2f, 0.95f));
        }

        internal void HandleWorldMapClicked(Vector2 normalizedCentered)
        {
            Vector2 center = (worldBoundsMin + worldBoundsMax) * 0.5f;
            float halfHeight = worldMapCamera != null ? worldMapCamera.orthographicSize : (worldBoundsMax.y - worldBoundsMin.y) * 0.5f;
            float halfWidth = halfHeight * (worldMapCamera != null ? worldMapCamera.aspect : 1f);

            float wx = center.x + normalizedCentered.x * (halfWidth * 2f);
            float wz = center.y + normalizedCentered.y * (halfHeight * 2f);
            SetGpsWaypoint(new Vector3(wx, 1f, wz), "Custom Waypoint");
        }

        private static Button CreateSimpleButton(
            string name, Transform parent,
            Vector2 anchorMin, Vector2 anchorMax,
            Vector2 anchoredPos, Vector2 size,
            string label, float fontSize, Color bgColor)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Image img = go.AddComponent<Image>();
            img.color = bgColor;
            Button btn = go.AddComponent<Button>();

            RectTransform rt = img.rectTransform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            GameObject textGo = new GameObject("Label");
            textGo.transform.SetParent(rt, false);
            TMP_Text txt = textGo.AddComponent<TextMeshProUGUI>();
            txt.text = label;
            txt.fontSize = fontSize;
            txt.alignment = TextAlignmentOptions.Center;
            txt.color = Color.white;
            RectTransform trt = txt.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            return btn;
        }

        private void GenerateProceduralSprites()
        {
            _circleSprite = CreateCircleSprite(32);
            _arrowSprite = CreateArrowSprite(32);
            _houseSprite = CreateHouseSprite(32);
            _diamondSprite = CreateDiamondSprite(32);
            _squareSprite = CreateSquareSprite(16);
        }

        private static Sprite CreateCircleSprite(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float r = size * 0.45f;
            Vector2 c = new Vector2(size * 0.5f, size * 0.5f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c);
                    float a = Mathf.Clamp01((r - d) * 1.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        private static Sprite CreateArrowSprite(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                float ny = (float)y / (size - 1);
                for (int x = 0; x < size; x++)
                {
                    float nx = Mathf.Abs(((float)x / (size - 1)) - 0.5f) * 2f;
                    bool inside = ny >= 0.12f && nx <= (1f - ny) * 0.95f && !(ny < 0.28f && nx < 0.28f);
                    tex.SetPixel(x, y, inside ? Color.white : Color.clear);
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        private static Sprite CreateHouseSprite(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                float ny = (float)y / (size - 1);
                for (int x = 0; x < size; x++)
                {
                    float nx = Mathf.Abs(((float)x / (size - 1)) - 0.5f) * 2f;
                    bool body = ny >= 0.12f && ny <= 0.55f && nx <= 0.6f;
                    bool roof = ny > 0.55f && ny <= 0.9f && nx <= (0.9f - ny) * 2.4f;
                    tex.SetPixel(x, y, (body || roof) ? Color.white : Color.clear);
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        private static Sprite CreateDiamondSprite(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                float ny = Mathf.Abs(((float)y / (size - 1)) - 0.5f) * 2f;
                for (int x = 0; x < size; x++)
                {
                    float nx = Mathf.Abs(((float)x / (size - 1)) - 0.5f) * 2f;
                    tex.SetPixel(x, y, (nx + ny) <= 0.92f ? Color.white : Color.clear);
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        private static Sprite CreateSquareSprite(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool border = x > 1 && x < size - 2 && y > 1 && y < size - 2;
                    tex.SetPixel(x, y, border ? Color.white : Color.clear);
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        /// <summary>
        /// Helper component for clicking on the Full-Screen World Map to place a GPS Waypoint.
        /// </summary>
        private class WorldMapClickHandler : MonoBehaviour, IPointerClickHandler
        {
            private MinimapAndWorldMap _owner;
            private RectTransform _rect;

            public void Initialize(MinimapAndWorldMap owner, RectTransform rect)
            {
                _owner = owner;
                _rect = rect;
            }

            public void OnPointerClick(PointerEventData eventData)
            {
                if (_owner == null || _rect == null) return;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
                {
                    Rect r = _rect.rect;
                    if (r.width > 0f && r.height > 0f)
                    {
                        Vector2 normalizedCentered = new Vector2(localPoint.x / r.width, localPoint.y / r.height);
                        _owner.HandleWorldMapClicked(normalizedCentered);
                    }
                }
            }
        }
    }
}
