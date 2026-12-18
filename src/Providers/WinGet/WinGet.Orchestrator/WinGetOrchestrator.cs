using System.Collections.Concurrent;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Core.Download;
using WinProvision.Core.Elevation;
using WinProvision.Engine.Base;
using WinProvision.Providers.WinGet.Bootstrap;
using WinProvision.Providers.WinGet.Catalog;
using WinProvision.Providers.WinGet.Installer;
using WinProvision.Providers.WinGet.Interop;
using WinProvision.Providers.WinGet.Inventory;

namespace WinProvision.Providers.WinGet.Orchestrator;

/// <summary>
/// The only public entry point of the WinGet domain (<see cref="IPackageProvider"/>). Orchestrates the Bootstrap,
/// Catalog, Inventory and Installer specialists and decides the executable to use per context:
/// <list type="bullet">
/// <item><c>NT AUTHORITY\SYSTEM</c> (SetupComplete): only <c>pinget.exe</c> from <c>Tools/</c>; installs default to machine scope.</item>
/// <item>User context: <c>winget.exe</c> when registered; otherwise falls back to a verified <c>pinget.exe</c>.</item>
/// </list>
/// Installed-package listings are cached in the shared snapshot and invalidated after every mutation.
/// </summary>
public sealed class WinGetOrchestrator : PackageProviderBase, IPackageProvider, IPackageSourceProvider, IPackageDetailsProvider, IPackageInstallerDownloader, IPackageLocationProvider, IPackageManagerInfoProvider, IPackageManualCommandProvider, IPackageReleaseDateSupport, IPackageInstallerHostProvider
{
    public const string Id = WinGetCatalog.ProviderId;

    /// <summary>Só parte dos manifestos do WinGet traz <c>ReleaseDate</c>.</summary>
    public ReleaseDateSupport ReleaseDateSupport => ReleaseDateSupport.Partial;

    private readonly WinGetClient _client;
    private readonly WinGetBootstrap _bootstrap;
    private readonly WinGetCatalog _catalog;
    private readonly WinGetInventory _inventory;
    private readonly WinGetInstaller _installer;
    private readonly IExecutionEnvironment _environment;

    public WinGetOrchestrator(
        WinGetClient client,
        WinGetBootstrap bootstrap,
        WinGetCatalog catalog,
        WinGetInventory inventory,
        WinGetInstaller installer,
        IExecutionEnvironment environment,
        TimeSpan? snapshotTtl = null,
        TimeProvider? clock = null)
        : base(Id, snapshotTtl, clock)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _bootstrap = bootstrap ?? throw new ArgumentNullException(nameof(bootstrap));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _installer = installer ?? throw new ArgumentNullException(nameof(installer));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
    }

    public async Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        var probe = await _bootstrap.ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (probe.Value is null)
        {
            SetHealth(ProviderHealth.Unavailable);
            return OperationResults.Fail<bool>(probe.ErrorCode, probe.Message ?? "Falha ao sondar o WinGet.", probe.NativeExitCode);
        }

        SetHealth(probe.Value.IsUsable ? ProviderHealth.Healthy : ProviderHealth.Unavailable);
        return OperationResults.Ok(probe.Value.IsUsable, probe.Value.Health.ToString());
    }

    /// <summary>Quando devolve <c>true</c>, as operações usam o <c>pinget.exe</c> (preferência da tela Gerenciadores).</summary>
    public Func<bool>? PreferPinget { get; set; }

    /// <summary>Caminho personalizado do <c>winget.exe</c> (Direitos de administrador); nulo usa a resolução padrão.</summary>
    public Func<CancellationToken, Task<string?>>? CustomExecutable { get; set; }

    /// <summary>Esquema de nome dos instaladores baixados (Operações de pacotes); nulo mantém o nome do WinGet.</summary>
    public IInstallerDownloadPolicy? DownloadPolicy { get; set; }

    public async Task<ManagerExecutableInfo> GetManagerInfoAsync(CancellationToken cancellationToken = default)
    {
        var executable = await ResolveExecutableAsync(cancellationToken).ConfigureAwait(false);
        if (executable.Value is not { } path)
            return new ManagerExecutableInfo(null, string.Empty);

        var run = await _client.RunProcessAsync(path, ["--version"], null, cancellationToken).ConfigureAwait(false);
        return new ManagerExecutableInfo(path, run.Value is { Succeeded: true } output ? output.StandardOutput.Trim() : string.Empty);
    }

    /// <summary>Makes WinGet usable through the Bootstrap specialist (repair is allowed only in user context).</summary>
    public async Task<OperationResult> ProvisionAsync(
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _bootstrap.EnsureReadyAsync(progress, cancellationToken).ConfigureAwait(false);
        InvalidateSnapshot();
        return result;
    }

    public Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(
        string query,
        int limit = 25,
        CancellationToken cancellationToken = default) =>
        _catalog.SearchAsync(query, limit, cancellationToken);

    public async Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetInstalledAsync(CancellationToken cancellationToken = default)
    {
        if (InstalledSnapshot.TryGet(out var cached) && cached is not null)
            return OperationResults.Ok(cached);

        var listing = await _inventory.ListInstalledAsync(cancellationToken).ConfigureAwait(false);
        if (listing.Value is { } installed)
            InstalledSnapshot.Store(installed);

        return listing;
    }

    /// <summary>
    /// Atualizações do <c>winget upgrade</c> sem as que ele lista mas não consegue aplicar: programa instalado por
    /// outro meio (o Edge do Windows, por exemplo) quando o manifesto só tem MSI.
    /// </summary>
    public async Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetUpgradesAsync(
        bool includeUnknown = false,
        CancellationToken cancellationToken = default)
    {
        var listing = await _inventory.ListUpgradesAsync(includeUnknown, cancellationToken).ConfigureAwait(false);
        if (listing.Value is not { Count: > 0 } upgrades)
            return listing;

        using var gate = new SemaphoreSlim(3);
        var blocked = await Task.WhenAll(upgrades.Select(async package =>
        {
            if (!_inventory.IsNonMsiInstall(package))
                return false;

            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await IsTechnologyMismatchAsync(package, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        })).ConfigureAwait(false);

        return OperationResults.Ok<IReadOnlyList<InstalledPackage>>(
            upgrades.Where((_, index) => !blocked[index]).ToList());
    }

    private readonly ConcurrentDictionary<(string, string, string), bool> _mismatches = new();

    // Se a versão instalada também não era MSI no manifesto, a troca de tipo é real: continua listada, para o
    // usuário poder desinstalar e instalar de novo. Sem resposta do winget, também continua.
    private async Task<bool> IsTechnologyMismatchAsync(InstalledPackage package, CancellationToken cancellationToken)
    {
        if (package.AvailableVersion is not { } available)
            return false;

        var key = (package.Identity.PackageId, package.InstalledVersion, available);
        if (_mismatches.TryGetValue(key, out var known))
            return known;

        var upgrade = await _catalog.ShowAsync(package.Identity.PackageId, available, cancellationToken).ConfigureAwait(false);
        if (upgrade.Value is not { } newer)
            return false;

        var mismatch = IsMsi(newer.InstallerType);
        if (mismatch)
        {
            var installed = await _catalog.ShowAsync(package.Identity.PackageId, package.InstalledVersion, cancellationToken).ConfigureAwait(false);
            mismatch = installed.Value?.InstallerType is not { } type || IsMsi(type);
        }

        _mismatches[key] = mismatch;
        return mismatch;
    }

    private static bool IsMsi(string? installerType) =>
        installerType?.Split(' ')[0].ToLowerInvariant() is "msi" or "wix";

    public string? FindInstallLocation(PackageIdentity identity, string name, string version) =>
        _inventory.ResolveInstallLocation(new InstalledPackage(identity, name, version));

    public Task<OperationResult<PackageDetails>> GetDetailsAsync(PackageIdentity identity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return identity.ProviderId == Id
            ? _catalog.ShowAsync(identity.PackageId, cancellationToken)
            : Task.FromResult(OperationResults.Fail<PackageDetails>(OperationErrorCode.InvalidArgument, "O pacote não pertence ao provedor WinGet."));
    }

    /// <summary>
    /// Compara os hosts da URL do instalador da versão instalada e da nova (um <c>winget show --version</c> para cada).
    /// Sem resposta de um dos manifestos, a mudança é desconhecida e nada é sinalizado.
    /// </summary>
    public async Task<OperationResult<InstallerHostChange?>> CheckInstallerHostChangeAsync(
        PackageIdentity identity, string installedVersion, string newVersion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (!IsWinGet(identity))
            return OperationResults.Fail<InstallerHostChange?>(OperationErrorCode.InvalidArgument, "O pacote não pertence ao provedor WinGet.");
        if (string.IsNullOrWhiteSpace(installedVersion) || string.IsNullOrWhiteSpace(newVersion)
            || string.Equals(installedVersion, newVersion, StringComparison.OrdinalIgnoreCase))
            return OperationResults.Ok<InstallerHostChange?>(null);

        var installed = await _catalog.ShowAsync(identity.PackageId, installedVersion, cancellationToken).ConfigureAwait(false);
        if (installed.Value is null)
            return OperationResults.Ok<InstallerHostChange?>(null);

        var upgrade = await _catalog.ShowAsync(identity.PackageId, newVersion, cancellationToken).ConfigureAwait(false);
        if (upgrade.Value is null)
            return OperationResults.Ok<InstallerHostChange?>(null);

        return OperationResults.Ok(InstallerHosts.Compare(
            InstallerHosts.FromUrls([installed.Value.InstallerUrl]),
            InstallerHosts.FromUrls([upgrade.Value.InstallerUrl])));
    }

    public async Task<OperationResult> DownloadInstallerAsync(PackageIdentity identity, string directory,
        IProgress<OperationProgress>? progress = null, bool skipHashCheck = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (!IsWinGet(identity))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O pacote não pertence ao provedor WinGet.");

        var executable = await ResolveExecutableAsync(cancellationToken).ConfigureAwait(false);
        if (executable.Value is null)
            return FailFrom(executable);

        var scheme = DownloadPolicy is null
            ? InstallerNameScheme.PublisherName
            : await DownloadPolicy.GetSchemeAsync(cancellationToken).ConfigureAwait(false);
        var before = scheme is InstallerNameScheme.PublisherName ? null : ListFiles(directory);

        var result = await _installer.DownloadAsync(identity, directory, executable.Value, progress, skipHashCheck, cancellationToken).ConfigureAwait(false);
        if (before is null || !result.IsSuccess)
            return result;

        await RenameDownloadedAsync(identity, directory, before, scheme, cancellationToken).ConfigureAwait(false);
        return result;
    }

    private static HashSet<string> ListFiles(string directory) =>
        Directory.Exists(directory)
            ? new HashSet<string>(Directory.EnumerateFiles(directory), StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Renomeia o instalador recém-baixado pelo esquema escolhido. Só age quando há exatamente um arquivo novo (fora
    /// manifestos YAML) e nunca sobrescreve outro: em qualquer dúvida o nome do WinGet fica como está.
    /// </summary>
    private async Task RenameDownloadedAsync(PackageIdentity identity, string directory, HashSet<string> before,
        InstallerNameScheme scheme, CancellationToken cancellationToken)
    {
        var added = ListFiles(directory).Where(f => !before.Contains(f)
            && !f.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)).ToList();
        if (added.Count != 1)
            return;

        var details = await GetDetailsAsync(identity, cancellationToken).ConfigureAwait(false);
        var target = Path.Combine(directory, InstallerFileNaming.Build(
            Path.GetFileName(added[0]), details.Value?.Name, identity.PackageId, details.Value?.Version, details.Value?.InstallerType, scheme));
        if (File.Exists(target) || string.Equals(target, added[0], StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            File.Move(added[0], target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // O instalador já foi baixado: falhar ao renomear mantém o nome original, sem perder o arquivo.
        }
    }

    public Task<OperationResult<IReadOnlyList<string>>> ListVersionsAsync(PackageIdentity identity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return identity.ProviderId == Id
            ? _catalog.ListVersionsAsync(identity.PackageId, cancellationToken)
            : Task.FromResult(OperationResults.Fail<IReadOnlyList<string>>(OperationErrorCode.InvalidArgument, "O pacote não pertence ao provedor WinGet."));
    }

    public Task<OperationResult<IReadOnlyList<PackageSource>>> GetSourcesAsync(CancellationToken cancellationToken = default) =>
        _catalog.ListSourcesAsync(cancellationToken);

    public Task<OperationResult> AddSourceAsync(string name, string url, CancellationToken cancellationToken = default) =>
        _catalog.AddSourceAsync(name, url, null, cancellationToken);

    public Task<OperationResult> RemoveSourceAsync(string name, CancellationToken cancellationToken = default) =>
        _catalog.RemoveSourceAsync(name, cancellationToken);

    public Task<OperationResult> ResetSourcesAsync(CancellationToken cancellationToken = default) =>
        _catalog.ResetSourcesAsync(cancellationToken);

    public OperationResult<string> BuildInstallCommand(InstallRequest request, bool update)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Manual(update ? WinGetInstallAction.Upgrade : WinGetInstallAction.Install, request.Identity,
            update ? PackageScope.Default : request.Scope, request.Silent, request.Version, request.CustomArguments, request.Force,
            extra: WinGetInstaller.OptionArguments(request));
    }

    public OperationResult<string> BuildUninstallCommand(UninstallRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Manual(WinGetInstallAction.Uninstall, request.Identity, request.Scope, request.Silent,
            purge: request.RemoveData, extra: request.ExtraArguments);
    }

    private static OperationResult<string> Manual(WinGetInstallAction action, PackageIdentity identity, PackageScope scope,
        bool silent, string? version = null, string? customArguments = null, bool force = false, bool purge = false,
        IReadOnlyList<string>? extra = null)
    {
        if (!IsWinGet(identity) || identity.PackageId.Trim() is "" or ['-', ..])
            return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "O pacote não pertence ao provedor WinGet.");

        var arguments = WinGetInstaller.BuildArguments(action, identity, scope, silent, version, customArguments, force);
        if (purge)
            arguments = [.. arguments, "--purge"];
        return ManualCommandLine.Format("winget", [.. arguments, .. extra ?? []]);
    }

    /// <summary>Installs a package. Skips the work when the same package (and requested version) is already installed.</summary>
    public async Task<OperationResult> InstallAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsWinGet(request.Identity))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O pacote não pertence ao provedor WinGet.");

        var executable = await ResolveExecutableAsync(cancellationToken).ConfigureAwait(false);
        if (executable.Value is null)
            return FailFrom(executable);

        // A failed listing (for example under SYSTEM, where the MSIX client is unavailable) must not block the install.
        var installed = await GetInstalledAsync(cancellationToken).ConfigureAwait(false);
        if (installed.Value is { } current && IsAlreadySatisfied(current, request.Identity, request.Version))
            return OperationResult.Ok($"'{request.Identity.PackageId}' já está instalado.");

        var scoped = request with { Scope = ResolveScope(request.Scope) };
        return Complete(await _installer.InstallAsync(scoped, executable.Value, progress, cancellationToken).ConfigureAwait(false));
    }

    public async Task<OperationResult> UpgradeAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsWinGet(request.Identity))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O pacote não pertence ao provedor WinGet.");

        var executable = await ResolveExecutableAsync(cancellationToken).ConfigureAwait(false);
        if (executable.Value is null)
            return FailFrom(executable);

        // Nunca "--scope" ao atualizar: o filtro esconde a cópia instalada no outro escopo (APPINSTALLER_CLI_ERROR_NO_APPLICATIONS_FOUND).
        var scoped = request with { Scope = PackageScope.Default };
        if (await IsMachineWideAsync(request.Identity, cancellationToken).ConfigureAwait(false))
            scoped = scoped with { RunElevated = true };
        return Complete(await _installer.UpgradeAsync(scoped, executable.Value, progress, cancellationToken).ConfigureAwait(false));
    }

    public async Task<OperationResult> UninstallAsync(
        UninstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsWinGet(request.Identity))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O pacote não pertence ao provedor WinGet.");

        var executable = await ResolveExecutableAsync(cancellationToken).ConfigureAwait(false);
        if (executable.Value is null)
            return FailFrom(executable);

        var scoped = request with { Scope = ResolveScope(request.Scope) };
        if (scoped.Scope == PackageScope.Default && await IsMachineWideAsync(request.Identity, cancellationToken).ConfigureAwait(false))
            scoped = scoped with { RunElevated = true };
        return Complete(await _installer.UninstallAsync(scoped, executable.Value, progress, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Chooses the executable for mutating operations: <c>pinget.exe</c> under SYSTEM, <c>winget.exe</c> when registered,
    /// otherwise the verified <c>pinget.exe</c> fallback.
    /// </summary>
    private async Task<OperationResult<string>> ResolveExecutableAsync(CancellationToken cancellationToken)
    {
        var privilege = _environment.GetCurrent().Privilege;
        if (privilege == PrivilegeLevel.System)
        {
            var pinget = await _client.ResolvePingetAsync(cancellationToken).ConfigureAwait(false);
            return pinget.Value is { } portable
                ? OperationResults.Ok(portable.ExecutablePath)
                : OperationResults.Fail<string>(OperationErrorCode.ProviderUnavailable,
                    "Em SYSTEM, o pinget.exe precisa estar em Tools/pinget com SHA-256 válido.");
        }

        if (CustomExecutable is not null
            && await CustomExecutable(cancellationToken).ConfigureAwait(false) is { } custom)
            return OperationResults.Ok(custom);

        if (PreferPinget?.Invoke() == true
            && (await _client.ResolvePingetAsync(cancellationToken).ConfigureAwait(false)).Value is { } preferred)
            return OperationResults.Ok(preferred.ExecutablePath);

        if (_client.ResolveWinGetExecutable() is { } alias)
            return OperationResults.Ok(alias);

        var fallback = await _client.ResolvePingetAsync(cancellationToken).ConfigureAwait(false);
        return fallback.Value is { } fallbackTool
            ? OperationResults.Ok(fallbackTool.ExecutablePath)
            : OperationResults.Fail<string>(OperationErrorCode.ProviderUnavailable,
                "winget.exe não está registrado para este usuário e pinget.exe está indisponível.");
    }

    /// <summary>Under SYSTEM every install is machine-scoped, because there is no user profile to install into.</summary>
    private PackageScope ResolveScope(PackageScope requested)
    {
        if (requested != PackageScope.Default)
            return requested;

        return _environment.GetCurrent().Privilege == PrivilegeLevel.System
            ? PackageScope.Machine
            : PackageScope.Default;
    }

    /// <summary>
    /// A package installed for all users is changed through the elevator, so its installer or uninstaller never raises
    /// its own UAC prompt. No <c>--scope</c> is added: WinGet keeps choosing the installed copy.
    /// </summary>
    private async Task<bool> IsMachineWideAsync(PackageIdentity identity, CancellationToken cancellationToken)
    {
        var installed = await GetInstalledAsync(cancellationToken).ConfigureAwait(false);
        var name = installed.Value?.FirstOrDefault(package =>
            string.Equals(package.Identity.PackageId, identity.PackageId, StringComparison.OrdinalIgnoreCase))?.Name;
        return _inventory.IsMachineWide(identity.PackageId, name);
    }

    private OperationResult Complete(OperationResult result)
    {
        if (result.IsSuccess)
            InvalidateSnapshot();
        return result;
    }

    private static bool IsWinGet(PackageIdentity identity) =>
        string.Equals(identity.ProviderId, Id, StringComparison.OrdinalIgnoreCase);

    private static OperationResult FailFrom(OperationResult<string> resolved) =>
        OperationResult.Fail(resolved.ErrorCode, resolved.Message ?? "Nenhum executável do WinGet disponível.", resolved.NativeExitCode);
}
