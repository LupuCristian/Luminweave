using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ForestExpedition.Player;
using ForestExpedition.World;
using UnityEngine;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Opt-in measurements of the existing native wildlife and tree physics.</summary>
    public sealed class EcologySmokeTest : MonoBehaviour
    {
        [Serializable]
        private sealed class PopulationResult
        {
            public bool passed;
            public int fish;
            public int birds;
            public int deer;
            public int rabbits;
            public int living;
        }

        [Serializable]
        private sealed class HabitatResult
        {
            public bool passed;
            public int samples;
            public int violations;
            public float minimumBedClearance = float.MaxValue;
            public float minimumSurfaceClearance = float.MaxValue;
            public Vector3 firstViolation;
        }

        [Serializable]
        private sealed class EscapeResult
        {
            public bool passed;
            public bool frightened;
            public Vector3 before;
            public Vector3 after;
            public float displacement;
        }

        [Serializable]
        private sealed class RabbitResult
        {
            public bool passed, skinned;
            public int clips, groundSamples, groundViolations;
            public float maximumAnimatedPawTravel;
            public float minimumGroundClearance = float.MaxValue, maximumGroundClearance = float.MinValue;
            public EscapeResult escape = new EscapeResult();
        }

        [Serializable]
        private sealed class ScavengingResult
        {
            public bool passed, approachedActualRemains, groundForaging, disturbedDeparture, harvestedExcluded;
            public float departureDistance;
            public Vector3 remainsPosition;
            public List<ScavengingVisitorResult> visitors = new List<ScavengingVisitorResult>();
        }

        [Serializable]
        private sealed class ScavengingVisitorResult
        {
            public int populationSlot, landingFrames, flightContacts, landingRetries, landingFailures;
            public bool selectedCarrion;
            public float minimumDistance = float.MaxValue, minimumLandingDistance = float.MaxValue, groundClearance;
            public Vector3 position, movementTarget, landingPoint;
            public string lastActivity, lastMood, blockingCollider;
            public List<string> transitions = new List<string>();
            [NonSerialized] public int InitialFlightContacts, InitialRetries, InitialFailures;
            [NonSerialized] public WildlifeActivity PreviousActivity;
            [NonSerialized] public WildlifeMood PreviousMood;
        }

        [Serializable]
        private sealed class MovementResult
        {
            public bool passed, lowLogAvoided, blockedGaitStopped, birdCollisionPrevented, saturatedFlightSafe;
            public int lowLogAvoidanceResponses, blockedSamples, birdSweepContacts;
            public float lowLogHeight, logLateralTravel, logDisplacement, maximumLogPenetration;
            public float blockedDisplacement, blockedGaitAdvance, maximumBlockedSpeed, maximumBlockedRunWeight;
            public float birdDisplacement, maximumBirdPenetration;
            public int saturatedObstacleCount, overflowRetries, saturatedStops;
            public float maximumSaturatedPenetration, maximumMovementOnSaturatedFrame;
        }

        [Serializable]
        private sealed class ExplorerSolesResult
        {
            public bool passed;
            public int samples, violations;
            public float minimumClearance = float.MaxValue, maximumClearance = float.MinValue;
        }

        [Serializable]
        private sealed class LookDownResult
        {
            public bool passed;
            public string capture;
            public int standingSamples, walkingSamples, violations;
            public float requestedPitch = 85, minimumMeasuredPitch = float.MaxValue;
            public float minimumClearance = float.MaxValue, maximumClearance = float.MinValue;
            public float maximumLegReachExcess, walkingDistance, maximumSpeed;
            public bool worstReachWhileWalking;
            public float worstRequiredReach, worstAvailableReach, worstPelvisLowering;
            public Vector3 worstHip, worstAnkle;
        }

        [Serializable]
        private sealed class LandHabitatResult
        {
            public bool passed;
            public int samples;
            public int violations;
            public float minimumGroundClearance = float.MaxValue;
            public float maximumGroundClearance = float.MinValue;
            public Vector3 firstViolation;
            public int plantedHoofSamples;
            public int plantedHoofViolations;
            public float maximumPlantedHoofClearance;
            public float minimumPlantedHoofClearance = float.MaxValue;
            public Vector3 firstHoofViolation;
            public string firstHoofActor, firstHoofActivity;
            public WildlifeRig.FootContact firstHoofContact, maximumHoofContact;
        }

        [Serializable]
        private sealed class BodyResult
        {
            public bool passed;
            public bool dead;
            public bool dynamic;
            public bool gravity;
            public int activeCapsules;
            public int activeContactShapes;
            public int dynamicSegments;
            public int anatomicalJoints;
            public float finalSpeed;
            public float finalAngularSpeed;
            public float lastSecondDisplacement;
            public bool controllerDisabled;
            public Vector3 before;
            public Vector3 after;
            public float maximumDisplacement;
            public float maximumRotationDegrees;
        }

        [Serializable]
        private sealed class TreeResult
        {
            public bool passed;
            public bool felled;
            public bool originalColliderDisabled;
            public bool nearAndFarInstancesRetired;
            public bool dynamic;
            public bool gravity;
            public Vector3 root;
            public float playerDistance;
            public float maximumRotationDegrees;
            public float maximumCenterOfMassDrop;
            public Vector3 centerOfMassBeforePhysics;
            public Vector3 bodyPositionBeforePhysics;
            public Vector3 initialCenterOfMass;
            public Vector3 finalCenterOfMass;
            public Vector3 initialBodyPosition;
            public Vector3 finalBodyPosition;
            public Quaternion initialBodyRotation;
            public Quaternion finalBodyRotation;
            public bool hingePresent;
            public Vector3 initialHingeAnchor;
            public Vector3 initialConnectedAnchor;
            public Vector3 finalHingeAnchor;
            public Vector3 finalConnectedAnchor;
            public float maximumHingeAnchorError;
            public string[] contacts;
            public Vector3 finalAngularVelocity;
        }

        private sealed class ContactProbe : MonoBehaviour
        {
            public readonly HashSet<string> Contacts = new HashSet<string>();

            private void OnCollisionEnter(Collision collision)
            {
                Contacts.Add(collision.gameObject.name + " at " + collision.transform.position.ToString("F2"));
            }
        }

        [Serializable]
        private sealed class Report
        {
            public bool passed;
            public string utc;
            public string unityVersion;
            public string error;
            public float elapsedSeconds;
            public bool pauseRestored;
            public PopulationResult population = new PopulationResult();
            public HabitatResult fishHabitat = new HabitatResult();
            public LandHabitatResult deerHabitat = new LandHabitatResult();
            public EscapeResult deerEscape = new EscapeResult();
            public EscapeResult birdEscape = new EscapeResult();
            public BodyResult deerRemains = new BodyResult();
            public RabbitResult rabbits = new RabbitResult();
            public ScavengingResult scavenging = new ScavengingResult();
            public MovementResult movement = new MovementResult();
            public ExplorerSolesResult explorerSoles = new ExplorerSolesResult();
            public LookDownResult lookDownSoles = new LookDownResult();
            public LookDownResult rifleLookDownSoles = new LookDownResult();
            public TreeResult fallingTree = new TreeResult();
        }

        private readonly List<WildlifeActor> fish = new List<WildlifeActor>();
        private readonly List<WildlifeActor> deerHerd = new List<WildlifeActor>();
        private readonly List<WildlifeActor> rabbits = new List<WildlifeActor>();
        private ExplorerBody explorerBody;
        private Camera view;
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private Report report;
        private string outputPath;
        private bool quitAfterwards;
        private bool initialized;
        private GameObject movementFixture;
        private WildlifeActor guidedAnimal;
        private IEnumerator movementWitness;

        public static bool IsRequested => Array.IndexOf(Environment.GetCommandLineArgs(), "--ecology-report") >= 0;

        public void Initialize(ForestWorld forest, FirstPersonExplorer player, Camera camera)
        {
            string[] args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "--ecology-report");
            if (option < 0) return;
            if (initialized) throw new InvalidOperationException("The ecology test is already running.");
            if (option + 1 >= args.Length || args[option + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("--ecology-report requires an output JSON path.");
            if (forest == null || player == null || camera == null) throw new ArgumentNullException("Ecology test dependencies");
            world = forest;
            explorer = player;
            view = camera;
            explorerBody = player.GetComponent<ExplorerBody>();
            outputPath = Path.GetFullPath(args[option + 1]);
            quitAfterwards = Array.IndexOf(args, "--quit-after-ecology") >= 0;
            initialized = true;
            StartCoroutine(RunGuarded());
        }

        private IEnumerator RunGuarded()
        {
            float started = Time.realtimeSinceStartup;
            bool initialPause = explorer.IsPaused;
            bool initialRifleSelected = explorer.RifleSelected;
            Vector3 initialPosition = explorer.transform.position;
            double initialX = initialPosition.x + world.OriginX, initialZ = initialPosition.z + world.OriginZ;
            float initialHeading = explorer.transform.eulerAngles.y;
            float initialPitch = Mathf.DeltaAngle(0, view.transform.localEulerAngles.x);
            report = new Report { utc = DateTime.UtcNow.ToString("O"), unityVersion = Application.unityVersion };
            explorer.SetPaused(true);
            IEnumerator checks = RunChecks();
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
            (movementWitness as IDisposable)?.Dispose(); movementWitness = null;
            CleanupMovementWitness();
            ExplorerInput.ClearDiagnosticInput();
            explorer.SetPaused(true);
            explorer.SelectWeapon(initialRifleSelected);
            Vector3 restore = new Vector3((float)(initialX - world.OriginX), initialPosition.y, (float)(initialZ - world.OriginZ));
            world.EnsureAt(restore); explorer.Teleport(restore); explorer.SetViewAngles(initialHeading, initialPitch);
            explorer.SetPaused(initialPause);
            report.pauseRestored = explorer.IsPaused == initialPause;
            report.elapsedSeconds = Time.realtimeSinceStartup - started;
            report.fishHabitat.passed = report.fishHabitat.samples >= 240 && report.fishHabitat.violations == 0;
            report.deerHabitat.passed = report.deerHabitat.samples >= 100 && report.deerHabitat.violations == 0
                && report.deerHabitat.plantedHoofSamples >= 200 && report.deerHabitat.plantedHoofViolations == 0;
            report.passed = report.population.passed && report.fishHabitat.passed && report.deerHabitat.passed
                && report.deerEscape.passed && report.birdEscape.passed && report.deerRemains.passed
                && report.fallingTree.passed && report.rabbits.passed && report.scavenging.passed
                && report.explorerSoles.passed && report.lookDownSoles.passed && report.rifleLookDownSoles.passed
                && explorer.RifleSelected == initialRifleSelected && report.movement.passed
                && report.pauseRestored && string.IsNullOrEmpty(report.error);
            Finish();
        }

        private IEnumerator RunChecks()
        {
            float deadline = Time.realtimeSinceStartup + 30;
            while ((!world.IsReady || world.PendingChunks > 0) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!world.IsReady) throw new InvalidOperationException("The ecology scene did not finish streaming within 30 seconds.");

            // Let the real player capsule settle before measuring the sole pose.
            // A paused launch has never run CharacterController.Move and has no
            // grounded state yet; that is not evidence of planted feet.
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            explorer.SetPaused(false);
            deadline = Time.realtimeSinceStartup + 1.2f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            explorer.SetPaused(true);

            WildlifeActor[] actors = FindObjectsByType<WildlifeActor>(FindObjectsSortMode.None);
            foreach (WildlifeActor actor in actors)
            {
                if (actor.Life == null || !actor.Life.IsAlive) continue;
                report.population.living++;
                if (actor.Kind == WildlifeKind.Trout) { fish.Add(actor); report.population.fish++; }
                else if (actor.Kind == WildlifeKind.Raven) report.population.birds++;
                else if (actor.Kind == WildlifeKind.Rabbit) { rabbits.Add(actor); report.population.rabbits++; }
                else { deerHerd.Add(actor); report.population.deer++; }
            }
            report.population.passed = report.population.fish == 24 && report.population.birds == 7
                && report.population.deer == 4 && report.population.rabbits == 4 && report.population.living == 39;

            deadline = Time.realtimeSinceStartup + 0.8f;
            while (Time.realtimeSinceStartup < deadline) { SampleFish(); yield return null; }

            WildlifeActor deer = ChooseDeer(actors, out Vector3 escapeDirection);
            WildlifeActor bird = ChooseBird(actors);
            WildlifeActor rabbit = ChooseDeer(actors, out Vector3 rabbitEscape, WildlifeKind.Rabbit);
            if (deer == null || bird == null) throw new InvalidOperationException("No living deer and raven were available for the native escape test.");
            if (rabbit == null) throw new InvalidOperationException("No living rabbit was available for the native escape test.");
            report.rabbits.skinned = rabbit.GetComponentInChildren<SkinnedMeshRenderer>() != null;
            Animation rabbitAnimation = rabbit.GetComponentInChildren<Animation>();
            report.rabbits.clips = rabbitAnimation != null ? rabbitAnimation.GetClipCount() : 0;
            Transform paw = null;
            foreach (Transform bone in rabbit.GetComponentsInChildren<Transform>())
                if (bone.name == "FrontPaw_R") { paw = bone; break; }
            Vector3 initialPaw = paw == null ? Vector3.zero : rabbit.transform.InverseTransformPoint(paw.position);
            report.rabbits.escape.before = rabbit.transform.position;
            rabbit.Startle(rabbit.transform.position - rabbitEscape * 2, 10);
            report.rabbits.escape.frightened = rabbit.IsFleeing;
            report.deerEscape.before = deer.transform.position;
            report.birdEscape.before = bird.transform.position;
            deer.Startle(deer.transform.position - escapeDirection * 3, 10);
            bird.Startle(bird.transform.position - Vector3.forward, 10);
            report.deerEscape.frightened = deer.IsFleeing;
            report.birdEscape.frightened = bird.IsFleeing;
            deadline = Time.realtimeSinceStartup + 1.8f;
            while (Time.realtimeSinceStartup < deadline)
            {
                SampleFish();
                if (paw != null) report.rabbits.maximumAnimatedPawTravel = Mathf.Max(report.rabbits.maximumAnimatedPawTravel,
                    Vector3.Distance(initialPaw, rabbit.transform.InverseTransformPoint(paw.position)));
                yield return null;
            }
            FinishEscape(report.deerEscape, deer, 0.5f);
            FinishEscape(report.birdEscape, bird, 1f);
            FinishEscape(report.rabbits.escape, rabbit, 0.5f);

            // Damage the actual fleeing animal through the same living-entity contract
            // used by the player's weapons. Its existing actor must produce the remains.
            report.deerRemains.before = deer.transform.position;
            Quaternion initialDeerRotation = deer.transform.rotation;
            deer.Life.ApplyDamage(deer.Life.MaxHealth + 1, deer.transform.position + Vector3.up,
                Vector3.right + Vector3.forward * 0.2f);
            Rigidbody deerBody = deer.GetComponent<Rigidbody>();
            if (deerBody == null) throw new InvalidOperationException("A lethally damaged deer did not create a native Rigidbody.");

            TreeResponse tree = ChooseTree();
            if (tree == null) throw new InvalidOperationException("No living generated tree was found at a safe distance from the player.");
            Collider standingCollider = tree.GetComponent<Collider>();
            LivingEntity treeLife = tree.GetComponent<LivingEntity>();
            report.fallingTree.root = tree.transform.position;
            report.fallingTree.playerDistance = Vector3.Distance(tree.transform.position, explorer.transform.position);
            Vector3 fallDirection = Vector3.ProjectOnPlane(tree.transform.position - explorer.transform.position, Vector3.up).normalized;
            treeLife.ApplyDamage(treeLife.MaxHealth + 1, tree.transform.position + Vector3.up, fallDirection);
            Rigidbody treeBody = tree.FallingBody;
            if (treeBody == null) throw new InvalidOperationException("A lethally damaged generated tree did not create its falling trunk.");
            ContactProbe contacts = treeBody.gameObject.AddComponent<ContactProbe>();
            report.fallingTree.centerOfMassBeforePhysics = treeBody.worldCenterOfMass;
            report.fallingTree.bodyPositionBeforePhysics = treeBody.position;
            Joint treeHinge = treeBody.GetComponent<Joint>();
            report.fallingTree.hingePresent = treeHinge != null;

            // Adding a Rigidbody and assigning its centre of mass in the same frame
            // can leave native world-space getters at their pre-simulation pose.
            // Establish the baseline after the engine has simulated a fixed step;
            // retain the original getter values so the report exposes that difference.
            float beforePhysicsTime = Time.fixedTime;
            Physics.SyncTransforms();
            do { SampleFish(); yield return new WaitForFixedUpdate(); }
            while (Time.fixedTime <= beforePhysicsTime);
            yield return null;
            Quaternion initialTreeRotation = treeBody.rotation;
            float initialTreeCenter = treeBody.worldCenterOfMass.y;
            report.fallingTree.initialCenterOfMass = treeBody.worldCenterOfMass;
            report.fallingTree.initialBodyPosition = treeBody.position;
            report.fallingTree.initialBodyRotation = treeBody.rotation;
            if (treeHinge != null)
            {
                report.fallingTree.initialHingeAnchor = BodyPoint(treeBody, treeHinge.anchor);
                report.fallingTree.initialConnectedAnchor = ConnectedAnchor(treeHinge);
            }

            deadline = Time.realtimeSinceStartup + 6f;
            Vector3 settledStart = deerBody.position;
            bool settlingMeasured = false;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (!settlingMeasured && Time.realtimeSinceStartup > deadline - 1f)
                {
                    settledStart = deerBody.position;
                    settlingMeasured = true;
                }
                SampleFish();
                report.deerRemains.maximumDisplacement = Mathf.Max(report.deerRemains.maximumDisplacement,
                    Vector3.Distance(report.deerRemains.before, deerBody.position));
                report.deerRemains.maximumRotationDegrees = Mathf.Max(report.deerRemains.maximumRotationDegrees,
                    Quaternion.Angle(initialDeerRotation, deerBody.rotation));
                report.fallingTree.maximumRotationDegrees = Mathf.Max(report.fallingTree.maximumRotationDegrees,
                    Quaternion.Angle(initialTreeRotation, treeBody.rotation));
                report.fallingTree.maximumCenterOfMassDrop = Mathf.Max(report.fallingTree.maximumCenterOfMassDrop,
                    initialTreeCenter - treeBody.worldCenterOfMass.y);
                if (treeHinge != null)
                    report.fallingTree.maximumHingeAnchorError = Mathf.Max(report.fallingTree.maximumHingeAnchorError,
                        Vector3.Distance(BodyPoint(treeBody, treeHinge.anchor), ConnectedAnchor(treeHinge)));
                yield return null;
            }

            BodyResult corpse = report.deerRemains;
            corpse.dead = !deer.Life.IsAlive;
            corpse.dynamic = !deerBody.isKinematic;
            corpse.gravity = deerBody.useGravity;
            corpse.after = deerBody.position;
            CharacterController controller = deer.GetComponent<CharacterController>();
            corpse.controllerDisabled = controller != null && !controller.enabled;
            foreach (CapsuleCollider capsule in deer.GetComponents<CapsuleCollider>())
                if (capsule.enabled) corpse.activeCapsules++;
            foreach (Collider contact in deer.GetComponentsInChildren<Collider>())
                if (contact.enabled && !(contact is CharacterController)) corpse.activeContactShapes++;
            foreach (Rigidbody segment in deer.GetComponentsInChildren<Rigidbody>())
                if (!segment.isKinematic && segment.useGravity) corpse.dynamicSegments++;
            corpse.anatomicalJoints = deer.GetComponentsInChildren<ConfigurableJoint>().Length;
            corpse.finalSpeed = deerBody.linearVelocity.magnitude;
            corpse.finalAngularSpeed = deerBody.angularVelocity.magnitude;
            corpse.lastSecondDisplacement = Vector3.Distance(settledStart, deerBody.position);
            corpse.passed = corpse.dead && corpse.dynamic && corpse.gravity && corpse.controllerDisabled
                && corpse.activeCapsules == 1 && corpse.activeContactShapes >= 10 && corpse.dynamicSegments >= 9
                && corpse.anatomicalJoints >= 8 && corpse.maximumDisplacement > 0.15f && corpse.maximumRotationDegrees > 3
                && corpse.maximumDisplacement < 10 && corpse.finalSpeed < 0.65f && corpse.lastSecondDisplacement < 0.75f;

            TreeResult fall = report.fallingTree;
            fall.felled = tree.IsFelled && !treeLife.IsAlive;
            fall.originalColliderDisabled = standingCollider != null && !standingCollider.enabled;
            fall.nearAndFarInstancesRetired = tree.StandingInstancesRetired;
            fall.dynamic = !treeBody.isKinematic;
            fall.gravity = treeBody.useGravity;
            fall.finalCenterOfMass = treeBody.worldCenterOfMass;
            fall.finalBodyPosition = treeBody.position;
            fall.finalBodyRotation = treeBody.rotation;
            fall.finalAngularVelocity = treeBody.angularVelocity;
            fall.contacts = new List<string>(contacts.Contacts).ToArray();
            if (treeHinge != null)
            {
                fall.finalHingeAnchor = BodyPoint(treeBody, treeHinge.anchor);
                fall.finalConnectedAnchor = ConnectedAnchor(treeHinge);
            }
            fall.passed = fall.felled && fall.originalColliderDisabled && fall.nearAndFarInstancesRetired
                && fall.dynamic && fall.gravity && fall.hingePresent
                && fall.maximumRotationDegrees > 20 && fall.maximumCenterOfMassDrop > 0.15f
                && fall.initialCenterOfMass.y - fall.finalCenterOfMass.y > 0.15f
                && fall.maximumHingeAnchorError < 0.05f;

            // Observe a real carrion visit through production perception and flight.
            // No animal is spawned, teleported, or forced into the foraging state.
            WildlifeActor visitor = null;
            var visits = new Dictionary<WildlifeActor, ScavengingVisitorResult>();
            foreach (WildlifeActor actor in actors)
            {
                if (actor.Kind != WildlifeKind.Raven) continue;
                var visit = new ScavengingVisitorResult { populationSlot = actor.PopulationSlot,
                    InitialFlightContacts = actor.FlightContactCount, InitialRetries = actor.ScavengingLandingRetries,
                    InitialFailures = actor.ScavengingLandingFailures };
                visits.Add(actor, visit); report.scavenging.visitors.Add(visit);
            }
            report.scavenging.remainsPosition = deer.transform.position;
            deadline = Time.realtimeSinceStartup + 45;
            while (Time.realtimeSinceStartup < deadline && visitor == null)
            {
                foreach (WildlifeActor actor in actors)
                {
                    if (visits.TryGetValue(actor, out ScavengingVisitorResult visit)) SampleCarrionVisit(actor, deer, visit);
                    if (actor.ScavengingTarget != deer) continue;
                    report.scavenging.approachedActualRemains = true;
                    if (actor.Activity == WildlifeActivity.Foraging) { visitor = actor; break; }
                }
                SampleFish(); yield return null;
            }
            if (visitor != null)
            {
                report.scavenging.groundForaging = visitor.transform.position.y - world.HeightAt(visitor.transform.position) < 0.35f;
                Vector3 perchedPosition = visitor.transform.position;
                visitor.Startle(perchedPosition - Vector3.forward, 10);
                deadline = Time.realtimeSinceStartup + 1.4f;
                while (Time.realtimeSinceStartup < deadline) { SampleFish(); yield return null; }
                report.scavenging.departureDistance = Vector3.Distance(perchedPosition, visitor.transform.position);
                report.scavenging.disturbedDeparture = visitor.IsFleeing && visitor.ScavengingTarget == null
                    && report.scavenging.departureDistance > 0.5f;
            }
            deer.MarkHarvested();
            deadline = Time.realtimeSinceStartup + 0.5f;
            while (Time.realtimeSinceStartup < deadline) { SampleFish(); yield return null; }
            bool excluded = true;
            foreach (WildlifeActor actor in actors) if (actor.ScavengingTarget == deer) excluded = false;
            WildlifePopulation population = FindFirstObjectByType<WildlifePopulation>();
            if (population != null && population.TryFindCarrion(bird, 100, out WildlifeActor candidate) && candidate == deer) excluded = false;
            report.scavenging.harvestedExcluded = deer.IsHarvested && excluded;
            report.scavenging.passed = report.scavenging.approachedActualRemains && report.scavenging.groundForaging
                && report.scavenging.disturbedDeparture && report.scavenging.harvestedExcluded;
            report.rabbits.passed = report.rabbits.skinned && report.rabbits.clips >= 5 && report.rabbits.escape.passed
                && report.rabbits.maximumAnimatedPawTravel > 0.025f && report.rabbits.groundSamples >= 100 && report.rabbits.groundViolations == 0;
            report.explorerSoles.passed = report.explorerSoles.samples >= 100 && report.explorerSoles.violations == 0;
            foreach (bool rifleSelected in new[] { false, true })
            {
                IEnumerator lookDown = CheckLookDown(rifleSelected);
                while (lookDown.MoveNext()) yield return lookDown.Current;
            }
            movementWitness = CheckAnimalMovement(actors);
            while (movementWitness.MoveNext()) yield return movementWitness.Current;
            (movementWitness as IDisposable)?.Dispose(); movementWitness = null;
        }

        private void SampleCarrionVisit(WildlifeActor actor, WildlifeActor deer, ScavengingVisitorResult visit)
        {
            visit.selectedCarrion |= actor.ScavengingTarget == deer;
            visit.position = actor.transform.position;
            visit.movementTarget = actor.MovementTarget;
            visit.landingPoint = actor.ScavengingLandingPoint;
            visit.groundClearance = actor.transform.position.y - world.HeightAt(actor.transform.position);
            visit.minimumDistance = Mathf.Min(visit.minimumDistance, Vector3.Distance(actor.transform.position, deer.transform.position));
            if (actor.ScavengingTarget == deer)
            {
                visit.minimumLandingDistance = Mathf.Min(visit.minimumLandingDistance,
                    Vector3.Distance(actor.transform.position, actor.ScavengingLandingPoint));
                if (actor.Activity == WildlifeActivity.Landing) visit.landingFrames++;
            }
            visit.flightContacts = actor.FlightContactCount - visit.InitialFlightContacts;
            visit.landingRetries = actor.ScavengingLandingRetries - visit.InitialRetries;
            visit.landingFailures = actor.ScavengingLandingFailures - visit.InitialFailures;
            if (actor.LastFlightObstacle != null) visit.blockingCollider = actor.LastFlightObstacle.name;
            if (visit.lastActivity == null || visit.PreviousActivity != actor.Activity || visit.PreviousMood != actor.Mood)
            {
                visit.lastActivity = actor.Activity.ToString(); visit.lastMood = actor.Mood.ToString();
                visit.PreviousActivity = actor.Activity; visit.PreviousMood = actor.Mood;
                if (visit.transitions.Count < 24)
                    visit.transitions.Add(Time.time.ToString("F2") + " " + visit.lastActivity + "/" + visit.lastMood);
            }
        }

        private IEnumerator CheckAnimalMovement(WildlifeActor[] actors)
        {
            WildlifeActor rabbit = ChooseLowLogActor(actors, out Vector3 forward);
            if (rabbit == null) throw new InvalidOperationException("Missing living rabbit for physical obstacle witness.");
            guidedAnimal = rabbit;
            movementFixture = new GameObject("Native wildlife movement witnesses");
            try
            {
                // The existing actor stays in its habitat. Only its intended destination is
                // controlled; its normal steering, CharacterController and skeletal animation run.
                Vector3 origin = rabbit.transform.position;
                forward.y = 0; forward.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, forward);
                Quaternion rotation = Quaternion.LookRotation(forward);
                Vector3 logPoint = origin + forward * 0.7f;
                logPoint.y = world.HeightAt(logPoint);
                report.movement.lowLogHeight = 0.24f;
                BoxCollider log = MovementBox("Low log witness", logPoint + Vector3.up * 0.10f,
                    rotation, new Vector3(1.8f, 0.24f, 0.22f));
                Physics.SyncTransforms();
                int responses = rabbit.ObstacleAvoidanceCount;
                rabbit.SetDiagnosticDestination(origin + forward * 3.5f);
                float deadline = Time.realtimeSinceStartup + 3;
                Collider rabbitShape = rabbit.GetComponent<CharacterController>();
                bool sawLog = false;
                while (Time.realtimeSinceStartup < deadline)
                {
                    sawLog |= rabbit.LastAvoidedObstacle == log;
                    report.movement.logLateralTravel = Mathf.Max(report.movement.logLateralTravel,
                        Mathf.Abs(Vector3.Dot(rabbit.transform.position - origin, side)));
                    report.movement.maximumLogPenetration = Mathf.Max(report.movement.maximumLogPenetration,
                        Penetration(rabbitShape, log));
                    yield return null;
                }
                report.movement.lowLogAvoidanceResponses = rabbit.ObstacleAvoidanceCount - responses;
                report.movement.logDisplacement = Vector3.Distance(origin, rabbit.transform.position);
                report.movement.lowLogAvoided = sawLog && report.movement.lowLogAvoidanceResponses > 0
                    && report.movement.logLateralTravel > 0.15f && report.movement.logDisplacement > 0.25f
                    && report.movement.maximumLogPenetration < 0.035f;
                log.enabled = false;

                // A tight physical enclosure prevents translation while intent remains outside.
                // Verify the actual authored run clip fades out, not merely an internal AI flag.
                origin = rabbit.transform.position;
                const float half = 0.115f, thickness = 0.10f;
                MovementBox("Blocked movement left", origin + Vector3.left * (half + thickness * 0.5f) + Vector3.up * 0.25f,
                    Quaternion.identity, new Vector3(thickness, 1, 0.6f));
                MovementBox("Blocked movement right", origin + Vector3.right * (half + thickness * 0.5f) + Vector3.up * 0.25f,
                    Quaternion.identity, new Vector3(thickness, 1, 0.6f));
                MovementBox("Blocked movement front", origin + Vector3.forward * (half + thickness * 0.5f) + Vector3.up * 0.25f,
                    Quaternion.identity, new Vector3(0.6f, 1, thickness));
                MovementBox("Blocked movement back", origin + Vector3.back * (half + thickness * 0.5f) + Vector3.up * 0.25f,
                    Quaternion.identity, new Vector3(0.6f, 1, thickness));
                Physics.SyncTransforms();
                rabbit.SetDiagnosticDestination(origin + Vector3.forward * 3);
                Animation animation = rabbit.GetComponentInChildren<Animation>();
                AnimationState run = null;
                if (animation != null)
                    foreach (AnimationState state in animation) if (state.name.Contains("RabbitRun")) run = state;
                deadline = Time.realtimeSinceStartup + 0.8f;
                while (Time.realtimeSinceStartup < deadline) yield return null;
                Vector3 blockedStart = rabbit.transform.position;
                float initialGait = rabbit.GaitCycle;
                deadline = Time.realtimeSinceStartup + 0.8f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    report.movement.blockedSamples++;
                    report.movement.maximumBlockedSpeed = Mathf.Max(report.movement.maximumBlockedSpeed, rabbit.AchievedSpeed);
                    report.movement.maximumBlockedRunWeight = Mathf.Max(report.movement.maximumBlockedRunWeight,
                        run != null && run.enabled ? run.weight : 0);
                    yield return null;
                }
                report.movement.blockedDisplacement = Vector3.Distance(blockedStart, rabbit.transform.position);
                report.movement.blockedGaitAdvance = rabbit.GaitCycle - initialGait;
                report.movement.blockedGaitStopped = run != null && report.movement.blockedSamples >= 20
                    && report.movement.blockedDisplacement < 0.05f && report.movement.blockedGaitAdvance < 0.06f
                    && report.movement.maximumBlockedSpeed < 0.10f && report.movement.maximumBlockedRunWeight < 0.15f;
                rabbit.ClearDiagnosticDestination(); guidedAnimal = null;
                foreach (Collider fixture in movementFixture.GetComponentsInChildren<Collider>()) fixture.enabled = false;

                WildlifeActor bird = ChooseBird(actors);
                if (bird == null) throw new InvalidOperationException("Missing living bird for swept flight witness.");
                guidedAnimal = bird;
                origin = bird.transform.position;
                forward = bird.transform.forward; forward.y = 0;
                if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
                forward.Normalize();
                BoxCollider wall = MovementBox("Bird flight obstacle", origin + forward * 1.2f,
                    Quaternion.LookRotation(forward), new Vector3(3, 4, 0.12f));
                Physics.SyncTransforms();
                int contacts = bird.FlightContactCount;
                bird.SetDiagnosticDestination(origin + forward * 6);
                Collider birdShape = bird.GetComponent<CapsuleCollider>();
                deadline = Time.realtimeSinceStartup + 2.5f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    report.movement.maximumBirdPenetration = Mathf.Max(report.movement.maximumBirdPenetration,
                        Penetration(birdShape, wall));
                    yield return null;
                }
                report.movement.birdSweepContacts = bird.FlightContactCount - contacts;
                report.movement.birdDisplacement = Vector3.Distance(origin, bird.transform.position);
                report.movement.birdCollisionPrevented = report.movement.birdSweepContacts > 0
                    && report.movement.maximumBirdPenetration < 0.025f && report.movement.birdDisplacement > 0.5f;

                wall.enabled = false;
                origin = bird.transform.position; forward = bird.transform.forward.normalized;
                var barriers = new BoxCollider[80];
                float nose = ((CapsuleCollider)birdShape).height * 0.5f + 0.015f;
                for (int i = 0; i < barriers.Length; i++)
                    barriers[i] = MovementBox("Saturated flight layer " + i,
                        origin + forward * (nose + 0.003f + i * 0.0003f),
                        Quaternion.LookRotation(forward), new Vector3(3, 3, 0.0002f));
                // Distinct parallel layers start beyond the actual body, not overlapping it.
                // The ordinary flight step crosses the whole stack's sweep interval.
                Physics.SyncTransforms();
                int retries = bird.ObstacleQueryRetries, stops = bird.SaturatedFlightStops, previousStops = stops;
                Vector3 previousPosition = origin;
                report.movement.saturatedObstacleCount = barriers.Length;
                bird.SetDiagnosticDestination(origin + forward * 6);
                deadline = Time.realtimeSinceStartup + 0.35f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    if (bird.SaturatedFlightStops > previousStops)
                        report.movement.maximumMovementOnSaturatedFrame = Mathf.Max(report.movement.maximumMovementOnSaturatedFrame,
                            Vector3.Distance(previousPosition, bird.transform.position));
                    foreach (BoxCollider barrier in barriers)
                        report.movement.maximumSaturatedPenetration = Mathf.Max(report.movement.maximumSaturatedPenetration,
                            Penetration(birdShape, barrier));
                    previousStops = bird.SaturatedFlightStops; previousPosition = bird.transform.position;
                }
                report.movement.overflowRetries = bird.ObstacleQueryRetries - retries;
                report.movement.saturatedStops = bird.SaturatedFlightStops - stops;
                report.movement.saturatedFlightSafe = report.movement.overflowRetries > 0 && report.movement.saturatedStops > 0
                    && report.movement.maximumMovementOnSaturatedFrame < 0.002f
                    && report.movement.maximumSaturatedPenetration < 0.005f;
                report.movement.passed = report.movement.lowLogAvoided && report.movement.blockedGaitStopped
                    && report.movement.birdCollisionPrevented && report.movement.saturatedFlightSafe;
            }
            finally { CleanupMovementWitness(); }
        }

        private BoxCollider MovementBox(string name, Vector3 position, Quaternion rotation, Vector3 size)
        {
            var node = new GameObject(name); node.transform.SetParent(movementFixture.transform, false);
            node.transform.SetPositionAndRotation(position, rotation);
            var collider = node.AddComponent<BoxCollider>(); collider.size = size;
            return collider;
        }

        private WildlifeActor ChooseLowLogActor(WildlifeActor[] actors, out Vector3 heading)
        {
            WildlifeActor chosen = null; heading = Vector3.forward; float best = float.MaxValue;
            foreach (WildlifeActor actor in actors)
            {
                if (actor.Kind != WildlifeKind.Rabbit || !actor.Life.IsAlive) continue;
                for (int i = 0; i < 16; i++)
                {
                    Vector3 direction = Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward;
                    Vector3 point = actor.transform.position + direction * 0.7f;
                    float height = world.HeightAt(point);
                    if (height < WorldSampler.WaterLevel + 0.4f) continue;
                    float difference = Mathf.Abs(height - world.HeightAt(actor.transform.position));
                    if (difference >= best || difference > 0.08f) continue;
                    best = difference; chosen = actor; heading = direction;
                }
            }
            return chosen;
        }

        private static float Penetration(Collider actor, Collider obstacle)
        {
            return Physics.ComputePenetration(actor, actor.transform.position, actor.transform.rotation,
                obstacle, obstacle.transform.position, obstacle.transform.rotation, out _, out float depth) ? depth : 0;
        }

        private void CleanupMovementWitness()
        {
            if (guidedAnimal != null) guidedAnimal.ClearDiagnosticDestination();
            guidedAnimal = null;
            if (movementFixture != null)
            {
                foreach (Collider fixture in movementFixture.GetComponentsInChildren<Collider>()) fixture.enabled = false;
                Destroy(movementFixture); movementFixture = null;
            }
        }

        private void OnDestroy()
        {
            (movementWitness as IDisposable)?.Dispose(); movementWitness = null;
            CleanupMovementWitness();
        }

        private IEnumerator CheckLookDown(bool rifleSelected)
        {
            LookDownResult result = rifleSelected ? report.rifleLookDownSoles : report.lookDownSoles;
            if (explorerBody == null) throw new InvalidOperationException("Missing actual explorer body for look-down contact check.");
            if (!TryLookDownLane(out Vector3 start, out float heading))
                throw new InvalidOperationException("No clear, nearly level dry walking lane was available for the look-down check.");
            world.EnsureAt(start); explorer.Teleport(start + Vector3.up * 0.12f);
            explorer.SelectWeapon(rifleSelected);
            explorer.SetViewAngles(heading, result.requestedPitch);
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false); explorer.SetPaused(false);
            float deadline = Time.realtimeSinceStartup + 0.8f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            deadline = Time.realtimeSinceStartup + 0.7f;
            while (Time.realtimeSinceStartup < deadline) { SampleLookDown(result, false); yield return null; }
            yield return new WaitForEndOfFrame();
            result.capture = Path.Combine(Path.GetDirectoryName(outputPath),
                Path.GetFileNameWithoutExtension(outputPath) + (rifleSelected ? "-rifle-look-down.png" : "-look-down.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            ScreenCapture.CaptureScreenshot(result.capture);
            Vector3 before = explorer.transform.position;
            ExplorerInput.SetDiagnosticInput(Vector2.up, Vector2.zero, false, false, false);
            deadline = Time.realtimeSinceStartup + 2.3f;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (explorer.WorldSpeed > 0.8f) SampleLookDown(result, true);
                yield return null;
            }
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            Vector3 travelled = explorer.transform.position - before; travelled.y = 0;
            result.walkingDistance = travelled.magnitude;
            result.passed = result.standingSamples >= 40 && result.walkingSamples >= 80 && result.violations == 0
                && result.minimumMeasuredPitch >= 83.5f && result.walkingDistance > 3 && result.maximumSpeed > 2;
            explorer.SetPaused(true);
        }

        private bool TryLookDownLane(out Vector3 start, out float heading)
        {
            for (int ring = 1; ring <= 5; ring++)
                for (int sector = 0; sector < 16; sector++)
                {
                    float angle = sector * Mathf.PI / 8;
                    Vector3 candidate = explorer.transform.position + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (ring * 9);
                    for (int orientation = 0; orientation < 8; orientation++)
                    {
                        Vector3 direction = Quaternion.Euler(0, orientation * 45, 0) * Vector3.forward;
                        float minimum = float.MaxValue, maximum = float.MinValue; bool clear = true;
                        for (int step = 0; step <= 6; step++)
                        {
                            Vector3 point = candidate + direction * step; point.y = world.HeightAt(point);
                            minimum = Mathf.Min(minimum, point.y); maximum = Mathf.Max(maximum, point.y);
                            if (point.y < WorldSampler.WaterLevel + 0.4f || maximum - minimum > 0.2f
                                || !Physics.Raycast(point + Vector3.up * 2, Vector3.down, out RaycastHit floor, 3,
                                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || !(floor.collider is TerrainCollider)
                                || Physics.CheckCapsule(point + Vector3.up * 0.36f, point + Vector3.up * 1.4f, 0.3f,
                                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) { clear = false; break; }
                        }
                        if (!clear) continue;
                        candidate.y = world.HeightAt(candidate); start = candidate; heading = orientation * 45; return true;
                    }
                }
            start = default; heading = 0; return false;
        }

        private void SampleLookDown(LookDownResult result, bool walking)
        {
            result.minimumMeasuredPitch = Mathf.Min(result.minimumMeasuredPitch, Mathf.DeltaAngle(0, view.transform.localEulerAngles.x));
            result.maximumSpeed = Mathf.Max(result.maximumSpeed, explorer.WorldSpeed);
            for (int foot = 0; foot < 2; foot++)
            {
                if (!explorerBody.TryGetFootContact(foot, out Vector3 sole, out bool planted) || !planted) continue;
                if (walking) result.walkingSamples++; else result.standingSamples++;
                if (!Physics.Raycast(sole + Vector3.up * 0.3f, Vector3.down, out RaycastHit floor, 0.6f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) { result.violations++; continue; }
                float clearance = sole.y - floor.point.y;
                result.minimumClearance = Mathf.Min(result.minimumClearance, clearance);
                result.maximumClearance = Mathf.Max(result.maximumClearance, clearance);
                if (float.IsNaN(clearance) || clearance < -0.025f || clearance > 0.035f) result.violations++;
                if (explorerBody.TryGetLegReach(foot, out float required, out float available, out Vector3 hip, out Vector3 ankle))
                {
                    float excess = Mathf.Max(0, required - available);
                    if (excess >= result.maximumLegReachExcess)
                    {
                        result.worstReachWhileWalking = walking;
                        result.worstRequiredReach = required; result.worstAvailableReach = available;
                        result.worstPelvisLowering = explorerBody.GroundPoseLowering;
                        result.worstHip = hip; result.worstAnkle = ankle;
                    }
                    result.maximumLegReachExcess = Mathf.Max(result.maximumLegReachExcess, excess);
                    if (!float.IsFinite(excess) || excess > 0.02f) result.violations++;
                }
            }
        }

        private static Vector3 BodyPoint(Rigidbody body, Vector3 localPoint)
        {
            return body.position + body.rotation * Vector3.Scale(localPoint, body.transform.lossyScale);
        }

        private static Vector3 ConnectedAnchor(Joint hinge)
        {
            return hinge.connectedBody != null
                ? BodyPoint(hinge.connectedBody, hinge.connectedAnchor)
                : hinge.connectedAnchor;
        }

        private void SampleFish()
        {
            if (explorerBody != null)
                for (int foot = 0; foot < 2; foot++)
                {
                    if (!explorerBody.TryGetFootContact(foot, out Vector3 sole, out bool planted) || !planted) continue;
                    if (!Physics.Raycast(sole + Vector3.up * 0.3f, Vector3.down, out RaycastHit floor, 0.6f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    float clearance = sole.y - floor.point.y;
                    report.explorerSoles.samples++;
                    report.explorerSoles.minimumClearance = Mathf.Min(report.explorerSoles.minimumClearance, clearance);
                    report.explorerSoles.maximumClearance = Mathf.Max(report.explorerSoles.maximumClearance, clearance);
                    if (float.IsNaN(clearance) || clearance < -0.025f || clearance > 0.035f) report.explorerSoles.violations++;
                }
            foreach (WildlifeActor rabbit in rabbits)
            {
                if (!rabbit.Life.IsAlive || rabbit.SpawnRevision == 0) continue;
                float clearance = rabbit.transform.position.y - world.HeightAt(rabbit.transform.position);
                report.rabbits.groundSamples++;
                report.rabbits.minimumGroundClearance = Mathf.Min(report.rabbits.minimumGroundClearance, clearance);
                report.rabbits.maximumGroundClearance = Mathf.Max(report.rabbits.maximumGroundClearance, clearance);
                if (float.IsNaN(clearance) || clearance < -0.12f || clearance > 0.6f) report.rabbits.groundViolations++;
            }
            foreach (WildlifeActor deer in deerHerd)
            {
                if (deer == null || !deer.Life.IsAlive) continue;
                Vector3 position = deer.transform.position;
                float clearance = position.y - world.HeightAt(position);
                LandHabitatResult habitat = report.deerHabitat;
                habitat.samples++;
                habitat.minimumGroundClearance = Mathf.Min(habitat.minimumGroundClearance, clearance);
                habitat.maximumGroundClearance = Mathf.Max(habitat.maximumGroundClearance, clearance);
                for (int foot = 0; foot < 4; foot++)
                {
                    if (!deer.TryGetFootContact(foot, out Vector3 sole, out float contact, out bool planted) || !planted) continue;
                    habitat.plantedHoofSamples++;
                    if (contact > habitat.maximumPlantedHoofClearance)
                    {
                        habitat.maximumPlantedHoofClearance = contact;
                        habitat.maximumHoofContact = deer.GetFootDiagnostics(foot);
                    }
                    habitat.minimumPlantedHoofClearance = Mathf.Min(habitat.minimumPlantedHoofClearance, contact);
                    if (!float.IsNaN(contact) && !float.IsInfinity(contact) && contact >= -0.055f && contact <= 0.09f) continue;
                    if (habitat.plantedHoofViolations == 0)
                    {
                        habitat.firstHoofViolation = sole;
                        habitat.firstHoofActor = deer.name;
                        habitat.firstHoofActivity = deer.Activity.ToString();
                        habitat.firstHoofContact = deer.GetFootDiagnostics(foot);
                    }
                    habitat.plantedHoofViolations++;
                }
                if (!float.IsNaN(clearance) && !float.IsInfinity(clearance) && clearance >= -0.15f && clearance < 2.2f) continue;
                if (habitat.violations == 0) habitat.firstViolation = position;
                habitat.violations++;
            }
            foreach (WildlifeActor animal in fish)
            {
                if (animal == null || !animal.Life.IsAlive) continue;
                Vector3 position = animal.transform.position;
                float bedClearance = position.y - world.HeightAt(position);
                float surfaceClearance = WorldSampler.WaterLevel - position.y;
                HabitatResult habitat = report.fishHabitat;
                habitat.samples++;
                habitat.minimumBedClearance = Mathf.Min(habitat.minimumBedClearance, bedClearance);
                habitat.minimumSurfaceClearance = Mathf.Min(habitat.minimumSurfaceClearance, surfaceClearance);
                if (!float.IsNaN(bedClearance) && !float.IsNaN(surfaceClearance)
                    && bedClearance >= 0.1f && surfaceClearance >= 0.12f) continue;
                if (habitat.violations == 0) habitat.firstViolation = position;
                habitat.violations++;
            }
        }

        private WildlifeActor ChooseDeer(WildlifeActor[] actors, out Vector3 direction, WildlifeKind kind = WildlifeKind.Deer)
        {
            direction = Vector3.right;
            WildlifeActor fallback = null;
            foreach (WildlifeActor actor in actors)
            {
                if (actor.Kind != kind || !actor.Life.IsAlive) continue;
                if (fallback == null) fallback = actor;
                for (int angle = 0; angle < 8; angle++)
                {
                    Vector3 candidate = Quaternion.Euler(0, angle * 45, 0) * Vector3.right;
                    Vector3 destination = actor.transform.position + candidate * 4;
                    if (world.HeightAt(destination) < 1 || world.Sampler.Slope(destination.x + world.OriginX,
                        destination.z + world.OriginZ) > 0.65f) continue;
                    bool blocked = false;
                    foreach (RaycastHit hit in Physics.SphereCastAll(actor.transform.position + Vector3.up * 0.7f,
                        0.3f, candidate, 4, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        if (hit.collider is TerrainCollider || hit.collider.GetComponentInParent<WildlifeActor>() == actor) continue;
                        blocked = true;
                        break;
                    }
                    if (blocked) continue;
                    direction = candidate;
                    return actor;
                }
            }
            return fallback;
        }

        private WildlifeActor ChooseBird(WildlifeActor[] actors)
        {
            WildlifeActor selected = null;
            float lowest = float.MaxValue;
            foreach (WildlifeActor actor in actors)
            {
                if (actor.Kind != WildlifeKind.Raven || !actor.Life.IsAlive) continue;
                float altitude = actor.transform.position.y - world.HeightAt(actor.transform.position);
                if (altitude >= lowest) continue;
                selected = actor;
                lowest = altitude;
            }
            return selected;
        }

        private TreeResponse ChooseTree()
        {
            TreeResponse selected = null;
            float nearest = 65 * 65;
            foreach (TreeResponse tree in FindObjectsByType<TreeResponse>(FindObjectsSortMode.None))
            {
                LivingEntity life = tree.GetComponent<LivingEntity>();
                if (tree.IsFelled || life == null || !life.IsAlive) continue;
                float distance = (tree.transform.position - explorer.transform.position).sqrMagnitude;
                if (distance < 18 * 18 || distance >= nearest) continue;
                selected = tree;
                nearest = distance;
            }
            return selected;
        }

        private static void FinishEscape(EscapeResult result, WildlifeActor animal, float minimum)
        {
            result.after = animal.transform.position;
            result.displacement = Vector3.Distance(result.before, result.after);
            result.passed = result.frightened && animal.IsFleeing && result.displacement > minimum;
        }

        private void Finish()
        {
            try
            {
                string folder = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                File.WriteAllText(outputPath, JsonUtility.ToJson(report, true));
                Debug.Log("FOREST_ECOLOGY completed passed=" + report.passed + " report=" + outputPath);
            }
            catch (Exception exception)
            {
                report.passed = false;
                Debug.LogException(exception);
            }
            if (quitAfterwards) Application.Quit(report.passed ? 0 : 1);
            enabled = false;
        }
    }
}
