using System.Collections.Immutable;

namespace Luminweave.Core;

/// <summary>
/// The six sides of a pointy-topped axial hex. Values increase clockwise.
/// </summary>
public enum HexDirection
{
    East = 0,
    SouthEast = 1,
    SouthWest = 2,
    West = 3,
    NorthWest = 4,
    NorthEast = 5
}

public static class HexDirectionExtensions
{
    public static ImmutableArray<HexDirection> All { get; } =
        ImmutableArray.Create(
            HexDirection.East,
            HexDirection.SouthEast,
            HexDirection.SouthWest,
            HexDirection.West,
            HexDirection.NorthWest,
            HexDirection.NorthEast);

    public static HexDirection Opposite(this HexDirection direction) =>
        direction.RotateClockwise(3);

    public static HexDirection RotateClockwise(this HexDirection direction, int steps) =>
        (HexDirection)GameMath.Modulo((int)direction + steps, 6);
}

/// <summary>
/// An axial coordinate (q, r); the implicit cube coordinate is s = -q-r.
/// </summary>
public readonly record struct HexCoord(int Q, int R) : IComparable<HexCoord>
{
    public int S => -Q - R;

    public int Radius => Math.Max(Math.Abs(Q), Math.Max(Math.Abs(R), Math.Abs(S)));

    public HexCoord Neighbor(HexDirection direction) => direction switch
    {
        HexDirection.East => new(Q + 1, R),
        HexDirection.SouthEast => new(Q, R + 1),
        HexDirection.SouthWest => new(Q - 1, R + 1),
        HexDirection.West => new(Q - 1, R),
        HexDirection.NorthWest => new(Q, R - 1),
        HexDirection.NorthEast => new(Q + 1, R - 1),
        _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, null)
    };

    public int DistanceTo(HexCoord other) =>
        Math.Max(
            Math.Abs(Q - other.Q),
            Math.Max(Math.Abs(R - other.R), Math.Abs(S - other.S)));

    /// <summary>Stable row-major ordering, useful for deterministic rendering and BFS.</summary>
    public int CompareTo(HexCoord other)
    {
        var row = R.CompareTo(other.R);
        return row != 0 ? row : Q.CompareTo(other.Q);
    }

    public override string ToString() => $"({Q},{R})";
}

public static class HexBoard
{
    public const int Radius = 2;
    public const int CellCount = 19;

    public static HexCoord Center { get; } = new(0, 0);

    public static ImmutableArray<HexCoord> Coordinates { get; } = CreateCoordinates();

    public static bool Contains(HexCoord coordinate) => coordinate.Radius <= Radius;

    public static bool IsBoundary(HexCoord coordinate) =>
        Contains(coordinate) && coordinate.Radius == Radius;

    private static ImmutableArray<HexCoord> CreateCoordinates()
    {
        var builder = ImmutableArray.CreateBuilder<HexCoord>(CellCount);
        for (var r = -Radius; r <= Radius; r++)
        {
            var minimumQ = Math.Max(-Radius, -r - Radius);
            var maximumQ = Math.Min(Radius, -r + Radius);
            for (var q = minimumQ; q <= maximumQ; q++)
            {
                builder.Add(new HexCoord(q, r));
            }
        }

        return builder.ToImmutable();
    }
}

internal static class GameMath
{
    public static int Modulo(int value, int divisor)
    {
        var remainder = value % divisor;
        return remainder < 0 ? remainder + divisor : remainder;
    }
}
