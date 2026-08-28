namespace Luminweave.Web.Services;

public interface IBrowserEffects
{
    ValueTask<ClientPreferences> GetClientPreferencesAsync(CancellationToken cancellationToken = default);

    ValueTask ConfigureAsync(AudioPreferences preferences, CancellationToken cancellationToken = default);

    ValueTask ApplyVisualPreferencesAsync(bool reduceMotion, bool highContrast, CancellationToken cancellationToken = default);

    ValueTask PlayAsync(SoundCue cue, double strength = 1, CancellationToken cancellationToken = default);

    ValueTask PlayResolutionAsync(IReadOnlyList<int> waveSizes, CancellationToken cancellationToken = default);

    ValueTask VibrateAsync(IReadOnlyList<int> pattern, CancellationToken cancellationToken = default);

    ValueTask<ShareOutcome> ShareAsync(ShareContent content, CancellationToken cancellationToken = default);
}

public enum SoundCue
{
    Select,
    Rotate,
    Place,
    Agreement,
    Resolve,
    Complete,
    Undo,
    Error
}

public sealed record AudioPreferences(bool SoundEnabled, double Volume, bool HapticsEnabled);

public sealed record ClientPreferences(bool PrefersReducedMotion, bool PrefersHighContrast, bool PrefersDarkScheme);

public sealed record ShareContent(string Title, string Text, string? Url = null);

public enum ShareOutcome
{
    Shared,
    Copied,
    Unavailable,
    Cancelled
}
