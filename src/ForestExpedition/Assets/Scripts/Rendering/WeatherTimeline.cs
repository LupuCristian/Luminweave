using System;

namespace ForestExpedition.Rendering
{
    public enum WeatherPhase { RainSquall, SteadyRain, DrizzleAndMist }

    /// <summary>One immutable weather sample shared by presentation and survival exposure.</summary>
    public readonly struct WeatherConditions
    {
        public double Rain { get; }
        public double WindSpeed { get; }
        public double WindHeadingRadians { get; }
        public double Gust { get; }
        public double AirTemperatureC { get; }
        /// <summary>Game-weather humidity, derived from the same saved-clock rain front.</summary>
        public double RelativeHumidity => 0.62 + Rain * 0.36;
        public double FogDistanceScale { get; }
        public double IlluminationScale { get; }
        public double WaterAgitation { get; }
        public WeatherPhase Phase { get; }

        internal WeatherConditions(double rain, double wind, double heading, double gust, double temperature,
            double fog, double illumination, double agitation)
        {
            Rain = rain; WindSpeed = wind; WindHeadingRadians = heading; Gust = gust;
            AirTemperatureC = temperature; FogDistanceScale = fog; IlluminationScale = illumination;
            WaterAgitation = agitation;
            Phase = rain > 0.7 ? WeatherPhase.RainSquall : rain > 0.4 ? WeatherPhase.SteadyRain : WeatherPhase.DrizzleAndMist;
        }
    }

    /// <summary>
    /// Smooth blue-hour weather fronts driven solely by the saved expedition clock.
    /// A short lull returns to sustained rain; this is game weather, not an accelerated astronomical day.
    /// </summary>
    public static class WeatherTimeline
    {
        public const double FrontPeriodSeconds = 1320;
        private readonly struct Front
        {
            public readonly double At, Rain, Wind, Temperature, Fog, Light;
            public Front(double at, double rain, double wind, double temperature, double fog, double light)
            { At = at; Rain = rain; Wind = wind; Temperature = temperature; Fog = fog; Light = light; }
        }
        private static readonly Front[] Fronts =
        {
            new Front(0, 1, 6.2, 7, 1, 1),
            new Front(120, 0.82, 5.6, 7.4, 1.08, 1.04),
            new Front(300, 0.36, 3.6, 8.1, 1.45, 1.12),
            new Front(420, 0.62, 4.4, 7.7, 1.25, 1.06),
            new Front(660, 1, 7.8, 6.1, 0.85, 0.9),
            new Front(900, 0.9, 7.2, 6.4, 0.92, 0.95),
            new Front(1140, 0.65, 4.8, 7.4, 1.16, 1.08),
            new Front(FrontPeriodSeconds, 1, 6.2, 7, 1, 1)
        };

        public static WeatherConditions Sample(double elapsedSeconds, double rainfallCeiling = 0.85)
        {
            if (double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(elapsedSeconds));
            if (double.IsNaN(rainfallCeiling) || double.IsInfinity(rainfallCeiling) || rainfallCeiling < 0 || rainfallCeiling > 1)
                throw new ArgumentOutOfRangeException(nameof(rainfallCeiling));
            double t = elapsedSeconds % FrontPeriodSeconds;
            int index = 0;
            while (index + 1 < Fronts.Length - 1 && t > Fronts[index + 1].At) index++;
            Front a = Fronts[index], b = Fronts[index + 1];
            double blend = (t - a.At) / (b.At - a.At);
            blend = blend * blend * (3 - 2 * blend);
            double angle = t / FrontPeriodSeconds * Math.PI * 2;
            // Integer harmonics keep both the front boundary and gust field continuous after long saves.
            double gust = 0.5 + Math.Sin(angle * 31) * 0.23 + Math.Sin(angle * 77) * 0.12 + Math.Sin(angle * 11) * 0.1;
            double wind = Lerp(a.Wind, b.Wind, blend) * Lerp(0.72, 1.28, gust);
            return new WeatherConditions(
                Lerp(a.Rain, b.Rain, blend) * rainfallCeiling,
                wind, 0.45 + Math.Sin(angle * 3) * 0.25, gust,
                Lerp(a.Temperature, b.Temperature, blend),
                Lerp(a.Fog, b.Fog, blend), Lerp(a.Light, b.Light, blend),
                Lerp(0.6, 1.3, (Lerp(a.Wind, b.Wind, blend) - 3.6) / 4.2));
        }
        private static double Lerp(double a, double b, double t) => a + (b - a) * t;
    }
}
