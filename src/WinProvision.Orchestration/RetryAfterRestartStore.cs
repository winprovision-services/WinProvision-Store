// Porte de UniGetUI.PackageEngine.Operations.Reboot (RetryAfterRestartStore e BootSession) — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-78).
using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Contracts.Packages;

namespace WinProvision.Orchestration;

public sealed class RetryAfterRestartEntry
{
    public OperationHistoryEntry? Record { get; set; }

    /// <summary>Instante do boot em que a repetição foi pedida (UTC).</summary>
    public DateTimeOffset BootedAt { get; set; }
}

[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(List<RetryAfterRestartEntry>))]
internal sealed partial class RetryAfterRestartJsonContext : JsonSerializerContext;

/// <summary>Operações com falha a repetir depois que o computador reiniciar. Falhas de disco nunca são propagadas.</summary>
public sealed class RetryAfterRestartStore
{
    private const int MaxEntries = 100;

    // O instante do boot é calculado a partir do relógio; a folga absorve ajustes de hora.
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(2);

    private readonly string _path;
    private readonly Func<DateTimeOffset> _bootTime;
    private readonly Lock _gate = new();

    public RetryAfterRestartStore(string path, Func<DateTimeOffset>? bootTime = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _bootTime = bootTime ?? (() => DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64));
    }

    public bool IsQueued(PackageIdentity identity)
    {
        lock (_gate)
            return Load().Exists(entry => Matches(entry, identity.ProviderId, identity.PackageId));
    }

    public void Queue(OperationHistoryEntry record)
    {
        ArgumentNullException.ThrowIfNull(record);
        lock (_gate)
        {
            var entries = Load();
            entries.RemoveAll(entry => Matches(entry, record.ProviderId, record.PackageId));
            entries.Add(new RetryAfterRestartEntry { Record = record with { Output = [] }, BootedAt = _bootTime() });
            if (entries.Count > MaxEntries)
                entries.RemoveRange(0, entries.Count - MaxEntries);
            Save(entries);
        }
    }

    public void Cancel(PackageIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        lock (_gate)
        {
            var entries = Load();
            if (entries.RemoveAll(entry => Matches(entry, identity.ProviderId, identity.PackageId)) > 0)
                Save(entries);
        }
    }

    /// <summary>Retira e devolve o que foi pedido em um boot anterior.</summary>
    public IReadOnlyList<OperationHistoryEntry> TakeDue()
    {
        lock (_gate)
        {
            var entries = Load();
            var boot = _bootTime();
            var due = entries.Where(entry => boot - entry.BootedAt > ClockTolerance).ToList();
            if (due.Count > 0)
                Save([.. entries.Except(due)]);
            return [.. due.Select(entry => entry.Record!)];
        }
    }

    private static bool Matches(RetryAfterRestartEntry entry, string providerId, string packageId) =>
        entry.Record!.ProviderId.Equals(providerId, StringComparison.OrdinalIgnoreCase)
        && entry.Record.PackageId.Equals(packageId, StringComparison.OrdinalIgnoreCase);

    private List<RetryAfterRestartEntry> Load()
    {
        try
        {
            if (!File.Exists(_path))
                return [];

            var entries = JsonSerializer.Deserialize(File.ReadAllText(_path), RetryAfterRestartJsonContext.Default.ListRetryAfterRestartEntry) ?? [];
            entries.RemoveAll(entry => entry?.Record is null);
            return entries;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private void Save(List<RetryAfterRestartEntry> entries)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(entries, RetryAfterRestartJsonContext.Default.ListRetryAfterRestartEntry));
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
