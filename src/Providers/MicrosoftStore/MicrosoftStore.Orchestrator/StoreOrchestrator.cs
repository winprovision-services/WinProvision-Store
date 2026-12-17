using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Core.Elevation;
using WinProvision.Engine.Base;
using WinProvision.Providers.MicrosoftStore.Bootstrap;
using WinProvision.Providers.MicrosoftStore.Catalog;
using WinProvision.Providers.MicrosoftStore.Installer;
using WinProvision.Providers.MicrosoftStore.Interop;
using WinProvision.Providers.MicrosoftStore.Inventory;

namespace WinProvision.Providers.MicrosoftStore.Orchestrator;

/// <summary>
/// The only public entry point of the Microsoft Store domain (<see cref="IPackageProvider"/>). It coordinates the
/// Bootstrap, Catalog, Inventory and Installer specialists and the shared identity map. The specialists never reference each other.
/// <list type="bullet">
/// <item>Store operations run only in a user session. Under <c>NT AUTHORITY\SYSTEM</c> they fail with
/// <see cref="OperationErrorCode.SessionNotInteractive"/> so the caller defers them to FirstLogon.</item>
/// <item>Uninstall removes the app's MSIX package through the Installer, using the package family learned by the identity map or the AppX index.</item>
/// </list>
/// Installed-package listings are cached in the shared snapshot and invalidated after every mutation.
/// </summary>
public sealed class StoreOrchestrator : PackageProviderBase, IPackageProvider, IPackageDetailsProvider, IPackageLocationProvider, IPackageManagerInfoProvider, IPackageManualCommandProvider
{
    public const string Id = StoreIdentity.ProviderId;

    private readonly StoreClient _client;
    private readonly StoreBootstrap _bootstrap;
    private readonly StoreCatalog _catalog;
    private readonly StoreInventory _inventory;
    private readonly StoreInstaller _installer;
    private readonly StoreIdentityMap _identities;
    private readonly InstalledAppxIndex _appx;
    private readonly IExecutionEnvironment _environment;
    private readonly StoreProductIdLookup? _productIds;

    public StoreOrchestrator(
        StoreClient client,
        StoreBootstrap bootstrap,
        StoreCatalog catalog,
        StoreInventory inventory,
        StoreInstaller installer,
        StoreIdentityMap identities,
        InstalledAppxIndex appx,
        IExecutionEnvironment environment,
        TimeSpan? snapshotTtl = null,
        TimeProvider? clock = null,
        StoreProductIdLookup? productIds = null)
        : base(Id, snapshotTtl, clock)
    {
        _productIds = productIds;
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _bootstrap = bootstrap ?? throw new ArgumentNullException(nameof(bootstrap));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _installer = installer ?? throw new ArgumentNullException(nameof(installer));
        _identities = identities ?? throw new ArgumentNullException(nameof(identities));
        _appx = appx ?? throw new ArgumentNullException(nameof(appx));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
    }

    public async Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        var probe = await _bootstrap.ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (probe.Value is null)
        {
            SetHealth(ProviderHealth.Unavailable);
            return OperationResults.Fail<bool>(probe.ErrorCode, probe.Message ?? "Falha ao sondar a Microsoft Store.", probe.NativeExitCode);
        }

        SetHealth(probe.Value.IsUsable ? ProviderHealth.Healthy : ProviderHealth.Unavailable);
        return OperationResults.Ok(probe.Value.IsUsable, probe.Value.Health.ToString());
    }

    public async Task<ManagerExecutableInfo> GetManagerInfoAsync(CancellationToken cancellationToken = default)
    {
        if (_client.ResolveStoreExecutable() is not { } path)
            return new ManagerExecutableInfo(null, string.Empty);

        var run = await _client.RunStoreAsync(["--version"], null, cancellationToken).ConfigureAwait(false);
        return new ManagerExecutableInfo(path, run.Value is { Succeeded: true } output ? output.StandardOutput.Trim() : string.Empty);
    }

    /// <summary>Makes the Store usable through the Bootstrap specialist (the repair runs only in a user session).</summary>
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

    /// <summary>Detalhes do produto via <c>store show</c> (aceita Product ID ou package family name).</summary>
    public Task<OperationResult<PackageDetails>> GetDetailsAsync(PackageIdentity identity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return IsStore(identity)
            ? _catalog.ShowAsync(identity.PackageId, cancellationToken)
            : Task.FromResult(OperationResults.Fail<PackageDetails>(OperationErrorCode.InvalidArgument, "O pacote não pertence ao provedor Microsoft Store."));
    }

    /// <summary>A Store só instala a versão mais recente: não há lista de versões.</summary>
    public Task<OperationResult<IReadOnlyList<string>>> ListVersionsAsync(PackageIdentity identity, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResults.Ok<IReadOnlyList<string>>([]));

    public string? FindInstallLocation(PackageIdentity identity, string name, string version)
    {
        string[] families = StoreIdentity.IsPackageFamilyName(identity.PackageId) ? [identity.PackageId] : [];
        var location = _appx.Find(families, name, version)?.InstallLocation;
        return Directory.Exists(location) ? location : null;
    }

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
    /// The Store has no "include unknown" flag (<c>store updates</c> has none), so <paramref name="includeUnknown"/>
    /// is accepted for the contract and ignored on purpose.
    /// </summary>
    public async Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetUpgradesAsync(
        bool includeUnknown = false,
        CancellationToken cancellationToken = default)
    {
        var listing = await _inventory.ListUpgradesAsync(cancellationToken).ConfigureAwait(false);
        if (listing.Value is not { Count: > 0 } upgrades || _productIds is null)
            return listing;

        // "store updates" lista só o nome; o Product ID vem do catálogo pelo package family do app (como no UniGetUI).
        var resolved = await Task.WhenAll(upgrades.Select(package => WithProductIdAsync(package, cancellationToken))).ConfigureAwait(false);
        return OperationResults.Ok<IReadOnlyList<InstalledPackage>>(resolved);
    }

    private async Task<InstalledPackage> WithProductIdAsync(InstalledPackage package, CancellationToken cancellationToken)
    {
        if (StoreIdentity.IsProductId(package.Identity.PackageId))
            return package;

        var id = package.Identity.PackageId;
        var family = StoreIdentity.IsPackageFamilyName(id)
            ? id
            : _appx.Find([], package.Name, package.InstalledVersion)?.FamilyName;
        if (family is null)
            return package;

        var productId = await _productIds!.LookupAsync(family, cancellationToken).ConfigureAwait(false);
        if (productId is null)
            return package;

        _identities.RememberFamily(family, productId);
        return package with { Identity = new PackageIdentity(StoreIdentity.ProviderId, productId) };
    }

    public OperationResult<string> BuildInstallCommand(InstallRequest request, bool update)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Identity.PackageId.Trim();
        if (!IsStore(request.Identity) || id is "" or ['-', ..])
            return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "O pacote não pertence ao provedor Microsoft Store.");
        if (RejectUnsupportedOptions(request.Scope, request.Version) is { } unsupported)
            return OperationResults.Fail<string>(unsupported.ErrorCode, unsupported.Message ?? "Opção não suportada.");

        var target = update && StoreIdentity.IsProductId(id) ? _identities.FamilyForProductId(id) ?? id : id;
        return ManualCommandLine.Format("store", update ? ["update", target, "--apply"] : ["install", id]);
    }

    public OperationResult<string> BuildUninstallCommand(UninstallRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsStore(request.Identity))
            return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "O pacote não pertence ao provedor Microsoft Store.");

        return FindMsix(request.Identity.PackageId.Trim()) is { } msix
            ? ManualCommandLine.Format("Remove-AppxPackage", ["-Package", msix.FullName])
            : OperationResults.Fail<string>(OperationErrorCode.PackageNotFound, NotMsixMessage(request.Identity.PackageId.Trim()));
    }

    private InstalledAppxPackage? FindMsix(string productId)
    {
        _appx.Invalidate();
        string? family = _identities.FamilyForProductId(productId)
            ?? (StoreIdentity.IsPackageFamilyName(productId) ? productId : null);
        return family is null ? null : _appx.Find([family], null, null);
    }

    private static string NotMsixMessage(string productId) =>
        $"'{productId}' não é um pacote MSIX instalado para este usuário. Apps Win32 da Microsoft Store não podem ser removidos por aqui; use as Configurações do Windows.";

    /// <summary>Installs a Store product. Skips the work when the same product is already installed.</summary>
    public async Task<OperationResult> InstallAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Guard(request.Identity, requiresCli: true) is { } blocked)
            return blocked;
        if (RejectUnsupportedOptions(request.Scope, request.Version) is { } unsupported)
            return unsupported;

        // A failed listing must not block the install; the Store CLI may be slow or unavailable for the listing alone.
        var installed = await GetInstalledAsync(cancellationToken).ConfigureAwait(false);
        if (installed.Value is { } current && IsAlreadySatisfied(current, request.Identity))
            return OperationResult.Ok($"'{request.Identity.PackageId}' já está instalado.");

        return Complete(await _installer.InstallAsync(request.Identity.PackageId, progress, cancellationToken).ConfigureAwait(false));
    }

    public async Task<OperationResult> UpgradeAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Guard(request.Identity, requiresCli: true) is { } blocked)
            return blocked;
        if (RejectUnsupportedOptions(request.Scope, request.Version) is { } unsupported)
            return unsupported;

        var target = await ResolveUpdateTargetAsync(request.Identity.PackageId.Trim(), cancellationToken).ConfigureAwait(false);
        return Complete(await _installer.UpdateAsync(target, progress, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// O que <c>store update</c> aceita: o package family name de um app MSIX (o Product ID dele é recusado com
    /// "Could not find installed product metadata"), como no GetUpdateTarget do UniGetUI. Apps Win32 (<c>XP...</c>)
    /// e ids já em família seguem como estão. Sem família conhecida, <c>store show</c> a descobre.
    /// </summary>
    private async Task<string> ResolveUpdateTargetAsync(string id, CancellationToken cancellationToken)
    {
        if (!StoreIdentity.IsProductId(id) || id.StartsWith("XP", StringComparison.OrdinalIgnoreCase))
            return id;

        if (_identities.FamilyForProductId(id) is { } known)
            return known;

        await _catalog.ShowAsync(id, cancellationToken).ConfigureAwait(false);
        return _identities.FamilyForProductId(id) ?? id;
    }

    /// <summary>
    /// Uninstalls a Store app by removing its MSIX package for the current user. A Win32 Store app has no package
    /// to remove, so it fails with an explanation instead.
    /// </summary>
    public async Task<OperationResult> UninstallAsync(
        UninstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Guard(request.Identity, requiresCli: false) is { } blocked)
            return blocked;

        var productId = request.Identity.PackageId.Trim();
        var msix = FindMsix(productId);
        if (msix is null)
            return OperationResult.Fail(OperationErrorCode.PackageNotFound, NotMsixMessage(productId));

        return Complete(await _installer.UninstallAsync(msix.FullName, progress, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Checks what every mutating call needs before it starts: the right provider, a user session, and the Store CLI when required.</summary>
    private OperationResult? Guard(PackageIdentity identity, bool requiresCli)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (!IsStore(identity))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O pacote não pertence ao provedor Microsoft Store.");

        if (_environment.GetCurrent().Privilege == PrivilegeLevel.System)
        {
            return OperationResult.Fail(
                OperationErrorCode.SessionNotInteractive,
                "A Microsoft Store exige sessão de usuário (SYSTEM/Session 0 não licencia apps); a operação deve ser diferida para FirstLogon.");
        }

        if (requiresCli && _client.ResolveStoreExecutable() is null)
        {
            return OperationResult.Fail(
                OperationErrorCode.ProviderUnavailable,
                "store.exe não está registrado para este usuário; execute ProvisionAsync primeiro.");
        }

        return null;
    }

    /// <summary>The Store CLI installs only for the user and takes no pinned version, so other requests are refused rather than ignored.</summary>
    private static OperationResult? RejectUnsupportedOptions(PackageScope scope, string? version)
    {
        if (scope == PackageScope.Machine)
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "A Microsoft Store instala apenas no escopo do usuário.");

        if (!string.IsNullOrWhiteSpace(version))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "A Microsoft Store não aceita versão fixa.");

        return null;
    }

    private OperationResult Complete(OperationResult result)
    {
        if (result.IsSuccess)
        {
            InvalidateSnapshot();
            _appx.Invalidate();
        }

        return result;
    }

    private static bool IsStore(PackageIdentity identity) =>
        string.Equals(identity.ProviderId, Id, StringComparison.OrdinalIgnoreCase);
}
