using System.Runtime.InteropServices;
using Windows.Management.Deployment;
using WinProvision.Contracts.Operations;

namespace WinProvision.Providers.MicrosoftStore.Installer;

/// <summary>
/// Removes an MSIX package for the current user through the WinRT <c>PackageManager.RemovePackageAsync</c> API.
/// It runs in process, so it must only be used in an interactive user session (SYSTEM defers Store work to FirstLogon).
/// </summary>
public sealed class WinRtAppxPackageRemover : IAppxPackageRemover
{
    public async Task<OperationResult> RemoveAsync(string packageFullName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageFullName);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var manager = new PackageManager();
            DeploymentResult result = await manager
                .RemovePackageAsync(packageFullName)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);

            // The projection maps the HRESULT to an Exception: null or HResult 0 both mean the removal succeeded.
            int hresult = result.ExtendedErrorCode?.HResult ?? 0;
            if (hresult == 0)
                return OperationResult.Ok($"Pacote removido: {packageFullName}.");

            return OperationResult.Fail(
                OperationErrorCode.ProcessNonZeroExit,
                $"Falha ao remover '{packageFullName}': {result.ErrorText}",
                hresult);
        }
        catch (COMException ex)
        {
            return OperationResult.Fail(OperationErrorCode.ProviderUnavailable, $"O gerenciador de pacotes do Windows falhou: {ex.Message}", ex.HResult);
        }
        catch (UnauthorizedAccessException ex)
        {
            return OperationResult.ElevationRequired($"Sem permissão para remover '{packageFullName}': {ex.Message}");
        }
    }
}
