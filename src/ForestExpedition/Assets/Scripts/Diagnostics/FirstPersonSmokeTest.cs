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
    [DefaultExecutionOrder(200)]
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
            public bool rapidFirePassed;
            public float elapsedSeconds, aimFieldOfView, audioSeconds, audioPeak, audioRms, footfallPeak, footfallRms;
            public float reloadFieldOfView, reloadAimBlend, sprintFieldOfView, sprintAimBlend, sprintRecoverySpeed;
            public int fired, loadedRecordings, uniqueFootfallClips, clippedSamples, activeFootfallVoices, footfallVoiceCapacity;
            public int playedBurstReports, peakWeaponVoices, weaponVoiceCapacity, loadedWeaponRecordings;
            public int scheduledCyclingClacks;
            public float cyclingPeak, cyclingRms;
            public float burstStartAudioSeconds, burstEndAudioSeconds, averageShotInterval, maximumShotInterval;
            public float[] burstShotAudioTimes;
            public GaitSample[] gait;
            public string[] captures;
            public string[] armInitialPositions;
            public string[] presentationMaterials, lightLayers;
            public bool capturesWritten;
            public bool armPosesPassed, rightSideMechanism;
            public float boltMinimumX, boltMaximumX, chargingHandleX, ejectionX;
            public float aimedEyeDistance, aimedEyeAlignment;
            public ArmSample[] armPoses;
            public bool surveyOnly;
            public PoseGeometry[] poseGeometry;
        }

        [Serializable]
        private sealed class PoseGeometry
        {
            public string label;
            public float pitch;
            public float closeClearance, nearClipPlane;
            public bool crouching, scoped;
            public ExplorerBody.ArmReachGeometry right, left;
            public Vector3 buttstockLocal, buttstockWorld, buttstockCamera, buttstockPreFitWorld, buttstockPreFitCamera;
            public Bounds stockRearBounds;
            public Vector3 eyeWorld, lensWorld, rifleForward;
            public Vector3 shoulderSurfaceWorld, bakedShoulderSurfaceWorld;
            public float stockSurfaceError, skinEvaluationError, headTranslation, headTurn, modelEyeError, cameraRadius, eyeRelief;
            public ExplorerBody.FingerContactGeometry[] fingers;
        }

        [Serializable]
        private sealed class RendererCuts
        {
            public string renderer;
            public int atNear, at15Millimetres, at1Millimetre;
            public float minimumZ, maximumZ;
        }

        [Serializable]
        private sealed class ArmSample
        {
            public string pose;
            public int contacts;
            public float upperLength, lowerLength, maximumRequestedReach, availableReach;
            public float upperError, lowerError, gripError, shoulderError, weaponAdjustment, barrelViewAngle;
            public float releasedEquipmentDepth, captureFieldOfView, captureNearClipPlane;
            public int skinTrianglesChecked, visibleSkinNearPlaneCuts;
            public int equipmentTrianglesChecked, visibleEquipmentNearPlaneCuts, geometrySnapshots, scopedSnapshots;
            public int scopeRequiredSnapshots;
            public int visibleSkinEyePlaneCuts, visibleEquipmentEyePlaneCuts;
            public float minimumCloseClearance = 1, blockedStockError;
            public List<RendererCuts> rendererCuts = new List<RendererCuts>();
            public float maximumPoseStep, maximumPoseStepPerDegree;
            public float maximumEyeStep, maximumEyeStepPerDegree;
            public float stockSurfaceError, skinEvaluationError, headTranslation, headTurn, modelEyeError, cameraRadius;
            public ExplorerBody.FingerContactGeometry[] fingers;
            public bool releasedShoulderContact;
            public bool passed;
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
        private ExplorerBody body;
        private ArmSample activeArmSample;
        private readonly List<ArmSample> armSamples = new List<ArmSample>();
        private readonly List<PoseGeometry> fullPoseGeometry = new List<PoseGeometry>();
        private float captureFieldOfViewOverride;
        private Vector3 previousRiflePose;
        private Vector3 previousEyePose;
        private Quaternion previousViewPose;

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
            report.surveyOnly = Array.IndexOf(args, "--pose-survey") >= 0;
            explorer.Landed += RecordLanding;
            recording = view.gameObject.AddComponent<NativeAudioCapture>();
            StartCoroutine(RunGuarded());
        }

        private IEnumerator RunGuarded()
        {
            Vector3 initial = explorer.transform.position;
            double initialX = initial.x + world.OriginX, initialZ = initial.z + world.OriginZ;
            bool paused = explorer.IsPaused, rifleSelected = explorer.RifleSelected, opticEquipped = explorer.Rifle.Optic.Equipped;
            RifleAmmoState ammunition = explorer.Rifle.CaptureAmmoState();
            explorer.Rifle.Optic.SetEquipped(true);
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
            if (body != null) body.RecordReachGeometry = false;
            captureFieldOfViewOverride = 0;
            view.fieldOfView = explorer.BaseFieldOfView;
            ExplorerInput.ClearDiagnosticInput();
            explorer.SetPaused(true);
            explorer.SelectWeapon(rifleSelected);
            explorer.Rifle.RestoreAmmoState(ammunition);
            explorer.Rifle.Optic.SetEquipped(opticEquipped);
            Vector3 restore = new Vector3((float)(initialX - world.OriginX), initial.y, (float)(initialZ - world.OriginZ));
            world.EnsureAt(restore); explorer.Teleport(restore); explorer.SetViewAngles(heading, pitch);
            yield return null; yield return null;
            report.positionRestored = Math.Abs(explorer.transform.position.x + world.OriginX - initialX) < 0.03
                && Math.Abs(explorer.transform.position.z + world.OriginZ - initialZ) < 0.03
                && Math.Abs(explorer.transform.position.y - initial.y) < 0.03;
            explorer.SetPaused(paused);
            report.pauseRestored = explorer.IsPaused == paused;
            RifleAmmoState after = explorer.Rifle.CaptureAmmoState();
            report.weaponRestored = explorer.RifleSelected == rifleSelected && explorer.Rifle.Optic.Equipped == opticEquipped
                && after.ammunition == ammunition.ammunition && after.reserve == ammunition.reserve && after.infiniteReserve == ammunition.infiniteReserve;
            report.elapsedSeconds = Time.realtimeSinceStartup - started;
            report.captures = captures.ToArray();
            // CaptureScreenshot writes asynchronously after the frame returns.
            // Wait for fresh files before assigning a durable success report.
            float captureDeadline = Time.realtimeSinceStartup + 8;
            while (!CapturesReady() && Time.realtimeSinceStartup < captureDeadline) yield return null;
            report.capturesWritten = captures.Count >= 6;
            foreach (string capture in captures) report.capturesWritten &= File.Exists(capture) && new FileInfo(capture).Length > 4096;
            bool gaitPassed = report.gait != null;
            if (report.gait != null) foreach (GaitSample sample in report.gait) gaitPassed &= sample.passed;
            report.armPoses = armSamples.ToArray();
            if (!report.surveyOnly) report.poseGeometry = fullPoseGeometry.ToArray();
            report.armPosesPassed = armSamples.Count >= 10;
            foreach (ArmSample sample in armSamples)
            {
                sample.passed = sample.contacts >= 4 && sample.upperError < .002f && sample.lowerError < .002f
                    && sample.shoulderError < .002f && sample.gripError < .02f;
                if (sample.pose.Contains("look-")) sample.passed &= sample.minimumCloseClearance > .86f
                    ? sample.barrelViewAngle < 2 : sample.barrelViewAngle < 35;
                if (sample.pose.Contains("look-") || sample.pose.StartsWith("sweep-"))
                    sample.passed &= sample.skinTrianglesChecked > 0 && sample.visibleSkinNearPlaneCuts == 0
                        && sample.equipmentTrianglesChecked > 0 && sample.visibleEquipmentNearPlaneCuts == 0
                        && sample.visibleSkinEyePlaneCuts == 0 && sample.visibleEquipmentEyePlaneCuts == 0
                        && sample.geometrySnapshots > 0 && sample.scopedSnapshots == sample.scopeRequiredSnapshots
                        && (!sample.releasedShoulderContact || sample.minimumCloseClearance <= .86f) && sample.stockSurfaceError < .015f
                        && sample.skinEvaluationError < .003f && sample.cameraRadius < .26f
                        && sample.modelEyeError < .035f && sample.headTranslation <= ExplorerBody.MaximumHeadTranslation + .001f
                        && sample.headTurn < 100 && Mathf.Abs(sample.captureNearClipPlane - .018f) < .0001f;
                if (sample.pose.StartsWith("sweep-motion-"))
                    sample.passed &= sample.maximumPoseStep < .08f && sample.maximumPoseStepPerDegree < .03f
                        && sample.maximumEyeStep < .08f && sample.maximumEyeStepPerDegree < .03f;
                report.armPosesPassed &= sample.passed;
            }
            report.passed = string.IsNullOrEmpty(report.error) && gaitPassed && report.aimed && report.rapidFirePassed
                && report.reloaded && report.landed && report.audioSeconds > 15 && report.audioRms > 0.001f
                && report.clippedSamples == 0 && report.footfallRms > 0.0001f && report.uniqueFootfallClips >= 6
                && report.activeFootfallVoices <= report.footfallVoiceCapacity
                && report.loadedRecordings == ExplorerFootsteps.ExpectedRecordedClipCount && report.resumeClickBlocked
                && report.reloadAimSuppressed && report.reloadAimRecovered && report.sprintAimPriority
                && report.sprintRecovered && report.sprintAimRecovered
                && report.positionRestored && report.pauseRestored && report.weaponRestored && report.capturesWritten
                && report.armPosesPassed && report.rightSideMechanism;
            if (report.surveyOnly) report.passed = string.IsNullOrEmpty(report.error)
                && report.poseGeometry != null && report.poseGeometry.Length == 8 && report.capturesWritten
                && report.positionRestored && report.pauseRestored && report.weaponRestored;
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
            body = explorer.GetComponentInChildren<ExplorerBody>();
            if (body == null) throw new InvalidOperationException("Missing articulated body for arm reach witness.");
            body.RecordReachGeometry = true;
            InspectMechanism();
            if (report.surveyOnly)
            {
                IEnumerator survey = SurveyGeometry();
                while (survey.MoveNext()) yield return survey.Current;
                yield break;
            }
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
            double recordingStartedDsp = AudioSettings.dspTime;
            report.gait = new[] { new GaitSample { name = "walk" }, new GaitSample { name = "run" }, new GaitSample { name = "crouch" } };
            float[] durations = { 5, 6, 4 };
            for (int phase = 0; phase < report.gait.Length; phase++)
            {
                GaitSample sample = report.gait[phase];
                BeginArmSample(sample.name);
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
            BeginArmSample("aim");
            deadline = Time.realtimeSinceStartup + 1;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            report.aimFieldOfView = view.fieldOfView;
            report.aimed = ScopeAligned();
            report.aimedEyeDistance = Vector3.Distance(view.transform.position, explorer.Rifle.Optic.LensPosition);
            report.aimedEyeAlignment = explorer.Rifle.Optic.EyeAlignment;
            yield return new WaitForEndOfFrame(); Capture("aim");
            RifleAmmoState burstAmmo = explorer.Rifle.CaptureAmmoState();
            burstAmmo.ammunition = RifleWeapon.MagazineCapacity;
            explorer.Rifle.RestoreAmmoState(burstAmmo);
            int ammunition = explorer.Rifle.Ammunition;
            int initialReports = explorer.Rifle.Sound.PlayedReports;
            int initialCycles = explorer.Rifle.Sound.ScheduledCycles;
            var shotTimes = new List<float>(10);
            report.burstStartAudioSeconds = (float)(AudioSettings.dspTime - recordingStartedDsp);
            ExplorerInput.SetDiagnosticActions(true, true);
            BeginArmSample("fire");
            deadline = Time.realtimeSinceStartup + 3;
            bool shotCaptured = false;
            while (ammunition - explorer.Rifle.Ammunition < 10 && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                int accepted = ammunition - explorer.Rifle.Ammunition;
                if (accepted > shotTimes.Count)
                    shotTimes.Add((float)(AudioSettings.dspTime - recordingStartedDsp));
                report.peakWeaponVoices = Mathf.Max(report.peakWeaponVoices, explorer.Rifle.Sound.ActiveVoices);
                if (!shotCaptured && explorer.Rifle.Ammunition < ammunition)
                { yield return new WaitForEndOfFrame(); Capture("fire"); shotCaptured = true; }
            }
            ExplorerInput.SetDiagnosticActions(true);
            report.fired = ammunition - explorer.Rifle.Ammunition;
            report.burstEndAudioSeconds = (float)(AudioSettings.dspTime - recordingStartedDsp);
            report.burstShotAudioTimes = shotTimes.ToArray();
            report.playedBurstReports = explorer.Rifle.Sound.PlayedReports - initialReports;
            report.scheduledCyclingClacks = explorer.Rifle.Sound.ScheduledCycles - initialCycles;
            report.cyclingPeak = explorer.Rifle.Sound.CyclingPeak; report.cyclingRms = explorer.Rifle.Sound.CyclingRms;
            report.weaponVoiceCapacity = explorer.Rifle.Sound.VoiceCapacity;
            report.loadedWeaponRecordings = explorer.Rifle.Sound.RecordedClipCount;
            if (shotTimes.Count > 1)
            {
                report.averageShotInterval = (shotTimes[shotTimes.Count - 1] - shotTimes[0]) / (shotTimes.Count - 1);
                for (int i = 1; i < shotTimes.Count; i++)
                    report.maximumShotInterval = Mathf.Max(report.maximumShotInterval, shotTimes[i] - shotTimes[i - 1]);
            }
            // Held input traverses the normal motor/weapon Tick, including its actual
            // cooldown. Listener clipping below covers every overlapping report.
            // DSP timestamps are observations at game frames, not sample-exact onset.
            report.rapidFirePassed = report.fired == 10 && shotTimes.Count == 10 && report.playedBurstReports == 10
                && report.averageShotInterval >= RifleWeapon.ShotInterval - .02f && report.averageShotInterval <= .18f
                && report.maximumShotInterval < .3f && report.peakWeaponVoices >= 2
                && report.peakWeaponVoices <= report.weaponVoiceCapacity
                && report.scheduledCyclingClacks == report.fired && report.cyclingPeak > .03f && report.cyclingRms > .002f
                && report.loadedWeaponRecordings == RifleAudio.ExpectedRecordedClipCount;
            // Keep aim held through reload: the physical sights and live lens must
            // leave aim, then recover while peripheral field of view stays unchanged.
            ExplorerInput.SetDiagnosticActions(true, false, true);
            yield return null;
            ExplorerInput.SetDiagnosticActions(true);
            bool beganReload = explorer.Rifle.IsReloading;
            float reloadStarted = Time.realtimeSinceStartup;
            bool reloadCaptured = false;
            bool chargingCaptured = false;
            BeginArmSample("reload-magazine");
            while (explorer.Rifle.IsReloading && Time.realtimeSinceStartup - reloadStarted < 4)
            {
                yield return null;
                if (!reloadCaptured && Time.realtimeSinceStartup - reloadStarted > 0.55f)
                {
                    report.reloadFieldOfView = view.fieldOfView;
                    report.reloadAimBlend = explorer.Rifle.AimBlend;
                    report.reloadAimSuppressed = explorer.Rifle.IsReloading && !explorer.IsAimingRifle
                        && report.reloadAimBlend < 0.05f && !explorer.Rifle.Optic.IsRendering
                        && Mathf.Abs(report.reloadFieldOfView - explorer.BaseFieldOfView) < .2f;
                    yield return new WaitForEndOfFrame(); Capture("reload"); reloadCaptured = true;
                }
                if (!chargingCaptured && explorer.Rifle.ReloadProgress * 2.05f > 1.62f)
                {
                    BeginArmSample("reload-bolt");
                    yield return new WaitForEndOfFrame(); Capture("reload-bolt"); chargingCaptured = true;
                }
            }
            report.reloaded = beganReload && !explorer.Rifle.IsReloading && explorer.Rifle.Ammunition == RifleWeapon.MagazineCapacity;
            deadline = Time.realtimeSinceStartup + 0.85f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            report.reloadAimRecovered = ScopeAligned();
            // Aim intentionally wins over a held sprint request. Releasing aim
            // must restore real sprint movement; pressing it again must align
            // camera and sights while bringing movement back to aiming speed.
            ExplorerInput.SetDiagnosticInput(Vector2.up, Vector2.zero, true, false, false);
            deadline = Time.realtimeSinceStartup + 0.85f;
            while (Time.realtimeSinceStartup < deadline) { Steer(true, false); yield return null; }
            report.sprintAimPriority = !explorer.IsSprinting && ScopeAligned();
            ExplorerInput.SetDiagnosticActions(false);
            deadline = Time.realtimeSinceStartup + 0.85f;
            while (Time.realtimeSinceStartup < deadline) { Steer(true, false); yield return null; }
            report.sprintFieldOfView = view.fieldOfView;
            report.sprintAimBlend = explorer.Rifle.AimBlend;
            report.sprintRecoverySpeed = explorer.WorldSpeed;
            report.sprintRecovered = explorer.IsSprinting && !explorer.IsAimingRifle
                && report.sprintAimBlend < 0.05f && !explorer.Rifle.Optic.IsRendering
                && report.sprintFieldOfView > explorer.BaseFieldOfView + 2 && report.sprintRecoverySpeed > 3;
            ExplorerInput.SetDiagnosticActions(true);
            deadline = Time.realtimeSinceStartup + 0.85f;
            while (Time.realtimeSinceStartup < deadline) { Steer(true, false); yield return null; }
            report.sprintAimRecovered = !explorer.IsSprinting && ScopeAligned() && explorer.WorldSpeed < 3;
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
            float heading = explorer.transform.eulerAngles.y;
            foreach (bool crouching in new[] { false, true })
                foreach (float pitch in new[] { -84f, 84f })
                {
                    string label = (crouching ? "crouch-" : "stand-") + (pitch < 0 ? "look-up" : "look-down");
                    ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, crouching, false);
                    ExplorerInput.SetDiagnosticActions(true);
                    explorer.SetViewAngles(heading, pitch);
                    // Settle stance before measuring this named posture; the
                    // preceding regular samples already include transitions.
                    activeArmSample = null;
                    deadline = Time.realtimeSinceStartup + .8f;
                    while (Time.realtimeSinceStartup < deadline) yield return null;
                    BeginArmSample(label);
                    for (int i = 0; i < 8; i++) yield return null;
                    yield return new WaitForEndOfFrame(); Capture(label);
                }
            activeArmSample = null;
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            ExplorerInput.SetDiagnosticActions(true);
            explorer.SetViewAngles(heading, 0);
            for (int i = 0; i < 60; i++) yield return null;
            foreach (float target in new[] { 0f, -40f, -55f, -65f, -75f, -84f, -65f, -40f, 0f })
            {
                float current = Mathf.DeltaAngle(0, view.transform.localEulerAngles.x);
                float inspectedAngle = current;
                if (Mathf.Abs(current - target) > .05f) BeginArmSample("sweep-motion-" + armSamples.Count + "-" + target);
                // Measure every moving frame; inspect actual rendered triangles
                // every five degrees during entry and recovery, not just stops.
                while (Mathf.Abs(current - target) > .05f)
                {
                    current = Mathf.MoveTowards(current, target, Time.deltaTime * 40);
                    explorer.SetViewAngles(heading, current);
                    yield return null;
                    if (Mathf.Abs(current - inspectedAngle) >= 5)
                    {
                        yield return new WaitForEndOfFrame();
                        InspectSkinNearPlane(activeArmSample);
                        inspectedAngle = current;
                    }
                }
                BeginArmSample("sweep-" + armSamples.Count + "-" + target);
                for (int i = 0; i < 6; i++) yield return null;
                yield return new WaitForEndOfFrame(); Capture(activeArmSample.pose);
                activeArmSample = null;
            }
            explorer.SetViewAngles(heading, -84);
            captureFieldOfViewOverride = 95;
            for (int i = 0; i < 24; i++) yield return null;
            BeginArmSample("stand-look-up-wide");
            for (int i = 0; i < 8; i++) yield return null;
            yield return new WaitForEndOfFrame(); Capture("stand-look-up-wide");
            activeArmSample = null;
            captureFieldOfViewOverride = 0;
            view.fieldOfView = explorer.BaseFieldOfView;
        }

        private IEnumerator SurveyGeometry()
        {
            double z = -70, x = world.Sampler.RiverCenter(z) + world.Sampler.RiverHalfWidth(z) + 27;
            Vector3 start = new Vector3((float)(x - world.OriginX), world.Sampler.Height(x, z) + .12f, (float)(z - world.OriginZ));
            world.EnsureAt(start); explorer.Teleport(start);
            explorer.SelectWeapon(true); explorer.SetPaused(false);
            body.RecordReachGeometry = true;
            var samples = new List<PoseGeometry>();
            foreach (bool crouching in new[] { false, true })
                foreach (float pitch in new[] { 0f, -40f, -55f, -84f })
                {
                    ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, crouching, false);
                    ExplorerInput.SetDiagnosticActions(true);
                    explorer.SetViewAngles(0, pitch);
                    float deadline = Time.realtimeSinceStartup + 1.2f;
                    while (Time.realtimeSinceStartup < deadline) yield return null;
                    yield return new WaitForEndOfFrame();
                    samples.Add(CapturePoseGeometry("survey"));
                    Capture("survey-" + (crouching ? "crouch-" : "stand-") + -pitch);
                }
            report.poseGeometry = samples.ToArray();
            body.RecordReachGeometry = false;
        }

        private PoseGeometry CapturePoseGeometry(string label)
        {
            RifleWeapon rifle = explorer.Rifle;
            Vector3 stockPreFit = rifle.ButtstockContactPosition - rifle.GripReachAdjustment;
            Vector3 bakedContact = MeasureBakedShoulder();
            return new PoseGeometry { label = label, pitch = Mathf.DeltaAngle(0, view.transform.localEulerAngles.x),
                crouching = explorer.IsCrouching, scoped = rifle.Optic.IsRendering, closeClearance = rifle.CloseClearance,
                nearClipPlane = view.nearClipPlane,
                right = body.CaptureReachGeometry(0), left = body.CaptureReachGeometry(1),
                buttstockLocal = rifle.ButtstockContactLocal, stockRearBounds = rifle.ButtstockRearLocal,
                buttstockWorld = rifle.ButtstockContactPosition, buttstockCamera = view.transform.InverseTransformPoint(rifle.ButtstockContactPosition),
                buttstockPreFitWorld = stockPreFit, buttstockPreFitCamera = view.transform.InverseTransformPoint(stockPreFit),
                eyeWorld = view.transform.position, lensWorld = rifle.Optic.LensPosition, rifleForward = rifle.transform.forward,
                shoulderSurfaceWorld = body.ShoulderContact.Position, bakedShoulderSurfaceWorld = bakedContact,
                stockSurfaceError = Vector3.Distance(bakedContact, rifle.ButtstockContactPosition),
                skinEvaluationError = Vector3.Distance(bakedContact, body.ShoulderContact.Position),
                headTranslation = body.HeadTranslation, headTurn = body.HeadTurn, modelEyeError = body.ModelEyeError,
                cameraRadius = new Vector2(view.transform.localPosition.x, view.transform.localPosition.z).magnitude,
                eyeRelief = Vector3.Distance(view.transform.position, rifle.Optic.LensPosition), fingers = body.CaptureFingerContacts() };
        }

        private void BeginArmSample(string label)
        {
            activeArmSample = new ArmSample { pose = label };
            armSamples.Add(activeArmSample);
            previousRiflePose = explorer.transform.InverseTransformPoint(explorer.Rifle.transform.position);
            previousEyePose = view.transform.localPosition;
            previousViewPose = view.transform.rotation;
        }

        private void LateUpdate()
        {
            if (captureFieldOfViewOverride > 0) view.fieldOfView = captureFieldOfViewOverride;
            if (activeArmSample == null || body == null) return;
            if (activeArmSample.pose.StartsWith("sweep-motion-"))
            {
                float movement = Vector3.Distance(previousRiflePose, explorer.transform.InverseTransformPoint(explorer.Rifle.transform.position));
                float eyeMovement = Vector3.Distance(previousEyePose, view.transform.localPosition);
                float angle = Quaternion.Angle(previousViewPose, view.transform.rotation);
                activeArmSample.maximumPoseStep = Mathf.Max(activeArmSample.maximumPoseStep, movement);
                activeArmSample.maximumEyeStep = Mathf.Max(activeArmSample.maximumEyeStep, eyeMovement);
                if (angle > .1f)
                {
                    activeArmSample.maximumPoseStepPerDegree = Mathf.Max(activeArmSample.maximumPoseStepPerDegree, movement / angle);
                    activeArmSample.maximumEyeStepPerDegree = Mathf.Max(activeArmSample.maximumEyeStepPerDegree, eyeMovement / angle);
                }
            }
            previousRiflePose = explorer.transform.InverseTransformPoint(explorer.Rifle.transform.position);
            previousEyePose = view.transform.localPosition;
            previousViewPose = view.transform.rotation;
            for (int index = 0; index < 2; index++)
                if (body.TryGetArmPose(index, out var measured))
                {
                    var sample = activeArmSample;
                    sample.contacts++;
                    sample.upperLength = measured.UpperLength; sample.lowerLength = measured.LowerLength;
                    sample.availableReach = measured.AvailableReach;
                    sample.maximumRequestedReach = Mathf.Max(sample.maximumRequestedReach, measured.RequestedReach);
                    sample.upperError = Mathf.Max(sample.upperError, measured.UpperError);
                    sample.lowerError = Mathf.Max(sample.lowerError, measured.LowerError);
                    sample.gripError = Mathf.Max(sample.gripError, measured.GripError);
                    sample.shoulderError = Mathf.Max(sample.shoulderError, measured.ShoulderError);
                    sample.weaponAdjustment = Mathf.Max(sample.weaponAdjustment, explorer.Rifle.GripReachAdjustment.magnitude);
                    sample.barrelViewAngle = Mathf.Max(sample.barrelViewAngle,
                        Vector3.Angle(explorer.Rifle.transform.forward, view.transform.forward));
                    if (!explorer.Rifle.HasShoulderedContact)
                    {
                        float depth = explorer.Rifle.MaximumEquipmentDepth(view);
                        sample.releasedEquipmentDepth = sample.releasedShoulderContact
                            ? Mathf.Max(sample.releasedEquipmentDepth, depth) : depth;
                        sample.releasedShoulderContact = true;
                    }
                }
        }

        private void InspectMechanism()
        {
            RifleWeapon rifle = explorer.Rifle;
            report.chargingHandleX = rifle.transform.InverseTransformPoint(rifle.ChargingHandlePosition).x;
            report.ejectionX = rifle.transform.InverseTransformPoint(rifle.EjectionPosition).x;
            report.boltMinimumX = float.MaxValue; report.boltMaximumX = float.MinValue;
            foreach (MeshFilter filter in rifle.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name != "RifleBolt" || filter.sharedMesh == null) continue;
                Bounds bounds = filter.sharedMesh.bounds;
                Matrix4x4 matrix = rifle.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 point = bounds.center + Vector3.Scale(bounds.extents,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                    float x = matrix.MultiplyPoint3x4(point).x;
                    report.boltMinimumX = Mathf.Min(report.boltMinimumX, x);
                    report.boltMaximumX = Mathf.Max(report.boltMaximumX, x);
                }
            }
            report.rightSideMechanism = report.chargingHandleX > .035f && report.ejectionX > .02f
                && report.boltMinimumX > .005f && report.boltMaximumX > .04f;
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
            if (activeArmSample != null) activeArmSample.fingers = body.CaptureFingerContacts();
            if (!report.surveyOnly && (label == "aim" || label.Contains("look-") || label.StartsWith("sweep-")))
                fullPoseGeometry.Add(CapturePoseGeometry(label));
            if (activeArmSample != null && (label == "aim" || label.Contains("look-") || label.StartsWith("sweep-")))
                InspectSkinNearPlane(activeArmSample);
            string image = Path.Combine(folder, stem + "-" + label + ".png");
            if (File.Exists(image)) File.Delete(image);
            ScreenCapture.CaptureScreenshot(image);
            captures.Add(image);
        }

        private Vector3 MeasureBakedShoulder()
        {
            var contact = body.ShoulderContact;
            if (contact == null) throw new InvalidOperationException("Missing readable authored jacket shoulder contact.");
            var mesh = new Mesh { name = "Opt-in independent shoulder skin witness" };
            try
            {
                contact.Renderer.BakeMesh(mesh);
                Vector3[] vertices = mesh.vertices;
                int[] indices = contact.VertexIndices; Vector3 bary = contact.Barycentric;
                return contact.Renderer.transform.TransformPoint(vertices[indices[0]] * bary.x
                    + vertices[indices[1]] * bary.y + vertices[indices[2]] * bary.z);
            }
            finally { Destroy(mesh); }
        }

        private void InspectSkinNearPlane(ArmSample sample)
        {
            Vector3 contact = MeasureBakedShoulder();
            bool clear = explorer.Rifle.CloseClearance > .86f;
            sample.minimumCloseClearance = Mathf.Min(sample.minimumCloseClearance, explorer.Rifle.CloseClearance);
            float stockError = Vector3.Distance(contact, explorer.Rifle.ButtstockContactPosition);
            if (clear) sample.stockSurfaceError = Mathf.Max(sample.stockSurfaceError, stockError);
            else sample.blockedStockError = Mathf.Max(sample.blockedStockError, stockError);
            sample.skinEvaluationError = Mathf.Max(sample.skinEvaluationError, Vector3.Distance(contact, body.ShoulderContact.Position));
            sample.headTranslation = Mathf.Max(sample.headTranslation, body.HeadTranslation);
            sample.headTurn = Mathf.Max(sample.headTurn, body.HeadTurn);
            sample.modelEyeError = Mathf.Max(sample.modelEyeError, body.ModelEyeError);
            sample.cameraRadius = Mathf.Max(sample.cameraRadius,
                new Vector2(view.transform.localPosition.x, view.transform.localPosition.z).magnitude);
            sample.geometrySnapshots++;
            if (clear)
            {
                sample.scopeRequiredSnapshots++;
                if (explorer.Rifle.Optic.IsRendering && explorer.Rifle.Optic.EyeAlignment > .7f) sample.scopedSnapshots++;
            }
            sample.captureFieldOfView = view.fieldOfView;
            sample.captureNearClipPlane = view.nearClipPlane;
            float near = view.nearClipPlane;
            float halfY = Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad) * near;
            float halfX = halfY * view.aspect;
            var baked = new Mesh { name = "Opt-in actual posed skin camera clearance witness" };
            try
            {
                foreach (var skin in explorer.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!skin.enabled || !skin.gameObject.activeInHierarchy
                        || skin.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                    skin.BakeMesh(baked);
                    Matrix4x4 matrix = view.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                    sample.visibleSkinNearPlaneCuts += CountNearPlaneCuts(baked, matrix, near, halfX, halfY, out int checkedTriangles);
                    RendererCuts cuts = InspectRendererCuts(skin.name, baked, matrix, near);
                    sample.rendererCuts.Add(cuts);
                    sample.visibleSkinEyePlaneCuts += cuts.at1Millimetre;
                    sample.skinTrianglesChecked += checkedTriangles;
                    baked.Clear();
                }
                foreach (var filter in explorer.Rifle.GetComponentsInChildren<MeshFilter>())
                {
                    var renderer = filter.GetComponent<Renderer>();
                    if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy
                        || renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                    if (filter.sharedMesh == null || !filter.sharedMesh.isReadable)
                        throw new InvalidOperationException("Diagnostic equipment mesh must be readable: " + filter.name);
                    Matrix4x4 matrix = view.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                    sample.visibleEquipmentNearPlaneCuts += CountNearPlaneCuts(filter.sharedMesh, matrix, near, halfX, halfY, out int checkedTriangles);
                    RendererCuts cuts = InspectRendererCuts(filter.name, filter.sharedMesh, matrix, near);
                    sample.rendererCuts.Add(cuts);
                    sample.visibleEquipmentEyePlaneCuts += cuts.at1Millimetre;
                    sample.equipmentTrianglesChecked += checkedTriangles;
                }
            }
            finally { Destroy(baked); }
        }

        private RendererCuts InspectRendererCuts(string name, Mesh mesh, Matrix4x4 matrix, float near)
        {
            float tangent = Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad);
            var result = new RendererCuts { renderer = name, minimumZ = float.PositiveInfinity, maximumZ = float.NegativeInfinity };
            foreach (Vector3 vertex in mesh.vertices)
            {
                float z = matrix.MultiplyPoint3x4(vertex).z;
                result.minimumZ = Mathf.Min(result.minimumZ, z); result.maximumZ = Mathf.Max(result.maximumZ, z);
            }
            result.atNear = CountNearPlaneCuts(mesh, matrix, near, tangent * near * view.aspect, tangent * near, out _);
            result.at15Millimetres = CountNearPlaneCuts(mesh, matrix, .015f, tangent * .015f * view.aspect, tangent * .015f, out _);
            result.at1Millimetre = CountNearPlaneCuts(mesh, matrix, .001f, tangent * .001f * view.aspect, tangent * .001f, out _);
            return result;
        }

        private static int CountNearPlaneCuts(Mesh mesh, Matrix4x4 matrix, float near, float halfX, float halfY, out int checkedTriangles)
        {
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
            checkedTriangles = triangles.Length / 3;
            int cuts = 0;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                Vector2 first = default, second = default; int points = 0;
                NearIntersection(a, b, near, ref first, ref second, ref points);
                NearIntersection(b, c, near, ref first, ref second, ref points);
                NearIntersection(c, a, near, ref first, ref second, ref points);
                if (points == 2 && IntersectsNearRectangle(first, second, halfX, halfY)) cuts++;
            }
            return cuts;
        }

        private static void NearIntersection(Vector3 a, Vector3 b, float near, ref Vector2 first, ref Vector2 second, ref int points)
        {
            if ((a.z < near) == (b.z < near) || points >= 2) return;
            Vector3 point = Vector3.LerpUnclamped(a, b, (near - a.z) / (b.z - a.z));
            if (points++ == 0) first = new Vector2(point.x, point.y); else second = new Vector2(point.x, point.y);
        }

        private static bool IntersectsNearRectangle(Vector2 a, Vector2 b, float halfX, float halfY)
        {
            Vector2 delta = b - a;
            float first = 0, last = 1;
            return ClipSegment(-delta.x, a.x + halfX, ref first, ref last)
                && ClipSegment(delta.x, halfX - a.x, ref first, ref last)
                && ClipSegment(-delta.y, a.y + halfY, ref first, ref last)
                && ClipSegment(delta.y, halfY - a.y, ref first, ref last);
        }

        private static bool ClipSegment(float direction, float distance, ref float first, ref float last)
        {
            if (Mathf.Abs(direction) < .0000001f) return distance >= 0;
            float crossing = distance / direction;
            if (direction < 0) first = Mathf.Max(first, crossing); else last = Mathf.Min(last, crossing);
            return first <= last;
        }

        private bool CapturesReady()
        {
            if (captures.Count < 6) return false;
            foreach (string capture in captures)
                if (!File.Exists(capture) || new FileInfo(capture).Length <= 4096) return false;
            return true;
        }

        private bool ScopeAligned()
        {
            RifleOptic optic = explorer.Rifle.Optic;
            return explorer.IsAimingRifle && explorer.Rifle.AimBlend > .97f && optic.IsRendering
                && view.fieldOfView > optic.ScopeCamera.fieldOfView * 2
                && Mathf.Abs(view.fieldOfView - explorer.BaseFieldOfView) < .2f;
        }

        private void RecordLanding(float speed) { landings++; }
        private void OnDestroy()
        {
            if (body != null) body.RecordReachGeometry = false;
            if (captureFieldOfViewOverride > 0 && view != null && explorer != null) view.fieldOfView = explorer.BaseFieldOfView;
            if (explorer != null) explorer.Landed -= RecordLanding;
            ExplorerInput.ClearDiagnosticInput();
        }
    }
}
