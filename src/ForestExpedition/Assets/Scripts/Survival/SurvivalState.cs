using System;

namespace ForestExpedition.Survival
{
    public readonly struct SurvivalEnvironment
    {
        public double AirTemperatureC { get; }
        public double Rain { get; }
        public double Wind { get; }
        public bool Sheltered { get; }
        public double Heat { get; }
        public bool Immersed { get; }
        public double Exertion { get; }
        public SurvivalEnvironment(double airTemperatureC, double rain, double wind, bool sheltered, double heat, bool immersed, double exertion)
        {
            SurvivalValidation.Range(airTemperatureC, -60, 70, "air temperature");
            SurvivalValidation.Range(rain, 0, 1, "rain"); SurvivalValidation.Range(wind, 0, 50, "wind");
            SurvivalValidation.Range(heat, 0, 1, "heat"); SurvivalValidation.Range(exertion, 0, 2, "exertion");
            AirTemperatureC = airTemperatureC; Rain = rain; Wind = wind; Sheltered = sheltered;
            Heat = heat; Immersed = immersed; Exertion = exertion;
        }
    }

    public readonly struct SurvivalDamage
    {
        public double Cold { get; }
        public double Hunger { get; }
        public double Total => Cold + Hunger;
        public SurvivalDamage(double cold, double hunger) { Cold = cold; Hunger = hunger; }
    }

    /// <summary>Game-tuned thermal and food model; small bounded substeps avoid frame-rate-dependent penalties.</summary>
    public sealed class SurvivalState
    {
        public double ElapsedSeconds { get; private set; }
        public double Wetness { get; private set; }
        public double BodyTemperatureC { get; private set; } = 36.8;
        public double Food { get; private set; } = 0.8;
        public double Hunger => 1 - Food;
        public bool IsCold => BodyTemperatureC < 35.5;

        public SurvivalDamage Tick(double seconds, SurvivalEnvironment environment)
        {
            if (!SurvivalValidation.Finite(seconds) || seconds <= 0) return default;
            if (seconds > 86400) throw new ArgumentOutOfRangeException(nameof(seconds));
            double cold = 0, hunger = 0;
            while (seconds > 1e-9)
            {
                double dt = Math.Min(seconds, 0.1); seconds -= dt; ElapsedSeconds += dt;
                double rain = environment.Sheltered ? 0 : environment.Rain;
                // Rain continues wetting while warmth evaporates moisture. Solve their
                // shared equilibrium rather than letting rain disable the drying branch.
                double wetting = 0.020 * rain * rain;
                double drying = 0.0018 + environment.Heat * 0.042 + (environment.Sheltered ? 0.0018 : 0);
                double wetRate = environment.Immersed ? 1.6 : wetting + drying;
                double wetTarget = environment.Immersed ? 1 : wetting / wetRate;
                Wetness = wetTarget + (Wetness - wetTarget) * Math.Exp(-wetRate * dt);
                double wind = environment.Sheltered ? environment.Wind * 0.1 : environment.Wind;
                double chill = Math.Max(0, 16 - environment.AirTemperatureC) * (0.11 + Wetness * 0.21)
                    + Wetness * wind * 0.20 + (environment.Immersed ? 3 : 0);
                double target = SurvivalValidation.Clamp(37 - chill + environment.Heat * 4.5 + environment.Exertion * 0.28, 29, 37.6);
                BodyTemperatureC = target + (BodyTemperatureC - target) * Math.Exp(-dt / (environment.Heat > 0 ? 90 : 160));
                Food = Math.Max(0, Food - dt * (1 + environment.Exertion * 0.45 + (IsCold ? 0.15 : 0)) / 1800);
                cold += dt * Math.Max(0, 34.5 - BodyTemperatureC) / 500;
                if (Food <= 0) hunger += dt / 480;
            }
            return new SurvivalDamage(cold, hunger);
        }

        public bool Eat(double nourishment)
        {
            if (!SurvivalValidation.Finite(nourishment) || nourishment <= 0 || Food > 0.90) return false;
            Food = Math.Min(1, Food + nourishment); return true;
        }
        public void Respawn() { Wetness = 0.1; BodyTemperatureC = 36.8; Food = Math.Max(0.45, Food); }
        public SurvivalStateSnapshot CaptureSnapshot() => new SurvivalStateSnapshot
            { ElapsedSeconds = ElapsedSeconds, Wetness = Wetness, BodyTemperatureC = BodyTemperatureC, Food = Food };
        public static SurvivalState Restore(SurvivalStateSnapshot data)
        {
            if (data == null) throw new ArgumentException("Missing survival state.");
            SurvivalValidation.Range(data.ElapsedSeconds, 0, 1e12, "elapsed time");
            SurvivalValidation.Range(data.Wetness, 0, 1, "wetness"); SurvivalValidation.Range(data.Food, 0, 1, "food");
            SurvivalValidation.Range(data.BodyTemperatureC, 25, 45, "body temperature");
            return new SurvivalState { ElapsedSeconds = data.ElapsedSeconds, Wetness = data.Wetness,
                BodyTemperatureC = data.BodyTemperatureC, Food = data.Food };
        }
    }
}
