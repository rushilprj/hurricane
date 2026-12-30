#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hurricane.Editor
{
    /// <summary>
    /// 1-Codebase Dual-Target Build Pipeline for WebGL (Browser Play) and Android (Google Play Store .aab).
    /// </summary>
    public static class HurricaneBuildPipeline
    {
        private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
        private const string MobileRpAssetPath = "Assets/Settings/Mobile_RPAsset.asset";
        private const string WebGlOutputDir = "Builds/WebGL";
        private const string AndroidAabPath = "Builds/Android/Hurricane.aab";
        private const string AndroidPackageId = "com.rushilprj.hurricane";

        [MenuItem("Hurricane/Build/1. Configure Dual-Target Settings")]
        public static void ConfigureDualTargetSettings()
        {
            EnsureSampleSceneInBuildSettings();

            // Shared Product / Company Info
            PlayerSettings.companyName = "rushilprj";
            PlayerSettings.productName = "Hurricane";

            // WebGL Settings (Browser Play: Desktop + Mobile)
            PlayerSettings.WebGL.template = "PROJECT:HurricaneWeb";
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;

            // Android Settings (Google Play Store .aab)
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AndroidPackageId);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)24;
            EditorUserBuildSettings.buildAppBundle = true;

            // Assign Mobile URP Asset for fast WebGL + Android performance
            RenderPipelineAsset mobileRp = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(MobileRpAssetPath);
            if (mobileRp != null)
            {
                GraphicsSettings.defaultRenderPipeline = mobileRp;
                QualitySettings.renderPipeline = mobileRp;
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[HurricaneBuildPipeline] Dual-target settings configured (WebGL HurricaneWeb + Android IL2CPP ARM64 .aab + Mobile_RPAsset).");
        }

        [MenuItem("Hurricane/Build/2. Build WebGL (Browser Play)")]
        public static bool BuildWebGL()
        {
            ConfigureDualTargetSettings();

            if (!Directory.Exists(WebGlOutputDir))
            {
                Directory.CreateDirectory(WebGlOutputDir);
            }

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = GetBuildScenes(),
                locationPathName = WebGlOutputDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            bool ok = report.summary.result == BuildResult.Succeeded;
            if (ok)
            {
                Debug.Log($"[HurricaneBuildPipeline] WebGL build succeeded at '{WebGlOutputDir}' ({report.summary.totalSize / (1024f * 1024f):0.0} MB).");
            }
            else
            {
                Debug.LogError($"[HurricaneBuildPipeline] WebGL build failed: {report.summary.result} ({report.summary.totalErrors} errors).");
            }
            return ok;
        }

        [MenuItem("Hurricane/Build/3. Build Android Play Store (.aab)")]
        public static bool BuildAndroidPlayStore()
        {
            ConfigureDualTargetSettings();

            string androidDir = Path.GetDirectoryName(AndroidAabPath);
            if (!string.IsNullOrEmpty(androidDir) && !Directory.Exists(androidDir))
            {
                Directory.CreateDirectory(androidDir);
            }

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = GetBuildScenes(),
                locationPathName = AndroidAabPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            bool ok = report.summary.result == BuildResult.Succeeded;
            if (ok)
            {
                Debug.Log($"[HurricaneBuildPipeline] Android Play Store (.aab) build succeeded at '{AndroidAabPath}' ({report.summary.totalSize / (1024f * 1024f):0.0} MB).");
            }
            else
            {
                Debug.LogError($"[HurricaneBuildPipeline] Android (.aab) build failed: {report.summary.result} ({report.summary.totalErrors} errors).");
            }
            return ok;
        }

        [MenuItem("Hurricane/Build/4. Build Both (Browser + Play Store)")]
        public static void BuildBothTargets()
        {
            bool webOk = BuildWebGL();
            bool androidOk = BuildAndroidPlayStore();

            string summary = $"WebGL (Browser): {(webOk ? "SUCCEEDED" : "FAILED")}\nAndroid (.aab): {(androidOk ? "SUCCEEDED" : "FAILED")}";
            Debug.Log($"[HurricaneBuildPipeline] Dual-Target Build Complete:\n{summary}");
            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog("Hurricane Dual-Target Build", summary, "OK");
            }
        }

        private static void EnsureSampleSceneInBuildSettings()
        {
            if (!File.Exists(SampleScenePath)) return;

            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool found = false;
            for (int i = 0; i < scenes.Count; i++)
            {
                if (string.Equals(scenes[i].path, SampleScenePath, StringComparison.OrdinalIgnoreCase))
                {
                    scenes[i].enabled = true;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                scenes.Insert(0, new EditorBuildSettingsScene(SampleScenePath, true));
            }

            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static string[] GetBuildScenes()
        {
            var enabled = new List<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene.enabled && !string.IsNullOrEmpty(scene.path))
                {
                    enabled.Add(scene.path);
                }
            }

            if (enabled.Count == 0 && File.Exists(SampleScenePath))
            {
                enabled.Add(SampleScenePath);
            }

            return enabled.ToArray();
        }
    }
}
#endif
