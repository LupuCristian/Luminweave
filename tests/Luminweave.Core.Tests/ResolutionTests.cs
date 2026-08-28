using System.Collections.Immutable;
using Luminweave.Core;

namespace Luminweave.Core.Tests;

public sealed class ResolutionTests
{
    private static readonly GlyphSignature Petals = GlyphSignature.Uniform(GlyphFamily.Petal);

    [Fact]
    public void SupportCountsMatchedEdgesOnly()
    {
        var center = Place("center", Petals);
        var mismatch = Place("wave", GlyphSignature.Uniform(GlyphFamily.Wave));
        var match = Place("petal", Petals);
        var board = ImmutableDictionary<HexCoord, PlacedFragment>.Empty
            .Add(new HexCoord(0, 0), center)
            .Add(new HexCoord(1, 0), mismatch)
            .Add(new HexCoord(0, 1), match);

        Assert.Equal(1, GameAnalysis.Support(board, new HexCoord(0, 0)));
        Assert.Equal(
            new[] { new HexCoord(0, 1) },
            GameAnalysis.MatchingNeighbors(board, new HexCoord(0, 0)).ToArray());
    }

    [Fact]
    public void FragmentBecomesStrongExactlyWhenThirdMatchedEdgeArrives()
    {
        var center = new HexCoord(0, 0);
        var before = Board(
            (center, Place("s", Petals)),
            (new HexCoord(1, 0), Place("a", Petals)),
            (new HexCoord(0, 1), Place("b", Petals)));
        var after = before.Add(new HexCoord(-1, 0), Place("c", Petals));

        Assert.Equal(2, GameAnalysis.Support(before, center));
        Assert.Equal(3, GameAnalysis.Support(after, center));
        var projection = GameAnalysis.ProjectResolution(before, after);
        Assert.Equal(new[] { center }, projection.StrongSeeds.ToArray());
    }

    [Fact]
    public void BfsUsesOrderedWavesAndResolvedFragmentsCanBridge()
    {
        var seed = new HexCoord(0, 0);
        var bridge = new HexCoord(1, 0);
        var side = new HexCoord(0, 1);
        var added = new HexCoord(-1, 0);
        var depthTwo = new HexCoord(2, 0);
        var weakEnd = new HexCoord(3, 0);

        var before = Board(
            (seed, Place("seed", Petals)),
            (bridge, Place("bridge", Petals, resolved: true)),
            (side, Place("side", Petals)),
            (depthTwo, Place("depth-two", Petals)),
            (weakEnd, Place("weak-end", Petals)));
        var after = before.Add(added, Place("added", Petals));

        var projection = GameAnalysis.ProjectResolution(before, after);

        Assert.Equal(new[] { seed }, projection.StrongSeeds.ToArray());
        Assert.Collection(
            projection.Waves,
            wave =>
            {
                Assert.Equal(0, wave.Depth);
                Assert.Equal(new[] { seed }, wave.Coordinates.ToArray());
            },
            wave =>
            {
                Assert.Equal(1, wave.Depth);
                Assert.Equal(new[] { side }, wave.Coordinates.ToArray());
            },
            wave =>
            {
                Assert.Equal(2, wave.Depth);
                Assert.Equal(new[] { depthTwo }, wave.Coordinates.ToArray());
            });
        Assert.Equal(2, projection.MaximumDepth);
        Assert.Equal(3, projection.WaveCount);
        Assert.Equal(2, projection.DepthOf(depthTwo));
        Assert.DoesNotContain(added, projection.NewlyResolved);
        Assert.DoesNotContain(weakEnd, projection.NewlyResolved);
    }

    [Fact]
    public void WeakDisconnectedComponentDoesNotResolve()
    {
        var seed = new HexCoord(0, 0);
        var before = Board(
            (seed, Place("seed", Petals)),
            (new HexCoord(1, 0), Place("a", Petals)),
            (new HexCoord(0, 1), Place("b", Petals)),
            (new HexCoord(10, 0), Place("u", Petals)),
            (new HexCoord(11, 0), Place("v", Petals)),
            (new HexCoord(10, 1), Place("w", Petals)));
        var after = before.Add(new HexCoord(-1, 0), Place("new", Petals));

        var projection = GameAnalysis.ProjectResolution(before, after);

        Assert.DoesNotContain(new HexCoord(10, 0), projection.NewlyResolved);
        Assert.DoesNotContain(new HexCoord(11, 0), projection.NewlyResolved);
        Assert.DoesNotContain(new HexCoord(10, 1), projection.NewlyResolved);
    }

    [Fact]
    public void NoNewStrongSeedProducesNoResolution()
    {
        var before = Board(
            (new HexCoord(0, 0), Place("center", Petals)),
            (new HexCoord(1, 0), Place("one", Petals)));
        var after = before.Add(new HexCoord(2, 0), Place("two", Petals));

        Assert.Equal(ResolutionProjection.Empty, GameAnalysis.ProjectResolution(before, after));
    }

    private static PlacedFragment Place(string id, GlyphSignature signature, bool resolved = false) =>
        new(new Fragment(id, signature), 0, resolved, resolved ? 1 : null);

    private static ImmutableDictionary<HexCoord, PlacedFragment> Board(
        params (HexCoord Coordinate, PlacedFragment Fragment)[] fragments) =>
        fragments.ToImmutableDictionary(pair => pair.Coordinate, pair => pair.Fragment);
}
