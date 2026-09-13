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
        private Fog stormFog;
        private float mistDistance;
        private HDRISky stormSky;
        private Light sunLight;
        private WaterSurface riverSurface;
        private float skyLux, waterWind, nextSkyUpdate, nextWaterUpdate;
        public float FogDistance => stormFog != null ? stormFog.meanFreePath.value : 0;
        public float SkyIlluminance => stormSky != null ? stormSky.desiredLuxValue.value : 0;
        public float WaterRippleWind => riverSurface != null ? riverSurface.ripplesWindSpeed : 0;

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
            CreateCloudFill();
            CreateEnvironment();
            CreateWater();
        }

        private static void ConfigureCamera(Camera camera, Transform viewer)
        {
            // The explorer owns close camera clearance for its physical body
            // and equipment. Atmosphere setup must preserve that projection.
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
            EnableFrameFeature(data, FrameSettingsField.Decals);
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
            var sunObject = new GameObject("Last light through rain clouds");
            sunObject.transform.SetParent(transform, false);
            sunObject.transform.rotation = Quaternion.Euler(
                RenderingArgument("--sun-elevation", 5f, 1f, 85f),
                RenderingArgument("--sun-azimuth", -42f, -180f, 180f), 0f);
            var sun = sunObject.AddComponent<Light>();
            sunLight = sun;
            sun.type = LightType.Directional;
            sun.color = Color.white;
            sun.useColorTemperature = true;
            sun.colorTemperature = 7800f;
            sun.intensity = 450f;
            sun.shadows = LightShadows.Soft;
            var additional = sunObject.AddComponent<HDAdditionalLightData>();
            additional.angularDiameter = 3f;
            additional.volumetricDimmer = 0.3f;
            // HDRP owns these biases; native Light shadowBias does not configure its shadow maps.
            additional.normalBias = 0.75f;
            additional.slopeBias = 0.5f;
            RenderSettings.sun = sun;
        }

        private void CreateCloudFill()
        {
            // A soft diffuse sky fill keeps wet materials readable under the dense canopy.
            // It has no visible solar disk, specular highlight, shadow map or volumetric beam.
            var node = new GameObject("Cool light scattered by rain clouds");
            node.transform.SetParent(transform, false);
            node.transform.rotation = Quaternion.Euler(66, 138, 0);
            var fill = node.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.63f, 0.79f, 1f);
            fill.intensity = RenderingArgument("--sky-fill", 24f, 0f, 3000f);
            fill.shadows = LightShadows.None;
            var additional = node.AddComponent<HDAdditionalLightData>();
            additional.interactsWithSky = false;
            additional.affectSpecular = false;
            additional.volumetricDimmer = 0;
        }

        /// <summary>A restrained soft bounce keeps held materials readable beneath the canopy.</summary>
        public static void CreateExplorerFill(Camera camera)
        {
            var node = new GameObject("Soft sky bounce on held equipment");
            node.transform.SetParent(camera.transform, false);
            node.transform.localPosition = new Vector3(-0.2f, 0.55f, 0.65f);
            var fill = node.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.range = 2.2f;
            fill.lightUnit = UnityEngine.Rendering.LightUnit.Candela;
            fill.intensity = RenderingArgument("--equipment-fill", 180f, 0f, 500f);
            fill.color = new Color(0.78f, 0.85f, 0.92f);
            fill.shadows = LightShadows.None;
            var additional = node.AddComponent<HDAdditionalLightData>();
            additional.SetLightLayer(UnityEngine.Rendering.HighDefinition.RenderingLayerMask.RenderingLayer2,
                UnityEngine.Rendering.HighDefinition.RenderingLayerMask.RenderingLayer2);
            // Metal has almost no diffuse response; a broad highlight reveals the receiver's surface.
            additional.affectSpecular = true;
            additional.shapeRadius = 0.3f;
            additional.volumetricDimmer = 0;
        }

        private void CreateEnvironment()
        {
            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Blue hour beneath a storm front";
            volume.sharedProfile = profile;

            var environment = profile.Add<VisualEnvironment>(true);
            environment.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--clear-sky") >= 0)
            {
                environment.skyType.Override((int)SkyType.PhysicallyBased);
                var clearSky = profile.Add<PhysicallyBasedSky>(true);
                clearSky.groundTint.Override(new Color(0.13f, 0.16f, 0.1f));
                clearSky.updateMode.Override(EnvironmentUpdateMode.OnChanged);
            }
            else
            {
                var cubemap = Resources.Load<Cubemap>("ForestSky/overcast_sky");
                if (cubemap == null) throw new InvalidOperationException("The overcast HDR cubemap is missing; run ForestAssetPreparation.PrepareSky.");
                environment.skyType.Override((int)SkyType.HDRI);
                var sky = profile.Add<HDRISky>(true);
                stormSky = sky;
                sky.hdriSky.Override(cubemap);
                sky.skyIntensityMode.Override(SkyIntensityMode.Lux);
                // Cosine-weighted integration of the pinned 2K HDR source, recorded in sky-manifest.json.
                sky.upperHemisphereLuxValue.Override(4.669882f);
                skyLux = RenderingArgument("--sky-lux", 220f, 20f, 10000f);
                sky.desiredLuxValue.Override(skyLux);
                sky.rotation.Override(130);
                sky.distortionMode.Override(HDRISky.DistortionMode.Procedural);
                sky.upperHemisphereOnly.Override(true);
                sky.scrollSpeed.Override(new WindParameter.WindParamaterValue
                    { mode = WindParameter.WindOverrideMode.Custom, customValue = 4 });
                sky.scrollOrientation.Override(new WindParameter.WindParamaterValue
                    { mode = WindParameter.WindOverrideMode.Custom, customValue = 26 });
                sky.updateMode.Override(EnvironmentUpdateMode.Realtime);
                sky.updatePeriod.Override(4);
                Debug.Log("FOREST_SKY source=overcast_soil_puresky lux=" + sky.desiredLuxValue.value
                    + " cubemap=" + cubemap.width + " format=" + cubemap.format);
            }

            var exposure = profile.Add<Exposure>(true);
            exposure.mode.Override(ExposureMode.Fixed);
            exposure.fixedExposure.Override(RenderingArgument("--exposure", 8f, 6f, 16f));

            profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.ACES);
            var color = profile.Add<ColorAdjustments>(true);
            color.contrast.Override(3f);
            color.saturation.Override(-19f);
            color.colorFilter.Override(new Color(0.8f, 0.9f, 1f));

            var indirect = profile.Add<IndirectLightingController>(true);
            indirect.indirectDiffuseLightingMultiplier.Override(RenderingArgument("--ambient-light", 1.4f, 0f, 8f));
            indirect.reflectionLightingMultiplier.Override(1.15f);

            var fog = profile.Add<Fog>(true);
            stormFog = fog;
            fog.enabled.Override(true);
            fog.enableVolumetricFog.Override(true);
            fog.colorMode.Override(FogColorMode.SkyColor);
            fog.albedo.Override(new Color(0.64f, 0.75f, 0.8f));
            // The terrain rises above sea level; keep mist around the canopy as well as the river.
            mistDistance = RenderingArgument("--mist-distance", 76f, 30f, 400f);
            fog.meanFreePath.Override(mistDistance);
            fog.baseHeight.Override(4f);
            fog.maximumHeight.Override(32f);
            fog.anisotropy.Override(0.3f);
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
            profile.Add<Vignette>(true).intensity.Override(0.16f);
        }

        private void CreateWater()
        {
            var waterObject = new GameObject("Forest lake and river surface");
            waterObject.transform.SetParent(transform, false);
            waterObject.transform.position = new Vector3(0f, WaterLevel, 0f);
            var water = waterObject.AddComponent<WaterSurface>();
            riverSurface = water;
            water.surfaceType = WaterSurfaceType.OceanSeaLake;
            water.geometryType = WaterGeometryType.Infinite;
            water.repetitionSize = 180f;
            water.largeWindSpeed = 10f;
            water.largeOrientationValue = 25f;
            water.largeBand0Multiplier = 0.12f;
            water.largeBand1Multiplier = 0.18f;
            water.ripples = true;
            water.ripplesMotionMode = WaterPropertyOverrideMode.Custom;
            waterWind = RenderingArgument("--water-wind", 13f, 0f, 30f);
            water.ripplesWindSpeed = waterWind;
            water.ripplesOrientationValue = 35f;
            water.timeMultiplier = 0.65f;
            water.refractionColor = new Color(0.3f, 0.61f, 0.51f);
            water.scatteringColor = new Color(0.055f, 0.18f, 0.16f);
            water.absorptionDistance = 8f;
            water.maxRefractionDistance = 0.65f;
            water.startSmoothness = 0.95f;
            water.endSmoothness = 0.9f;
            water.caustics = true;
            water.causticsIntensity = 0.32f;
            water.causticsDirectionalShadow = true;
            water.foam = false;
            water.tessellation = false;
            water.scriptInteractions = false;
            // HDRP's waterline, extinction and underside refraction follow the displaced surface.
            // The original prototype left this disabled, so looking underwater still rendered air.
            water.underWater = true;
            water.underWaterRefraction = true;
            water.volumeDepth = 30f;
            water.volumeHeight = 0.4f;
            water.absorptionDistanceMultiplier = 1.5f;
        }

        private void OnDestroy()
        {
            if (profile != null) Destroy(profile);
        }

        private void Update()
        {
            // Fog can vary without invalidating HDRP's sky cubemap hash. Cloud profile
            // mutations here used to regenerate the ambient/reflection sky every frame.
            if (stormFog != null)
                stormFog.meanFreePath.value = mistDistance * (float)ForestWeather.Conditions.FogDistanceScale
                    * Mathf.Lerp(1.08f, 0.87f, ForestWeather.GustStrength);
            // Mutating HDRI intensity invalidates its ambient/reflection cubemap. Match the
            // existing four-second sky refresh; never regenerate it at the display frame rate.
            if (Time.unscaledTime >= nextSkyUpdate)
            {
                nextSkyUpdate = Time.unscaledTime + 4;
                float illumination = (float)ForestWeather.Conditions.IlluminationScale;
                if (stormSky != null) stormSky.desiredLuxValue.value = skyLux * illumination;
                if (sunLight != null) sunLight.intensity = 450 * illumination;
            }
            // Wind affects HDRP's native water spectrum, so only change its parameters as
            // the broad weather front moves, rather than on every short foliage gust.
            if (riverSurface != null && Time.unscaledTime >= nextWaterUpdate)
            {
                nextWaterUpdate = Time.unscaledTime + 8;
                float agitation = (float)ForestWeather.Conditions.WaterAgitation;
                riverSurface.ripplesWindSpeed = Mathf.Clamp(waterWind * agitation, 0, 30);
                riverSurface.largeWindSpeed = 10 * agitation;
            }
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
