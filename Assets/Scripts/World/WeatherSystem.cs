using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Hurricane.World
{
    /// <summary>
    /// Supported dynamic season/weather states for Hurricane.
    /// </summary>
    public enum SeasonWeatherType
    {
        Summer = 0,
        Winter = 1,
        Monsoon = 2
    }

    /// <summary>
    /// Optional decoupled interface for graphics, VFX, and gameplay systems that react
    /// to continuous atmosphere updates from <see cref="WeatherSystem"/>.
    /// </summary>
    public interface IWeatherReactive
    {
        void OnWeatherAtmosphereUpdated(
            SeasonWeatherType weather,
            float wetness,
            float snow,
            float fogDensity,
            Color fogColor,
            Color sunColor,
            float sunIntensity);
    }

    /// <summary>
    /// Serializable atmosphere, lighting, surface, and wind preset for a single <see cref="SeasonWeatherType"/>.
    /// </summary>
    [Serializable]
    public struct WeatherPreset
    {
        public SeasonWeatherType weatherType;

        [Header("Sun & Shadows")]
        public Vector3 sunEulerAngles;
        public Color sunColor;
        [Min(0f)] public float sunIntensity;
        [Range(0f, 1f)] public float shadowStrength;
        [Range(0f, 0.2f)] public float shadowBias;
        [Range(0f, 2f)] public float shadowNormalBias;

        [Header("Fog & Ambient")]
        public Color fogColor;
        [Range(0f, 0.1f)] public float fogDensity;
        public Color ambientSkyColor;
        public Color ambientEquatorColor;
        public Color ambientGroundColor;
        [Range(0f, 2f)] public float ambientIntensity;

        [Header("Surface & Driving")]
        [Range(0f, 1f)] public float roadWetness;
        [Range(0f, 1f)] public float snowCoverage;
        [Range(0.1f, 1.5f)] public float roadGripMultiplier;

        [Header("Wind")]
        [Min(0f)] public float windStrength;
        public Vector2 windDirection;

        public static WeatherPreset CreateDefault(SeasonWeatherType type)
        {
            switch (type)
            {
                case SeasonWeatherType.Winter:
                    return new WeatherPreset
                    {
                        weatherType = SeasonWeatherType.Winter,
                        sunEulerAngles = new Vector3(26f, 162f, 0f),
                        sunColor = new Color(0.86f, 0.92f, 1.00f, 1f),
                        sunIntensity = 0.95f,
                        shadowStrength = 0.65f,
                        shadowBias = 0.04f,
                        shadowNormalBias = 0.45f,
                        fogColor = new Color(0.76f, 0.83f, 0.90f, 1f),
                        fogDensity = 0.0085f,
                        ambientSkyColor = new Color(0.62f, 0.72f, 0.84f, 1f),
                        ambientEquatorColor = new Color(0.55f, 0.62f, 0.70f, 1f),
                        ambientGroundColor = new Color(0.45f, 0.48f, 0.54f, 1f),
                        ambientIntensity = 1.05f,
                        roadWetness = 0.25f,
                        snowCoverage = 1.0f,
                        roadGripMultiplier = 0.50f,
                        windStrength = 0.45f,
                        windDirection = new Vector2(0.8f, 0.6f).normalized
                    };

                case SeasonWeatherType.Monsoon:
                    return new WeatherPreset
                    {
                        weatherType = SeasonWeatherType.Monsoon,
                        sunEulerAngles = new Vector3(36f, 195f, 0f),
                        sunColor = new Color(0.48f, 0.56f, 0.68f, 1f),
                        sunIntensity = 0.45f,
                        shadowStrength = 0.35f,
                        shadowBias = 0.05f,
                        shadowNormalBias = 0.50f,
                        fogColor = new Color(0.28f, 0.33f, 0.40f, 1f),
                        fogDensity = 0.0155f,
                        ambientSkyColor = new Color(0.30f, 0.36f, 0.45f, 1f),
                        ambientEquatorColor = new Color(0.24f, 0.28f, 0.34f, 1f),
                        ambientGroundColor = new Color(0.14f, 0.16f, 0.19f, 1f),
                        ambientIntensity = 0.85f,
                        roadWetness = 1.0f,
                        snowCoverage = 0.0f,
                        roadGripMultiplier = 0.65f,
                        windStrength = 0.90f,
                        windDirection = new Vector2(-0.85f, 0.52f).normalized
                    };

                case SeasonWeatherType.Summer:
                default:
                    return new WeatherPreset
                    {
                        weatherType = SeasonWeatherType.Summer,
                        sunEulerAngles = new Vector3(52f, 140f, 0f),
                        sunColor = new Color(1.00f, 0.95f, 0.84f, 1f),
                        sunIntensity = 1.45f,
                        shadowStrength = 0.85f,
                        shadowBias = 0.03f,
                        shadowNormalBias = 0.40f,
                        fogColor = new Color(0.76f, 0.86f, 0.96f, 1f),
                        fogDensity = 0.0022f,
                        ambientSkyColor = new Color(0.58f, 0.74f, 0.92f, 1f),
                        ambientEquatorColor = new Color(0.56f, 0.54f, 0.48f, 1f),
                        ambientGroundColor = new Color(0.28f, 0.24f, 0.20f, 1f),
                        ambientIntensity = 1.10f,
                        roadWetness = 0.0f,
                        snowCoverage = 0.0f,
                        roadGripMultiplier = 1.0f,
                        windStrength = 0.20f,
                        windDirection = new Vector2(1f, 0.2f).normalized
                    };
            }
        }
    }

    [Serializable]
    public class WeatherChangedUnityEvent : UnityEvent<SeasonWeatherType> { }

    [Serializable]
    public class AtmosphereUpdatedUnityEvent : UnityEvent<SeasonWeatherType, float, float, float, Color, Color, float> { }

    [Serializable]
    public class LightningFlashUnityEvent : UnityEvent<float> { }

    /// <summary>
    /// Central Dynamic Weather & Seasons controller (Summer, Winter, Monsoon) for Unity 6 / URP 17.5.
    /// Smoothly interpolates sun angle/color/intensity, soft shadows, RenderSettings fog & ambient lighting,
    /// road grip/wetness/snow coverage, and Monsoon lightning flashes with delayed thunder.
    /// Exposes clean C# events, UnityEvents, and <see cref="IWeatherReactive"/> hooks so graphics,
    /// VFX, and vehicle controllers can synchronize without tight coupling.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-40)]
    public class WeatherSystem : MonoBehaviour
    {
        public static WeatherSystem Instance { get; private set; }

        [Header("Initial & Cycle Settings")]
        [SerializeField] private SeasonWeatherType initialWeather = SeasonWeatherType.Summer;
        [SerializeField] private bool dontDestroyOnLoad = true;
        [SerializeField] private bool autoCycleEnabled = false;
        [SerializeField, Min(5f)] private float autoCycleIntervalSeconds = 120f;
        [SerializeField, Min(0.1f)] private float transitionDurationSeconds = 8f;

        [Header("Scene Lighting References (Auto-resolved if unassigned)")]
        [SerializeField] private Light sunLight;
        [SerializeField] private Light lightningFillLight;
        [SerializeField] private Graphic lightningScreenFlashGraphic;
        [SerializeField] private CanvasGroup lightningScreenFlashCanvasGroup;

        [Header("Season Presets")]
        [SerializeField] private WeatherPreset summerPreset = WeatherPreset.CreateDefault(SeasonWeatherType.Summer);
        [SerializeField] private WeatherPreset winterPreset = WeatherPreset.CreateDefault(SeasonWeatherType.Winter);
        [SerializeField] private WeatherPreset monsoonPreset = WeatherPreset.CreateDefault(SeasonWeatherType.Monsoon);

        [Header("Monsoon Lightning & Thunder")]
        [SerializeField] private bool enableMonsoonLightning = true;
        [SerializeField, Min(2f)] private float lightningMinInterval = 7f;
        [SerializeField, Min(3f)] private float lightningMaxInterval = 18f;
        [SerializeField, Min(0.5f)] private float lightningSunBoost = 4.5f;
        [SerializeField] private Color lightningFlashColor = new Color(0.84f, 0.91f, 1.0f, 1f);
        [SerializeField, Range(0f, 0.85f)] private float maxScreenFlashAlpha = 0.35f;
        [SerializeField, Min(0.1f)] private float lightningDecaySpeed = 7.5f;
        [SerializeField, Min(0f)] private float thunderMinDelay = 0.65f;
        [SerializeField, Min(0.1f)] private float thunderMaxDelay = 2.75f;
        [SerializeField] private AudioSource thunderAudioSource;
        [SerializeField] private AudioClip[] thunderClips;
        [SerializeField, Range(0f, 1f)] private float thunderVolume = 0.85f;

        [Header("Unity Events")]
        public WeatherChangedUnityEvent onWeatherChangedUnity = new WeatherChangedUnityEvent();
        public AtmosphereUpdatedUnityEvent onAtmosphereUpdatedUnity = new AtmosphereUpdatedUnityEvent();
        public LightningFlashUnityEvent onLightningFlashUnity = new LightningFlashUnityEvent();
        public UnityEvent onThunderUnity = new UnityEvent();

        private readonly List<IWeatherReactive> _listeners = new List<IWeatherReactive>();
        private readonly List<Coroutine> _activeThunderCoroutines = new List<Coroutine>();

        private WeatherPreset _fromPreset;
        private WeatherPreset _toPreset;
        private float _transitionElapsed;
        private float _cycleTimer;
        private float _nextLightningTimer;
        private float _lightningIntensity;
        private float _lightningBaseFillIntensity;
        private Coroutine _lightningCoroutine;

        /// <summary>Current active (or target once transitioned) weather season.</summary>
        public SeasonWeatherType CurrentWeather { get; private set; }

        /// <summary>Weather season currently being transitioned toward.</summary>
        public SeasonWeatherType TargetWeather { get; private set; }

        /// <summary>Normalized transition progress in [0, 1]. Equals 1 when settled.</summary>
        public float TransitionProgress { get; private set; } = 1f;

        /// <summary>True while interpolating between two weather presets.</summary>
        public bool IsTransitioning => TransitionProgress < 0.9999f;

        /// <summary>Whether automatic cycling through Summer -> Winter -> Monsoon is enabled.</summary>
        public bool AutoCycleEnabled
        {
            get => autoCycleEnabled;
            set => autoCycleEnabled = value;
        }

        /// <summary>Current interpolated road grip multiplier (1.0 Summer, ~0.65 Monsoon, ~0.50 Winter).</summary>
        public float RoadGripMultiplier { get; private set; } = 1f;

        /// <summary>Current interpolated road wetness in [0, 1].</summary>
        public float RoadWetness { get; private set; }

        /// <summary>Current interpolated snow coverage in [0, 1].</summary>
        public float SnowCoverage { get; private set; }

        /// <summary>Current interpolated exponential squared fog density.</summary>
        public float CurrentFogDensity { get; private set; }

        /// <summary>Current interpolated fog color.</summary>
        public Color CurrentFogColor { get; private set; }

        /// <summary>Current interpolated directional sun color (excluding transient lightning flash).</summary>
        public Color CurrentSunColor { get; private set; }

        /// <summary>Current interpolated directional sun intensity (excluding transient lightning flash).</summary>
        public float CurrentSunIntensity { get; private set; }

        /// <summary>Current interpolated sun Euler angles.</summary>
        public Vector3 CurrentSunEulerAngles { get; private set; }

        /// <summary>Current interpolated soft shadow strength.</summary>
        public float CurrentShadowStrength { get; private set; }

        /// <summary>Current interpolated wind strength.</summary>
        public float CurrentWindStrength { get; private set; }

        /// <summary>Current interpolated normalized wind direction (XZ plane).</summary>
        public Vector2 CurrentWindDirection { get; private set; }

        /// <summary>Current transient lightning flash intensity in [0, 1].</summary>
        public float LightningIntensity => _lightningIntensity;

        /// <summary>Fired whenever the weather season changes (immediately on SetWeather call).</summary>
        public event Action<SeasonWeatherType> OnWeatherChanged;

        /// <summary>Fired when a transition begins: (previousWeather, newWeather).</summary>
        public event Action<SeasonWeatherType, SeasonWeatherType> OnWeatherTransitionStarted;

        /// <summary>
        /// Fired every frame during transitions and on instant/initial sync:
        /// (weather, wetness, snow, fogDensity, fogColor, sunColor, sunIntensity).
        /// </summary>
        public event Action<SeasonWeatherType, float, float, float, Color, Color, float> OnAtmosphereUpdated;

        /// <summary>Fired during Monsoon lightning flashes with normalized flash intensity [0, 1].</summary>
        public event Action<float> OnLightningFlash;

        /// <summary>Fired after a lightning flash's thunder delay expires.</summary>
        public event Action OnThunder;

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

            EnsurePresetDefaults();
            ResolveSceneReferences();
            SetWeather(initialWeather, instant: true);
            ScheduleNextLightning();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if (autoCycleEnabled)
            {
                _cycleTimer += dt;
                if (_cycleTimer >= Mathf.Max(5f, autoCycleIntervalSeconds))
                {
                    _cycleTimer = 0f;
                    CycleWeather();
                }
            }

            if (IsTransitioning)
            {
                _transitionElapsed += dt;
                float duration = Mathf.Max(0.05f, transitionDurationSeconds);
                TransitionProgress = Mathf.Clamp01(_transitionElapsed / duration);
                float eased = Mathf.SmoothStep(0f, 1f, TransitionProgress);

                ApplyInterpolatedAtmosphere(eased);

                if (TransitionProgress >= 1f)
                {
                    CurrentWeather = TargetWeather;
                }
            }

            UpdateMonsoonLightning(dt);
        }

        /// <summary>
        /// Sets the active weather season, either smoothly interpolating over
        /// <see cref="transitionDurationSeconds"/> or snapping immediately when <paramref name="instant"/> is true.
        /// </summary>
        public void SetWeather(SeasonWeatherType weather, bool instant = false)
        {
            EnsurePresetDefaults();
            ResolveSceneReferences();

            SeasonWeatherType previous = CurrentWeather;
            bool weatherChanged = previous != weather || !IsInitializedState();

            _fromPreset = CaptureCurrentAsPreset();
            _toPreset = GetPreset(weather);
            TargetWeather = weather;
            _cycleTimer = 0f;

            if (instant)
            {
                CurrentWeather = weather;
                TransitionProgress = 1f;
                _transitionElapsed = transitionDurationSeconds;
                ApplyInterpolatedAtmosphere(1f);
            }
            else
            {
                CurrentWeather = weather;
                TransitionProgress = 0f;
                _transitionElapsed = 0f;
                ApplyInterpolatedAtmosphere(0f);
                OnWeatherTransitionStarted?.Invoke(previous, weather);
            }

            if (weather != SeasonWeatherType.Monsoon)
            {
                ClearTransientLightning();
            }
            else
            {
                ScheduleNextLightning();
            }

            if (weatherChanged)
            {
                OnWeatherChanged?.Invoke(weather);
                onWeatherChangedUnity?.Invoke(weather);
            }
        }

        /// <summary>
        /// Cycles to the next weather season: Summer -> Winter -> Monsoon -> Summer.
        /// </summary>
        public void CycleWeather()
        {
            SeasonWeatherType next = TargetWeather switch
            {
                SeasonWeatherType.Summer => SeasonWeatherType.Winter,
                SeasonWeatherType.Winter => SeasonWeatherType.Monsoon,
                _ => SeasonWeatherType.Summer
            };

            SetWeather(next, instant: false);
        }

        /// <summary>
        /// Triggers a multi-pulse lightning flash and schedules delayed thunder.
        /// Can be called automatically during Monsoon or manually for scripted events.
        /// </summary>
        public void TriggerLightningFlash()
        {
            if (_lightningCoroutine != null)
            {
                StopCoroutine(_lightningCoroutine);
            }
            _lightningCoroutine = StartCoroutine(LightningFlashRoutine());

            float minDelay = Mathf.Max(0f, thunderMinDelay);
            float maxDelay = Mathf.Max(minDelay, thunderMaxDelay);
            float delay = UnityEngine.Random.Range(minDelay, maxDelay);
            Coroutine thunderRoutine = StartCoroutine(DelayedThunderRoutine(delay));
            _activeThunderCoroutines.Add(thunderRoutine);
        }

        /// <summary>
        /// Registers a decoupled <see cref="IWeatherReactive"/> listener to receive atmosphere updates.
        /// </summary>
        public void RegisterWeatherListener(IWeatherReactive listener, bool notifyImmediately = true)
        {
            if (listener == null) return;
            if (!_listeners.Contains(listener))
            {
                _listeners.Add(listener);
            }

            if (notifyImmediately)
            {
                listener.OnWeatherAtmosphereUpdated(
                    TargetWeather,
                    RoadWetness,
                    SnowCoverage,
                    CurrentFogDensity,
                    CurrentFogColor,
                    CurrentSunColor,
                    CurrentSunIntensity);
            }
        }

        /// <summary>
        /// Unregisters an <see cref="IWeatherReactive"/> listener.
        /// </summary>
        public void UnregisterWeatherListener(IWeatherReactive listener)
        {
            if (listener == null) return;
            _listeners.Remove(listener);
        }

        /// <summary>
        /// Re-broadcasts the current atmosphere state to all subscribers and <see cref="IWeatherReactive"/> listeners.
        /// </summary>
        public void ForceNotifyAtmosphere()
        {
            NotifyAtmosphereSubscribers();
        }

        /// <summary>
        /// Assigns a specific directional sun light at runtime.
        /// </summary>
        public void SetDirectionalSunLight(Light directionalLight)
        {
            sunLight = directionalLight;
            ApplySunAndShadows();
        }

        /// <summary>
        /// Returns the configured preset for a given <see cref="SeasonWeatherType"/>.
        /// </summary>
        public WeatherPreset GetPreset(SeasonWeatherType weather)
        {
            return weather switch
            {
                SeasonWeatherType.Winter => winterPreset,
                SeasonWeatherType.Monsoon => monsoonPreset,
                _ => summerPreset
            };
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            sunLight = null;
            ResolveSceneReferences();
            ApplyInterpolatedAtmosphere(Mathf.SmoothStep(0f, 1f, TransitionProgress));
        }

        private void ResolveSceneReferences()
        {
            if (sunLight == null)
            {
                sunLight = RenderSettings.sun;
            }

            if (sunLight == null)
            {
                Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
                float bestIntensity = -1f;
                for (int i = 0; i < lights.Length; i++)
                {
                    Light candidate = lights[i];
                    if (candidate != null && candidate.type == LightType.Directional && candidate.intensity > bestIntensity)
                    {
                        bestIntensity = candidate.intensity;
                        sunLight = candidate;
                    }
                }
            }

            if (lightningFillLight != null)
            {
                _lightningBaseFillIntensity = lightningFillLight.intensity;
            }
        }

        private void EnsurePresetDefaults()
        {
            if (summerPreset.roadGripMultiplier <= 0f)
                summerPreset = WeatherPreset.CreateDefault(SeasonWeatherType.Summer);
            if (winterPreset.roadGripMultiplier <= 0f)
                winterPreset = WeatherPreset.CreateDefault(SeasonWeatherType.Winter);
            if (monsoonPreset.roadGripMultiplier <= 0f)
                monsoonPreset = WeatherPreset.CreateDefault(SeasonWeatherType.Monsoon);
        }

        private bool IsInitializedState()
        {
            return _toPreset.roadGripMultiplier > 0f;
        }

        private WeatherPreset CaptureCurrentAsPreset()
        {
            if (!IsInitializedState())
            {
                return GetPreset(initialWeather);
            }

            return new WeatherPreset
            {
                weatherType = CurrentWeather,
                sunEulerAngles = CurrentSunEulerAngles,
                sunColor = CurrentSunColor,
                sunIntensity = CurrentSunIntensity,
                shadowStrength = CurrentShadowStrength,
                shadowBias = sunLight != null ? sunLight.shadowBias : 0.04f,
                shadowNormalBias = sunLight != null ? sunLight.shadowNormalBias : 0.45f,
                fogColor = CurrentFogColor,
                fogDensity = CurrentFogDensity,
                ambientSkyColor = RenderSettings.ambientSkyColor,
                ambientEquatorColor = RenderSettings.ambientEquatorColor,
                ambientGroundColor = RenderSettings.ambientGroundColor,
                ambientIntensity = RenderSettings.ambientIntensity,
                roadWetness = RoadWetness,
                snowCoverage = SnowCoverage,
                roadGripMultiplier = RoadGripMultiplier,
                windStrength = CurrentWindStrength,
                windDirection = CurrentWindDirection
            };
        }

        private void ApplyInterpolatedAtmosphere(float t)
        {
            Quaternion fromRot = Quaternion.Euler(_fromPreset.sunEulerAngles);
            Quaternion toRot = Quaternion.Euler(_toPreset.sunEulerAngles);
            CurrentSunEulerAngles = Quaternion.Slerp(fromRot, toRot, t).eulerAngles;

            CurrentSunColor = Color.Lerp(_fromPreset.sunColor, _toPreset.sunColor, t);
            CurrentSunIntensity = Mathf.Lerp(_fromPreset.sunIntensity, _toPreset.sunIntensity, t);
            CurrentShadowStrength = Mathf.Lerp(_fromPreset.shadowStrength, _toPreset.shadowStrength, t);

            CurrentFogColor = Color.Lerp(_fromPreset.fogColor, _toPreset.fogColor, t);
            CurrentFogDensity = Mathf.Lerp(_fromPreset.fogDensity, _toPreset.fogDensity, t);

            RoadWetness = Mathf.Lerp(_fromPreset.roadWetness, _toPreset.roadWetness, t);
            SnowCoverage = Mathf.Lerp(_fromPreset.snowCoverage, _toPreset.snowCoverage, t);
            RoadGripMultiplier = Mathf.Lerp(_fromPreset.roadGripMultiplier, _toPreset.roadGripMultiplier, t);

            CurrentWindStrength = Mathf.Lerp(_fromPreset.windStrength, _toPreset.windStrength, t);
            Vector2 windDir = Vector2.Lerp(_fromPreset.windDirection, _toPreset.windDirection, t);
            CurrentWindDirection = windDir.sqrMagnitude > 0.0001f ? windDir.normalized : Vector2.right;

            // RenderSettings Fog & Ambient
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = CurrentFogColor;
            RenderSettings.fogDensity = CurrentFogDensity;

            ApplyAmbientLighting(t);
            ApplySunAndShadows(t);
            NotifyAtmosphereSubscribers();
        }

        private void ApplyAmbientLighting(float t)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            Color sky = Color.Lerp(_fromPreset.ambientSkyColor, _toPreset.ambientSkyColor, t);
            Color equator = Color.Lerp(_fromPreset.ambientEquatorColor, _toPreset.ambientEquatorColor, t);
            Color ground = Color.Lerp(_fromPreset.ambientGroundColor, _toPreset.ambientGroundColor, t);

            if (_lightningIntensity > 0.001f)
            {
                sky = Color.Lerp(sky, lightningFlashColor, _lightningIntensity * 0.65f);
                equator = Color.Lerp(equator, lightningFlashColor, _lightningIntensity * 0.35f);
            }

            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;
            RenderSettings.ambientIntensity = Mathf.Lerp(_fromPreset.ambientIntensity, _toPreset.ambientIntensity, t);
        }

        private void ApplySunAndShadows(float t = 1f)
        {
            if (sunLight == null) return;

            sunLight.transform.rotation = Quaternion.Euler(CurrentSunEulerAngles);
            sunLight.shadows = LightShadows.Soft;
            sunLight.shadowStrength = CurrentShadowStrength;
            sunLight.shadowBias = Mathf.Lerp(_fromPreset.shadowBias, _toPreset.shadowBias, t);
            sunLight.shadowNormalBias = Mathf.Lerp(_fromPreset.shadowNormalBias, _toPreset.shadowNormalBias, t);

            if (_lightningIntensity > 0.001f)
            {
                sunLight.color = Color.Lerp(CurrentSunColor, lightningFlashColor, _lightningIntensity);
                sunLight.intensity = CurrentSunIntensity + (_lightningIntensity * lightningSunBoost);
            }
            else
            {
                sunLight.color = CurrentSunColor;
                sunLight.intensity = CurrentSunIntensity;
            }
        }

        private void NotifyAtmosphereSubscribers()
        {
            SeasonWeatherType effectiveWeather = TargetWeather;

            OnAtmosphereUpdated?.Invoke(
                effectiveWeather,
                RoadWetness,
                SnowCoverage,
                CurrentFogDensity,
                CurrentFogColor,
                CurrentSunColor,
                CurrentSunIntensity);

            onAtmosphereUpdatedUnity?.Invoke(
                effectiveWeather,
                RoadWetness,
                SnowCoverage,
                CurrentFogDensity,
                CurrentFogColor,
                CurrentSunColor,
                CurrentSunIntensity);

            for (int i = _listeners.Count - 1; i >= 0; i--)
            {
                IWeatherReactive listener = _listeners[i];
                if (listener == null)
                {
                    _listeners.RemoveAt(i);
                    continue;
                }

                listener.OnWeatherAtmosphereUpdated(
                    effectiveWeather,
                    RoadWetness,
                    SnowCoverage,
                    CurrentFogDensity,
                    CurrentFogColor,
                    CurrentSunColor,
                    CurrentSunIntensity);
            }
        }

        private void UpdateMonsoonLightning(float dt)
        {
            if (_lightningIntensity > 0.001f)
            {
                _lightningIntensity = Mathf.MoveTowards(_lightningIntensity, 0f, dt * lightningDecaySpeed);
                ApplyLightningVisuals(_lightningIntensity);

                if (!IsTransitioning)
                {
                    ApplyAmbientLighting(1f);
                    ApplySunAndShadows(1f);
                }
            }

            if (!enableMonsoonLightning) return;
            if (TargetWeather != SeasonWeatherType.Monsoon || RoadWetness < 0.55f) return;

            _nextLightningTimer -= dt;
            if (_nextLightningTimer <= 0f)
            {
                ScheduleNextLightning();
                TriggerLightningFlash();
            }
        }

        private void ScheduleNextLightning()
        {
            float min = Mathf.Max(2f, lightningMinInterval);
            float max = Mathf.Max(min, lightningMaxInterval);
            _nextLightningTimer = UnityEngine.Random.Range(min, max);
        }

        private IEnumerator LightningFlashRoutine()
        {
            // Primary flash spike
            SetLightningIntensity(1f);
            yield return new WaitForSeconds(0.06f);

            // Brief dip
            SetLightningIntensity(0.22f);
            yield return new WaitForSeconds(0.05f);

            // Secondary flicker
            if (UnityEngine.Random.value > 0.3f)
            {
                SetLightningIntensity(0.82f);
                yield return new WaitForSeconds(0.07f);
            }

            _lightningCoroutine = null;
        }

        private IEnumerator DelayedThunderRoutine(float delay)
        {
            if (delay > 0f)
            {
                yield return new WaitForSeconds(delay);
            }

            PlayThunderAudio();
            OnThunder?.Invoke();
            onThunderUnity?.Invoke();
        }

        private void SetLightningIntensity(float intensity)
        {
            _lightningIntensity = Mathf.Clamp01(intensity);
            float eased = Mathf.SmoothStep(0f, 1f, TransitionProgress);
            ApplyLightningVisuals(_lightningIntensity);
            ApplyAmbientLighting(eased);
            ApplySunAndShadows(eased);

            OnLightningFlash?.Invoke(_lightningIntensity);
            onLightningFlashUnity?.Invoke(_lightningIntensity);
        }

        private void ApplyLightningVisuals(float intensity)
        {
            if (lightningFillLight != null)
            {
                lightningFillLight.intensity = _lightningBaseFillIntensity + intensity * (lightningSunBoost * 0.75f);
                lightningFillLight.color = lightningFlashColor;
            }

            float alpha = intensity * maxScreenFlashAlpha;
            if (lightningScreenFlashCanvasGroup != null)
            {
                lightningScreenFlashCanvasGroup.alpha = alpha;
            }

            if (lightningScreenFlashGraphic != null)
            {
                Color c = lightningScreenFlashGraphic.color;
                c.a = alpha;
                lightningScreenFlashGraphic.color = c;
            }
        }

        private void PlayThunderAudio()
        {
            if (thunderAudioSource == null) return;

            thunderAudioSource.pitch = UnityEngine.Random.Range(0.86f, 1.08f);

            if (thunderClips != null && thunderClips.Length > 0)
            {
                AudioClip clip = thunderClips[UnityEngine.Random.Range(0, thunderClips.Length)];
                if (clip != null)
                {
                    thunderAudioSource.PlayOneShot(clip, thunderVolume);
                    return;
                }
            }

            if (thunderAudioSource.clip != null)
            {
                thunderAudioSource.PlayOneShot(thunderAudioSource.clip, thunderVolume);
            }
        }

        private void ClearTransientLightning()
        {
            if (_lightningCoroutine != null)
            {
                StopCoroutine(_lightningCoroutine);
                _lightningCoroutine = null;
            }

            for (int i = 0; i < _activeThunderCoroutines.Count; i++)
            {
                if (_activeThunderCoroutines[i] != null)
                {
                    StopCoroutine(_activeThunderCoroutines[i]);
                }
            }
            _activeThunderCoroutines.Clear();

            _lightningIntensity = 0f;
            ApplyLightningVisuals(0f);
        }
    }
}
