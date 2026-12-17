using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;

namespace WinProvision.Platform.Scheduler;

/// <summary>
/// Implementação de <see cref="ISchedulerService"/>. Ordem de gravação: primeiro o Task Scheduler, depois o arquivo
/// de estado. Assim, uma falha no sistema não deixa a preferência dizendo "habilitado" sem tarefa registrada.
/// </summary>
public sealed class SchedulerService(
    MaintenanceScheduleStore store,
    WindowsTaskRegistrar registrar,
    BackgroundEfficiencyGuard guard,
    TimeProvider? clock = null,
    IEnumerable<IMaintenanceTaskRunner>? runners = null) : ISchedulerService
{
    private static readonly TimeSpan TaskTimeout = TimeSpan.FromMinutes(30);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Dictionary<MaintenanceTaskKind, IMaintenanceTaskRunner> _runners =
        (runners ?? []).ToDictionary(runner => runner.Kind);

    public async Task<OperationResult<IReadOnlyList<ScheduledTaskInfo>>> ListAsync(bool inspectTaskScheduler, CancellationToken cancellationToken = default)
    {
        var loaded = await store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is null)
            return OperationResults.Fail<IReadOnlyList<ScheduledTaskInfo>>(loaded.ErrorCode, loaded.Message ?? "agendamento indisponível.");

        var runs = await store.LoadRunsAsync(cancellationToken).ConfigureAwait(false);
        var tasks = new List<ScheduledTaskInfo>();
        foreach (var entry in loaded.Value)
        {
            bool? registered = null;
            if (inspectTaskScheduler)
                registered = await SafeExistsAsync(entry.Kind, cancellationToken).ConfigureAwait(false);

            tasks.Add(new ScheduledTaskInfo(entry.Kind, entry.Enabled, entry.IntervalHours, registered,
                entry.Spec, runs.GetValueOrDefault(entry.Kind)));
        }

        return OperationResults.Ok<IReadOnlyList<ScheduledTaskInfo>>(tasks);
    }

    public async Task<OperationResult> EnableAsync(MaintenanceTaskKind kind, int intervalHours, string executablePath, CancellationToken cancellationToken = default)
    {
        var loaded = await store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is null)
            return OperationResult.Fail(loaded.ErrorCode, loaded.Message ?? "agendamento indisponível.");

        if (!MaintenanceScheduleStore.IsValidInterval(intervalHours))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "o intervalo deve ficar entre 1 e 720 horas.");

        var current = loaded.Value.First(e => e.Kind == kind).Spec;
        return await ApplyAsync(kind, current with { Frequency = ScheduleFrequency.Interval, IntervalMinutes = intervalHours * 60 },
            executablePath, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult> ApplyAsync(MaintenanceTaskKind kind, ScheduleSpec schedule, string executablePath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        if (schedule.IntervalMinutes is < ScheduleSpec.MinimumIntervalMinutes or > ScheduleSpec.MaximumIntervalMinutes)
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "o intervalo deve ficar entre 10 minutos e 720 horas.");

        var loaded = await store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is null)
            return OperationResult.Fail(loaded.ErrorCode, loaded.Message ?? "agendamento indisponível.");

        // Semanal sem dias ou disparo por evento: nada a registrar, só retirar o que houver.
        var registered = schedule.NeverRuns || schedule.IsEventBased
            ? await RemoveIfPresentAsync(kind, cancellationToken).ConfigureAwait(false)
            : await registrar.RegisterAsync(ScheduledTaskDefinition.Build(kind, schedule, executablePath, _clock.GetLocalNow()),
                kind, cancellationToken).ConfigureAwait(false);
        if (!registered.IsSuccess)
            return registered;

        var updated = Replace(loaded.Value, kind, entry => entry with
        {
            Enabled = true,
            IntervalHours = Math.Max(1, schedule.IntervalMinutes / 60),
            IntervalMinutes = schedule.IntervalMinutes,
            Frequency = schedule.Frequency,
            StartMinutes = schedule.StartMinutes,
            Days = schedule.Days,
            GraceMinutes = schedule.GraceMinutes,
        });
        return await store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult> DisableAsync(MaintenanceTaskKind kind, CancellationToken cancellationToken = default)
    {
        var loaded = await store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is null)
            return OperationResult.Fail(loaded.ErrorCode, loaded.Message ?? "agendamento indisponível.");

        // Remove do sistema apenas se existir: desabilitar uma tarefa nunca registrada não é erro.
        var removed = await RemoveIfPresentAsync(kind, cancellationToken).ConfigureAwait(false);
        if (!removed.IsSuccess)
            return removed;

        var updated = Replace(loaded.Value, kind, entry => entry with { Enabled = false });
        return await store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult> RunAsync(MaintenanceTaskKind kind, bool background, CancellationToken cancellationToken = default)
    {
        if (background)
        {
            var decision = guard.Evaluate(kind);
            if (decision.Decision == BackgroundRunDecision.DeferredOnBattery)
                return OperationResult.Ok($"{MaintenanceTaskNames.Name(kind)} adiado: máquina na bateria.");
        }

        var entries = await store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (background && entries.Value?.FirstOrDefault(e => e.Kind == kind) is { Enabled: true } entry
            && entry.Spec.IsOutsideGrace(_clock.GetLocalNow().DateTime))
        {
            return OperationResult.Ok($"{MaintenanceTaskNames.Name(kind)} pulado: horário perdido além da tolerância.");
        }

        // Executores são injetados pela raiz de composição (BLOCO-24 e BLOCO-25). Sem executor registrado, a tarefa não roda.
        if (_runners.TryGetValue(kind, out var runner))
        {
            // Como no UniGetUI: uma tarefa travada é interrompida após 30 minutos e conta como falha.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TaskTimeout);
            OperationResult result;
            try
            {
                result = await runner.RunAsync(background, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                result = OperationResult.Fail(OperationErrorCode.Unknown,
                    $"{MaintenanceTaskNames.Name(kind)} não terminou em {TaskTimeout.TotalMinutes:0} minutos e foi interrompida.");
            }

            await store.RecordRunAsync(kind, _clock.GetLocalNow(), result.IsSuccess, cancellationToken).ConfigureAwait(false);

            // "Após cada verificação": a instalação segue a verificação que deu certo.
            if (kind == MaintenanceTaskKind.CheckUpdates && result.IsSuccess
                && entries.Value?.Any(e => e is { Kind: MaintenanceTaskKind.AutoUpdatePackages, Enabled: true, Frequency: ScheduleFrequency.AfterEveryUpdateCheck }) == true)
            {
                await RunAsync(MaintenanceTaskKind.AutoUpdatePackages, background, cancellationToken).ConfigureAwait(false);
            }

            return result;
        }

        return OperationResult.Fail(OperationErrorCode.NotSupported,
            $"o executor de '{MaintenanceTaskNames.Name(kind)}' ainda não está disponível; será integrado nos BLOCO-24 e BLOCO-25.");
    }

    private async Task<OperationResult> RemoveIfPresentAsync(MaintenanceTaskKind kind, CancellationToken cancellationToken) =>
        await registrar.ExistsAsync(kind, cancellationToken).ConfigureAwait(false)
            ? await registrar.RemoveAsync(kind, cancellationToken).ConfigureAwait(false)
            : OperationResult.Ok();

    private async Task<bool?> SafeExistsAsync(MaintenanceTaskKind kind, CancellationToken cancellationToken)
    {
        try
        {
            return await registrar.ExistsAsync(kind, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Sem acesso ao Task Scheduler a consulta fica "desconhecida" em vez de derrubar a listagem.
            return null;
        }
    }

    private static List<MaintenanceTaskEntry> Replace(IReadOnlyList<MaintenanceTaskEntry> entries, MaintenanceTaskKind kind,
        Func<MaintenanceTaskEntry, MaintenanceTaskEntry> change) =>
        entries.Select(e => e.Kind == kind ? change(e) : e).ToList();
}
