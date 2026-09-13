#nullable enable
using System;

namespace ForestExpedition.World
{
    /// <summary>Continuous, seed-stable world data. Independent of Unity and tile lifetime.</summary>
    public sealed class WorldSampler
    {
        public const float WaterLevel = 0f;
        public const double GenerationTransitionDistance = 192;
        public readonly int Seed;
        private readonly WorldGenerationSnapshot? generation;
        private readonly double riverPhase, bendPhase, ridgeCos, ridgeSin;
        public int GenerationVersion => generation == null ? 1 : generation.Version;

        public WorldSampler(int seed, WorldGenerationSnapshot? generation = null)
        {
            Seed = seed;
            this.generation = generation?.Copy();
            riverPhase = Random01(0, 0, 2309) * Math.PI * 2;
            bendPhase = Random01(0, 0, 2311) * Math.PI * 2;
            double ridgePhase = Random01(0, 0, 2333) * Math.PI * 2;
            ridgeCos = Math.Cos(ridgePhase); ridgeSin = Math.Sin(ridgePhase);
        }

        public WorldGenerationSnapshot? CaptureGeneration() => generation?.Copy();

        public bool IsReservedGround(double x, double z, float radius)
        {
            if (generation == null) return false;
            if (!double.IsFinite(x) || !double.IsFinite(z) || !float.IsFinite(radius) || radius < 0)
                throw new ArgumentOutOfRangeException(nameof(radius));
            foreach (WorldGroundReservation reservation in generation.Reservations)
            {
                double dx = x - reservation.X, dz = z - reservation.Z, clearance = radius + reservation.Radius;
                if (dx * dx + dz * dz <= clearance * clearance) return true;
            }
            return false;
        }

        public double GenerationBlend(double z)
        {
            if (generation == null || (z >= generation.LegacyMinZ && z <= generation.LegacyMaxZ)) return 0;
            double distance = z < generation.LegacyMinZ ? generation.LegacyMinZ - z : z - generation.LegacyMaxZ;
            return Smooth(distance / GenerationTransitionDistance);
        }

        public double RiverCenter(double z)
        {
            double blend = GenerationBlend(z);
            if (blend <= 0) return LegacyRiverCenter(z);
            double center = Math.Sin(z * 0.0045 + riverPhase) * 83
                + Math.Sin(z * 0.011 + bendPhase) * 24
                + (Noise(z * 0.0018, 0.5, 2351) - 0.5) * 66;
            return blend >= 1 ? center : Lerp(LegacyRiverCenter(z), center, blend);
        }

        private static double LegacyRiverCenter(double z)
        {
            return Math.Sin(z * 0.012) * 35.0 + Math.Sin(z * 0.035 + 0.45) * 7.0;
        }

        public double RiverHalfWidth(double z)
        {
            double blend = GenerationBlend(z);
            if (blend <= 0) return LegacyRiverHalfWidth(z);
            double width = VariedRiverHalfWidth(z);
            return blend >= 1 ? width : Lerp(LegacyRiverHalfWidth(z), width, blend);
        }

        private static double LegacyRiverHalfWidth(double z) => 10.5 + Math.Sin(z * 0.017) * 2.8;
        private double VariedRiverHalfWidth(double z) => 7.5 + Noise(z * 0.004, 0.5, 2371) * 15
            + Math.Sin(z * 0.012 + bendPhase) * 1.4;

        public float Height(double x, double z)
        {
            double blend = GenerationBlend(z);
            if (blend <= 0) return LegacyHeight(x, z);
            double center = RiverCenter(z);
            double varied = VariedHeight(x, z, center);
            if (blend >= 1) return (float)varied;
            // Move both channel profiles along the same blended center. Blending two separated
            // heightfields directly can raise a dry ridge through the declared river center.
            double legacy = LegacyHeight(x - center + LegacyRiverCenter(z), z);
            return (float)Lerp(legacy, varied, blend);
        }

        private float LegacyHeight(double x, double z)
        {
            double distance = Math.Abs(x - LegacyRiverCenter(z)) + (Noise(x * 0.075, z * 0.075, 97) - 0.5) * 2.3;
            double width = LegacyRiverHalfWidth(z);
            double bank = Smooth((distance - width + 2.0) / 42.0);
            double rolling = Noise(x * 0.006, z * 0.006, 19) * 7.0
                           + Noise(x * 0.021, z * 0.021, 43) * 3.0
                           + Noise(x * 0.076, z * 0.076, 71) * 0.8;
            double hill = 5.0 + rolling;
            double bed = -3.8 + Noise(x * 0.08, z * 0.08, 31) * 0.4;
            double micro = Noise(x * 0.42, z * 0.42, 211) * 0.09;
            return (float)(bed + (hill - bed) * bank + micro * bank);
        }

        private double VariedHeight(double x, double z, double center)
        {
            double offset = x - center, distance = Math.Abs(offset), width = VariedRiverHalfWidth(z);
            double scallop = (Noise(x * 0.032, z * 0.048, 2381) - 0.5) * 3.2;
            // Low banks alternate in width; the larger upland rise begins farther inland.
            // This leaves traversable shore shelves instead of raising the whole ridge at the water.
            double bend = 0.5 + Math.Sin(z * 0.006 + bendPhase) * 0.5;
            double bankRun = (offset < 0 ? Lerp(30, 55, bend) : Lerp(55, 30, bend))
                + (Noise(z * 0.012, 0.5, 2383) - 0.5) * 5;
            double bank = Smooth((distance + scallop - width + 1.8) / bankRun);
            double cross = x * ridgeCos + z * ridgeSin;
            double along = z * ridgeCos - x * ridgeSin;
            double ridge = 1 - Math.Abs(Noise(cross * 0.006, along * 0.0018, 2393) * 2 - 1);
            double hill = 4.8 + Noise(x * 0.0035, z * 0.0035, 2399) * 9
                + Noise(x * 0.012, z * 0.012, 2411) * 4 + ridge * ridge * 9;
            double hollow = Smooth((Noise(x * 0.008, z * 0.008, 2417) - 0.55) / 0.35) * 3;
            hill -= hollow;
            // Shallow submerged bars remain below the flat water plane; no fake rapids or falls.
            double shoal = Smooth((Noise(x * 0.034, z * 0.020, 2423) - 0.4) / 0.5)
                * Smooth(distance / Math.Max(1, width)) * 1.1;
            double bed = -4.6 + Noise(x * 0.018, z * 0.018, 2437) * 1.15 + shoal;
            double detail = (Noise(x * 0.18, z * 0.18, 2441) - 0.5) * 0.16;
            double bankTop = 3.6 + Noise(z * 0.005, offset < 0 ? 1.5 : 7.5, 2447) * 2.4;
            double inlandRise = Smooth((distance - width - bankRun * 0.7) / 62);
            return bed + (bankTop - bed) * bank + Math.Max(0, hill - bankTop) * inlandRise + detail * bank;
        }

        public float Slope(double x, double z)
        {
            double dx = (Height(x + 0.6, z) - Height(x - 0.6, z)) / 1.2;
            double dz = (Height(x, z + 0.6) - Height(x, z - 0.6)) / 1.2;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        public float ForestDensity(double x, double z)
        {
            double density = 0.42 + Noise(x * 0.018, z * 0.018, 311) * 0.5;
            return (float)(density * (1 - ShoreGlade(x, z)));
        }

        /// <summary>Stable open sections beside the river; inland canopy and v1 density remain unchanged.</summary>
        public float ShoreGlade(double x, double z)
        {
            if (generation == null) return 0;
            double offset = x - RiverCenter(z);
            double proximity = 1 - Smooth((Math.Abs(offset) - RiverHalfWidth(z) - 20) / 42);
            if (proximity <= 0) return 0;
            double lowGround = 1 - Smooth((Height(x, z) - 2.6) / 4.5);
            double opening = Smooth((Noise(z * 0.008, offset < 0 ? 1.3 : 7.1, 2459) - 0.38) / 0.26);
            return (float)(proximity * lowGround * opening);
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
