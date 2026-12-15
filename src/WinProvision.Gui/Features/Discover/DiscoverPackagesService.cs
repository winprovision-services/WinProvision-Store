// Serviço da página Descobrir (BLOCO-32c): busca e instalação pelo MultiProviderOrchestrator, com o cache de ícones.
// Mantém a página sem conhecer provedores: ela só recebe linhas (PackageRow) e resultados de instalação.
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;
using WinProvision.Platform.Icons;

namespace WinProvision.Gui.Features.Discover;


public sealed class DiscoverPackagesService(MultiProviderOrchestrator orchestrator, BoundedIconCache iconCache)
{
    /// <summary>
    /// Limite de resultados por provedor. Era 25, e cortava a lista antes do filtro de texto da página:
    /// a busca "chrome" devolvia 69 itens, mas só 10 passavam no filtro. Usa o máximo aceito pelos provedores
    /// (WinGet, Microsoft Store e Chocolatey: 1000), como o UniGetUI, que lista todos os resultados.
    /// </summary>
    public const int SearchLimit = 1000;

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

    /// <summary>Instala uma linha com as opções escolhidas no diálogo (BLOCO-34).</summary>
    public async Task<PackageOperationOutcome> InstallAsync(
        PackageRow package,
        PackageInstallOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(options);

        var result = await orchestrator.InstallAsync(options.ToInstallRequest(package), null, cancellationToken,
            new OperationDescription(package.Name, VersionAfter: options.Version ?? package.Version));
        return new PackageOperationOutcome(package, result);
    }

    /// <summary>Instala as linhas em ordem. Uma falha não interrompe as demais; cada resultado é devolvido.</summary>
    public async Task<IReadOnlyList<PackageOperationOutcome>> InstallAsync(
        List<PackageRow> packages,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(packages);

        var outcomes = new List<PackageOperationOutcome>(packages.Count);
        foreach (var package in packages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await orchestrator.InstallAsync(InstallOptionsStore.Load(package).ToInstallRequest(package), null, cancellationToken,
                new OperationDescription(package.Name, VersionAfter: package.Version));
            outcomes.Add(new PackageOperationOutcome(package, result));
        }

        return outcomes;
    }

    /// <summary>Baixa o instalador do pacote para a pasta escolhida.</summary>
    public Task<WinProvision.Contracts.Operations.OperationResult> DownloadInstallerAsync(
        WinProvision.Contracts.Packages.PackageIdentity identity, string directory, CancellationToken cancellationToken) =>
        orchestrator.DownloadInstallerAsync(identity, directory, cancellationToken);

    /// <summary>Metadados completos do pacote (GetDetailsAsync do provedor), para a janela de detalhes.</summary>
    public Task<OperationResult<PackageDetails>> GetDetailsAsync(PackageIdentity identity, CancellationToken cancellationToken) =>
        orchestrator.GetDetailsAsync(identity, cancellationToken);

    private PackageRow ToRow(PackageSearchResult result)
    {
        var row = PackageRow.FromSearch(result);
        row.IconPath = iconCache.TryGetPath(row.RowKey);
        return row;
    }
}
