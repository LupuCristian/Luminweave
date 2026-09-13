using System.Numerics;
using ForestExpedition.Player;
using ForestExpedition.Rendering;

namespace ForestExpedition.Tests;

public sealed class BallisticAtmosphereTests
{
    private static readonly Vector3 Gravity = new(0, -9.81f, 0);

    [Fact]
    public void CrosswindDeflectsTowardMovingAirWithoutArtificialExtraDrop()
    {
        var calm = Fly(new BallisticAtmosphere(Vector3.Zero, 15, 0.5f));
        var windy = Fly(new BallisticAtmosphere(new Vector3(8, 0, 0), 15, 0.5f));
        Assert.InRange(calm.Position.X, -0.00001f, 0.00001f);
        Assert.True(windy.Position.X > calm.Position.X + 0.3f);
        Assert.True(windy.Velocity.X > 0);
        Assert.Equal(calm.Position.Y, windy.Position.Y, 4);
        Assert.Equal(calm.Position.Z, windy.Position.Z, 4);
    }

    [Fact]
    public void ReversingWindReversesDriftAndTailwindPreservesMoreForwardSpeed()
    {
        var left = Fly(new BallisticAtmosphere(new Vector3(-8, 0, 0), 15, 0.5f));
        var right = Fly(new BallisticAtmosphere(new Vector3(8, 0, 0), 15, 0.5f));
        var headwind = Fly(new BallisticAtmosphere(new Vector3(0, 0, -8), 15, 0.5f));
        var tailwind = Fly(new BallisticAtmosphere(new Vector3(0, 0, 8), 15, 0.5f));
        Assert.Equal(-left.Position.X, right.Position.X, 5);
        Assert.True(tailwind.Velocity.Z > headwind.Velocity.Z);
    }

    [Fact]
    public void ColdAirCreatesMoreDragAndHumidityHasASmallerOppositeEffect()
    {
        var cold = new BallisticAtmosphere(Vector3.Zero, -10, 0.5f);
        var warm = new BallisticAtmosphere(Vector3.Zero, 30, 0.5f);
        var dry = new BallisticAtmosphere(Vector3.Zero, 15, 0);
        var humid = new BallisticAtmosphere(Vector3.Zero, 15, 1);
        Assert.True(cold.RelativeDensity > warm.RelativeDensity);
        Assert.True(dry.RelativeDensity > humid.RelativeDensity);
        float thermalDifference = Fly(warm).Velocity.Z - Fly(cold).Velocity.Z;
        float humidityDifference = Fly(humid).Velocity.Z - Fly(dry).Velocity.Z;
        Assert.True(thermalDifference > 2);
        Assert.True(humidityDifference > 0.1f && humidityDifference < thermalDifference);
    }

    [Fact]
    public void HigherGameAltitudeReducesAirDragWithoutChangingGravity()
    {
        var low = new BallisticAtmosphere(Vector3.Zero, 15, 0.5f);
        var high = low.AtAltitude(1500);
        Assert.True(high.RelativeDensity < low.RelativeDensity);
        Assert.True(Fly(high).Velocity.Z > Fly(low).Velocity.Z);
        Assert.True(Fly(high).Position.Y < 0 && Fly(low).Position.Y < 0);
    }

    [Fact]
    public void WindIntegrationIsStableAcrossPartitionsAndWorldRebases()
    {
        var air = new BallisticAtmosphere(new Vector3(7, 0, -3), 6, 0.9f, 35);
        var once = Vector3.Zero; var velocity = new Vector3(0, 3, 240);
        var stepped = once; var steppedVelocity = velocity;
        air.Advance(ref once, ref velocity, 1.2f, Gravity, 0.11f);
        for (int i = 0; i < 120; i++) air.Advance(ref stepped, ref steppedVelocity, 0.01f, Gravity, 0.11f);
        Assert.InRange(Vector3.Distance(once, stepped), 0, 0.003f);
        Assert.InRange(Vector3.Distance(velocity, steppedVelocity), 0, 0.003f);
        var shifted = new Vector3(-1056, 0, 96); var shiftedVelocity = new Vector3(0, 3, 240);
        air.Advance(ref shifted, ref shiftedVelocity, 1.2f, Gravity, 0.11f);
        Assert.InRange(Vector3.Distance(once, shifted + new Vector3(1056, 0, -96)), 0, 0.0002f);
        Assert.Equal(velocity, shiftedVelocity);
    }

    [Fact]
    public void ZeroDragDoesNotTurnWindIntoAnUnphysicalSideForce()
    {
        var position = Vector3.Zero; var velocity = new Vector3(0, 0, 240);
        BallisticMotion.Advance(ref position, ref velocity, 1, Gravity, 0, new Vector3(30, 0, 0));
        Assert.Equal(0, position.X);
        Assert.Equal(-4.905f, position.Y, 4);
        Assert.Equal(240, position.Z);
    }

    [Fact]
    public void HumidityUsesTheSameDeterministicSavedWeatherClock()
    {
        var squall = WeatherTimeline.Sample(0);
        var lull = WeatherTimeline.Sample(300);
        Assert.True(squall.RelativeHumidity > lull.RelativeHumidity);
        Assert.Equal(squall.RelativeHumidity, WeatherTimeline.Sample(WeatherTimeline.FrontPeriodSeconds).RelativeHumidity);
        Assert.InRange(lull.RelativeHumidity, 0.62, 0.98);
    }

    [Fact]
    public void InvalidAirAndWindFailBeforeFlightCanBeContaminated()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BallisticAtmosphere(Vector3.Zero, float.NaN, 0.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BallisticAtmosphere(Vector3.Zero, 15, 1.1f));
        var position = Vector3.One; var velocity = Vector3.UnitZ;
        Assert.Throws<ArgumentOutOfRangeException>(() => BallisticMotion.Advance(ref position, ref velocity, 1,
            Gravity, 0.11f, new Vector3(float.NaN, 0, 0)));
        Assert.Equal(Vector3.One, position);
        Assert.Equal(Vector3.UnitZ, velocity);
    }

    private static (Vector3 Position, Vector3 Velocity) Fly(BallisticAtmosphere atmosphere)
    {
        var position = Vector3.Zero; var velocity = new Vector3(0, 0, 240);
        atmosphere.Advance(ref position, ref velocity, 1, Gravity, 0.11f);
        return (position, velocity);
    }
}
