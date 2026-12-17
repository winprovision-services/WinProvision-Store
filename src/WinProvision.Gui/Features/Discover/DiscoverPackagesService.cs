// Serviço da página Descobrir (BLOCO-32c): busca e instalação pelo MultiProviderOrchestrator, com o cache de ícones.
// Mantém a página sem conhecer provedores: ela só recebe linhas (PackageRow) e resultados de instalação.
using System.Runtime.CompilerServices;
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
    /// Busca um provedor por vez (WinGet, Microsoft Store, Chocolatey) e entrega a lista acumulada a cada resposta.
    /// Consulta vazia não chama provedor nenhum.
    /// Só lança quando nenhum provedor devolveu resultados e algum falhou.
    /// </summary>
    public async IAsyncEnumerable<IReadOnlyList<PackageRow>> SearchByPriorityAsync(
        string query,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var text = (query ?? "").Trim();
        if (text.Length == 0)
            yield break;

        var rows = new List<PackageRow>();
        ProviderFailure? failure = null;
        await foreach (var batch in orchestrator.SearchByPriorityAsync(text, SearchLimit, cancellationToken: cancellationToken))
        {
            failure ??= batch.Failures.Count > 0 ? batch.Failures[0] : null;
            if (batch.Items.Count == 0)
                continue;

            rows.AddRange(batch.Items.Select(ToRow));
            yield return WithoutDuplicatedStoreRows(rows);
        }

        if (rows.Count == 0 && failure is not null)
            throw new InvalidOperationException(
                $"Falha na busca em '{failure.ProviderId}': {failure.Result.Message ?? failure.Result.ErrorCode.ToString()}");
    }

    /// <summary>
    /// O mesmo app da Store aparece no provedor próprio (store.exe) e na fonte <c>msstore</c> do WinGet, com o mesmo ID.
    /// O store.exe tem prioridade; a linha do WinGet só fica quando o store.exe não devolveu aquele ID (fallback).
    /// </summary>
    public static IReadOnlyList<PackageRow> WithoutDuplicatedStoreRows(IReadOnlyList<PackageRow> rows)
    {
        var storeIds = rows
            .Where(row => row.Identity.ProviderId == ProviderIds.MicrosoftStore)
            .Select(row => row.Identity.PackageId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (storeIds.Count == 0)
            return rows.ToList();

        return rows.Where(row =>
            row.Identity.ProviderId == ProviderIds.MicrosoftStore
            || !string.Equals(row.Identity.Source, "msstore", StringComparison.OrdinalIgnoreCase)
            || !storeIds.Contains(row.Identity.PackageId)).ToList();
    }

    /// <summary>A mesma busca, devolvendo só a lista final.</summary>
    public async Task<IReadOnlyList<PackageRow>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        IReadOnlyList<PackageRow> rows = [];
        await foreach (var batch in SearchByPriorityAsync(query, cancellationToken))
            rows = batch;

        return rows;
    }

    /// <summary>Instala uma linha com as opções escolhidas no diálogo (BLOCO-34).</summary>
    public async Task<PackageOperationOutcome> InstallAsync(
        PackageRow package,
        InstallOptions options,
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
