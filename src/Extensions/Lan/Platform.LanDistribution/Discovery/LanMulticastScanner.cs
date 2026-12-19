using System.Net.Sockets;
using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.LanDistribution;

/// <summary>Busca por multicast UDP em uma janela curta.</summary>
/// <param name="identity">Lida a cada busca: o alias pode mudar.</param>
/// <param name="servingPort">Porta do servidor ativo, ou <c>null</c>; é anunciada para que o registro dos peers chegue.</param>
internal sealed class LanMulticastScanner(
    Func<LanNodeIdentity> identity,
    LanPeerRegistry registry,
    Func<int?> servingPort,
    string receiveDirectory,
    TimeSpan window) : ILanPeerScanner
{
    public async Task<OperationResult<IReadOnlyList<LanPeer>>> ScanAsync(CancellationToken ct)
    {
        var self = identity();
        var serving = servingPort();
        // O LocalSend responde à busca por HTTP: sem servidor ativo, abre uma porta temporária só para os registros.
        await using var replies = serving is null
            ? new LanTransferServer(new LanServerOptions
            {
                Identity = self,
                ReceiveDirectory = receiveDirectory,
                Port = 0,
                AcceptUploads = false,
            }, registry)
            : null;
        var port = serving ?? (replies!.Start().IsSuccess ? replies.Port : LanProtocol.DefaultPort);
        var discovery = new LanPeerDiscovery(self, registry, port, TimeSpan.FromSeconds(1), udpPort: LanProtocol.DefaultPort);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(window);
        try
        {
            await discovery.RunAsync(timeout.Token).ConfigureAwait(false);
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
}
