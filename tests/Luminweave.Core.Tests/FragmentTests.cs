using Luminweave.Core;

namespace Luminweave.Core.Tests;

public sealed class FragmentTests
{
    private static readonly GlyphSignature DistinctSignature = new(
        GlyphFamily.Petal,
        GlyphFamily.Wave,
        GlyphFamily.Spark,
        GlyphFamily.None,
        GlyphFamily.Petal,
        GlyphFamily.Wave);

    [Fact]
    public void ClockwiseRotationMovesEachPrintedGlyphToTheNextSide()
    {
        var rotated = DistinctSignature.RotateClockwise(1);

        Assert.Equal(DistinctSignature.East, rotated.SouthEast);
        Assert.Equal(DistinctSignature.SouthEast, rotated.SouthWest);
        Assert.Equal(DistinctSignature.NorthEast, rotated.East);
    }

    [Fact]
    public void SixRotationsReturnOriginalAndNegativeRotationWorks()
    {
        Assert.Equal(DistinctSignature, DistinctSignature.RotateClockwise(6));
        Assert.Equal(
            DistinctSignature.RotateClockwise(5),
            DistinctSignature.RotateClockwise(-1));
    }

    [Fact]
    public void PlacedFragmentReadsWorldFacingGlyphAfterRotation()
    {
        var fragment = new Fragment("test", DistinctSignature);
        var placed = new PlacedFragment(fragment, Rotation: 1);

        Assert.Equal(GlyphFamily.Petal, placed.GlyphAt(HexDirection.SouthEast));
        Assert.Equal(GlyphFamily.Wave, placed.GlyphAt(HexDirection.East));
    }

    [Theory]
    [InlineData(GlyphFamily.Petal, GlyphFamily.Petal, true)]
    [InlineData(GlyphFamily.Wave, GlyphFamily.Wave, true)]
    [InlineData(GlyphFamily.Spark, GlyphFamily.Spark, true)]
    [InlineData(GlyphFamily.Petal, GlyphFamily.Wave, false)]
    [InlineData(GlyphFamily.None, GlyphFamily.None, false)]
    [InlineData(GlyphFamily.None, GlyphFamily.Petal, false)]
    public void OnlyEqualLiveGlyphFamiliesMatch(
        GlyphFamily first,
        GlyphFamily second,
        bool expected)
    {
        Assert.Equal(expected, GlyphMatching.IsMatch(first, second));
    }
}
