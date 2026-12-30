using System;
using UnityEngine;

namespace Hurricane.Core
{
    /// <summary>
    /// Dual-target runtime configuration for WebGL (Desktop & Mobile Browser) and Android (Play Store).
    /// Manages platform detection, touch control preference, framerate, and sleep timeout.
    /// </summary>
    [DefaultExecutionOrder(-95)]
    public class PlatformRuntimeConfig : MonoBehaviour
    {
        private const string PrefUseTouchControls = "Hurricane_UseTouchControls";

        public static PlatformRuntimeConfig Instance { get; private set; }

        [Header("Runtime Platform Settings")]
        [SerializeField] private bool persistAcrossScenes = true;
        [SerializeField] private int mobileTargetFrameRate = 60;

        /// <summary>True when running in a WebGL build.</summary>
        public bool IsWebGL
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return true;
#else
                return Application.platform == RuntimePlatform.WebGLPlayer;
#endif
            }
        }

        /// <summary>True when running on Android.</summary>
        public bool IsAndroid
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return true;
#else
                return Application.platform == RuntimePlatform.Android;
#endif
            }
        }

        /// <summary>True on mobile devices and mobile web browsers.</summary>
        public bool IsMobilePlatform => Application.isMobilePlatform;

        /// <summary>Whether on-screen touch controls should be active.</summary>
        public bool UseTouchControls { get; private set; }

        /// <summary>Fired whenever UseTouchControls changes.</summary>
        public event Action<bool> OnTouchPreferenceChanged;

        /// <summary>
        /// Returns the active PlatformRuntimeConfig or creates one if missing.
        /// </summary>
        public static PlatformRuntimeConfig GetOrCreate()
        {
            if (Instance != null) return Instance;

            PlatformRuntimeConfig existing = FindFirstObjectByType<PlatformRuntimeConfig>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }

            GameObject go = new GameObject("PlatformRuntimeConfig");
            Instance = go.AddComponent<PlatformRuntimeConfig>();
            return Instance;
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

            ApplyPlatformDefaults();
        }

        private void ApplyPlatformDefaults()
        {
            if (IsAndroid || IsMobilePlatform)
            {
                Application.targetFrameRate = mobileTargetFrameRate;
            }

            if (IsAndroid)
            {
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
            }

            bool defaultTouch = IsAndroid || IsMobilePlatform;
            if (PlayerPrefs.HasKey(PrefUseTouchControls))
            {
                UseTouchControls = PlayerPrefs.GetInt(PrefUseTouchControls, defaultTouch ? 1 : 0) == 1;
            }
            else
            {
                UseTouchControls = defaultTouch;
            }
        }

        /// <summary>
        /// Sets whether touch controls are active and notifies listeners.
        /// </summary>
        public void SetUseTouchControls(bool useTouch)
        {
            if (UseTouchControls == useTouch) return;

            UseTouchControls = useTouch;
            PlayerPrefs.SetInt(PrefUseTouchControls, useTouch ? 1 : 0);
            PlayerPrefs.Save();
            OnTouchPreferenceChanged?.Invoke(UseTouchControls);
        }

        /// <summary>
        /// Toggles touch controls on/off at runtime (useful for Desktop/Mobile WebGL).
        /// </summary>
        public void ToggleTouchControls()
        {
            SetUseTouchControls(!UseTouchControls);
        }

        /// <summary>
        /// Toggles fullscreen mode (supported in WebGL browsers and Standalone).
        /// </summary>
        public void ToggleFullscreen()
        {
            Screen.fullScreen = !Screen.fullScreen;
        }
    }
}
