using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;

namespace WinProvision.Contracts.Providers;

/// <summary>
/// Optional capability: a provider that manages its package sources (repositories/feeds). Implemented by providers
/// that really expose source commands; the CLI checks for it instead of assuming every provider has them.
/// </summary>
public interface IPackageSourceProvider
{
    Task<OperationResult<IReadOnlyList<PackageSource>>> GetSourcesAsync(CancellationToken cancellationToken = default);

    Task<OperationResult> AddSourceAsync(string name, string url, CancellationToken cancellationToken = default);

    Task<OperationResult> RemoveSourceAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>Restores the provider's default sources. Providers without that concept return <see cref="OperationErrorCode.NotSupported"/>.</summary>
    Task<OperationResult> ResetSourcesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Optional capability: detailed metadata for one package, including every version the provider offers.
/// </summary>
public interface IPackageDetailsProvider
{
    Task<OperationResult<PackageDetails>> GetDetailsAsync(PackageIdentity identity, CancellationToken cancellationToken = default);

    /// <summary>Versions available from the provider, in the order the provider reports them (newest first for WinGet).</summary>
    Task<OperationResult<IReadOnlyList<string>>> ListVersionsAsync(PackageIdentity identity, CancellationToken cancellationToken = default);
}

/// <summary>Optional capability: downloads the installer of a package without installing it.</summary>
public interface IPackageInstallerDownloader
{
    Task<OperationResult> DownloadInstallerAsync(PackageIdentity identity, string directory,
        IProgress<OperationProgress>? progress = null, bool skipHashCheck = false, CancellationToken cancellationToken = default);
}

/// <summary>
/// Optional capability: the command a user can type in PowerShell to run an operation by hand. It mirrors what the
/// provider would run, without the elevator. Never executes anything. May read the registry: call off the UI thread.
/// </summary>
public interface IPackageManualCommandProvider
{
    OperationResult<string> BuildInstallCommand(InstallRequest request, bool update);

    OperationResult<string> BuildUninstallCommand(UninstallRequest request);
}

/// <summary>Optional capability: resolves the folder where an installed package lives.</summary>
public interface IPackageLocationProvider
{
    /// <summary>Existing install folder, or null when it cannot be determined. May read the registry: call off the UI thread.</summary>
    string? FindInstallLocation(PackageIdentity identity, string name, string version);
}
