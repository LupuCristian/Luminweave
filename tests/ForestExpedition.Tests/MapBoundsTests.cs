using ForestExpedition.World;

namespace ForestExpedition.Tests;

public sealed class MapBoundsTests
{
    [Fact]
    public void BoundsUseExactDiscoveredCellsAndRemainDetached()
    {
        var map = new ExplorationMap();
        Assert.False(map.TryGetDiscoveredBounds(out _));
        map.Reveal(-0.1, 1024.1, 0);
        Assert.True(map.TryGetDiscoveredBounds(out var first));
        Assert.Equal(-32, first.MinX); Assert.Equal(0, first.MaxX);
        Assert.Equal(1024, first.MinZ); Assert.Equal(1056, first.MaxZ);
        map.Reveal(640.1, -1024.1, 0);
        Assert.True(map.TryGetDiscoveredBounds(out var expanded));
        Assert.Equal(-32, expanded.MinX); Assert.Equal(672, expanded.MaxX);
        Assert.Equal(-1056, expanded.MinZ); Assert.Equal(1056, expanded.MaxZ);
        Assert.Equal(0, first.MaxX); Assert.Equal(1024, first.MinZ);
        Assert.Equal(0, map.Reveal(-0.1, 1024.1, 0));
    }

    [Fact]
    public void RestoreRebuildsExactDistantBoundsRatherThanWholeRegions()
    {
        var source = new ExplorationMap();
        source.Reveal(-987654321.875, 123456789.125, 0);
        source.Reveal(777777777.5, -555555555.5, 0);
        Assert.True(source.TryGetDiscoveredBounds(out var expected));
        var loaded = new ExplorationMap(); loaded.Reveal(0, 0);
        loaded.RestoreSnapshot(source.CaptureSnapshot());
        Assert.True(loaded.TryGetDiscoveredBounds(out var actual));
        Assert.Equal(expected.MinX, actual.MinX); Assert.Equal(expected.MaxX, actual.MaxX);
        Assert.Equal(expected.MinZ, actual.MinZ); Assert.Equal(expected.MaxZ, actual.MaxZ);
        Assert.Equal(2, loaded.DiscoveredCells);
        Assert.True(actual.Width > 8192);
    }

    [Fact]
    public void EmptyRegionBitsDoNotCreateBoundsAndFailedRestoreLeavesCacheIntact()
    {
        var map = new ExplorationMap(); map.Reveal(45, -75, 0);
        map.TryGetDiscoveredBounds(out var initial);
        var malformed = map.CaptureSnapshot(); malformed.Regions[0].Bits = "broken";
        Assert.Throws<FormatException>(() => map.RestoreSnapshot(malformed));
        Assert.True(map.TryGetDiscoveredBounds(out var retained));
        Assert.Equal(initial.MinX, retained.MinX); Assert.Equal(initial.MinZ, retained.MinZ);
        map.RestoreSnapshot(new ExplorationSnapshot { Regions = [new ExplorationRegion
            { X = 999, Z = -777, Bits = Convert.ToBase64String(new byte[128]) }] });
        Assert.False(map.TryGetDiscoveredBounds(out _));
        Assert.Equal(0, map.DiscoveredCells);
    }
}
