using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ForestExpedition.Rendering
{
    /// <summary>Owns the forest's lighting, camera treatment and water surface.</summary>
    public sealed class ForestAtmosphere : MonoBehaviour
    {
        public const float WaterLevel = 0f;

        private VolumeProfile profile;

        public static ForestAtmosphere Create(Camera camera, Transform viewer)
        {
            if (camera == null) throw new ArgumentNullException(nameof(camera));
            if (viewer == null) throw new ArgumentNullException(nameof(viewer));

            var atmosphere = new GameObject("Forest atmosphere").AddComponent<ForestAtmosphere>();
            atmosphere.Initialize(camera, viewer);
            return atmosphere;
        }

        private void Initialize(Camera camera, Transform viewer)
        {
            ConfigureCamera(camera, viewer);
            CreateSun();
            CreateEnvironment();
            CreateWater();
        }

        private static void ConfigureCamera(Camera camera, Transform viewer)
        {
            camera.nearClipPlane = 0.08f;
            camera.farClipPlane = 550f;
            camera.allowHDR = true;
            camera.allowMSAA = false;

            var data = camera.GetComponent<HDAdditionalCameraData>();
            if (data == null) data = camera.gameObject.AddComponent<HDAdditionalCameraData>();
            data.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
            data.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
            data.taaSharpenStrength = 0.18f;
            data.volumeLayerMask = ~0;
            data.volumeAnchorOverride = viewer;
            data.customRenderingSettings = true;

            EnableFrameFeature(data, FrameSettingsField.Water);
            EnableFrameFeature(data, FrameSettingsField.Refraction);
            EnableFrameFeature(data, FrameSettingsField.SSR);
            EnableFrameFeature(data, FrameSettingsField.SSAO);
            EnableFrameFeature(data, FrameSettingsField.AtmosphericScattering);
            EnableFrameFeature(data, FrameSettingsField.Volumetrics);
            EnableFrameFeature(data, FrameSettingsField.ReprojectionForVolumetrics);
            EnableFrameFeature(data, FrameSettingsField.VolumetricClouds);
            EnableFrameFeature(data, FrameSettingsField.Postprocess);
            EnableFrameFeature(data, FrameSettingsField.ExposureControl);
        }

        private static void EnableFrameFeature(HDAdditionalCameraData camera, FrameSettingsField field)
        {
            camera.renderingPathCustomFrameSettings.SetEnabled(field, true);
            camera.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field] = true;
        }

        private void CreateSun()
        {
            var sunObject = new GameObject("Morning sunlight");
            sunObject.transform.SetParent(transform, false);
            sunObject.transform.rotation = Quaternion.Euler(
                RenderingArgument("--sun-elevation", 48f, 10f, 85f),
                RenderingArgument("--sun-azimuth", -42f, -180f, 180f), 0f);
            var sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = Color.white;
            sun.useColorTemperature = true;
            sun.colorTemperature = 6250f;
            sun.intensity = 35000f;
            sun.shadows = LightShadows.Soft;
            var additional = sunObject.AddComponent<HDAdditionalLightData>();
            additional.angularDiameter = 0.8f;
            additional.volumetricDimmer = 0.65f;
            // HDRP owns these biases; native Light shadowBias does not configure its shadow maps.
            additional.normalBias = 0.75f;
            additional.slopeBias = 0.5f;
            RenderSettings.sun = sun;
        }

        private void CreateEnvironment()
        {
            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Forest morning environment";
            volume.sharedProfile = profile;

            var environment = profile.Add<VisualEnvironment>(true);
            environment.skyType.Override((int)SkyType.PhysicallyBased);
            environment.skyAmbientMode.Override(SkyAmbientMode.Dynamic);

            var sky = profile.Add<PhysicallyBasedSky>(true);
            sky.groundTint.Override(new Color(0.13f, 0.16f, 0.1f));
            sky.updateMode.Override(EnvironmentUpdateMode.OnChanged);

            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--clear-sky") < 0)
            {
                var clouds = profile.Add<VolumetricClouds>(true);
                clouds.enable.Override(true);
                clouds.cloudControl.Override(VolumetricClouds.CloudControl.Simple);
                clouds.cloudSimpleMode.Override(VolumetricClouds.CloudSimpleMode.Quality);
                clouds.cloudPreset = VolumetricClouds.CloudPresets.Sparse;
                clouds.bottomAltitude.Override(1600f);
                clouds.altitudeRange.Override(1400f);
            }

            var exposure = profile.Add<Exposure>(true);
            exposure.mode.Override(ExposureMode.Fixed);
            exposure.fixedExposure.Override(RenderingArgument("--exposure", 11.6f, 8f, 16f));

            profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.ACES);
            var color = profile.Add<ColorAdjustments>(true);
            color.contrast.Override(1f);
            color.saturation.Override(3f);

            var indirect = profile.Add<IndirectLightingController>(true);
            indirect.indirectDiffuseLightingMultiplier.Override(1.35f);
            indirect.reflectionLightingMultiplier.Override(1.1f);

            var fog = profile.Add<Fog>(true);
            fog.enabled.Override(true);
            fog.enableVolumetricFog.Override(true);
            fog.colorMode.Override(FogColorMode.SkyColor);
            fog.albedo.Override(new Color(0.88f, 0.94f, 0.96f));
            // The terrain rises above sea level; keep mist around the canopy as well as the river.
            fog.meanFreePath.Override(RenderingArgument("--mist-distance", 130f, 30f, 400f));
            fog.baseHeight.Override(6f);
            fog.maximumHeight.Override(60f);
            fog.anisotropy.Override(0.25f);
            fog.depthExtent.Override(320f);
            fog.maxFogDistance.Override(550f);

            var shadows = profile.Add<HDShadowSettings>(true);
            shadows.maxShadowDistance.Override(135f);
            shadows.cascadeShadowSplitCount.Override(4);

            var ambientOcclusion = profile.Add<ScreenSpaceAmbientOcclusion>(true);
            ambientOcclusion.intensity.Override(0.6f);
            ambientOcclusion.radius.Override(0.65f);
            ambientOcclusion.directLightingStrength.Override(0.12f);

            var reflections = profile.Add<ScreenSpaceReflection>(true);
            reflections.enabled.Override(true);
            reflections.depthBufferThickness.Override(0.1f);

            var water = profile.Add<WaterRendering>(true);
            water.enable.Override(true);
            water.triangleSize.Override(40f);

            profile.Add<Bloom>(true).intensity.Override(0.06f);
            profile.Add<Vignette>(true).intensity.Override(0.04f);
        }

        private void CreateWater()
        {
            var waterObject = new GameObject("Forest lake and river surface");
            waterObject.transform.SetParent(transform, false);
            waterObject.transform.position = new Vector3(0f, WaterLevel, 0f);
            var water = waterObject.AddComponent<WaterSurface>();
            water.surfaceType = WaterSurfaceType.OceanSeaLake;
            water.geometryType = WaterGeometryType.Infinite;
            water.repetitionSize = 180f;
            water.largeWindSpeed = 10f;
            water.largeOrientationValue = 25f;
            water.largeBand0Multiplier = 0.12f;
            water.largeBand1Multiplier = 0.18f;
            water.ripples = true;
            water.ripplesMotionMode = WaterPropertyOverrideMode.Custom;
            water.ripplesWindSpeed = RenderingArgument("--water-wind", 8f, 0f, 30f);
            water.ripplesOrientationValue = 35f;
            water.timeMultiplier = 0.65f;
            water.refractionColor = new Color(0.24f, 0.5f, 0.4f);
            water.scatteringColor = new Color(0.1f, 0.29f, 0.23f);
            water.absorptionDistance = 4.5f;
            water.maxRefractionDistance = 0.65f;
            water.startSmoothness = 0.95f;
            water.endSmoothness = 0.9f;
            water.caustics = true;
            water.causticsIntensity = 0.15f;
            water.foam = false;
            water.tessellation = false;
            water.scriptInteractions = false;
        }

        private void OnDestroy()
        {
            if (profile != null) Destroy(profile);
        }

        private static float RenderingArgument(string name, float fallback, float minimum, float maximum)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            for (int i = 1; i + 1 < arguments.Length; i++)
            {
                if (arguments[i] == name && float.TryParse(arguments[i + 1], NumberStyles.Float,
                    CultureInfo.InvariantCulture, out float value) && !float.IsNaN(value))
                    return Mathf.Clamp(value, minimum, maximum);
            }
            return fallback;
        }
    }
}
