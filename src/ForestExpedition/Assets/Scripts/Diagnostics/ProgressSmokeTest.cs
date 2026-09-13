using System;
using System.Collections;
using System.IO;
using ForestExpedition.Persistence;
using ForestExpedition.Player;
using ForestExpedition.Survival;
using ForestExpedition.UI;
using ForestExpedition.World;
using UnityEngine;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Opt-in native validation of the complete snapshot, revealed map and modal input boundary.</summary>
    public sealed class ProgressSmokeTest : MonoBehaviour
    {
        [Serializable] private sealed class Report
        {
            public bool passed, snapshotRoundTrip, backupRecovered, magazinePreserved, ledgerPreserved, mapPreserved;
            public bool modalBlockedMovement, modalBlockedFire, settingsApplied, lookSensitivityApplied, mapVisible, restored;
            public bool stressPreserved, stressResponded, stressPaused, injuryLoadDidNotStartle;
            public bool scopeTransferred, scopePreserved;
            public bool chartFitsDiscovery;
            public bool generationRoundTrip, legacyGroundPreserved, generationFrozen, mismatchedGenerationRejected;
            public string error = string.Empty;
            public int discoveredRegions, mapPixels, managedErrors;
            public long discoveredCells;
            public float measuredYaw, expectedYaw, seconds;
            public string[] captures;
        }
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private SurvivalController survival;
        private ExpeditionProgress progress;
        private ExpeditionInterface journal;
        private Report report = new Report();
        private string path;
        private bool quit;
        public static bool IsRequested => Array.IndexOf(Environment.GetCommandLineArgs(), "--progress-report") >= 0;

        public void Initialize(ForestWorld forest, FirstPersonExplorer player, SurvivalController controller, ExpeditionProgress persistence, ExpeditionInterface fieldInterface)
        {
            world = forest; explorer = player; survival = controller; progress = persistence; journal = fieldInterface;
            string[] args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "--progress-report");
            path = Path.GetFullPath(args[index + 1]); Directory.CreateDirectory(Path.GetDirectoryName(path));
            quit = Array.IndexOf(args, "--quit-after-progress") >= 0;
            Application.logMessageReceived += OnLog; StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            ExpeditionSnapshot original = progress.CaptureSnapshot();
            ExplorerPreferences preferences = JsonUtility.FromJson<ExplorerPreferences>(JsonUtility.ToJson(progress.Preferences));
            bool paused = explorer.IsPaused;
            IEnumerator checks = Checks(); float began = Time.realtimeSinceStartup;
            while (true)
            {
                bool next;
                try { next = checks.MoveNext(); }
                catch (Exception exception) { report.error = exception.ToString(); break; }
                if (!next) break;
                yield return checks.Current;
            }
            (checks as IDisposable)?.Dispose(); ExplorerInput.ClearDiagnosticInput();
            journal.Close(); explorer.CaptureInterfaceInput(false); progress.Stress.SetSimulationEnabled(false);
            try
            {
                progress.ApplySnapshot(original);
                progress.Preferences.Sensitivity = preferences.Sensitivity; progress.Preferences.AimSensitivity = preferences.AimSensitivity;
                progress.Preferences.FieldOfView = preferences.FieldOfView; progress.Preferences.FlashlightPower = preferences.FlashlightPower;
                progress.Preferences.Volume = preferences.Volume; progress.Preferences.TracerInterval = preferences.TracerInterval;
                progress.Preferences.BodySoundVolume = preferences.BodySoundVolume;
                progress.ApplyPreferences(false); explorer.SetPaused(paused);
                report.restored = Math.Abs(explorer.transform.position.x + world.OriginX - original.GlobalX) < 0.01
                    && Math.Abs(explorer.transform.position.z + world.OriginZ - original.GlobalZ) < 0.01 && explorer.IsPaused == paused;
            }
            catch (Exception exception) { report.error += "\nRestore: " + exception; }
            report.seconds = Time.realtimeSinceStartup - began;
            bool images = report.captures != null && report.captures.Length == 3;
            if (images) foreach (string capture in report.captures) images &= File.Exists(capture) && new FileInfo(capture).Length > 4096;
            report.passed = string.IsNullOrEmpty(report.error) && report.snapshotRoundTrip && report.backupRecovered && report.magazinePreserved
                && report.ledgerPreserved && report.mapPreserved && report.modalBlockedMovement && report.modalBlockedFire
                && report.settingsApplied && report.lookSensitivityApplied && report.mapVisible && report.restored && images && report.managedErrors == 0
                && report.stressPreserved && report.stressResponded && report.stressPaused && report.injuryLoadDidNotStartle
                && report.scopeTransferred && report.scopePreserved && report.chartFitsDiscovery
                && report.generationRoundTrip && report.legacyGroundPreserved && report.generationFrozen && report.mismatchedGenerationRejected;
            File.WriteAllText(path, JsonUtility.ToJson(report, true)); Debug.Log("FOREST_PROGRESS passed=" + report.passed + " report=" + path);
            Application.logMessageReceived -= OnLog;
            if (quit) Application.Quit(report.passed ? 0 : 1);
            enabled = false;
        }

        private IEnumerator Checks()
        {
            float deadline = Time.realtimeSinceStartup + 45;
            while ((!world.IsReady || world.PendingChunks > 0) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!world.IsReady) throw new InvalidOperationException("Terrain did not become ready.");
            double x = explorer.transform.position.x + world.OriginX, z = explorer.transform.position.z + world.OriginZ;
            for (int i = -6; i <= 6; i++) progress.Discovery.Reveal(x + i * 32, z + i * 18);
            progress.Discovery.Reveal(-1057.25, 1034.125);
            explorer.Rifle.RestoreAmmoState(new RifleAmmoState(7, 0, true));
            var changed = SurvivalSession.Restore(survival.CaptureSnapshot());
            if (!changed.GatherWood("progress-check/wood-patch").Success) throw new InvalidOperationException("Could not prepare accounted supplies.");
            survival.RestoreSnapshot(changed.CaptureSnapshot());
            if (survival.ScopeAttached && !survival.ToggleScope().Success) throw new InvalidOperationException("Could not detach the actual scope.");
            report.scopeTransferred = !explorer.Rifle.OpticAttached && survival.Inventory.Count(SurvivalItem.RifleScope) == 1;
            if (!survival.ToggleScope().Success || !explorer.Rifle.OpticAttached || survival.Inventory.Count(SurvivalItem.RifleScope) != 0)
                throw new InvalidOperationException("Scope reattachment did not consume the packed item.");
            if (!survival.ToggleScope().Success) throw new InvalidOperationException("Scope second detach failed.");
            progress.Stress.State.HearSuddenSound(0.8);
            progress.Stress.State.Tick(7, new StressConditions(0, 0.2, 0.5, 0, 0));
            explorer.Vitals.Damage(0.5f);
            ExpeditionSnapshot expected = progress.CaptureSnapshot();
            var store = new AtomicSaveFile(Path.Combine(Path.GetDirectoryName(path), "progress-check.save"));
            string json = JsonUtility.ToJson(expected); store.Write(json); store.Write(json);
            if (!store.TryRead(out string loaded, out _, out _)) throw new InvalidOperationException("Native snapshot read failed.");
            var decoded = JsonUtility.FromJson<ExpeditionSnapshot>(loaded);
            ExpeditionProgress.ValidateSnapshot(decoded, world.Sampler.Seed);
            CheckGenerationContinuity(expected, decoded);
            progress.ApplySnapshot(decoded);
            report.stressPreserved = progress.Stress.State.Arousal == expected.Stress.Arousal && progress.Stress.State.Startles == expected.Stress.Startles;
            report.scopePreserved = decoded.Survival.ScopeDetached && !explorer.Rifle.OpticAttached && survival.Inventory.Count(SurvivalItem.RifleScope) == 1;
            report.snapshotRoundTrip = expected.GlobalX == decoded.GlobalX && expected.GlobalZ == decoded.GlobalZ && expected.Survival.Metrics.WoodGathered == decoded.Survival.Metrics.WoodGathered;
            report.magazinePreserved = explorer.Rifle.Ammunition == 7 && explorer.Rifle.InfiniteReserve && explorer.Rifle.Reserve == 0;
            report.ledgerPreserved = survival.Inventory.Count(SurvivalItem.Wood) == 7
                && survival.Inventory.Acquired(SurvivalItem.Wood) - survival.Inventory.Spent(SurvivalItem.Wood) == 7;
            report.mapPreserved = progress.Discovery.IsDiscovered(-1057.25, 1034.125) && progress.Discovery.IsDiscovered(x, z);
            report.discoveredCells = progress.Discovery.DiscoveredCells; report.discoveredRegions = progress.Discovery.RegionCount;
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(path), "progress-check.save"), "interrupted write witness");
            report.backupRecovered = store.TryRead(out loaded, out bool backup, out _) && backup && loaded == json;
            // Leave the isolated witness healthy and keep its prior-good backup for inspection.
            store.Write(json);

            progress.Preferences.Sensitivity = 0.163f; progress.Preferences.AimSensitivity = 0.42f;
            progress.Preferences.FieldOfView = 78; progress.Preferences.FlashlightPower = 4;
            progress.ApplyPreferences(false);
            report.settingsApplied = Mathf.Abs(explorer.MouseSensitivity - 0.163f) < 0.0001f
                && Mathf.Abs(explorer.AimSensitivityMultiplier - 0.42f) < 0.0001f
                && Mathf.Abs(explorer.BaseFieldOfView - 78) < 0.01f && explorer.Flashlight.intensity >= 47999;

            explorer.SetPaused(false); ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            journal.Open(ExpeditionInterface.Page.Map);
            report.chartFitsDiscovery = journal.MapRenderer.SpanMeters > 1024
                && progress.Discovery.TryGetDiscoveredBounds(out var discoveredBounds)
                && journal.MapRenderer.SpanMeters >= Math.Max(discoveredBounds.MaxX - discoveredBounds.MinX, discoveredBounds.MaxZ - discoveredBounds.MinZ);
            Vector3 before = explorer.transform.position; int rounds = explorer.Rifle.Ammunition;
            ExplorerInput.SetDiagnosticInput(Vector2.up, Vector2.zero, true, false, false);
            ExplorerInput.SetDiagnosticActions(false, true);
            float end = Time.realtimeSinceStartup + 0.4f;
            while (Time.realtimeSinceStartup < end) yield return null;
            report.modalBlockedMovement = Vector3.Distance(before, explorer.transform.position) < 0.001f;
            report.modalBlockedFire = explorer.Rifle.Ammunition == rounds;
            report.mapVisible = journal.MapRenderer.TextureCount == 1 && journal.MapRenderer.DiscoveredPixels > 20
                && journal.MapRenderer.DiscoveredPixels < 224 * 224;
            report.mapPixels = journal.MapRenderer.DiscoveredPixels;
            string directory = Path.GetDirectoryName(path);
            report.captures = new[] { Path.Combine(directory, "progress-map.png"), Path.Combine(directory, "progress-pack.png"), Path.Combine(directory, "progress-controls.png") };
            ScreenCapture.CaptureScreenshot(report.captures[0]); yield return new WaitForEndOfFrame(); yield return null;
            journal.Open(ExpeditionInterface.Page.Pack); yield return null;
            ScreenCapture.CaptureScreenshot(report.captures[1]); yield return new WaitForEndOfFrame(); yield return null;
            journal.Open(ExpeditionInterface.Page.Settings); yield return null;
            ScreenCapture.CaptureScreenshot(report.captures[2]); yield return new WaitForEndOfFrame(); yield return null;

            ExplorerInput.SetDiagnosticActions(false, false); ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            journal.Close(true); explorer.SelectWeapon(false); yield return null; yield return null;
            float yaw = explorer.transform.eulerAngles.y;
            ExplorerInput.SetDiagnosticInput(Vector2.zero, new Vector2(10, 0), false, false, false);
            for (int frame = 0; frame < 12; frame++) yield return null;
            report.measuredYaw = Mathf.DeltaAngle(yaw, explorer.transform.eulerAngles.y); report.expectedYaw = 12 * 10 * 0.163f;
            report.lookSensitivityApplied = Mathf.Abs(report.measuredYaw - report.expectedYaw) < 0.3f;
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            progress.Stress.SetSimulationEnabled(true);
            int startles = progress.Stress.State.Startles;
            yield return null; yield return null;
            report.injuryLoadDidNotStartle = progress.Stress.State.Startles == startles;
            int pulses = progress.Stress.PulseCount;
            progress.Stress.HearSuddenSound(1);
            float stressUntil = Time.realtimeSinceStartup + 2.5f;
            while (Time.realtimeSinceStartup < stressUntil) yield return null;
            report.stressResponded = progress.Stress.State.Arousal > 0.35 && progress.Stress.State.Startles > startles && progress.Stress.PulseCount > pulses;
            explorer.SetPaused(true); double arousal = progress.Stress.State.Arousal;
            yield return new WaitForSecondsRealtime(0.3f);
            report.stressPaused = progress.Stress.State.Arousal == arousal;
            ExplorerInput.ClearDiagnosticInput();
        }

        private void CheckGenerationContinuity(ExpeditionSnapshot expected, ExpeditionSnapshot decoded)
        {
            var roundTrip = new WorldSampler(expected.Seed, decoded.Generation);
            report.generationRoundTrip = JsonUtility.ToJson(expected.Generation) == JsonUtility.ToJson(decoded.Generation);
            for (int i = -8; i <= 8; i++)
                report.generationRoundTrip &= world.Sampler.Height(i * 53.25, i * 211.5) == roundTrip.Height(i * 53.25, i * 211.5);

            // Exercise migration from the actual legacy schema, including a distant saved camp and revealed cells.
            var oldSave = JsonUtility.FromJson<ExpeditionSnapshot>(JsonUtility.ToJson(expected));
            oldSave.Generation = null;
            oldSave.Survival.Camps = new[] { new CampSnapshot { GlobalX = 173.25, GlobalZ = -1450.75 } };
            WorldGenerationSnapshot migrated = ExpeditionProgress.ResolveGeneration(oldSave);
            var upgraded = new WorldSampler(expected.Seed, migrated);
            var legacy = new WorldSampler(expected.Seed);
            var oldMap = new ExplorationMap(); oldMap.RestoreSnapshot(oldSave.Discovery);
            oldMap.TryGetDiscoveredBounds(out DiscoveredBounds bounds);
            report.legacyGroundPreserved = upgraded.Height(oldSave.GlobalX, oldSave.GlobalZ) == legacy.Height(oldSave.GlobalX, oldSave.GlobalZ)
                && upgraded.Height(173.25, -1450.75) == legacy.Height(173.25, -1450.75)
                && upgraded.IsReservedGround(173.25, -1450.75, 1)
                && upgraded.Height(bounds.MinX, bounds.MinZ) == legacy.Height(bounds.MinX, bounds.MinZ)
                && upgraded.Height(bounds.MaxX, bounds.MaxZ) == legacy.Height(bounds.MaxX, bounds.MaxZ);
            oldSave.Generation = migrated;
            oldMap.Reveal(9315.5, 14652.25); oldSave.Discovery = oldMap.CaptureSnapshot();
            report.generationFrozen = JsonUtility.ToJson(migrated) == JsonUtility.ToJson(ExpeditionProgress.ResolveGeneration(oldSave));

            var remoteMap = new ExplorationMap(); remoteMap.Reveal(0, 1e12);
            oldSave.Generation = null; oldSave.Discovery = remoteMap.CaptureSnapshot();
            WorldGenerationSnapshot remoteMigration = ExpeditionProgress.ResolveGeneration(oldSave);
            report.legacyGroundPreserved &= remoteMigration.LegacyMaxZ <= WorldGenerationSnapshot.CoordinateLimit
                && remoteMap.IsDiscovered(0, 1e12);

            var incompatible = JsonUtility.FromJson<ExpeditionSnapshot>(JsonUtility.ToJson(expected));
            incompatible.Generation.LegacyMaxZ += 128;
            Vector3 before = explorer.transform.position;
            try { progress.ApplySnapshot(incompatible); }
            catch (ArgumentException) { report.mismatchedGenerationRejected = explorer.transform.position == before; }
        }

        private void OnLog(string message, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) report.managedErrors++; }
        private void OnDestroy() { Application.logMessageReceived -= OnLog; }
    }
}
