using System;
using System.Collections;
using System.IO;
using ForestExpedition.Player;
using ForestExpedition.Rendering;
using ForestExpedition.Survival;
using ForestExpedition.UI;
using ForestExpedition.World;
using UnityEngine;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Opt-in native verification of real camp geometry, survival actions and saved resource accounting.</summary>
    public sealed class SurvivalSmokeTest : MonoBehaviour
    {
        [Serializable] private sealed class WeatherWitness
        {
            public double seconds, rain, temperature;
            public float particlesPerSecond, fogDistance, skyLux, waterWind;
            public string capture;
        }
        [Serializable] private sealed class Report
        {
            public string utc, error, graphicsApi;
            public bool passed, rejectedWetPlacement, failedPlacementConservedKits, placed, authoredModels, colliders;
            public bool doorwayClear, actualRoof, shelteredInside, exposedOutside, heat, recordedFireAudio, shelterRainResponse;
            public bool gatheredOnce, fishCaught, fishNotHarvestedTwice, cookedAndAte, fuelConsumed;
            public bool pauseStopsSurvival, campRebasePreserved, snapshotRestored, restoredPlayer;
            public bool weatherExposureMatched, weatherPresentationChanged;
            public WeatherWitness[] weather;
            public int campRenderers, campColliders, managedErrors;
            public float heatExposure, campRebaseError, shelteredRainCutoff;
            public double seconds, fuelBefore, fuelAfter;
            public SurvivalSnapshot exercisedSnapshot;
            public string capture;
        }
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private SurvivalController survival;
        private Camera view;
        private Report report;
        private string path;
        private bool quit;
        public static bool IsRequested => Array.IndexOf(Environment.GetCommandLineArgs(), "--survival-report") >= 0;
        public void Initialize(ForestWorld forest, FirstPersonExplorer player, Camera camera)
        {
            string[] args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "--survival-report");
            if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("--survival-report requires a path.");
            path = Path.GetFullPath(args[index + 1]); Directory.CreateDirectory(Path.GetDirectoryName(path));
            quit = Array.IndexOf(args, "--quit-after-survival") >= 0;
            world = forest; explorer = player; view = camera; survival = FindFirstObjectByType<SurvivalController>();
            if (survival == null) throw new InvalidOperationException("Compose survival before its native test.");
            Application.logMessageReceived += OnLog; StartCoroutine(Run());
        }
        private IEnumerator Run()
        {
            double started = Time.realtimeSinceStartupAsDouble;
            report = new Report { utc = DateTime.UtcNow.ToString("O"), graphicsApi = SystemInfo.graphicsDeviceType.ToString() };
            SurvivalSnapshot initialState = survival.CaptureSnapshot(); ExplorerVitalsSnapshot initialVitals = explorer.Vitals.CaptureSnapshot();
            Vector3 initial = explorer.transform.position, cameraLocal = view.transform.localPosition; Quaternion cameraRotation = view.transform.localRotation;
            double initialX = initial.x + world.OriginX, initialZ = initial.z + world.OriginZ;
            bool paused = explorer.IsPaused, torch = explorer.Flashlight.enabled; int cameraMask = view.cullingMask;
            ExplorerHud hud = FindFirstObjectByType<ExplorerHud>(); bool hudEnabled = hud != null && hud.enabled;
            if (hud != null) hud.enabled = false;
            survival.SetSimulationEnabled(true); explorer.SetPaused(false);
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            IEnumerator checks = Checks();
            try
            {
                while (true)
                {
                    bool next;
                    try { next = checks.MoveNext(); }
                    catch (Exception error) { report.error = error.ToString(); Debug.LogException(error); break; }
                    if (!next) break;
                    yield return checks.Current;
                }
            }
            finally { (checks as IDisposable)?.Dispose(); ExplorerInput.ClearDiagnosticInput(); }
            survival.CancelWork(); survival.SetSimulationEnabled(false);
            survival.RestoreSnapshot(initialState); explorer.Vitals.RestoreSnapshot(initialVitals);
            Vector3 restored = new Vector3((float)(initialX - world.OriginX), initial.y, (float)(initialZ - world.OriginZ));
            world.EnsureAt(restored); explorer.Teleport(restored);
            explorer.SetPaused(paused); view.transform.localPosition = cameraLocal; view.transform.localRotation = cameraRotation;
            explorer.Flashlight.enabled = torch; view.cullingMask = cameraMask; if (hud != null) hud.enabled = hudEnabled;
            report.restoredPlayer = Math.Abs(explorer.transform.position.x + world.OriginX - initialX) < 0.02
                && Math.Abs(explorer.transform.position.z + world.OriginZ - initialZ) < 0.02;
            report.seconds = Time.realtimeSinceStartupAsDouble - started;
            report.passed = string.IsNullOrEmpty(report.error) && report.managedErrors == 0 && report.rejectedWetPlacement && report.failedPlacementConservedKits
                && report.placed && report.authoredModels && report.colliders && report.doorwayClear && report.actualRoof
                && report.shelteredInside && report.exposedOutside && report.heat && report.recordedFireAudio && report.shelterRainResponse
                && report.gatheredOnce && report.fishCaught && report.fishNotHarvestedTwice && report.cookedAndAte && report.fuelConsumed
                && report.pauseStopsSurvival && report.campRebasePreserved && report.snapshotRestored && report.restoredPlayer
                && report.weatherExposureMatched && report.weatherPresentationChanged
                && File.Exists(report.capture);
            File.WriteAllText(path, JsonUtility.ToJson(report, true)); Debug.Log("FOREST_SURVIVAL " + JsonUtility.ToJson(report));
            Application.logMessageReceived -= OnLog;
            if (quit) Application.Quit(report.passed ? 0 : 1);
            enabled = false;
        }

        private IEnumerator Checks()
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 60;
            while (!world.IsReady && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Require(world.IsReady, "World did not load.");
            for (int i = 0; i < 90; i++) yield return null;
            SurvivalSnapshot beforeWeather = survival.CaptureSnapshot();
            survival.SetSimulationEnabled(false); explorer.SetPaused(true);
            ForestWeather weatherPresentation = FindFirstObjectByType<ForestWeather>();
            ForestAtmosphere atmosphere = FindFirstObjectByType<ForestAtmosphere>();
            report.weather = new WeatherWitness[3]; report.weatherExposureMatched = true;
            int weatherIndex = 0;
            foreach (double seconds in new double[] { 0, 300, 660 })
            {
                var scenario = new SurvivalSession();
                if (seconds > 0) scenario.Tick(seconds, new SurvivalEnvironment(7, 0.85, 6, false, 0, false, 0));
                survival.RestoreSnapshot(scenario.CaptureSnapshot());
                // Wait through the actual eight-second water-spectrum and four-second sky
                // refresh windows, rather than bypassing production throttling for the test.
                double weatherUntil = Time.realtimeSinceStartupAsDouble + 8.3;
                while (Time.realtimeSinceStartupAsDouble < weatherUntil) yield return null;
                var witness = new WeatherWitness
                {
                    seconds = survival.State.ElapsedSeconds, rain = survival.Rain, temperature = survival.AirTemperatureC,
                    particlesPerSecond = weatherPresentation.RainParticlesPerSecond,
                    fogDistance = atmosphere.FogDistance, skyLux = atmosphere.SkyIlluminance, waterWind = atmosphere.WaterRippleWind
                };
                report.weatherExposureMatched &= Math.Abs(witness.seconds - seconds) < 0.001
                    && Math.Abs(witness.rain - ForestWeather.Conditions.Rain) < 0.00001
                    && Math.Abs(witness.temperature - ForestWeather.Conditions.AirTemperatureC) < 0.00001
                    && Math.Abs(witness.particlesPerSecond - (float)ForestWeather.Conditions.Rain
                        * Mathf.Lerp(1100, 1800, ForestWeather.GustStrength)) < 0.01;
                if (weatherIndex > 0)
                {
                    witness.capture = Path.Combine(Path.GetDirectoryName(path), weatherIndex == 1 ? "survival-weather-lull.png" : "survival-weather-storm.png");
                    yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(witness.capture); yield return null;
                }
                report.weather[weatherIndex++] = witness;
            }
            WeatherWitness lull = report.weather[1], storm = report.weather[2];
            report.weatherPresentationChanged = lull.particlesPerSecond < storm.particlesPerSecond * 0.6f
                && lull.fogDistance > storm.fogDistance * 1.15f && lull.skyLux > storm.skyLux * 1.15f
                && lull.waterWind < storm.waterWind * 0.75f;
            survival.RestoreSnapshot(beforeWeather); survival.SetSimulationEnabled(true); explorer.SetPaused(false);
            int tentBefore = survival.Inventory.Count(SurvivalItem.TentKit), fireBefore = survival.Inventory.Count(SurvivalItem.FireKit);
            Vector3 origin = explorer.transform.position;
            float river = (float)(world.Sampler.RiverCenter(origin.z + world.OriginZ) - world.OriginX);
            Vector3 wet = new Vector3(river, 0, origin.z);
            explorer.Teleport(wet + Vector3.right * 4 + Vector3.up * 0.3f);
            report.rejectedWetPlacement = !survival.PlaceCampAt(wet, 0).Success;
            report.failedPlacementConservedKits = tentBefore == survival.Inventory.Count(SurvivalItem.TentKit) && fireBefore == survival.Inventory.Count(SurvivalItem.FireKit);

            Vector3 site = Vector3.zero; bool found = false;
            for (int z = -64; z <= 64 && !found; z += 8)
                for (int x = 28; x <= 100 && !found; x += 4)
                {
                    Vector3 candidate = new Vector3(river + x, 0, origin.z + z); candidate.y = world.HeightAt(candidate);
                    if (!survival.Camps.ValidatePlacement(candidate, 0).Success) continue;
                    site = candidate; found = true;
                }
            Require(found, "No clear, flat camp site in the loaded forest.");
            Vector3 beside = site + Vector3.left * 4; beside.y = world.HeightAt(beside) + 0.15f;
            world.EnsureAt(beside); explorer.Teleport(beside);
            for (int i = 0; i < 20; i++) yield return null;
            SurvivalActionResult placement = survival.PlaceCampAt(site, 0); Require(placement.Success, placement.Message); report.placed = true;
            SurvivalCamp camp = survival.Camps.Entries[survival.Camps.Count - 1]; GameObject presentation = survival.Camps.Presentation(camp.Id);
            Physics.SyncTransforms();
            report.campRenderers = presentation.GetComponentsInChildren<Renderer>().Length;
            report.campColliders = presentation.GetComponentsInChildren<Collider>().Length;
            report.authoredModels = Resources.Load<GameObject>("ForestCamp/tent") != null && report.campRenderers > 5;
            report.colliders = report.campColliders >= 8;
            Vector3 tent = survival.Camps.Position(camp), fire = survival.Camps.FirePosition(camp);
            report.shelteredInside = survival.Camps.IsSheltered(tent + Vector3.up * 0.8f);
            report.exposedOutside = !survival.Camps.IsSheltered(tent + Vector3.right * 3 + Vector3.up * 0.8f);
            report.actualRoof = Physics.Raycast(tent + Vector3.up * 2, Vector3.down, out RaycastHit roof, 1.5f)
                && roof.collider.transform.IsChildOf(presentation.transform);
            report.doorwayClear = !Physics.Raycast(tent + new Vector3(0, 0.75f, 1.7f), Vector3.back, 1.4f);

            int wood = survival.Inventory.Count(SurvivalItem.Wood);
            Require(survival.GatherWood().Success, survival.LastAction);
            deadline = Time.realtimeSinceStartupAsDouble + 10;
            while (survival.IsWorking && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            report.gatheredOnce = survival.Inventory.Count(SurvivalItem.Wood) == wood + 3 && !survival.GatherWood().Success;
            // Exercise the actual crouched motor/camera beneath the authored roof, then measure
            // the real rain filters rather than accepting a shelter predicate alone.
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, true, false);
            double crouchUntil = Time.realtimeSinceStartupAsDouble + 0.7;
            while (Time.realtimeSinceStartupAsDouble < crouchUntil) yield return null;
            explorer.Teleport(tent + Vector3.up * 0.08f);
            double shelterUntil = Time.realtimeSinceStartupAsDouble + 1.2;
            while (Time.realtimeSinceStartupAsDouble < shelterUntil) yield return null;
            ForestWeather weather = FindFirstObjectByType<ForestWeather>();
            report.shelteredInside &= survival.IsSheltered;
            report.shelteredRainCutoff = weather.RainHighFrequencyCutoff;
            report.shelterRainResponse = ForestWeather.ShelterAmount > 0.95f && report.shelteredRainCutoff < 4000;
            explorer.Teleport(beside);
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            double outsideUntil = Time.realtimeSinceStartupAsDouble + 0.7;
            while (Time.realtimeSinceStartupAsDouble < outsideUntil) yield return null;
            report.exposedOutside &= !survival.IsSheltered && weather.RainHighFrequencyCutoff > 20000;
            Vector3 fireSide = fire + Vector3.left; fireSide.y = world.HeightAt(fireSide) + 0.15f;
            explorer.Teleport(fireSide); for (int i = 0; i < 12; i++) yield return null;
            Require(survival.LightNearestFire().Success, survival.LastAction);
            report.fuelBefore = camp.FuelSeconds;
            report.heatExposure = survival.Camps.HeatAt(fire + new Vector3(-0.8f, 0.7f, 0)); report.heat = report.heatExposure > 0.4f;
            report.recordedFireAudio = survival.Camps.RecordedFireAudioLoaded;
            explorer.SetPaused(true);
            double pausedFuel = camp.FuelSeconds, pausedTime = survival.State.ElapsedSeconds;
            Vector3 campFocus = tent + new Vector3(0, 0.7f, 1.2f);
            Vector3 cameraPoint = tent + new Vector3(-1.4f, 1.9f, 5.2f);
            foreach (Vector3 offset in new[] { new Vector3(-1.4f,1.9f,5.2f), new Vector3(1.4f,1.9f,5.2f), new Vector3(0,2.5f,4.6f) })
            {
                Vector3 point = tent + offset;
                if (!Physics.SphereCast(point, 0.2f, (campFocus - point).normalized, out RaycastHit block,
                    Vector3.Distance(point, campFocus) - 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                { cameraPoint = point; break; }
            }
            view.cullingMask &= ~(1 << 2);
            view.transform.position = cameraPoint; view.transform.LookAt(campFocus);
            explorer.Flashlight.enabled = true;
            for (int i = 0; i < 45; i++) yield return null;
            report.pauseStopsSurvival = camp.FuelSeconds == pausedFuel && survival.State.ElapsedSeconds == pausedTime;
            yield return new WaitForEndOfFrame();
            report.capture = Path.Combine(Path.GetDirectoryName(path), "survival-camp.png"); ScreenCapture.CaptureScreenshot(report.capture);
            explorer.SetPaused(false);

            WildlifeActor target = null;
            foreach (WildlifeActor actor in FindObjectsByType<WildlifeActor>(FindObjectsSortMode.None))
                if (actor.Kind == WildlifeKind.Trout && actor.Life.IsAlive) { target = actor; break; }
            Require(target != null, "No actual fish for the fishing attempt.");
            Vector3 bank = target.transform.position; bool dryBank = false;
            float center = (float)(world.Sampler.RiverCenter(bank.z + world.OriginZ) - world.OriginX);
            for (int offset = 12; offset <= 40 && !dryBank; offset++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 point = new Vector3(center + offset * side, 0, target.transform.position.z);
                    point.y = world.HeightAt(point) + 0.15f;
                    if (point.y < 0.5f || Vector3.Distance(point, target.transform.position) > 33) continue;
                    bank = point; dryBank = true; break;
                }
            }
            Require(dryBank, "No dry bank within a bounded cast of the actual fish.");
            world.EnsureAt(bank); explorer.Teleport(bank); for (int i = 0; i < 30; i++) yield return null;
            int raw = survival.Inventory.Count(SurvivalItem.RawMeat);
            Require(survival.FishAtRiver().Success, survival.LastAction);
            deadline = Time.realtimeSinceStartupAsDouble + 15;
            while (survival.IsWorking && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            report.fishCaught = survival.Inventory.Count(SurvivalItem.RawMeat) == raw + 1 && survival.Metrics.CaptureSnapshot().FishCaught > 0;
            WildlifeActor caught = null;
            foreach (WildlifeActor actor in FindObjectsByType<WildlifeActor>(FindObjectsSortMode.None))
                if (actor.Kind == WildlifeKind.Trout && !actor.Life.IsAlive) { caught = actor; break; }
            Require(caught != null, "Fishing did not consume an actual living fish.");
            explorer.Teleport(caught.transform.position + Vector3.up * 0.2f);
            report.fishNotHarvestedTwice = !survival.HarvestNearest().Success && survival.Inventory.Count(SurvivalItem.RawMeat) == raw + 1;
            explorer.Teleport(fireSide); for (int i = 0; i < 15; i++) yield return null;
            Require(survival.CookFood().Success, survival.LastAction);
            deadline = Time.realtimeSinceStartupAsDouble + 12;
            while (survival.IsWorking && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            bool cooked = survival.Inventory.Count(SurvivalItem.RawMeat) == raw && survival.Inventory.Count(SurvivalItem.CookedMeat) > 0;
            report.cookedAndAte = cooked && survival.EatFood().Success && survival.Metrics.CaptureSnapshot().FoodCooked > 0;
            report.fuelAfter = camp.FuelSeconds; report.fuelConsumed = report.fuelAfter < report.fuelBefore && report.fuelAfter >= 0;
            report.exercisedSnapshot = survival.CaptureSnapshot();
            SurvivalSession restored = SurvivalSession.Restore(report.exercisedSnapshot);
            report.snapshotRestored = restored.Inventory.Count(SurvivalItem.Wood) == survival.Inventory.Count(SurvivalItem.Wood)
                && restored.Camps.Count == survival.Camps.Count && restored.Metrics.CaptureSnapshot().FishCaught == survival.Metrics.CaptureSnapshot().FishCaught;
            double campX = camp.GlobalX, campZ = camp.GlobalZ;
            Vector3 far = explorer.transform.position + Vector3.forward * 1056; far.y = world.HeightAt(far) + 0.3f;
            world.EnsureAt(far); explorer.Teleport(far); yield return null; yield return null;
            Vector3 campLocal = presentation.transform.position;
            report.campRebaseError = (float)Math.Sqrt(Math.Pow(campLocal.x + world.OriginX - campX, 2) + Math.Pow(campLocal.z + world.OriginZ - campZ, 2));
            report.campRebasePreserved = report.campRebaseError < 0.002f && camp.GlobalX == campX && camp.GlobalZ == campZ;
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private void OnLog(string message, string stack, LogType type)
        { if (report != null && (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)) report.managedErrors++; }
        private void OnDestroy() { ExplorerInput.ClearDiagnosticInput(); Application.logMessageReceived -= OnLog; }
    }
}
