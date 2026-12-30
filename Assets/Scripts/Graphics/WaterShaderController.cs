using UnityEngine;

namespace Hurricane.Graphics
{
    /// <summary>
    /// Generates procedural seamless wave normal maps via ProceduralNoise and drives
    /// the Hurricane/Water URP shader on the attached MeshRenderer.
    /// </summary>
    [ExecuteAlways]
    public class WaterShaderController : MonoBehaviour
    {
        public static WaterShaderController Instance { get; private set; }

        private static readonly int NormalMapAId = Shader.PropertyToID("_NormalMapA");
        private static readonly int NormalMapBId = Shader.PropertyToID("_NormalMapB");
        private static readonly int ShallowColorId = Shader.PropertyToID("_ShallowColor");
        private static readonly int DeepColorId = Shader.PropertyToID("_DeepColor");
        private static readonly int NormalStrengthId = Shader.PropertyToID("_NormalStrength");
        private static readonly int WaveSpeedAId = Shader.PropertyToID("_WaveSpeedA");
        private static readonly int WaveSpeedBId = Shader.PropertyToID("_WaveSpeedB");
        private static readonly int UsePlanarReflectionId = Shader.PropertyToID("_UsePlanarReflection");

        [Header("Procedural Wave Maps")]
        [SerializeField, Range(64, 512)] private int normalMapResolution = 128;
        [SerializeField] private int seed = 2026;
        [SerializeField] private bool assignToRendererOnAwake = true;

        [Header("Water Material Override (Optional)")]
        [SerializeField] private Material waterMaterialOverride;

        private Material _runtimeWaterMaterial;
        private Texture2D _normalTexA;
        private Texture2D _normalTexB;

        public Material WaterMaterial => _runtimeWaterMaterial;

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

            InitializeWater();
        }

        private void OnEnable()
        {
            if (!Application.isPlaying && _runtimeWaterMaterial == null)
                InitializeWater();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            DestroySafe(_normalTexA);
            DestroySafe(_normalTexB);
            if (_runtimeWaterMaterial != null && _runtimeWaterMaterial != waterMaterialOverride)
                DestroySafe(_runtimeWaterMaterial);
        }

        public void InitializeWater()
        {
            if (waterMaterialOverride != null)
            {
                _runtimeWaterMaterial = waterMaterialOverride;
            }
            else if (_runtimeWaterMaterial == null)
            {
                Shader waterShader = Shader.Find("Hurricane/Water");
                if (waterShader != null)
                {
                    _runtimeWaterMaterial = new Material(waterShader)
                    {
                        name = "Hurricane_Water_Mat"
                    };
                }
            }

            if (_runtimeWaterMaterial == null) return;

            if (_normalTexA == null)
                _normalTexA = GenerateWaveNormalMap(normalMapResolution, 4, 2.8f, seed, "Hurricane_WaterNormalA");
            if (_normalTexB == null)
                _normalTexB = GenerateWaveNormalMap(normalMapResolution, 6, 2.4f, seed + 577, "Hurricane_WaterNormalB");

            if (_runtimeWaterMaterial.HasProperty(NormalMapAId))
                _runtimeWaterMaterial.SetTexture(NormalMapAId, _normalTexA);
            if (_runtimeWaterMaterial.HasProperty(NormalMapBId))
                _runtimeWaterMaterial.SetTexture(NormalMapBId, _normalTexB);

            if (assignToRendererOnAwake && TryGetComponent<MeshRenderer>(out var mr))
                mr.sharedMaterial = _runtimeWaterMaterial;
        }

        public void SetPlanarReflectionEnabled(bool enabled)
        {
            if (_runtimeWaterMaterial != null && _runtimeWaterMaterial.HasProperty(UsePlanarReflectionId))
                _runtimeWaterMaterial.SetFloat(UsePlanarReflectionId, enabled ? 1f : 0f);
        }

        public void SetSeasonStyle(SkySeasonPreset season)
        {
            if (_runtimeWaterMaterial == null) return;

            switch (season)
            {
                case SkySeasonPreset.Winter:
                    _runtimeWaterMaterial.SetColor(ShallowColorId, new Color(0.14f, 0.36f, 0.48f, 0.82f));
                    _runtimeWaterMaterial.SetColor(DeepColorId, new Color(0.03f, 0.12f, 0.22f, 0.95f));
                    _runtimeWaterMaterial.SetFloat(NormalStrengthId, 0.50f);
                    _runtimeWaterMaterial.SetVector(WaveSpeedAId, new Vector4(0.02f, 0.015f, 0f, 0f));
                    _runtimeWaterMaterial.SetVector(WaveSpeedBId, new Vector4(-0.018f, 0.022f, 0f, 0f));
                    break;

                case SkySeasonPreset.Monsoon:
                    _runtimeWaterMaterial.SetColor(ShallowColorId, new Color(0.09f, 0.26f, 0.30f, 0.88f));
                    _runtimeWaterMaterial.SetColor(DeepColorId, new Color(0.02f, 0.09f, 0.13f, 0.96f));
                    _runtimeWaterMaterial.SetFloat(NormalStrengthId, 1.05f);
                    _runtimeWaterMaterial.SetVector(WaveSpeedAId, new Vector4(0.065f, 0.045f, 0f, 0f));
                    _runtimeWaterMaterial.SetVector(WaveSpeedBId, new Vector4(-0.055f, 0.07f, 0f, 0f));
                    break;

                default: // Summer
                    _runtimeWaterMaterial.SetColor(ShallowColorId, new Color(0.08f, 0.44f, 0.52f, 0.78f));
                    _runtimeWaterMaterial.SetColor(DeepColorId, new Color(0.02f, 0.14f, 0.22f, 0.94f));
                    _runtimeWaterMaterial.SetFloat(NormalStrengthId, 0.65f);
                    _runtimeWaterMaterial.SetVector(WaveSpeedAId, new Vector4(0.03f, 0.02f, 0f, 0f));
                    _runtimeWaterMaterial.SetVector(WaveSpeedBId, new Vector4(-0.025f, 0.035f, 0f, 0f));
                    break;
            }
        }

        private static Texture2D GenerateWaveNormalMap(int res, int basePeriod, float strength, int mapSeed, string texName)
        {
            res = Mathf.ClosestPowerOfTwo(Mathf.Clamp(res, 32, 512));
            float[] heights = new float[res * res];

            for (int y = 0; y < res; y++)
            {
                float v = (float)y / res;
                for (int x = 0; x < res; x++)
                {
                    float u = (float)x / res;
                    float h = ProceduralNoise.TileableFbm2D(u, v, basePeriod, basePeriod, 4, 2, 0.5f, mapSeed);
                    heights[y * res + x] = h;
                }
            }

            Color[] pixels = new Color[res * res];
            for (int y = 0; y < res; y++)
            {
                int ym = (y - 1 + res) % res;
                int yp = (y + 1) % res;
                for (int x = 0; x < res; x++)
                {
                    int xm = (x - 1 + res) % res;
                    int xp = (x + 1) % res;

                    float tl = heights[yp * res + xm];
                    float t  = heights[yp * res + x];
                    float tr = heights[yp * res + xp];
                    float l  = heights[y  * res + xm];
                    float r  = heights[y  * res + xp];
                    float bl = heights[ym * res + xm];
                    float b  = heights[ym * res + x];
                    float br = heights[ym * res + xp];

                    float dX = (tr + 2f * r + br) - (tl + 2f * l + bl);
                    float dY = (tl + 2f * t + tr) - (bl + 2f * b + br);

                    Vector3 n = new Vector3(-dX * strength, -dY * strength, 1f).normalized;
                    pixels[y * res + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }

            Texture2D tex = new Texture2D(res, res, TextureFormat.RGBA32, true, true)
            {
                name = texName,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            tex.SetPixels(pixels);
            tex.Apply(true, false);
            return tex;
        }

        private static void DestroySafe(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
