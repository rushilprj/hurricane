using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hurricane.VFX
{
    /// <summary>
    /// Procedural, prefab-free pooled ParticleSystem manager for combat VFX
    /// (MuzzleFlash, BulletSpark, Explosion), vehicle surface VFX
    /// (TireSmoke, MudSplash, SnowSpray), and continuous weather VFX
    /// (Rain, Snow, SummerDust).
    /// </summary>
    [DisallowMultipleComponent]
    public class ParticleSimulationManager : MonoBehaviour
    {
        public static ParticleSimulationManager Instance { get; private set; }

        public enum EffectType
        {
            MuzzleFlash = 0,
            BulletSpark = 1,
            Explosion = 2,
            TireSmoke = 3,
            MudSplash = 4,
            SnowSpray = 5
        }

        public enum WeatherVFXType
        {
            None = 0,
            SummerDust = 1,
            Snow = 2,
            Rain = 3
        }

        private class PooledVFX
        {
            public GameObject root;
            public ParticleSystem primary;
            public ParticleSystem[] allSystems;
            public float returnTime;
        }

        private static readonly int BaseMapProp = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexProp = Shader.PropertyToID("_MainTex");
        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorProp = Shader.PropertyToID("_Color");
        private static readonly int SurfaceProp = Shader.PropertyToID("_Surface");
        private static readonly int BlendProp = Shader.PropertyToID("_Blend");

        [Header("Pool Sizing")]
        [SerializeField] private int muzzleFlashPoolSize = 8;
        [SerializeField] private int bulletSparkPoolSize = 12;
        [SerializeField] private int explosionPoolSize = 6;
        [SerializeField] private int tireEffectPoolSize = 12;

        [Header("Weather Tracking")]
        [SerializeField] private Transform weatherFollowTarget;
        [SerializeField] private WeatherVFXType initialWeatherVfx = WeatherVFXType.SummerDust;
        [SerializeField, Range(0f, 1f)] private float initialWeatherIntensity = 0.65f;

        private readonly Dictionary<EffectType, Queue<PooledVFX>> _pools = new Dictionary<EffectType, Queue<PooledVFX>>();
        private readonly List<PooledVFX> _activeOneShots = new List<PooledVFX>();

        private Texture2D _softCircleTex;
        private Texture2D _sparkStreakTex;
        private Material _additiveSoftMat;
        private Material _alphaSoftMat;
        private Material _additiveStreakMat;
        private Material _alphaStreakMat;

        private ParticleSystem _rainSystem;
        private ParticleSystem _snowSystem;
        private ParticleSystem _summerDustSystem;

        private WeatherVFXType _currentWeather = WeatherVFXType.None;
        private float _currentWeatherIntensity = 1f;

        public WeatherVFXType CurrentWeatherVFX => _currentWeather;

        public static ParticleSimulationManager GetOrCreate()
        {
            if (Instance != null) return Instance;
            ParticleSimulationManager existing = FindFirstObjectByType<ParticleSimulationManager>();
            if (existing != null) return existing;

            GameObject go = new GameObject("ParticleSimulationManager");
            return go.AddComponent<ParticleSimulationManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            BuildProceduralAssets();
            WarmPools();
            BuildWeatherSystems();

            SetWeatherParticles(initialWeatherVfx, initialWeatherIntensity);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            DestroySafe(_softCircleTex);
            DestroySafe(_sparkStreakTex);
            DestroySafe(_additiveSoftMat);
            DestroySafe(_alphaSoftMat);
            DestroySafe(_additiveStreakMat);
            DestroySafe(_alphaStreakMat);
        }

        private void Update()
        {
            float now = Time.time;
            for (int i = _activeOneShots.Count - 1; i >= 0; i--)
            {
                PooledVFX entry = _activeOneShots[i];
                if (entry.root == null)
                {
                    _activeOneShots.RemoveAt(i);
                    continue;
                }

                if (now >= entry.returnTime)
                {
                    entry.root.SetActive(false);
                    _activeOneShots.RemoveAt(i);
                }
            }
        }

        private void LateUpdate()
        {
            if (weatherFollowTarget == null && Camera.main != null)
                weatherFollowTarget = Camera.main.transform;

            if (weatherFollowTarget == null) return;

            Vector3 camPos = weatherFollowTarget.position;
            Vector3 forwardFlat = Vector3.ProjectOnPlane(weatherFollowTarget.forward, Vector3.up).normalized;

            if (_rainSystem != null && _rainSystem.gameObject.activeSelf)
                _rainSystem.transform.position = camPos + forwardFlat * 8f + Vector3.up * 16f;

            if (_snowSystem != null && _snowSystem.gameObject.activeSelf)
                _snowSystem.transform.position = camPos + forwardFlat * 10f + Vector3.up * 14f;

            if (_summerDustSystem != null && _summerDustSystem.gameObject.activeSelf)
                _summerDustSystem.transform.position = camPos + forwardFlat * 6f + Vector3.up * 3f;
        }

        // ------------------------------------------------------------------
        // Public Combat & Vehicle VFX API
        // ------------------------------------------------------------------

        public void PlayMuzzleFlash(Vector3 position, Vector3 direction)
        {
            Quaternion rot = direction.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(direction.normalized)
                : Quaternion.identity;

            PooledVFX vfx = RentFromPool(EffectType.MuzzleFlash, position, rot, 0.35f);
            if (vfx == null) return;

            vfx.root.transform.localScale = Vector3.one;
            PlayAll(vfx);
        }

        public void PlayBulletSpark(Vector3 position, Vector3 normal)
        {
            Quaternion rot = normal.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(normal.normalized)
                : Quaternion.identity;

            PooledVFX vfx = RentFromPool(EffectType.BulletSpark, position, rot, 0.65f);
            if (vfx == null) return;

            vfx.root.transform.localScale = Vector3.one;
            PlayAll(vfx);
        }

        public void PlayExplosion(Vector3 position, float scale = 1f)
        {
            PooledVFX vfx = RentFromPool(EffectType.Explosion, position, Quaternion.identity, 3.2f);
            if (vfx == null) return;

            float s = Mathf.Max(0.25f, scale);
            vfx.root.transform.localScale = Vector3.one * s;
            PlayAll(vfx);
        }

        public void PlayTireSmoke(Vector3 position, float intensity = 1f)
        {
            PooledVFX vfx = RentFromPool(EffectType.TireSmoke, position, Quaternion.identity, 1.8f);
            if (vfx == null) return;

            float s = Mathf.Clamp(intensity, 0.3f, 2f);
            vfx.root.transform.localScale = Vector3.one * s;
            PlayAll(vfx);
        }

        public void PlayMudSplash(Vector3 position, float intensity = 1f)
        {
            PooledVFX vfx = RentFromPool(EffectType.MudSplash, position, Quaternion.identity, 1.3f);
            if (vfx == null) return;

            float s = Mathf.Clamp(intensity, 0.3f, 2f);
            vfx.root.transform.localScale = Vector3.one * s;
            PlayAll(vfx);
        }

        public void PlaySnowSpray(Vector3 position, float intensity = 1f)
        {
            PooledVFX vfx = RentFromPool(EffectType.SnowSpray, position, Quaternion.identity, 1.4f);
            if (vfx == null) return;

            float s = Mathf.Clamp(intensity, 0.3f, 2f);
            vfx.root.transform.localScale = Vector3.one * s;
            PlayAll(vfx);
        }

        /// <summary>
        /// Automatically emits TireSmoke (Summer), SnowSpray (Winter), or MudSplash (Monsoon)
        /// based on the active weather state. Designed to hook directly into VehicleController's
        /// OnTireSkidOrSpray(Vector3 wheelPos, float slipIntensity) event.
        /// </summary>
        public void PlaySurfaceTireSpray(Vector3 position, float slipIntensity)
        {
            switch (_currentWeather)
            {
                case WeatherVFXType.Rain:
                    PlayMudSplash(position, slipIntensity);
                    break;
                case WeatherVFXType.Snow:
                    PlaySnowSpray(position, slipIntensity);
                    break;
                default:
                    PlayTireSmoke(position, slipIntensity);
                    break;
            }
        }

        // ------------------------------------------------------------------
        // Public Weather VFX API
        // ------------------------------------------------------------------

        public void SetWeatherParticles(WeatherVFXType weatherType, float intensity = 1f)
        {
            _currentWeather = weatherType;
            _currentWeatherIntensity = Mathf.Clamp01(intensity);

            UpdateWeatherSystem(_rainSystem, weatherType == WeatherVFXType.Rain, 950f * _currentWeatherIntensity);
            UpdateWeatherSystem(_snowSystem, weatherType == WeatherVFXType.Snow, 360f * _currentWeatherIntensity);
            UpdateWeatherSystem(_summerDustSystem, weatherType == WeatherVFXType.SummerDust, 85f * _currentWeatherIntensity);
        }

        public void SetWeatherParticles(string seasonName, float intensity = 1f)
        {
            if (string.IsNullOrEmpty(seasonName))
            {
                StopAllWeatherParticles();
                return;
            }

            if (seasonName.IndexOf("monsoon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                seasonName.IndexOf("rain", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                SetWeatherParticles(WeatherVFXType.Rain, intensity);
            }
            else if (seasonName.IndexOf("winter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     seasonName.IndexOf("snow", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                SetWeatherParticles(WeatherVFXType.Snow, intensity);
            }
            else if (seasonName.IndexOf("summer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     seasonName.IndexOf("dust", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                SetWeatherParticles(WeatherVFXType.SummerDust, intensity);
            }
            else
            {
                StopAllWeatherParticles();
            }
        }

        public void SetWeatherParticles(int seasonIndex, float intensity = 1f)
        {
            switch (seasonIndex)
            {
                case 0:
                    SetWeatherParticles(WeatherVFXType.SummerDust, intensity);
                    break;
                case 1:
                    SetWeatherParticles(WeatherVFXType.Snow, intensity);
                    break;
                case 2:
                    SetWeatherParticles(WeatherVFXType.Rain, intensity);
                    break;
                default:
                    StopAllWeatherParticles();
                    break;
            }
        }

        public void StopAllWeatherParticles()
        {
            SetWeatherParticles(WeatherVFXType.None, 0f);
        }

        // ------------------------------------------------------------------
        // Pool Management
        // ------------------------------------------------------------------

        private void WarmPools()
        {
            CreatePool(EffectType.MuzzleFlash, muzzleFlashPoolSize);
            CreatePool(EffectType.BulletSpark, bulletSparkPoolSize);
            CreatePool(EffectType.Explosion, explosionPoolSize);
            CreatePool(EffectType.TireSmoke, tireEffectPoolSize);
            CreatePool(EffectType.MudSplash, tireEffectPoolSize);
            CreatePool(EffectType.SnowSpray, tireEffectPoolSize);
        }

        private void CreatePool(EffectType type, int count)
        {
            Queue<PooledVFX> queue = new Queue<PooledVFX>(count);
            for (int i = 0; i < count; i++)
            {
                PooledVFX item = CreateEffectInstance(type, i);
                item.root.SetActive(false);
                queue.Enqueue(item);
            }
            _pools[type] = queue;
        }

        private PooledVFX RentFromPool(EffectType type, Vector3 position, Quaternion rotation, float duration)
        {
            if (!_pools.TryGetValue(type, out Queue<PooledVFX> queue) || queue.Count == 0)
                return null;

            PooledVFX item = queue.Dequeue();
            queue.Enqueue(item);

            item.root.transform.SetPositionAndRotation(position, rotation);
            item.root.SetActive(true);
            item.returnTime = Time.time + duration;

            if (!_activeOneShots.Contains(item))
                _activeOneShots.Add(item);

            return item;
        }

        private static void PlayAll(PooledVFX vfx)
        {
            for (int i = 0; i < vfx.allSystems.Length; i++)
            {
                ParticleSystem ps = vfx.allSystems[i];
                if (ps == null) continue;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Play(true);
            }
        }

        private static void UpdateWeatherSystem(ParticleSystem ps, bool active, float rateOverTime)
        {
            if (ps == null) return;

            if (active && rateOverTime > 0.1f)
            {
                if (!ps.gameObject.activeSelf)
                    ps.gameObject.SetActive(true);

                var emission = ps.emission;
                emission.enabled = true;
                emission.rateOverTime = rateOverTime;

                if (!ps.isPlaying)
                    ps.Play(true);
            }
            else
            {
                if (ps.isPlaying)
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);

                if (ps.gameObject.activeSelf && ps.particleCount == 0)
                    ps.gameObject.SetActive(false);
            }
        }

        // ------------------------------------------------------------------
        // Procedural Texture & Material Creation
        // ------------------------------------------------------------------

        private void BuildProceduralAssets()
        {
            _softCircleTex = CreateSoftCircleTexture(64);
            _sparkStreakTex = CreateSparkStreakTexture(32, 64);

            Shader urpParticleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (urpParticleShader == null) urpParticleShader = Shader.Find("Particles/Standard Unlit");
            if (urpParticleShader == null) urpParticleShader = Shader.Find("Sprites/Default");

            _additiveSoftMat = CreateParticleMaterial(urpParticleShader, _softCircleTex, true, "Hurricane_Particle_AdditiveSoft");
            _alphaSoftMat = CreateParticleMaterial(urpParticleShader, _softCircleTex, false, "Hurricane_Particle_AlphaSoft");
            _additiveStreakMat = CreateParticleMaterial(urpParticleShader, _sparkStreakTex, true, "Hurricane_Particle_AdditiveStreak");
            _alphaStreakMat = CreateParticleMaterial(urpParticleShader, _sparkStreakTex, false, "Hurricane_Particle_AlphaStreak");
        }

        private static Texture2D CreateSoftCircleTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ProcSoftCircle",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };

            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(1f - r);
                    alpha = alpha * alpha * (3f - 2f * alpha);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateSparkStreakTexture(int width, int height)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "ProcSparkStreak",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };

            Color[] pixels = new Color[width * height];
            float hx = (width - 1) * 0.5f;
            float hy = (height - 1) * 0.5f;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float dx = (x - hx) / hx;
                    float dy = (y - hy) / hy;
                    float core = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx * 2.2f + dy * dy * 0.85f));
                    float alpha = Mathf.Pow(core, 1.8f);
                    pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Material CreateParticleMaterial(Shader shader, Texture2D tex, bool additive, string matName)
        {
            Material mat = new Material(shader)
            {
                name = matName,
                hideFlags = HideFlags.DontSave
            };

            if (mat.HasProperty(BaseMapProp)) mat.SetTexture(BaseMapProp, tex);
            if (mat.HasProperty(MainTexProp)) mat.SetTexture(MainTexProp, tex);
            if (mat.HasProperty(BaseColorProp)) mat.SetColor(BaseColorProp, Color.white);
            if (mat.HasProperty(ColorProp)) mat.SetColor(ColorProp, Color.white);

            // Configure URP Particles/Unlit transparent + additive/alpha blend
            if (mat.HasProperty(SurfaceProp)) mat.SetFloat(SurfaceProp, 1f);
            if (mat.HasProperty(BlendProp)) mat.SetFloat(BlendProp, additive ? 2f : 0f);

            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive)
                mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");

            mat.renderQueue = 3000;
            return mat;
        }

        // ------------------------------------------------------------------
        // Procedural ParticleSystem Builders
        // ------------------------------------------------------------------

        private PooledVFX CreateEffectInstance(EffectType type, int index)
        {
            GameObject root = new GameObject($"VFX_{type}_{index}");
            root.transform.SetParent(transform, false);

            switch (type)
            {
                case EffectType.MuzzleFlash:
                    return BuildMuzzleFlash(root);
                case EffectType.BulletSpark:
                    return BuildBulletSpark(root);
                case EffectType.Explosion:
                    return BuildExplosion(root);
                case EffectType.TireSmoke:
                    return BuildTireSmoke(root);
                case EffectType.MudSplash:
                    return BuildMudSplash(root);
                case EffectType.SnowSpray:
                    return BuildSnowSpray(root);
                default:
                    return BuildBulletSpark(root);
            }
        }

        private PooledVFX BuildMuzzleFlash(GameObject root)
        {
            ParticleSystem ps = ConfigureBaseSystem(root, 0.14f, false, 16, ParticleSystemSimulationSpace.World);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.88f, 0.42f, 1f), new Color(1f, 0.48f, 0.12f, 1f));

            var emission = ps.emission;
            emission.enabled = true;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 8) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 22f;
            shape.radius = 0.03f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaFadeGradient(new Color(1f, 0.85f, 0.35f, 1f), new Color(1f, 0.3f, 0.05f, 0f));

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.1f));

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _additiveSoftMat;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;

            return new PooledVFX { root = root, primary = ps, allSystems = new[] { ps } };
        }

        private PooledVFX BuildBulletSpark(GameObject root)
        {
            ParticleSystem ps = ConfigureBaseSystem(root, 0.45f, false, 24, ParticleSystemSimulationSpace.World);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 16f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.15f);
            main.gravityModifier = 1.6f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.92f, 0.55f, 1f), new Color(1f, 0.5f, 0.15f, 1f));

            var emission = ps.emission;
            emission.enabled = true;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 48f;
            shape.radius = 0.04f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaFadeGradient(new Color(1f, 0.9f, 0.5f, 1f), new Color(1f, 0.35f, 0.05f, 0f));

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _additiveStreakMat;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.08f;
            renderer.lengthScale = 2.4f;

            return new PooledVFX { root = root, primary = ps, allSystems = new[] { ps } };
        }

        private PooledVFX BuildExplosion(GameObject root)
        {
            // 1. Fireball
            GameObject fireObj = new GameObject("Fireball");
            fireObj.transform.SetParent(root.transform, false);
            ParticleSystem fire = ConfigureBaseSystem(fireObj, 0.9f, false, 35, ParticleSystemSimulationSpace.World);
            var fMain = fire.main;
            fMain.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            fMain.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 8.5f);
            fMain.startSize = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
            fMain.scalingMode = ParticleSystemScalingMode.Hierarchy;

            var fEmission = fire.emission;
            fEmission.enabled = true;
            fEmission.SetBursts(new[] { new ParticleSystem.Burst(0f, 22) });

            var fShape = fire.shape;
            fShape.enabled = true;
            fShape.shapeType = ParticleSystemShapeType.Sphere;
            fShape.radius = 0.6f;

            var fCol = fire.colorOverLifetime;
            fCol.enabled = true;
            fCol.color = MakeFireballGradient();

            var fSize = fire.sizeOverLifetime;
            fSize.enabled = true;
            fSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.4f, 1f, 1.4f));

            fire.GetComponent<ParticleSystemRenderer>().sharedMaterial = _additiveSoftMat;

            // 2. Smoke Plume
            GameObject smokeObj = new GameObject("Smoke");
            smokeObj.transform.SetParent(root.transform, false);
            ParticleSystem smoke = ConfigureBaseSystem(smokeObj, 2.4f, false, 40, ParticleSystemSimulationSpace.World);
            var sMain = smoke.main;
            sMain.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.5f);
            sMain.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 5.5f);
            sMain.startSize = new ParticleSystem.MinMaxCurve(2.0f, 4.4f);
            sMain.gravityModifier = -0.25f;
            sMain.scalingMode = ParticleSystemScalingMode.Hierarchy;

            var sEmission = smoke.emission;
            sEmission.enabled = true;
            sEmission.SetBursts(new[] { new ParticleSystem.Burst(0.05f, 24) });

            var sShape = smoke.shape;
            sShape.enabled = true;
            sShape.shapeType = ParticleSystemShapeType.Sphere;
            sShape.radius = 1.0f;

            var sCol = smoke.colorOverLifetime;
            sCol.enabled = true;
            sCol.color = MakeAlphaFadeGradient(new Color(0.22f, 0.20f, 0.19f, 0.78f), new Color(0.14f, 0.14f, 0.15f, 0f));

            var sSize = smoke.sizeOverLifetime;
            sSize.enabled = true;
            sSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.55f, 1f, 1.65f));

            smoke.GetComponent<ParticleSystemRenderer>().sharedMaterial = _alphaSoftMat;

            // 3. Flying Debris & Sparks
            GameObject debrisObj = new GameObject("Debris");
            debrisObj.transform.SetParent(root.transform, false);
            ParticleSystem debris = ConfigureBaseSystem(debrisObj, 1.6f, false, 45, ParticleSystemSimulationSpace.World);
            var dMain = debris.main;
            dMain.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            dMain.startSpeed = new ParticleSystem.MinMaxCurve(8f, 22f);
            dMain.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.32f);
            dMain.gravityModifier = 2.2f;
            dMain.scalingMode = ParticleSystemScalingMode.Hierarchy;

            var dEmission = debris.emission;
            dEmission.enabled = true;
            dEmission.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });

            var dShape = debris.shape;
            dShape.enabled = true;
            dShape.shapeType = ParticleSystemShapeType.Hemisphere;
            dShape.radius = 0.5f;

            var dCol = debris.colorOverLifetime;
            dCol.enabled = true;
            dCol.color = MakeAlphaFadeGradient(new Color(1f, 0.72f, 0.25f, 1f), new Color(0.2f, 0.15f, 0.12f, 0f));

            var dRenderer = debris.GetComponent<ParticleSystemRenderer>();
            dRenderer.sharedMaterial = _additiveStreakMat;
            dRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            dRenderer.velocityScale = 0.06f;
            dRenderer.lengthScale = 2.2f;

            return new PooledVFX
            {
                root = root,
                primary = fire,
                allSystems = new[] { fire, smoke, debris }
            };
        }

        private PooledVFX BuildTireSmoke(GameObject root)
        {
            ParticleSystem ps = ConfigureBaseSystem(root, 1.4f, false, 20, ParticleSystemSimulationSpace.World);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.75f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
            main.gravityModifier = -0.12f;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            var emission = ps.emission;
            emission.enabled = true;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 5) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.22f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaFadeGradient(new Color(0.84f, 0.84f, 0.86f, 0.48f), new Color(0.75f, 0.75f, 0.78f, 0f));

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.9f));

            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = _alphaSoftMat;
            return new PooledVFX { root = root, primary = ps, allSystems = new[] { ps } };
        }

        private PooledVFX BuildMudSplash(GameObject root)
        {
            ParticleSystem ps = ConfigureBaseSystem(root, 0.9f, false, 24, ParticleSystemSimulationSpace.World);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.36f);
            main.gravityModifier = 1.9f;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            var emission = ps.emission;
            emission.enabled = true;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 10) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.18f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaFadeGradient(new Color(0.36f, 0.28f, 0.20f, 0.85f), new Color(0.28f, 0.22f, 0.16f, 0f));

            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = _alphaSoftMat;
            return new PooledVFX { root = root, primary = ps, allSystems = new[] { ps } };
        }

        private PooledVFX BuildSnowSpray(GameObject root)
        {
            ParticleSystem ps = ConfigureBaseSystem(root, 1.1f, false, 24, ParticleSystemSimulationSpace.World);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.55f);
            main.gravityModifier = 0.85f;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            var emission = ps.emission;
            emission.enabled = true;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 10) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 42f;
            shape.radius = 0.2f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaFadeGradient(new Color(0.92f, 0.96f, 1f, 0.82f), new Color(0.88f, 0.94f, 1f, 0f));

            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = _alphaSoftMat;
            return new PooledVFX { root = root, primary = ps, allSystems = new[] { ps } };
        }

        private void BuildWeatherSystems()
        {
            // 1. Rain
            GameObject rainObj = new GameObject("Weather_Rain");
            rainObj.transform.SetParent(transform, false);
            _rainSystem = ConfigureBaseSystem(rainObj, 2.0f, true, 1800, ParticleSystemSimulationSpace.World);
            var rMain = _rainSystem.main;
            rMain.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.15f);
            rMain.startSpeed = new ParticleSystem.MinMaxCurve(26f, 34f);
            rMain.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.11f);
            rMain.startColor = new Color(0.74f, 0.84f, 0.95f, 0.42f);

            var rShape = _rainSystem.shape;
            rShape.enabled = true;
            rShape.shapeType = ParticleSystemShapeType.Box;
            rShape.scale = new Vector3(44f, 1f, 44f);
            _rainSystem.transform.rotation = Quaternion.Euler(96f, 12f, 0f);

            var rRenderer = _rainSystem.GetComponent<ParticleSystemRenderer>();
            rRenderer.sharedMaterial = _alphaStreakMat;
            rRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            rRenderer.velocityScale = 0.045f;
            rRenderer.lengthScale = 4.5f;
            rainObj.SetActive(false);

            // 2. Snow
            GameObject snowObj = new GameObject("Weather_Snow");
            snowObj.transform.SetParent(transform, false);
            _snowSystem = ConfigureBaseSystem(snowObj, 5.0f, true, 1400, ParticleSystemSimulationSpace.World);
            var sMain = _snowSystem.main;
            sMain.startLifetime = new ParticleSystem.MinMaxCurve(4.2f, 6.2f);
            sMain.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
            sMain.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.22f);
            sMain.startColor = new Color(0.94f, 0.97f, 1f, 0.78f);

            var sShape = _snowSystem.shape;
            sShape.enabled = true;
            sShape.shapeType = ParticleSystemShapeType.Box;
            sShape.scale = new Vector3(46f, 1f, 46f);
            _snowSystem.transform.rotation = Quaternion.Euler(92f, 8f, 0f);

            var sNoise = _snowSystem.noise;
            sNoise.enabled = true;
            sNoise.strength = 1.4f;
            sNoise.frequency = 0.45f;
            sNoise.scrollSpeed = 0.35f;

            _snowSystem.GetComponent<ParticleSystemRenderer>().sharedMaterial = _alphaSoftMat;
            snowObj.SetActive(false);

            // 3. Summer Dust
            GameObject dustObj = new GameObject("Weather_SummerDust");
            dustObj.transform.SetParent(transform, false);
            _summerDustSystem = ConfigureBaseSystem(dustObj, 6.0f, true, 400, ParticleSystemSimulationSpace.World);
            var dMain = _summerDustSystem.main;
            dMain.startLifetime = new ParticleSystem.MinMaxCurve(4.0f, 7.0f);
            dMain.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.85f);
            dMain.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
            dMain.startColor = new Color(1.0f, 0.90f, 0.68f, 0.28f);

            var dShape = _summerDustSystem.shape;
            dShape.enabled = true;
            dShape.shapeType = ParticleSystemShapeType.Box;
            dShape.scale = new Vector3(28f, 10f, 28f);

            var dNoise = _summerDustSystem.noise;
            dNoise.enabled = true;
            dNoise.strength = 0.65f;
            dNoise.frequency = 0.3f;

            _summerDustSystem.GetComponent<ParticleSystemRenderer>().sharedMaterial = _additiveSoftMat;
            dustObj.SetActive(false);
        }

        private static ParticleSystem ConfigureBaseSystem(
            GameObject go,
            float duration,
            bool loop,
            int maxParticles,
            ParticleSystemSimulationSpace space)
        {
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = duration;
            main.loop = loop;
            main.maxParticles = maxParticles;
            main.simulationSpace = space;

            var emission = ps.emission;
            emission.enabled = loop;

            return ps;
        }

        private static Gradient MakeAlphaFadeGradient(Color start, Color end)
        {
            Gradient g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(start, 0f),
                    new GradientColorKey(end, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(start.a, 0.12f),
                    new GradientAlphaKey(end.a, 1f)
                });
            return g;
        }

        private static Gradient MakeFireballGradient()
        {
            Gradient g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.95f, 0.68f), 0f),
                    new GradientColorKey(new Color(1f, 0.52f, 0.10f), 0.4f),
                    new GradientColorKey(new Color(0.35f, 0.12f, 0.05f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.85f, 0.45f),
                    new GradientAlphaKey(0f, 1f)
                });
            return g;
        }

        private static void DestroySafe(UnityEngine.Object obj)
        {
            if (obj != null)
                Destroy(obj);
        }
    }
}
