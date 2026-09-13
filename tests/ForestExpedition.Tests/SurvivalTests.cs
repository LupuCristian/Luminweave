using ForestExpedition.Survival;

namespace ForestExpedition.Tests;

public sealed class SurvivalTests
{
    [Fact]
    public void OutdoorFirePartiallyDriesInHeavyRainButShelterDriesFasterAndImmersionStaysWet()
    {
        var soaked = new SurvivalState();
        soaked.Tick(8, new SurvivalEnvironment(6, 1, 7, false, 0, true, 0));
        var exposed = SurvivalState.Restore(soaked.CaptureSnapshot());
        var warmRain = SurvivalState.Restore(soaked.CaptureSnapshot());
        var warmShelter = SurvivalState.Restore(soaked.CaptureSnapshot());
        var immersed = SurvivalState.Restore(soaked.CaptureSnapshot());
        exposed.Tick(180, new SurvivalEnvironment(6, 1, 7, false, 0, false, 0));
        warmRain.Tick(180, new SurvivalEnvironment(6, 1, 7, false, 0.2, false, 0));
        warmShelter.Tick(180, new SurvivalEnvironment(6, 1, 7, true, 0.8, false, 0));
        immersed.Tick(180, new SurvivalEnvironment(6, 1, 7, false, 1, true, 0));
        Assert.True(warmRain.Wetness < exposed.Wetness - 0.18);
        Assert.True(warmRain.Wetness > 0.5); // A modest fire does not erase heavy open rainfall.
        Assert.True(warmRain.BodyTemperatureC > exposed.BodyTemperatureC);
        Assert.True(warmShelter.Wetness < 0.01);
        Assert.True(immersed.Wetness > 0.995);
    }

    [Fact]
    public void HabitatClaimsSurviveReloadWithoutConsumingOtherFishSlots()
    {
        string first = HabitatHarvestIdentity.Create("Trout", 4, 3.5, -0.2);
        string revisit = HabitatHarvestIdentity.Create("Trout", 4, 40, -60);
        Assert.Equal(first, revisit);
        Assert.NotEqual(first, HabitatHarvestIdentity.Create("Trout", 5, 3.5, -0.2));
        Assert.NotEqual(first, HabitatHarvestIdentity.Create("Rabbit", 4, 3.5, -0.2));
        Assert.NotEqual(first, HabitatHarvestIdentity.Create("Trout", 4, 3.5, 0.2));
        var session = new SurvivalSession();
        Assert.True(session.Harvest(first, 1, true).Success);
        var restored = SurvivalSession.Restore(session.CaptureSnapshot());
        Assert.False(restored.Harvest(revisit, 1, true).Success);
        Assert.True(restored.Harvest(HabitatHarvestIdentity.Create("Trout", 5, 40, -60), 1, true).Success);
        Assert.Equal(2, restored.Inventory.Count(SurvivalItem.RawMeat));
    }

    [Fact]
    public void ScopeMovesBetweenPackAndRifleAcrossSavedRoundTrips()
    {
        var session = new SurvivalSession();
        Assert.True(session.ScopeAttached);
        Assert.Equal(0, session.Inventory.Count(SurvivalItem.RifleScope));
        Assert.True(session.ToggleScopeAttached().Success);
        Assert.False(session.ScopeAttached);
        Assert.Equal(1, session.Inventory.Count(SurvivalItem.RifleScope));
        session = SurvivalSession.Restore(session.CaptureSnapshot());
        Assert.False(session.ScopeAttached);
        Assert.True(session.ToggleScopeAttached().Success);
        session = SurvivalSession.Restore(session.CaptureSnapshot());
        Assert.True(session.ScopeAttached);
        Assert.Equal(0, session.Inventory.Count(SurvivalItem.RifleScope));
        Assert.Equal(1, session.Metrics.CaptureSnapshot().ScopesDetached);
        Assert.Equal(1, session.Metrics.CaptureSnapshot().ScopesAttached);
        Assert.Equal(2, session.Inventory.Acquired(SurvivalItem.RifleScope));
        Assert.Equal(2, session.Inventory.Spent(SurvivalItem.RifleScope));
    }

    [Fact]
    public void FullPackCannotDetachOrLoseTheEquippedScope()
    {
        var session = new SurvivalSession();
        for (int i = 0; i < 23; i++) Assert.True(session.GatherWood("wood/full/" + i).Success);
        Assert.True(session.Harvest("fish/full/1", 1, true).Success);
        Assert.True(session.Harvest("fish/full/2", 1, true).Success);
        Assert.Equal(SurvivalInventory.Capacity, session.Inventory.TotalCount);
        Assert.False(session.ToggleScopeAttached().Success);
        Assert.True(session.ScopeAttached);
        Assert.Equal(0, session.Inventory.Count(SurvivalItem.RifleScope));
        Assert.Equal(0, session.Metrics.CaptureSnapshot().ScopesDetached);
        SurvivalSession.Restore(session.CaptureSnapshot());
    }

    [Fact]
    public void LegacySixItemSaveRestoresOneEquippedScopeAndRejectsDuplication()
    {
        var snapshot = new SurvivalSession().CaptureSnapshot();
        snapshot.Inventory = snapshot.Inventory.Where(e => e.Item != SurvivalItem.RifleScope).ToArray();
        var restored = SurvivalSession.Restore(snapshot);
        Assert.True(restored.ScopeAttached);
        Assert.Equal(1, restored.Inventory.Acquired(SurvivalItem.RifleScope));
        Assert.Equal(1, restored.Inventory.Spent(SurvivalItem.RifleScope));
        snapshot.ScopeDetached = true;
        Assert.Throws<ArgumentException>(() => SurvivalSession.Restore(snapshot));
        snapshot = restored.CaptureSnapshot();
        snapshot.Inventory.Single(e => e.Item == SurvivalItem.RifleScope).Count = 1;
        snapshot.Inventory.Single(e => e.Item == SurvivalItem.RifleScope).Acquired = 2;
        Assert.Throws<ArgumentException>(() => SurvivalSession.Restore(snapshot));
    }

    [Fact]
    public void FishingCannotCreateAnUnaccountedMultiPortionYield()
    {
        var session = new SurvivalSession();
        Assert.False(session.Harvest("fish/witness", 4, true).Success);
        Assert.Equal(0, session.Inventory.Count(SurvivalItem.RawMeat));
        Assert.False(session.IsClaimed("fish/witness"));
        Assert.True(session.Harvest("fish/witness", 1, true).Success);
        Assert.Equal(1, SurvivalSession.Restore(session.CaptureSnapshot()).Metrics.CaptureSnapshot().FishCaught);
    }
    private static readonly SurvivalEnvironment ColdRain = new(5, 0.95, 8, false, 0, false, 0);
    private static readonly SurvivalEnvironment WarmShelter = new(5, 0.95, 8, true, 0.85, false, 0);

    [Fact]
    public void FailedExchangeDoesNotSpendOrCreateItems()
    {
        var inventory = SurvivalInventory.Starter();
        Assert.False(inventory.TryExchange([new(SurvivalItem.RawMeat, 1)], [new(SurvivalItem.CookedMeat, 1)]));
        Assert.Equal(0, inventory.Count(SurvivalItem.CookedMeat));
        Assert.Equal(4, inventory.Count(SurvivalItem.Wood));
        foreach (SurvivalItem item in Enum.GetValues<SurvivalItem>())
            Assert.Equal(inventory.Count(item), inventory.Acquired(item) - inventory.Spent(item));
    }

    [Fact]
    public void CapacityFailureIsAtomicIncludingItsCosts()
    {
        var inventory = SurvivalInventory.Starter();
        Assert.False(inventory.TryExchange([new(SurvivalItem.Wood, 1)], [new(SurvivalItem.RawMeat, 80)]));
        Assert.Equal(4, inventory.Count(SurvivalItem.Wood));
        Assert.Equal(0, inventory.Spent(SurvivalItem.Wood));
    }

    [Fact]
    public void DuplicateCostsAreAggregatedBeforeMutation()
    {
        var inventory = SurvivalInventory.Starter();
        Assert.False(inventory.TryExchange([new(SurvivalItem.Wood, 3), new(SurvivalItem.Wood, 3)], []));
        Assert.Equal(4, inventory.Count(SurvivalItem.Wood));
    }

    [Fact]
    public void RainAndWindChillWhileShelterAndFireDryAndWarm()
    {
        var exposed = new SurvivalState();
        SurvivalDamage damage = exposed.Tick(600, ColdRain);
        Assert.True(exposed.Wetness > 0.85);
        Assert.True(exposed.BodyTemperatureC < 34.5);
        Assert.True(damage.Cold > 0);
        double before = exposed.BodyTemperatureC;
        exposed.Tick(360, WarmShelter);
        Assert.True(exposed.Wetness < 0.05);
        Assert.True(exposed.BodyTemperatureC > before + 2);
        Assert.True(exposed.BodyTemperatureC > 36.5);
    }

    [Fact]
    public void ThermalFoodAndDamageOutcomesRemainStableAcrossTimesteps()
    {
        var coarse = new SurvivalState(); var fine = new SurvivalState();
        double coarseDamage = 0, fineDamage = 0;
        for (int i = 0; i < 1200; i++) coarseDamage += coarse.Tick(0.5, ColdRain).Total;
        for (int i = 0; i < 60000; i++) fineDamage += fine.Tick(0.01, ColdRain).Total;
        Assert.InRange(Math.Abs(coarse.Wetness - fine.Wetness), 0, 0.000001);
        Assert.InRange(Math.Abs(coarse.BodyTemperatureC - fine.BodyTemperatureC), 0, 0.01);
        Assert.InRange(Math.Abs(coarse.Food - fine.Food), 0, 0.0001);
        Assert.InRange(Math.Abs(coarseDamage - fineDamage), 0, 0.002);
    }

    [Fact]
    public void HungerHurtsOnlyAfterFoodIsDepletedAndEatingStopsIt()
    {
        var session = new SurvivalSession();
        SurvivalDamage damage = session.Tick(1900, new SurvivalEnvironment(16, 0, 0, true, 0, false, 0));
        Assert.Equal(0, session.State.Food);
        Assert.True(damage.Hunger > 0);
        Assert.True(session.EatFood().Success);
        Assert.Equal(2, session.Inventory.Count(SurvivalItem.Ration));
        Assert.Equal(0, session.Tick(1, WarmShelter).Hunger);
    }

    [Fact]
    public void CampKitsAndFuelRemainConservedAcrossSaveAndRecovery()
    {
        var session = new SurvivalSession();
        Assert.True(session.PlaceCamp(123456789.125, 2, -987654321.875, 30, out var camp).Success);
        Assert.Equal(0, session.Inventory.Count(SurvivalItem.TentKit));
        Assert.True(session.LightFire(camp.Id).Success);
        session.Tick(45, WarmShelter);
        Assert.Equal(135, camp.FuelSeconds, 7);
        Assert.False(session.RecoverCamp(camp.Id).Success);
        Assert.True(session.ExtinguishFire(camp.Id).Success);
        session.Tick(45, ColdRain);
        var resumed = SurvivalSession.Restore(session.CaptureSnapshot());
        Assert.Equal(123456789.125, resumed.Camps[0].GlobalX);
        Assert.Equal(135, resumed.Camps[0].FuelSeconds, 7);
        Assert.True(resumed.RecoverCamp(camp.Id).Success);
        Assert.False(resumed.RecoverCamp(camp.Id).Success);
        Assert.Equal(1, resumed.Inventory.Count(SurvivalItem.TentKit));
        Assert.Equal(1, resumed.Inventory.Count(SurvivalItem.FireKit));
        Assert.Equal(3, resumed.Inventory.Count(SurvivalItem.Wood));
        Assert.Equal(135, resumed.Metrics.CaptureSnapshot().FuelSecondsDiscarded, 7);
        SurvivalSession.Restore(resumed.CaptureSnapshot());
    }

    [Fact]
    public void FireNeverBurnsNegativeFuelOrContinuesAfterItRunsOut()
    {
        var session = new SurvivalSession(); session.PlaceCamp(0, 2, 0, 0, out var camp); session.LightFire(camp.Id);
        session.Tick(1000, ColdRain);
        Assert.Equal(0, camp.FuelSeconds); Assert.False(camp.IsLit);
        Assert.Equal(180, session.Metrics.CaptureSnapshot().FuelSecondsBurned);
        SurvivalSession.Restore(session.CaptureSnapshot());
    }

    [Fact]
    public void ClaimsAndFoodTransformationsCannotDuplicateAfterReload()
    {
        var session = new SurvivalSession();
        Assert.True(session.GatherWood("wood:1:2").Success);
        Assert.False(session.GatherWood("wood:1:2").Success);
        Assert.True(session.Harvest("animal:4:1", 4, false).Success);
        Assert.False(session.Harvest("animal:4:1", 4, false).Success);
        session.PlaceCamp(0, 2, 0, 0, out var camp); session.LightFire(camp.Id);
        Assert.True(session.CookFood(camp.Id).Success);
        Assert.True(session.EatFood().Success);
        var resumed = SurvivalSession.Restore(session.CaptureSnapshot());
        Assert.False(resumed.Harvest("animal:4:1", 4, false).Success);
        Assert.False(resumed.GatherWood("wood:1:2").Success);
        Assert.Equal(3, resumed.Inventory.Count(SurvivalItem.RawMeat));
        Assert.Equal(1, resumed.Metrics.CaptureSnapshot().FoodCooked);
        Assert.Equal(1, resumed.Metrics.CaptureSnapshot().MealsEaten);
    }

    [Fact]
    public void CapturedMetricsAndSerializedDtosCannotMutateLiveState()
    {
        var session = new SurvivalSession();
        var metrics = session.Metrics.CaptureSnapshot();
        var save = session.CaptureSnapshot();
        session.GatherWood("wood:new");
        save.Inventory[(int)SurvivalItem.Wood].Count = 70;
        save.Metrics.WoodGathered = 999;
        Assert.Equal(0, metrics.WoodGathered);
        Assert.Equal(7, session.Inventory.Count(SurvivalItem.Wood));
        Assert.Equal(3, session.Metrics.CaptureSnapshot().WoodGathered);
        Assert.Throws<ArgumentException>(() => SurvivalSession.Restore(save));
    }

    [Fact]
    public void CrossLedgerTamperingAndInvalidNumbersAreRejected()
    {
        var session = new SurvivalSession();
        var save = session.CaptureSnapshot(); save.Metrics.FoodCooked = 1;
        Assert.Throws<ArgumentException>(() => SurvivalSession.Restore(save));
        save = session.CaptureSnapshot(); save.State.BodyTemperatureC = double.NaN;
        Assert.Throws<ArgumentException>(() => SurvivalSession.Restore(save));
        save = session.CaptureSnapshot(); save.Inventory[0].Spent = 2;
        Assert.Throws<ArgumentException>(() => SurvivalSession.Restore(save));
    }

    [Fact]
    public void RespawnRestoresPlayableThermalStateWithoutCreatingInventory()
    {
        var session = new SurvivalSession(); session.Tick(2000, ColdRain);
        int supplies = session.Inventory.TotalCount;
        session.Respawn();
        Assert.Equal(supplies, session.Inventory.TotalCount);
        Assert.Equal(36.8, session.State.BodyTemperatureC);
        Assert.True(session.State.Food >= 0.45);
        Assert.Equal(1, session.Metrics.CaptureSnapshot().Respawns);
        SurvivalSession.Restore(session.CaptureSnapshot());
    }
}
