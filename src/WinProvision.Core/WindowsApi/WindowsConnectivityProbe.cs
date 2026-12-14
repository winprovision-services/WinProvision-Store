using Windows.Win32;
using WinProvision.Contracts.Operations;

namespace WinProvision.Core.WindowsApi;

/// <summary>
/// Verificação leve e sem rede: consulta o estado de conexão do sistema (<c>InternetGetConnectedState</c>, CsWin32).
/// Não faz requisições HTTP; serve como pré-checagem barata antes de bootstrap ou download.
/// </summary>
public sealed class WindowsConnectivityProbe : IConnectivityProbe
{
    public bool IsOnline() => PInvoke.InternetGetConnectedState(out _);

    public Task<OperationResult> EnsureOnlineAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        OperationResult result = IsOnline()
            ? OperationResult.Ok("Conectividade disponível.")
            : new OperationResult(OperationStatus.Failed, OperationErrorCode.NetworkUnavailable,
                "Sem conexão de rede detectada pelo sistema.");

        return Task.FromResult(result);
    }
}
