using System;
using System.Globalization;

namespace ForestExpedition.Survival
{
    /// <summary>Finite harvest opportunities per habitat, independent of animation and process-local spawn revisions.</summary>
    public static class HabitatHarvestIdentity
    {
        public const int CellSize = 64;
        public static string Create(string species, int populationSlot, double habitatX, double habitatZ)
        {
            if (string.IsNullOrWhiteSpace(species) || species.Length > 32 || populationSlot < 0 || populationSlot > 1023)
                throw new ArgumentException("Invalid habitat population slot.");
            SurvivalValidation.Range(habitatX, -1e9, 1e9, "habitat X");
            SurvivalValidation.Range(habitatZ, -1e9, 1e9, "habitat Z");
            return "habitat:" + species + ":" + populationSlot.ToString(CultureInfo.InvariantCulture)
                + ":" + Math.Floor(habitatX / CellSize).ToString(CultureInfo.InvariantCulture)
                + ":" + Math.Floor(habitatZ / CellSize).ToString(CultureInfo.InvariantCulture);
        }
    }
}
