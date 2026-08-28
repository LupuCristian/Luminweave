namespace Luminweave.Core;

/// <summary>
/// Shape families deliberately carry no colour information, so every theme remains accessible.
/// None is a closed edge and never matches, including another None edge.
/// </summary>
public enum GlyphFamily
{
    None = 0,
    Petal = 1,
    Wave = 2,
    Spark = 3
}

public enum FragmentKind
{
    Standard = 0,
    Archive = 1
}

/// <summary>
/// Glyphs in clockwise world-side order: E, SE, SW, W, NW, NE.
/// </summary>
public readonly record struct GlyphSignature(
    GlyphFamily East,
    GlyphFamily SouthEast,
    GlyphFamily SouthWest,
    GlyphFamily West,
    GlyphFamily NorthWest,
    GlyphFamily NorthEast)
{
    public static GlyphSignature Uniform(GlyphFamily family) =>
        new(family, family, family, family, family, family);

    public GlyphFamily At(HexDirection direction) => direction switch
    {
        HexDirection.East => East,
        HexDirection.SouthEast => SouthEast,
        HexDirection.SouthWest => SouthWest,
        HexDirection.West => West,
        HexDirection.NorthWest => NorthWest,
        HexDirection.NorthEast => NorthEast,
        _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, null)
    };

    public GlyphSignature RotateClockwise(int steps)
    {
        var normalized = GameMath.Modulo(steps, 6);
        return new GlyphSignature(
            At(HexDirection.East.RotateClockwise(-normalized)),
            At(HexDirection.SouthEast.RotateClockwise(-normalized)),
            At(HexDirection.SouthWest.RotateClockwise(-normalized)),
            At(HexDirection.West.RotateClockwise(-normalized)),
            At(HexDirection.NorthWest.RotateClockwise(-normalized)),
            At(HexDirection.NorthEast.RotateClockwise(-normalized)));
    }

    public int Count(GlyphFamily family) =>
        (East == family ? 1 : 0) +
        (SouthEast == family ? 1 : 0) +
        (SouthWest == family ? 1 : 0) +
        (West == family ? 1 : 0) +
        (NorthWest == family ? 1 : 0) +
        (NorthEast == family ? 1 : 0);
}

public sealed record Fragment(
    string Id,
    GlyphSignature Glyphs,
    FragmentKind Kind = FragmentKind.Standard)
{
    public GlyphFamily GlyphAt(HexDirection worldDirection, int clockwiseRotation = 0) =>
        Glyphs.At(worldDirection.RotateClockwise(-clockwiseRotation));

    public Fragment AsArchive() => this with { Kind = FragmentKind.Archive };
}

public sealed record PlacedFragment(
    Fragment Fragment,
    int Rotation = 0,
    bool IsResolved = false,
    int? ResolvedOnTurn = null,
    int? ResolutionDepth = null)
{
    public int NormalizedRotation => GameMath.Modulo(Rotation, 6);

    public GlyphFamily GlyphAt(HexDirection worldDirection) =>
        Fragment.GlyphAt(worldDirection, NormalizedRotation);

    public PlacedFragment Resolve(int turn, int depth = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(depth);
        return IsResolved
            ? this
            : this with
            {
                IsResolved = true,
                ResolvedOnTurn = turn,
                ResolutionDepth = depth
            };
    }
}

public static class GlyphMatching
{
    public static bool IsMatch(GlyphFamily first, GlyphFamily second) =>
        first != GlyphFamily.None && first == second;
}
