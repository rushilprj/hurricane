using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hurricane.Graphics
{
    public enum ProceduralMaterialType
    {
        Asphalt,
        Concrete,
        Brick,
        Dirt,
        Grass,
        Metal,
        Snow
    }

    [Serializable]
    public sealed class PBRTextureSet : IDisposable
    {
        public ProceduralMaterialType MaterialType;
        public Texture2D AlbedoMap;
        public Texture2D NormalMap;
        public Texture2D MetallicSmoothnessMap;
        public Texture2D RoughnessMap;
        public Texture2D OcclusionMap;
        public Material Material;

        public Color BaseColor = Color.white;
        public float BaseSmoothness = 0.3f;
        public float BaseMetallic = 0f;
        public float BaseOcclusionStrength = 1f;

        public void Dispose()
        {
            DestroySafe(AlbedoMap);
            DestroySafe(NormalMap);
            DestroySafe(MetallicSmoothnessMap);
            DestroySafe(RoughnessMap);
            DestroySafe(OcclusionMap);
            DestroySafe(Material);

            AlbedoMap = null;
            NormalMap = null;
            MetallicSmoothnessMap = null;
            RoughnessMap = null;
            OcclusionMap = null;
            Material = null;
        }

        private static void DestroySafe(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(obj);
            else
                UnityEngine.Object.DestroyImmediate(obj);
        }
    }

    /// <summary>
    /// Generates deterministic procedural PBR texture sets (Albedo, Tangent-Space Normal via Sobel,
    /// Metallic/Smoothness/Roughness, and Ambient Occlusion) and URP Lit Materials at runtime or in-editor.
    /// Exposes runtime controls for Monsoon road wetness and Winter snow coverage.
    /// </summary>
    public class ProceduralPBRGenerator : MonoBehaviour
    {
        public static ProceduralPBRGenerator Instance { get; private set; }

        [Header("Generation Settings")]
        [SerializeField, Range(64, 1024)] private int textureResolution = 256;
        [SerializeField] private int baseSeed = 1337;
        [SerializeField] private bool generateOnAwake = true;
        [SerializeField] private FilterMode textureFilterMode = FilterMode.Bilinear;
        [SerializeField, Range(1, 16)] private int anisoLevel = 4;

        [Header("Runtime Weather Overrides")]
        [SerializeField, Range(0f, 1f)] private float roadWetness = 0f;
        [SerializeField, Range(0f, 1f)] private float snowCoverage = 0f;

        private readonly Dictionary<ProceduralMaterialType, PBRTextureSet> _sets =
            new Dictionary<ProceduralMaterialType, PBRTextureSet>();

        public float RoadWetness => roadWetness;
        public float SnowCoverage => snowCoverage;
        public int TextureResolution => textureResolution;
        public bool IsGenerated => _sets.Count > 0;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            if (generateOnAwake)
            {
                GenerateAllMaterials();
                ApplyWeatherState(roadWetness, snowCoverage);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            ClearGeneratedSets();
        }

        private void OnValidate()
        {
            textureResolution = Mathf.ClosestPowerOfTwo(Mathf.Clamp(textureResolution, 64, 1024));
            if (_sets.Count > 0)
            {
                ApplyWeatherState(roadWetness, snowCoverage);
            }
        }

        [ContextMenu("Generate All PBR Materials")]
        public void GenerateAllMaterials()
        {
            ClearGeneratedSets();

            foreach (ProceduralMaterialType type in Enum.GetValues(typeof(ProceduralMaterialType)))
            {
                int typeSeed = baseSeed + (int)type * 997;
                _sets[type] = GenerateMaterialSet(type, textureResolution, typeSeed);
            }

            ApplyWeatherState(roadWetness, snowCoverage);
        }

        public void ClearGeneratedSets()
        {
            foreach (var kvp in _sets)
            {
                kvp.Value?.Dispose();
            }
            _sets.Clear();
        }

        public Material GetMaterial(ProceduralMaterialType type)
        {
            if (_sets.TryGetValue(type, out var set) && set.Material != null)
                return set.Material;

            var generated = GenerateMaterialSet(type, textureResolution, baseSeed + (int)type * 997);
            _sets[type] = generated;
            ApplyWeatherToSet(generated);
            return generated.Material;
        }

        public PBRTextureSet GetTextureSet(ProceduralMaterialType type)
        {
            if (_sets.TryGetValue(type, out var set))
                return set;

            var generated = GenerateMaterialSet(type, textureResolution, baseSeed + (int)type * 997);
            _sets[type] = generated;
            ApplyWeatherToSet(generated);
            return generated;
        }

        /// <summary>
        /// Adjusts global road/surface wetness (0 = dry, 1 = Monsoon soaked/puddled).
        /// </summary>
        public void SetRoadWetness(float wetness)
        {
            roadWetness = Mathf.Clamp01(wetness);
            ApplyWeatherState(roadWetness, snowCoverage);
        }

        /// <summary>
        /// Adjusts global snow coverage (0 = clear, 1 = full Winter frost/snow accumulation).
        /// </summary>
        public void SetSnowCoverage(float coverage)
        {
            snowCoverage = Mathf.Clamp01(coverage);
            ApplyWeatherState(roadWetness, snowCoverage);
        }

        /// <summary>
        /// Applies both road wetness and snow coverage to all generated URP Lit materials.
        /// </summary>
        public void ApplyWeatherState(float wetness, float snow)
        {
            roadWetness = Mathf.Clamp01(wetness);
            snowCoverage = Mathf.Clamp01(snow);

            foreach (var kvp in _sets)
            {
                ApplyWeatherToSet(kvp.Value);
            }
        }

        private void ApplyWeatherToSet(PBRTextureSet set)
        {
            if (set == null || set.Material == null) return;

            Material mat = set.Material;
            Color targetColor = set.BaseColor;
            float targetSmoothness = set.BaseSmoothness;
            float targetOcclusion = set.BaseOcclusionStrength;

            switch (set.MaterialType)
            {
                case ProceduralMaterialType.Asphalt:
                    // Wet asphalt darkens significantly and becomes highly reflective
                    targetColor = Color.Lerp(set.BaseColor, set.BaseColor * 0.48f, roadWetness);
                    targetSmoothness = Mathf.Lerp(set.BaseSmoothness, 0.88f, roadWetness);
                    // Snow dusts road shoulders/surface
                    targetColor = Color.Lerp(targetColor, new Color(0.84f, 0.88f, 0.94f, 1f), snowCoverage * 0.65f);
                    targetSmoothness = Mathf.Lerp(targetSmoothness, 0.42f, snowCoverage * 0.5f);
                    break;

                case ProceduralMaterialType.Concrete:
                    targetColor = Color.Lerp(set.BaseColor, set.BaseColor * 0.62f, roadWetness);
                    targetSmoothness = Mathf.Lerp(set.BaseSmoothness, 0.76f, roadWetness);
                    targetColor = Color.Lerp(targetColor, new Color(0.88f, 0.91f, 0.96f, 1f), snowCoverage * 0.7f);
                    break;

                case ProceduralMaterialType.Brick:
                    targetColor = Color.Lerp(set.BaseColor, set.BaseColor * 0.70f, roadWetness);
                    targetSmoothness = Mathf.Lerp(set.BaseSmoothness, 0.62f, roadWetness);
                    targetColor = Color.Lerp(targetColor, new Color(0.86f, 0.89f, 0.94f, 1f), snowCoverage * 0.35f);
                    break;

                case ProceduralMaterialType.Dirt:
                    targetColor = Color.Lerp(set.BaseColor, set.BaseColor * 0.52f, roadWetness);
                    targetSmoothness = Mathf.Lerp(set.BaseSmoothness, 0.64f, roadWetness);
                    targetColor = Color.Lerp(targetColor, new Color(0.90f, 0.93f, 0.98f, 1f), snowCoverage * 0.85f);
                    break;

                case ProceduralMaterialType.Grass:
                    targetColor = Color.Lerp(set.BaseColor, set.BaseColor * 0.82f, roadWetness);
                    targetSmoothness = Mathf.Lerp(set.BaseSmoothness, 0.48f, roadWetness);
                    targetColor = Color.Lerp(targetColor, new Color(0.92f, 0.95f, 0.99f, 1f), snowCoverage * 0.90f);
                    targetOcclusion = Mathf.Lerp(set.BaseOcclusionStrength, 0.45f, snowCoverage);
                    break;

                case ProceduralMaterialType.Metal:
                    targetSmoothness = Mathf.Lerp(set.BaseSmoothness, 0.94f, roadWetness * 0.7f);
                    targetColor = Color.Lerp(set.BaseColor, new Color(0.88f, 0.92f, 0.97f, 1f), snowCoverage * 0.25f);
                    break;

                case ProceduralMaterialType.Snow:
                    targetColor = Color.Lerp(set.BaseColor, set.BaseColor * 0.85f, roadWetness * 0.4f);
                    targetSmoothness = Mathf.Lerp(set.BaseSmoothness, 0.55f, roadWetness * 0.5f);
                    break;
            }

            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", targetColor);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", targetSmoothness);
            if (mat.HasProperty("_GlossMapScale"))
                mat.SetFloat("_GlossMapScale", targetSmoothness);
            if (mat.HasProperty("_OcclusionStrength"))
                mat.SetFloat("_OcclusionStrength", targetOcclusion);
        }

        /// <summary>
        /// Generates a complete PBR texture set and URP Lit Material for the requested surface type.
        /// </summary>
        public PBRTextureSet GenerateMaterialSet(ProceduralMaterialType type, int resolution = 256, int seed = 42)
        {
            resolution = Mathf.ClosestPowerOfTwo(Mathf.Clamp(resolution, 32, 1024));
            int count = resolution * resolution;

            Color[] albedoPixels = new Color[count];
            float[] heightMap = new float[count];
            float[] metallicMap = new float[count];
            float[] smoothnessMap = new float[count];

            float normalStrength = 2.5f;
            float aoStrength = 1.0f;
            float baseSmoothness = 0.35f;
            float baseMetallic = 0f;
            Color baseColor = Color.white;

            switch (type)
            {
                case ProceduralMaterialType.Asphalt:
                    GenerateAsphalt(resolution, seed, albedoPixels, heightMap, metallicMap, smoothnessMap);
                    normalStrength = 3.2f;
                    baseSmoothness = 0.24f;
                    break;

                case ProceduralMaterialType.Concrete:
                    GenerateConcrete(resolution, seed, albedoPixels, heightMap, metallicMap, smoothnessMap);
                    normalStrength = 2.6f;
                    baseSmoothness = 0.28f;
                    break;

                case ProceduralMaterialType.Brick:
                    GenerateBrick(resolution, seed, albedoPixels, heightMap, metallicMap, smoothnessMap);
                    normalStrength = 4.5f;
                    baseSmoothness = 0.22f;
                    break;

                case ProceduralMaterialType.Dirt:
                    GenerateDirt(resolution, seed, albedoPixels, heightMap, metallicMap, smoothnessMap);
                    normalStrength = 3.5f;
                    baseSmoothness = 0.16f;
                    break;

                case ProceduralMaterialType.Grass:
                    GenerateGrass(resolution, seed, albedoPixels, heightMap, metallicMap, smoothnessMap);
                    normalStrength = 3.0f;
                    baseSmoothness = 0.18f;
                    break;

                case ProceduralMaterialType.Metal:
                    GenerateMetal(resolution, seed, albedoPixels, heightMap, metallicMap, smoothnessMap);
                    normalStrength = 1.6f;
                    baseSmoothness = 0.80f;
                    baseMetallic = 0.90f;
                    break;

                case ProceduralMaterialType.Snow:
                    GenerateSnow(resolution, seed, albedoPixels, heightMap, metallicMap, smoothnessMap);
                    normalStrength = 2.0f;
                    baseSmoothness = 0.42f;
                    break;
            }

            Texture2D albedoTex = CreateTexture(resolution, false, $"Hurricane_{type}_Albedo");
            albedoTex.SetPixels(albedoPixels);
            albedoTex.Apply(true, false);

            Texture2D normalTex = BuildNormalMapFromHeight(heightMap, resolution, normalStrength, $"Hurricane_{type}_Normal");
            Texture2D aoTex = BuildOcclusionMapFromHeight(heightMap, resolution, aoStrength, $"Hurricane_{type}_AO");
            BuildMetallicRoughnessMaps(metallicMap, smoothnessMap, resolution, type.ToString(),
                out Texture2D metallicSmoothnessTex, out Texture2D roughnessTex);

            Material mat = CreateURPLitMaterial(
                $"Hurricane_{type}_Mat",
                albedoTex,
                normalTex,
                metallicSmoothnessTex,
                aoTex,
                baseColor,
                baseMetallic,
                baseSmoothness,
                aoStrength
            );

            return new PBRTextureSet
            {
                MaterialType = type,
                AlbedoMap = albedoTex,
                NormalMap = normalTex,
                MetallicSmoothnessMap = metallicSmoothnessTex,
                RoughnessMap = roughnessTex,
                OcclusionMap = aoTex,
                Material = mat,
                BaseColor = baseColor,
                BaseSmoothness = baseSmoothness,
                BaseMetallic = baseMetallic,
                BaseOcclusionStrength = aoStrength
            };
        }

        #region Surface Generators

        private static void GenerateAsphalt(int res, int seed, Color[] albedo, float[] height, float[] metallic, float[] smoothness)
        {
            Color darkTar = new Color(0.11f, 0.115f, 0.125f, 1f);
            Color aggregate = new Color(0.24f, 0.245f, 0.26f, 1f);

            for (int y = 0; y < res; y++)
            {
                float v = (float)y / res;
                for (int x = 0; x < res; x++)
                {
                    float u = (float)x / res;
                    int idx = y * res + x;

                    float coarse = ProceduralNoise.TileableFbm2D(u, v, 4, 4, 4, 2, 0.5f, seed);
                    float fine = ProceduralNoise.TileablePerlin2D01(u * 48f, v * 48f, 48, 48, seed + 101);
                    float grit = ProceduralNoise.TileableVoronoi2D(u * 32f, v * 32f, 32, 32, out float f2m1, out float cellId, 0.9f, seed + 303);
                    float crack = ProceduralNoise.TileableRidged2D(u, v, 3, 3, 4, 2, 0.5f, 1f, seed + 505);

                    float crackMask = Mathf.SmoothStep(0.76f, 0.90f, crack);
                    float pebble = Mathf.Clamp01(1f - grit * 1.3f) * 0.4f + fine * 0.6f;

                    float h = Mathf.Clamp01(coarse * 0.35f + pebble * 0.55f - crackMask * 0.45f);
                    Color c = Color.Lerp(darkTar, aggregate, coarse * 0.5f + pebble * 0.45f);
                    c *= Mathf.Lerp(1f, 0.65f, crackMask);
                    c *= Mathf.Lerp(0.92f, 1.08f, cellId);
                    c.a = 1f;

                    albedo[idx] = c;
                    height[idx] = h;
                    metallic[idx] = 0f;
                    smoothness[idx] = Mathf.Lerp(0.15f, 0.38f, coarse) * (1f - crackMask * 0.6f);
                }
            }
        }

        private static void GenerateConcrete(int res, int seed, Color[] albedo, float[] height, float[] metallic, float[] smoothness)
        {
            Color baseGrey = new Color(0.54f, 0.54f, 0.52f, 1f);
            Color stainGrey = new Color(0.39f, 0.395f, 0.38f, 1f);

            for (int y = 0; y < res; y++)
            {
                float v = (float)y / res;
                for (int x = 0; x < res; x++)
                {
                    float u = (float)x / res;
                    int idx = y * res + x;

                    float fbm = ProceduralNoise.TileableFbm2D(u, v, 4, 4, 5, 2, 0.5f, seed);
                    float pores = ProceduralNoise.TileablePerlin2D01(u * 40f, v * 40f, 40, 40, seed + 77);

                    // 2x2 poured concrete slab expansion joints
                    float gx = Mathf.Abs(Mathf.Repeat(u * 2f, 1f) - 0.5f) * 2f;
                    float gy = Mathf.Abs(Mathf.Repeat(v * 2f, 1f) - 0.5f) * 2f;
                    float seamX = Mathf.SmoothStep(0.97f, 0.995f, gx);
                    float seamY = Mathf.SmoothStep(0.97f, 0.995f, gy);
                    float seam = Mathf.Max(seamX, seamY);

                    float h = Mathf.Clamp01(0.55f + (fbm - 0.5f) * 0.35f + (pores - 0.5f) * 0.18f - seam * 0.45f);
                    Color c = Color.Lerp(stainGrey, baseGrey, fbm * 0.75f + pores * 0.25f);
                    c *= Mathf.Lerp(1f, 0.62f, seam);
                    c.a = 1f;

                    albedo[idx] = c;
                    height[idx] = h;
                    metallic[idx] = 0f;
                    smoothness[idx] = Mathf.Lerp(0.18f, 0.36f, fbm) * (1f - seam * 0.5f);
                }
            }
        }

        private static void GenerateBrick(int res, int seed, Color[] albedo, float[] height, float[] metallic, float[] smoothness)
        {
            const int rows = 8;
            const int cols = 4;
            const float mortarWidth = 0.07f;

            Color brickA = new Color(0.56f, 0.22f, 0.15f, 1f);
            Color brickB = new Color(0.39f, 0.16f, 0.12f, 1f);
            Color mortarCol = new Color(0.60f, 0.58f, 0.54f, 1f);

            for (int y = 0; y < res; y++)
            {
                float v = (float)y / res;
                float rowCoord = v * rows;
                int rowIdx = Mathf.FloorToInt(rowCoord) % rows;
                float rowFrac = rowCoord - Mathf.Floor(rowCoord);

                float stagger = (rowIdx % 2 == 1) ? 0.5f : 0f;

                for (int x = 0; x < res; x++)
                {
                    float u = (float)x / res;
                    int idx = y * res + x;

                    float colCoord = u * cols + stagger;
                    int colIdx = Mathf.FloorToInt(colCoord) % cols;
                    float colFrac = colCoord - Mathf.Floor(colCoord);

                    float edgeU = Mathf.Min(colFrac, 1f - colFrac);
                    float edgeV = Mathf.Min(rowFrac, 1f - rowFrac);

                    float mortarMaskU = 1f - Mathf.SmoothStep(mortarWidth * 0.5f, mortarWidth, edgeU);
                    float mortarMaskV = 1f - Mathf.SmoothStep(mortarWidth, mortarWidth * 1.8f, edgeV);
                    float mortarMask = Mathf.Max(mortarMaskU, mortarMaskV);

                    float brickVar = ProceduralNoise.Perlin2D01(colIdx * 3.17f + rowIdx * 7.31f, rowIdx * 5.13f, seed);
                    float surfaceNoise = ProceduralNoise.TileableFbm2D(u, v, 8, 8, 4, 2, 0.5f, seed + 211);

                    Color brickColor = Color.Lerp(brickB, brickA, brickVar);
                    brickColor *= Mathf.Lerp(0.82f, 1.14f, surfaceNoise);

                    Color c = Color.Lerp(brickColor, mortarCol * Mathf.Lerp(0.88f, 1.05f, surfaceNoise), mortarMask);
                    c.a = 1f;

                    float h = Mathf.Lerp(0.65f + (surfaceNoise - 0.5f) * 0.25f, 0.15f + surfaceNoise * 0.12f, mortarMask);

                    albedo[idx] = c;
                    height[idx] = Mathf.Clamp01(h);
                    metallic[idx] = 0f;
                    smoothness[idx] = Mathf.Lerp(0.24f, 0.12f, mortarMask);
                }
            }
        }

        private static void GenerateDirt(int res, int seed, Color[] albedo, float[] height, float[] metallic, float[] smoothness)
        {
            Color richSoil = new Color(0.28f, 0.20f, 0.13f, 1f);
            Color dryClay = new Color(0.45f, 0.35f, 0.24f, 1f);
            Color pebbleCol = new Color(0.48f, 0.45f, 0.40f, 1f);

            for (int y = 0; y < res; y++)
            {
                float v = (float)y / res;
                for (int x = 0; x < res; x++)
                {
                    float u = (float)x / res;
                    int idx = y * res + x;

                    float fbm = ProceduralNoise.TileableFbm2D(u, v, 4, 4, 5, 2, 0.55f, seed);
                    float ridged = ProceduralNoise.TileableRidged2D(u, v, 3, 3, 4, 2, 0.5f, 1f, seed + 401);
                    float vor = ProceduralNoise.TileableVoronoi2D(u * 16f, v * 16f, 16, 16, out float f2m1, out float cellId, 0.95f, seed + 601);

                    float pebbleMask = Mathf.SmoothStep(0.32f, 0.12f, vor) * (cellId > 0.55f ? 1f : 0f);
                    float h = Mathf.Clamp01(fbm * 0.55f + ridged * 0.25f + pebbleMask * 0.25f);

                    Color c = Color.Lerp(richSoil, dryClay, fbm * 0.8f + ridged * 0.2f);
                    c = Color.Lerp(c, pebbleCol * Mathf.Lerp(0.85f, 1.15f, cellId), pebbleMask);
                    c.a = 1f;

                    albedo[idx] = c;
                    height[idx] = h;
                    metallic[idx] = 0f;
                    smoothness[idx] = Mathf.Lerp(0.10f, 0.28f, pebbleMask);
                }
            }
        }

        private static void GenerateGrass(int res, int seed, Color[] albedo, float[] height, float[] metallic, float[] smoothness)
        {
            Color deepGrass = new Color(0.12f, 0.28f, 0.08f, 1f);
            Color lushGrass = new Color(0.24f, 0.48f, 0.14f, 1f);
            Color dryTip = new Color(0.42f, 0.46f, 0.18f, 1f);

            for (int y = 0; y < res; y++)
            {
                float v = (float)y / res;
                for (int x = 0; x < res; x++)
                {
                    float u = (float)x / res;
                    int idx = y * res + x;

                    float patch = ProceduralNoise.TileableFbm2D(u, v, 3, 3, 4, 2, 0.5f, seed);
                    // High-frequency anisotropic blades
                    float blades = ProceduralNoise.TileableFbm2D(u, v, 24, 8, 3, 2, 0.55f, seed + 809);

                    float h = Mathf.Clamp01(patch * 0.4f + blades * 0.6f);
                    Color c = Color.Lerp(deepGrass, lushGrass, blades);
                    c = Color.Lerp(c, dryTip, Mathf.SmoothStep(0.62f, 0.88f, patch) * 0.55f);
                    c.a = 1f;

                    albedo[idx] = c;
                    height[idx] = h;
                    metallic[idx] = 0f;
                    smoothness[idx] = Mathf.Lerp(0.12f, 0.26f, blades);
                }
            }
        }

        private static void GenerateMetal(int res, int seed, Color[] albedo, float[] height, float[] metallic, float[] smoothness)
        {
            Color steelBase = new Color(0.68f, 0.71f, 0.75f, 1f);
            Color steelDark = new Color(0.52f, 0.55f, 0.59f, 1f);

            for (int y = 0; y < res; y++)
            {
                float v = (float)y / res;
                for (int x = 0; x < res; x++)
                {
                    float u = (float)x / res;
                    int idx = y * res + x;

                    // Anisotropic brushed metal grain
                    float brushed = ProceduralNoise.TileableFbm2D(u, v, 2, 32, 3, 2, 0.5f, seed);
                    float microWear = ProceduralNoise.TileableFbm2D(u, v, 6, 6, 3, 2, 0.5f, seed + 911);

                    float h = Mathf.Clamp01(0.5f + (brushed - 0.5f) * 0.3f + (microWear - 0.5f) * 0.2f);
                    Color c = Color.Lerp(steelDark, steelBase, brushed * 0.7f + microWear * 0.3f);
                    c.a = 1f;

                    albedo[idx] = c;
                    height[idx] = h;
                    metallic[idx] = Mathf.Lerp(0.85f, 0.96f, brushed);
                    smoothness[idx] = Mathf.Lerp(0.70f, 0.88f, brushed * 0.6f + microWear * 0.4f);
                }
            }
        }

        private static void GenerateSnow(int res, int seed, Color[] albedo, float[] height, float[] metallic, float[] smoothness)
        {
            Color snowShadow = new Color(0.78f, 0.85f, 0.94f, 1f);
            Color snowBright = new Color(0.95f, 0.97f, 1.00f, 1f);

            for (int y = 0; y < res; y++)
            {
                float v = (float)y / res;
                for (int x = 0; x < res; x++)
                {
                    float u = (float)x / res;
                    int idx = y * res + x;

                    float drift = ProceduralNoise.TileableFbm2D(u, v, 3, 3, 4, 2, 0.5f, seed);
                    float ridged = ProceduralNoise.TileableRidged2D(u, v, 2, 4, 3, 2, 0.5f, 1f, seed + 331);
                    float sparkle = ProceduralNoise.TileablePerlin2D01(u * 48f, v * 48f, 48, 48, seed + 773);

                    float h = Mathf.Clamp01(drift * 0.55f + ridged * 0.45f);
                    Color c = Color.Lerp(snowShadow, snowBright, h * 0.8f + 0.2f);
                    c.a = 1f;

                    albedo[idx] = c;
                    height[idx] = h;
                    metallic[idx] = 0f;
                    // Micro-crystalline ice glints
                    smoothness[idx] = sparkle > 0.82f ? 0.85f : Mathf.Lerp(0.30f, 0.48f, h);
                }
            }
        }

        #endregion

        #region Map Builders (Sobel Normal, AO, Metallic/Roughness, URP Lit)

        private Texture2D BuildNormalMapFromHeight(float[] heightMap, int res, float strength, string texName)
        {
            Color[] normals = new Color[res * res];

            for (int y = 0; y < res; y++)
            {
                int ym = (y - 1 + res) % res;
                int yp = (y + 1) % res;

                for (int x = 0; x < res; x++)
                {
                    int xm = (x - 1 + res) % res;
                    int xp = (x + 1) % res;

                    // 3x3 Sobel filter with seamless wrap
                    float tl = heightMap[yp * res + xm];
                    float t  = heightMap[yp * res + x];
                    float tr = heightMap[yp * res + xp];
                    float l  = heightMap[y  * res + xm];
                    float r  = heightMap[y  * res + xp];
                    float bl = heightMap[ym * res + xm];
                    float b  = heightMap[ym * res + x];
                    float br = heightMap[ym * res + xp];

                    float dX = (tr + 2f * r + br) - (tl + 2f * l + bl);
                    float dY = (tl + 2f * t + tr) - (bl + 2f * b + br);

                    Vector3 n = new Vector3(-dX * strength, -dY * strength, 1f).normalized;
                    normals[y * res + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }

            Texture2D normalTex = CreateTexture(res, true, texName);
            normalTex.SetPixels(normals);
            normalTex.Apply(true, false);
            return normalTex;
        }

        private Texture2D BuildOcclusionMapFromHeight(float[] heightMap, int res, float strength, string texName)
        {
            Color[] aoPixels = new Color[res * res];
            int[] dx = { -1, 1, 0, 0, -2, 2, 0, 0 };
            int[] dy = { 0, 0, -1, 1, 0, 0, -2, 2 };

            for (int y = 0; y < res; y++)
            {
                for (int x = 0; x < res; x++)
                {
                    float centerH = heightMap[y * res + x];
                    float occlusion = 0f;

                    for (int k = 0; k < 8; k++)
                    {
                        int sx = (x + dx[k] + res) % res;
                        int sy = (y + dy[k] + res) % res;
                        float neighborH = heightMap[sy * res + sx];
                        float diff = Mathf.Max(0f, neighborH - centerH);
                        occlusion += diff;
                    }

                    float ao = Mathf.Clamp01(1f - (occlusion * 0.55f * strength));
                    aoPixels[y * res + x] = new Color(ao, ao, ao, 1f);
                }
            }

            Texture2D aoTex = CreateTexture(res, true, texName);
            aoTex.SetPixels(aoPixels);
            aoTex.Apply(true, false);
            return aoTex;
        }

        private void BuildMetallicRoughnessMaps(
            float[] metallicMap,
            float[] smoothnessMap,
            int res,
            string label,
            out Texture2D metallicSmoothnessTex,
            out Texture2D roughnessTex)
        {
            int count = res * res;
            Color[] msPixels = new Color[count];
            Color[] roughPixels = new Color[count];

            for (int i = 0; i < count; i++)
            {
                float m = Mathf.Clamp01(metallicMap[i]);
                float s = Mathf.Clamp01(smoothnessMap[i]);
                float r = 1f - s;

                // URP Lit _MetallicGlossMap expects R = Metallic, A = Smoothness
                msPixels[i] = new Color(m, r, 0f, s);
                roughPixels[i] = new Color(r, r, r, 1f);
            }

            metallicSmoothnessTex = CreateTexture(res, true, $"Hurricane_{label}_MetallicSmoothness");
            metallicSmoothnessTex.SetPixels(msPixels);
            metallicSmoothnessTex.Apply(true, false);

            roughnessTex = CreateTexture(res, true, $"Hurricane_{label}_Roughness");
            roughnessTex.SetPixels(roughPixels);
            roughnessTex.Apply(true, false);
        }

        private Texture2D CreateTexture(int res, bool linear, string texName)
        {
            Texture2D tex = new Texture2D(res, res, TextureFormat.RGBA32, true, linear)
            {
                name = texName,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = textureFilterMode,
                anisoLevel = anisoLevel
            };
            return tex;
        }

        private static Material CreateURPLitMaterial(
            string matName,
            Texture2D albedo,
            Texture2D normal,
            Texture2D metallicSmoothness,
            Texture2D occlusion,
            Color baseColor,
            float metallic,
            float smoothness,
            float occlusionStrength)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
                urpLit = Shader.Find("Standard");

            Material mat = new Material(urpLit) { name = matName };

            if (mat.HasProperty("_WorkflowMode"))
                mat.SetFloat("_WorkflowMode", 1f); // Metallic workflow

            if (mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", albedo);
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", baseColor);

            if (mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 1f);
                mat.EnableKeyword("_NORMALMAP");
            }

            if (mat.HasProperty("_MetallicGlossMap"))
            {
                mat.SetTexture("_MetallicGlossMap", metallicSmoothness);
                mat.SetFloat("_Metallic", metallic);
                mat.SetFloat("_Smoothness", smoothness);
                mat.SetFloat("_GlossMapScale", smoothness);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }

            if (mat.HasProperty("_OcclusionMap"))
            {
                mat.SetTexture("_OcclusionMap", occlusion);
                mat.SetFloat("_OcclusionStrength", occlusionStrength);
                mat.EnableKeyword("_OCCLUSIONMAP");
            }

            return mat;
        }

        #endregion
    }
}
