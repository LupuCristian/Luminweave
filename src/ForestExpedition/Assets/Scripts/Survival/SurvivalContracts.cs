using System;

namespace ForestExpedition.Survival
{
    public enum SurvivalItem { TentKit, FireKit, Wood, RawMeat, CookedMeat, Ration, RifleScope }

    public readonly struct SurvivalActionResult
    {
        public bool Success { get; }
        public string Message { get; }
        public SurvivalActionResult(bool success, string message) { Success = success; Message = message; }
        public static SurvivalActionResult Ok(string message) => new SurvivalActionResult(true, message);
        public static SurvivalActionResult Fail(string message) => new SurvivalActionResult(false, message);
    }

    public readonly struct ItemAmount
    {
        public SurvivalItem Item { get; }
        public int Count { get; }
        public ItemAmount(SurvivalItem item, int count) { Item = item; Count = count; }
    }

    // Detached serialization contracts: callers may serialize/edit their own copy; these never
    // expose the live collections. Restore validates the entire candidate before applying it.
    [Serializable] public sealed class InventoryEntrySnapshot
    {
        public SurvivalItem Item;
        public int Count;
        public long Acquired, Spent;
    }
    [Serializable] public sealed class SurvivalStateSnapshot
    {
        public double ElapsedSeconds, Wetness, BodyTemperatureC, Food;
    }
    [Serializable] public sealed class SurvivalMetricsData
    {
        public double ActiveSeconds, DistanceMetres, WetSeconds, ShelteredSeconds, HeatedSeconds;
        public double ColdDamage, HungerDamage, FuelSecondsBurned, FuelSecondsDiscarded;
        public long WoodGathered, AnimalsHarvested, FishCaught, FoodCooked, MealsEaten;
        public long CampsPlaced, CampsRecovered, FiresLit, Deaths, Respawns;
        public long ScopesDetached, ScopesAttached;
    }
    [Serializable] public sealed class CampSnapshot
    {
        public int Id;
        public double GlobalX, GroundY, GlobalZ;
        public float Heading;
        public double FuelSeconds;
        public bool IsLit;
    }
    [Serializable] public sealed class SurvivalSnapshot
    {
        public int Version = 1;
        public int NextCampId = 1;
        public bool ScopeDetached;
        public SurvivalStateSnapshot State = null!;
        public InventoryEntrySnapshot[] Inventory = Array.Empty<InventoryEntrySnapshot>();
        public SurvivalMetricsData Metrics = null!;
        public CampSnapshot[] Camps = Array.Empty<CampSnapshot>();
        public string[] ClaimedResources = Array.Empty<string>();
    }

    internal static class SurvivalValidation
    {
        public static bool Finite(double number) => !double.IsNaN(number) && !double.IsInfinity(number);
        public static double Clamp(double value, double min, double max) => Math.Max(min, Math.Min(max, value));
        public static void Range(double value, double min, double max, string name)
        { if (!Finite(value) || value < min || value > max) throw new ArgumentException("Invalid survival " + name + "."); }
    }
}
