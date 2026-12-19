using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.LanDistribution;

/// <summary>Uma rodada de busca por peers. Separa a rede (UDP) da resolução de alvos, que é testável sem socket.</summary>
internal interface ILanPeerScanner
{
    Task<OperationResult<IReadOnlyList<LanPeer>>> ScanAsync(CancellationToken ct);
}
