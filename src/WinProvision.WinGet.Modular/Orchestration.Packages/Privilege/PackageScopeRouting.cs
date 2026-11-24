using WinProvision.Packages.Contracts;

namespace WinProvision.Orchestration.Packages.Privilege;

public static class PackageScopeRouting
{
    public static bool RequiresElevationForUnknownMutation(PackageOperation operation, bool unknown, bool pinnedPortable) =>
        unknown && !pinnedPortable
        && operation is PackageOperation.Install or PackageOperation.Upgrade or PackageOperation.Uninstall;
}
