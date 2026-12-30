using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Hurricane.Graphics
{
    /// <summary>
    /// Visual season presets for cinematic post-processing and shadow configuration.
    /// Kept self-contained in Hurricane.Graphics so WeatherSystem and HurricaneGameBridge
    /// can drive it without circular assembly or compile-time dependencies.
    /// </summary>
    public enum SeasonVisualPreset
    {
        Summer = 0,
        Winter = 1,
        Monsoon = 2
    }

    /// <summary>
    /// Configures and drives a URP Volume (ACES Tonemapping, ColorAdjustments, MotionBlur,
    /// Bloom, Vignette, SplitToning, LiftGammaGain, WhiteBalance), optional URP SSAO settings,
    /// and Directional Sun Soft Shadows across Summer, Winter, and Monsoon presets.
    /// </summary>
    [DisallowMultipleComponent]
    public class CinematicPostProcessing : MonoBehaviour
    {
        public static CinematicPostProcessing Instance { get; private set; }

        [Serializable]
        public struct PostProcessPreset
        {
            [Header("Color Grading & Tone")]
            public float postExposure;
            [Range(-100f, 100f)] public float contrast;
            public Color colorFilter;
            [Range(-180f, 180f)] public float hueShift;
            [Range(-100f, 100f)] public float saturation;
            [Range(-100f, 100f)] public float temperature;
            [Range(-100f, 100f)] public float tint;

            [Header("Split Toning & Lift/Gamma/Gain")]
            public Color splitShadows;
            public Color splitHighlights;
            [Range(-100f, 100f)] public float splitBalance;
            public Vector4 lift;
            public Vector4 gamma;
            public Vector4 gain;

            [Header("Bloom, Vignette & Motion Blur")]
            public float bloomThreshold;
            public float bloomIntensity;
            [Range(0f, 1f)] public float bloomScatter;
            public Color bloomTint;
            [Range(0f, 1f)] public float vignetteIntensity;
            [Range(0.01f, 1f)] public float vignetteSmoothness;
            public Color vignetteColor;
            [Range(0f, 1f)] public float motionBlurIntensity;
            [Range(0f, 0.2f)] public float motionBlurClamp;

            [Header("Soft Shadows & AO")]
            public float shadowDistance;
            [Range(0f, 1f)] public float shadowStrength;
            [Range(0f, 0.5f)] public float shadowBias;
            [Range(0f, 2f)] public float shadowNormalBias;
            [Range(0f, 2f)] public float aoIntensity;
            [Range(0.05f, 1.5f)] public float aoRadius;
        }

        [Header("References (Auto-resolved if null)")]
        [SerializeField] private Volume postProcessVolume;
        [SerializeField] private Light directionalSunLight;
        [SerializeField] private Camera targetCamera;

        [Header("Transition")]
        [SerializeField] private SeasonVisualPreset initialPreset = SeasonVisualPreset.Summer;
        [SerializeField] private float blendSpeed = 2.5f;
        [SerializeField] private bool enableMotionBlur = true;
        [SerializeField] private MotionBlurQuality motionBlurQuality = MotionBlurQuality.Medium;
        [SerializeField] private bool enableAntialiasing = true;

        [Header("Season Presets")]
        [SerializeField] private PostProcessPreset summerPreset = new PostProcessPreset
        {
            postExposure = 0.15f,
            contrast = 16f,
            colorFilter = new Color(1.02f, 0.99f, 0.94f, 1f),
            hueShift = 0f,
            saturation = 12f,
            temperature = 14f,
            tint = 2f,
            splitShadows = new Color(0.28f, 0.34f, 0.44f, 1f),
            splitHighlights = new Color(1.0f, 0.89f, 0.72f, 1f),
            splitBalance = 12f,
            lift = new Vector4(1f, 0.99f, 0.98f, -0.02f),
            gamma = new Vector4(1.01f, 1f, 0.98f, 0.01f),
            gain = new Vector4(1.04f, 1.01f, 0.96f, 0.02f),
            bloomThreshold = 0.95f,
            bloomIntensity = 0.45f,
            bloomScatter = 0.68f,
            bloomTint = new Color(1f, 0.95f, 0.86f, 1f),
            vignetteIntensity = 0.24f,
            vignetteSmoothness = 0.42f,
            vignetteColor = new Color(0.06f, 0.04f, 0.03f, 1f),
            motionBlurIntensity = 0.28f,
            motionBlurClamp = 0.05f,
            shadowDistance = 120f,
            shadowStrength = 0.85f,
            shadowBias = 0.04f,
            shadowNormalBias = 0.35f,
            aoIntensity = 0.42f,
            aoRadius = 0.32f
        };

        [SerializeField] private PostProcessPreset winterPreset = new PostProcessPreset
        {
            postExposure = 0.05f,
            contrast = 12f,
            colorFilter = new Color(0.92f, 0.97f, 1.05f, 1f),
            hueShift = -3f,
            saturation = -14f,
            temperature = -22f,
            tint = -4f,
            splitShadows = new Color(0.22f, 0.32f, 0.48f, 1f),
            splitHighlights = new Color(0.86f, 0.94f, 1.0f, 1f),
            splitBalance = -10f,
            lift = new Vector4(0.96f, 0.98f, 1.03f, -0.01f),
            gamma = new Vector4(0.98f, 1.0f, 1.03f, 0.0f),
            gain = new Vector4(0.96f, 0.99f, 1.04f, 0.01f),
            bloomThreshold = 0.88f,
            bloomIntensity = 0.52f,
            bloomScatter = 0.72f,
            bloomTint = new Color(0.85f, 0.93f, 1f, 1f),
            vignetteIntensity = 0.28f,
            vignetteSmoothness = 0.48f,
            vignetteColor = new Color(0.03f, 0.06f, 0.11f, 1f),
            motionBlurIntensity = 0.22f,
            motionBlurClamp = 0.04f,
            shadowDistance = 100f,
            shadowStrength = 0.72f,
            shadowBias = 0.05f,
            shadowNormalBias = 0.4f,
            aoIntensity = 0.48f,
            aoRadius = 0.36f
        };

        [SerializeField] private PostProcessPreset monsoonPreset = new PostProcessPreset
        {
            postExposure = -0.18f,
            contrast = 22f,
            colorFilter = new Color(0.84f, 0.90f, 0.96f, 1f),
            hueShift = 2f,
            saturation = -8f,
            temperature = -14f,
            tint = 6f,
            splitShadows = new Color(0.16f, 0.24f, 0.32f, 1f),
            splitHighlights = new Color(0.75f, 0.84f, 0.92f, 1f),
            splitBalance = -18f,
            lift = new Vector4(0.94f, 0.97f, 1.01f, -0.03f),
            gamma = new Vector4(0.95f, 0.98f, 1.01f, -0.02f),
            gain = new Vector4(0.92f, 0.96f, 1.0f, 0.0f),
            bloomThreshold = 0.78f,
            bloomIntensity = 0.75f,
            bloomScatter = 0.78f,
            bloomTint = new Color(0.80f, 0.88f, 1.0f, 1f),
            vignetteIntensity = 0.36f,
            vignetteSmoothness = 0.52f,
            vignetteColor = new Color(0.02f, 0.04f, 0.07f, 1f),
            motionBlurIntensity = 0.38f,
            motionBlurClamp = 0.06f,
            shadowDistance = 85f,
            shadowStrength = 0.55f,
            shadowBias = 0.05f,
            shadowNormalBias = 0.42f,
            aoIntensity = 0.55f,
            aoRadius = 0.4f
        };

        private VolumeProfile _runtimeProfile;
        private Tonemapping _tonemapping;
        private ColorAdjustments _colorAdjustments;
        private WhiteBalance _whiteBalance;
        private SplitToning _splitToning;
        private LiftGammaGain _liftGammaGain;
        private Bloom _bloom;
        private Vignette _vignette;
        private MotionBlur _motionBlur;

        private PostProcessPreset _currentState;
        private PostProcessPreset _targetState;
        private SeasonVisualPreset _currentPresetType = SeasonVisualPreset.Summer;
        private float _lightningFlashBoost;

        public SeasonVisualPreset CurrentPreset => _currentPresetType;
        public Volume ActiveVolume => postProcessVolume;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            EnsureSetup();
            ApplySeasonPreset(initialPreset, true);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            if (_runtimeProfile != null)
            {
                Destroy(_runtimeProfile);
                _runtimeProfile = null;
            }
        }

        private void Update()
        {
            if (_runtimeProfile == null) return;

            if (_lightningFlashBoost > 0.001f)
            {
                _lightningFlashBoost = Mathf.MoveTowards(_lightningFlashBoost, 0f, Time.deltaTime * 6.5f);
            }

            float t = 1f - Mathf.Exp(-Mathf.Max(0.1f, blendSpeed) * Time.deltaTime);
            _currentState = LerpPreset(_currentState, _targetState, t);
            PushStateToVolumeAndShadows(_currentState);
        }

        /// <summary>
        /// Ensures a global URP Volume, VolumeProfile, all cinematic overrides,
        /// directional sun light soft shadows, and camera post-processing flag are ready.
        /// </summary>
        public void EnsureSetup()
        {
            if (targetCamera == null)
                targetCamera = Camera.main;

            if (targetCamera != null)
            {
                var camData = targetCamera.GetUniversalAdditionalCameraData();
                if (camData != null)
                {
                    camData.renderPostProcessing = true;
                    if (enableAntialiasing)
                    {
                        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                        camData.antialiasingQuality = AntialiasingQuality.High;
                    }
                }
            }

            if (postProcessVolume == null)
                postProcessVolume = GetComponent<Volume>();

            if (postProcessVolume == null)
                postProcessVolume = FindFirstObjectByType<Volume>();

            if (postProcessVolume == null)
            {
                postProcessVolume = gameObject.AddComponent<Volume>();
            }

            postProcessVolume.isGlobal = true;
            postProcessVolume.priority = Mathf.Max(postProcessVolume.priority, 10f);
            postProcessVolume.weight = 1f;

            if (_runtimeProfile == null)
            {
                if (postProcessVolume.sharedProfile != null)
                    _runtimeProfile = Instantiate(postProcessVolume.sharedProfile);
                else
                    _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();

                _runtimeProfile.name = "HurricaneCinematicProfile (Runtime)";
                postProcessVolume.profile = _runtimeProfile;
            }

            _tonemapping = GetOrAddOverride<Tonemapping>();
            _tonemapping.active = true;
            _tonemapping.mode.Override(TonemappingMode.ACES);

            _colorAdjustments = GetOrAddOverride<ColorAdjustments>();
            _colorAdjustments.active = true;

            _whiteBalance = GetOrAddOverride<WhiteBalance>();
            _whiteBalance.active = true;

            _splitToning = GetOrAddOverride<SplitToning>();
            _splitToning.active = true;

            _liftGammaGain = GetOrAddOverride<LiftGammaGain>();
            _liftGammaGain.active = true;

            _bloom = GetOrAddOverride<Bloom>();
            _bloom.active = true;
            _bloom.highQualityFiltering.Override(true);

            _vignette = GetOrAddOverride<Vignette>();
            _vignette.active = true;
            _vignette.center.Override(new Vector2(0.5f, 0.5f));
            _vignette.rounded.Override(false);

            _motionBlur = GetOrAddOverride<MotionBlur>();
            _motionBlur.active = enableMotionBlur;
            _motionBlur.mode.Override(MotionBlurMode.CameraOnly);
            _motionBlur.quality.Override(motionBlurQuality);

            ResolveSunLight();
            ConfigureSoftShadows(directionalSunLight, _targetState.shadowStrength, _targetState.shadowBias, _targetState.shadowNormalBias, _targetState.shadowDistance);
        }

        public void ApplySeasonPreset(SeasonVisualPreset preset, bool instant = false)
        {
            EnsureSetup();
            _currentPresetType = preset;
            _targetState = GetPreset(preset);

            if (instant)
            {
                _currentState = _targetState;
                PushStateToVolumeAndShadows(_currentState);
                ConfigureURPScreenSpaceAO(_currentState.aoIntensity, _currentState.aoRadius);
            }
        }

        public void ApplySeasonPreset(string seasonName, bool instant = false)
        {
            if (string.IsNullOrEmpty(seasonName)) return;

            if (Enum.TryParse(seasonName, true, out SeasonVisualPreset parsed))
            {
                ApplySeasonPreset(parsed, instant);
            }
            else if (seasonName.IndexOf("winter", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ApplySeasonPreset(SeasonVisualPreset.Winter, instant);
            }
            else if (seasonName.IndexOf("monsoon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     seasonName.IndexOf("rain", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ApplySeasonPreset(SeasonVisualPreset.Monsoon, instant);
            }
            else
            {
                ApplySeasonPreset(SeasonVisualPreset.Summer, instant);
            }
        }

        public void ApplySeasonPreset(int seasonIndex, bool instant = false)
        {
            int clamped = Mathf.Clamp(seasonIndex, 0, 2);
            ApplySeasonPreset((SeasonVisualPreset)clamped, instant);
        }

        /// <summary>
        /// Triggers a brief exposure/bloom surge for Monsoon lightning flashes.
        /// </summary>
        public void TriggerLightningFlash(float intensity = 1.4f)
        {
            _lightningFlashBoost = Mathf.Max(_lightningFlashBoost, Mathf.Clamp(intensity, 0.2f, 3f));
        }

        /// <summary>
        /// Adjusts motion blur intensity dynamically (e.g., boosted while driving at high speed).
        /// </summary>
        public void SetDynamicSpeedMotionBlur(float normalizedVehicleSpeed)
        {
            if (_motionBlur == null) return;
            _motionBlur.active = enableMotionBlur;
            float baseBlur = _currentState.motionBlurIntensity;
            float boosted = Mathf.Clamp01(baseBlur + Mathf.Clamp01(normalizedVehicleSpeed) * 0.28f);
            _motionBlur.intensity.Override(boosted);
        }

        /// <summary>
        /// Configures soft shadows on the specified directional light and URP shadow distance.
        /// </summary>
        public void ConfigureSoftShadows(Light sunLight, float strength = 0.85f, float bias = 0.04f, float normalBias = 0.35f, float shadowDistance = 120f)
        {
            if (sunLight != null)
            {
                sunLight.shadows = LightShadows.Soft;
                sunLight.shadowStrength = Mathf.Clamp01(strength);
                sunLight.shadowBias = Mathf.Max(0f, bias);
                sunLight.shadowNormalBias = Mathf.Max(0f, normalBias);
                sunLight.shadowNearPlane = 0.2f;
                sunLight.shadowResolution = LightShadowResolution.VeryHigh;
            }

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urpAsset)
            {
                urpAsset.shadowDistance = Mathf.Max(20f, shadowDistance);
            }
        }

        /// <summary>
        /// Safely updates URP ScreenSpaceAmbientOcclusion renderer feature settings if present
        /// on the active UniversalRendererData, using reflection to avoid internal URP type access errors.
        /// </summary>
        public void ConfigureURPScreenSpaceAO(float intensity, float radius)
        {
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urpAsset))
                return;

            try
            {
                FieldInfo rendererListField = typeof(UniversalRenderPipelineAsset).GetField(
                    "m_RendererDataList",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                if (rendererListField == null) return;

                if (!(rendererListField.GetValue(urpAsset) is ScriptableRendererData[] renderers)) return;

                foreach (ScriptableRendererData rendererData in renderers)
                {
                    if (rendererData == null || rendererData.rendererFeatures == null) continue;
                    foreach (ScriptableRendererFeature feature in rendererData.rendererFeatures)
                    {
                        if (feature == null) continue;
                        if (!feature.GetType().Name.Contains("ScreenSpaceAmbientOcclusion")) continue;

                        FieldInfo settingsField = feature.GetType().GetField("m_Settings", BindingFlags.Instance | BindingFlags.NonPublic);
                        if (settingsField == null) continue;

                        object settingsObj = settingsField.GetValue(feature);
                        if (settingsObj == null) continue;

                        Type settingsType = settingsObj.GetType();
                        FieldInfo intensityField = settingsType.GetField("Intensity", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        FieldInfo radiusField = settingsType.GetField("Radius", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                        if (intensityField != null) intensityField.SetValue(settingsObj, Mathf.Clamp(intensity, 0f, 4f));
                        if (radiusField != null) radiusField.SetValue(settingsObj, Mathf.Clamp(radius, 0.05f, 5f));

                        settingsField.SetValue(feature, settingsObj);
                        feature.Create();
                    }
                }
            }
            catch (Exception)
            {
                // Non-fatal: some build stripped configurations may not expose internal renderer fields.
            }
        }

        private PostProcessPreset GetPreset(SeasonVisualPreset preset)
        {
            switch (preset)
            {
                case SeasonVisualPreset.Winter:
                    return winterPreset;
                case SeasonVisualPreset.Monsoon:
                    return monsoonPreset;
                default:
                    return summerPreset;
            }
        }

        private void PushStateToVolumeAndShadows(PostProcessPreset s)
        {
            if (_tonemapping != null)
                _tonemapping.mode.Override(TonemappingMode.ACES);

            if (_colorAdjustments != null)
            {
                _colorAdjustments.postExposure.Override(s.postExposure + _lightningFlashBoost);
                _colorAdjustments.contrast.Override(s.contrast);
                _colorAdjustments.colorFilter.Override(s.colorFilter);
                _colorAdjustments.hueShift.Override(s.hueShift);
                _colorAdjustments.saturation.Override(s.saturation);
            }

            if (_whiteBalance != null)
            {
                _whiteBalance.temperature.Override(s.temperature);
                _whiteBalance.tint.Override(s.tint);
            }

            if (_splitToning != null)
            {
                _splitToning.shadows.Override(s.splitShadows);
                _splitToning.highlights.Override(s.splitHighlights);
                _splitToning.balance.Override(s.splitBalance);
            }

            if (_liftGammaGain != null)
            {
                _liftGammaGain.lift.Override(s.lift);
                _liftGammaGain.gamma.Override(s.gamma);
                _liftGammaGain.gain.Override(s.gain);
            }

            if (_bloom != null)
            {
                _bloom.threshold.Override(s.bloomThreshold);
                _bloom.intensity.Override(s.bloomIntensity + _lightningFlashBoost * 0.4f);
                _bloom.scatter.Override(s.bloomScatter);
                _bloom.tint.Override(s.bloomTint);
            }

            if (_vignette != null)
            {
                _vignette.color.Override(s.vignetteColor);
                _vignette.intensity.Override(s.vignetteIntensity);
                _vignette.smoothness.Override(s.vignetteSmoothness);
            }

            if (_motionBlur != null)
            {
                _motionBlur.active = enableMotionBlur;
                _motionBlur.intensity.Override(s.motionBlurIntensity);
                _motionBlur.clamp.Override(s.motionBlurClamp);
            }

            ResolveSunLight();
            ConfigureSoftShadows(directionalSunLight, s.shadowStrength, s.shadowBias, s.shadowNormalBias, s.shadowDistance);
        }

        private void ResolveSunLight()
        {
            if (directionalSunLight != null) return;

            if (RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional)
            {
                directionalSunLight = RenderSettings.sun;
                return;
            }

            Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            foreach (Light l in lights)
            {
                if (l != null && l.type == LightType.Directional)
                {
                    directionalSunLight = l;
                    RenderSettings.sun = l;
                    break;
                }
            }
        }

        private T GetOrAddOverride<T>() where T : VolumeComponent
        {
            if (_runtimeProfile.TryGet(out T component))
                return component;

            return _runtimeProfile.Add<T>(true);
        }

        private static PostProcessPreset LerpPreset(PostProcessPreset a, PostProcessPreset b, float t)
        {
            return new PostProcessPreset
            {
                postExposure = Mathf.Lerp(a.postExposure, b.postExposure, t),
                contrast = Mathf.Lerp(a.contrast, b.contrast, t),
                colorFilter = Color.Lerp(a.colorFilter, b.colorFilter, t),
                hueShift = Mathf.Lerp(a.hueShift, b.hueShift, t),
                saturation = Mathf.Lerp(a.saturation, b.saturation, t),
                temperature = Mathf.Lerp(a.temperature, b.temperature, t),
                tint = Mathf.Lerp(a.tint, b.tint, t),
                splitShadows = Color.Lerp(a.splitShadows, b.splitShadows, t),
                splitHighlights = Color.Lerp(a.splitHighlights, b.splitHighlights, t),
                splitBalance = Mathf.Lerp(a.splitBalance, b.splitBalance, t),
                lift = Vector4.Lerp(a.lift, b.lift, t),
                gamma = Vector4.Lerp(a.gamma, b.gamma, t),
                gain = Vector4.Lerp(a.gain, b.gain, t),
                bloomThreshold = Mathf.Lerp(a.bloomThreshold, b.bloomThreshold, t),
                bloomIntensity = Mathf.Lerp(a.bloomIntensity, b.bloomIntensity, t),
                bloomScatter = Mathf.Lerp(a.bloomScatter, b.bloomScatter, t),
                bloomTint = Color.Lerp(a.bloomTint, b.bloomTint, t),
                vignetteIntensity = Mathf.Lerp(a.vignetteIntensity, b.vignetteIntensity, t),
                vignetteSmoothness = Mathf.Lerp(a.vignetteSmoothness, b.vignetteSmoothness, t),
                vignetteColor = Color.Lerp(a.vignetteColor, b.vignetteColor, t),
                motionBlurIntensity = Mathf.Lerp(a.motionBlurIntensity, b.motionBlurIntensity, t),
                motionBlurClamp = Mathf.Lerp(a.motionBlurClamp, b.motionBlurClamp, t),
                shadowDistance = Mathf.Lerp(a.shadowDistance, b.shadowDistance, t),
                shadowStrength = Mathf.Lerp(a.shadowStrength, b.shadowStrength, t),
                shadowBias = Mathf.Lerp(a.shadowBias, b.shadowBias, t),
                shadowNormalBias = Mathf.Lerp(a.shadowNormalBias, b.shadowNormalBias, t),
                aoIntensity = Mathf.Lerp(a.aoIntensity, b.aoIntensity, t),
                aoRadius = Mathf.Lerp(a.aoRadius, b.aoRadius, t)
            };
        }
    }
}
