// Serviço da página Atualizações (BLOCO-33): lista, atualiza e ignora pelo MultiProviderOrchestrator.
using WinProvision.Contracts.Packages;
using WinProvision.Core.Storage;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;
using WinProvision.Platform.Icons;

namespace WinProvision.Gui.Features.Updates;

public sealed class UpdatesPackagesService(
    MultiProviderOrchestrator orchestrator,
    IgnoredUpdatesStore ignored,
    BoundedIconCache iconCache,
    Func<Task<Func<string, int>>>? minimumAgeDays = null,
    Func<Task<bool>>? warnInstallerHostChange = null)
{
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);
    private IReadOnlyList<PackageRow> _lastLoaded = [];

    // Versões já instaladas nesta sessão: o índice do provedor pode demorar a refletir e reofereceria a mesma.
    private readonly Dictionary<string, string?> _justUpdated = new(StringComparer.Ordinal);

    /// <summary>Quantidade de atualizações visíveis (sem as ignoradas) a cada carregamento.</summary>
    public event Action<int>? CountChanged;

    /// <summary>Disparado a cada verificação concluída, com as atualizações visíveis.</summary>
    public event Action<IReadOnlyList<PackageRow>>? Loaded;

    /// <summary>Regras de ignorar, pular versão e pausar.</summary>
    public IgnoredUpdatesStore Ignored => ignored;

    /// <summary>Última lista carregada, sem filtro de busca; usada por "Atualizar tudo".</summary>
    public IReadOnlyList<PackageRow> LastLoaded => _lastLoaded;

    /// <summary>Há operação em andamento; a verificação periódica espera para não recriar as linhas.</summary>
    public bool IsBusy => _pending.Count > 0;

    public Task<string?> GetInstallLocationAsync(PackageRow row) =>
        orchestrator.GetInstallLocationAsync(row.Identity, row.Name, row.Version);

    /// <summary>Baixa o instalador do pacote para a pasta escolhida.</summary>
    public Task<WinProvision.Contracts.Operations.OperationResult> DownloadInstallerAsync(
        WinProvision.Contracts.Packages.PackageIdentity identity, string directory, CancellationToken cancellationToken) =>
        orchestrator.DownloadInstallerAsync(identity, directory, cancellationToken);

    /// <summary>Metadados completos do pacote (GetDetailsAsync do provedor), para a janela de detalhes.</summary>
    public Task<WinProvision.Contracts.Operations.OperationResult<WinProvision.Contracts.Packages.PackageDetails>> GetDetailsAsync(
        WinProvision.Contracts.Packages.PackageIdentity identity,
        CancellationToken cancellationToken) =>
        orchestrator.GetDetailsAsync(identity, cancellationToken);

    /// <summary>
    /// Carrega as atualizações de todos os provedores e tira as ignoradas. Só lança quando nenhum provedor
    /// devolveu resultados e algum falhou.
    /// </summary>
    public async Task<IReadOnlyList<PackageRow>> LoadAsync(CancellationToken cancellationToken)
    {
        var aggregated = await orchestrator.GetUpgradesAsync(includeUnknown: true, cancellationToken: cancellationToken);
        if (aggregated.Items.Count == 0 && aggregated.Failures.Count > 0)
        {
            var first = aggregated.Failures[0];
            throw new InvalidOperationException(
                $"Falha ao verificar atualizações em '{first.ProviderId}': {first.Result.Message ?? first.Result.ErrorCode.ToString()}");
        }

        var rows = aggregated.Items
            .Select(item => WithIcon(PackageRow.FromInstalled(item)))
            .Where(row => !ignored.IsIgnored(row)
                && !(_justUpdated.TryGetValue(row.RowKey, out var done) && done == row.NewVersion)
                &&!InstallOptionsStore.Load(row).SkipsUpdate(row.Version, row.NewVersion))
            .ToList();

        // Com idade mínima (global ou do gerenciador), as datas precisam estar prontas antes de mostrar a lista.
        var minimumDays = minimumAgeDays is null ? static _ => 0 : await minimumAgeDays();
        var filtered = rows.Where(row => minimumDays(row.Identity.ProviderId) > 0).ToList();
        if (filtered.Count > 0)
        {
            await EnrichReleaseDatesAsync(filtered, cancellationToken);
            rows = FilterByMinimumAge(rows, minimumDays, DateTimeOffset.UtcNow);
        }

        StartReleaseDateEnrichment(rows);

        StartInstallerHostChecks(rows);

        _lastLoaded = rows;
        CountChanged?.Invoke(rows.Count);
        Loaded?.Invoke(rows);
        return rows;
    }

    /// <summary>Tira as linhas já atualizadas de <see cref="LastLoaded"/> e do contador, sem esperar a nova verificação.</summary>
    public void MarkUpdated(IReadOnlyCollection<PackageRow> updated)
    {
        var keys = updated.Select(row => row.RowKey).ToHashSet(StringComparer.Ordinal);
        foreach (var row in updated)
            _justUpdated[row.RowKey] = row.NewVersion;
        _lastLoaded = _lastLoaded.Where(row => !keys.Contains(row.RowKey)).ToList();
        CountChanged?.Invoke(_lastLoaded.Count);
    }

    /// <summary>
    /// Tira as atualizações lançadas há menos de <paramref name="minimumDays"/> dias. Sem data de lançamento a
    /// atualização é mantida: o filtro só age sobre o que o provedor informa.
    /// </summary>
    public static List<PackageRow> FilterByMinimumAge(IEnumerable<PackageRow> rows, int minimumDays, DateTimeOffset now) =>
        FilterByMinimumAge(rows, _ => minimumDays, now);

    /// <summary>Igual ao filtro único, com a idade mínima decidida por gerenciador (id do provedor).</summary>
    public static List<PackageRow> FilterByMinimumAge(IEnumerable<PackageRow> rows, Func<string, int> minimumDaysFor, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(minimumDaysFor);
        return rows.Where(row => ReleaseDates.IsOldEnough(row.ReleaseDate, minimumDaysFor(row.Identity.ProviderId), now)).ToList();
    }

    private CancellationTokenSource? _enrichment;

    /// <summary>Preenche <see cref="PackageRow.ReleaseDate"/> em segundo plano; uma nova carga cancela a anterior.</summary>
    private void StartReleaseDateEnrichment(IReadOnlyList<PackageRow> rows)
    {
        _enrichment?.Cancel();
        _enrichment?.Dispose();
        _enrichment = new CancellationTokenSource();
        _ = EnrichReleaseDatesAsync(rows, _enrichment.Token);
    }

    private CancellationTokenSource? _hostChecks;

    /// <summary>Marca em segundo plano as atualizações do WinGet cujo instalador mudou de host; nova carga cancela a anterior.</summary>
    private void StartInstallerHostChecks(IReadOnlyList<PackageRow> rows)
    {
        _hostChecks?.Cancel();
        _hostChecks?.Dispose();
        _hostChecks = new CancellationTokenSource();
        _ = CheckInstallerHostsAsync(rows, _hostChecks.Token);
    }

    /// <summary>Verifica as linhas (no máximo 2 em paralelo, pois cada uma roda dois <c>winget show</c>); falhas são ignoradas.</summary>
    public async Task CheckInstallerHostsAsync(IReadOnlyList<PackageRow> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (warnInstallerHostChange is null || !await warnInstallerHostChange())
            return;

        using var gate = new SemaphoreSlim(2);
        await Task.WhenAll(rows.Select(async row =>
        {
            try
            {
                await gate.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                await CheckInstallerHostAsync(row, cancellationToken);
            }
            finally
            {
                gate.Release();
            }
        }));
    }

    /// <summary>
    /// Verifica uma linha uma única vez e guarda o resultado nela. Devolve <c>true</c> quando o instalador mudou de
    /// host e o aviso está ligado; a instalação automática não atualiza esses pacotes.
    /// </summary>
    public async Task<bool> CheckInstallerHostAsync(PackageRow row, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (warnInstallerHostChange is null || !await warnInstallerHostChange())
            return false;

        if (!row.InstallerHostChecked && row.NewVersion is { } newVersion)
        {
            try
            {
                row.InstallerHostChange = await orchestrator.CheckInstallerHostChangeAsync(row.Identity, row.Version, newVersion, cancellationToken);
                row.InstallerHostChecked = !cancellationToken.IsCancellationRequested;
            }
            catch (OperationCanceledException)
            {
            }
        }

        return row.InstallerHostChange is not null;
    }

    /// <summary>Consulta os detalhes de cada linha (no máximo 3 em paralelo) e guarda a data de lançamento; falhas são ignoradas.</summary>
    public async Task EnrichReleaseDatesAsync(IReadOnlyList<PackageRow> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);

        using var gate = new SemaphoreSlim(3);
        var tasks = rows.Where(row => row.ReleaseDate is null).Select(async row =>
        {
            try
            {
                await gate.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                var details = await orchestrator.GetDetailsAsync(row.Identity, cancellationToken);
                if (details.IsSuccess && details.Value is { } value)
                    row.ReleaseDate = PackageRow.ParseReleaseDate(value.ReleaseDate);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                gate.Release();
            }
        });
        await Task.WhenAll(tasks);
    }

    /// <summary>Atualiza uma linha com as opções escolhidas no diálogo (BLOCO-34). A versão exata não se aplica a atualizações.</summary>
    public async Task<PackageOperationOutcome> UpgradeAsync(
        PackageRow package,
        InstallOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(options);

        var request = options with { Version = null };
        var queued = _pending.Add(package.RowKey);
        package.State = PackageRowState.Processing;
        try
        {
            var result = await orchestrator.UpgradeAsync(request.ToInstallRequest(package), null, cancellationToken,
                new OperationDescription(package.Name, package.Version, package.NewVersion));
            return new PackageOperationOutcome(package, result);
        }
        finally
        {
            package.State = PackageRowState.Idle;
            if (queued)
                _pending.Remove(package.RowKey);
        }
    }

    /// <summary>
    /// Atualiza as linhas com as opções salvas de cada pacote, ajustadas por <paramref name="adjust"/> (menus
    /// "como administrador", "interativa" etc.). Pacotes que já têm operação em andamento são pulados.
    /// </summary>
    public async Task<IReadOnlyList<PackageOperationOutcome>> UpgradeAsync(
        List<PackageRow> rows,
        CancellationToken cancellationToken,
        Func<PackageRow, InstallOptions, InstallOptions>? adjust = null,
        bool background = false)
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
                var options = InstallOptionsStore.Load(row) with { Version = null };
                if (adjust is not null)
                    options = adjust(row, options);
                row.State = PackageRowState.Processing;
                var result = await orchestrator.UpgradeAsync(options.ToInstallRequest(row), null, cancellationToken,
                    new OperationDescription(row.Name, row.Version, row.NewVersion) { Background = background });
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

    public async Task<IReadOnlyList<PackageOperationOutcome>> UninstallAsync(List<PackageRow> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var outcomes = new List<PackageOperationOutcome>(rows.Count);
        foreach (var row in rows)
        {
            var result = await orchestrator.UninstallAsync(InstallOptionsStore.Load(row).ToUninstallRequest(row), null, cancellationToken,
                new OperationDescription(row.Name, VersionBefore: row.Version));
            outcomes.Add(new PackageOperationOutcome(row, result));
        }

        return outcomes;
    }

    /// <summary>
    /// Desinstala e instala a versão nova do zero (depois de desinstalado, uma atualização simples não acharia o pacote).
    /// Se a desinstalação falhar, nada é instalado.
    /// </summary>
    public async Task<PackageOperationOutcome> UninstallThenUpdateAsync(PackageRow row, CancellationToken cancellationToken)
    {
        var removed = (await UninstallAsync([row], cancellationToken))[0];
        if (!removed.Result.IsSuccess)
            return removed;

        var options = InstallOptionsStore.Load(row) with { Version = null };
        var result = await orchestrator.InstallAsync(options.ToInstallRequest(row), null, cancellationToken,
            new OperationDescription(row.Name, VersionAfter: row.NewVersion));
        return new PackageOperationOutcome(row, result);
    }

    private PackageRow WithIcon(PackageRow row)
    {
        row.IconPath = iconCache.TryGetPath(row.RowKey);
        return row;
    }
}
