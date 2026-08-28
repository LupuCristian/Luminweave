using System.Collections.Immutable;

namespace Luminweave.Core;

public static class GameAnalysis
{
    public static int Support(
        IReadOnlyDictionary<HexCoord, PlacedFragment> board,
        HexCoord coordinate) => MatchingNeighbors(board, coordinate).Length;

    public static ImmutableArray<HexCoord> MatchingNeighbors(
        IReadOnlyDictionary<HexCoord, PlacedFragment> board,
        HexCoord coordinate)
    {
        if (!board.TryGetValue(coordinate, out var fragment))
        {
            return ImmutableArray<HexCoord>.Empty;
        }

        var matches = ImmutableArray.CreateBuilder<HexCoord>();
        foreach (var direction in HexDirectionExtensions.All)
        {
            var neighborCoordinate = coordinate.Neighbor(direction);
            if (!board.TryGetValue(neighborCoordinate, out var neighbor))
            {
                continue;
            }

            if (GlyphMatching.IsMatch(
                    fragment.GlyphAt(direction),
                    neighbor.GlyphAt(direction.Opposite())))
            {
                matches.Add(neighborCoordinate);
            }
        }

        matches.Sort();
        return matches.ToImmutable();
    }

    /// <summary>
    /// Finds newly strong seeds, then performs a deterministic multi-source BFS through matched
    /// fragments whose support is at least two. Already resolved fragments may bridge a wave,
    /// but only unresolved fragments appear in NewlyResolved/Waves.
    /// </summary>
    public static ResolutionProjection ProjectResolution(
        IReadOnlyDictionary<HexCoord, PlacedFragment> beforeBoard,
        IReadOnlyDictionary<HexCoord, PlacedFragment> afterBoard)
    {
        var seeds = afterBoard.Keys
            .Where(coordinate =>
                Support(afterBoard, coordinate) >= GameRules.StrongSeedSupport &&
                Support(beforeBoard, coordinate) < GameRules.StrongSeedSupport)
            .Order()
            .ToImmutableArray();

        if (seeds.IsEmpty)
        {
            return ResolutionProjection.Empty;
        }

        var depths = new Dictionary<HexCoord, int>();
        var queue = new Queue<HexCoord>();
        foreach (var seed in seeds)
        {
            depths[seed] = 0;
            queue.Enqueue(seed);
        }

        while (queue.TryDequeue(out var coordinate))
        {
            var depth = depths[coordinate];
            foreach (var neighbor in MatchingNeighbors(afterBoard, coordinate))
            {
                if (depths.ContainsKey(neighbor) ||
                    Support(afterBoard, neighbor) < GameRules.TraversalSupport)
                {
                    continue;
                }

                depths[neighbor] = depth + 1;
                queue.Enqueue(neighbor);
            }
        }

        var newlyResolvedWithDepth = depths
            .Where(pair => !afterBoard[pair.Key].IsResolved)
            .OrderBy(pair => pair.Value)
            .ThenBy(pair => pair.Key)
            .ToArray();

        var waves = newlyResolvedWithDepth
            .GroupBy(pair => pair.Value)
            .Select(group => new ResolutionWave(
                group.Key,
                group.Select(pair => pair.Key).ToImmutableArray()))
            .ToImmutableArray();

        return new ResolutionProjection(
            seeds,
            waves,
            newlyResolvedWithDepth.Select(pair => pair.Key).ToImmutableArray());
    }

    public static RunMetrics CalculateMetrics(
        IReadOnlyDictionary<HexCoord, PlacedFragment> board)
    {
        var resolvedCount = board.Values.Count(fragment => fragment.IsResolved);
        var matchedSeams = 0;
        var mismatchedSeams = 0;
        var perimeter = 0;

        foreach (var (coordinate, fragment) in board)
        {
            foreach (var direction in HexDirectionExtensions.All)
            {
                var neighborCoordinate = coordinate.Neighbor(direction);
                if (!board.TryGetValue(neighborCoordinate, out var neighbor))
                {
                    perimeter++;
                    continue;
                }

                if (coordinate.CompareTo(neighborCoordinate) >= 0)
                {
                    continue;
                }

                if (GlyphMatching.IsMatch(
                        fragment.GlyphAt(direction),
                        neighbor.GlyphAt(direction.Opposite())))
                {
                    matchedSeams++;
                }
                else
                {
                    mismatchedSeams++;
                }
            }
        }

        var largestSpecimen = LargestResolvedSpecimen(board);
        var (holes, holeArea) = CalculateHoles(board);
        var longestWave = board.Values
            .Where(fragment => fragment.IsResolved)
            .Select(fragment => fragment.ResolutionDepth ?? 0)
            .DefaultIfEmpty(0)
            .Max();
        var score = resolvedCount * 100 +
                    largestSpecimen * 25 +
                    matchedSeams * 10 +
                    holes * 75;

        return new RunMetrics(
            resolvedCount,
            largestSpecimen,
            board.Count,
            perimeter,
            holes,
            holeArea,
            matchedSeams,
            mismatchedSeams,
            score,
            longestWave);
    }

    private static int LargestResolvedSpecimen(
        IReadOnlyDictionary<HexCoord, PlacedFragment> board)
    {
        var visited = new HashSet<HexCoord>();
        var largest = 0;

        foreach (var start in board.Keys.Order())
        {
            if (visited.Contains(start) || !board[start].IsResolved)
            {
                continue;
            }

            var size = 0;
            var queue = new Queue<HexCoord>();
            visited.Add(start);
            queue.Enqueue(start);
            while (queue.TryDequeue(out var coordinate))
            {
                size++;
                foreach (var neighbor in MatchingNeighbors(board, coordinate))
                {
                    if (board[neighbor].IsResolved && visited.Add(neighbor))
                    {
                        queue.Enqueue(neighbor);
                    }
                }
            }

            largest = Math.Max(largest, size);
        }

        return largest;
    }

    private static (int Holes, int Area) CalculateHoles(
        IReadOnlyDictionary<HexCoord, PlacedFragment> board)
    {
        var empty = HexBoard.Coordinates
            .Where(coordinate => !board.ContainsKey(coordinate))
            .ToHashSet();
        var outside = new HashSet<HexCoord>();
        var queue = new Queue<HexCoord>();

        foreach (var coordinate in empty.Where(HexBoard.IsBoundary).Order())
        {
            outside.Add(coordinate);
            queue.Enqueue(coordinate);
        }

        FloodEmpty(empty, outside, queue);

        var enclosed = empty.Where(coordinate => !outside.Contains(coordinate)).ToHashSet();
        var holeArea = enclosed.Count;
        var holeCount = 0;
        while (enclosed.Count > 0)
        {
            holeCount++;
            var start = enclosed.Min();
            var component = new HashSet<HexCoord> { start };
            queue.Enqueue(start);
            enclosed.Remove(start);
            while (queue.TryDequeue(out var coordinate))
            {
                foreach (var direction in HexDirectionExtensions.All)
                {
                    var neighbor = coordinate.Neighbor(direction);
                    if (enclosed.Remove(neighbor))
                    {
                        component.Add(neighbor);
                        queue.Enqueue(neighbor);
                    }
                }
            }
        }

        return (holeCount, holeArea);
    }

    private static void FloodEmpty(
        HashSet<HexCoord> empty,
        HashSet<HexCoord> visited,
        Queue<HexCoord> queue)
    {
        while (queue.TryDequeue(out var coordinate))
        {
            foreach (var direction in HexDirectionExtensions.All)
            {
                var neighbor = coordinate.Neighbor(direction);
                if (empty.Contains(neighbor) && visited.Add(neighbor))
                {
                    queue.Enqueue(neighbor);
                }
            }
        }
    }
}
