using Microsoft.Management.Deployment;
using WinProvision.Packages.Contracts;

namespace WinProvision.Adapters.WinGet.Com;

public abstract partial class WinGetComApiAdapterBase
{
    private static readonly WinGetComClass CompositeOptionsClass = new(
        new("526534B8-7E46-47C8-8416-B1685C327D37"), new("21ABAA76-089D-51C5-A745-C85EEFE70116"),
        new("768318A6-2EB5-400D-84D0-DF3534C30F5D"));

    // ListCommand opens a composite against the installed source for each invocation.
    // https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/ListCommand.cpp#L92-L100
    private PackageCatalogReference? CreateInstalledCatalog(PackageManager manager, string? source)
    {
        var options = _activator.Activate<CreateCompositePackageCatalogOptions>(CompositeOptionsClass);
        options.CompositeSearchBehavior = CompositeSearchBehavior.LocalCatalogs;
        if (!string.IsNullOrWhiteSpace(source))
        {
            if (manager.GetPackageCatalogByName(source) is not { } catalog)
                return null;
            options.Catalogs.Add(catalog);
        }
        else
        {
            foreach (PackageCatalogReference catalog in manager.GetPackageCatalogs())
            {
                if (!catalog.Info.Explicit)
                    options.Catalogs.Add(catalog);
            }
        }
        return options.Catalogs.Count == 0
            ? manager.GetLocalPackageCatalog(LocalPackageCatalog.InstalledPackages)
            : manager.CreateCompositePackageCatalog(options);
    }

    private PackageCatalogReference? CreateCompositeCatalog(PackageManager manager, PackageApiRequest request)
    {
        var options = _activator.Activate<CreateCompositePackageCatalogOptions>(CompositeOptionsClass);
        foreach (PackageOption option in request.Options ?? [])
        {
            switch (option.Name.ToLowerInvariant())
            {
                case "catalog":
                    if (manager.GetPackageCatalogByName(option.Value) is not { } catalog)
                        return null;
                    options.Catalogs.Add(catalog);
                    break;
                case "composite-search-behavior":
                    options.CompositeSearchBehavior = ReadEnum<CompositeSearchBehavior>(option.Value);
                    break;
                case "installed-scope":
                    options.InstalledScope = ReadEnum<PackageInstallScope>(option.Value);
                    break;
            }
        }
        return manager.CreateCompositePackageCatalog(options);
    }
}
