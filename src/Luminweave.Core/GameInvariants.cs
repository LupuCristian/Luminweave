using System.Collections.Immutable;

namespace Luminweave.Core;

public static class GameInvariants
{
    public static ImmutableArray<string> Validate(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var errors = ImmutableArray.CreateBuilder<string>();

        if (state.Turn is < 0 or > GameRules.MaxTurns)
        {
            errors.Add("Turn is outside the expedition range.");
        }

        if (state.Board.Count != state.Turn + 1)
        {
            errors.Add("The board must contain the archive plus one fragment per turn.");
        }

        if (state.Board.Keys.Any(coordinate => !HexBoard.Contains(coordinate)))
        {
            errors.Add("The board contains a coordinate outside radius two.");
        }

        if (!state.Board.TryGetValue(HexBoard.Center, out var archive) ||
            archive.Fragment.Kind != FragmentKind.Archive)
        {
            errors.Add("The archive must occupy the centre.");
        }

        if (state.CurrentRotation is < 0 or > 5)
        {
            errors.Add("Current rotation is not normalized.");
        }

        if (state.IsComplete != (state.CurrentFragment is null && state.ForecastFragment is null))
        {
            errors.Add("Only a complete expedition may have an empty queue.");
        }

        if (state.Board.Values.Any(fragment =>
                fragment.IsResolved != fragment.ResolvedOnTurn.HasValue ||
                fragment.IsResolved != fragment.ResolutionDepth.HasValue ||
                fragment.ResolutionDepth < 0))
        {
            errors.Add("Resolved flags, turns, and breadth-first depths disagree.");
        }

        if (state.Metrics != GameAnalysis.CalculateMetrics(state.Board))
        {
            errors.Add("Stored metrics do not describe the board.");
        }

        var ids = state.Board.Values.Select(value => value.Fragment.Id)
            .Concat(state.CurrentFragment is null ? [] : [state.CurrentFragment.Id])
            .Concat(state.ForecastFragment is null ? [] : [state.ForecastFragment.Id]);
        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Count())
        {
            errors.Add("Fragment identifiers must be unique.");
        }

        return errors.ToImmutable();
    }
}
