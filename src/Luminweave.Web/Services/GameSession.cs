using Luminweave.Core;
using Luminweave.Web.Models;

namespace Luminweave.Web.Services;

public sealed class GameSession(IBrowserStorage storage, IBrowserEffects effects)
{
    private const string StorageWarning = "This browser blocked local saving. You can keep playing in this tab, but this weave may not survive a reload.";
    private const string CompletionStorageWarning = "Your finished specimen could not be saved yet. Retry now before beginning another weave; after a reload, the saved weave returns to the previous placement so you can repeat the final move.";
    private const string StorageReadWarning = "Existing local game data could not be read safely. Luminweave will not overwrite it in this tab; reload, or clear this site's data if the problem continues.";
    private const string SettingsKey = "settings";
    private const string ProfileKey = "profile";
    private const string ExpeditionKey = "expedition";
    private readonly List<PlacementMove> _moves = [];
    private GlyphSignature? _startingHeirloom;
    private string? _expeditionId;
    private bool _hasUnpersistedSettings;
    private bool _writesInhibitedByLoadFailure;
    private bool _profileReadFailed;
    private bool _isInitialized;
    private bool _isBusy;

    public event Action? Changed;

    public GameState? State { get; private set; }

    public PlacementPreview? Preview { get; private set; }

    public GameSettings Settings { get; private set; } = new();

    public PlayerProfile Profile { get; private set; } = new();

    public ArchivedSpecimen? JustArchived { get; private set; }

    public bool IsTutorial { get; private set; }

    public bool IsInitialized => _isInitialized;

    public bool IsBusy => _isBusy;

    public bool HasUnpersistedCompletion { get; private set; }

    public bool HasStorageReadFailure => _writesInhibitedByLoadFailure;

    public bool IsArchiveReadBlocked => _profileReadFailed;

    public bool HasActiveExpedition => State is { IsComplete: false };

    public string? PersistenceWarning { get; private set; }

    public IReadOnlyList<PlacementMove> Moves => _moves;

    public async Task InitializeAsync()
    {
        if (_isInitialized)
        {
            return;
        }

        SetPersistenceOutcome(await storage.IsAvailableAsync());
        var clientPreferences = await effects.GetClientPreferencesAsync();
        var settingsLoad = await storage.LoadAsync<GameSettings>(SettingsKey);
        Settings = settingsLoad.Value ?? new GameSettings
        {
            ReduceMotion = clientPreferences.PrefersReducedMotion,
            HighContrast = clientPreferences.PrefersHighContrast
        };
        var profileLoad = await storage.LoadAsync<PlayerProfile>(ProfileKey);
        _profileReadFailed = profileLoad.Failed;
        Profile = profileLoad.Value ?? new PlayerProfile();
        await ConfigureEffectsAsync();

        var expeditionLoad = await storage.LoadAsync<SavedExpedition>(ExpeditionKey);
        _writesInhibitedByLoadFailure =
            settingsLoad.Failed || profileLoad.Failed || expeditionLoad.Failed;
        if (_writesInhibitedByLoadFailure)
        {
            PersistenceWarning = StorageReadWarning;
        }

        var saved = expeditionLoad.Value;
        if (saved?.IsSupported == true)
        {
            if (IsAlreadyArchived(saved))
            {
                SetPersistenceOutcome(await RemoveSafelyAsync(ExpeditionKey));
            }
            else
            {
                Restore(saved);
            }
        }

        _isInitialized = true;
        NotifyChanged();
    }

    public async Task StartAsync(bool tutorial = false, ulong? seed = null)
    {
        await InitializeAsync();
        if (_isBusy)
        {
            return;
        }

        _isBusy = true;
        try
        {
            if (!await EnsurePendingCompletionPersistedAsync())
            {
                return;
            }

            var startingHeirloom = tutorial ? null : Profile.Heirloom;
            var selectedSeed = tutorial ? GameRules.TutorialSeed : seed ?? CreateSeed();
            await ReplaceExpeditionAsync(selectedSeed, startingHeirloom, tutorial);
        }
        finally
        {
            _isBusy = false;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Starts an archived seed from its persisted starting input rather than today's heirloom.
    /// Returns false without changing state when an unfinished expedition needs confirmation.
    /// Legacy records use their archived centre fragment as a best-effort starting signature.
    /// </summary>
    public async Task<bool> StartArchivedAsync(
        ArchivedSpecimen specimen,
        bool replaceActiveExpedition = false)
    {
        ArgumentNullException.ThrowIfNull(specimen);
        await InitializeAsync();

        if (_isBusy || (HasActiveExpedition && !replaceActiveExpedition))
        {
            return false;
        }

        _isBusy = true;
        try
        {
            if (!await EnsurePendingCompletionPersistedAsync())
            {
                return false;
            }

            var startingHeirloom = specimen.HasExactReplay
                ? specimen.ReplayInputs!.StartingHeirloom
                : FindLegacyStartingHeirloom(specimen);
            await ReplaceExpeditionAsync(specimen.Seed, startingHeirloom, tutorial: false);
            return true;
        }
        finally
        {
            _isBusy = false;
            NotifyChanged();
        }
    }

    private async Task ReplaceExpeditionAsync(
        ulong seed,
        GlyphSignature? startingHeirloom,
        bool tutorial)
    {
        _moves.Clear();
        Preview = null;
        JustArchived = null;
        IsTutorial = tutorial;
        _startingHeirloom = startingHeirloom;
        _expeditionId = Guid.NewGuid().ToString("N");
        HasUnpersistedCompletion = false;
        State = _startingHeirloom is { } heirloom
            ? GameEngine.Start(seed, heirloom)
            : GameEngine.Start(seed);
        await SaveCurrentAsync();
        await effects.PlayAsync(SoundCue.Select, 0.7);
    }

    public async Task RotateAsync(int steps = 1)
    {
        if (State is null || State.IsComplete || _isBusy)
        {
            return;
        }

        State = GameEngine.RotateCurrent(State, steps);
        Preview = Preview is null ? null : GameEngine.PreviewPlacement(State, Preview.Coordinate);
        await effects.PlayAsync(SoundCue.Rotate, Math.Abs(steps));
        NotifyChanged();
    }

    public void PreviewAt(HexCoord? coordinate)
    {
        if (State is null || State.IsComplete || coordinate is null)
        {
            Preview = null;
        }
        else
        {
            Preview = GameEngine.PreviewPlacement(State, coordinate.Value);
        }

        NotifyChanged();
    }

    public async Task<bool> PlaceAsync(HexCoord coordinate)
    {
        if (State is null || State.IsComplete || _isBusy)
        {
            return false;
        }

        var preview = GameEngine.PreviewPlacement(State, coordinate);
        if (!preview.IsLegal)
        {
            await effects.PlayAsync(SoundCue.Error, 0.6);
            return false;
        }

        _isBusy = true;
        try
        {
            var rotation = State.CurrentRotation;
            var result = GameEngine.Place(State, coordinate);
            State = result.State;
            var placedState = State;
            var startingHeirloom = _startingHeirloom;
            var expeditionId = _expeditionId ?? throw new InvalidOperationException(
                "An active expedition must have a stable identity.");
            Preview = null;
            _moves.Add(new PlacementMove(coordinate.Q, coordinate.R, rotation));
            NotifyChanged();

            await effects.PlayAsync(SoundCue.Place, 0.8 + preview.MatchedSeams.Length * 0.12);
            if (preview.MatchedSeams.Length > 0)
            {
                await effects.PlayAsync(SoundCue.Agreement, preview.MatchedSeams.Length * 0.45);
            }

            if (!preview.Resolution.Waves.IsEmpty)
            {
                var waveSizes = preview.Resolution.Waves.Select(wave => wave.Coordinates.Length).ToArray();
                await effects.PlayResolutionAsync(waveSizes);
                await effects.VibrateAsync([18, 45, 24]);

                if (IsTutorial && !Settings.TutorialCompleted)
                {
                    await MarkTutorialCompleteAsync();
                }
            }

            if (placedState.IsComplete)
            {
                await ArchiveCompletedAsync(placedState, startingHeirloom, expeditionId);
            }
            else
            {
                await SaveCurrentAsync();
            }

            return true;
        }
        finally
        {
            _isBusy = false;
            NotifyChanged();
        }
    }

    public async Task UndoAsync()
    {
        if (State is null || State.IsComplete || !State.CanUndo || _isBusy)
        {
            return;
        }

        State = GameEngine.Undo(State);
        if (_moves.Count > 0)
        {
            _moves.RemoveAt(_moves.Count - 1);
        }

        Preview = null;
        JustArchived = null;
        await effects.PlayAsync(SoundCue.Undo);
        await SaveCurrentAsync();
        NotifyChanged();
    }

    public async Task UpdateSettingsAsync(GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Settings = settings with
        {
            SchemaVersion = GameSettings.CurrentSchemaVersion,
            Volume = Math.Clamp(settings.Volume, 0, 1)
        };
        _hasUnpersistedSettings = !await SaveSafelyAsync(SettingsKey, Settings);
        SetPersistenceOutcome(!_hasUnpersistedSettings);
        await ConfigureEffectsAsync();
        NotifyChanged();
    }

    public async Task MarkTutorialCompleteAsync()
    {
        if (Settings.TutorialCompleted)
        {
            return;
        }

        await UpdateSettingsAsync(Settings with { TutorialCompleted = true });
    }

    public async Task ClearCurrentAsync()
    {
        if (_isBusy)
        {
            return;
        }

        _isBusy = true;
        try
        {
            if (!await EnsurePendingCompletionPersistedAsync())
            {
                return;
            }

            State = null;
            Preview = null;
            _moves.Clear();
            JustArchived = null;
            _expeditionId = null;
            HasUnpersistedCompletion = false;
            SetPersistenceOutcome(await RemoveSafelyAsync(ExpeditionKey));
        }
        finally
        {
            _isBusy = false;
            NotifyChanged();
        }
    }

    private void Restore(SavedExpedition saved)
    {
        try
        {
            var state = saved.Heirloom is { } heirloom
                ? GameEngine.Start(saved.Seed, heirloom)
                : GameEngine.Start(saved.Seed);
            foreach (var move in saved.Moves)
            {
                state = GameEngine.RotateCurrent(state, move.Rotation - state.CurrentRotation);
                state = GameEngine.Place(state, new HexCoord(move.Q, move.R)).State;
            }

            State = state;
            IsTutorial = saved.IsTutorial;
            _startingHeirloom = saved.Heirloom;
            _expeditionId = string.IsNullOrWhiteSpace(saved.ExpeditionId)
                ? CreateLegacyExpeditionId(saved)
                : saved.ExpeditionId;
            _moves.Clear();
            _moves.AddRange(saved.Moves);
        }
        catch (InvalidOperationException)
        {
            State = null;
            _expeditionId = null;
            _moves.Clear();
        }
    }

    private async Task ArchiveCompletedAsync(
        GameState completedState,
        GlyphSignature? startingHeirloom,
        string expeditionId)
    {
        if (!completedState.IsComplete)
        {
            return;
        }

        var specimen = SpecimenFactory.Create(
            completedState,
            DateTimeOffset.UtcNow,
            startingHeirloom,
            expeditionId);
        var settingsPersisted = await EnsureSettingsPersistedAsync();
        var existing = Profile.Specimens.FirstOrDefault(item => item.Id == specimen.Id);
        if (existing is not null)
        {
            JustArchived = existing;
            HasUnpersistedCompletion = false;
            var expeditionRemoved = await RemoveSafelyAsync(ExpeditionKey);
            SetPersistenceOutcome(settingsPersisted && expeditionRemoved);
            await effects.PlayAsync(SoundCue.Complete, 1.2);
            return;
        }

        JustArchived = specimen;
        var specimens = Profile.Specimens.Prepend(specimen).Take(24).ToArray();
        Profile = Profile with
        {
            CompletedExpeditions = Profile.CompletedExpeditions + 1,
            BestResolvedCount = Math.Max(Profile.BestResolvedCount, completedState.Metrics.ResolvedCount),
            LongestWave = Math.Max(Profile.LongestWave, specimen.LongestWave),
            Heirloom = specimen.Heirloom,
            Specimens = specimens
        };

        var profilePersisted = await SaveSafelyAsync(ProfileKey, Profile);
        if (!profilePersisted)
        {
            HasUnpersistedCompletion = true;
            SetPersistenceOutcome(false);
        }
        else
        {
            HasUnpersistedCompletion = false;
            var expeditionRemoved = await RemoveSafelyAsync(ExpeditionKey);
            SetPersistenceOutcome(settingsPersisted && expeditionRemoved);
        }

        await effects.PlayAsync(SoundCue.Complete, 1.2);
    }

    private async Task<bool> EnsurePendingCompletionPersistedAsync()
    {
        if (!HasUnpersistedCompletion)
        {
            return true;
        }

        if (!await SaveSafelyAsync(ProfileKey, Profile))
        {
            SetPersistenceOutcome(false);
            return false;
        }

        HasUnpersistedCompletion = false;
        var settingsPersisted = await EnsureSettingsPersistedAsync();
        var expeditionRemoved = await RemoveSafelyAsync(ExpeditionKey);
        SetPersistenceOutcome(settingsPersisted && expeditionRemoved);
        return true;
    }

    private async Task<bool> EnsureSettingsPersistedAsync()
    {
        if (!_hasUnpersistedSettings)
        {
            return true;
        }

        _hasUnpersistedSettings = !await SaveSafelyAsync(SettingsKey, Settings);
        return !_hasUnpersistedSettings;
    }

    private async Task SaveCurrentAsync()
    {
        if (State is null || State.IsComplete)
        {
            return;
        }

        var save = new SavedExpedition(
            SavedExpedition.CurrentSchemaVersion,
            State.Seed,
            _startingHeirloom,
            IsTutorial,
            _moves.ToArray(),
            GameRules.RulesVersion,
            GameRules.RandomAlgorithmVersion,
            _expeditionId);
        var settingsPersisted = await EnsureSettingsPersistedAsync();
        var expeditionPersisted = await SaveSafelyAsync(ExpeditionKey, save);
        SetPersistenceOutcome(settingsPersisted && expeditionPersisted);
    }

    private async ValueTask ConfigureEffectsAsync()
    {
        await effects.ConfigureAsync(
            new AudioPreferences(Settings.SoundEnabled, Settings.Volume, Settings.HapticsEnabled));
        await effects.ApplyVisualPreferencesAsync(Settings.ReduceMotion, Settings.HighContrast);
    }

    private ulong CreateSeed()
    {
        var ticks = (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return ticks ^ ((ulong)(Profile.CompletedExpeditions + 1) * 0x9E3779B97F4A7C15UL);
    }

    private static string CreateLegacyExpeditionId(SavedExpedition saved)
    {
        const ulong offsetBasis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        var hash = offsetBasis;

        void Mix(ulong value)
        {
            hash ^= value;
            hash *= prime;
        }

        Mix(saved.Seed);
        Mix((ulong)saved.RulesVersion);
        Mix((ulong)saved.RandomAlgorithmVersion);
        Mix(saved.IsTutorial ? 1UL : 0UL);
        if (saved.Heirloom is { } heirloom)
        {
            foreach (var direction in HexDirectionExtensions.All)
            {
                Mix((ulong)heirloom.At(direction));
            }
        }

        foreach (var move in saved.Moves)
        {
            Mix(unchecked((ulong)(long)move.Q));
            Mix(unchecked((ulong)(long)move.R));
            Mix(unchecked((ulong)(long)move.Rotation));
        }

        return $"LEGACY{hash:X16}";
    }

    private bool IsAlreadyArchived(SavedExpedition saved) =>
        !string.IsNullOrWhiteSpace(saved.ExpeditionId) &&
        Profile.Specimens.Any(specimen =>
            specimen.Id == SpecimenFactory.CreateId(saved.Seed, saved.ExpeditionId));

    private ValueTask<bool> SaveSafelyAsync<T>(string key, T value) =>
        _writesInhibitedByLoadFailure
            ? ValueTask.FromResult(false)
            : storage.SaveAsync(key, value);

    private ValueTask<bool> RemoveSafelyAsync(string key) =>
        _writesInhibitedByLoadFailure
            ? ValueTask.FromResult(false)
            : storage.RemoveAsync(key);

    private static GlyphSignature? FindLegacyStartingHeirloom(ArchivedSpecimen specimen) =>
        specimen.Fragments
            .FirstOrDefault(fragment =>
                fragment is { Q: 0, R: 0, Kind: FragmentKind.Archive })
            ?.Glyphs;

    private void SetPersistenceOutcome(bool succeeded)
    {
        PersistenceWarning = _writesInhibitedByLoadFailure
            ? StorageReadWarning
            : HasUnpersistedCompletion
            ? CompletionStorageWarning
            : succeeded && !_hasUnpersistedSettings ? null : StorageWarning;
    }

    private void NotifyChanged() => Changed?.Invoke();
}
