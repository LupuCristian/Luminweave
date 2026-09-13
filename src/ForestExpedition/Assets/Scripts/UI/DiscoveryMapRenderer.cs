using System;
using ForestExpedition.World;
using UnityEngine;

namespace ForestExpedition.UI
{
    /// <summary>A bounded terrain chart texture over sparse, persistent discovery.</summary>
    public sealed class DiscoveryMapRenderer : IDisposable
    {
        private const int Resolution = 224;
        private readonly Color32[] pixels = new Color32[Resolution * Resolution];
        private Texture2D texture;
        private double centerX, centerZ;
        private const double MinimumSpan = 256, MaximumInteractiveSpan = 3e9;
        private double span = 768;
        private bool dirty = true;
        private int revision = -1;
        public double SpanMeters => span;
        public double CenterX => centerX;
        public double CenterZ => centerZ;
        public int TextureCount => texture != null ? 1 : 0;
        public int DiscoveredPixels { get; private set; }

        public void CenterOn(double x, double z)
        { ValidateCoordinate(x); ValidateCoordinate(z); centerX = x; centerZ = z; dirty = true; }

        /// <summary>Opening the chart fits known terrain; later zoom and pan leave this chosen framing under user control.</summary>
        public void FitToDiscovery(ExplorationMap discovery, double playerX, double playerZ)
        {
            if (discovery == null) throw new ArgumentNullException(nameof(discovery));
            ValidateCoordinate(playerX); ValidateCoordinate(playerZ);
            if (!discovery.TryGetDiscoveredBounds(out DiscoveredBounds bounds))
            { centerX = playerX; centerZ = playerZ; span = MinimumSpan; dirty = true; return; }
            double minX = Math.Min(bounds.MinX, playerX), minZ = Math.Min(bounds.MinZ, playerZ);
            double maxX = Math.Max(bounds.MaxX, playerX), maxZ = Math.Max(bounds.MaxZ, playerZ);
            double extent = Math.Max(maxX - minX, maxZ - minZ);
            double padding = Math.Max(ExplorationMap.CellSize * 2, extent * 0.1);
            centerX = minX + (maxX - minX) * 0.5; centerZ = minZ + (maxZ - minZ) * 0.5;
            // Fit is intentionally not capped: a long saved expedition must not lose its
            // discovered bounds simply because an older chart had an 8 km zoom limit.
            span = Math.Max(MinimumSpan, extent + padding * 2); dirty = true;
        }

        public void Zoom(float factor)
        {
            if (!float.IsFinite(factor) || factor <= 0) throw new ArgumentOutOfRangeException(nameof(factor));
            span = Math.Max(MinimumSpan, Math.Min(Math.Max(MaximumInteractiveSpan, span), span * factor)); dirty = true;
        }
        public void Pan(Vector2 pixelsDelta, Rect panel)
        {
            if (panel.width <= 0 || panel.height <= 0 || !float.IsFinite(pixelsDelta.x) || !float.IsFinite(pixelsDelta.y)) return;
            centerX -= pixelsDelta.x / panel.width * span;
            centerZ += pixelsDelta.y / panel.height * span;
            centerX = Math.Max(-1e12, Math.Min(1e12, centerX)); centerZ = Math.Max(-1e12, Math.Min(1e12, centerZ));
            dirty = true;
        }

        public void Draw(Rect panel, WorldSampler sampler, ExplorationMap discovery)
        {
            if (texture == null)
            {
                texture = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false, true)
                    { name = "Discovered terrain chart", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                dirty = true;
            }
            if (dirty || revision != discovery.Revision)
            {
                DiscoveredPixels = 0;
                for (int y = 0; y < Resolution; y++)
                    for (int x = 0; x < Resolution; x++)
                    {
                        double gx = centerX + ((x + 0.5) / Resolution - 0.5) * span;
                        double gz = centerZ + ((y + 0.5) / Resolution - 0.5) * span;
                        Color color;
                        if (!discovery.IsDiscovered(gx, gz))
                            color = (x % 28 == 0 || y % 28 == 0) ? new Color(0.09f, 0.12f, 0.12f) : new Color(0.055f, 0.073f, 0.075f);
                        else
                        {
                            DiscoveredPixels++;
                            float height = sampler.Height(gx, gz);
                            if (height < 0) color = Color.Lerp(new Color(0.12f, 0.24f, 0.28f), new Color(0.25f, 0.42f, 0.45f), Mathf.Clamp01((height + 4) / 4));
                            else
                            {
                                color = Color.Lerp(new Color(0.30f, 0.35f, 0.26f), new Color(0.57f, 0.56f, 0.40f), Mathf.Clamp01(height / 16));
                                float gradient = sampler.Height(gx - 3, gz + 3) - height;
                                color *= Mathf.Clamp(1 + gradient * 0.15f, 0.65f, 1.2f);
                                if (height % 2 < 0.13f) color *= 0.78f;
                            }
                        }
                        pixels[y * Resolution + x] = color;
                    }
                texture.SetPixels32(pixels); texture.Apply(false, false); dirty = false; revision = discovery.Revision;
            }
            GUI.DrawTexture(panel, texture, ScaleMode.StretchToFill);
        }

        public Vector2 ToPanel(double globalX, double globalZ, Rect panel) => new Vector2(
            panel.x + (float)((globalX - centerX) / span + 0.5) * panel.width,
            panel.y + (float)(0.5 - (globalZ - centerZ) / span) * panel.height);

        public void Dispose() { if (texture != null) UnityEngine.Object.Destroy(texture); texture = null; }
        private static void ValidateCoordinate(double value)
        { if (!double.IsFinite(value) || Math.Abs(value) > 1e12) throw new ArgumentOutOfRangeException(nameof(value)); }
    }
}
