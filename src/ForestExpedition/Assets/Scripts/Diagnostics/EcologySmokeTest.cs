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
            public TreeResult fallingTree = new TreeResult();
        }

        private readonly List<WildlifeActor> fish = new List<WildlifeActor>();
        private readonly List<WildlifeActor> deerHerd = new List<WildlifeActor>();
        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private Report report;
        private string outputPath;
        private bool quitAfterwards;
        private bool initialized;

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
            outputPath = Path.GetFullPath(args[option + 1]);
            quitAfterwards = Array.IndexOf(args, "--quit-after-ecology") >= 0;
            initialized = true;
            StartCoroutine(RunGuarded());
        }

        private IEnumerator RunGuarded()
        {
            float started = Time.realtimeSinceStartup;
            bool initialPause = explorer.IsPaused;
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
            explorer.SetPaused(initialPause);
            report.pauseRestored = explorer.IsPaused == initialPause;
            report.elapsedSeconds = Time.realtimeSinceStartup - started;
            report.fishHabitat.passed = report.fishHabitat.samples >= 240 && report.fishHabitat.violations == 0;
            report.deerHabitat.passed = report.deerHabitat.samples >= 100 && report.deerHabitat.violations == 0
                && report.deerHabitat.plantedHoofSamples >= 200 && report.deerHabitat.plantedHoofViolations == 0;
            report.passed = report.population.passed && report.fishHabitat.passed && report.deerHabitat.passed
                && report.deerEscape.passed && report.birdEscape.passed && report.deerRemains.passed
                && report.fallingTree.passed && report.pauseRestored && string.IsNullOrEmpty(report.error);
            Finish();
        }

        private IEnumerator RunChecks()
        {
            float deadline = Time.realtimeSinceStartup + 30;
            while ((!world.IsReady || world.PendingChunks > 0) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!world.IsReady) throw new InvalidOperationException("The ecology scene did not finish streaming within 30 seconds.");

            WildlifeActor[] actors = FindObjectsByType<WildlifeActor>(FindObjectsSortMode.None);
            foreach (WildlifeActor actor in actors)
            {
                if (actor.Life == null || !actor.Life.IsAlive) continue;
                report.population.living++;
                if (actor.Kind == WildlifeKind.Trout) { fish.Add(actor); report.population.fish++; }
                else if (actor.Kind == WildlifeKind.Raven) report.population.birds++;
                else { deerHerd.Add(actor); report.population.deer++; }
            }
            report.population.passed = report.population.fish == 24 && report.population.birds == 7
                && report.population.deer == 4 && report.population.living == 35;

            deadline = Time.realtimeSinceStartup + 0.8f;
            while (Time.realtimeSinceStartup < deadline) { SampleFish(); yield return null; }

            WildlifeActor deer = ChooseDeer(actors, out Vector3 escapeDirection);
            WildlifeActor bird = ChooseBird(actors);
            if (deer == null || bird == null) throw new InvalidOperationException("No living deer and raven were available for the native escape test.");
            report.deerEscape.before = deer.transform.position;
            report.birdEscape.before = bird.transform.position;
            deer.Startle(deer.transform.position - escapeDirection * 3, 10);
            bird.Startle(bird.transform.position - Vector3.forward, 10);
            report.deerEscape.frightened = deer.IsFleeing;
            report.birdEscape.frightened = bird.IsFleeing;
            deadline = Time.realtimeSinceStartup + 1.8f;
            while (Time.realtimeSinceStartup < deadline) { SampleFish(); yield return null; }
            FinishEscape(report.deerEscape, deer, 0.5f);
            FinishEscape(report.birdEscape, bird, 1f);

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

        private WildlifeActor ChooseDeer(WildlifeActor[] actors, out Vector3 direction)
        {
            direction = Vector3.right;
            WildlifeActor fallback = null;
            foreach (WildlifeActor actor in actors)
            {
                if (actor.Kind != WildlifeKind.Deer || !actor.Life.IsAlive) continue;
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
