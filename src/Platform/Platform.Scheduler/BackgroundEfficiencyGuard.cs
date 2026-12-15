using WinProvision.Contracts.Scheduling;

namespace WinProvision.Platform.Scheduler;

/// <summary>Resultado da guarda: a decisão e se o modo EcoQoS foi aplicado.</summary>
public sealed record BackgroundDecision(BackgroundRunDecision Decision, bool EfficiencyApplied);

/// <summary>
/// Executada antes de toda tarefa em <c>--background</c>. Aplica EcoQoS e prioridade <c>BelowNormal</c> e adia tarefas
/// pesadas quando a máquina está na bateria. Falhas de consulta não bloqueiam a tarefa: viram "desconhecido".
/// </summary>
public sealed class BackgroundEfficiencyGuard(IProcessEfficiencyController efficiency, IPowerStatusProbe power)
{
    public BackgroundDecision Evaluate(MaintenanceTaskKind kind)
    {
        // Falhar em reduzir o custo não impede a tarefa; apenas fica registrado na decisão.
        var efficiencyApplied = efficiency.ApplyBackgroundMode().IsSuccess;

        var source = power.Query();
        var onBattery = source.IsSuccess && source.Value == PowerSource.Battery;

        var decision = onBattery && MaintenanceTaskNames.IsHeavy(kind)
            ? BackgroundRunDecision.DeferredOnBattery
            : BackgroundRunDecision.Allowed;

        return new BackgroundDecision(decision, efficiencyApplied);
    }
}
