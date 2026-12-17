// Persistência portada de UniGetUI.PackageEngine.Operations.History.OperationHistoryStore — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-38).
using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;

namespace WinProvision.Orchestration;

/// <summary>Registro de uma mutação executada pelo orquestrador, com o suficiente para repeti-la ou revertê-la.</summary>
public sealed record OperationHistoryEntry(
    DateTimeOffset Timestamp,
    string Action,
    string ProviderId,
    string PackageId,
    OperationStatus Status,
    OperationErrorCode ErrorCode,
    string? Message)
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "";

    public string? Source { get; set; }

    public string VersionBefore { get; set; } = "";

    public string VersionAfter { get; set; } = "";

    public int? ExitCode { get; set; }

    public string[] Output { get; set; } = [];

    public string? RequestedVersion { get; set; }

    public PackageScope Scope { get; set; }

    public bool Silent { get; set; } = true;

    public string? CustomArguments { get; set; }

    public bool Force { get; set; }
}

[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(List<OperationHistoryEntry>))]
internal sealed partial class OperationHistoryJsonContext : JsonSerializerContext;

/// <summary>
/// Histórico com capacidade fixa (FIFO). Com um arquivo informado, sobrevive ao reinício do aplicativo; falhas de
/// leitura ou gravação nunca interrompem uma operação.
/// </summary>
public sealed class OperationHistory
{
    private readonly int _capacity;
    private readonly TimeProvider _clock;
    private readonly string? _filePath;
    private readonly Lock _gate = new();
    private readonly List<OperationHistoryEntry> _entries = [];

    public OperationHistory(int capacity = 1000, TimeProvider? clock = null, string? filePath = null)
    {
        if (capacity < 1)
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "A capacidade deve ser maior que zero.");

        _capacity = capacity;
        _clock = clock ?? TimeProvider.System;
        _filePath = filePath;
        Load();
    }

    /// <summary>Disparado após qualquer alteração; pode vir de qualquer thread.</summary>
    public event Action? Changed;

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

        Add(new OperationHistoryEntry(
            _clock.GetUtcNow(), action, identity.ProviderId, identity.PackageId,
            result.Status, result.ErrorCode, result.Message)
        {
            Source = identity.Source,
            ExitCode = result.NativeExitCode,
        });
    }

    /// <summary>Registro mais recente gravado para uma operação terminada.</summary>
    public OperationHistoryEntry? Find(OperationRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        lock (_gate)
        {
            return _entries.Where(entry => entry.Action == run.Action
                && entry.ProviderId == run.Identity.ProviderId && entry.PackageId == run.Identity.PackageId)
                .MaxBy(entry => entry.Timestamp);
        }
    }

    internal void Add(OperationRun run)
    {
        var result = run.Result!;
        Add(new OperationHistoryEntry(
            _clock.GetUtcNow(), run.Action, run.Identity.ProviderId, run.Identity.PackageId,
            result.Status, result.ErrorCode, result.Message)
        {
            Name = run.Description.Name,
            Source = run.Identity.Source,
            VersionBefore = run.Description.VersionBefore ?? "",
            VersionAfter = run.Description.VersionAfter ?? "",
            ExitCode = result.NativeExitCode,
            Output = [.. run.Output],
            RequestedVersion = run.Install?.Version,
            Scope = run.Install?.Scope ?? run.Uninstall?.Scope ?? PackageScope.Default,
            Silent = run.Install?.Silent ?? run.Uninstall?.Silent ?? true,
            CustomArguments = run.Install?.CustomArguments,
            Force = run.Install?.Force ?? false,
        });
    }

    private void Add(OperationHistoryEntry entry) => Mutate(() =>
    {
        _entries.Add(entry);
        if (_entries.Count > _capacity)
            _entries.RemoveRange(0, _entries.Count - _capacity);
    });

    public void Remove(string id) => Mutate(() => _entries.RemoveAll(entry => entry.Id == id));

    public void Clear() => Mutate(_entries.Clear);

    /// <summary>Cópia das entradas, da mais antiga para a mais recente.</summary>
    public IReadOnlyList<OperationHistoryEntry> Snapshot()
    {
        lock (_gate)
        {
            return _entries.ToArray();
        }
    }

    private void Mutate(Action change)
    {
        lock (_gate)
        {
            change();
            Save();
        }

        Changed?.Invoke();
    }

    private void Load()
    {
        if (_filePath is null || !File.Exists(_filePath))
            return;

        try
        {
            using var stream = File.OpenRead(_filePath);
            var loaded = JsonSerializer.Deserialize(stream, OperationHistoryJsonContext.Default.ListOperationHistoryEntry);
            if (loaded is not null)
                _entries.AddRange(loaded.TakeLast(_capacity));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Arquivo ilegível: começa vazio.
        }
    }

    private void Save()
    {
        if (_filePath is null)
            return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_filePath))!);
            var temporary = _filePath + ".tmp";
            using (var stream = File.Create(temporary))
                JsonSerializer.Serialize(stream, _entries, OperationHistoryJsonContext.Default.ListOperationHistoryEntry);
            File.Move(temporary, _filePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sem disco ou sem permissão: o histórico continua em memória.
        }
    }
}
