using ForestExpedition.Player;

namespace ForestExpedition.Tests;

public sealed class ExplorerVitalsTests
{
    [Fact]
    public void HoldingBreathOnlyDamagesAfterOxygenRunsOut()
    {
        var vitals = new ExplorerVitals();
        vitals.Tick(34, false, true, true);
        Assert.Equal(1, vitals.Health);
        vitals.Tick(4, false, true, true);
        Assert.InRange(vitals.Health, 0.7499f, 0.7501f);
        Assert.Equal(0, vitals.Breath);
    }

    [Fact]
    public void SurfacingRestoresBreathBeforeInjuriesHeal()
    {
        var vitals = new ExplorerVitals();
        vitals.Tick(38, false, true, true);
        var injuredHealth = vitals.Health;
        vitals.Tick(4, false, false, true);
        Assert.Equal(1, vitals.Breath);
        Assert.Equal(injuredHealth, vitals.Health);
    }

    [Fact]
    public void ExhaustionRequiresRecoveryBeforeSprintingAgain()
    {
        var vitals = new ExplorerVitals();
        vitals.Tick(16, true, false, false);
        Assert.True(vitals.IsExhausted);
        Assert.False(vitals.CanSprint);
        for (int i = 0; i < 20; i++) vitals.Tick(0.1f, false, false, false);
        Assert.False(vitals.CanSprint);
        for (int i = 0; i < 40; i++) vitals.Tick(0.1f, false, false, false);
        Assert.True(vitals.CanSprint);
    }

    [Theory]
    [InlineData(7, 1)]
    [InlineData(11, 1)]
    [InlineData(20.5f, 0.5f)]
    [InlineData(35, 0)]
    public void LandingDamageDependsOnImpactSpeed(float speed, float expectedHealth)
    {
        var vitals = new ExplorerVitals();
        vitals.ApplyLanding(speed);
        Assert.Equal(expectedHealth, vitals.Health, 4);
    }

    [Fact]
    public void DeathRequiresRespawnAndCannotHealByWaiting()
    {
        var vitals = new ExplorerVitals();
        vitals.Damage(2);
        vitals.Tick(1000, false, false, false);
        Assert.False(vitals.IsAlive);
        Assert.False(vitals.CanSprint);
        vitals.Restore();
        Assert.True(vitals.IsAlive);
        Assert.True(vitals.CanSprint);
        Assert.Equal(1, vitals.Health);
        Assert.Equal(1, vitals.Breath);
    }

    [Fact]
    public void InvalidTimeAndDamageNeverPoisonSurvivalState()
    {
        var vitals = new ExplorerVitals();
        foreach (float value in new[] { float.NaN, float.PositiveInfinity, -1f })
        {
            vitals.Tick(value, true, true, true);
            vitals.Damage(value);
        }
        Assert.Equal(1, vitals.Health);
        Assert.Equal(1, vitals.Breath);
        Assert.Equal(1, vitals.Stamina);
    }
}
