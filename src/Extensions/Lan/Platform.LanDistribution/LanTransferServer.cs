using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Tools;

namespace WinProvision.Platform.LanDistribution;

/// <summary>
/// Servidor LocalSend v2 (HTTP em LAN). Recebe arquivos em streaming com token por arquivo, PIN opcional,
/// conferência de SHA-256 quando o remetente o informa e nomes validados. Também serve o modo Seed (download de instaladores em cache).
/// </summary>
public sealed class LanTransferServer : IAsyncDisposable
{
    private const int MaxConcurrentConnections = 32;
    private const int MaxActiveSessions = 8;
    private static readonly TimeSpan SessionTtl = TimeSpan.FromHours(1);

    private readonly LanServerOptions _options;
    private readonly LanPeerRegistry? _peers;
    private readonly SemaphoreSlim _slots = new(MaxConcurrentConnections);
    private readonly Lock _sync = new();
    private readonly Dictionary<string, UploadSession> _sessions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LanSeedFile> _seeds = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _lifetime = new();
    private TcpListener? _listener;
    private Task? _acceptLoop;
    private int _awaitingApproval;

    public LanTransferServer(LanServerOptions options, LanPeerRegistry? peers = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Pin is not null && (options.Pin.Length < 4 || options.Pin.Length > 16))
            throw new ArgumentException("o PIN deve ter entre 4 e 16 caracteres.", nameof(options));

        Directory.CreateDirectory(options.ReceiveDirectory);
        _options = options;
        _peers = peers;
    }

    /// <summary>Porta efetivamente aberta (útil quando <see cref="LanServerOptions.Port"/> é 0 em testes).</summary>
    public int Port { get; private set; }

    public LanDeviceInfo Info => _options.Identity.ToInfo(Port, _options.AllowSeed);

    public OperationResult<int> Start()
    {
        if (_listener is not null)
            return OperationResults.Ok(Port, "servidor LAN já iniciado.");

        try
        {
            var listener = new TcpListener(_options.BindAddress, _options.Port);
            listener.Start();
            _listener = listener;
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _acceptLoop = AcceptLoopAsync(_lifetime.Token);
            return OperationResults.Ok(Port, "servidor LAN iniciado.");
        }
        catch (SocketException ex)
        {
            return OperationResults.Fail<int>(OperationErrorCode.NetworkUnavailable, $"não foi possível abrir a porta TCP: {ex.SocketErrorCode}.");
        }
    }

    /// <summary>Registra um arquivo do cache para ser servido no modo Seed. Calcula o SHA-256 uma única vez.</summary>
    public Task<OperationResult<LanSeedFile>> RegisterSeedAsync(string fileId, string fullPath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(fileId) || fileId.Length > 128)
            return Task.FromResult(OperationResults.Fail<LanSeedFile>(OperationErrorCode.InvalidArgument, "identificador de seed inválido."));

        return RegisterSeedCoreAsync(fileId, fullPath, ct);
    }

    /// <summary>
    /// Registra um arquivo endereçado pelo conteúdo: o identificador é o próprio SHA-256. É o que o cache LAN do
    /// download consulta (<c>fileId</c> = hash esperado). O hash é calculado uma única vez.
    /// </summary>
    public Task<OperationResult<LanSeedFile>> RegisterContentSeedAsync(string fullPath, CancellationToken ct = default) =>
        RegisterSeedCoreAsync(null, fullPath, ct);

    private async Task<OperationResult<LanSeedFile>> RegisterSeedCoreAsync(string? fileId, string fullPath, CancellationToken ct)
    {
        if (!_options.AllowSeed)
            return OperationResults.Fail<LanSeedFile>(OperationErrorCode.NotSupported, "modo Seed desabilitado nas opções.");

        var full = Path.GetFullPath(fullPath);
        if (!File.Exists(full))
            return OperationResults.Fail<LanSeedFile>(OperationErrorCode.PackageNotFound, "arquivo de seed inexistente.");

        var name = Path.GetFileName(full);
        if (!LanProtocol.IsSafeFileName(name))
            return OperationResults.Fail<LanSeedFile>(OperationErrorCode.InvalidArgument, "nome de arquivo de seed inválido.");

        var sha256 = await FileHashing.Sha256FileAsync(full, ct).ConfigureAwait(false);
        var id = fileId ?? sha256;
        var seed = new LanSeedFile(id, name, full, new FileInfo(full).Length, sha256);
        lock (_sync)
        {
            _seeds[id] = seed;
        }

        return OperationResults.Ok(seed, "arquivo registrado para seed.");
    }

    /// <summary>Lista os seeds registrados. Não expõe caminhos locais, apenas identificador, nome, tamanho e SHA-256.</summary>
    private Task HandleSeedsAsync(LanHttpRequest request, Stream stream, CancellationToken ct)
    {
        RequireMethod(request, "GET");
        if (!_options.AllowSeed)
            throw new LanHttpException(403, "modo Seed desabilitado neste dispositivo");
        RequirePin(request);

        LanSeedCatalogEntry[] catalog;
        lock (_sync)
        {
            catalog = _seeds.Values
                .Select(seed => new LanSeedCatalogEntry(seed.FileId, seed.FileName, seed.Size, seed.Sha256))
                .OrderBy(entry => entry.FileName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        return LanHttpResponse.WriteJsonAsync(stream, 200, catalog, LanJsonContext.Default.LanSeedCatalogEntryArray, ct);
    }

    public async ValueTask DisposeAsync()
    {
        _lifetime.Cancel();
        _listener?.Stop();
        if (_acceptLoop is not null)
        {
            try
            {
                await _acceptLoop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        lock (_sync)
        {
            foreach (var session in _sessions.Values)
                session.Cancellation.Cancel();
            _sessions.Clear();
        }

        _lifetime.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener!.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                continue;
            }

            _ = ServeAsync(client, ct);
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                await _slots.WaitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                await using var stream = await OpenStreamAsync(client, ct).ConfigureAwait(false);
                if (stream is null)
                    return;
                var remote = (client.Client.RemoteEndPoint as IPEndPoint)?.Address;
                LanHttpRequest? request = null;
                try
                {
                    request = await LanHttpRequest.ReadAsync(stream, remote, ct).ConfigureAwait(false);
                    await RouteAsync(request, stream, ct).ConfigureAwait(false);
                }
                catch (LanHttpException ex)
                {
                    if (request is not null)
                        await TryDrainAsync(request.Body, ct).ConfigureAwait(false);
                    await TryWriteAsync(stream, ex.StatusCode, ex.Message, ct).ConfigureAwait(false);
                }
                catch (EndOfStreamException)
                {
                    await TryWriteAsync(stream, 400, "corpo incompleto", ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Sessão cancelada pelo peer ou desligamento do servidor: nada a responder.
                }
                catch (IOException)
                {
                }
                catch (SocketException)
                {
                }
                catch (Exception)
                {
                    await TryWriteAsync(stream, 500, "erro interno no servidor LAN", ct).ConfigureAwait(false);
                }

                if (stream is SslStream secure)
                    await TryShutdownAsync(secure).ConfigureAwait(false);
            }
            finally
            {
                _slots.Release();
            }
        }
    }

    /// <summary>
    /// HTTP e HTTPS na mesma porta: o primeiro byte de um handshake TLS é <c>0x16</c>. Devolve <c>null</c> quando a
    /// conexão cai ou o handshake falha.
    /// </summary>
    private async Task<Stream?> OpenStreamAsync(TcpClient client, CancellationToken ct)
    {
        var network = client.GetStream();
        if (_options.Identity.Certificate is not { } certificate)
            return network;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        SslStream? secure = null;
        try
        {
            var first = new byte[1];
            if (await client.Client.ReceiveAsync(first, SocketFlags.Peek, timeout.Token).ConfigureAwait(false) == 0)
                return null;
            if (first[0] != 0x16)
                return network;

            secure = new SslStream(network);
            await secure.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, timeout.Token).ConfigureAwait(false);
            return secure;
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or System.Security.Authentication.AuthenticationException)
        {
            if (secure is not null)
                await secure.DisposeAsync().ConfigureAwait(false);
            return null;
        }
    }

    private static async Task TryShutdownAsync(SslStream stream)
    {
        try
        {
            await stream.ShutdownAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or InvalidOperationException)
        {
        }
    }

    private Task RouteAsync(LanHttpRequest request, Stream stream, CancellationToken ct) => request.Path switch
    {
        LanProtocol.InfoPath => HandleInfoAsync(request, stream, ct),
        LanProtocol.RegisterPath => HandleRegisterAsync(request, stream, ct),
        LanProtocol.PrepareUploadPath => HandlePrepareUploadAsync(request, stream, ct),
        LanProtocol.UploadPath => HandleUploadAsync(request, stream, ct),
        LanProtocol.CancelPath => HandleCancelAsync(request, stream, ct),
        LanProtocol.DownloadPath => HandleDownloadAsync(request, stream, ct),
        LanProtocol.SeedsPath => HandleSeedsAsync(request, stream, ct),
        _ => throw new LanHttpException(404, "rota desconhecida"),
    };

    private Task HandleInfoAsync(LanHttpRequest request, Stream stream, CancellationToken ct)
    {
        RequireMethod(request, "GET");
        return LanHttpResponse.WriteJsonAsync(stream, 200, Info, LanJsonContext.Default.LanDeviceInfo, ct);
    }

    private async Task HandleRegisterAsync(LanHttpRequest request, Stream stream, CancellationToken ct)
    {
        RequireMethod(request, "POST");
        var peer = await ReadJsonAsync(request, LanJsonContext.Default.LanDeviceInfo, ct).ConfigureAwait(false);
        var validation = LanProtocol.ValidatePeer(peer);
        if (!validation.IsSuccess)
            throw new LanHttpException(400, validation.Message ?? "dispositivo inválido");

        if (request.RemoteAddress is not null && peer.Fingerprint != _options.Identity.Fingerprint)
            _peers?.Upsert(peer, request.RemoteAddress, DateTimeOffset.UtcNow);

        await LanHttpResponse.WriteJsonAsync(stream, 200, Info, LanJsonContext.Default.LanDeviceInfo, ct).ConfigureAwait(false);
    }

    private async Task HandlePrepareUploadAsync(LanHttpRequest request, Stream stream, CancellationToken ct)
    {
        RequireMethod(request, "POST");
        if (!_options.AcceptUploads)
            throw new LanHttpException(403, "recebimento desabilitado neste dispositivo");
        RequirePin(request);

        var body = await ReadJsonAsync(request, LanJsonContext.Default.LanPrepareUploadRequest, ct).ConfigureAwait(false);
        if (body.Files is null || body.Files.Count == 0 || body.Files.Count > LanProtocol.MaxFilesPerSession)
            throw new LanHttpException(400, "lista de arquivos inválida");

        var pending = new Dictionary<string, PendingFile>(StringComparer.Ordinal);
        foreach (var (id, entry) in body.Files)
        {
            if (entry is null || string.IsNullOrWhiteSpace(id) || id.Length > 128)
                throw new LanHttpException(400, "identificador de arquivo inválido");
            if (!LanProtocol.IsSafeFileName(entry.FileName))
                throw new LanHttpException(400, "nome de arquivo inválido");
            if (entry.Size < 0 || entry.Size > _options.MaxFileBytes)
                throw new LanHttpException(413, "arquivo acima do limite permitido");
            // Opcional no protocolo (o LocalSend de celular não envia); quando vem, precisa ser válido e é conferido.
            var sha256 = string.IsNullOrEmpty(entry.Sha256) ? null : entry.Sha256;
            if (sha256 is not null && !FileHashing.IsSha256Hex(sha256))
                throw new LanHttpException(400, "SHA-256 inválido");

            pending[id] = new PendingFile(entry.FileName, entry.Size, sha256?.ToLowerInvariant(), NewToken());
        }

        // Quem envia fica conhecido, para o caminho de volta funcionar mesmo que não responda à busca.
        if (request.RemoteAddress is not null && LanProtocol.ValidatePeer(body.Info).IsSuccess
            && body.Info!.Fingerprint != _options.Identity.Fingerprint)
            _peers?.Upsert(body.Info, request.RemoteAddress, DateTimeOffset.UtcNow);

        if (_options.Approve is { } approve)
            await RequireApprovalAsync(approve, body.Info, request.RemoteAddress, pending.Values, ct).ConfigureAwait(false);

        var session = new UploadSession(NewToken(), pending, DateTimeOffset.UtcNow);
        lock (_sync)
        {
            PruneSessionsLocked(DateTimeOffset.UtcNow);
            if (_sessions.Count >= MaxActiveSessions)
                throw new LanHttpException(429, "muitas sessões de recebimento ativas");
            _sessions[session.Id] = session;
        }

        var response = new LanPrepareUploadResponse(
            session.Id,
            pending.ToDictionary(pair => pair.Key, pair => pair.Value.Token, StringComparer.Ordinal));
        await LanHttpResponse.WriteJsonAsync(stream, 200, response, LanJsonContext.Default.LanPrepareUploadResponse, ct).ConfigureAwait(false);
    }

    /// <summary>Uma pergunta por vez: outro pedido durante a espera recebe 409, como no LocalSend.</summary>
    private async Task RequireApprovalAsync(
        Func<LanIncomingRequest, CancellationToken, Task<bool>> approve,
        LanDeviceInfo? sender,
        IPAddress? address,
        IEnumerable<PendingFile> files,
        CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _awaitingApproval, 1) != 0)
            throw new LanHttpException(409, "outro pedido aguarda resposta");

        try
        {
            var source = address?.ToString() ?? "?";
            var alias = sender?.Alias is { Length: > 0 and <= 64 } name ? name : source;
            var request = new LanIncomingRequest(alias, source, files.Select(f => new LanIncomingFile(f.FileName, f.Size)).ToList());

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(_options.ApprovalTimeout);
            bool accepted;
            try
            {
                accepted = await approve(request, timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                accepted = false;
            }

            if (!accepted)
                throw new LanHttpException(403, "recebimento recusado");
        }
        finally
        {
            Volatile.Write(ref _awaitingApproval, 0);
        }
    }

    private async Task HandleUploadAsync(LanHttpRequest request, Stream stream, CancellationToken ct)
    {
        RequireMethod(request, "POST");
        var sessionId = RequireQuery(request, "sessionId");
        var fileId = RequireQuery(request, "fileId");
        var token = RequireQuery(request, "token");

        UploadSession session;
        PendingFile file;
        lock (_sync)
        {
            if (!_sessions.TryGetValue(sessionId, out var found))
                throw new LanHttpException(403, "sessão inválida ou cancelada");
            if (!found.Files.TryGetValue(fileId, out var candidate) || !TokenMatches(candidate.Token, token))
                throw new LanHttpException(403, "token de arquivo inválido");
            if (candidate.State != FileState.Pending)
                throw new LanHttpException(409, "arquivo já recebido ou em transferência");
            if (request.ContentLength < 0 && !request.Body.IsChunked)
                throw new LanHttpException(411, "Content-Length obrigatório");
            if (!request.Body.IsChunked && request.ContentLength != candidate.Size)
                throw new LanHttpException(400, "Content-Length diverge do tamanho anunciado");

            candidate.State = FileState.InProgress;
            session = found;
            file = candidate;
        }

        var completed = false;
        var partPath = LanFileStore.CreatePartPath(_options.ReceiveDirectory);
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, session.Cancellation.Token);
            var actualSha256 = await LanFileStore.CopyWithHashAsync(request.Body.ReadAsync, partPath, file.Size, linked.Token).ConfigureAwait(false);
            // Em chunked o tamanho só se confirma no fim: nada pode sobrar além do anunciado.
            if (await request.Body.ReadAsync(new byte[1], linked.Token).ConfigureAwait(false) != 0)
                throw new LanHttpException(400, "corpo maior que o anunciado");
            if (file.Sha256 is not null && !string.Equals(actualSha256, file.Sha256, StringComparison.Ordinal))
                throw new LanHttpException(422, "SHA-256 divergente: arquivo rejeitado");

            LanFileStore.MoveToUniqueTarget(partPath, _options.ReceiveDirectory, file.FileName);
            completed = true;

            lock (_sync)
            {
                file.State = FileState.Received;
                if (session.Files.Values.All(f => f.State == FileState.Received))
                    _sessions.Remove(sessionId);
            }

            await LanHttpResponse.WriteTextAsync(stream, 200, "ok", ct).ConfigureAwait(false);
        }
        catch (EndOfStreamException)
        {
            throw new LanHttpException(400, "corpo incompleto");
        }
        finally
        {
            if (!completed)
            {
                lock (_sync)
                {
                    if (file.State == FileState.InProgress)
                        file.State = FileState.Pending;
                }
                LanFileStore.DeleteQuiet(partPath);
            }
        }
    }

    private Task HandleCancelAsync(LanHttpRequest request, Stream stream, CancellationToken ct)
    {
        RequireMethod(request, "POST");
        var sessionId = RequireQuery(request, "sessionId");

        UploadSession? removed = null;
        lock (_sync)
        {
            _sessions.Remove(sessionId, out removed);
        }

        removed?.Cancellation.Cancel(); // interrompe uploads em andamento; o parcial é apagado pelo próprio upload
        return LanHttpResponse.WriteTextAsync(stream, 200, "cancelado", ct);
    }

    private async Task HandleDownloadAsync(LanHttpRequest request, Stream stream, CancellationToken ct)
    {
        RequireMethod(request, "GET");
        if (!_options.AllowSeed)
            throw new LanHttpException(403, "modo Seed desabilitado neste dispositivo");
        RequirePin(request);

        var fileId = RequireQuery(request, "fileId");
        LanSeedFile? seed;
        lock (_sync)
        {
            _seeds.TryGetValue(fileId, out seed);
        }

        if (seed is null || !File.Exists(seed.FullPath))
            throw new LanHttpException(404, "arquivo não disponível para seed");
        if (new FileInfo(seed.FullPath).Length != seed.Size)
            throw new LanHttpException(409, "arquivo semeado foi alterado; registre-o novamente");

        await LanHttpResponse.WriteHeadAsync(stream, 200, "application/octet-stream", seed.Size, ct).ConfigureAwait(false);
        await using var file = new FileStream(seed.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read, LanFileStore.BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await file.CopyToAsync(stream, LanFileStore.BufferSize, ct).ConfigureAwait(false);
    }

    private void PruneSessionsLocked(DateTimeOffset now)
    {
        foreach (var expired in _sessions.Where(pair => now - pair.Value.CreatedUtc > SessionTtl).Select(pair => pair.Key).ToList())
        {
            _sessions[expired].Cancellation.Cancel();
            _sessions.Remove(expired);
        }
    }

    private void RequirePin(LanHttpRequest request)
    {
        if (_options.Pin is null)
            return;
        if (!request.Query.TryGetValue("pin", out var pin) || !TokenMatches(_options.Pin, pin))
            throw new LanHttpException(401, "PIN inválido ou ausente");
    }

    private static void RequireMethod(LanHttpRequest request, string method)
    {
        if (!string.Equals(request.Method, method, StringComparison.Ordinal))
            throw new LanHttpException(405, $"use {method} nesta rota");
    }

    private static string RequireQuery(LanHttpRequest request, string key)
    {
        if (!request.Query.TryGetValue(key, out var value) || string.IsNullOrEmpty(value))
            throw new LanHttpException(400, $"parâmetro '{key}' obrigatório");
        return value;
    }

    private static async Task<T> ReadJsonAsync<T>(LanHttpRequest request, JsonTypeInfo<T> typeInfo, CancellationToken ct)
        where T : class
    {
        var bytes = await request.Body.ReadAllAsync(LanProtocol.MaxControlBodyBytes, ct).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize(bytes, typeInfo) ?? throw new LanHttpException(400, "corpo vazio");
        }
        catch (JsonException)
        {
            throw new LanHttpException(400, "JSON inválido");
        }
    }

    private static bool TokenMatches(string expected, string actual) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));

    private static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    private static async Task TryDrainAsync(LanBodyReader body, CancellationToken ct)
    {
        try
        {
            await body.DiscardAsync(LanProtocol.MaxControlBodyBytes, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is LanHttpException or IOException or SocketException or OperationCanceledException)
        {
        }
    }

    private static async Task TryWriteAsync(Stream stream, int status, string text, CancellationToken ct)
    {
        try
        {
            await LanHttpResponse.WriteTextAsync(stream, status, text, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
        }
    }

    private enum FileState
    {
        Pending,
        InProgress,
        Received,
    }

    private sealed class PendingFile(string fileName, long size, string? sha256, string token)
    {
        public string FileName { get; } = fileName;

        public long Size { get; } = size;

        public string? Sha256 { get; } = sha256;

        public string Token { get; } = token;

        public FileState State { get; set; } = FileState.Pending;
    }

    private sealed class UploadSession(string id, Dictionary<string, PendingFile> files, DateTimeOffset createdUtc)
    {
        public string Id { get; } = id;

        public Dictionary<string, PendingFile> Files { get; } = files;

        public DateTimeOffset CreatedUtc { get; } = createdUtc;

        public CancellationTokenSource Cancellation { get; } = new();
    }
}
