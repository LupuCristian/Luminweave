using System;

namespace ForestExpedition.World
{
    /// <summary>Continuous, seed-stable world data. Independent of Unity and tile lifetime.</summary>
    public sealed class WorldSampler
    {
        public const float WaterLevel = 0f;
        public readonly int Seed;

        public WorldSampler(int seed) { Seed = seed; }

        public double RiverCenter(double z)
        {
            return Math.Sin(z * 0.012) * 35.0 + Math.Sin(z * 0.035 + 0.45) * 7.0;
        }

        public double RiverHalfWidth(double z) { return 10.5 + Math.Sin(z * 0.017) * 2.8; }

        public float Height(double x, double z)
        {
            double distance = Math.Abs(x - RiverCenter(z)) + (Noise(x * 0.075, z * 0.075, 97) - 0.5) * 2.3;
            double width = RiverHalfWidth(z);
            double bank = Smooth((distance - width + 2.0) / 42.0);
            double rolling = Noise(x * 0.006, z * 0.006, 19) * 7.0
                           + Noise(x * 0.021, z * 0.021, 43) * 3.0
                           + Noise(x * 0.076, z * 0.076, 71) * 0.8;
            double hill = 5.0 + rolling;
            double bed = -3.8 + Noise(x * 0.08, z * 0.08, 31) * 0.4;
            double micro = Noise(x * 0.42, z * 0.42, 211) * 0.09;
            return (float)(bed + (hill - bed) * bank + micro * bank);
        }

        public float Slope(double x, double z)
        {
            double dx = (Height(x + 0.6, z) - Height(x - 0.6, z)) / 1.2;
            double dz = (Height(x, z + 0.6) - Height(x, z - 0.6)) / 1.2;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        public float ForestDensity(double x, double z)
        {
            return (float)(0.42 + Noise(x * 0.018, z * 0.018, 311) * 0.5);
        }

        public float[,] SampleChunk(int chunkX, int chunkZ, int size, int resolution, float terrainBase, float terrainHeight)
        {
            if (size <= 0 || resolution < 2 || terrainHeight <= 0) throw new ArgumentOutOfRangeException(nameof(resolution));
            var result = new float[resolution, resolution];
            double startX = (double)chunkX * size, startZ = (double)chunkZ * size;
            for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++)
                    result[z, x] = (Height(startX + x * size / (double)(resolution - 1),
                        startZ + z * size / (double)(resolution - 1)) - terrainBase) / terrainHeight;
            return result;
        }

        public float Random01(int x, int z, uint salt)
        {
            uint value;
            unchecked
            {
                value = (uint)x * 374761393u + (uint)z * 668265263u + (uint)Seed * 1274126177u + salt;
                value = (value ^ (value >> 13)) * 1274126177u;
                value ^= value >> 16;
            }
            return (value & 0x00FFFFFFu) / 16777216f;
        }

        public double Noise(double x, double z, uint salt)
        {
            int ix = (int)Math.Floor(x);
            int iz = (int)Math.Floor(z);
            double tx = Smooth(x - ix), tz = Smooth(z - iz);
            double a = Lerp(Random01(ix, iz, salt), Random01(ix + 1, iz, salt), tx);
            double b = Lerp(Random01(ix, iz + 1, salt), Random01(ix + 1, iz + 1, salt), tx);
            return Lerp(a, b, tz);
        }

        public static int ChunkIndex(double coordinate, int size) { return (int)Math.Floor(coordinate / size); }
        private static double Smooth(double t) { t = Math.Max(0, Math.Min(1, t)); return t * t * (3 - 2 * t); }
        private static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
    }
}
