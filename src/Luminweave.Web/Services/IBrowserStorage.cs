namespace Luminweave.Web.Services;

public enum StorageLoadStatus
{
    Missing,
    Loaded,
    Failed
}

public readonly record struct StorageLoadResult<T>(StorageLoadStatus Status, T? Value)
{
    public bool Failed => Status == StorageLoadStatus.Failed;

    public static StorageLoadResult<T> Missing() => new(StorageLoadStatus.Missing, default);

    public static StorageLoadResult<T> Loaded(T value) => new(StorageLoadStatus.Loaded, value);

    public static StorageLoadResult<T> Failure() => new(StorageLoadStatus.Failed, default);
}

public interface IBrowserStorage
{
    ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

    ValueTask<StorageLoadResult<T>> LoadAsync<T>(
        string key,
        CancellationToken cancellationToken = default);

    ValueTask<bool> SaveAsync<T>(string key, T value, CancellationToken cancellationToken = default);

    ValueTask<bool> RemoveAsync(string key, CancellationToken cancellationToken = default);
}
