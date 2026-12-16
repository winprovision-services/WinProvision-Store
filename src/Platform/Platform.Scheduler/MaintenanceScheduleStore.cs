using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;

namespace WinProvision.Platform.Scheduler;

/// <summary>Estado persistido de uma tarefa de manutenção: se está habilitada e o intervalo em horas.</summary>
public sealed record MaintenanceTaskEntry(
    MaintenanceTaskKind Kind,
    bool Enabled,
    int IntervalHours,
    ScheduleFrequency Frequency = ScheduleFrequency.Interval,
    int StartMinutes = ScheduleSpec.DefaultStartMinutes,
    int Days = ScheduleSpec.AllDays,
    int GraceMinutes = ScheduleSpec.UnlimitedGrace,
    int IntervalMinutes = 0)
{
    /// <summary>Sem <see cref="IntervalMinutes"/>, vale o intervalo em horas.</summary>
    public ScheduleSpec Spec => new(Frequency, IntervalMinutes > 0 ? IntervalMinutes : IntervalHours * 60, StartMinutes, Days, GraceMinutes);

    /// <summary>Tarefa nunca configurada, com a repetição padrão de cada tipo.</summary>
    public static MaintenanceTaskEntry Default(MaintenanceTaskKind kind) =>
        new(kind, false, MaintenanceTaskNames.DefaultIntervalHours(kind), kind switch
        {
            MaintenanceTaskKind.AutoUpdatePackages => ScheduleFrequency.AfterEveryUpdateCheck,
            MaintenanceTaskKind.LocalBackup or MaintenanceTaskKind.CloudBackup => ScheduleFrequency.AtAppStart,
            _ => ScheduleFrequency.Interval,
        });
}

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
            entries.Select(e => new ScheduleEntryDto(MaintenanceTaskNames.Name(e.Kind), e.Enabled, e.IntervalHours,
                (int)e.Frequency, e.StartMinutes, e.Days, e.GraceMinutes, e.IntervalMinutes)).ToList());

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

    /// <summary>Histórico de execuções, em arquivo próprio para não disputar a gravação das preferências.</summary>
    private string RunsPath => Path + ".runs";

    /// <summary>Lê o histórico. Arquivo ausente ou ilegível vale como "nunca executou".</summary>
    public async Task<IReadOnlyDictionary<MaintenanceTaskKind, TaskRunHistory>> LoadRunsAsync(CancellationToken cancellationToken = default)
    {
        var runs = new Dictionary<MaintenanceTaskKind, TaskRunHistory>();
        try
        {
            if (!File.Exists(RunsPath))
                return runs;

            var text = await File.ReadAllTextAsync(RunsPath, cancellationToken).ConfigureAwait(false);
            var document = JsonSerializer.Deserialize(text, SchedulerJsonContext.Default.RunDocument);
            foreach (var item in document?.Runs ?? [])
            {
                if (MaintenanceTaskNames.TryParse(item.Task, out var kind))
                    runs[kind] = new TaskRunHistory(item.LastRun, item.LastFailure);
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            runs.Clear();
        }

        return runs;
    }

    /// <summary>Registra uma execução. O histórico é informativo: falha ao gravar não afeta a tarefa.</summary>
    public async Task RecordRunAsync(MaintenanceTaskKind kind, DateTimeOffset when, bool succeeded, CancellationToken cancellationToken = default)
    {
        var runs = new Dictionary<MaintenanceTaskKind, TaskRunHistory>(await LoadRunsAsync(cancellationToken).ConfigureAwait(false))
        {
            [kind] = new TaskRunHistory(when, succeeded ? null : when),
        };
        var document = new RunDocument(runs
            .Select(r => new RunEntryDto(MaintenanceTaskNames.Name(r.Key), r.Value.LastRun, r.Value.LastFailure)).ToList());
        try
        {
            var directory = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var temporary = RunsPath + ".tmp";
            await File.WriteAllTextAsync(temporary,
                JsonSerializer.Serialize(document, SchedulerJsonContext.Default.RunDocument), cancellationToken).ConfigureAwait(false);
            File.Move(temporary, RunsPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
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
                merged.Add(new MaintenanceTaskEntry(kind, item.Enabled, hours,
                    Enum.IsDefined((ScheduleFrequency)item.Frequency) ? (ScheduleFrequency)item.Frequency : ScheduleFrequency.Interval,
                    item.StartMinutes is >= 0 and < 1440 ? item.StartMinutes : ScheduleSpec.DefaultStartMinutes,
                    item.Days & ScheduleSpec.AllDays,
                    item.GraceMinutes < 0 ? ScheduleSpec.UnlimitedGrace : item.GraceMinutes,
                    item.IntervalMinutes is >= ScheduleSpec.MinimumIntervalMinutes and <= ScheduleSpec.MaximumIntervalMinutes ? item.IntervalMinutes : 0));
            }
            else
            {
                merged.Add(MaintenanceTaskEntry.Default(kind));
            }
        }

        return merged;
    }

    private static List<MaintenanceTaskEntry> Defaults() =>
        MaintenanceTaskNames.All
            .Select(MaintenanceTaskEntry.Default)
            .ToList();
}

/// <summary>Documento de <c>schedule.json</c>. Tipos públicos e source-generated: sem reflexão (NativeAOT).</summary>
public sealed record ScheduleDocument(int SchemaVersion, List<ScheduleEntryDto> Tasks);

/// <summary>Uma entrada do documento. <c>Task</c> guarda o nome canônico da tarefa.</summary>
public sealed record ScheduleEntryDto(
    string Task,
    bool Enabled,
    int IntervalHours,
    int Frequency = 0,
    int StartMinutes = ScheduleSpec.DefaultStartMinutes,
    int Days = ScheduleSpec.AllDays,
    int GraceMinutes = ScheduleSpec.UnlimitedGrace,
    int IntervalMinutes = 0);

public sealed record RunDocument(List<RunEntryDto> Runs);

public sealed record RunEntryDto(string Task, DateTimeOffset? LastRun, DateTimeOffset? LastFailure);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(ScheduleDocument))]
[JsonSerializable(typeof(RunDocument))]
public sealed partial class SchedulerJsonContext : JsonSerializerContext
{
}
