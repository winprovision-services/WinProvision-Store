using System.Net;
using System.Net.Sockets;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Tools;

namespace WinProvision.Platform.LanDistribution;

/// <summary>Pedido de <c>lan serve</c>: pasta compartilhada (também recebe uploads), porta e PIN opcional.</summary>
public sealed record LanServeRequest(
    string ShareDirectory,
    int Port,
    string? Pin,
    Func<LanIncomingRequest, CancellationToken, Task<bool>>? Approve = null);

/// <summary>Operações de <c>winprovision lan</c>. A CLI depende só desta interface.</summary>
public interface ILanDistributionService
{
    /// <summary>Nome deste dispositivo nos anúncios e envios.</summary>
    string Alias { get => Environment.MachineName; set { } }

    /// <summary>Escuta anúncios UDP por uma janela curta e devolve os peers conhecidos.</summary>
    Task<OperationResult<IReadOnlyList<LanPeer>>> DiscoverAsync(CancellationToken ct);

    /// <summary>Envia arquivos a um peer (alias descoberto, IP ou URL http).</summary>
    Task<OperationResult<LanSendResult>> SendAsync(string target, IReadOnlyList<string> filePaths, string? pin, IProgress<OperationProgress>? progress, CancellationToken ct);

    /// <summary>Baixa um arquivo semeado por nome ou SHA-256 e verifica antes de publicar.</summary>
    Task<OperationResult<string>> PullAsync(string target, string fileNameOrSha256, string? outDirectory, string? pin, IProgress<OperationProgress>? progress, CancellationToken ct);

    /// <summary>Compartilha uma pasta até <paramref name="ct"/> ser cancelado. <paramref name="status"/> recebe mensagens de progresso.</summary>
    Task<OperationResult<int>> ServeAsync(LanServeRequest request, Action<string> status, CancellationToken ct);
}

/// <summary>
/// Fachada de <c>winprovision lan</c> sobre <see cref="LanTransferServer"/>, <see cref="LanPeerDiscovery"/> e
/// <see cref="LanTransferClient"/>. <paramref name="workRoot"/> recebe as pastas padrão (<c>share</c> e <c>received</c>).
/// </summary>
public sealed class LanDistributionService(
    LanNodeIdentity identity,
    LanPeerRegistry registry,
    LanTransferClient client,
    string workRoot) : ILanDistributionService
{
    /// <summary>Janela de escuta UDP usada por <c>lan peers</c> e pela resolução de alias.</summary>
    public static TimeSpan DiscoveryWindow { get; } = TimeSpan.FromSeconds(3);

    /// <summary>Porta do servidor ativo; a busca anuncia ela para que o registro dos peers chegue.</summary>
    private int? _servingPort;

    /// <summary>Vazio volta ao nome do computador; o limite de 64 é o do protocolo. Vale a partir do próximo anúncio.</summary>
    public string Alias
    {
        get => identity.Alias;
        set
        {
            var alias = string.IsNullOrWhiteSpace(value) ? Environment.MachineName : value.Trim();
            identity = identity with { Alias = alias.Length > 64 ? alias[..64] : alias };
        }
    }

    public async Task<OperationResult<IReadOnlyList<LanPeer>>> DiscoverAsync(CancellationToken ct)
    {
        // O LocalSend responde à busca por HTTP: sem servidor ativo, abre uma porta temporária só para os registros.
        await using var replies = _servingPort is null
            ? new LanTransferServer(new LanServerOptions
            {
                Identity = identity,
                ReceiveDirectory = Path.Combine(workRoot, "received"),
                Port = 0,
                AcceptUploads = false,
            }, registry)
            : null;
        var port = _servingPort ?? (replies!.Start().IsSuccess ? replies.Port : LanProtocol.DefaultPort);
        var discovery = new LanPeerDiscovery(identity, registry, port, TimeSpan.FromSeconds(1), udpPort: LanProtocol.DefaultPort);
        using var window = CancellationTokenSource.CreateLinkedTokenSource(ct);
        window.CancelAfter(DiscoveryWindow);
        try
        {
            await discovery.RunAsync(window.Token).ConfigureAwait(false);
        }
        catch (SocketException)
        {
            return OperationResults.Fail<IReadOnlyList<LanPeer>>(
                OperationErrorCode.NetworkUnavailable,
                "descoberta LAN indisponível (porta UDP 53317 ocupada ou bloqueada). Use --to/--from com IP.");
        }

        ct.ThrowIfCancellationRequested();
        return OperationResults.Ok<IReadOnlyList<LanPeer>>(registry.Snapshot(DateTimeOffset.UtcNow));
    }

    public async Task<OperationResult<LanSendResult>> SendAsync(string target, IReadOnlyList<string> filePaths, string? pin, IProgress<OperationProgress>? progress, CancellationToken ct)
    {
        var peer = await ResolvePeerAsync(target, ct).ConfigureAwait(false);
        if (!peer.IsSuccess || peer.Value is null)
            return OperationResults.Fail<LanSendResult>(peer.ErrorCode, peer.Message ?? "peer não encontrado.");

        return await client.SendFilesAsync(peer.Value, identity.ToInfo(LanProtocol.DefaultPort, download: false), filePaths, pin, progress, ct).ConfigureAwait(false);
    }

    public async Task<OperationResult<string>> PullAsync(string target, string fileNameOrSha256, string? outDirectory, string? pin, IProgress<OperationProgress>? progress, CancellationToken ct)
    {
        var peer = await ResolvePeerAsync(target, ct).ConfigureAwait(false);
        if (!peer.IsSuccess || peer.Value is null)
            return OperationResults.Fail<string>(peer.ErrorCode, peer.Message ?? "peer não encontrado.");

        var catalog = await client.ListSeedsAsync(peer.Value, pin, ct).ConfigureAwait(false);
        if (!catalog.IsSuccess || catalog.Value is null)
            return OperationResults.Fail<string>(catalog.ErrorCode, catalog.Message ?? "falha ao listar seeds.");

        var wanted = fileNameOrSha256.Trim();
        var byHash = FileHashing.IsSha256Hex(wanted);
        var name = Path.GetFileName(wanted);
        var matches = catalog.Value
            .Where(entry => byHash
                ? string.Equals(entry.Sha256, wanted, StringComparison.OrdinalIgnoreCase)
                : string.Equals(entry.FileName, name, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matches.Count == 0)
            return OperationResults.Fail<string>(OperationErrorCode.PackageNotFound, $"nenhum arquivo semeado corresponde a '{wanted}'.");
        if (matches.Count > 1)
            return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, $"mais de um arquivo corresponde a '{name}'. Use o SHA-256.");

        var entry = matches[0];
        var destination = Path.GetFullPath(outDirectory ?? Path.Combine(workRoot, "received"));
        return await client.DownloadSeedAsync(
            peer.Value,
            new LanSeedDescriptor(entry.FileId, entry.FileName, entry.Size, entry.Sha256),
            destination,
            pin,
            progress,
            ct).ConfigureAwait(false);
    }

    public async Task<OperationResult<int>> ServeAsync(LanServeRequest request, Action<string> status, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(status);
        if (request.Pin is not null && (request.Pin.Length < 4 || request.Pin.Length > 16))
            return OperationResults.Fail<int>(OperationErrorCode.InvalidArgument, "o PIN deve ter entre 4 e 16 caracteres.");

        var share = Path.GetFullPath(string.IsNullOrWhiteSpace(request.ShareDirectory) ? Path.Combine(workRoot, "share") : request.ShareDirectory);
        Directory.CreateDirectory(share);

        await using var server = new LanTransferServer(new LanServerOptions
        {
            Identity = identity,
            ReceiveDirectory = share,
            Port = request.Port,
            Pin = request.Pin,
            AcceptUploads = true,
            Approve = request.Approve,
            AllowSeed = true,
        }, registry);

        var started = server.Start();
        if (!started.IsSuccess)
            return OperationResults.Fail<int>(started.ErrorCode, started.Message ?? "não foi possível iniciar o servidor LAN.");

        _servingPort = started.Value;
        var seeded = 0;
        foreach (var file in Directory.EnumerateFiles(share))
        {
            var name = Path.GetFileName(file);
            if (name.StartsWith(".part-", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".partial", StringComparison.OrdinalIgnoreCase))
                continue;

            var registered = await server.RegisterContentSeedAsync(file, ct).ConfigureAwait(false);
            if (registered.IsSuccess)
                seeded++;
            else
                status($"ignorado: {name} ({registered.Message})");
        }

        status($"Servidor LAN na porta {started.Value}; {seeded} arquivo(s) em modo seed em {share}. Ctrl+C encerra.");

        var announce = new LanPeerDiscovery(identity, registry, started.Value, allowSeed: true, udpPort: LanProtocol.DefaultPort);
        try
        {
            await announce.RunAsync(ct).ConfigureAwait(false);
        }
        catch (SocketException)
        {
            status("anúncio LAN indisponível: peers devem usar --from/--to com o IP deste computador.");
            await WaitForCancellationAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _servingPort = null;
        }

        return OperationResults.Ok(started.Value, "servidor LAN encerrado.");
    }

    /// <summary>Converte o alvo em URL base: URL http, IP[:porta], alias descoberto ou nome DNS.</summary>
    private async Task<OperationResult<Uri>> ResolvePeerAsync(string target, CancellationToken ct)
    {
        var text = target.Trim();
        if (Uri.TryCreate(text, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps))
            return OperationResults.Ok(new Uri(url.GetLeftPart(UriPartial.Authority) + "/"));

        var (host, port) = SplitHostAndPort(text);
        if (IPAddress.TryParse(host, out var address))
        {
            // O peer conhecido diz se fala HTTP ou HTTPS; se expirou, uma busca o atualiza. Sem resposta, HTTP.
            var known = FindKnown(address, port);
            if (known is null)
            {
                await DiscoverAsync(ct).ConfigureAwait(false);
                known = FindKnown(address, port);
            }

            return OperationResults.Ok(known?.BaseUri ?? LanProtocol.BuildBaseUri(address, port));
        }

        var discovered = await DiscoverAsync(ct).ConfigureAwait(false);
        if (!discovered.IsSuccess || discovered.Value is null)
            return OperationResults.Fail<Uri>(discovered.ErrorCode, discovered.Message ?? "descoberta LAN falhou.");

        var byAlias = discovered.Value.Where(peer => string.Equals(peer.Info.Alias, host, StringComparison.OrdinalIgnoreCase)).ToList();
        if (byAlias.Count > 1)
            return OperationResults.Fail<Uri>(OperationErrorCode.InvalidArgument, $"mais de um peer se chama '{host}'. Use o IP.");
        if (byAlias.Count == 1)
            return OperationResults.Ok(byAlias[0].BaseUri);

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, ct).ConfigureAwait(false);
            var ipv4 = addresses.FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) ?? addresses.FirstOrDefault();
            if (ipv4 is not null)
                return OperationResults.Ok(LanProtocol.BuildBaseUri(ipv4, port));
        }
        catch (SocketException)
        {
            // Sem resolução DNS: cai na mensagem abaixo.
        }

        return OperationResults.Fail<Uri>(OperationErrorCode.NetworkUnavailable, $"peer '{host}' não encontrado na LAN nem por IP/DNS.");
    }

    private LanPeer? FindKnown(IPAddress address, int port) =>
        registry.Snapshot(DateTimeOffset.UtcNow).FirstOrDefault(peer => peer.Address.Equals(address) && peer.Info.Port == port);

    private static (string Host, int Port) SplitHostAndPort(string text)
    {
        var colon = text.LastIndexOf(':');
        if (colon > 0 && text.IndexOf(':') == colon
            && int.TryParse(text[(colon + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var port)
            && port is >= 1 and <= 65535)
        {
            return (text[..colon], port);
        }

        return (text, LanProtocol.DefaultPort);
    }

    private static async Task WaitForCancellationAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Encerramento normal por Ctrl+C.
        }
    }
}
