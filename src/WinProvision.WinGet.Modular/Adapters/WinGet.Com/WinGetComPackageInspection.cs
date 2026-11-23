using System.Text.Json;
using Microsoft.Management.Deployment;
using WinProvision.Packages.Contracts;

namespace WinProvision.Adapters.WinGet.Com;

public abstract partial class WinGetComApiAdapterBase
{
    // CatalogPackage::CheckInstalledStatusAsync and PackageVersionInfo::GetApplicableInstaller.
    // https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl
    private async ValueTask<PackageApiResult> InspectPackageAsync(PackageManager manager, PackageCatalogInfo source,
        FindPackagesResult matches, PackageApiRequest request, IProgress<PackageProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (matches.Matches.Count != 1)
            return new((int)matches.Status, matches.Status.ToString(), 0,
                Category: matches.Matches.Count == 0 ? PackageResultCategory.PackageNotFound
                    : PackageResultCategory.AmbiguousMatch,
                OperationStarted: PackageOperationStarted.No);

        CatalogPackage package = matches.Matches[0].CatalogPackage;
        if (request.Action is "install-progress" or "uninstall-progress" or "download-progress")
            return await ObserveProgressAsync(manager, package, source, request, progress, cancellationToken).ConfigureAwait(false);
        if (request.Action is "installed-status" or "installed-status-sync")
        {
            InstalledStatusType[] checks = (request.Options ?? [])
                .Select(option => ReadEnum<InstalledStatusType>(option.Value)).ToArray();
            InstalledStatusType? flags = checks.Length == 0 ? null : checks.Aggregate((left, right) => left | right);
            CheckInstalledStatusResult result = request.Action == "installed-status-sync"
                ? flags is { } syncFlags ? package.CheckInstalledStatus(syncFlags) : package.CheckInstalledStatus()
                : await (flags is { } asyncFlags ? package.CheckInstalledStatusAsync(asyncFlags) : package.CheckInstalledStatusAsync())
                    .AsTask(cancellationToken).ConfigureAwait(false);
            List<InstalledInstallerData> rows = result.PackageInstalledStatus.Select(item =>
                new InstalledInstallerData(ReadInstaller(item.InstallerInfo),
                    item.InstallerInstalledStatus.Select(status =>
                        new InstalledFileData(status.Type.ToString(), status.Path, status.Status?.HResult ?? 0)).ToArray()))
                .ToList();
            return new((int)result.Status, result.Status.ToString(), 0,
                Data: JsonSerializer.Serialize(rows, PackageResultDataContext.Default.ListInstalledInstallerData),
                StatusDomain: PackageApiStatusDomain.CheckInstalledStatusResult, OperationStarted: PackageOperationStarted.Yes);
        }

        PackageVersionInfo? version = HasVersionSelector(request)
            ? SelectPackageVersion(package, request) is { } selected ? package.GetPackageVersionInfo(selected) : null
            : package.DefaultInstallVersion;
        if (version is null)
            return new(0, string.Empty, 0, Category: PackageResultCategory.PackageNotFound,
                OperationStarted: PackageOperationStarted.No);

        if (request.Action == "version-info")
        {
            var info = new VersionInfoData(version.Id, version.DisplayName, version.Version, version.Channel,
                version.Publisher, version.PackageFamilyNames.ToArray(), version.ProductCodes.ToArray());
            return new(0, string.Empty, 0, Data: JsonSerializer.Serialize(info, PackageResultDataContext.Default.VersionInfoData),
                Category: PackageResultCategory.Success, OperationStarted: PackageOperationStarted.Yes);
        }
        if (request.Action == "compare-version")
            return InspectionValue(version.CompareToVersion(ReadOption(request, "compare-to")!).ToString());
        if (request.Action == "metadata")
            return InspectionValue(version.GetMetadata(ReadEnum<PackageVersionMetadataField>(ReadOption(request, "metadata-field")!)));
        if (request.Action == "catalog-metadata")
        {
            string? locale = ReadOption(request, "preferred-locale");
            CatalogPackageMetadata metadata = locale is null ? version.GetCatalogPackageMetadata() : version.GetCatalogPackageMetadata(locale);
            return new(0, string.Empty, 0, Data: SerializeCatalogMetadata(metadata),
                Category: PackageResultCategory.Success, OperationStarted: PackageOperationStarted.Yes);
        }

        InstallOptions options = _activator.Activate<InstallOptions>(InstallOptionsClass);
        ApplyInstallOptions(options, request);
        if (request.Action == "has-installer")
            return new(0, string.Empty, 0, Data: version.HasApplicableInstaller(options) ? "true" : "false",
                Category: PackageResultCategory.Success, OperationStarted: PackageOperationStarted.Yes);
        PackageInstallerInfo? installer = version.GetApplicableInstaller(options);
        if (installer is null)
            return new(0, string.Empty, 0, Category: PackageResultCategory.NoApplicableInstaller,
                OperationStarted: PackageOperationStarted.No);

        return new(0, string.Empty, 0, Category: PackageResultCategory.Success,
            Data: JsonSerializer.Serialize(ReadInstaller(installer), PackageResultDataContext.Default.InstallerData),
            OperationStarted: PackageOperationStarted.Yes);
    }

    private static PackageApiResult InspectionValue(string value) =>
        new(0, string.Empty, 0, Data: JsonSerializer.Serialize(value, PackageResultDataContext.Default.String),
            Category: PackageResultCategory.Success, OperationStarted: PackageOperationStarted.Yes);

    private static InstallerData ReadInstaller(PackageInstallerInfo installer) => new(
        installer.InstallerType.ToString(), installer.NestedInstallerType.ToString(), installer.Architecture.ToString(),
        installer.Scope.ToString(), installer.Locale, installer.ElevationRequirement.ToString());

    private sealed record VersionInfoData(string Id, string Name, string Version, string Channel,
        string Publisher, string[] PackageFamilyNames, string[] ProductCodes);

    private sealed record InstallerData(string Type, string NestedType, string Architecture, string Scope,
        string Locale, string ElevationRequirement);
    private sealed record InstalledInstallerData(InstallerData Installer, IReadOnlyList<InstalledFileData> Statuses);
    private sealed record InstalledFileData(string Type, string Path, int HResult);
}
