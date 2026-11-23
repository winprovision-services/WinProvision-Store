using System.Globalization;
using Microsoft.Management.Deployment;
using WinProvision.Packages.Contracts;

namespace WinProvision.Adapters.WinGet.Com;

public abstract partial class WinGetComApiAdapterBase
{
    // Activation IDs come from the App Installer package manifest, the in-process
    // DLL manifest, and the pinned CsWinRT projection.
    private static readonly WinGetComClass AddCatalogOptionsClass = new(
        new("DB9D012D-00D7-47EE-8FB1-606E10AC4F51"), new("C842F9DA-E721-5CDC-938D-4EE84B1EAF68"),
        new("24E6F1FA-E4C3-4ACD-965D-DF213FD58F15"));
    private static readonly WinGetComClass RemoveCatalogOptionsClass = new(
        new("032B1C58-B975-469B-A013-E632B6ECE8D8"), new("D2E0F22A-A5E5-5EA7-9A3B-EF74469BB6D1"),
        new("1125D3A6-E2CE-479A-91D5-71A3F6F8B00B"));
    private static readonly WinGetComClass EditCatalogOptionsClass = new(
        Guid.Empty, new("81F2B672-266B-53C5-AA49-80EEBBDE344B"), new("E8E12FE1-AB77-40C4-A562-E91FB51B4E82"));

    private async ValueTask<PackageApiResult> ChangeCatalogAsync(PackageManager manager, PackageApiRequest request,
        IProgress<PackageProgress>? progress, Action markSubmitted, CancellationToken cancellationToken)
    {
        var values = (request.Options ?? []).ToDictionary(option => option.Name, option => option.Value,
            StringComparer.OrdinalIgnoreCase);
        switch (request.Action)
        {
            case "add":
            {
                AddPackageCatalogOptions options = _activator.Activate<AddPackageCatalogOptions>(AddCatalogOptionsClass);
                options.Name = request.Source;
                options.SourceUri = values["uri"];
                if (values.TryGetValue("type", out string? type)) options.Type = type;
                if (values.TryGetValue("trust-level", out string? trust)) options.TrustLevel = ReadEnum<PackageCatalogTrustLevel>(trust);
                if (values.TryGetValue("header", out string? header)) options.CustomHeader = header;
                if (values.TryGetValue("explicit", out string? explicitValue)) options.Explicit = ReadBoolean(explicitValue);
                if (values.TryGetValue("priority", out string? priority)) options.Priority = int.Parse(priority, CultureInfo.InvariantCulture);
                markSubmitted();
                var operation = manager.AddPackageCatalogAsync(options);
                operation.Progress = (_, percent) => progress?.Report(new(request.Operation, PackageProgressPhase.Download, Percentage: percent));
                AddPackageCatalogResult result = await operation.AsTask(cancellationToken).ConfigureAwait(false);
                return CatalogResult(result.Status, result.Status == AddPackageCatalogStatus.Ok,
                    result.ExtendedErrorCode, PackageApiStatusDomain.AddPackageCatalog);
            }
            case "remove":
            {
                RemovePackageCatalogOptions options = _activator.Activate<RemovePackageCatalogOptions>(RemoveCatalogOptionsClass);
                options.Name = request.Source;
                if (values.TryGetValue("preserve-data", out string? preserve)) options.PreserveData = ReadBoolean(preserve);
                markSubmitted();
                var operation = manager.RemovePackageCatalogAsync(options);
                operation.Progress = (_, percent) => progress?.Report(new(request.Operation, PackageProgressPhase.Install, Percentage: percent));
                RemovePackageCatalogResult result = await operation.AsTask(cancellationToken).ConfigureAwait(false);
                return CatalogResult(result.Status, result.Status == RemovePackageCatalogStatus.Ok,
                    result.ExtendedErrorCode, PackageApiStatusDomain.RemovePackageCatalog);
            }
            case "edit":
            {
                if (_activator is WinGetOutOfProcessComActivator)
                    return new(0, string.Empty, 0, Category: PackageResultCategory.UnsupportedOption,
                        OperationStarted: PackageOperationStarted.No);
                EditPackageCatalogOptions options = _activator.Activate<EditPackageCatalogOptions>(EditCatalogOptionsClass);
                options.Name = request.Source;
                if (values.TryGetValue("explicit", out string? explicitValue)) options.Explicit = ReadBoolean(explicitValue);
                if (values.TryGetValue("priority", out string? priority)) options.Priority = int.Parse(priority, CultureInfo.InvariantCulture);
                markSubmitted();
                EditPackageCatalogResult result = manager.EditPackageCatalog(options);
                return CatalogResult(result.Status, result.Status == EditPackageCatalogStatus.Ok,
                    result.ExtendedErrorCode, PackageApiStatusDomain.EditPackageCatalog);
            }
            case "update":
            {
                PackageCatalogReference? catalog = manager.GetPackageCatalogByName(request.Source);
                if (catalog is null)
                    return new(0, string.Empty, 0, Category: PackageResultCategory.CatalogOrSourceFailure,
                        OperationStarted: PackageOperationStarted.No);
                markSubmitted();
                var operation = catalog.RefreshPackageCatalogAsync();
                operation.Progress = (_, percent) => progress?.Report(new(request.Operation, PackageProgressPhase.Download, Percentage: percent));
                RefreshPackageCatalogResult result = await operation.AsTask(cancellationToken).ConfigureAwait(false);
                return CatalogResult(result.Status, result.Status == RefreshPackageCatalogStatus.Ok,
                    result.ExtendedErrorCode, PackageApiStatusDomain.RefreshPackageCatalog);
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(request));
        }
    }

    private static PackageApiResult CatalogResult<T>(T status, bool success, Exception? error, PackageApiStatusDomain domain)
        where T : struct, Enum => new(Convert.ToInt32(status), status.ToString(), error?.HResult ?? 0,
            StatusDomain: domain, OperationStarted: success ? PackageOperationStarted.Yes : PackageOperationStarted.Unknown);
}
