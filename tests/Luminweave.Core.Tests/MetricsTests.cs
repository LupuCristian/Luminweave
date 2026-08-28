using System.Collections.Immutable;
using Luminweave.Core;

namespace Luminweave.Core.Tests;

public sealed class MetricsTests
{
    [Fact]
    public void SevenHexFlowerHasExpectedAreaPerimeterAndSpecimen()
    {
        var fragment = new Fragment("petal", GlyphSignature.Uniform(GlyphFamily.Petal));
        var board = ImmutableDictionary<HexCoord, PlacedFragment>.Empty
            .Add(HexBoard.Center, new PlacedFragment(fragment with { Id = "center" }, 0, true, 1));

        var index = 0;
        foreach (var direction in HexDirectionExtensions.All)
        {
            board = board.Add(
                HexBoard.Center.Neighbor(direction),
                new PlacedFragment(fragment with { Id = $"ring-{index++}" }, 0, true, 1));
        }

        var metrics = GameAnalysis.CalculateMetrics(board);

        Assert.Equal(7, metrics.Area);
        Assert.Equal(18, metrics.Perimeter);
        Assert.Equal(12, metrics.MatchedSeams);
        Assert.Equal(0, metrics.MismatchedSeams);
        Assert.Equal(7, metrics.ResolvedCount);
        Assert.Equal(7, metrics.LargestSpecimen);
        Assert.Equal(0, metrics.Holes);
    }

    [Fact]
    public void SurroundedEmptyCellIsCountedAsOneHole()
    {
        var fragment = new Fragment("base", GlyphSignature.Uniform(GlyphFamily.Wave));
        var board = HexBoard.Coordinates
            .Where(coordinate => coordinate != HexBoard.Center)
            .Select((coordinate, index) => new
            {
                coordinate,
                placed = new PlacedFragment(fragment with { Id = $"f-{index}" })
            })
            .ToImmutableDictionary(item => item.coordinate, item => item.placed);

        var metrics = GameAnalysis.CalculateMetrics(board);

        Assert.Equal(1, metrics.Holes);
        Assert.Equal(1, metrics.HoleArea);
    }

    [Fact]
    public void LongestWaveIsTheGreatestStoredBfsDepthNotTheNumberResolvedOnATurn()
    {
        var fragment = new Fragment("base", GlyphSignature.Uniform(GlyphFamily.Spark));
        var board = ImmutableDictionary<HexCoord, PlacedFragment>.Empty
            .Add(
                new HexCoord(0, 0),
                new PlacedFragment(fragment with { Id = "seed" }).Resolve(turn: 4, depth: 0))
            .Add(
                new HexCoord(1, 0),
                new PlacedFragment(fragment with { Id = "near" }).Resolve(turn: 4, depth: 1))
            .Add(
                new HexCoord(2, 0),
                new PlacedFragment(fragment with { Id = "far" }).Resolve(turn: 4, depth: 3))
            .Add(
                new HexCoord(0, 1),
                new PlacedFragment(fragment with { Id = "later" }).Resolve(turn: 8, depth: 2));

        var metrics = GameAnalysis.CalculateMetrics(board);

        Assert.Equal(3, metrics.LongestWave);
    }
}
