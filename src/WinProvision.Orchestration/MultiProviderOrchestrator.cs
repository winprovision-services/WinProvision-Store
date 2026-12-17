using System.Runtime.CompilerServices;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Core.Diagnostics;
using WinProvision.Core.WindowsApi;
using WinProvision.Engine.Base.Bundles;

namespace WinProvision.Orchestration;

/// <summary>Falha de um provedor dentro de uma consulta agregada. Os demais resultados continuam válidos.</summary>
public sealed record ProviderFailure(string ProviderId, OperationResult Result);

/// <summary>Resultado de uma consulta a todos os provedores: itens válidos mais as falhas por provedor.</summary>
public sealed record AggregatedResult<T>(IReadOnlyList<T> Items, IReadOnlyList<ProviderFailure> Failures)
{
    public bool IsComplete => Failures.Count == 0;
}

/// <summary>Resultado de aplicar uma entrada de bundle.</summary>
public sealed record BundleItemResult(BundleEntry Entry, OperationResult Result);

/// <summary>
/// Orquestra vários provedores. Consultas (busca, instalados, upgrades) rodam em paralelo com timeout por provedor
/// e deduplicação. Mutações (instalar, atualizar, remover) passam por uma fila (uma por vez, salvo
/// <see cref="MaxParallelOperations"/>), pois os instaladores disputam o lock do MSI e o estado do sistema. Cada operação fica registrada no histórico leve.
/// </summary>
public sealed class MultiProviderOrchestrator : IDisposable
{
    /// <summary>Limite por provedor nas listagens (busca, instalados, atualizações); 1 minuto, como no UniGetUI (BLOCO-129).</summary>
    public static readonly TimeSpan DefaultProviderTimeout = TimeSpan.FromSeconds(60);

    private readonly ProviderRegistry _registry;
    private readonly OperationHistory _history;
    private readonly OperationQueue _queue = new();

    public MultiProviderOrchestrator(ProviderRegistry registry, OperationHistory? history = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _history = history ?? new OperationHistory();
    }

    public ProviderRegistry Registry => _registry;

    public OperationHistory History => _history;

    /// <summary>Pacotes que só terminam depois de reiniciar o computador; nulo não registra.</summary>
    public PendingRebootStore? PendingReboots { get; set; }

    /// <summary>Gerenciadores desativados ficam fora das consultas e recusam operações. Nulo = todos ativos.</summary>
    public Func<string, bool>? IsProviderEnabled { get; set; }

    /// <summary>Quando devolve verdadeiro, as listagens não têm limite de tempo (opção experimental). Nulo = limite ativo.</summary>
    public Func<bool>? ListingTimeoutDisabled { get; set; }

    /// <summary>Espera pela Internet antes de consultar os provedores (opção experimental). Nulo = não espera.</summary>
    public Func<CancellationToken, Task>? WaitForInternet { get; set; }

    /// <summary>Opções de instalação salvas, comandos e processos em volta das operações. Nulo = pedidos como vieram.</summary>
    public IInstallOptionsPipeline? InstallOptions { get; set; }

    /// <summary>Uma mutação entrou na fila. O assinante acompanha o resto por <see cref="OperationRun.Changed"/>.</summary>
    public event Action<OperationRun>? OperationStarted;

    // Nada a liberar hoje; a interface fica porque quem compõe descarta o orquestrador ao sair.
#pragma warning disable CA1822
    public void Dispose()
    {
    }
#pragma warning restore CA1822

    /// <summary>Quantas mutações rodam ao mesmo tempo (padrão 1).</summary>
    public int MaxParallelOperations
    {
        get => _queue.Limit;
        set => _queue.Limit = value;
    }

    /// <summary>Lê o limite salvo a cada nova operação; nulo mantém <see cref="MaxParallelOperations"/>.</summary>
    public Func<Task<int>>? ReadParallelLimit { get; set; }

    /// <summary>Começa já uma operação que está na fila, mesmo acima do limite.</summary>
    public void RunNow(OperationRun run) => _queue.RunNow(run);

    /// <summary>Passa a operação na fila para a frente das demais.</summary>
    public void RunNext(OperationRun run) => _queue.RunNext(run);

    /// <summary>Manda a operação na fila para o fim.</summary>
    public void RunLast(OperationRun run) => _queue.RunLast(run);

    /// <summary>Busca em todos os provedores em paralelo. Resultados duplicados (mesmo provedor e id) são removidos.</summary>
    public Task<AggregatedResult<PackageSearchResult>> SearchAsync(
        string query,
        int limit = 25,
        TimeSpan? providerTimeout = null,
        CancellationToken cancellationToken = default) =>
        FanOutAsync<PackageSearchResult>(
            (provider, token) => provider.SearchAsync(query, limit, token),
            result => result.Identity,
            providerTimeout ?? DefaultProviderTimeout,
            cancellationToken);

    /// <summary>Ordem de relevância da busca; provedores fora da lista vêm depois.</summary>
    private static readonly string[] SearchPriority = [ProviderIds.WinGet, ProviderIds.MicrosoftStore, ProviderIds.Chocolatey, ProviderIds.PowerShell7, ProviderIds.WindowsPowerShell];

    /// <summary>
    /// Busca um provedor por vez, na ordem de relevância, cada um com o próprio timeout. Entrega o resultado de cada
    /// provedor assim que ele termina, para a tela não esperar pelo mais lento.
    /// </summary>
    public async IAsyncEnumerable<AggregatedResult<PackageSearchResult>> SearchByPriorityAsync(
        string query,
        int limit = 25,
        TimeSpan? providerTimeout = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var providerIds = _registry.ProviderIds
            .Where(id => IsProviderEnabled?.Invoke(id) != false)
            .OrderBy(id => Array.IndexOf(SearchPriority, id.ToLowerInvariant()) is var rank and >= 0 ? rank : SearchPriority.Length)
            .ToList();

        foreach (var id in providerIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var outcome = await QueryProviderAsync<PackageSearchResult>(
                id,
                (provider, token) => provider.SearchAsync(query, limit, token),
                providerTimeout ?? DefaultProviderTimeout,
                cancellationToken).ConfigureAwait(false);

            var items = outcome.Items.DistinctBy(result => result.Identity.PackageId, StringComparer.OrdinalIgnoreCase).ToList();
            List<ProviderFailure> failures = outcome.Result.IsSuccess ? [] : [new(id, outcome.Result)];
            yield return new AggregatedResult<PackageSearchResult>(items, failures);
        }
    }

    /// <summary>Lista os pacotes instalados de todos os provedores, sem duplicatas.</summary>
    public Task<AggregatedResult<InstalledPackage>> GetInstalledAsync(
        TimeSpan? providerTimeout = null,
        CancellationToken cancellationToken = default) =>
        FanOutAsync<InstalledPackage>(
            (provider, token) => provider.GetInstalledAsync(token),
            package => package.Identity,
            providerTimeout ?? DefaultProviderTimeout,
            cancellationToken);

    /// <summary>Lista as atualizações disponíveis de todos os provedores.</summary>
    public Task<AggregatedResult<InstalledPackage>> GetUpgradesAsync(
        TimeSpan? providerTimeout = null,
        bool includeUnknown = false,
        CancellationToken cancellationToken = default) =>
        FanOutAsync<InstalledPackage>(
            (provider, token) => provider.GetUpgradesAsync(includeUnknown, token),
            package => package.Identity,
            providerTimeout ?? DefaultProviderTimeout,
            cancellationToken);

    /// <summary>
    /// Metadados completos de um pacote (<see cref="PackageDetails"/>), roteados ao provedor que o identifica.
    /// Falha com <see cref="OperationErrorCode.NotSupported"/> quando o provedor não expõe detalhes.
    /// </summary>
    public async Task<OperationResult<PackageDetails>> GetDetailsAsync(
        PackageIdentity identity,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);

        var resolved = _registry.Resolve(identity.ProviderId);
        if (!resolved.IsSuccess || resolved.Value is null)
            return OperationResults.Fail<PackageDetails>(resolved.ErrorCode, resolved.Message ?? "Provedor indisponível.");

        if (resolved.Value is not IPackageDetailsProvider detailsProvider)
            return OperationResults.Fail<PackageDetails>(OperationErrorCode.NotSupported, "Este provedor não informa detalhes do pacote.");

        try
        {
            return await detailsProvider.GetDetailsAsync(identity, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return OperationResults.Fail<PackageDetails>(OperationErrorCode.Cancelled, "Consulta cancelada.");
        }
    }

    /// <summary>
    /// Detecta que o instalador da atualização vem de outro host que o da versão instalada. Provedor sem a capacidade,
    /// versões iguais ou manifestos ilegíveis devolvem nulo: só há alerta quando a mudança é comprovada.
    /// </summary>
    public async Task<InstallerHostChange?> CheckInstallerHostChangeAsync(
        PackageIdentity identity, string installedVersion, string newVersion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (_registry.Resolve(identity.ProviderId).Value is not IPackageInstallerHostProvider provider)
            return null;

        try
        {
            return (await provider.CheckInstallerHostChangeAsync(identity, installedVersion, newVersion, cancellationToken).ConfigureAwait(false)).Value;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    // CA1068: a descrição é opcional e vem depois do token para não quebrar os chamadores posicionais (CLI, perfis).
#pragma warning disable CA1068
    /// <summary>
    /// Baixa o instalador pelo provedor do pacote, como uma operação da fila (cartão, histórico e cancelamento);
    /// NotSupported quando o provedor não oferece download.
    /// </summary>
    public Task<OperationResult> DownloadInstallerAsync(
        PackageIdentity identity,
        string directory,
        CancellationToken cancellationToken = default,
        OperationDescription? description = null,
        bool skipHashCheck = false)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var run = new OperationRun("download", identity, description, null, null, cancellationToken)
        {
            DownloadDirectory = directory,
        };
        return MutateAsync(run,
            (provider, sink, token) => provider is IPackageInstallerDownloader downloader
                ? downloader.DownloadInstallerAsync(identity, directory, sink, skipHashCheck, token)
                : Task.FromResult(OperationResult.Fail(OperationErrorCode.NotSupported, "O provedor deste pacote não baixa instaladores.")),
            null, cancellationToken);
    }

    /// <summary>Adiciona uma fonte como operação da fila (cartão e histórico).</summary>
    public Task<OperationResult> AddSourceAsync(string providerId, string name, string url, CancellationToken cancellationToken = default) =>
        SourceAsync("source-add", providerId, name, (sources, token) => sources.AddSourceAsync(name, url, token), cancellationToken);

    public Task<OperationResult> RemoveSourceAsync(string providerId, string name, CancellationToken cancellationToken = default) =>
        SourceAsync("source-remove", providerId, name, (sources, token) => sources.RemoveSourceAsync(name, token), cancellationToken);

    private Task<OperationResult> SourceAsync(string action, string providerId, string name,
        Func<IPackageSourceProvider, CancellationToken, Task<OperationResult>> work, CancellationToken cancellationToken)
    {
        var run = new OperationRun(action, new PackageIdentity(providerId, name), null, null, null, cancellationToken);
        return MutateAsync(run,
            (provider, _, token) => provider is IPackageSourceProvider sources
                ? work(sources, token)
                : Task.FromResult(OperationResult.Fail(OperationErrorCode.NotSupported, $"Provedor '{providerId}' não gerencia fontes.")),
            null, cancellationToken);
    }

    /// <summary>Comando para rodar a instalação (ou atualização) à mão; respeita o gerenciador desativado.</summary>
    public Task<OperationResult<string>> BuildManualInstallCommandAsync(InstallRequest request, bool update)
    {
        ArgumentNullException.ThrowIfNull(request);
        var kind = update ? PackageOperationKind.Update : PackageOperationKind.Install;
        return BuildManualAsync(request.Identity, async provider => provider.BuildInstallCommand(
            InstallOptions is null ? request : await InstallOptions.ResolveAsync(request, kind, request.Identity.PackageId, default).ConfigureAwait(false),
            update));
    }

    public Task<OperationResult<string>> BuildManualUninstallCommandAsync(UninstallRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return BuildManualAsync(request.Identity, async provider => provider.BuildUninstallCommand(
            InstallOptions is null ? request : await InstallOptions.ResolveAsync(request, request.Identity.PackageId, default).ConfigureAwait(false)));
    }

    private Task<OperationResult<string>> BuildManualAsync(
        PackageIdentity identity, Func<IPackageManualCommandProvider, Task<OperationResult<string>>> build) =>
        Task.Run(async () => _registry.Resolve(identity.ProviderId).Value is IPackageManualCommandProvider provider
            ? await build(provider).ConfigureAwait(false)
            : OperationResults.Fail<string>(OperationErrorCode.NotSupported, "Este provedor não oferece operação manual por comando."));

    /// <summary>Versões que o provedor oferece; vazio quando ele não informa.</summary>
    public async Task<IReadOnlyList<string>> ListVersionsAsync(PackageIdentity identity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var resolved = _registry.Resolve(identity.ProviderId);
        if (resolved.Value is not IPackageDetailsProvider details)
            return [];

        var versions = await details.ListVersionsAsync(identity, cancellationToken).ConfigureAwait(false);
        return versions.Value ?? [];
    }

    /// <summary>Pasta de instalação do pacote; nulo quando o provedor não sabe informar.</summary>
    public Task<string?> GetInstallLocationAsync(PackageIdentity identity, string name, string version) =>
        Task.Run(() => _registry.Resolve(identity.ProviderId).Value is IPackageLocationProvider locator
            ? locator.FindInstallLocation(identity, name, version)
            : null);

    public Task<OperationResult> InstallAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default,
        OperationDescription? description = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var run = new OperationRun("install", request.Identity, description, request, null, cancellationToken);
        return MutateAsync(run,
            (provider, sink, token) => InstallWithOptionsAsync(provider, request, PackageOperationKind.Install, run.Description.Name, sink, token),
            progress, cancellationToken);
    }

    public Task<OperationResult> UpgradeAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default,
        OperationDescription? description = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var run = new OperationRun("upgrade", request.Identity, description, request, null, cancellationToken);
        return MutateAsync(run,
            (provider, sink, token) => InstallWithOptionsAsync(provider, request, PackageOperationKind.Update, run.Description.Name, sink, token,
                run.Description.VersionBefore),
            progress, cancellationToken);
    }

    public Task<OperationResult> UninstallAsync(
        UninstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default,
        OperationDescription? description = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var run = new OperationRun("uninstall", request.Identity, description, null, request, cancellationToken);
        return MutateAsync(run,
            (provider, sink, token) => UninstallWithOptionsAsync(provider, request, run.Description.Name, sink, token),
            progress, cancellationToken);
    }
#pragma warning restore CA1068

    private async Task<OperationResult> InstallWithOptionsAsync(IPackageProvider provider, InstallRequest request,
        PackageOperationKind kind, string name, IProgress<OperationProgress>? progress, CancellationToken cancellationToken,
        string? versionBefore = null)
    {
        var update = kind == PackageOperationKind.Update;
        if (InstallOptions is not { } pipeline)
        {
            return await (update
                ? provider.UpgradeAsync(request, progress, cancellationToken)
                : provider.InstallAsync(request, progress, cancellationToken)).ConfigureAwait(false);
        }

        var resolved = await pipeline.ResolveAsync(request, kind, name, cancellationToken).ConfigureAwait(false);
        var options = resolved.Options ?? Contracts.Packages.InstallOptions.Default;
        var before = await pipeline.RunBeforeAsync(options, kind, progress, cancellationToken).ConfigureAwait(false);
        if (!before.IsSuccess)
            return before;

        OperationResult result;
        if (update && options.UninstallBeforeUpdate)
        {
            // Como no UniGetUI: desinstala e instala a versão nova; se não desinstalar, nada é instalado.
            // Antes de remover, confirma que o provedor ainda consegue fornecer o pacote.
            if (provider is IPackageDetailsProvider catalog
                && await catalog.GetDetailsAsync(resolved.Identity, cancellationToken).ConfigureAwait(false) is { IsSuccess: false } missing)
            {
                return OperationResult.Fail(missing.ErrorCode,
                    $"{name} não foi desinstalado: não foi possível confirmar que ele pode ser instalado de novo. {missing.Message}");
            }

            result = await provider.UninstallAsync(new UninstallRequest(resolved.Identity, resolved.Scope, resolved.Silent)
            {
                RunElevated = resolved.RunElevated,
            }, progress, cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                result = await provider.InstallAsync(resolved, progress, cancellationToken).ConfigureAwait(false);
                if (result.Status == OperationStatus.Failed)
                {
                    result = result with
                    {
                        Message = $"{name} foi desinstalado, mas a nova instalação falhou: ele não está mais instalado. {result.Message}",
                    };
                }
            }
        }
        else
        {
            result = await (update
                ? provider.UpgradeAsync(resolved, progress, cancellationToken)
                : provider.InstallAsync(resolved, progress, cancellationToken)).ConfigureAwait(false);
        }

        if (result.IsSuccess && update && !options.UninstallBeforeUpdate && options.UninstallPreviousVersions)
            await RemovePreviousVersionAsync(provider, resolved, versionBefore, progress, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
            await pipeline.RunAfterAsync(options, kind, progress, cancellationToken).ConfigureAwait(false);
        return result;
    }

    // WinGet já recebe --uninstall-previous e o Chocolatey substitui a versão; só os módulos PowerShell acumulam.
    private static async Task RemovePreviousVersionAsync(IPackageProvider provider, InstallRequest request, string? version,
        IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (provider.ProviderId is not (ProviderIds.PowerShell7 or ProviderIds.WindowsPowerShell) || string.IsNullOrWhiteSpace(version))
            return;

        var removed = await provider.UninstallAsync(new UninstallRequest(request.Identity, request.Scope, request.Silent)
        {
            RunElevated = request.RunElevated,
            Version = version,
        }, progress, cancellationToken).ConfigureAwait(false);
        if (!removed.IsSuccess)
            progress?.Report(new OperationProgress("operation", null, $"A versão {version} não foi removida: {removed.Message}"));
    }

    private async Task<OperationResult> UninstallWithOptionsAsync(IPackageProvider provider, UninstallRequest request,
        string name, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (InstallOptions is not { } pipeline)
            return await provider.UninstallAsync(request, progress, cancellationToken).ConfigureAwait(false);

        var resolved = await pipeline.ResolveAsync(request, name, cancellationToken).ConfigureAwait(false);
        var options = resolved.Options ?? Contracts.Packages.InstallOptions.Default;
        var before = await pipeline.RunBeforeAsync(options, PackageOperationKind.Uninstall, progress, cancellationToken).ConfigureAwait(false);
        if (!before.IsSuccess)
            return before;

        var result = await provider.UninstallAsync(resolved, progress, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
            await pipeline.RunAfterAsync(options, PackageOperationKind.Uninstall, progress, cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>
    /// Instala cada entrada de um bundle, em ordem. Uma falha não interrompe as demais; cada resultado é devolvido.
    /// </summary>
    public async Task<IReadOnlyList<BundleItemResult>> ApplyBundleAsync(
        PackageBundle bundle,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bundle);

        var results = new List<BundleItemResult>(bundle.Entries.Count);
        foreach (var entry in bundle.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var version = string.IsNullOrWhiteSpace(entry.Version) ? null : entry.Version;
            var request = new InstallRequest(new PackageIdentity(entry.ProviderId, entry.PackageId), version);
            var result = await InstallAsync(request, progress, cancellationToken,
                new OperationDescription(entry.Name ?? entry.PackageId, VersionAfter: version)).ConfigureAwait(false);
            results.Add(new BundleItemResult(entry, result));
        }

        return results;
    }

    /// <summary>Gera as entradas de um bundle a partir dos pacotes instalados (para exportação).</summary>
    public async Task<AggregatedResult<BundleEntry>> SnapshotBundleAsync(
        TimeSpan? providerTimeout = null,
        CancellationToken cancellationToken = default)
    {
        var installed = await GetInstalledAsync(providerTimeout, cancellationToken).ConfigureAwait(false);
        var entries = installed.Items
            .Select(package => new BundleEntry(
                package.Identity.ProviderId,
                package.Identity.PackageId,
                package.Name,
                package.InstalledVersion,
                package.Identity.Source))
            .ToList();

        return new AggregatedResult<BundleEntry>(entries, installed.Failures);
    }

    private async Task<AggregatedResult<T>> FanOutAsync<T>(
        Func<IPackageProvider, CancellationToken, Task<OperationResult<IReadOnlyList<T>>>> call,
        Func<T, PackageIdentity> identityOf,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var providerIds = _registry.ProviderIds.Where(id => IsProviderEnabled?.Invoke(id) != false).ToList();
        var outcomes = await Task.WhenAll(
            providerIds.Select(id => QueryProviderAsync(id, call, timeout, cancellationToken))).ConfigureAwait(false);

        var seen = new HashSet<(string, string)>();
        var items = new List<T>();
        var failures = new List<ProviderFailure>();

        foreach (var outcome in outcomes)
        {
            if (!outcome.Result.IsSuccess)
                failures.Add(new ProviderFailure(outcome.ProviderId, outcome.Result));

            foreach (var item in outcome.Items)
            {
                var identity = identityOf(item);
                if (seen.Add((identity.ProviderId.ToLowerInvariant(), identity.PackageId.ToLowerInvariant())))
                    items.Add(item);
            }
        }

        return new AggregatedResult<T>(items, failures);
    }

    /// <summary>
    /// Consulta um provedor com timeout próprio. Timeout e exceções viram falha daquele provedor apenas. Roda sempre no pool:
    /// o trecho síncrono dos provedores (resolver executáveis, ler configurações) nunca pode bloquear a thread da interface,
    /// que no início do aplicativo ainda nem processa mensagens.
    /// </summary>
    private Task<ProviderOutcome<T>> QueryProviderAsync<T>(
        string providerId,
        Func<IPackageProvider, CancellationToken, Task<OperationResult<IReadOnlyList<T>>>> call,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        Task.Run(() => QueryProviderCoreAsync(providerId, call, timeout, cancellationToken), CancellationToken.None);

    private async Task<ProviderOutcome<T>> QueryProviderCoreAsync<T>(
        string providerId,
        Func<IPackageProvider, CancellationToken, Task<OperationResult<IReadOnlyList<T>>>> call,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var resolved = _registry.Resolve(providerId);
        if (!resolved.IsSuccess || resolved.Value is null)
        {
            return new ProviderOutcome<T>(providerId, [],
                OperationResult.Fail(resolved.ErrorCode, resolved.Message ?? "Provedor indisponível."));
        }

        // A espera pela rede fica fora do limite do provedor, que só conta a partir da consulta.
        if (WaitForInternet is { } wait)
            await wait(cancellationToken).ConfigureAwait(false);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(ListingTimeoutDisabled?.Invoke() == true ? Timeout.InfiniteTimeSpan : timeout);

        try
        {
            var result = await call(resolved.Value, timeoutCts.Token).ConfigureAwait(false);
            return new ProviderOutcome<T>(providerId, result.Value ?? [], result);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ProviderOutcome<T>(providerId, [],
                OperationResult.Fail(OperationErrorCode.Timeout, $"'{providerId}' excedeu o limite de {timeout.TotalSeconds:0} s."));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new ProviderOutcome<T>(providerId, [],
                OperationResult.Fail(OperationErrorCode.Unknown, $"'{providerId}': {ex.Message}"));
        }
    }

    private sealed record ProviderOutcome<T>(string ProviderId, IReadOnlyList<T> Items, OperationResult Result);

    private async Task<OperationResult> MutateAsync(
        OperationRun run,
        Func<IPackageProvider, IProgress<OperationProgress>, CancellationToken, Task<OperationResult>> work,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        using (run)
        {
            OperationStarted?.Invoke(run);

            if (IsProviderEnabled?.Invoke(run.Identity.ProviderId) == false)
                return Complete(run, OperationResult.Fail(OperationErrorCode.ProviderUnavailable,
                    $"O gerenciador '{run.Identity.ProviderId}' está desativado."));

            var resolved = _registry.Resolve(run.Identity.ProviderId);
            if (!resolved.IsSuccess || resolved.Value is null)
                return Complete(run, OperationResult.Fail(resolved.ErrorCode, resolved.Message ?? "Provedor indisponível."));

            try
            {
                var turn = _queue.EnterAsync(run, run.Token);
                if (ReadParallelLimit is { } readLimit)
                    _queue.Limit = await readLimit().ConfigureAwait(false);
                await turn.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                var cancelled = Complete(run, OperationResult.CancelledResult());
                cancellationToken.ThrowIfCancellationRequested();
                return cancelled;
            }

            OperationResult result;
            try
            {
                run.Start();
                var sink = new RunProgress(run, progress);
                if (run.Description.CloseFirst is { Count: > 0 } blockers)
                    await CloseBlockersAsync(blockers, sink, run.Token).ConfigureAwait(false);
                result = await work(resolved.Value, sink, run.Token).ConfigureAwait(false);
                if (result.Status == OperationStatus.Failed && run.Action is "install" or "upgrade" or "uninstall")
                    result = await OperationDiagnostics.ExplainAsync(this, run, result).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (run.Token.IsCancellationRequested)
            {
                result = OperationResult.CancelledResult();
            }
            catch (Exception ex)
            {
                result = OperationResult.Fail(OperationErrorCode.Unknown, ex.Message);
            }
            finally
            {
                _queue.Release(run);
            }

            return Complete(run, result);
        }
    }

    private static async Task CloseBlockersAsync(IReadOnlyList<LockingProcess> blockers,
        IProgress<OperationProgress> progress, CancellationToken cancellationToken)
    {
        foreach (var blocker in blockers)
            progress.Report(new OperationProgress("operation", null, $"Pedindo para {blocker.DisplayName} fechar..."));

        var survivors = await Task.Run(() => LockingProcessFinder.Close(blockers, cancellationToken), cancellationToken).ConfigureAwait(false);
        foreach (var survivor in survivors)
            progress.Report(new OperationProgress("operation", null, $"{survivor.DisplayName} continua em execução."));
    }

    private OperationResult Complete(OperationRun run, OperationResult result)
    {
        run.Finish(result);
        var summary = $"{run.Action} {run.Identity.ProviderId}/{run.Identity.PackageId}: {result.Status}";
        if (result.IsSuccess)
            AppLog.Info(summary, "operation");
        else
            AppLog.Warn($"{summary} ({result.ErrorCode}) {result.Message}", "operation");
        _history.Add(run);
        if (result.Status == OperationStatus.NeedsReboot)
            PendingReboots?.Record(run.Identity, run.Description.Name);
        else if (result.IsSuccess && run.Action == "uninstall")
            PendingReboots?.Clear(run.Identity);
        return result;
    }

    private sealed class RunProgress(OperationRun run, IProgress<OperationProgress>? inner) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value)
        {
            run.Report(value);
            inner?.Report(value);
        }
    }
}
