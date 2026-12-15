using WinProvision.Core.Download;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;
using WinProvision.Core.Storage;
using WinProvision.Core.Tools;
using WinProvision.Engine.Base.NuGet;
using WinProvision.Providers.Chocolatey.Bootstrap;
using WinProvision.Providers.Chocolatey.Catalog;
using WinProvision.Providers.Chocolatey.Interop;
using WinProvision.Providers.Chocolatey.Inventory;
using WinProvision.Providers.Chocolatey.Installer;
using WinProvision.Providers.Chocolatey.Orchestrator;
using WinProvision.Providers.MicrosoftStore.Bootstrap;
using WinProvision.Providers.MicrosoftStore.Catalog;
using WinProvision.Providers.MicrosoftStore.Installer;
using WinProvision.Providers.MicrosoftStore.Interop;
using WinProvision.Providers.MicrosoftStore.Inventory;
using WinProvision.Providers.MicrosoftStore.Orchestrator;
using WinProvision.Providers.WinGet.Bootstrap;
using WinProvision.Providers.WinGet.Catalog;
using WinProvision.Providers.WinGet.Installer;
using WinProvision.Providers.WinGet.Interop;
using WinProvision.Providers.WinGet.Interop.WinRt;
using WinProvision.Providers.WinGet.Inventory;
using WinProvision.Providers.WinGet.Orchestrator;

namespace WinProvision.Orchestration;

/// <summary>
/// Raiz de composição dos provedores para a GUI. Espelha a parte de provedores de <c>CliComposition</c>
/// (WinGet, Microsoft Store e Chocolatey), sem o cache de instaladores da LAN: a GUI não usa a LAN nesta etapa.
/// Cada provedor é criado sob demanda pelo <see cref="ProviderRegistry"/>.
/// </summary>
public static class DefaultProviderRegistry
{
    public static ProviderRegistry Create(string appDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appDirectory);

        var processRunner = new ProcessRunner();
        var tools = new ToolRegistry(Path.Combine(appDirectory, "Tools"));
        var downloads = new DownloadService(tools, processRunner);
        var environment = new ExecutionEnvironment();
        var registryService = new WindowsRegistryService();

        var registry = new ProviderRegistry();

        registry.Register(ProviderIds.WinGet, () =>
        {
            var files = new SystemWinGetFileProbe();
            var client = new WinGetClient(processRunner, tools, files);
            return new WinGetOrchestrator(
                client,
                new WinGetBootstrap(
                    client,
                    files,
                    environment,
                    new WinGetDirectBootstrap(
                        downloads,
                        new WinRtPackageRegistrar(),
                        files,
                        WinGetReleasePins.Official,
                        WinGetReleasePins.CurrentArchitecture)),
                new WinGetCatalog(client),
                new WinGetInventory(client, new ArpRegistryReader()),
                new WinGetInstaller(client),
                environment);
        });

        registry.Register(ProviderIds.MicrosoftStore, () =>
        {
            var files = new SystemStoreFileProbe();
            var client = new StoreClient(processRunner, files);
            var identities = new StoreIdentityMap();
            var appxIndex = new InstalledAppxIndex(new RegistryAppxPackageSource());
            return new StoreOrchestrator(
                client,
                new StoreBootstrap(client, files, environment),
                new StoreCatalog(client, identities),
                new StoreInventory(client, identities, appxIndex),
                new StoreInstaller(client, new WinRtAppxPackageRemover()),
                identities,
                appxIndex,
                environment);
        });

        registry.Register(ProviderIds.Chocolatey, () =>
        {
            var files = new SystemChocolateyFileProbe();
            var client = new ChocolateyClient(processRunner, files);
            var elevation = new GsudoElevationService(environment, tools, () => Environment.UserInteractive);
            return new ChocolateyOrchestrator(
                new ChocolateyBootstrap(client, files, environment, downloads),
                new ChocolateyCatalog(client, new NuGetLiteClient(new HttpClient())),
                new ChocolateyInventory(client),
                new ChocolateyInstaller(client, elevation));
        });

        return registry;
    }
}
