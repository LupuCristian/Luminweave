using System;
using System.Collections;
using System.IO;
using ForestExpedition.UI;
using ForestExpedition.World;
using UnityEngine;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Opt-in native screenshots and timing samples; absent from the ordinary play loop.</summary>
    public sealed class ExpeditionCapture : MonoBehaviour
    {
        [Serializable]
        private sealed class Metrics
        {
            public int chunks, trees, width, height, sampledFrames;
            public int regenerationTrees, understoryInstances;
            public int fish, birds, deer, livingAnimals;
            public float averageFps;
            public string graphicsDevice;
            public string graphicsApi;
            public bool captureExists, submerged;
            public Vector3 cameraPosition;
            public double globalCameraX, globalCameraZ;
            public int generationVersion;
            public double geographyBlend;
            public float audioOutputRms, audioOutputPeak;
            public int audioSources, playingAudioSources;
            public int recordedAudioFound, recordedAudioLoaded;
            public AudioClipMetrics[] environmentalAudio;
        }

        [Serializable]
        private sealed class AudioClipMetrics
        {
            public string resource, loadState, loadType;
            public int samples, channels, frequency;
            public float seconds, decodedRms;
            public bool exists, pcmSampled;
        }

        private const int SampleFrames = 120;
        public static bool IsRequested => Array.IndexOf(Environment.GetCommandLineArgs(), "--capture") >= 0;

        public void Initialize(ForestWorld world, ExplorerHud hud, Camera view)
        {
            if (world == null || hud == null || view == null) throw new ArgumentNullException("Capture dependencies");
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "--capture");
            if (index < 0 || index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("--capture requires an output image path.");
            string path = Path.GetFullPath(args[index + 1]);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            StartCoroutine(Capture(world, hud, view, path, args));
        }

        private IEnumerator Capture(ForestWorld world, ExplorerHud hud, Camera view, string path, string[] args)
        {
            bool showHud = hud.enabled;
            Vector3 initialCameraPosition = view.transform.localPosition;
            Quaternion initialCameraRotation = view.transform.localRotation;
            int initialCullingMask = view.cullingMask;
            float initialFieldOfView = view.fieldOfView;
            hud.enabled = Array.IndexOf(args, "--capture-ui") >= 0;
            while (world.PendingChunks > 0) yield return null;
            int viewOption = Array.IndexOf(args, "--view");
            string selectedView = viewOption >= 0 && viewOption + 1 < args.Length ? args[viewOption + 1] : string.Empty;
            if (selectedView == "deer" || selectedView == "raven" || selectedView == "trout" || selectedView == "rabbit")
            {
                WildlifeKind kind = selectedView == "deer" ? WildlifeKind.Deer
                    : selectedView == "raven" ? WildlifeKind.Raven : selectedView == "rabbit" ? WildlifeKind.Rabbit : WildlifeKind.Trout;
                var population = FindFirstObjectByType<WildlifePopulation>();
                if (population != null && population.TryGetShowcase(kind, out Vector3 focus, out Vector3 position))
                {
                    view.transform.position = position;
                    view.transform.LookAt(focus);
                    view.fieldOfView = 50;
                    view.cullingMask &= ~(1 << 2);
                }
                else Debug.LogWarning("No living actor available for capture: " + selectedView);
            }
            for (int i = 0; i < 180; i++) yield return null;
            Debug.Log("FOREST_RENDER sunShadows=" + RenderSettings.sun.shadows + " fov=" + view.fieldOfView);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            for (int i = 0; i < 8; i++) yield return null;
            float frameTime = 0;
            var audioBuffer = new float[512];
            double audioEnergy = 0;
            float audioPeak = 0;
            for (int i = 0; i < SampleFrames; i++)
            {
                frameTime += Time.unscaledDeltaTime;
                AudioListener.GetOutputData(audioBuffer, 0);
                foreach (float sample in audioBuffer)
                {
                    audioEnergy += sample * sample;
                    audioPeak = Mathf.Max(audioPeak, Mathf.Abs(sample));
                }
                yield return null;
            }
            var metrics = new Metrics
            {
                chunks = world.LoadedChunks, trees = world.TotalTreeCount, width = Screen.width, height = Screen.height,
                sampledFrames = SampleFrames, averageFps = Mathf.Round(SampleFrames / frameTime * 10) / 10,
                graphicsDevice = SystemInfo.graphicsDeviceName, graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                submerged = view.transform.position.y < WorldSampler.WaterLevel && world.HeightAt(view.transform.position) < WorldSampler.WaterLevel,
                cameraPosition = view.transform.position, captureExists = File.Exists(path),
                globalCameraX = view.transform.position.x + world.OriginX, globalCameraZ = view.transform.position.z + world.OriginZ,
                generationVersion = world.Sampler.GenerationVersion,
                geographyBlend = world.Sampler.GenerationBlend(view.transform.position.z + world.OriginZ),
                audioOutputRms = (float)Math.Sqrt(audioEnergy / (SampleFrames * audioBuffer.Length)),
                audioOutputPeak = audioPeak,
                environmentalAudio = SampleEnvironmentalAudio()
            };
            var sources = FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
            foreach (TerrainChunk chunk in FindObjectsByType<TerrainChunk>(FindObjectsSortMode.None))
            { metrics.regenerationTrees += chunk.RegenerationCount; metrics.understoryInstances += chunk.UnderstoryInstanceCount; }
            metrics.audioSources = sources.Length;
            foreach (AudioSource source in sources) if (source.isPlaying) metrics.playingAudioSources++;
            foreach (AudioClipMetrics recording in metrics.environmentalAudio)
            {
                if (recording.exists) metrics.recordedAudioFound++;
                if (recording.loadState == nameof(AudioDataLoadState.Loaded)) metrics.recordedAudioLoaded++;
            }
            var wildlife = FindFirstObjectByType<WildlifePopulation>();
            if (wildlife != null)
            {
                metrics.fish = wildlife.FishCount;
                metrics.birds = wildlife.BirdCount;
                metrics.deer = wildlife.DeerCount;
                metrics.livingAnimals = wildlife.LivingCount;
                wildlife.ReleaseShowcase();
            }
            string json = JsonUtility.ToJson(metrics, true);
            File.WriteAllText(Path.ChangeExtension(path, ".json"), json);
            Debug.Log("FOREST_CAPTURE " + path + " " + json);
            view.transform.localPosition = initialCameraPosition;
            view.transform.localRotation = initialCameraRotation;
            view.cullingMask = initialCullingMask;
            view.fieldOfView = initialFieldOfView;
            hud.enabled = showHud;
            if (Array.IndexOf(args, "--quit-after-capture") >= 0) Application.Quit();
            enabled = false;
        }

        private static AudioClipMetrics[] SampleEnvironmentalAudio()
        {
            string[] names = { "rain_light", "rain_heavy", "canopy_wind", "river_current", "distant_thunder", "tree_creak" };
            var reports = new AudioClipMetrics[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                string path = "ForestAudio/" + names[i];
                var clip = Resources.Load<AudioClip>(path);
                var report = new AudioClipMetrics { resource = path, exists = clip != null };
                reports[i] = report;
                if (clip == null) continue;
                report.loadState = clip.loadState.ToString();
                report.loadType = clip.loadType.ToString();
                report.samples = clip.samples;
                report.channels = clip.channels;
                report.frequency = clip.frequency;
                report.seconds = clip.length;
                // Streaming clips cannot expose PCM through GetData; listener RMS above still verifies their mix.
                if (clip.loadType != AudioClipLoadType.DecompressOnLoad || clip.loadState != AudioDataLoadState.Loaded) continue;
                int sampleFrames = Math.Min(4096, clip.samples);
                var decoded = new float[sampleFrames * clip.channels];
                double energy = 0;
                bool valid = true;
                for (int section = 1; section <= 3; section++)
                {
                    int offset = Math.Min(clip.samples - sampleFrames, clip.samples * section / 4);
                    if (!clip.GetData(decoded, offset)) { valid = false; break; }
                    foreach (float sample in decoded) energy += sample * sample;
                }
                report.pcmSampled = valid;
                if (valid) report.decodedRms = (float)Math.Sqrt(energy / (decoded.Length * 3));
            }
            return reports;
        }
    }
}
