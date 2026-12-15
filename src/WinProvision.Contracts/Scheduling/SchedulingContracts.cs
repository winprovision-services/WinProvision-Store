using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Scheduling;

/// <summary>Tarefas de manutenção que o WinProvision agenda no Agendador de Tarefas do Windows (BLOCO-23).</summary>
public enum MaintenanceTaskKind
{
    CheckUpdates = 0,
    AutoUpdatePackages = 1,
    SelfUpdate = 2,
    CloudBackup = 3,
    CleanupCache = 4
}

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
    bool? RegisteredInOs);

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
