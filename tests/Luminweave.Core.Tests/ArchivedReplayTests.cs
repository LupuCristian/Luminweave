using System.Text.Json;
using System.Text.Json.Nodes;
using Luminweave.Core;
using Luminweave.Web.Models;
using Luminweave.Web.Services;

namespace Luminweave.Core.Tests;

public sealed class ArchivedReplayTests
{
    private static readonly JsonSerializerOptions BrowserJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    [Fact]
    public async Task ExactReplayUsesArchivedStartingHeirloomInsteadOfCurrentProfileHeirloom()
    {
        var storage = new MemoryStorage();
        var currentHeirloom = GlyphSignature.Uniform(GlyphFamily.Spark);
        var archivedStart = GlyphSignature.Uniform(GlyphFamily.Wave);
        storage.Put("profile", new PlayerProfile { Heirloom = currentHeirloom });
        var session = new GameSession(storage, new SilentEffects());
        var specimen = Specimen(
            seed: 81,
            center: archivedStart,
            replay: new ArchivedReplayInputs(
                ArchivedReplayInputs.CurrentSchemaVersion,
                GameRules.RulesVersion,
                GameRules.RandomAlgorithmVersion,
                archivedStart));

        var started = await session.StartArchivedAsync(specimen);

        Assert.True(started);
        Assert.Equal(archivedStart, session.State!.Board[HexBoard.Center].Fragment.Glyphs);
        Assert.NotEqual(currentHeirloom, session.State.Board[HexBoard.Center].Fragment.Glyphs);
        var save = storage.Get<SavedExpedition>("expedition")!;
        Assert.Equal(archivedStart, save.Heirloom);
        Assert.Equal(SavedExpedition.CurrentSchemaVersion, save.SchemaVersion);
        Assert.Equal(GameRules.RulesVersion, save.RulesVersion);
        Assert.Equal(GameRules.RandomAlgorithmVersion, save.RandomAlgorithmVersion);
        Assert.False(string.IsNullOrWhiteSpace(save.ExpeditionId));
    }

    [Fact]
    public async Task ExactDefaultStartIsDistinctFromMissingLegacyReplayData()
    {
        var storage = new MemoryStorage();
        storage.Put(
            "profile",
            new PlayerProfile { Heirloom = GlyphSignature.Uniform(GlyphFamily.Spark) });
        var session = new GameSession(storage, new SilentEffects());
        const ulong seed = 0;
        var defaultCenter = GlyphSignature.Uniform(GlyphFamily.Petal);
        var specimen = Specimen(seed, defaultCenter, ReplayInputs(startingHeirloom: null));

        var started = await session.StartArchivedAsync(specimen);

        Assert.True(started);
        Assert.True(specimen.HasExactReplay);
        Assert.Null(specimen.ReplayInputs!.StartingHeirloom);
        Assert.Equal(defaultCenter, session.State!.Board[HexBoard.Center].Fragment.Glyphs);
        Assert.Null(storage.Get<SavedExpedition>("expedition")!.Heirloom);
    }

    [Fact]
    public async Task ArchivedReplayCannotReplaceAnActiveExpeditionWithoutExplicitConfirmation()
    {
        var storage = new MemoryStorage();
        storage.Put(
            "expedition",
            new SavedExpedition(1, 17, null, false, Array.Empty<PlacementMove>()));
        var session = new GameSession(storage, new SilentEffects());
        await session.InitializeAsync();
        var specimen = Specimen(
            seed: 99,
            center: GlyphSignature.Uniform(GlyphFamily.Petal),
            replay: ReplayInputs(startingHeirloom: null));

        var refused = await session.StartArchivedAsync(specimen);

        Assert.False(refused);
        Assert.Equal(17UL, session.State!.Seed);

        var confirmed = await session.StartArchivedAsync(specimen, replaceActiveExpedition: true);
        Assert.True(confirmed);
        Assert.Equal(99UL, session.State!.Seed);
    }

    [Fact]
    public async Task LegacyJsonRemainsReadableAndUsesHonestBestEffortCenterReconstruction()
    {
        var center = GlyphSignature.Uniform(GlyphFamily.Wave);
        var modern = Specimen(
            seed: 123,
            center: center,
            replay: ReplayInputs(center));
        var jsonObject = JsonNode.Parse(JsonSerializer.Serialize(modern, BrowserJson))!.AsObject();
        Assert.True(jsonObject.Remove("replayInputs"));
        var legacy = JsonSerializer.Deserialize<ArchivedSpecimen>(
            jsonObject.ToJsonString(),
            BrowserJson)!;
        var storage = new MemoryStorage();
        storage.Put(
            "profile",
            new PlayerProfile { Heirloom = GlyphSignature.Uniform(GlyphFamily.Spark) });
        var session = new GameSession(storage, new SilentEffects());

        var started = await session.StartArchivedAsync(legacy);

        Assert.True(started);
        Assert.False(legacy.HasExactReplay);
        Assert.Null(legacy.ReplayInputs);
        Assert.Equal(center, session.State!.Board[HexBoard.Center].Fragment.Glyphs);
    }

    [Fact]
    public async Task NewlyCompletedSpecimenPersistsItsStartingInput()
    {
        var startingHeirloom = GlyphSignature.Uniform(GlyphFamily.Spark);
        var storage = new MemoryStorage();
        storage.Put("profile", new PlayerProfile { Heirloom = startingHeirloom });
        var session = new GameSession(storage, new SilentEffects());
        await session.StartAsync(seed: 555);

        while (session.State is { IsComplete: false } state)
        {
            var coordinate = GameEngine.LegalCoordinates(state).First();
            Assert.True(await session.PlaceAsync(coordinate));
        }

        var archived = Assert.Single(session.Profile.Specimens);
        Assert.True(archived.HasExactReplay);
        Assert.Equal(
            ArchivedReplayInputs.CurrentSchemaVersion,
            archived.ReplayInputs!.SchemaVersion);
        Assert.Equal(GameRules.RulesVersion, archived.ReplayInputs.RulesVersion);
        Assert.Equal(
            GameRules.RandomAlgorithmVersion,
            archived.ReplayInputs.RandomAlgorithmVersion);
        Assert.Equal(startingHeirloom, archived.ReplayInputs.StartingHeirloom);
    }

    [Fact]
    public async Task DisabledStorageKeepsPlayAvailableAndSurfacesAnHonestWarning()
    {
        var storage = new MemoryStorage { FailWrites = true };
        var session = new GameSession(storage, new SilentEffects());

        await session.StartAsync(tutorial: true);

        Assert.NotNull(session.State);
        Assert.NotNull(session.PersistenceWarning);
        Assert.Contains("blocked local saving", session.PersistenceWarning);

        storage.FailWrites = false;
        await session.UpdateSettingsAsync(session.Settings with { SoundEnabled = false });

        Assert.Null(session.PersistenceWarning);
        Assert.False(session.Settings.SoundEnabled);
    }

    [Fact]
    public async Task CompletionCannotBeReplacedWhileArchivalEffectsAreInFlight()
    {
        var storage = new MemoryStorage();
        var effects = new BlockingEffects();
        var session = new GameSession(storage, effects);
        const ulong originalSeed = 555;
        await session.StartAsync(seed: originalSeed);
        await AdvanceToTurnAsync(session, GameRules.MaxTurns - 1);
        var finalCoordinate = GameEngine.LegalCoordinates(session.State!).First();
        var archivedReplay = Specimen(
            seed: 999,
            center: GlyphSignature.Uniform(GlyphFamily.Petal),
            replay: ReplayInputs(startingHeirloom: null));

        effects.BlockNextPlacement();
        var completion = session.PlaceAsync(finalCoordinate);
        await effects.WaitUntilBlockedAsync();

        Assert.True(session.IsBusy);
        Assert.True(session.State!.IsComplete);
        Assert.Null(session.JustArchived);
        await session.StartAsync(seed: 777);
        await session.ClearCurrentAsync();
        Assert.False(await session.StartArchivedAsync(archivedReplay, replaceActiveExpedition: true));
        Assert.Equal(originalSeed, session.State.Seed);

        effects.ReleasePlacement();
        Assert.True(await completion);
        Assert.False(session.IsBusy);
        Assert.Single(session.Profile.Specimens);
        Assert.Null(storage.Get<SavedExpedition>("expedition"));
    }

    [Fact]
    public async Task FailedProfileSaveBlocksReplacementUntilTheCompletionCanBePersisted()
    {
        var storage = new MemoryStorage();
        var session = new GameSession(storage, new SilentEffects());
        await session.StartAsync(seed: 731);
        await AdvanceToTurnAsync(session, GameRules.MaxTurns - 1);
        storage.FailSaveKeys.Add("profile");

        var finalCoordinate = GameEngine.LegalCoordinates(session.State!).First();
        Assert.True(await session.PlaceAsync(finalCoordinate));

        Assert.Null(storage.Get<PlayerProfile>("profile"));
        var recoverable = storage.Get<SavedExpedition>("expedition");
        Assert.NotNull(recoverable);
        Assert.Equal(GameRules.MaxTurns - 1, recoverable.Moves.Count);
        Assert.True(session.HasUnpersistedCompletion);
        Assert.NotNull(session.PersistenceWarning);
        Assert.Contains("finished specimen", session.PersistenceWarning);

        await session.StartAsync(seed: 732);

        Assert.Equal(731UL, session.State!.Seed);
        Assert.True(session.State.IsComplete);
        Assert.Equal(recoverable.ExpeditionId, storage.Get<SavedExpedition>("expedition")!.ExpeditionId);

        var restored = new GameSession(storage, new SilentEffects());
        await restored.InitializeAsync();
        Assert.Equal(GameRules.MaxTurns - 1, restored.State!.Turn);

        storage.FailSaveKeys.Clear();
        await session.StartAsync(seed: 732);

        Assert.False(session.HasUnpersistedCompletion);
        Assert.Equal(732UL, session.State!.Seed);
        Assert.Equal(0, session.State.Turn);
        Assert.Single(storage.Get<PlayerProfile>("profile")!.Specimens);
        Assert.Equal(732UL, storage.Get<SavedExpedition>("expedition")!.Seed);
        Assert.Null(session.PersistenceWarning);
    }

    [Fact]
    public async Task StalePenultimateSaveIsIgnoredWhenItsArchiveAlreadyExists()
    {
        var storage = new MemoryStorage();
        var firstSession = new GameSession(storage, new SilentEffects());
        await firstSession.StartAsync(seed: 911);
        await AdvanceToTurnAsync(firstSession, GameRules.MaxTurns - 1);
        var finalCoordinate = GameEngine.LegalCoordinates(firstSession.State!).First();
        storage.FailRemoveKeys.Add("expedition");

        Assert.True(await firstSession.PlaceAsync(finalCoordinate));

        var firstProfile = storage.Get<PlayerProfile>("profile")!;
        var originalSpecimen = Assert.Single(firstProfile.Specimens);
        Assert.Equal(1, firstProfile.CompletedExpeditions);
        Assert.NotNull(storage.Get<SavedExpedition>("expedition"));

        var ignoredSession = new GameSession(storage, new SilentEffects());
        await ignoredSession.InitializeAsync();

        Assert.Null(ignoredSession.State);
        Assert.False(await ignoredSession.PlaceAsync(finalCoordinate));
        Assert.NotNull(ignoredSession.PersistenceWarning);
        Assert.Equal(originalSpecimen.Id, Assert.Single(ignoredSession.Profile.Specimens).Id);
        Assert.NotNull(storage.Get<SavedExpedition>("expedition"));

        storage.FailRemoveKeys.Clear();
        var cleanupSession = new GameSession(storage, new SilentEffects());
        await cleanupSession.InitializeAsync();

        Assert.Null(cleanupSession.State);
        Assert.Equal(1, cleanupSession.Profile.CompletedExpeditions);
        Assert.Equal(originalSpecimen.Id, Assert.Single(cleanupSession.Profile.Specimens).Id);
        Assert.Null(storage.Get<SavedExpedition>("expedition"));
    }

    [Fact]
    public async Task TutorialCompletesAtTheFirstCuratedRecognitionBeforeTheRunEnds()
    {
        var storage = new MemoryStorage();
        var session = new GameSession(storage, new SilentEffects());
        await session.StartAsync(tutorial: true);

        await RotateToAsync(session, 1);
        Assert.True(await session.PlaceAsync(new HexCoord(0, -1)));
        await RotateToAsync(session, 3);
        Assert.True(await session.PlaceAsync(new HexCoord(1, -1)));
        Assert.False(session.Settings.TutorialCompleted);

        await RotateToAsync(session, 0);
        Assert.True(await session.PlaceAsync(new HexCoord(1, -2)));

        Assert.Equal(3, session.State!.Turn);
        Assert.False(session.State.IsComplete);
        Assert.Equal(4, session.State.Metrics.ResolvedCount);
        Assert.True(session.Settings.TutorialCompleted);
        Assert.True(storage.Get<GameSettings>("settings")!.TutorialCompleted);
    }

    [Fact]
    public async Task FailedTutorialSettingRemainsWarnedAndRetriesWithTheNextSave()
    {
        var storage = new MemoryStorage();
        var session = new GameSession(storage, new SilentEffects());
        await session.StartAsync(tutorial: true);
        storage.FailSaveKeys.Add("settings");

        await RotateToAsync(session, 1);
        Assert.True(await session.PlaceAsync(new HexCoord(0, -1)));
        await RotateToAsync(session, 3);
        Assert.True(await session.PlaceAsync(new HexCoord(1, -1)));
        await RotateToAsync(session, 0);
        Assert.True(await session.PlaceAsync(new HexCoord(1, -2)));

        Assert.True(session.Settings.TutorialCompleted);
        Assert.Null(storage.Get<GameSettings>("settings"));
        Assert.NotNull(session.PersistenceWarning);

        storage.FailSaveKeys.Clear();
        var nextCoordinate = GameEngine.LegalCoordinates(session.State!).First();
        Assert.True(await session.PlaceAsync(nextCoordinate));

        Assert.True(storage.Get<GameSettings>("settings")!.TutorialCompleted);
        Assert.Null(session.PersistenceWarning);
    }

    [Fact]
    public async Task CompletedExpeditionCannotBeUndoneAfterItHasBeenArchived()
    {
        var storage = new MemoryStorage();
        var session = new GameSession(storage, new SilentEffects());
        await session.StartAsync(seed: 1_337);
        await AdvanceToTurnAsync(session, GameRules.MaxTurns);
        var completedState = session.State;
        var archived = Assert.Single(session.Profile.Specimens);

        await session.UndoAsync();

        Assert.Same(completedState, session.State);
        Assert.True(session.State!.IsComplete);
        Assert.Equal(GameRules.MaxTurns, session.State.Turn);
        Assert.Equal(archived.Id, Assert.Single(session.Profile.Specimens).Id);
        Assert.Equal(archived.Id, Assert.Single(storage.Get<PlayerProfile>("profile")!.Specimens).Id);
        Assert.Null(storage.Get<SavedExpedition>("expedition"));
    }

    [Fact]
    public async Task UnreadableArchiveDataIsNeverOverwrittenInTheCurrentTab()
    {
        var storage = new MemoryStorage();
        var archived = Specimen(
            seed: 404,
            center: GlyphSignature.Uniform(GlyphFamily.Wave),
            replay: ReplayInputs(startingHeirloom: null));
        var originalProfile = new PlayerProfile
        {
            CompletedExpeditions = 1,
            Specimens = [archived]
        };
        storage.Put("profile", originalProfile);
        storage.FailLoadKeys.Add("profile");
        var session = new GameSession(storage, new SilentEffects());

        await session.InitializeAsync();
        await session.StartAsync(seed: 405);
        await session.UpdateSettingsAsync(session.Settings with { SoundEnabled = false });
        await AdvanceToTurnAsync(session, GameRules.MaxTurns);
        var completedState = session.State;

        await session.StartAsync(seed: 406);

        Assert.Same(completedState, session.State);
        Assert.True(session.State!.IsComplete);
        Assert.True(session.HasStorageReadFailure);
        Assert.True(session.HasUnpersistedCompletion);
        Assert.Single(session.Profile.Specimens);
        Assert.Same(originalProfile, storage.Get<PlayerProfile>("profile"));
        Assert.Null(storage.Get<SavedExpedition>("expedition"));
        Assert.Null(storage.Get<GameSettings>("settings"));
        Assert.Contains("will not overwrite", session.PersistenceWarning!);
    }

    private static async Task AdvanceToTurnAsync(GameSession session, int turn)
    {
        while (session.State!.Turn < turn)
        {
            var coordinate = GameEngine.LegalCoordinates(session.State).First();
            Assert.True(await session.PlaceAsync(coordinate));
        }
    }

    private static async Task RotateToAsync(GameSession session, int rotation)
    {
        await session.RotateAsync(rotation - session.State!.CurrentRotation);
        Assert.Equal(rotation, session.State.CurrentRotation);
    }

    private static ArchivedSpecimen Specimen(
        ulong seed,
        GlyphSignature center,
        ArchivedReplayInputs? replay) => new(
        Id: $"test-{seed}",
        Name: "Test specimen",
        ArchivedAt: DateTimeOffset.UnixEpoch,
        Seed: seed,
        ResolvedCount: 0,
        LargestSpecimen: 0,
        Perimeter: 6,
        Holes: 0,
        LongestWave: 0,
        HarmonyRatio: 0,
        Heirloom: center,
        Fragments:
        [
            new ArchivedFragment(
                0,
                0,
                center,
                0,
                false,
                FragmentKind.Archive)
        ],
        ReplayInputs: replay);

    private static ArchivedReplayInputs ReplayInputs(GlyphSignature? startingHeirloom) => new(
        ArchivedReplayInputs.CurrentSchemaVersion,
        GameRules.RulesVersion,
        GameRules.RandomAlgorithmVersion,
        startingHeirloom);

    private sealed class MemoryStorage : IBrowserStorage
    {
        private readonly Dictionary<string, object> _values = [];

        public bool FailWrites { get; set; }

        public HashSet<string> FailSaveKeys { get; } = [];

        public HashSet<string> FailRemoveKeys { get; } = [];

        public HashSet<string> FailLoadKeys { get; } = [];

        public void Put<T>(string key, T value) where T : notnull => _values[key] = value;

        public T? Get<T>(string key) =>
            _values.TryGetValue(key, out var value) && value is T typed ? typed : default;

        public ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(!FailWrites);

        public ValueTask<StorageLoadResult<T>> LoadAsync<T>(
            string key,
            CancellationToken cancellationToken = default)
        {
            if (FailLoadKeys.Contains(key))
            {
                return ValueTask.FromResult(StorageLoadResult<T>.Failure());
            }

            if (!_values.TryGetValue(key, out var value))
            {
                return ValueTask.FromResult(StorageLoadResult<T>.Missing());
            }

            return value is T typed
                ? ValueTask.FromResult(StorageLoadResult<T>.Loaded(typed))
                : ValueTask.FromResult(StorageLoadResult<T>.Failure());
        }

        public ValueTask<bool> SaveAsync<T>(string key, T value, CancellationToken cancellationToken = default)
        {
            if (FailWrites || FailSaveKeys.Contains(key))
            {
                return ValueTask.FromResult(false);
            }

            if (value is not null)
            {
                _values[key] = value;
            }

            return ValueTask.FromResult(true);
        }

        public ValueTask<bool> RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            if (FailWrites || FailRemoveKeys.Contains(key))
            {
                return ValueTask.FromResult(false);
            }

            _values.Remove(key);
            return ValueTask.FromResult(true);
        }
    }

    private class SilentEffects : IBrowserEffects
    {
        public ValueTask<ClientPreferences> GetClientPreferencesAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new ClientPreferences(false, false, false));

        public ValueTask ConfigureAsync(AudioPreferences preferences, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public ValueTask ApplyVisualPreferencesAsync(
            bool reduceMotion,
            bool highContrast,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public virtual ValueTask PlayAsync(
            SoundCue cue,
            double strength = 1,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask PlayResolutionAsync(
            IReadOnlyList<int> waveSizes,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask VibrateAsync(
            IReadOnlyList<int> pattern,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask<ShareOutcome> ShareAsync(
            ShareContent content,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(ShareOutcome.Unavailable);
    }

    private sealed class BlockingEffects : SilentEffects
    {
        private readonly TaskCompletionSource _entered = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _blockNextPlacement;

        public void BlockNextPlacement() => _blockNextPlacement = true;

        public Task WaitUntilBlockedAsync() => _entered.Task;

        public void ReleasePlacement() => _release.TrySetResult();

        public override async ValueTask PlayAsync(
            SoundCue cue,
            double strength = 1,
            CancellationToken cancellationToken = default)
        {
            if (!_blockNextPlacement || cue != SoundCue.Place)
            {
                return;
            }

            _blockNextPlacement = false;
            _entered.TrySetResult();
            await _release.Task.WaitAsync(cancellationToken);
        }
    }
}
