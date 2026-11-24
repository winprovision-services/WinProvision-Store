using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Management.Deployment;
using WinProvision.Packages.Contracts;
using WinRT;

namespace WinProvision.Adapters.WinGet.Com;

public abstract partial class WinGetComApiAdapterBase(IWinGetComActivator activator, bool selectUpgradeInstallers = false) : IPackageApiPort
{
    private const int ClassNotRegistered = unchecked((int)0x80040154);
    private readonly IWinGetComActivator _activator = activator ?? throw new ArgumentNullException(nameof(activator));
    private static readonly WinGetComClass PackageManagerClass = new(new("C53A4F16-787E-42A4-B304-29EFFB4BF597"), new("B375E3B9-F2E0-5C93-87A7-B67497F7E593"), new("2DDE4456-64D9-4673-8F7E-A4F19A2E6CC3"));
    private static readonly WinGetComClass FindOptionsClass = new(new("572DED96-9C60-4526-8F92-EE7D91D38C1A"), new("A5270EDD-7DA7-57A3-BACE-F2593553561F"), new("96B9A53A-9228-4DA0-B013-BB1B2031AB3D"));
    private static readonly WinGetComClass MatchFilterClass = new(new("D02C9DAF-99DC-429C-B503-4E504E4AB000"), new("D981ECA3-4DE5-5AD7-967A-698C7D60FC3B"), new("57DC8962-7343-42CD-B91C-04F6A25DB1D0"));
    private static readonly WinGetComClass InstallOptionsClass = new(new("1095F097-EB96-453B-B4E6-1613637F3B14"), new("6EE9DB69-AB48-5E72-A474-33A924CD23B3"), new("E2AF3BA8-8A88-4766-9DDA-AE4013ADE286"));

    public async ValueTask<PackageOperationRequirements> EvaluateRequirementsAsync(PackageApiRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Operation is not (PackageOperation.Install or PackageOperation.Upgrade or PackageOperation.Uninstall))
            return new(PackageOperationEffect.ChangesState, PackagePrivilegeRequirement.Unknown);
        if (IsTargetedUninstall(request) && UninstallProductCode(request) is null)
            return UninstallTargetMismatchRequirement();

        bool activated = false;
        try
        {
            PackageManager manager = _activator.Activate<PackageManager>(PackageManagerClass);
            activated = true;
            PackageCatalogReference? reference = UsesInstalledCatalog(request.Operation)
                ? CreateInstalledCatalog(manager, request.Source)
                : string.IsNullOrWhiteSpace(request.Source)
                ? manager.GetPredefinedPackageCatalog(PredefinedPackageCatalog.OpenWindowsCatalog)
                : manager.GetPackageCatalogByName(request.Source);
            if (reference is null) return UnknownInstallRequirement();

            ConnectResult connection = await reference.ConnectAsync().AsTask(cancellationToken).ConfigureAwait(false);
            if (connection.Status != ConnectResultStatus.Ok || connection.PackageCatalog is null)
                return UnknownInstallRequirement();

            FindPackagesOptions find = _activator.Activate<FindPackagesOptions>(FindOptionsClass);
            if (request.ResultLimit is uint limit) find.ResultLimit = limit;
            AddCriteria(find, request);
            FindPackagesResult matches = await connection.PackageCatalog.FindPackagesAsync(find)
                .AsTask(cancellationToken).ConfigureAwait(false);
            if (matches.Status != FindPackagesResultStatus.Ok || matches.Matches.Count != 1)
                return IsTargetedUninstall(request) ? UninstallTargetMismatchRequirement() : UnknownInstallRequirement();

            CatalogPackage selected = matches.Matches[0].CatalogPackage;
            PackageVersionInfo? installedVersion = request.Operation == PackageOperation.Install ? null : selected.InstalledVersion;
            if (IsTargetedUninstall(request) && !IsRequestedUninstallTarget(request, selected, installedVersion))
                return UninstallTargetMismatchRequirement();
            string? installedScope = installedVersion?.GetMetadata(PackageVersionMetadataField.InstalledScope);
            string? installedTechnology = installedVersion?.GetMetadata(PackageVersionMetadataField.InstallerType);
            if (request.Operation == PackageOperation.Uninstall)
                return ResolveUninstallPrivilege(installedScope, installedTechnology,
                    installedVersion is not null && InstalledInstallerProhibitsElevation(
                        selected, installedVersion, installedScope, installedTechnology));

            PackagePrivilegeRequirement removalPrivilege = InstalledRemovalPrivilege(installedScope, installedTechnology);

            InstallOptions options = _activator.Activate<InstallOptions>(InstallOptionsClass);
            ApplyInstallOptions(options, request);
            if (HasVersionSelector(request))
            {
                PackageVersionId? version = SelectPackageVersion(selected, request);
                if (version is null) return UnknownInstallRequirement();
                options.PackageVersionId = version;
            }

            PackageVersionInfo? packageVersion = options.PackageVersionId is { } chosen
                ? selected.GetPackageVersionInfo(chosen) : selected.DefaultInstallVersion;
            if (packageVersion is null) return UnknownInstallRequirement();
            bool unspecifiedScope = options.PackageInstallScope == PackageInstallScope.Any;
            PackageInstallerInfo? installer = SelectInstallApplicability(packageVersion, options, request.Operation);
            if (installer is null) return UnknownInstallRequirement();
            (PackagePrivilegeRequirement requirement, bool elevationProhibited) =
                ReadInstallerElevation(installer.ElevationRequirement);
            PackagePrivilegeRequirement decision = ResolveInstallPrivilege(request.Operation, requirement, removalPrivilege);
            PackageScopeKind scope = installer.Scope switch
            {
                Microsoft.Management.Deployment.PackageInstallerScope.Unknown => PackageScopeKind.Unknown,
                Microsoft.Management.Deployment.PackageInstallerScope.User => PackageScopeKind.User,
                Microsoft.Management.Deployment.PackageInstallerScope.System => PackageScopeKind.Machine,
                _ => PackageScopeKind.Unknown
            };
            bool pinnedPortable = unspecifiedScope && options.PackageInstallScope == PackageInstallScope.User;
            if (pinnedPortable) scope = PackageScopeKind.User;
            bool machineMsi = requirement == PackagePrivilegeRequirement.Unknown && decision == PackagePrivilegeRequirement.RequiresElevation;
            bool userScope = decision == PackagePrivilegeRequirement.Unknown && scope == PackageScopeKind.User;
            decision = ResolveDeclaredScope(decision, scope);
            return new(PackageOperationEffect.ChangesState, decision,
                Installer: new PackageInstallerDescriptor(packageVersion.Version, scope, requirement),
                PrivilegeCause: pinnedPortable ? "portable-pinned-to-user" : machineMsi ? "registered-machine-msi" : userScope ? "user-scope" : requirement.ToString(),
                PrivilegeSource: machineMsi ? PackagePrivilegeSource.InstalledMachineMsi
                    : userScope ? PackagePrivilegeSource.InstallerScope
                    : requirement == PackagePrivilegeRequirement.Unknown ? PackagePrivilegeSource.None
                    : PackagePrivilegeSource.InstallerElevationRequirement,
                InstallerElevationProhibited: elevationProhibited);
        }
        catch (OperationCanceledException) { throw; }
        catch (COMException exception)
        {
            return new(PackageOperationEffect.ChangesState, PackagePrivilegeRequirement.Unknown,
                !activated || exception.HResult == ClassNotRegistered ? PackageResultCategory.EngineFailure : PackageResultCategory.InternalFailure,
                new RawResultCode(RawResultDomain.HResult, unchecked((uint)exception.HResult)));
        }
        catch (Exception exception)
        {
            return new(PackageOperationEffect.ChangesState, PackagePrivilegeRequirement.Unknown,
                PackageResultCategory.InternalFailure, new RawResultCode(RawResultDomain.HResult, unchecked((uint)exception.HResult)));
        }
    }

    private static PackageOperationRequirements UnknownInstallRequirement() =>
        new(PackageOperationEffect.ChangesState, PackagePrivilegeRequirement.Unknown);

    private bool InstalledInstallerProhibitsElevation(CatalogPackage package, PackageVersionInfo installed,
        string? scope, string? technology)
    {
        // An available upgrade is not evidence about the installer of the installed version.
        PackageVersionId? version = FindVersionByIndex(package.AvailableVersions,
            candidate => installed.CompareToVersion(candidate.Version) == CompareResult.Equal
                && Matches(installed.Channel, candidate.Channel));
        if (version is null || package.GetPackageVersionInfo(version) is not { } manifest)
            return false;

        InstallOptions options = _activator.Activate<InstallOptions>(InstallOptionsClass);
        options.PackageVersionId = version;
        options.PackageInstallScope = scope?.ToLowerInvariant() switch
        {
            "user" => PackageInstallScope.User,
            "machine" or "system" => PackageInstallScope.System,
            _ => PackageInstallScope.Any
        };
        if (Enum.TryParse(technology, ignoreCase: true, out PackageInstallerType type) && Enum.IsDefined(type))
            options.InstallerType = type;

        return manifest.GetApplicableInstaller(options)?.ElevationRequirement == ElevationRequirement.ElevationProhibited;
    }

    internal static PackageOperationRequirements ResolveUninstallPrivilege(string? scope, string? technology,
        bool elevationProhibited)
    {
        PackageOperationRequirements requirements = (scope?.ToLowerInvariant(), technology?.ToLowerInvariant()) switch
        {
            ("user", _) => new(PackageOperationEffect.ChangesState, PackagePrivilegeRequirement.DoesNotRequireElevation,
            PrivilegeCause: "installed-user-scope", PrivilegeSource: PackagePrivilegeSource.InstalledPackageScope),
            ("machine" or "system", "msi" or "wix") => new(PackageOperationEffect.ChangesState, PackagePrivilegeRequirement.RequiresElevation,
            PrivilegeCause: "registered-machine-msi", PrivilegeSource: PackagePrivilegeSource.InstalledMachineMsi),
            ("machine" or "system", _) => new(PackageOperationEffect.ChangesState, PackagePrivilegeRequirement.RequiresElevation,
            PrivilegeCause: "installed-machine-scope", PrivilegeSource: PackagePrivilegeSource.InstalledPackageScope),
            _ => new(PackageOperationEffect.ChangesState, PackagePrivilegeRequirement.Unknown,
            PrivilegeCause: "installed-scope-unavailable")
        };
        return requirements with { InstallerElevationProhibited = elevationProhibited };
    }

    // Use actual installed metadata together with the installer technology, never the requested scope alone.
    // https://learn.microsoft.com/en-us/windows/win32/msi/installation-context
    // https://learn.microsoft.com/en-us/windows/win32/msi/windows-installer-error-messages
    internal static PackagePrivilegeRequirement InstalledRemovalPrivilege(string? scope, string? technology) =>
        (scope?.ToLowerInvariant(), technology?.ToLowerInvariant()) switch
        {
            ("machine" or "system", "msi" or "wix") => PackagePrivilegeRequirement.RequiresElevation,
            ("user", _) => PackagePrivilegeRequirement.DoesNotRequireElevation,
            _ => PackagePrivilegeRequirement.Unknown
        };

    internal static (PackagePrivilegeRequirement Requirement, bool Prohibited) ReadInstallerElevation(
        ElevationRequirement elevation) => elevation switch
    {
        ElevationRequirement.ElevationRequired => (PackagePrivilegeRequirement.RequiresElevation, false),
        ElevationRequirement.ElevatesSelf => (PackagePrivilegeRequirement.ElevatesSelf, false),
        ElevationRequirement.ElevationProhibited => (PackagePrivilegeRequirement.Unknown, true),
        _ => (PackagePrivilegeRequirement.Unknown, false)
    };

    internal static PackagePrivilegeRequirement ResolveInstallPrivilege(PackageOperation operation,
        PackagePrivilegeRequirement installerPrivilege, PackagePrivilegeRequirement removalPrivilege) =>
        installerPrivilege switch
        {
            PackagePrivilegeRequirement.ElevatesSelf => PackagePrivilegeRequirement.RequiresElevation,
            PackagePrivilegeRequirement.Unknown when operation == PackageOperation.Upgrade
                && removalPrivilege == PackagePrivilegeRequirement.RequiresElevation => PackagePrivilegeRequirement.RequiresElevation,
            _ => installerPrivilege
        };

    internal static PackagePrivilegeRequirement ResolveDeclaredScope(PackagePrivilegeRequirement decision, PackageScopeKind scope) =>
        decision == PackagePrivilegeRequirement.Unknown && scope == PackageScopeKind.User
            ? PackagePrivilegeRequirement.DoesNotRequireElevation : decision;

    internal static bool UsesInstalledCatalog(PackageOperation operation) =>
        operation is PackageOperation.List or PackageOperation.Upgrade or PackageOperation.Uninstall or PackageOperation.Repair;

    public async ValueTask<PackageApiResult> InvokeAsync(PackageApiRequest request,
        IProgress<PackageProgress>? progress, CancellationToken cancellationToken)
    {
        if (IsTargetedUninstall(request) && UninstallProductCode(request) is null)
            return UninstallTargetMismatch();
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        bool mutation = request.Operation is PackageOperation.Install or PackageOperation.Upgrade or PackageOperation.Download
            or PackageOperation.Uninstall or PackageOperation.Repair;

        bool operationSubmitted = false;
        bool activated = false;
        try
        {
            if (request.Operation == PackageOperation.Settings)
                return RunSettings(request, () => operationSubmitted = true);

            if (request.Operation == PackageOperation.Configure)
                return await RunConfigurationAsync(request, progress, () => operationSubmitted = true,
                    cancellationToken).ConfigureAwait(false);

            PackageManager manager = _activator.Activate<PackageManager>(PackageManagerClass);
            activated = true;
            if (request.Operation == PackageOperation.Version)
            {
                // PackageManager::Version delegates to Runtime::GetClientVersion.
                string[] components = manager.Version.Split('-', 2);
                var information = new PackageEngineInformation(Version.Parse(components[0]), components.ElementAtOrDefault(1));
                return new(0, string.Empty, 0, Category: PackageResultCategory.Success,
                    OperationStarted: PackageOperationStarted.Yes, EngineInformation: information);
            }

            if (request.Operation == PackageOperation.Source && (request.Action is "connect" or "connect-async"))
                return await ConnectCatalogAsync(manager, request, cancellationToken).ConfigureAwait(false);

            if (request.Operation == PackageOperation.Source && request.Action is not (null or "list" or "by-name" or "predefined" or "local"))
                return await ChangeCatalogAsync(manager, request, progress, () => operationSubmitted = true,
                    cancellationToken).ConfigureAwait(false);

            if (request.Operation == PackageOperation.Source)
            {
                IEnumerable<PackageCatalogReference> catalogs = request.Action switch
                {
                    "by-name" => SingularCatalog(manager.GetPackageCatalogByName(request.Source)),
                    "predefined" => SingularCatalog(manager.GetPredefinedPackageCatalog(ReadEnum<PredefinedPackageCatalog>(ReadOption(request, "catalog")!))),
                    "local" => SingularCatalog(manager.GetLocalPackageCatalog(ReadEnum<LocalPackageCatalog>(ReadOption(request, "catalog")!))),
                    _ => manager.GetPackageCatalogs()
                };
                if (request.Action is null or "list" && !string.IsNullOrWhiteSpace(request.Source))
                    catalogs = catalogs.Where(item => string.Equals(item.Info.Name, request.Source, StringComparison.OrdinalIgnoreCase));
                List<CatalogData> catalogRows = catalogs.Select(item => ReadCatalogData(item.Info)).ToList();
                return new(0, string.Empty, 0,
                    JsonSerializer.Serialize(catalogRows, PackageResultDataContext.Default.ListCatalogData),
                    Category: PackageResultCategory.Success, OperationStarted: PackageOperationStarted.Yes);
            }

            bool installed = UsesInstalledCatalog(request.Operation);
            bool localProductLookup = request is
            {
                Operation: PackageOperation.List, Source: null, PackageId: null, Query: null,
                Selectors: null, Filters: [{ Field: PackageSearchField.ProductCode, Match: PackageMatchMode.Exact }]
            };
            PackageCatalogReference? reference = request.Action == "composite" && request.Operation == PackageOperation.Search
                ? CreateCompositeCatalog(manager, request)
                : localProductLookup
                ? manager.GetLocalPackageCatalog(LocalPackageCatalog.InstalledPackages)
                : installed
                ? CreateInstalledCatalog(manager, request.Source)
                : string.IsNullOrWhiteSpace(request.Source)
                    ? manager.GetPredefinedPackageCatalog(PredefinedPackageCatalog.OpenWindowsCatalog)
                    : manager.GetPackageCatalogByName(request.Source);
            if (reference is null)
                return new((int)ConnectResultStatus.CatalogError, nameof(ConnectResultStatus.CatalogError), 0,
                    Category: PackageResultCategory.CatalogOrSourceFailure, StatusDomain: PackageApiStatusDomain.ConnectResult);

            ConnectResult connection = await reference.ConnectAsync().AsTask(cancellationToken).ConfigureAwait(false);
            if (connection.Status != ConnectResultStatus.Ok || connection.PackageCatalog is null)
                return new((int)connection.Status, connection.Status.ToString(), 0,
                    Category: MapConnectStatus(connection.Status), StatusDomain: PackageApiStatusDomain.ConnectResult,
                    OperationStarted: mutation
                        ? PackageOperationStarted.No : PackageOperationStarted.Yes);

            FindPackagesOptions find = _activator.Activate<FindPackagesOptions>(FindOptionsClass);
            if (request.ResultLimit is uint limit) find.ResultLimit = limit;
            AddCriteria(find, request);
            if (!mutation) operationSubmitted = true;
            FindPackagesResult matches = request.Operation == PackageOperation.Search && request.Action == "find"
                ? connection.PackageCatalog.FindPackages(find)
                : await connection.PackageCatalog.FindPackagesAsync(find).AsTask(cancellationToken).ConfigureAwait(false);
            if (matches.Status != FindPackagesResultStatus.Ok)
                return new((int)matches.Status, matches.Status.ToString(), 0,
                    Category: MapFindStatus(matches.Status), StatusDomain: PackageApiStatusDomain.FindPackagesResult,
                    OperationStarted: mutation
                        ? PackageOperationStarted.No : PackageOperationStarted.Yes);

            if (request.Operation == PackageOperation.Show && request.Action is not null)
                return await InspectPackageAsync(manager, reference.Info, matches, request, progress,
                    cancellationToken).ConfigureAwait(false);

            if (request.Operation == PackageOperation.List)
            {
                InstallOptions? upgradeOptions = null;
                List<InstalledPackageResultData> rows = matches.Matches.Select(match =>
                {
                    CatalogPackage package = match.CatalogPackage;
                    PackageVersionInfo? version = package.InstalledVersion;
                    PackageVersionInfo? available = package.DefaultInstallVersion;
                    bool update = available is not null && package.IsUpdateAvailable;
                    bool? applicable = !selectUpgradeInstallers ? null : update && available!.GetApplicableInstaller(
                        upgradeOptions ??= _activator.Activate<InstallOptions>(InstallOptionsClass)) is not null;
                    return new InstalledPackageResultData(package.Id, package.Name, version?.Version, version?.Publisher,
                        version?.Channel, available?.Version, available?.PackageCatalog?.Info?.Name
                            ?? version?.PackageCatalog?.Info?.Name, update, applicable);
                }).ToList();
                return new((int)matches.Status, matches.Status.ToString(), 0,
                    JsonSerializer.Serialize(rows, PackageResultDataContext.Default.ListInstalledPackageResultData),
                    Category: PackageResultCategory.Success, StatusDomain: PackageApiStatusDomain.FindPackagesResult,
                    OperationStarted: PackageOperationStarted.Yes);
            }

            if (!mutation)
            {
                List<PackageResultData> rows = matches.Matches.Select(match =>
                {
                    CatalogPackage package = match.CatalogPackage;
                    PackageVersionInfo? version = request.Operation switch
                    {
                        PackageOperation.Show when request.Version is not null => SelectPackageVersion(package, request) is { } selectedVersion
                            ? package.GetPackageVersionInfo(selectedVersion) : null,
                        _ => package.DefaultInstallVersion
                    };
                    return new PackageResultData(package.Id, package.Name, version?.Version, version?.Publisher, version?.Channel);
                }).ToList();

                if (request.Operation == PackageOperation.Show && request.Version is not null)
                    rows.RemoveAll(item => item.Version is null);

                return new((int)matches.Status, matches.Status.ToString(), 0,
                        JsonSerializer.Serialize(rows, PackageResultDataContext.Default.ListPackageResultData),
                        Category: PackageResultCategory.Success, StatusDomain: PackageApiStatusDomain.FindPackagesResult,
                        OperationStarted: PackageOperationStarted.Yes);
            }

            if (IsTargetedUninstall(request) && matches.Matches.Count != 1)
                return UninstallTargetMismatch();
            if (matches.Matches.Count == 0)
                return new((int)matches.Status, matches.Status.ToString(), 0,
                    Category: PackageResultCategory.PackageNotFound, OperationStarted: PackageOperationStarted.No);
            if (matches.Matches.Count > 1)
                return new((int)matches.Status, matches.Status.ToString(), 0,
                    Category: PackageResultCategory.AmbiguousMatch, OperationStarted: PackageOperationStarted.No);

            CatalogPackage selected = matches.Matches[0].CatalogPackage;
            if (IsTargetedUninstall(request) && !IsRequestedUninstallTarget(request, selected, selected.InstalledVersion))
                return UninstallTargetMismatch();
            if (request.Operation is PackageOperation.Uninstall or PackageOperation.Repair or PackageOperation.Download)
            {
                return await RunAdditionalMutationAsync(manager, selected, request, progress,
                    () => operationSubmitted = true, cancellationToken).ConfigureAwait(false);
            }
            InstallOptions options = _activator.Activate<InstallOptions>(InstallOptionsClass);
            ApplyInstallOptions(options, request);
            if (HasVersionSelector(request))
            {
                PackageVersionId? version = SelectPackageVersion(selected, request);
                if (version is null)
                    return new((int)InstallResultStatus.InvalidOptions, nameof(InstallResultStatus.InvalidOptions), 0,
                        Category: PackageResultCategory.NoApplicableInstaller, OperationStarted: PackageOperationStarted.No);
                options.PackageVersionId = version;
            }

            if (request.Operation == PackageOperation.Install)
            {
                PackageVersionInfo? version = options.PackageVersionId is { } chosen
                    ? selected.GetPackageVersionInfo(chosen) : selected.DefaultInstallVersion;
                if (version is not null) SelectInstallApplicability(version, options, request.Operation);
            }

            operationSubmitted = true;
            var operation = request.Operation == PackageOperation.Upgrade
                ? manager.UpgradePackageAsync(selected, options) : manager.InstallPackageAsync(selected, options);
            operation.Progress = (_, value) => progress?.Report(new PackageProgress(request.Operation,
                value.State == PackageInstallProgressState.Downloading ? PackageProgressPhase.Download
                    : PackageProgressPhase.Install,
                CompletedUnits: value.BytesDownloaded, TotalUnits: value.BytesRequired,
                Percentage: value.State == PackageInstallProgressState.Downloading ? value.DownloadProgress * 100 : null));
            InstallResult result = await operation.AsTask(cancellationToken).ConfigureAwait(false);
            return new((int)result.Status, result.Status.ToString(), result.ExtendedErrorCode?.HResult ?? 0,
                RebootRequired: result.RebootRequired, InstallerErrorCode: result.InstallerErrorCode,
                Category: MapInstallStatus(result.Status),
                StatusDomain: PackageApiStatusDomain.InstallResult,
                OperationStarted: result.Status switch
                {
                    InstallResultStatus.Ok => PackageOperationStarted.Yes,
                    InstallResultStatus.BlockedByPolicy or InstallResultStatus.InvalidOptions
                        or InstallResultStatus.ManifestError or InstallResultStatus.NoApplicableInstallers
                        or InstallResultStatus.NoApplicableUpgrade or InstallResultStatus.PackageAgreementsNotAccepted
                        or InstallResultStatus.DownloadError => PackageOperationStarted.No,
                    _ => PackageOperationStarted.Unknown
                });
        }
        catch (OperationCanceledException) { throw; }
        catch (ArgumentException exception)
        {
            return new(exception.HResult, "InvalidOptions", exception.HResult,
                Category: PackageResultCategory.InvalidRequest,
                OperationStarted: operationSubmitted ? PackageOperationStarted.Unknown : PackageOperationStarted.No);
        }
        catch (COMException exception)
        {
            return new(exception.HResult, "ComException", exception.HResult,
                Category: !operationSubmitted && (!activated || exception.HResult == ClassNotRegistered) && request.Operation != PackageOperation.Configure
                    ? PackageResultCategory.EngineFailure : PackageResultCategory.InternalFailure,
                OperationStarted: operationSubmitted ? PackageOperationStarted.Unknown : PackageOperationStarted.No);
        }
        catch (Exception exception)
        {
            return new(exception.HResult, "InternalError", exception.HResult,
                Category: PackageResultCategory.InternalFailure,
                OperationStarted: operationSubmitted ? PackageOperationStarted.Unknown : PackageOperationStarted.No);
        }
    }

    private static async ValueTask<PackageApiResult> ConnectCatalogAsync(PackageManager manager, PackageApiRequest request,
        CancellationToken cancellationToken)
    {
        PackageCatalogReference? catalog = manager.GetPackageCatalogByName(request.Source);
        if (catalog is null)
            return new((int)ConnectResultStatus.CatalogError, nameof(ConnectResultStatus.CatalogError), 0,
                StatusDomain: PackageApiStatusDomain.ConnectResult, OperationStarted: PackageOperationStarted.No);

        ConnectResult result = request.Action == "connect" ? catalog.Connect()
            : await catalog.ConnectAsync().AsTask(cancellationToken).ConfigureAwait(false);
        string? data = result.PackageCatalog is { } connected
            ? JsonSerializer.Serialize(ReadCatalogData(connected.Info), PackageResultDataContext.Default.CatalogData)
            : null;
        return new((int)result.Status, result.Status.ToString(), 0, Data: data,
            StatusDomain: PackageApiStatusDomain.ConnectResult, OperationStarted: PackageOperationStarted.Yes);
    }

    private static CatalogData ReadCatalogData(PackageCatalogInfo info) => new(
        info.Id, info.Name, info.Type, info.Argument, info.LastUpdateTime,
        info.Origin.ToString(), info.TrustLevel.ToString(), info.Explicit, info.Priority);

    private static IEnumerable<PackageCatalogReference> SingularCatalog(PackageCatalogReference? catalog) =>
        catalog is null ? [] : [catalog];

    private void AddCriteria(FindPackagesOptions find, PackageApiRequest request)
    {
        if (IsTargetedUninstall(request))
        {
            if (UninstallProductCode(request) is { } code)
                find.Filters.Add(CreateFilter(new(PackageSearchField.ProductCode, PackageMatchMode.Exact, code)));
            return;
        }
        request = WithInstalledIdFilter(request);
        IReadOnlyList<PackageMatchCriterion> selectors = request.Selectors ?? Array.Empty<PackageMatchCriterion>();
        if (selectors.Count == 0)
        {
            if (request.PackageId is not null)
                selectors = [new(PackageSearchField.Id, PackageMatchMode.ExactIgnoreCase, request.PackageId)];
            else if (!string.IsNullOrWhiteSpace(request.Query))
                selectors = [new(PackageSearchField.Default, PackageMatchMode.ContainsIgnoreCase, request.Query)];
        }

        foreach (PackageMatchCriterion criterion in selectors)
            find.Selectors.Add(CreateFilter(criterion));
        foreach (PackageMatchCriterion criterion in request.Filters ?? Array.Empty<PackageMatchCriterion>())
            find.Filters.Add(CreateFilter(criterion));
    }

    // list --id --exact uses an exact Id filter on the composite installed source.
    // https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/WorkflowBase.cpp#L846-L863
    internal static PackageApiRequest WithInstalledIdFilter(PackageApiRequest request) =>
        UsesInstalledCatalog(request.Operation) && request.PackageId is { } id && request.Selectors is not { Count: > 0 }
            ? request with
            {
                PackageId = null,
                Query = null,
                Filters = [.. request.Filters ?? [], new(PackageSearchField.Id, PackageMatchMode.Exact, id)]
            }
            : request;

    private PackageMatchFilter CreateFilter(PackageMatchCriterion criterion)
    {
        PackageMatchFilter filter = _activator.Activate<PackageMatchFilter>(MatchFilterClass);
        filter.Field = criterion.Field switch
        {
            PackageSearchField.Default => PackageMatchField.CatalogDefault,
            PackageSearchField.Id => PackageMatchField.Id,
            PackageSearchField.Name => PackageMatchField.Name,
            PackageSearchField.Moniker => PackageMatchField.Moniker,
            PackageSearchField.Command => PackageMatchField.Command,
            PackageSearchField.Tag => PackageMatchField.Tag,
            PackageSearchField.PackageFamilyName => PackageMatchField.PackageFamilyName,
            PackageSearchField.ProductCode => PackageMatchField.ProductCode,
            _ => throw new ArgumentOutOfRangeException(nameof(criterion), criterion.Field, "Undocumented package search field.")
        };
        filter.Option = criterion.Match switch
        {
            PackageMatchMode.Exact => PackageFieldMatchOption.Equals,
            PackageMatchMode.ExactIgnoreCase => PackageFieldMatchOption.EqualsCaseInsensitive,
            PackageMatchMode.PrefixIgnoreCase => PackageFieldMatchOption.StartsWithCaseInsensitive,
            PackageMatchMode.ContainsIgnoreCase => PackageFieldMatchOption.ContainsCaseInsensitive,
            _ => throw new ArgumentOutOfRangeException(nameof(criterion), criterion.Match, "Undocumented package match mode.")
        };
        filter.Value = criterion.Value;
        return filter;
    }

    private void ApplyInstallOptions(InstallOptions target, PackageApiRequest request)
    {
        if (ReadAuthentication(request) is { } authentication)
            target.AuthenticationArguments = authentication;
        bool architectureSpecified = false;
        foreach (PackageOption option in request.Options ?? Array.Empty<PackageOption>())
        {
            switch (option.Name.ToLowerInvariant())
            {
                case "scope": target.PackageInstallScope = ReadEnum<PackageInstallScope>(option.Value); break;
                case "install-mode":
                    target.PackageInstallMode = option.Value.ToLowerInvariant() switch
                    {
                        "default" => PackageInstallMode.Default,
                        "silent" => PackageInstallMode.Silent,
                        "interactive" => PackageInstallMode.Interactive,
                        _ => throw new ArgumentException("The documented install mode is invalid.", nameof(request))
                    };
                    break;
                case "location": target.PreferredInstallLocation = option.Value; break;
                case "log": target.LogOutputPath = option.Value; break;
                case "allow-hash-mismatch": target.AllowHashMismatch = ReadBoolean(option.Value); break;
                case "bypass-store-client-blocked-policy-check": target.BypassIsStoreClientBlockedPolicyCheck = ReadBoolean(option.Value); break;
                case "replacement-installer-arguments": target.ReplacementInstallerArguments = option.Value; break;
                case "architecture":
                    if (!architectureSpecified)
                    {
                        target.AllowedArchitectures.Clear();
                        architectureSpecified = true;
                    }
                    target.AllowedArchitectures.Add(ReadEnum<Windows.System.ProcessorArchitecture>(option.Value));
                    break;
                case "allow-upgrade-to-unknown-version": target.AllowUpgradeToUnknownVersion = ReadBoolean(option.Value); break;
                case "force": target.Force = ReadBoolean(option.Value); break;
                case "additional-installer-arguments": target.AdditionalInstallerArguments = option.Value; break;
                case "accept-package-agreements": target.AcceptPackageAgreements = ReadBoolean(option.Value); break;
                case "skip-dependencies": target.SkipDependencies = ReadBoolean(option.Value); break;
                case "installer-type": target.InstallerType = ReadEnum<PackageInstallerType>(option.Value); break;
                case "correlation-data": target.CorrelationData = option.Value; break;
                case "additional-package-catalog-arguments": target.AdditionalPackageCatalogArguments = option.Value; break;
            }
        }
    }

    private static bool ReadBoolean(string value) => bool.TryParse(value, out bool parsed)
        ? parsed : throw new ArgumentException("The value must be a boolean.", nameof(value));

    private static PackageResultCategory MapFindStatus(FindPackagesResultStatus status) => status switch
    {
        FindPackagesResultStatus.Ok => PackageResultCategory.Success,
        FindPackagesResultStatus.BlockedByPolicy => PackageResultCategory.PolicyBlocked,
        FindPackagesResultStatus.CatalogError => PackageResultCategory.CatalogOrSourceFailure,
        FindPackagesResultStatus.InternalError => PackageResultCategory.InternalFailure,
        FindPackagesResultStatus.InvalidOptions => PackageResultCategory.InvalidRequest,
        FindPackagesResultStatus.AuthenticationError => PackageResultCategory.AuthenticationRequired,
        FindPackagesResultStatus.AccessDenied => PackageResultCategory.PrivilegeInsufficient,
        _ => PackageResultCategory.Unknown
    };

    private static PackageResultCategory MapConnectStatus(ConnectResultStatus status) => status switch
    {
        ConnectResultStatus.Ok => PackageResultCategory.Success,
        ConnectResultStatus.CatalogError => PackageResultCategory.CatalogOrSourceFailure,
        ConnectResultStatus.SourceAgreementsNotAccepted => PackageResultCategory.AgreementRequired,
        _ => PackageResultCategory.Unknown
    };

    private static PackageResultCategory MapInstallStatus(InstallResultStatus status) => status switch
    {
        InstallResultStatus.Ok => PackageResultCategory.Success,
        InstallResultStatus.BlockedByPolicy => PackageResultCategory.PolicyBlocked,
        InstallResultStatus.CatalogError => PackageResultCategory.CatalogOrSourceFailure,
        InstallResultStatus.InternalError => PackageResultCategory.InternalFailure,
        InstallResultStatus.InvalidOptions => PackageResultCategory.InvalidRequest,
        InstallResultStatus.DownloadError => PackageResultCategory.DownloadFailure,
        InstallResultStatus.InstallError => PackageResultCategory.InstallerFailure,
        InstallResultStatus.ManifestError => PackageResultCategory.ManifestFailure,
        InstallResultStatus.NoApplicableInstallers => PackageResultCategory.NoApplicableInstaller,
        InstallResultStatus.NoApplicableUpgrade => PackageResultCategory.NoApplicableUpgrade,
        InstallResultStatus.PackageAgreementsNotAccepted => PackageResultCategory.AgreementRequired,
        _ => PackageResultCategory.Unknown
    };

    private sealed record PackageResultData(string Id, string Name, string? Version, string? Publisher, string? Channel);
    private sealed record InstalledPackageResultData(string Id, string Name, string? Version, string? Publisher,
        string? Channel, string? AvailableVersion, string? Source, bool IsUpdateAvailable, bool? HasApplicableInstaller);

    private sealed record CatalogData(string Id, string Name, string Type, string Argument, DateTimeOffset LastUpdateTime,
        string Origin, string TrustLevel, bool Explicit, int Priority);

    [System.Text.Json.Serialization.JsonSourceGenerationOptions(GenerationMode = System.Text.Json.Serialization.JsonSourceGenerationMode.Metadata)]
    [System.Text.Json.Serialization.JsonSerializable(typeof(List<PackageResultData>))]
    [System.Text.Json.Serialization.JsonSerializable(typeof(List<InstalledPackageResultData>))]
    [System.Text.Json.Serialization.JsonSerializable(typeof(List<CatalogData>))]
    [System.Text.Json.Serialization.JsonSerializable(typeof(CatalogData))]
    [System.Text.Json.Serialization.JsonSerializable(typeof(InstallerData))]
    [System.Text.Json.Serialization.JsonSerializable(typeof(VersionInfoData))]
    [System.Text.Json.Serialization.JsonSerializable(typeof(string))]
    [System.Text.Json.Serialization.JsonSerializable(typeof(CatalogMetadataData))]
    [System.Text.Json.Serialization.JsonSerializable(typeof(SettingsData))]
    [System.Text.Json.Serialization.JsonSerializable(typeof(List<InstalledInstallerData>))]
    private partial class PackageResultDataContext : System.Text.Json.Serialization.JsonSerializerContext;
}

public sealed class WinGetOutOfProcessComApiAdapter() : WinGetComApiAdapterBase(new WinGetOutOfProcessComActivator());
public sealed class WinGetInProcessComApiAdapter(bool selectUpgradeInstallers = false) :
    WinGetComApiAdapterBase(new WinGetInProcessComActivator(), selectUpgradeInstallers);
