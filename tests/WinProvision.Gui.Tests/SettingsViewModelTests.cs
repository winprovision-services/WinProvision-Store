// Testes da tela Configurações (BLOCO-36): ViewModel com JsonSettingsStore real (validação de verdade) e falsos de backup e agendador.
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Features.Settings;
using WinProvision.Platform.CloudBackup;
using WinProvision.Platform.Settings;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class SettingsViewModelTests : IDisposable
{
    private const string CliPath = @"C:\Program Files\WinProvision\winprovision.exe";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-settings-" + Guid.NewGuid().ToString("N"));
    private readonly JsonSettingsStore _store;
    private readonly FakeCloud _cloud = new();
    private readonly FakeScheduler _scheduler = new();
    private readonly List<string> _confirmations = [];
    private bool _confirmAnswer = true;

    public SettingsViewModelTests()
    {
        Directory.CreateDirectory(_root);
        _store = new JsonSettingsStore(Path.Combine(_root, "settings.json"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private SettingsViewModel NewViewModel() => new(
        _store,
        _cloud,
        _scheduler,
        CliPath,
        message =>
        {
            _confirmations.Add(message);
            return Task.FromResult(_confirmAnswer);
        },
        action => action());

    [Fact]
    public async Task LoadFillsFieldsFromStoredSettingsAndCloudStatus()
    {
        var saved = new AppSettings
        {
            Packages = new PackageSettings { DefaultSource = "msstore", DefaultScope = "user", IgnoredPackages = ["Git.Git", "Microsoft.PowerToys"] },
            Logs = new LogSettings { MaxMegabytes = 7, BackupCount = 3 },
            CloudBackup = new CloudBackupSettings { GistId = "abc123", GitHubClientId = "Iv1.test" },
        };
        await _store.SaveAsync(saved);
        _cloud.LoggedIn = true;
        _scheduler.Items = [new ScheduledTaskInfo(MaintenanceTaskKind.AutoUpdatePackages, true, 6, true)];

        var vm = NewViewModel();
        await vm.LoadAsync();

        Assert.Equal("msstore", vm.SelectedSource.Value);
        Assert.Equal("user", vm.SelectedScope.Value);
        Assert.Equal("Git.Git, Microsoft.PowerToys", vm.IgnoredPackagesText);
        Assert.Equal("7", vm.LogMaxMegabytesText);
        Assert.Equal("3", vm.LogBackupCountText);
        Assert.Equal("abc123", vm.GistIdText);
        Assert.True(vm.IsLoggedIn);
        Assert.Equal("Conectado ao GitHub", vm.CloudStatusText);
        Assert.False(vm.RestartRequired);

        var packages = vm.Schedules.Single(row => row.Kind == MaintenanceTaskKind.AutoUpdatePackages);
        Assert.True(packages.Enabled);
        Assert.Equal("6", packages.IntervalText);
        Assert.Equal("Registrada no Agendador de Tarefas", packages.StatusText);
    }

    [Fact]
    public async Task ChangingAFieldAfterLoadSavesImmediately()
    {
        var vm = NewViewModel();
        await vm.LoadAsync();

        vm.LanEnabled = true;
        await vm.PendingSave;

        Assert.True((await _store.LoadAsync()).Value!.Lan.Enabled);
    }

    [Fact]
    public async Task SaveWritesEditedValuesAndKeepsTheGistCreatedByBackup()
    {
        await _store.SaveAsync(new AppSettings { CloudBackup = new CloudBackupSettings { GistId = "deadbeef" } });

        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.SelectedSource = vm.SourceOptions.Single(option => option.Value == "choco");
        vm.IgnoredPackagesText = "  Git.Git ,, Microsoft.PowerToys ";
        vm.LogMaxMegabytesText = "9";
        vm.LanEnabled = true;
        vm.NotificationsEnabled = false;

        var result = await vm.SaveAsync();

        Assert.True(result.IsSuccess, result.Message);
        var reloaded = (await _store.LoadAsync()).Value!;
        Assert.Equal("choco", reloaded.Packages.DefaultSource);
        Assert.Equal(["Git.Git", "Microsoft.PowerToys"], reloaded.Packages.IgnoredPackages);
        Assert.Equal(9, reloaded.Logs.MaxMegabytes);
        Assert.True(reloaded.Lan.Enabled);
        Assert.False(reloaded.Notifications.Enabled);
        Assert.Equal("deadbeef", reloaded.CloudBackup.GistId);
    }

    [Fact]
    public async Task SaveRejectedByStoreKeepsPreviousFileAndShowsItsMessage()
    {
        await _store.SaveAsync(new AppSettings());
        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.AutoUpdateIntervalText = "0";

        var result = await vm.SaveAsync();

        Assert.False(result.IsSuccess);
        Assert.Contains("autoUpdate.intervalHours", vm.StatusMessage);
        Assert.Equal(24, (await _store.LoadAsync()).Value!.AutoUpdate.IntervalHours);
    }

    [Fact]
    public async Task SaveWithNonNumericFieldIsRefusedBeforeAnyWrite()
    {
        var vm = NewViewModel();
        vm.LogMaxMegabytesText = "cinco";

        var result = await vm.SaveAsync();

        Assert.False(result.IsSuccess);
        Assert.False(File.Exists(_store.FilePath));
    }

    [Fact]
    public async Task ChangingTheGitHubClientIdAsksForRestart()
    {
        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.GitHubClientIdText = "Iv1.novo";

        var result = await vm.SaveAsync();

        Assert.True(result.IsSuccess, result.Message);
        Assert.True(vm.RestartRequired);
        Assert.Contains("Reinicie", vm.StatusMessage);
    }

    [Fact]
    public async Task PullFromGistWithoutConfirmationDoesNotRestore()
    {
        _confirmAnswer = false;
        var vm = NewViewModel();

        await vm.PullGistAsync();

        Assert.Single(_confirmations);
        Assert.Equal(0, _cloud.GistPulls);
        Assert.Equal("Restauração cancelada.", vm.StatusMessage);
    }

    [Fact]
    public async Task PullFromGistAfterConfirmationRestoresAndReportsSnapshot()
    {
        var vm = NewViewModel();

        await vm.PullGistAsync();

        Assert.Equal(1, _cloud.GistPulls);
        Assert.Contains("Snapshot de segurança", vm.StatusMessage);
        Assert.Contains("2 perfil", vm.StatusMessage);
    }

    [Fact]
    public async Task LocalPullRequiresAPathAndConfirmation()
    {
        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.LocalBackupPath = string.Empty;

        await vm.LocalPullAsync();
        Assert.Equal(0, _cloud.LocalPulls);
        Assert.Equal("Informe o caminho do arquivo de backup.", vm.StatusMessage);

        vm.LocalBackupPath = Path.Combine(_root, "backup.json");
        _confirmAnswer = false;
        await vm.LocalPullAsync();
        Assert.Equal(0, _cloud.LocalPulls);
        Assert.Single(_confirmations);
    }

    [Fact]
    public async Task DeviceLoginShowsTheCodeWhileWaitingAndClearsItAfterwards()
    {
        var vm = NewViewModel();
        string? codeSeenDuringLogin = null;
        _cloud.OnDevicePrompt = () => codeSeenDuringLogin = vm.DeviceUserCode;

        await vm.LoginWithDeviceAsync();

        Assert.Equal("ABCD-1234", codeSeenDuringLogin);
        Assert.Equal("ABCD-1234", _cloud.LastPrompt?.UserCode);
        Assert.Equal(string.Empty, vm.DeviceUserCode);
        Assert.False(vm.HasDeviceCode);
        Assert.Equal("Login no GitHub concluído.", vm.StatusMessage);
    }

    [Fact]
    public async Task TokenLoginStoresTheTokenAndClearsTheInput()
    {
        var vm = NewViewModel();
        vm.PersonalTokenInput = "  ghp_exemplo  ";

        await vm.LoginWithTokenAsync();

        Assert.Equal("ghp_exemplo", _cloud.LastToken);
        Assert.Equal(string.Empty, vm.PersonalTokenInput);
        Assert.True(vm.IsLoggedIn);
    }

    [Fact]
    public async Task EmptyTokenIsNotSent()
    {
        var vm = NewViewModel();
        vm.PersonalTokenInput = "   ";

        await vm.LoginWithTokenAsync();

        Assert.Null(_cloud.LastToken);
        Assert.Equal("Informe um token pessoal do GitHub.", vm.StatusMessage);
    }

    [Fact]
    public async Task EnablingATaskRegistersItWithTheIntervalAndCliPath()
    {
        var vm = NewViewModel();
        await vm.LoadAsync();
        var row = vm.Schedules.Single(item => item.Kind == MaintenanceTaskKind.SelfUpdate);
        row.IntervalText = "12";

        await vm.ToggleScheduleAsync(row);

        var enable = Assert.Single(_scheduler.Enabled);
        Assert.Equal(MaintenanceTaskKind.SelfUpdate, enable.Kind);
        Assert.Equal(12, enable.Hours);
        Assert.Equal(CliPath, enable.Path);
    }

    [Fact]
    public async Task EnablingWithAnIntervalOutOfRangeDoesNotTouchTheScheduler()
    {
        var vm = NewViewModel();
        await vm.LoadAsync();
        var row = vm.Schedules.Single(item => item.Kind == MaintenanceTaskKind.CloudBackup);
        row.IntervalText = "1000";

        await vm.ToggleScheduleAsync(row);

        Assert.Empty(_scheduler.Enabled);
        Assert.Contains("entre 1 e 720", vm.StatusMessage);
    }

    [Fact]
    public async Task DisablingATaskRemovesItWithoutCheckingTheInterval()
    {
        _scheduler.Items = [new ScheduledTaskInfo(MaintenanceTaskKind.CloudBackup, true, 24, true)];
        var vm = NewViewModel();
        await vm.LoadAsync();
        var row = vm.Schedules.Single(item => item.Kind == MaintenanceTaskKind.CloudBackup);
        row.IntervalText = "não é número";

        await vm.ToggleScheduleAsync(row);

        Assert.Equal([MaintenanceTaskKind.CloudBackup], _scheduler.Disabled);
        Assert.Empty(_scheduler.Enabled);
    }

    [Fact]
    public async Task TasksMissingFromTheOsAreShownAsInactiveWithAWarning()
    {
        await _store.SaveAsync(new AppSettings());
        _scheduler.Items = [new ScheduledTaskInfo(MaintenanceTaskKind.AutoUpdatePackages, true, 24, false)];
        var vm = NewViewModel();

        await vm.LoadAsync();

        var row = vm.Schedules.Single(item => item.Kind == MaintenanceTaskKind.AutoUpdatePackages);
        Assert.Equal("Ativa nas preferências, mas ausente no Agendador", row.StatusText);
    }

    private sealed class FakeCloud : ICloudBackupService
    {
        public bool LoggedIn { get; set; }

        public int GistPulls { get; private set; }

        public int LocalPulls { get; private set; }

        public string? LastToken { get; private set; }

        public DeviceAuthorizationPrompt? LastPrompt { get; private set; }

        /// <summary>Gancho chamado durante o Device Flow, para observar o código exibido enquanto o login aguarda.</summary>
        public Action? OnDevicePrompt { get; set; }

        public Task<OperationResult<CloudBackupStatus>> StatusAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(new CloudBackupStatus(LoggedIn, "abc123", @"C:\tmp\backup.json")));

        public Task<OperationResult> LoginWithDeviceAsync(Action<DeviceAuthorizationPrompt> onPrompt, CancellationToken cancellationToken)
        {
            LastPrompt = new DeviceAuthorizationPrompt("ABCD-1234", "https://github.com/login/device", TimeSpan.FromMinutes(15));
            onPrompt(LastPrompt);
            OnDevicePrompt?.Invoke();
            LoggedIn = true;
            return Task.FromResult(OperationResult.Ok("ok"));
        }

        public Task<OperationResult> LoginWithTokenAsync(string token, CancellationToken cancellationToken)
        {
            LastToken = token;
            LoggedIn = true;
            return Task.FromResult(OperationResult.Ok("ok"));
        }

        public Task<OperationResult> LogoutAsync(CancellationToken cancellationToken)
        {
            LoggedIn = false;
            return Task.FromResult(OperationResult.Ok("ok"));
        }

        public Task<OperationResult<string>> GistPushAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok("abc123", "backup enviado ao Gist privado."));

        public Task<OperationResult<RestoreOutcome>> GistPullAsync(CancellationToken cancellationToken)
        {
            GistPulls++;
            return Task.FromResult(OperationResults.Ok(new RestoreOutcome(@"C:\tmp\packages.ubundle", 2, @"C:\tmp\snap-1.json")));
        }

        public Task<OperationResult<IReadOnlyList<GistFileInfo>>> GistListAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<GistFileInfo>>([]));

        public Task<OperationResult<string>> LocalPushAsync(string path, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(path, "backup local gravado."));

        public Task<OperationResult<RestoreOutcome>> LocalPullAsync(string path, CancellationToken cancellationToken)
        {
            LocalPulls++;
            return Task.FromResult(OperationResults.Ok(new RestoreOutcome(@"C:\tmp\packages.ubundle", 1, @"C:\tmp\snap-2.json")));
        }

        public Task<OperationResult<IReadOnlyList<SnapshotInfo>>> LocalListAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<SnapshotInfo>>([]));
    }

    private sealed class FakeScheduler : ISchedulerService
    {
        public IReadOnlyList<ScheduledTaskInfo> Items { get; set; } = [];

        public List<(MaintenanceTaskKind Kind, int Hours, string Path)> Enabled { get; } = [];

        public List<MaintenanceTaskKind> Disabled { get; } = [];

        public Task<OperationResult<IReadOnlyList<ScheduledTaskInfo>>> ListAsync(bool inspectTaskScheduler, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(Items));

        public Task<OperationResult> EnableAsync(MaintenanceTaskKind kind, int intervalHours, string executablePath, CancellationToken cancellationToken = default)
        {
            Enabled.Add((kind, intervalHours, executablePath));
            return Task.FromResult(OperationResult.Ok("ok"));
        }

        public Task<OperationResult> DisableAsync(MaintenanceTaskKind kind, CancellationToken cancellationToken = default)
        {
            Disabled.Add(kind);
            return Task.FromResult(OperationResult.Ok("ok"));
        }

        public Task<OperationResult> RunAsync(MaintenanceTaskKind kind, bool background, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok("ok"));
    }
}
