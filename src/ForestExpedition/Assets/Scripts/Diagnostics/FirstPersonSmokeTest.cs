using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ForestExpedition.Player;
using ForestExpedition.World;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Measures real movement contacts and rifle inputs, and records their native presentation.</summary>
    public sealed class FirstPersonSmokeTest : MonoBehaviour
    {
        [Serializable]
        private sealed class GaitSample
        {
            public string name, surface;
            public float seconds, distance, contactsPerSecond, averageSpeed, phaseError;
            public int contacts;
            public bool passed;
        }

        [Serializable]
        private sealed class Report
        {
            public string utc, graphicsDevice, error, audioFile;
            public bool passed, aimed, reloaded, landed, pauseRestored, positionRestored, weaponRestored, resumeClickBlocked;
            public bool reloadAimSuppressed, reloadAimRecovered, sprintAimPriority, sprintRecovered, sprintAimRecovered;
            public float elapsedSeconds, aimFieldOfView, audioSeconds, audioPeak, audioRms, footfallPeak, footfallRms;
            public float reloadFieldOfView, reloadAimBlend, sprintFieldOfView, sprintAimBlend, sprintRecoverySpeed;
            public int fired, loadedRecordings, uniqueFootfallClips, clippedSamples, activeFootfallVoices, footfallVoiceCapacity;
            public GaitSample[] gait;
            public string[] captures;
            public string[] armInitialPositions;
            public string[] presentationMaterials, lightLayers;
            public bool capturesWritten;
        }

        private ForestWorld world;
        private FirstPersonExplorer explorer;
        private Camera view;
        private NativeAudioCapture recording;
        private string path, folder, stem;
        private bool quit;
        private Report report;
        private readonly List<string> captures = new List<string>();
        private int landings;

        public static bool IsRequested => Array.IndexOf(Environment.GetCommandLineArgs(), "--first-person-report") >= 0;

        public void Initialize(ForestWorld forest, FirstPersonExplorer player, Camera camera)
        {
            world = forest; explorer = player; view = camera;
            string[] args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "--first-person-report");
            if (option < 0 || option + 1 >= args.Length || args[option + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("--first-person-report requires an output path.");
            path = Path.GetFullPath(args[option + 1]);
            folder = Path.GetDirectoryName(path); stem = Path.GetFileNameWithoutExtension(path);
            Directory.CreateDirectory(folder);
            quit = Array.IndexOf(args, "--quit-after-first-person") >= 0;
            report = new Report { utc = DateTime.UtcNow.ToString("O"), graphicsDevice = SystemInfo.graphicsDeviceName };
            explorer.Landed += RecordLanding;
            recording = view.gameObject.AddComponent<NativeAudioCapture>();
            StartCoroutine(RunGuarded());
        }

        private IEnumerator RunGuarded()
        {
            Vector3 initial = explorer.transform.position;
            double initialX = initial.x + world.OriginX, initialZ = initial.z + world.OriginZ;
            bool paused = explorer.IsPaused, rifleSelected = explorer.RifleSelected;
            float heading = explorer.transform.eulerAngles.y;
            float pitch = Mathf.DeltaAngle(0, view.transform.localEulerAngles.x);
            float started = Time.realtimeSinceStartup;
            IEnumerator checks = RunChecks();
            while (true)
            {
                bool next;
                try { next = checks.MoveNext(); }
                catch (Exception exception) { report.error = exception.ToString(); break; }
                if (!next) break;
                yield return checks.Current;
            }
            (checks as IDisposable)?.Dispose();
            ExplorerInput.ClearDiagnosticInput();
            explorer.SetPaused(true);
            explorer.SelectWeapon(rifleSelected);
            Vector3 restore = new Vector3((float)(initialX - world.OriginX), initial.y, (float)(initialZ - world.OriginZ));
            world.EnsureAt(restore); explorer.Teleport(restore); explorer.SetViewAngles(heading, pitch);
            yield return null; yield return null;
            report.positionRestored = Math.Abs(explorer.transform.position.x + world.OriginX - initialX) < 0.03
                && Math.Abs(explorer.transform.position.z + world.OriginZ - initialZ) < 0.03
                && Math.Abs(explorer.transform.position.y - initial.y) < 0.03;
            explorer.SetPaused(paused);
            report.pauseRestored = explorer.IsPaused == paused;
            report.weaponRestored = explorer.RifleSelected == rifleSelected;
            report.elapsedSeconds = Time.realtimeSinceStartup - started;
            report.captures = captures.ToArray();
            report.capturesWritten = captures.Count >= 6;
            foreach (string capture in captures) report.capturesWritten &= File.Exists(capture) && new FileInfo(capture).Length > 4096;
            bool gaitPassed = report.gait != null;
            if (report.gait != null) foreach (GaitSample sample in report.gait) gaitPassed &= sample.passed;
            report.passed = string.IsNullOrEmpty(report.error) && gaitPassed && report.aimed && report.fired >= 3
                && report.reloaded && report.landed && report.audioSeconds > 15 && report.audioRms > 0.001f
                && report.clippedSamples == 0 && report.footfallRms > 0.0001f && report.uniqueFootfallClips >= 6
                && report.activeFootfallVoices <= report.footfallVoiceCapacity
                && report.loadedRecordings == ExplorerFootsteps.ExpectedRecordedClipCount && report.resumeClickBlocked
                && report.reloadAimSuppressed && report.reloadAimRecovered && report.sprintAimPriority
                && report.sprintRecovered && report.sprintAimRecovered
                && report.positionRestored && report.pauseRestored && report.weaponRestored && report.capturesWritten;
            File.WriteAllText(path, JsonUtility.ToJson(report, true));
            Debug.Log("FOREST_FIRST_PERSON passed=" + report.passed + " report=" + path);
            explorer.Landed -= RecordLanding;
            if (recording != null) Destroy(recording);
            if (quit) Application.Quit(report.passed ? 0 : 1);
            enabled = false;
        }

        private IEnumerator RunChecks()
        {
            float deadline = Time.realtimeSinceStartup + 45;
            while ((!world.IsReady || world.PendingChunks > 0) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!world.IsReady || world.PendingChunks > 0) throw new InvalidOperationException("World failed to settle.");
            var bindPositions = new List<string>();
            foreach (Transform bone in explorer.GetComponentsInChildren<Transform>())
                if (bone.name == "Hand_L" || bone.name == "Hand_R" || bone.name == "UpperArm_L" || bone.name == "UpperArm_R")
                    bindPositions.Add(bone.name + " " + explorer.transform.InverseTransformPoint(bone.position).ToString("F4"));
            report.armInitialPositions = bindPositions.ToArray();
            var materials = new List<string>();
            foreach (Renderer renderer in explorer.GetComponentsInChildren<Renderer>(true))
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null) continue;
                    Texture texture = material.HasProperty("_BaseColorMap") ? material.GetTexture("_BaseColorMap") : null;
                    Color color = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : Color.white;
                    materials.Add(renderer.name + " layer=" + renderer.renderingLayerMask + " material=" + material.name
                        + " shader=" + material.shader.name + " tint=" + color + " albedo=" + (texture != null ? texture.name : "none"));
                }
            report.presentationMaterials = materials.ToArray();
            var lights = new List<string>();
            foreach (HDAdditionalLightData light in FindObjectsByType<HDAdditionalLightData>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                lights.Add(light.name + " layers=" + light.lightlayersMask + " intensity=" + light.GetComponent<Light>().intensity
                    + " unit=" + light.GetComponent<Light>().lightUnit + " numericLayers=" + light.GetLightLayers()
                    + " cullingMask=" + light.GetComponent<Light>().cullingMask + " position=" + light.transform.position.ToString("F3"));
            report.lightLayers = lights.ToArray();
            double z = -70, x = world.Sampler.RiverCenter(z) + world.Sampler.RiverHalfWidth(z) + 27;
            Vector3 start = new Vector3((float)(x - world.OriginX), world.Sampler.Height(x, z) + 0.12f, (float)(z - world.OriginZ));
            world.EnsureAt(start); explorer.Teleport(start);
            explorer.SetViewAngles(0, 5); explorer.SelectWeapon(true); explorer.SetPaused(false);
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            for (int frame = 0; frame < 120; frame++) yield return null;
            recording.Begin(40);
            report.gait = new[] { new GaitSample { name = "walk" }, new GaitSample { name = "run" }, new GaitSample { name = "crouch" } };
            float[] durations = { 5, 6, 4 };
            for (int phase = 0; phase < report.gait.Length; phase++)
            {
                GaitSample sample = report.gait[phase];
                int initialContacts = explorer.Footsteps.TotalContacts;
                Vector3 previous = explorer.transform.position;
                float began = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - began < durations[phase])
                {
                    if (explorer.IsPaused) throw new InvalidOperationException("First-person check lost focus.");
                    Steer(phase == 1, phase == 2);
                    yield return null;
                    Vector3 displacement = explorer.transform.position - previous;
                    displacement.y = 0; sample.distance += displacement.magnitude;
                    previous = explorer.transform.position;
                    sample.phaseError = Mathf.Max(sample.phaseError, Mathf.Abs(explorer.GaitPhase - explorer.Footsteps.GaitPhase));
                }
                sample.seconds = Time.realtimeSinceStartup - began;
                sample.contacts = explorer.Footsteps.TotalContacts - initialContacts;
                sample.contactsPerSecond = sample.contacts / sample.seconds;
                sample.averageSpeed = sample.distance / sample.seconds;
                sample.surface = explorer.Footsteps.SurfaceLabel;
                sample.passed = sample.contacts >= (phase == 1 ? 9 : 4) && sample.distance > (phase == 1 ? 14 : 3)
                    && sample.contactsPerSecond >= (phase == 1 ? 1.5f : 0.8f)
                    && sample.contactsPerSecond <= (phase == 1 ? 3.8f : 3) && sample.phaseError < 0.001f;
                yield return new WaitForEndOfFrame(); Capture(sample.name);
            }
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            int resumeAmmunition = explorer.Rifle.Ammunition;
            explorer.SetPaused(true);
            ExplorerInput.SetDiagnosticActions(false, true);
            explorer.SetPaused(false);
            deadline = Time.realtimeSinceStartup + 0.35f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            report.resumeClickBlocked = explorer.Rifle.Ammunition == resumeAmmunition;
            ExplorerInput.SetDiagnosticActions(true);
            deadline = Time.realtimeSinceStartup + 1;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            report.aimFieldOfView = view.fieldOfView;
            report.aimed = explorer.IsAimingRifle && explorer.Rifle.AimBlend > 0.97f && view.fieldOfView < 51;
            yield return new WaitForEndOfFrame(); Capture("aim");
            int ammunition = explorer.Rifle.Ammunition;
            ExplorerInput.SetDiagnosticActions(true, true);
            deadline = Time.realtimeSinceStartup + 0.65f;
            bool shotCaptured = false;
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                if (!shotCaptured && explorer.Rifle.Ammunition < ammunition)
                { yield return new WaitForEndOfFrame(); Capture("fire"); shotCaptured = true; }
            }
            report.fired = ammunition - explorer.Rifle.Ammunition;
            // Keep the aim button held through reload: both camera zoom and the
            // weapon sights must leave aim, then recover without another click.
            ExplorerInput.SetDiagnosticActions(true, false, true);
            yield return null;
            ExplorerInput.SetDiagnosticActions(true);
            bool beganReload = explorer.Rifle.IsReloading;
            float reloadStarted = Time.realtimeSinceStartup;
            bool reloadCaptured = false;
            while (explorer.Rifle.IsReloading && Time.realtimeSinceStartup - reloadStarted < 4)
            {
                yield return null;
                if (!reloadCaptured && Time.realtimeSinceStartup - reloadStarted > 0.55f)
                {
                    report.reloadFieldOfView = view.fieldOfView;
                    report.reloadAimBlend = explorer.Rifle.AimBlend;
                    report.reloadAimSuppressed = explorer.Rifle.IsReloading && !explorer.IsAimingRifle
                        && report.reloadAimBlend < 0.05f && report.reloadFieldOfView > 60;
                    yield return new WaitForEndOfFrame(); Capture("reload"); reloadCaptured = true;
                }
            }
            report.reloaded = beganReload && !explorer.Rifle.IsReloading && explorer.Rifle.Ammunition == RifleWeapon.MagazineCapacity;
            deadline = Time.realtimeSinceStartup + 0.85f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            report.reloadAimRecovered = explorer.IsAimingRifle && explorer.Rifle.AimBlend > 0.97f && view.fieldOfView < 51;
            // Aim intentionally wins over a held sprint request. Releasing aim
            // must restore real sprint movement; pressing it again must align
            // camera and sights while bringing movement back to aiming speed.
            ExplorerInput.SetDiagnosticInput(Vector2.up, Vector2.zero, true, false, false);
            deadline = Time.realtimeSinceStartup + 0.85f;
            while (Time.realtimeSinceStartup < deadline) { Steer(true, false); yield return null; }
            report.sprintAimPriority = !explorer.IsSprinting && explorer.IsAimingRifle
                && explorer.Rifle.AimBlend > 0.97f && view.fieldOfView < 51;
            ExplorerInput.SetDiagnosticActions(false);
            deadline = Time.realtimeSinceStartup + 0.85f;
            while (Time.realtimeSinceStartup < deadline) { Steer(true, false); yield return null; }
            report.sprintFieldOfView = view.fieldOfView;
            report.sprintAimBlend = explorer.Rifle.AimBlend;
            report.sprintRecoverySpeed = explorer.WorldSpeed;
            report.sprintRecovered = explorer.IsSprinting && !explorer.IsAimingRifle
                && report.sprintAimBlend < 0.05f && report.sprintFieldOfView > 60 && report.sprintRecoverySpeed > 3;
            ExplorerInput.SetDiagnosticActions(true);
            deadline = Time.realtimeSinceStartup + 0.85f;
            while (Time.realtimeSinceStartup < deadline) { Steer(true, false); yield return null; }
            report.sprintAimRecovered = !explorer.IsSprinting && explorer.IsAimingRifle
                && explorer.Rifle.AimBlend > 0.97f && view.fieldOfView < 51 && explorer.WorldSpeed < 3;
            ExplorerInput.SetDiagnosticActions(false);
            int initialLandings = landings;
            deadline = Time.realtimeSinceStartup + 1.8f;
            while (Time.realtimeSinceStartup < deadline)
            {
                ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, true);
                yield return null;
            }
            report.landed = landings > initialLandings;
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            report.loadedRecordings = explorer.Footsteps.LoadedRecordings;
            report.uniqueFootfallClips = explorer.Footsteps.UniqueClipsPlayed;
            report.footfallPeak = explorer.Footsteps.FootfallPeak;
            report.footfallRms = explorer.Footsteps.FootfallRms;
            report.activeFootfallVoices = explorer.Footsteps.ActiveVoices;
            report.footfallVoiceCapacity = explorer.Footsteps.VoiceCapacity;
            report.audioFile = Path.Combine(folder, stem + "-audio.wav");
            recording.Save(report.audioFile);
            report.audioSeconds = recording.Seconds; report.audioPeak = recording.Peak;
            report.audioRms = recording.Rms; report.clippedSamples = recording.ClippedSamples;
        }

        private void Steer(bool sprint, bool crouch)
        {
            Vector3 current = explorer.transform.position;
            double z = current.z + world.OriginZ + 7;
            double x = world.Sampler.RiverCenter(z) + world.Sampler.RiverHalfWidth(z) + 27;
            Vector3 direction = new Vector3((float)(x - world.OriginX) - current.x, 0, (float)(z - world.OriginZ) - current.z).normalized;
            if (Physics.SphereCast(current + Vector3.up * 0.8f, 0.32f, direction, out RaycastHit obstacle, 2.4f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !(obstacle.collider is TerrainCollider))
            {
                Vector3 tangent = Vector3.Cross(Vector3.up, obstacle.normal);
                if (Vector3.Dot(tangent, direction) < 0) tangent = -tangent;
                direction = (tangent + direction * 0.25f).normalized;
            }
            float heading = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            explorer.SetViewAngles(heading, 5);
            ExplorerInput.SetDiagnosticInput(Vector2.up, Vector2.zero, sprint, crouch, false);
        }

        private void Capture(string label)
        {
            string image = Path.Combine(folder, stem + "-" + label + ".png");
            ScreenCapture.CaptureScreenshot(image);
            captures.Add(image);
        }

        private void RecordLanding(float speed) { landings++; }
        private void OnDestroy()
        {
            if (explorer != null) explorer.Landed -= RecordLanding;
            ExplorerInput.ClearDiagnosticInput();
        }
    }
}
