using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Scheduling;

/// <summary>Tarefas de manutenção que o WinProvision agenda no Agendador de Tarefas do Windows (BLOCO-23).</summary>
public enum MaintenanceTaskKind
{
    CheckUpdates = 0,
    AutoUpdatePackages = 1,
    SelfUpdate = 2,
    CloudBackup = 3,
    CleanupCache = 4,
    LocalBackup = 5
}

/// <summary>Como a tarefa se repete no Agendador de Tarefas.</summary>
public enum ScheduleFrequency
{
    Interval = 0,
    Daily = 1,
    Weekly = 2,
    /// <summary>Quando o aplicativo abre. Não há tarefa no Windows: o aplicativo executa.</summary>
    AtAppStart = 3,
    /// <summary>Depois de cada verificação de atualizações. Não há tarefa no Windows.</summary>
    AfterEveryUpdateCheck = 4
}

/// <summary>Horário de uma tarefa.</summary>
/// <param name="Frequency">Quando a tarefa se repete.</param>
/// <param name="IntervalMinutes">Minutos entre execuções (10 a 43200), usado em <see cref="ScheduleFrequency.Interval"/>.</param>
/// <param name="StartMinutes">Minutos desde a meia-noite, usado em diário e semanal.</param>
/// <param name="Days">Máscara de dias (bit = <see cref="DayOfWeek"/>), usada no semanal. Zero nunca executa.</param>
/// <param name="GraceMinutes">Tolerância para horário perdido: <see cref="UnlimitedGrace"/> executa quando puder, 0 pula.</param>
public sealed record ScheduleSpec(
    ScheduleFrequency Frequency = ScheduleFrequency.Interval,
    int IntervalMinutes = 24 * 60,
    int StartMinutes = ScheduleSpec.DefaultStartMinutes,
    int Days = ScheduleSpec.AllDays,
    int GraceMinutes = ScheduleSpec.UnlimitedGrace)
{
    public const int DefaultStartMinutes = 12 * 60;
    public const int AllDays = 0b111_1111;
    public const int UnlimitedGrace = -1;
    public const int MinimumIntervalMinutes = 10;
    public const int MaximumIntervalMinutes = 720 * 60;

    /// <summary>Folga para o Windows disparar a tarefa no horário, mesmo sem tolerância.</summary>
    private const int TriggerSlackMinutes = 5;

    public bool HasDay(DayOfWeek day) => (Days & (1 << (int)day)) != 0;

    /// <summary>Semanal sem nenhum dia marcado.</summary>
    public bool NeverRuns => Frequency == ScheduleFrequency.Weekly && (Days & AllDays) == 0;

    /// <summary>Disparada pelo aplicativo ou por outra tarefa, sem tarefa no Agendador do Windows.</summary>
    public bool IsEventBased => Frequency is ScheduleFrequency.AtAppStart or ScheduleFrequency.AfterEveryUpdateCheck;

    public bool IsTimeBased => Frequency is ScheduleFrequency.Daily or ScheduleFrequency.Weekly;

    /// <summary>Próximo horário previsto. No intervalo, conta a partir da última execução.</summary>
    public DateTime? NextRun(DateTime now, DateTime? lastRun)
    {
        if (NeverRuns || IsEventBased)
            return null;

        if (Frequency == ScheduleFrequency.Interval)
        {
            var next = (lastRun ?? now).AddMinutes(IntervalMinutes);
            return next > now ? next : now;
        }

        for (var offset = 0; offset <= 7; offset++)
        {
            var candidate = now.Date.AddDays(offset).AddMinutes(StartMinutes);
            if (candidate > now && RunsOn(candidate.DayOfWeek))
                return candidate;
        }

        return null;
    }

    /// <summary>Indica se uma execução disparada agora está atrasada além da tolerância escolhida.</summary>
    public bool IsOutsideGrace(DateTime now)
    {
        if (!IsTimeBased || GraceMinutes <= 0 || NeverRuns)
            return false;

        for (var offset = 0; offset <= 7; offset++)
        {
            var candidate = now.Date.AddDays(-offset).AddMinutes(StartMinutes);
            if (candidate <= now && RunsOn(candidate.DayOfWeek))
                return (now - candidate).TotalMinutes > GraceMinutes + TriggerSlackMinutes;
        }

        return false;
    }

    private bool RunsOn(DayOfWeek day) => Frequency == ScheduleFrequency.Daily || HasDay(day);
}

/// <summary>Última execução de uma tarefa e a última falha (nula quando a execução mais recente deu certo).</summary>
public sealed record TaskRunHistory(DateTimeOffset? LastRun, DateTimeOffset? LastFailure);

/// <summary>Fonte de energia atual, segundo <c>GetSystemPowerStatus</c>.</summary>
public enum PowerSource
{
    Unknown = 0,
    Ac = 1,
    Battery = 2
}

/// <summary>Decisão da guarda de segundo plano antes de executar uma tarefa.</summary>
public enum BackgroundRunDecision
{
    Allowed = 0,
    /// <summary>Tarefa pesada adiada porque a máquina está na bateria. Não é erro.</summary>
    DeferredOnBattery = 1
}

/// <summary>Estado de uma tarefa agendada. <c>RegisteredInOs</c> é nulo quando não se consultou o Task Scheduler.</summary>
public sealed record ScheduledTaskInfo(
    MaintenanceTaskKind Kind,
    bool Enabled,
    int IntervalHours,
    bool? RegisteredInOs,
    ScheduleSpec? Schedule = null,
    TaskRunHistory? History = null);

/// <summary>
/// Agendamento de tarefas de manutenção. Registra no Task Scheduler (sem processo residente: 0 MB em idle) e
/// executa a tarefa em modo de segundo plano quando o sistema dispara o <c>winprovision.exe</c>.
/// </summary>
public interface ISchedulerService
{
    /// <summary>Lista as tarefas. Com <paramref name="inspectTaskScheduler"/>, também consulta o Task Scheduler.</summary>
    Task<OperationResult<IReadOnlyList<ScheduledTaskInfo>>> ListAsync(bool inspectTaskScheduler, CancellationToken cancellationToken = default);

    /// <summary>Habilita a tarefa, registra-a no Task Scheduler e só então persiste o estado.</summary>
    Task<OperationResult> EnableAsync(MaintenanceTaskKind kind, int intervalHours, string executablePath, CancellationToken cancellationToken = default);

    /// <summary>Habilita a tarefa com o horário completo. Semanal sem dias fica habilitado, sem tarefa no sistema.</summary>
    Task<OperationResult> ApplyAsync(MaintenanceTaskKind kind, ScheduleSpec schedule, string executablePath, CancellationToken cancellationToken = default);

    /// <summary>Remove a tarefa do Task Scheduler (se existir) e persiste o estado desabilitado.</summary>
    Task<OperationResult> DisableAsync(MaintenanceTaskKind kind, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executa a tarefa. Em modo de segundo plano aplica EcoQoS e a política de energia antes de tudo.
    /// </summary>
    Task<OperationResult> RunAsync(MaintenanceTaskKind kind, bool background, CancellationToken cancellationToken = default);
}

/// <summary>Consulta a fonte de energia. Implementação nativa fica em Core.</summary>
public interface IPowerStatusProbe
{
    OperationResult<PowerSource> Query();
}

/// <summary>
/// Reduz o custo do processo atual em segundo plano: prioridade <c>BelowNormal</c> e EcoQoS
/// (<c>ProcessPowerThrottling</c>). Implementação nativa fica em Core.
/// </summary>
public interface IProcessEfficiencyController
{
    OperationResult ApplyBackgroundMode();
}

/// <summary>
/// Executor de uma tarefa de manutenção. Implementado pelos módulos especialistas (ex.: <c>Platform.AutoUpdate</c>) e
/// injetado no <see cref="ISchedulerService"/> pela raiz de composição. O agendador não conhece os módulos concretos.
/// </summary>
public interface IMaintenanceTaskRunner
{
    MaintenanceTaskKind Kind { get; }

    Task<OperationResult> RunAsync(bool background, CancellationToken cancellationToken = default);
}
