using WinProvision.Contracts.Diagnostics;
using WinProvision.Orchestration;
using WinProvision.Core.Download;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;
using WinProvision.Core.Storage;
using WinProvision.Core.Tools;
using WinProvision.Engine.Base.NuGet;
using WinProvision.Platform.LanDistribution;
using WinProvision.Platform.Logs;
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
using WinProvision.Providers.Provisioning.AppxCleanup;
using WinProvision.Providers.Provisioning.Office;
using WinProvision.Providers.Provisioning.Orchestrator;
using WinProvision.Providers.Provisioning.SystemTweaks;
using WinProvision.Providers.WinGet.Bootstrap;
using WinProvision.Providers.WinGet.Catalog;
using WinProvision.Providers.WinGet.Installer;
using WinProvision.Providers.WinGet.Interop;
using WinProvision.Providers.WinGet.Interop.WinRt;
using WinProvision.Providers.WinGet.Inventory;
using WinProvision.Providers.WinGet.Orchestrator;

namespace WinProvision.Composition;

/// <summary>
/// Serviços já compostos que a GUI consome. A GUI nunca referencia <c>Providers/*</c> nem <c>Platform/*</c> diretamente:
/// recebe apenas estas peças (BLOCO-35).
/// </summary>
public sealed record GuiServices(
    MultiProviderOrchestrator Packages,
    IEngineManagement Engines,
    ProvisioningOrchestrator Provisioning,
    ILanDistributionService Lan,
    ILogReader Logs,
    IDiagnosticsExporter Diagnostics);

/// <summary>
/// Raiz de composição da GUI. Espelha <c>CliComposition</c>: cada motor é criado sob demanda (<see cref="Lazy{T}"/>), e o
/// mesmo objeto é usado pelo registro, pela gestão de motores (saúde, reparo, fontes) e pelo orquestrador de pacotes.
/// </summary>
public static class GuiComposition
{
    public static GuiServices Create(string appDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appDirectory);

        var processRunner = new ProcessRunner();
        var toolsRoot = Path.Combine(appDirectory, "Tools");
        var tools = new ToolRegistry(toolsRoot);
        var downloads = new DownloadService(tools, processRunner);
        var environment = new ExecutionEnvironment();
        var registryService = new WindowsRegistryService();

        var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinProvision");
        var logDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "WinProvision", "Logs");

        // WinGet
        var winGetFiles = new SystemWinGetFileProbe();
        var winGetClient = new WinGetClient(processRunner, tools, winGetFiles);
        var winGet = new Lazy<WinGetOrchestrator>(() => new WinGetOrchestrator(
            winGetClient,
            new WinGetBootstrap(
                winGetClient,
                winGetFiles,
                environment,
                new WinGetDirectBootstrap(
                    downloads,
                    new WinRtPackageRegistrar(),
                    winGetFiles,
                    WinGetReleasePins.Official,
                    WinGetReleasePins.CurrentArchitecture)),
            new WinGetCatalog(winGetClient),
            new WinGetInventory(winGetClient, new ArpRegistryReader()),
            new WinGetInstaller(winGetClient),
            environment));

        // Microsoft Store
        var storeFiles = new SystemStoreFileProbe();
        var storeClient = new StoreClient(processRunner, storeFiles);
        var storeIdentities = new StoreIdentityMap();
        var appxIndex = new InstalledAppxIndex(new RegistryAppxPackageSource());
        var store = new Lazy<StoreOrchestrator>(() => new StoreOrchestrator(
            storeClient,
            new StoreBootstrap(storeClient, storeFiles, environment),
            new StoreCatalog(storeClient, storeIdentities),
            new StoreInventory(storeClient, storeIdentities, appxIndex),
            new StoreInstaller(storeClient, new WinRtAppxPackageRemover()),
            storeIdentities,
            appxIndex,
            environment));

        // Chocolatey
        var chocoFiles = new SystemChocolateyFileProbe();
        var chocoClient = new ChocolateyClient(processRunner, chocoFiles);
        var elevation = new GsudoElevationService(environment, tools, () => Environment.UserInteractive);
        var chocolatey = new Lazy<ChocolateyOrchestrator>(() => new ChocolateyOrchestrator(
            new ChocolateyBootstrap(chocoClient, chocoFiles, environment, downloads),
            new ChocolateyCatalog(chocoClient, new NuGetLiteClient(new HttpClient())),
            new ChocolateyInventory(chocoClient),
            new ChocolateyInstaller(chocoClient, elevation)));

        var registry = new ProviderRegistry();
        registry.Register(ProviderIds.WinGet, () => winGet.Value);
        registry.Register(ProviderIds.MicrosoftStore, () => store.Value);
        registry.Register(ProviderIds.Chocolatey, () => chocolatey.Value);

        var packages = new MultiProviderOrchestrator(registry);
        var engines = new EngineManagement(registry, winGet, store, chocolatey);

        var provisioning = new ProvisioningOrchestrator(
            new SystemTweakEngine(registryService),
            new AppxCleanupService(processRunner),
            new OfficeInstaller(downloads, processRunner),
            registryService,
            paths: null,
            packages: new ProfilePackageApplier(packages));

        // LAN (BLOCO-35): descoberta, serve e envio/recebimento usando as mesmas pastas da CLI.
        var lanIdentity = LanNodeIdentity.Create(Environment.MachineName, "WinProvision");
        var lanRegistry = new LanPeerRegistry(TimeSpan.FromMinutes(2));
        var lanClient = new LanTransferClient(new HttpClient { Timeout = Timeout.InfiniteTimeSpan });
        var lan = new LanDistributionService(lanIdentity, lanRegistry, lanClient, Path.Combine(userData, "lan"));

        return new GuiServices(
            packages,
            engines,
            provisioning,
            lan,
            new LogReaderService(logDirectory),
            new DiagnosticsBundleExporter(logDirectory, toolsRoot));
    }
}
