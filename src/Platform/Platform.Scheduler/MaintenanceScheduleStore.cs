using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;

namespace WinProvision.Platform.Scheduler;

/// <summary>Estado persistido de uma tarefa de manutenção: se está habilitada e o intervalo em horas.</summary>
public sealed record MaintenanceTaskEntry(MaintenanceTaskKind Kind, bool Enabled, int IntervalHours);

/// <summary>
/// Persiste o agendamento em <c>schedule.json</c> com escrita atômica (arquivo temporário + troca). Não consulta o
/// Task Scheduler: é a fonte de verdade das preferências, e <see cref="SchedulerService"/> sincroniza o sistema.
/// </summary>
public sealed class MaintenanceScheduleStore(string path)
{
    public const int CurrentSchemaVersion = 1;

    public string Path { get; } = path ?? throw new ArgumentNullException(nameof(path));

    /// <summary>Lê o agendamento. Arquivo ausente resulta em todas as tarefas desabilitadas com intervalos padrão.</summary>
    public async Task<OperationResult<IReadOnlyList<MaintenanceTaskEntry>>> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(Path))
            return OperationResults.Ok<IReadOnlyList<MaintenanceTaskEntry>>(Defaults());

        try
        {
            var text = await File.ReadAllTextAsync(Path, cancellationToken).ConfigureAwait(false);
            var document = JsonSerializer.Deserialize(text, SchedulerJsonContext.Default.ScheduleDocument);
            if (document is null)
                return OperationResults.Fail<IReadOnlyList<MaintenanceTaskEntry>>(OperationErrorCode.Unknown, "schedule.json vazio.");

            if (document.SchemaVersion != CurrentSchemaVersion)
                return OperationResults.Fail<IReadOnlyList<MaintenanceTaskEntry>>(OperationErrorCode.InvalidArgument,
                    $"versão de agendamento não suportada: {document.SchemaVersion}.");

            return OperationResults.Ok<IReadOnlyList<MaintenanceTaskEntry>>(Merge(document.Tasks));
        }
        catch (JsonException ex)
        {
            return OperationResults.Fail<IReadOnlyList<MaintenanceTaskEntry>>(OperationErrorCode.Unknown,
                $"schedule.json corrompido: {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResults.Fail<IReadOnlyList<MaintenanceTaskEntry>>(OperationErrorCode.Unknown,
                $"não foi possível ler schedule.json: {ex.Message}");
        }
    }

    /// <summary>Valida e grava todas as tarefas de forma atômica. Nada é gravado quando há erro de validação.</summary>
    public async Task<OperationResult> SaveAsync(IReadOnlyList<MaintenanceTaskEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);
        cancellationToken.ThrowIfCancellationRequested();

        foreach (var entry in entries)
        {
            if (!IsValidInterval(entry.IntervalHours))
                return OperationResult.Fail(OperationErrorCode.InvalidArgument,
                    $"{MaintenanceTaskNames.Name(entry.Kind)}: o intervalo deve ficar entre 1 e 720 horas.");
        }

        var document = new ScheduleDocument(
            CurrentSchemaVersion,
            entries.Select(e => new ScheduleEntryDto(MaintenanceTaskNames.Name(e.Kind), e.Enabled, e.IntervalHours)).ToList());

        try
        {
            var directory = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var temporary = Path + ".tmp";
            var json = JsonSerializer.Serialize(document, SchedulerJsonContext.Default.ScheduleDocument);
            await File.WriteAllTextAsync(temporary, json, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, Path, overwrite: true);
            return OperationResult.Ok();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail(OperationErrorCode.Unknown, $"não foi possível gravar schedule.json: {ex.Message}");
        }
    }

    internal static bool IsValidInterval(int hours) => hours is >= 1 and <= 720;

    /// <summary>Junta o conteúdo lido às tarefas conhecidas: nomes desconhecidos são ignorados e ausentes recebem padrão.</summary>
    private static List<MaintenanceTaskEntry> Merge(IEnumerable<ScheduleEntryDto> stored)
    {
        var byName = new Dictionary<string, ScheduleEntryDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in stored)
        {
            if (MaintenanceTaskNames.TryParse(item.Task, out _))
                byName[item.Task.Trim()] = item;
        }

        var merged = new List<MaintenanceTaskEntry>();
        foreach (var kind in MaintenanceTaskNames.All)
        {
            var name = MaintenanceTaskNames.Name(kind);
            if (byName.TryGetValue(name, out var item))
            {
                var hours = IsValidInterval(item.IntervalHours) ? item.IntervalHours : MaintenanceTaskNames.DefaultIntervalHours(kind);
                merged.Add(new MaintenanceTaskEntry(kind, item.Enabled, hours));
            }
            else
            {
                merged.Add(new MaintenanceTaskEntry(kind, false, MaintenanceTaskNames.DefaultIntervalHours(kind)));
            }
        }

        return merged;
    }

    private static List<MaintenanceTaskEntry> Defaults() =>
        MaintenanceTaskNames.All
            .Select(kind => new MaintenanceTaskEntry(kind, false, MaintenanceTaskNames.DefaultIntervalHours(kind)))
            .ToList();
}

/// <summary>Documento de <c>schedule.json</c>. Tipos públicos e source-generated: sem reflexão (NativeAOT).</summary>
public sealed record ScheduleDocument(int SchemaVersion, List<ScheduleEntryDto> Tasks);

/// <summary>Uma entrada do documento. <c>Task</c> guarda o nome canônico da tarefa.</summary>
public sealed record ScheduleEntryDto(string Task, bool Enabled, int IntervalHours);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(ScheduleDocument))]
public sealed partial class SchedulerJsonContext : JsonSerializerContext
{
}
