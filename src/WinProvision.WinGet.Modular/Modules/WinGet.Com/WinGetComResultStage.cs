using WinProvision.Packages.Contracts;

namespace WinProvision.Modules.WinGet.Com;

internal static class WinGetComResultStage
{
    // PackageManager::AddPackageCatalogAsync, RemovePackageCatalogAsync and
    // EditPackageCatalog check the administrator context before touching the catalog.
    // https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.cpp#L1353-L1472
    public static bool IsCatalogAdminPreflight(PackageApiResult result) =>
        result.ExtendedErrorCode == unchecked((int)0x8A150019)
        && result.StatusDomain is PackageApiStatusDomain.AddPackageCatalog
            or PackageApiStatusDomain.RemovePackageCatalog or PackageApiStatusDomain.EditPackageCatalog;
}
