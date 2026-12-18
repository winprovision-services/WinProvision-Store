using WinProvision.Contracts.Notifications;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;
using WinProvision.Orchestration;

namespace WinProvision.Platform.AutoUpdate;

/// <summary>Tarefa <c>CheckUpdates</c>: consulta atualizações e avisa quantas há. Não instala nada.</summary>
public sealed class UpdateCheckRunner(MultiProviderOrchestrator packages, INotificationService? notifications = null) : IMaintenanceTaskRunner
{
    public const string NotificationTag = "autoupdate.check";

    public MaintenanceTaskKind Kind => MaintenanceTaskKind.CheckUpdates;

    public async Task<OperationResult> RunAsync(bool background, CancellationToken cancellationToken = default)
    {
        var upgrades = await packages.GetUpgradesAsync(includeUnknown: true, cancellationToken: cancellationToken).ConfigureAwait(false);
        var count = upgrades.Items.Count;
        if (notifications is not null && count > 0)
        {
            await notifications.NotifyAsync(new AppNotification(
                "Atualizações disponíveis",
                $"{count} pacote(s) com atualização.",
                NotificationSeverity.Info,
                NotificationTag,
                Category: NotificationCategory.Updates), cancellationToken).ConfigureAwait(false);
        }

        return OperationResult.Ok($"{count} atualização(ões), {upgrades.Failures.Count} provedor(es) indisponível(is).");
    }
}
