using System;

namespace ForestExpedition.Survival
{
    public enum SurvivalMetricEvent { WoodGathered, AnimalsHarvested, FishCaught, FoodCooked, MealsEaten, CampsPlaced, CampsRecovered, FiresLit, Deaths, Respawns, ScopesDetached, ScopesAttached }

    /// <summary>An immutable point-in-time metrics record. Serialization always receives a detached DTO.</summary>
    public sealed class SurvivalMetricsSnapshot
    {
        public double ActiveSeconds { get; }
        public double DistanceMetres { get; }
        public double WetSeconds { get; }
        public double ShelteredSeconds { get; }
        public double HeatedSeconds { get; }
        public double ColdDamage { get; }
        public double HungerDamage { get; }
        public double FuelSecondsBurned { get; }
        public double FuelSecondsDiscarded { get; }
        public long WoodGathered { get; }
        public long AnimalsHarvested { get; }
        public long FishCaught { get; }
        public long FoodCooked { get; }
        public long MealsEaten { get; }
        public long CampsPlaced { get; }
        public long CampsRecovered { get; }
        public long FiresLit { get; }
        public long Deaths { get; }
        public long Respawns { get; }
        public long ScopesDetached { get; }
        public long ScopesAttached { get; }
        internal SurvivalMetricsSnapshot(SurvivalMetricsData d)
        {
            ActiveSeconds = d.ActiveSeconds; DistanceMetres = d.DistanceMetres; WetSeconds = d.WetSeconds;
            ShelteredSeconds = d.ShelteredSeconds; HeatedSeconds = d.HeatedSeconds; ColdDamage = d.ColdDamage;
            HungerDamage = d.HungerDamage; FuelSecondsBurned = d.FuelSecondsBurned; FuelSecondsDiscarded = d.FuelSecondsDiscarded;
            WoodGathered = d.WoodGathered; AnimalsHarvested = d.AnimalsHarvested; FishCaught = d.FishCaught;
            FoodCooked = d.FoodCooked; MealsEaten = d.MealsEaten; CampsPlaced = d.CampsPlaced;
            CampsRecovered = d.CampsRecovered; FiresLit = d.FiresLit; Deaths = d.Deaths; Respawns = d.Respawns;
            ScopesDetached = d.ScopesDetached; ScopesAttached = d.ScopesAttached;
        }
        public SurvivalMetricsData ToData() => new SurvivalMetricsData
        {
            ActiveSeconds = ActiveSeconds, DistanceMetres = DistanceMetres, WetSeconds = WetSeconds,
            ShelteredSeconds = ShelteredSeconds, HeatedSeconds = HeatedSeconds, ColdDamage = ColdDamage,
            HungerDamage = HungerDamage, FuelSecondsBurned = FuelSecondsBurned, FuelSecondsDiscarded = FuelSecondsDiscarded,
            WoodGathered = WoodGathered, AnimalsHarvested = AnimalsHarvested, FishCaught = FishCaught, FoodCooked = FoodCooked,
            MealsEaten = MealsEaten, CampsPlaced = CampsPlaced, CampsRecovered = CampsRecovered, FiresLit = FiresLit,
            Deaths = Deaths, Respawns = Respawns, ScopesDetached = ScopesDetached, ScopesAttached = ScopesAttached
        };
    }

    public sealed class SurvivalMetrics
    {
        private SurvivalMetricsData data = new SurvivalMetricsData();
        public SurvivalMetricsSnapshot CaptureSnapshot() => new SurvivalMetricsSnapshot(data);
        internal void Tick(double seconds, double distance, SurvivalEnvironment environment, SurvivalDamage damage, double wetness)
        {
            data.ActiveSeconds += seconds; data.DistanceMetres += distance;
            if (wetness > 0.4) data.WetSeconds += seconds;
            if (environment.Sheltered) data.ShelteredSeconds += seconds;
            if (environment.Heat > 0.1) data.HeatedSeconds += seconds;
            data.ColdDamage += damage.Cold; data.HungerDamage += damage.Hunger;
        }
        internal void BurnFuel(double seconds) { data.FuelSecondsBurned += seconds; }
        internal void DiscardFuel(double seconds) { data.FuelSecondsDiscarded += seconds; }
        public void Record(SurvivalMetricEvent kind, long count = 1)
        {
            if (count <= 0 || count > 1000000) throw new ArgumentOutOfRangeException(nameof(count));
            checked
            {
                switch (kind)
                {
                    case SurvivalMetricEvent.WoodGathered: data.WoodGathered += count; break;
                    case SurvivalMetricEvent.AnimalsHarvested: data.AnimalsHarvested += count; break;
                    case SurvivalMetricEvent.FishCaught: data.FishCaught += count; break;
                    case SurvivalMetricEvent.FoodCooked: data.FoodCooked += count; break;
                    case SurvivalMetricEvent.MealsEaten: data.MealsEaten += count; break;
                    case SurvivalMetricEvent.CampsPlaced: data.CampsPlaced += count; break;
                    case SurvivalMetricEvent.CampsRecovered: data.CampsRecovered += count; break;
                    case SurvivalMetricEvent.FiresLit: data.FiresLit += count; break;
                    case SurvivalMetricEvent.Deaths: data.Deaths += count; break;
                    case SurvivalMetricEvent.Respawns: data.Respawns += count; break;
                    case SurvivalMetricEvent.ScopesDetached: data.ScopesDetached += count; break;
                    case SurvivalMetricEvent.ScopesAttached: data.ScopesAttached += count; break;
                    default: throw new ArgumentOutOfRangeException(nameof(kind));
                }
            }
        }
        public static SurvivalMetrics Restore(SurvivalMetricsData candidate)
        {
            if (candidate == null) throw new ArgumentException("Missing survival metrics.");
            // Restore is infrequent; validate every metric, including additions to the DTO.
            foreach (var field in typeof(SurvivalMetricsData).GetFields())
                SurvivalValidation.Range(Convert.ToDouble(field.GetValue(candidate)), 0, 1e12, field.Name);
            return new SurvivalMetrics { data = new SurvivalMetricsSnapshot(candidate).ToData() };
        }
    }
}
