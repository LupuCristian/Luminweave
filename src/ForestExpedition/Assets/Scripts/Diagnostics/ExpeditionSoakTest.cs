using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ForestExpedition.Player;
using ForestExpedition.Rendering;
using ForestExpedition.World;
using UnityEngine;
using UnityEngine.Profiling;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Opt-in sustained production-motor traversal with a separately recorded rebase teleport.</summary>
    public sealed class ExpeditionSoakTest : MonoBehaviour
    {
        [Serializable]
        private sealed class Report
        {
            public string status = "warming";
            public string utc, graphicsDevice, graphicsApi, error;
            public bool passed, positionRestored, pauseRestored, weaponSelectionRestored, performancePassed, memoryBudgetPassed;
            public float requestedSeconds, elapsedSeconds, averageFps, minimumFps, p95FrameMilliseconds;
            public float walkedMeters, underwaterSeconds, sprintingSeconds, finalHealth, finalStamina, finalBreath;
            public int sampledFrames, chunkTransitions, rebases, diagnosticTeleports, peakChunks, managedErrors;
            public int shotsFired, peakProjectiles, lightningEvents, thunderEvents;
            public long peakUnityAllocatedBytes, peakManagedBytes;
            public float minimumAverageFps = 45, maximumP95FrameMilliseconds = 50;
            public long maximumUnityAllocatedBytes = 6L * 1024 * 1024 * 1024;
            public long maximumManagedBytes = 768L * 1024 * 1024;
            public double restorationErrorMeters;
            public string[] errors;
        }

        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private Camera cameraView;
        private Report report;
        private string outputPath;
        private bool quitAfter;
        private bool initialized;
        private readonly List<float> frameTimes = new List<float>(16000);
        private readonly List<string> errors = new List<string>(16);
        private double previousX, previousZ;
        private int previousChunkX, previousChunkZ;
        private float frameSeconds, longestFrame;

        public static bool IsRequested => Array.IndexOf(Environment.GetCommandLineArgs(), "--soak-report") >= 0;

        public void Initialize(ForestWorld forest, FirstPersonExplorer player, Camera camera)
        {
            if (initialized) throw new InvalidOperationException("A soak run is already active.");
            world = forest != null ? forest : throw new ArgumentNullException(nameof(forest));
            explorer = player != null ? player : throw new ArgumentNullException(nameof(player));
            cameraView = camera != null ? camera : throw new ArgumentNullException(nameof(camera));
            string[] arguments = Environment.GetCommandLineArgs();
            int pathIndex = Array.IndexOf(arguments, "--soak-report");
            if (pathIndex < 0 || pathIndex + 1 >= arguments.Length || arguments[pathIndex + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("--soak-report requires an output JSON path.");
            outputPath = Path.GetFullPath(arguments[pathIndex + 1]);
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            float seconds = 120;
            int secondsIndex = Array.IndexOf(arguments, "--soak-seconds");
            if (secondsIndex >= 0 && secondsIndex + 1 < arguments.Length
                && float.TryParse(arguments[secondsIndex + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float requested)
                && !float.IsNaN(requested)) seconds = Mathf.Clamp(requested, 90, 600);
            quitAfter = Array.IndexOf(arguments, "--quit-after-soak") >= 0;
            report = new Report
            {
                utc = DateTime.UtcNow.ToString("O"), requestedSeconds = seconds,
                graphicsDevice = SystemInfo.graphicsDeviceName, graphicsApi = SystemInfo.graphicsDeviceType.ToString()
            };
            initialized = true;
            Application.logMessageReceived += RecordError;
            world.OriginShifted += RecordRebase;
            StartCoroutine(RunGuarded());
        }

        private IEnumerator RunGuarded()
        {
            Vector3 initialPosition = explorer.transform.position;
            double initialX = initialPosition.x + world.OriginX;
            double initialZ = initialPosition.z + world.OriginZ;
            float heading = explorer.transform.eulerAngles.y;
            float inclination = Mathf.DeltaAngle(0, cameraView.transform.localEulerAngles.x);
            bool paused = explorer.IsPaused;
            bool rifleSelected = explorer.RifleSelected;
            WriteReport();
            IEnumerator traversal = Traverse();
            while (true)
            {
                bool advanced;
                try { advanced = traversal.MoveNext(); }
                catch (Exception exception) { report.error = exception.ToString(); break; }
                if (!advanced) break;
                yield return traversal.Current;
            }
            (traversal as IDisposable)?.Dispose();
            ExplorerInput.ClearDiagnosticInput();
            explorer.SetPaused(true);
            explorer.SelectWeapon(rifleSelected);
            try
            {
                var destination = new Vector3((float)(initialX - world.OriginX), initialPosition.y, (float)(initialZ - world.OriginZ));
                world.EnsureAt(destination);
                explorer.Teleport(destination);
                explorer.SetViewAngles(heading, inclination);
            }
            catch (Exception exception) { report.error = (report.error ?? string.Empty) + " Restore: " + exception; }
            // ForestWorld may rebase the restored position in the following update.
            yield return null;
            yield return null;
            double deltaX = explorer.transform.position.x + world.OriginX - initialX;
            double deltaZ = explorer.transform.position.z + world.OriginZ - initialZ;
            double deltaY = explorer.transform.position.y - initialPosition.y;
            report.restorationErrorMeters = Math.Sqrt(deltaX * deltaX + deltaZ * deltaZ + deltaY * deltaY);
            report.positionRestored = report.restorationErrorMeters < 0.04;
            explorer.SetPaused(paused);
            report.pauseRestored = explorer.IsPaused == paused;
            report.weaponSelectionRestored = explorer.RifleSelected == rifleSelected;
            report.finalHealth = explorer.Vitals.Health;
            report.finalStamina = explorer.Vitals.Stamina;
            report.finalBreath = explorer.Vitals.Breath;
            var storm = FindFirstObjectByType<DistantStorm>();
            if (storm != null) { report.lightningEvents = storm.LightningCount; report.thunderEvents = storm.ThunderCount; }
            UpdateTimingSummary();
            report.performancePassed = report.averageFps >= report.minimumAverageFps
                && report.p95FrameMilliseconds <= report.maximumP95FrameMilliseconds;
            report.memoryBudgetPassed = report.peakUnityAllocatedBytes <= report.maximumUnityAllocatedBytes
                && report.peakManagedBytes <= report.maximumManagedBytes;
            report.passed = string.IsNullOrEmpty(report.error) && errors.Count == 0
                && report.elapsedSeconds >= report.requestedSeconds - 0.1f && report.walkedMeters > 100
                && report.underwaterSeconds > 1 && report.chunkTransitions >= 2 && report.rebases > 0
                && report.peakChunks <= 81 && report.positionRestored && report.pauseRestored && report.weaponSelectionRestored && explorer.Vitals.IsAlive
                && report.shotsFired >= 6 && report.peakProjectiles > 0
                && report.performancePassed && report.memoryBudgetPassed;
            report.status = report.passed ? "passed" : "failed";
            WriteReport();
            Debug.Log("FOREST_SOAK " + JsonUtility.ToJson(report));
            Application.logMessageReceived -= RecordError;
            world.OriginShifted -= RecordRebase;
            if (quitAfter) Application.Quit(report.passed ? 0 : 1);
            enabled = false;
        }

        private IEnumerator Traverse()
        {
            float deadline = Time.realtimeSinceStartup + 45;
            while ((!world.IsReady || world.PendingChunks > 0) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!world.IsReady || world.PendingChunks > 0) throw new InvalidOperationException("Initial streaming failed to settle.");
            for (int i = 0; i < 120; i++) yield return null;
            explorer.SetPaused(false);
            explorer.SelectWeapon(true);
            previousX = explorer.transform.position.x + world.OriginX;
            previousZ = explorer.transform.position.z + world.OriginZ;
            previousChunkX = WorldSampler.ChunkIndex(previousX, 96);
            previousChunkZ = WorldSampler.ChunkIndex(previousZ, 96);
            float startedAt = Time.realtimeSinceStartup;
            float nextMemorySample = startedAt;
            float nextCheckpoint = startedAt + 10;
            float nextBurst = startedAt + 5, nextShot = startedAt;
            int burstRemaining = 0;
            bool rebased = false;
            report.status = "running";
            while (Time.realtimeSinceStartup - startedAt < report.requestedSeconds)
            {
                if (explorer.IsPaused) throw new InvalidOperationException("Traversal paused or lost focus; the run stopped without resuming user input.");
                if (!explorer.Vitals.IsAlive) throw new InvalidOperationException("The explorer did not survive traversal.");
                float elapsed = Time.realtimeSinceStartup - startedAt;
                float phase = elapsed / report.requestedSeconds;
                if (phase >= 0.64f && !rebased)
                {
                    // This one explicit teleport stresses coordinate rebasing. It is excluded from walkedMeters.
                    double distantZ = explorer.transform.position.z + world.OriginZ + 1056;
                    double distantX = world.Sampler.RiverCenter(distantZ) + world.Sampler.RiverHalfWidth(distantZ) + 22;
                    var point = new Vector3((float)(distantX - world.OriginX), world.Sampler.Height(distantX, distantZ) + 0.2f,
                        (float)(distantZ - world.OriginZ));
                    world.EnsureAt(point);
                    explorer.Teleport(point);
                    previousX = distantX;
                    previousZ = distantZ;
                    report.diagnosticTeleports++;
                    rebased = true;
                }

                bool riverPhase = phase >= 0.35f && phase < 0.64f;
                float diveStart = report.requestedSeconds * 0.46f;
                float diveEnd = Mathf.Min(report.requestedSeconds * 0.54f, diveStart + 24);
                bool descend = riverPhase && elapsed > diveStart && elapsed < diveEnd;
                bool ascend = riverPhase && elapsed >= diveEnd;
                bool sprint = !riverPhase && (int)(elapsed / 7) % 2 == 0;
                Steer(elapsed, riverPhase, sprint, descend, ascend);
                if (!riverPhase && Time.realtimeSinceStartup >= nextBurst)
                {
                    burstRemaining = 3;
                    nextBurst = Time.realtimeSinceStartup + 16;
                }
                if (!riverPhase && burstRemaining > 0 && Time.realtimeSinceStartup >= nextShot)
                {
                    if (explorer.Rifle.Ammunition == 0) explorer.Rifle.BeginReload();
                    if (explorer.Rifle.TryFire()) { report.shotsFired++; burstRemaining--; }
                    nextShot = Time.realtimeSinceStartup + 0.17f;
                }
                yield return null;
                MeasureFrame();
                report.elapsedSeconds = Time.realtimeSinceStartup - startedAt;
                if (Time.realtimeSinceStartup >= nextMemorySample)
                {
                    report.peakUnityAllocatedBytes = Math.Max(report.peakUnityAllocatedBytes, Profiler.GetTotalAllocatedMemoryLong());
                    report.peakManagedBytes = Math.Max(report.peakManagedBytes, GC.GetTotalMemory(false));
                    nextMemorySample = Time.realtimeSinceStartup + 1;
                }
                if (Time.realtimeSinceStartup >= nextCheckpoint)
                {
                    WriteReport();
                    Debug.Log("FOREST_SOAK_PROGRESS seconds=" + Mathf.RoundToInt(report.elapsedSeconds)
                        + " walked=" + Mathf.RoundToInt(report.walkedMeters) + " submerged=" + report.underwaterSeconds.ToString("F1", CultureInfo.InvariantCulture));
                    nextCheckpoint = Time.realtimeSinceStartup + 10;
                }
            }
        }

        private void Steer(float elapsed, bool river, bool sprint, bool descend, bool ascend)
        {
            Vector3 current = explorer.transform.position;
            double absoluteZ = current.z + world.OriginZ;
            double targetZ = absoluteZ + (river ? 4 : 9);
            double targetX = world.Sampler.RiverCenter(targetZ);
            if (!river) targetX += world.Sampler.RiverHalfWidth(targetZ) + 22 + Math.Sin(elapsed * 0.24) * 2;
            Vector3 direction = new Vector3((float)(targetX - world.OriginX) - current.x, 0, (float)(targetZ - world.OriginZ) - current.z).normalized;
            if (Physics.SphereCast(current + Vector3.up * 0.85f, 0.32f, direction, out RaycastHit obstacle,
                2.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !(obstacle.collider is TerrainCollider))
            {
                Vector3 tangent = Vector3.Cross(Vector3.up, obstacle.normal);
                if (Vector3.Dot(tangent, direction) < 0) tangent = -tangent;
                direction = (tangent + direction * 0.3f).normalized;
            }
            float heading = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg + Mathf.Sin(elapsed * 0.15f) * 32;
            explorer.SetViewAngles(heading, river ? (descend ? 20 : ascend ? -15 : 5) : 4 + Mathf.Sin(elapsed * 0.11f) * 7);
            Vector2 movement = new Vector2(Vector3.Dot(explorer.transform.right, direction), Vector3.Dot(explorer.transform.forward, direction));
            ExplorerInput.SetDiagnosticInput(movement, Vector2.zero, sprint, descend, ascend);
        }

        private void MeasureFrame()
        {
            float delta = Time.unscaledDeltaTime;
            frameSeconds += delta;
            longestFrame = Mathf.Max(longestFrame, delta);
            frameTimes.Add(delta);
            report.sampledFrames++;
            report.peakChunks = Mathf.Max(report.peakChunks, world.LoadedChunks);
            report.peakProjectiles = Mathf.Max(report.peakProjectiles, explorer.Rifle.Projectiles.ActiveCount);
            if (explorer.IsUnderwater) report.underwaterSeconds += delta;
            if (explorer.IsSprinting && explorer.WorldSpeed > 1) report.sprintingSeconds += delta;
            double absoluteX = explorer.transform.position.x + world.OriginX;
            double absoluteZ = explorer.transform.position.z + world.OriginZ;
            double dx = absoluteX - previousX, dz = absoluteZ - previousZ;
            report.walkedMeters += (float)Math.Sqrt(dx * dx + dz * dz);
            previousX = absoluteX;
            previousZ = absoluteZ;
            int chunkX = WorldSampler.ChunkIndex(absoluteX, 96), chunkZ = WorldSampler.ChunkIndex(absoluteZ, 96);
            if (chunkX != previousChunkX || chunkZ != previousChunkZ) report.chunkTransitions++;
            previousChunkX = chunkX;
            previousChunkZ = chunkZ;
        }

        private void RecordRebase(Vector3 shift) { report.rebases++; }

        private void RecordError(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            report.managedErrors++;
            if (errors.Count < 16) errors.Add(condition + "\n" + stackTrace);
        }

        private void WriteReport()
        {
            UpdateTimingSummary();
            report.errors = errors.ToArray();
            File.WriteAllText(outputPath, JsonUtility.ToJson(report, true));
        }

        private void UpdateTimingSummary()
        {
            report.averageFps = frameSeconds > 0 ? report.sampledFrames / frameSeconds : 0;
            report.minimumFps = longestFrame > 0 ? 1 / longestFrame : 0;
            if (frameTimes.Count > 0)
            {
                float[] sorted = frameTimes.ToArray();
                Array.Sort(sorted);
                report.p95FrameMilliseconds = sorted[Mathf.Min(sorted.Length - 1, (int)(sorted.Length * 0.95f))] * 1000;
            }
        }

        private void OnDestroy()
        {
            if (!initialized) return;
            ExplorerInput.ClearDiagnosticInput();
            Application.logMessageReceived -= RecordError;
            if (world != null) world.OriginShifted -= RecordRebase;
        }
    }
}
