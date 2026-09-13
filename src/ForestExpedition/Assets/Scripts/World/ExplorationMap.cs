using System;
using System.Collections.Generic;

namespace ForestExpedition.World
{
    [Serializable]
    public sealed class ExplorationSnapshot
    {
        public int CellSize = ExplorationMap.CellSize;
        public ExplorationRegion[] Regions = Array.Empty<ExplorationRegion>();
    }

    [Serializable]
    public sealed class ExplorationRegion
    {
        public long X, Z;
        public string Bits = string.Empty;
    }

    /// <summary>Immutable world-space edges of discovered cells; maximum edges are exclusive.</summary>
    public readonly struct DiscoveredBounds
    {
        public double MinX { get; }
        public double MinZ { get; }
        public double MaxX { get; }
        public double MaxZ { get; }
        public double Width => MaxX - MinX;
        public double Depth => MaxZ - MinZ;
        internal DiscoveredBounds(long minX, long minZ, long maxX, long maxZ)
        {
            MinX = minX * (double)ExplorationMap.CellSize; MinZ = minZ * (double)ExplorationMap.CellSize;
            MaxX = (maxX + 1) * (double)ExplorationMap.CellSize; MaxZ = (maxZ + 1) * (double)ExplorationMap.CellSize;
        }
    }

    /// <summary>Sparse global discovery, independent of loaded terrain and floating-origin shifts.</summary>
    public sealed class ExplorationMap
    {
        public const int CellSize = 32;
        private const int RegionSide = 32;
        private const int RegionBytes = RegionSide * RegionSide / 8;
        private readonly Dictionary<(long x, long z), byte[]> regions = new Dictionary<(long, long), byte[]>();
        private bool hasBounds;
        private long minimumCellX, minimumCellZ, maximumCellX, maximumCellZ;
        public long DiscoveredCells { get; private set; }
        public int RegionCount => regions.Count;
        public int Revision { get; private set; }

        public bool TryGetDiscoveredBounds(out DiscoveredBounds bounds)
        {
            bounds = hasBounds ? new DiscoveredBounds(minimumCellX, minimumCellZ, maximumCellX, maximumCellZ) : default;
            return hasBounds;
        }

        public int Reveal(double globalX, double globalZ, float radius = 72)
        {
            ValidateCoordinate(globalX); ValidateCoordinate(globalZ);
            if (!float.IsFinite(radius) || radius < 0 || radius > 512) throw new ArgumentOutOfRangeException(nameof(radius));
            long centerX = Cell(globalX), centerZ = Cell(globalZ);
            int reach = (int)Math.Ceiling(radius / CellSize), added = 0;
            for (int z = -reach; z <= reach; z++)
                for (int x = -reach; x <= reach; x++)
                {
                    if (x * x + z * z > reach * reach) continue;
                    long cx = centerX + x, cz = centerZ + z;
                    var key = (Region(cx), Region(cz));
                    if (!regions.TryGetValue(key, out var bits)) regions.Add(key, bits = new byte[RegionBytes]);
                    int bit = Local(cz) * RegionSide + Local(cx), mask = 1 << (bit & 7);
                    if ((bits[bit >> 3] & mask) != 0) continue;
                    bits[bit >> 3] |= (byte)mask; added++;
                    IncludeCell(cx, cz, ref hasBounds, ref minimumCellX, ref minimumCellZ, ref maximumCellX, ref maximumCellZ);
                }
            DiscoveredCells += added;
            if (added > 0) Revision++;
            return added;
        }

        public bool IsDiscovered(double globalX, double globalZ)
        {
            if (!double.IsFinite(globalX) || !double.IsFinite(globalZ) || Math.Abs(globalX) > 1e12 || Math.Abs(globalZ) > 1e12) return false;
            long x = Cell(globalX), z = Cell(globalZ);
            if (!regions.TryGetValue((Region(x), Region(z)), out var bits)) return false;
            int bit = Local(z) * RegionSide + Local(x);
            return (bits[bit >> 3] & (1 << (bit & 7))) != 0;
        }

        public ExplorationSnapshot CaptureSnapshot()
        {
            var keys = new List<(long x, long z)>(regions.Keys);
            keys.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.z.CompareTo(b.z));
            var snapshot = new ExplorationSnapshot { Regions = new ExplorationRegion[keys.Count] };
            for (int i = 0; i < keys.Count; i++)
                snapshot.Regions[i] = new ExplorationRegion { X = keys[i].x, Z = keys[i].z, Bits = Convert.ToBase64String(regions[keys[i]]) };
            return snapshot;
        }

        public void RestoreSnapshot(ExplorationSnapshot snapshot)
        {
            if (snapshot == null || snapshot.CellSize != CellSize || snapshot.Regions == null)
                throw new ArgumentException("Unsupported discovery map.");
            var decoded = new Dictionary<(long, long), byte[]>();
            long cells = 0;
            bool candidateHasBounds = false;
            long minX = 0, minZ = 0, maxX = 0, maxZ = 0;
            foreach (ExplorationRegion region in snapshot.Regions)
            {
                if (region == null || region.Bits == null || Math.Abs((double)region.X) > 1e9 || Math.Abs((double)region.Z) > 1e9)
                    throw new ArgumentException("Invalid discovery region.");
                byte[] bits = Convert.FromBase64String(region.Bits);
                if (bits.Length != RegionBytes || decoded.ContainsKey((region.X, region.Z))) throw new ArgumentException("Invalid or duplicate discovery region.");
                decoded.Add((region.X, region.Z), bits);
                for (int index = 0; index < bits.Length; index++)
                    for (int bit = 0; bit < 8; bit++)
                    {
                        if ((bits[index] & (1 << bit)) == 0) continue;
                        int cell = index * 8 + bit;
                        long x = region.X * RegionSide + cell % RegionSide;
                        long z = region.Z * RegionSide + cell / RegionSide;
                        cells++;
                        IncludeCell(x, z, ref candidateHasBounds, ref minX, ref minZ, ref maxX, ref maxZ);
                    }
            }
            regions.Clear();
            foreach (var pair in decoded) regions.Add(pair.Key, pair.Value);
            DiscoveredCells = cells;
            hasBounds = candidateHasBounds; minimumCellX = minX; minimumCellZ = minZ; maximumCellX = maxX; maximumCellZ = maxZ;
            Revision++;
        }

        private static void IncludeCell(long x, long z, ref bool any, ref long minX, ref long minZ, ref long maxX, ref long maxZ)
        {
            if (!any) { minX = maxX = x; minZ = maxZ = z; any = true; return; }
            minX = Math.Min(minX, x); minZ = Math.Min(minZ, z); maxX = Math.Max(maxX, x); maxZ = Math.Max(maxZ, z);
        }

        private static long Cell(double coordinate) => (long)Math.Floor(coordinate / CellSize);
        private static long Region(long cell) => (long)Math.Floor(cell / (double)RegionSide);
        private static int Local(long cell) => (int)((cell % RegionSide + RegionSide) % RegionSide);
        private static void ValidateCoordinate(double value)
        { if (!double.IsFinite(value) || Math.Abs(value) > 1e12) throw new ArgumentOutOfRangeException(nameof(value)); }
    }
}
