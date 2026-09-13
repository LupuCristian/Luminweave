using System;

namespace ForestExpedition.World
{
    [Serializable]
    public struct WorldGroundReservation
    {
        public double X, Z, Radius;
    }

    /// <summary>Frozen geography migration boundary and original object-clearance reservations.</summary>
    [Serializable]
    public sealed class WorldGenerationSnapshot
    {
        public const double CoordinateLimit = 1000001024d;
        public int Version = 2;
        public double LegacyMinZ = -192, LegacyMaxZ = 192;
        public WorldGroundReservation[] Reservations = Array.Empty<WorldGroundReservation>();

        public void Validate()
        {
            if (Version != 2 || !Coordinate(LegacyMinZ) || !Coordinate(LegacyMaxZ) || LegacyMinZ > LegacyMaxZ)
                throw new ArgumentException("Invalid world generation version or preserved geography strip.");
            if (Reservations == null || Reservations.Length > 64)
                throw new ArgumentException("Invalid frozen ground reservations.");
            foreach (WorldGroundReservation reservation in Reservations)
                if (!Coordinate(reservation.X) || !Coordinate(reservation.Z) || !double.IsFinite(reservation.Radius)
                    || reservation.Radius <= 0 || reservation.Radius > 64)
                    throw new ArgumentException("Invalid frozen ground reservation.");
        }

        public WorldGenerationSnapshot Copy()
        {
            Validate();
            return new WorldGenerationSnapshot
            {
                Version = Version, LegacyMinZ = LegacyMinZ, LegacyMaxZ = LegacyMaxZ,
                Reservations = (WorldGroundReservation[])Reservations.Clone()
            };
        }

        private static bool Coordinate(double value) => double.IsFinite(value) && Math.Abs(value) <= CoordinateLimit;
    }
}
