using System;
using System.Collections;
using System.IO;
using ForestExpedition.Player;
using ForestExpedition.World;
using UnityEngine;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Opt-in checks against the running player, terrain colliders and streamed world.</summary>
    public sealed class ExplorerSmokeTest : MonoBehaviour
    {
        [Serializable]
        private sealed class LandingResult
        {
            public bool passed;
            public bool terrainRaycast;
            public bool grounded;
            public bool playerUnpaused;
            public float sampledHeight;
            public float colliderHeight;
            public float heightError;
            public Vector3 feet;
            public Vector3 camera;
        }

        [Serializable]
        private sealed class ContactResult
        {
            public bool passed;
            public bool swingAccepted;
            public int impacts;
            public Vector3 targetCenter;
            public Vector3 impactPoint;
            public float distanceFromTarget;
        }

        [Serializable]
        private sealed class SwimmingResult
        {
            public bool passed;
            public bool swimming;
            public bool playerUnpaused;
            public float riverbedHeight;
            public float targetFeetHeight;
            public float minimumCameraHeight;
            public Vector3 feet;
            public Vector3 camera;
        }

        [Serializable]
        private sealed class RebaseResult
        {
            public bool passed;
            public bool originChanged;
            public bool queueDrained;
            public double originBeforeX;
            public double originBeforeZ;
            public double originAfterX;
            public double originAfterZ;
            public Vector3 requestedLocalPosition;
            public Vector3 resultingLocalPosition;
            public Vector3 shift;
            public double expectedAbsoluteX;
            public double expectedAbsoluteZ;
            public double actualAbsoluteX;
            public double actualAbsoluteZ;
            public float sampledHeightBefore;
            public float sampledHeightAfter;
            public float sampledHeightError;
            public int loadedChunks;
            public int pendingChunks;
            public int peakLoadedChunks;
            public int chunkLimit = 81;
        }

        [Serializable]
        private sealed class Report
        {
            public bool passed;
            public string utc;
            public string unityVersion;
            public string graphicsDevice;
            public string error;
            public float elapsedSeconds;
            public Vector3 initialPosition;
            public Vector3 restoredPosition;
            public double initialOriginX;
            public double initialOriginZ;
            public double restoredOriginX;
            public double restoredOriginZ;
            public double initialAbsoluteX;
            public double initialAbsoluteZ;
            public double restoredAbsoluteX;
            public double restoredAbsoluteZ;
            public double restorationPositionError;
            public bool positionRestored;
            public bool pauseRestored;
            public LandingResult landing = new LandingResult();
            public ContactResult contact = new ContactResult();
            public SwimmingResult swimming = new SwimmingResult();
            public RebaseResult rebase = new RebaseResult();
        }

        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private Camera view;
        private GameObject contactTarget;
        private Report report;
        private string outputPath;
        private bool quitAfterwards;
        private bool initialized;
        private int impactCount;
        private Vector3 lastImpact;
        private Vector3 lastShift;

        public static bool IsRequested => Array.IndexOf(Environment.GetCommandLineArgs(), "--smoke-test") >= 0;

        public void Initialize(ForestWorld forest, FirstPersonExplorer player, Camera camera)
        {
            var args = Environment.GetCommandLineArgs();
            var flagIndex = Array.IndexOf(args, "--smoke-test");
            if (flagIndex < 0) return;
            if (initialized) throw new InvalidOperationException("The explorer smoke test is already running.");
            if (flagIndex + 1 >= args.Length || args[flagIndex + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("--smoke-test requires an output JSON path.");
            if (forest == null || player == null || camera == null) throw new ArgumentNullException("Smoke test dependencies");
            world = forest;
            explorer = player;
            view = camera;
            outputPath = Path.GetFullPath(args[flagIndex + 1]);
            quitAfterwards = Array.IndexOf(args, "--smoke-test-quit") >= 0;
            initialized = true;
            explorer.Impact += OnImpact;
            world.OriginShifted += OnShift;
            StartCoroutine(RunGuarded());
        }

        private IEnumerator RunGuarded()
        {
            var startedAt = Time.realtimeSinceStartup;
            var initial = explorer.transform.position;
            var initialAbsoluteX = initial.x + world.OriginX;
            var initialAbsoluteZ = initial.z + world.OriginZ;
            var initialPause = explorer.IsPaused;
            report = new Report
            {
                utc = DateTime.UtcNow.ToString("O"),
                unityVersion = Application.unityVersion,
                graphicsDevice = SystemInfo.graphicsDeviceName,
                initialPosition = initial,
                initialOriginX = world.OriginX,
                initialOriginZ = world.OriginZ,
                initialAbsoluteX = initialAbsoluteX,
                initialAbsoluteZ = initialAbsoluteZ
            };

            var checks = RunChecks();
            while (true)
            {
                bool advanced;
                try { advanced = checks.MoveNext(); }
                catch (Exception exception)
                {
                    report.error = exception.ToString();
                    Debug.LogException(exception);
                    break;
                }
                if (!advanced) break;
                yield return checks.Current;
            }
            (checks as IDisposable)?.Dispose();

            try
            {
                if (contactTarget != null) Destroy(contactTarget);
                var restored = new Vector3((float)(initialAbsoluteX - world.OriginX), initial.y,
                    (float)(initialAbsoluteZ - world.OriginZ));
                explorer.SetPaused(true);
                world.EnsureAt(restored);
                explorer.Teleport(restored);
            }
            catch (Exception exception) { report.error = (report.error ?? string.Empty) + "\nRestore: " + exception; }
            yield return null;
            yield return null;
            explorer.SetPaused(initialPause);
            report.restoredPosition = explorer.transform.position;
            report.restoredOriginX = world.OriginX;
            report.restoredOriginZ = world.OriginZ;
            report.restoredAbsoluteX = report.restoredPosition.x + world.OriginX;
            report.restoredAbsoluteZ = report.restoredPosition.z + world.OriginZ;
            var restorationDeltaX = report.restoredAbsoluteX - initialAbsoluteX;
            var restorationDeltaZ = report.restoredAbsoluteZ - initialAbsoluteZ;
            var restorationDeltaY = report.restoredPosition.y - initial.y;
            report.restorationPositionError = Math.Sqrt(restorationDeltaX * restorationDeltaX
                + restorationDeltaZ * restorationDeltaZ + restorationDeltaY * restorationDeltaY);
            report.positionRestored = report.restorationPositionError < 0.03;
            report.pauseRestored = explorer.IsPaused == initialPause;
            report.elapsedSeconds = Time.realtimeSinceStartup - startedAt;
            report.passed = report.landing.passed && report.contact.passed && report.swimming.passed
                && report.rebase.passed && report.positionRestored && report.pauseRestored && string.IsNullOrEmpty(report.error);
            Finish();
        }

        private IEnumerator RunChecks()
        {
            var deadline = Time.realtimeSinceStartup + 30;
            while (!world.IsReady && Time.realtimeSinceStartup < deadline) yield return null;
            if (!world.IsReady) throw new InvalidOperationException("World streaming did not become ready within 30 seconds.");

            var start = explorer.transform.position;
            RaycastHit floor = default;
            var foundFloor = false;
            for (var attempt = 0; attempt < 9; attempt++)
            {
                var candidate = start + (attempt == 0 ? Vector3.zero : new Vector3((attempt % 3 - 1) * 2, 0, (attempt / 3 - 1) * 2));
                var height = world.HeightAt(candidate);
                var rayOrigin = new Vector3(candidate.x, height + 12, candidate.z);
                if (!Physics.Raycast(rayOrigin, Vector3.down, out floor, 24, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    || !(floor.collider is TerrainCollider) || floor.normal.y < 0.8f) continue;
                report.landing.sampledHeight = height;
                foundFloor = true;
                break;
            }
            report.landing.terrainRaycast = foundFloor;
            if (!foundFloor) throw new InvalidOperationException("No walkable terrain collider was found near the starting position.");
            report.landing.colliderHeight = floor.point.y;
            explorer.Teleport(floor.point + Vector3.up * 1.5f);
            explorer.SetPaused(false);
            deadline = Time.realtimeSinceStartup + 8;
            do { yield return null; }
            while ((!explorer.IsGrounded || Mathf.Abs(explorer.transform.position.y - floor.point.y) > 0.15f)
                && Time.realtimeSinceStartup < deadline);
            report.landing.feet = explorer.transform.position;
            report.landing.camera = view.transform.position;
            report.landing.grounded = explorer.IsGrounded;
            report.landing.playerUnpaused = !explorer.IsPaused;
            report.landing.heightError = Mathf.Abs(explorer.transform.position.y - floor.point.y);
            report.landing.passed = explorer.IsGrounded && !explorer.IsPaused && report.landing.heightError < 0.15f
                && Mathf.Abs(report.landing.sampledHeight - floor.point.y) < 0.2f;
            Debug.Log("FOREST_SMOKE landing=" + report.landing.passed + " feet=" + report.landing.feet);

            // A real collider lies on the current view ray; no camera or input state is fabricated.
            contactTarget = new GameObject("Smoke test contact collider");
            contactTarget.transform.position = view.transform.position + view.transform.forward * 1.4f;
            contactTarget.AddComponent<SphereCollider>().radius = 0.18f;
            Physics.SyncTransforms();
            report.contact.targetCenter = contactTarget.transform.position;
            impactCount = 0;
            report.contact.swingAccepted = explorer.SwingStick();
            deadline = Time.realtimeSinceStartup + 3;
            while (impactCount == 0 && Time.realtimeSinceStartup < deadline) yield return null;
            report.contact.impacts = impactCount;
            report.contact.impactPoint = lastImpact;
            report.contact.distanceFromTarget = Vector3.Distance(lastImpact, contactTarget.transform.position);
            report.contact.passed = report.contact.swingAccepted && impactCount > 0 && report.contact.distanceFromTarget < 0.24f;
            Destroy(contactTarget);
            contactTarget = null;
            Debug.Log("FOREST_SMOKE contact=" + report.contact.passed + " point=" + report.contact.impactPoint);

            var absoluteZ = start.z + world.OriginZ;
            var waterPosition = new Vector3((float)(world.Sampler.RiverCenter(absoluteZ) - world.OriginX),
                explorer.WaterSurfaceLevel + 0.15f, start.z);
            world.EnsureAt(waterPosition);
            report.swimming.riverbedHeight = world.HeightAt(waterPosition);
            report.swimming.targetFeetHeight = explorer.WaterSurfaceLevel - 0.9f;
            explorer.Teleport(waterPosition);
            explorer.SetPaused(false);
            report.swimming.minimumCameraHeight = view.transform.position.y;
            deadline = Time.realtimeSinceStartup + 10;
            var settledFrames = 0;
            do
            {
                yield return null;
                report.swimming.minimumCameraHeight = Mathf.Min(report.swimming.minimumCameraHeight, view.transform.position.y);
                settledFrames = explorer.IsSwimming && Mathf.Abs(explorer.transform.position.y - report.swimming.targetFeetHeight) < 0.12f
                    ? settledFrames + 1 : 0;
            }
            while (settledFrames < 20 && Time.realtimeSinceStartup < deadline);
            report.swimming.feet = explorer.transform.position;
            report.swimming.camera = view.transform.position;
            report.swimming.swimming = explorer.IsSwimming;
            report.swimming.playerUnpaused = !explorer.IsPaused;
            report.swimming.passed = report.swimming.riverbedHeight < explorer.WaterSurfaceLevel - 2
                && settledFrames >= 20 && explorer.IsSwimming && !explorer.IsPaused
                && report.swimming.minimumCameraHeight > explorer.WaterSurfaceLevel + 0.25f;
            Debug.Log("FOREST_SMOKE swimming=" + report.swimming.passed + " feet=" + report.swimming.feet);

            explorer.SetPaused(true);
            var rebase = report.rebase;
            rebase.originBeforeX = world.OriginX;
            rebase.originBeforeZ = world.OriginZ;
            var probeAbsoluteX = start.x + world.OriginX;
            var probeAbsoluteZ = start.z + world.OriginZ;
            rebase.sampledHeightBefore = world.HeightAt(start);
            var far = new Vector3(start.x + 1056, 0, start.z);
            far.y = world.HeightAt(far) + 0.2f;
            rebase.requestedLocalPosition = far;
            rebase.expectedAbsoluteX = far.x + world.OriginX;
            rebase.expectedAbsoluteZ = far.z + world.OriginZ;
            world.EnsureAt(far);
            explorer.Teleport(far);
            rebase.peakLoadedChunks = world.LoadedChunks;
            deadline = Time.realtimeSinceStartup + 75;
            do
            {
                yield return null;
                rebase.peakLoadedChunks = Mathf.Max(rebase.peakLoadedChunks, world.LoadedChunks);
                rebase.originChanged = world.OriginX != rebase.originBeforeX || world.OriginZ != rebase.originBeforeZ;
            }
            while ((!rebase.originChanged || world.PendingChunks > 0) && Time.realtimeSinceStartup < deadline);
            rebase.originAfterX = world.OriginX;
            rebase.originAfterZ = world.OriginZ;
            rebase.resultingLocalPosition = explorer.transform.position;
            rebase.actualAbsoluteX = explorer.transform.position.x + world.OriginX;
            rebase.actualAbsoluteZ = explorer.transform.position.z + world.OriginZ;
            rebase.shift = lastShift;
            rebase.loadedChunks = world.LoadedChunks;
            rebase.pendingChunks = world.PendingChunks;
            rebase.queueDrained = world.PendingChunks == 0;
            var probeLocal = new Vector3((float)(probeAbsoluteX - world.OriginX), 0, (float)(probeAbsoluteZ - world.OriginZ));
            rebase.sampledHeightAfter = world.HeightAt(probeLocal);
            rebase.sampledHeightError = Mathf.Abs(rebase.sampledHeightAfter - rebase.sampledHeightBefore);
            rebase.passed = rebase.originChanged && rebase.queueDrained && rebase.sampledHeightError < 0.001f
                && Math.Abs(rebase.expectedAbsoluteX - rebase.actualAbsoluteX) < 0.03
                && Math.Abs(rebase.expectedAbsoluteZ - rebase.actualAbsoluteZ) < 0.03
                && rebase.loadedChunks >= 9 && rebase.loadedChunks <= rebase.chunkLimit;
            Debug.Log("FOREST_SMOKE rebase=" + rebase.passed + " shift=" + rebase.shift + " chunks=" + rebase.loadedChunks);
        }

        private void OnImpact(Vector3 point, Vector3 normal)
        {
            impactCount++;
            lastImpact = point;
        }

        private void OnShift(Vector3 shift) { lastShift = shift; }

        private void Finish()
        {
            try
            {
                var directory = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(outputPath, JsonUtility.ToJson(report, true));
                Debug.Log("FOREST_SMOKE completed passed=" + report.passed + " report=" + outputPath);
            }
            catch (Exception exception)
            {
                report.passed = false;
                Debug.LogException(exception);
            }
            if (quitAfterwards) Application.Quit(report.passed ? 0 : 1);
            enabled = false;
        }

        private void OnDestroy()
        {
            if (explorer != null) explorer.Impact -= OnImpact;
            if (world != null) world.OriginShifted -= OnShift;
            if (contactTarget != null) Destroy(contactTarget);
        }
    }
}
