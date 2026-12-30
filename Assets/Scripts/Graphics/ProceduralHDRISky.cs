using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hurricane.Graphics
{
    public enum SkySeasonPreset
    {
        Summer,
        Winter,
        Monsoon
    }

    [Serializable]
    public struct ProceduralHDRISkyProfile
    {
        [Header("Sun")]
        public Color sunColor;
        [Range(0.002f, 0.15f)] public float sunSize;
        [Range(0f, 15f)] public float sunIntensity;
        [Range(0f, 5f)] public float coronaIntensity;

        [Header("Atmosphere")]
        public Color zenithColor;
        public Color horizonColor;
        public Color groundColor;
        [Range(0f, 3f)] public float rayleighStrength;
        [Range(0f, 3f)] public float mieStrength;
        [Range(0.1f, 0.98f)] public float mieAnisotropy;
        [Range(0.2f, 4f)] public float atmosphereThickness;
        [Range(0.1f, 4f)] public float exposure;

        [Header("Clouds & Storm")]
        [Range(0f, 1f)] public float cloudCoverage;
        [Range(0f, 2f)] public float cloudDensity;
        [Range(0.02f, 0.6f)] public float cloudSoftness;
        [Range(0.5f, 10f)] public float cloudScale;
        [Range(-2f, 2f)] public float cloudSpeed;
        public Color cloudColor;
        public Color cloudShadowColor;
        [Range(0f, 1f)] public float overcast;

        public static ProceduralHDRISkyProfile Lerp(in ProceduralHDRISkyProfile a, in ProceduralHDRISkyProfile b, float t)
        {
            t = Mathf.Clamp01(t);
            return new ProceduralHDRISkyProfile
            {
                sunColor = Color.Lerp(a.sunColor, b.sunColor, t),
                sunSize = Mathf.Lerp(a.sunSize, b.sunSize, t),
                sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t),
                coronaIntensity = Mathf.Lerp(a.coronaIntensity, b.coronaIntensity, t),

                zenithColor = Color.Lerp(a.zenithColor, b.zenithColor, t),
                horizonColor = Color.Lerp(a.horizonColor, b.horizonColor, t),
                groundColor = Color.Lerp(a.groundColor, b.groundColor, t),
                rayleighStrength = Mathf.Lerp(a.rayleighStrength, b.rayleighStrength, t),
                mieStrength = Mathf.Lerp(a.mieStrength, b.mieStrength, t),
                mieAnisotropy = Mathf.Lerp(a.mieAnisotropy, b.mieAnisotropy, t),
                atmosphereThickness = Mathf.Lerp(a.atmosphereThickness, b.atmosphereThickness, t),
                exposure = Mathf.Lerp(a.exposure, b.exposure, t),

                cloudCoverage = Mathf.Lerp(a.cloudCoverage, b.cloudCoverage, t),
                cloudDensity = Mathf.Lerp(a.cloudDensity, b.cloudDensity, t),
                cloudSoftness = Mathf.Lerp(a.cloudSoftness, b.cloudSoftness, t),
                cloudScale = Mathf.Lerp(a.cloudScale, b.cloudScale, t),
                cloudSpeed = Mathf.Lerp(a.cloudSpeed, b.cloudSpeed, t),
                cloudColor = Color.Lerp(a.cloudColor, b.cloudColor, t),
                cloudShadowColor = Color.Lerp(a.cloudShadowColor, b.cloudShadowColor, t),
                overcast = Mathf.Lerp(a.overcast, b.overcast, t)
            };
        }

        public static ProceduralHDRISkyProfile CreateSummerDefault() => new ProceduralHDRISkyProfile
        {
            sunColor = new Color(1.00f, 0.94f, 0.82f, 1f),
            sunSize = 0.026f,
            sunIntensity = 5.2f,
            coronaIntensity = 1.35f,
            zenithColor = new Color(0.11f, 0.36f, 0.78f, 1f),
            horizonColor = new Color(0.62f, 0.80f, 0.95f, 1f),
            groundColor = new Color(0.18f, 0.17f, 0.15f, 1f),
            rayleighStrength = 1.05f,
            mieStrength = 0.70f,
            mieAnisotropy = 0.78f,
            atmosphereThickness = 1.1f,
            exposure = 1.15f,
            cloudCoverage = 0.34f,
            cloudDensity = 0.82f,
            cloudSoftness = 0.22f,
            cloudScale = 2.2f,
            cloudSpeed = 0.03f,
            cloudColor = new Color(1.00f, 0.98f, 0.95f, 1f),
            cloudShadowColor = new Color(0.48f, 0.56f, 0.68f, 1f),
            overcast = 0.0f
        };

        public static ProceduralHDRISkyProfile CreateWinterDefault() => new ProceduralHDRISkyProfile
        {
            sunColor = new Color(0.92f, 0.95f, 1.00f, 1f),
            sunSize = 0.032f,
            sunIntensity = 3.4f,
            coronaIntensity = 1.10f,
            zenithColor = new Color(0.24f, 0.38f, 0.58f, 1f),
            horizonColor = new Color(0.75f, 0.82f, 0.90f, 1f),
            groundColor = new Color(0.55f, 0.60f, 0.68f, 1f),
            rayleighStrength = 0.90f,
            mieStrength = 0.85f,
            mieAnisotropy = 0.72f,
            atmosphereThickness = 1.45f,
            exposure = 1.05f,
            cloudCoverage = 0.56f,
            cloudDensity = 0.90f,
            cloudSoftness = 0.28f,
            cloudScale = 2.6f,
            cloudSpeed = 0.025f,
            cloudColor = new Color(0.94f, 0.96f, 0.99f, 1f),
            cloudShadowColor = new Color(0.52f, 0.58f, 0.66f, 1f),
            overcast = 0.28f
        };

        public static ProceduralHDRISkyProfile CreateMonsoonDefault() => new ProceduralHDRISkyProfile
        {
            sunColor = new Color(0.72f, 0.78f, 0.86f, 1f),
            sunSize = 0.045f,
            sunIntensity = 1.4f,
            coronaIntensity = 0.65f,
            zenithColor = new Color(0.11f, 0.15f, 0.23f, 1f),
            horizonColor = new Color(0.32f, 0.38f, 0.45f, 1f),
            groundColor = new Color(0.10f, 0.12f, 0.14f, 1f),
            rayleighStrength = 0.75f,
            mieStrength = 0.45f,
            mieAnisotropy = 0.62f,
            atmosphereThickness = 1.85f,
            exposure = 0.92f,
            cloudCoverage = 0.88f,
            cloudDensity = 1.35f,
            cloudSoftness = 0.18f,
            cloudScale = 3.1f,
            cloudSpeed = 0.095f,
            cloudColor = new Color(0.50f, 0.55f, 0.62f, 1f),
            cloudShadowColor = new Color(0.16f, 0.20f, 0.26f, 1f),
            overcast = 0.82f
        };
    }

    /// <summary>
    /// URP-compatible procedural HDRI Skybox controller.
    /// Drives Hurricane/ProceduralHDRISky shader, syncs with directional sun light,
    /// manages Summer/Winter/Monsoon smooth transitions, and refreshes ambient GI / ReflectionProbe.
    /// </summary>
    [ExecuteAlways]
    public class ProceduralHDRISky : MonoBehaviour
    {
        public static ProceduralHDRISky Instance { get; private set; }

        private static readonly int SunDirId = Shader.PropertyToID("_SunDir");
        private static readonly int SunColorId = Shader.PropertyToID("_SunColor");
        private static readonly int SunSizeId = Shader.PropertyToID("_SunSize");
        private static readonly int SunIntensityId = Shader.PropertyToID("_SunIntensity");
        private static readonly int CoronaIntensityId = Shader.PropertyToID("_CoronaIntensity");
        private static readonly int ZenithColorId = Shader.PropertyToID("_ZenithColor");
        private static readonly int HorizonColorId = Shader.PropertyToID("_HorizonColor");
        private static readonly int GroundColorId = Shader.PropertyToID("_GroundColor");
        private static readonly int RayleighStrengthId = Shader.PropertyToID("_RayleighStrength");
        private static readonly int MieStrengthId = Shader.PropertyToID("_MieStrength");
        private static readonly int MieAnisotropyId = Shader.PropertyToID("_MieAnisotropy");
        private static readonly int AtmosphereThicknessId = Shader.PropertyToID("_AtmosphereThickness");
        private static readonly int ExposureId = Shader.PropertyToID("_Exposure");
        private static readonly int CloudCoverageId = Shader.PropertyToID("_CloudCoverage");
        private static readonly int CloudDensityId = Shader.PropertyToID("_CloudDensity");
        private static readonly int CloudSoftnessId = Shader.PropertyToID("_CloudSoftness");
        private static readonly int CloudScaleId = Shader.PropertyToID("_CloudScale");
        private static readonly int CloudSpeedId = Shader.PropertyToID("_CloudSpeed");
        private static readonly int CloudColorId = Shader.PropertyToID("_CloudColor");
        private static readonly int CloudShadowColorId = Shader.PropertyToID("_CloudShadowColor");
        private static readonly int OvercastId = Shader.PropertyToID("_Overcast");
        private static readonly int LightningFlashId = Shader.PropertyToID("_LightningFlash");

        [Header("Scene References")]
        [SerializeField] private Light directionalSunLight;
        [SerializeField] private ReflectionProbe reflectionProbe;
        [SerializeField] private Material skyboxMaterialOverride;

        [Header("Season Presets")]
        [SerializeField] private SkySeasonPreset currentSeason = SkySeasonPreset.Summer;
        [SerializeField] private float transitionDuration = 4.0f;
        [SerializeField] private ProceduralHDRISkyProfile summerProfile = ProceduralHDRISkyProfile.CreateSummerDefault();
        [SerializeField] private ProceduralHDRISkyProfile winterProfile = ProceduralHDRISkyProfile.CreateWinterDefault();
        [SerializeField] private ProceduralHDRISkyProfile monsoonProfile = ProceduralHDRISkyProfile.CreateMonsoonDefault();

        [Header("Ambient & Reflection Updates")]
        [SerializeField] private bool updateAmbientGI = true;
        [SerializeField] private float environmentRefreshInterval = 0.5f;

        private Material _runtimeSkyboxMaterial;
        private ProceduralHDRISkyProfile _activeProfile;
        private ProceduralHDRISkyProfile _startProfile;
        private ProceduralHDRISkyProfile _targetProfile;
        private float _transitionTimer = 1f;
        private bool _isTransitioning;
        private float _lightningFlash;
        private float _lightningDecay = 6f;
        private float _lastEnvRefreshTime;

        public SkySeasonPreset CurrentSeason => currentSeason;
        public Material SkyboxMaterial => _runtimeSkyboxMaterial;
        public bool IsTransitioning => _isTransitioning;

        private void Awake()
        {
            if (Application.isPlaying)
            {
                if (Instance != null && Instance != this)
                {
                    Destroy(gameObject);
                    return;
                }
                Instance = this;
            }

            InitializeSkybox();
            SetSeasonPreset(currentSeason, true);
        }

        private void OnEnable()
        {
            if (!Application.isPlaying)
            {
                InitializeSkybox();
                SetSeasonPreset(currentSeason, true);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            if (_runtimeSkyboxMaterial != null && _runtimeSkyboxMaterial != skyboxMaterialOverride)
            {
                if (Application.isPlaying)
                    Destroy(_runtimeSkyboxMaterial);
                else
                    DestroyImmediate(_runtimeSkyboxMaterial);
            }
        }

        private void Update()
        {
            if (_runtimeSkyboxMaterial == null)
                InitializeSkybox();

            bool needsEnvRefresh = false;

            if (_isTransitioning)
            {
                float dur = Mathf.Max(0.01f, transitionDuration);
                _transitionTimer += (Application.isPlaying ? Time.deltaTime : 0.016f) / dur;
                if (_transitionTimer >= 1f)
                {
                    _transitionTimer = 1f;
                    _isTransitioning = false;
                }

                float smoothT = Mathf.SmoothStep(0f, 1f, _transitionTimer);
                _activeProfile = ProceduralHDRISkyProfile.Lerp(_startProfile, _targetProfile, smoothT);
                ApplyProfileToMaterial(_activeProfile);
                needsEnvRefresh = true;
            }

            if (_lightningFlash > 0.001f)
            {
                _lightningFlash = Mathf.Max(0f, _lightningFlash - Time.deltaTime * _lightningDecay);
                if (_runtimeSkyboxMaterial != null)
                    _runtimeSkyboxMaterial.SetFloat(LightningFlashId, _lightningFlash);
            }

            SyncSunDirection();

            if (needsEnvRefresh && Application.isPlaying && Time.time - _lastEnvRefreshTime >= environmentRefreshInterval)
            {
                ForceEnvironmentRefresh();
            }
        }

        public void InitializeSkybox()
        {
            if (directionalSunLight == null)
                directionalSunLight = RenderSettings.sun;

            if (directionalSunLight == null)
            {
                Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i].type == LightType.Directional)
                    {
                        directionalSunLight = lights[i];
                        break;
                    }
                }
            }

            if (skyboxMaterialOverride != null)
            {
                _runtimeSkyboxMaterial = skyboxMaterialOverride;
            }
            else if (_runtimeSkyboxMaterial == null)
            {
                Shader skyShader = Shader.Find("Hurricane/ProceduralHDRISky");
                if (skyShader != null)
                {
                    _runtimeSkyboxMaterial = new Material(skyShader)
                    {
                        name = "Hurricane_ProceduralHDRISky_Mat"
                    };
                }
            }

            if (_runtimeSkyboxMaterial != null)
            {
                RenderSettings.skybox = _runtimeSkyboxMaterial;
                RenderSettings.ambientMode = AmbientMode.Skybox;
            }
        }

        /// <summary>
        /// Smoothly transitions (or snaps if instant=true) to a Summer, Winter, or Monsoon sky preset.
        /// </summary>
        public void SetSeasonPreset(SkySeasonPreset preset, bool instant = false)
        {
            currentSeason = preset;
            ProceduralHDRISkyProfile target = GetProfileForSeason(preset);

            if (instant || !Application.isPlaying || transitionDuration <= 0.01f)
            {
                _activeProfile = target;
                _startProfile = target;
                _targetProfile = target;
                _transitionTimer = 1f;
                _isTransitioning = false;
                ApplyProfileToMaterial(_activeProfile);
                SyncSunDirection();
                ForceEnvironmentRefresh();
            }
            else
            {
                _startProfile = _activeProfile;
                _targetProfile = target;
                _transitionTimer = 0f;
                _isTransitioning = true;
            }
        }

        /// <summary>
        /// Directly blends between two season presets at normalized factor t in [0, 1].
        /// </summary>
        public void SetSeasonBlend(SkySeasonPreset from, SkySeasonPreset to, float t)
        {
            _isTransitioning = false;
            currentSeason = t >= 0.5f ? to : from;
            _activeProfile = ProceduralHDRISkyProfile.Lerp(GetProfileForSeason(from), GetProfileForSeason(to), t);
            ApplyProfileToMaterial(_activeProfile);
            SyncSunDirection();
        }

        /// <summary>
        /// Triggers a procedural storm lightning flash in the sky dome and clouds.
        /// </summary>
        public void TriggerLightningFlash(float peakIntensity = 2.5f, float decayRate = 6.0f)
        {
            _lightningFlash = Mathf.Max(_lightningFlash, Mathf.Clamp(peakIntensity, 0f, 4f));
            _lightningDecay = Mathf.Max(0.5f, decayRate);
            if (_runtimeSkyboxMaterial != null)
                _runtimeSkyboxMaterial.SetFloat(LightningFlashId, _lightningFlash);
        }

        /// <summary>
        /// Refreshes Unity ambient skybox GI and optional reflection probe.
        /// </summary>
        public void ForceEnvironmentRefresh()
        {
            _lastEnvRefreshTime = Application.isPlaying ? Time.time : 0f;

            if (updateAmbientGI)
                DynamicGI.UpdateEnvironment();

            if (reflectionProbe != null)
            {
                reflectionProbe.RenderProbe();
                if (reflectionProbe.texture != null)
                {
                    RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                    RenderSettings.customReflectionTexture = reflectionProbe.texture;
                }
            }
        }

        /// <summary>
        /// Refreshes the scene IBL environment map (ReflectionProbe + RenderSettings.customReflectionTexture + DynamicGI).
        /// </summary>
        public void RefreshEnvironmentMap()
        {
            if (reflectionProbe == null)
                reflectionProbe = FindFirstObjectByType<ReflectionProbe>();

            if (reflectionProbe != null)
            {
                reflectionProbe.mode = ReflectionProbeMode.Realtime;
                reflectionProbe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            }

            ForceEnvironmentRefresh();
        }

        private bool _ultraPathTracingGI;
        public bool IsUltraPathTracingGI => _ultraPathTracingGI;

        /// <summary>
        /// Toggles Ultra Path-Tracing / Multi-Bounce GI simulation mode (boosted reflection bounces, IBL intensity, and ambient GI).
        /// </summary>
        public void SetUltraPathTracingGI(bool enabled)
        {
            _ultraPathTracingGI = enabled;
            RenderSettings.reflectionBounces = enabled ? 5 : 1;
            RenderSettings.reflectionIntensity = enabled ? 1.45f : 1.0f;
            RenderSettings.ambientIntensity = enabled ? 1.30f : 1.0f;

            if (reflectionProbe != null)
                reflectionProbe.intensity = enabled ? 1.40f : 1.0f;

            RefreshEnvironmentMap();
        }

        public ProceduralHDRISkyProfile GetProfileForSeason(SkySeasonPreset preset)
        {
            return preset switch
            {
                SkySeasonPreset.Winter => winterProfile,
                SkySeasonPreset.Monsoon => monsoonProfile,
                _ => summerProfile
            };
        }

        private void SyncSunDirection()
        {
            if (_runtimeSkyboxMaterial == null) return;

            Vector3 sunDir = directionalSunLight != null
                ? -directionalSunLight.transform.forward
                : new Vector3(0.3f, 0.7f, 0.6f).normalized;

            _runtimeSkyboxMaterial.SetVector(SunDirId, new Vector4(sunDir.x, sunDir.y, sunDir.z, 0f));
        }

        private void ApplyProfileToMaterial(in ProceduralHDRISkyProfile p)
        {
            if (_runtimeSkyboxMaterial == null) return;

            _runtimeSkyboxMaterial.SetColor(SunColorId, p.sunColor);
            _runtimeSkyboxMaterial.SetFloat(SunSizeId, p.sunSize);
            _runtimeSkyboxMaterial.SetFloat(SunIntensityId, p.sunIntensity);
            _runtimeSkyboxMaterial.SetFloat(CoronaIntensityId, p.coronaIntensity);

            _runtimeSkyboxMaterial.SetColor(ZenithColorId, p.zenithColor);
            _runtimeSkyboxMaterial.SetColor(HorizonColorId, p.horizonColor);
            _runtimeSkyboxMaterial.SetColor(GroundColorId, p.groundColor);
            _runtimeSkyboxMaterial.SetFloat(RayleighStrengthId, p.rayleighStrength);
            _runtimeSkyboxMaterial.SetFloat(MieStrengthId, p.mieStrength);
            _runtimeSkyboxMaterial.SetFloat(MieAnisotropyId, p.mieAnisotropy);
            _runtimeSkyboxMaterial.SetFloat(AtmosphereThicknessId, p.atmosphereThickness);
            _runtimeSkyboxMaterial.SetFloat(ExposureId, p.exposure);

            _runtimeSkyboxMaterial.SetFloat(CloudCoverageId, p.cloudCoverage);
            _runtimeSkyboxMaterial.SetFloat(CloudDensityId, p.cloudDensity);
            _runtimeSkyboxMaterial.SetFloat(CloudSoftnessId, p.cloudSoftness);
            _runtimeSkyboxMaterial.SetFloat(CloudScaleId, p.cloudScale);
            _runtimeSkyboxMaterial.SetFloat(CloudSpeedId, p.cloudSpeed);
            _runtimeSkyboxMaterial.SetColor(CloudColorId, p.cloudColor);
            _runtimeSkyboxMaterial.SetColor(CloudShadowColorId, p.cloudShadowColor);
            _runtimeSkyboxMaterial.SetFloat(OvercastId, p.overcast);
            _runtimeSkyboxMaterial.SetFloat(LightningFlashId, _lightningFlash);
        }
    }
}
