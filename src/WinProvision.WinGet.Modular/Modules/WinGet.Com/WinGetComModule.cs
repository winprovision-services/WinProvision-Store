using WinProvision.Packages.Contracts;

namespace WinProvision.Modules.WinGet.Com;

public sealed class WinGetComModule(IPackageApiPort api) : IPackageModule
{
    private const string Revision = "000f6b55151cb0f1afd2933bb54c62a4724b9ca8";
    private readonly IPackageApiPort _api = api ?? throw new ArgumentNullException(nameof(api));

    private static readonly IReadOnlyDictionary<PackageOperation, PackageOperationDescriptor> Declared =
        new Dictionary<PackageOperation, PackageOperationDescriptor>
        {
            [PackageOperation.Search] = Describe(PackageOperation.Search, "FindPackagesAsync"),
            [PackageOperation.Show] = Describe(PackageOperation.Show, "PackageCatalog / PackageVersion"),
            [PackageOperation.Install] = Describe(PackageOperation.Install, "InstallPackageAsync"),
            [PackageOperation.Upgrade] = Describe(PackageOperation.Upgrade, "UpgradePackageAsync"),
            [PackageOperation.Uninstall] = Describe(PackageOperation.Uninstall, "UninstallPackageAsync"),
            [PackageOperation.Download] = Describe(PackageOperation.Download, "DownloadPackageAsync"),
            [PackageOperation.Repair] = Describe(PackageOperation.Repair, "RepairPackageAsync")
        };

    public PackageModuleDescriptor Descriptor { get; } = new("packages", Declared.Values.ToArray());

    public async ValueTask<PackageOperationResult> ExecuteAsync(PackageOperationRequest request,
        IProgress<PackageProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Declared.ContainsKey(request.Operation))
            return new(PackageResultCategory.UnsupportedOption,
                Diagnostic: $"The COM API does not declare {request.Operation}.");

        PackageApiResult result = await _api.InvokeAsync(new PackageApiRequest(request.Operation,
            request.Query, request.PackageId, request.Source, request.Version, request.Options), progress,
            cancellationToken).ConfigureAwait(false);

        PackageResultCategory category = MapStatus(result.StatusName);
        return new(category,
            new RawResultCode("WinGetComStatus", result.StatusValue, result.StatusName),
            result.Data,
            RebootRequired: result.RebootRequired,
            StandardError: result.ExtendedErrorCode == 0 ? null : $"HRESULT: 0x{result.ExtendedErrorCode:X8}" );
    }

    private static PackageOperationDescriptor Describe(PackageOperation operation, string member) =>
        new(operation, Array.Empty<OperationOptionDescriptor>(),
            "https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl",
            Revision);

    private static PackageResultCategory MapStatus(string status) => status switch
    {
        "Ok" => PackageResultCategory.Success,
        "BlockedByPolicy" => PackageResultCategory.PolicyBlocked,
        "CatalogError" => PackageResultCategory.CatalogOrSourceFailure,
        "DownloadError" => PackageResultCategory.DownloadFailure,
        "InstallError" or "UninstallError" or "RepairError" => PackageResultCategory.InstallerFailure,
        "ManifestError" => PackageResultCategory.ManifestFailure,
        "InvalidOptions" => PackageResultCategory.InvalidRequest,
        "NoApplicableInstallers" => PackageResultCategory.NoApplicableInstaller,
        "NoApplicableUpgrade" or "NoApplicableRepairer" => PackageResultCategory.NoApplicableUpgrade,
        "PackageAgreementsNotAccepted" or "SourceAgreementsNotAccepted" => PackageResultCategory.AgreementRequired,
        "AuthenticationError" => PackageResultCategory.AuthenticationRequired,
        "AccessDenied" => PackageResultCategory.PrivilegeInsufficient,
        "InternalError" => PackageResultCategory.InternalFailure,
        _ => PackageResultCategory.Unknown
    };
}
