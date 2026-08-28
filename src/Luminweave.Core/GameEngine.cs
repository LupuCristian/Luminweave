using System.Collections.Immutable;

namespace Luminweave.Core;

/// <summary>Pure entry points for starting and advancing a Luminweave expedition.</summary>
public static class GameEngine
{
    public static GameState Start(ulong seed)
    {
        var resonance = FragmentGenerator.ResonanceFromSeed(seed);
        var archive = new Fragment(
            $"archive-{seed:X16}",
            GlyphSignature.Uniform(resonance),
            FragmentKind.Archive);
        return StartCore(seed, archive, resonance);
    }

    public static GameState Start(ulong seed, GlyphSignature heirloomSignature)
    {
        var archive = new Fragment(
            $"heirloom-{seed:X16}",
            heirloomSignature,
            FragmentKind.Archive);
        return StartCore(
            seed,
            archive,
            FragmentGenerator.ResonanceFromSignature(heirloomSignature));
    }

    public static GameState Start(ulong seed, Fragment centerArchive)
    {
        ArgumentNullException.ThrowIfNull(centerArchive);
        return StartCore(
            seed,
            centerArchive.AsArchive(),
            FragmentGenerator.ResonanceFromSignature(centerArchive.Glyphs));
    }

    public static GameState RotateCurrent(GameState state, int clockwiseSteps = 1)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.IsComplete)
        {
            return state;
        }

        return Rebuild(
            state,
            currentRotation: GameMath.Modulo(state.CurrentRotation + clockwiseSteps, 6));
    }

    public static ImmutableArray<HexCoord> LegalCoordinates(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return HexBoard.Coordinates
            .Where(coordinate => ValidatePlacement(state, coordinate) == PlacementError.None)
            .ToImmutableArray();
    }

    public static PlacementPreview PreviewPlacement(GameState state, HexCoord coordinate)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PreviewPlacement(state, coordinate, state.CurrentRotation);
    }

    public static PlacementPreview PreviewPlacement(
        GameState state,
        HexCoord coordinate,
        int clockwiseRotation)
    {
        ArgumentNullException.ThrowIfNull(state);
        var rotation = GameMath.Modulo(clockwiseRotation, 6);
        var error = ValidatePlacement(state, coordinate);
        if (error != PlacementError.None || state.CurrentFragment is null)
        {
            return new PlacementPreview(
                coordinate,
                rotation,
                error == PlacementError.None ? PlacementError.RunComplete : error,
                ImmutableArray<SeamPreview>.Empty,
                ImmutableArray<SeamPreview>.Empty,
                0,
                ResolutionProjection.Empty,
                state.Metrics);
        }

        var placed = new PlacedFragment(state.CurrentFragment, rotation);
        var projectedBoard = state.Board.Add(coordinate, placed);
        var seams = CreateSeams(projectedBoard, coordinate);
        var matches = seams.Where(seam => seam.IsMatch).ToImmutableArray();
        var resolution = GameAnalysis.ProjectResolution(state.Board, projectedBoard);

        foreach (var wave in resolution.Waves)
        {
            foreach (var resolvedCoordinate in wave.Coordinates)
            {
                projectedBoard = projectedBoard.SetItem(
                    resolvedCoordinate,
                    projectedBoard[resolvedCoordinate].Resolve(state.Turn + 1, wave.Depth));
            }
        }

        return new PlacementPreview(
            coordinate,
            rotation,
            PlacementError.None,
            seams,
            matches,
            matches.Length,
            resolution,
            GameAnalysis.CalculateMetrics(projectedBoard));
    }

    public static PlacementResult Place(GameState state, HexCoord coordinate)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Place(state, coordinate, state.CurrentRotation);
    }

    public static PlacementResult Place(
        GameState state,
        HexCoord coordinate,
        int clockwiseRotation)
    {
        ArgumentNullException.ThrowIfNull(state);
        var preview = PreviewPlacement(state, coordinate, clockwiseRotation);
        if (!preview.IsLegal || state.CurrentFragment is null)
        {
            throw new InvalidOperationException($"The fragment cannot be placed: {preview.Error}.");
        }

        var nextBoard = state.Board.Add(
            coordinate,
            new PlacedFragment(state.CurrentFragment, preview.Rotation));
        foreach (var wave in preview.Resolution.Waves)
        {
            foreach (var resolvedCoordinate in wave.Coordinates)
            {
                nextBoard = nextBoard.SetItem(
                    resolvedCoordinate,
                    nextBoard[resolvedCoordinate].Resolve(state.Turn + 1, wave.Depth));
            }
        }

        var nextTurn = state.Turn + 1;
        var history = state.History.Add(state.ToSnapshot());
        Fragment? current;
        Fragment? forecast;
        var randomState = state.RandomState;
        var nextFragmentIndex = state.NextFragmentIndex;

        if (nextTurn >= GameRules.MaxTurns)
        {
            current = null;
            forecast = null;
        }
        else
        {
            current = state.ForecastFragment;
            var draw = FragmentGenerator.Draw(
                new DeterministicRandom(randomState),
                state.Seed,
                nextFragmentIndex,
                state.ResonanceFamily);
            randomState = draw.Random.State;
            forecast = draw.Fragment;
            nextFragmentIndex++;
        }

        var nextState = new GameState(
            state.Seed,
            state.ResonanceFamily,
            nextTurn,
            nextBoard,
            current,
            forecast,
            0,
            randomState,
            nextFragmentIndex,
            preview.ProjectedMetrics,
            preview.Resolution.Waves,
            history);

        return new PlacementResult(nextState, preview);
    }

    public static GameState Undo(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.History.IsEmpty)
        {
            return state;
        }

        var snapshot = state.History[^1];
        return new GameState(
            state.Seed,
            state.ResonanceFamily,
            snapshot.Turn,
            snapshot.Board,
            snapshot.CurrentFragment,
            snapshot.ForecastFragment,
            snapshot.CurrentRotation,
            snapshot.RandomState,
            snapshot.NextFragmentIndex,
            snapshot.Metrics,
            snapshot.LastResolution,
            state.History.RemoveAt(state.History.Length - 1));
    }

    private static GameState StartCore(
        ulong seed,
        Fragment archive,
        GlyphFamily resonance)
    {
        var random = new DeterministicRandom(seed);
        var first = FragmentGenerator.Draw(random, seed, 0, resonance);
        var second = FragmentGenerator.Draw(first.Random, seed, 1, resonance);
        var board = ImmutableDictionary<HexCoord, PlacedFragment>.Empty.Add(
            HexBoard.Center,
            new PlacedFragment(archive));

        return new GameState(
            seed,
            resonance,
            0,
            board,
            first.Fragment,
            second.Fragment,
            0,
            second.Random.State,
            2,
            GameAnalysis.CalculateMetrics(board),
            ImmutableArray<ResolutionWave>.Empty,
            ImmutableArray<GameSnapshot>.Empty);
    }

    private static PlacementError ValidatePlacement(GameState state, HexCoord coordinate)
    {
        if (state.IsComplete)
        {
            return PlacementError.RunComplete;
        }

        if (!HexBoard.Contains(coordinate))
        {
            return PlacementError.OutsideBoard;
        }

        if (state.Board.ContainsKey(coordinate))
        {
            return PlacementError.Occupied;
        }

        if (!HexDirectionExtensions.All.Any(direction =>
                state.Board.ContainsKey(coordinate.Neighbor(direction))))
        {
            return PlacementError.Disconnected;
        }

        return PlacementError.None;
    }

    private static ImmutableArray<SeamPreview> CreateSeams(
        IReadOnlyDictionary<HexCoord, PlacedFragment> board,
        HexCoord coordinate)
    {
        var fragment = board[coordinate];
        var builder = ImmutableArray.CreateBuilder<SeamPreview>();
        foreach (var direction in HexDirectionExtensions.All)
        {
            var neighborCoordinate = coordinate.Neighbor(direction);
            if (!board.TryGetValue(neighborCoordinate, out var neighbor))
            {
                continue;
            }

            var glyph = fragment.GlyphAt(direction);
            var neighborGlyph = neighbor.GlyphAt(direction.Opposite());
            builder.Add(new SeamPreview(
                coordinate,
                neighborCoordinate,
                direction,
                glyph,
                neighborGlyph,
                GlyphMatching.IsMatch(glyph, neighborGlyph)));
        }

        return builder.ToImmutable();
    }

    private static GameState Rebuild(GameState state, int currentRotation) => new(
        state.Seed,
        state.ResonanceFamily,
        state.Turn,
        state.Board,
        state.CurrentFragment,
        state.ForecastFragment,
        currentRotation,
        state.RandomState,
        state.NextFragmentIndex,
        state.Metrics,
        state.LastResolution,
        state.History);
}
