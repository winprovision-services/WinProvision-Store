using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;

namespace WinProvision.Platform.CloudBackup;

/// <summary>Tarefa <c>LocalBackup</c> do agendador: grava a lista de pacotes na pasta de backup local.</summary>
public sealed class LocalBackupRunner(ICloudBackupService service) : IMaintenanceTaskRunner
{
    public MaintenanceTaskKind Kind => MaintenanceTaskKind.LocalBackup;

    public async Task<OperationResult> RunAsync(bool background, CancellationToken cancellationToken = default)
    {
        var result = await service.LocalBackupAsync(cancellationToken).ConfigureAwait(false);
        return result.IsSuccess
            ? OperationResult.Ok(result.Message)
            : OperationResult.Fail(result.ErrorCode, result.Message ?? "falha no backup local.");
    }
}
