using System.IO;
using System.Linq;
using PhysioVR.Contracts;
using PhysioVR.Core;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace PhysioVR.EditorTools
{
    /// <summary>Reproducible project settings and build. Menu: PhysioVR.</summary>
    public static class ProjectSetup
    {
        const string Settings = "Assets/_App/Settings";
        const string Resources = "Assets/_App/Core/Resources";
        const string BootScene = "Assets/_App/Scenes/Boot.unity";
        const string Output = "Builds/Windows/PhysioVR.exe";

        [MenuItem("PhysioVR/1. Configure project")]
        public static void Configure()
        {
            Directory.CreateDirectory(Settings);
            Directory.CreateDirectory(Resources);
            Directory.CreateDirectory(Path.GetDirectoryName(BootScene));
            AssetDatabase.Refresh();

            ConfigurePlayer();
            ConfigureRendering();
            ConfigureXr();
            CreateBootScene();
            ModuleScenes.CreateMissing();
            RegisterScenes();
            AssetDatabase.SaveAssets();
        }

        static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "PhysioVR";
            PlayerSettings.productName = "PhysioVR";
            PlayerSettings.bundleVersion = "0.2.0"; // stored with every session; the installer reads it
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
                new[] { GraphicsDeviceType.Direct3D12, GraphicsDeviceType.Direct3D11 });

            // Input System only. Takes effect the next time the Editor starts.
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            settings.FindProperty("activeInputHandler").intValue = 1;
            // The app must not send anything anywhere, and this is on by default.
            settings.FindProperty("submitAnalytics").boolValue = false;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        static void ConfigureRendering()
        {
            string pipelinePath = Settings + "/URP.asset";
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (pipeline == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, Settings + "/URP_Renderer.asset");
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                pipeline.msaaSampleCount = 4;
                AssetDatabase.CreateAsset(pipeline, pipelinePath);
            }
            pipeline.supportsHDR = false; // not used; avoids an extra copy per eye
            EditorUtility.SetDirty(pipeline);
            GraphicsSettings.defaultRenderPipeline = pipeline;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i);
                QualitySettings.renderPipeline = pipeline;
                QualitySettings.vSyncCount = 0; // the XR runtime paces frames
            }
            QualitySettings.SetQualityLevel(current);

            string materialPath = Resources + "/Reference.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(materialPath) == null)
            {
                var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                material.SetColor("_BaseColor", new Color(0.22f, 0.27f, 0.33f));
                AssetDatabase.CreateAsset(material, materialPath);
            }
        }

        static void ConfigureXr()
        {
            const BuildTargetGroup group = BuildTargetGroup.Standalone;
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget))
            {
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget, Settings + "/XRGeneralSettings.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            }
            if (!perTarget.HasSettingsForBuildTarget(group)) perTarget.CreateDefaultSettingsForBuildTarget(group);
            if (!perTarget.HasManagerSettingsForBuildTarget(group)) perTarget.CreateDefaultManagerSettingsForBuildTarget(group);

            var manager = perTarget.ManagerSettingsForBuildTarget(group);
            if (!XRPackageMetadataStore.AssignLoader(manager, "UnityEngine.XR.OpenXR.OpenXRLoader", group))
                throw new System.InvalidOperationException("Could not enable the OpenXR loader.");

            FeatureHelpers.RefreshFeatures(group);
            foreach (var feature in OpenXRSettings.GetSettingsForBuildTargetGroup(group).GetFeatures())
            {
                if (feature is OculusTouchControllerProfile || feature is MetaQuestTouchPlusControllerProfile)
                {
                    feature.enabled = true;
                    EditorUtility.SetDirty(feature);
                }
            }
            EditorUtility.SetDirty(perTarget);
        }

        static void CreateBootScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("App").AddComponent<AppBootstrap>();
            EditorSceneManager.SaveScene(scene, BootScene);
        }

        // Boot first, then the scene of every module definition, so a new module needs no edit here.
        static string[] RegisterScenes()
        {
            var moduleScenes = AssetDatabase.FindAssets("t:ModuleDefinition")
                .Select(guid => AssetDatabase.LoadAssetAtPath<ModuleDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
                .OrderBy(module => module.order)
                .Select(module => AssetDatabase.FindAssets($"t:Scene {module.sceneName}")
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .Single(path => Path.GetFileNameWithoutExtension(path) == module.sceneName));
            var scenes = new[] { BootScene }.Concat(moduleScenes).ToArray();
            EditorBuildSettings.scenes = scenes.Select(path => new EditorBuildSettingsScene(path, true)).ToArray();
            return scenes;
        }

        [MenuItem("PhysioVR/2. Build Windows app")]
        public static void Build()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = RegisterScenes(),
                locationPathName = Output,
                target = BuildTarget.StandaloneWindows64,
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new System.InvalidOperationException("Build failed: " + report.summary.result);
            Debug.Log("Built " + Output);
        }
    }
}
