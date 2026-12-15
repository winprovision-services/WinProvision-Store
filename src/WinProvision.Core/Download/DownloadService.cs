using System.Buffers;
using System.Net;
using System.Security.Cryptography;
using WinProvision.Contracts.Download;
using WinProvision.Contracts.Lan;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;
using WinProvision.Core.Tools;

namespace WinProvision.Core.Download;

/// <summary>
/// Shared download service. Files below 5 MB (or of unknown size when aria2c is unavailable) are streamed in-process
/// over HTTPS; larger payloads are delegated to the verified <c>aria2c</c> tool, out-of-process. Every download is
/// written to <c>&lt;destination&gt;.partial</c>, verified against the mandatory SHA-256, then atomically moved into place.
/// </summary>
public sealed class DownloadService : IDownloadService, IDisposable
{
    public const long Aria2ThresholdBytes = 5L * 1024 * 1024;
    public const string Aria2ToolName = "aria2";

    private const int BufferSize = 81920;
    private const long ProgressStepBytes = 1024 * 1024;
    private static readonly TimeSpan Aria2Timeout = TimeSpan.FromHours(2);

    private readonly HttpClient _http;
    private readonly ToolRegistry _tools;
    private readonly IProcessRunner _processRunner;
    private readonly ILanPeerCache? _lanCache;

    /// <param name="tools">Registry used to locate and verify aria2c.</param>
    /// <param name="processRunner">Out-of-process runner (streaming, timeout, kill-tree).</param>
    /// <param name="handler">Optional HTTP handler; defaults to a SocketsHttpHandler (tests may inject a stub).</param>
    /// <param name="lanCache">Optional LAN cache (BLOCO-27), consulted first only when the expected size is known. Any miss falls back to the internet.</param>
    public DownloadService(ToolRegistry tools, IProcessRunner processRunner, HttpMessageHandler? handler = null, ILanPeerCache? lanCache = null)
    {
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _lanCache = lanCache;
        _http = new HttpClient(handler ?? new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            MaxConnectionsPerServer = 8
        })
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
    }

    public async Task<OperationResult> DownloadAsync(
        DownloadRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!request.Source.IsAbsoluteUri || request.Source.Scheme != Uri.UriSchemeHttps)
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "Apenas URLs HTTPS são aceitas.");

        if (!FileHashing.IsSha256Hex(request.ExpectedSha256))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "ExpectedSha256 é obrigatório (64 caracteres hexadecimais).");

        if (string.IsNullOrWhiteSpace(request.DestinationPath))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "DestinationPath é obrigatório.");

        var destination = Path.GetFullPath(request.DestinationPath);
        var partial = destination + ".partial";
        var expectedHash = request.ExpectedSha256.ToLowerInvariant();
        var completed = false;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            TryDelete(partial);

            var (result, streamedHash) = await FetchToPartialAsync(request, partial, progress, cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess)
                return result;

            if (request.ExpectedSizeBytes is { } expectedSize && new FileInfo(partial).Length != expectedSize)
                return OperationResult.Fail(OperationErrorCode.HashMismatch, "Tamanho do arquivo baixado diverge do esperado.");

            var actualHash = streamedHash ?? await FileHashing.Sha256FileAsync(partial, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                return OperationResult.Fail(OperationErrorCode.HashMismatch, $"SHA-256 divergente. Esperado {expectedHash}, obtido {actualHash}.");

            File.Move(partial, destination, overwrite: true);
            completed = true;
            progress?.Report(new OperationProgress("download", 100, "Concluído"));
            return OperationResult.Ok(destination);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return OperationResult.CancelledResult();
        }
        catch (IOException ex)
        {
            return OperationResult.Fail(OperationErrorCode.Unknown, $"Falha de E/S durante o download: {ex.Message}");
        }
        finally
        {
            if (!completed)
                TryDelete(partial);

            TryDelete(partial + ".aria2");
        }
    }

    public void Dispose() => _http.Dispose();

    private async Task<(OperationResult Result, string? StreamedSha256)> FetchToPartialAsync(
        DownloadRequest request,
        string partialPath,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (await TryLanCacheAsync(request, partialPath, progress, cancellationToken).ConfigureAwait(false) is { } lanHash)
            return (OperationResult.Ok(partialPath), lanHash);

        var useAria2 = request.ExpectedSizeBytes is null || request.ExpectedSizeBytes >= Aria2ThresholdBytes;
        if (useAria2)
        {
            var aria2 = await _tools.ResolveAsync(Aria2ToolName, cancellationToken).ConfigureAwait(false);

            // A tampered or badly declared aria2c is an integrity failure, not a reason to fall back silently.
            if (!aria2.IsSuccess && aria2.ErrorCode is OperationErrorCode.HashMismatch or OperationErrorCode.InvalidArgument)
                return (OperationResult.Fail(aria2.ErrorCode, aria2.Message ?? "aria2c inválido."), null);

            if (aria2.IsSuccess && aria2.Value is { } location)
            {
                var run = await RunAria2Async(location.ExecutablePath, request, partialPath, progress, cancellationToken).ConfigureAwait(false);
                return (run, null);
            }
        }

        return await DownloadOverHttpAsync(request, partialPath, progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Tenta o cache LAN. Devolve o SHA-256 do arquivo somente quando ele confere com o esperado; em qualquer outro
    /// caso remove o parcial e devolve <c>null</c>, para que o download siga pela internet (fallback).
    /// </summary>
    private async Task<string?> TryLanCacheAsync(
        DownloadRequest request,
        string partialPath,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (_lanCache is null || request.ExpectedSizeBytes is not { } size)
            return null;

        var query = new LanPayloadQuery(request.ExpectedSha256.ToLowerInvariant(), Path.GetFileName(request.DestinationPath), size);
        var lan = await _lanCache.TryFetchAsync(query, partialPath, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        if (lan.IsSuccess && lan.Value is { } written && string.Equals(Path.GetFullPath(written), Path.GetFullPath(partialPath), StringComparison.OrdinalIgnoreCase)
            && File.Exists(partialPath) && new FileInfo(partialPath).Length == size)
        {
            var hash = await FileHashing.Sha256FileAsync(partialPath, cancellationToken).ConfigureAwait(false);
            if (string.Equals(hash, query.Sha256, StringComparison.Ordinal))
            {
                progress?.Report(new OperationProgress("download", 100, "Obtido da LAN (SHA-256 conferido)"));
                return hash;
            }
        }

        TryDelete(partialPath);
        return null;
    }

    private async Task<OperationResult> RunAria2Async(
        string aria2Executable,
        DownloadRequest request,
        string partialPath,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(partialPath)!;
        var arguments = new List<string>
        {
            $"--dir={directory}",
            $"--out={Path.GetFileName(partialPath)}",
            "--allow-overwrite=true",
            "--auto-file-renaming=false",
            "--file-allocation=none",
            "--split=8",
            "--max-connection-per-server=8",
            "--min-split-size=1M",
            "--max-tries=5",
            "--retry-wait=2",
            "--check-certificate=true",
            "--console-log-level=warn",
            "--summary-interval=0",
            request.Source.AbsoluteUri
        };

        progress?.Report(new OperationProgress("download", null, "Baixando via aria2c"));

        var run = await _processRunner.RunAsync(
            new ProcessRunOptions(aria2Executable, arguments, Timeout: Aria2Timeout),
            cancellationToken).ConfigureAwait(false);

        if (run.TimedOut)
            return OperationResult.Fail(OperationErrorCode.Timeout, "aria2c excedeu o tempo limite.");

        if (run.ExitCode != 0)
            return OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, $"aria2c terminou com código {run.ExitCode}.", run.ExitCode);

        return File.Exists(partialPath)
            ? OperationResult.Ok()
            : OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, "aria2c não produziu o arquivo esperado.");
    }

    private async Task<(OperationResult Result, string? StreamedSha256)> DownloadOverHttpAsync(
        DownloadRequest request,
        string partialPath,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _http.GetAsync(request.Source, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return (OperationResult.Fail(OperationErrorCode.NetworkUnavailable, $"HTTP {(int)response.StatusCode} ao baixar o arquivo."), null);

            var total = response.Content.Headers.ContentLength ?? request.ExpectedSizeBytes;

            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var target = new FileStream(
                partialPath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);

            using var incremental = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
            try
            {
                long written = 0;
                long nextReport = ProgressStepBytes;
                while (true)
                {
                    var read = await source.ReadAsync(buffer.AsMemory(0, BufferSize), cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                        break;

                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    incremental.AppendData(buffer, 0, read);
                    written += read;

                    if (written >= nextReport)
                    {
                        progress?.Report(new OperationProgress("download", total is > 0 ? written * 100.0 / total.Value : null, null, written, total));
                        nextReport = written + ProgressStepBytes;
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            await target.FlushAsync(cancellationToken).ConfigureAwait(false);
            return (OperationResult.Ok(), Convert.ToHexString(incremental.GetHashAndReset()).ToLowerInvariant());
        }
        catch (HttpRequestException ex)
        {
            return (OperationResult.Fail(OperationErrorCode.NetworkUnavailable, $"Falha de rede: {ex.Message}"), null);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
            // Best effort: a locked partial file will be replaced on the next attempt.
        }
        catch (UnauthorizedAccessException)
        {
            // Best effort cleanup.
        }
    }
}
