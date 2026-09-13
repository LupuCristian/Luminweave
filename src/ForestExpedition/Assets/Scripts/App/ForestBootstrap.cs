using System;
using ForestExpedition.Diagnostics;
using ForestExpedition.Player;
using ForestExpedition.Rendering;
using ForestExpedition.UI;
using ForestExpedition.World;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using LightLayerMask = UnityEngine.Rendering.HighDefinition.RenderingLayerMask;

namespace ForestExpedition
{
    /// <summary>Composition root. Connects the renderer, deterministic world and player.</summary>
    public sealed class ForestBootstrap : MonoBehaviour
    {
        [SerializeField] private WorldSettings worldSettings = new WorldSettings();
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private ExplorerHud hud;
        private Camera cameraView;
        private string failure;

        private void Start()
        {
            try { CreateExpedition(); }
            catch (Exception exception)
            {
                failure = exception.Message;
                Debug.LogException(exception);
            }
        }

        private void CreateExpedition()
        {
            Application.targetFrameRate = 90;
            QualitySettings.vSyncCount = 0;
            ForestAssets assets = Resources.Load<ForestAssets>("ForestAssets");
            if (assets == null || assets.PineA == null || assets.ForestFloor == null)
                throw new InvalidOperationException("The forest assets have not been prepared. Run ForestBuild.PrepareProject before playing.");

            WorldSampler sampler = new WorldSampler(worldSettings.Seed);
            Vector2 start = new Vector2(18, -19);
            float heading = -25;
            string selectedView = "shore";
            string[] launchArgs = Environment.GetCommandLineArgs();
            int viewOption = Array.IndexOf(launchArgs, "--view");
            if (viewOption >= 0 && viewOption + 1 < launchArgs.Length)
            {
                selectedView = launchArgs[viewOption + 1];
                if (launchArgs[viewOption + 1] == "river") { start = new Vector2(31, -19); heading = -32; }
                if (launchArgs[viewOption + 1] == "shore") { start = new Vector2(18, -19); heading = -25; }
                if (launchArgs[viewOption + 1] == "grove") { start = new Vector2(61, -43); heading = -60; }
                if (selectedView == "underwater") { start = new Vector2((float)sampler.RiverCenter(-17) + 3, -17); heading = -10; }
                if (selectedView == "wildlife") { start = new Vector2(28, -13); heading = -20; }
            }
            var playerObject = new GameObject("Explorer");
            playerObject.transform.position = new Vector3(start.x, sampler.Height(start.x, start.y) + 0.12f, start.y);
            playerObject.transform.rotation = Quaternion.Euler(0, heading, 0);
            playerObject.AddComponent<CharacterController>();
            cameraView = new GameObject("First person view").AddComponent<Camera>();
            cameraView.tag = "MainCamera";
            cameraView.fieldOfView = 65;
            int fovOption = Array.IndexOf(launchArgs, "--fov");
            if (fovOption >= 0 && fovOption + 1 < launchArgs.Length
                && float.TryParse(launchArgs[fovOption + 1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float requestedFov)
                && !float.IsNaN(requestedFov)) cameraView.fieldOfView = Mathf.Clamp(requestedFov, 45, 95);
            cameraView.transform.localRotation = Quaternion.Euler(5, 0, 0);
            Transform stick = null;
            if (assets.Stick != null)
            {
                GameObject model = Instantiate(assets.Stick);
                model.name = "Weathered walking stick";
                foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>())
                    renderer.sharedMaterial = assets.BarkMaterial;
                stick = model.transform;
            }
            explorer = playerObject.AddComponent<FirstPersonExplorer>();
            Transform body = null;
            Transform rifle = null;
            if (assets.ExplorerBody != null)
            {
                var model = Instantiate(assets.ExplorerBody);
                assets.ApplyWildlifeMaterials(model);
                body = model.transform;
            }
            if (assets.Rifle != null)
            {
                var model = Instantiate(assets.Rifle);
                assets.ApplyWildlifeMaterials(model);
                rifle = model.transform;
            }
            explorer.Initialize(cameraView, stick, body, rifle);
            ForestAtmosphere.Create(cameraView, playerObject.transform);
            if (explorer.Flashlight != null)
            {
                var cameraData = cameraView.GetComponent<HDAdditionalCameraData>();
                cameraData.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.LightLayers, true);
                cameraData.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.LightLayers] = true;
                // HDRP uses rendering layers for deferred lighting and shadow casters;
                // a GameObject culling mask does not exclude the first-person mesh here.
                foreach (var renderer in playerObject.GetComponentsInChildren<Renderer>(true))
                    renderer.renderingLayerMask = ExplorerBody.RenderingLayer;
                foreach (var worldLight in FindObjectsByType<HDAdditionalLightData>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    worldLight.SetLightLayer(LightLayerMask.Everything, LightLayerMask.Everything);
                var lightData = explorer.Flashlight.gameObject.AddComponent<HDAdditionalLightData>();
                lightData.SetLightLayer(LightLayerMask.RenderingLayer1, LightLayerMask.RenderingLayer1);
                explorer.Flashlight.cullingMask = ~0;
                lightData.volumetricDimmer = 0.15f;
                explorer.Flashlight.enabled = Array.IndexOf(launchArgs, "--flashlight") >= 0;
                ForestAtmosphere.CreateExplorerFill(cameraView);
                Debug.Log("FOREST_FLASHLIGHT intensityCd=" + explorer.Flashlight.intensity
                    + " worldLayer=1 playerLayer=" + ExplorerBody.RenderingLayer + " frameLightLayers=true");
            }
            world = new GameObject("Streamed forest").AddComponent<ForestWorld>();
            world.Initialize(worldSettings, assets, playerObject.transform, cameraView);
            world.EnsureAt(playerObject.transform.position);
            explorer.Respawning += world.EnsureAt;
            explorer.IsWaterAtPosition = world.IsWaterAt;
            world.OriginShifted += explorer.ShiftOrigin;
            hud = gameObject.AddComponent<ExplorerHud>();
            hud.Initialize(explorer);
            var ambience = gameObject.AddComponent<ForestAmbience>();
            ambience.Initialize(explorer.transform, world);
            var effects = gameObject.AddComponent<WorldImpactEffects>();
            effects.Initialize(assets.RippleMaterial, world);
            explorer.Impact += explorer.Rifle.BallisticEffects.PlayContact;
            world.Impact += effects.PlayImpact;
            explorer.Footstep += effects.PlayFootstep;
            world.OriginShifted += effects.ShiftOrigin;
            var looseObjects = new GameObject("Loose forest objects").AddComponent<LooseForestObjects>();
            looseObjects.Initialize(assets, world, explorer, effects);
            var wildlife = new GameObject("Local wildlife").AddComponent<WildlifePopulation>();
            wildlife.Initialize(assets, world, explorer);
            gameObject.AddComponent<BloodEffects>().Initialize(world, explorer);
            explorer.NoiseEmitted += wildlife.Startle;
            world.NoiseEmitted += wildlife.Startle;
            gameObject.AddComponent<LeafLitter>().Initialize(world, explorer, assets.BirchLeafMaterial);
            gameObject.AddComponent<ForestWeather>().Initialize(cameraView, explorer, world, assets.RippleMaterial);
            if (selectedView == "underwater")
            {
                explorer.Teleport(new Vector3(start.x, -2.9f, start.y));
                explorer.SetViewAngles(heading, 7);
            }
            if (selectedView == "body") explorer.SetViewAngles(heading, 78);
            if (selectedView == "rifle") explorer.SelectWeapon(true);
            Debug.Log("FOREST_STARTED seed=" + worldSettings.Seed + " graphics=" + SystemInfo.graphicsDeviceName);
            if (FirstPersonSmokeTest.IsRequested)
                gameObject.AddComponent<FirstPersonSmokeTest>().Initialize(world, explorer, cameraView);
            else if (ImpactSmokeTest.IsRequested)
                gameObject.AddComponent<ImpactSmokeTest>().Initialize(world, explorer, cameraView);
            else if (BallisticSmokeTest.IsRequested)
                gameObject.AddComponent<BallisticSmokeTest>().Initialize(world, explorer, cameraView);
            else if (EcologySmokeTest.IsRequested)
                gameObject.AddComponent<EcologySmokeTest>().Initialize(world, explorer, cameraView);
            else if (ExplorerSmokeTest.IsRequested)
                gameObject.AddComponent<ExplorerSmokeTest>().Initialize(world, explorer, cameraView);
            else if (ExpeditionSoakTest.IsRequested)
                gameObject.AddComponent<ExpeditionSoakTest>().Initialize(world, explorer, cameraView);
            else if (ExpeditionCapture.IsRequested)
                gameObject.AddComponent<ExpeditionCapture>().Initialize(world, hud, cameraView);
        }

        private void OnGUI()
        {
            if (failure == null) return;
            GUI.Box(new Rect(30, 30, Screen.width - 60, 150), "Forest startup could not finish.\n" + failure);
        }
    }
}
