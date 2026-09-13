using System;
using System.IO;
using ForestExpedition.Persistence;
using ForestExpedition.World;

namespace ForestExpedition.Tests;

public sealed class ExplorationPersistenceTests
{
    [Theory]
    [InlineData(-0.01, -0.01)]
    [InlineData(-1024.01, 1024)]
    [InlineData(120000000, -800000000)]
    public void DiscoveryRoundTripsAcrossNegativeAndDistantRegions(double x, double z)
    {
        var original = new ExplorationMap();
        int revealed = original.Reveal(x, z);
        Assert.True(revealed > 1);
        Assert.Equal(0, original.Reveal(x, z));
        var loaded = new ExplorationMap(); loaded.RestoreSnapshot(original.CaptureSnapshot());
        Assert.True(loaded.IsDiscovered(x, z));
        Assert.False(loaded.IsDiscovered(x + 512, z));
        Assert.Equal(original.DiscoveredCells, loaded.DiscoveredCells);
        Assert.Equal(original.RegionCount, loaded.RegionCount);
    }

    [Fact]
    public void InvalidDiscoveryRestoreDoesNotDestroyKnownGround()
    {
        var map = new ExplorationMap(); map.Reveal(-32, 32);
        long before = map.DiscoveredCells;
        var invalid = map.CaptureSnapshot(); invalid.Regions[0].Bits = Convert.ToBase64String(new byte[4]);
        Assert.Throws<ArgumentException>(() => map.RestoreSnapshot(invalid));
        Assert.Equal(before, map.DiscoveredCells);
        Assert.True(map.IsDiscovered(-32, 32));
    }

    [Fact]
    public void SaveRecoversPreviousSnapshotAfterCorruption()
    {
        string directory = Path.Combine(Path.GetTempPath(), "forest-save-check-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "session.save");
        try
        {
            var store = new AtomicSaveFile(path);
            const string first = "{\"camp\":\"Pădure\",\"food\":3}\n";
            store.Write(first); store.Write("{\"food\":2}");
            Assert.True(store.TryRead(out string latest, out bool backup, out _));
            Assert.Equal("{\"food\":2}", latest); Assert.False(backup);
            File.WriteAllText(path, "truncated snapshot");
            Assert.True(store.TryRead(out string recovered, out backup, out string error));
            Assert.Equal(first, recovered); Assert.True(backup); Assert.NotEmpty(error);
            store.Write("{\"food\":1}");
            Assert.True(store.TryRead(out latest, out backup, out _));
            Assert.Equal("{\"food\":1}", latest); Assert.False(backup);
            File.WriteAllText(path, "another interrupted snapshot");
            Assert.True(store.TryRead(out recovered, out backup, out _));
            Assert.Equal(first, recovered); Assert.True(backup);
            Assert.False(File.Exists(path + ".pending"));
        }
        finally { Clean(directory, path); }
    }

    [Fact]
    public void ModifiedPayloadFailsChecksum()
    {
        string directory = Path.Combine(Path.GetTempPath(), "forest-save-check-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "session.save");
        try
        {
            var store = new AtomicSaveFile(path); store.Write("wood=3");
            File.WriteAllText(path, File.ReadAllText(path).Replace("wood=3", "wood=9"));
            Assert.False(store.TryRead(out _, out _, out string error));
            Assert.Contains("checksum", error);
        }
        finally { Clean(directory, path); }
    }

    private static void Clean(string directory, string path)
    {
        foreach (string file in new[] { path, path + ".backup", path + ".pending" }) if (File.Exists(file)) File.Delete(file);
        if (Directory.Exists(directory)) Directory.Delete(directory);
    }
}
