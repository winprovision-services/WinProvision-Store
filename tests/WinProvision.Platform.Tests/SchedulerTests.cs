using System.Xml.Linq;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;
using WinProvision.Core.Process;
using WinProvision.Core.WindowsApi;
using WinProvision.Platform.Scheduler;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class SchedulerTests : IDisposable
{
    private static readonly XNamespace TaskNs = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private const string ExePath = @"C:\Program Files\WinProvision\winprovision.exe";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-sched-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task StoreReturnsDisabledDefaultsWhenFileIsMissing()
    {
        var store = new MaintenanceScheduleStore(Path.Combine(_root, "schedule.json"));

        var loaded = await store.LoadAsync();

        Assert.True(loaded.IsSuccess);
        Assert.Equal(MaintenanceTaskNames.All.Count, loaded.Value!.Count);
        Assert.All(loaded.Value, entry => Assert.False(entry.Enabled));
        Assert.Equal(168, loaded.Value.Single(e => e.Kind == MaintenanceTaskKind.SelfUpdate).IntervalHours);
        Assert.Equal(24, loaded.Value.Single(e => e.Kind == MaintenanceTaskKind.CheckUpdates).IntervalHours);
    }

    [Fact]
    public async Task StoreRoundTripsEnabledTasksAndLeavesNoTemporaryFile()
    {
        var path = Path.Combine(_root, "schedule.json");
        var store = new MaintenanceScheduleStore(path);
        var entries = MaintenanceTaskNames.All
            .Select(kind => new MaintenanceTaskEntry(kind, kind == MaintenanceTaskKind.CloudBackup, kind == MaintenanceTaskKind.CloudBackup ? 12 : MaintenanceTaskNames.DefaultIntervalHours(kind)))
            .ToList();

        var saved = await store.SaveAsync(entries);
        var loaded = await store.LoadAsync();

        Assert.True(saved.IsSuccess);
        Assert.True(loaded.IsSuccess);
        var cloud = loaded.Value!.Single(e => e.Kind == MaintenanceTaskKind.CloudBackup);
        Assert.True(cloud.Enabled);
        Assert.Equal(12, cloud.IntervalHours);
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public async Task StoreRejectsOutOfRangeIntervalWithoutWriting()
    {
        var path = Path.Combine(_root, "schedule.json");
        var store = new MaintenanceScheduleStore(path);
        var entries = new List<MaintenanceTaskEntry> { new(MaintenanceTaskKind.CheckUpdates, true, 0) };

        var saved = await store.SaveAsync(entries);

        Assert.Equal(OperationErrorCode.InvalidArgument, saved.ErrorCode);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task StoreReportsCorruptedFileInsteadOfThrowing()
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, "schedule.json");
        await File.WriteAllTextAsync(path, "{ não é json");

        var loaded = await new MaintenanceScheduleStore(path).LoadAsync();

        Assert.False(loaded.IsSuccess);
        Assert.Contains("corrompido", loaded.Message);
    }

    [Fact]
    public void TaskDefinitionCarriesCommandArgumentsIntervalAndLeastPrivilegeForChecks()
    {
        var xml = ScheduledTaskDefinition.Build(MaintenanceTaskKind.CheckUpdates, 6, ExePath,
            new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));

        var task = xml.Root!;
        Assert.Equal(TaskNs + "Task", task.Name);
        Assert.Equal("PT6H", task.Descendants(TaskNs + "Repetition").Elements(TaskNs + "Interval").Single().Value);
        Assert.Equal(ExePath, task.Descendants(TaskNs + "Command").Single().Value);
        Assert.Equal("schedule run CheckUpdates --background", task.Descendants(TaskNs + "Arguments").Single().Value);
        Assert.Equal(@"C:\Program Files\WinProvision", task.Descendants(TaskNs + "WorkingDirectory").Single().Value);
        Assert.Equal("LeastPrivilege", task.Descendants(TaskNs + "RunLevel").Single().Value);
        Assert.Equal("PT2H", task.Descendants(TaskNs + "ExecutionTimeLimit").Single().Value);
    }

    [Theory]
    [InlineData(MaintenanceTaskKind.AutoUpdatePackages, "HighestAvailable")]
    [InlineData(MaintenanceTaskKind.SelfUpdate, "HighestAvailable")]
    [InlineData(MaintenanceTaskKind.CheckUpdates, "LeastPrivilege")]
    [InlineData(MaintenanceTaskKind.CloudBackup, "LeastPrivilege")]
    public void InstallingTasksAreRegisteredElevatedSoNoUacAppearsAtRunTime(MaintenanceTaskKind kind, string runLevel)
    {
        var xml = ScheduledTaskDefinition.Build(kind, 6, ExePath, DateTimeOffset.UnixEpoch);

        Assert.Equal(runLevel, xml.Root!.Descendants(TaskNs + "RunLevel").Single().Value);
    }

    [Fact]
    public void TaskDefinitionRejectsInvalidIntervalAndEmptyPath()
    {
        var start = DateTimeOffset.UnixEpoch;

        Assert.Throws<ArgumentOutOfRangeException>(() => ScheduledTaskDefinition.Build(MaintenanceTaskKind.SelfUpdate, 721, ExePath, start));
        Assert.ThrowsAny<ArgumentException>(() => ScheduledTaskDefinition.Build(MaintenanceTaskKind.SelfUpdate, 24, " ", start));
    }

    [Fact]
    public void TaskPathIsScopedToWinProvisionFolder()
    {
        Assert.Equal(@"\WinProvision\CloudBackup", ScheduledTaskDefinition.TaskPath(MaintenanceTaskKind.CloudBackup));
    }

    [Fact]
    public void TaskNamesParseCaseInsensitivelyAndRejectUnknown()
    {
        Assert.True(MaintenanceTaskNames.TryParse("cleanupcache", out var kind));
        Assert.Equal(MaintenanceTaskKind.CleanupCache, kind);
        Assert.False(MaintenanceTaskNames.TryParse("Reboot", out _));
        Assert.False(MaintenanceTaskNames.TryParse(null, out _));
    }

    [Fact]
    public void GuardAppliesEfficiencyAndDefersHeavyTasksOnBattery()
    {
        var efficiency = new FakeEfficiency();
        var guard = new BackgroundEfficiencyGuard(efficiency, new FakePower(PowerSource.Battery));

        var heavy = guard.Evaluate(MaintenanceTaskKind.SelfUpdate);
        var light = guard.Evaluate(MaintenanceTaskKind.CheckUpdates);

        Assert.Equal(BackgroundRunDecision.DeferredOnBattery, heavy.Decision);
        Assert.True(heavy.EfficiencyApplied);
        Assert.Equal(BackgroundRunDecision.Allowed, light.Decision);
        Assert.Equal(2, efficiency.Calls);
    }

    [Fact]
    public void GuardAllowsHeavyTasksOnAcAndWhenPowerIsUnknown()
    {
        var onAc = new BackgroundEfficiencyGuard(new FakeEfficiency(), new FakePower(PowerSource.Ac));
        var unknown = new BackgroundEfficiencyGuard(new FakeEfficiency(), new FakePower(PowerSource.Unknown));
        var failing = new BackgroundEfficiencyGuard(new FakeEfficiency(fail: true), new FakePower(null));

        Assert.Equal(BackgroundRunDecision.Allowed, onAc.Evaluate(MaintenanceTaskKind.CloudBackup).Decision);
        Assert.Equal(BackgroundRunDecision.Allowed, unknown.Evaluate(MaintenanceTaskKind.SelfUpdate).Decision);

        var degraded = failing.Evaluate(MaintenanceTaskKind.SelfUpdate);
        Assert.Equal(BackgroundRunDecision.Allowed, degraded.Decision);
        Assert.False(degraded.EfficiencyApplied);
    }

    [Fact]
    public async Task EnableRegistersTaskWithXmlBeforePersisting()
    {
        var runner = new FakeTaskRunner();
        var (service, store) = Build(runner);

        var enabled = await service.EnableAsync(MaintenanceTaskKind.CheckUpdates, 6, ExePath);
        var loaded = await store.LoadAsync();

        Assert.True(enabled.IsSuccess);
        Assert.Equal("/Create", runner.Calls[0][0]);
        Assert.Equal(@"\WinProvision\CheckUpdates", runner.Calls[0][2]);
        Assert.Contains("PT6H", runner.CapturedXml);
        Assert.Contains("schedule run CheckUpdates --background", runner.CapturedXml);
        var entry = loaded.Value!.Single(e => e.Kind == MaintenanceTaskKind.CheckUpdates);
        Assert.True(entry.Enabled);
        Assert.Equal(6, entry.IntervalHours);
    }

    [Fact]
    public async Task EnableFailureDoesNotMarkTaskAsEnabled()
    {
        var runner = new FakeTaskRunner { ExitCodeFor = { ["/Create"] = 1 } };
        var (service, store) = Build(runner);

        var enabled = await service.EnableAsync(MaintenanceTaskKind.CheckUpdates, 24, ExePath);
        var loaded = await store.LoadAsync();

        Assert.Equal(OperationErrorCode.ProcessNonZeroExit, enabled.ErrorCode);
        Assert.False(loaded.Value!.Single(e => e.Kind == MaintenanceTaskKind.CheckUpdates).Enabled);
    }

    [Fact]
    public async Task EnableRejectsInvalidIntervalBeforeTouchingSystem()
    {
        var runner = new FakeTaskRunner();
        var (service, _) = Build(runner);

        var enabled = await service.EnableAsync(MaintenanceTaskKind.CheckUpdates, 0, ExePath);

        Assert.Equal(OperationErrorCode.InvalidArgument, enabled.ErrorCode);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task DisableRemovesRegisteredTaskAndPersistsDisabledState()
    {
        var runner = new FakeTaskRunner();
        var (service, store) = Build(runner);
        await service.EnableAsync(MaintenanceTaskKind.SelfUpdate, 72, ExePath);
        runner.Calls.Clear();

        var disabled = await service.DisableAsync(MaintenanceTaskKind.SelfUpdate);
        var loaded = await store.LoadAsync();

        Assert.True(disabled.IsSuccess);
        Assert.Equal("/Query", runner.Calls[0][0]);
        Assert.Equal(@"\WinProvision\SelfUpdate", runner.Calls[0][2]);
        Assert.Equal("/Delete", runner.Calls[1][0]);
        var entry = loaded.Value!.Single(e => e.Kind == MaintenanceTaskKind.SelfUpdate);
        Assert.False(entry.Enabled);
        Assert.Equal(72, entry.IntervalHours);
    }

    [Fact]
    public async Task DisableSkipsDeleteWhenTaskIsNotRegistered()
    {
        var runner = new FakeTaskRunner { ExitCodeFor = { ["/Query"] = 1 } };
        var (service, _) = Build(runner);

        var disabled = await service.DisableAsync(MaintenanceTaskKind.CleanupCache);

        Assert.True(disabled.IsSuccess);
        Assert.DoesNotContain(runner.Calls, call => call[0] == "/Delete");
    }

    [Fact]
    public async Task ListWithoutInspectionKeepsRegistrationUnknown()
    {
        var runner = new FakeTaskRunner();
        var (service, _) = Build(runner);

        var offline = await service.ListAsync(inspectTaskScheduler: false);
        var inspected = await service.ListAsync(inspectTaskScheduler: true);

        Assert.True(offline.IsSuccess);
        Assert.All(offline.Value!, task => Assert.Null(task.RegisteredInOs));
        Assert.All(inspected.Value!, task => Assert.True(task.RegisteredInOs));
        Assert.Equal(MaintenanceTaskNames.All.Count, inspected.Value!.Count);
    }

    [Fact]
    public async Task RunOutsideBackgroundReportsPendingExecutorInsteadOfSucceeding()
    {
        var (service, _) = Build(new FakeTaskRunner());

        var result = await service.RunAsync(MaintenanceTaskKind.CheckUpdates, background: false);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.NotSupported, result.ErrorCode);
        Assert.Contains("BLOCO-24", result.Message);
    }

    [Fact]
    public async Task BackgroundRunOnBatteryDefersHeavyTaskAsSuccess()
    {
        var efficiency = new FakeEfficiency();
        var (service, _) = Build(new FakeTaskRunner(), efficiency, new FakePower(PowerSource.Battery));

        var result = await service.RunAsync(MaintenanceTaskKind.CloudBackup, background: true);

        Assert.True(result.IsSuccess);
        Assert.Contains("bateria", result.Message);
        Assert.Equal(1, efficiency.Calls);
    }

    [Fact]
    public void WeeklyDefinitionUsesCalendarTriggerWithDaysAndMissedRunPolicy()
    {
        var spec = new ScheduleSpec(ScheduleFrequency.Weekly, StartMinutes: 570, Days: 0b000_1010, GraceMinutes: 0);

        var task = ScheduledTaskDefinition.Build(MaintenanceTaskKind.LocalBackup, spec, ExePath, DateTimeOffset.UnixEpoch).Root!;

        Assert.EndsWith("T09:30:00", task.Descendants(TaskNs + "StartBoundary").Single().Value);
        Assert.Equal(["Monday", "Wednesday"], task.Descendants(TaskNs + "DaysOfWeek").Single().Elements().Select(e => e.Name.LocalName));
        Assert.Equal("false", task.Descendants(TaskNs + "StartWhenAvailable").Single().Value);
    }

    [Fact]
    public async Task WeeklyWithoutDaysStaysEnabledWithoutRegisteringAndKeepsChoicesWhenDisabled()
    {
        var runner = new FakeTaskRunner { ExitCodeFor = { ["/Query"] = 1 } };
        var (service, store) = Build(runner);
        var spec = new ScheduleSpec(ScheduleFrequency.Weekly, StartMinutes: 60, Days: 0);

        Assert.True((await service.ApplyAsync(MaintenanceTaskKind.LocalBackup, spec, ExePath)).IsSuccess);
        Assert.DoesNotContain(runner.Calls, call => call[0] == "/Create");
        Assert.True((await service.DisableAsync(MaintenanceTaskKind.LocalBackup)).IsSuccess);

        var entry = (await store.LoadAsync()).Value!.Single(e => e.Kind == MaintenanceTaskKind.LocalBackup);
        Assert.False(entry.Enabled);
        Assert.Equal(spec, entry.Spec);
    }

    [Fact]
    public async Task OldScheduleFileLoadsWithDefaultTimes()
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, "schedule.json");
        await File.WriteAllTextAsync(path, "{\"schemaVersion\":1,\"tasks\":[{\"task\":\"CloudBackup\",\"enabled\":true,\"intervalHours\":6}]}");

        var entry = (await new MaintenanceScheduleStore(path).LoadAsync()).Value!.Single(e => e.Kind == MaintenanceTaskKind.CloudBackup);

        Assert.Equal(new ScheduleSpec(IntervalMinutes: 360), entry.Spec);
    }

    [Fact]
    public async Task RunHistoryKeepsLastRunAndFailure()
    {
        Directory.CreateDirectory(_root);
        var store = new MaintenanceScheduleStore(Path.Combine(_root, "schedule.json"));
        var when = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

        await store.RecordRunAsync(MaintenanceTaskKind.CheckUpdates, when, succeeded: false);

        Assert.Equal(new TaskRunHistory(when, when), (await store.LoadRunsAsync())[MaintenanceTaskKind.CheckUpdates]);
    }

    [Fact]
    public void GraceWindowSkipsOnlyLateRunsOfTimedSchedules()
    {
        var spec = new ScheduleSpec(ScheduleFrequency.Daily, StartMinutes: 600, GraceMinutes: 60);
        var day = new DateTime(2026, 3, 4);

        Assert.False(spec.IsOutsideGrace(day.AddMinutes(630)));
        Assert.True(spec.IsOutsideGrace(day.AddMinutes(700)));
        Assert.False((spec with { GraceMinutes = ScheduleSpec.UnlimitedGrace }).IsOutsideGrace(day.AddMinutes(700)));
    }

    [Fact]
    public async Task EventFrequenciesAreEnabledWithoutAWindowsTask()
    {
        var runner = new FakeTaskRunner { ExitCodeFor = { ["/Query"] = 1 } };
        var (service, _) = Build(runner);

        var applied = await service.ApplyAsync(MaintenanceTaskKind.LocalBackup, new ScheduleSpec(ScheduleFrequency.AtAppStart), ExePath);

        Assert.True(applied.IsSuccess);
        Assert.DoesNotContain(runner.Calls, call => call[0] == "/Create");
    }

    [Fact]
    public void ShortIntervalsUseMinutesInTheDefinition()
    {
        var task = ScheduledTaskDefinition.Build(MaintenanceTaskKind.CheckUpdates, new ScheduleSpec(IntervalMinutes: 30), ExePath, DateTimeOffset.UnixEpoch).Root!;

        Assert.Equal("PT30M", task.Descendants(TaskNs + "Repetition").Elements(TaskNs + "Interval").Single().Value);
    }

    [Fact]
    public void RestrictionsBlockOnlyWhenTurnedOn()
    {
        var preferences = new WinProvision.Contracts.Settings.AutoUpdateSettings();

        Assert.True(preferences.IsBlocked(onBattery: true, batterySaver: false, metered: false));
        preferences.SkipOnBattery = false;
        Assert.False(preferences.IsBlocked(onBattery: true, batterySaver: false, metered: false));
    }

    [Fact]
    public void RealProbesReachTheOperatingSystem()
    {
        var efficiency = new ProcessEfficiencyController().ApplyBackgroundMode();
        var power = new SystemPowerStatusProbe().Query();

        Assert.True(efficiency.IsSuccess, efficiency.Message);
        Assert.True(power.IsSuccess, power.Message);
    }

    private (SchedulerService Service, MaintenanceScheduleStore Store) Build(
        FakeTaskRunner runner,
        FakeEfficiency? efficiency = null,
        FakePower? power = null)
    {
        Directory.CreateDirectory(_root);
        var store = new MaintenanceScheduleStore(Path.Combine(_root, "schedule.json"));
        var guard = new BackgroundEfficiencyGuard(efficiency ?? new FakeEfficiency(), power ?? new FakePower(PowerSource.Ac));
        var service = new SchedulerService(store, new WindowsTaskRegistrar(runner), guard);
        return (service, store);
    }

    private sealed class FakeTaskRunner : IProcessRunner
    {
        public List<IReadOnlyList<string>> Calls { get; } = [];

        public Dictionary<string, int> ExitCodeFor { get; } = new(StringComparer.OrdinalIgnoreCase)
        {
            ["/Create"] = 0,
            ["/Query"] = 0,
            ["/Delete"] = 0,
        };

        public string CapturedXml { get; private set; } = string.Empty;

        public Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default)
        {
            Calls.Add(options.Arguments);
            var verb = options.Arguments[0];

            if (verb == "/Create")
                CapturedXml = File.ReadAllText(options.Arguments[4]);

            var code = ExitCodeFor.TryGetValue(verb, out var configured) ? configured : 0;
            return Task.FromResult(new ProcessRunResult(code, string.Empty, code == 0 ? string.Empty : "falha simulada", false));
        }
    }

    private sealed class FakeEfficiency(bool fail = false) : IProcessEfficiencyController
    {
        public int Calls { get; private set; }

        public OperationResult ApplyBackgroundMode()
        {
            Calls++;
            return fail
                ? OperationResult.Fail(OperationErrorCode.Unknown, "EcoQoS indisponível.")
                : OperationResult.Ok();
        }
    }

    private sealed class FakePower(PowerSource? source) : IPowerStatusProbe
    {
        public OperationResult<PowerSource> Query() =>
            source is { } value
                ? OperationResults.Ok(value)
                : OperationResults.Fail<PowerSource>(OperationErrorCode.Unknown, "sem leitura de energia.");
    }

    [Fact]
    public void TaskDefinitionRetriesTwiceAfterFifteenMinutesOnFailure()
    {
        var task = ScheduledTaskDefinition.Build(MaintenanceTaskKind.CheckUpdates, 6, ExePath, DateTimeOffset.UnixEpoch).Root!;

        var restart = task.Descendants(TaskNs + "RestartOnFailure").Single();
        Assert.Equal("PT15M", restart.Element(TaskNs + "Interval")!.Value);
        Assert.Equal("2", restart.Element(TaskNs + "Count")!.Value);
    }
}
