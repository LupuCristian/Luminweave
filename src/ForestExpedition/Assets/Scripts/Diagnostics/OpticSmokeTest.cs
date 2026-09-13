using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ForestExpedition.Player;
using ForestExpedition.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ForestExpedition.Diagnostics
{
    /// <summary>Exercises the production optic cameras, actual lens pixels, ammo behavior and rendered swept traces.</summary>
    public sealed class OpticSmokeTest : MonoBehaviour
    {
        [Serializable] private sealed class Report
        {
            public bool passed, liveLens, magnified, playerExcluded, idleStopped, reusedTarget, destroyedTarget;
            public bool infiniteReload, finiteReload, emptyMagazineBlocks, ammoRestored, tracerFlight, tracerPixels, stateRestored;
            public int lensFrames, textureAllocations, liveTargets, baselineTargetPixels, scopedTargetPixels, traceChangedPixels;
            public float apparentMagnification, targetMotionPixels, mainFieldOfView, lensFieldOfView, traceTravel, traceDrop, seconds;
            public string error, utc; public string[] captures;
        }
        private FirstPersonExplorer explorer;
        private ForestWorld world;
        private Camera view;
        private string path;
        private bool quit;
        private Report report;
        private readonly List<GameObject> witnesses = new List<GameObject>();
        private readonly List<string> captures = new List<string>();
        private Material targetMaterial;
        private Texture2D pendingPixels;
        private float initialTimeScale;
        private IEnumerator activeChecks;
        private bool started;
        public static bool IsRequested => Array.IndexOf(Environment.GetCommandLineArgs(), "--optic-report") >= 0;

        public void Initialize(ForestWorld forest, FirstPersonExplorer player, Camera camera)
        {
            string[] args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "--optic-report");
            if (index < 0 || index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("--optic-report requires an output path.");
            path = Path.GetFullPath(args[index + 1]); Directory.CreateDirectory(Path.GetDirectoryName(path));
            quit = Array.IndexOf(args, "--quit-after-optic") >= 0;
            world = forest; explorer = player; view = camera; StartCoroutine(Run());
        }
        private IEnumerator Run()
        {
            Vector3 initial = explorer.transform.position;
            double x = initial.x + world.OriginX, z = initial.z + world.OriginZ;
            bool paused = explorer.IsPaused, selected = explorer.RifleSelected, equipped = explorer.Rifle.Optic.Equipped;
            float yaw = explorer.transform.eulerAngles.y, pitch = Mathf.DeltaAngle(0, view.transform.localEulerAngles.x);
            RifleAmmoState ammo = explorer.Rifle.CaptureAmmoState();
            initialTimeScale = Time.timeScale; float startedAt = Time.realtimeSinceStartup; started = true;
            report = new Report { utc = DateTime.UtcNow.ToString("O") };
            activeChecks = Checks();
            try
            {
                while (true)
                {
                    bool more;
                    try { more = activeChecks.MoveNext(); }
                    catch (Exception error) { report.error = error.ToString(); Debug.LogException(error); break; }
                    if (!more) break;
                    yield return activeChecks.Current;
                }
            }
            finally { DisposeChecks(); Time.timeScale = initialTimeScale; }
            ExplorerInput.ClearDiagnosticInput(); explorer.SetPaused(true); explorer.Rifle.Projectiles.Clear();
            explorer.Rifle.RestoreAmmoState(ammo); explorer.Rifle.Optic.SetEquipped(equipped); explorer.SelectWeapon(selected);
            Vector3 restored = new Vector3((float)(x - world.OriginX), initial.y, (float)(z - world.OriginZ));
            world.EnsureAt(restored); explorer.Teleport(restored); explorer.SetViewAngles(yaw, pitch);
            foreach (GameObject item in witnesses) if (item != null) Destroy(item); witnesses.Clear();
            if (targetMaterial != null) Destroy(targetMaterial);
            yield return null; yield return null;
            explorer.SetPaused(paused);
            RifleAmmoState after = explorer.Rifle.CaptureAmmoState();
            report.ammoRestored = after.ammunition == ammo.ammunition && after.reserve == ammo.reserve && after.infiniteReserve == ammo.infiniteReserve;
            report.stateRestored = explorer.IsPaused == paused && explorer.RifleSelected == selected
                && Vector3.Distance(explorer.transform.position, restored) < .04f && explorer.Rifle.Optic.Equipped == equipped;
            report.seconds = Time.realtimeSinceStartup - startedAt; report.captures = captures.ToArray();
            report.passed = string.IsNullOrEmpty(report.error) && report.liveLens && report.magnified && report.playerExcluded
                && report.idleStopped && report.reusedTarget && report.destroyedTarget && report.infiniteReload && report.finiteReload
                && report.emptyMagazineBlocks && report.ammoRestored && report.tracerFlight && report.tracerPixels && report.stateRestored;
            File.WriteAllText(path, JsonUtility.ToJson(report, true)); Debug.Log("FOREST_OPTIC passed=" + report.passed + " report=" + path);
            if (quit) Application.Quit(report.passed ? 0 : 1); enabled = false;
        }
        private IEnumerator Checks()
        {
            float deadline = Time.realtimeSinceStartup + 45;
            while ((!world.IsReady || world.PendingChunks > 0) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!world.IsReady) throw new InvalidOperationException("World did not become ready.");
            explorer.SetPaused(true); explorer.SelectWeapon(true); explorer.Rifle.Optic.SetEquipped(true);
            Vector3 position = explorer.transform.position + Vector3.up * 32;
            GameObject platform = new GameObject("Optic diagnostic standing platform"); witnesses.Add(platform);
            platform.transform.position = position - Vector3.up * .1f;
            platform.AddComponent<BoxCollider>().size = new Vector3(8, .15f, 8);
            Physics.SyncTransforms(); explorer.Teleport(position); explorer.SetViewAngles(0, 0);
            ExplorerInput.SetDiagnosticInput(Vector2.zero, Vector2.zero, false, false, false);
            ExplorerInput.SetDiagnosticActions(false); explorer.SetPaused(false);
            for (int i = 0; i < 30; i++) yield return null;
            targetMaterial = new Material(Shader.Find("HDRP/Unlit")) { name = "Optic diagnostic orange calibration target" };
            targetMaterial.SetColor("_UnlitColor", new Color(.8f, .14f, .025f));
            GameObject target = GameObject.CreatePrimitive(PrimitiveType.Cube); witnesses.Add(target);
            target.name = "Live optic calibration target"; target.transform.position = view.transform.position + view.transform.forward * 42;
            target.transform.localScale = new Vector3(.8f, 1.2f, .12f); target.GetComponent<Renderer>().sharedMaterial = targetMaterial;
            target.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            for (int i = 0; i < 6; i++) yield return null;
            yield return new WaitForEndOfFrame();
            Texture2D baseline = ScreenCapture.CaptureScreenshotAsTexture();
            PixelTarget ordinary = FindTarget(baseline, .18f); Save("peripheral", baseline); Destroy(baseline);
            ExplorerInput.SetDiagnosticActions(true);
            deadline = Time.realtimeSinceStartup + 3;
            RifleOptic optic = explorer.Rifle.Optic;
            while ((!optic.IsRendering || optic.RenderedFrames < 8 || explorer.Rifle.AimBlend < .98f) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!optic.IsRendering || optic.LensTexture == null) throw new InvalidOperationException("The physical optic never rendered a live world image.");
            yield return new WaitForEndOfFrame();
            Texture2D lensPixels = ReadLens(optic.LensTexture);
            PixelTarget scoped = FindTarget(lensPixels, .46f); Save("lens", lensPixels); Destroy(lensPixels);
            Texture2D aimed = ScreenCapture.CaptureScreenshotAsTexture(); Save("aim", aimed); Destroy(aimed);
            Vector3 lensCenter = view.WorldToScreenPoint(optic.LensPosition);
            Vector3 lensEdge = view.WorldToScreenPoint(optic.LensPosition + view.transform.up * RifleOptic.LensRadius);
            float lensDiameter = Vector2.Distance(lensCenter, lensEdge) * 2;
            report.baselineTargetPixels = ordinary.Height; report.scopedTargetPixels = scoped.Height;
            report.apparentMagnification = scoped.Height * lensDiameter / optic.LensTexture.height / Mathf.Max(ordinary.Height, 1);
            report.magnified = ordinary.Count > 12 && scoped.Count > 100 && report.apparentMagnification > 2.8f && report.apparentMagnification < 5.5f;
            report.mainFieldOfView = view.fieldOfView; report.lensFieldOfView = optic.ScopeCamera.fieldOfView;
            report.playerExcluded = (optic.ScopeCamera.cullingMask & (1 << 2)) == 0 && optic.ScopeCamera.targetTexture == optic.LensTexture;
            int frames = optic.RenderedFrames; target.transform.position += view.transform.right * .45f;
            for (int i = 0; i < 8; i++) yield return null;
            yield return new WaitForEndOfFrame(); lensPixels = ReadLens(optic.LensTexture);
            PixelTarget moved = FindTarget(lensPixels, .46f); Save("lens-moved", lensPixels); Destroy(lensPixels);
            report.targetMotionPixels = moved.Center.x - scoped.Center.x;
            report.liveLens = optic.RenderedFrames > frames && scoped.Count > 100 && moved.Count > 100 && report.targetMotionPixels > 15;

            // A second temporary component exercises actual target allocation and disposal.
            int beforeTargets = RifleOptic.LiveRenderTargets;
            GameObject resourceProbe = new GameObject("Optic resource lifecycle witness"); witnesses.Add(resourceProbe);
            resourceProbe.transform.SetPositionAndRotation(explorer.Rifle.transform.position, explorer.Rifle.transform.rotation);
            var probe = resourceProbe.AddComponent<RifleOptic>(); probe.Initialize(explorer.Rifle, explorer, view);
            for (int i = 0; i < 4; i++) yield return null;
            bool allocated = probe.HasRenderTarget && RifleOptic.LiveRenderTargets == beforeTargets + 1;
            Destroy(resourceProbe); yield return null; yield return null;
            report.destroyedTarget = allocated && RifleOptic.LiveRenderTargets == beforeTargets;
            int textureId = optic.LensTexture.GetInstanceID();
            for (int cycle = 0; cycle < 3; cycle++)
            {
                ExplorerInput.SetDiagnosticActions(false);
                for (int i = 0; i < 20; i++) yield return null;
                frames = optic.RenderedFrames;
                for (int i = 0; i < 4; i++) yield return null;
                report.idleStopped = !optic.IsRendering && optic.RenderedFrames == frames;
                if (!report.idleStopped) throw new InvalidOperationException("Unused optic kept rendering.");
                ExplorerInput.SetDiagnosticActions(true);
                deadline = Time.realtimeSinceStartup + 2;
                while (!optic.IsRendering && Time.realtimeSinceStartup < deadline) yield return null;
            }
            report.textureAllocations = optic.RenderTargetAllocations; report.liveTargets = RifleOptic.LiveRenderTargets;
            report.reusedTarget = optic.HasRenderTarget && optic.LensTexture.GetInstanceID() == textureId && optic.RenderTargetAllocations == 1 && RifleOptic.LiveRenderTargets == 1;
            report.lensFrames = optic.RenderedFrames;
            explorer.Rifle.RestoreAmmoState(new RifleAmmoState(1, 0, true));
            bool fired = explorer.Rifle.TryFire();
            deadline = Time.realtimeSinceStartup + .25f; while (Time.realtimeSinceStartup < deadline) yield return null;
            report.emptyMagazineBlocks = fired && explorer.Rifle.Ammunition == 0 && !explorer.Rifle.TryFire();
            bool reload = explorer.Rifle.BeginReload(); yield return null;
            bool hiddenReload = !optic.IsRendering;
            deadline = Time.realtimeSinceStartup + 3;
            while (explorer.Rifle.IsReloading && Time.realtimeSinceStartup < deadline) yield return null;
            report.infiniteReload = reload && hiddenReload && explorer.Rifle.Ammunition == 30 && explorer.Rifle.Reserve == 0 && explorer.Rifle.InfiniteReserve;
            explorer.Rifle.RestoreAmmoState(new RifleAmmoState(28, 1, false));
            reload = explorer.Rifle.BeginReload(); deadline = Time.realtimeSinceStartup + 3;
            while (explorer.Rifle.IsReloading && Time.realtimeSinceStartup < deadline) yield return null;
            report.finiteReload = reload && explorer.Rifle.Ammunition == 29 && explorer.Rifle.Reserve == 0 && !explorer.Rifle.BeginReload();

            ExplorerInput.SetDiagnosticActions(false); explorer.SetPaused(true); explorer.Rifle.Optic.Suspend();
            explorer.Rifle.Projectiles.Clear();
            Vector3 origin = view.transform.position + view.transform.forward * 16 - view.transform.right * 3 + Vector3.up * .3f;
            int id = explorer.Rifle.Projectiles.Launch(origin, view.transform.right * 24, 0, true);
            deadline = Time.realtimeSinceStartup + .18f; while (Time.realtimeSinceStartup < deadline) yield return null;
            report.tracerFlight = explorer.Rifle.Projectiles.TryGetState(id, out Vector3 flight, out _, out float age);
            report.traceTravel = Vector3.Distance(flight, origin); report.traceDrop = origin.y - flight.y;
            report.tracerFlight &= age > .08f && report.traceTravel > 1 && report.traceDrop > .025f;
            float timeScale = Time.timeScale; int mask = view.cullingMask;
            var cameraData = view.GetComponent<HDAdditionalCameraData>(); var aa = cameraData.antialiasing;
            Texture2D on = null, off = null;
            try
            {
                Time.timeScale = 0; cameraData.antialiasing = HDAdditionalCameraData.AntialiasingMode.FastApproximateAntialiasing;
                for (int i = 0; i < 3; i++) yield return null;
                yield return new WaitForEndOfFrame(); on = ScreenCapture.CaptureScreenshotAsTexture(); Save("visible-flight", on);
                view.cullingMask &= ~(1 << BallisticProjectileSystem.TracerLayer);
                for (int i = 0; i < 3; i++) yield return null;
                yield return new WaitForEndOfFrame(); off = ScreenCapture.CaptureScreenshotAsTexture();
                Vector3 center = view.WorldToScreenPoint(flight);
                Color32[] visible = on.GetPixels32(), hidden = off.GetPixels32();
                for (int y = Mathf.Max(0, (int)center.y - 35); y < Mathf.Min(on.height, center.y + 35); y++)
                    for (int x = Mathf.Max(0, (int)center.x - 130); x < Mathf.Min(on.width, center.x + 130); x++)
                    {
                        Color32 a = visible[y * on.width + x], b = hidden[y * on.width + x];
                        if (a.r - b.r > 18 && a.g - b.g > 10) report.traceChangedPixels++;
                    }
                report.tracerPixels = center.z > 0 && report.traceChangedPixels >= 8;
            }
            finally
            {
                Time.timeScale = timeScale; view.cullingMask = mask; cameraData.antialiasing = aa;
                if (on != null) Destroy(on); if (off != null) Destroy(off);
            }
        }
        private struct PixelTarget { public int Count, Height; public Vector2 Center; }
        private static PixelTarget FindTarget(Texture2D image, float fraction)
        {
            Color[] pixels = image.GetPixels(); int minY = image.height, maxY = -1; Vector2 sum = Vector2.zero; int count = 0;
            int lowX = (int)(image.width * (.5f - fraction)), highX = (int)(image.width * (.5f + fraction));
            int lowY = (int)(image.height * (.5f - fraction)), highY = (int)(image.height * (.5f + fraction));
            for (int y = lowY; y < highY; y++) for (int x = lowX; x < highX; x++)
            {
                Color color = pixels[y * image.width + x];
                if (color.r < .12f || color.r < color.g * 1.7f + .045f || color.r < color.b * 2 + .045f) continue;
                count++; sum += new Vector2(x, y); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
            return new PixelTarget { Count = count, Height = maxY >= minY ? maxY - minY + 1 : 0, Center = count > 0 ? sum / count : Vector2.zero };
        }
        private Texture2D ReadLens(RenderTexture texture)
        {
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = texture;
                pendingPixels = new Texture2D(texture.width, texture.height, TextureFormat.RGBAFloat, false, true);
                pendingPixels.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0); pendingPixels.Apply();
                Texture2D result = pendingPixels; pendingPixels = null; return result;
            }
            finally { RenderTexture.active = previous; }
        }
        private void Save(string label, Texture2D image)
        {
            string output = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + "-" + label + ".png");
            if (image.format == TextureFormat.RGBAFloat)
            {
                var copy = new Texture2D(image.width, image.height, TextureFormat.RGBA32, false);
                Color[] colors = image.GetPixels(); for (int i = 0; i < colors.Length; i++) colors[i] = colors[i].gamma;
                copy.SetPixels(colors); copy.Apply(); File.WriteAllBytes(output, copy.EncodeToPNG()); Destroy(copy);
            }
            else File.WriteAllBytes(output, image.EncodeToPNG());
            captures.Add(output);
        }
        private void OnDestroy()
        {
            DisposeChecks();
            if (started) { Time.timeScale = initialTimeScale; ExplorerInput.ClearDiagnosticInput(); }
            if (pendingPixels != null) Destroy(pendingPixels);
            foreach (GameObject item in witnesses) if (item != null) Destroy(item);
            if (targetMaterial != null) Destroy(targetMaterial);
        }
        private void DisposeChecks()
        {
            IEnumerator checks = activeChecks; activeChecks = null;
            (checks as IDisposable)?.Dispose();
        }
    }
}
