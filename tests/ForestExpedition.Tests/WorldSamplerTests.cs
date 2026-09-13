using ForestExpedition.World;

namespace ForestExpedition.Tests;

public sealed class WorldSamplerTests
{
    [Theory]
    [InlineData(-97, -2)]
    [InlineData(-96, -1)]
    [InlineData(-0.001, -1)]
    [InlineData(0, 0)]
    [InlineData(95.999, 0)]
    [InlineData(96, 1)]
    public void ChunkAddressUsesFloorAcrossOrigin(double coordinate, int expected)
        => Assert.Equal(expected, WorldSampler.ChunkIndex(coordinate, 96));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-5, -3)]
    [InlineData(12000, -17000)]
    public void IndependentlyGeneratedTilesShareExactBorders(int x, int z)
    {
        var sampler = new WorldSampler(18427);
        var center = sampler.SampleChunk(x, z, 96, 65, -20, 80);
        var east = sampler.SampleChunk(x + 1, z, 96, 65, -20, 80);
        var north = sampler.SampleChunk(x, z + 1, 96, 65, -20, 80);
        for (int i = 0; i < 65; i++)
        {
            Assert.Equal(center[i, 64], east[i, 0]);
            Assert.Equal(center[64, i], north[0, i]);
        }
    }

    [Fact]
    public void RiverRemainsBelowWaterAndBanksAreTraversable()
    {
        var sampler = new WorldSampler(18427);
        for (int z = -20000; z <= 20000; z += 53)
        {
            double center = sampler.RiverCenter(z);
            Assert.InRange(sampler.Height(center, z), -4.1f, -3.1f);
            Assert.InRange(sampler.Height(center + 75, z), 4f, 22f);
            Assert.True(float.IsFinite(sampler.Slope(center + 30, z)));
        }
    }

    [Fact]
    public void RevisitingATileReproducesItRegardlessOfOtherQueries()
    {
        var sampler = new WorldSampler(18427);
        var first = sampler.SampleChunk(-3, 7, 96, 65, -20, 80);
        _ = sampler.SampleChunk(14001, -10882, 96, 65, -20, 80);
        var second = new WorldSampler(18427).SampleChunk(-3, 7, 96, 65, -20, 80);
        for (int z = 0; z < 65; z++)
            for (int x = 0; x < 65; x++) Assert.Equal(first[z, x], second[z, x]);
    }

    [Fact]
    public void SeedChangesTheTerrainAndNormalizedHeightsStayValid()
    {
        var a = new WorldSampler(17).SampleChunk(20, -4, 96, 65, -20, 80);
        var b = new WorldSampler(81).SampleChunk(20, -4, 96, 65, -20, 80);
        double change = 0;
        for (int z = 0; z < 65; z++)
            for (int x = 0; x < 65; x++)
            {
                Assert.InRange(a[z, x], 0, 1);
                change += Math.Abs(a[z, x] - b[z, x]);
            }
        Assert.True(change > 1);
    }
}
