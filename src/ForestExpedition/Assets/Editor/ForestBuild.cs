using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace ForestExpedition.Editor
{
    /// <summary>Reproducible scene preparation and native Windows player build.</summary>
    public static class ForestBuild
    {
        private const string ScenePath = "Assets/Scenes/Forest.unity";

        public static void PrepareProject()
        {
            ConfigureRendering();
            ConfigurePlayer();
            ForestAssetPreparation.Prepare();
            var assets = AssetDatabase.LoadAssetAtPath<World.ForestAssets>("Assets/Resources/ForestAssets.asset");
            if (assets == null || assets.PineA == null || assets.PineB == null || assets.ForestFloor == null)
                throw new InvalidOperationException("Forest art is incomplete: both pine models and the ground layer are required.");
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Forest expedition").AddComponent<ForestBootstrap>();
            IncludeTerrainEngineResources(assets);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save the forest startup scene.");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("Forest project prepared with HDRP, water and native Windows settings.");
        }

        private static void IncludeTerrainEngineResources(World.ForestAssets assets)
        {
            // Unity requires a serialized Terrain in a build scene to retain native terrain resources.
            // https://docs.unity3d.com/6000.0/Documentation/Manual/terrain-Runtime.html
            const string dataPath = "Assets/Settings/Runtime Terrain Resources.asset";
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(dataPath);
            if (data == null)
            {
                data = new TerrainData { name = "Runtime terrain resources", heightmapResolution = 33,
                    alphamapResolution = 16, baseMapResolution = 16, size = Vector3.one };
                AssetDatabase.CreateAsset(data, dataPath);
            }
            data.terrainLayers = new[] { assets.ForestFloor, assets.Moss, assets.Stone, assets.ForestLitter };
            EditorUtility.SetDirty(data);
            var placeholder = Terrain.CreateTerrainGameObject(data);
            placeholder.name = "Terrain engine resources (disabled build reference)";
            var terrain = placeholder.GetComponent<Terrain>();
            terrain.materialTemplate = assets.TerrainMaterial;
            terrain.drawInstanced = true;
            placeholder.SetActive(false);
        }

        public static void BuildWindows()
        {
            PrepareProject();
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
            var buildDirectory = Path.Combine(repository, "artifacts", "forest", "build");
            Directory.CreateDirectory(buildDirectory);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Path.Combine(buildDirectory, "ForestExpedition.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });

            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException($"Forest build failed: {report.summary.result}; " +
                    $"{report.summary.totalErrors} errors. See the Unity build log.");
            string foleyCredits = Path.Combine(Application.dataPath, "Resources/ForestFoley/CREDITS.txt");
            if (!File.Exists(foleyCredits))
                throw new FileNotFoundException("The recorded foley attribution must accompany the build.", foleyCredits);
            File.Copy(foleyCredits, Path.Combine(buildDirectory, "AUDIO-CREDITS.txt"), true);
            var acknowledgments = new System.Text.StringBuilder("# Forest Expedition asset acknowledgments\n\n");
            string[] sources = Directory.GetFiles(Path.Combine(Application.dataPath, "Art"), "*SOURCES.md");
            Array.Sort(sources, StringComparer.Ordinal);
            foreach (string source in sources)
                acknowledgments.AppendLine(File.ReadAllText(source)).AppendLine();
            File.WriteAllText(Path.Combine(buildDirectory, "ASSET-CREDITS.md"), acknowledgments.ToString());
            Debug.Log($"FOREST_BUILD_OK {report.summary.outputPath} ({report.summary.totalSize} bytes)");
        }

        private static void ConfigureRendering()
        {
            foreach (var assetGuid in AssetDatabase.FindAssets("t:HDRenderPipelineAsset", new[] { "Assets/Settings" }))
            {
                var asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(assetGuid));
                var settings = asset.currentPlatformRenderPipelineSettings;
                settings.supportWater = true;
                settings.supportSSR = true;
                settings.supportSSAO = true;
                settings.supportLightLayers = true;
                settings.supportVolumetrics = true;
                settings.supportVolumetricClouds = true;
                settings.supportRayTracing = false;
                asset.currentPlatformRenderPipelineSettings = settings;
                EditorUtility.SetDirty(asset);
            }

            var pipeline = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>("Assets/Settings/HDRP High Fidelity.asset");
            if (pipeline == null) throw new InvalidOperationException("The HDRP template pipeline asset is missing.");
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.SetQualityLevel(0, false);
            QualitySettings.renderPipeline = pipeline;
            QualitySettings.vSyncCount = 0;
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowDistance = 135f;

            // InstancingStrippingMode is internal in Unity. Its serialized KeepAll value is 2.
            // Runtime vegetation has no baked scene renderers from which Unity could infer variants.
            var graphicsSettings = new SerializedObject(
                AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            var instancingStripping = graphicsSettings.FindProperty("m_InstancingStripping");
            if (instancingStripping == null)
                throw new InvalidOperationException("Unity's instancing shader retention setting was not found.");
            instancingStripping.intValue = 2;
            graphicsSettings.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "Forest Expedition";
            PlayerSettings.productName = "Forest Expedition";
            PlayerSettings.bundleVersion = "0.5.0";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Low);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
                // The previous local player lost its D3D12 device (DXGI_ERROR_DEVICE_HUNG).
                // HDRP supports the same rasterized features on D3D11; retain D3D12 for diagnostics.
                new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12 });
        }
    }
}
