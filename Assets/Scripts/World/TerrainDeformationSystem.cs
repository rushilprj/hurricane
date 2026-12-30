using System;
using UnityEngine;

namespace Hurricane.World
{
    /// <summary>
    /// Runtime terrain deformation system for explosion craters and vehicle tire ruts.
    /// Clones the active Terrain.terrainData at runtime so the project's TerrainData asset
    /// is never permanently mutated in-editor, and restores/cleans up on destroy.
    /// </summary>
    [DisallowMultipleComponent]
    public class TerrainDeformationSystem : MonoBehaviour
    {
        public static TerrainDeformationSystem Instance { get; private set; }

        [Header("Target Terrain (Auto-resolved if unassigned)")]
        [SerializeField] private Terrain targetTerrain;
        [SerializeField] private bool dontDestroyOnLoad = false;

        [Header("Crater Settings")]
        [Tooltip("Height of the raised ejecta rim as a fraction of crater depth.")]
        [SerializeField, Range(0f, 0.5f)] private float craterRimHeightRatio = 0.18f;
        [Tooltip("Outer rim falloff radius as a fraction of crater radius.")]
        [SerializeField, Range(0.1f, 0.8f)] private float craterRimWidthRatio = 0.35f;
        [Tooltip("Organic noise variation applied to crater walls.")]
        [SerializeField, Range(0f, 0.3f)] private float craterNoiseStrength = 0.08f;
        [Tooltip("Splatmap/alphamap layer index to paint for scorched craters (-1 = auto-detect).")]
        [SerializeField] private int scorchLayerIndex = -1;
        [SerializeField, Range(0f, 1f)] private float scorchPaintStrength = 0.85f;
        [SerializeField, Range(0.5f, 2f)] private float scorchRadiusMultiplier = 1.15f;

        [Header("Tire Track Settings")]
        [Tooltip("Maximum cumulative rut depth (meters) relative to the initial terrain height.")]
        [SerializeField] private float maxTireRutDepth = 0.35f;
        [Tooltip("Subtle displaced ridge on the outer edges of the tire rut.")]
        [SerializeField, Range(0f, 0.4f)] private float tireSideRidgeRatio = 0.15f;
        [Tooltip("Use delayed LOD heightmap updates for tire tracks and flush periodically.")]
        [SerializeField] private bool useDelayedLodForTireTracks = true;
        [SerializeField] private float delayedLodFlushInterval = 0.15f;
        [Tooltip("Terrain layer indices considered hard/non-deformable (e.g., asphalt/concrete).")]
        [SerializeField] private int[] hardSurfaceLayerIndices = Array.Empty<int>();
        [SerializeField, Range(0f, 1f)] private float hardSurfaceThreshold = 0.65f;

        [Header("Weather Amplification")]
        [SerializeField] private float summerTrackMultiplier = 1.0f;
        [SerializeField] private float monsoonTrackMultiplier = 1.85f;
        [SerializeField] private float winterTrackMultiplier = 1.65f;

        private TerrainCollider _terrainCollider;
        private TerrainData _originalTerrainData;
        private TerrainData _runtimeTerrainData;
        private float[,] _initialHeights;
        private float[,,] _initialAlphamaps;
        private int _heightmapResolution;
        private int _alphamapWidth;
        private int _alphamapHeight;
        private int _alphamapLayers;
        private int _resolvedScorchLayer = -1;
        private bool _hasPendingLodSync;
        private float _lastLodSyncTime;

        private float _wetness;
        private float _snowCoverage;

        public bool IsInitialized { get; private set; }
        public Terrain TargetTerrain => targetTerrain;
        public TerrainData RuntimeTerrainData => _runtimeTerrainData;
        public float WeatherDeformationMultiplier { get; private set; } = 1f;

        /// <summary>Fired after a crater is deformed: (worldPos, radius, depth).</summary>
        public event Action<Vector3, float, float> OnCraterDeformed;

        /// <summary>Fired when ResetTerrain() restores the initial heightmap and alphamap.</summary>
        public event Action OnTerrainReset;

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

            WeatherDeformationMultiplier = summerTrackMultiplier;
            InitializeRuntimeTerrain();
        }

        private void LateUpdate()
        {
            if (_hasPendingLodSync && Time.time - _lastLodSyncTime >= delayedLodFlushInterval)
            {
                FlushDelayedHeightmapChanges();
            }
        }

        private void OnDestroy()
        {
            RestoreOriginalTerrainAsset();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// Clones the active Terrain.terrainData into a runtime-only TerrainData instance
        /// and caches the initial heightmap and alphamap for fast resets.
        /// </summary>
        public bool InitializeRuntimeTerrain(Terrain terrainOverride = null)
        {
            if (terrainOverride != null)
            {
                if (IsInitialized && targetTerrain != terrainOverride)
                {
                    RestoreOriginalTerrainAsset();
                }
                targetTerrain = terrainOverride;
            }

            if (targetTerrain == null)
            {
                targetTerrain = Terrain.activeTerrain ?? FindFirstObjectByType<Terrain>();
            }

            if (targetTerrain == null || targetTerrain.terrainData == null)
            {
                IsInitialized = false;
                return false;
            }

            if (IsInitialized && _runtimeTerrainData != null && targetTerrain.terrainData == _runtimeTerrainData)
            {
                return true;
            }

            _originalTerrainData = targetTerrain.terrainData;
            _terrainCollider = targetTerrain.GetComponent<TerrainCollider>();

            _runtimeTerrainData = Instantiate(_originalTerrainData);
            _runtimeTerrainData.name = _originalTerrainData.name + "_RuntimeClone";
            _runtimeTerrainData.hideFlags = HideFlags.DontSave;

            _heightmapResolution = _runtimeTerrainData.heightmapResolution;
            _initialHeights = _runtimeTerrainData.GetHeights(0, 0, _heightmapResolution, _heightmapResolution);

            _alphamapWidth = _runtimeTerrainData.alphamapWidth;
            _alphamapHeight = _runtimeTerrainData.alphamapHeight;
            _alphamapLayers = _runtimeTerrainData.alphamapLayers;
            if (_alphamapLayers > 0 && _alphamapWidth > 0 && _alphamapHeight > 0)
            {
                _initialAlphamaps = _runtimeTerrainData.GetAlphamaps(0, 0, _alphamapWidth, _alphamapHeight);
            }
            else
            {
                _initialAlphamaps = null;
            }

            _resolvedScorchLayer = ResolveScorchLayerIndex();

            targetTerrain.terrainData = _runtimeTerrainData;
            if (_terrainCollider != null)
            {
                _terrainCollider.terrainData = _runtimeTerrainData;
            }
            targetTerrain.Flush();

            IsInitialized = true;
            return true;
        }

        /// <summary>
        /// Creates a realistic explosion crater with smooth bowl falloff and a raised ejecta rim,
        /// and optionally paints a scorched splatmap/alphamap layer if multiple terrain layers exist.
        /// </summary>
        public void DeformCrater(Vector3 worldPos, float radius, float depth, bool paintScorch = true)
        {
            if (!EnsureInitialized() || radius <= 0.01f || depth <= 0.001f)
            {
                return;
            }

            Vector3 terrainPos = targetTerrain.transform.position;
            Vector3 terrainSize = _runtimeTerrainData.size;
            if (terrainSize.x <= 0f || terrainSize.y <= 0f || terrainSize.z <= 0f)
            {
                return;
            }

            float outerRadius = radius * (1f + craterRimWidthRatio);
            float normX = (worldPos.x - terrainPos.x) / terrainSize.x;
            float normZ = (worldPos.z - terrainPos.z) / terrainSize.z;

            if (normX < -0.1f || normX > 1.1f || normZ < -0.1f || normZ > 1.1f)
            {
                return;
            }

            int centerX = Mathf.RoundToInt(normX * (_heightmapResolution - 1));
            int centerZ = Mathf.RoundToInt(normZ * (_heightmapResolution - 1));

            int radSamplesX = Mathf.CeilToInt(outerRadius * (_heightmapResolution - 1) / terrainSize.x);
            int radSamplesZ = Mathf.CeilToInt(outerRadius * (_heightmapResolution - 1) / terrainSize.z);

            int startX = Mathf.Clamp(centerX - radSamplesX, 0, _heightmapResolution - 1);
            int endX = Mathf.Clamp(centerX + radSamplesX, 0, _heightmapResolution - 1);
            int startZ = Mathf.Clamp(centerZ - radSamplesZ, 0, _heightmapResolution - 1);
            int endZ = Mathf.Clamp(centerZ + radSamplesZ, 0, _heightmapResolution - 1);

            int patchW = endX - startX + 1;
            int patchH = endZ - startZ + 1;
            if (patchW <= 0 || patchH <= 0)
            {
                return;
            }

            float[,] heights = _runtimeTerrainData.GetHeights(startX, startZ, patchW, patchH);
            float normDepth = depth / terrainSize.y;
            float invResMinusOne = 1f / (_heightmapResolution - 1);

            for (int z = 0; z < patchH; z++)
            {
                float sampleWorldZ = terrainPos.z + (startZ + z) * invResMinusOne * terrainSize.z;
                float dz = sampleWorldZ - worldPos.z;

                for (int x = 0; x < patchW; x++)
                {
                    float sampleWorldX = terrainPos.x + (startX + x) * invResMinusOne * terrainSize.x;
                    float dx = sampleWorldX - worldPos.x;
                    float dist = Mathf.Sqrt(dx * dx + dz * dz);

                    if (dist > outerRadius)
                    {
                        continue;
                    }

                    float deltaNormHeight;
                    if (dist <= radius)
                    {
                        float u = dist / radius;
                        float bowl = -Mathf.Pow(1f - u * u, 1.6f);
                        float rimRise = craterRimHeightRatio * Mathf.Pow(u, 3f);
                        deltaNormHeight = normDepth * (bowl + rimRise);
                    }
                    else
                    {
                        float v = (dist - radius) / Mathf.Max(0.0001f, outerRadius - radius);
                        float rimDecay = craterRimHeightRatio * Mathf.Pow(1f - v, 2f) * (1f + 2f * v);
                        deltaNormHeight = normDepth * rimDecay;
                    }

                    if (craterNoiseStrength > 0f)
                    {
                        float noise = Mathf.PerlinNoise(sampleWorldX * 0.45f + 13.7f, sampleWorldZ * 0.45f + 29.3f);
                        float noiseFactor = 1f + (noise - 0.5f) * 2f * craterNoiseStrength;
                        deltaNormHeight *= noiseFactor;
                    }

                    heights[z, x] = Mathf.Clamp01(heights[z, x] + deltaNormHeight);
                }
            }

            _runtimeTerrainData.SetHeights(startX, startZ, heights);
            _hasPendingLodSync = false;

            if (paintScorch && _alphamapLayers > 1 && _resolvedScorchLayer >= 0)
            {
                PaintCraterScorch(worldPos, radius * scorchRadiusMultiplier, _resolvedScorchLayer);
            }

            OnCraterDeformed?.Invoke(worldPos, radius, depth);
        }

        /// <summary>
        /// Impresses subtle real-time tire ruts/grooves into soft terrain (dirt/mud/snow),
        /// amplified during Monsoon and Winter conditions.
        /// </summary>
        public void ImpressTireTrack(Vector3 worldPos, Vector3 forward, float width, float depth)
        {
            if (!EnsureInitialized() || width <= 0.01f || depth <= 0.0001f)
            {
                return;
            }

            if (!IsWorldPositionOnTerrain(worldPos))
            {
                return;
            }

            if (IsHardSurfaceAt(worldPos))
            {
                return;
            }

            Vector3 terrainPos = targetTerrain.transform.position;
            Vector3 terrainSize = _runtimeTerrainData.size;
            if (terrainSize.x <= 0f || terrainSize.y <= 0f || terrainSize.z <= 0f)
            {
                return;
            }

            Vector2 forwardXZ = new Vector2(forward.x, forward.z);
            if (forwardXZ.sqrMagnitude < 0.0001f)
            {
                forwardXZ = Vector2.up;
            }
            else
            {
                forwardXZ.Normalize();
            }
            Vector2 rightXZ = new Vector2(forwardXZ.y, -forwardXZ.x);

            float halfWidth = width * 0.5f;
            float outerHalfWidth = halfWidth * (1f + tireSideRidgeRatio * 1.5f);
            float halfLength = Mathf.Max(width * 0.75f, 0.35f);
            float boundRadius = Mathf.Sqrt(outerHalfWidth * outerHalfWidth + halfLength * halfLength);

            float normX = (worldPos.x - terrainPos.x) / terrainSize.x;
            float normZ = (worldPos.z - terrainPos.z) / terrainSize.z;

            int centerX = Mathf.RoundToInt(normX * (_heightmapResolution - 1));
            int centerZ = Mathf.RoundToInt(normZ * (_heightmapResolution - 1));

            int radSamplesX = Mathf.Max(1, Mathf.CeilToInt(boundRadius * (_heightmapResolution - 1) / terrainSize.x));
            int radSamplesZ = Mathf.Max(1, Mathf.CeilToInt(boundRadius * (_heightmapResolution - 1) / terrainSize.z));

            int startX = Mathf.Clamp(centerX - radSamplesX, 0, _heightmapResolution - 1);
            int endX = Mathf.Clamp(centerX + radSamplesX, 0, _heightmapResolution - 1);
            int startZ = Mathf.Clamp(centerZ - radSamplesZ, 0, _heightmapResolution - 1);
            int endZ = Mathf.Clamp(centerZ + radSamplesZ, 0, _heightmapResolution - 1);

            int patchW = endX - startX + 1;
            int patchH = endZ - startZ + 1;
            if (patchW <= 0 || patchH <= 0)
            {
                return;
            }

            float[,] heights = _runtimeTerrainData.GetHeights(startX, startZ, patchW, patchH);
            float amplifiedDepth = depth * Mathf.Max(0.1f, WeatherDeformationMultiplier);
            float normDepth = amplifiedDepth / terrainSize.y;
            float normMaxRut = Mathf.Max(normDepth, maxTireRutDepth / terrainSize.y);
            float invResMinusOne = 1f / (_heightmapResolution - 1);
            bool modified = false;

            for (int z = 0; z < patchH; z++)
            {
                int globalZ = startZ + z;
                float sampleWorldZ = terrainPos.z + globalZ * invResMinusOne * terrainSize.z;
                float dz = sampleWorldZ - worldPos.z;

                for (int x = 0; x < patchW; x++)
                {
                    int globalX = startX + x;
                    float sampleWorldX = terrainPos.x + globalX * invResMinusOne * terrainSize.x;
                    float dx = sampleWorldX - worldPos.x;

                    float localX = dx * rightXZ.x + dz * rightXZ.y;
                    float localZ = dx * forwardXZ.x + dz * forwardXZ.y;

                    float absX = Mathf.Abs(localX);
                    float absZ = Mathf.Abs(localZ);
                    if (absX > outerHalfWidth || absZ > halfLength)
                    {
                        continue;
                    }

                    float lengthWeight = 1f - (absZ / halfLength);
                    lengthWeight *= lengthWeight;

                    float initialH = _initialHeights[globalZ, globalX];
                    float currentH = heights[z, x];

                    if (absX <= halfWidth)
                    {
                        float u = absX / halfWidth;
                        float grooveProfile = 1f - u * u;
                        float targetH = currentH - normDepth * grooveProfile * lengthWeight;
                        float minAllowedH = Mathf.Max(0f, initialH - normMaxRut);
                        float clampedH = Mathf.Max(minAllowedH, targetH);

                        if (clampedH < currentH)
                        {
                            heights[z, x] = clampedH;
                            modified = true;
                        }
                    }
                    else if (tireSideRidgeRatio > 0f)
                    {
                        float v = (absX - halfWidth) / Mathf.Max(0.0001f, outerHalfWidth - halfWidth);
                        float ridgeProfile = Mathf.Sin((1f - v) * Mathf.PI);
                        float maxAllowedH = Mathf.Min(1f, initialH + normMaxRut * tireSideRidgeRatio);
                        float targetH = currentH + normDepth * tireSideRidgeRatio * ridgeProfile * lengthWeight;
                        float clampedH = Mathf.Min(maxAllowedH, targetH);

                        if (clampedH > currentH)
                        {
                            heights[z, x] = clampedH;
                            modified = true;
                        }
                    }
                }
            }

            if (!modified)
            {
                return;
            }

            if (useDelayedLodForTireTracks)
            {
                _runtimeTerrainData.SetHeightsDelayLOD(startX, startZ, heights);
                _hasPendingLodSync = true;
            }
            else
            {
                _runtimeTerrainData.SetHeights(startX, startZ, heights);
            }
        }

        /// <summary>
        /// Restores the runtime terrain heightmap and alphamap back to their initial state.
        /// </summary>
        public void ResetTerrain()
        {
            if (!EnsureInitialized())
            {
                return;
            }

            if (_initialHeights != null)
            {
                _runtimeTerrainData.SetHeights(0, 0, _initialHeights);
            }

            if (_initialAlphamaps != null && _alphamapLayers > 0)
            {
                _runtimeTerrainData.SetAlphamaps(0, 0, _initialAlphamaps);
            }

            _hasPendingLodSync = false;
            targetTerrain.Flush();
            OnTerrainReset?.Invoke();
        }

        /// <summary>
        /// Explicitly sets the tire deformation amplification multiplier (e.g. from WeatherSystem).
        /// </summary>
        public void SetWeatherDeformationMultiplier(float multiplier)
        {
            WeatherDeformationMultiplier = Mathf.Clamp(multiplier, 0.25f, 4f);
        }

        /// <summary>
        /// Updates tire deformation amplification from normalized wetness (Monsoon) and snow coverage (Winter).
        /// </summary>
        public void SetWeatherState(float wetness, float snowCoverage)
        {
            _wetness = Mathf.Clamp01(wetness);
            _snowCoverage = Mathf.Clamp01(snowCoverage);

            float wetBoost = _wetness * (monsoonTrackMultiplier - summerTrackMultiplier);
            float snowBoost = _snowCoverage * (winterTrackMultiplier - summerTrackMultiplier);
            WeatherDeformationMultiplier = Mathf.Max(0.25f, summerTrackMultiplier + Mathf.Max(wetBoost, snowBoost));
        }

        /// <summary>
        /// Forces any pending delayed-LOD heightmap modifications to apply and update the TerrainCollider.
        /// </summary>
        public void FlushDelayedHeightmapChanges()
        {
            if (_runtimeTerrainData == null)
            {
                return;
            }

            _runtimeTerrainData.SyncHeightmap();
            if (_terrainCollider != null)
            {
                _terrainCollider.terrainData = _runtimeTerrainData;
            }

            _hasPendingLodSync = false;
            _lastLodSyncTime = Time.time;
        }

        public bool IsWorldPositionOnTerrain(Vector3 worldPos)
        {
            if (!EnsureInitialized())
            {
                return false;
            }

            Vector3 terrainPos = targetTerrain.transform.position;
            Vector3 terrainSize = _runtimeTerrainData.size;
            return worldPos.x >= terrainPos.x && worldPos.x <= terrainPos.x + terrainSize.x &&
                   worldPos.z >= terrainPos.z && worldPos.z <= terrainPos.z + terrainSize.z;
        }

        public float GetTerrainHeightAt(Vector3 worldPos)
        {
            if (!EnsureInitialized())
            {
                return worldPos.y;
            }

            return targetTerrain.SampleHeight(worldPos) + targetTerrain.transform.position.y;
        }

        private bool EnsureInitialized()
        {
            if (IsInitialized && _runtimeTerrainData != null && targetTerrain != null)
            {
                return true;
            }

            return InitializeRuntimeTerrain();
        }

        private void PaintCraterScorch(Vector3 worldPos, float scorchRadius, int targetLayer)
        {
            if (targetLayer < 0 || targetLayer >= _alphamapLayers || _alphamapWidth <= 0 || _alphamapHeight <= 0)
            {
                return;
            }

            Vector3 terrainPos = targetTerrain.transform.position;
            Vector3 terrainSize = _runtimeTerrainData.size;

            float normX = (worldPos.x - terrainPos.x) / terrainSize.x;
            float normZ = (worldPos.z - terrainPos.z) / terrainSize.z;

            int centerX = Mathf.RoundToInt(normX * (_alphamapWidth - 1));
            int centerZ = Mathf.RoundToInt(normZ * (_alphamapHeight - 1));

            int radX = Mathf.CeilToInt(scorchRadius * (_alphamapWidth - 1) / terrainSize.x);
            int radZ = Mathf.CeilToInt(scorchRadius * (_alphamapHeight - 1) / terrainSize.z);

            int startX = Mathf.Clamp(centerX - radX, 0, _alphamapWidth - 1);
            int endX = Mathf.Clamp(centerX + radX, 0, _alphamapWidth - 1);
            int startZ = Mathf.Clamp(centerZ - radZ, 0, _alphamapHeight - 1);
            int endZ = Mathf.Clamp(centerZ + radZ, 0, _alphamapHeight - 1);

            int patchW = endX - startX + 1;
            int patchH = endZ - startZ + 1;
            if (patchW <= 0 || patchH <= 0)
            {
                return;
            }

            float[,,] alphas = _runtimeTerrainData.GetAlphamaps(startX, startZ, patchW, patchH);
            float invW = _alphamapWidth > 1 ? 1f / (_alphamapWidth - 1) : 1f;
            float invH = _alphamapHeight > 1 ? 1f / (_alphamapHeight - 1) : 1f;

            for (int z = 0; z < patchH; z++)
            {
                float sampleWorldZ = terrainPos.z + (startZ + z) * invH * terrainSize.z;
                float dz = sampleWorldZ - worldPos.z;

                for (int x = 0; x < patchW; x++)
                {
                    float sampleWorldX = terrainPos.x + (startX + x) * invW * terrainSize.x;
                    float dx = sampleWorldX - worldPos.x;
                    float dist = Mathf.Sqrt(dx * dx + dz * dz);

                    if (dist >= scorchRadius)
                    {
                        continue;
                    }

                    float t = dist / scorchRadius;
                    float blend = Mathf.Clamp01(Mathf.Pow(1f - t, 1.5f) * scorchPaintStrength);

                    float currentTarget = alphas[z, x, targetLayer];
                    float newTarget = Mathf.Lerp(currentTarget, 1f, blend);
                    float remaining = 1f - newTarget;
                    float otherSum = 1f - currentTarget;

                    for (int l = 0; l < _alphamapLayers; l++)
                    {
                        if (l == targetLayer)
                        {
                            alphas[z, x, l] = newTarget;
                        }
                        else if (otherSum > 0.0001f)
                        {
                            alphas[z, x, l] = alphas[z, x, l] * (remaining / otherSum);
                        }
                        else
                        {
                            alphas[z, x, l] = 0f;
                        }
                    }
                }
            }

            _runtimeTerrainData.SetAlphamaps(startX, startZ, alphas);
        }

        private bool IsHardSurfaceAt(Vector3 worldPos)
        {
            if (_alphamapLayers <= 1 || _alphamapWidth <= 0 || _alphamapHeight <= 0)
            {
                return false;
            }

            Vector3 terrainPos = targetTerrain.transform.position;
            Vector3 terrainSize = _runtimeTerrainData.size;

            int ax = Mathf.Clamp(Mathf.RoundToInt(((worldPos.x - terrainPos.x) / terrainSize.x) * (_alphamapWidth - 1)), 0, _alphamapWidth - 1);
            int az = Mathf.Clamp(Mathf.RoundToInt(((worldPos.z - terrainPos.z) / terrainSize.z) * (_alphamapHeight - 1)), 0, _alphamapHeight - 1);

            float[,,] sample = _runtimeTerrainData.GetAlphamaps(ax, az, 1, 1);

            float hardWeight = 0f;
            if (hardSurfaceLayerIndices != null && hardSurfaceLayerIndices.Length > 0)
            {
                for (int i = 0; i < hardSurfaceLayerIndices.Length; i++)
                {
                    int idx = hardSurfaceLayerIndices[i];
                    if (idx >= 0 && idx < _alphamapLayers)
                    {
                        hardWeight += sample[0, 0, idx];
                    }
                }
                return hardWeight >= hardSurfaceThreshold;
            }

            TerrainLayer[] layers = _runtimeTerrainData.terrainLayers;
            if (layers == null || layers.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < layers.Length && i < _alphamapLayers; i++)
            {
                TerrainLayer layer = layers[i];
                if (layer == null) continue;

                string layerName = layer.name.ToLowerInvariant();
                if (layerName.Contains("asphalt") ||
                    layerName.Contains("road") ||
                    layerName.Contains("concrete") ||
                    layerName.Contains("pavement") ||
                    layerName.Contains("stone"))
                {
                    hardWeight += sample[0, 0, i];
                }
            }

            return hardWeight >= hardSurfaceThreshold;
        }

        private int ResolveScorchLayerIndex()
        {
            if (_alphamapLayers <= 1)
            {
                return -1;
            }

            if (scorchLayerIndex >= 0 && scorchLayerIndex < _alphamapLayers)
            {
                return scorchLayerIndex;
            }

            TerrainLayer[] layers = _runtimeTerrainData.terrainLayers;
            if (layers != null)
            {
                for (int i = 0; i < layers.Length && i < _alphamapLayers; i++)
                {
                    if (layers[i] == null) continue;
                    string lower = layers[i].name.ToLowerInvariant();
                    if (lower.Contains("scorch") || lower.Contains("burn") || lower.Contains("ash") || lower.Contains("char"))
                    {
                        return i;
                    }
                }

                for (int i = 0; i < layers.Length && i < _alphamapLayers; i++)
                {
                    if (layers[i] == null) continue;
                    string lower = layers[i].name.ToLowerInvariant();
                    if (lower.Contains("dirt") || lower.Contains("mud") || lower.Contains("dark"))
                    {
                        return i;
                    }
                }
            }

            return _alphamapLayers - 1;
        }

        private void RestoreOriginalTerrainAsset()
        {
            if (targetTerrain != null && _originalTerrainData != null)
            {
                targetTerrain.terrainData = _originalTerrainData;
                if (_terrainCollider != null)
                {
                    _terrainCollider.terrainData = _originalTerrainData;
                }
            }

            if (_runtimeTerrainData != null)
            {
                Destroy(_runtimeTerrainData);
                _runtimeTerrainData = null;
            }

            IsInitialized = false;
            _hasPendingLodSync = false;
        }
    }
}
