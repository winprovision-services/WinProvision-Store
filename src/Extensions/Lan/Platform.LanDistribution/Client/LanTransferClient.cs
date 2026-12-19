using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Tools;

namespace WinProvision.Platform.LanDistribution;

/// <summary>
/// Cliente LocalSend v2: consulta peers, envia arquivos em streaming, lista e baixa do modo Seed.
/// Cada transferência é conferida por SHA-256; falhas no meio da sessão cancelam-na no peer.
/// </summary>
public sealed class LanTransferClient(HttpClient http)
{
    private const int MaxControlResponseBytes = 64 * 1024;

    /// <summary>
    /// Cliente HTTP exclusivo da LAN. Peers HTTPS usam certificado próprio: só é aceito aquele cujo SHA-256 é o
    /// fingerprint que um peer conhecido anunciou. O LocalSend criptografado exige também o certificado de quem
    /// conecta (<paramref name="clientCertificate"/>).
    /// </summary>
    public static HttpClient CreateHttpClient(LanPeerRegistry registry, X509Certificate2? clientCertificate = null)
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) => certificate is not null
                && IsAnnouncedCertificate(registry, certificate.GetCertHashString(HashAlgorithmName.SHA256)),
        };
        if (clientCertificate is not null)
            handler.ClientCertificates.Add(clientCertificate);
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    internal static bool IsAnnouncedCertificate(LanPeerRegistry registry, string certificateSha256) =>
        registry.Snapshot(DateTimeOffset.UtcNow).Any(peer => peer.Info.Protocol == LanProtocol.SecureScheme
            && string.Equals(peer.Info.Fingerprint, certificateSha256, StringComparison.OrdinalIgnoreCase));

    public Task<OperationResult<LanDeviceInfo>> GetInfoAsync(Uri peer, CancellationToken ct) =>
        ExchangeJsonAsync(HttpMethod.Get, BuildUri(peer, LanProtocol.InfoPath), null, ct);

    /// <summary>Registro HTTP explícito, usado quando o multicast UDP está bloqueado na rede.</summary>
    public Task<OperationResult<LanDeviceInfo>> RegisterAsync(Uri peer, LanDeviceInfo self, CancellationToken ct) =>
        ExchangeJsonAsync(HttpMethod.Post, BuildUri(peer, LanProtocol.RegisterPath), SerializeInfo(self), ct);

    /// <summary>
    /// Envia arquivos em uma única sessão: <c>prepare-upload</c> com manifesto (inclui SHA-256) e depois um
    /// <c>upload</c> em streaming por arquivo. Qualquer falha cancela a sessão no peer.
    /// </summary>
    public async Task<OperationResult<LanSendResult>> SendFilesAsync(
        Uri peer,
        LanDeviceInfo sender,
        IReadOnlyList<string> filePaths,
        string? pin,
        IProgress<OperationProgress>? progress,
        CancellationToken ct)
    {
        if (filePaths.Count == 0 || filePaths.Count > LanProtocol.MaxFilesPerSession)
            return OperationResults.Fail<LanSendResult>(OperationErrorCode.InvalidArgument, "informe de 1 a 256 arquivos.");

        var manifest = new Dictionary<string, LanFileManifestEntry>(StringComparer.Ordinal);
        var sources = new List<(string Id, string Path)>();
        foreach (var path in filePaths)
        {
            if (!File.Exists(path))
                return OperationResults.Fail<LanSendResult>(OperationErrorCode.PackageNotFound, "arquivo de origem inexistente.");

            var name = Path.GetFileName(path);
            if (!LanProtocol.IsSafeFileName(name))
                return OperationResults.Fail<LanSendResult>(OperationErrorCode.InvalidArgument, "nome de arquivo inválido para transferência.");

            var id = Guid.NewGuid().ToString("N");
            var sha256 = await FileHashing.Sha256FileAsync(path, ct).ConfigureAwait(false);
            manifest[id] = new LanFileManifestEntry(id, name, new FileInfo(path).Length, "application/octet-stream", sha256);
            sources.Add((id, path));
        }

        var prepareBody = JsonSerializer.SerializeToUtf8Bytes(
            new LanPrepareUploadRequest(sender, manifest),
            LanJsonContext.Default.LanPrepareUploadRequest);
        var prepare = await SendControlAsync(HttpMethod.Post, BuildUri(peer, LanProtocol.PrepareUploadPath, ("pin", pin)), JsonContent(prepareBody), ct).ConfigureAwait(false);
        if (!prepare.IsSuccess)
            return OperationResults.Fail<LanSendResult>(prepare.ErrorCode, prepare.Message ?? "falha ao preparar a transferência.");

        // 204 (corpo vazio): o destino não precisa de nenhum arquivo.
        if (prepare.Value!.Length == 0)
            return OperationResults.Ok(new LanSendResult(string.Empty, 0), "o destino não pediu nenhum arquivo.");

        LanPrepareUploadResponse? session;
        try
        {
            session = JsonSerializer.Deserialize(prepare.Value, LanJsonContext.Default.LanPrepareUploadResponse);
        }
        catch (JsonException)
        {
            session = null;
        }

        if (session?.SessionId is null || session.Files is null)
            return OperationResults.Fail<LanSendResult>(OperationErrorCode.ProviderUnavailable, "resposta de prepare-upload incompleta.");

        // O destino pode aceitar só parte dos arquivos: envia os que receberam token.
        var offered = sources.Count;
        sources.RemoveAll(source => !session.Files.ContainsKey(source.Id));
        if (sources.Count == 0)
            return OperationResults.Fail<LanSendResult>(OperationErrorCode.ProviderUnavailable, "peer não aceitou nenhum arquivo.");

        var sent = 0;
        var counter = new LanProgress(progress, "upload", sources.Sum(source => manifest[source.Id].Size));
        try
        {
            foreach (var (id, path) in sources)
            {
                var entry = manifest[id];
                await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, LanFileStore.BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
                var content = new StreamContent(new LanProgressStream(file, counter), LanFileStore.BufferSize);
                content.Headers.ContentLength = entry.Size;

                var uploadUri = BuildUri(peer, LanProtocol.UploadPath,
                    ("sessionId", session.SessionId), ("fileId", id), ("token", session.Files[id]));
                var upload = await SendControlAsync(HttpMethod.Post, uploadUri, content, ct).ConfigureAwait(false);
                if (!upload.IsSuccess)
                {
                    await CancelQuietlyAsync(peer, session.SessionId).ConfigureAwait(false);
                    return OperationResults.Fail<LanSendResult>(upload.ErrorCode, upload.Message ?? "falha no envio do arquivo.");
                }

                sent++;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await CancelQuietlyAsync(peer, session.SessionId).ConfigureAwait(false);
            return OperationResults.Fail<LanSendResult>(OperationErrorCode.Cancelled, "transferência cancelada pelo usuário.");
        }
        catch (IOException)
        {
            await CancelQuietlyAsync(peer, session.SessionId).ConfigureAwait(false);
            return OperationResults.Fail<LanSendResult>(OperationErrorCode.Unknown, "falha ao ler o arquivo de origem durante o envio.");
        }

        return OperationResults.Ok(
            new LanSendResult(session.SessionId, sent),
            sent == offered
                ? $"{sent} arquivo(s) enviado(s) e verificado(s)."
                : $"{sent} de {offered} arquivo(s) enviado(s); o destino recusou os demais.");
    }

    /// <summary>Cancela uma sessão de envio no peer. Idempotente: sessão inexistente também é sucesso.</summary>
    public async Task<OperationResult> CancelAsync(Uri peer, string sessionId, CancellationToken ct)
    {
        var result = await SendControlAsync(HttpMethod.Post, BuildUri(peer, LanProtocol.CancelPath, ("sessionId", sessionId)), null, ct).ConfigureAwait(false);
        return result.IsSuccess
            ? OperationResult.Ok("sessão cancelada.")
            : OperationResult.Fail(result.ErrorCode, result.Message ?? "falha ao cancelar a sessão.");
    }

    /// <summary>Lista os arquivos que o peer disponibiliza em modo Seed. Entradas malformadas são descartadas.</summary>
    public async Task<OperationResult<IReadOnlyList<LanSeedCatalogEntry>>> ListSeedsAsync(Uri peer, string? pin, CancellationToken ct)
    {
        var response = await SendControlAsync(HttpMethod.Get, BuildUri(peer, LanProtocol.SeedsPath, ("pin", pin)), null, ct).ConfigureAwait(false);
        if (!response.IsSuccess)
            return OperationResults.Fail<IReadOnlyList<LanSeedCatalogEntry>>(response.ErrorCode, response.Message ?? "falha ao listar seeds.");

        try
        {
            var entries = JsonSerializer.Deserialize(response.Value!, LanJsonContext.Default.LanSeedCatalogEntryArray) ?? [];
            var valid = entries
                .Where(entry => LanProtocol.IsSafeFileName(entry.FileName) && FileHashing.IsSha256Hex(entry.Sha256) && entry.Size >= 0)
                .ToList();
            return OperationResults.Ok<IReadOnlyList<LanSeedCatalogEntry>>(valid);
        }
        catch (JsonException)
        {
            return OperationResults.Fail<IReadOnlyList<LanSeedCatalogEntry>>(OperationErrorCode.ProviderUnavailable, "catálogo LAN não é JSON válido.");
        }
    }

    /// <summary>
    /// Baixa um arquivo semeado para <paramref name="destinationDirectory"/>. O arquivo só recebe o nome final se o
    /// tamanho e o SHA-256 baterem com <paramref name="expected"/>.
    /// </summary>
    public async Task<OperationResult<string>> DownloadSeedAsync(
        Uri peer,
        LanSeedDescriptor expected,
        string destinationDirectory,
        string? pin,
        IProgress<OperationProgress>? progress,
        CancellationToken ct)
    {
        if (!LanProtocol.IsSafeFileName(expected.FileName))
            return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "nome de arquivo inválido para download.");
        if (!FileHashing.IsSha256Hex(expected.Sha256) || expected.Size < 0)
            return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "SHA-256 ou tamanho esperado inválido.");

        Directory.CreateDirectory(destinationDirectory);
        var partPath = LanFileStore.CreatePartPath(destinationDirectory);
        var fetched = await FetchSeedToPartAsync(peer, expected, partPath, pin, progress, ct).ConfigureAwait(false);
        if (!fetched.IsSuccess)
        {
            LanFileStore.DeleteQuiet(partPath);
            return OperationResults.Fail<string>(fetched.ErrorCode, fetched.Message ?? "falha no download LAN.");
        }

        var finalPath = LanFileStore.MoveToUniqueTarget(partPath, destinationDirectory, expected.FileName);
        return OperationResults.Ok(finalPath, "download verificado por SHA-256.");
    }

    /// <summary>
    /// Baixa um semeado para o caminho exato <paramref name="targetPath"/>, que não pode existir. Usado pelo cache LAN
    /// do download, que já controla o nome do arquivo parcial. Em falha o alvo é removido.
    /// </summary>
    public async Task<OperationResult> DownloadSeedToFileAsync(
        Uri peer,
        LanSeedDescriptor expected,
        string targetPath,
        string? pin,
        CancellationToken ct)
    {
        if (!LanProtocol.IsSafeFileName(expected.FileName))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "nome de arquivo inválido para download.");
        if (!FileHashing.IsSha256Hex(expected.Sha256) || expected.Size < 0)
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "SHA-256 ou tamanho esperado inválido.");
        if (File.Exists(targetPath))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "o arquivo de destino já existe.");

        var parent = Path.GetDirectoryName(Path.GetFullPath(targetPath));
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);

        var fetched = await FetchSeedToPartAsync(peer, expected, targetPath, pin, progress: null, ct).ConfigureAwait(false);
        if (!fetched.IsSuccess)
            LanFileStore.DeleteQuiet(targetPath);
        return fetched;
    }

    private async Task<OperationResult<LanDeviceInfo>> ExchangeJsonAsync(HttpMethod method, Uri uri, HttpContent? content, CancellationToken ct)
    {
        var response = await SendControlAsync(method, uri, content, ct).ConfigureAwait(false);
        if (!response.IsSuccess)
            return OperationResults.Fail<LanDeviceInfo>(response.ErrorCode, response.Message ?? "falha na comunicação LAN.");

        try
        {
            var info = JsonSerializer.Deserialize(response.Value!, LanJsonContext.Default.LanDeviceInfo);
            // As respostas de info e register do LocalSend não trazem porta nem protocolo: valem os da própria conexão.
            if (info is not null)
                info = info with { Port = info.Port == 0 ? uri.Port : info.Port, Protocol = info.Protocol ?? uri.Scheme };
            var validation = LanProtocol.ValidatePeer(info);
            return validation.IsSuccess
                ? OperationResults.Ok(info!)
                : OperationResults.Fail<LanDeviceInfo>(validation.ErrorCode, validation.Message ?? "dispositivo LAN inválido.");
        }
        catch (JsonException)
        {
            return OperationResults.Fail<LanDeviceInfo>(OperationErrorCode.ProviderUnavailable, "resposta LAN não é JSON válido.");
        }
    }

    /// <summary>Transfere o seed para <paramref name="partPath"/> (que deve ser novo) e confere tamanho e SHA-256.</summary>
    private async Task<OperationResult> FetchSeedToPartAsync(
        Uri peer,
        LanSeedDescriptor expected,
        string partPath,
        string? pin,
        IProgress<OperationProgress>? progress,
        CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, BuildUri(peer, LanProtocol.DownloadPath, ("fileId", expected.FileId), ("pin", pin)));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var failure = await ReadBodyAsync(response.Content, ct).ConfigureAwait(false);
                var mapped = MapFailure<bool>(response.StatusCode, failure);
                return OperationResult.Fail(mapped.ErrorCode, mapped.Message ?? "falha no download LAN.");
            }

            await using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            var counter = new LanProgress(progress, "download", expected.Size);
            var sha256 = await LanFileStore.CopyWithHashAsync(
                async (buffer, token) =>
                {
                    var read = await body.ReadAsync(buffer, token).ConfigureAwait(false);
                    counter.Add(read);
                    return read;
                },
                partPath,
                expected.Size,
                ct).ConfigureAwait(false);
            return string.Equals(sha256, expected.Sha256, StringComparison.Ordinal)
                ? OperationResult.Ok("download verificado por SHA-256.")
                : OperationResult.Fail(OperationErrorCode.HashMismatch, "SHA-256 do download não confere com o esperado.");
        }
        catch (EndOfStreamException)
        {
            return OperationResult.Fail(OperationErrorCode.NetworkUnavailable, "download interrompido antes do fim.");
        }
        catch (HttpRequestException)
        {
            return OperationResult.Fail(OperationErrorCode.NetworkUnavailable, "peer inacessível para download.");
        }
        catch (IOException)
        {
            return OperationResult.Fail(OperationErrorCode.Unknown, "falha de E/S ao gravar o download LAN.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return OperationResult.Fail(OperationErrorCode.Cancelled, "download cancelado.");
        }
    }

    private async Task<OperationResult<byte[]>> SendControlAsync(HttpMethod method, Uri uri, HttpContent? content, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, uri) { Content = content };
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            var body = await ReadBodyAsync(response.Content, ct).ConfigureAwait(false);
            return response.IsSuccessStatusCode
                ? OperationResults.Ok(body)
                : MapFailure<byte[]>(response.StatusCode, body);
        }
        catch (HttpRequestException)
        {
            return OperationResults.Fail<byte[]>(OperationErrorCode.NetworkUnavailable, "peer LAN inacessível.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return OperationResults.Fail<byte[]>(OperationErrorCode.Timeout, "tempo esgotado ao falar com o peer LAN.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return OperationResults.Fail<byte[]>(OperationErrorCode.Cancelled, "operação LAN cancelada.");
        }
    }

    private async Task CancelQuietlyAsync(Uri peer, string sessionId)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await CancelAsync(peer, sessionId, timeout.Token).ConfigureAwait(false);
    }

    private static OperationResult<T> MapFailure<T>(HttpStatusCode status, byte[] body)
    {
        var detail = ErrorDetail(body);
        var (code, message) = (int)status switch
        {
            401 => (OperationErrorCode.InvalidArgument, "peer exige PIN válido."),
            403 => (OperationErrorCode.ProviderUnavailable, "peer recusou a operação."),
            404 => (OperationErrorCode.PackageNotFound, "arquivo não encontrado no peer."),
            409 => (OperationErrorCode.ProviderUnavailable, "peer em conflito: arquivo já transferido ou em uso."),
            422 => (OperationErrorCode.HashMismatch, "SHA-256 divergente no destino."),
            429 => (OperationErrorCode.ProviderUnavailable, "peer ocupado ou tentativas de PIN demais."),
            _ => (OperationErrorCode.Unknown, $"peer respondeu HTTP {(int)status}."),
        };
        return OperationResults.Fail<T>(code, string.IsNullOrWhiteSpace(detail) ? message : $"{message} ({detail})");
    }

    /// <summary>Texto do erro: o campo <c>message</c> do JSON ou o corpo cru, limitado a 200 caracteres.</summary>
    private static string ErrorDetail(byte[] body)
    {
        var text = Encoding.UTF8.GetString(body);
        try
        {
            text = JsonSerializer.Deserialize(body, LanJsonContext.Default.LanErrorResponse)?.Message ?? text;
        }
        catch (JsonException)
        {
        }

        return text.Length > 200 ? text[..200] : text;
    }

    private static async Task<byte[]> ReadBodyAsync(HttpContent content, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (buffer.Length < MaxControlResponseBytes)
        {
            var read = await stream.ReadAsync(chunk, ct).ConfigureAwait(false);
            if (read == 0)
                break;
            buffer.Write(chunk, 0, Math.Min(read, MaxControlResponseBytes - (int)buffer.Length));
        }
        return buffer.ToArray();
    }

    private static ByteArrayContent SerializeInfo(LanDeviceInfo info) =>
        JsonContent(JsonSerializer.SerializeToUtf8Bytes(info, LanJsonContext.Default.LanDeviceInfo));

    private static ByteArrayContent JsonContent(byte[] payload)
    {
        var content = new ByteArrayContent(payload);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    /// <summary>Monta a URL da API com parâmetros codificados; parâmetros nulos ou vazios são omitidos.</summary>
    private static Uri BuildUri(Uri peer, string path, params (string Key, string? Value)[] query)
    {
        var parts = query
            .Where(pair => !string.IsNullOrEmpty(pair.Value))
            .Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value!)}")
            .ToList();
        var target = parts.Count == 0 ? path : $"{path}?{string.Join('&', parts)}";
        return new Uri(peer, target);
    }
}
