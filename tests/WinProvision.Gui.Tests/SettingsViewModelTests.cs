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
        action => action(),
        openUrl: _openedUrls.Add,
        chooseBackup: backups => Task.FromResult(_confirmAnswer ? backups[0] : null),
        openBundle: contents =>
        {
            _openedBundles.Add(contents);
            return Task.CompletedTask;
        });

    private readonly List<Uri> _openedUrls = [];
    private readonly List<string> _openedBundles = [];

    [Fact]
    public async Task LoadFillsFieldsFromStoredSettingsAndCloudStatus()
    {
        var saved = new AppSettings
        {
            Packages = new PackageSettings { DefaultSource = "msstore", DefaultScope = "user", IgnoredPackages = ["Git.Git", "Microsoft.PowerToys"] },
            Logs = new LogSettings { MaxMegabytes = 7, BackupCount = 3 },
            CloudBackup = new CloudBackupSettings { Timestamping = true, MaxLocalBackups = 7 },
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
        Assert.True(vm.BackupTimestamping);
        Assert.True(vm.IsCustomMaxBackups);
        Assert.Equal("7", vm.MaxBackupsCustomText);
        await vm.PendingAccount;
        Assert.True(vm.IsLoggedIn);
        Assert.Equal("Conectado como Octo (@octocat)", vm.CloudStatusText);

        var packages = vm.Schedules.Single(row => row.Kind == MaintenanceTaskKind.AutoUpdatePackages);
        Assert.True(packages.Enabled);
        Assert.Equal(360, packages.Spec.IntervalMinutes);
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
    public async Task SaveWritesEditedValues()
    {
        await _store.SaveAsync(new AppSettings());

        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.SelectedSource = vm.SourceOptions.Single(option => option.Value == "choco");
        vm.IgnoredPackagesText = "  Git.Git ,, Microsoft.PowerToys ";
        vm.LogMaxMegabytesText = "9";
        vm.LanEnabled = true;
        vm.NotificationsEnabled = false;
        vm.CloudBackupEnabled = true;
        vm.SelectedMaxBackups = vm.MaxBackupsOptions.Single(option => option.Value == "10");

        var result = await vm.SaveAsync();

        Assert.True(result.IsSuccess, result.Message);
        var reloaded = (await _store.LoadAsync()).Value!;
        Assert.Equal("choco", reloaded.Packages.DefaultSource);
        Assert.Equal(["Git.Git", "Microsoft.PowerToys"], reloaded.Packages.IgnoredPackages);
        Assert.Equal(9, reloaded.Logs.MaxMegabytes);
        Assert.True(reloaded.Lan.Enabled);
        Assert.False(reloaded.Notifications.Enabled);
        Assert.True(reloaded.CloudBackup.CloudEnabled);
        Assert.Equal(10, reloaded.CloudBackup.MaxLocalBackups);
    }

    [Fact]
    public void ViewModel_ListaUmaLinhaPorGerenciador()
    {
        var engines = new ReleaseDateSupportTests.FakeEngines(new Dictionary<string, WinProvision.Contracts.Providers.ReleaseDateSupport>
        {
            ["winget"] = WinProvision.Contracts.Providers.ReleaseDateSupport.Partial,
            ["choco"] = WinProvision.Contracts.Providers.ReleaseDateSupport.No,
            ["pwsh"] = WinProvision.Contracts.Providers.ReleaseDateSupport.Yes,
        });
        var vm = new SettingsViewModel(_store, _cloud, _scheduler, CliPath, _ => Task.FromResult(true), engines: engines);

        var rows = vm.ReleaseDateSupportRows;

        Assert.Equal(3, rows.Count);
        Assert.Equal(WinProvision.Contracts.Providers.ReleaseDateSupport.Partial, rows.Single(r => r.Name == WinProvision.Gui.Shared.Models.ProviderDisplayNames.For("winget")).Support);
        Assert.Equal(WinProvision.Contracts.Providers.ReleaseDateSupport.No, rows.Single(r => r.Name == WinProvision.Gui.Shared.Models.ProviderDisplayNames.For("choco")).Support);
    }

    [Fact]
    public void ViewModel_SemMotoresNaoTemLinhas()
    {
        var vm = new SettingsViewModel(_store, _cloud, _scheduler, CliPath, _ => Task.FromResult(true));

        Assert.Empty(vm.ReleaseDateSupportRows);
    }

    [Fact]
    public async Task InstallerHostWarningIsOnByDefaultAndSavedInverted()
    {
        await _store.SaveAsync(new AppSettings());
        var vm = NewViewModel();
        await vm.LoadAsync();
        Assert.True(vm.WarnInstallerHostChange);

        vm.WarnInstallerHostChange = false;
        var result = await vm.SaveAsync();

        Assert.True(result.IsSuccess, result.Message);
        Assert.True((await _store.LoadAsync()).Value!.Packages.DisableInstallerHostChangeWarning);

        var reloaded = NewViewModel();
        await reloaded.LoadAsync();
        Assert.False(reloaded.WarnInstallerHostChange);
    }

    [Fact]
    public async Task MinimumUpdateAgeIsLoadedAndSaved()
    {
        await _store.SaveAsync(new AppSettings { Packages = new PackageSettings { MinimumUpdateAge = "custom", MinimumUpdateAgeCustomDays = 10 } });
        var vm = NewViewModel();
        await vm.LoadAsync();

        Assert.True(vm.IsCustomMinimumAge);
        Assert.Equal("10", vm.MinimumAgeCustomText);

        vm.MinimumAgeCustomText = "21";
        vm.SelectedMinimumAge = vm.MinimumAgeOptions.Single(option => option.Value == "14");
        var result = await vm.SaveAsync();

        Assert.True(result.IsSuccess, result.Message);
        Assert.False(vm.IsCustomMinimumAge);
        var packages = (await _store.LoadAsync()).Value!.Packages;
        Assert.Equal("14", packages.MinimumUpdateAge);
        Assert.Equal(21, packages.MinimumUpdateAgeCustomDays);
    }

    [Fact]
    public async Task InvalidCustomMinimumAgeKeepsStoredValueAndStillSaves()
    {
        await _store.SaveAsync(new AppSettings { Packages = new PackageSettings { MinimumUpdateAgeCustomDays = 5 } });
        var vm = NewViewModel();
        await vm.LoadAsync();
        vm.MinimumAgeCustomText = "abc";
        vm.LanEnabled = true;

        var result = await vm.SaveAsync();

        Assert.True(result.IsSuccess, result.Message);
        var reloaded = (await _store.LoadAsync()).Value!;
        Assert.Equal(5, reloaded.Packages.MinimumUpdateAgeCustomDays);
        Assert.True(reloaded.Lan.Enabled);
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
    public async Task EnablingATaskRegistersItWithTheIntervalAndCliPath()
    {
        var vm = NewViewModel();
        await vm.LoadAsync();
        var row = vm.Schedules.Single(item => item.Kind == MaintenanceTaskKind.AutoUpdatePackages);
        row.IntervalIndex = row.IntervalOptions.ToList().IndexOf("12 horas");
        Assert.True(row.IntervalIndex >= 0);
        Assert.Empty(_scheduler.Enabled);

        await vm.ToggleScheduleAsync(row);
        await vm.PendingSave;

        var enable = Assert.Single(_scheduler.Enabled);
        Assert.Equal(MaintenanceTaskKind.AutoUpdatePackages, enable.Kind);
        Assert.Equal(12, enable.Hours);
        Assert.Equal(CliPath, enable.Path);
        Assert.True((await _store.LoadAsync()).Value!.AutoUpdate.Enabled);
    }

    [Fact]
    public async Task EnablingSelfUpdateTurnsOnItsOwnSettingOnly()
    {
        var vm = NewViewModel();
        await vm.LoadAsync();

        await vm.ToggleScheduleAsync(vm.SelfUpdateTask);
        await vm.PendingSave;

        var saved = (await _store.LoadAsync()).Value!.AutoUpdate;
        Assert.True(saved.SelfUpdateEnabled);
        Assert.False(saved.Enabled);
    }

    [Fact]
    public async Task ChangingTheScheduleOfAnEnabledTaskRegistersItAgain()
    {
        _scheduler.Items = [new ScheduledTaskInfo(MaintenanceTaskKind.LocalBackup, true, 24, true)];
        var vm = NewViewModel();
        await vm.LoadAsync();
        var row = vm.MaintenanceTasks.Single(item => item.Kind == MaintenanceTaskKind.LocalBackup);
        Assert.Empty(_scheduler.Enabled);

        row.FrequencyIndex = row.FrequencyOptions.ToList().IndexOf("Todos os dias");
        await row.PendingApply;

        Assert.Equal(ScheduleFrequency.Daily, Assert.Single(_scheduler.Applied).Frequency);
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public async Task AutomaticQuitRespectsTheWindowUnlessAllowed(bool onScreen, bool evenWhenOpen, bool quits)
    {
        await _store.SaveAsync(new AppSettings
        {
            AutoUpdate = new AutoUpdateSettings { QuitAfterUpdates = true, QuitEvenWhenWindowOpen = evenWhenOpen },
        });
        var closed = false;
        var quit = new WinProvision.Gui.Features.Updates.AutomaticQuit(
            _store, () => false, () => onScreen, () => false, () => closed = true);

        await quit.RequestAsync(nothingToInstall: false);

        Assert.Equal(quits, closed);
    }

    [Fact]
    public async Task DisablingATaskRemovesIt()
    {
        _scheduler.Items = [new ScheduledTaskInfo(MaintenanceTaskKind.CloudBackup, true, 24, true)];
        var vm = NewViewModel();
        await vm.LoadAsync();

        await vm.ToggleScheduleAsync(vm.Schedules.Single(item => item.Kind == MaintenanceTaskKind.CloudBackup));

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

    [Fact]
    public async Task LoginOpensTheBrowserAndShowsTheAccount()
    {
        var vm = NewViewModel();

        await vm.LoginAsync();
        await vm.PendingAccount;

        Assert.Equal("github.com", Assert.Single(_openedUrls).Host);
        Assert.True(vm.IsLoggedIn);
        Assert.Equal("Conectado como Octo (@octocat)", vm.CloudStatusText);

        await vm.LogoutAsync();
        Assert.False(vm.IsLoggedIn);
    }

    [Fact]
    public async Task RestoreOpensTheChosenBackupAsABundle()
    {
        var vm = NewViewModel();

        await vm.RestoreCloudAsync();

        Assert.Equal(["bundle de PC"], _openedBundles);
    }

    [Fact]
    public async Task CancelledRestoreOpensNothing()
    {
        _confirmAnswer = false;
        var vm = NewViewModel();

        await vm.RestoreCloudAsync();

        Assert.Empty(_openedBundles);
        Assert.Equal("Restauração cancelada.", vm.StatusMessage);
    }

    private sealed class FakeCloud : ICloudBackupService
    {
        public bool LoggedIn { get; set; }

        public Task<OperationResult<CloudBackupStatus>> StatusAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(new CloudBackupStatus(LoggedIn, true, "octocat", @"C:\tmp")));

        public Task<OperationResult> LoginAsync(Action<Uri> openBrowser, CancellationToken cancellationToken)
        {
            openBrowser(new Uri("https://github.com/login/oauth/authorize"));
            LoggedIn = true;
            return Task.FromResult(OperationResult.Ok("ok"));
        }

        public Task<OperationResult> LogoutAsync(CancellationToken cancellationToken)
        {
            LoggedIn = false;
            return Task.FromResult(OperationResult.Ok("ok"));
        }

        public Task<OperationResult<GitHubAccount>> GetAccountAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(new GitHubAccount("octocat", "Octo", null)));

        public Task<OperationResult<string>> CloudBackupAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok("PC", "backup enviado ao Gist privado."));

        public Task<OperationResult<IReadOnlyList<CloudBackupEntry>>> ListCloudBackupsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<CloudBackupEntry>>([new("PC", 10)]));

        public Task<OperationResult<string>> GetCloudBackupAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok("bundle de " + key));

        public Task<OperationResult<string>> LocalBackupAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(@"C:\tmp\a.ubundle", "backup local gravado."));

        public Task<OperationResult<IReadOnlyList<LocalBackupInfo>>> ListLocalBackupsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<LocalBackupInfo>>([]));

        public Task<OperationResult> RunAutomaticAsync(CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult.Ok());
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

        public List<ScheduleSpec> Applied { get; } = [];

        public Task<OperationResult> ApplyAsync(MaintenanceTaskKind kind, ScheduleSpec schedule, string executablePath, CancellationToken cancellationToken = default)
        {
            Applied.Add(schedule);
            return EnableAsync(kind, schedule.IntervalMinutes / 60, executablePath, cancellationToken);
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
