using Luminweave.Core;

namespace Luminweave.Web.Models;

public sealed record ObservationRequest(
    string Title,
    string Description,
    string MeasureLabel,
    int Current,
    int Target)
{
    public bool IsComplete => Current >= Target;

    public double ProgressPercent => Math.Clamp(Current / (double)Target * 100, 0, 100);

    public string ProgressText => $"{Math.Min(Current, Target)} / {Target}";
}

public static class ObservationRequests
{
    public static ObservationRequest For(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return (state.Seed % 6UL) switch
        {
            0 => new(
                "Reveal a gathering",
                "Resolve at least seven fragments into one remembered form.",
                "largest form",
                state.Metrics.LargestSpecimen,
                7),
            1 => new(
                "Wake the wider field",
                "Let recognition reach nine fragments anywhere on the plate.",
                "resolved",
                state.Metrics.ResolvedCount,
                9),
            2 => new(
                "Carry a deep echo",
                "Shape a recognition wave that travels two steps beyond its certain seed.",
                "wave depth",
                state.Metrics.LongestWave,
                2),
            3 => new(
                "Keep a quiet chamber",
                "Wrap the mosaic around one open cell without filling it.",
                "chambers",
                state.Metrics.Holes,
                1),
            4 => new(
                "Speak every seam language",
                "Create at least one agreement in Petal, Wave, and Spark.",
                "glyph families",
                MatchedFamilyCount(state.Board),
                3),
            _ => new(
                "Remember two forms",
                "Resolve two separate gatherings on the same observation plate.",
                "distinct forms",
                ResolvedComponentCount(state.Board),
                2)
        };
    }

    private static int MatchedFamilyCount(IReadOnlyDictionary<HexCoord, PlacedFragment> board)
    {
        var families = new HashSet<GlyphFamily>();
        foreach (var (coordinate, fragment) in board)
        {
            foreach (var direction in HexDirectionExtensions.All)
            {
                var neighborCoordinate = coordinate.Neighbor(direction);
                if (coordinate.CompareTo(neighborCoordinate) >= 0 ||
                    !board.TryGetValue(neighborCoordinate, out var neighbor))
                {
                    continue;
                }

                var glyph = fragment.GlyphAt(direction);
                if (GlyphMatching.IsMatch(glyph, neighbor.GlyphAt(direction.Opposite())))
                {
                    families.Add(glyph);
                }
            }
        }

        return families.Count;
    }

    private static int ResolvedComponentCount(IReadOnlyDictionary<HexCoord, PlacedFragment> board)
    {
        var unseen = board
            .Where(item => item.Value.IsResolved)
            .Select(item => item.Key)
            .ToHashSet();
        var count = 0;

        while (unseen.Count > 0)
        {
            count++;
            var queue = new Queue<HexCoord>();
            var start = unseen.Min();
            unseen.Remove(start);
            queue.Enqueue(start);

            while (queue.TryDequeue(out var coordinate))
            {
                foreach (var neighbor in GameAnalysis.MatchingNeighbors(board, coordinate))
                {
                    if (board[neighbor].IsResolved && unseen.Remove(neighbor))
                    {
                        queue.Enqueue(neighbor);
                    }
                }
            }
        }

        return count;
    }
}
