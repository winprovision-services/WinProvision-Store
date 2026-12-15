// Serviço da página Descobrir (BLOCO-32c): busca e instalação pelo MultiProviderOrchestrator, com o cache de ícones.
// Mantém a página sem conhecer provedores: ela só recebe linhas (PackageRow) e resultados de instalação.
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;
using WinProvision.Platform.Icons;

namespace WinProvision.Gui.Features.Discover;

/// <summary>Resultado da instalação de uma linha, na ordem em que foi executada.</summary>
public sealed record PackageInstallOutcome(PackageRow Package, OperationResult Result);

public sealed class DiscoverPackagesService(MultiProviderOrchestrator orchestrator, BoundedIconCache iconCache)
{
    /// <summary>Limite de resultados por provedor (o orquestrador junta e remove duplicatas).</summary>
    public const int SearchLimit = 25;

    /// <summary>
    /// Busca a consulta em todos os provedores. Consulta vazia não chama provedor nenhum.
    /// Resultados parciais são exibidos; só lança quando nenhum provedor respondeu com resultados e algum falhou.
    /// </summary>
    public async Task<IReadOnlyList<PackageRow>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        var text = (query ?? "").Trim();
        if (text.Length == 0)
            return [];

        var aggregated = await orchestrator.SearchAsync(text, SearchLimit, cancellationToken: cancellationToken);
        if (aggregated.Items.Count == 0 && aggregated.Failures.Count > 0)
        {
            var first = aggregated.Failures[0];
            throw new InvalidOperationException(
                $"Falha na busca em '{first.ProviderId}': {first.Result.Message ?? first.Result.ErrorCode.ToString()}");
        }

        return aggregated.Items.Select(ToRow).ToList();
    }

    /// <summary>Instala as linhas em ordem. Uma falha não interrompe as demais; cada resultado é devolvido.</summary>
    public async Task<IReadOnlyList<PackageInstallOutcome>> InstallAsync(
        List<PackageRow> packages,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(packages);

        var outcomes = new List<PackageInstallOutcome>(packages.Count);
        foreach (var package in packages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await orchestrator.InstallAsync(new InstallRequest(package.Identity), null, cancellationToken);
            outcomes.Add(new PackageInstallOutcome(package, result));
        }

        return outcomes;
    }

    private PackageRow ToRow(PackageSearchResult result)
    {
        var row = PackageRow.FromSearch(result);
        row.IconPath = iconCache.TryGetPath(row.RowKey);
        return row;
    }
}
