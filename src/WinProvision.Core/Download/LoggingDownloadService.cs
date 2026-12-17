using WinProvision.Contracts.Download;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Diagnostics;

namespace WinProvision.Core.Download;

/// <summary>Registra cada download (origem sem query string, destino e resultado) no log de downloads.</summary>
public sealed class LoggingDownloadService(IDownloadService inner, AppendLogWriter writer) : IDownloadService
{
    private const string Module = "download";

    public async Task<OperationResult> DownloadAsync(
        DownloadRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A query string pode carregar tokens de acesso: nunca vai para o arquivo.
        var source = request.Source.IsAbsoluteUri ? request.Source.GetLeftPart(UriPartial.Path) : request.Source.OriginalString;
        var task = new ManagerTaskLog(writer, Module, $"Baixando {source} para {request.DestinationPath}");

        var success = false;
        var summary = "Interrompido antes do fim";
        try
        {
            var result = await inner.DownloadAsync(request, progress, cancellationToken).ConfigureAwait(false);
            success = result.IsSuccess;
            summary = success ? "Download concluído" : $"Falha ({result.ErrorCode}): {result.Message}";
            return result;
        }
        finally
        {
            task.Close(success, summary);
        }
    }
}
