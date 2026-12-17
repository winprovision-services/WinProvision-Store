// Ponte entre a interface e o módulo Platform.InstallOptions: traduz a linha da lista para (provedor, id).
using WinProvision.Contracts.Packages;
using WinProvision.Platform.InstallOptions;

namespace WinProvision.Gui.Shared.Models;

public static class InstallOptionsStore
{
    /// <summary>Arquivo de opções; os testes podem apontar para outro lugar.</summary>
    public static string FilePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinProvision", "install-options.json");

    private static readonly JsonInstallOptionsStore Store = new(() => FilePath, () => ManagerPreferencesStore.FilePath);

    public static InstallOptions Load(PackageRow package)
    {
        ArgumentNullException.ThrowIfNull(package);
        return Store.Load(package.Identity.ProviderId, package.Id);
    }

    public static InstallOptions? LoadOwn(PackageRow package)
    {
        ArgumentNullException.ThrowIfNull(package);
        return Store.LoadOwn(package.Identity.ProviderId, package.Id);
    }

    public static InstallOptions LoadDefaults(PackageRow package)
    {
        ArgumentNullException.ThrowIfNull(package);
        return Store.LoadDefaults(package.Identity.ProviderId);
    }

    public static void Save(PackageRow package, InstallOptions options)
    {
        ArgumentNullException.ThrowIfNull(package);
        Store.Save(package.Identity.ProviderId, package.Id, options);
    }

    public static IReadOnlyList<(string ProviderId, string PackageId)> ListAutoUpdate() => Store.ListAutoUpdate();

    public static void Unmark(string providerId, string packageId) => Store.Unmark(providerId, packageId);

    public static InstallRequest ToInstallRequest(this InstallOptions options, PackageRow row) =>
        options.ToInstallRequest(row.Identity);

    public static UninstallRequest ToUninstallRequest(this InstallOptions options, PackageRow row) =>
        options.ToUninstallRequest(row.Identity);
}
