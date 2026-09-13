using ForestExpedition.World;

namespace ForestExpedition.Tests;

public sealed class WorldGeographyTests
{
    // Captured from the pre-v2 compiled sampler, before modifying its implementation.
    [Theory]
    [InlineData(31, -19, 1091369262)]
    [InlineData(-52.5, -192, 1076416375)]
    [InlineData(73.125, 192, 1089210457)]
    [InlineData(0, 0, -1067314167)]
    [InlineData(550.25, -143.5, 1095068727)]
    [InlineData(-1200.75, 44.125, 1087749279)]
    public void PreservedGroundMatchesPreMigrationFloatBytes(double x, double z, int expected)
    {
        Assert.Equal(expected, BitConverter.SingleToInt32Bits(new WorldSampler(18427).Height(x, z)));
        Assert.Equal(expected, BitConverter.SingleToInt32Bits(new WorldSampler(18427, new()).Height(x, z)));
    }

    [Theory]
    [InlineData(18427)]
    [InlineData(-712)]
    [InlineData(9317)]
    public void EntireSavedStripRetainsOldGroundChannelAndWidth(int seed)
    {
        var legacy = new WorldSampler(seed);
        var updated = new WorldSampler(seed, new WorldGenerationSnapshot { LegacyMinZ = -2547, LegacyMaxZ = 1167 });
        for (double z = -2547; z <= 1167; z += 61.9)
        {
            Assert.Equal(legacy.RiverCenter(z), updated.RiverCenter(z));
            Assert.Equal(legacy.RiverHalfWidth(z), updated.RiverHalfWidth(z));
            for (double x = -300; x <= 300; x += 11.1)
                Assert.Equal(BitConverter.SingleToInt32Bits(legacy.Height(x, z)), BitConverter.SingleToInt32Bits(updated.Height(x, z)));
        }
        Assert.Null(legacy.CaptureGeneration());
        Assert.Equal(1, legacy.GenerationVersion);
    }

    [Fact]
    public void PreservedStripAndTransitionJoinWithoutHeightOrDirectionSteps()
    {
        var sampler = new WorldSampler(18427, new());
        foreach (double join in new[] { -384d, -192, 192, 384 })
        {
            double center = sampler.RiverCenter(join);
            AssertContinuous(z => sampler.RiverCenter(z), join, 0.12);
            AssertContinuous(z => sampler.RiverHalfWidth(z), join, 0.12);
            for (double x = center - 100; x <= center + 100; x += 2.5)
                AssertContinuous(z => sampler.Height(x, z), join, 0.18);
        }
        Assert.Equal(0, sampler.GenerationBlend(192));
        Assert.InRange(sampler.GenerationBlend(288), 0.49, 0.51);
        Assert.Equal(1, sampler.GenerationBlend(384));
    }

    [Theory]
    [InlineData(18427)]
    [InlineData(173)]
    [InlineData(-751)]
    public void VariedChannelsStayWetAndHaveMeasurableBanksAndUplandDiversity(int seed)
    {
        var sampler = new WorldSampler(seed, new());
        double minWidth = 100, maxWidth = 0, minCenter = 10000, maxCenter = -10000;
        float lowGround = 100, highGround = -100;
        int asymmetricBanks = 0, sections = 0;
        for (int z = -12000; z <= 12000; z += 71)
        {
            double center = sampler.RiverCenter(z), width = sampler.RiverHalfWidth(z);
            Assert.InRange(sampler.Height(center, z), -4.7f, -3.0f);
            minWidth = Math.Min(minWidth, width); maxWidth = Math.Max(maxWidth, width);
            minCenter = Math.Min(minCenter, center); maxCenter = Math.Max(maxCenter, center);
            float left = 0, right = 0;
            for (int distance = 0; distance <= 100; distance += 2)
            {
                float h = sampler.Height(center + distance, z);
                Assert.InRange(h, -20, 60);
                left = Math.Max(left, sampler.Slope(center - distance, z));
                right = Math.Max(right, sampler.Slope(center + distance, z));
            }
            // Softer shelves keep a visible side-to-side difference without requiring cliff-like contrast.
            if (Math.Max(left, right) > Math.Min(left, right) * 1.3) asymmetricBanks++;
            float upland = sampler.Height(center + 120, z);
            lowGround = Math.Min(lowGround, upland); highGround = Math.Max(highGround, upland);
            sections++;
        }
        Assert.True(maxWidth - minWidth > 10, $"Half-width variation {maxWidth - minWidth:F2} m");
        Assert.True(maxCenter - minCenter > 180, $"Meander range {maxCenter - minCenter:F2} m");
        Assert.True(highGround - lowGround > 9, $"Upland variation {highGround - lowGround:F2} m");
        Assert.True(asymmetricBanks > sections / 3, $"Asymmetric sections {asymmetricBanks}/{sections}");
    }

    [Theory]
    [InlineData(18427)]
    [InlineData(173)]
    [InlineData(-751)]
    public void ShoreShelvesRemainGentleAndGladesDoNotThinInlandForest(int seed)
    {
        var sampler = new WorldSampler(seed, new()); var legacy = new WorldSampler(seed);
        int openShores = 0, closedShores = 0, shores = 0;
        for (int z = 480; z <= 8000; z += 43)
        {
            double center = sampler.RiverCenter(z);
            foreach (int side in new[] { -1, 1 })
            {
                double distance = 0;
                while (distance < 120 && sampler.Height(center + side * distance, z) < 1.7f) distance += 0.25;
                double x = center + side * distance;
                Assert.True(distance < 120, "No reachable above-water shelf.");
                Assert.InRange(sampler.Slope(x, z), 0, 0.8f);
                float glade = sampler.ShoreGlade(x, z);
                if (glade > 0.8f) openShores++;
                if (glade < 0.25f) closedShores++;
                if (glade > 0.95f) Assert.True(sampler.ForestDensity(x, z) < 0.05f);
                shores++;
                double inland = center + side * 160;
                Assert.Equal(0, sampler.ShoreGlade(inland, z));
                Assert.Equal(legacy.ForestDensity(inland, z), sampler.ForestDensity(inland, z));
                Assert.Equal(glade, new WorldSampler(seed, sampler.CaptureGeneration()).ShoreGlade(x, z));
            }
        }
        Assert.True(openShores > shores / 6, "Shore clearings must be encountered, not merely possible.");
        Assert.True(closedShores > shores / 6, "The shore must retain wooded sections too.");
        Assert.Equal(0, legacy.ShoreGlade(31, -19));
    }

    [Fact]
    public void CenterRemainsSubmergedThroughBothMigrationTransitions()
    {
        for (int seed = 7; seed < 100; seed += 13)
        {
            var sampler = new WorldSampler(seed, new());
            for (double z = -410; z <= 410; z += 1.5)
                Assert.True(sampler.Height(sampler.RiverCenter(z), z) < -3);
        }
    }

    [Theory]
    [InlineData(4, 4)]
    [InlineData(-8, -4)]
    [InlineData(1234, -2312)]
    [InlineData(10416000, -10416000)]
    public void VersionTwoSharesExactTileSeamsAndRevisits(int x, int z)
    {
        var sampler = new WorldSampler(18427, new());
        var tile = sampler.SampleChunk(x, z, 96, 65, -20, 80);
        var east = sampler.SampleChunk(x + 1, z, 96, 65, -20, 80);
        var north = sampler.SampleChunk(x, z + 1, 96, 65, -20, 80);
        var restored = new WorldSampler(18427, sampler.CaptureGeneration()).SampleChunk(x, z, 96, 65, -20, 80);
        for (int a = 0; a < 65; a++)
        {
            Assert.Equal(tile[a, 64], east[a, 0]); Assert.Equal(tile[64, a], north[0, a]);
            for (int b = 0; b < 65; b++)
            {
                Assert.InRange(tile[a, b], 0, 1);
                Assert.Equal(tile[a, b], restored[a, b]);
            }
        }
    }

    [Fact]
    public void RiverGeographyDependsOnSeedBeyondPreservedGround()
    {
        var first = new WorldSampler(173, new()); var second = new WorldSampler(8129, new());
        double distance = 0;
        for (int z = 500; z < 3000; z += 59) distance += Math.Abs(first.RiverCenter(z) - second.RiverCenter(z));
        Assert.True(distance > 1000);
    }

    [Fact]
    public void FrozenReservationsAndGenerationCannotBeMutatedByCallerOrCapturedDto()
    {
        var source = new WorldGenerationSnapshot
        {
            LegacyMinZ = -900, LegacyMaxZ = 330,
            Reservations = new[] { new WorldGroundReservation { X = 77, Z = -550, Radius = 8 } }
        };
        var sampler = new WorldSampler(18427, source);
        float original = sampler.Height(90, 400);
        source.LegacyMaxZ = 10000; source.Reservations[0].X = 1000;
        var captured = sampler.CaptureGeneration()!;
        captured.LegacyMinZ = -10000; captured.Reservations[0].Radius = 0.1;
        Assert.Equal(original, sampler.Height(90, 400));
        Assert.True(sampler.IsReservedGround(87, -550, 2));
        Assert.False(sampler.IsReservedGround(87.01, -550, 2));
        Assert.False(new WorldSampler(18427).IsReservedGround(77, -550, 0));
        Assert.Equal(-900, sampler.CaptureGeneration()!.LegacyMinZ);
        Assert.Equal(8, sampler.CaptureGeneration()!.Reservations[0].Radius);
    }

    [Fact]
    public void MalformedGenerationFailsBeforeSamplerCreation()
    {
        Assert.Throws<ArgumentException>(() => new WorldSampler(1, new() { Version = 3 }));
        Assert.Throws<ArgumentException>(() => new WorldSampler(1, new() { LegacyMinZ = double.NaN }));
        Assert.Throws<ArgumentException>(() => new WorldSampler(1, new() { LegacyMaxZ = double.PositiveInfinity }));
        Assert.Throws<ArgumentException>(() => new WorldSampler(1, new() { LegacyMinZ = 700, LegacyMaxZ = -700 }));
        Assert.Throws<ArgumentException>(() => new WorldSampler(1, new() { LegacyMaxZ = 2e9 }));
        Assert.Throws<ArgumentException>(() => new WorldSampler(1, new() { Reservations = null! }));
        Assert.Throws<ArgumentException>(() => new WorldSampler(1, new() { Reservations = new[] { new WorldGroundReservation { Radius = -1 } } }));
    }

    private static void AssertContinuous(Func<double, double> sample, double join, double maxGradientChange)
    {
        const double step = 0.05;
        double before = sample(join - step), center = sample(join), after = sample(join + step);
        Assert.True(Math.Abs(after - before) < 0.3, $"Height/direction step at {join}: {after - before}");
        double change = Math.Abs((after - center) / step - (center - before) / step);
        Assert.True(change < maxGradientChange, $"Gradient change at {join}: {change}");
    }
}
