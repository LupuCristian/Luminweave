using Luminweave.Core;

namespace Luminweave.Core.Tests;

public sealed class GameEngineTests
{
    [Fact]
    public void StartCreatesArchiveAndExactlyOneVisibleForecast()
    {
        var state = GameEngine.Start(42);

        Assert.Equal(0, state.Turn);
        Assert.Single(state.Board);
        Assert.Equal(FragmentKind.Archive, state.Board[HexBoard.Center].Fragment.Kind);
        Assert.NotNull(state.CurrentFragment);
        Assert.NotNull(state.ForecastFragment);
        Assert.NotEqual(state.CurrentFragment!.Id, state.ForecastFragment!.Id);
        Assert.False(state.CanUndo);
        Assert.Empty(GameInvariants.Validate(state));
    }

    [Fact]
    public void OptionalHeirloomBecomesTheCenterAndSetsResonance()
    {
        var signature = new GlyphSignature(
            GlyphFamily.Wave,
            GlyphFamily.Wave,
            GlyphFamily.Spark,
            GlyphFamily.Wave,
            GlyphFamily.None,
            GlyphFamily.Petal);
        var state = GameEngine.Start(7, signature);

        Assert.Equal(signature, state.Board[HexBoard.Center].Fragment.Glyphs);
        Assert.Equal(FragmentKind.Archive, state.Board[HexBoard.Center].Fragment.Kind);
        Assert.Equal(GlyphFamily.Wave, state.ResonanceFamily);
    }

    [Fact]
    public void RotationChangesPreviewWithoutMutatingPreviousState()
    {
        var original = GameEngine.Start(100);
        var rotated = GameEngine.RotateCurrent(original, -1);

        Assert.Equal(0, original.CurrentRotation);
        Assert.Equal(5, rotated.CurrentRotation);
        Assert.Same(original.Board, rotated.Board);
    }

    [Fact]
    public void PlacementValidationReportsPreciseReason()
    {
        var state = GameEngine.Start(1);

        Assert.Equal(
            PlacementError.Occupied,
            GameEngine.PreviewPlacement(state, HexBoard.Center).Error);
        Assert.Equal(
            PlacementError.OutsideBoard,
            GameEngine.PreviewPlacement(state, new HexCoord(3, 0)).Error);
        Assert.Equal(
            PlacementError.Disconnected,
            GameEngine.PreviewPlacement(state, new HexCoord(2, 0)).Error);
    }

    [Fact]
    public void TouchingMismatchIsLegal()
    {
        var state = GameEngine.Start(5);
        var coordinate = HexBoard.Center.Neighbor(HexDirection.East);
        var archiveFamily = state.Board[HexBoard.Center].GlyphAt(HexDirection.East);
        var rotation = Enumerable.Range(0, 6).First(value =>
            state.CurrentFragment!.GlyphAt(HexDirection.West, value) != archiveFamily);

        var preview = GameEngine.PreviewPlacement(state, coordinate, rotation);

        Assert.True(preview.IsLegal);
        Assert.Single(preview.TouchingSeams);
        Assert.Empty(preview.MatchedSeams);
        var result = GameEngine.Place(state, coordinate, rotation);
        Assert.Equal(2, result.State.Board.Count);
    }

    [Fact]
    public void PreviewResolutionAndMetricsEqualCommittedOutcome()
    {
        var state = GameEngine.Start(0xC0FFEE);
        PlacementPreview? resolvingPreview = null;
        PlacementResult? resolvingResult = null;

        for (var turn = 0; turn < 6 && resolvingPreview is null; turn++)
        {
            var choice = BestChoice(state);
            var preview = GameEngine.PreviewPlacement(state, choice.Coordinate, choice.Rotation);
            var result = GameEngine.Place(state, choice.Coordinate, choice.Rotation);
            if (preview.Resolution.NewlyResolvedCount > 0)
            {
                resolvingPreview = preview;
                resolvingResult = result;
            }

            state = result.State;
        }

        Assert.NotNull(resolvingPreview);
        Assert.NotNull(resolvingResult);
        Assert.InRange(resolvingResult!.State.Turn, 3, 6);
        Assert.Equal(resolvingPreview!.ProjectedMetrics, resolvingResult!.State.Metrics);
        Assert.Equal(
            resolvingPreview.ProjectedResolveSet.Order(),
            resolvingResult.State.Board
                .Where(pair => pair.Value.ResolvedOnTurn == resolvingResult.State.Turn)
                .Select(pair => pair.Key)
                .Order());
        Assert.Equal(
            resolvingPreview.Resolution.Waves.Select(wave => (wave.Depth, Coordinates: string.Join(";", wave.Coordinates))),
            resolvingResult.State.LastResolution.Select(wave => (wave.Depth, Coordinates: string.Join(";", wave.Coordinates))));
        Assert.All(
            resolvingPreview.Resolution.Waves,
            wave => Assert.All(
                wave.Coordinates,
                coordinate => Assert.Equal(
                    wave.Depth,
                    resolvingResult.State.Board[coordinate].ResolutionDepth)));
        Assert.Equal(
            resolvingPreview.Resolution.MaximumDepth,
            resolvingResult.State.Metrics.LongestWave);
    }

    [Fact]
    public void TutorialSeedProducesAReproducibleFourFragmentWaveByMoveSixWithSimpleMatchSeeking()
    {
        var first = PlayMatchSeekingTutorialOpening();
        var replay = PlayMatchSeekingTutorialOpening();

        var expected = new TutorialOpening(
            ResolutionTurn: 3,
            NewlyResolved: 4,
            MaximumDepth: 1,
            RecordedLongestWave: 1,
            Moves: "(0,-1)@1,(1,-1)@3,(1,-2)@0");
        Assert.Equal(expected, first);
        Assert.Equal(first, replay);
        Assert.InRange(first.ResolutionTurn, 3, 6);
        Assert.True(
            first.NewlyResolved >= 4,
            $"Expected at least four fragments, but resolved {first.NewlyResolved}. Moves: {first.Moves}");
        Assert.True(
            first.MaximumDepth >= 1,
            $"Expected recognition to travel beyond its seed. Moves: {first.Moves}");
        Assert.Equal(first.MaximumDepth, first.RecordedLongestWave);
    }

    [Fact]
    public void LongestWaveMetricIsRestoredByUndoAndRecreatedByReplay()
    {
        var state = GameEngine.Start(GameRules.TutorialSeed);
        state = GameEngine.Place(state, new HexCoord(0, -1), clockwiseRotation: 1).State;
        state = GameEngine.Place(state, new HexCoord(1, -1), clockwiseRotation: 3).State;
        var beforeResolution = state;

        var resolved = GameEngine.Place(state, new HexCoord(1, -2), clockwiseRotation: 0).State;
        var undone = GameEngine.Undo(resolved);
        var replayed = GameEngine.Place(undone, new HexCoord(1, -2), clockwiseRotation: 0).State;

        Assert.Equal(0, beforeResolution.Metrics.LongestWave);
        Assert.Equal(1, resolved.Metrics.LongestWave);
        Assert.Equal(beforeResolution.Metrics, undone.Metrics);
        Assert.Equal(1, replayed.Metrics.LongestWave);
        Assert.Equal(
            resolved.Board.OrderBy(pair => pair.Key),
            replayed.Board.OrderBy(pair => pair.Key));
    }

    [Fact]
    public void SameSeedAndMovesProduceSameQueueAndBoard()
    {
        var first = GameEngine.Start(987654321);
        var second = GameEngine.Start(987654321);

        Assert.Equal(first.CurrentFragment, second.CurrentFragment);
        Assert.Equal(first.ForecastFragment, second.ForecastFragment);

        for (var turn = 0; turn < 5; turn++)
        {
            var move = BestChoice(first);
            first = GameEngine.Place(first, move.Coordinate, move.Rotation).State;
            second = GameEngine.Place(second, move.Coordinate, move.Rotation).State;

            Assert.Equal(first.CurrentFragment, second.CurrentFragment);
            Assert.Equal(first.ForecastFragment, second.ForecastFragment);
            Assert.Equal(first.Metrics, second.Metrics);
            Assert.Equal(
                first.Board.OrderBy(pair => pair.Key),
                second.Board.OrderBy(pair => pair.Key));
        }
    }

    [Fact]
    public void DifferentSeedsProduceDifferentReplayQueues()
    {
        var first = GameEngine.Start(1);
        var second = GameEngine.Start(2);

        Assert.NotEqual(first.CurrentFragment, second.CurrentFragment);
        Assert.NotEqual(first.CurrentFragment!.Id, second.CurrentFragment!.Id);
    }

    [Fact]
    public void UndoRestoresBoardQueueRandomStateAndAllowsIdenticalReplay()
    {
        var start = GameEngine.Start(2026);
        var move = BestChoice(start);
        var placed = GameEngine.Place(start, move.Coordinate, move.Rotation).State;
        var undone = GameEngine.Undo(placed);
        var replayed = GameEngine.Place(undone, move.Coordinate, move.Rotation).State;

        Assert.Equal(start.Turn, undone.Turn);
        Assert.Equal(start.CurrentFragment, undone.CurrentFragment);
        Assert.Equal(start.ForecastFragment, undone.ForecastFragment);
        Assert.Equal(start.Board.OrderBy(pair => pair.Key), undone.Board.OrderBy(pair => pair.Key));
        Assert.Equal(placed.CurrentFragment, replayed.CurrentFragment);
        Assert.Equal(placed.ForecastFragment, replayed.ForecastFragment);
        Assert.Equal(placed.Metrics, replayed.Metrics);
        Assert.Equal(placed.Board.OrderBy(pair => pair.Key), replayed.Board.OrderBy(pair => pair.Key));
    }

    [Fact]
    public void ExpeditionEndsAfterTwelveTurnsAndUndoReopensIt()
    {
        var state = GameEngine.Start(314159);
        while (!state.IsComplete)
        {
            Assert.Empty(GameInvariants.Validate(state));
            var move = BestChoice(state);
            state = GameEngine.Place(state, move.Coordinate, move.Rotation).State;
        }

        Assert.Equal(GameRules.MaxTurns, state.Turn);
        Assert.Equal(GameRules.MaxTurns + 1, state.Board.Count);
        Assert.Null(state.CurrentFragment);
        Assert.Null(state.ForecastFragment);
        Assert.Equal(PlacementError.RunComplete, GameEngine.PreviewPlacement(state, new HexCoord(0, 1)).Error);
        Assert.Empty(GameInvariants.Validate(state));
        Assert.Equal(
            state.Board.Values
                .Where(fragment => fragment.ResolutionDepth.HasValue)
                .Select(fragment => fragment.ResolutionDepth!.Value)
                .DefaultIfEmpty(0)
                .Max(),
            state.Metrics.LongestWave);

        var reopened = GameEngine.Undo(state);
        Assert.False(reopened.IsComplete);
        Assert.Equal(GameRules.MaxTurns - 1, reopened.Turn);
        Assert.NotNull(reopened.CurrentFragment);
        Assert.NotNull(reopened.ForecastFragment);
        Assert.Empty(GameInvariants.Validate(reopened));
    }

    private static (HexCoord Coordinate, int Rotation) BestChoice(GameState state) =>
        (from coordinate in HexBoard.Coordinates
         where !state.Board.ContainsKey(coordinate)
         from rotation in Enumerable.Range(0, 6)
         let preview = GameEngine.PreviewPlacement(state, coordinate, rotation)
         where preview.IsLegal
         orderby preview.Resolution.NewlyResolvedCount descending,
             preview.MatchedSeams.Length descending,
             preview.TouchingSeams.Length descending,
             coordinate,
             rotation
         select (coordinate, rotation)).First();

    private static TutorialOpening PlayMatchSeekingTutorialOpening()
    {
        var state = GameEngine.Start(GameRules.TutorialSeed);
        var moves = new List<string>();

        while (state.Turn < 6)
        {
            var choice = MatchSeekingChoice(state);
            var preview = GameEngine.PreviewPlacement(state, choice.Coordinate, choice.Rotation);
            moves.Add($"{choice.Coordinate}@{choice.Rotation}");
            state = GameEngine.Place(state, choice.Coordinate, choice.Rotation).State;

            if (preview.Resolution.NewlyResolvedCount > 0)
            {
                return new TutorialOpening(
                    state.Turn,
                    preview.Resolution.NewlyResolvedCount,
                    preview.Resolution.MaximumDepth,
                    state.Metrics.LongestWave,
                    string.Join(",", moves));
            }
        }

        return new TutorialOpening(state.Turn, 0, 0, state.Metrics.LongestWave, string.Join(",", moves));
    }

    /// <summary>
    /// A novice-like policy: prefer the most agreements, then a well-supported location. It does
    /// not inspect projected resolution, future fragments, or hidden generator state.
    /// </summary>
    private static (HexCoord Coordinate, int Rotation) MatchSeekingChoice(GameState state) =>
        (from coordinate in GameEngine.LegalCoordinates(state)
         from rotation in Enumerable.Range(0, 6)
         let preview = GameEngine.PreviewPlacement(state, coordinate, rotation)
         orderby preview.MatchedSeams.Length descending,
             preview.TouchingSeams.Length descending,
             coordinate,
             rotation
         select (coordinate, rotation)).First();

    private sealed record TutorialOpening(
        int ResolutionTurn,
        int NewlyResolved,
        int MaximumDepth,
        int RecordedLongestWave,
        string Moves);
}
