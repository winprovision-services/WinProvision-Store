using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;

namespace WinProvision.Contracts.Providers;

/// <summary>
/// Public entry point exposed by each isolated package provider orchestrator (WinGet, Chocolatey, Store).
/// </summary>
public interface IPackageProvider
{
    string ProviderId { get; }

    Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(
        string query,
        int limit = 25,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetInstalledAsync(
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetUpgradesAsync(
        CancellationToken cancellationToken = default);

    Task<OperationResult> InstallAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<OperationResult> UpgradeAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<OperationResult> UninstallAsync(
        UninstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
