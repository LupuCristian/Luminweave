using ForestExpedition.Rendering;
using ForestExpedition.Survival;

namespace ForestExpedition.Tests;

public sealed class WeatherTimelineTests
{
    [Fact]
    public void BeginsInEstablishedStormThenOffersShorterLulls()
    {
        WeatherConditions initial = WeatherTimeline.Sample(0), lull = WeatherTimeline.Sample(300), squall = WeatherTimeline.Sample(660);
        Assert.Equal(0.85, initial.Rain, 10);
        Assert.Equal(1, initial.IlluminationScale);
        Assert.True(lull.Rain < initial.Rain * 0.5);
        Assert.True(squall.Rain > lull.Rain * 2);
        Assert.True(squall.WindSpeed > lull.WindSpeed);
        Assert.True(squall.AirTemperatureC < lull.AirTemperatureC);
        Assert.True(squall.FogDistanceScale < lull.FogDistanceScale);
        int rainySeconds = 0;
        for (int i = 0; i < WeatherTimeline.FrontPeriodSeconds; i++)
            if (WeatherTimeline.Sample(i).Rain > 0.5) rainySeconds++;
        Assert.True(rainySeconds > WeatherTimeline.FrontPeriodSeconds * 0.65);
    }

    [Fact]
    public void ZeroRainCeilingNeverProducesRainAndOtherCeilingsRemainBounded()
    {
        for (int i = 0; i < 4000; i += 7)
        {
            Assert.Equal(0, WeatherTimeline.Sample(i, 0).Rain);
            WeatherConditions sample = WeatherTimeline.Sample(i, 0.35);
            Assert.InRange(sample.Rain, 0, 0.35);
            Assert.InRange(sample.Gust, 0, 1);
            Assert.InRange(sample.WindSpeed, 2, 11);
            Assert.InRange(sample.IlluminationScale, 0.9, 1.12);
        }
    }

    [Fact]
    public void FrontsAndCycleBoundaryAreContinuous()
    {
        foreach (double boundary in new double[] { 120, 300, 420, 660, 900, 1140, 1320 })
        {
            WeatherConditions before = WeatherTimeline.Sample(boundary - 0.001), after = WeatherTimeline.Sample(boundary + 0.001);
            Assert.True(Math.Abs(before.Rain - after.Rain) < 0.00001);
            Assert.True(Math.Abs(before.FogDistanceScale - after.FogDistanceScale) < 0.00001);
            Assert.True(Math.Abs(before.WindSpeed - after.WindSpeed) < 0.002);
        }
    }

    [Fact]
    public void RestoredExpeditionClockReproducesExposureWithoutAccumulationDrift()
    {
        var session = new SurvivalSession();
        session.Tick(712.375, new SurvivalEnvironment(7, 0.85, 6, false, 0, false, 0), 0);
        SurvivalSession restored = SurvivalSession.Restore(session.CaptureSnapshot());
        WeatherConditions before = WeatherTimeline.Sample(session.State.ElapsedSeconds), after = WeatherTimeline.Sample(restored.State.ElapsedSeconds);
        Assert.Equal(before.Rain, after.Rain);
        Assert.Equal(before.WindSpeed, after.WindSpeed);
        Assert.Equal(before.Gust, after.Gust);
        Assert.Equal(before.IlluminationScale, after.IlluminationScale);
        Assert.Equal(WeatherTimeline.Sample(1e12).Rain, WeatherTimeline.Sample(1e12 % WeatherTimeline.FrontPeriodSeconds).Rain);
    }

    [Fact]
    public void InvalidClockAndCeilingAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WeatherTimeline.Sample(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => WeatherTimeline.Sample(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => WeatherTimeline.Sample(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => WeatherTimeline.Sample(0, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => WeatherTimeline.Sample(0, 1.01));
    }
}
