using System.Text.Json;
using Microsoft.JSInterop;

namespace Luminweave.Web.Services;

public sealed class BrowserBridge(IJSRuntime jsRuntime) : IBrowserStorage, IBrowserEffects, IAsyncDisposable
{
    private const string StoragePrefix = "luminweave:v1:";
    private readonly Lazy<Task<IJSObjectReference>> _module = new(
        () => jsRuntime.InvokeAsync<IJSObjectReference>("import", "./js/luminweave.js").AsTask());

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private sealed record StorageReadResponse(bool Succeeded, bool Found, string? Value);

    public async ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var module = await _module.Value;
            return await module.InvokeAsync<bool>("storageAvailable", cancellationToken, StoragePrefix + "probe");
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
            return false;
        }
    }

    public async ValueTask<StorageLoadResult<T>> LoadAsync<T>(
        string key,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        try
        {
            var module = await _module.Value;
            var response = await module.InvokeAsync<StorageReadResponse>(
                "storageGet",
                cancellationToken,
                StoragePrefix + key);
            if (!response.Succeeded)
            {
                return StorageLoadResult<T>.Failure();
            }

            if (!response.Found)
            {
                return StorageLoadResult<T>.Missing();
            }

            if (string.IsNullOrWhiteSpace(response.Value))
            {
                return StorageLoadResult<T>.Failure();
            }

            var value = JsonSerializer.Deserialize<T>(response.Value, JsonOptions);
            return value is null
                ? StorageLoadResult<T>.Failure()
                : StorageLoadResult<T>.Loaded(value);
        }
        catch (Exception exception) when (exception is JSException or JsonException or InvalidOperationException)
        {
            return StorageLoadResult<T>.Failure();
        }
    }

    public async ValueTask<bool> SaveAsync<T>(string key, T value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);

        try
        {
            var module = await _module.Value;
            var json = JsonSerializer.Serialize(value, JsonOptions);
            return await module.InvokeAsync<bool>("storageSet", cancellationToken, StoragePrefix + key, json);
        }
        catch (Exception exception) when (exception is JSException or JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    public async ValueTask<bool> RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        try
        {
            var module = await _module.Value;
            return await module.InvokeAsync<bool>("storageRemove", cancellationToken, StoragePrefix + key);
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
            return false;
        }
    }

    public async ValueTask<ClientPreferences> GetClientPreferencesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var module = await _module.Value;
            return await module.InvokeAsync<ClientPreferences>("getClientPreferences", cancellationToken);
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
            return new(false, false, false);
        }
    }

    public async ValueTask ConfigureAsync(AudioPreferences preferences, CancellationToken cancellationToken = default)
    {
        try
        {
            var module = await _module.Value;
            await module.InvokeVoidAsync("configureEffects", cancellationToken, preferences);
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
            // Audio and haptics enhance feedback but are never required for the rules.
        }
    }

    public async ValueTask ApplyVisualPreferencesAsync(
        bool reduceMotion,
        bool highContrast,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var module = await _module.Value;
            await module.InvokeVoidAsync(
                "applyVisualPreferences",
                cancellationToken,
                reduceMotion,
                highContrast);
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
            // CSS system preferences remain as the fallback.
        }
    }

    public async ValueTask PlayAsync(
        SoundCue cue,
        double strength = 1,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var module = await _module.Value;
            await module.InvokeVoidAsync(
                "playCue",
                cancellationToken,
                cue.ToString().ToLowerInvariant(),
                Math.Clamp(strength, 0.1, 2));
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
            // Silent fallback is intentional.
        }
    }

    public async ValueTask PlayResolutionAsync(
        IReadOnlyList<int> waveSizes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(waveSizes);

        try
        {
            var module = await _module.Value;
            await module.InvokeVoidAsync("playResolution", cancellationToken, waveSizes);
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
            // Silent fallback is intentional.
        }
    }

    public async ValueTask VibrateAsync(
        IReadOnlyList<int> pattern,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pattern);

        try
        {
            var module = await _module.Value;
            await module.InvokeVoidAsync("vibrate", cancellationToken, pattern);
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
            // Haptics are opportunistic.
        }
    }

    public async ValueTask<ShareOutcome> ShareAsync(
        ShareContent content,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        try
        {
            var module = await _module.Value;
            var result = await module.InvokeAsync<string>("share", cancellationToken, content);
            return Enum.TryParse<ShareOutcome>(result, true, out var outcome)
                ? outcome
                : ShareOutcome.Unavailable;
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
            return ShareOutcome.Unavailable;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!_module.IsValueCreated)
        {
            return;
        }

        try
        {
            var module = await _module.Value;
            await module.DisposeAsync();
        }
        catch (Exception exception) when (exception is JSDisconnectedException or TaskCanceledException)
        {
            // The browser has already torn down the runtime.
        }
    }
}
