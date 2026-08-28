using Luminweave.Core;
using Luminweave.Web.Models;

namespace Luminweave.Web.Services;

internal static class SpecimenFactory
{
    private static readonly string[] QuietAdjectives =
    [
        "Patient", "Tender", "Quiet", "Kindled", "Wandering", "Lucid", "Listening", "Woven"
    ];

    private static readonly string[] GrandAdjectives =
    [
        "Resonant", "Manyfold", "Unbroken", "Radiant", "Deepwoven", "Remembering"
    ];

    private static readonly string[] PetalNouns = ["Petal", "Orchard", "Blossom", "Vessel"];
    private static readonly string[] WaveNouns = ["Tide", "River", "Current", "Rain"];
    private static readonly string[] SparkNouns = ["Ember", "Lantern", "Dawn", "Cinder"];

    public static string CreateId(ulong seed, string expeditionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expeditionId);
        return $"LW-{seed:X16}-{expeditionId.ToUpperInvariant()}";
    }

    public static ArchivedSpecimen Create(
        GameState state,
        DateTimeOffset archivedAt,
        GlyphSignature? startingHeirloom,
        string expeditionId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(expeditionId);
        var largest = LargestResolvedComponent(state.Board);
        var heirloom = CreateHeirloom(state, largest);
        var fragments = state.Board
            .OrderBy(pair => pair.Key)
            .Select(pair => new ArchivedFragment(
                pair.Key.Q,
                pair.Key.R,
                pair.Value.Fragment.Glyphs,
                pair.Value.NormalizedRotation,
                pair.Value.IsResolved,
                pair.Value.Fragment.Kind))
            .ToArray();

        return new ArchivedSpecimen(
            CreateId(state.Seed, expeditionId),
            CreateName(state, heirloom),
            archivedAt,
            state.Seed,
            state.Metrics.ResolvedCount,
            state.Metrics.LargestSpecimen,
            state.Metrics.Perimeter,
            state.Metrics.Holes,
            state.Metrics.LongestWave,
            state.Metrics.HarmonyRatio,
            heirloom,
            fragments,
            new ArchivedReplayInputs(
                ArchivedReplayInputs.CurrentSchemaVersion,
                state.RulesVersion,
                state.RandomAlgorithmVersion,
                startingHeirloom));
    }

    private static string CreateName(GameState state, GlyphSignature signature)
    {
        var adjectives = state.Metrics.LargestSpecimen >= 7 || state.Metrics.Holes > 0
            ? GrandAdjectives
            : QuietAdjectives;
        var adjective = adjectives[(int)(state.Seed % (ulong)adjectives.Length)];
        var dominant = DominantFamily(signature, state.ResonanceFamily);
        var nouns = dominant switch
        {
            GlyphFamily.Petal => PetalNouns,
            GlyphFamily.Wave => WaveNouns,
            _ => SparkNouns
        };
        var nounIndex = (int)((state.Seed >> 8) % (ulong)nouns.Length);
        return $"The {adjective} {nouns[nounIndex]}";
    }

    private static GlyphSignature CreateHeirloom(GameState state, IReadOnlySet<HexCoord> component)
    {
        var fallback = state.ResonanceFamily;
        var values = new GlyphFamily[6];
        foreach (var direction in HexDirectionExtensions.All)
        {
            var candidates = component
                .Where(coordinate => !component.Contains(coordinate.Neighbor(direction)))
                .Select(coordinate => state.Board[coordinate].GlyphAt(direction))
                .Where(glyph => glyph != GlyphFamily.None)
                .ToArray();

            values[(int)direction] = candidates.Length == 0
                ? fallback
                : candidates
                    .GroupBy(glyph => glyph)
                    .OrderByDescending(group => group.Count())
                    .ThenBy(group => group.Key)
                    .First()
                    .Key;
        }

        return new GlyphSignature(values[0], values[1], values[2], values[3], values[4], values[5]);
    }

    private static HashSet<HexCoord> LargestResolvedComponent(
        IReadOnlyDictionary<HexCoord, PlacedFragment> board)
    {
        var unseen = board
            .Where(pair => pair.Value.IsResolved)
            .Select(pair => pair.Key)
            .ToHashSet();
        HashSet<HexCoord> largest = [];

        while (unseen.Count > 0)
        {
            var start = unseen.Min();
            var component = new HashSet<HexCoord> { start };
            var queue = new Queue<HexCoord>();
            unseen.Remove(start);
            queue.Enqueue(start);

            while (queue.TryDequeue(out var coordinate))
            {
                foreach (var neighbor in GameAnalysis.MatchingNeighbors(board, coordinate))
                {
                    if (board[neighbor].IsResolved && unseen.Remove(neighbor))
                    {
                        component.Add(neighbor);
                        queue.Enqueue(neighbor);
                    }
                }
            }

            if (component.Count > largest.Count)
            {
                largest = component;
            }
        }

        if (largest.Count == 0)
        {
            largest.Add(HexBoard.Center);
        }

        return largest;
    }

    private static GlyphFamily DominantFamily(GlyphSignature signature, GlyphFamily fallback)
    {
        var family = new[] { GlyphFamily.Petal, GlyphFamily.Wave, GlyphFamily.Spark }
            .OrderByDescending(signature.Count)
            .ThenBy(value => value)
            .First();
        return signature.Count(family) == 0 ? fallback : family;
    }
}
