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
            public bool dynamicBodyPreserved;
            public float dynamicBodyPositionError;
            public float dynamicBodyVelocityError;
        }

        [Serializable]
        private sealed class PropResult
        {
            public bool passed;
            public bool grabbed;
            public bool targetPromptPreferred, targetWonOverWorld, heldDropWonOverWorld, worldFallbackUsed;
            public bool pickupEligibilityPreserved, modalInteractionBlocked, pausedInteractionBlocked;
            public bool remainedDynamic;
            public float heldDistance, holdTargetError, heldSurfaceClearance;
            public Vector3 holdTarget, heldCenter;
            public bool heldTargetReached, heldNearBodyClearance;
            public bool released;
            public float throwSpeed;
            public float thrownDisplacement;
        }

        [Serializable]
        private sealed class RifleResult
        {
            public bool passed;
            public bool fired;
            public float damage;
            public int ammunitionAfterShot;
            public bool reloadStarted;
            public int ammunitionAfterReload;
            public int reserveAfterReload;
        }

        [Serializable]
        private sealed class StoneRestResult
        {
            public bool passed, convexShape, remainedDynamic, flatRest, flatSleeping, slopeMoved, impactWoke;
            public bool isolatedFixture, improvedPatchFriction, preImpactSleeping;
            public int hullVertices, hullTriangles, flatSamples, slopeSamples, flatContactCount, slopeContactCount;
            public int unexpectedContacts;
            public string unexpectedCollider, frictionCombine;
            public Vector3 fixturePosition, slopeStart, slopeEnd;
            public float staticFriction, dynamicFriction, flatPhysicsSeconds, slopePhysicsSeconds;
            public float flatTravel, maximumFlatSpeed, maximumFlatSpin, maximumSupportError;
            public float slopeTravel, slopeHeightDrop, slopeSpeed, impactTravel, impactSpeed;
        }

        [Serializable]
        private sealed class DivingResult
        {
            public bool passed;
            public bool submerged;
            public float minimumCameraHeight;
            public float breathBefore;
            public float breathAfterDive;
            public float breathAfterSurface;
            public bool surfaced;
            public bool rifleBlockedUnderwater;
            public bool rifleWaterSurfaceImpact;
            public bool waterInteractionWonOverWorld;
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
            public PropResult prop = new PropResult();
            public RifleResult rifle = new RifleResult();
            public DivingResult diving = new DivingResult();
            public StoneRestResult stoneRest = new StoneRestResult();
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
        private Rigidbody rebaseProbe;
        private Vector3 rebaseProbePosition;
        private float rebaseProbeFixedTime;
        private Func<bool> originalWorldInteraction;
        private Func<string> originalWorldPrompt;
        private bool worldCallbacksReplaced;
        private int worldInteractionCalls;
        private GameObject restPlatform;
        private CarryableProp restingStone;
        private Vector3 stonePosition, stoneVelocity, stoneSpin;
        private Quaternion stoneRotation;
        private bool stoneSleeping;
        private double stoneOriginX, stoneOriginZ;
        private int lastStoneProjectile;
        private enum StoneSamplePhase { None, Flat, Slope, Impact }
        private StoneSamplePhase stoneSamplePhase;
        private StoneContactProbe stoneContacts;
        private readonly Collider[] stoneFixtureOverlaps = new Collider[32];
        private Vector3 stoneSamplePosition;
        private float stoneSampleStarted, stoneSampleDuration;
        private bool stoneSampleReady;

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
            explorer.BallisticImpact += OnImpact;
            world.OriginShifted += OnShift;
            explorer.Rifle.Projectiles.Hit += OnStoneProjectile;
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
                ExplorerInput.ClearDiagnosticInput();
                RestoreWorldCallbacks();
                RestoreStoneWitness();
                explorer.ReleaseCarried(false);
                explorer.SelectWeapon(false);
                explorer.Vitals.Restore();
                if (contactTarget != null) Destroy(contactTarget);
                if (rebaseProbe != null) Destroy(rebaseProbe.gameObject);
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
                && report.rebase.passed && report.prop.passed && report.rifle.passed && report.diving.passed && report.stoneRest.passed
                && report.positionRestored && report.pauseRestored && string.IsNullOrEmpty(report.error);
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

            var stoneChecks = CheckStoneRest();
            while (stoneChecks.MoveNext()) yield return stoneChecks.Current;

            // Carry and throw a real gravity-driven body through the same hand motor used by E/LMB.
            CarryableProp sourceStone = FindProductionStone();
            if (sourceStone == null) throw new InvalidOperationException("No production convex stone is available for the carry witness.");
            contactTarget = Instantiate(sourceStone.gameObject);
            contactTarget.name = "Smoke test loose stone";
            contactTarget.transform.position = view.transform.position + view.transform.forward * 1.5f;
            var propBody = contactTarget.GetComponent<Rigidbody>();
            propBody.mass = 0.6f;
            propBody.linearVelocity = propBody.angularVelocity = Vector3.zero;
            propBody.WakeUp();
            propBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var prop = contactTarget.GetComponent<CarryableProp>();
            prop.Initialize("Test stone");
            originalWorldInteraction = explorer.TryWorldInteraction; originalWorldPrompt = explorer.WorldInteractionPrompt;
            worldCallbacksReplaced = true;
            explorer.TryWorldInteraction = () => { worldInteractionCalls++; return true; };
            explorer.WorldInteractionPrompt = () => "Gather fallen wood (interaction priority witness)";
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            Physics.SyncTransforms();
            propBody.mass = 20;
            yield return null;
            bool heavyPrompt = explorer.InteractionPrompt.Contains("Gather fallen wood");
            report.prop.pickupEligibilityPreserved = explorer.UseTarget() && heavyPrompt && explorer.Carrying == null && worldInteractionCalls == 1;
            propBody.mass = 0.6f; propBody.position = view.transform.position + view.transform.forward * 1.5f;
            propBody.linearVelocity = propBody.angularVelocity = Vector3.zero; Physics.SyncTransforms();
            worldInteractionCalls = 0;
            yield return null;
            report.prop.targetPromptPreferred = explorer.InteractionPrompt.Contains("pick up test stone");
            explorer.CaptureInterfaceInput(true);
            report.prop.modalInteractionBlocked = !explorer.UseTarget() && explorer.Carrying == null && worldInteractionCalls == 0;
            explorer.CaptureInterfaceInput(false);
            yield return null;
            explorer.SetPaused(true);
            report.prop.pausedInteractionBlocked = !explorer.UseTarget() && explorer.Carrying == null && worldInteractionCalls == 0;
            explorer.SetPaused(false);
            report.prop.grabbed = explorer.UseTarget() && explorer.Carrying == prop;
            report.prop.targetWonOverWorld = report.prop.grabbed && worldInteractionCalls == 0;
            deadline = Time.realtimeSinceStartup + 0.7f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            report.prop.heldDistance = Vector3.Distance(propBody.worldCenterOfMass, view.transform.position);
            ExplorerGrabber holdMotor = explorer.GetComponent<ExplorerGrabber>();
            if (holdMotor == null) throw new InvalidOperationException("The production hold motor is absent.");
            report.prop.holdTarget = holdMotor.HoldPosition;
            report.prop.heldCenter = propBody.worldCenterOfMass;
            report.prop.holdTargetError = Vector3.Distance(report.prop.heldCenter, report.prop.holdTarget);
            report.prop.heldTargetReached = holdMotor.Held == prop && report.prop.holdTargetError < 0.06f;
            report.prop.heldSurfaceClearance = float.MaxValue;
            foreach (Collider collider in prop.GetComponentsInChildren<Collider>())
                if (collider.enabled)
                    report.prop.heldSurfaceClearance = Mathf.Min(report.prop.heldSurfaceClearance,
                        Vector3.Distance(view.transform.position, collider.ClosestPoint(view.transform.position)));
            report.prop.heldNearBodyClearance = report.prop.heldSurfaceClearance < float.MaxValue
                && report.prop.heldSurfaceClearance > Mathf.Max(0.15f, view.nearClipPlane + 0.05f);
            report.prop.remainedDynamic = !propBody.isKinematic && prop.IsHeld && explorer.Carrying == prop;
            report.prop.heldDropWonOverWorld = explorer.UseTarget() && explorer.Carrying == null && !prop.IsHeld && worldInteractionCalls == 0;
            propBody.position = view.transform.position + view.transform.forward * 1.5f;
            propBody.linearVelocity = propBody.angularVelocity = Vector3.zero; Physics.SyncTransforms();
            report.prop.grabbed &= explorer.UseTarget() && explorer.Carrying == prop;
            deadline = Time.realtimeSinceStartup + 0.3f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            var heldPosition = propBody.position;
            report.prop.released = explorer.ReleaseCarried(true);
            yield return new WaitForFixedUpdate();
            report.prop.throwSpeed = propBody.linearVelocity.magnitude;
            deadline = Time.realtimeSinceStartup + 0.3f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            report.prop.thrownDisplacement = Vector3.Distance(heldPosition, propBody.position);
            Destroy(contactTarget);
            contactTarget = null;
            yield return null;
            float priorPitch = Mathf.DeltaAngle(0, view.transform.localEulerAngles.x), priorHeading = explorer.transform.eulerAngles.y;
            explorer.SetViewAngles(priorHeading, -80); yield return null;
            int callsBeforeFallback = worldInteractionCalls;
            report.prop.worldFallbackUsed = explorer.InteractionPrompt.Contains("Gather fallen wood")
                && explorer.UseTarget() && worldInteractionCalls == callsBeforeFallback + 1;
            explorer.SetViewAngles(priorHeading, priorPitch);
            report.prop.passed = report.prop.grabbed && report.prop.remainedDynamic && report.prop.released
                && report.prop.heldTargetReached && report.prop.heldNearBodyClearance
                && report.prop.throwSpeed > 4 && report.prop.thrownDisplacement > 0.4f
                && report.prop.targetPromptPreferred && report.prop.targetWonOverWorld && report.prop.heldDropWonOverWorld
                && report.prop.pickupEligibilityPreserved && report.prop.modalInteractionBlocked && report.prop.pausedInteractionBlocked
                && report.prop.worldFallbackUsed;
            Debug.Log("FOREST_SMOKE prop=" + report.prop.passed + " velocity=" + report.prop.throwSpeed);

            contactTarget = new GameObject("Smoke test rifle target");
            contactTarget.transform.position = view.transform.position + view.transform.forward * 2;
            contactTarget.AddComponent<SphereCollider>().radius = 0.3f;
            var targetLife = contactTarget.AddComponent<LivingEntity>();
            targetLife.Initialize("Test target", 100);
            Physics.SyncTransforms();
            explorer.SelectWeapon(true);
            var reserveBefore = explorer.Rifle.Reserve;
            report.rifle.fired = explorer.Rifle.TryFire();
            deadline = Time.realtimeSinceStartup + 2;
            while (targetLife.Health >= 100 && Time.realtimeSinceStartup < deadline) yield return null;
            report.rifle.damage = 100 - targetLife.Health;
            report.rifle.ammunitionAfterShot = explorer.Rifle.Ammunition;
            report.rifle.reloadStarted = explorer.Rifle.BeginReload();
            deadline = Time.realtimeSinceStartup + 4;
            while (explorer.Rifle.IsReloading && Time.realtimeSinceStartup < deadline) yield return null;
            report.rifle.ammunitionAfterReload = explorer.Rifle.Ammunition;
            report.rifle.reserveAfterReload = explorer.Rifle.Reserve;
            report.rifle.passed = report.rifle.fired && report.rifle.damage > 64 && report.rifle.damage <= 65
                && report.rifle.ammunitionAfterShot == RifleWeapon.MagazineCapacity - 1 && report.rifle.reloadStarted
                && report.rifle.ammunitionAfterReload == RifleWeapon.MagazineCapacity
                && report.rifle.reserveAfterReload == reserveBefore - (explorer.Rifle.InfiniteReserve ? 0 : 1);
            explorer.SelectWeapon(false);
            Destroy(contactTarget);
            contactTarget = null;
            Debug.Log("FOREST_SMOKE rifle=" + report.rifle.passed + " damage=" + report.rifle.damage);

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

            var surfaceHeading = explorer.transform.eulerAngles.y;
            var surfacePitch = Mathf.DeltaAngle(0, view.transform.localEulerAngles.x);
            explorer.SetViewAngles(surfaceHeading, 50);
            yield return null;
            int callsBeforeWater = worldInteractionCalls; impactCount = 0;
            report.diving.waterInteractionWonOverWorld = explorer.InteractionPrompt.Contains("disturb the water")
                && explorer.UseTarget() && impactCount == 1 && worldInteractionCalls == callsBeforeWater
                && Mathf.Abs(lastImpact.y - explorer.WaterSurfaceLevel) < 0.04f;
            explorer.SelectWeapon(true);
            impactCount = 0;
            var surfaceShot = explorer.Rifle.TryFire();
            deadline = Time.realtimeSinceStartup + 2;
            while (impactCount == 0 && Time.realtimeSinceStartup < deadline) yield return null;
            report.diving.rifleWaterSurfaceImpact = surfaceShot && impactCount > 0
                && Mathf.Abs(lastImpact.y - explorer.WaterSurfaceLevel) < 0.04f;
            explorer.SetViewAngles(surfaceHeading, surfacePitch);

            report.diving.breathBefore = explorer.Vitals.Breath;
            report.diving.minimumCameraHeight = view.transform.position.y;
            deadline = Time.realtimeSinceStartup + 8;
            do
            {
                ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, true, false);
                yield return null;
                report.diving.minimumCameraHeight = Mathf.Min(report.diving.minimumCameraHeight, view.transform.position.y);
                report.diving.submerged |= explorer.IsUnderwater;
            }
            while ((!report.diving.submerged || explorer.Vitals.Breath > 0.93f) && Time.realtimeSinceStartup < deadline);
            report.diving.breathAfterDive = explorer.Vitals.Breath;
            report.diving.rifleBlockedUnderwater = !explorer.Rifle.TryFire();
            explorer.SelectWeapon(false);
            deadline = Time.realtimeSinceStartup + 8;
            do
            {
                ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, true);
                yield return null;
            }
            while ((explorer.IsUnderwater || explorer.Vitals.Breath < 0.99f) && Time.realtimeSinceStartup < deadline);
            ExplorerInput.ClearDiagnosticInput();
            report.diving.breathAfterSurface = explorer.Vitals.Breath;
            report.diving.surfaced = !explorer.IsUnderwater && view.transform.position.y > explorer.WaterSurfaceLevel + 0.1f;
            report.diving.passed = report.diving.submerged && report.diving.surfaced && report.diving.rifleBlockedUnderwater
                && report.diving.rifleWaterSurfaceImpact && report.diving.waterInteractionWonOverWorld
                && report.diving.minimumCameraHeight < explorer.WaterSurfaceLevel - 0.3f
                && report.diving.breathAfterDive < report.diving.breathBefore - 0.04f
                && report.diving.breathAfterSurface > report.diving.breathAfterDive + 0.03f;
            Debug.Log("FOREST_SMOKE diving=" + report.diving.passed + " oxygen=" + report.diving.breathAfterDive);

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
            Physics.SyncTransforms();
            if (!Physics.Raycast(far + Vector3.up * 15, Vector3.down, out var farFloor, 30,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                throw new InvalidOperationException("No collider at the origin-shift test location.");
            var chunk = farFloor.collider.GetComponentInParent<TerrainChunk>();
            if (chunk == null) throw new InvalidOperationException("Origin-shift probe did not find its terrain tile.");
            var probe = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            probe.name = "Smoke test dynamic origin-shift probe";
            probe.transform.SetParent(chunk.transform, true);
            probe.transform.position = far + Vector3.up * 8;
            probe.transform.localScale = Vector3.one * 0.15f;
            rebaseProbe = probe.AddComponent<Rigidbody>();
            rebaseProbe.useGravity = false;
            rebaseProbe.linearDamping = 0;
            rebaseProbe.linearVelocity = Vector3.right * 0.5f;
            rebaseProbePosition = rebaseProbe.position;
            rebaseProbeFixedTime = Time.fixedTime;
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
                && rebase.loadedChunks >= 9 && rebase.loadedChunks <= rebase.chunkLimit && rebase.dynamicBodyPreserved;
            if (rebaseProbe != null) Destroy(rebaseProbe.gameObject);
            Debug.Log("FOREST_SMOKE rebase=" + rebase.passed + " shift=" + rebase.shift + " chunks=" + rebase.loadedChunks);
        }

        private static CarryableProp FindProductionStone()
        {
            foreach (CarryableProp prop in FindObjectsByType<CarryableProp>(FindObjectsSortMode.None))
                if (!prop.IsHeld && prop.ContactPoints.Count >= 4 && prop.GetComponentInChildren<MeshCollider>() != null) return prop;
            return null;
        }

        private IEnumerator CheckStoneRest()
        {
            restingStone = FindProductionStone();
            if (restingStone == null) throw new InvalidOperationException("No production stone was placed for the rest witness.");
            Rigidbody body = restingStone.Body;
            stonePosition = body.position; stoneRotation = body.rotation;
            stoneVelocity = body.linearVelocity; stoneSpin = body.angularVelocity; stoneSleeping = body.IsSleeping();
            stoneOriginX = world.OriginX; stoneOriginZ = world.OriginZ;
            MeshCollider shape = restingStone.GetComponentInChildren<MeshCollider>();
            report.stoneRest.hullVertices = shape.sharedMesh.vertexCount;
            report.stoneRest.hullTriangles = shape.sharedMesh.triangles.Length / 3;
            report.stoneRest.convexShape = shape.convex && shape.enabled && report.stoneRest.hullVertices <= 26
                && report.stoneRest.hullTriangles >= 4 && report.stoneRest.hullTriangles <= 48;
            report.stoneRest.improvedPatchFriction = Physics.improvedPatchFriction;
            report.stoneRest.staticFriction = shape.sharedMaterial.staticFriction;
            report.stoneRest.dynamicFriction = shape.sharedMaterial.dynamicFriction;
            report.stoneRest.frictionCombine = shape.sharedMaterial.frictionCombine.ToString();
            restPlatform = new GameObject("Native stone contact platform");
            restPlatform.transform.position = FindIsolatedStoneFixture();
            report.stoneRest.fixturePosition = restPlatform.transform.position;
            report.stoneRest.isolatedFixture = true;
            BoxCollider platform = restPlatform.AddComponent<BoxCollider>(); platform.size = new Vector3(5, 0.4f, 5);
            stoneContacts = restingStone.gameObject.AddComponent<StoneContactProbe>();
            stoneContacts.Initialize(platform);
            PutStoneOnPlatform(body, Quaternion.identity);
            var settle = WaitForStoneRest();
            while (settle.MoveNext()) yield return settle.Current;
            var samples = SampleStone(StoneSamplePhase.Flat, 1);
            while (samples.MoveNext()) yield return samples.Current;
            report.stoneRest.flatContactCount = stoneContacts.MaximumPlatformContacts;
            report.stoneRest.flatSleeping = body.IsSleeping();
            report.stoneRest.flatRest = report.stoneRest.flatSamples >= 30 && report.stoneRest.flatTravel < 0.015f
                && report.stoneRest.maximumFlatSpeed < 0.05f && report.stoneRest.maximumFlatSpin < 0.2f
                && report.stoneRest.maximumSupportError < 0.035f;
            report.stoneRest.remainedDynamic = !body.isKinematic;

            // Releasing the same object onto a 42-degree surface adds no artificial push.
            stoneContacts.ResetPlatformCount();
            PutStoneOnPlatform(body, Quaternion.Euler(0, 0, -42));
            report.stoneRest.slopeStart = body.position;
            samples = SampleStone(StoneSamplePhase.Slope, 1.1f);
            while (samples.MoveNext()) yield return samples.Current;
            report.stoneRest.slopeContactCount = stoneContacts.MaximumPlatformContacts;
            report.stoneRest.slopeMoved = report.stoneRest.slopeTravel > 0.2f
                && report.stoneRest.slopeHeightDrop > 0.06f && report.stoneRest.slopeSpeed > 0.2f;

            PutStoneOnPlatform(body, Quaternion.identity);
            settle = WaitForStoneRest();
            while (settle.MoveNext()) yield return settle.Current;
            report.stoneRest.preImpactSleeping = body.IsSleeping();
            Vector3 impactStart = body.position;
            Vector3 launch = body.worldCenterOfMass - Vector3.right * 1.5f;
            var flight = explorer.Rifle.Projectiles;
            lastStoneProjectile = -1;
            int id = flight.Launch(launch, Vector3.right * BallisticProjectileSystem.RifleSpeed, 0, false);
            float deadline = Time.realtimeSinceStartup + 1;
            while (flight.TryGetState(id, out _, out _, out _) && Time.realtimeSinceStartup < deadline) yield return null;
            samples = SampleStone(StoneSamplePhase.Impact, 0.25f);
            while (samples.MoveNext()) yield return samples.Current;
            report.stoneRest.impactTravel = Vector3.Distance(impactStart, body.position);
            report.stoneRest.impactWoke = report.stoneRest.preImpactSleeping && lastStoneProjectile == id && !body.IsSleeping()
                && report.stoneRest.impactSpeed > 0.25f && report.stoneRest.impactTravel > 0.04f;
            report.stoneRest.unexpectedContacts = stoneContacts.UnexpectedContacts;
            report.stoneRest.unexpectedCollider = stoneContacts.UnexpectedCollider;
            report.stoneRest.passed = report.stoneRest.convexShape && report.stoneRest.remainedDynamic
                && report.stoneRest.flatRest && report.stoneRest.slopeMoved && report.stoneRest.impactWoke
                && report.stoneRest.isolatedFixture && report.stoneRest.unexpectedContacts == 0
                && report.stoneRest.flatContactCount > 0 && report.stoneRest.slopeContactCount > 0;
            Debug.Log("FOREST_STONE_REST passed=" + report.stoneRest.passed + " flat=" + report.stoneRest.flatTravel
                + " slope=" + report.stoneRest.slopeTravel + " impact=" + report.stoneRest.impactTravel);
            RestoreStoneWitness();
        }

        private Vector3 FindIsolatedStoneFixture()
        {
            Physics.SyncTransforms();
            // A tilted 5 m platform and its entire motion witness fit this volume. Keep
            // the borrowed object inside the production population's 85 m lifetime.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                Vector3 position = explorer.transform.position + new Vector3(7, 45 + attempt * 10, 0);
                int count = Physics.OverlapBoxNonAlloc(position, Vector3.one * 5, stoneFixtureOverlaps,
                    Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                if (count == 0) return position;
            }
            throw new InvalidOperationException("No isolated volume exists for the native stone contact fixture.");
        }

        private IEnumerator WaitForStoneRest()
        {
            float physicsDeadline = Time.fixedTime + 2.5f;
            float wallDeadline = Time.realtimeSinceStartup + 10;
            while (!restingStone.Body.IsSleeping() && Time.fixedTime < physicsDeadline)
            {
                if (Time.realtimeSinceStartup > wallDeadline)
                    throw new InvalidOperationException("Physics did not advance while waiting for the stone to settle.");
                yield return null;
            }
        }

        private IEnumerator SampleStone(StoneSamplePhase phase, float seconds)
        {
            stoneSamplePhase = phase; stoneSampleDuration = seconds; stoneSampleReady = false;
            float deadline = Time.realtimeSinceStartup + seconds + 8;
            while (stoneSamplePhase != StoneSamplePhase.None)
            {
                if (Time.realtimeSinceStartup > deadline)
                    throw new InvalidOperationException("Physics did not complete the stone " + phase + " sample window.");
                yield return null;
            }
        }

        private void FixedUpdate()
        {
            if (stoneSamplePhase == StoneSamplePhase.None || restingStone == null) return;
            Rigidbody body = restingStone.Body;
            if (!stoneSampleReady)
            {
                // Subsequent calls observe completed physics steps, even when a single
                // rendered frame contains several FixedUpdates during background play.
                stoneSampleReady = true; stoneSampleStarted = Time.fixedTime;
                stoneSamplePosition = body.position;
                if (stoneSamplePhase == StoneSamplePhase.Slope) report.stoneRest.slopeStart = body.position;
                return;
            }
            float elapsed = Time.fixedTime - stoneSampleStarted;
            StoneRestResult result = report.stoneRest;
            if (stoneSamplePhase == StoneSamplePhase.Flat)
            {
                result.flatSamples++; result.flatPhysicsSeconds = elapsed;
                result.flatTravel = Mathf.Max(result.flatTravel, Vector3.Distance(stoneSamplePosition, body.position));
                result.maximumFlatSpeed = Mathf.Max(result.maximumFlatSpeed, body.linearVelocity.magnitude);
                result.maximumFlatSpin = Mathf.Max(result.maximumFlatSpin, body.angularVelocity.magnitude);
                float underside = body.position.y + restingStone.MinimumSupport(Vector3.up, body.rotation);
                result.maximumSupportError = Mathf.Max(result.maximumSupportError,
                    Mathf.Abs(underside - (restPlatform.transform.position.y + 0.2f)));
            }
            else if (stoneSamplePhase == StoneSamplePhase.Slope)
            {
                result.slopeSamples++; result.slopePhysicsSeconds = elapsed; result.slopeEnd = body.position;
                result.slopeTravel = Vector3.Distance(result.slopeStart, body.position);
                result.slopeHeightDrop = result.slopeStart.y - body.position.y;
                result.slopeSpeed = body.linearVelocity.magnitude;
            }
            else result.impactSpeed = Mathf.Max(result.impactSpeed, body.linearVelocity.magnitude);
            if (elapsed + 0.0001f >= stoneSampleDuration) stoneSamplePhase = StoneSamplePhase.None;
        }

        private void PutStoneOnPlatform(Rigidbody body, Quaternion rotation)
        {
            restPlatform.transform.rotation = rotation;
            Vector3 normal = rotation * Vector3.up;
            body.rotation = rotation;
            body.position = restPlatform.transform.position + normal * (0.2f - restingStone.MinimumSupport(normal, rotation) + 0.006f);
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms(); body.WakeUp();
        }

        private void RestoreStoneWitness()
        {
            stoneSamplePhase = StoneSamplePhase.None;
            if (stoneContacts != null) { stoneContacts.enabled = false; Destroy(stoneContacts); stoneContacts = null; }
            if (restingStone != null)
            {
                Rigidbody body = restingStone.Body;
                body.position = stonePosition + new Vector3((float)(stoneOriginX - world.OriginX), 0, (float)(stoneOriginZ - world.OriginZ));
                body.rotation = stoneRotation; body.linearVelocity = stoneVelocity; body.angularVelocity = stoneSpin;
                if (stoneSleeping) body.Sleep();
                restingStone = null;
            }
            if (restPlatform != null) Destroy(restPlatform);
            restPlatform = null;
        }

        private void OnImpact(Vector3 point, Vector3 normal)
        {
            impactCount++;
            lastImpact = point;
        }

        private void OnStoneProjectile(BallisticHit hit)
        {
            if (restingStone != null && hit.Collider != null && hit.Collider.GetComponentInParent<CarryableProp>() == restingStone)
                lastStoneProjectile = hit.ProjectileId;
        }

        private void OnShift(Vector3 shift)
        {
            lastShift = shift;
            if (rebaseProbe == null) return;
            var expected = rebaseProbePosition - shift + Vector3.right * (0.5f * (Time.fixedTime - rebaseProbeFixedTime));
            report.rebase.dynamicBodyPositionError = Vector3.Distance(rebaseProbe.position, expected);
            report.rebase.dynamicBodyVelocityError = Vector3.Distance(rebaseProbe.linearVelocity, Vector3.right * 0.5f);
            report.rebase.dynamicBodyPreserved = report.rebase.dynamicBodyPositionError < 0.03f
                && report.rebase.dynamicBodyVelocityError < 0.001f && !rebaseProbe.isKinematic;
        }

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
            ExplorerInput.ClearDiagnosticInput();
            RestoreWorldCallbacks();
            RestoreStoneWitness();
            if (explorer != null) explorer.Impact -= OnImpact;
            if (explorer != null) explorer.BallisticImpact -= OnImpact;
            if (world != null) world.OriginShifted -= OnShift;
            if (explorer != null && explorer.Rifle != null) explorer.Rifle.Projectiles.Hit -= OnStoneProjectile;
            if (contactTarget != null) Destroy(contactTarget);
            if (rebaseProbe != null) Destroy(rebaseProbe.gameObject);
        }

        private void RestoreWorldCallbacks()
        {
            if (!worldCallbacksReplaced || explorer == null) return;
            explorer.TryWorldInteraction = originalWorldInteraction; explorer.WorldInteractionPrompt = originalWorldPrompt;
            worldCallbacksReplaced = false;
        }
    }
}
