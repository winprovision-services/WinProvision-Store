// Serviço da página Instalados (BLOCO-33): lista e desinstala pelo MultiProviderOrchestrator.
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;
using WinProvision.Platform.Icons;

namespace WinProvision.Gui.Features.Installed;

public sealed class InstalledPackagesService(MultiProviderOrchestrator orchestrator, BoundedIconCache iconCache)
{
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);

    public Task<string?> GetInstallLocationAsync(PackageRow row) =>
        orchestrator.GetInstallLocationAsync(row.Identity, row.Name, row.Version);

    /// <summary>Baixa o instalador do pacote para a pasta escolhida.</summary>
    public Task<OperationResult> DownloadInstallerAsync(
        PackageIdentity identity, string directory, CancellationToken cancellationToken) =>
        orchestrator.DownloadInstallerAsync(identity, directory, cancellationToken);

    /// <summary>Metadados completos do pacote (GetDetailsAsync do provedor), para a janela de detalhes.</summary>
    public Task<OperationResult<PackageDetails>> GetDetailsAsync(
        PackageIdentity identity,
        CancellationToken cancellationToken) =>
        orchestrator.GetDetailsAsync(identity, cancellationToken);

    /// <summary>
    /// Lista os pacotes instalados de todos os provedores. Só lança quando nenhum provedor devolveu resultados
    /// e algum falhou.
    /// </summary>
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

    /// <summary>
    /// Desinstala as linhas com as opções salvas de cada pacote, ajustadas por <paramref name="adjust"/> (menus
    /// "como administrador", "interativa" etc.). Pacotes que já têm operação em andamento são pulados.
    /// </summary>
    public Task<IReadOnlyList<PackageOperationOutcome>> UninstallAsync(
        List<PackageRow> rows,
        CancellationToken cancellationToken,
        Func<PackageInstallOptions, PackageInstallOptions>? adjust = null) =>
        RunAsync(rows, row =>
        {
            var options = InstallOptionsStore.Load(row);
            return UninstallOneAsync(row, adjust is null ? options : adjust(options), cancellationToken);
        }, cancellationToken);

    /// <summary>Desinstala uma linha com as opções escolhidas em um diálogo.</summary>
    public Task<IReadOnlyList<PackageOperationOutcome>> UninstallAsync(
        PackageRow row, PackageInstallOptions options, CancellationToken cancellationToken) =>
        RunAsync([row], item => UninstallOneAsync(item, options, cancellationToken), cancellationToken);

    /// <summary>Instala de novo por cima, forçando o instalador.</summary>
    public Task<IReadOnlyList<PackageOperationOutcome>> ReinstallAsync(PackageRow row, CancellationToken cancellationToken) =>
        RunAsync([row], item => InstallOneAsync(item, cancellationToken), cancellationToken);

    /// <summary>Desinstala e instala do zero. Se a desinstalação falhar, nada é instalado.</summary>
    public Task<IReadOnlyList<PackageOperationOutcome>> UninstallThenReinstallAsync(PackageRow row, CancellationToken cancellationToken) =>
        RunAsync([row], async item =>
        {
            var removed = await UninstallOneAsync(item, InstallOptionsStore.Load(item), cancellationToken);
            return removed.IsSuccess ? await InstallOneAsync(item, cancellationToken) : removed;
        }, cancellationToken);

    private Task<OperationResult> UninstallOneAsync(PackageRow row, PackageInstallOptions options, CancellationToken cancellationToken) =>
        orchestrator.UninstallAsync(options.ToUninstallRequest(row), null, cancellationToken,
            new OperationDescription(row.Name, VersionBefore: row.Version));

    private Task<OperationResult> InstallOneAsync(PackageRow row, CancellationToken cancellationToken)
    {
        var options = InstallOptionsStore.Load(row) with { Version = null, Force = true };
        return orchestrator.InstallAsync(options.ToInstallRequest(row), null, cancellationToken,
            new OperationDescription(row.Name, VersionAfter: row.Version));
    }

    private async Task<IReadOnlyList<PackageOperationOutcome>> RunAsync(
        List<PackageRow> rows, Func<PackageRow, Task<OperationResult>> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var queued = rows.Where(row => _pending.Add(row.RowKey)).ToList();
        var outcomes = new List<PackageOperationOutcome>(queued.Count);
        foreach (var row in queued)
            row.State = PackageRowState.Queued;
        try
        {
            foreach (var row in queued)
            {
                cancellationToken.ThrowIfCancellationRequested();
                row.State = PackageRowState.Processing;
                var result = await operation(row);
                row.State = PackageRowState.Idle;
                outcomes.Add(new PackageOperationOutcome(row, result));
            }
        }
        finally
        {
            foreach (var row in queued)
            {
                row.State = PackageRowState.Idle;
                _pending.Remove(row.RowKey);
            }
        }

        return outcomes;
    }
}
