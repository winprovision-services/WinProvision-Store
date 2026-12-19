using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;

namespace WinProvision.Platform.CloudBackup;

/// <summary>Tarefa <c>CloudBackup</c> do agendador: faz os backups que o usuário ativou.</summary>
public sealed class CloudBackupRunner(IBackupService service) : IMaintenanceTaskRunner
{
    public MaintenanceTaskKind Kind => MaintenanceTaskKind.CloudBackup;

    public Task<OperationResult> RunAsync(bool background, CancellationToken cancellationToken = default) =>
        service.RunAutomaticAsync(cancellationToken);
}
