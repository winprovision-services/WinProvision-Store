using WinProvision.Contracts.Bootstrap;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;

namespace WinProvision.Engine.Base.PowerShell;

/// <summary>
/// Shared coordination of one PowerShell edition: the only place where its Bootstrap, Catalog, Inventory and Installer
/// meet. Each edition's <c>*.Orchestrator</c> derives from it with its own specialists.
/// </summary>
public abstract class PowerShellModuleOrchestrator : PackageProviderBase, IPackageProvider, IPackageSourceProvider,
    IPackageDetailsProvider, IPackageLocationProvider, IPackageManagerInfoProvider, IPackageManualCommandProvider, IPackageReleaseDateSupport
{
    /// <summary>A PowerShell Gallery informa <c>Published</c> para todos os módulos.</summary>
    public ReleaseDateSupport ReleaseDateSupport => ReleaseDateSupport.Yes;

    private readonly IEngineBootstrap _bootstrap;
    private readonly PowerShellHost _host;
    private readonly PowerShellGalleryCatalog _catalog;
    private readonly PowerShellModuleInventory _inventory;
    private readonly PowerShellModuleInstaller _installer;
    private readonly string _modulesFolder;

    protected PowerShellModuleOrchestrator(
        string providerId,
        string modulesFolder,
        IEngineBootstrap bootstrap,
        PowerShellHost host,
        PowerShellGalleryCatalog catalog,
        PowerShellModuleInventory inventory,
        PowerShellModuleInstaller installer)
        : base(providerId)
    {
        _modulesFolder = modulesFolder;
        _bootstrap = bootstrap ?? throw new ArgumentNullException(nameof(bootstrap));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _installer = installer ?? throw new ArgumentNullException(nameof(installer));
    }

    public async Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        var health = await _bootstrap.CheckHealthAsync(cancellationToken).ConfigureAwait(false);
        SetHealth(health.IsSuccess && health.Value ? ProviderHealth.Healthy : ProviderHealth.Unavailable);
        return health;
    }

    public async Task<OperationResult> ProvisionAsync(IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var result = await _bootstrap.ProvisionAsync(progress, cancellationToken).ConfigureAwait(false);
        InvalidateSnapshot();
        return result;
    }

    public async Task<ManagerExecutableInfo> GetManagerInfoAsync(CancellationToken cancellationToken = default)
    {
        if (_host.ResolveExecutable() is not { } path)
            return new ManagerExecutableInfo(null, string.Empty);

        var run = await _host.RunAsync("$PSVersionTable.PSVersion.ToString()", cancellationToken).ConfigureAwait(false);
        return new ManagerExecutableInfo(path, run.Value is { Succeeded: true } output ? output.StandardOutput.Trim() : string.Empty);
    }

    public Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(string query, int limit = 25, CancellationToken cancellationToken = default) =>
        _host.ResolveExecutable() is null
            ? Task.FromResult(OperationResults.Fail<IReadOnlyList<PackageSearchResult>>(OperationErrorCode.ProviderUnavailable, "O PowerShell não está instalado."))
            : _catalog.SearchAsync(query, limit, cancellationToken);

    public async Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetInstalledAsync(CancellationToken cancellationToken = default)
    {
        if (InstalledSnapshot.TryGet(out var cached) && cached is not null)
            return OperationResults.Ok(cached);

        var listing = await _inventory.ListInstalledAsync(cancellationToken).ConfigureAwait(false);
        if (listing.Value is { } installed)
            InstalledSnapshot.Store(installed);
        return listing;
    }

    public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetUpgradesAsync(bool includeUnknown = false, CancellationToken cancellationToken = default) =>
        _inventory.ListUpgradesAsync(cancellationToken);

    public async Task<OperationResult> InstallAsync(InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Guard(request.Identity) is { } blocked)
            return blocked;
        if (await EnsureAvailableAsync(progress, cancellationToken).ConfigureAwait(false) is { IsSuccess: false } unavailable)
            return unavailable;

        var installed = await GetInstalledAsync(cancellationToken).ConfigureAwait(false);
        if (!request.Force && installed.Value is { } current && IsAlreadySatisfied(current, request.Identity, request.Version))
            return OperationResult.Ok($"'{request.Identity.PackageId}' já está instalado.");

        return Complete(await _installer.ExecuteAsync(PowerShellModuleAction.Install, request.Identity, ScopeFor(request.Scope, request.RunElevated, null),
            request.Version, request.CustomArguments, request.Force,
            OptionArguments(PowerShellModuleAction.Install, request), progress, cancellationToken).ConfigureAwait(false));
    }

    public Task<OperationResult> UpgradeAsync(InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(PowerShellModuleAction.Upgrade, request.Identity, request.Scope, request.RunElevated,
            request.CustomArguments, OptionArguments(PowerShellModuleAction.Upgrade, request), progress, cancellationToken);
    }

    public Task<OperationResult> UninstallAsync(UninstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ChangeAsync(PowerShellModuleAction.Uninstall, request.Identity, request.Scope, request.RunElevated,
            null, request.ExtraArguments, progress, cancellationToken, request.Version);
    }

    /// <summary>Updating or removing targets the scope the module was found in, so machine modules get elevation.</summary>
    private async Task<OperationResult> ChangeAsync(PowerShellModuleAction action, PackageIdentity identity, PackageScope scope,
        bool runElevated, string? customArguments, IReadOnlyList<string> extraArguments, IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken, string? version = null)
    {
        if (Guard(identity) is { } blocked)
            return blocked;
        if (await EnsureAvailableAsync(progress, cancellationToken).ConfigureAwait(false) is { IsSuccess: false } unavailable)
            return unavailable;

        var installed = await GetInstalledAsync(cancellationToken).ConfigureAwait(false);
        var found = installed.Value?.FirstOrDefault(package => string.Equals(package.Identity.PackageId, identity.PackageId, StringComparison.OrdinalIgnoreCase));
        var target = identity with { Source = identity.Source ?? found?.Identity.Source };
        return Complete(await _installer.ExecuteAsync(action, target, ScopeFor(scope, runElevated, found?.Scope),
            version, customArguments, false, extraArguments, progress, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Pré-lançamento e verificação do publicador, com o nome que cada edição usa.</summary>
    private List<string> OptionArguments(PowerShellModuleAction action, InstallRequest request)
    {
        List<string> arguments = [];
        var resourceGet = ProviderId == "pwsh";
        if (request.PreRelease)
            arguments.Add(resourceGet ? "-Prerelease" : "-AllowPrerelease");
        if (request.SkipHashCheck && !resourceGet && action == PowerShellModuleAction.Install)
            arguments.Add("-SkipPublisherCheck");
        arguments.AddRange(request.ExtraArguments);
        return arguments;
    }

    private static PackageScope ScopeFor(PackageScope requested, bool runElevated, PackageScope? detected) =>
        requested != PackageScope.Default ? requested
        : runElevated ? PackageScope.Machine
        : detected ?? PackageScope.User;

    private async Task<OperationResult> EnsureAvailableAsync(IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var health = await _bootstrap.CheckHealthAsync(cancellationToken).ConfigureAwait(false);
        return health.IsSuccess && health.Value
            ? OperationResult.Ok()
            : await ProvisionAsync(progress, cancellationToken).ConfigureAwait(false);
    }

    public Task<OperationResult<PackageDetails>> GetDetailsAsync(PackageIdentity identity, CancellationToken cancellationToken = default) =>
        _catalog.GetDetailsAsync(identity, cancellationToken);

    public Task<OperationResult<IReadOnlyList<string>>> ListVersionsAsync(PackageIdentity identity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return _catalog.ListVersionsAsync(identity.PackageId, cancellationToken);
    }

    public Task<OperationResult<IReadOnlyList<PackageSource>>> GetSourcesAsync(CancellationToken cancellationToken = default) =>
        _catalog.ListSourcesAsync(cancellationToken);

    public Task<OperationResult> AddSourceAsync(string name, string url, CancellationToken cancellationToken = default) =>
        _catalog.AddSourceAsync(name, url, cancellationToken);

    public Task<OperationResult> RemoveSourceAsync(string name, CancellationToken cancellationToken = default) =>
        _catalog.RemoveSourceAsync(name, cancellationToken);

    public Task<OperationResult> ResetSourcesAsync(CancellationToken cancellationToken = default) =>
        _catalog.ResetSourcesAsync(cancellationToken);

    public string? FindInstallLocation(PackageIdentity identity, string name, string version)
    {
        ArgumentNullException.ThrowIfNull(identity);
        // GetFileName keeps a listing-provided id from escaping the Modules folder.
        var id = Path.GetFileName(identity.PackageId);
        return new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.ProgramFiles }
            .Select(root => Path.Combine(Environment.GetFolderPath(root), _modulesFolder, "Modules", id))
            .FirstOrDefault(Directory.Exists);
    }

    public OperationResult<string> BuildInstallCommand(InstallRequest request, bool update)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Manual(update ? PowerShellModuleAction.Upgrade : PowerShellModuleAction.Install, request.Identity,
            ScopeFor(request.Scope, request.RunElevated, null), update ? null : request.Version, request.CustomArguments, request.Force,
            OptionArguments(update ? PowerShellModuleAction.Upgrade : PowerShellModuleAction.Install, request));
    }

    public OperationResult<string> BuildUninstallCommand(UninstallRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Manual(PowerShellModuleAction.Uninstall, request.Identity, request.Scope, extra: request.ExtraArguments);
    }

    private OperationResult<string> Manual(PowerShellModuleAction action, PackageIdentity identity, PackageScope scope,
        string? version = null, string? customArguments = null, bool force = false,
        IReadOnlyList<string>? extra = null)
    {
        if (Guard(identity) is { } blocked)
            return OperationResults.Fail<string>(blocked.ErrorCode, blocked.Message ?? "Identidade inválida.");

        var plan = _installer.Plan(action, identity, scope, version, customArguments, force, extra);
        return plan.IsSuccess
            ? ManualCommandLine.Format(plan.Value.Cmdlet, plan.Value.Arguments)
            : OperationResults.Fail<string>(plan.ErrorCode, plan.Message ?? "Pedido inválido.");
    }

    private OperationResult? Guard(PackageIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return string.Equals(identity.ProviderId, ProviderId, StringComparison.OrdinalIgnoreCase)
            ? null
            : OperationResult.Fail(OperationErrorCode.InvalidArgument, $"O pacote não pertence ao provedor '{ProviderId}'.");
    }

    private OperationResult Complete(OperationResult result)
    {
        if (result.IsSuccess)
            InvalidateSnapshot();
        return result;
    }
}
