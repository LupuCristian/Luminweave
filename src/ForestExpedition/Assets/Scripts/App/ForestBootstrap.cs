using System;
using ForestExpedition.Diagnostics;
using ForestExpedition.Player;
using ForestExpedition.Rendering;
using ForestExpedition.UI;
using ForestExpedition.World;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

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
            string[] launchArgs = Environment.GetCommandLineArgs();
            int viewOption = Array.IndexOf(launchArgs, "--view");
            if (viewOption >= 0 && viewOption + 1 < launchArgs.Length)
            {
                if (launchArgs[viewOption + 1] == "river") { start = new Vector2(31, -19); heading = -32; }
                if (launchArgs[viewOption + 1] == "shore") { start = new Vector2(18, -19); heading = -25; }
                if (launchArgs[viewOption + 1] == "grove") { start = new Vector2(61, -43); heading = -60; }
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
            explorer.Initialize(cameraView, stick);
            ForestAtmosphere.Create(cameraView, playerObject.transform);
            if (explorer.Flashlight != null)
            {
                var lightData = explorer.Flashlight.gameObject.AddComponent<HDAdditionalLightData>();
                lightData.volumetricDimmer = 0.3f;
            }
            world = new GameObject("Streamed forest").AddComponent<ForestWorld>();
            world.Initialize(worldSettings, assets, playerObject.transform, cameraView);
            world.EnsureAt(playerObject.transform.position);
            explorer.IsWaterAtPosition = world.IsWaterAt;
            hud = gameObject.AddComponent<ExplorerHud>();
            hud.Initialize(explorer);
            var ambience = gameObject.AddComponent<ForestAmbience>();
            ambience.Initialize(explorer.transform, world);
            var effects = gameObject.AddComponent<WorldImpactEffects>();
            effects.Initialize(assets.RippleMaterial, world);
            explorer.Impact += effects.PlayImpact;
            world.OriginShifted += effects.ShiftOrigin;
            Debug.Log("FOREST_STARTED seed=" + worldSettings.Seed + " graphics=" + SystemInfo.graphicsDeviceName);
            if (ExplorerSmokeTest.IsRequested)
                gameObject.AddComponent<ExplorerSmokeTest>().Initialize(world, explorer, cameraView);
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
