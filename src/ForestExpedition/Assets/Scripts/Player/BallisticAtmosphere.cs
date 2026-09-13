using System;
using System.Numerics;

namespace ForestExpedition.Player
{
    /// <summary>
    /// Immutable, game-tuned air sample captured when a shot leaves the muzzle.
    /// Temperature and humidity adjust drag; this is not a real ammunition model.
    /// Earth rotation and geographical firing solutions are deliberately not simulated.
    /// </summary>
    public readonly struct BallisticAtmosphere
    {
        public readonly Vector3 Wind;
        public readonly float TemperatureC, RelativeHumidity, AltitudeMetres, RelativeDensity;

        public BallisticAtmosphere(Vector3 wind, float temperatureC, float relativeHumidity, float altitudeMetres = 0)
        {
            if (!Finite(wind.X) || !Finite(wind.Y) || !Finite(wind.Z) || !Finite(temperatureC)
                || !Finite(relativeHumidity) || relativeHumidity < 0 || relativeHumidity > 1 || !Finite(altitudeMetres))
                throw new ArgumentOutOfRangeException(nameof(relativeHumidity), "Atmosphere must be finite with humidity between zero and one.");
            float length = wind.Length();
            Wind = length > 40 ? wind * (40 / length) : wind;
            TemperatureC = Math.Max(-40, Math.Min(50, temperatureC));
            RelativeHumidity = relativeHumidity;
            AltitudeMetres = Math.Max(-100, Math.Min(5000, altitudeMetres));
            // A bounded ideal-gas-inspired response. Humid air is slightly less dense;
            // rainfall itself does not add an arbitrary downward force to a projectile.
            RelativeDensity = Math.Max(0.45f, Math.Min(1.35f,
                288.15f / (273.15f + TemperatureC) * (1 - RelativeHumidity * 0.02f)
                * (float)Math.Exp(-AltitudeMetres / 8500f)));
        }

        public BallisticAtmosphere AtAltitude(float altitudeMetres)
            => new BallisticAtmosphere(Wind, TemperatureC, RelativeHumidity, altitudeMetres);

        public void Advance(ref Vector3 position, ref Vector3 velocity, float seconds, Vector3 gravity, float baseDrag)
            => BallisticMotion.Advance(ref position, ref velocity, seconds, gravity, baseDrag * RelativeDensity, Wind);

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
