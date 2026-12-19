// Tela Configurações (BLOCO-36), organizada a partir das seções de UniGetUI.Avalonia.Views.Pages.SettingsPages
// (General, Notifications, Scheduler, Updates, Internet, Backup) — Copyright (c) 2025 Martí Climent — MIT License.
// As seções foram reescritas sobre os serviços do WinProvision (ISettingsStore, ISchedulerService, ICloudBackupService).
// Ver THIRD-PARTY-NOTICES.md (BLOCO-36).
using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Gist;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;
using WinProvision.Contracts.Settings;
using WinProvision.Core.Network;
using WinProvision.Contracts.Updates;
using WinProvision.Core.Diagnostics;
using WinProvision.Core.Elevation;
using WinProvision.Gui.Shared.Models;
using WinProvision.Platform.CloudBackup;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Features.Settings;

/// <summary>Opção de uma lista suspensa: <see cref="Value"/> é o valor gravado; <see cref="Label"/> é o texto exibido.</summary>
public sealed record SettingsChoice(string Value, string Label)
{
    /// <summary>A lista suspensa mostra o rótulo, não a representação padrão do record.</summary>
    public override string ToString() => Label;
}

/// <summary>
/// Configurações gerais do WinProvision: pacotes, notificações, logs, LAN, atualizações, agendamentos e backup em nuvem.
/// Lê e grava <see cref="AppSettings"/> por <see cref="ISettingsStore"/>, que valida antes de gravar. Nenhum segredo
/// passa por aqui: o token do GitHub fica no DPAPI, dentro de <see cref="ICloudBackupService"/>.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "SemaphoreSlim sem AvailableWaitHandle não aloca recurso nativo.")]
public sealed partial class SettingsViewModel : ObservableObject
{
    private static readonly SettingsChoice[] SourceChoices =
    [
        new("winget", "WinGet"),
        new("msstore", "Microsoft Store"),
        new("choco", "Chocolatey"),
        new("winps", "PowerShell 5.x"),
        new("pwsh", "PowerShell 7.x"),
    ];

    private static readonly SettingsChoice[] ScopeChoices =
    [
        new("default", Localizer.T("Installer default")),
        new("user", Localizer.T("Scope user")),
        new("machine", Localizer.T("Scope machine")),
    ];

    private static readonly SettingsChoice[] ThemeChoices =
    [
        new("light", Localizer.T("Light")),
        new("dark", Localizer.T("Dark")),
        new("auto", Localizer.T("Follow the system color scheme")),
    ];

    private static readonly SettingsChoice[] StartupChoices =
    [
        new("default", Localizer.T("Default")),
        new("discover", Localizer.T("Start page: Discover")),
        new("updates", Localizer.T("Start page: Updates")),
        new("installed", Localizer.T("Start page: Installed")),
        new("bundles", Localizer.T("Start page: Bundles")),
        new("settings", Localizer.T("Start page: Settings")),
    ];

    private static readonly SettingsChoice[] NavModeChoices =
    [
        new("auto", Localizer.T("Automatic")),
        new("docked", Localizer.T("Docked and open")),
        new("overlay", Localizer.T("Overlay, sliding")),
    ];

    private static readonly Dictionary<string, string> LanguageNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = "English",
        ["pt-BR"] = "Português (Brasil)",
    };

    /// <summary>Uma opção por pasta de idioma; o rótulo vem de <see cref="LanguageNames"/> ou do próprio código.</summary>
    private static SettingsChoice[] LanguageChoices()
    {
        var choices = LanguageEngine.AvailableLocales(Localizer.DefaultLanguagesRoot)
            .Select(locale => new SettingsChoice(locale, LanguageNames.GetValueOrDefault(locale, locale)))
            .ToArray();
        return choices.Length > 0 ? choices : [new SettingsChoice(LanguageEngine.FallbackLocale, "English")];
    }

    private const string CustomChoice = "custom";

    private static readonly SettingsChoice[] MaxBackupChoices =
    [
        new("0", Localizer.T("Keep all backups")),
        new("5", Localizer.T("Keep the last 5 backups")),
        new("10", Localizer.T("Keep the last 10 backups")),
        new("25", Localizer.T("Keep the last 25 backups")),
        new("50", Localizer.T("Keep the last 50 backups")),
        new(CustomChoice, Localizer.T("Custom...")),
    ];

    private readonly ISettingsStore _settings;
    private readonly ICloudBackupService _cloud;
    private readonly ISchedulerService _scheduler;
    private readonly Func<MaintenanceTaskKind, Task<OperationResult>> _runTask;
    private readonly string _cliExecutablePath;
    private readonly Func<string, Task<bool>> _confirm;
    private readonly Action<Action> _onUiThread;
    private readonly Action<Uri> _openUrl;
    private readonly Func<IReadOnlyList<CloudBackupEntry>, Task<CloudBackupEntry?>> _chooseBackup;
    private readonly Func<string, Task> _openBundle;
    private readonly IElevationCache? _elevationCache;
    private readonly ISecureSettingsStore? _secrets;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private bool _autoSave;
    private readonly Func<Task>? _manageAutoUpdates;
    private bool _loadingSchedules;
    private readonly Action _preferencesReplaced;
    private readonly IAppSelfUpdater? _selfUpdater;
    private readonly Func<string, Task<bool>> _confirmUpdate;
    private readonly Action _quitForUpdate;

    public IAsyncRelayCommand CheckForUpdatesCommand { get; }

    /// <summary>Backups em Gist secreto; <c>null</c> quando a composição não oferece o serviço.</summary>
    public GistBackupViewModel? Gist { get; }

    /// <summary>Código do Device Flow enquanto o GitHub não confirma o login.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAwaitingGitHub))]
    private string? _deviceUserCode;

    public bool IsAwaitingGitHub => DeviceUserCode is not null;

    private Uri? _verificationUri;

    public void OpenGitHub()
    {
        if (_verificationUri is { } url)
            _openUrl(url);
    }

    /// <summary>O serviço já gravou as configurações; a tela e o Agendador passam a segui-las.</summary>
    private async Task ApplyRestoredBackupAsync(GistBackupPayload payload, CancellationToken cancellationToken = default)
    {
        if (payload.SettingsJson is not null
            && await _settings.LoadAsync(cancellationToken) is { IsSuccess: true, Value: { } restored })
        {
            _preferencesReplaced();
            ApplyToFields(restored);
            if (await RegisterImportedSchedulesAsync(cancellationToken) is { } failure)
                StatusMessage = failure;
            await RefreshSchedulesAsync(cancellationToken);
        }

        if (payload.PackagesJson is { } packages)
            await _openBundle(packages);
    }

    [ObservableProperty]
    private string _updateCheckText = Localizer.T("Not checked yet in this session.");

    /// <summary>"Verificar agora": consulta o release e, com a confirmação do usuário, instala e fecha o app.</summary>
    public async Task CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        if (_selfUpdater is null)
            return;

        UpdateCheckText = Localizer.T("Checking...");
        var check = await _selfUpdater.CheckAsync(cancellationToken);
        if (!check.IsSuccess || check.Value is null)
        {
            UpdateCheckText = check.Message ?? Localizer.T("Could not check.");
            return;
        }

        var info = check.Value;
        if (!info.UpdateAvailable)
        {
            UpdateCheckText = string.Format(Localizer.T("You are already on the latest version ({0})."), info.CurrentVersion);
            return;
        }

        UpdateCheckText = string.Format(Localizer.T("Version {0} available (installed: {1})."), info.LatestVersion, info.CurrentVersion);
        if (!await _confirmUpdate(string.Format(Localizer.T("Install version {0} now? WinProvision Store will be closed."), info.LatestVersion)))
            return;

        UpdateCheckText = Localizer.T("Downloading the new version...");
        var applied = await _selfUpdater.ApplyAsync(cancellationToken);
        UpdateCheckText = applied.Message ?? (applied.IsSuccess ? Localizer.T("Installation started.") : Localizer.T("Install failed."));
        if (applied.IsSuccess)
            _quitForUpdate();
    }
    private readonly SemaphoreSlim _scheduleGate = new(1, 1);

    private static readonly HashSet<string> PersistedProperties =
    [
        nameof(SelectedSource), nameof(SelectedScope), nameof(IgnoredPackagesText), nameof(SelectedMinimumAge), nameof(MinimumAgeCustomText), nameof(WarnInstallerHostChange), nameof(NotificationsEnabled),
        nameof(NotifyUpdates), nameof(NotifyErrors), nameof(NotifySuccess), nameof(NotifyProgress),
        nameof(LogMaxMegabytesText), nameof(LogBackupCountText), nameof(RedactUsername), nameof(LanEnabled),
        nameof(ClearSuccessfulOperations), nameof(SelectedParallel), nameof(AskDesktopShortcuts), nameof(AskStartMenuShortcuts), nameof(InstallerDownloadDirectory), nameof(SelectedInstallerName), nameof(AutoUpdateEnabled), nameof(AutoUpdateOnlyMarked), nameof(AutoUpdateIntervalText),
        nameof(ReleaseApiUrlText), nameof(SelfUpdateEnabled), nameof(InstallWhenIdle), nameof(ShowReleaseNotes), nameof(IncludePrerelease),
        nameof(SkipOnMetered), nameof(SkipOnBattery), nameof(SkipOnBatterySaver),
        nameof(QuitAfterUpdates), nameof(QuitWhenNothingToInstall), nameof(QuitEvenWhenWindowOpen),
        nameof(CloudBackupEnabled), nameof(LocalBackupEnabled), nameof(BackupTimestamping), nameof(LocalDirectoryText),
        nameof(LocalFileNameText), nameof(SelectedMaxBackups), nameof(MaxBackupsCustomText),
        nameof(ProhibitElevation), nameof(CacheAdminOnce), nameof(CacheAdminPerBatch),
        nameof(AllowCustomArguments), nameof(AllowPrePostCommands), nameof(AllowCustomManagerPaths), nameof(AllowImportingArguments), nameof(AllowImportingCommands), nameof(ForceKillProcesses), nameof(ExpandEnvVarsWithPercentSyntax),
        nameof(WindowsUpdateEnabled), nameof(DriversEnabled), nameof(AgentSkillsEnabled), nameof(GitRepositoriesEnabled), nameof(ProvisioningEnabled), nameof(LanExtensionEnabled), nameof(OfficeExtensionEnabled),
        nameof(SelectedTheme), nameof(UseSystemFont), nameof(SelectedNavMode), nameof(SelectedLanguage),
        nameof(ShowIcons), nameof(ShowIllustrations), nameof(SelectUpdatesByDefault), nameof(SelectedStartup), nameof(AutoSoftwareRendering),
        nameof(KeepRunningInBackground), nameof(ShowTrayIcon), nameof(ShowVersionInTitleBar), nameof(DisableListingTimeout), nameof(OptimizeBackgroundCpu), nameof(InstallInstalledInBundles), nameof(IconDatabaseUrlText), nameof(CheckIntegrityAtStartup), nameof(WaitForInternet),
        nameof(ProxyEnabled), nameof(ProxyUrlText), nameof(ProxyAuthEnabled), nameof(ProxyUsernameText),
    ];

    /// <param name="settings">Preferências gerais (validadas na gravação).</param>
    /// <param name="cloud">Backup em nuvem e local.</param>
    /// <param name="scheduler">Agendador de tarefas de manutenção.</param>
    /// <param name="cliExecutablePath">Caminho do <c>winprovision.exe</c> registrado nas tarefas agendadas.</param>
    /// <param name="confirm">Confirmação explícita antes de redefinir as configurações.</param>
    /// <param name="onUiThread">Executa uma ação na thread da interface. Usado pelo login, que pode notificar de outra thread.</param>
    /// <param name="openUrl">Abre o navegador na página de autorização do GitHub.</param>
    /// <param name="chooseBackup">Pergunta qual backup da nuvem restaurar; <c>null</c> cancela.</param>
    /// <param name="openBundle">Abre o backup baixado em Coleções de pacotes.</param>
    public SettingsViewModel(
        ISettingsStore settings,
        ICloudBackupService cloud,
        ISchedulerService scheduler,
        string cliExecutablePath,
        Func<string, Task<bool>> confirm,
        Action<Action>? onUiThread = null,
        IElevationCache? elevationCache = null,
        Action<Uri>? openUrl = null,
        Func<IReadOnlyList<CloudBackupEntry>, Task<CloudBackupEntry?>>? chooseBackup = null,
        Func<string, Task>? openBundle = null,
        Func<MaintenanceTaskKind, Task<OperationResult>>? runTask = null,
        Func<Task>? manageAutoUpdates = null,
        Action? preferencesReplaced = null,
        IAppSelfUpdater? selfUpdater = null,
        Func<string, Task<bool>>? confirmUpdate = null,
        Action? quitForUpdate = null,
        ISecureSettingsStore? secrets = null,
        IGistBackupService? gists = null,
        Func<string, Task<bool>>? confirmGist = null)
    {
        if (gists is not null)
        {
            Gist = new GistBackupViewModel(gists, confirmGist ?? (_ => Task.FromResult(false)), () => PendingSave,
                payload => ApplyRestoredBackupAsync(payload), message => StatusMessage = message);
        }

        _secrets = secrets;
        _selfUpdater = selfUpdater;
        _confirmUpdate = confirmUpdate ?? (_ => Task.FromResult(false));
        _quitForUpdate = quitForUpdate ?? (() => { });
        CheckForUpdatesCommand = new AsyncRelayCommand(() => CheckForUpdatesAsync());
        _preferencesReplaced = preferencesReplaced ?? (() => { });
        _manageAutoUpdates = manageAutoUpdates;
        _runTask = runTask ?? (kind => scheduler.RunAsync(kind, background: false));
        _openUrl = openUrl ?? (_ => { });
        _chooseBackup = chooseBackup ?? (_ => Task.FromResult<CloudBackupEntry?>(null));
        _openBundle = openBundle ?? (_ => Task.CompletedTask);
        MaxBackupsOptions = [.. MaxBackupChoices];
        SelectedMaxBackups = MaxBackupsOptions[0];
        _elevationCache = elevationCache;
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _cloud = cloud ?? throw new ArgumentNullException(nameof(cloud));
        _scheduler = scheduler ?? throw new ArgumentNullException(nameof(scheduler));
        ArgumentException.ThrowIfNullOrWhiteSpace(cliExecutablePath);
        _cliExecutablePath = cliExecutablePath;
        _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
        _onUiThread = onUiThread ?? (action => action());

        SourceOptions = [.. SourceChoices];
        ScopeOptions = [.. ScopeChoices];
        SelectedSource = SourceOptions[0];
        SelectedScope = ScopeOptions[0];
        _selectedTheme = ThemeOptions[2];
        _selectedNavMode = NavModeOptions[0];
        _selectedStartup = StartupOptions[0];
        _selectedLanguage = LanguageOptions[0];

        MaintenanceTasks =
        [
            NewTask(MaintenanceTaskKind.CheckUpdates, Localizer.T("Check package updates"),
                Localizer.T("Looks for new versions of installed packages"), "icon:action.refresh"),
            NewTask(MaintenanceTaskKind.AutoUpdatePackages, Localizer.T("Install available updates (settings)"),
                Localizer.T("Updates packages, respecting the ignored list"), "icon:status.processing"),
            NewTask(MaintenanceTaskKind.LocalBackup, Localizer.T("Local package backup (settings)"),
                Localizer.T("Saves the list of installed packages to the local backup folder"), "icon:hardware.storage"),
            NewTask(MaintenanceTaskKind.CloudBackup, Localizer.T("Cloud package backup (settings)"),
                Localizer.T("Saves the list of installed packages to the configured cloud backup"), "icon:object.cloud"),
            NewTask(MaintenanceTaskKind.CleanupCache, Localizer.T("Clear the cache"),
                Localizer.T("Deletes installers and temporary WinProvision files older than 7 days"), "icon:hardware.storage"),
        ];
        SelfUpdateTask = NewTask(MaintenanceTaskKind.SelfUpdate, Localizer.T("Update WinProvision Store"),
            Localizer.T("Checks for and applies new app versions"), "icon:action.refresh");
        Schedules = [.. MaintenanceTasks, SelfUpdateTask];

        ReleaseElevationCacheCommand = new AsyncRelayCommand(ReleaseElevationCacheAsync);
        LoadCommand = new AsyncRelayCommand(() => LoadAsync(), () => !IsBusy);
        SaveCommand = new AsyncRelayCommand(() => SaveAsync(), () => !IsBusy);
        LoginCommand = new AsyncRelayCommand(LoginAsync, () => !IsBusy);
        LoginCancelCommand = new RelayCommand(LoginCommand.Cancel);
        LogoutCommand = new AsyncRelayCommand(() => LogoutAsync(), () => !IsBusy);
        CloudBackupNowCommand = new AsyncRelayCommand(() => CloudBackupNowAsync(), () => !IsBusy);
        RestoreCloudCommand = new AsyncRelayCommand(() => RestoreCloudAsync(), () => !IsBusy);
        LocalBackupNowCommand = new AsyncRelayCommand(() => LocalBackupNowAsync(), () => !IsBusy);
    }

    // ── Interface (BLOCO-109) ─────────────────────────────────────────────

    public IReadOnlyList<SettingsChoice> ThemeOptions { get; } = ThemeChoices;

    public IReadOnlyList<SettingsChoice> NavModeOptions { get; } = NavModeChoices;

    /// <summary>Idiomas encontrados em Languages/ (uma pasta por locale). Vale após reiniciar.</summary>
    public IReadOnlyList<SettingsChoice> LanguageOptions { get; } = LanguageChoices();

    [ObservableProperty]
    private SettingsChoice _selectedLanguage;

    [ObservableProperty]
    private SettingsChoice _selectedTheme;

    [ObservableProperty]
    private bool _useSystemFont;

    [ObservableProperty]
    private SettingsChoice _selectedNavMode;

    public IReadOnlyList<SettingsChoice> StartupOptions { get; } = StartupChoices;

    [ObservableProperty]
    private SettingsChoice _selectedStartup;

    /// <summary>"Redefinir" a ordem do menu: quem hospeda o shell devolve as páginas ao lugar padrão.</summary>
    public event Action? NavigationResetRequested;

    public void ResetNavigationOrder() => NavigationResetRequested?.Invoke();

    /// <summary>Renderização por software sem GPU; lida só na inicialização do aplicativo.</summary>
    [ObservableProperty]
    private bool _autoSoftwareRendering = true;

    [ObservableProperty]
    private bool _keepRunningInBackground;

    [ObservableProperty]
    private bool _showTrayIcon = true;

    /// <summary>O ícone só existe com o modo segundo plano ligado; o cartão dele acompanha.</summary>
    public bool TrayIconCardEnabled => KeepRunningInBackground;

    /// <summary>Abre as configurações de aplicativos de inicialização do Windows.</summary>
    public event Action? StartupSettingsRequested;

    public void OpenStartupSettings() => StartupSettingsRequested?.Invoke();

    partial void OnKeepRunningInBackgroundChanged(bool value) => OnPropertyChanged(nameof(TrayIconCardEnabled));

    [ObservableProperty]
    private bool _showIcons = true;

    [ObservableProperty]
    private bool _showIllustrations = true;

    [ObservableProperty]
    private bool _showVersionInTitleBar;

    [ObservableProperty]
    private bool _disableListingTimeout;

    [ObservableProperty]
    private bool _optimizeBackgroundCpu = true;

    [ObservableProperty]
    private bool _installInstalledInBundles;

    [ObservableProperty]
    private string _iconDatabaseUrlText = string.Empty;

    [ObservableProperty]
    private bool _checkIntegrityAtStartup = true;

    [ObservableProperty]
    private bool _waitForInternet = true;

    // Proxy (BLOCO-135). A senha não é gravada no settings.json: vai para o cofre DPAPI e o campo é limpo em seguida.
    [ObservableProperty]
    private bool _proxyEnabled;

    [ObservableProperty]
    private string _proxyUrlText = string.Empty;

    [ObservableProperty]
    private bool _proxyAuthEnabled;

    [ObservableProperty]
    private string _proxyUsernameText = string.Empty;

    [ObservableProperty]
    private string _proxyPasswordText = string.Empty;

    /// <summary>Verdadeiro quando já existe uma senha de proxy guardada.</summary>
    [ObservableProperty]
    private bool _proxyPasswordSaved;

    /// <summary>O proxy mudou (ligado, endereço, usuário ou senha); o aplicativo relê tudo e reaplica.</summary>
    public event Action? ProxyChanged;

    partial void OnProxyPasswordTextChanged(string value)
    {
        if (_secrets is null || string.IsNullOrEmpty(value))
            return;

        PendingSecret = SaveProxyPasswordAsync(value);
    }

    public Task PendingSecret { get; private set; } = Task.CompletedTask;

    private async Task NotifyProxyChangedAfterAsync(Task save)
    {
        await save.ConfigureAwait(false);
        _onUiThread(() => ProxyChanged?.Invoke());
    }

    private async Task SaveProxyPasswordAsync(string password)
    {
        await PendingSave.ConfigureAwait(false);
        var result = await _secrets!.SetSecretAsync(ProxyRuntime.PasswordSecret, password).ConfigureAwait(false);
        _onUiThread(() =>
        {
            ProxyPasswordSaved = result.IsSuccess;
            ProxyPasswordText = string.Empty;
            ProxyChanged?.Invoke();
        });
    }

    [ObservableProperty]
    private bool _selectUpdatesByDefault = true;

    [ObservableProperty]
    private string _iconCacheText = "";

    private WinProvision.Platform.Icons.BoundedIconCache? _iconCache;

    /// <summary>Cache de ícones em disco: mostra o tamanho e permite limpar (BLOCO-110).</summary>
    public WinProvision.Platform.Icons.BoundedIconCache? IconCache
    {
        get => _iconCache;
        set
        {
            _iconCache = value;
            RefreshIconCacheText();
        }
    }

    public void RefreshIconCacheText() =>
        IconCacheText = _iconCache is null ? "" : string.Format(Localizer.T("Uses {0} on disk."), FormatCacheSize(_iconCache.TotalBytes));

    /// <summary>Esvazia o cache de ícones e atualiza o texto de tamanho.</summary>
    public void ClearIconCache()
    {
        if (_iconCache is null)
            return;

        var freed = _iconCache.Clear();
        IconCacheText = string.Format(Localizer.T("Cache cleared: {0} freed."), FormatCacheSize(freed));
        StatusMessage = Localizer.T("Icon cache cleared.");
    }

    private static string FormatCacheSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024d:0.#} KB",
        _ => $"{bytes / (1024d * 1024d):0.#} MB",
    };

    /// <summary>Disparado quando o usuário muda tema, fonte ou menu, e depois de carregar, importar ou redefinir.</summary>
    public event Action<InterfaceSettings>? InterfaceChanged;

    private InterfaceSettings CurrentInterface => new()
    {
        Theme = SelectedTheme.Value,
        UseSystemFont = UseSystemFont,
        NavMenuMode = SelectedNavMode.Value,
        StartupPage = SelectedStartup.Value,
        AutoSoftwareRendering = AutoSoftwareRendering,
        KeepRunningInBackground = KeepRunningInBackground,
        ShowTrayIcon = ShowTrayIcon,
        ShowIcons = ShowIcons,
        ShowIllustrations = ShowIllustrations,
        SelectUpdatesByDefault = SelectUpdatesByDefault,
        ShowVersionInTitleBar = ShowVersionInTitleBar,
        DisableListingTimeout = DisableListingTimeout,
        OptimizeBackgroundCpu = OptimizeBackgroundCpu,
        InstallInstalledInBundles = InstallInstalledInBundles,
        IconDatabaseUrl = HttpsUrlOrNull(IconDatabaseUrlText),
        CheckIntegrityAtStartup = CheckIntegrityAtStartup,
        WaitForInternet = WaitForInternet,
    };

    private ProxySettings CurrentProxy => new()
    {
        Enabled = ProxyEnabled,
        Url = ProxyRuntime.IsValidProxyUrl(ProxyUrlText, out _) ? ProxyUrlText.Trim() : null,
        AuthEnabled = ProxyAuthEnabled,
        Username = NullIfBlank(ProxyUsernameText),
    };

    // ── Opções das listas suspensas ───────────────────────────────────────

    public IReadOnlyList<SettingsChoice> SourceOptions { get; }

    public IReadOnlyList<string> ParallelOptions { get; } = ["1", "2", "3", "4", "5", "6", "8", "10", "15", "20"];

    [ObservableProperty]
    private string _selectedParallel = "1";

    [ObservableProperty]
    private bool _askDesktopShortcuts;

    [ObservableProperty]
    private bool _askStartMenuShortcuts;

    /// <summary>Encerra à força os processos que não fecham quando pedido, antes de instalar, atualizar ou remover.</summary>
    [ObservableProperty]
    private bool _forceKillProcesses;

    /// <summary>Usa a sintaxe %VARIÁVEL% (em vez de &lt;VARIÁVEL&gt;) nos argumentos e locais personalizados.</summary>
    [ObservableProperty]
    private bool _expandEnvVarsWithPercentSyntax;

    private static readonly SettingsChoice[] InstallerNameChoices =
    [
        new("publisher", Localizer.T("Default (manager name)")),
        new("name_version", Localizer.T("Name and version")),
        new("id_version", Localizer.T("Identifier and version")),
        new("publisher_version", Localizer.T("Manager name and version")),
    ];

    public IReadOnlyList<SettingsChoice> InstallerNameOptions { get; } = InstallerNameChoices;

    [ObservableProperty]
    private SettingsChoice _selectedInstallerName = InstallerNameChoices[0];

    /// <summary>Pasta padrão dos instaladores baixados; vazio = perguntar a cada download.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomDownloadDirectorySet), nameof(DownloadDirectoryLabel))]
    private string _installerDownloadDirectory = string.Empty;

    public bool IsCustomDownloadDirectorySet => !string.IsNullOrWhiteSpace(InstallerDownloadDirectory);

    public string DownloadDirectoryLabel => IsCustomDownloadDirectorySet ? InstallerDownloadDirectory : Localizer.T("No default folder: the location is asked for each download");

    public IReadOnlyList<SettingsChoice> ScopeOptions { get; }

    private static readonly SettingsChoice[] MinimumAgeChoices =
    [
        new("none", Localizer.T("No minimum")),
        new("1", Localizer.T("1 day")),
        new("3", Localizer.T("3 days")),
        new("7", Localizer.T("7 days")),
        new("14", Localizer.T("14 days")),
        new("30", Localizer.T("30 days")),
        new(CustomChoice, Localizer.T("Custom...")),
    ];

    /// <summary>Idade mínima de uma atualização para aparecer na lista.</summary>
    public IReadOnlyList<SettingsChoice> MinimumAgeOptions { get; } = [.. MinimumAgeChoices];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomMinimumAge))]
    private SettingsChoice _selectedMinimumAge = MinimumAgeChoices[0];

    [ObservableProperty]
    private string _minimumAgeCustomText = "7";

    /// <summary>Avisar quando o host do instalador mudar (WinGet). Na configuração a chave é a inversa.</summary>
    [ObservableProperty]
    private bool _warnInstallerHostChange = true;

    public bool IsCustomMinimumAge => SelectedMinimumAge.Value == CustomChoice;

    /// <summary>Tarefas da página Manutenção agendada.</summary>
    public IReadOnlyList<ScheduledTaskViewModel> MaintenanceTasks { get; }

    /// <summary>Todas as tarefas, inclusive a atualização do aplicativo.</summary>
    public IReadOnlyList<ScheduledTaskViewModel> Schedules { get; }

    public ScheduledTaskViewModel SelfUpdateTask { get; }

    /// <summary>A última gravação disparada pela mudança de um campo.</summary>
    public Task PendingSave { get; private set; } = Task.CompletedTask;

    /// <summary>Como no UniGetUI, cada mudança é gravada na hora (depois que as preferências foram carregadas).</summary>
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(WindowsUpdateEnabled) or nameof(DriversEnabled)
            or nameof(AgentSkillsEnabled) or nameof(GitRepositoriesEnabled)
            or nameof(ProvisioningEnabled) or nameof(LanExtensionEnabled) or nameof(OfficeExtensionEnabled))
            ExtensionsChanged?.Invoke(CurrentExtensions);
        if (_autoSave && e.PropertyName is nameof(SelectedTheme) or nameof(UseSystemFont) or nameof(SelectedNavMode)
            or nameof(KeepRunningInBackground) or nameof(ShowTrayIcon)
            or nameof(ShowIcons) or nameof(ShowIllustrations) or nameof(SelectUpdatesByDefault) or nameof(ShowVersionInTitleBar)
            or nameof(DisableListingTimeout) or nameof(OptimizeBackgroundCpu) or nameof(InstallInstalledInBundles) or nameof(IconDatabaseUrlText) or nameof(CheckIntegrityAtStartup) or nameof(WaitForInternet))
            InterfaceChanged?.Invoke(CurrentInterface);
        if (_autoSave && e.PropertyName is { } name && PersistedProperties.Contains(name))
        {
            var save = SaveCoreAsync(CancellationToken.None);
            PendingSave = name is nameof(ProxyEnabled) or nameof(ProxyUrlText) or nameof(ProxyAuthEnabled) or nameof(ProxyUsernameText)
                ? NotifyProxyChangedAfterAsync(save)
                : save;
        }
    }

    // ── Comandos ──────────────────────────────────────────────────────────

    public IAsyncRelayCommand LoadCommand { get; }

    public IAsyncRelayCommand SaveCommand { get; }

    public IAsyncRelayCommand LoginCommand { get; }

    public IRelayCommand LoginCancelCommand { get; }

    public IAsyncRelayCommand LogoutCommand { get; }

    public IAsyncRelayCommand CloudBackupNowCommand { get; }

    public IAsyncRelayCommand RestoreCloudCommand { get; }

    public IAsyncRelayCommand LocalBackupNowCommand { get; }

    // ── Pacotes ───────────────────────────────────────────────────────────

    [ObservableProperty]
    private SettingsChoice _selectedSource;

    [ObservableProperty]
    private SettingsChoice _selectedScope;

    /// <summary>Identificadores separados por vírgula, ignorados nas atualizações automáticas.</summary>
    [ObservableProperty]
    private string _ignoredPackagesText = string.Empty;

    // ── Notificações, logs e LAN ──────────────────────────────────────────

    [ObservableProperty]
    private bool _notificationsEnabled = true;

    [ObservableProperty]
    private bool _notifyUpdates = true;

    [ObservableProperty]
    private bool _notifyErrors = true;

    [ObservableProperty]
    private bool _notifySuccess;

    [ObservableProperty]
    private bool _notifyProgress;

    [ObservableProperty]
    private string _logMaxMegabytesText = "5";

    [ObservableProperty]
    private string _logBackupCountText = "1";

    [ObservableProperty]
    private bool _redactUsername;

    [ObservableProperty]
    private bool _lanEnabled;

    // ── Extensões ─────────────────────────────────────────────────────────

    [ObservableProperty]
    private bool _windowsUpdateEnabled;

    [ObservableProperty]
    private bool _driversEnabled;

    [ObservableProperty]
    private bool _agentSkillsEnabled;

    [ObservableProperty]
    private bool _gitRepositoriesEnabled;

    [ObservableProperty]
    private bool _provisioningEnabled;

    [ObservableProperty]
    private bool _lanExtensionEnabled;

    [ObservableProperty]
    private bool _officeExtensionEnabled;

    /// <summary>As extensões ligadas mudaram (chave, importação ou redefinição): a barra lateral acompanha.</summary>
    public event Action<ExtensionSettings>? ExtensionsChanged;

    private ExtensionSettings CurrentExtensions => new()
    {
        WindowsUpdate = WindowsUpdateEnabled,
        Drivers = DriversEnabled,
        AgentSkills = AgentSkillsEnabled,
        GitRepositories = GitRepositoriesEnabled,
        Provisioning = ProvisioningEnabled,
        Lan = LanExtensionEnabled,
        Office = OfficeExtensionEnabled,
    };

    // ── Operações ─────────────────────────────────────────────────────────

    /// <summary>Limpa do painel as operações bem-sucedidas após 5 segundos.</summary>
    [ObservableProperty]
    private bool _clearSuccessfulOperations = true;

    // ── Direitos de administrador ─────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsElevationAllowed))]
    private bool _prohibitElevation;

    [ObservableProperty]
    private bool _cacheAdminOnce;

    [ObservableProperty]
    private bool _cacheAdminPerBatch;

    [ObservableProperty]
    private bool _allowCustomArguments;

    [ObservableProperty]
    private bool _allowPrePostCommands;

    [ObservableProperty]
    private bool _allowCustomManagerPaths;

    [ObservableProperty]
    private bool _allowImportingArguments;

    [ObservableProperty]
    private bool _allowImportingCommands;

    /// <summary>Os cartões de cache só valem quando a elevação não está proibida.</summary>
    public bool IsElevationAllowed => !ProhibitElevation;

    public IAsyncRelayCommand ReleaseElevationCacheCommand { get; }

    private async Task ReleaseElevationCacheAsync()
    {
        if (_elevationCache is null)
            return;

        var result = await _elevationCache.ReleaseAsync();
        StatusMessage = result.IsSuccess
            ? Localizer.T("The saved permission was ended.")
            : result.Message ?? Localizer.T("Could not end the saved permission.");
    }

    // ── Atualizações ──────────────────────────────────────────────────────

    [ObservableProperty]
    private bool _autoUpdateOnlyMarked;

    [ObservableProperty]
    private bool _skipOnMetered = true;

    [ObservableProperty]
    private bool _skipOnBattery = true;

    [ObservableProperty]
    private bool _skipOnBatterySaver = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAutomaticQuitEnabled))]
    private bool _quitAfterUpdates;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAutomaticQuitEnabled))]
    private bool _quitWhenNothingToInstall;

    [ObservableProperty]
    private bool _quitEvenWhenWindowOpen;

    public bool IsAutomaticQuitEnabled => QuitAfterUpdates || QuitWhenNothingToInstall;

    [ObservableProperty]
    private bool _autoUpdateEnabled;

    [ObservableProperty]
    private string _autoUpdateIntervalText = "24";

    [ObservableProperty]
    private bool _selfUpdateEnabled;

    [ObservableProperty]
    private bool _installWhenIdle;

    [ObservableProperty]
    private bool _showReleaseNotes = true;

    [ObservableProperty]
    private bool _includePrerelease;

    /// <summary>URL HTTPS de <c>releases/latest</c> do GitHub. Vazio desabilita a atualização do aplicativo.</summary>
    [ObservableProperty]
    private string _releaseApiUrlText = string.Empty;

    // ── Backup em nuvem e local ───────────────────────────────────────────

    [ObservableProperty]
    private bool _isLoggedIn;

    [ObservableProperty]
    private string _cloudStatusText = Localizer.T("Checking login...");

    [ObservableProperty]
    private string _cloudSubtitle = string.Empty;

    [ObservableProperty]
    private Bitmap? _avatar;

    [ObservableProperty]
    private bool _cloudBackupEnabled;

    [ObservableProperty]
    private bool _localBackupEnabled;

    [ObservableProperty]
    private bool _backupTimestamping;

    /// <summary>Pasta escolhida; vazio usa a padrão.</summary>
    [ObservableProperty]
    private string _localDirectoryText = string.Empty;

    /// <summary>Pasta em uso, para exibição.</summary>
    [ObservableProperty]
    private string _localDirectoryLabel = string.Empty;

    [ObservableProperty]
    private string _localFileNameText = string.Empty;

    public IReadOnlyList<SettingsChoice> MaxBackupsOptions { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomMaxBackups))]
    private SettingsChoice _selectedMaxBackups = null!;

    [ObservableProperty]
    private string _maxBackupsCustomText = "0";

    public bool IsCustomMaxBackups => SelectedMaxBackups.Value == CustomChoice;

    /// <summary>Busca do nome e da foto da conta, feita em segundo plano.</summary>
    public Task PendingAccount { get; private set; } = Task.CompletedTask;

    // ── Estado geral ──────────────────────────────────────────────────────

    [ObservableProperty]
    private string _statusMessage = Localizer.T("Load the settings to start.");

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    [NotifyCanExecuteChangedFor(nameof(LogoutCommand))]
    [NotifyCanExecuteChangedFor(nameof(CloudBackupNowCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCloudCommand))]
    [NotifyCanExecuteChangedFor(nameof(LocalBackupNowCommand))]
    private bool _isBusy;

    // ── Carregamento ──────────────────────────────────────────────────────

    /// <summary>Lê as preferências, o estado do login e os agendamentos. Falhas aparecem na mensagem de status.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            var loaded = await _settings.LoadAsync(cancellationToken);
            if (!loaded.IsSuccess || loaded.Value is null)
            {
                StatusMessage = loaded.Message ?? Localizer.T("Could not read the settings.");
                return;
            }

            ApplyToFields(loaded.Value);
            _autoSave = true;
            await RefreshCloudStatusAsync(cancellationToken);
            await RefreshSchedulesAsync(cancellationToken);
            StatusMessage = Localizer.T("Settings loaded.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyToFields(AppSettings settings)
    {
        // Preencher os campos a partir do arquivo não deve regravá-lo.
        var autoSave = _autoSave;
        _autoSave = false;
        SelectedSource = SourceOptions.First(option => option.Value == settings.Packages.DefaultSource);
        SelectedScope = ScopeOptions.First(option => option.Value == settings.Packages.DefaultScope);
        IgnoredPackagesText = string.Join(", ", settings.Packages.IgnoredPackages);
        SelectedMinimumAge = MinimumAgeOptions.FirstOrDefault(option => option.Value == settings.Packages.MinimumUpdateAge) ?? MinimumAgeOptions[0];
        MinimumAgeCustomText = settings.Packages.MinimumUpdateAgeCustomDays.ToString(System.Globalization.CultureInfo.InvariantCulture);
        WarnInstallerHostChange = !settings.Packages.DisableInstallerHostChangeWarning;

        NotificationsEnabled = settings.Notifications.Enabled;
        // O antigo nível "errors" (CLI) aparece aqui como apenas o aviso de falhas ligado.
        var errorsOnly = string.Equals(settings.Notifications.Level, "errors", StringComparison.OrdinalIgnoreCase);
        NotifyUpdates = !errorsOnly && settings.Notifications.Updates;
        NotifyErrors = settings.Notifications.Errors;
        NotifySuccess = !errorsOnly && settings.Notifications.Success;
        NotifyProgress = !errorsOnly && settings.Notifications.Progress;

        LogMaxMegabytesText = settings.Logs.MaxMegabytes.ToString(System.Globalization.CultureInfo.InvariantCulture);
        LogBackupCountText = settings.Logs.BackupCount.ToString(System.Globalization.CultureInfo.InvariantCulture);

        RedactUsername = settings.Logs.RedactUsername;
        ApplyRedaction(settings);

        LanEnabled = settings.Lan.Enabled;
        ClearSuccessfulOperations = !settings.KeepSuccessfulOperations;
        AskDesktopShortcuts = settings.AskDeleteDesktopShortcuts;
        AskStartMenuShortcuts = settings.AskDeleteStartMenuShortcuts;
        InstallerDownloadDirectory = settings.InstallerDownloadDirectory ?? string.Empty;
        SelectedInstallerName = InstallerNameChoices.FirstOrDefault(c => c.Value == settings.InstallerFileNameScheme) ?? InstallerNameChoices[0];
        SelectedParallel = ParallelOptions.FirstOrDefault(option => option == settings.ParallelOperations.ToString(System.Globalization.CultureInfo.InvariantCulture)) ?? "1";

        ProhibitElevation = settings.Elevation.Prohibited;
        CacheAdminOnce = settings.Elevation.CacheOnce;
        CacheAdminPerBatch = settings.Elevation.CachePerBatch;
        AllowCustomArguments = settings.InstallOptions.AllowCustomArguments;
        AllowPrePostCommands = settings.InstallOptions.AllowPrePostCommands;
        AllowCustomManagerPaths = settings.Managers.AllowCustomPaths;
        AllowImportingArguments = settings.InstallOptions.AllowImportingArguments;
        AllowImportingCommands = settings.InstallOptions.AllowImportingCommands;
        ForceKillProcesses = settings.InstallOptions.ForceKillProcesses;
        ExpandEnvVarsWithPercentSyntax = settings.InstallOptions.ExpandEnvVarsWithPercentSyntax;

        WindowsUpdateEnabled = settings.Extensions.WindowsUpdate;
        DriversEnabled = settings.Extensions.Drivers;
        AgentSkillsEnabled = settings.Extensions.AgentSkills;
        GitRepositoriesEnabled = settings.Extensions.GitRepositories;
        ProvisioningEnabled = settings.Extensions.Provisioning;
        LanExtensionEnabled = settings.Extensions.Lan;
        OfficeExtensionEnabled = settings.Extensions.Office;

        AutoUpdateEnabled = settings.AutoUpdate.Enabled;
        SelfUpdateEnabled = settings.AutoUpdate.SelfUpdateEnabled;
        InstallWhenIdle = settings.AutoUpdate.InstallWhenIdle;
        ShowReleaseNotes = settings.AutoUpdate.ShowReleaseNotes;
        IncludePrerelease = settings.AutoUpdate.IncludePrerelease;
        AutoUpdateOnlyMarked = settings.AutoUpdate.OnlyMarked;
        SkipOnMetered = settings.AutoUpdate.SkipOnMetered;
        SkipOnBattery = settings.AutoUpdate.SkipOnBattery;
        SkipOnBatterySaver = settings.AutoUpdate.SkipOnBatterySaver;
        QuitAfterUpdates = settings.AutoUpdate.QuitAfterUpdates;
        QuitWhenNothingToInstall = settings.AutoUpdate.QuitWhenNothingToInstall;
        QuitEvenWhenWindowOpen = settings.AutoUpdate.QuitEvenWhenWindowOpen;
        AutoUpdateIntervalText = settings.AutoUpdate.IntervalHours.ToString(System.Globalization.CultureInfo.InvariantCulture);
        ReleaseApiUrlText = settings.AutoUpdate.ReleaseApiUrl ?? string.Empty;

        var backup = settings.CloudBackup;
        CloudBackupEnabled = backup.CloudEnabled;
        LocalBackupEnabled = backup.LocalEnabled;
        BackupTimestamping = backup.Timestamping;
        LocalDirectoryText = backup.LocalDirectory ?? string.Empty;
        LocalFileNameText = backup.LocalFileName ?? string.Empty;
        var max = backup.MaxLocalBackups.ToString(System.Globalization.CultureInfo.InvariantCulture);
        MaxBackupsCustomText = max;
        SelectedMaxBackups = MaxBackupsOptions.FirstOrDefault(option => option.Value == max) ?? MaxBackupsOptions[^1];

        SelectedTheme = ThemeOptions.FirstOrDefault(option => option.Value == settings.Interface.Theme) ?? ThemeOptions[2];
        UseSystemFont = settings.Interface.UseSystemFont;
        SelectedNavMode = NavModeOptions.FirstOrDefault(option => option.Value == settings.Interface.NavMenuMode) ?? NavModeOptions[0];
        SelectedStartup = StartupOptions.FirstOrDefault(option => option.Value == settings.Interface.StartupPage) ?? StartupOptions[0];
        SelectedLanguage = LanguageOptions.FirstOrDefault(option => string.Equals(option.Value, settings.DisplayLanguage, StringComparison.OrdinalIgnoreCase)) ?? LanguageOptions[0];
        AutoSoftwareRendering = settings.Interface.AutoSoftwareRendering;
        KeepRunningInBackground = settings.Interface.KeepRunningInBackground;
        ShowTrayIcon = settings.Interface.ShowTrayIcon;
        ShowIcons = settings.Interface.ShowIcons;
        ShowIllustrations = settings.Interface.ShowIllustrations;
        SelectUpdatesByDefault = settings.Interface.SelectUpdatesByDefault;
        ShowVersionInTitleBar = settings.Interface.ShowVersionInTitleBar;
        DisableListingTimeout = settings.Interface.DisableListingTimeout;
        OptimizeBackgroundCpu = settings.Interface.OptimizeBackgroundCpu;
        InstallInstalledInBundles = settings.Interface.InstallInstalledInBundles;
        IconDatabaseUrlText = settings.Interface.IconDatabaseUrl ?? string.Empty;
        CheckIntegrityAtStartup = settings.Interface.CheckIntegrityAtStartup;
        WaitForInternet = settings.Interface.WaitForInternet;
        ProxyEnabled = settings.Proxy.Enabled;
        ProxyUrlText = settings.Proxy.Url ?? string.Empty;
        ProxyAuthEnabled = settings.Proxy.AuthEnabled;
        ProxyUsernameText = settings.Proxy.Username ?? string.Empty;
        _autoSave = autoSave;
        InterfaceChanged?.Invoke(CurrentInterface);
    }

    private static void ApplyRedaction(AppSettings settings) =>
        LogSanitizer.HiddenUserName = settings.Logs.RedactUsername ? Environment.UserName : null;

    // ── Importar, exportar e redefinir ────────────────────────────────────

    public async Task ExportSettingsAsync(string path, CancellationToken cancellationToken = default)
    {
        var result = await _settings.ExportAsync(path, cancellationToken);
        StatusMessage = result.IsSuccess ? Localizer.T("Settings exported.") : result.Message ?? Localizer.T("Export failed.");
    }

    public async Task ImportSettingsAsync(string path, CancellationToken cancellationToken = default)
    {
        await PendingSave;
        var result = await _settings.ImportAsync(path, cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            StatusMessage = result.Message ?? Localizer.T("Import failed.");
            return;
        }

        _preferencesReplaced();
        ApplyToFields(result.Value);
        var failure = await RegisterImportedSchedulesAsync(cancellationToken);
        await RefreshSchedulesAsync(cancellationToken);
        StatusMessage = failure ?? Localizer.T("Settings imported. Custom arguments and pre/post commands must be turned on in Administrator.");
    }

    public async Task ResetSettingsAsync(CancellationToken cancellationToken = default)
    {
        if (!await _confirm(Localizer.T("Reset all WinProvision Store settings to default? Ignored updates, ")
                + Localizer.T("installation options, Git repositories and scheduled tasks will also be deleted.")))
            return;

        await PendingSave;

        // As tarefas saem do Agendador antes de o arquivo que as descreve ser apagado.
        foreach (var row in Schedules)
        {
            var disabled = await _scheduler.DisableAsync(row.Kind, cancellationToken);
            if (!disabled.IsSuccess)
            {
                StatusMessage = disabled.Message ?? string.Format(Localizer.T("{0}: could not remove the scheduled task."), row.Title);
                return;
            }
        }

        var result = await _settings.ResetAsync(cancellationToken);
        if (!result.IsSuccess)
        {
            StatusMessage = result.Message ?? Localizer.T("Reset failed.");
            return;
        }

        _preferencesReplaced();
        ApplyToFields(new AppSettings());
        await RefreshSchedulesAsync(cancellationToken);
        StatusMessage = Localizer.T("Settings reset.");
    }

    /// <summary>Deixa o Agendador de Tarefas igual ao agendamento importado. Devolve a primeira falha.</summary>
    private async Task<string?> RegisterImportedSchedulesAsync(CancellationToken cancellationToken)
    {
        var listed = await _scheduler.ListAsync(inspectTaskScheduler: false, cancellationToken);
        if (!listed.IsSuccess || listed.Value is null)
            return listed.Message ?? Localizer.T("Imported, but the schedule could not be read.");

        string? failure = null;
        foreach (var info in listed.Value)
        {
            var result = info.Enabled
                ? await _scheduler.ApplyAsync(info.Kind, info.Schedule ?? new ScheduleSpec(IntervalMinutes: info.IntervalHours * 60),
                    _cliExecutablePath, cancellationToken)
                : await _scheduler.DisableAsync(info.Kind, cancellationToken);
            if (!result.IsSuccess)
                failure ??= result.Message ?? Localizer.T("Imported, but a scheduled task could not be registered.");
        }

        return failure;
    }

    // ── Gravação ──────────────────────────────────────────────────────────

    /// <summary>
    /// Monta as preferências a partir dos campos e grava. Campos numéricos mal formados são recusados antes da gravação;
    /// faixas e formatos são validados pelo próprio <see cref="ISettingsStore"/>, que não grava nada quando há erro.
    /// </summary>
    public async Task<OperationResult> SaveAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            return await SaveCoreAsync(cancellationToken);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<OperationResult> SaveCoreAsync(CancellationToken cancellationToken)
    {
        if (!TryParseInt(LogMaxMegabytesText, out var maxMegabytes) ||
            !TryParseInt(LogBackupCountText, out var backupCount) ||
            !TryParseInt(AutoUpdateIntervalText, out var intervalHours) ||
            !TryParseInt(IsCustomMaxBackups ? MaxBackupsCustomText : SelectedMaxBackups.Value, out var maxBackups))
        {
            StatusMessage = Localizer.T("Use whole numbers only in the logs, update and backup fields.");
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, StatusMessage);
        }

        await _saveGate.WaitAsync(cancellationToken);
        try
        {
            var current = await _settings.LoadAsync(cancellationToken);
            if (!current.IsSuccess || current.Value is null)
            {
                StatusMessage = current.Message ?? Localizer.T("Could not read the current settings.");
                return OperationResult.Fail(current.ErrorCode, StatusMessage);
            }

            var baseline = current.Value;
            var updated = baseline with
            {
                DisplayLanguage = SelectedLanguage.Value,
                Packages = baseline.Packages with
                {
                    DefaultSource = SelectedSource.Value,
                    DefaultScope = SelectedScope.Value,
                    IgnoredPackages = ParseList(IgnoredPackagesText),
                    MinimumUpdateAge = SelectedMinimumAge.Value,
                    DisableInstallerHostChangeWarning = !WarnInstallerHostChange,
                    // Texto inválido mantém o valor já gravado, sem impedir o resto da gravação.
                    MinimumUpdateAgeCustomDays = int.TryParse(MinimumAgeCustomText?.Trim(), System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out var customDays)
                        ? Math.Clamp(customDays, 0, 365)
                        : baseline.Packages.MinimumUpdateAgeCustomDays,
                },
                Notifications = baseline.Notifications with
                {
                    Enabled = NotificationsEnabled,
                    Level = "all",
                    Updates = NotifyUpdates,
                    Errors = NotifyErrors,
                    Success = NotifySuccess,
                    Progress = NotifyProgress,
                },
                Logs = baseline.Logs with { MaxMegabytes = maxMegabytes, BackupCount = backupCount, RedactUsername = RedactUsername },
                Lan = baseline.Lan with { Enabled = LanEnabled },
                Interface = baseline.Interface with
                {
                    Theme = SelectedTheme.Value,
                    UseSystemFont = UseSystemFont,
                    NavMenuMode = SelectedNavMode.Value,
                    StartupPage = SelectedStartup.Value,
                    AutoSoftwareRendering = AutoSoftwareRendering,
                    KeepRunningInBackground = KeepRunningInBackground,
                    ShowTrayIcon = ShowTrayIcon,
                    ShowIcons = ShowIcons,
                    ShowIllustrations = ShowIllustrations,
                    SelectUpdatesByDefault = SelectUpdatesByDefault,
                    ShowVersionInTitleBar = ShowVersionInTitleBar,
                    DisableListingTimeout = DisableListingTimeout,
                    OptimizeBackgroundCpu = OptimizeBackgroundCpu,
                    InstallInstalledInBundles = InstallInstalledInBundles,
                    IconDatabaseUrl = HttpsUrlOrNull(IconDatabaseUrlText),
                    CheckIntegrityAtStartup = CheckIntegrityAtStartup,
                    WaitForInternet = WaitForInternet,
                },
                Proxy = CurrentProxy,
                KeepSuccessfulOperations = !ClearSuccessfulOperations,
                AskDeleteDesktopShortcuts = AskDesktopShortcuts,
                AskDeleteStartMenuShortcuts = AskStartMenuShortcuts,
                InstallerDownloadDirectory = InstallerDownloadDirectory.Trim(),
                InstallerFileNameScheme = SelectedInstallerName.Value,
                ParallelOperations = int.Parse(SelectedParallel, System.Globalization.CultureInfo.InvariantCulture),
                Elevation = baseline.Elevation with
                {
                    Prohibited = ProhibitElevation,
                    CacheOnce = CacheAdminOnce,
                    CachePerBatch = CacheAdminPerBatch,
                },
                InstallOptions = baseline.InstallOptions with
                {
                    AllowCustomArguments = AllowCustomArguments,
                    AllowPrePostCommands = AllowPrePostCommands,
                    AllowImportingArguments = AllowImportingArguments,
                    AllowImportingCommands = AllowImportingCommands,
                    ForceKillProcesses = ForceKillProcesses,
                    ExpandEnvVarsWithPercentSyntax = ExpandEnvVarsWithPercentSyntax,
                },
                // Os caminhos em si são gravados pela tela Gerenciadores; aqui só a permissão.
                Managers = baseline.Managers with { AllowCustomPaths = AllowCustomManagerPaths },
                Extensions = baseline.Extensions with
                {
                    WindowsUpdate = WindowsUpdateEnabled,
                    Drivers = DriversEnabled,
                    AgentSkills = AgentSkillsEnabled,
                    GitRepositories = GitRepositoriesEnabled,
                    Provisioning = ProvisioningEnabled,
                    Lan = LanExtensionEnabled,
                    Office = OfficeExtensionEnabled,
                },
                AutoUpdate = baseline.AutoUpdate with
                {
                    Enabled = AutoUpdateEnabled,
                    SelfUpdateEnabled = SelfUpdateEnabled,
                    InstallWhenIdle = InstallWhenIdle,
                    ShowReleaseNotes = ShowReleaseNotes,
                    IncludePrerelease = IncludePrerelease,
                    OnlyMarked = AutoUpdateOnlyMarked,
                    SkipOnMetered = SkipOnMetered,
                    SkipOnBattery = SkipOnBattery,
                    SkipOnBatterySaver = SkipOnBatterySaver,
                    QuitAfterUpdates = QuitAfterUpdates,
                    QuitWhenNothingToInstall = QuitWhenNothingToInstall,
                    QuitEvenWhenWindowOpen = QuitEvenWhenWindowOpen,
                    IntervalHours = intervalHours,
                    ReleaseApiUrl = NullIfBlank(ReleaseApiUrlText),
                },
                CloudBackup = baseline.CloudBackup with
                {
                    CloudEnabled = CloudBackupEnabled,
                    LocalEnabled = LocalBackupEnabled,
                    Timestamping = BackupTimestamping,
                    LocalDirectory = NullIfBlank(LocalDirectoryText),
                    LocalFileName = NullIfBlank(LocalFileNameText),
                    MaxLocalBackups = maxBackups,
                },
            };

            var saved = await _settings.SaveAsync(updated, cancellationToken);
            if (!saved.IsSuccess)
            {
                StatusMessage = saved.Message ?? Localizer.T("Settings rejected by validation.");
                return saved;
            }

            ApplyRedaction(updated);

            // Regras novas: a permissão guardada com as antigas é encerrada.
            if (baseline.Elevation != updated.Elevation && _elevationCache is not null)
                await _elevationCache.ReleaseAsync(cancellationToken);

            LocalDirectoryLabel = updated.CloudBackup.LocalDirectory
                ?? (await _cloud.StatusAsync(cancellationToken)).Value?.LocalDirectory ?? string.Empty;
            StatusMessage = Localizer.T("Settings saved.");
            return saved;
        }
        finally
        {
            _saveGate.Release();
        }
    }

    // ── Backup em nuvem e local ───────────────────────────────────────────

    /// <summary>Login no GitHub por Device Flow.</summary>
    public async Task LoginAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            StatusMessage = Localizer.T("Complete the login in the browser...");
            var result = await _cloud.LoginAsync(code => _onUiThread(() =>
            {
                _verificationUri = code.VerificationUri;
                DeviceUserCode = code.UserCode;
                StatusMessage = string.Format(Localizer.T("Enter the code {0} on GitHub."), code.UserCode);
            }), cancellationToken);
            StatusMessage = result.Message ?? (result.IsSuccess ? Localizer.T("GitHub login completed.") : Localizer.T("GitHub login failed."));
            // Depois de "Cancelar" o token já está cancelado; o estado ainda precisa ser relido.
            await RefreshCloudStatusAsync(CancellationToken.None);
        }
        finally
        {
            DeviceUserCode = null;
            IsBusy = false;
        }
    }

    /// <summary>Remove o login deste computador. O Gist não é apagado.</summary>
    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            var result = await _cloud.LogoutAsync(cancellationToken);
            StatusMessage = result.Message ?? (result.IsSuccess ? Localizer.T("Login removed.") : Localizer.T("Could not remove the login."));
            await RefreshCloudStatusAsync(cancellationToken);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task CloudBackupNowAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            var result = await _cloud.CloudBackupAsync(cancellationToken);
            StatusMessage = result.Message ?? (result.IsSuccess ? Localizer.T("Backup sent.") : Localizer.T("Could not send the backup."));
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Escolhe um backup da nuvem e o abre em Coleções de pacotes, onde o usuário revisa antes de instalar.</summary>
    public async Task RestoreCloudAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            var listed = await _cloud.ListCloudBackupsAsync(cancellationToken);
            if (!listed.IsSuccess || listed.Value is null)
            {
                StatusMessage = listed.Message ?? Localizer.T("Could not list the backups.");
                return;
            }

            if (listed.Value.Count == 0)
            {
                StatusMessage = Localizer.T("No backup found in this account.");
                return;
            }

            if (await _chooseBackup(listed.Value) is not { } chosen)
            {
                StatusMessage = Localizer.T("Restore cancelled.");
                return;
            }

            var contents = await _cloud.GetCloudBackupAsync(chosen.Key, cancellationToken);
            if (!contents.IsSuccess || contents.Value is null)
            {
                StatusMessage = contents.Message ?? Localizer.T("Could not download the backup.");
                return;
            }

            StatusMessage = string.Format(Localizer.T("Backup of {0} loaded."), chosen.Key);
            await _openBundle(contents.Value);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task LocalBackupNowAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            await PendingSave;
            var result = await _cloud.LocalBackupAsync(cancellationToken);
            StatusMessage = result.Message ?? (result.IsSuccess ? Localizer.T("Local backup saved.") : Localizer.T("Could not save the local backup."));
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ── Agendamentos ──────────────────────────────────────────────────────

    /// <summary>Consulta o agendador e preenche o estado de cada tarefa. Sem tarefa registrada, a linha fica desativada.</summary>
    public async Task RefreshSchedulesAsync(CancellationToken cancellationToken = default)
    {
        var listed = await _scheduler.ListAsync(inspectTaskScheduler: true, cancellationToken);
        if (!listed.IsSuccess || listed.Value is null)
        {
            StatusMessage = listed.Message ?? Localizer.T("Could not query Task Scheduler.");
            return;
        }

        foreach (var row in Schedules)
        {
            var info = listed.Value.FirstOrDefault(item => item.Kind == row.Kind);
            var enabled = info?.Enabled ?? false;
            row.Load(enabled, info?.Schedule ?? new ScheduleSpec(IntervalMinutes: (info?.IntervalHours ?? 24) * 60), info?.History);
            row.StatusText = info?.RegisteredInOs switch
            {
                _ when enabled && row.Spec.NeverRuns => Localizer.T("No day selected: the task will not run"),
                true => Localizer.T("Registered in Task Scheduler"),
                false => enabled ? Localizer.T("Active in preferences, but missing from Task Scheduler") : Localizer.T("Disabled (settings)"),
                null => enabled ? Localizer.T("Task active") : Localizer.T("Disabled (settings)"),
            };
        }

        if (MaintenanceTasks.FirstOrDefault(row => row.IsInstallTargetSelectorVisible) is { } install)
        {
            // Carregar a escolha gravada não é mudança do usuário: a tarefa não precisa ser registrada de novo.
            _loadingSchedules = true;
            install.InstallTargetIndex = AutoUpdateOnlyMarked ? 1 : 0;
            _loadingSchedules = false;
        }
    }

    /// <summary>Liga ou desliga uma tarefa. Ligar registra o <c>winprovision.exe</c> com o horário da tela.</summary>
    public async Task ToggleScheduleAsync(ScheduledTaskViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var enable = !row.Enabled;
        IsBusy = true;
        try
        {
            var result = enable
                ? await _scheduler.ApplyAsync(row.Kind, row.Spec, _cliExecutablePath)
                : await _scheduler.DisableAsync(row.Kind);
            if (result.IsSuccess)
                FollowTaskState(row.Kind, enable);

            await RefreshSchedulesAsync();
            row.SyncEnabled();
            StatusMessage = result.IsSuccess
                ? string.Format(Localizer.T("{0}: {1}."), row.Title, enable ? Localizer.T("enabled") : Localizer.T("disabled"))
                : result.Message ?? string.Format(Localizer.T("{0}: failed to change the schedule."), row.Title);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Grava uma mudança de horário feita com a tarefa ligada.</summary>
    private async Task ApplyScheduleAsync(ScheduledTaskViewModel row)
    {
        if (_loadingSchedules)
            return;

        if (row.IsInstallTargetSelectorVisible)
        {
            AutoUpdateOnlyMarked = row.InstallTargetIndex == 1;
            await PendingSave;
        }

        if (!row.Enabled)
            return;

        // Uma gravação de cada vez, na ordem das mudanças.
        await _scheduleGate.WaitAsync();
        try
        {
            var result = await _scheduler.ApplyAsync(row.Kind, row.Spec, _cliExecutablePath);
            if (!result.IsSuccess)
                StatusMessage = result.Message ?? string.Format(Localizer.T("{0}: failed to change the schedule."), row.Title);

            await RefreshSchedulesAsync();
        }
        finally
        {
            _scheduleGate.Release();
        }
    }

    private async Task RunTaskAsync(ScheduledTaskViewModel row)
    {
        StatusMessage = string.Format(Localizer.T("{0}: running..."), row.Title);
        var result = await _runTask(row.Kind);
        await RefreshSchedulesAsync();
        StatusMessage = result.IsSuccess
            ? string.Format(Localizer.T("{0}: completed."), row.Title)
            : result.Message ?? string.Format(Localizer.T("{0}: failed."), row.Title);
    }

    /// <summary>A preferência que o executor consulta acompanha a chave da tarefa; sem isso ela rodaria sem fazer nada.</summary>
    private void FollowTaskState(MaintenanceTaskKind kind, bool enabled)
    {
        switch (kind)
        {
            case MaintenanceTaskKind.AutoUpdatePackages:
                AutoUpdateEnabled = enabled;
                break;
            case MaintenanceTaskKind.SelfUpdate:
                SelfUpdateEnabled = enabled;
                break;
            case MaintenanceTaskKind.LocalBackup:
                LocalBackupEnabled = enabled;
                break;
            case MaintenanceTaskKind.CloudBackup:
                CloudBackupEnabled = enabled;
                break;
        }
    }

    private ScheduledTaskViewModel NewTask(MaintenanceTaskKind kind, string title, string description, string icon) =>
        new(kind, title, description, icon, ToggleScheduleAsync, ApplyScheduleAsync, RunTaskAsync, _manageAutoUpdates);

    // ── Auxiliares ────────────────────────────────────────────────────────

    private async Task RefreshCloudStatusAsync(CancellationToken cancellationToken)
    {
        var status = await _cloud.StatusAsync(cancellationToken);
        if (!status.IsSuccess || status.Value is null)
        {
            IsLoggedIn = false;
            CloudStatusText = status.Message ?? Localizer.T("Backup status unavailable.");
            return;
        }

        LocalDirectoryLabel = status.Value.LocalDirectory;
        IsLoggedIn = status.Value.LoggedIn;
        if (!IsLoggedIn)
        {
            Avatar = null;
            Gist?.Clear();
            CloudStatusText = Localizer.T("Current state: not connected");
            CloudSubtitle = status.Value.LoginAvailable
                ? Localizer.T("Sign in to enable cloud backup")
                : Localizer.T("GitHub login is not configured in this build");
            return;
        }

        CloudStatusText = status.Value.Login is { Length: > 0 } login ? string.Format(Localizer.T("Connected as @{0}"), login) : Localizer.T("Connected to GitHub");
        CloudSubtitle = Localizer.T("Backups are sent to a private Gist in your account");
        PendingAccount = Task.WhenAll(LoadAccountAsync(cancellationToken), Gist?.RefreshAsync() ?? Task.CompletedTask);
    }

    private async Task LoadAccountAsync(CancellationToken cancellationToken)
    {
        var account = await _cloud.GetAccountAsync(cancellationToken);
        if (!IsLoggedIn || !account.IsSuccess || account.Value is null)
            return;

        CloudStatusText = string.Format(Localizer.T("Connected as {0} (@{1})"), account.Value.DisplayName, account.Value.Login);
        if (account.Value.Avatar is { Length: > 0 } bytes)
        {
            try
            {
                using var stream = new MemoryStream(bytes);
                Avatar = new Bitmap(stream);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                Avatar = null; // a foto é só enfeite
            }
        }
    }

    private static bool TryParseInt(string raw, out int value) =>
        int.TryParse(raw.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out value);

    /// <summary>Divide por vírgula, remove espaços e vazios. Identificadores com espaço interno são recusados pela validação.</summary>
    private static string[] ParseList(string raw) =>
        raw.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Só HTTPS absoluto vale; texto em edição ou inválido não é gravado nem aplicado.</summary>
    private static string? HttpsUrlOrNull(string raw) =>
        Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? raw.Trim() : null;

    private static string? NullIfBlank(string raw) => string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
}
