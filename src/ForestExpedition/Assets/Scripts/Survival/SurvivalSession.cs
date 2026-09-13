#nullable enable
using System;
using System.Collections.Generic;

namespace ForestExpedition.Survival
{
    public sealed class SurvivalCamp
    {
        public int Id { get; }
        public double GlobalX { get; }
        public double GroundY { get; }
        public double GlobalZ { get; }
        public float Heading { get; }
        public double FuelSeconds { get; internal set; }
        public bool IsLit { get; internal set; }
        internal SurvivalCamp(CampSnapshot d)
        {
            if (d == null || d.Id <= 0) throw new ArgumentException("Invalid camp identifier.");
            SurvivalValidation.Range(d.GlobalX, -1e9, 1e9, "camp X"); SurvivalValidation.Range(d.GlobalZ, -1e9, 1e9, "camp Z");
            SurvivalValidation.Range(d.GroundY, -10000, 10000, "camp height"); SurvivalValidation.Range(d.Heading, -360, 360, "camp heading");
            SurvivalValidation.Range(d.FuelSeconds, 0, 900, "camp fuel");
            if (d.IsLit && d.FuelSeconds <= 0) throw new ArgumentException("A burning camp requires fuel.");
            Id = d.Id; GlobalX = d.GlobalX; GroundY = d.GroundY; GlobalZ = d.GlobalZ; Heading = d.Heading;
            FuelSeconds = d.FuelSeconds; IsLit = d.IsLit;
        }
        public CampSnapshot CaptureSnapshot() => new CampSnapshot { Id = Id, GlobalX = GlobalX, GroundY = GroundY,
            GlobalZ = GlobalZ, Heading = Heading, FuelSeconds = FuelSeconds, IsLit = IsLit };
    }

    /// <summary>Owns survival transactions and claims independently of Unity, input, rendering and persistence transport.</summary>
    public sealed class SurvivalSession
    {
        public const int MaximumCamps = 4, MaximumClaims = 16384;
        public const double FuelPerWood = 180;
        private readonly List<SurvivalCamp> camps = new List<SurvivalCamp>(MaximumCamps);
        private readonly HashSet<string> claims = new HashSet<string>(StringComparer.Ordinal);
        private int nextCampId = 1;
        public SurvivalState State { get; private set; } = new SurvivalState();
        public SurvivalInventory Inventory { get; private set; } = SurvivalInventory.Starter();
        public SurvivalMetrics Metrics { get; private set; } = new SurvivalMetrics();
        public bool ScopeAttached { get; private set; } = true;
        public IReadOnlyList<SurvivalCamp> Camps { get; }
        public SurvivalSession() { Camps = camps.AsReadOnly(); }

        public SurvivalDamage Tick(double seconds, SurvivalEnvironment environment, double distance = 0)
        {
            if (!SurvivalValidation.Finite(seconds) || seconds <= 0) return default;
            SurvivalValidation.Range(seconds, 0, 86400, "tick"); SurvivalValidation.Range(distance, 0, 100000, "distance");
            SurvivalDamage damage = State.Tick(seconds, environment);
            foreach (SurvivalCamp camp in camps)
            {
                if (!camp.IsLit) continue;
                double burned = Math.Min(camp.FuelSeconds, seconds); camp.FuelSeconds -= burned; Metrics.BurnFuel(burned);
                if (camp.FuelSeconds <= 0) { camp.FuelSeconds = 0; camp.IsLit = false; }
            }
            Metrics.Tick(seconds, distance, environment, damage, State.Wetness); return damage;
        }

        public SurvivalActionResult GatherWood(string locationKey) => Claim(locationKey, SurvivalItem.Wood, 3, SurvivalMetricEvent.WoodGathered, 3);
        public SurvivalActionResult Harvest(string spawnKey, int portions, bool fishing)
        {
            if (portions < 1 || portions > 4 || (fishing && portions != 1)) return SurvivalActionResult.Fail("Invalid harvest.");
            return Claim(spawnKey, SurvivalItem.RawMeat, portions, fishing ? SurvivalMetricEvent.FishCaught : SurvivalMetricEvent.AnimalsHarvested, 1);
        }
        public bool IsClaimed(string key) => claims.Contains(key);
        private SurvivalActionResult Claim(string key, SurvivalItem reward, int quantity, SurvivalMetricEvent metric, int amount)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > 160) return SurvivalActionResult.Fail("Invalid resource identity.");
            if (claims.Contains(key)) return SurvivalActionResult.Fail("This resource has already been gathered.");
            if (claims.Count >= MaximumClaims) return SurvivalActionResult.Fail("Resource history limit reached for this expedition.");
            if (!Inventory.TryExchange(Array.Empty<ItemAmount>(), new[] { new ItemAmount(reward, quantity) })) return SurvivalActionResult.Fail("Your pack is full.");
            claims.Add(key); Metrics.Record(metric, amount);
            return SurvivalActionResult.Ok(reward == SurvivalItem.Wood ? "Gathered 3 pieces of fallen wood." : "Collected " + quantity + " raw food portion(s).");
        }

        public SurvivalActionResult PlaceCamp(double x, double y, double z, float heading, out SurvivalCamp camp)
        {
            camp = null!;
            if (camps.Count >= MaximumCamps || nextCampId == int.MaxValue) return SurvivalActionResult.Fail("Camp limit reached.");
            var candidate = new SurvivalCamp(new CampSnapshot { Id = nextCampId, GlobalX = x, GroundY = y, GlobalZ = z, Heading = heading });
            if (!Inventory.TryExchange(new[] { new ItemAmount(SurvivalItem.TentKit, 1), new ItemAmount(SurvivalItem.FireKit, 1) }, Array.Empty<ItemAmount>()))
                return SurvivalActionResult.Fail("You need a tent kit and a fire kit.");
            camps.Add(candidate); nextCampId++; camp = candidate; Metrics.Record(SurvivalMetricEvent.CampsPlaced);
            return SurvivalActionResult.Ok("Camp pitched. Add wood and light the fire.");
        }
        public SurvivalCamp? FindCamp(int id) { foreach (SurvivalCamp camp in camps) if (camp.Id == id) return camp; return null; }
        public SurvivalActionResult RecoverCamp(int id)
        {
            SurvivalCamp? camp = FindCamp(id);
            if (camp == null) return SurvivalActionResult.Fail("No camp here.");
            if (camp.IsLit) return SurvivalActionResult.Fail("Extinguish the fire before packing the camp.");
            if (!Inventory.TryExchange(Array.Empty<ItemAmount>(), new[] { new ItemAmount(SurvivalItem.TentKit, 1), new ItemAmount(SurvivalItem.FireKit, 1) }))
                return SurvivalActionResult.Fail("Make room for both kits in your pack.");
            Metrics.DiscardFuel(camp.FuelSeconds); camps.Remove(camp); Metrics.Record(SurvivalMetricEvent.CampsRecovered);
            return SurvivalActionResult.Ok("Recovered tent and fire kits. Remaining firewood stays behind.");
        }
        public SurvivalActionResult RefuelFire(int id)
        {
            SurvivalCamp? camp = FindCamp(id);
            if (camp == null) return SurvivalActionResult.Fail("No fire here.");
            if (camp.FuelSeconds > 900 - FuelPerWood) return SurvivalActionResult.Fail("The fire already has enough fuel.");
            if (!Inventory.TryExchange(new[] { new ItemAmount(SurvivalItem.Wood, 1) }, Array.Empty<ItemAmount>())) return SurvivalActionResult.Fail("Gather more wood first.");
            camp.FuelSeconds += FuelPerWood; return SurvivalActionResult.Ok("Added three minutes of fire fuel.");
        }
        public SurvivalActionResult LightFire(int id)
        {
            SurvivalCamp? camp = FindCamp(id);
            if (camp == null) return SurvivalActionResult.Fail("No fire here.");
            if (camp.IsLit) return SurvivalActionResult.Fail("The fire is already burning.");
            if (camp.FuelSeconds <= 0) { SurvivalActionResult fuel = RefuelFire(id); if (!fuel.Success) return fuel; }
            camp.IsLit = true; Metrics.Record(SurvivalMetricEvent.FiresLit); return SurvivalActionResult.Ok("Fire lit. Stay nearby to warm up and dry out.");
        }
        public SurvivalActionResult ExtinguishFire(int id)
        {
            SurvivalCamp? camp = FindCamp(id);
            if (camp == null || !camp.IsLit) return SurvivalActionResult.Fail("No burning fire here.");
            camp.IsLit = false; return SurvivalActionResult.Ok("Fire extinguished; unused fuel is retained.");
        }
        public SurvivalActionResult CookFood(int id)
        {
            SurvivalCamp? camp = FindCamp(id);
            if (camp == null || !camp.IsLit) return SurvivalActionResult.Fail("Cooking needs a burning campfire.");
            if (!Inventory.TryExchange(new[] { new ItemAmount(SurvivalItem.RawMeat, 1) }, new[] { new ItemAmount(SurvivalItem.CookedMeat, 1) }))
                return SurvivalActionResult.Fail("There is no raw food to cook.");
            Metrics.Record(SurvivalMetricEvent.FoodCooked); return SurvivalActionResult.Ok("One cooked meal is ready.");
        }
        public SurvivalActionResult EatFood()
        {
            if (State.Food > 0.90) return SurvivalActionResult.Fail("You are already well fed.");
            SurvivalItem food = Inventory.Count(SurvivalItem.CookedMeat) > 0 ? SurvivalItem.CookedMeat : SurvivalItem.Ration;
            if (!Inventory.TryExchange(new[] { new ItemAmount(food, 1) }, Array.Empty<ItemAmount>())) return SurvivalActionResult.Fail("You have no cooked food or rations.");
            State.Eat(food == SurvivalItem.CookedMeat ? 0.45 : 0.32); Metrics.Record(SurvivalMetricEvent.MealsEaten);
            return SurvivalActionResult.Ok("Meal eaten.");
        }
        public void Respawn() { State.Respawn(); Metrics.Record(SurvivalMetricEvent.Respawns); }

        public SurvivalActionResult ToggleScopeAttached()
        {
            var item = new[] { new ItemAmount(SurvivalItem.RifleScope, 1) };
            bool transferred = ScopeAttached ? Inventory.TryExchange(Array.Empty<ItemAmount>(), item)
                : Inventory.TryExchange(item, Array.Empty<ItemAmount>());
            if (!transferred) return SurvivalActionResult.Fail(ScopeAttached
                ? "Make room in the pack before removing the scope." : "The scope is missing from the pack.");
            ScopeAttached = !ScopeAttached;
            Metrics.Record(ScopeAttached ? SurvivalMetricEvent.ScopesAttached : SurvivalMetricEvent.ScopesDetached);
            return SurvivalActionResult.Ok(ScopeAttached ? "Scope attached to the rifle." : "Scope stowed in the pack. Iron sights ready.");
        }

        public SurvivalSnapshot CaptureSnapshot()
        {
            var storedCamps = new CampSnapshot[camps.Count];
            for (int i = 0; i < camps.Count; i++) storedCamps[i] = camps[i].CaptureSnapshot();
            var claimed = new string[claims.Count]; claims.CopyTo(claimed); Array.Sort(claimed, StringComparer.Ordinal);
            return new SurvivalSnapshot { NextCampId = nextCampId, ScopeDetached = !ScopeAttached, State = State.CaptureSnapshot(), Inventory = Inventory.CaptureSnapshot(),
                Metrics = Metrics.CaptureSnapshot().ToData(), Camps = storedCamps, ClaimedResources = claimed };
        }
        public static SurvivalSession Restore(SurvivalSnapshot data)
        {
            if (data == null || data.Version != 1 || data.NextCampId < 1 || data.Camps == null || data.Camps.Length > MaximumCamps
                || data.ClaimedResources == null || data.ClaimedResources.Length > MaximumClaims) throw new ArgumentException("Invalid survival snapshot.");
            var result = new SurvivalSession { State = SurvivalState.Restore(data.State), Inventory = SurvivalInventory.Restore(data.Inventory),
                Metrics = SurvivalMetrics.Restore(data.Metrics), nextCampId = data.NextCampId, ScopeAttached = !data.ScopeDetached };
            foreach (CampSnapshot stored in data.Camps)
            {
                var camp = new SurvivalCamp(stored);
                if (camp.Id >= data.NextCampId || result.FindCamp(camp.Id) != null) throw new ArgumentException("Duplicate or invalid camp identity.");
                result.camps.Add(camp);
            }
            foreach (string claim in data.ClaimedResources)
                if (string.IsNullOrWhiteSpace(claim) || claim.Length > 160 || !result.claims.Add(claim)) throw new ArgumentException("Invalid resource claim history.");
            result.ValidateAccounting();
            return result;
        }

        private void ValidateAccounting()
        {
            SurvivalMetricsSnapshot m = Metrics.CaptureSnapshot();
            bool balanced = Inventory.Acquired(SurvivalItem.TentKit) == 1 + m.CampsRecovered
                && Inventory.Acquired(SurvivalItem.FireKit) == 1 + m.CampsRecovered
                && Inventory.Spent(SurvivalItem.TentKit) == m.CampsPlaced && Inventory.Spent(SurvivalItem.FireKit) == m.CampsPlaced
                && camps.Count == m.CampsPlaced - m.CampsRecovered && nextCampId == m.CampsPlaced + 1
                && Inventory.Acquired(SurvivalItem.Wood) == 4 + m.WoodGathered && m.WoodGathered % 3 == 0
                && Inventory.Acquired(SurvivalItem.Ration) == 3
                && Inventory.Spent(SurvivalItem.RawMeat) == m.FoodCooked && Inventory.Acquired(SurvivalItem.CookedMeat) == m.FoodCooked
                && Inventory.Spent(SurvivalItem.CookedMeat) + Inventory.Spent(SurvivalItem.Ration) == m.MealsEaten
                && Inventory.Acquired(SurvivalItem.RawMeat) >= m.AnimalsHarvested + m.FishCaught
                && Inventory.Acquired(SurvivalItem.RawMeat) <= m.AnimalsHarvested * 4 + m.FishCaught
                && claims.Count == m.WoodGathered / 3 + m.AnimalsHarvested + m.FishCaught;
            balanced &= Inventory.Count(SurvivalItem.RifleScope) == (ScopeAttached ? 0 : 1)
                && Inventory.Acquired(SurvivalItem.RifleScope) == 1 + m.ScopesDetached
                && Inventory.Spent(SurvivalItem.RifleScope) == 1 + m.ScopesAttached;
            double fuel = m.FuelSecondsBurned + m.FuelSecondsDiscarded;
            foreach (SurvivalCamp camp in camps) fuel += camp.FuelSeconds;
            if (!balanced || Math.Abs(fuel - Inventory.Spent(SurvivalItem.Wood) * FuelPerWood) > 0.001
                || Math.Abs(State.ElapsedSeconds - m.ActiveSeconds) > 0.001)
                throw new ArgumentException("Survival actions, inventory and fuel accounting do not balance.");
        }
    }
}
