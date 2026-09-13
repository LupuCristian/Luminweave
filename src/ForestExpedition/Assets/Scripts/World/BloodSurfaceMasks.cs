using UnityEngine;

namespace ForestExpedition.World
{
    /// <summary>Deterministic liquid opacity and clot variation; the decal keeps the receiving surface's detail.</summary>
    internal static class BloodSurfaceMasks
    {
        public static Texture2D Create(bool wound)
        {
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
            {
                name = wound ? "Clotted puncture and soaked fur opacity" : "Liquid stain and satellite drop opacity",
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2 - 1, v = (y + 0.5f) / size * 2 - 1;
                    float coarse = Mathf.PerlinNoise(u * 5.3f + 19, v * 5.3f + 43);
                    float grain = Mathf.PerlinNoise(u * 52 + 51, v * 52 + 97);
                    float pores = Mathf.PerlinNoise(u * 115 + 101, v * 115 + 31);
                    float distance, alpha, clot;
                    if (wound)
                    {
                        float warp = (coarse - 0.5f) * 0.15f;
                        distance = Ellipse(u + warp, v, 0, 0.06f, 0.40f, 0.47f);
                        // A narrow descending bleed joins an asymmetric soaked region.
                        distance = Mathf.Min(distance, Ellipse(u, v, -0.075f, -0.42f, 0.075f, 0.39f));
                        distance += (grain - 0.5f) * 0.075f;
                        float film = Mathf.Clamp01((0.09f - distance) * 7);
                        float wet = Mathf.Clamp01(-distance * 35);
                        float fibres = Mathf.PerlinNoise(u * 110 + 11, v * 13 + 61);
                        alpha = Mathf.Max(film * Mathf.Lerp(0.2f, 0.78f, fibres), wet * Mathf.Lerp(0.97f, 1, grain));
                        float tear = Ellipse(u + (coarse - 0.5f) * 0.09f, v, 0.025f, 0.06f, 0.115f, 0.23f);
                        clot = Mathf.Clamp01(-tear * 22) * Mathf.Lerp(0.65f, 1, pores);
                    }
                    else
                    {
                        distance = Ellipse(u, v, 0, 0, 0.45f, 0.39f);
                        distance = Mathf.Min(distance, Ellipse(u, v, 0.30f, 0.02f, 0.20f, 0.23f));
                        distance = Mathf.Min(distance, Ellipse(u, v, -0.18f, -0.27f, 0.22f, 0.18f));
                        distance += (coarse - 0.5f) * 0.09f + (grain - 0.5f) * 0.027f;
                        // Small separated droplets have rounded edges, never mesh-shaped spikes.
                        distance = Mathf.Min(distance, Ellipse(u, v, -0.66f, 0.33f, 0.065f, 0.052f));
                        distance = Mathf.Min(distance, Ellipse(u, v, 0.40f, -0.61f, 0.041f, 0.065f));
                        distance = Mathf.Min(distance, Ellipse(u, v, 0.57f, 0.39f, 0.030f, 0.026f));
                        distance = Mathf.Min(distance, Ellipse(u, v, -0.42f, -0.64f, 0.024f, 0.021f));
                        float pooled = Mathf.Clamp01(-distance * 60);
                        float absorbed = Mathf.Clamp01((0.035f - distance) * 18) * Mathf.Lerp(0.1f, 0.5f, pores);
                        alpha = Mathf.Max(absorbed, pooled * Mathf.Lerp(0.98f, 1, grain));
                        clot = Mathf.Clamp01((coarse - 0.42f) * 3) * Mathf.Lerp(0.3f, 0.85f, pores);
                    }
                    // Keep the boundary transparent even at lower mips or beyond projected skin UVs.
                    alpha *= Mathf.Clamp01((0.98f - Mathf.Max(Mathf.Abs(u), Mathf.Abs(v))) * 40);
                    float pigment = Mathf.Lerp(0.76f, 1, grain) * Mathf.Lerp(1, 0.26f, clot);
                    pixels[y * size + x] = new Color(pigment, Mathf.Lerp(0.36f, 0.12f, clot),
                        Mathf.Lerp(0.25f, 0.10f, clot), alpha);
                }
            texture.SetPixels(pixels); texture.Apply(true, true); return texture;
        }

        private static float Ellipse(float x, float y, float centerX, float centerY, float radiusX, float radiusY)
        {
            float u = (x - centerX) / radiusX, v = (y - centerY) / radiusY;
            return (Mathf.Sqrt(u * u + v * v) - 1) * Mathf.Min(radiusX, radiusY);
        }
    }
}
