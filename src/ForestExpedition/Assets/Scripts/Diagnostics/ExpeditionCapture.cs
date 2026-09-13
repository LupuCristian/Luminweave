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
            public int fish, birds, deer, livingAnimals;
            public float averageFps;
            public string graphicsDevice;
            public string graphicsApi;
            public bool captureExists, submerged;
            public Vector3 cameraPosition;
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
            hud.enabled = Array.IndexOf(args, "--capture-ui") >= 0;
            while (world.PendingChunks > 0) yield return null;
            for (int i = 0; i < 180; i++) yield return null;
            Debug.Log("FOREST_RENDER sunShadows=" + RenderSettings.sun.shadows + " fov=" + view.fieldOfView);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            for (int i = 0; i < 8; i++) yield return null;
            float frameTime = 0;
            for (int i = 0; i < SampleFrames; i++) { frameTime += Time.unscaledDeltaTime; yield return null; }
            var metrics = new Metrics
            {
                chunks = world.LoadedChunks, trees = world.TotalTreeCount, width = Screen.width, height = Screen.height,
                sampledFrames = SampleFrames, averageFps = Mathf.Round(SampleFrames / frameTime * 10) / 10,
                graphicsDevice = SystemInfo.graphicsDeviceName, graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                submerged = view.transform.position.y < WorldSampler.WaterLevel && world.HeightAt(view.transform.position) < WorldSampler.WaterLevel,
                cameraPosition = view.transform.position, captureExists = File.Exists(path)
            };
            var wildlife = FindFirstObjectByType<WildlifePopulation>();
            if (wildlife != null)
            {
                metrics.fish = wildlife.FishCount;
                metrics.birds = wildlife.BirdCount;
                metrics.deer = wildlife.DeerCount;
                metrics.livingAnimals = wildlife.LivingCount;
            }
            string json = JsonUtility.ToJson(metrics, true);
            File.WriteAllText(Path.ChangeExtension(path, ".json"), json);
            Debug.Log("FOREST_CAPTURE " + path + " " + json);
            hud.enabled = showHud;
            if (Array.IndexOf(args, "--quit-after-capture") >= 0) Application.Quit();
            enabled = false;
        }
    }
}
