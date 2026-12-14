using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Download;

/// <summary>
/// A download with mandatory integrity verification. <paramref name="ExpectedSha256"/> is required for any file that will be executed.
/// </summary>
public sealed record DownloadRequest(
    Uri Source,
    string DestinationPath,
    string ExpectedSha256,
    long? ExpectedSizeBytes = null);

/// <summary>
/// Shared download service (implemented in WinProvision.Core in BLOCO-02). Providers request downloads through this interface only.
/// </summary>
public interface IDownloadService
{
    Task<OperationResult> DownloadAsync(
        DownloadRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
