using Microsoft.Management.Deployment;
using WinProvision.Packages.Contracts;

namespace WinProvision.Adapters.WinGet.Com;

public abstract partial class WinGetComApiAdapterBase
{
    private static PackageInstallerInfo? SelectInstallApplicability(PackageVersionInfo version, InstallOptions options,
        PackageOperation operation)
    {
        PackageInstallerInfo? original = version.GetApplicableInstaller(options);
        if (operation != PackageOperation.Install || options.PackageInstallScope != PackageInstallScope.Any
            || original is null || !CanPinPortableToUser(original))
            return original;

        options.PackageInstallScope = PackageInstallScope.User;
        PackageInstallerInfo? pinned = version.GetApplicableInstaller(options);
        options.PackageInstallScope = ScopeAfterPortableReselection(pinned is not null
            && pinned.InstallerType == original.InstallerType && pinned.NestedInstallerType == original.NestedInstallerType
            && CanPinPortableToUser(pinned));
        if (options.PackageInstallScope == PackageInstallScope.User)
            return pinned;
        return original;
    }

    internal static PackageInstallScope ScopeAfterPortableReselection(bool selectedSamePortable) =>
        selectedSamePortable ? PackageInstallScope.User : PackageInstallScope.Any;

    private static bool CanPinPortableToUser(PackageInstallerInfo installer) =>
        CanPinPortableToUser(installer.InstallerType, installer.NestedInstallerType, installer.Scope, installer.ElevationRequirement);

    internal static bool CanPinPortableToUser(PackageInstallerType type, PackageInstallerType nested,
        PackageInstallerScope scope, ElevationRequirement elevation) =>
        scope == PackageInstallerScope.Unknown
        && elevation is not (ElevationRequirement.ElevationRequired or ElevationRequirement.ElevatesSelf or ElevationRequirement.ElevationProhibited)
        && (type == PackageInstallerType.Portable || (type == PackageInstallerType.Zip && nested == PackageInstallerType.Portable));

    // Activation IDs from the pinned projection and App Installer manifests.
    private static readonly WinGetComClass AuthenticationArgumentsClass = new(
        new("BA580786-BDE3-4F6C-B8F3-44698AC8711A"), new("E30AB203-7DF5-5B44-9218-2EE866F241A0"),
        new("8D593114-1CF1-43B9-8722-4DBB30103296"));

    private AuthenticationArguments? ReadAuthentication(PackageApiRequest request)
    {
        string? mode = ReadOption(request, "authentication-mode");
        string? account = ReadOption(request, "authentication-account");
        if (mode is null && account is null)
            return null;

        AuthenticationArguments authentication = _activator.Activate<AuthenticationArguments>(AuthenticationArgumentsClass);
        if (mode is not null)
            authentication.AuthenticationMode = ReadEnum<AuthenticationMode>(mode);
        if (account is not null)
            authentication.AuthenticationAccount = account;
        return authentication;
    }

    private static bool HasVersionSelector(PackageApiRequest request) =>
        request.Version is not null || ReadOption(request, "version") is not null
        || ReadOption(request, "version-catalog-id") is not null || ReadOption(request, "version-channel") is not null;

    private static PackageVersionId? SelectPackageVersion(CatalogPackage package, PackageApiRequest request)
    {
        string? version = request.Version ?? ReadOption(request, "version");
        string? catalogId = ReadOption(request, "version-catalog-id");
        string? channel = ReadOption(request, "version-channel");

        return FindVersionByIndex(package.AvailableVersions, candidate =>
            Matches(version, candidate.Version) && Matches(catalogId, candidate.PackageCatalogId)
                && Matches(channel, candidate.Channel));
    }

    // The out-of-process vector can be indexed even if its iterable interface is unavailable.
    internal static T? FindVersionByIndex<T>(IReadOnlyList<T> versions, Predicate<T> matches) where T : class
    {
        for (int index = 0; index < versions.Count; index++)
        {
            T candidate = versions[index];
            if (matches(candidate))
                return candidate;
        }

        return null;
    }

    private static string? ReadOption(PackageApiRequest request, string name) =>
        request.Options?.FirstOrDefault(option => string.Equals(option.Name, name, StringComparison.OrdinalIgnoreCase))?.Value;

    private static bool Matches(string? requested, string actual) =>
        requested is null || string.Equals(requested, actual, StringComparison.OrdinalIgnoreCase);
}
