using System.Net.Sockets;
using WinProvision.Contracts.Lan;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Core.Tools;

namespace WinProvision.Platform.LanDistribution;

/// <summary>
/// Cache LAN de instaladores (BLOCO-27). Só age quando <c>lan.enabled</c> está ligado. Consulta peers com seed,
/// pedindo o arquivo pelo SHA-256 esperado; o conteúdo é verificado no destino. Nunca confia no peer: qualquer
/// divergência é tratada como "não encontrado" e o download segue pela internet.
/// </summary>
/// <param name="refreshPeers">Descoberta opcional, usada quando a tabela de peers está vazia. Limitada por <paramref name="refreshCooldown"/>.</param>
public sealed class LanPeerCache(
    ISettingsStore settings,
    LanPeerRegistry registry,
    LanTransferClient client,
    Func<CancellationToken, Task>? refreshPeers = null,
    TimeSpan? refreshCooldown = null) : ILanPeerCache
{
    private static readonly TimeSpan DefaultRefreshCooldown = TimeSpan.FromMinutes(5);

    private readonly Lock _sync = new();
    private DateTimeOffset _lastRefreshUtc = DateTimeOffset.MinValue;

    public async Task<OperationResult<string>> TryFetchAsync(LanPayloadQuery query, string destinationPath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var loaded = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is null || !loaded.Value.Lan.Enabled)
            return OperationResults.Fail<string>(OperationErrorCode.NotSupported, "cache LAN desabilitado nas configurações.");

        if (!FileHashing.IsSha256Hex(query.Sha256) || query.SizeBytes < 0 || !LanProtocol.IsSafeFileName(query.FileName))
            return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "consulta LAN inválida: SHA-256, tamanho e nome são obrigatórios.");

        var peers = await SeedPeersAsync(cancellationToken).ConfigureAwait(false);
        if (peers.Count == 0)
            return OperationResults.Fail<string>(OperationErrorCode.NetworkUnavailable, "nenhum peer LAN com seed disponível.");

        var target = Path.GetFullPath(destinationPath);
        var descriptor = new LanSeedDescriptor(query.Sha256, query.FileName, query.SizeBytes, query.Sha256);
        var lastFailure = "nenhum peer respondeu.";
        foreach (var peer in peers)
        {
            var written = await client.DownloadSeedToFileAsync(peer.BaseUri, descriptor, target, pin: null, cancellationToken).ConfigureAwait(false);
            if (written.IsSuccess)
                return OperationResults.Ok(target, $"obtido da LAN ({peer.Info.Alias}) e verificado por SHA-256.");

            if (cancellationToken.IsCancellationRequested)
                return OperationResults.Cancelled<string>();

            lastFailure = written.Message ?? lastFailure;
        }

        return OperationResults.Fail<string>(OperationErrorCode.NetworkUnavailable, $"cache LAN sem resultado: {lastFailure}");
    }

    private async Task<IReadOnlyList<LanPeer>> SeedPeersAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (refreshPeers is not null && registry.Snapshot(now).Count == 0 && TryClaimRefresh(now))
        {
            try
            {
                await refreshPeers(ct).ConfigureAwait(false);
            }
            catch (SocketException)
            {
                // Porta de descoberta ocupada ou bloqueada: segue apenas com os peers já conhecidos.
            }

            now = DateTimeOffset.UtcNow;
        }

        return registry.Snapshot(now).Where(peer => peer.Info.Download).ToList();
    }

    private bool TryClaimRefresh(DateTimeOffset now)
    {
        lock (_sync)
        {
            if (now - _lastRefreshUtc < (refreshCooldown ?? DefaultRefreshCooldown))
                return false;

            _lastRefreshUtc = now;
            return true;
        }
    }
}
