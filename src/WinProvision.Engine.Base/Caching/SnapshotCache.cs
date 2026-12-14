using WinProvision.Contracts.Operations;

namespace WinProvision.Engine.Base.Caching;

/// <summary>
/// Single-value snapshot cache with a time-to-live (for example, the installed-packages list).
/// Only successful loads are stored. Concurrent callers share one load instead of each running it.
/// The clock is injectable so TTL behaviour is deterministic in tests.
/// </summary>
public sealed class SnapshotCache<T> : IDisposable
{
    public static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(5);

    private readonly TimeProvider _clock;
    private readonly TimeSpan _ttl;
    private readonly Lock _stateLock = new();
    private readonly SemaphoreSlim _loadGate = new(1, 1);

    // Guarded by _stateLock.
    private T? _value;
    private DateTimeOffset _storedAt;
    private bool _hasValue;

    public SnapshotCache(TimeSpan? ttl = null, TimeProvider? clock = null)
    {
        _ttl = ttl ?? DefaultTtl;
        if (_ttl <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(ttl), "The TTL must be positive.");

        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Returns the cached value when it is still within its TTL.</summary>
    public bool TryGet(out T? value)
    {
        lock (_stateLock)
        {
            if (_hasValue && _clock.GetUtcNow() - _storedAt < _ttl)
            {
                value = _value;
                return true;
            }

            value = default;
            return false;
        }
    }

    public void Store(T value)
    {
        lock (_stateLock)
        {
            _value = value;
            _storedAt = _clock.GetUtcNow();
            _hasValue = true;
        }
    }

    public void Invalidate()
    {
        lock (_stateLock)
        {
            _value = default;
            _hasValue = false;
        }
    }

    /// <summary>
    /// Returns the fresh cached value, or runs <paramref name="loader"/> once (other callers wait for that result).
    /// Failed results are returned to the caller but never cached.
    /// </summary>
    public async Task<OperationResult<T>> GetOrLoadAsync(
        Func<CancellationToken, Task<OperationResult<T>>> loader,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(loader);

        if (TryGet(out var cached))
            return OperationResults.Ok(cached!);

        await _loadGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Another caller may have finished loading while this one waited for the gate.
            if (TryGet(out var fresh))
                return OperationResults.Ok(fresh!);

            var result = await loader(cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
                Store(result.Value);
            else
                Invalidate();

            return result;
        }
        finally
        {
            _loadGate.Release();
        }
    }

    public void Dispose() => _loadGate.Dispose();
}
