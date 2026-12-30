using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Hurricane.Graphics
{
    /// <summary>
    /// URP-compatible Planar Reflection pass using a mirrored Camera + RenderTexture.
    /// Publishes global _PlanarReflectionTex and _PlanarReflectionMatrix for Hurricane/Water.
    /// </summary>
    [ExecuteAlways]
    public class PlanarReflectionController : MonoBehaviour
    {
        public static PlanarReflectionController Instance { get; private set; }

        private static readonly int PlanarReflectionTexId = Shader.PropertyToID("_PlanarReflectionTex");
        private static readonly int PlanarReflectionMatrixId = Shader.PropertyToID("_PlanarReflectionMatrix");

        [Header("Reflection Plane")]
        [SerializeField] private float waterPlaneY = 0f;
        [SerializeField] private bool useTransformY = true;
        [SerializeField] private float clipPlaneOffset = 0.05f;

        [Header("Quality & Layers")]
        [SerializeField, Range(0.25f, 1.0f)] private float resolutionScale = 0.5f;
        [SerializeField] private LayerMask reflectionLayers = ~0;
        [SerializeField] private bool renderShadowsInReflection = false;
        [SerializeField] private bool reflectionEnabled = true;

        private Camera _reflectionCamera;
        private RenderTexture _reflectionRT;
        private int _lastWidth;
        private int _lastHeight;
        private bool _isRendering;

        public RenderTexture ReflectionTexture => _reflectionRT;
        public bool IsReflectionEnabled => reflectionEnabled;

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
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            CleanupResources();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            CleanupResources();
        }

        public void SetReflectionPlaneY(float y)
        {
            useTransformY = false;
            waterPlaneY = y;
        }

        public void SetResolutionScale(float scale)
        {
            resolutionScale = Mathf.Clamp(scale, 0.25f, 1.0f);
        }

        public void SetReflectionEnabled(bool enabled)
        {
            reflectionEnabled = enabled;
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera srcCamera)
        {
            if (!reflectionEnabled || _isRendering || srcCamera == null)
                return;

            if (srcCamera == _reflectionCamera)
                return;

            if (srcCamera.cameraType != CameraType.Game && srcCamera.cameraType != CameraType.SceneView)
                return;

            _isRendering = true;
            try
            {
                EnsureReflectionResources(srcCamera);
                if (_reflectionCamera == null || _reflectionRT == null)
                    return;

                float planeY = useTransformY ? transform.position.y : waterPlaneY;
                Vector3 planePos = new Vector3(srcCamera.transform.position.x, planeY, srcCamera.transform.position.z);
                Vector3 planeNormal = Vector3.up;

                UpdateReflectionCamera(srcCamera, planePos, planeNormal);

                // Compute world-to-projection matrix for shader UV projection
                Matrix4x4 proj = GL.GetGPUProjectionMatrix(_reflectionCamera.projectionMatrix, true);
                Matrix4x4 vp = proj * _reflectionCamera.worldToCameraMatrix;
                Shader.SetGlobalTexture(PlanarReflectionTexId, _reflectionRT);
                Shader.SetGlobalMatrix(PlanarReflectionMatrixId, vp);

                bool oldInvertCulling = GL.invertCulling;
                GL.invertCulling = true;
                try
                {
                    var request = new UniversalRenderPipeline.SingleCameraRequest
                    {
                        destination = _reflectionRT
                    };
                    if (RenderPipeline.SupportsRenderRequest(_reflectionCamera, request))
                    {
                        RenderPipeline.SubmitRenderRequest(_reflectionCamera, request);
                    }
                    else
                    {
#pragma warning disable CS0618
                        UniversalRenderPipeline.RenderSingleCamera(context, _reflectionCamera);
#pragma warning restore CS0618
                    }
                }
                finally
                {
                    GL.invertCulling = oldInvertCulling;
                }
            }
            catch (Exception)
            {
                // Keep main camera rendering safe if reflection pass fails on an unsupported camera
            }
            finally
            {
                _isRendering = false;
            }
        }

        private void EnsureReflectionResources(Camera srcCamera)
        {
            int targetW = Mathf.Max(128, Mathf.RoundToInt(srcCamera.pixelWidth * resolutionScale));
            int targetH = Mathf.Max(128, Mathf.RoundToInt(srcCamera.pixelHeight * resolutionScale));

            if (_reflectionRT == null || _lastWidth != targetW || _lastHeight != targetH)
            {
                if (_reflectionRT != null)
                {
                    _reflectionRT.Release();
                    DestroyImmediateSafe(_reflectionRT);
                }

                _reflectionRT = new RenderTexture(targetW, targetH, 16, RenderTextureFormat.DefaultHDR)
                {
                    name = "Hurricane_PlanarReflectionRT",
                    useMipMap = false,
                    autoGenerateMips = false,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                _reflectionRT.Create();
                _lastWidth = targetW;
                _lastHeight = targetH;
            }

            if (_reflectionCamera == null)
            {
                GameObject camGo = new GameObject("Hurricane_PlanarReflectionCamera")
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                _reflectionCamera = camGo.AddComponent<Camera>();
                _reflectionCamera.enabled = false;

                var urpData = camGo.AddComponent<UniversalAdditionalCameraData>();
                urpData.renderShadows = renderShadowsInReflection;
                urpData.requiresDepthTexture = false;
                urpData.requiresColorTexture = false;
            }
        }

        private void UpdateReflectionCamera(Camera srcCamera, Vector3 planePos, Vector3 planeNormal)
        {
            _reflectionCamera.CopyFrom(srcCamera);
            _reflectionCamera.enabled = false;
            _reflectionCamera.cullingMask = reflectionLayers & ~(1 << LayerMask.NameToLayer("Water"));
            _reflectionCamera.targetTexture = _reflectionRT;

            float d = -Vector3.Dot(planeNormal, planePos) - clipPlaneOffset;
            Vector4 reflectionPlane = new Vector4(planeNormal.x, planeNormal.y, planeNormal.z, d);

            Matrix4x4 reflectionMatrix = CalculateReflectionMatrix(reflectionPlane);
            Vector3 oldPos = srcCamera.transform.position;
            Vector3 newPos = reflectionMatrix.MultiplyPoint(oldPos);

            _reflectionCamera.worldToCameraMatrix = srcCamera.worldToCameraMatrix * reflectionMatrix;

            Vector4 clipPlane = CameraSpacePlane(_reflectionCamera, planePos, planeNormal, 1.0f);
            _reflectionCamera.projectionMatrix = srcCamera.CalculateObliqueMatrix(clipPlane);
            _reflectionCamera.transform.position = newPos;

            Vector3 euler = srcCamera.transform.eulerAngles;
            _reflectionCamera.transform.eulerAngles = new Vector3(-euler.x, euler.y, euler.z);
        }

        private Vector4 CameraSpacePlane(Camera cam, Vector3 pos, Vector3 normal, float sideSign)
        {
            Vector3 offsetPos = pos + normal * clipPlaneOffset;
            Matrix4x4 m = cam.worldToCameraMatrix;
            Vector3 cPos = m.MultiplyPoint(offsetPos);
            Vector3 cNormal = m.MultiplyVector(normal).normalized * sideSign;
            return new Vector4(cNormal.x, cNormal.y, cNormal.z, -Vector3.Dot(cPos, cNormal));
        }

        private static Matrix4x4 CalculateReflectionMatrix(Vector4 plane)
        {
            Matrix4x4 m = Matrix4x4.identity;
            m.m00 = 1f - 2f * plane[0] * plane[0];
            m.m01 = -2f * plane[0] * plane[1];
            m.m02 = -2f * plane[0] * plane[2];
            m.m03 = -2f * plane[3] * plane[0];

            m.m10 = -2f * plane[1] * plane[0];
            m.m11 = 1f - 2f * plane[1] * plane[1];
            m.m12 = -2f * plane[1] * plane[2];
            m.m13 = -2f * plane[3] * plane[1];

            m.m20 = -2f * plane[2] * plane[0];
            m.m21 = -2f * plane[2] * plane[1];
            m.m22 = 1f - 2f * plane[2] * plane[2];
            m.m23 = -2f * plane[3] * plane[2];

            m.m30 = 0f;
            m.m31 = 0f;
            m.m32 = 0f;
            m.m33 = 1f;
            return m;
        }

        private void CleanupResources()
        {
            if (_reflectionCamera != null)
            {
                DestroyImmediateSafe(_reflectionCamera.gameObject);
                _reflectionCamera = null;
            }
            if (_reflectionRT != null)
            {
                _reflectionRT.Release();
                DestroyImmediateSafe(_reflectionRT);
                _reflectionRT = null;
            }
        }

        private static void DestroyImmediateSafe(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }
    }
}
