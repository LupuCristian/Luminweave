using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ForestExpedition.Player;
using ForestExpedition.Survival;
using ForestExpedition.World;
using UnityEngine;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Compares visible solid surfaces with native collision and lands the real player on a log end.</summary>
    public sealed class SurfaceSmokeTest : MonoBehaviour
    {
        [Serializable]
        private sealed class Report
        {
            public bool passed, logSurfacePassed, treeSurfacePassed, landedOnVisibleEnd, jumpedAndLanded, pauseRestored;
            public bool rootGroundingPassed, frontierRootsChecked, positionRestored;
            public string error;
            public int logSurfaceSamples, treeSurfaceSamples, missedSurfaces;
            public float maximumSurfaceError, initialEndClearance, finalEndClearance, maximumJumpRise;
            public int rootedTrees, youngRootedTrees, matureRootedTrees, shoreRootedTrees, rootContactSamples, missingRootGround, floatingRootSamples;
            public float maximumRootClearance, maximumRootBurial, maximumRootedSlope;
            public string mostExposedRootModel, deepestRootModel;
            public double mostExposedRootX, mostExposedRootZ, deepestRootX, deepestRootZ;
            public Vector3 logEnd, landedPosition, jumpedLandingPosition;
        }

        private sealed class Part
        {
            public Vector3[] Vertices;
            public int[] Triangles;
            public Matrix4x4 Matrix;
        }

        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private Report report;
        private string output;
        private bool quit;
        private GameObject temporaryCamp;
        private sealed class RootCandidate
        {
            public TreeResponse Tree;
            public float Slope;
            public bool Shore;
        }
        public static bool IsRequested => Array.IndexOf(Environment.GetCommandLineArgs(), "--surface-report") >= 0;

        public void Initialize(ForestWorld forest, FirstPersonExplorer player)
        {
            string[] args = Environment.GetCommandLineArgs(); int option = Array.IndexOf(args, "--surface-report");
            if (option < 0) return;
            if (option + 1 >= args.Length) throw new ArgumentException("--surface-report requires an output path.");
            world = forest; explorer = player; output = Path.GetFullPath(args[option + 1]);
            quit = Array.IndexOf(args, "--quit-after-surface") >= 0;
            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            report = new Report(); bool paused = explorer.IsPaused;
            Vector3 previous = explorer.transform.position;
            double previousX = previous.x + world.OriginX, previousZ = previous.z + world.OriginZ;
            explorer.SetPaused(true);
            IEnumerator checks = Checks();
            while (true)
            {
                bool advanced;
                try { advanced = checks.MoveNext(); }
                catch (Exception error) { report.error = error.ToString(); Debug.LogException(error); break; }
                if (!advanced) break;
                yield return checks.Current;
            }
            (checks as IDisposable)?.Dispose();
            ExplorerInput.ClearDiagnosticInput(); explorer.SetPaused(true);
            Vector3 restore = new Vector3((float)(previousX - world.OriginX), previous.y, (float)(previousZ - world.OriginZ));
            try { world.EnsureAt(restore); explorer.Teleport(restore); }
            catch (Exception error) { report.error = (report.error ?? string.Empty) + " Restore: " + error; }
            yield return null; yield return null;
            report.positionRestored = Math.Abs(explorer.transform.position.x + world.OriginX - previousX) < .02
                && Math.Abs(explorer.transform.position.z + world.OriginZ - previousZ) < .02
                && Mathf.Abs(explorer.transform.position.y - previous.y) < .02f;
            explorer.SetPaused(paused);
            report.pauseRestored = explorer.IsPaused == paused;
            if (temporaryCamp != null) Destroy(temporaryCamp);
            report.passed = report.logSurfacePassed && report.treeSurfacePassed && report.landedOnVisibleEnd
                && report.jumpedAndLanded && report.pauseRestored && report.positionRestored && report.rootGroundingPassed
                && report.frontierRootsChecked && string.IsNullOrEmpty(report.error);
            Directory.CreateDirectory(Path.GetDirectoryName(output)); File.WriteAllText(output, JsonUtility.ToJson(report, true));
            Debug.Log("FOREST_SURFACES completed passed=" + report.passed + " report=" + output);
            if (quit) Application.Quit(report.passed ? 0 : 1);
            enabled = false;
        }

        private IEnumerator Checks()
        {
            float deadline = Time.realtimeSinceStartup + 30;
            while ((!world.IsReady || world.PendingChunks > 0) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!world.IsReady) throw new InvalidOperationException("Surface test terrain did not stream.");

            // An isolated diagnostic session invokes the exact production camp
            // presentation path without modifying the user's inventory or save.
            temporaryCamp = new GameObject("Surface test camp session");
            var state = new SurvivalSession(); var camps = temporaryCamp.AddComponent<CampSystem>(); camps.Initialize(world, state);
            Vector3 site = Vector3.zero; bool found = false;
            for (int radius = 0; radius < 14 && !found; radius++)
                for (int step = 0; step < 16 && !found; step++)
                {
                    float angle = step * Mathf.PI / 8;
                    Vector3 candidate = explorer.transform.position + new Vector3(31 + Mathf.Cos(angle) * radius * 4, 0, -19 + Mathf.Sin(angle) * radius * 4);
                    if (!camps.ValidatePlacement(candidate, 0).Success) continue;
                    site = candidate; site.y = world.HeightAt(site) + 0.035f; found = true;
                }
            if (!found) throw new InvalidOperationException("No clear dry camp site was available for the production surface test.");
            SurvivalActionResult placed = state.PlaceCamp(site.x + world.OriginX, site.y, site.z + world.OriginZ, 0, out SurvivalCamp placedCamp);
            if (!placed.Success) throw new InvalidOperationException(placed.Message);
            camps.Synchronize(); yield return null; Physics.SyncTransforms();
            GameObject root = camps.Presentation(placedCamp.Id); Transform log = null;
            foreach (Transform child in root.transform) if (child.name.StartsWith("camp_log", StringComparison.Ordinal)) { log = child; break; }
            if (log == null) throw new InvalidOperationException("The production camp did not load its authored log model.");
            var logParts = Parts(log.gameObject, Matrix4x4.identity, false);
            int misses = report.missedSurfaces;
            for (int i = 0; i < 7; i++)
            {
                Vector3 start = log.TransformPoint(new Vector3(Mathf.Lerp(-0.6f, 0.6f, i / 6f), 1.2f, 0));
                if (Compare(logParts, start, Vector3.down, 2)) report.logSurfaceSamples++;
            }
            report.logSurfacePassed = report.logSurfaceSamples == 7 && report.missedSurfaces == misses;

            TreeResponse tree = null;
            foreach (TreeResponse candidate in FindObjectsByType<TreeResponse>(FindObjectsSortMode.None))
                if (!candidate.IsFelled && candidate.transform.localScale.x > 0.6f) { tree = candidate; break; }
            if (tree == null) throw new InvalidOperationException("No standing mature tree was available for root-surface comparison.");
            var treeParts = Parts(tree.SourceModel, tree.StandingModelMatrix, true);
            misses = report.missedSurfaces;
            for (int level = 0; level < 3; level++)
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * Mathf.PI / 6;
                    Vector3 outward = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                    Vector3 center = tree.transform.TransformPoint(Vector3.up * (0.15f + level * 0.23f));
                    if (Compare(treeParts, center + outward * 2, -outward, 2.5f, tree.GetComponent<MeshCollider>())) report.treeSurfaceSamples++;
                }
            report.treeSurfacePassed = report.treeSurfaceSamples >= 24 && report.missedSurfaces == misses;

            Vector3 endRay = log.TransformPoint(new Vector3(0.59f, 1.2f, 0));
            if (!VisibleHit(logParts, endRay, Vector3.down, 2, out Vector3 surface)) throw new InvalidOperationException("The actual log end has no upper surface.");
            report.logEnd = surface;
            explorer.Teleport(surface + Vector3.up * 0.7f);
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false); explorer.SetPaused(false);
            deadline = Time.realtimeSinceStartup + 1.3f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            report.landedPosition = explorer.transform.position;
            report.initialEndClearance = explorer.transform.position.y - surface.y;
            report.landedOnVisibleEnd = explorer.IsGrounded && Mathf.Abs(report.initialEndClearance) < 0.095f;
            float launchHeight = explorer.transform.position.y;
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, true);
            deadline = Time.realtimeSinceStartup + 0.08f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            deadline = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < deadline)
            {
                report.maximumJumpRise = Mathf.Max(report.maximumJumpRise, explorer.transform.position.y - launchHeight);
                yield return null;
            }
            report.jumpedLandingPosition = explorer.transform.position;
            report.finalEndClearance = explorer.transform.position.y - surface.y;
            report.jumpedAndLanded = report.maximumJumpRise > 0.5f && explorer.IsGrounded && Mathf.Abs(report.finalEndClearance) < 0.095f;
            explorer.SetPaused(true); ExplorerInput.ClearDiagnosticInput();
            CheckRootContacts();
            if (world.Sampler.GenerationVersion >= 2)
            {
                double frontierZ = world.Sampler.CaptureGeneration().LegacyMaxZ + 728;
                double frontierX = world.Sampler.RiverCenter(frontierZ) + world.Sampler.RiverHalfWidth(frontierZ) + 18;
                Vector3 frontier = new Vector3((float)(frontierX - world.OriginX), world.Sampler.Height(frontierX, frontierZ) + .15f,
                    (float)(frontierZ - world.OriginZ));
                world.EnsureAt(frontier); explorer.Teleport(frontier);
                yield return null;
                deadline = Time.realtimeSinceStartup + 30;
                while (world.PendingChunks > 0 && Time.realtimeSinceStartup < deadline) yield return null;
                if (world.PendingChunks > 0) throw new InvalidOperationException("Root-contact frontier did not finish streaming.");
                Physics.SyncTransforms();
                int before = report.rootedTrees;
                CheckRootContacts();
                report.frontierRootsChecked = report.rootedTrees - before >= 24;
            }
            else report.frontierRootsChecked = true;
            report.rootGroundingPassed = report.rootedTrees >= 48 && report.youngRootedTrees >= 12 && report.matureRootedTrees >= 12
                && report.shoreRootedTrees >= 8 && report.rootContactSamples >= 128
                && report.missingRootGround == 0 && report.floatingRootSamples == 0 && report.maximumRootBurial <= .44f;
        }

        private void CheckRootContacts()
        {
            // Independent imported-bark vertices against native TerrainCollider contact.
            // Prefer steep shoreline instances, and retain both mature and young versions of every loaded model.
            var groups = new Dictionary<string, List<RootCandidate>>();
            foreach (TreeResponse tree in FindObjectsByType<TreeResponse>(FindObjectsSortMode.None))
            {
                if (tree.IsFelled || (tree.transform.position - explorer.transform.position).sqrMagnitude > 180 * 180) continue;
                double x = tree.transform.position.x + world.OriginX, z = tree.transform.position.z + world.OriginZ;
                bool young = tree.transform.lossyScale.x < .45f;
                string key = tree.SourceModel.GetInstanceID() + (young ? ":young" : ":mature");
                if (!groups.TryGetValue(key, out List<RootCandidate> group)) groups.Add(key, group = new List<RootCandidate>());
                group.Add(new RootCandidate { Tree = tree, Slope = world.Sampler.Slope(x, z),
                    Shore = Math.Abs(x - world.Sampler.RiverCenter(z)) - world.Sampler.RiverHalfWidth(z) < 45 });
            }
            var rootVertices = new Dictionary<GameObject, List<Vector3>>();
            TerrainCollider[] ground = FindObjectsByType<TerrainCollider>(FindObjectsSortMode.None);
            foreach (List<RootCandidate> group in groups.Values)
            {
                group.Sort((a, b) => (b.Slope + (b.Shore ? 2 : 0)).CompareTo(a.Slope + (a.Shore ? 2 : 0)));
                for (int i = 0; i < Math.Min(12, group.Count); i++)
                {
                    RootCandidate candidate = group[i]; TreeResponse tree = candidate.Tree;
                    if (!rootVertices.TryGetValue(tree.SourceModel, out List<Vector3> roots))
                    {
                        roots = new List<Vector3>(); float bottom = float.PositiveInfinity;
                        foreach (Part part in Parts(tree.SourceModel, Matrix4x4.identity, true))
                            foreach (Vector3 vertex in part.Vertices)
                            { Vector3 local = part.Matrix.MultiplyPoint3x4(vertex); roots.Add(local); bottom = Mathf.Min(bottom, local.y); }
                        roots.RemoveAll(vertex => vertex.y > bottom + .075f);
                        if (roots.Count == 0) throw new InvalidOperationException("No readable basal bark vertices for " + tree.SourceModel.name);
                        rootVertices.Add(tree.SourceModel, roots);
                    }
                    report.rootedTrees++;
                    if (tree.transform.lossyScale.x < .45f) report.youngRootedTrees++; else report.matureRootedTrees++;
                    if (candidate.Shore) report.shoreRootedTrees++;
                    report.maximumRootedSlope = Mathf.Max(report.maximumRootedSlope, candidate.Slope);
                    Matrix4x4 placement = tree.StandingModelMatrix;
                    foreach (Vector3 local in roots)
                    {
                        Vector3 point = placement.MultiplyPoint3x4(local);
                        var ray = new Ray(point + Vector3.up * 4, Vector3.down);
                        bool found = false; float groundY = float.NegativeInfinity;
                        foreach (TerrainCollider terrain in ground)
                        {
                            Bounds bounds = terrain.bounds;
                            if (point.x < bounds.min.x || point.x > bounds.max.x || point.z < bounds.min.z || point.z > bounds.max.z) continue;
                            if (!terrain.Raycast(ray, out RaycastHit hit, 8)) continue;
                            groundY = Mathf.Max(groundY, hit.point.y); found = true;
                        }
                        report.rootContactSamples++;
                        if (!found) { report.missingRootGround++; continue; }
                        float clearance = point.y - groundY;
                        if (clearance > report.maximumRootClearance)
                        {
                            report.maximumRootClearance = clearance; report.mostExposedRootModel = tree.SourceModel.name;
                            report.mostExposedRootX = point.x + world.OriginX; report.mostExposedRootZ = point.z + world.OriginZ;
                        }
                        if (-clearance > report.maximumRootBurial)
                        {
                            report.maximumRootBurial = -clearance; report.deepestRootModel = tree.SourceModel.name;
                            report.deepestRootX = point.x + world.OriginX; report.deepestRootZ = point.z + world.OriginZ;
                        }
                        if (clearance > .025f) report.floatingRootSamples++;
                    }
                }
            }
        }

        private static List<Part> Parts(GameObject source, Matrix4x4 placement, bool barkOnly)
        {
            var result = new List<Part>();
            foreach (MeshFilter filter in source.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null || (barkOnly && filter.name.IndexOf("Bark", StringComparison.OrdinalIgnoreCase) < 0)) continue;
                Mesh mesh = filter.sharedMesh;
                Matrix4x4 matrix = barkOnly ? placement * source.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix : filter.transform.localToWorldMatrix;
                result.Add(new Part { Vertices = mesh.vertices, Triangles = mesh.triangles, Matrix = matrix });
            }
            return result;
        }

        private bool Compare(List<Part> parts, Vector3 start, Vector3 direction, float distance, Collider selectedSurface = null)
        {
            if (!VisibleHit(parts, start, direction, distance, out Vector3 visible)) return false;
            // This measures the selected rendered solid against its own collision mesh.
            // Neighbouring trees and deliberately buried roots are checked separately;
            // a nearer terrain/other-tree hit must not masquerade as a mesh mismatch.
            RaycastHit collision;
            bool collided = selectedSurface != null ? selectedSurface.Raycast(new Ray(start, direction), out collision, distance)
                : Physics.Raycast(start, direction, out collision, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (!collided)
            { report.missedSurfaces++; return true; }
            float error = Vector3.Distance(visible, collision.point);
            report.maximumSurfaceError = Mathf.Max(report.maximumSurfaceError, error);
            if (error > 0.035f) report.missedSurfaces++;
            return true;
        }

        private static bool VisibleHit(List<Part> parts, Vector3 start, Vector3 direction, float maximum, out Vector3 point)
        {
            float nearest = maximum; bool found = false;
            foreach (Part part in parts)
                for (int i = 0; i < part.Triangles.Length; i += 3)
                {
                    Vector3 a = part.Matrix.MultiplyPoint3x4(part.Vertices[part.Triangles[i]]);
                    Vector3 b = part.Matrix.MultiplyPoint3x4(part.Vertices[part.Triangles[i + 1]]);
                    Vector3 c = part.Matrix.MultiplyPoint3x4(part.Vertices[part.Triangles[i + 2]]);
                    Vector3 first = b - a, second = c - a, cross = Vector3.Cross(direction, second);
                    float determinant = Vector3.Dot(first, cross);
                    if (Mathf.Abs(determinant) < 0.0000001f) continue;
                    float inverse = 1 / determinant; Vector3 delta = start - a;
                    float u = Vector3.Dot(delta, cross) * inverse;
                    if (u < 0 || u > 1) continue;
                    Vector3 q = Vector3.Cross(delta, first); float v = Vector3.Dot(direction, q) * inverse;
                    if (v < 0 || u + v > 1) continue;
                    float depth = Vector3.Dot(second, q) * inverse;
                    if (depth <= 0 || depth >= nearest) continue;
                    nearest = depth; found = true;
                }
            point = start + direction * nearest; return found;
        }
    }
}
