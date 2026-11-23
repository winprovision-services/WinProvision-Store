using Microsoft.Management.Deployment;
using WinProvision.Packages.Contracts;

namespace WinProvision.Adapters.WinGet.Com;

public abstract partial class WinGetComApiAdapterBase
{
    // Upstream activation IDs are defined in the InProc DLL manifest and ManagementDeploymentFactory.cs.
    private static readonly WinGetComClass UninstallOptionsClass = new(
        new("E1D9A11E-9F85-4D87-9C17-2B93143ADB8D"), new("3EBC67F0-8339-594B-8A42-F90B69D02BBE"),
        new("869CB959-EB54-425C-A1E4-1A1C291C64E9"));
    private static readonly WinGetComClass RepairOptionsClass = new(
        new("0498F441-3097-455F-9CAF-148F28293865"), new("263F0546-2D7E-53A0-B8D1-75B74817FF18"),
        new("30C024C4-852C-4DD4-9810-1348C51EF9BB"));
    private static readonly WinGetComClass DownloadOptionsClass = new(
        new("4CBABE76-7322-4BE4-9CEA-2589A80682DC"), new("94C92C4B-43F5-5CA3-BBBE-9F432C9546BC"),
        new("4288DF96-FDC9-4B68-B403-193DBBF56A24"));

    private async ValueTask<PackageApiResult> RunAdditionalMutationAsync(PackageManager manager,
        CatalogPackage package, PackageApiRequest request, IProgress<PackageProgress>? progress,
        Action markSubmitted, CancellationToken cancellationToken)
    {
        var options = (request.Options ?? []).ToDictionary(item => item.Name, item => item.Value,
            StringComparer.OrdinalIgnoreCase);
        switch (request.Operation)
        {
            case PackageOperation.Uninstall:
            {
                UninstallOptions uninstall = _activator.Activate<UninstallOptions>(UninstallOptionsClass);
                if (HasVersionSelector(request))
                {
                    PackageVersionId? version = SelectPackageVersion(package, request);
                    if (version is null)
                        return new((int)UninstallResultStatus.InvalidOptions, nameof(UninstallResultStatus.InvalidOptions),
                            0, StatusDomain: PackageApiStatusDomain.UninstallResult, OperationStarted: PackageOperationStarted.No);
                    // The engine receives the version ID; the IDL defines uninstall against InstalledVersion.
                    uninstall.PackageVersionId = version;
                }
                foreach ((string name, string value) in options)
                {
                    switch (name.ToLowerInvariant())
                    {
                        case "scope": uninstall.PackageUninstallScope = ReadEnum<PackageUninstallScope>(value); break;
                        case "uninstall-mode": uninstall.PackageUninstallMode = ReadEnum<PackageUninstallMode>(value); break;
                        case "log": uninstall.LogOutputPath = value; break;
                        case "correlation-data": uninstall.CorrelationData = value; break;
                        case "force": uninstall.Force = ReadBoolean(value); break;
                    }
                }

                markSubmitted();
                var operation = manager.UninstallPackageAsync(package, uninstall);
                operation.Progress = (_, update) => progress?.Report(new(request.Operation,
                    PackageProgressPhase.Install, Percentage: update.UninstallationProgress * 100));
                UninstallResult result = await operation.AsTask(cancellationToken).ConfigureAwait(false);
                return new((int)result.Status, result.Status.ToString(), result.ExtendedErrorCode?.HResult ?? 0,
                    RebootRequired: result.RebootRequired, InstallerErrorCode: result.UninstallerErrorCode,
                    StatusDomain: PackageApiStatusDomain.UninstallResult,
                    OperationStarted: result.Status == UninstallResultStatus.Ok || result.UninstallerErrorCode != 0 ? PackageOperationStarted.Yes
                        : PackageOperationStarted.Unknown);
            }
            case PackageOperation.Repair:
            {
                RepairOptions repair = _activator.Activate<RepairOptions>(RepairOptionsClass);
                if (HasVersionSelector(request))
                {
                    PackageVersionId? version = SelectPackageVersion(package, request);
                    if (version is null)
                        return new((int)RepairResultStatus.InvalidOptions, nameof(RepairResultStatus.InvalidOptions),
                            0, StatusDomain: PackageApiStatusDomain.RepairResult, OperationStarted: PackageOperationStarted.No);
                    // The engine receives the version ID; the IDL defines repair against InstalledVersion.
                    repair.PackageVersionId = version;
                }
                if (ReadAuthentication(request) is { } authentication)
                    repair.AuthenticationArguments = authentication;
                foreach ((string name, string value) in options)
                {
                    switch (name.ToLowerInvariant())
                    {
                        case "scope": repair.PackageRepairScope = ReadEnum<PackageRepairScope>(value); break;
                        case "repair-mode": repair.PackageRepairMode = ReadEnum<PackageRepairMode>(value); break;
                        case "log": repair.LogOutputPath = value; break;
                        case "correlation-data": repair.CorrelationData = value; break;
                        case "force": repair.Force = ReadBoolean(value); break;
                        case "accept-package-agreements": repair.AcceptPackageAgreements = ReadBoolean(value); break;
                        case "allow-hash-mismatch": repair.AllowHashMismatch = ReadBoolean(value); break;
                        case "bypass-store-client-blocked-policy-check": repair.BypassIsStoreClientBlockedPolicyCheck = ReadBoolean(value); break;
                    }
                }

                markSubmitted();
                var operation = manager.RepairPackageAsync(package, repair);
                operation.Progress = (_, update) => progress?.Report(new(request.Operation,
                    PackageProgressPhase.Install, Percentage: update.RepairCompletionProgress * 100));
                RepairResult result = await operation.AsTask(cancellationToken).ConfigureAwait(false);
                return new((int)result.Status, result.Status.ToString(), result.ExtendedErrorCode?.HResult ?? 0,
                    RebootRequired: result.RebootRequired, InstallerErrorCode: result.RepairerErrorCode,
                    StatusDomain: PackageApiStatusDomain.RepairResult,
                    OperationStarted: result.Status == RepairResultStatus.Ok ? PackageOperationStarted.Yes
                        : PackageOperationStarted.Unknown);
            }
            case PackageOperation.Download:
            {
                DownloadOptions download = _activator.Activate<DownloadOptions>(DownloadOptionsClass);
                if (HasVersionSelector(request))
                {
                    PackageVersionId? version = SelectPackageVersion(package, request);
                    if (version is null)
                        return new((int)DownloadResultStatus.NoApplicableInstallers, nameof(DownloadResultStatus.NoApplicableInstallers),
                            0, StatusDomain: PackageApiStatusDomain.DownloadResult, OperationStarted: PackageOperationStarted.No);
                    download.PackageVersionId = version;
                }
                if (ReadAuthentication(request) is { } authentication)
                    download.AuthenticationArguments = authentication;

                foreach ((string name, string value) in options)
                {
                    switch (name.ToLowerInvariant())
                    {
                        case "scope": download.Scope = ReadEnum<PackageInstallScope>(value); break;
                        case "installer-type": download.InstallerType = ReadEnum<PackageInstallerType>(value); break;
                        case "architecture": download.Architecture = ReadEnum<Windows.System.ProcessorArchitecture>(value); break;
                        case "locale": download.Locale = value; break;
                        case "download-directory": download.DownloadDirectory = value; break;
                        case "correlation-data": download.CorrelationData = value; break;
                        case "allow-hash-mismatch": download.AllowHashMismatch = ReadBoolean(value); break;
                        case "skip-dependencies": download.SkipDependencies = ReadBoolean(value); break;
                        case "accept-package-agreements": download.AcceptPackageAgreements = ReadBoolean(value); break;
                        case "skip-microsoft-store-license": download.SkipMicrosoftStoreLicense = ReadBoolean(value); break;
                        case "platform": download.Platform = ReadEnum<WindowsPlatform>(value); break;
                        case "target-os-version": download.TargetOSVersion = value; break;
                    }
                }

                markSubmitted();
                var operation = manager.DownloadPackageAsync(package, download);
                operation.Progress = (_, update) => progress?.Report(new(request.Operation, PackageProgressPhase.Download,
                    update.BytesDownloaded, update.BytesRequired, update.DownloadProgress * 100));
                DownloadResult result = await operation.AsTask(cancellationToken).ConfigureAwait(false);
                return new((int)result.Status, result.Status.ToString(), result.ExtendedErrorCode?.HResult ?? 0,
                    StatusDomain: PackageApiStatusDomain.DownloadResult,
                    OperationStarted: result.Status == DownloadResultStatus.Ok ? PackageOperationStarted.Yes
                        : PackageOperationStarted.Unknown);
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(request));
        }
    }

    private static T ReadEnum<T>(string value) where T : struct, Enum =>
        Enum.TryParse(value, ignoreCase: true, out T parsed) && Enum.IsDefined(parsed)
            && string.Equals(value, parsed.ToString(), StringComparison.OrdinalIgnoreCase)
            ? parsed : throw new ArgumentException(nameof(value));
}
