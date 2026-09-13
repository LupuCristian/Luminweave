using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ForestExpedition.Player;
using ForestExpedition.Rendering;
using ForestExpedition.World;
using UnityEngine;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Measures real recorded-source timing/filtering and registry limits against physical blocker witnesses.</summary>
    public sealed class AcousticSmokeTest : MonoBehaviour
    {
        [Serializable] private sealed class Report
        {
            public bool passed, recordedOutput, delayedArrival, occludedOutput, recoveredOutput, cancelledBeforeArrival, boundedQueries, boundedRegistry, resourcesReleased, stateRestored;
            public float nearOnset, distantOnset, measuredDelay, expectedDelay, openHighFrequency, blockedHighFrequency, recoveredHighFrequency;
            public float openRms, blockedRms, recoveredRms, openCutoff, blockedCutoff, seconds;
            public int peakQueries, registryAtCapacity, registryBefore, registryAfter, overflowEvents;
            public string utc, error;
            public ReflectionSmokeResult reflections;
        }
        private Camera view;
        private FirstPersonExplorer explorer;
        private ForestWorld world;
        private ForestAcoustics acoustics;
        private readonly List<GameObject> witnesses = new List<GameObject>();
        private IEnumerator activeChecks;
        private Report report;
        private AudioClip recording;
        private AcousticEmitter currentEmitter;
        private AcousticOutputProbe currentProbe;
        private string path;
        private bool quit;
        public static bool IsRequested => Array.IndexOf(Environment.GetCommandLineArgs(), "--acoustic-report") >= 0;

        public void Initialize(ForestWorld forest, FirstPersonExplorer player, Camera camera)
        {
            string[] args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "--acoustic-report");
            if (index < 0 || index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("--acoustic-report requires a path.");
            path = Path.GetFullPath(args[index + 1]); Directory.CreateDirectory(Path.GetDirectoryName(path));
            quit = Array.IndexOf(args, "--quit-after-acoustic") >= 0;
            world = forest; explorer = player; view = camera; acoustics = ForestAcoustics.Current;
            StartCoroutine(Run());
        }
        private IEnumerator Run()
        {
            Vector3 initial = explorer.transform.position; bool paused = explorer.IsPaused;
            double initialX = initial.x + world.OriginX, initialZ = initial.z + world.OriginZ;
            float started = Time.realtimeSinceStartup;
            report = new Report { utc = DateTime.UtcNow.ToString("O") };
            activeChecks = Checks();
            try
            {
                while (true)
                {
                    bool more;
                    try { more = activeChecks.MoveNext(); }
                    catch (Exception error) { report.error = error.ToString(); Debug.LogException(error); break; }
                    if (!more) break; yield return activeChecks.Current;
                }
            }
            finally { DisposeChecks(); }
            foreach (GameObject item in witnesses) if (item != null) Destroy(item); witnesses.Clear();
            yield return null; yield return null;
            report.registryAfter = acoustics != null ? acoustics.RegisteredEmitters : -1;
            report.resourcesReleased = report.registryAfter == report.registryBefore;
            Vector3 restore = new Vector3((float)(initialX - world.OriginX), initial.y, (float)(initialZ - world.OriginZ));
            world.EnsureAt(restore); explorer.Teleport(restore); explorer.SetPaused(paused);
            report.stateRestored = explorer.IsPaused == paused && Vector3.Distance(explorer.transform.position, restore) < .03f;
            report.seconds = Time.realtimeSinceStartup - started;
            report.passed = string.IsNullOrEmpty(report.error) && report.recordedOutput && report.delayedArrival
                && report.occludedOutput && report.recoveredOutput && report.cancelledBeforeArrival && report.boundedQueries
                && report.boundedRegistry && report.resourcesReleased && report.stateRestored
                && report.reflections != null && report.reflections.passed;
            File.WriteAllText(path, JsonUtility.ToJson(report, true)); Debug.Log("FOREST_ACOUSTIC passed=" + report.passed + " report=" + path);
            if (quit) Application.Quit(report.passed ? 0 : 1); enabled = false;
        }

        private IEnumerator Checks()
        {
            if (acoustics == null) throw new InvalidOperationException("The production acoustic listener is absent.");
            float deadline = Time.realtimeSinceStartup + 40;
            while ((!world.IsReady || world.PendingChunks > 0) && Time.realtimeSinceStartup < deadline) yield return null;
            explorer.SetPaused(true); explorer.Teleport(explorer.transform.position + Vector3.up * 32);
            yield return null;
            recording = Resources.Load<AudioClip>("WeaponAudio/report03");
            if (recording == null) throw new InvalidOperationException("The recorded acoustic witness is absent.");
            recording.LoadAudioData();
            while (recording.loadState == AudioDataLoadState.Loading) yield return null;
            report.registryBefore = acoustics.RegisteredEmitters;
            Vector3 origin = view.transform.position;
            Vector3 axis = view.transform.forward;
            CreateProbe(origin + axis, "Near recorded arrival");
            currentProbe.Begin(); currentEmitter.Play(recording, .35f);
            deadline = Time.realtimeSinceStartup + .7f; while (Time.realtimeSinceStartup < deadline) yield return null;
            currentProbe.Finish(); report.nearOnset = currentProbe.FirstSignalSeconds;
            bool nearHeard = currentProbe.HeardSignal;
            currentEmitter.Stop();

            CreateProbe(origin + axis * 60, "Distant clear recorded arrival");
            currentProbe.Begin(); currentEmitter.Play(recording, .35f);
            deadline = Time.realtimeSinceStartup + .85f; while (Time.realtimeSinceStartup < deadline) yield return null;
            currentProbe.Finish(); report.distantOnset = currentProbe.FirstSignalSeconds;
            report.openRms = currentProbe.Rms; report.openHighFrequency = currentProbe.HighFrequencyRatio; report.openCutoff = currentEmitter.CurrentCutoff;
            report.expectedDelay = 60 / ForestAcoustics.SoundSpeed;
            report.measuredDelay = report.distantOnset - report.nearOnset;
            report.recordedOutput = nearHeard && currentProbe.HeardSignal && currentProbe.Peak > .03f && currentProbe.Peak < 1;
            AudioSettings.GetDSPBufferSize(out int buffer, out _);
            float tolerance = buffer * 2f / AudioSettings.outputSampleRate + .03f;
            report.delayedArrival = report.measuredDelay > .1f && Mathf.Abs(report.measuredDelay - report.expectedDelay) < tolerance;
            currentEmitter.Stop();

            GameObject blocker = new GameObject("Acoustic stone barrier"); witnesses.Add(blocker);
            blocker.transform.SetPositionAndRotation(origin + axis * 30, Quaternion.LookRotation(axis));
            blocker.AddComponent<BoxCollider>().size = new Vector3(8, 8, .5f); Physics.SyncTransforms();
            CreateProbe(origin + axis * 60, "Distant obstructed recorded arrival");
            currentProbe.Begin(); currentEmitter.Play(recording, .35f);
            deadline = Time.realtimeSinceStartup + .85f; while (Time.realtimeSinceStartup < deadline) yield return null;
            currentProbe.Finish(); report.blockedRms = currentProbe.Rms; report.blockedHighFrequency = currentProbe.HighFrequencyRatio;
            report.blockedCutoff = currentEmitter.CurrentCutoff;
            report.occludedOutput = currentProbe.HeardSignal && report.blockedRms < report.openRms * .8f
                && report.blockedHighFrequency < report.openHighFrequency * .70f && report.blockedCutoff < report.openCutoff * .4f;
            currentEmitter.Stop(); blocker.SetActive(false); Physics.SyncTransforms();

            CreateProbe(origin + axis * 60, "Restored clear recorded arrival");
            currentProbe.Begin(); currentEmitter.Play(recording, .35f);
            deadline = Time.realtimeSinceStartup + .85f; while (Time.realtimeSinceStartup < deadline) yield return null;
            currentProbe.Finish(); report.recoveredRms = currentProbe.Rms; report.recoveredHighFrequency = currentProbe.HighFrequencyRatio;
            report.recoveredOutput = currentProbe.HeardSignal && report.recoveredRms > report.blockedRms * 1.3f
                && report.recoveredHighFrequency > report.blockedHighFrequency * 1.3f;
            currentEmitter.Stop();

            CreateProbe(origin + axis * 90, "Cancelled pending recorded arrival");
            currentProbe.Begin(); currentEmitter.Play(recording, .35f); currentEmitter.Stop();
            deadline = Time.realtimeSinceStartup + .45f; while (Time.realtimeSinceStartup < deadline) yield return null;
            currentProbe.Finish(); report.cancelledBeforeArrival = !currentProbe.HeardSignal && !currentEmitter.Pending && !currentEmitter.Source.isPlaying;

            using (var reflections = new ReflectionSmokeChecks(world, explorer, view, acoustics))
            {
                report.reflections = reflections.Result;
                IEnumerator checks = reflections.Run();
                while (checks.MoveNext()) yield return checks.Current;
            }
            origin = view.transform.position; axis = view.transform.forward;

            int overflows = acoustics.RegistryOverflows;
            for (int i = 0; i < ForestAcoustics.EmitterCapacity + 3; i++)
            {
                AcousticEmitter emitter = CreateEmitter(origin + axis * 55 + view.transform.right * ((i % 9) - 4), "Acoustic capacity witness " + i);
                emitter.Play(recording, .002f); emitter.Source.loop = true;
            }
            deadline = Time.realtimeSinceStartup + .4f; while (Time.realtimeSinceStartup < deadline) yield return null;
            report.registryAtCapacity = acoustics.RegisteredEmitters; report.overflowEvents = acoustics.RegistryOverflows - overflows;
            report.boundedRegistry = report.registryAtCapacity == ForestAcoustics.EmitterCapacity && report.overflowEvents > 0;
            report.peakQueries = acoustics.PeakRaycastsPerFrame;
            report.boundedQueries = report.peakQueries > 0 && report.peakQueries <= ForestAcoustics.MaximumRaycastsPerFrame;
        }

        private AcousticEmitter CreateEmitter(Vector3 point, string name)
        {
            var node = new GameObject(name); witnesses.Add(node); node.transform.position = point;
            var source = node.AddComponent<AudioSource>(); source.playOnAwake = false; source.spatialBlend = 1;
            // Equal reference gain isolates propagation delay/filtering from distance-volume rolloff.
            source.minDistance = 100; source.maxDistance = 200; source.dopplerLevel = 0;
            var emitter = node.AddComponent<AcousticEmitter>(); emitter.Initialize(source); return emitter;
        }
        private void CreateProbe(Vector3 point, string name)
        {
            currentEmitter = CreateEmitter(point, name);
            // Added after the native low-pass component, so this observes its actual output.
            currentProbe = currentEmitter.gameObject.AddComponent<AcousticOutputProbe>();
        }
        private void DisposeChecks()
        { IEnumerator checks = activeChecks; activeChecks = null; (checks as IDisposable)?.Dispose(); }
        private void OnDestroy()
        {
            DisposeChecks(); foreach (GameObject item in witnesses) if (item != null) Destroy(item);
        }
    }
}
