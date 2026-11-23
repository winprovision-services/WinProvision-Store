using Microsoft.Management.Deployment;
using WinProvision.Packages.Contracts;

namespace WinProvision.Adapters.WinGet.Com;

public abstract partial class WinGetComApiAdapterBase
{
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

        // The out-of-process vector supports index reads even when its iterable interface is unavailable.
        IReadOnlyList<PackageVersionId> versions = package.AvailableVersions;
        for (int index = 0; index < versions.Count; index++)
        {
            PackageVersionId candidate = versions[index];
            if (Matches(version, candidate.Version) && Matches(catalogId, candidate.PackageCatalogId)
                && Matches(channel, candidate.Channel))
                return candidate;
        }

        return null;
    }

    private static string? ReadOption(PackageApiRequest request, string name) =>
        request.Options?.FirstOrDefault(option => string.Equals(option.Name, name, StringComparison.OrdinalIgnoreCase))?.Value;

    private static bool Matches(string? requested, string actual) =>
        requested is null || string.Equals(requested, actual, StringComparison.OrdinalIgnoreCase);
}
