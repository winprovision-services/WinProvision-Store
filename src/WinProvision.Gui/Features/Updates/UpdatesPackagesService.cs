// Serviço da página Atualizações (BLOCO-33): lista, atualiza e ignora pelo MultiProviderOrchestrator.
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;
using WinProvision.Platform.Icons;

namespace WinProvision.Gui.Features.Updates;

public sealed class UpdatesPackagesService(
    MultiProviderOrchestrator orchestrator,
    IgnoredUpdatesStore ignored,
    BoundedIconCache iconCache)
{
    private IReadOnlyList<PackageRow> _lastLoaded = [];

    /// <summary>Quantidade de atualizações visíveis (sem as ignoradas) a cada carregamento.</summary>
    public event Action<int>? CountChanged;

    /// <summary>Última lista carregada, sem filtro de busca; usada por "Atualizar tudo".</summary>
    public IReadOnlyList<PackageRow> LastLoaded => _lastLoaded;

    /// <summary>
    /// Carrega as atualizações de todos os provedores e tira as versões ignoradas. Só lança quando nenhum provedor
    /// devolveu resultados e algum falhou.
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
        var aggregated = await orchestrator.GetUpgradesAsync(cancellationToken: cancellationToken);
        if (aggregated.Items.Count == 0 && aggregated.Failures.Count > 0)
        {
            var first = aggregated.Failures[0];
            throw new InvalidOperationException(
                $"Falha ao verificar atualizações em '{first.ProviderId}': {first.Result.Message ?? first.Result.ErrorCode.ToString()}");
        }

        var rows = aggregated.Items
            .Select(item => WithIcon(PackageRow.FromInstalled(item)))
            .Where(row => !ignored.IsIgnored(row))
            .ToList();

        _lastLoaded = rows;
        CountChanged?.Invoke(rows.Count);
        return rows;
    }

    /// <summary>Atualiza uma linha com as opções escolhidas no diálogo (BLOCO-34). A versão exata não se aplica a atualizações.</summary>
    public async Task<PackageOperationOutcome> UpgradeAsync(
        PackageRow package,
        PackageInstallOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(options);

        var request = options with { Version = null };
        var result = await orchestrator.UpgradeAsync(request.ToInstallRequest(package), null, cancellationToken,
            new OperationDescription(package.Name, package.Version, package.NewVersion));
        return new PackageOperationOutcome(package, result);
    }

    public async Task<IReadOnlyList<PackageOperationOutcome>> UpgradeAsync(List<PackageRow> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var outcomes = new List<PackageOperationOutcome>(rows.Count);
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await orchestrator.UpgradeAsync((InstallOptionsStore.Load(row) with { Version = null }).ToInstallRequest(row), null, cancellationToken,
                new OperationDescription(row.Name, row.Version, row.NewVersion));
            outcomes.Add(new PackageOperationOutcome(row, result));
        }

        return outcomes;
    }

    /// <summary>Ignora a versão nova das linhas informadas. Pode lançar se a lista não puder ser gravada.</summary>
    public void Ignore(List<PackageRow> rows) => ignored.Ignore(rows);

    private PackageRow WithIcon(PackageRow row)
    {
        row.IconPath = iconCache.TryGetPath(row.RowKey);
        return row;
    }
}
