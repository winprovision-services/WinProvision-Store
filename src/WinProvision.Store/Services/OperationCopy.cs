using WinProvision.Copy;
using WinProvision.Core.Models;
using WinProvision.Core.Services;

namespace WinProvision.Store.Services;

internal static class OperationCopy
{
    internal static CopyKey Running(OperationKind kind) => new($"operation.{Kind(kind)}.running");
    internal static CopyKey State(OperationState state, OperationKind kind, bool reboot = false) => state switch
    {
        OperationState.Queued or OperationState.Running => Running(kind),
        OperationState.Completed when reboot => new("operation.reboot"),
        OperationState.Completed => new($"operation.{Kind(kind)}.completed"),
        OperationState.Canceled => new("operation.canceled"),
        OperationState.Failed => new("operation.failed"),
        OperationState.Unconfirmed or OperationState.Divergent => new("operation.unconfirmed"),
        OperationState.NotApplicable => new("operation.notApplicable"),
        OperationState.IncompatibleScope => new("operation.installedElsewhere"),
        OperationState.UninstallTargetMismatch or OperationState.UninstallTargetAmbiguous => new("operation.targetUnknown"),
        _ => throw new ArgumentOutOfRangeException(nameof(state))
    };

    internal static CopyKey History(OperationHistoryStatus status, OperationKind kind) => State(status switch
    {
        OperationHistoryStatus.Succeeded => OperationState.Completed,
        OperationHistoryStatus.Failed => OperationState.Failed,
        OperationHistoryStatus.Cancelled => OperationState.Canceled,
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    }, kind);

    internal static CopyKey HistoryType(OperationHistoryType type) => new(type switch
    {
        OperationHistoryType.Install => "history.type.install",
        OperationHistoryType.Update => "history.type.update",
        OperationHistoryType.Uninstall => "history.type.uninstall",
        _ => "history.type.download"
    });

    internal static CopyKey Failure(WingetFailureReason reason) => new(reason switch
    {
        WingetFailureReason.InstallationInProgress => "error.busy",
        WingetFailureReason.FilesInUse => "error.files",
        WingetFailureReason.DiskFull => "error.disk",
        WingetFailureReason.RebootRequiredBeforeInstall => "error.restart",
        WingetFailureReason.UserScopeElevationConflict or WingetFailureReason.ElevationProhibited => "error.normal",
        WingetFailureReason.NoPackageFound or WingetFailureReason.PackageNotInCatalog => "error.notFound",
        WingetFailureReason.ElevationRequired => "error.permission",
        WingetFailureReason.ElevationCanceled or WingetFailureReason.OperationCanceled => "operation.canceled",
        WingetFailureReason.BlockedByPolicy => "error.blocked",
        WingetFailureReason.NoApplicableInstallers => "error.incompatible",
        WingetFailureReason.NoApplicableUpgrade => "operation.notApplicable",
        WingetFailureReason.PackageAgreementsNotAccepted => "error.terms",
        WingetFailureReason.DownloadError => "error.download",
        WingetFailureReason.InstallerHashMismatch => "error.integrity",
        WingetFailureReason.CatalogError => "error.catalog",
        WingetFailureReason.IncompatibleScope => "operation.installedElsewhere",
        WingetFailureReason.UninstallTargetMismatch or WingetFailureReason.UninstallTargetAmbiguous => "operation.targetUnknown",
        WingetFailureReason.Unknown or WingetFailureReason.InternalError or WingetFailureReason.InstallError
            or WingetFailureReason.UninstallCommandFailed => "operation.failed",
        _ => throw new ArgumentOutOfRangeException(nameof(reason))
    });

    internal static CopyKey NetworkFailure() => new("error.network");

    internal static string Batch(ICopyProvider copy, IEnumerable<OperationItem> items)
    {
        int completed = 0;
        int failures = 0;
        foreach (OperationItem item in items)
        {
            if (item.State == OperationState.Completed) completed++;
            if (item.State == OperationState.Failed) failures++;
        }

        string summary = copy.Plural(new("notification.batch.completed"), completed);
        return failures == 0 ? summary : copy.Get(new("notification.batch.failures"),
            CopyArgument.Text("completed", summary), CopyArgument.Number("failures", failures));
    }

    private static string Kind(OperationKind kind) => kind switch
    {
        OperationKind.Install => "install",
        OperationKind.Update => "update",
        OperationKind.Uninstall => "uninstall",
        OperationKind.Download => "download",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
