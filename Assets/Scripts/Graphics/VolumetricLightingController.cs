using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hurricane.Graphics
{
    /// <summary>
    /// Manages URP volumetric light shafts / god-ray cones (sun shafts, streetlamps,
    /// and car headlights) using HurricaneVolumetricBeam.shader, plus per-season
    /// atmospheric fog and volumetric scattering intensity controls.
    /// </summary>
    [DisallowMultipleComponent]
    public class VolumetricLightingController : MonoBehaviour
    {
        public static VolumetricLightingController Instance { get; private set; }

        public enum BeamType
        {
            SunShaft = 0,
            Streetlamp = 1,
            Headlight = 2
        }

        [Serializable]
        public struct VolumetricSeasonSettings
        {
            public bool fogEnabled;
            public Color fogColor;
            [Range(0f, 0.08f)] public float fogDensity;
            [Range(0f, 3f)] public float sunShaftIntensity;
            [Range(0f, 3f)] public float artificialBeamMultiplier;
            public Color sunShaftColor;
            [Range(0f, 3f)] public float shimmerSpeed;
        }

        private class BeamEntry
        {
            public GameObject gameObject;
            public MeshRenderer renderer;
            public BeamType type;
            public Color baseColor;
            public float baseIntensity;
            public Vector3 anchorOffset;
        }

        private static readonly int ColorProp = Shader.PropertyToID("_Color");
        private static readonly int IntensityProp = Shader.PropertyToID("_Intensity");
        private static readonly int NoiseSpeedProp = Shader.PropertyToID("_NoiseSpeed");
        private static readonly int DepthFadeProp = Shader.PropertyToID("_DepthFade");

        [Header("References")]
        [SerializeField] private Light sunLight;
        [SerializeField] private Transform followTarget;
        [SerializeField] private Shader volumetricBeamShader;

        [Header("Sun Shafts")]
        [SerializeField] private bool autoCreateSunShafts = true;
        [SerializeField] private int sunShaftCount = 5;
        [SerializeField] private float sunShaftSpreadRadius = 42f;
        [SerializeField] private float sunShaftLength = 75f;
        [SerializeField] private float sunShaftRadius = 11f;

        [Header("Season Atmospheric Presets")]
        [SerializeField] private SeasonVisualPreset initialSeason = SeasonVisualPreset.Summer;
        [SerializeField] private float blendSpeed = 2.0f;

        [SerializeField] private VolumetricSeasonSettings summerSettings = new VolumetricSeasonSettings
        {
            fogEnabled = true,
            fogColor = new Color(0.78f, 0.85f, 0.94f, 1f),
            fogDensity = 0.0032f,
            sunShaftIntensity = 0.58f,
            artificialBeamMultiplier = 0.55f,
            sunShaftColor = new Color(1.0f, 0.91f, 0.70f, 0.42f),
            shimmerSpeed = 0.45f
        };

        [SerializeField] private VolumetricSeasonSettings winterSettings = new VolumetricSeasonSettings
        {
            fogEnabled = true,
            fogColor = new Color(0.72f, 0.79f, 0.88f, 1f),
            fogDensity = 0.0085f,
            sunShaftIntensity = 0.36f,
            artificialBeamMultiplier = 1.0f,
            sunShaftColor = new Color(0.84f, 0.92f, 1.0f, 0.38f),
            shimmerSpeed = 0.35f
        };

        [SerializeField] private VolumetricSeasonSettings monsoonSettings = new VolumetricSeasonSettings
        {
            fogEnabled = true,
            fogColor = new Color(0.32f, 0.38f, 0.45f, 1f),
            fogDensity = 0.0165f,
            sunShaftIntensity = 0.14f,
            artificialBeamMultiplier = 1.45f,
            sunShaftColor = new Color(0.68f, 0.78f, 0.88f, 0.30f),
            shimmerSpeed = 1.15f
        };

        private readonly List<BeamEntry> _beams = new List<BeamEntry>();
        private readonly List<BeamEntry> _sunShaftBeams = new List<BeamEntry>();

        private Mesh _coneMesh;
        private Material _sharedMaterial;
        private MaterialPropertyBlock _propBlock;

        private VolumetricSeasonSettings _currentSettings;
        private VolumetricSeasonSettings _targetSettings;
        private SeasonVisualPreset _currentSeason = SeasonVisualPreset.Summer;

        public SeasonVisualPreset CurrentSeason => _currentSeason;
        public float CurrentFogDensity => _currentSettings.fogDensity;
        public Color CurrentFogColor => _currentSettings.fogColor;
        public float SunScatteringIntensity => _currentSettings.sunShaftIntensity;
        public float ArtificialScatteringMultiplier => _currentSettings.artificialBeamMultiplier;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            _propBlock = new MaterialPropertyBlock();
            EnsureResources();
            ApplySeasonPreset(initialSeason, true);

            if (autoCreateSunShafts && _sunShaftBeams.Count == 0)
            {
                CreateSunShafts(sunShaftCount, sunShaftSpreadRadius);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            if (_coneMesh != null)
            {
                Destroy(_coneMesh);
                _coneMesh = null;
            }

            if (_sharedMaterial != null)
            {
                Destroy(_sharedMaterial);
                _sharedMaterial = null;
            }
        }

        private void Update()
        {
            float t = 1f - Mathf.Exp(-Mathf.Max(0.1f, blendSpeed) * Time.deltaTime);
            _currentSettings = LerpSettings(_currentSettings, _targetSettings, t);

            ApplyFogState(_currentSettings);
            UpdateSunShaftsTransform();
            UpdateBeamMaterials();
        }

        public void EnsureResources()
        {
            if (_coneMesh == null)
                _coneMesh = BuildConeMesh(24, 0.08f);

            if (_sharedMaterial == null)
            {
                if (volumetricBeamShader == null)
                    volumetricBeamShader = Shader.Find("Hurricane/VolumetricBeam");

                if (volumetricBeamShader == null)
                    volumetricBeamShader = Shader.Find("Universal Render Pipeline/Unlit");

                if (volumetricBeamShader != null)
                {
                    _sharedMaterial = new Material(volumetricBeamShader)
                    {
                        name = "HurricaneVolumetricBeam_Mat",
                        hideFlags = HideFlags.DontSave
                    };
                }
            }

            if (sunLight == null)
            {
                if (RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional)
                {
                    sunLight = RenderSettings.sun;
                }
                else
                {
                    Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
                    foreach (Light l in lights)
                    {
                        if (l != null && l.type == LightType.Directional)
                        {
                            sunLight = l;
                            break;
                        }
                    }
                }
            }

            if (followTarget == null && Camera.main != null)
                followTarget = Camera.main.transform;
        }

        public void ApplySeasonPreset(SeasonVisualPreset preset, bool instant = false)
        {
            _currentSeason = preset;
            _targetSettings = GetSettingsForSeason(preset);

            if (instant)
            {
                _currentSettings = _targetSettings;
                ApplyFogState(_currentSettings);
                UpdateBeamMaterials();
            }
        }

        public void ApplySeasonPreset(string seasonName, bool instant = false)
        {
            if (string.IsNullOrEmpty(seasonName)) return;

            if (Enum.TryParse(seasonName, true, out SeasonVisualPreset parsed))
                ApplySeasonPreset(parsed, instant);
            else if (seasonName.IndexOf("winter", StringComparison.OrdinalIgnoreCase) >= 0)
                ApplySeasonPreset(SeasonVisualPreset.Winter, instant);
            else if (seasonName.IndexOf("monsoon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     seasonName.IndexOf("rain", StringComparison.OrdinalIgnoreCase) >= 0)
                ApplySeasonPreset(SeasonVisualPreset.Monsoon, instant);
            else
                ApplySeasonPreset(SeasonVisualPreset.Summer, instant);
        }

        public void ApplySeasonPreset(int seasonIndex, bool instant = false)
        {
            ApplySeasonPreset((SeasonVisualPreset)Mathf.Clamp(seasonIndex, 0, 2), instant);
        }

        /// <summary>
        /// Allows WeatherSystem or external controllers to override fog & volumetric scattering directly.
        /// </summary>
        public void SetFogAndScattering(float fogDensity, Color fogColor, float sunScatteringIntensity, float artificialMultiplier, bool instant = false)
        {
            VolumetricSeasonSettings custom = _targetSettings;
            custom.fogEnabled = fogDensity > 0.0001f;
            custom.fogDensity = Mathf.Max(0f, fogDensity);
            custom.fogColor = fogColor;
            custom.sunShaftIntensity = Mathf.Max(0f, sunScatteringIntensity);
            custom.artificialBeamMultiplier = Mathf.Max(0f, artificialMultiplier);
            _targetSettings = custom;

            if (instant)
            {
                _currentSettings = _targetSettings;
                ApplyFogState(_currentSettings);
                UpdateBeamMaterials();
            }
        }

        /// <summary>
        /// Spawns directional sun god-ray cones that track the active camera horizontally
        /// and align with the directional sun light.
        /// </summary>
        public void CreateSunShafts(int count = 5, float spreadRadius = 42f)
        {
            EnsureResources();
            ClearSunShafts();

            int clampedCount = Mathf.Clamp(count, 1, 16);
            for (int i = 0; i < clampedCount; i++)
            {
                float angle = (i / (float)clampedCount) * Mathf.PI * 2f;
                float dist = Mathf.Lerp(spreadRadius * 0.35f, spreadRadius, (i % 3 + 1) / 3f);
                Vector3 offset = new Vector3(Mathf.Cos(angle) * dist, 38f, Mathf.Sin(angle) * dist);

                GameObject shaftObj = CreateBeamObject(
                    $"SunShaft_{i}",
                    transform,
                    BeamType.SunShaft,
                    _currentSettings.sunShaftColor,
                    sunShaftLength,
                    sunShaftRadius,
                    _currentSettings.sunShaftIntensity,
                    offset,
                    Vector3.zero);

                if (_beams.Count > 0)
                    _sunShaftBeams.Add(_beams[_beams.Count - 1]);
            }

            UpdateSunShaftsTransform();
        }

        /// <summary>
        /// Attaches a downward volumetric light cone to a streetlamp transform.
        /// </summary>
        public GameObject RegisterStreetlamp(
            Transform lampTransform,
            Color? color = null,
            float height = 10f,
            float radius = 3.2f,
            float intensity = 0.65f,
            Vector3? localOffset = null)
        {
            if (lampTransform == null) return null;
            EnsureResources();

            Color beamColor = color ?? new Color(1.0f, 0.84f, 0.52f, 0.42f);
            Vector3 offset = localOffset ?? Vector3.zero;
            return CreateBeamObject(
                "StreetlampVolumetricCone",
                lampTransform,
                BeamType.Streetlamp,
                beamColor,
                height,
                radius,
                intensity,
                offset,
                new Vector3(90f, 0f, 0f));
        }

        /// <summary>
        /// Attaches a forward volumetric headlight cone to a vehicle headlight transform.
        /// </summary>
        public GameObject RegisterHeadlight(
            Transform headlightTransform,
            Color? color = null,
            float range = 16f,
            float radius = 2.6f,
            float intensity = 0.58f,
            Vector3? localOffset = null)
        {
            if (headlightTransform == null) return null;
            EnsureResources();

            Color beamColor = color ?? new Color(0.95f, 0.97f, 1.0f, 0.44f);
            Vector3 offset = localOffset ?? Vector3.zero;
            return CreateBeamObject(
                "HeadlightVolumetricCone",
                headlightTransform,
                BeamType.Headlight,
                beamColor,
                range,
                radius,
                intensity,
                offset,
                Vector3.zero);
        }

        public void UnregisterBeam(GameObject beamObj)
        {
            if (beamObj == null) return;

            for (int i = _beams.Count - 1; i >= 0; i--)
            {
                if (_beams[i].gameObject == beamObj)
                {
                    _beams.RemoveAt(i);
                }
            }

            for (int i = _sunShaftBeams.Count - 1; i >= 0; i--)
            {
                if (_sunShaftBeams[i].gameObject == beamObj)
                {
                    _sunShaftBeams.RemoveAt(i);
                }
            }

            Destroy(beamObj);
        }

        private void ClearSunShafts()
        {
            for (int i = _sunShaftBeams.Count - 1; i >= 0; i--)
            {
                GameObject go = _sunShaftBeams[i].gameObject;
                _beams.Remove(_sunShaftBeams[i]);
                if (go != null) Destroy(go);
            }
            _sunShaftBeams.Clear();
        }

        private GameObject CreateBeamObject(
            string objectName,
            Transform parent,
            BeamType type,
            Color color,
            float length,
            float radius,
            float intensity,
            Vector3 localOffset,
            Vector3 localEuler)
        {
            GameObject go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localOffset;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            go.transform.localScale = new Vector3(Mathf.Max(0.05f, radius), Mathf.Max(0.05f, radius), Mathf.Max(0.1f, length));

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _coneMesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _sharedMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            var entry = new BeamEntry
            {
                gameObject = go,
                renderer = mr,
                type = type,
                baseColor = color,
                baseIntensity = intensity,
                anchorOffset = localOffset
            };
            _beams.Add(entry);
            return go;
        }

        private void UpdateSunShaftsTransform()
        {
            if (_sunShaftBeams.Count == 0) return;

            if (followTarget == null && Camera.main != null)
                followTarget = Camera.main.transform;

            Vector3 center = followTarget != null ? followTarget.position : Vector3.zero;
            Vector3 sunDir = sunLight != null ? sunLight.transform.forward : new Vector3(0.35f, -0.75f, 0.45f).normalized;
            Quaternion sunRot = Quaternion.LookRotation(sunDir, Vector3.up);

            for (int i = 0; i < _sunShaftBeams.Count; i++)
            {
                BeamEntry entry = _sunShaftBeams[i];
                if (entry.gameObject == null) continue;

                // Place shaft origin upwind/sunward of the offset so the ray sweeps across the camera view
                Vector3 targetPoint = new Vector3(center.x + entry.anchorOffset.x, center.y, center.z + entry.anchorOffset.z);
                entry.gameObject.transform.position = targetPoint - sunDir * (sunShaftLength * 0.45f);
                entry.gameObject.transform.rotation = sunRot;
            }
        }

        private void UpdateBeamMaterials()
        {
            if (_propBlock == null) _propBlock = new MaterialPropertyBlock();

            for (int i = _beams.Count - 1; i >= 0; i--)
            {
                BeamEntry entry = _beams[i];
                if (entry.gameObject == null || entry.renderer == null)
                {
                    _beams.RemoveAt(i);
                    continue;
                }

                float intensity;
                Color color = entry.baseColor;

                if (entry.type == BeamType.SunShaft)
                {
                    intensity = _currentSettings.sunShaftIntensity;
                    color = _currentSettings.sunShaftColor;
                }
                else
                {
                    intensity = entry.baseIntensity * _currentSettings.artificialBeamMultiplier;
                }

                entry.renderer.enabled = intensity > 0.01f;
                if (!entry.renderer.enabled) continue;

                entry.renderer.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(ColorProp, color);
                _propBlock.SetFloat(IntensityProp, intensity);
                _propBlock.SetFloat(NoiseSpeedProp, _currentSettings.shimmerSpeed);
                _propBlock.SetFloat(DepthFadeProp, entry.type == BeamType.SunShaft ? 4.0f : 1.25f);
                entry.renderer.SetPropertyBlock(_propBlock);
            }
        }

        private void ApplyFogState(VolumetricSeasonSettings s)
        {
            RenderSettings.fog = s.fogEnabled;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = s.fogColor;
            RenderSettings.fogDensity = s.fogDensity;
        }

        private VolumetricSeasonSettings GetSettingsForSeason(SeasonVisualPreset preset)
        {
            switch (preset)
            {
                case SeasonVisualPreset.Winter:
                    return winterSettings;
                case SeasonVisualPreset.Monsoon:
                    return monsoonSettings;
                default:
                    return summerSettings;
            }
        }

        private static VolumetricSeasonSettings LerpSettings(VolumetricSeasonSettings a, VolumetricSeasonSettings b, float t)
        {
            return new VolumetricSeasonSettings
            {
                fogEnabled = b.fogEnabled,
                fogColor = Color.Lerp(a.fogColor, b.fogColor, t),
                fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t),
                sunShaftIntensity = Mathf.Lerp(a.sunShaftIntensity, b.sunShaftIntensity, t),
                artificialBeamMultiplier = Mathf.Lerp(a.artificialBeamMultiplier, b.artificialBeamMultiplier, t),
                sunShaftColor = Color.Lerp(a.sunShaftColor, b.sunShaftColor, t),
                shimmerSpeed = Mathf.Lerp(a.shimmerSpeed, b.shimmerSpeed, t)
            };
        }

        /// <summary>
        /// Builds a smooth procedural cone mesh with apex at local (0,0,0) (uv.y = 1)
        /// expanding along +Z to z = 1 with radius = 1 (uv.y = 0).
        /// </summary>
        private static Mesh BuildConeMesh(int radialSegments, float tipRadius)
        {
            radialSegments = Mathf.Max(8, radialSegments);
            int rings = 2;
            int vertsPerRing = radialSegments + 1;
            int vertexCount = rings * vertsPerRing;

            Vector3[] vertices = new Vector3[vertexCount];
            Vector3[] normals = new Vector3[vertexCount];
            Vector2[] uvs = new Vector2[vertexCount];
            int[] triangles = new int[radialSegments * 6];

            for (int r = 0; r < rings; r++)
            {
                float z = r == 0 ? 0f : 1f;
                float radius = r == 0 ? tipRadius : 1f;
                float v = r == 0 ? 1f : 0f;

                for (int s = 0; s <= radialSegments; s++)
                {
                    float u = s / (float)radialSegments;
                    float theta = u * Mathf.PI * 2f;
                    float cos = Mathf.Cos(theta);
                    float sin = Mathf.Sin(theta);

                    int idx = r * vertsPerRing + s;
                    vertices[idx] = new Vector3(cos * radius, sin * radius, z);
                    normals[idx] = new Vector3(cos, sin, -0.35f).normalized;
                    uvs[idx] = new Vector2(u, v);
                }
            }

            int tri = 0;
            for (int s = 0; s < radialSegments; s++)
            {
                int topLeft = s;
                int topRight = s + 1;
                int botLeft = vertsPerRing + s;
                int botRight = vertsPerRing + s + 1;

                triangles[tri++] = topLeft;
                triangles[tri++] = botLeft;
                triangles[tri++] = topRight;

                triangles[tri++] = topRight;
                triangles[tri++] = botLeft;
                triangles[tri++] = botRight;
            }

            Mesh mesh = new Mesh
            {
                name = "HurricaneProceduralVolumetricCone",
                hideFlags = HideFlags.DontSave
            };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
