using WinProvision.Contracts.Auth;
using WinProvision.Contracts.Gist;
using WinProvision.Contracts.Diagnostics;
using WinProvision.Contracts.Extensions;
using WinProvision.Extensions.AgentSkills;
using WinProvision.Extensions.Drivers;
using WinProvision.Contracts.Git;
using WinProvision.Extensions.GitRepositories.Services;
using WinProvision.Extensions.WindowsUpdate;
using WinProvision.Contracts.Notifications;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;
using WinProvision.Contracts.Settings;
using WinProvision.Orchestration;
using WinProvision.Core.Diagnostics;
using WinProvision.Core.Download;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;
using WinProvision.Core.Security;
using WinProvision.Core.Storage;
using WinProvision.Core.Tools;
using WinProvision.Core.WindowsApi;
using WinProvision.Engine.Base.NuGet;
using WinProvision.Engine.Base.Bundles;
using WinProvision.Platform.CloudBackup;
using WinProvision.Platform.GitHubAuth;
using WinProvision.Platform.LanDistribution;
using WinProvision.Platform.Logs;
using WinProvision.Platform.AutoUpdate;
using WinProvision.Contracts.Updates;
using WinProvision.Platform.Notifications;
using WinProvision.Platform.Scheduler;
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
    IDiagnosticsExporter Diagnostics,
    ISettingsStore Settings,
    IElevationCache ElevationCache,
    ISchedulerService Scheduler,
    IBackupService Backup,
    string CliExecutablePath,
    INotificationService Notifications,
    Func<AutoUpdateSettings, bool> DeferAutoUpdates,
    Func<MaintenanceTaskKind, Task<OperationResult>> RunMaintenanceTask,
    ISystemUpdatesExtension SystemUpdates,
    IDriverUpdatesExtension Drivers,
    IGitWorkspaceService GitRepositories,
    IGitHubRepoProvider GitHubRepositories,
    AgentSkillsService AgentSkills,
    IReadOnlyList<IAgentPluginService> AgentPlugins,
    IAppSelfUpdater SelfUpdater,
    Func<string?> TakeReleaseNotes,
    ISecureSettingsStore Secrets,
    IGitHubAuthService GitHubAuth,
    IGitHubSessionStore GitHubSessions,
    IGistBackupService GistBackups);

/// <summary>
/// Raiz de composição da GUI. Espelha <c>CliComposition</c>: cada motor é criado sob demanda (<see cref="Lazy{T}"/>), e o
/// mesmo objeto é usado pelo registro, pela gestão de motores (saúde, reparo, fontes) e pelo orquestrador de pacotes.
/// </summary>
public static class GuiComposition
{
    public static GuiServices Create(string appDirectory, Func<bool>? preferPinget = null, Func<bool>? isAppOnScreen = null,
        Func<PackageBundle, PackageBundle>? decorateBackup = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appDirectory);

        var toolsRoot = Path.Combine(appDirectory, "Tools");
        var tools = new ToolRegistry(toolsRoot, pins: ToolPins.Official);
        var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinProvision");
        var settings = new JsonSettingsStore(Path.Combine(userData, "settings.json"));
        var logDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "WinProvision", "Logs");
        // Task.Run evita travar a thread da interface na leitura síncrona. Arquivo ilegível usa os padrões.
        var logPreferences = Task.Run(() => settings.LoadAsync()).GetAwaiter().GetResult().Value?.Logs ?? new LogSettings();
        LogSanitizer.HiddenUserName = logPreferences.RedactUsername ? Environment.UserName : null;
        var logHub = new LogHub(logDirectory, logPreferences.MaxMegabytes * 1024L * 1024, logPreferences.BackupCount);
        AppLog.Initialize(logHub.For(LogSources.App));
        var environment = new ExecutionEnvironment();
        var elevationModule = ElevationModule.Create(environment, tools, settings, () => Environment.UserInteractive);
        var processRunner = elevationModule.ProcessRunner;
        var elevation = elevationModule.Elevation;
        var downloads = logHub.Downloads(new DownloadService(tools, processRunner));
        var registryService = new WindowsRegistryService();

        var managerPaths = new SettingsManagerPathResolver(settings);

        // WinGet
        var winGetFiles = new SystemWinGetFileProbe();
        var winGetClient = new WinGetClient(logHub.Manager(LogSources.WinGet, processRunner), tools, winGetFiles);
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
            environment) { PreferPinget = preferPinget, CustomExecutable = ct => managerPaths.GetCustomPathAsync("winget", ct), DownloadPolicy = new SettingsInstallerDownloadPolicy(settings) });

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

        var packages = new MultiProviderOrchestrator(
            registry, new OperationHistory(filePath: Path.Combine(userData, "operation-history.json")));
        // Opções de instalação: salvas por pacote, aplicadas a toda operação (interface, CLI e tarefas agendadas).
        packages.InstallOptions = new InstallOptionsPipeline(
            new JsonInstallOptionsStore(
                () => Path.Combine(userData, "install-options.json"),
                () => Path.Combine(userData, "managers.json")),
            processRunner,
            async token => (await settings.LoadAsync(token).ConfigureAwait(false)).Value?.InstallOptions ?? new InstallOptionsSettings());

        var engines = new EngineManagement(registry, winGet, store, chocolatey, windowsPowerShell, powerShell7);

        var provisioning = new ProvisioningOrchestrator(
            new SystemTweakEngine(registryService),
            new AppxCleanupService(processRunner),
            new OfficeInstaller(downloads, processRunner, elevation: elevation),
            registryService,
            paths: null,
            packages: new ProfilePackageApplier(packages));

        // LAN (BLOCO-35): descoberta, serve e envio/recebimento usando as mesmas pastas da CLI.
        var lanIdentity = LanNodeIdentity.CreateSecure(Environment.MachineName, "WinProvision",
            Path.Combine(userData, "lan", "identity.bin"), new DpapiDataProtector());
        var lanRegistry = new LanPeerRegistry(TimeSpan.FromMinutes(2));
        var lanClient = new LanTransferClient(LanTransferClient.CreateHttpClient(lanRegistry, lanIdentity.Certificate));
        var lan = new LanDistributionService(lanIdentity, lanRegistry, lanClient, Path.Combine(userData, "lan"));

        // Configurações (BLOCO-36): mesmas preferências e segredos da CLI, lidos de %LOCALAPPDATA%\WinProvision.

        // Agendador: registra/remove tarefas no Task Scheduler apontando para o winprovision.exe ao lado da GUI.
        // A GUI só habilita/desabilita tarefas; a execução em si é do processo da CLI, então não há runners aqui.
        var cliExecutable = Path.Combine(appDirectory, "winprovision.exe");
        var scheduler = new SchedulerService(
            new MaintenanceScheduleStore(Path.Combine(userData, "schedule.json")),
            new WindowsTaskRegistrar(processRunner, elevation),
            new BackgroundEfficiencyGuard(new ProcessEfficiencyController(), new SystemPowerStatusProbe()),
            clock: null,
            runners: []);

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
        var gistBackups = new GitHubGistBackupService(gitHubAuth, gitHub, settings, new GuiPackageBackupSource(packages, decorateBackup),
            Path.Combine(userData, "gist"),
            (typeof(GuiComposition).Assembly.GetName().Version ?? new Version(0, 0, 0)).ToString(3));
        var backupService = new BackupService(
            settings,
            new GuiPackageBackupSource(packages, decorateBackup),
            gitHubAuth,
            gistBackups,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WinProvision"));

        // Atualização do próprio app: a mesma cadeia da CLI, para o botão "Verificar agora".
        var releaseApi = Environment.GetEnvironmentVariable("WINPROVISION_RELEASE_API") is { Length: > 0 } fromEnvironment
            ? fromEnvironment
            : Task.Run(() => settings.LoadAsync()).GetAwaiter().GetResult().Value?.AutoUpdate.ReleaseApiUrl ?? GitHubReleaseFeed.DefaultUrl;
        IReleaseFeed releaseFeed = Uri.TryCreate(releaseApi, UriKind.Absolute, out var releaseUri) && releaseUri.Scheme == Uri.UriSchemeHttps
            ? new GitHubReleaseFeed(new HttpClient(), releaseUri,
                async ct => (await settings.LoadAsync(ct)).Value?.AutoUpdate.IncludePrerelease == true)
            : new UnconfiguredReleaseFeed();
        var selfUpdater = new AppSelfUpdater(
            releaseFeed,
            new ReleaseCacheStore(Path.Combine(userData, "update-cache.json")),
            downloads,
            new IdleSelfUpdateGate(new SystemUpdateActivityProbe()),
            new MsiSelfUpdateInstaller(elevation),
            settings,
            typeof(GuiComposition).Assembly.GetName().Version ?? new Version(0, 0, 0),
            Path.Combine(userData, "update"));

        return new GuiServices(
            packages,
            engines,
            provisioning,
            lan,
            new LogReaderService(logDirectory),
            new DiagnosticsBundleExporter(logDirectory, toolsRoot),
            settings,
            elevationModule.Cache,
            scheduler,
            backupService,
            cliExecutable,
            new WindowsNotificationService(
                settings,
                environment,
                new UserNotificationStateProbe(),
                new ShellNotificationSink(TimeSpan.FromSeconds(8)),
                isAppOnScreen),
            ShouldDeferAutoUpdates,
            kind => RunMaintenanceTaskAsync(processRunner, cliExecutable, kind),
            // Extensões: cada uma é um projeto isolado e só faz algo quando a página é usada.
            new SystemUpdatesExtension(processRunner, elevation),
            new DriverUpdatesExtension(processRunner, elevation),
            new GitWorkspaceService(Path.Combine(userData, "git-repositories.json")),
            new GitHubRepoProvider(backupHttp, gitHubAuth),
            new AgentSkillsService(),
            [new ClaudePluginService(), new CodexPluginService(), new CursorPluginService(), new CopilotPluginService()],
            selfUpdater,
            () => AppSelfUpdater.TakeReleaseNotes(Path.Combine(userData, "update"),
                typeof(GuiComposition).Assembly.GetName().Version ?? new Version(0, 0, 0)),
            secrets,
            gitHubAuth,
            gitHubSessions,
            gistBackups);
    }

    /// <summary>"Executar agora": a tarefa roda no processo da CLI, o mesmo que o agendador dispara.</summary>
    private static async Task<OperationResult> RunMaintenanceTaskAsync(IProcessRunner runner, string cliExecutable, MaintenanceTaskKind kind)
    {
        try
        {
            var run = await runner.RunAsync(new ProcessRunOptions(cliExecutable, ["schedule", "run", MaintenanceTaskNames.Name(kind)],
                Timeout: TimeSpan.FromHours(2))).ConfigureAwait(false);
            return run.ExitCode == 0
                ? OperationResult.Ok()
                : OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, $"a tarefa terminou com o código {run.ExitCode}.", run.ExitCode);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            return OperationResult.Fail(OperationErrorCode.ProcessLaunchFailed, $"não foi possível executar o winprovision.exe: {ex.Message}");
        }
    }

    /// <summary>Restrições escolhidas em Manutenção agendada: bateria, economia de bateria e conexão limitada.</summary>
    private static bool ShouldDeferAutoUpdates(AutoUpdateSettings preferences)
    {
        var power = new SystemPowerStatusProbe();
        return preferences.IsBlocked(power.Query() is { IsSuccess: true, Value: PowerSource.Battery },
            power.IsBatterySaverOn(), SystemPowerStatusProbe.IsNetworkMetered());
    }

}
