using Luminweave.Core;

namespace Luminweave.Core.Tests;

public sealed class HexGeometryTests
{
    [Fact]
    public void RadiusTwoBoardHasNineteenUniqueCoordinates()
    {
        Assert.Equal(HexBoard.CellCount, HexBoard.Coordinates.Length);
        Assert.Equal(HexBoard.CellCount, HexBoard.Coordinates.Distinct().Count());
        Assert.All(HexBoard.Coordinates, coordinate => Assert.True(HexBoard.Contains(coordinate)));
        Assert.Equal(12, HexBoard.Coordinates.Count(HexBoard.IsBoundary));
    }

    [Fact]
    public void NeighborsAndOppositesRoundTrip()
    {
        var origin = new HexCoord(0, 0);

        foreach (var direction in HexDirectionExtensions.All)
        {
            var neighbor = origin.Neighbor(direction);
            Assert.Equal(origin, neighbor.Neighbor(direction.Opposite()));
            Assert.Equal(1, origin.DistanceTo(neighbor));
            Assert.Equal(direction, direction.Opposite().Opposite());
        }
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(2, -1, 2)]
    [InlineData(-2, 0, 2)]
    [InlineData(-1, 2, 2)]
    public void CubeRadiusIsCalculatedFromAxialCoordinates(int q, int r, int expected)
    {
        Assert.Equal(expected, new HexCoord(q, r).Radius);
    }

    [Fact]
    public void DirectionRotationIsNormalized()
    {
        Assert.Equal(HexDirection.SouthEast, HexDirection.East.RotateClockwise(1));
        Assert.Equal(HexDirection.NorthEast, HexDirection.East.RotateClockwise(-1));
        Assert.Equal(HexDirection.East, HexDirection.East.RotateClockwise(6));
        Assert.Equal(HexDirection.West, HexDirection.East.Opposite());
    }
}
