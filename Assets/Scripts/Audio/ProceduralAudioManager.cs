using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Hurricane.Audio
{
    /// <summary>
    /// Singleton procedural audio synthesizer that generates all SFX and looping audio clips
    /// at runtime with zero external audio asset dependencies (WebGL single-thread safe, no OnAudioFilterRead).
    /// </summary>
    [DisallowMultipleComponent]
    public class ProceduralAudioManager : MonoBehaviour
    {
        public static ProceduralAudioManager Instance { get; private set; }

        private const int SampleRate = 44100;

        [Header("Lifecycle & Pool")]
        [SerializeField] private bool persistAcrossScenes = true;
        [SerializeField, Range(4, 24)] private int oneShotPoolSize = 12;

        [Header("Volume Settings")]
        [SerializeField, Range(0f, 1f)] private float masterVolume = 1f;
        [SerializeField, Range(0f, 1f)] private float sfxVolume = 0.85f;
        [SerializeField] private bool isMuted = false;

        private readonly List<AudioSource> _oneShotPool = new List<AudioSource>();
        private int _nextPoolIndex = 0;

        private AudioSource _sirenSource;
        private AudioSource _engineSource;

        private AudioClip _pistolClip;
        private AudioClip _machineGunClip;
        private AudioClip _rocketClip;
        private AudioClip _explosionClip;
        private AudioClip _cashClip;
        private AudioClip _thunderClip;
        private AudioClip _uiClickClip;
        private AudioClip _sirenClip;
        private AudioClip _engineClip;

        private bool _sirenActive;
        private bool _inVehicle;
        private float _targetEngineVolume;
        private float _targetEnginePitch = 0.8f;
        private bool _webGLAudioUnlocked;

        public bool IsAudioUnlocked => _webGLAudioUnlocked;

        /// <summary>
        /// Returns the active ProceduralAudioManager instance, or creates one automatically if none exists.
        /// </summary>
        public static ProceduralAudioManager GetOrCreate()
        {
            if (Instance != null) return Instance;

            var existing = FindFirstObjectByType<ProceduralAudioManager>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }

            var go = new GameObject("ProceduralAudioManager");
            return go.AddComponent<ProceduralAudioManager>();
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

#if UNITY_WEBGL && !UNITY_EDITOR
            _webGLAudioUnlocked = false;
#else
            _webGLAudioUnlocked = true;
#endif

            InitializeAudioSources();
            SynthesizeAllClips();
        }

        private void Update()
        {
            if (!_webGLAudioUnlocked && HasUserGestureThisFrame())
            {
                EnsureWebGLAudioUnlocked();
            }

            UpdateContinuousSources(Time.deltaTime);
        }

        private void OnDestroy()
        {
            DestroyClipIfNotNull(ref _pistolClip);
            DestroyClipIfNotNull(ref _machineGunClip);
            DestroyClipIfNotNull(ref _rocketClip);
            DestroyClipIfNotNull(ref _explosionClip);
            DestroyClipIfNotNull(ref _cashClip);
            DestroyClipIfNotNull(ref _thunderClip);
            DestroyClipIfNotNull(ref _uiClickClip);
            DestroyClipIfNotNull(ref _sirenClip);
            DestroyClipIfNotNull(ref _engineClip);

            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void SetMasterVolume(float volume) => masterVolume = Mathf.Clamp01(volume);
        public void SetSfxVolume(float volume) => sfxVolume = Mathf.Clamp01(volume);
        public void SetMuted(bool muted) => isMuted = muted;

        /// <summary>
        /// Unlocks browser WebAudio on the first user gesture so looping engine/siren AudioSources
        /// are not muted by WebGL autoplay policies.
        /// </summary>
        public void EnsureWebGLAudioUnlocked()
        {
            if (_webGLAudioUnlocked) return;
            _webGLAudioUnlocked = true;

            if (AudioListener.pause)
            {
                AudioListener.pause = false;
            }

            // Trigger a zero-volume one-shot inside the user gesture to resume WebAudio context
            if (_uiClickClip != null)
            {
                AudioSource src = GetNextPoolSource();
                if (src != null)
                {
                    src.PlayOneShot(_uiClickClip, 0f);
                }
            }

            // Re-start active looping sources so the browser begins outputting them post-unlock
            if (_sirenActive && !isMuted && _sirenSource != null && _sirenClip != null)
            {
                _sirenSource.Stop();
                _sirenSource.clip = _sirenClip;
                _sirenSource.Play();
            }

            if (_inVehicle && !isMuted && _engineSource != null && _engineClip != null)
            {
                _engineSource.Stop();
                _engineSource.clip = _engineClip;
                _engineSource.Play();
            }
        }

        private static bool HasUserGestureThisFrame()
        {
            if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)
                return true;
            if (Pointer.current != null && Pointer.current.press.wasPressedThisFrame)
                return true;
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
                return true;
            return false;
        }

        public void PlayPistolShot() => PlayOneShot2D(_pistolClip, 0.72f, UnityEngine.Random.Range(0.95f, 1.06f));
        public void PlayPistolShot(Vector3 position) => PlayOneShot3D(_pistolClip, position, 0.8f, UnityEngine.Random.Range(0.95f, 1.06f), 45f);

        public void PlayMachineGunShot() => PlayOneShot2D(_machineGunClip, 0.62f, UnityEngine.Random.Range(0.94f, 1.08f));
        public void PlayMachineGunShot(Vector3 position) => PlayOneShot3D(_machineGunClip, position, 0.72f, UnityEngine.Random.Range(0.94f, 1.08f), 55f);

        public void PlayRocketLaunch() => PlayOneShot2D(_rocketClip, 0.82f, UnityEngine.Random.Range(0.96f, 1.04f));
        public void PlayRocketLaunch(Vector3 position) => PlayOneShot3D(_rocketClip, position, 0.9f, UnityEngine.Random.Range(0.96f, 1.04f), 75f);

        public void PlayExplosion() => PlayOneShot2D(_explosionClip, 0.95f, UnityEngine.Random.Range(0.92f, 1.05f));
        public void PlayExplosion(Vector3 position) => PlayOneShot3D(_explosionClip, position, 1.0f, UnityEngine.Random.Range(0.92f, 1.05f), 110f);

        public void PlayCashPickup() => PlayOneShot2D(_cashClip, 0.7f, 1f);
        public void PlayThunder() => PlayOneShot2D(_thunderClip, 0.78f, UnityEngine.Random.Range(0.9f, 1.08f));
        public void PlayUiClick() => PlayOneShot2D(_uiClickClip, 0.55f, UnityEngine.Random.Range(0.98f, 1.03f));

        /// <summary>
        /// Enables or disables the continuous looping police siren.
        /// </summary>
        public void SetPoliceSirenActive(bool active)
        {
            _sirenActive = active;
            if (_sirenSource == null || _sirenClip == null) return;

            if (active && !isMuted)
            {
                if (!_sirenSource.isPlaying)
                {
                    _sirenSource.clip = _sirenClip;
                    _sirenSource.Play();
                }
            }
            else if (!active && _sirenSource.isPlaying)
            {
                _sirenSource.Stop();
            }
        }

        /// <summary>
        /// Updates the continuous vehicle engine synthesizer based on whether the player is driving and normalized speed [0..1].
        /// </summary>
        public void UpdateVehicleEngine(bool inVehicle, float speedNormalized)
        {
            _inVehicle = inVehicle;
            float clampedSpeed = Mathf.Clamp01(speedNormalized);

            if (inVehicle && !isMuted)
            {
                _targetEnginePitch = Mathf.Lerp(0.75f, 2.15f, clampedSpeed);
                _targetEngineVolume = Mathf.Lerp(0.16f, 0.36f, clampedSpeed) * EffectiveVolume;

                if (_engineSource != null && _engineClip != null && !_engineSource.isPlaying)
                {
                    _engineSource.clip = _engineClip;
                    _engineSource.volume = 0f;
                    _engineSource.pitch = _targetEnginePitch;
                    _engineSource.Play();
                }
            }
            else
            {
                _targetEngineVolume = 0f;
            }
        }

        private float EffectiveVolume => isMuted ? 0f : masterVolume * sfxVolume;

        private void InitializeAudioSources()
        {
            for (int i = 0; i < oneShotPoolSize; i++)
            {
                var srcGo = new GameObject($"SFX_Pool_{i}");
                srcGo.transform.SetParent(transform, false);
                var src = srcGo.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;
                _oneShotPool.Add(src);
            }

            var sirenGo = new GameObject("PoliceSirenSource");
            sirenGo.transform.SetParent(transform, false);
            _sirenSource = sirenGo.AddComponent<AudioSource>();
            _sirenSource.playOnAwake = false;
            _sirenSource.loop = true;
            _sirenSource.spatialBlend = 0f;
            _sirenSource.volume = 0f;

            var engineGo = new GameObject("VehicleEngineSource");
            engineGo.transform.SetParent(transform, false);
            _engineSource = engineGo.AddComponent<AudioSource>();
            _engineSource.playOnAwake = false;
            _engineSource.loop = true;
            _engineSource.spatialBlend = 0f;
            _engineSource.volume = 0f;
        }

        private void UpdateContinuousSources(float dt)
        {
            if (_sirenSource != null)
            {
                float targetSirenVol = (_sirenActive && !isMuted) ? 0.28f * EffectiveVolume : 0f;
                _sirenSource.volume = Mathf.MoveTowards(_sirenSource.volume, targetSirenVol, dt * 1.5f);
                if (!_sirenActive && _sirenSource.isPlaying && _sirenSource.volume <= 0.001f)
                {
                    _sirenSource.Stop();
                }
            }

            if (_engineSource != null)
            {
                float targetVol = (_inVehicle && !isMuted) ? _targetEngineVolume : 0f;
                _engineSource.volume = Mathf.MoveTowards(_engineSource.volume, targetVol, dt * 2.5f);
                _engineSource.pitch = Mathf.Lerp(_engineSource.pitch, _targetEnginePitch, dt * 8f);

                if (!_inVehicle && _engineSource.isPlaying && _engineSource.volume <= 0.001f)
                {
                    _engineSource.Stop();
                }
            }
        }

        private AudioSource GetNextPoolSource()
        {
            if (_oneShotPool.Count == 0) return null;

            for (int i = 0; i < _oneShotPool.Count; i++)
            {
                int idx = (_nextPoolIndex + i) % _oneShotPool.Count;
                if (!_oneShotPool[idx].isPlaying)
                {
                    _nextPoolIndex = (idx + 1) % _oneShotPool.Count;
                    return _oneShotPool[idx];
                }
            }

            AudioSource fallback = _oneShotPool[_nextPoolIndex];
            _nextPoolIndex = (_nextPoolIndex + 1) % _oneShotPool.Count;
            return fallback;
        }

        private void PlayOneShot2D(AudioClip clip, float volumeScale, float pitch)
        {
            if (clip == null || isMuted || EffectiveVolume <= 0.001f) return;

            AudioSource src = GetNextPoolSource();
            if (src == null) return;

            src.transform.position = Vector3.zero;
            src.spatialBlend = 0f;
            src.pitch = pitch;
            src.PlayOneShot(clip, Mathf.Clamp01(volumeScale) * EffectiveVolume);
        }

        private void PlayOneShot3D(AudioClip clip, Vector3 position, float volumeScale, float pitch, float maxDistance)
        {
            if (clip == null || isMuted || EffectiveVolume <= 0.001f) return;

            AudioSource src = GetNextPoolSource();
            if (src == null) return;

            src.transform.position = position;
            src.spatialBlend = 1f;
            src.minDistance = 2f;
            src.maxDistance = maxDistance;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.pitch = pitch;
            src.PlayOneShot(clip, Mathf.Clamp01(volumeScale) * EffectiveVolume);
        }

        private void SynthesizeAllClips()
        {
            _pistolClip = CreatePistolClip();
            _machineGunClip = CreateMachineGunClip();
            _rocketClip = CreateRocketLaunchClip();
            _explosionClip = CreateExplosionClip();
            _cashClip = CreateCashPickupClip();
            _thunderClip = CreateThunderClip();
            _uiClickClip = CreateUiClickClip();
            _sirenClip = CreatePoliceSirenClip();
            _engineClip = CreateVehicleEngineClip();
        }

        private static AudioClip CreateClipFromSamples(string clipName, float[] samples)
        {
            var clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreatePistolClip()
        {
            float duration = 0.22f;
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[count];
            var rng = new System.Random(101);
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 24f);
                float freq = Mathf.Lerp(920f, 95f, Mathf.Clamp01(t / 0.06f));
                phase += 2f * Mathf.PI * freq / SampleRate;

                float punch = Mathf.Sin(phase) * Mathf.Exp(-t * 32f);
                float noise = ((float)rng.NextDouble() * 2f - 1f) * env;
                float sample = (punch * 0.55f + noise * 0.65f);
                samples[i] = Mathf.Clamp(sample, -1f, 1f);
            }

            return CreateClipFromSamples("Proc_Pistol", samples);
        }

        private static AudioClip CreateMachineGunClip()
        {
            float duration = 0.13f;
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[count];
            var rng = new System.Random(202);
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 36f);
                float freq = Mathf.Lerp(1250f, 160f, Mathf.Clamp01(t / 0.035f));
                phase += 2f * Mathf.PI * freq / SampleRate;

                float crack = Mathf.Sin(phase) * Mathf.Exp(-t * 42f);
                float noise = ((float)rng.NextDouble() * 2f - 1f) * env;
                samples[i] = Mathf.Clamp(crack * 0.5f + noise * 0.7f, -1f, 1f);
            }

            return CreateClipFromSamples("Proc_MachineGun", samples);
        }

        private static AudioClip CreateRocketLaunchClip()
        {
            float duration = 0.65f;
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[count];
            var rng = new System.Random(303);
            float lp = 0f;
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float norm = t / duration;
                float attack = Mathf.Clamp01(t / 0.03f);
                float env = attack * Mathf.Pow(1f - norm, 1.35f);

                float white = (float)rng.NextDouble() * 2f - 1f;
                lp = Mathf.Lerp(lp, white, 0.18f);

                float freq = Mathf.Lerp(140f, 65f, norm);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float rumble = Mathf.Sin(phase) * 0.35f;

                samples[i] = Mathf.Clamp((lp * 0.85f + rumble) * env, -1f, 1f);
            }

            return CreateClipFromSamples("Proc_RocketLaunch", samples);
        }

        private static AudioClip CreateExplosionClip()
        {
            float duration = 1.25f;
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[count];
            var rng = new System.Random(404);
            float lp = 0f;
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float norm = t / duration;
                float attack = Mathf.Clamp01(t / 0.008f);
                float env = attack * Mathf.Exp(-t * 3.4f);

                float white = (float)rng.NextDouble() * 2f - 1f;
                float cutoff = Mathf.Lerp(0.32f, 0.04f, norm);
                lp = Mathf.Lerp(lp, white, cutoff);

                float bassFreq = Mathf.Lerp(115f, 26f, Mathf.Clamp01(t / 0.35f));
                phase += 2f * Mathf.PI * bassFreq / SampleRate;
                float subBoom = Mathf.Sin(phase) * Mathf.Exp(-t * 4.8f) * 0.7f;

                samples[i] = Mathf.Clamp((lp * 1.15f + subBoom) * env, -1f, 1f);
            }

            return CreateClipFromSamples("Proc_Explosion", samples);
        }

        private static AudioClip CreateCashPickupClip()
        {
            float duration = 0.28f;
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[count];
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float freq = t < 0.09f ? 987.77f : 1318.51f; // B5 -> E6
                phase += 2f * Mathf.PI * freq / SampleRate;

                float localT = t < 0.09f ? t : (t - 0.09f);
                float env = Mathf.Clamp01(localT / 0.005f) * Mathf.Exp(-localT * 14f);
                float tone = Mathf.Sin(phase) * 0.7f + Mathf.Sin(phase * 2f) * 0.22f;

                samples[i] = Mathf.Clamp(tone * env * 0.8f, -1f, 1f);
            }

            return CreateClipFromSamples("Proc_CashPickup", samples);
        }

        private static AudioClip CreateThunderClip()
        {
            float duration = 2.2f;
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[count];
            var rng = new System.Random(505);
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float norm = t / duration;

                // Initial crack followed by rolling secondary swells
                float crackEnv = Mathf.Exp(-t * 6.5f) * 0.9f;
                float swell = (0.55f + 0.45f * Mathf.Sin(t * 7.5f)) * Mathf.Exp(-t * 1.4f);
                float env = Mathf.Clamp01(t / 0.02f) * Mathf.Max(crackEnv, swell) * (1f - norm * 0.4f);

                float white = (float)rng.NextDouble() * 2f - 1f;
                lp = Mathf.Lerp(lp, white, 0.045f);

                samples[i] = Mathf.Clamp(lp * 1.6f * env, -1f, 1f);
            }

            return CreateClipFromSamples("Proc_Thunder", samples);
        }

        private static AudioClip CreateUiClickClip()
        {
            float duration = 0.045f;
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[count];
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float norm = t / duration;
                float freq = Mathf.Lerp(1450f, 880f, norm);
                phase += 2f * Mathf.PI * freq / SampleRate;

                float env = Mathf.Sin(norm * Mathf.PI);
                samples[i] = Mathf.Clamp(Mathf.Sin(phase) * env * 0.65f, -1f, 1f);
            }

            return CreateClipFromSamples("Proc_UiClick", samples);
        }

        private static AudioClip CreatePoliceSirenClip()
        {
            // Seamless 1.4s wail cycle (two full cycles of 0.7s)
            float duration = 1.4f;
            int count = Mathf.RoundToInt(SampleRate * duration);
            float[] samples = new float[count];
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float norm = i / (float)count;
                float lfo = 0.5f - 0.5f * Mathf.Cos(norm * 2f * Mathf.PI * 2f);
                float freq = Mathf.Lerp(620f, 1180f, lfo);
                phase += 2f * Mathf.PI * freq / SampleRate;

                // Warm horn-like waveform (fundamental + soft odd harmonics)
                float s = Mathf.Sin(phase) * 0.7f + Mathf.Sin(phase * 3f) * 0.16f + Mathf.Sin(phase * 5f) * 0.06f;
                samples[i] = Mathf.Clamp(s * 0.65f, -1f, 1f);
            }

            return CreateClipFromSamples("Proc_PoliceSiren", samples);
        }

        private static AudioClip CreateVehicleEngineClip()
        {
            // Seamless integer-cycle engine hum (~55 Hz fundamental over ~0.4s -> 22 cycles)
            int cycles = 22;
            float baseFreq = 55f;
            int count = Mathf.RoundToInt(SampleRate * (cycles / baseFreq));
            float[] samples = new float[count];
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float phase = (i / (float)count) * cycles * 2f * Mathf.PI;
                float raw = Mathf.Sin(phase) * 0.60f
                          + Mathf.Sin(phase * 2f) * 0.30f
                          + Mathf.Sin(phase * 3f) * 0.15f
                          + Mathf.Sin(phase * 4f) * 0.08f;

                lp = Mathf.Lerp(lp, raw, 0.25f);
                samples[i] = Mathf.Clamp(lp * 0.7f, -1f, 1f);
            }

            return CreateClipFromSamples("Proc_VehicleEngine", samples);
        }

        private static void DestroyClipIfNotNull(ref AudioClip clip)
        {
            if (clip != null)
            {
                Destroy(clip);
                clip = null;
            }
        }
    }
}
