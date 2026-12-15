// Serviço da página Instalados (BLOCO-33): lista e desinstala pelo MultiProviderOrchestrator.
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;
using WinProvision.Platform.Icons;

namespace WinProvision.Gui.Features.Installed;

public sealed class InstalledPackagesService(MultiProviderOrchestrator orchestrator, BoundedIconCache iconCache)
{
    /// <summary>
    /// Lista os pacotes instalados de todos os provedores. Só lança quando nenhum provedor devolveu resultados
    /// e algum falhou.
    /// </summary>
    /// <summary>Baixa o instalador do pacote para a pasta escolhida.</summary>
    public Task<WinProvision.Contracts.Operations.OperationResult> DownloadInstallerAsync(
        WinProvision.Contracts.Packages.PackageIdentity identity, string directory, CancellationToken cancellationToken) =>
        orchestrator.DownloadInstallerAsync(identity, directory, cancellationToken);

    /// <summary>Metadados completos do pacote (GetDetailsAsync do provedor), para a janela de detalhes.</summary>
    public Task<WinProvision.Contracts.Operations.OperationResult<WinProvision.Contracts.Packages.PackageDetails>> GetDetailsAsync(
        WinProvision.Contracts.Packages.PackageIdentity identity,
        CancellationToken cancellationToken) =>
        orchestrator.GetDetailsAsync(identity, cancellationToken);

    public async Task<IReadOnlyList<PackageRow>> LoadAsync(CancellationToken cancellationToken)
    {
        var aggregated = await orchestrator.GetInstalledAsync(cancellationToken: cancellationToken);
        if (aggregated.Items.Count == 0 && aggregated.Failures.Count > 0)
        {
            var first = aggregated.Failures[0];
            throw new InvalidOperationException(
                $"Falha ao listar instalados em '{first.ProviderId}': {first.Result.Message ?? first.Result.ErrorCode.ToString()}");
        }

        return aggregated.Items
            .Select(item =>
            {
                var row = PackageRow.FromInstalled(item);
                row.IconPath = iconCache.TryGetPath(row.RowKey);
                return row;
            })
            .ToList();
    }

    public async Task<IReadOnlyList<PackageOperationOutcome>> UninstallAsync(
        List<PackageRow> rows, CancellationToken cancellationToken, PackageInstallOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var outcomes = new List<PackageOperationOutcome>(rows.Count);
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await orchestrator.UninstallAsync((options ?? PackageInstallOptions.Default).ToUninstallRequest(row), null, cancellationToken,
                new OperationDescription(row.Name, VersionBefore: row.Version));
            outcomes.Add(new PackageOperationOutcome(row, result));
        }

        return outcomes;
    }
}
