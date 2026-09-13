using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ForestExpedition.Player;
using ForestExpedition.UI;
using ForestExpedition.World;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Opt-in real projectile contacts, skin attachment, droplets, pool pressure and origin-shift inspection.</summary>
    public sealed class ImpactSmokeTest : MonoBehaviour
    {
        [Serializable]
        private sealed class PixelEvidence
        {
            public int comparedPixels, excludedPixels, changedPixels, bloodPixels;
            public float meanRedGain, maximumRedGain;
            public bool visible;
        }

        [Serializable]
        private sealed class Report
        {
            public string utc, graphicsApi, error;
            public bool passed, actualFleshHit, oneSprayPerHit, skinnedWound, corpseContact;
            public bool dropletsReachedGround, boundedPools, finiteGeometry, retiredSurface, originShifted, rebasePreservedDrop;
            public bool restoredPosition, restoredPause, waterCloud;
            public bool capturesWritten;
            public bool solidBeforeWater, waterBeforeSolid;
            public int projectilesHit, sprays, totalSplats, activeWounds, skinnedPatches, rejectedWounds;
            public int peakDroplets, peakSplats, peakWounds, peakClouds, managedErrors;
            public float attachmentOffset, bakedSkinError, woundMovement, rebasePositionError, rebaseVelocityError, seconds;
            public string[] captures;
            public PixelEvidence woundPixels, groundPixels, cloudPixels;
        }

        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private Camera view;
        private BloodEffects blood;
        private WildlifeActor deer;
        private ExplorerHud hud;
        private Report report;
        private string path;
        private bool quit, observingRebase;
        private int hits;
        private Vector3 dropBefore, velocityBefore;
        private double originXBefore, originZBefore;
        private GameObject witness;
        private IEnumerator activeComparison;
        private readonly List<string> captures = new List<string>();
        public static bool IsRequested => Array.IndexOf(Environment.GetCommandLineArgs(), "--impact-report") >= 0;

        public void Initialize(ForestWorld forest, FirstPersonExplorer player, Camera camera)
        {
            string[] args = Environment.GetCommandLineArgs(); int option = Array.IndexOf(args, "--impact-report");
            if (option < 0 || option + 1 >= args.Length || args[option + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("--impact-report requires a JSON path.");
            path = Path.GetFullPath(args[option + 1]); Directory.CreateDirectory(Path.GetDirectoryName(path));
            quit = Array.IndexOf(args, "--quit-after-impact") >= 0;
            world = forest; explorer = player; view = camera;
            blood = FindFirstObjectByType<BloodEffects>(); hud = FindFirstObjectByType<ExplorerHud>();
            if (blood == null) throw new InvalidOperationException("BloodEffects must be composed before impact diagnostics.");
            explorer.Rifle.Projectiles.Hit += OnHit;
            world.OriginShifted += OnShift;
            Application.logMessageReceived += OnLog;
            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            float started = Time.realtimeSinceStartup;
            Vector3 initial = explorer.transform.position;
            double initialX = initial.x + world.OriginX, initialZ = initial.z + world.OriginZ;
            Vector3 cameraLocal = view.transform.localPosition;
            Quaternion cameraRotation = view.transform.localRotation;
            float fov = view.fieldOfView; int culling = view.cullingMask;
            bool paused = explorer.IsPaused, torch = explorer.Flashlight.enabled, hudEnabled = hud != null && hud.enabled;
            report = new Report { utc = DateTime.UtcNow.ToString("O"), graphicsApi = SystemInfo.graphicsDeviceType.ToString() };
            explorer.SetPaused(true);
            if (hud != null) hud.enabled = false;
            view.cullingMask &= ~(1 << 2); view.fieldOfView = 50;
            IEnumerator checks = Checks();
            try
            {
                while (true)
                {
                    bool next;
                    try { next = checks.MoveNext(); }
                    catch (Exception exception) { report.error = exception.ToString(); Debug.LogException(exception); break; }
                    if (!next) break;
                    yield return checks.Current;
                    Observe();
                }
            }
            finally
            {
                DisposeComparison();
                (checks as IDisposable)?.Dispose();
            }
            observingRebase = false;
            explorer.Rifle.Projectiles.Clear();
            if (witness != null) Destroy(witness);
            var destination = new Vector3((float)(initialX - world.OriginX), initial.y, (float)(initialZ - world.OriginZ));
            world.EnsureAt(destination); explorer.Teleport(destination);
            yield return null; yield return null;
            view.transform.localPosition = cameraLocal; view.transform.localRotation = cameraRotation;
            view.fieldOfView = fov; view.cullingMask = culling;
            explorer.Flashlight.enabled = torch; explorer.SetPaused(paused);
            if (hud != null) hud.enabled = hudEnabled;
            foreach (WildlifeActor actor in FindObjectsByType<WildlifeActor>(FindObjectsSortMode.None)) actor.ShowcaseFrozen = false;
            report.restoredPosition = Math.Abs(explorer.transform.position.x + world.OriginX - initialX) < 0.04
                && Math.Abs(explorer.transform.position.z + world.OriginZ - initialZ) < 0.04;
            report.restoredPause = explorer.IsPaused == paused;
            report.projectilesHit = hits; report.sprays = blood.TotalSprays; report.totalSplats = blood.TotalSplats;
            report.activeWounds = blood.Wounds.ActiveCount; report.skinnedPatches = blood.Wounds.SkinnedPatches;
            report.rejectedWounds = blood.Wounds.RejectedContacts; report.attachmentOffset = blood.Wounds.MaximumAttachmentOffset;
            report.captures = captures.ToArray(); report.seconds = Time.realtimeSinceStartup - started;
            report.capturesWritten = captures.Count == 7;
            foreach (string capture in captures) report.capturesWritten &= File.Exists(capture);
            report.boundedPools = report.peakDroplets == BloodEffects.DropletCapacity && report.peakSplats <= BloodEffects.SplatCapacity
                && report.peakWounds <= WoundEffects.Capacity && report.peakClouds <= BloodEffects.CloudCapacity;
            report.passed = string.IsNullOrEmpty(report.error) && report.managedErrors == 0 && report.actualFleshHit && report.oneSprayPerHit
                && report.skinnedWound && report.corpseContact && report.dropletsReachedGround && report.boundedPools && report.finiteGeometry
                && report.retiredSurface && report.originShifted && report.rebasePreservedDrop && report.waterCloud
                && report.woundMovement > 0.02f && report.attachmentOffset < 0.004f && report.bakedSkinError < 0.004f
                && report.capturesWritten && report.restoredPosition && report.restoredPause
                && report.woundPixels != null && report.woundPixels.visible && report.groundPixels != null && report.groundPixels.visible
                && report.cloudPixels != null && report.cloudPixels.visible && report.solidBeforeWater && report.waterBeforeSolid;
            File.WriteAllText(path, JsonUtility.ToJson(report, true));
            Debug.Log("FOREST_IMPACTS " + JsonUtility.ToJson(report));
            explorer.Rifle.Projectiles.Hit -= OnHit; world.OriginShifted -= OnShift; Application.logMessageReceived -= OnLog;
            if (quit) Application.Quit(report.passed ? 0 : 1);
            enabled = false;
        }

        private IEnumerator Checks()
        {
            float deadline = Time.realtimeSinceStartup + 45;
            while ((!world.IsReady || world.PendingChunks > 0) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!world.IsReady) throw new InvalidOperationException("Impact world failed to become ready.");
            for (int i = 0; i < 120; i++) yield return null;
            float nearest = float.MaxValue;
            foreach (WildlifeActor actor in FindObjectsByType<WildlifeActor>(FindObjectsSortMode.None))
            {
                actor.ShowcaseFrozen = true;
                if (actor.Kind != WildlifeKind.Deer || !actor.Life.IsAlive) continue;
                float distance = (actor.transform.position - explorer.transform.position).sqrMagnitude;
                if (distance < nearest) { nearest = distance; deer = actor; }
            }
            if (deer == null) throw new InvalidOperationException("No living deer for actual wound inspection.");
            Vector3 focus = deer.transform.position + Vector3.up * 0.5f;
            Vector3 origin = focus + deer.transform.right * 2.1f + Vector3.up * 0.12f;
            SetView(origin, focus);
            int before = blood.TotalSprays;
            explorer.Rifle.Projectiles.Launch(origin, (focus - origin).normalized * 240, 65, false);
            deadline = Time.realtimeSinceStartup + 2;
            while (blood.TotalSprays == before && Time.realtimeSinceStartup < deadline) yield return null;
            report.actualFleshHit = hits > 0 && blood.TotalSprays > before;
            report.oneSprayPerHit = blood.TotalSprays == before + 1;
            deer.ShowcaseFrozen = true;
            yield return new WaitForEndOfFrame(); Capture("impact-spray");
            for (int i = 0; i < 14; i++) yield return null;
            report.skinnedWound = blood.Wounds.SkinnedPatches > 0 && blood.Wounds.ActiveCount > 0;
            if (!report.skinnedWound) throw new InvalidOperationException("The actual hit did not produce a skinned wound patch.");
            blood.Wounds.TryGetLatestPosition(out Vector3 woundBefore);
            deer.transform.position += Vector3.right * 0.1f;
            deer.transform.rotation = Quaternion.AngleAxis(12, Vector3.up) * deer.transform.rotation;
            Physics.SyncTransforms();
            yield return null; yield return null;
            blood.Wounds.TryGetLatestContact(out Vector3 woundAfter, out Vector3 woundNormal);
            report.woundMovement = Vector3.Distance(woundBefore, woundAfter);
            yield return new WaitForEndOfFrame();
            report.bakedSkinError = blood.Wounds.MeasureBakedSkinError();
            SetView(woundAfter + woundNormal * 0.65f + Vector3.up * 0.04f, woundAfter);
            explorer.Flashlight.enabled = true;
            for (int i = 0; i < 25; i++) yield return null;
            activeComparison = CompareSurfacePixels("impact-wound", woundAfter, true);
            while (activeComparison.MoveNext()) yield return activeComparison.Current;
            DisposeComparison();
            deadline = Time.realtimeSinceStartup + 3;
            while (blood.TotalSplats == 0 && Time.realtimeSinceStartup < deadline) yield return null;
            report.dropletsReachedGround = blood.TotalSplats > 0;
            if (blood.TryGetLatestSplat(out Vector3 stain, out _))
            {
                SetView(stain + Vector3.up * 0.95f + deer.transform.right * 0.35f, stain);
                for (int i = 0; i < 25; i++) yield return null;
                activeComparison = CompareSurfacePixels("impact-blood-ground", stain, false);
                while (activeComparison.MoveNext()) yield return activeComparison.Current;
                DisposeComparison();
            }

            // A second real hit is lethal; a third proves that an existing corpse still produces one spray.
            focus = deer.transform.position + Vector3.up * 0.5f; origin = focus + deer.transform.right * 1.4f;
            before = blood.TotalSprays;
            explorer.Rifle.Projectiles.Launch(origin, (focus - origin).normalized * 240, 65, false);
            deadline = Time.realtimeSinceStartup + 2;
            while (blood.TotalSprays == before && Time.realtimeSinceStartup < deadline) yield return null;
            report.oneSprayPerHit &= blood.TotalSprays == before + 1;
            for (int i = 0; i < 30; i++) yield return null;
            Collider torso = null; float biggest = 0;
            foreach (Collider shape in deer.GetComponentsInChildren<Collider>())
            {
                if (!shape.enabled || shape.attachedRigidbody == null || shape.attachedRigidbody.isKinematic) continue;
                float volume = shape.bounds.size.sqrMagnitude;
                if (volume > biggest) { torso = shape; biggest = volume; }
            }
            if (torso == null) throw new InvalidOperationException("No physical corpse collider after lethal contact.");
            focus = torso.bounds.center; origin = focus + Vector3.up * 1.5f;
            before = blood.TotalSprays;
            explorer.Rifle.Projectiles.Launch(origin, (focus - origin).normalized * 240, 40, false);
            deadline = Time.realtimeSinceStartup + 2;
            while (blood.TotalSprays == before && Time.realtimeSinceStartup < deadline) yield return null;
            report.corpseContact = !deer.Life.IsAlive && blood.TotalSprays == before + 1;
            report.oneSprayPerHit &= report.corpseContact;

            // A real underwater fish hit must diffuse locally, rather than create an air spray or surface stain.
            WildlifeActor fish = null;
            foreach (WildlifeActor actor in FindObjectsByType<WildlifeActor>(FindObjectsSortMode.None))
                if (actor.Kind == WildlifeKind.Trout && actor.Life.IsAlive && actor.transform.position.y < -0.3f) { fish = actor; break; }
            if (fish == null) throw new InvalidOperationException("No submerged fish for blood diffusion inspection.");
            fish.ShowcaseFrozen = true; focus = fish.transform.position; origin = focus + fish.transform.right * 0.8f;
            SetView(origin, focus);
            explorer.Rifle.Projectiles.Launch(origin, (focus - origin).normalized * 80, 4, false);
            deadline = Time.realtimeSinceStartup + 2;
            while (blood.ActiveClouds == 0 && Time.realtimeSinceStartup < deadline) yield return null;
            fish.ShowcaseFrozen = true;
            report.waterCloud = blood.ActiveClouds > 0;
            float spreadUntil = Time.time + 0.6f;
            while (Time.time < spreadUntil) yield return null;
            if (!blood.TryGetLargestCloud(out Vector3 plume)) throw new InvalidOperationException("Underwater plume expired before visual inspection.");
            activeComparison = CompareSurfacePixels("impact-blood-underwater", plume, false, fish);
            while (activeComparison.MoveNext()) yield return activeComparison.Current;
            DisposeComparison();

            // Two real swept droplets cross both a physical receiver and the water plane
            // in one Update. Moving the same receiver through the plane reverses priority.
            Vector3 riverProbe = fish.transform.position + Vector3.forward * 6;
            riverProbe.x = (float)(world.Sampler.RiverCenter(riverProbe.z + world.OriginZ) - world.OriginX);
            riverProbe.y = WorldSampler.WaterLevel;
            if (!world.IsWaterAt(riverProbe) || world.HeightAt(riverProbe) >= WorldSampler.WaterLevel - 0.3f)
                throw new InvalidOperationException("No deep water for contact ordering witnesses.");
            witness = new GameObject("Impact diagnostic water contact ordering receiver");
            var receiver = witness.AddComponent<BoxCollider>(); receiver.size = new Vector3(0.6f, 0.1f, 0.6f);
            witness.transform.position = riverProbe + Vector3.down * 0.02f; // solid top 3 cm above water
            Physics.SyncTransforms();
            int probeSlot = blood.EmitDiagnosticDrop(riverProbe + Vector3.up * 0.055f, Vector3.down * 24, deer);
            deadline = Time.realtimeSinceStartup + 0.3f;
            while (blood.TryGetDropState(probeSlot, out _, out _) && Time.realtimeSinceStartup < deadline) yield return null;
            blood.TryGetDropSweep(probeSlot, out Vector3 sweepStart, out Vector3 sweepEnd);
            report.solidBeforeWater = blood.CountSplatsOn(witness.transform) > 0
                && sweepStart.y > riverProbe.y + 0.03f && sweepEnd.y < riverProbe.y;
            witness.transform.position = riverProbe + Vector3.down * 0.08f; // solid top 3 cm below water
            Physics.SyncTransforms();
            int priorStains = blood.CountSplatsOn(witness.transform), priorWater = blood.WaterContacts;
            probeSlot = blood.EmitDiagnosticDrop(riverProbe + Vector3.up * 0.055f, Vector3.down * 24, deer);
            deadline = Time.realtimeSinceStartup + 0.3f;
            while (blood.TryGetDropState(probeSlot, out _, out _) && Time.realtimeSinceStartup < deadline) yield return null;
            blood.TryGetDropSweep(probeSlot, out sweepStart, out sweepEnd);
            report.waterBeforeSolid = !blood.TryGetDropState(probeSlot, out _, out _) && blood.WaterContacts > priorWater
                && blood.CountSplatsOn(witness.transform) == priorStains && sweepStart.y > riverProbe.y && sweepEnd.y < riverProbe.y - 0.03f;
            Destroy(witness); witness = null;
            yield return null;

            // A disposable physical receiver validates stain lifetime when the struck object is unloaded.
            Vector3 probe = explorer.transform.position + Vector3.right * 2;
            probe.y = world.HeightAt(probe) + 0.4f;
            witness = new GameObject("Impact diagnostic removable receiver");
            witness.transform.position = probe;
            witness.AddComponent<BoxCollider>().size = new Vector3(0.5f, 0.05f, 0.5f);
            Physics.SyncTransforms();
            blood.EmitDrip(probe + Vector3.up * 0.12f, deer);
            deadline = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (blood.TryGetLatestSplat(out _, out Transform owner) && owner == witness.transform) break;
                yield return null;
            }
            int retired = blood.RetiredWithSurface;
            Destroy(witness); witness = null;
            yield return null; yield return null;
            report.retiredSurface = blood.RetiredWithSurface > retired;

            // Saturate the actual droplet pool through its bleed emitter, then force a world-origin shift.
            for (int i = 0; i < BloodEffects.DropletCapacity + 24; i++) blood.EmitDrip(probe + Vector3.up * 4, deer);
            yield return null;
            report.finiteGeometry = blood.HasFiniteGeometry();
            if (!blood.TryGetDropState(0, out dropBefore, out velocityBefore)) throw new InvalidOperationException("No live drop for origin continuity check.");
            originXBefore = world.OriginX; originZBefore = world.OriginZ; observingRebase = true;
            Vector3 destination = explorer.transform.position + Vector3.forward * 1056;
            destination.y = world.HeightAt(destination) + 0.2f;
            world.EnsureAt(destination); explorer.Teleport(destination);
            yield return null; yield return null;
            observingRebase = false;
        }

        private void SetView(Vector3 position, Vector3 target)
        { view.transform.position = position; view.transform.LookAt(target); }

        private void Capture(string name)
        {
            string capture = Path.Combine(Path.GetDirectoryName(path), name + ".png");
            ScreenCapture.CaptureScreenshot(capture); captures.Add(capture);
        }

        private IEnumerator CompareSurfacePixels(string name, Vector3 focus, bool wound, WildlifeActor submergedActor = null)
        {
            float timeScale = Time.timeScale;
            var cameraData = view.GetComponent<HDAdditionalCameraData>();
            HDAdditionalCameraData.AntialiasingMode antialiasing = cameraData.antialiasing;
            Texture2D visible = null, hidden = null;
            bool cloud = submergedActor != null;
            try
            {
                // Freeze simulation and remove TAA history so weather, the skin pose and the
                // camera remain identical. Only actual wound/stain renderer visibility changes.
                Time.timeScale = 0;
                cameraData.antialiasing = HDAdditionalCameraData.AntialiasingMode.FastApproximateAntialiasing;
                if (cloud) blood.SetCloudVisibility(true); else blood.SetSurfaceVisibility(true);
                for (int i = 0; i < 4; i++) yield return null;
                yield return new WaitForEndOfFrame();
                visible = ScreenCapture.CaptureScreenshotAsTexture();
                SavePixels(name, visible);
                if (cloud) blood.SetCloudVisibility(false); else blood.SetSurfaceVisibility(false);
                for (int i = 0; i < 4; i++) yield return null;
                yield return new WaitForEndOfFrame();
                hidden = ScreenCapture.CaptureScreenshotAsTexture();
                SavePixels(name + "-without-blood", hidden);
                // A conservative projected renderer bound excludes the entire fish, including
                // its already-visible wound. Only suspended pigment over open water can pass.
                Rect exclusion = cloud ? ProjectedBounds(submergedActor) : default;
                PixelEvidence evidence = MeasurePixels(visible, hidden, view.WorldToScreenPoint(focus), cloud ? 360 : wound ? 120 : 180, exclusion);
                if (cloud) report.cloudPixels = evidence;
                else if (wound) report.woundPixels = evidence; else report.groundPixels = evidence;
            }
            finally
            {
                Time.timeScale = timeScale;
                if (blood != null) { if (cloud) blood.SetCloudVisibility(true); else blood.SetSurfaceVisibility(true); }
                if (cameraData != null) cameraData.antialiasing = antialiasing;
                if (visible != null) Destroy(visible);
                if (hidden != null) Destroy(hidden);
            }
        }

        private void DisposeComparison()
        {
            IEnumerator comparison = activeComparison; activeComparison = null;
            (comparison as IDisposable)?.Dispose();
        }

        private Rect ProjectedBounds(WildlifeActor actor)
        {
            Vector2 minimum = new Vector2(float.MaxValue, float.MaxValue), maximum = -minimum;
            bool found = false;
            foreach (Renderer renderer in actor.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer is ParticleSystemRenderer) continue;
                Bounds bounds = renderer.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 offset = Vector3.Scale(bounds.extents,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                    Vector3 screen = view.WorldToScreenPoint(bounds.center + offset);
                    if (screen.z <= 0) continue;
                    minimum = Vector2.Min(minimum, screen); maximum = Vector2.Max(maximum, screen); found = true;
                }
            }
            if (!found) throw new InvalidOperationException("No visible fish bounds for independent cloud pixel exclusion.");
            return Rect.MinMaxRect(minimum.x - 3, minimum.y - 3, maximum.x + 3, maximum.y + 3);
        }

        private void SavePixels(string name, Texture2D texture)
        {
            string capture = Path.Combine(Path.GetDirectoryName(path), name + ".png");
            File.WriteAllBytes(capture, texture.EncodeToPNG()); captures.Add(capture);
        }

        private static PixelEvidence MeasurePixels(Texture2D visible, Texture2D hidden, Vector3 center, int radiusAt1600, Rect exclusion)
        {
            if (visible.width != hidden.width || visible.height != hidden.height)
                throw new InvalidOperationException("Impact pixel comparison resolution changed.");
            Color32[] on = visible.GetPixels32(), off = hidden.GetPixels32();
            int width = visible.width, height = visible.height;
            int radius = Mathf.Max(32, Mathf.RoundToInt(radiusAt1600 * width / 1600f));
            int lowX = Mathf.Clamp((int)center.x - radius, 0, width - 1), highX = Mathf.Clamp((int)center.x + radius, 0, width - 1);
            int lowY = Mathf.Clamp((int)center.y - radius, 0, height - 1), highY = Mathf.Clamp((int)center.y + radius, 0, height - 1);
            var result = new PixelEvidence();
            for (int y = lowY; y <= highY; y++)
                for (int x = lowX; x <= highX; x++)
                {
                    if (exclusion.Contains(new Vector2(x, y))) { result.excludedPixels++; continue; }
                    Color32 a = on[y * width + x], b = off[y * width + x];
                    int difference = Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));
                    float redGain = (a.r - Mathf.Max(a.g, a.b)) - (b.r - Mathf.Max(b.g, b.b));
                    result.comparedPixels++;
                    if (difference >= 12) result.changedPixels++;
                    result.maximumRedGain = Mathf.Max(result.maximumRedGain, redGain);
                    // Changes in moving shadows/noise cannot pass this gate by themselves:
                    // require a new, visibly red pigment and a substantial chroma difference.
                    if (difference < 12 || redGain < 14 || a.r < a.g * 1.20f + 6 || a.r < a.b * 1.15f + 6) continue;
                    result.bloodPixels++; result.meanRedGain += redGain;
                }
            if (result.bloodPixels > 0) result.meanRedGain /= result.bloodPixels;
            result.visible = center.z > 0 && result.bloodPixels >= Mathf.Max(18, Mathf.RoundToInt(24 * width * height / 1440000f));
            return result;
        }

        private void Observe()
        {
            report.peakDroplets = Mathf.Max(report.peakDroplets, blood.ActiveDroplets);
            report.peakSplats = Mathf.Max(report.peakSplats, blood.ActiveSplats);
            report.peakWounds = Mathf.Max(report.peakWounds, blood.Wounds.ActiveCount);
            report.peakClouds = Mathf.Max(report.peakClouds, blood.ActiveClouds);
        }

        private void OnHit(BallisticHit hit) { if (hit.Surface == BallisticSurface.Flesh) hits++; }

        private void OnShift(Vector3 shift)
        {
            if (!observingRebase) return;
            report.originShifted = true;
            if (!blood.TryGetDropState(0, out Vector3 point, out Vector3 velocity)) return;
            double dx = point.x + world.OriginX - dropBefore.x - originXBefore;
            double dz = point.z + world.OriginZ - dropBefore.z - originZBefore;
            report.rebasePositionError = (float)Math.Sqrt(dx * dx + dz * dz + (point.y - dropBefore.y) * (point.y - dropBefore.y));
            report.rebaseVelocityError = Vector3.Distance(velocity, velocityBefore);
            report.rebasePreservedDrop = report.rebasePositionError < 0.02f && report.rebaseVelocityError < 0.2f;
        }

        private void OnLog(string message, string stack, LogType type)
        { if (report != null && (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)) report.managedErrors++; }

        private void OnDestroy()
        {
            DisposeComparison();
            if (explorer != null && explorer.Rifle != null) explorer.Rifle.Projectiles.Hit -= OnHit;
            if (world != null) world.OriginShifted -= OnShift;
            Application.logMessageReceived -= OnLog;
        }
    }
}
