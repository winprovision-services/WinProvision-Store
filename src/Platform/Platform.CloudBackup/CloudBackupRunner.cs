using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;

namespace WinProvision.Platform.CloudBackup;

/// <summary>
/// Tarefa <c>CloudBackup</c> do agendador: envia um backup ao Gist quando há login. Sem login, não é erro: a tarefa
/// só informa como configurar.
/// </summary>
public sealed class CloudBackupRunner(ICloudBackupService service) : IMaintenanceTaskRunner
{
    public MaintenanceTaskKind Kind => MaintenanceTaskKind.CloudBackup;

    public async Task<OperationResult> RunAsync(bool background, CancellationToken cancellationToken = default)
    {
        var status = await service.StatusAsync(cancellationToken).ConfigureAwait(false);
        if (!status.IsSuccess || status.Value is null)
            return OperationResult.Fail(status.ErrorCode, status.Message ?? "estado do backup indisponível.");

        if (!status.Value.LoggedIn)
            return OperationResult.Ok("backup em nuvem não configurado: execute 'backup gist login'.");

        var pushed = await service.GistPushAsync(cancellationToken).ConfigureAwait(false);
        return pushed.IsSuccess
            ? OperationResult.Ok(pushed.Message)
            : OperationResult.Fail(pushed.ErrorCode, pushed.Message ?? "falha no backup em nuvem.");
    }
}
