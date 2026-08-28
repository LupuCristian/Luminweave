using System.Collections.Immutable;

namespace Luminweave.Core;

public static class GameRules
{
    public const int RulesVersion = 1;
    public const int RandomAlgorithmVersion = 1;
    public const ulong TutorialSeed = 0x4C554D494E574556UL;
    public const int MaxTurns = 12;
    public const int StrongSeedSupport = 3;
    public const int TraversalSupport = 2;
}

public enum RunStatus
{
    InProgress = 0,
    Complete = 1
}

public enum PlacementError
{
    None = 0,
    RunComplete = 1,
    OutsideBoard = 2,
    Occupied = 3,
    Disconnected = 4
}

public sealed record SeamPreview(
    HexCoord Coordinate,
    HexCoord Neighbor,
    HexDirection Direction,
    GlyphFamily Glyph,
    GlyphFamily NeighborGlyph,
    bool IsMatch);

public sealed record ResolutionWave(int Depth, ImmutableArray<HexCoord> Coordinates);

public sealed record ResolutionProjection(
    ImmutableArray<HexCoord> StrongSeeds,
    ImmutableArray<ResolutionWave> Waves,
    ImmutableArray<HexCoord> NewlyResolved)
{
    public static ResolutionProjection Empty { get; } = new(
        ImmutableArray<HexCoord>.Empty,
        ImmutableArray<ResolutionWave>.Empty,
        ImmutableArray<HexCoord>.Empty);

    public int NewlyResolvedCount => NewlyResolved.Length;

    /// <summary>The greatest breadth-first depth reached by this resolution, with a seed at depth zero.</summary>
    public int MaximumDepth => Waves.IsEmpty ? 0 : Waves.Max(wave => wave.Depth);

    public int WaveCount => Waves.Length;

    public int? DepthOf(HexCoord coordinate)
    {
        foreach (var wave in Waves)
        {
            if (wave.Coordinates.Contains(coordinate))
            {
                return wave.Depth;
            }
        }

        return null;
    }
}

/// <summary>
/// Cumulative expedition measurements. LongestWave is the maximum zero-based BFS depth reached
/// by any recognition event, rather than the number of fragments recognized on one turn.
/// </summary>
public sealed record RunMetrics(
    int ResolvedCount,
    int LargestSpecimen,
    int Area,
    int Perimeter,
    int Holes,
    int HoleArea,
    int MatchedSeams,
    int MismatchedSeams,
    int Score,
    int LongestWave)
{
    public double HarmonyRatio =>
        MatchedSeams + MismatchedSeams == 0
            ? 0
            : (double)MatchedSeams / (MatchedSeams + MismatchedSeams);
}

public sealed record PlacementPreview(
    HexCoord Coordinate,
    int Rotation,
    PlacementError Error,
    ImmutableArray<SeamPreview> TouchingSeams,
    ImmutableArray<SeamPreview> MatchedSeams,
    int ProjectedSupport,
    ResolutionProjection Resolution,
    RunMetrics ProjectedMetrics)
{
    public bool IsLegal => Error == PlacementError.None;

    public ImmutableArray<HexCoord> ProjectedResolveSet => Resolution.NewlyResolved;
}

public sealed record PlacementResult(GameState State, PlacementPreview Preview);

internal sealed record GameSnapshot(
    int Turn,
    ImmutableDictionary<HexCoord, PlacedFragment> Board,
    Fragment? CurrentFragment,
    Fragment? ForecastFragment,
    int CurrentRotation,
    ulong RandomState,
    int NextFragmentIndex,
    RunMetrics Metrics,
    ImmutableArray<ResolutionWave> LastResolution);

/// <summary>
/// An immutable expedition snapshot. Mutations are expressed as GameEngine functions returning a new snapshot.
/// </summary>
public sealed class GameState
{
    internal GameState(
        ulong seed,
        GlyphFamily resonanceFamily,
        int turn,
        ImmutableDictionary<HexCoord, PlacedFragment> board,
        Fragment? currentFragment,
        Fragment? forecastFragment,
        int currentRotation,
        ulong randomState,
        int nextFragmentIndex,
        RunMetrics metrics,
        ImmutableArray<ResolutionWave> lastResolution,
        ImmutableArray<GameSnapshot> history)
    {
        Seed = seed;
        ResonanceFamily = resonanceFamily;
        Turn = turn;
        Board = board;
        CurrentFragment = currentFragment;
        ForecastFragment = forecastFragment;
        CurrentRotation = GameMath.Modulo(currentRotation, 6);
        RandomState = randomState;
        NextFragmentIndex = nextFragmentIndex;
        Metrics = metrics;
        LastResolution = lastResolution;
        History = history;
    }

    public ulong Seed { get; }

    public int RulesVersion => GameRules.RulesVersion;

    public int RandomAlgorithmVersion => GameRules.RandomAlgorithmVersion;

    public GlyphFamily ResonanceFamily { get; }

    public int Turn { get; }

    public int RemainingTurns => Math.Max(0, GameRules.MaxTurns - Turn);

    public RunStatus Status => Turn >= GameRules.MaxTurns ? RunStatus.Complete : RunStatus.InProgress;

    public bool IsComplete => Status == RunStatus.Complete;

    public ImmutableDictionary<HexCoord, PlacedFragment> Board { get; }

    public Fragment? CurrentFragment { get; }

    public Fragment? ForecastFragment { get; }

    public int CurrentRotation { get; }

    public RunMetrics Metrics { get; }

    public ImmutableArray<ResolutionWave> LastResolution { get; }

    public bool CanUndo => !History.IsEmpty;

    internal ulong RandomState { get; }

    internal int NextFragmentIndex { get; }

    internal ImmutableArray<GameSnapshot> History { get; }

    internal GameSnapshot ToSnapshot() => new(
        Turn,
        Board,
        CurrentFragment,
        ForecastFragment,
        CurrentRotation,
        RandomState,
        NextFragmentIndex,
        Metrics,
        LastResolution);
}
