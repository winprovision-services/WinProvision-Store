// Porte de UniGetUI.PackageEngine.Operations.Reboot.PendingRebootStore — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-80).
using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Contracts.Packages;

namespace WinProvision.Orchestration;

public sealed class PendingRebootEntry
{
    public string ProviderId { get; set; } = "";

    public string PackageId { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>Instante do boot em que foi registrado (UTC).</summary>
    public DateTimeOffset BootedAt { get; set; }
}

[JsonSerializable(typeof(List<PendingRebootEntry>))]
internal sealed partial class PendingRebootJsonContext : JsonSerializerContext;

/// <summary>Pacotes que só terminam depois de reiniciar. Um boot novo esvazia a lista; falhas de disco não se propagam.</summary>
public sealed class PendingRebootStore
{
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(2);

    private readonly string _path;
    private readonly Func<DateTimeOffset> _bootTime;
    private readonly Lock _gate = new();
    private readonly List<PendingRebootEntry> _entries;

    public PendingRebootStore(string path, Func<DateTimeOffset>? bootTime = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _bootTime = bootTime ?? (() => DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64));
        _entries = Load();
    }

    public event Action? Changed;

    public IReadOnlyList<PendingRebootEntry> Pending
    {
        get
        {
            lock (_gate)
                return [.. _entries];
        }
    }

    public void Record(PackageIdentity identity, string name)
    {
        ArgumentNullException.ThrowIfNull(identity);
        lock (_gate)
        {
            _entries.RemoveAll(entry => Matches(entry, identity));
            _entries.Add(new PendingRebootEntry
            {
                ProviderId = identity.ProviderId,
                PackageId = identity.PackageId,
                Name = name,
                BootedAt = _bootTime(),
            });
            Save();
        }

        Changed?.Invoke();
    }

    public void Clear(PackageIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        lock (_gate)
        {
            if (_entries.RemoveAll(entry => Matches(entry, identity)) == 0)
                return;
            Save();
        }

        Changed?.Invoke();
    }

    private static bool Matches(PendingRebootEntry entry, PackageIdentity identity) =>
        entry.ProviderId.Equals(identity.ProviderId, StringComparison.OrdinalIgnoreCase)
        && entry.PackageId.Equals(identity.PackageId, StringComparison.OrdinalIgnoreCase);

    private List<PendingRebootEntry> Load()
    {
        try
        {
            if (!File.Exists(_path))
                return [];

            var entries = JsonSerializer.Deserialize(File.ReadAllText(_path), PendingRebootJsonContext.Default.ListPendingRebootEntry) ?? [];
            var boot = _bootTime();
            entries.RemoveAll(entry => entry is null || boot - entry.BootedAt > ClockTolerance);
            return entries;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_entries, PendingRebootJsonContext.Default.ListPendingRebootEntry));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
