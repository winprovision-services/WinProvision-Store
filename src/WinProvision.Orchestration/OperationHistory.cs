using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;

namespace WinProvision.Orchestration;

/// <summary>Registro leve de uma mutação executada pelo orquestrador.</summary>
public sealed record OperationHistoryEntry(
    DateTimeOffset Timestamp,
    string Action,
    string ProviderId,
    string PackageId,
    OperationStatus Status,
    OperationErrorCode ErrorCode,
    string? Message);

/// <summary>
/// Histórico com capacidade fixa (FIFO). Mantém só as últimas entradas, para que o uso de memória fique limitado.
/// </summary>
public sealed class OperationHistory
{
    private readonly int _capacity;
    private readonly TimeProvider _clock;
    private readonly Lock _gate = new();
    private readonly Queue<OperationHistoryEntry> _entries = new();

    public OperationHistory(int capacity = 200, TimeProvider? clock = null)
    {
        if (capacity < 1)
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "A capacidade deve ser maior que zero.");

        _capacity = capacity;
        _clock = clock ?? TimeProvider.System;
    }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    public void Add(string action, PackageIdentity identity, OperationResult result)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(result);

        var entry = new OperationHistoryEntry(
            _clock.GetUtcNow(),
            action,
            identity.ProviderId,
            identity.PackageId,
            result.Status,
            result.ErrorCode,
            result.Message);

        lock (_gate)
        {
            _entries.Enqueue(entry);
            while (_entries.Count > _capacity)
                _entries.Dequeue();
        }
    }

    /// <summary>Cópia das entradas, da mais antiga para a mais recente.</summary>
    public IReadOnlyList<OperationHistoryEntry> Snapshot()
    {
        lock (_gate)
        {
            return _entries.ToArray();
        }
    }
}
