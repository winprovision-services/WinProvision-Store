using WinProvision.Contracts.Diagnostics;
using WinProvision.Core.Diagnostics;
using WinProvision.Core.Download;
using WinProvision.Contracts.Scheduling;
using WinProvision.Contracts.Settings;
using WinProvision.Contracts.Updates;
using WinProvision.Core.Process;
using WinProvision.Core.WindowsApi;
using WinProvision.Platform.AutoUpdate;
using WinProvision.Platform.CloudBackup;
using WinProvision.Platform.GitHubAuth;
using WinProvision.Core.Security;
using WinProvision.Platform.Notifications;
using WinProvision.Platform.Scheduler;
using WinProvision.Core.Storage;
using WinProvision.Core.Tools;
using WinProvision.Core.Elevation;
using WinProvision.Engine.Base.NuGet;
using WinProvision.Orchestration;
using WinProvision.Platform.LanDistribution;
using WinProvision.Platform.Logs;
using WinProvision.Platform.InstallOptions;
using WinProvision.Platform.Settings;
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
using WinProvision.Providers.PowerShell.Interop;
using WinProvision.Providers.PowerShell.Bootstrap;
using WinProvision.Providers.PowerShell.Catalog;
using WinProvision.Providers.PowerShell.Inventory;
using WinProvision.Providers.PowerShell.Installer;
using WinProvision.Providers.PowerShell.Orchestrator;
using WinProvision.Providers.PowerShell7.Interop;
using WinProvision.Providers.PowerShell7.Bootstrap;
using WinProvision.Providers.PowerShell7.Catalog;
using WinProvision.Providers.PowerShell7.Inventory;
using WinProvision.Providers.PowerShell7.Installer;
using WinProvision.Providers.PowerShell7.Orchestrator;
using WinProvision.Providers.WinGet.Bootstrap;
using WinProvision.Providers.WinGet.Catalog;
using WinProvision.Providers.WinGet.Installer;
using WinProvision.Providers.WinGet.Interop;
using WinProvision.Providers.WinGet.Interop.WinRt;
using WinProvision.Providers.WinGet.Inventory;
using WinProvision.Providers.WinGet.Orchestrator;

namespace WinProvision.Cli.Runtime;

/// <summary>
/// Raiz de composição: a única parte que conhece os especialistas concretos. Cada motor é criado sob demanda
/// (<see cref="Lazy{T}"/>), então um motor ausente não atrasa os demais comandos.
/// </summary>
public static class CliComposition
{
    public static CliServices Create(string appDirectory, string executablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);

        var toolsRoot = Path.Combine(appDirectory, "Tools");
        var tools = new ToolRegistry(toolsRoot, pins: ToolPins.Official);

        var userData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinProvision");
        var settings = new JsonSettingsStore(Path.Combine(userData, "settings.json"));
        var logDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "WinProvision", "Logs");
        // Task.Run evita travar a thread da interface na leitura síncrona. Arquivo ilegível usa os padrões.
        var logPreferences = Task.Run(() => settings.LoadAsync()).GetAwaiter().GetResult().Value?.Logs ?? new LogSettings();
        LogSanitizer.HiddenUserName = logPreferences.RedactUsername ? Environment.UserName : null;
        var logHub = new LogHub(logDirectory, logPreferences.MaxMegabytes * 1024L * 1024, logPreferences.BackupCount);
        var environment = new ExecutionEnvironment();
        var elevationModule = ElevationModule.Create(environment, tools, settings, () => Environment.UserInteractive);
        var processRunner = elevationModule.ProcessRunner;

        // LAN (BLOCO-27): cache de instaladores consultado pelo download só quando lan.enabled está ligado.
        var lanIdentity = LanNodeIdentity.CreateSecure(Environment.MachineName, "WinProvision",
            Path.Combine(userData, "lan", "identity.bin"), new DpapiDataProtector());
        var lanRegistry = new LanPeerRegistry(TimeSpan.FromMinutes(2));
        var lanClient = new LanTransferClient(LanTransferClient.CreateHttpClient(lanRegistry, lanIdentity.Certificate));
        var lan = new LanDistributionService(lanIdentity, lanRegistry, lanClient, Path.Combine(userData, "lan"));
        var lanCache = new LanPeerCache(settings, lanRegistry, lanClient, ct => lan.DiscoverAsync(ct));

        var downloads = logHub.Downloads(new DownloadService(tools, processRunner, lanCache: lanCache));
        var registryService = new WindowsRegistryService();

        var managerPaths = new SettingsManagerPathResolver(settings);

        // WinGet
        var winGetFiles = new SystemWinGetFileProbe();
        var winGetClient = new WinGetClient(logHub.Manager(LogSources.WinGet, processRunner), tools, winGetFiles);
        var elevation = elevationModule.Elevation;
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
            new WinGetInstaller(winGetClient, elevation: elevation),
            environment) { CustomExecutable = ct => managerPaths.GetCustomPathAsync("winget", ct), DownloadPolicy = new SettingsInstallerDownloadPolicy(settings) });

        // Microsoft Store
        var storeFiles = new SystemStoreFileProbe();
        var storeClient = new StoreClient(logHub.Manager(LogSources.MicrosoftStore, processRunner), storeFiles);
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
            environment,
            productIds: new StoreProductIdLookup()));

        // Chocolatey
        var chocoFiles = new SystemChocolateyFileProbe();
        var chocoClient = new ChocolateyClient(logHub.Manager(LogSources.Chocolatey, processRunner), chocoFiles)
        {
            CustomExecutable = () => managerPaths.GetCustomPath("choco"),
        };
        var chocolatey = new Lazy<ChocolateyOrchestrator>(() => new ChocolateyOrchestrator(
            new ChocolateyBootstrap(chocoClient, chocoFiles, environment, downloads, ChocolateyPackageSource.Official),
            new ChocolateyCatalog(chocoClient, new NuGetLiteClient(new HttpClient())),
            new ChocolateyInventory(chocoClient),
            new ChocolateyInstaller(chocoClient, elevation)));

        // PowerShell 5.x e 7.x
        var galleryHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        var gallery = new NuGetLiteClient(galleryHttp);
        var winPsHost = new WindowsPowerShellHost(logHub.Manager(LogSources.WindowsPowerShell, processRunner))
        {
            CustomExecutable = () => managerPaths.GetCustomPath("winps"),
        };
        var windowsPowerShell = new Lazy<WindowsPowerShellOrchestrator>(() => new WindowsPowerShellOrchestrator(
            new WindowsPowerShellBootstrap(winPsHost, environment, galleryHttp),
            winPsHost,
            new WindowsPowerShellCatalog(winPsHost, gallery),
            new WindowsPowerShellInventory(winPsHost, gallery),
            new WindowsPowerShellInstaller(winPsHost, elevation)));
        var pwshHost = new PowerShell7Host(logHub.Manager(LogSources.PowerShell7, processRunner))
        {
            CustomExecutable = () => managerPaths.GetCustomPath("pwsh"),
        };
        var powerShell7 = new Lazy<PowerShell7Orchestrator>(() => new PowerShell7Orchestrator(
            new PowerShell7Bootstrap(pwshHost, environment, downloads, PowerShell7Package.Official),
            pwshHost,
            new PowerShell7Catalog(pwshHost, gallery),
            new PowerShell7Inventory(pwshHost, gallery),
            new PowerShell7Installer(pwshHost, elevation)));

        var registry = new ProviderRegistry();
        registry.Register(ProviderIds.WinGet, () => winGet.Value);
        registry.Register(ProviderIds.MicrosoftStore, () => store.Value);
        registry.Register(ProviderIds.Chocolatey, () => chocolatey.Value);
        registry.Register(ProviderIds.WindowsPowerShell, () => windowsPowerShell.Value);
        registry.Register(ProviderIds.PowerShell7, () => powerShell7.Value);

        var packages = new MultiProviderOrchestrator(registry);
        // Opções de instalação: salvas por pacote, aplicadas a toda operação (interface, CLI e tarefas agendadas).
        packages.InstallOptions = new InstallOptionsPipeline(
            new JsonInstallOptionsStore(
                () => Path.Combine(userData, "install-options.json"),
                () => Path.Combine(userData, "managers.json")),
            processRunner,
            async token => (await settings.LoadAsync(token).ConfigureAwait(false)).Value?.InstallOptions ?? new InstallOptionsSettings());

        var engines = new ProviderEngines(registry, winGet, store, chocolatey, windowsPowerShell, powerShell7);
        var provisioning = new ProvisioningOrchestrator(
            new SystemTweakEngine(registryService),
            new AppxCleanupService(processRunner),
            new OfficeInstaller(downloads, processRunner, elevation: elevationModule.Elevation),
            registryService,
            paths: null,
            packages: new ProfilePackageApplier(packages));

        var logs = new LogReaderService(logDirectory);
        var diagnostics = new DiagnosticsBundleExporter(logDirectory, toolsRoot);

        // Atualizações automáticas (BLOCO-24): pacotes e self-update, ligados ao agendador por IMaintenanceTaskRunner.
        var notifications = new WindowsNotificationService(
            settings,
            environment,
            new UserNotificationStateProbe(),
            new ShellNotificationSink(TimeSpan.FromSeconds(8)));
        var releaseHttp = new HttpClient();
        var releaseApi = ResolveSetting("WINPROVISION_RELEASE_API", settings, s => s.AutoUpdate.ReleaseApiUrl)
            ?? GitHubReleaseFeed.DefaultUrl;
        IReleaseFeed releaseFeed = Uri.TryCreate(releaseApi, UriKind.Absolute, out var releaseUri) && releaseUri.Scheme == Uri.UriSchemeHttps
            ? new GitHubReleaseFeed(releaseHttp, releaseUri,
                async ct => (await settings.LoadAsync(ct)).Value?.AutoUpdate.IncludePrerelease == true)
            : new UnconfiguredReleaseFeed();

        // Mesmas regras de ignorar/pular/pausar gravadas pela tela de Atualizações da GUI.
        var ignoredUpdates = new IgnoredUpdatesStore(Path.Combine(userData, "ignored-updates.json"));
        var packageUpdater = new PackageAutoUpdater(
            packages,
            settings,
            new AutoUpdateHistoryStore(Path.Combine(userData, "autoupdate-history.json")),
            notifications,
            WindowsInstallerLock.WaitBeforeRetryAsync,
            isIgnoredByUser: item => ignoredUpdates.IsIgnored(
                IgnoredUpdatesStore.KeyFor(item.Identity.ProviderId, item.Identity.Source, item.Identity.PackageId),
                item.AvailableVersion ?? ""),
            installOptions: item => new JsonInstallOptionsStore(
                () => Path.Combine(userData, "install-options.json"), () => Path.Combine(userData, "managers.json"))
                .Load(item.Identity.ProviderId, item.Identity.PackageId),
            isBlocked: preferences =>
            {
                var power = new SystemPowerStatusProbe();
                return preferences.IsBlocked(power.Query() is { IsSuccess: true, Value: PowerSource.Battery },
                    power.IsBatterySaverOn(), SystemPowerStatusProbe.IsNetworkMetered());
            });
        var selfUpdater = new AppSelfUpdater(
            releaseFeed,
            new ReleaseCacheStore(Path.Combine(userData, "update-cache.json")),
            downloads,
            new IdleSelfUpdateGate(new SystemUpdateActivityProbe()),
            new MsiSelfUpdateInstaller(elevationModule.Elevation),
            settings,
            typeof(CliComposition).Assembly.GetName().Version ?? new Version(0, 0, 0),
            Path.Combine(userData, "update"),
            notifications);

        // Backup em nuvem/local (BLOCO-25): login por Device Flow com a sessão no DPAPI.
        var backupHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        var secrets = new DpapiSecureSettingsStore(Path.Combine(userData, "secure.dat"), new DpapiDataProtector());
        // Proxy personalizado (BLOCO-135): vale para todo HttpClient e para os processos filhos antes da primeira requisição.
        Task.Run(() => WinProvision.Core.Network.ProxyRuntime.ApplyAsync(settings, secrets)).GetAwaiter().GetResult();
        var gitHub = GitHubApiClient.ForGitHub(backupHttp);
        // Login único (Device Flow); a sessão salva é lida só quando alguém precisa dela.
        var gitHubSessions = new DpapiGitHubSessionStore(
            Path.Combine(userData, "auth", "github-session.dat"), new DpapiDataProtector());
        var gitHubAuth = new GitHubDeviceAuthService(backupHttp, gitHubSessions, GitHubOAuthClient.ClientIdFromBuildOrEnvironment());
        var gistBackups = new GitHubGistBackupService(gitHubAuth, gitHub, settings, new CliPackageBackupSource(packages),
            Path.Combine(userData, "gist"),
            (typeof(CliComposition).Assembly.GetName().Version ?? new Version(0, 0, 0)).ToString(3));
        var backupService = new BackupService(
            settings,
            new CliPackageBackupSource(packages),
            gitHubAuth,
            gistBackups,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WinProvision"));
        var cloudBackupRunner = new CloudBackupRunner(backupService);

        var scheduler = new SchedulerService(
            new MaintenanceScheduleStore(Path.Combine(userData, "schedule.json")),
            new WindowsTaskRegistrar(processRunner, elevation),
            new BackgroundEfficiencyGuard(new ProcessEfficiencyController(), new SystemPowerStatusProbe()),
            clock: null,
            runners: new IMaintenanceTaskRunner[]
            {
                packageUpdater, selfUpdater, cloudBackupRunner,
                new LocalBackupRunner(backupService),
                new UpdateCheckRunner(packages, notifications),
                // Instaladores baixados para auto-update e cache LAN com mais de 7 dias.
                new CacheCleanupRunner([Path.Combine(userData, "update"), Path.Combine(userData, "lan")], TimeSpan.FromDays(7)),
            });

        return new CliServices(
            registry,
            packages,
            engines,
            provisioning,
            environment,
            toolsRoot,
            tools,
            logDirectory,
            executablePath,
            settings,
            logs,
            diagnostics,
            scheduler,
            selfUpdater,
            backupService,
            lan);
    }

    /// <summary>
    /// Variável de ambiente tem prioridade; sem ela, usa o valor de <c>settings.json</c>. Ausência de ambos (ou
    /// arquivo ilegível) resulta em <c>null</c>, que mantém o recurso desabilitado com mensagem clara.
    /// </summary>
    private static string? ResolveSetting(string environmentName, JsonSettingsStore settings, Func<AppSettings, string?> read)
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(environmentName);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
            return fromEnvironment.Trim();

        var loaded = settings.LoadAsync().GetAwaiter().GetResult();
        return loaded.IsSuccess && loaded.Value is not null ? read(loaded.Value) : null;
    }
}
