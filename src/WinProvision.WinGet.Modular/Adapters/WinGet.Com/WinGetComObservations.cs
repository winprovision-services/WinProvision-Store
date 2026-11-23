using System.Text.Json;
using Microsoft.Management.Deployment;
using Windows.Foundation;
using WinProvision.Packages.Contracts;

namespace WinProvision.Adapters.WinGet.Com;

public abstract partial class WinGetComApiAdapterBase
{
    // PackageManagerSettings is exposed only in-process in the pinned PackageManager.idl.
    private static readonly WinGetComClass SettingsClass = new(
        Guid.Empty, new("6C94CE36-102F-5587-9E08-FDB5DBD6F7FE"), new("80CF9D63-5505-4342-B9B4-BB87895CA8BB"));

    private PackageApiResult RunSettings(PackageApiRequest request, Action markSubmitted)
    {
        if (_activator is WinGetOutOfProcessComActivator)
            return new(0, string.Empty, 0, Category: PackageResultCategory.UnsupportedOption,
                OperationStarted: PackageOperationStarted.No);

        PackageManagerSettings settings = _activator.Activate<PackageManagerSettings>(SettingsClass);
        if (request.Action == "read")
        {
            var data = new SettingsData(settings.CanUnloadPreference, settings.TerminationSignalMonitoring);
            return new(0, string.Empty, 0, JsonSerializer.Serialize(data, PackageResultDataContext.Default.SettingsData),
                Category: PackageResultCategory.Success, OperationStarted: PackageOperationStarted.Yes);
        }

        IReadOnlyList<PackageOption> options = request.Options ?? [];
        bool changed = false;
        foreach (PackageOption option in options)
        {
            markSubmitted();
            bool accepted = true;
            switch (option.Name.ToLowerInvariant())
            {
                case "caller-identifier": accepted = settings.SetCallerIdentifier(option.Value); break;
                case "state-identifier": accepted = settings.SetStateIdentifier(option.Value); break;
                case "user-settings": accepted = settings.SetUserSettings(option.Value); break;
                case "can-unload": settings.CanUnloadPreference = ReadBoolean(option.Value); break;
                case "monitor-termination": settings.TerminationSignalMonitoring = ReadBoolean(option.Value); break;
            }

            if (!accepted)
                return new(0, string.Empty, 0, Category: PackageResultCategory.InvalidRequest,
                    OperationStarted: changed ? PackageOperationStarted.Yes : PackageOperationStarted.No);
            changed = true;
        }

        return new(0, string.Empty, 0, Category: PackageResultCategory.Success,
            OperationStarted: changed ? PackageOperationStarted.Yes : PackageOperationStarted.No);
    }

    private static async ValueTask<PackageApiResult> ObserveProgressAsync(PackageManager manager, CatalogPackage package,
        PackageCatalogInfo source, PackageApiRequest request, IProgress<PackageProgress>? progress,
        CancellationToken cancellationToken)
    {
        switch (request.Action)
        {
            case "install-progress":
            {
                var operation = manager.GetInstallProgress(package, source);
                InstallResult result = await ObserveAsync(operation, update => progress?.Report(new(request.Operation,
                    update.State == PackageInstallProgressState.Downloading ? PackageProgressPhase.Download : PackageProgressPhase.Install,
                    update.BytesDownloaded, update.BytesRequired, update.DownloadProgress * 100)), cancellationToken).ConfigureAwait(false);
                return new((int)result.Status, result.Status.ToString(), result.ExtendedErrorCode?.HResult ?? 0,
                    RebootRequired: result.RebootRequired, StatusDomain: PackageApiStatusDomain.InstallResult,
                    OperationStarted: PackageOperationStarted.Yes);
            }
            case "uninstall-progress":
            {
                var operation = manager.GetUninstallProgress(package, source);
                UninstallResult result = await ObserveAsync(operation, update => progress?.Report(new(request.Operation,
                    PackageProgressPhase.Install, Percentage: update.UninstallationProgress * 100)), cancellationToken).ConfigureAwait(false);
                return new((int)result.Status, result.Status.ToString(), result.ExtendedErrorCode?.HResult ?? 0,
                    RebootRequired: result.RebootRequired, StatusDomain: PackageApiStatusDomain.UninstallResult,
                    OperationStarted: PackageOperationStarted.Yes);
            }
            default:
            {
                var operation = manager.GetDownloadProgress(package, source);
                DownloadResult result = await ObserveAsync(operation, update => progress?.Report(new(request.Operation,
                    PackageProgressPhase.Download, update.BytesDownloaded, update.BytesRequired, update.DownloadProgress * 100)),
                    cancellationToken).ConfigureAwait(false);
                return new((int)result.Status, result.Status.ToString(), result.ExtendedErrorCode?.HResult ?? 0,
                    StatusDomain: PackageApiStatusDomain.DownloadResult, OperationStarted: PackageOperationStarted.Yes);
            }
        }
    }

    private static async Task<TResult> ObserveAsync<TResult, TProgress>(IAsyncOperationWithProgress<TResult, TProgress> operation,
        Action<TProgress> report, CancellationToken cancellationToken)
    {
        operation.Progress = (_, update) => report(update);
        try
        {
            // PackageManager::GetInstallProgress/GetUninstallProgress may propagate cancellation to the queued operation.
            return await operation.AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            operation.Progress = null;
        }
    }

    private sealed record SettingsData(bool CanUnloadPreference, bool TerminationSignalMonitoring);
}
