#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Hurricane.Audio;
using Hurricane.Combat;
using Hurricane.Core;
using Hurricane.Graphics;
using Hurricane.Missions;
using Hurricane.Police;
using Hurricane.UI;
using Hurricane.Vehicles;
using Hurricane.VFX;
using Hurricane.World;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Hurricane.Editor
{
    /// <summary>
    /// 1-click Unity Editor generator & validator for the complete Hurricane 3D World,
    /// 3 City Regions, Road Network, 3 Safehouses, Toll Border Gates, Traffic Signals,
    /// Multi-Part Cars + Traffic AI, Police AI, NPC Pedestrians, 3D Player + WeaponVisuals,
    /// Terrain + Procedural PBR + HDRI Sky + Post-Processing + Volumetrics + Weather + VFX,
    /// Procedural Audio, Minimap & World Map, Managers, Runtime Bridge, and Mobile + PC HUD.
    /// </summary>
    public static class HurricaneSceneBuilder
    {
        private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
        private const string MaterialsFolder = "Assets/Materials/Generated";

        private const string ManagersRootName = "--- HURRICANE_MANAGERS ---";
        private const string WorldRootName = "--- HURRICANE_WORLD ---";
        private const string PlayerCamRootName = "--- HURRICANE_PLAYER_AND_CAMERA ---";
        private const string HudRootName = "HurricaneHUDRoot";
        private const string StandaloneCanvasName = "HurricaneHUDCanvas";

        private enum VehicleVisualStyle
        {
            Sedan,
            SportsCar,
            PoliceCruiser,
            MafiaSUV
        }

        [MenuItem("Hurricane/Build Complete 3D World & HUD")]
        public static void BuildCompleteWorldAndHUD()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("Hurricane Builder", "Exit Play Mode before building the scene.", "OK");
                return;
            }

            // Ensure SampleScene is open if present
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.path != SampleScenePath && File.Exists(SampleScenePath))
            {
                if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    activeScene = EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Single);
                }
            }

            EnsureTagExists("Vehicle");
            EnsureEventSystem();

            // Cleanly replace only our generated roots (non-destructive to LoginManager / unrelated objects)
            DestroyExistingRoot(ManagersRootName);
            DestroyExistingRoot(WorldRootName);
            DestroyExistingRoot(PlayerCamRootName);
            DestroyExistingNamedObject(HudRootName);
            DestroyExistingNamedObject(StandaloneCanvasName);

            // 1. Create Managers Root
            GameObject managersRoot = new GameObject(ManagersRootName);
            var gameManager = CreateChildWithComponent<GameManager>(managersRoot, "GameManager");
            var phonePassportSystem = CreateChildWithComponent<PhoneAndPassportSystem>(managersRoot, "PhoneAndPassportSystem");
            var cityManager = CreateChildWithComponent<CityManager>(managersRoot, "CityManager");
            var wantedSystem = CreateChildWithComponent<WantedSystem>(managersRoot, "WantedSystem");
            var missionManager = CreateChildWithComponent<MissionManager>(managersRoot, "MissionManager");
            var robinMission = CreateChildWithComponent<RobinNetworkMission>(managersRoot, "RobinNetworkMission");
            var shopController = CreateChildWithComponent<ShopController>(managersRoot, "ShopController");

            var weatherSystem = CreateChildWithComponent<WeatherSystem>(managersRoot, "WeatherSystem");
            var proceduralPbr = CreateChildWithComponent<ProceduralPBRGenerator>(managersRoot, "ProceduralPBRGenerator");
            var proceduralSky = CreateChildWithComponent<ProceduralHDRISky>(managersRoot, "ProceduralHDRISky");
            var postProcessing = CreateChildWithComponent<CinematicPostProcessing>(managersRoot, "CinematicPostProcessing");
            var volumetricLighting = CreateChildWithComponent<VolumetricLightingController>(managersRoot, "VolumetricLightingController");
            var particleManager = CreateChildWithComponent<ParticleSimulationManager>(managersRoot, "ParticleSimulationManager");
            var terrainDeformation = CreateChildWithComponent<TerrainDeformationSystem>(managersRoot, "TerrainDeformationSystem");
            var safehouseManager = CreateChildWithComponent<SafehouseManager>(managersRoot, "SafehouseManager");
            var audioManager = CreateChildWithComponent<ProceduralAudioManager>(managersRoot, "ProceduralAudioManager");
            var minimapAndWorldMap = CreateChildWithComponent<MinimapAndWorldMap>(managersRoot, "MinimapAndWorldMap");
            var platformConfig = CreateChildWithComponent<PlatformRuntimeConfig>(managersRoot, "PlatformRuntimeConfig");

            var bridge = CreateChildWithComponent<HurricaneGameBridge>(managersRoot, "HurricaneGameBridge");

            // Ensure Directional Sun Light & Graphics initialization
            Light sunLight = EnsureDirectionalSunLight();
            weatherSystem.SetDirectionalSunLight(sunLight);
            proceduralPbr.GenerateAllMaterials();
            proceduralSky.InitializeSkybox();
            postProcessing.EnsureSetup();
            postProcessing.ConfigureSoftShadows(sunLight, 0.85f, 0.04f, 0.35f, 120f);
            volumetricLighting.EnsureResources();
            volumetricLighting.CreateSunShafts(5, 42f);

            // 2. Create 3D World (Terrain, Roads, 3 Cities, 3 Safehouses, Landmarks, River Canal + Bridge, Gates, Signals, Cars+TrafficAI, Police, NPCs)
            GameObject worldRoot = new GameObject(WorldRootName);
            BuildWorldGeometryAndSystems(
                worldRoot,
                cityManager,
                wantedSystem,
                robinMission,
                proceduralPbr,
                proceduralSky,
                volumetricLighting,
                out Terrain worldTerrain,
                out Transform[] drugBagPoints,
                out Transform robinDropoff,
                out Transform jailSpawn,
                out Transform jailRelease,
                out Transform rescueDropoff,
                out Transform rescueHeli);

            SetSerializedObjectRef(terrainDeformation, "targetTerrain", worldTerrain);

            // 3. Create 3D Player (Adam Ch08_nonPBR + WeaponVisuals) & ThirdPersonCamera
            GameObject playerCamRoot = new GameObject(PlayerCamRootName);
            PlayerController playerController = BuildPlayer(playerCamRoot);
            ThirdPersonCamera thirdPersonCam = BuildOrConfigureCamera(playerCamRoot, playerController.transform);

            // 4. Create Full Mobile + PC HUD + Popups + Weather + Safehouse + Map Controls
            BuildCompleteHUD(
                phonePassportSystem,
                shopController,
                playerController,
                thirdPersonCam,
                weatherSystem,
                safehouseManager,
                minimapAndWorldMap,
                audioManager,
                platformConfig,
                out MobileTouchHUD mobileTouchHud,
                out HurricaneHUDController hudController);

            // 5. Wire all cross-system SerializeField references using SerializedObject
            SetSerializedObjectRef(playerController, "thirdPersonCamera", thirdPersonCam);
            SetSerializedObjectRef(playerController, "touchHud", mobileTouchHud);
            SetSerializedObjectRef(thirdPersonCam, "touchHud", mobileTouchHud);

            SetSerializedObjectRef(wantedSystem, "playerTransform", playerController.transform);
            SetSerializedObjectRef(wantedSystem, "galaxyCityJailSpawn", jailSpawn);
            SetSerializedObjectRef(wantedSystem, "galaxyCityJailReleasePoint", jailRelease);

            SetSerializedObjectRef(robinMission, "playerTransform", playerController.transform);
            SetSerializedObjectRef(robinMission, "wantedSystem", wantedSystem);
            SetSerializedObjectRef(robinMission, "missionManager", missionManager);
            SetSerializedObjectRef(robinMission, "robinDropoffPoint", robinDropoff);
            SetSerializedObjectRef(robinMission, "rescueDropoffPoint", rescueDropoff);
            SetSerializedObjectRef(robinMission, "rescueHelicopterTransform", rescueHeli);
            SetSerializedObjectArray(robinMission, "smallTownPickupPoints", drugBagPoints);

            SetSerializedObjectRef(shopController, "weaponInventory", playerController.GetComponent<WeaponInventory>());

            SetSerializedObjectRef(bridge, "gameManager", gameManager);
            SetSerializedObjectRef(bridge, "phoneAndPassportSystem", phonePassportSystem);
            SetSerializedObjectRef(bridge, "playerController", playerController);
            SetSerializedObjectRef(bridge, "weaponInventory", playerController.GetComponent<WeaponInventory>());
            SetSerializedObjectRef(bridge, "shopController", shopController);
            SetSerializedObjectRef(bridge, "mobileTouchHud", mobileTouchHud);
            SetSerializedObjectRef(bridge, "thirdPersonCamera", thirdPersonCam);
            SetSerializedObjectRef(bridge, "cityManager", cityManager);
            SetSerializedObjectRef(bridge, "wantedSystem", wantedSystem);
            SetSerializedObjectRef(bridge, "missionManager", missionManager);
            SetSerializedObjectRef(bridge, "robinNetworkMission", robinMission);

            SetSerializedObjectRef(bridge, "weatherSystem", weatherSystem);
            SetSerializedObjectRef(bridge, "proceduralSky", proceduralSky);
            SetSerializedObjectRef(bridge, "proceduralPbr", proceduralPbr);
            SetSerializedObjectRef(bridge, "postProcessing", postProcessing);
            SetSerializedObjectRef(bridge, "volumetricLighting", volumetricLighting);
            SetSerializedObjectRef(bridge, "particleManager", particleManager);
            SetSerializedObjectRef(bridge, "terrainDeformation", terrainDeformation);
            SetSerializedObjectRef(bridge, "safehouseManager", safehouseManager);
            SetSerializedObjectRef(bridge, "audioManager", audioManager);
            SetSerializedObjectRef(bridge, "minimapAndWorldMap", minimapAndWorldMap);

            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorSceneManager.SaveScene(activeScene);
            AssetDatabase.SaveAssets();

            Debug.Log("[HurricaneSceneBuilder] Complete 3D World, Road Network, River Canal + Bridge + Water/Planar Reflections, 3 Safehouses, Multi-Part Cars + TrafficAI, NPCs, Adam 3D Player + WeaponVisuals, Terrain, PBR, Sky, Volumetrics, Post-Processing, Weather, VFX, Audio, Minimap, Bridge, and Mobile+PC HUD built and saved!");
            EditorUtility.DisplayDialog(
                "Hurricane Builder",
                "Complete 3D World & HUD built and saved!\n\n" +
                "• 3D Adam Player + Procedural 3D WeaponVisuals\n" +
                "• Full Road Network + 3D River Canal & Bridge (Water Shader + Planar Reflections)\n" +
                "• 3 Buyable Safehouses (Small Town Starter, Mid-Tier Apt, Galaxy Villa)\n" +
                "• Multi-Part Cars (Sedan, Sports, Police Cruiser, Mafia SUV) + TrafficAI + NPCs\n" +
                "• Deformable Terrain + PBR + HDRI Sky + ReflectionProbe + Volumetrics + Weather + Audio + Minimap\n" +
                "• Mobile + PC HUD, Map, Safehouse, Weather, Shop, Phone/Passport, Jail & Robin",
                "Awesome!");
        }

        [MenuItem("Hurricane/Validate Scene Setup")]
        public static void ValidateSceneSetup()
        {
            var issues = new List<string>();

            if (UnityEngine.Object.FindFirstObjectByType<GameManager>() == null) issues.Add("Missing GameManager");
            if (UnityEngine.Object.FindFirstObjectByType<PhoneAndPassportSystem>() == null) issues.Add("Missing PhoneAndPassportSystem");
            if (UnityEngine.Object.FindFirstObjectByType<CityManager>() == null) issues.Add("Missing CityManager");
            if (UnityEngine.Object.FindFirstObjectByType<WantedSystem>() == null) issues.Add("Missing WantedSystem");
            if (UnityEngine.Object.FindFirstObjectByType<MissionManager>() == null) issues.Add("Missing MissionManager");
            if (UnityEngine.Object.FindFirstObjectByType<RobinNetworkMission>() == null) issues.Add("Missing RobinNetworkMission");
            if (UnityEngine.Object.FindFirstObjectByType<HurricaneGameBridge>() == null) issues.Add("Missing HurricaneGameBridge");
            if (UnityEngine.Object.FindFirstObjectByType<HurricaneHUDController>() == null) issues.Add("Missing HurricaneHUDController");
            if (UnityEngine.Object.FindFirstObjectByType<MobileTouchHUD>() == null) issues.Add("Missing MobileTouchHUD");
            if (UnityEngine.Object.FindFirstObjectByType<PlayerController>() == null) issues.Add("Missing PlayerController");
            if (UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>() == null) issues.Add("Missing ThirdPersonCamera");
            if (UnityEngine.Object.FindFirstObjectByType<ShopController>() == null) issues.Add("Missing ShopController");

            if (UnityEngine.Object.FindFirstObjectByType<WeatherSystem>() == null) issues.Add("Missing WeatherSystem");
            if (UnityEngine.Object.FindFirstObjectByType<ProceduralHDRISky>() == null) issues.Add("Missing ProceduralHDRISky");
            if (UnityEngine.Object.FindFirstObjectByType<ProceduralPBRGenerator>() == null) issues.Add("Missing ProceduralPBRGenerator");
            if (UnityEngine.Object.FindFirstObjectByType<CinematicPostProcessing>() == null) issues.Add("Missing CinematicPostProcessing");
            if (UnityEngine.Object.FindFirstObjectByType<VolumetricLightingController>() == null) issues.Add("Missing VolumetricLightingController");
            if (UnityEngine.Object.FindFirstObjectByType<ParticleSimulationManager>() == null) issues.Add("Missing ParticleSimulationManager");
            if (UnityEngine.Object.FindFirstObjectByType<TerrainDeformationSystem>() == null) issues.Add("Missing TerrainDeformationSystem");
            if (UnityEngine.Object.FindFirstObjectByType<Terrain>() == null) issues.Add("Missing Unity Terrain for TerrainDeformationSystem");
            if (UnityEngine.Object.FindFirstObjectByType<WaterShaderController>() == null) issues.Add("Missing WaterShaderController on River Canal");
            if (UnityEngine.Object.FindFirstObjectByType<PlanarReflectionController>() == null) issues.Add("Missing PlanarReflectionController on River Canal");
            if (UnityEngine.Object.FindFirstObjectByType<ReflectionProbe>() == null) issues.Add("Missing ReflectionProbe (Environment Map)");
            if (UnityEngine.Object.FindFirstObjectByType<SafehouseManager>() == null) issues.Add("Missing SafehouseManager");
            if (UnityEngine.Object.FindFirstObjectByType<ProceduralAudioManager>() == null) issues.Add("Missing ProceduralAudioManager");
            if (UnityEngine.Object.FindFirstObjectByType<MinimapAndWorldMap>() == null) issues.Add("Missing MinimapAndWorldMap");
            if (UnityEngine.Object.FindFirstObjectByType<WeaponVisuals>() == null) issues.Add("Missing WeaponVisuals on Player");

            var regions = UnityEngine.Object.FindObjectsByType<CityRegion>(FindObjectsSortMode.None);
            if (regions.Length < 3) issues.Add($"Expected 3 CityRegion volumes, found {regions.Length}");

            var safehouses = UnityEngine.Object.FindObjectsByType<SafehouseProperty>(FindObjectsSortMode.None);
            if (safehouses.Length < 3) issues.Add($"Expected 3 SafehouseProperty homes, found {safehouses.Length}");

            var gates = UnityEngine.Object.FindObjectsByType<TollBorderGate>(FindObjectsSortMode.None);
            if (gates.Length < 2) issues.Add($"Expected at least 2 TollBorderGates, found {gates.Length}");

            var signals = UnityEngine.Object.FindObjectsByType<TrafficSignal>(FindObjectsSortMode.None);
            if (signals.Length < 1) issues.Add("Missing TrafficSignal in Galaxy City");

            var vehicles = UnityEngine.Object.FindObjectsByType<VehicleController>(FindObjectsSortMode.None);
            if (vehicles.Length < 1) issues.Add("Missing VehicleController cars");

            var trafficAi = UnityEngine.Object.FindObjectsByType<TrafficVehicleAI>(FindObjectsSortMode.None);
            if (trafficAi.Length < 1) issues.Add("Missing TrafficVehicleAI NPC drivers");

            var peds = UnityEngine.Object.FindObjectsByType<NPCPedestrian>(FindObjectsSortMode.None);
            if (peds.Length < 1) issues.Add("Missing NPCPedestrian sidewalk NPCs");

            var police = UnityEngine.Object.FindObjectsByType<PoliceAI>(FindObjectsSortMode.None);
            if (police.Length < 1) issues.Add("Missing PoliceAI units");

            if (issues.Count == 0)
            {
                Debug.Log("[HurricaneSceneBuilder] Validation PASSED: All managers, 3 regions, gates, signals, vehicles, police, terrain, weather, graphics, VFX, player, camera, bridge, and HUD are present.");
                EditorUtility.DisplayDialog("Hurricane Validation", "All Hurricane systems, graphics, weather, terrain, and scene objects are valid and wired!", "OK");
            }
            else
            {
                string report = string.Join("\n• ", issues);
                Debug.LogWarning($"[HurricaneSceneBuilder] Validation found {issues.Count} issue(s):\n• {report}");
                EditorUtility.DisplayDialog("Hurricane Validation Issues", $"Found {issues.Count} issue(s):\n\n• {report}", "OK");
            }
        }

        #region World Generation

        private static void BuildWorldGeometryAndSystems(
            GameObject worldRoot,
            CityManager cityManager,
            WantedSystem wantedSystem,
            RobinNetworkMission robinMission,
            ProceduralPBRGenerator proceduralPbr,
            ProceduralHDRISky proceduralSky,
            VolumetricLightingController volumetricLighting,
            out Terrain worldTerrain,
            out Transform[] drugBagPoints,
            out Transform robinDropoff,
            out Transform jailSpawn,
            out Transform jailRelease,
            out Transform rescueDropoff,
            out Transform rescueHeli)
        {
            Material matDirt = proceduralPbr.GetMaterial(ProceduralMaterialType.Dirt) ?? GetOrCreateMaterial("Mat_SmallTownDirt", new Color(0.55f, 0.45f, 0.32f));
            Material matRoad = proceduralPbr.GetMaterial(ProceduralMaterialType.Asphalt) ?? GetOrCreateMaterial("Mat_AsphaltRoad", new Color(0.18f, 0.19f, 0.21f));
            Material matMidGround = proceduralPbr.GetMaterial(ProceduralMaterialType.Grass) ?? GetOrCreateMaterial("Mat_MidTierGround", new Color(0.32f, 0.35f, 0.32f));
            Material matGalaxyGround = proceduralPbr.GetMaterial(ProceduralMaterialType.Concrete) ?? GetOrCreateMaterial("Mat_GalaxyGround", new Color(0.22f, 0.24f, 0.28f));
            Material matTownBuilding = proceduralPbr.GetMaterial(ProceduralMaterialType.Brick) ?? GetOrCreateMaterial("Mat_TownBuilding", new Color(0.76f, 0.62f, 0.48f));
            Material matMidBuilding = proceduralPbr.GetMaterial(ProceduralMaterialType.Concrete) ?? GetOrCreateMaterial("Mat_MidBuilding", new Color(0.52f, 0.56f, 0.62f));
            Material matSkyscraper = proceduralPbr.GetMaterial(ProceduralMaterialType.Metal) ?? GetOrCreateMaterial("Mat_GalaxySkyscraper", new Color(0.18f, 0.25f, 0.36f));
            Material matGate = GetOrCreateMaterial("Mat_BorderGate", new Color(0.85f, 0.55f, 0.1f));
            Material matBarrier = GetOrCreateMaterial("Mat_GateBarrier", new Color(0.9f, 0.15f, 0.15f));
            Material matDrugBag = GetOrCreateMaterial("Mat_DrugBag", new Color(0.15f, 0.85f, 0.3f));
            Material matRobinHQ = GetOrCreateMaterial("Mat_RobinHQ", new Color(0.65f, 0.12f, 0.75f));
            Material matJail = proceduralPbr.GetMaterial(ProceduralMaterialType.Concrete) ?? GetOrCreateMaterial("Mat_GalaxyJail", new Color(0.35f, 0.35f, 0.4f));
            Material matCarSedan = GetOrCreateMaterial("Mat_CarBlue", new Color(0.15f, 0.45f, 0.85f));
            Material matCarSports = GetOrCreateMaterial("Mat_CarRed", new Color(0.85f, 0.18f, 0.18f));
            Material matCarTaxi = GetOrCreateMaterial("Mat_CarYellow", new Color(0.9f, 0.72f, 0.15f));
            Material matCarMafia = GetOrCreateMaterial("Mat_CarBlack", new Color(0.12f, 0.12f, 0.15f));
            Material matPolice = GetOrCreateMaterial("Mat_PoliceUnit", new Color(0.1f, 0.2f, 0.6f));
            Material matShopBooth = GetOrCreateMaterial("Mat_ShopBooth", new Color(0.12f, 0.68f, 0.65f));
            Material matSidewalk = GetOrCreateMaterial("Mat_Sidewalk", new Color(0.62f, 0.62f, 0.64f));
            Material matLaneLine = GetOrCreateMaterial("Mat_LaneLine", new Color(0.95f, 0.92f, 0.75f));
            Material matGuardrail = GetOrCreateMaterial("Mat_Guardrail", new Color(0.7f, 0.72f, 0.75f));
            Material matRoof = GetOrCreateMaterial("Mat_HouseRoof", new Color(0.45f, 0.2f, 0.16f));
            Material matWindowGlow = GetOrCreateEmissiveMaterial("Mat_WindowGlow", new Color(1f, 0.88f, 0.55f), 1.8f);

            // 0. Real Deformable Unity Terrain beneath the entire 3-region world
            worldTerrain = CreateDeformableWorldTerrain(worldRoot.transform, proceduralPbr);

            // Continuous Main Highway connecting all 3 regions (Z = -80 to Z = 530) + Sidewalks, Lane Lines & Guardrails
            CreateRoadSegmentWithMarkings("MainHighway", worldRoot.transform, new Vector3(0f, 0.02f, 225f), 14f, 620f, isNorthSouth: true, matRoad, matSidewalk, matLaneLine, matGuardrail);

            // =========================================================================
            // 1. SMALL TOWN (GAVN) - Low Threat (Z: -80 to 80)
            // =========================================================================
            GameObject smallTownObj = new GameObject("Region_SmallTown_Gavn");
            smallTownObj.transform.SetParent(worldRoot.transform);
            CreateBox("Ground_SmallTown", smallTownObj.transform, new Vector3(0f, -0.52f, 0f), new Vector3(160f, 1f, 160f), matDirt);
            CityRegion smallRegion = CreateCityRegionVolume(smallTownObj, CityId.SmallTown, new Vector3(0f, 15f, 0f), new Vector3(160f, 35f, 160f));

            // Small Town Buildings & Landmarks (Market + Gas Station)
            CreateBox("Gavn_House_1", smallTownObj.transform, new Vector3(-22f, 3f, -20f), new Vector3(12f, 6f, 10f), matTownBuilding);
            CreateBox("Gavn_House_2", smallTownObj.transform, new Vector3(24f, 3.5f, -15f), new Vector3(14f, 7f, 12f), matTownBuilding);
            CreateBox("Gavn_Warehouse", smallTownObj.transform, new Vector3(-26f, 4f, 25f), new Vector3(16f, 8f, 14f), matTownBuilding);
            CreateBox("Gavn_ShopAndPhoneBooth", smallTownObj.transform, new Vector3(16f, 2.5f, 10f), new Vector3(8f, 5f, 8f), matShopBooth);
            CreateBox("Gavn_Market_GasStation", smallTownObj.transform, new Vector3(24f, 2.5f, 50f), new Vector3(14f, 5f, 10f), matShopBooth);
            CreateBox("Gavn_GasCanopy", smallTownObj.transform, new Vector3(15f, 4.2f, 50f), new Vector3(8f, 0.5f, 10f), matBarrier);

            // Starter Safehouse in Small Town (Owned by default)
            CreateDetailedSafehouse(
                "Safehouse_SmallTown_Starter",
                smallTownObj.transform,
                new Vector3(-24f, 0f, -42f),
                "gavn_starter_home",
                "Gavn Starter Home",
                CityId.SmallTown,
                purchasePrice: 0,
                isStarterHome: true,
                matTownBuilding,
                matRoof,
                matWindowGlow);

            // Drug Bag Pickup Points (3)
            drugBagPoints = new Transform[3];
            Vector3[] bagPositions =
            {
                new Vector3(-16f, 0.8f, 12f),
                new Vector3(22f, 0.8f, 32f),
                new Vector3(-18f, 0.8f, 52f)
            };
            for (int i = 0; i < 3; i++)
            {
                GameObject bag = CreateMarkerSphere($"DrugBag_Pickup_{i + 1}", smallTownObj.transform, bagPositions[i], 1.2f, matDrugBag);
                drugBagPoints[i] = bag.transform;
            }

            // Multi-part Vehicles, Traffic AI & Police in Small Town
            CreateDrivableCar("Car_SmallTown_Sedan", smallTownObj.transform, new Vector3(-9f, 0.8f, -4f), Quaternion.identity, matCarSedan, false, VehicleVisualStyle.Sedan, volumetricLighting);
            CreateDrivableCar("Car_SmallTown_NPC_Taxi", smallTownObj.transform, new Vector3(3.5f, 0.8f, 24f), Quaternion.identity, matCarTaxi, true, VehicleVisualStyle.Sedan, volumetricLighting,
                new List<Vector3> { new Vector3(3.5f, 0.8f, -50f), new Vector3(3.5f, 0.8f, 65f), new Vector3(-3.5f, 0.8f, 65f), new Vector3(-3.5f, 0.8f, -50f) });
            CreatePoliceUnit("Police_SmallTown_1", smallTownObj.transform, new Vector3(14f, 1f, 40f), matPolice);

            // Sidewalk NPC Pedestrians in Small Town
            CreatePedestrian("Ped_Gavn_1", smallTownObj.transform, new Vector3(-9.5f, 1f, -20f), new List<Vector3> { new Vector3(-9.5f, 1f, -35f), new Vector3(-9.5f, 1f, 35f) });
            CreatePedestrian("Ped_Gavn_2", smallTownObj.transform, new Vector3(9.5f, 1f, 5f), new List<Vector3> { new Vector3(9.5f, 1f, -25f), new Vector3(9.5f, 1f, 45f) });

            // =========================================================================
            // 2. MID-TIER CITY - Medium Threat (Z: 100 to 300)
            // =========================================================================
            GameObject midCityObj = new GameObject("Region_MidTierCity");
            midCityObj.transform.SetParent(worldRoot.transform);
            CreateBox("Ground_MidTier", midCityObj.transform, new Vector3(0f, -0.52f, 200f), new Vector3(180f, 1f, 200f), matMidGround);
            CityRegion midRegion = CreateCityRegionVolume(midCityObj, CityId.MidTierCity, new Vector3(0f, 15f, 200f), new Vector3(180f, 35f, 200f));

            // Mid-Tier Cross Street + Crosswalks + Checkpoint Plaza
            CreateRoadSegmentWithMarkings("MidCity_CrossRoad", midCityObj.transform, new Vector3(0f, 0.03f, 200f), 12f, 140f, isNorthSouth: false, matRoad, matSidewalk, matLaneLine, null);
            CreateCrosswalk("MidCity_Crosswalk_N", midCityObj.transform, new Vector3(0f, 0.05f, 208f), 12f, matLaneLine);
            CreateBox("MidCity_CheckpointPlaza", midCityObj.transform, new Vector3(-16f, 0.1f, 120f), new Vector3(18f, 0.2f, 18f), matSidewalk);
            CreateBox("MidCity_Plaza_1", midCityObj.transform, new Vector3(-28f, 8f, 165f), new Vector3(20f, 16f, 18f), matMidBuilding);
            CreateBox("MidCity_Plaza_2", midCityObj.transform, new Vector3(30f, 10f, 175f), new Vector3(22f, 20f, 20f), matMidBuilding);
            CreateBox("MidCity_Office_3", midCityObj.transform, new Vector3(-32f, 9f, 235f), new Vector3(18f, 18f, 22f), matMidBuilding);
            CreateBox("MidCity_Office_4", midCityObj.transform, new Vector3(28f, 7f, 240f), new Vector3(20f, 14f, 18f), matMidBuilding);

            // Mid-Tier Safehouse Apartment ($15,000)
            CreateDetailedSafehouse(
                "Safehouse_MidCity_Apartment",
                midCityObj.transform,
                new Vector3(28f, 0f, 140f),
                "midcity_apartment",
                "Mid-Tier Loft Apartment",
                CityId.MidTierCity,
                purchasePrice: 15000,
                isStarterHome: false,
                matMidBuilding,
                matRoof,
                matWindowGlow);

            CreateStreetlamp("MidCity_Lamp_1", midCityObj.transform, new Vector3(-8.5f, 0f, 165f), volumetricLighting, matSkyscraper);
            CreateStreetlamp("MidCity_Lamp_2", midCityObj.transform, new Vector3(8.5f, 0f, 235f), volumetricLighting, matSkyscraper);

            CreateDrivableCar("Car_MidCity_Sports", midCityObj.transform, new Vector3(-11f, 0.8f, 150f), Quaternion.identity, matCarSports, false, VehicleVisualStyle.SportsCar, volumetricLighting);
            CreateDrivableCar("Car_MidCity_NPC_Sedan", midCityObj.transform, new Vector3(3.5f, 0.8f, 180f), Quaternion.identity, matCarTaxi, true, VehicleVisualStyle.Sedan, volumetricLighting,
                new List<Vector3> { new Vector3(3.5f, 0.8f, 125f), new Vector3(3.5f, 0.8f, 275f), new Vector3(-3.5f, 0.8f, 275f), new Vector3(-3.5f, 0.8f, 125f) });
            CreatePoliceUnit("Police_MidCity_1", midCityObj.transform, new Vector3(-15f, 1f, 185f), matPolice);
            CreatePoliceUnit("Police_MidCity_2", midCityObj.transform, new Vector3(15f, 1f, 255f), matPolice);

            CreatePedestrian("Ped_MidCity_1", midCityObj.transform, new Vector3(-9.5f, 1f, 160f), new List<Vector3> { new Vector3(-9.5f, 1f, 130f), new Vector3(-9.5f, 1f, 260f) });
            CreatePedestrian("Ped_MidCity_2", midCityObj.transform, new Vector3(9.5f, 1f, 220f), new List<Vector3> { new Vector3(9.5f, 1f, 150f), new Vector3(9.5f, 1f, 270f) });

            // =========================================================================
            // 3. GALAXY CITY (LONDON TYPE) - High Threat (Z: 310 to 530)
            // =========================================================================
            GameObject galaxyObj = new GameObject("Region_GalaxyCity_London");
            galaxyObj.transform.SetParent(worldRoot.transform);
            CreateBox("Ground_GalaxyCity", galaxyObj.transform, new Vector3(0f, -0.52f, 420f), new Vector3(220f, 1f, 220f), matGalaxyGround);
            CityRegion galaxyRegion = CreateCityRegionVolume(galaxyObj, CityId.GalaxyCity, new Vector3(0f, 25f, 420f), new Vector3(220f, 55f, 220f));

            // Cross Streets + Crosswalks
            CreateRoadSegmentWithMarkings("Galaxy_CrossRoad_1", galaxyObj.transform, new Vector3(0f, 0.03f, 370f), 14f, 180f, isNorthSouth: false, matRoad, matSidewalk, matLaneLine, null);
            CreateRoadSegmentWithMarkings("Galaxy_CrossRoad_2", galaxyObj.transform, new Vector3(0f, 0.03f, 450f), 14f, 180f, isNorthSouth: false, matRoad, matSidewalk, matLaneLine, null);
            CreateCrosswalk("Galaxy_Crosswalk_1", galaxyObj.transform, new Vector3(0f, 0.05f, 362f), 14f, matLaneLine);
            CreateCrosswalk("Galaxy_Crosswalk_2", galaxyObj.transform, new Vector3(0f, 0.05f, 442f), 14f, matLaneLine);

            // Skyscrapers + London Clock Tower + Police Station
            CreateBox("Skyscraper_1", galaxyObj.transform, new Vector3(-35f, 22f, 345f), new Vector3(22f, 44f, 22f), matSkyscraper);
            CreateBox("Skyscraper_2", galaxyObj.transform, new Vector3(36f, 26f, 348f), new Vector3(24f, 52f, 24f), matSkyscraper);
            CreateBox("Skyscraper_3", galaxyObj.transform, new Vector3(-38f, 20f, 405f), new Vector3(24f, 40f, 26f), matSkyscraper);
            CreateBox("Skyscraper_4", galaxyObj.transform, new Vector3(38f, 28f, 412f), new Vector3(22f, 56f, 22f), matSkyscraper);
            CreateBox("Skyscraper_5", galaxyObj.transform, new Vector3(35f, 18f, 490f), new Vector3(26f, 36f, 24f), matSkyscraper);

            // London-style Clock Tower Landmark
            CreateBox("Galaxy_ClockTower_Base", galaxyObj.transform, new Vector3(-22f, 18f, 395f), new Vector3(7f, 36f, 7f), matTownBuilding);
            CreateBox("Galaxy_ClockTower_Face", galaxyObj.transform, new Vector3(-22f, 31f, 395f), new Vector3(7.4f, 4f, 7.4f), matWindowGlow);
            CreateBox("Galaxy_ClockTower_Spire", galaxyObj.transform, new Vector3(-22f, 39f, 395f), new Vector3(4f, 7f, 4f), matRoof);

            // Galaxy City Police Station
            CreateBox("Galaxy_Police_Station", galaxyObj.transform, new Vector3(26f, 6f, 395f), new Vector3(16f, 12f, 16f), matPolice);

            // Luxury Villa Safehouse in Galaxy City ($60,000)
            CreateDetailedSafehouse(
                "Safehouse_Galaxy_LuxuryVilla",
                galaxyObj.transform,
                new Vector3(-36f, 0f, 365f),
                "galaxy_luxury_villa",
                "Galaxy City Luxury Villa",
                CityId.GalaxyCity,
                purchasePrice: 60000,
                isStarterHome: false,
                matSkyscraper,
                matRoof,
                matWindowGlow);

            // Volumetric Streetlamps in Galaxy City
            CreateStreetlamp("Galaxy_Lamp_1", galaxyObj.transform, new Vector3(-8.5f, 0f, 355f), volumetricLighting, matSkyscraper);
            CreateStreetlamp("Galaxy_Lamp_2", galaxyObj.transform, new Vector3(8.5f, 0f, 390f), volumetricLighting, matSkyscraper);
            CreateStreetlamp("Galaxy_Lamp_3", galaxyObj.transform, new Vector3(-8.5f, 0f, 435f), volumetricLighting, matSkyscraper);
            CreateStreetlamp("Galaxy_Lamp_4", galaxyObj.transform, new Vector3(8.5f, 0f, 470f), volumetricLighting, matSkyscraper);

            // Traffic Signals at Galaxy City intersections
            CreateTrafficSignal("TrafficSignal_Galaxy_1", galaxyObj.transform, new Vector3(0f, 0f, 370f), 0f);
            CreateTrafficSignal("TrafficSignal_Galaxy_2", galaxyObj.transform, new Vector3(0f, 0f, 450f), 6f);

            // Robin Mafia Boss Mansion & Dropoff
            CreateBox("Robin_Mafia_Mansion", galaxyObj.transform, new Vector3(32f, 8f, 470f), new Vector3(20f, 16f, 20f), matRobinHQ);
            CreateBox("Robin_Mansion_Roof", galaxyObj.transform, new Vector3(32f, 17f, 470f), new Vector3(21f, 2f, 21f), matRoof);
            GameObject dropoffMarker = CreateMarkerSphere("RobinHQ_DropoffPoint", galaxyObj.transform, new Vector3(18f, 1f, 470f), 2.0f, matRobinHQ);
            robinDropoff = dropoffMarker.transform;

            // Galaxy City Jail Building + Spawn + Release
            CreateBox("GalaxyCity_Jail_Building", galaxyObj.transform, new Vector3(-42f, 6f, 470f), new Vector3(22f, 12f, 22f), matJail);
            jailSpawn = CreateEmptyMarker("GalaxyJail_SpawnPoint", galaxyObj.transform, new Vector3(-42f, 1f, 470f)).transform;
            jailRelease = CreateEmptyMarker("GalaxyJail_ReleasePoint", galaxyObj.transform, new Vector3(-24f, 1f, 460f)).transform;

            // Helicopter Rescue Dropoff & Helicopter Visual
            rescueDropoff = CreateEmptyMarker("RobinRescue_DropoffPoint", galaxyObj.transform, new Vector3(-18f, 1f, 355f)).transform;
            GameObject heliObj = CreateBox("RobinRescue_Helicopter", galaxyObj.transform, new Vector3(0f, 15f, 355f), new Vector3(3f, 2f, 7f), matRobinHQ);
            heliObj.SetActive(false);
            rescueHeli = heliObj.transform;

            // Multi-part Vehicles (Mafia SUV, Police Cruiser, NPC Sedan) + TrafficAI in Galaxy City
            CreateDrivableCar("Car_Galaxy_MafiaSUV", galaxyObj.transform, new Vector3(-10f, 0.8f, 335f), Quaternion.identity, matCarMafia, false, VehicleVisualStyle.MafiaSUV, volumetricLighting);
            CreateDrivableCar("Car_Galaxy_PoliceCruiser", galaxyObj.transform, new Vector3(13f, 0.8f, 395f), Quaternion.Euler(0, 180, 0), matPolice, false, VehicleVisualStyle.PoliceCruiser, volumetricLighting);
            CreateDrivableCar("Car_Galaxy_NPC_Traffic", galaxyObj.transform, new Vector3(3.5f, 0.8f, 410f), Quaternion.identity, matCarTaxi, true, VehicleVisualStyle.Sedan, volumetricLighting,
                new List<Vector3> { new Vector3(3.5f, 0.8f, 330f), new Vector3(3.5f, 0.8f, 510f), new Vector3(-3.5f, 0.8f, 510f), new Vector3(-3.5f, 0.8f, 330f) });

            CreatePoliceUnit("Police_Galaxy_1", galaxyObj.transform, new Vector3(-16f, 1f, 380f), matPolice);
            CreatePoliceUnit("Police_Galaxy_2", galaxyObj.transform, new Vector3(16f, 1f, 435f), matPolice);
            CreatePoliceUnit("Police_Galaxy_3", galaxyObj.transform, new Vector3(-14f, 1f, 480f), matPolice);

            // Sidewalk NPC Pedestrians in Galaxy City
            CreatePedestrian("Ped_Galaxy_1", galaxyObj.transform, new Vector3(-9.5f, 1f, 355f), new List<Vector3> { new Vector3(-9.5f, 1f, 330f), new Vector3(-9.5f, 1f, 490f) });
            CreatePedestrian("Ped_Galaxy_2", galaxyObj.transform, new Vector3(9.5f, 1f, 420f), new List<Vector3> { new Vector3(9.5f, 1f, 340f), new Vector3(9.5f, 1f, 500f) });
            CreatePedestrian("Ped_Galaxy_3", galaxyObj.transform, new Vector3(25f, 1f, 378f), new List<Vector3> { new Vector3(-40f, 1f, 378f), new Vector3(40f, 1f, 378f) });

            // =========================================================================
            // 4. TOLL BORDER GATES (Between SmallTown <-> MidTier <-> GalaxyCity)
            //    Northbound on right lane (x = +3.5f), Southbound on left lane (x = -3.5f)
            // =========================================================================
            GameObject gatesRoot = new GameObject("TollBorderGates");
            gatesRoot.transform.SetParent(worldRoot.transform);
            CreateTollBorderGate("Gate_SmallTown_To_MidTier", gatesRoot.transform, new Vector3(3.5f, 0f, 88f), CityId.SmallTown, CityId.MidTierCity, 25, matGate, matBarrier);
            CreateTollBorderGate("Gate_MidTier_To_SmallTown", gatesRoot.transform, new Vector3(-3.5f, 0f, 102f), CityId.MidTierCity, CityId.SmallTown, 25, matGate, matBarrier);
            CreateTollBorderGate("Gate_MidTier_To_GalaxyCity", gatesRoot.transform, new Vector3(3.5f, 0f, 298f), CityId.MidTierCity, CityId.GalaxyCity, 100, matGate, matBarrier);
            CreateTollBorderGate("Gate_GalaxyCity_To_MidTier", gatesRoot.transform, new Vector3(-3.5f, 0f, 312f), CityId.GalaxyCity, CityId.MidTierCity, 50, matGate, matBarrier);

            // =========================================================================
            // 5. RIVER CANAL & 3D BRIDGE (Water Shader + Planar Reflections + IBL Probe)
            // =========================================================================
            CreateRiverCanalAndBridge(worldRoot.transform, matRoad, matMidBuilding, matSidewalk, matGuardrail);
            CreateSceneEnvironmentProbe(worldRoot.transform, proceduralSky);

            // Wire CityManager regions
            SetSerializedObjectList(cityManager, "regions", new UnityEngine.Object[] { smallRegion, midRegion, galaxyRegion });
        }

        private static void CreateRiverCanalAndBridge(
            Transform parent,
            Material roadMat,
            Material concreteMat,
            Material sidewalkMat,
            Material guardrailMat)
        {
            const float canalZ = 282f;
            const float waterY = -0.65f;

            GameObject canalRoot = new GameObject("RiverCanal_And_Bridge");
            canalRoot.transform.SetParent(parent);

            // Concrete Canal Retaining Walls (North & South banks)
            CreateBox("CanalWall_South", canalRoot.transform, new Vector3(0f, -0.4f, canalZ - 11.5f), new Vector3(300f, 2.2f, 1.2f), concreteMat);
            CreateBox("CanalWall_North", canalRoot.transform, new Vector3(0f, -0.4f, canalZ + 11.5f), new Vector3(300f, 2.2f, 1.2f), concreteMat);

            // Water Surface Plane (300m wide x 22m deep) with Hurricane/Water shader + WaterShaderController + PlanarReflectionController
            GameObject waterObj = GameObject.CreatePrimitive(PrimitiveType.Plane);
            waterObj.name = "HurricaneRiverWater";
            waterObj.transform.SetParent(canalRoot.transform);
            waterObj.transform.position = new Vector3(0f, waterY, canalZ);
            waterObj.transform.localScale = new Vector3(30f, 1f, 2.2f);
            if (waterObj.TryGetComponent<Collider>(out var waterCol))
            {
                UnityEngine.Object.DestroyImmediate(waterCol);
            }

            Material waterMat = GetOrCreateWaterMaterial("Mat_HurricaneWater");
            Renderer waterRenderer = waterObj.GetComponent<Renderer>();
            if (waterRenderer != null && waterMat != null)
            {
                waterRenderer.sharedMaterial = waterMat;
            }

            WaterShaderController waterCtrl = waterObj.AddComponent<WaterShaderController>();
            SetSerializedObjectRef(waterCtrl, "waterMaterialOverride", waterMat);
            waterCtrl.InitializeWater();

            PlanarReflectionController planarCtrl = waterObj.AddComponent<PlanarReflectionController>();
            SetSerializedObjectFloat(planarCtrl, "waterPlaneY", waterY);
            SetSerializedObjectBool(planarCtrl, "useTransformY", true);

            // 3D Arched Highway Bridge over the Canal
            CreateBox("Bridge_Deck", canalRoot.transform, new Vector3(0f, 0.75f, canalZ), new Vector3(16f, 0.55f, 26f), roadMat);
            CreateBox("Bridge_Pier_W", canalRoot.transform, new Vector3(-7.2f, -0.5f, canalZ), new Vector3(1.6f, 3.0f, 24f), concreteMat);
            CreateBox("Bridge_Pier_E", canalRoot.transform, new Vector3(7.2f, -0.5f, canalZ), new Vector3(1.6f, 3.0f, 24f), concreteMat);
            CreateBox("Bridge_Railing_W", canalRoot.transform, new Vector3(-7.7f, 1.45f, canalZ), new Vector3(0.35f, 0.9f, 26f), guardrailMat);
            CreateBox("Bridge_Railing_E", canalRoot.transform, new Vector3(7.7f, 1.45f, canalZ), new Vector3(0.35f, 0.9f, 26f), guardrailMat);
            CreateBox("Bridge_Pylon_W", canalRoot.transform, new Vector3(-7.8f, 6.5f, canalZ), new Vector3(1.1f, 12f, 1.1f), sidewalkMat);
            CreateBox("Bridge_Pylon_E", canalRoot.transform, new Vector3(7.8f, 6.5f, canalZ), new Vector3(1.1f, 12f, 1.1f), sidewalkMat);
        }

        private static void CreateSceneEnvironmentProbe(Transform parent, ProceduralHDRISky proceduralSky)
        {
            GameObject probeObj = new GameObject("HurricaneEnvironmentProbe");
            probeObj.transform.SetParent(parent);
            probeObj.transform.position = new Vector3(0f, 14f, 250f);

            ReflectionProbe probe = probeObj.AddComponent<ReflectionProbe>();
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
            probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = UnityEngine.Rendering.ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            probe.size = new Vector3(450f, 120f, 750f);
            probe.resolution = 256;
            probe.intensity = 1.15f;

            if (proceduralSky != null)
            {
                SetSerializedObjectRef(proceduralSky, "reflectionProbe", probe);
                proceduralSky.RefreshEnvironmentMap();
            }
        }

        private static Material GetOrCreateWaterMaterial(string matName)
        {
            if (!Directory.Exists(MaterialsFolder))
            {
                Directory.CreateDirectory(MaterialsFolder);
            }

            string path = $"{MaterialsFolder}/{matName}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Hurricane/Water") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static CityRegion CreateCityRegionVolume(GameObject parent, CityId cityId, Vector3 center, Vector3 size)
        {
            GameObject vol = new GameObject($"Volume_{cityId}");
            vol.transform.SetParent(parent.transform);
            vol.transform.position = center;
            BoxCollider box = vol.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;

            CityRegion region = vol.AddComponent<CityRegion>();
            region.ApplyDefaultsForCity(cityId);
            SetSerializedObjectRef(region, "regionCollider", box);
            return region;
        }

        private static void CreateTollBorderGate(
            string name,
            Transform parent,
            Vector3 position,
            CityId fromCity,
            CityId toCity,
            int tollFee,
            Material gateMat,
            Material barrierMat)
        {
            GameObject gateObj = new GameObject(name);
            gateObj.transform.SetParent(parent);
            gateObj.transform.position = position;

            // Left & Right Pillars (6.5m single-lane width)
            CreateBox("LeftPillar", gateObj.transform, position + new Vector3(-3.35f, 2.5f, 0f), new Vector3(0.8f, 5f, 1.5f), gateMat);
            CreateBox("RightPillar", gateObj.transform, position + new Vector3(3.35f, 2.5f, 0f), new Vector3(0.8f, 5f, 1.5f), gateMat);
            CreateBox("TopArch", gateObj.transform, position + new Vector3(0f, 5.2f, 0f), new Vector3(7.5f, 1f, 1.5f), gateMat);

            // Rotating Barrier Arm
            GameObject pivot = new GameObject("BarrierPivot");
            pivot.transform.SetParent(gateObj.transform);
            pivot.transform.position = position + new Vector3(-3.1f, 1.3f, 0f);
            GameObject arm = CreateBox("BarrierArm", pivot.transform, position + new Vector3(0f, 1.3f, 0f), new Vector3(6.2f, 0.25f, 0.25f), barrierMat);

            // Solid Blocker Collider
            GameObject blockerObj = new GameObject("PhysicalBlocker");
            blockerObj.transform.SetParent(gateObj.transform);
            blockerObj.transform.position = position + new Vector3(0f, 1.5f, 0f);
            BoxCollider blocker = blockerObj.AddComponent<BoxCollider>();
            blocker.isTrigger = false;
            blocker.size = new Vector3(6.5f, 3f, 0.5f);

            // Approach Trigger Collider
            BoxCollider trigger = gateObj.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 1.5f, 0f);
            trigger.size = new Vector3(6.5f, 4f, 6f);

            TollBorderGate gate = gateObj.AddComponent<TollBorderGate>();
            SetSerializedObjectInt(gate, "fromCity", (int)fromCity);
            SetSerializedObjectInt(gate, "destinationCity", (int)toCity);
            SetSerializedObjectInt(gate, "tollTaxAmount", tollFee);
            SetSerializedObjectRef(gate, "barrierArm", pivot.transform);
            SetSerializedObjectRef(gate, "physicalBlockerCollider", blocker);
            SetSerializedObjectRef(gate, "approachTriggerCollider", trigger);
        }

        private static void CreateTrafficSignal(string name, Transform parent, Vector3 position, float cycleOffset)
        {
            GameObject sigObj = new GameObject(name);
            sigObj.transform.SetParent(parent);
            sigObj.transform.position = position;

            Material poleMat = GetOrCreateMaterial("Mat_SignalPole", new Color(0.2f, 0.2f, 0.22f));
            Material redMat = GetOrCreateMaterial("Mat_SignalRed", Color.red);
            Material yellowMat = GetOrCreateMaterial("Mat_SignalYellow", Color.yellow);
            Material greenMat = GetOrCreateMaterial("Mat_SignalGreen", Color.green);

            CreateBox("Pole", sigObj.transform, position + new Vector3(7.5f, 3f, 0f), new Vector3(0.35f, 6f, 0.35f), poleMat);
            GameObject red = CreateMarkerSphere("RedLight", sigObj.transform, position + new Vector3(7.5f, 5.5f, 0f), 0.55f, redMat);
            GameObject yellow = CreateMarkerSphere("YellowLight", sigObj.transform, position + new Vector3(7.5f, 4.7f, 0f), 0.55f, yellowMat);
            GameObject green = CreateMarkerSphere("GreenLight", sigObj.transform, position + new Vector3(7.5f, 3.9f, 0f), 0.55f, greenMat);

            GameObject lightObj = new GameObject("SignalPointLight");
            lightObj.transform.SetParent(sigObj.transform);
            lightObj.transform.position = position + new Vector3(7.5f, 4.7f, 0f);
            Light ptLight = lightObj.AddComponent<Light>();
            ptLight.type = LightType.Point;
            ptLight.range = 12f;
            ptLight.intensity = 2f;

            BoxCollider trigger = sigObj.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 1.5f, 0f);
            trigger.size = new Vector3(14f, 3.5f, 6f);

            TrafficSignal signal = sigObj.AddComponent<TrafficSignal>();
            SetSerializedObjectFloat(signal, "initialCycleOffset", cycleOffset);
            SetSerializedObjectRef(signal, "redLightObject", red);
            SetSerializedObjectRef(signal, "yellowLightObject", yellow);
            SetSerializedObjectRef(signal, "greenLightObject", green);
            SetSerializedObjectRef(signal, "signalPointLight", ptLight);
        }

        private static VehicleController CreateDrivableCar(
            string name,
            Transform parent,
            Vector3 position,
            Quaternion rotation,
            Material bodyMat,
            bool withNpcDriver,
            VehicleVisualStyle style = VehicleVisualStyle.Sedan,
            VolumetricLightingController volumetricLighting = null,
            List<Vector3> trafficWaypoints = null)
        {
            GameObject car = new GameObject(name);
            car.transform.SetParent(parent);
            car.transform.SetPositionAndRotation(position, rotation);
            car.tag = "Vehicle";

            Rigidbody rb = car.AddComponent<Rigidbody>();
            rb.mass = style == VehicleVisualStyle.MafiaSUV ? 1650f : 1200f;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 1.5f;

            BoxCollider bodyCol = car.AddComponent<BoxCollider>();
            bodyCol.center = new Vector3(0f, 0.65f, 0f);
            bodyCol.size = new Vector3(2.0f, 1.1f, 4.2f);

            Material glassMat = GetOrCreateMaterial("Mat_CarGlass", new Color(0.12f, 0.18f, 0.24f));
            Material tireMat = GetOrCreateMaterial("Mat_CarTire", new Color(0.08f, 0.08f, 0.09f));
            Material headLightMat = GetOrCreateEmissiveMaterial("Mat_HeadlightGlow", new Color(1f, 0.96f, 0.8f), 2.2f);
            Material tailLightMat = GetOrCreateEmissiveMaterial("Mat_TaillightGlow", new Color(1f, 0.12f, 0.12f), 2.0f);

            // Multi-part Chassis + Cabin + Windshield
            GameObject chassisRoot = new GameObject("ChassisRoot");
            chassisRoot.transform.SetParent(car.transform, false);

            float chassisHeight = style == VehicleVisualStyle.MafiaSUV ? 0.8f : (style == VehicleVisualStyle.SportsCar ? 0.52f : 0.62f);
            float cabinHeight = style == VehicleVisualStyle.MafiaSUV ? 0.78f : (style == VehicleVisualStyle.SportsCar ? 0.48f : 0.58f);
            float cabinLength = style == VehicleVisualStyle.MafiaSUV ? 2.7f : 2.0f;

            CreateBox("Chassis", chassisRoot.transform, position + rotation * new Vector3(0f, 0.52f, 0f), new Vector3(1.92f, chassisHeight, 4.15f), bodyMat).transform.rotation = rotation;
            CreateBox("Cabin", chassisRoot.transform, position + rotation * new Vector3(0f, 0.52f + chassisHeight * 0.5f + cabinHeight * 0.5f, -0.15f), new Vector3(1.62f, cabinHeight, cabinLength), bodyMat).transform.rotation = rotation;
            CreateBox("Windshield", chassisRoot.transform, position + rotation * new Vector3(0f, 0.52f + chassisHeight * 0.5f + cabinHeight * 0.48f, cabinLength * 0.5f - 0.12f), new Vector3(1.5f, cabinHeight * 0.75f, 0.12f), glassMat).transform.rotation = rotation;

            // Emissive Headlights & Taillights
            CreateBox("HeadlightLens_L", chassisRoot.transform, position + rotation * new Vector3(-0.68f, 0.56f, 2.08f), new Vector3(0.32f, 0.16f, 0.08f), headLightMat).transform.rotation = rotation;
            CreateBox("HeadlightLens_R", chassisRoot.transform, position + rotation * new Vector3(0.68f, 0.56f, 2.08f), new Vector3(0.32f, 0.16f, 0.08f), headLightMat).transform.rotation = rotation;
            CreateBox("TaillightLens_L", chassisRoot.transform, position + rotation * new Vector3(-0.68f, 0.56f, -2.08f), new Vector3(0.36f, 0.16f, 0.08f), tailLightMat).transform.rotation = rotation;
            CreateBox("TaillightLens_R", chassisRoot.transform, position + rotation * new Vector3(0.68f, 0.56f, -2.08f), new Vector3(0.36f, 0.16f, 0.08f), tailLightMat).transform.rotation = rotation;

            // Police Cruiser Lightbar
            if (style == VehicleVisualStyle.PoliceCruiser)
            {
                Material blueBar = GetOrCreateEmissiveMaterial("Mat_PoliceBlue", new Color(0.15f, 0.45f, 1f), 2.5f);
                Material redBar = GetOrCreateEmissiveMaterial("Mat_PoliceRed", new Color(1f, 0.15f, 0.15f), 2.5f);
                float roofY = 0.52f + chassisHeight * 0.5f + cabinHeight + 0.12f;
                CreateBox("Lightbar_Blue", chassisRoot.transform, position + rotation * new Vector3(-0.35f, roofY, -0.15f), new Vector3(0.6f, 0.18f, 0.35f), blueBar).transform.rotation = rotation;
                CreateBox("Lightbar_Red", chassisRoot.transform, position + rotation * new Vector3(0.35f, roofY, -0.15f), new Vector3(0.6f, 0.18f, 0.35f), redBar).transform.rotation = rotation;
            }

            // 4 Separate Wheel Meshes wired to VehicleController
            Transform flWheel = CreateCarWheel("Wheel_FL", car.transform, position + rotation * new Vector3(-0.92f, 0.36f, 1.35f), rotation, tireMat);
            Transform frWheel = CreateCarWheel("Wheel_FR", car.transform, position + rotation * new Vector3(0.92f, 0.36f, 1.35f), rotation, tireMat);
            Transform rlWheel = CreateCarWheel("Wheel_RL", car.transform, position + rotation * new Vector3(-0.92f, 0.36f, -1.35f), rotation, tireMat);
            Transform rrWheel = CreateCarWheel("Wheel_RR", car.transform, position + rotation * new Vector3(0.92f, 0.36f, -1.35f), rotation, tireMat);

            Transform seat = CreateEmptyMarker("DriverSeat", car.transform, position + rotation * new Vector3(-0.4f, 0.9f, 0.1f)).transform;
            Transform leftExit = CreateEmptyMarker("LeftExit", car.transform, position + rotation * new Vector3(-2.1f, 0.5f, 0f)).transform;
            Transform rightExit = CreateEmptyMarker("RightExit", car.transform, position + rotation * new Vector3(2.1f, 0.5f, 0f)).transform;

            VehicleController vc = car.AddComponent<VehicleController>();
            SetSerializedObjectBool(vc, "isPoliceVehicle", style == VehicleVisualStyle.PoliceCruiser);
            SetSerializedObjectRef(vc, "frontLeftMesh", flWheel);
            SetSerializedObjectRef(vc, "frontRightMesh", frWheel);
            SetSerializedObjectRef(vc, "rearLeftMesh", rlWheel);
            SetSerializedObjectRef(vc, "rearRightMesh", rrWheel);
            SetSerializedObjectRef(vc, "driverSeatPoint", seat);
            SetSerializedObjectRef(vc, "leftExitPoint", leftExit);
            SetSerializedObjectRef(vc, "rightExitPoint", rightExit);
            SetSerializedObjectRef(vc, "chassisVisualRoot", chassisRoot.transform);

            if (volumetricLighting != null)
            {
                Transform leftHeadlight = CreateEmptyMarker("Headlight_L", car.transform, position + rotation * new Vector3(-0.65f, 0.6f, 2.05f)).transform;
                Transform rightHeadlight = CreateEmptyMarker("Headlight_R", car.transform, position + rotation * new Vector3(0.65f, 0.6f, 2.05f)).transform;
                leftHeadlight.rotation = rotation;
                rightHeadlight.rotation = rotation;
                GameObject beamL = volumetricLighting.RegisterHeadlight(leftHeadlight, range: 12f, radius: 2.4f);
                GameObject beamR = volumetricLighting.RegisterHeadlight(rightHeadlight, range: 12f, radius: 2.4f);
                SetSerializedObjectArray(vc, "headlights", new UnityEngine.Object[] { beamL, beamR });
            }

            if (withNpcDriver)
            {
                GameObject npc = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                npc.name = $"{name}_NpcDriver";
                npc.transform.SetParent(car.transform);
                npc.transform.localPosition = new Vector3(-0.4f, 0.9f, 0.1f);
                npc.transform.localScale = new Vector3(0.5f, 0.7f, 0.5f);
                if (npc.TryGetComponent<Collider>(out var npcCol)) UnityEngine.Object.DestroyImmediate(npcCol);
                SetSerializedObjectRef(vc, "initialNpcDriver", npc);

                if (trafficWaypoints != null && trafficWaypoints.Count >= 2)
                {
                    TrafficVehicleAI trafficAi = car.AddComponent<TrafficVehicleAI>();
                    trafficAi.SetWaypoints(trafficWaypoints, loop: true);
                }
            }

            return vc;
        }

        private static Transform CreateCarWheel(string name, Transform parent, Vector3 worldPos, Quaternion carRot, Material tireMat)
        {
            GameObject wheelPivot = new GameObject(name);
            wheelPivot.transform.SetParent(parent);
            wheelPivot.transform.SetPositionAndRotation(worldPos, carRot);

            GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cyl.name = "TireMesh";
            cyl.transform.SetParent(wheelPivot.transform, false);
            cyl.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            cyl.transform.localScale = new Vector3(0.72f, 0.16f, 0.72f);
            if (cyl.TryGetComponent<Collider>(out var col)) UnityEngine.Object.DestroyImmediate(col);
            Renderer r = cyl.GetComponent<Renderer>();
            if (r != null && tireMat != null) r.sharedMaterial = tireMat;
            return wheelPivot.transform;
        }

        private static void CreateRoadSegmentWithMarkings(
            string name,
            Transform parent,
            Vector3 centerPos,
            float width,
            float length,
            bool isNorthSouth,
            Material roadMat,
            Material sidewalkMat,
            Material laneLineMat,
            Material guardrailMat)
        {
            GameObject roadGroup = new GameObject(name);
            roadGroup.transform.SetParent(parent);

            Vector3 roadScale = isNorthSouth ? new Vector3(width, 0.1f, length) : new Vector3(length, 0.1f, width);
            CreateBox($"{name}_Asphalt", roadGroup.transform, centerPos, roadScale, roadMat);

            // Sidewalks / Curbs on both sides
            float sidewalkWidth = 2.4f;
            float offset = width * 0.5f + sidewalkWidth * 0.5f;
            Vector3 swScale = isNorthSouth ? new Vector3(sidewalkWidth, 0.22f, length) : new Vector3(length, 0.22f, sidewalkWidth);
            Vector3 swOffset = isNorthSouth ? new Vector3(offset, 0.06f, 0f) : new Vector3(0f, 0.06f, offset);
            CreateBox($"{name}_Sidewalk_A", roadGroup.transform, centerPos - swOffset, swScale, sidewalkMat);
            CreateBox($"{name}_Sidewalk_B", roadGroup.transform, centerPos + swOffset, swScale, sidewalkMat);

            // Dashed center lane lines
            float dashSpacing = 10f;
            int dashCount = Mathf.FloorToInt(length / dashSpacing);
            float start = -length * 0.5f + dashSpacing * 0.5f;
            for (int i = 0; i < dashCount; i++)
            {
                float d = start + i * dashSpacing;
                Vector3 dashPos = centerPos + (isNorthSouth ? new Vector3(0f, 0.07f, d) : new Vector3(d, 0.07f, 0f));
                Vector3 dashScale = isNorthSouth ? new Vector3(0.25f, 0.03f, 4.5f) : new Vector3(4.5f, 0.03f, 0.25f);
                CreateBox($"Dash_{i}", roadGroup.transform, dashPos, dashScale, laneLineMat);
            }

            // Optional Highway Guardrails
            if (guardrailMat != null && isNorthSouth)
            {
                float railOffset = width * 0.5f + 0.35f;
                CreateBox($"{name}_Guardrail_L", roadGroup.transform, centerPos + new Vector3(-railOffset, 0.55f, 0f), new Vector3(0.2f, 0.6f, length), guardrailMat);
                CreateBox($"{name}_Guardrail_R", roadGroup.transform, centerPos + new Vector3(railOffset, 0.55f, 0f), new Vector3(0.2f, 0.6f, length), guardrailMat);
            }
        }

        private static void CreateCrosswalk(string name, Transform parent, Vector3 centerPos, float roadWidth, Material stripeMat)
        {
            GameObject cw = new GameObject(name);
            cw.transform.SetParent(parent);
            int stripes = 6;
            float spacing = roadWidth / (stripes + 1);
            for (int i = 0; i < stripes; i++)
            {
                float x = -roadWidth * 0.5f + spacing * (i + 1);
                CreateBox($"Stripe_{i}", cw.transform, centerPos + new Vector3(x, 0.04f, 0f), new Vector3(0.8f, 0.03f, 3.2f), stripeMat);
            }
        }

        private static SafehouseProperty CreateDetailedSafehouse(
            string name,
            Transform parent,
            Vector3 worldPos,
            string propertyId,
            string propertyName,
            CityId cityId,
            int purchasePrice,
            bool isStarterHome,
            Material wallMat,
            Material roofMat,
            Material windowMat)
        {
            GameObject house = new GameObject(name);
            house.transform.SetParent(parent);
            house.transform.position = worldPos;

            // Main house walls, roof, porch, door, glowing window, garage bay
            CreateBox("MainWalls", house.transform, worldPos + new Vector3(0f, 3f, 0f), new Vector3(10f, 6f, 9f), wallMat);
            CreateBox("Roof", house.transform, worldPos + new Vector3(0f, 6.5f, 0f), new Vector3(11.2f, 1.0f, 10.2f), roofMat);
            CreateBox("Porch", house.transform, worldPos + new Vector3(0f, 0.25f, 5.5f), new Vector3(5f, 0.5f, 2.5f), wallMat);
            CreateBox("FrontDoor", house.transform, worldPos + new Vector3(0f, 1.75f, 4.55f), new Vector3(1.6f, 3.0f, 0.2f), roofMat);
            CreateBox("GlowingWindow_L", house.transform, worldPos + new Vector3(-2.8f, 3.2f, 4.55f), new Vector3(1.8f, 1.4f, 0.15f), windowMat);
            CreateBox("GlowingWindow_R", house.transform, worldPos + new Vector3(2.8f, 3.2f, 4.55f), new Vector3(1.8f, 1.4f, 0.15f), windowMat);
            CreateBox("GarageBay", house.transform, worldPos + new Vector3(8.5f, 2.25f, 0f), new Vector3(6.5f, 4.5f, 8f), wallMat);

            Transform spawnPt = CreateEmptyMarker("SpawnPoint", house.transform, worldPos + new Vector3(0f, 1f, 6.8f)).transform;
            Transform garagePt = CreateEmptyMarker("GarageSpawnPoint", house.transform, worldPos + new Vector3(8.5f, 1f, 7.5f)).transform;

            BoxCollider zone = house.AddComponent<BoxCollider>();
            zone.isTrigger = true;
            zone.center = new Vector3(0f, 2f, 6.5f);
            zone.size = new Vector3(10f, 4f, 6f);

            SafehouseProperty prop = house.AddComponent<SafehouseProperty>();
            SetSerializedObjectString(prop, "propertyId", propertyId);
            SetSerializedObjectString(prop, "propertyName", propertyName);
            SetSerializedObjectInt(prop, "cityId", (int)cityId);
            SetSerializedObjectInt(prop, "purchasePrice", purchasePrice);
            SetSerializedObjectBool(prop, "isStarterHome", isStarterHome);
            SetSerializedObjectRef(prop, "spawnPoint", spawnPt);
            SetSerializedObjectRef(prop, "garageSpawnPoint", garagePt);
            SetSerializedObjectRef(prop, "zoneCollider", zone);
            return prop;
        }

        private static NPCPedestrian CreatePedestrian(string name, Transform parent, Vector3 worldPos, List<Vector3> waypoints)
        {
            GameObject pedObj = new GameObject(name);
            pedObj.transform.SetParent(parent);
            pedObj.transform.position = worldPos;
            NPCPedestrian ped = pedObj.AddComponent<NPCPedestrian>();
            if (waypoints != null && waypoints.Count > 0)
            {
                ped.SetWaypoints(waypoints);
            }
            return ped;
        }

        private static Material GetOrCreateEmissiveMaterial(string matName, Color emissionColor, float intensity)
        {
            Material mat = GetOrCreateMaterial(matName, emissionColor);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emissionColor * intensity);
            return mat;
        }

        private static Terrain CreateDeformableWorldTerrain(Transform parent, ProceduralPBRGenerator proceduralPbr)
        {
            if (!Directory.Exists(MaterialsFolder))
            {
                Directory.CreateDirectory(MaterialsFolder);
            }

            string terrainDataPath = $"{MaterialsFolder}/HurricaneWorldTerrainData.asset";
            TerrainData terrainData = AssetDatabase.LoadAssetAtPath<TerrainData>(terrainDataPath);
            if (terrainData == null)
            {
                terrainData = new TerrainData();
                AssetDatabase.CreateAsset(terrainData, terrainDataPath);
            }

            terrainData.heightmapResolution = 257;
            terrainData.alphamapResolution = 256;
            terrainData.size = new Vector3(300f, 60f, 700f);

            int res = terrainData.heightmapResolution;
            float[,] flatHeights = new float[res, res];
            terrainData.SetHeights(0, 0, flatHeights);

            // Create 2 TerrainLayers (Dirt/Grass base + Scorched/Asphalt layer) so crater scorch painting works
            TerrainLayer baseLayer = CreateOrLoadTerrainLayer("HurricaneBaseLayer", new Color(0.38f, 0.35f, 0.28f));
            TerrainLayer scorchLayer = CreateOrLoadTerrainLayer("HurricaneScorchLayer", new Color(0.14f, 0.13f, 0.12f));
            terrainData.terrainLayers = new[] { baseLayer, scorchLayer };

            GameObject terrainObj = Terrain.CreateTerrainGameObject(terrainData);
            terrainObj.name = "HurricaneDeformableTerrain";
            terrainObj.transform.SetParent(parent);
            terrainObj.transform.position = new Vector3(-150f, -0.05f, -120f);

            return terrainObj.GetComponent<Terrain>();
        }

        private static TerrainLayer CreateOrLoadTerrainLayer(string layerName, Color tintColor)
        {
            string layerPath = $"{MaterialsFolder}/{layerName}.terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            if (layer != null) return layer;

            Texture2D tex = CreateSolidTexture(tintColor);
            tex.name = $"{layerName}_Tex";
            layer = new TerrainLayer
            {
                tileSize = new Vector2(15f, 15f),
                diffuseTexture = tex
            };
            AssetDatabase.CreateAsset(layer, layerPath);
            AssetDatabase.AddObjectToAsset(tex, layer);
            return layer;
        }

        private static Texture2D CreateSolidTexture(Color color)
        {
            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = color;
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static void CreateStreetlamp(
            string name,
            Transform parent,
            Vector3 worldPos,
            VolumetricLightingController volumetricLighting,
            Material poleMat)
        {
            GameObject lamp = new GameObject(name);
            lamp.transform.SetParent(parent);
            lamp.transform.position = worldPos;

            CreateBox("Pole", lamp.transform, worldPos + new Vector3(0f, 3.5f, 0f), new Vector3(0.25f, 7f, 0.25f), poleMat);
            if (volumetricLighting != null)
            {
                Transform lampHead = CreateEmptyMarker("LampHead", lamp.transform, worldPos + new Vector3(0f, 6.8f, 0f)).transform;
                volumetricLighting.RegisterStreetlamp(lampHead, color: new Color(1f, 0.85f, 0.55f), height: 9f, radius: 3.2f);
            }
        }

        private static Light EnsureDirectionalSunLight()
        {
            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            foreach (Light l in lights)
            {
                if (l != null && l.type == LightType.Directional) return l;
            }

            GameObject sunObj = new GameObject("Directional Light");
            Light sun = sunObj.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.4f;
            sunObj.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            return sun;
        }

        private static PoliceAI CreatePoliceUnit(string name, Transform parent, Vector3 position, Material policeMat)
        {
            GameObject cop = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            cop.name = name;
            cop.transform.SetParent(parent);
            cop.transform.position = position;
            Renderer r = cop.GetComponent<Renderer>();
            if (r != null && policeMat != null) r.sharedMaterial = policeMat;

            // Remove primitive CapsuleCollider so CharacterController handles collision cleanly
            if (cop.TryGetComponent<Collider>(out var primCol)) UnityEngine.Object.DestroyImmediate(primCol);
            CharacterController cc = cop.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 0f, 0f);
            cc.height = 2f;
            cc.radius = 0.4f;

            PoliceAI ai = cop.AddComponent<PoliceAI>();
            return ai;
        }

        #endregion

        #region Player & Camera

        private static PlayerController BuildPlayer(GameObject parent)
        {
            GameObject player = new GameObject("Player");
            player.transform.SetParent(parent.transform);
            player.transform.position = new Vector3(0f, 1f, -12f);
            player.tag = "Player";

            CharacterController cc = player.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 1f, 0f);
            cc.height = 2f;
            cc.radius = 0.4f;

            Animator anim = null;
            Transform rightHandMount = null;
            GameObject adamFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AdamPlayer/Ch08_nonPBR.fbx");
            if (adamFbx != null)
            {
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(adamFbx, player.transform);
                model.name = "AdamModel";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                anim = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
                RuntimeAnimatorController animCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/AdamPlayer/PlayerAnimator.controller");
                if (animCtrl != null) anim.runtimeAnimatorController = animCtrl;

                foreach (Transform child in model.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name.IndexOf("RightHand", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        rightHandMount = child;
                        break;
                    }
                }
            }
            else
            {
                GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                capsule.name = "PlayerVisual";
                capsule.transform.SetParent(player.transform);
                capsule.transform.localPosition = new Vector3(0f, 1f, 0f);
                if (capsule.TryGetComponent<Collider>(out var col)) UnityEngine.Object.DestroyImmediate(col);
            }

            if (rightHandMount == null)
            {
                GameObject mountObj = new GameObject("WeaponHandMount");
                mountObj.transform.SetParent(player.transform, false);
                mountObj.transform.localPosition = new Vector3(0.32f, 1.25f, 0.35f);
                rightHandMount = mountObj.transform;
            }

            HealthSystem health = player.AddComponent<HealthSystem>();
            WeaponInventory weapons = player.AddComponent<WeaponInventory>();
            WeaponVisuals weaponVisuals = player.AddComponent<WeaponVisuals>();
            weaponVisuals.SetWeaponMount(rightHandMount);
            PlayerController pc = player.AddComponent<PlayerController>();

            pc.controller = cc;
            pc.animator = anim;
            SetSerializedObjectRef(pc, "weaponInventory", weapons);
            SetSerializedObjectRef(pc, "healthSystem", health);

            return pc;
        }

        private static ThirdPersonCamera BuildOrConfigureCamera(GameObject parent, Transform playerTarget)
        {
            Camera mainCam = Camera.main;
            GameObject camObj;
            if (mainCam != null)
            {
                camObj = mainCam.gameObject;
            }
            else
            {
                camObj = new GameObject("Main Camera");
                camObj.tag = "MainCamera";
                camObj.transform.SetParent(parent.transform);
                mainCam = camObj.AddComponent<Camera>();
                if (camObj.GetComponent<AudioListener>() == null) camObj.AddComponent<AudioListener>();
            }

            camObj.transform.position = playerTarget.position + new Vector3(0f, 3f, -5f);
            ThirdPersonCamera tpc = camObj.GetComponent<ThirdPersonCamera>() ?? camObj.AddComponent<ThirdPersonCamera>();
            SetSerializedObjectRef(tpc, "target", playerTarget);
            return tpc;
        }

        #endregion

        #region HUD & Popups Builder

        private static void BuildCompleteHUD(
            PhoneAndPassportSystem phonePassportSystem,
            ShopController shopController,
            PlayerController playerController,
            ThirdPersonCamera thirdPersonCam,
            WeatherSystem weatherSystem,
            SafehouseManager safehouseManager,
            MinimapAndWorldMap minimapAndWorldMap,
            ProceduralAudioManager audioManager,
            PlatformRuntimeConfig platformConfig,
            out MobileTouchHUD mobileTouchHud,
            out HurricaneHUDController hudController)
        {
            // Preserve LoginManager.mainGamePanel if it exists in the scene
            Transform hudParentTransform = null;
            LoginManager loginMgr = UnityEngine.Object.FindFirstObjectByType<LoginManager>();
            if (loginMgr != null && loginMgr.mainGamePanel != null)
            {
                hudParentTransform = loginMgr.mainGamePanel.transform;
            }
            else
            {
                GameObject canvasObj = new GameObject(StandaloneCanvasName);
                Canvas canvas = canvasObj.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 10;

                CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;

                canvasObj.AddComponent<GraphicRaycaster>();
                hudParentTransform = canvasObj.transform;
            }

            GameObject hudRoot = CreateFullStretchPanel(HudRootName, hudParentTransform, Color.clear, raycastTarget: false);

            // -----------------------------------------------------------------
            // 1. Touch Look Zone (full-screen behind touch buttons)
            // -----------------------------------------------------------------
            GameObject touchHudRoot = CreateFullStretchPanel("TouchHudRoot", hudRoot.transform, Color.clear, raycastTarget: false);
            GameObject touchLookZoneObj = CreateFullStretchPanel("TouchLookZone", touchHudRoot.transform, new Color(0f, 0f, 0f, 0f), raycastTarget: true);
            RectTransform touchLookZone = touchLookZoneObj.GetComponent<RectTransform>();

            // Virtual Move Joystick (Bottom-Left)
            GameObject joyBgObj = CreateUIPanel("MoveJoystick", touchHudRoot.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(180f, 180f), new Vector2(220f, 220f), new Color(1f, 1f, 1f, 0.18f));
            GameObject joyHandleObj = CreateUIPanel("Handle", joyBgObj.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(90f, 90f), new Color(1f, 1f, 1f, 0.55f));
            VirtualJoystick joystick = joyBgObj.AddComponent<VirtualJoystick>();
            SetSerializedObjectRef(joystick, "background", joyBgObj.GetComponent<RectTransform>());
            SetSerializedObjectRef(joystick, "handle", joyHandleObj.GetComponent<RectTransform>());

            // Mobile Action Buttons (Bottom-Right)
            Button fireBtn = CreateUIButton("FireButton", touchHudRoot.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-140f, 140f), new Vector2(130f, 130f), "FIRE", new Color(0.85f, 0.2f, 0.2f, 0.85f));
            Button jumpBtn = CreateUIButton("JumpButton", touchHudRoot.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-290f, 120f), new Vector2(105f, 105f), "JUMP", new Color(0.2f, 0.55f, 0.9f, 0.85f));
            Button sprintBtn = CreateUIButton("SprintButton", touchHudRoot.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-290f, 245f), new Vector2(105f, 90f), "SPRINT", new Color(0.25f, 0.7f, 0.35f, 0.85f));
            Button interactBtn = CreateUIButton("InteractButton", touchHudRoot.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-140f, 290f), new Vector2(120f, 90f), "CAR / E", new Color(0.9f, 0.65f, 0.15f, 0.9f));
            Button weaponPrevBtn = CreateUIButton("WeaponPrevButton", touchHudRoot.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-415f, 120f), new Vector2(90f, 80f), "< WEP", new Color(0.25f, 0.25f, 0.3f, 0.85f));
            Button weaponNextBtn = CreateUIButton("WeaponNextButton", touchHudRoot.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-415f, 215f), new Vector2(90f, 80f), "WEP >", new Color(0.25f, 0.25f, 0.3f, 0.85f));

            mobileTouchHud = touchHudRoot.AddComponent<MobileTouchHUD>();
            InputActionAsset inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
            if (inputAsset != null) SetSerializedObjectRef(mobileTouchHud, "inputActions", inputAsset);
            SetSerializedObjectRef(mobileTouchHud, "touchHudRoot", touchHudRoot);
            SetSerializedObjectRef(mobileTouchHud, "moveJoystick", joystick);
            SetSerializedObjectRef(mobileTouchHud, "touchLookZone", touchLookZone);
            SetSerializedObjectRef(mobileTouchHud, "fireButton", fireBtn);
            SetSerializedObjectRef(mobileTouchHud, "sprintButton", sprintBtn);
            SetSerializedObjectRef(mobileTouchHud, "interactButton", interactBtn);
            SetSerializedObjectRef(mobileTouchHud, "weaponNextButton", weaponNextBtn);
            SetSerializedObjectRef(mobileTouchHud, "weaponPrevButton", weaponPrevBtn);
            SetSerializedObjectRef(mobileTouchHud, "jumpButton", jumpBtn);

            // -----------------------------------------------------------------
            // 2. Top HUD Bar
            // -----------------------------------------------------------------
            GameObject topBar = CreateUIPanel("TopHUDBar", hudRoot.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -55f), new Vector2(0f, 100f), new Color(0.06f, 0.08f, 0.12f, 0.82f));
            TMP_Text cashText = CreateUIText("CashText", topBar.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(130f, 0f), new Vector2(220f, 60f), "$2,000", 30, Color.green, TextAlignmentOptions.Left);
            TMP_Text cityThreatText = CreateUIText("CityThreatText", topBar.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(430f, 16f), new Vector2(360f, 40f), "Gavn (Small Town) | LOW THREAT", 22, Color.white, TextAlignmentOptions.Left);
            TMP_Text weaponText = CreateUIText("ActiveWeaponText", topBar.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(430f, -20f), new Vector2(360f, 36f), "Pistol [INF]", 20, new Color(0.85f, 0.9f, 1f), TextAlignmentOptions.Left);

            // 5 Wanted Star Icons
            Image[] starIcons = new Image[5];
            for (int i = 0; i < 5; i++)
            {
                GameObject starObj = CreateUIPanel($"WantedStar_{i + 1}", topBar.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-80f + i * 40f, 16f), new Vector2(32f, 32f), new Color(0.25f, 0.25f, 0.25f, 0.55f));
                starIcons[i] = starObj.GetComponent<Image>();
            }
            TMP_Text wantedStarsText = CreateUIText("WantedStarsText", topBar.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(220f, 32f), "WANTED: 0/5", 18, Color.yellow, TextAlignmentOptions.Center);

            // Status Badges
            TMP_Text phoneBadge = CreateUIText("PhoneBadgeText", topBar.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-520f, 22f), new Vector2(210f, 30f), "PHONE: NONE", 18, Color.cyan, TextAlignmentOptions.Right);
            TMP_Text passportBadge = CreateUIText("PassportBadgeText", topBar.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-520f, -14f), new Vector2(210f, 30f), "PASSPORT: NO", 18, new Color(1f, 0.7f, 0.3f), TextAlignmentOptions.Right);
            TMP_Text vpnBadge = CreateUIText("VpnBadgeText", topBar.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-340f, 22f), new Vector2(130f, 30f), "VPN: OFF", 18, Color.magenta, TextAlignmentOptions.Right);

            // Top-Right Quick Buttons
            Button toggleTouchPcBtn = CreateUIButton("ToggleTouchPcBtn", topBar.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-340f, -18f), new Vector2(115f, 34f), "TOUCH / PC", new Color(0.25f, 0.3f, 0.4f, 0.95f));
            TMP_Text toggleTouchPcLabel = toggleTouchPcBtn.GetComponentInChildren<TMP_Text>();
            Button openMapBtn = CreateUIButton("OpenMapBtn", topBar.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-385f, 18f), new Vector2(120f, 40f), "MAP (M)", new Color(0.28f, 0.38f, 0.55f, 0.95f));
            Button openPhoneBtn = CreateUIButton("OpenPhonePassportBtn", topBar.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-240f, 0f), new Vector2(135f, 58f), "PHONE / ID", new Color(0.15f, 0.45f, 0.75f, 0.95f));
            Button openShopBtn = CreateUIButton("OpenShopBtn", topBar.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-90f, 0f), new Vector2(130f, 58f), "SHOP", new Color(0.2f, 0.65f, 0.35f, 0.95f));

            // Robin Network Tracker Bar (Top-Left below top bar)
            GameObject robinTrackerObj = CreateUIPanel("RobinTrackerBar", hudRoot.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(310f, -145f), new Vector2(580f, 64f), new Color(0.1f, 0.06f, 0.16f, 0.8f));
            TMP_Text robinTrackerText = CreateUIText("RobinTrackerText", robinTrackerObj.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(215f, 0f), new Vector2(400f, 52f), "Robin Network: Ready", 18, Color.white, TextAlignmentOptions.Left);
            Button startRobinBtn = CreateUIButton("StartRobinBtn", robinTrackerObj.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-80f, 0f), new Vector2(140f, 46f), "START ROBIN", new Color(0.65f, 0.15f, 0.75f, 0.95f));

            // -----------------------------------------------------------------
            // 3. Phone & Passport Setup Panel
            // -----------------------------------------------------------------
            GameObject phonePanel = CreateUIPanel("PhonePassportPanel", hudRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620f, 480f), new Color(0.08f, 0.1f, 0.15f, 0.96f));
            CreateUIText("Title", phonePanel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -35f), new Vector2(560f, 45f), "PHONE & PASSPORT OFFICE", 28, Color.white, TextAlignmentOptions.Center);
            TMP_Text phoneStatusDisplay = CreateUIText("PhoneStatusDisplay", phonePanel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -85f), new Vector2(560f, 36f), "Phone: Not Owned", 20, Color.cyan, TextAlignmentOptions.Center);
            TMP_Text passportStatusDisplay = CreateUIText("PassportStatusDisplay", phonePanel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -120f), new Vector2(560f, 36f), "Passport: Required", 20, Color.yellow, TextAlignmentOptions.Center);

            Button buyPhoneBtn = CreateUIButton("BuyPhoneBtn", phonePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 55f), new Vector2(360f, 52f), "BUY PHONE ($500)", new Color(0.18f, 0.55f, 0.85f));
            TMP_InputField phoneInput = CreateUIInputField("PhoneNumberInput", phonePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-95f, -10f), new Vector2(220f, 48f), "6-digit #");
            Button submitNumBtn = CreateUIButton("SubmitNumberBtn", phonePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(95f, -10f), new Vector2(140f, 48f), "REGISTER", new Color(0.2f, 0.68f, 0.4f));
            Button randomNumBtn = CreateUIButton("RandomNumberBtn", phonePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(225f, -10f), new Vector2(105f, 48f), "RANDOM", new Color(0.45f, 0.45f, 0.55f));
            Button buyPassportBtn = CreateUIButton("BuyPassportBtn", phonePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -80f), new Vector2(360f, 55f), "BUY PASSPORT ($1,500)", new Color(0.85f, 0.55f, 0.12f));
            TMP_Text phoneFeedbackText = CreateUIText("PhoneFeedbackText", phonePanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 95f), new Vector2(560f, 50f), "", 18, Color.white, TextAlignmentOptions.Center);
            Button closePhoneBtn = CreateUIButton("ClosePhonePanelBtn", phonePanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 38f), new Vector2(180f, 46f), "CLOSE", new Color(0.65f, 0.2f, 0.2f));

            // Wire PhoneAndPassportSystem UI
            SetSerializedObjectRef(phonePassportSystem, "phoneNumberInput", phoneInput);
            SetSerializedObjectRef(phonePassportSystem, "statusFeedbackText", phoneFeedbackText);
            SetSerializedObjectRef(phonePassportSystem, "phoneDisplayText", phoneStatusDisplay);
            SetSerializedObjectRef(phonePassportSystem, "passportDisplayText", passportStatusDisplay);
            SetSerializedObjectRef(phonePassportSystem, "buyPhoneButton", buyPhoneBtn);
            SetSerializedObjectRef(phonePassportSystem, "submitPhoneNumberButton", submitNumBtn);
            SetSerializedObjectRef(phonePassportSystem, "randomPhoneNumberButton", randomNumBtn);
            SetSerializedObjectRef(phonePassportSystem, "buyPassportButton", buyPassportBtn);

            // -----------------------------------------------------------------
            // 4. Shop Panel
            // -----------------------------------------------------------------
            GameObject shopPanel = CreateUIPanel("ShopPanel", hudRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(680f, 520f), new Color(0.08f, 0.1f, 0.14f, 0.96f));
            CreateUIText("ShopTitle", shopPanel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -35f), new Vector2(600f, 45f), "HURRICANE BLACK MARKET SHOP", 28, Color.white, TextAlignmentOptions.Center);
            TMP_Text shopCashText = CreateUIText("ShopCashText", shopPanel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -78f), new Vector2(560f, 36f), "CASH: $2,000", 22, Color.green, TextAlignmentOptions.Center);

            Button mgBtn = CreateUIButton("BuyMachineGunBtn", shopPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-155f, 75f), new Vector2(280f, 58f), "MACHINE GUN ($1,500)", new Color(0.25f, 0.35f, 0.55f));
            Button rlBtn = CreateUIButton("BuyRocketBtn", shopPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(155f, 75f), new Vector2(280f, 58f), "ROCKET LAUNCHER ($5,000)", new Color(0.55f, 0.25f, 0.25f));
            Button grBtn = CreateUIButton("BuyGrenadeBtn", shopPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-155f, 5f), new Vector2(280f, 58f), "GRENADE ($300)", new Color(0.25f, 0.5f, 0.3f));
            Button spPhoneBtn = CreateUIButton("ShopBuyPhoneBtn", shopPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(155f, 5f), new Vector2(280f, 58f), "PHONE ($500)", new Color(0.18f, 0.55f, 0.85f));
            Button spPassBtn = CreateUIButton("ShopBuyPassportBtn", shopPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-155f, -65f), new Vector2(280f, 58f), "PASSPORT ($2,000)", new Color(0.85f, 0.55f, 0.12f));
            Button spVpnBtn = CreateUIButton("ShopBuyVpnBtn", shopPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(155f, -65f), new Vector2(280f, 58f), "5-STAR VPN ($300)", new Color(0.6f, 0.2f, 0.75f));

            TMP_Text shopStatusText = CreateUIText("ShopStatusText", shopPanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 95f), new Vector2(600f, 48f), "", 18, Color.yellow, TextAlignmentOptions.Center);
            Button closeShopBtn = CreateUIButton("CloseShopBtn", shopPanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 38f), new Vector2(180f, 46f), "CLOSE", new Color(0.65f, 0.2f, 0.2f));

            // Wire ShopController UI
            SetSerializedObjectRef(shopController, "shopPanel", shopPanel);
            SetSerializedObjectRef(shopController, "cashText", shopCashText);
            SetSerializedObjectRef(shopController, "statusText", shopStatusText);
            SetSerializedObjectRef(shopController, "machineGunButton", mgBtn);
            SetSerializedObjectRef(shopController, "rocketLauncherButton", rlBtn);
            SetSerializedObjectRef(shopController, "grenadeButton", grBtn);
            SetSerializedObjectRef(shopController, "phoneButton", spPhoneBtn);
            SetSerializedObjectRef(shopController, "passportButton", spPassBtn);
            SetSerializedObjectRef(shopController, "vpnButton", spVpnBtn);

            // -----------------------------------------------------------------
            // 5. Small Town Bribe Popup
            // -----------------------------------------------------------------
            GameObject bribePanel = CreateUIPanel("BribePopupPanel", hudRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, 280f), new Color(0.12f, 0.1f, 0.06f, 0.96f));
            TMP_Text bribeMsg = CreateUIText("BribeMessageText", bribePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 35f), new Vector2(460f, 120f), "Caught in Small Town! Bribe paid.", 22, Color.white, TextAlignmentOptions.Center);
            Button bribeOkBtn = CreateUIButton("BribeConfirmBtn", bribePanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 45f), new Vector2(200f, 52f), "GO FREE", new Color(0.2f, 0.68f, 0.35f));

            // -----------------------------------------------------------------
            // 6. Galaxy City Jail Overlay
            // -----------------------------------------------------------------
            GameObject jailPanel = CreateUIPanel("JailOverlayPanel", hudRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(540f, 320f), new Color(0.14f, 0.05f, 0.05f, 0.95f));
            TMP_Text jailTimerText = CreateUIText("JailTimerText", jailPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 55f), new Vector2(480f, 90f), "GALAXY CITY JAIL\nTime Remaining: 15s", 26, Color.white, TextAlignmentOptions.Center);
            TMP_Text jailBailCostText = CreateUIText("JailBailCostText", jailPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -15f), new Vector2(480f, 40f), "Pay Bail: $400", 22, Color.yellow, TextAlignmentOptions.Center);
            Button payBailBtn = CreateUIButton("PayBailBtn", jailPanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 48f), new Vector2(240f, 54f), "PAY BAIL", new Color(0.85f, 0.55f, 0.12f));

            // -----------------------------------------------------------------
            // 7. 5-Star Border VPN Escape Prompt
            // -----------------------------------------------------------------
            GameObject vpnPanel = CreateUIPanel("VpnEscapePanel", hudRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 310f), new Color(0.08f, 0.08f, 0.18f, 0.96f));
            TMP_Text vpnMsgText = CreateUIText("VpnEscapeMessageText", vpnPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 45f), new Vector2(500f, 120f), "5-STAR WANTED! Activate $300 VPN to cross border safely.", 22, Color.white, TextAlignmentOptions.Center);
            Button activateVpnBtn = CreateUIButton("ActivateVpnBtn", vpnPanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-120f, 48f), new Vector2(220f, 54f), "ACTIVATE VPN ($300)", new Color(0.6f, 0.2f, 0.78f));
            Button cancelVpnBtn = CreateUIButton("CancelVpnBtn", vpnPanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(120f, 48f), new Vector2(160f, 54f), "CANCEL", new Color(0.45f, 0.2f, 0.2f));

            // -----------------------------------------------------------------
            // 8. Robin Network $50,000 Helicopter Rescue Prompt
            // -----------------------------------------------------------------
            GameObject rescuePanel = CreateUIPanel("RobinRescuePanel", hudRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(580f, 320f), new Color(0.14f, 0.04f, 0.18f, 0.96f));
            TMP_Text rescueMsgText = CreateUIText("RobinRescueMessageText", rescuePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 45f), new Vector2(520f, 130f), "BUSTED! Call Robin's Helicopter Rescue for $50,000?", 22, Color.white, TextAlignmentOptions.Center);
            Button acceptRescueBtn = CreateUIButton("AcceptRescueBtn", rescuePanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-125f, 48f), new Vector2(230f, 54f), "RESCUE ($50,000)", new Color(0.2f, 0.7f, 0.35f));
            Button declineRescueBtn = CreateUIButton("DeclineRescueBtn", rescuePanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(125f, 48f), new Vector2(180f, 54f), "DECLINE", new Color(0.7f, 0.2f, 0.2f));

            // -----------------------------------------------------------------
            // 9. Weather Switcher Bar (Top-Right below Top Bar)
            // -----------------------------------------------------------------
            GameObject weatherBar = CreateUIPanel("WeatherHUDBar", hudRoot.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-280f, -145f), new Vector2(530f, 64f), new Color(0.06f, 0.09f, 0.14f, 0.84f));
            TMP_Text weatherStatusText = CreateUIText("WeatherStatusText", weatherBar.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(125f, 0f), new Vector2(230f, 52f), "WEATHER: SUMMER (AUTO)", 15, Color.white, TextAlignmentOptions.Left);
            Button summerBtn = CreateUIButton("WeatherSummerBtn", weatherBar.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-245f, 0f), new Vector2(72f, 44f), "SUM", new Color(0.85f, 0.55f, 0.12f, 0.95f));
            Button winterBtn = CreateUIButton("WeatherWinterBtn", weatherBar.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-168f, 0f), new Vector2(72f, 44f), "WIN", new Color(0.25f, 0.65f, 0.9f, 0.95f));
            Button monsoonBtn = CreateUIButton("WeatherMonsoonBtn", weatherBar.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-91f, 0f), new Vector2(72f, 44f), "MON", new Color(0.22f, 0.35f, 0.65f, 0.95f));
            Button autoWeatherBtn = CreateUIButton("WeatherAutoBtn", weatherBar.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-25f, 0f), new Vector2(52f, 44f), "AUTO", new Color(0.25f, 0.65f, 0.38f, 0.95f));

            // -----------------------------------------------------------------
            // 10. Safehouse Action Panel
            // -----------------------------------------------------------------
            GameObject safehousePanel = CreateUIPanel("SafehousePanel", hudRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 360f), new Color(0.08f, 0.12f, 0.1f, 0.96f));
            TMP_Text safehouseTitleText = CreateUIText("SafehouseTitleText", safehousePanel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(510f, 44f), "SAFEHOUSE", 26, Color.white, TextAlignmentOptions.Center);
            TMP_Text safehouseStatusText = CreateUIText("SafehouseStatusText", safehousePanel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -78f), new Vector2(510f, 40f), "OWNED", 18, Color.green, TextAlignmentOptions.Center);
            Button buyHomeBtn = CreateUIButton("BuySafehouseBtn", safehousePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 45f), new Vector2(340f, 48f), "BUY SAFEHOUSE", new Color(0.85f, 0.55f, 0.12f));
            Button restHomeBtn = CreateUIButton("RestSafehouseBtn", safehousePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-130f, -15f), new Vector2(230f, 48f), "REST & SAVE (100% HP)", new Color(0.2f, 0.65f, 0.35f));
            Button clearHeatBtn = CreateUIButton("ClearHeatSafehouseBtn", safehousePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(130f, -15f), new Vector2(230f, 48f), "LAY LOW (CLEAR 1★)", new Color(0.2f, 0.45f, 0.78f));
            Button spawnGarageBtn = CreateUIButton("SpawnGarageCarBtn", safehousePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -75f), new Vector2(340f, 48f), "SPAWN GARAGE CAR", new Color(0.5f, 0.35f, 0.75f));
            Button closeSafehouseBtn = CreateUIButton("CloseSafehouseBtn", safehousePanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(160f, 42f), "CLOSE", new Color(0.65f, 0.2f, 0.2f));

            // -----------------------------------------------------------------
            // 11. Toast Notification Banner
            // -----------------------------------------------------------------
            GameObject toastObj = CreateUIPanel("ToastBanner", hudRoot.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -155f), new Vector2(720f, 56f), new Color(0.05f, 0.07f, 0.1f, 0.9f));
            TMP_Text toastText = CreateUIText("ToastText", toastObj.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(680f, 46f), "", 20, Color.yellow, TextAlignmentOptions.Center);

            // Attach & Wire HurricaneHUDController
            hudController = hudRoot.AddComponent<HurricaneHUDController>();
            SetSerializedObjectRef(hudController, "phonePassportSystem", phonePassportSystem);
            SetSerializedObjectRef(hudController, "shopController", shopController);
            SetSerializedObjectRef(hudController, "weaponInventory", playerController.GetComponent<WeaponInventory>());
            SetSerializedObjectRef(hudController, "weatherSystem", weatherSystem);
            SetSerializedObjectRef(hudController, "safehouseManager", safehouseManager);
            SetSerializedObjectRef(hudController, "minimapAndWorldMap", minimapAndWorldMap);
            SetSerializedObjectRef(hudController, "audioManager", audioManager);
            SetSerializedObjectRef(hudController, "mobileTouchHud", mobileTouchHud);
            SetSerializedObjectRef(hudController, "platformConfig", platformConfig);

            SetSerializedObjectRef(hudController, "cashText", cashText);
            SetSerializedObjectRef(hudController, "cityThreatText", cityThreatText);
            SetSerializedObjectArray(hudController, "wantedStarIcons", starIcons);
            SetSerializedObjectRef(hudController, "wantedStarsText", wantedStarsText);
            SetSerializedObjectRef(hudController, "phoneBadgeText", phoneBadge);
            SetSerializedObjectRef(hudController, "passportBadgeText", passportBadge);
            SetSerializedObjectRef(hudController, "vpnBadgeText", vpnBadge);
            SetSerializedObjectRef(hudController, "activeWeaponText", weaponText);

            SetSerializedObjectRef(hudController, "openPhonePassportButton", openPhoneBtn);
            SetSerializedObjectRef(hudController, "openShopButton", openShopBtn);
            SetSerializedObjectRef(hudController, "openMapButton", openMapBtn);
            SetSerializedObjectRef(hudController, "toggleTouchPcButton", toggleTouchPcBtn);
            SetSerializedObjectRef(hudController, "toggleTouchPcLabel", toggleTouchPcLabel);
            SetSerializedObjectRef(hudController, "startRobinMissionButton", startRobinBtn);

            SetSerializedObjectRef(hudController, "weatherStatusText", weatherStatusText);
            SetSerializedObjectRef(hudController, "weatherSummerButton", summerBtn);
            SetSerializedObjectRef(hudController, "weatherWinterButton", winterBtn);
            SetSerializedObjectRef(hudController, "weatherMonsoonButton", monsoonBtn);
            SetSerializedObjectRef(hudController, "weatherAutoButton", autoWeatherBtn);

            SetSerializedObjectRef(hudController, "phonePassportPanel", phonePanel);
            SetSerializedObjectRef(hudController, "closePhonePassportButton", closePhoneBtn);
            SetSerializedObjectRef(hudController, "shopPanel", shopPanel);
            SetSerializedObjectRef(hudController, "closeShopButton", closeShopBtn);

            SetSerializedObjectRef(hudController, "safehousePanel", safehousePanel);
            SetSerializedObjectRef(hudController, "safehouseTitleText", safehouseTitleText);
            SetSerializedObjectRef(hudController, "safehouseStatusText", safehouseStatusText);
            SetSerializedObjectRef(hudController, "buySafehouseButton", buyHomeBtn);
            SetSerializedObjectRef(hudController, "restSafehouseButton", restHomeBtn);
            SetSerializedObjectRef(hudController, "clearHeatSafehouseButton", clearHeatBtn);
            SetSerializedObjectRef(hudController, "spawnGarageCarButton", spawnGarageBtn);
            SetSerializedObjectRef(hudController, "closeSafehouseButton", closeSafehouseBtn);

            SetSerializedObjectRef(hudController, "bribePopupPanel", bribePanel);
            SetSerializedObjectRef(hudController, "bribeMessageText", bribeMsg);
            SetSerializedObjectRef(hudController, "bribeConfirmButton", bribeOkBtn);
            SetSerializedObjectRef(hudController, "jailOverlayPanel", jailPanel);
            SetSerializedObjectRef(hudController, "jailTimerText", jailTimerText);
            SetSerializedObjectRef(hudController, "jailBailCostText", jailBailCostText);
            SetSerializedObjectRef(hudController, "payBailButton", payBailBtn);
            SetSerializedObjectRef(hudController, "vpnEscapePanel", vpnPanel);
            SetSerializedObjectRef(hudController, "vpnEscapeMessageText", vpnMsgText);
            SetSerializedObjectRef(hudController, "activateVpnButton", activateVpnBtn);
            SetSerializedObjectRef(hudController, "cancelVpnButton", cancelVpnBtn);
            SetSerializedObjectRef(hudController, "robinTrackerText", robinTrackerText);
            SetSerializedObjectRef(hudController, "robinRescuePanel", rescuePanel);
            SetSerializedObjectRef(hudController, "robinRescueMessageText", rescueMsgText);
            SetSerializedObjectRef(hudController, "acceptRescueButton", acceptRescueBtn);
            SetSerializedObjectRef(hudController, "declineRescueButton", declineRescueBtn);
            SetSerializedObjectRef(hudController, "toastBannerObject", toastObj);
            SetSerializedObjectRef(hudController, "toastBannerText", toastText);

            // Hide popups in edit mode so scene looks clean
            phonePanel.SetActive(false);
            shopPanel.SetActive(false);
            safehousePanel.SetActive(false);
            bribePanel.SetActive(false);
            jailPanel.SetActive(false);
            vpnPanel.SetActive(false);
            rescuePanel.SetActive(false);
            toastObj.SetActive(false);
        }

        #endregion

        #region UI & Primitive Helpers

        private static GameObject CreateFullStretchPanel(string name, Transform parent, Color color, bool raycastTarget)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = raycastTarget;
            return go;
        }

        private static GameObject CreateUIPanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            go.GetComponent<Image>().color = color;
            return go;
        }

        private static TMP_Text CreateUIText(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta, string text, int fontSize, Color color, TextAlignmentOptions align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;

            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Button CreateUIButton(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta, string label, Color bgColor)
        {
            GameObject go = CreateUIPanel(name, parent, anchorMin, anchorMax, anchoredPos, sizeDelta, bgColor);
            Button btn = go.AddComponent<Button>();
            CreateUIText("Label", go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, label, 18, Color.white, TextAlignmentOptions.Center);
            return btn;
        }

        private static TMP_InputField CreateUIInputField(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta, string placeholderText)
        {
            GameObject go = CreateUIPanel(name, parent, anchorMin, anchorMax, anchoredPos, sizeDelta, new Color(0.15f, 0.18f, 0.24f, 1f));
            GameObject textArea = CreateFullStretchPanel("TextArea", go.transform, Color.clear, false);
            RectTransform areaRt = textArea.GetComponent<RectTransform>();
            areaRt.offsetMin = new Vector2(10f, 4f);
            areaRt.offsetMax = new Vector2(-10f, -4f);

            TMP_Text placeholder = CreateUIText("Placeholder", textArea.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, placeholderText, 18, new Color(1f, 1f, 1f, 0.4f), TextAlignmentOptions.Left);
            TMP_Text textComp = CreateUIText("Text", textArea.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, "", 20, Color.white, TextAlignmentOptions.Left);

            TMP_InputField input = go.AddComponent<TMP_InputField>();
            input.textViewport = areaRt;
            input.textComponent = textComp;
            input.placeholder = placeholder;
            return input;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 worldPos, Vector3 scale, Material mat)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent);
            box.transform.position = worldPos;
            box.transform.localScale = scale;
            Renderer r = box.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return box;
        }

        private static GameObject CreateMarkerSphere(string name, Transform parent, Vector3 worldPos, float diameter, Material mat)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = name;
            sphere.transform.SetParent(parent);
            sphere.transform.position = worldPos;
            sphere.transform.localScale = Vector3.one * diameter;
            if (sphere.TryGetComponent<Collider>(out var col)) col.isTrigger = true;
            Renderer r = sphere.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return sphere;
        }

        private static GameObject CreateEmptyMarker(string name, Transform parent, Vector3 worldPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.position = worldPos;
            return go;
        }

        private static T CreateChildWithComponent<T>(GameObject parent, string name) where T : Component
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent.transform);
            return go.AddComponent<T>();
        }

        #endregion

        #region Project & SerializedObject Helpers

        private static Material GetOrCreateMaterial(string matName, Color color)
        {
            if (!Directory.Exists(MaterialsFolder))
            {
                Directory.CreateDirectory(MaterialsFolder);
            }

            string path = $"{MaterialsFolder}/{matName}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.color = color;
                return existing;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = new Material(shader) { color = color };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static void EnsureTagExists(string tagName)
        {
            UnityEngine.Object[] asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (asset == null || asset.Length == 0) return;

            SerializedObject so = new SerializedObject(asset[0]);
            SerializedProperty tagsProp = so.FindProperty("tags");
            if (tagsProp == null) return;

            for (int i = 0; i < tagsProp.arraySize; i++)
            {
                if (tagsProp.GetArrayElementAtIndex(i).stringValue == tagName) return;
            }

            tagsProp.InsertArrayElementAtIndex(tagsProp.arraySize);
            tagsProp.GetArrayElementAtIndex(tagsProp.arraySize - 1).stringValue = tagName;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureEventSystem()
        {
            EventSystem es = UnityEngine.Object.FindFirstObjectByType<EventSystem>();
            if (es == null)
            {
                GameObject esObj = new GameObject("EventSystem");
                es = esObj.AddComponent<EventSystem>();
            }

            if (es.GetComponent<InputSystemUIInputModule>() == null)
            {
                StandaloneInputModule legacy = es.GetComponent<StandaloneInputModule>();
                if (legacy != null) UnityEngine.Object.DestroyImmediate(legacy);
                es.gameObject.AddComponent<InputSystemUIInputModule>();
            }
        }

        private static void DestroyExistingRoot(string rootName)
        {
            GameObject existing = GameObject.Find(rootName);
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing);
        }

        private static void DestroyExistingNamedObject(string objName)
        {
            GameObject existing = GameObject.Find(objName);
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing);
        }

        private static void SetSerializedObjectRef(UnityEngine.Object target, string propName, UnityEngine.Object value)
        {
            if (target == null) return;
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetSerializedObjectInt(UnityEngine.Object target, string propName, int value)
        {
            if (target == null) return;
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.intValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetSerializedObjectFloat(UnityEngine.Object target, string propName, float value)
        {
            if (target == null) return;
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.floatValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetSerializedObjectArray(UnityEngine.Object target, string propName, UnityEngine.Object[] values)
        {
            if (target == null || values == null) return;
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null && prop.isArray)
            {
                prop.arraySize = values.Length;
                for (int i = 0; i < values.Length; i++)
                {
                    prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetSerializedObjectList(UnityEngine.Object target, string propName, UnityEngine.Object[] values)
        {
            SetSerializedObjectArray(target, propName, values);
        }

        private static void SetSerializedObjectString(UnityEngine.Object target, string propName, string value)
        {
            if (target == null) return;
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.stringValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetSerializedObjectBool(UnityEngine.Object target, string propName, bool value)
        {
            if (target == null) return;
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.boolValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        #endregion
    }
}
#endif
