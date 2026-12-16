// Tela Configurações (BLOCO-36), organizada a partir das seções de UniGetUI.Avalonia.Views.Pages.SettingsPages
// (General, Notifications, Scheduler, Updates, Internet, Backup) — Copyright (c) 2025 Martí Climent — MIT License.
// As seções foram reescritas sobre os serviços do WinProvision (ISettingsStore, ISchedulerService, ICloudBackupService).
// Ver THIRD-PARTY-NOTICES.md (BLOCO-36).
using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;
using WinProvision.Contracts.Settings;
using WinProvision.Core.Elevation;
using WinProvision.Platform.CloudBackup;

namespace WinProvision.Gui.Features.Settings;

/// <summary>Opção de uma lista suspensa: <see cref="Value"/> é o valor gravado; <see cref="Label"/> é o texto exibido.</summary>
public sealed record SettingsChoice(string Value, string Label);

/// <summary>
/// Linha de agendamento (Task Scheduler). Mostra o estado persistido e o resultado de consulta ao sistema, e alterna a
/// tarefa por <see cref="ToggleCommand"/>.
/// </summary>
public sealed partial class ScheduleRow : ObservableObject
{
    public ScheduleRow(MaintenanceTaskKind kind, string title, string description, Func<ScheduleRow, Task> toggle)
    {
        Kind = kind;
        Title = title;
        Description = description;
        ToggleCommand = new AsyncRelayCommand(() => toggle(this));
    }

    public MaintenanceTaskKind Kind { get; }

    public string Title { get; }

    public string Description { get; }

    public IAsyncRelayCommand ToggleCommand { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionText))]
    private bool _enabled;

    /// <summary>Intervalo em horas (1 a 720), como texto para aceitar a digitação; validado ao ativar.</summary>
    [ObservableProperty]
    private string _intervalText = "24";

    [ObservableProperty]
    private string _statusText = "Sem verificação no Agendador";

    public string ActionText => Enabled ? "Desativar" : "Ativar";

    /// <summary>Reenvia o estado à tela: a chave muda ao clique mesmo quando o agendador recusa.</summary>
    public void SyncEnabled() => OnPropertyChanged(nameof(Enabled));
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
        new("default", "Padrão do instalador"),
        new("user", "Usuário"),
        new("machine", "Máquina"),
    ];

    private const string CustomChoice = "custom";

    private static readonly SettingsChoice[] MaxBackupChoices =
    [
        new("0", "Manter todos os backups"),
        new("5", "Manter os últimos 5 backups"),
        new("10", "Manter os últimos 10 backups"),
        new("25", "Manter os últimos 25 backups"),
        new("50", "Manter os últimos 50 backups"),
        new(CustomChoice, "Personalizado..."),
    ];

    private readonly ISettingsStore _settings;
    private readonly ICloudBackupService _cloud;
    private readonly ISchedulerService _scheduler;
    private readonly string _cliExecutablePath;
    private readonly Func<string, Task<bool>> _confirm;
    private readonly Action<Action> _onUiThread;
    private readonly Action<Uri> _openUrl;
    private readonly Func<IReadOnlyList<CloudBackupEntry>, Task<CloudBackupEntry?>> _chooseBackup;
    private readonly Func<string, Task> _openBundle;
    private readonly IElevationCache? _elevationCache;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private bool _autoSave;

    private static readonly HashSet<string> PersistedProperties =
    [
        nameof(SelectedSource), nameof(SelectedScope), nameof(IgnoredPackagesText), nameof(NotificationsEnabled),
        nameof(NotifyUpdates), nameof(NotifyErrors), nameof(NotifySuccess), nameof(NotifyProgress),
        nameof(LogMaxMegabytesText), nameof(LogBackupCountText), nameof(LanEnabled),
        nameof(ClearSuccessfulOperations), nameof(AutoUpdateEnabled), nameof(AutoUpdateOnlyMarked), nameof(AutoUpdateIntervalText),
        nameof(ReleaseApiUrlText),
        nameof(CloudBackupEnabled), nameof(LocalBackupEnabled), nameof(BackupTimestamping), nameof(LocalDirectoryText),
        nameof(LocalFileNameText), nameof(SelectedMaxBackups), nameof(MaxBackupsCustomText),
        nameof(ProhibitElevation), nameof(CacheAdminOnce), nameof(CacheAdminPerBatch),
        nameof(AllowCustomArguments), nameof(AllowPrePostCommands),
        nameof(WindowsUpdateEnabled), nameof(DriversEnabled), nameof(AgentSkillsEnabled), nameof(GitRepositoriesEnabled), nameof(ProvisioningEnabled), nameof(LanExtensionEnabled),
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
        Func<string, Task>? openBundle = null)
    {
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

        Schedules =
        [
            new ScheduleRow(MaintenanceTaskKind.AutoUpdatePackages, "Atualizar pacotes automaticamente",
                "Atualiza os pacotes instalados com o intervalo abaixo, respeitando a lista de ignorados.", ToggleScheduleAsync),
            new ScheduleRow(MaintenanceTaskKind.SelfUpdate, "Atualizar o WinProvision Store",
                "Verifica e aplica novas versões do aplicativo nas releases do GitHub configuradas.", ToggleScheduleAsync),
            new ScheduleRow(MaintenanceTaskKind.CloudBackup, "Backup automático de pacotes",
                "Faz os backups (nuvem e local) ativados em Backup de pacotes.", ToggleScheduleAsync),
        ];

        ReleaseElevationCacheCommand = new AsyncRelayCommand(ReleaseElevationCacheAsync);
        LoadCommand = new AsyncRelayCommand(() => LoadAsync(), () => !IsBusy);
        SaveCommand = new AsyncRelayCommand(() => SaveAsync(), () => !IsBusy);
        LoginCommand = new AsyncRelayCommand(() => LoginAsync(), () => !IsBusy);
        LogoutCommand = new AsyncRelayCommand(() => LogoutAsync(), () => !IsBusy);
        CloudBackupNowCommand = new AsyncRelayCommand(() => CloudBackupNowAsync(), () => !IsBusy);
        RestoreCloudCommand = new AsyncRelayCommand(() => RestoreCloudAsync(), () => !IsBusy);
        LocalBackupNowCommand = new AsyncRelayCommand(() => LocalBackupNowAsync(), () => !IsBusy);
    }

    // ── Opções das listas suspensas ───────────────────────────────────────

    public IReadOnlyList<SettingsChoice> SourceOptions { get; }

    public IReadOnlyList<SettingsChoice> ScopeOptions { get; }

    public ObservableCollection<ScheduleRow> Schedules { get; }

    public ScheduleRow SelfUpdateTask => Schedules.First(row => row.Kind == MaintenanceTaskKind.SelfUpdate);

    public ScheduleRow BackupTask => Schedules.First(row => row.Kind == MaintenanceTaskKind.CloudBackup);

    /// <summary>A última gravação disparada pela mudança de um campo.</summary>
    public Task PendingSave { get; private set; } = Task.CompletedTask;

    /// <summary>Como no UniGetUI, cada mudança é gravada na hora (depois que as preferências foram carregadas).</summary>
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(WindowsUpdateEnabled) or nameof(DriversEnabled)
            or nameof(AgentSkillsEnabled) or nameof(GitRepositoriesEnabled)
            or nameof(ProvisioningEnabled) or nameof(LanExtensionEnabled))
            ExtensionsChanged?.Invoke(CurrentExtensions);
        if (_autoSave && e.PropertyName is { } name && PersistedProperties.Contains(name))
            PendingSave = SaveCoreAsync(CancellationToken.None);
    }

    // ── Comandos ──────────────────────────────────────────────────────────

    public IAsyncRelayCommand LoadCommand { get; }

    public IAsyncRelayCommand SaveCommand { get; }

    public IAsyncRelayCommand LoginCommand { get; }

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

    /// <summary>Os cartões de cache só valem quando a elevação não está proibida.</summary>
    public bool IsElevationAllowed => !ProhibitElevation;

    public IAsyncRelayCommand ReleaseElevationCacheCommand { get; }

    private async Task ReleaseElevationCacheAsync()
    {
        if (_elevationCache is null)
            return;

        var result = await _elevationCache.ReleaseAsync();
        StatusMessage = result.IsSuccess
            ? "A permissão guardada foi encerrada."
            : result.Message ?? "Não foi possível encerrar a permissão guardada.";
    }

    // ── Atualizações ──────────────────────────────────────────────────────

    [ObservableProperty]
    private bool _autoUpdateOnlyMarked;

    [ObservableProperty]
    private bool _autoUpdateEnabled;

    [ObservableProperty]
    private string _autoUpdateIntervalText = "24";

    /// <summary>URL HTTPS de <c>releases/latest</c> do GitHub. Vazio desabilita a atualização do aplicativo.</summary>
    [ObservableProperty]
    private string _releaseApiUrlText = string.Empty;

    // ── Backup em nuvem e local ───────────────────────────────────────────

    [ObservableProperty]
    private bool _isLoggedIn;

    [ObservableProperty]
    private string _cloudStatusText = "Verificando login...";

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
    private string _statusMessage = "Carregue as configurações para começar.";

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
                StatusMessage = loaded.Message ?? "Não foi possível ler as configurações.";
                return;
            }

            ApplyToFields(loaded.Value);
            _autoSave = true;
            await RefreshCloudStatusAsync(cancellationToken);
            await RefreshSchedulesAsync(cancellationToken);
            StatusMessage = "Configurações carregadas.";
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

        NotificationsEnabled = settings.Notifications.Enabled;
        // O antigo nível "errors" (CLI) aparece aqui como apenas o aviso de falhas ligado.
        var errorsOnly = string.Equals(settings.Notifications.Level, "errors", StringComparison.OrdinalIgnoreCase);
        NotifyUpdates = !errorsOnly && settings.Notifications.Updates;
        NotifyErrors = settings.Notifications.Errors;
        NotifySuccess = !errorsOnly && settings.Notifications.Success;
        NotifyProgress = !errorsOnly && settings.Notifications.Progress;

        LogMaxMegabytesText = settings.Logs.MaxMegabytes.ToString(System.Globalization.CultureInfo.InvariantCulture);
        LogBackupCountText = settings.Logs.BackupCount.ToString(System.Globalization.CultureInfo.InvariantCulture);

        LanEnabled = settings.Lan.Enabled;
        ClearSuccessfulOperations = !settings.KeepSuccessfulOperations;

        ProhibitElevation = settings.Elevation.Prohibited;
        CacheAdminOnce = settings.Elevation.CacheOnce;
        CacheAdminPerBatch = settings.Elevation.CachePerBatch;
        AllowCustomArguments = settings.InstallOptions.AllowCustomArguments;
        AllowPrePostCommands = settings.InstallOptions.AllowPrePostCommands;

        WindowsUpdateEnabled = settings.Extensions.WindowsUpdate;
        DriversEnabled = settings.Extensions.Drivers;
        AgentSkillsEnabled = settings.Extensions.AgentSkills;
        GitRepositoriesEnabled = settings.Extensions.GitRepositories;
        ProvisioningEnabled = settings.Extensions.Provisioning;
        LanExtensionEnabled = settings.Extensions.Lan;

        AutoUpdateEnabled = settings.AutoUpdate.Enabled;
        AutoUpdateOnlyMarked = settings.AutoUpdate.OnlyMarked;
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
        _autoSave = autoSave;
    }

    // ── Importar, exportar e redefinir ────────────────────────────────────

    public async Task ExportSettingsAsync(string path, CancellationToken cancellationToken = default)
    {
        var result = await _settings.ExportAsync(path, cancellationToken);
        StatusMessage = result.IsSuccess ? "Configurações exportadas." : result.Message ?? "Falha ao exportar.";
    }

    public async Task ImportSettingsAsync(string path, CancellationToken cancellationToken = default)
    {
        var result = await _settings.ImportAsync(path, cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            StatusMessage = result.Message ?? "Falha ao importar.";
            return;
        }

        ApplyToFields(result.Value);
        StatusMessage = "Configurações importadas.";
    }

    public async Task ResetSettingsAsync(CancellationToken cancellationToken = default)
    {
        if (!await _confirm("Redefinir todas as configurações do WinProvision Store para o padrão?"))
            return;

        var defaults = new AppSettings();
        var result = await _settings.SaveAsync(defaults, cancellationToken);
        if (!result.IsSuccess)
        {
            StatusMessage = result.Message ?? "Falha ao redefinir.";
            return;
        }

        ApplyToFields(defaults);
        StatusMessage = "Configurações redefinidas.";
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
            StatusMessage = "Use somente números inteiros nos campos de logs, de atualização e de backup.";
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, StatusMessage);
        }

        await _saveGate.WaitAsync(cancellationToken);
        try
        {
            var current = await _settings.LoadAsync(cancellationToken);
            if (!current.IsSuccess || current.Value is null)
            {
                StatusMessage = current.Message ?? "Não foi possível ler as configurações atuais.";
                return OperationResult.Fail(current.ErrorCode, StatusMessage);
            }

            var baseline = current.Value;
            var updated = baseline with
            {
                Packages = baseline.Packages with
                {
                    DefaultSource = SelectedSource.Value,
                    DefaultScope = SelectedScope.Value,
                    IgnoredPackages = ParseList(IgnoredPackagesText),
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
                Logs = baseline.Logs with { MaxMegabytes = maxMegabytes, BackupCount = backupCount },
                Lan = baseline.Lan with { Enabled = LanEnabled },
                KeepSuccessfulOperations = !ClearSuccessfulOperations,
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
                },
                Extensions = baseline.Extensions with
                {
                    WindowsUpdate = WindowsUpdateEnabled,
                    Drivers = DriversEnabled,
                    AgentSkills = AgentSkillsEnabled,
                    GitRepositories = GitRepositoriesEnabled,
                    Provisioning = ProvisioningEnabled,
                    Lan = LanExtensionEnabled,
                },
                AutoUpdate = baseline.AutoUpdate with
                {
                    Enabled = AutoUpdateEnabled,
                    OnlyMarked = AutoUpdateOnlyMarked,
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
                StatusMessage = saved.Message ?? "Configurações recusadas pela validação.";
                return saved;
            }

            // Regras novas: a permissão guardada com as antigas é encerrada.
            if (baseline.Elevation != updated.Elevation && _elevationCache is not null)
                await _elevationCache.ReleaseAsync(cancellationToken);

            LocalDirectoryLabel = updated.CloudBackup.LocalDirectory
                ?? (await _cloud.StatusAsync(cancellationToken)).Value?.LocalDirectory ?? string.Empty;
            StatusMessage = "Configurações salvas.";
            return saved;
        }
        finally
        {
            _saveGate.Release();
        }
    }

    // ── Backup em nuvem e local ───────────────────────────────────────────

    /// <summary>Login OAuth pelo navegador, como no UniGetUI.</summary>
    public async Task LoginAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            StatusMessage = "Conclua o login no navegador...";
            var result = await _cloud.LoginAsync(url => _onUiThread(() => _openUrl(url)), cancellationToken);
            StatusMessage = result.Message ?? (result.IsSuccess ? "Login no GitHub concluído." : "Falha no login do GitHub.");
            await RefreshCloudStatusAsync(cancellationToken);
        }
        finally
        {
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
            StatusMessage = result.Message ?? (result.IsSuccess ? "Login removido." : "Falha ao remover o login.");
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
            StatusMessage = result.Message ?? (result.IsSuccess ? "Backup enviado." : "Falha ao enviar o backup.");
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
                StatusMessage = listed.Message ?? "Falha ao listar os backups.";
                return;
            }

            if (listed.Value.Count == 0)
            {
                StatusMessage = "Nenhum backup encontrado nesta conta.";
                return;
            }

            if (await _chooseBackup(listed.Value) is not { } chosen)
            {
                StatusMessage = "Restauração cancelada.";
                return;
            }

            var contents = await _cloud.GetCloudBackupAsync(chosen.Key, cancellationToken);
            if (!contents.IsSuccess || contents.Value is null)
            {
                StatusMessage = contents.Message ?? "Falha ao baixar o backup.";
                return;
            }

            StatusMessage = $"Backup de {chosen.Key} carregado.";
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
            StatusMessage = result.Message ?? (result.IsSuccess ? "Backup local gravado." : "Falha ao gravar o backup local.");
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
            StatusMessage = listed.Message ?? "Não foi possível consultar o Agendador de Tarefas.";
            return;
        }

        foreach (var row in Schedules)
        {
            var info = listed.Value.FirstOrDefault(item => item.Kind == row.Kind);
            row.Enabled = info?.Enabled ?? false;
            row.IntervalText = (info?.IntervalHours ?? 24).ToString(System.Globalization.CultureInfo.InvariantCulture);
            row.StatusText = info?.RegisteredInOs switch
            {
                true => "Registrada no Agendador de Tarefas",
                false => row.Enabled ? "Ativa nas preferências, mas ausente no Agendador" : "Desativada",
                null => row.Enabled ? "Ativa" : "Desativada",
            };
        }
    }

    /// <summary>Ativa ou desativa uma tarefa. Ativar usa o intervalo da linha e registra o <c>winprovision.exe</c>.</summary>
    public async Task ToggleScheduleAsync(ScheduleRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        // Só ativar precisa de intervalo válido; desativar remove a tarefa independentemente do valor digitado.
        var intervalHours = 0;
        if (!row.Enabled && (!TryParseInt(row.IntervalText, out intervalHours) || intervalHours is < 1 or > 720))
        {
            StatusMessage = $"{row.Title}: use um intervalo inteiro entre 1 e 720 horas.";
            row.SyncEnabled();
            return;
        }

        IsBusy = true;
        try
        {
            var result = row.Enabled
                ? await _scheduler.DisableAsync(row.Kind)
                : await _scheduler.EnableAsync(row.Kind, intervalHours, _cliExecutablePath);

            StatusMessage = result.IsSuccess
                ? $"{row.Title}: {(row.Enabled ? "desativada" : "ativada")}."
                : result.Message ?? $"{row.Title}: falha ao alterar o agendamento.";

            await RefreshSchedulesAsync();
            row.SyncEnabled();
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ── Auxiliares ────────────────────────────────────────────────────────

    private async Task RefreshCloudStatusAsync(CancellationToken cancellationToken)
    {
        var status = await _cloud.StatusAsync(cancellationToken);
        if (!status.IsSuccess || status.Value is null)
        {
            IsLoggedIn = false;
            CloudStatusText = status.Message ?? "Estado do backup indisponível.";
            return;
        }

        LocalDirectoryLabel = status.Value.LocalDirectory;
        IsLoggedIn = status.Value.LoggedIn;
        if (!IsLoggedIn)
        {
            Avatar = null;
            CloudStatusText = "Estado atual: não conectado";
            CloudSubtitle = status.Value.LoginAvailable
                ? "Entre para habilitar o backup na nuvem"
                : "O login do GitHub não está configurado neste build";
            return;
        }

        CloudStatusText = status.Value.Login is { Length: > 0 } login ? $"Conectado como @{login}" : "Conectado ao GitHub";
        CloudSubtitle = "Os backups são enviados a um Gist privado da sua conta";
        PendingAccount = LoadAccountAsync(cancellationToken);
    }

    private async Task LoadAccountAsync(CancellationToken cancellationToken)
    {
        var account = await _cloud.GetAccountAsync(cancellationToken);
        if (!IsLoggedIn || !account.IsSuccess || account.Value is null)
            return;

        CloudStatusText = $"Conectado como {account.Value.DisplayName} (@{account.Value.Login})";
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

    private static string? NullIfBlank(string raw) => string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
}
