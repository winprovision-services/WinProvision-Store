using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Engine.Base;
using WinProvision.Providers.Chocolatey.Bootstrap;
using WinProvision.Providers.Chocolatey.Catalog;
using WinProvision.Providers.Chocolatey.Installer;
using WinProvision.Providers.Chocolatey.Interop;
using WinProvision.Providers.Chocolatey.Inventory;

namespace WinProvision.Providers.Chocolatey.Orchestrator;

/// <summary>
/// The only public entry point of the Chocolatey domain (<see cref="IPackageProvider"/>). It coordinates the Bootstrap,
/// Catalog, Inventory and Installer specialists. The specialists never reference each other.
/// <list type="bullet">
/// <item>Every mutating call first ensures <c>choco.exe</c> exists: a missing install is provisioned automatically through the Bootstrap.</item>
/// <item>Install skips a package that is already installed (at the requested version, when one is given).</item>
/// <item>Installed listings are cached in the shared snapshot and invalidated after every mutation.</item>
/// </list>
/// </summary>
public sealed class ChocolateyOrchestrator : PackageProviderBase, IPackageProvider
{
    public const string Id = ChocolateyIdentity.ProviderId;

    private readonly ChocolateyBootstrap _bootstrap;
    private readonly ChocolateyCatalog _catalog;
    private readonly ChocolateyInventory _inventory;
    private readonly ChocolateyInstaller _installer;

    public ChocolateyOrchestrator(
        ChocolateyBootstrap bootstrap,
        ChocolateyCatalog catalog,
        ChocolateyInventory inventory,
        ChocolateyInstaller installer,
        TimeSpan? snapshotTtl = null,
        TimeProvider? clock = null)
        : base(Id, snapshotTtl, clock)
    {
        _bootstrap = bootstrap ?? throw new ArgumentNullException(nameof(bootstrap));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _installer = installer ?? throw new ArgumentNullException(nameof(installer));
    }

    public async Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        var probe = await _bootstrap.ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (probe.Value is null)
        {
            SetHealth(ProviderHealth.Unavailable);
            return OperationResults.Fail<bool>(probe.ErrorCode, probe.Message ?? "Falha ao sondar o Chocolatey.", probe.NativeExitCode);
        }

        SetHealth(probe.Value.IsUsable ? ProviderHealth.Healthy : ProviderHealth.Unavailable);
        return OperationResults.Ok(probe.Value.IsUsable, probe.Value.Health.ToString());
    }

    /// <summary>Makes Chocolatey usable through the Bootstrap specialist.</summary>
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

    public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetUpgradesAsync(CancellationToken cancellationToken = default) =>
        _inventory.ListUpgradesAsync(cancellationToken);

    /// <summary>Installs a package. Skips the work when the same package (and version, if given) is already installed.</summary>
    public async Task<OperationResult> InstallAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Guard(request.Identity) is { } blocked)
            return blocked;

        var ready = await EnsureAvailableAsync(progress, cancellationToken).ConfigureAwait(false);
        if (!ready.IsSuccess)
            return ready;

        // A failed listing must not block the install: choco's listing is only an optimisation here.
        var installed = await GetInstalledAsync(cancellationToken).ConfigureAwait(false);
        if (installed.Value is { } current && IsAlreadySatisfied(current, request.Identity, request.Version))
            return OperationResult.Ok($"'{request.Identity.PackageId}' já está instalado.");

        return Complete(await _installer.InstallAsync(request, progress, cancellationToken).ConfigureAwait(false));
    }

    public async Task<OperationResult> UpgradeAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Guard(request.Identity) is { } blocked)
            return blocked;

        var ready = await EnsureAvailableAsync(progress, cancellationToken).ConfigureAwait(false);
        if (!ready.IsSuccess)
            return ready;

        return Complete(await _installer.UpgradeAsync(request, progress, cancellationToken).ConfigureAwait(false));
    }

    public async Task<OperationResult> UninstallAsync(
        UninstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Guard(request.Identity) is { } blocked)
            return blocked;

        var ready = await EnsureAvailableAsync(progress, cancellationToken).ConfigureAwait(false);
        if (!ready.IsSuccess)
            return ready;

        return Complete(await _installer.UninstallAsync(request, progress, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Auto-bootstrap: returns success immediately when choco is present, otherwise provisions it first.</summary>
    private async Task<OperationResult> EnsureAvailableAsync(IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var probe = await _bootstrap.ProbeAsync(cancellationToken).ConfigureAwait(false);
        if (probe.Value is { IsUsable: true })
            return OperationResult.Ok();

        return await ProvisionAsync(progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks that the request belongs to this provider before any work starts.</summary>
    private static OperationResult? Guard(PackageIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (!string.Equals(identity.ProviderId, Id, StringComparison.OrdinalIgnoreCase))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O pacote não pertence ao provedor Chocolatey.");

        return null;
    }

    private OperationResult Complete(OperationResult result)
    {
        if (result.IsSuccess)
            InvalidateSnapshot();

        return result;
    }
}
