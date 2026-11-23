using WinProvision.Packages.Contracts;

namespace WinProvision.Orchestration.Packages.Privilege;

public interface IPackageScopePolicy
{
    ValueTask<bool> RequiresElevationAsync(PackageOperationRequest request, PackageInstallerDescriptor? installer,
        CancellationToken cancellationToken);
}

public interface IPackageExecutionPort
{
    ValueTask<PackageExecutionResponse> ExecuteAsync(PackageExecutionRequest request,
        IProgress<PackageExecutionProgress>? progress, CancellationToken cancellationToken);
}
