using WinProvision.Cli.Output;
using WinProvision.Cli.Parsing;
using WinProvision.Cli.Runtime;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;
using WinProvision.Core.Elevation;
using WinProvision.Core.Tools;
using WinProvision.Orchestration;
using Xunit;

namespace WinProvision.Cli.Tests;

public sealed class ScheduleCommandTests
{
    [Theory]
    [InlineData("schedule")]
    [InlineData("schedule frobnicate")]
    [InlineData("schedule enable")]
    [InlineData("schedule enable Reboot")]
    [InlineData("schedule list extra")]
    [InlineData("schedule status CheckUpdates extra")]
    [InlineData("schedule run CheckUpdates --interval 5")]
    [InlineData("schedule list --background")]
    [InlineData("schedule enable CheckUpdates --interval 0")]
    [InlineData("schedule enable CheckUpdates --interval 721")]
    public void ParserRejectsMalformedScheduleCommands(string commandLine)
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(commandLine.Split(' ')));
    }

    [Fact]
    public void ParserAcceptsEveryScheduleShape()
    {
        var enable = CliParser.Parse(["schedule", "enable", "cloudbackup", "--interval", "6", "--json"]);
        var run = CliParser.Parse(["schedule", "run", "SelfUpdate", "--background"]);
        var status = CliParser.Parse(["schedule", "status"]);

        Assert.Equal("enable", enable.Subcommand);
        Assert.Equal("cloudbackup", enable.Positional(0));
        Assert.Equal("6", enable.Value("interval"));
        Assert.True(run.Has("background"));
        Assert.Null(status.Positional(0));
    }

    [Fact]
    public async Task EnableDelegatesIntervalAndExecutablePathToScheduler()
    {
        var scheduler = new FakeScheduler();
        var harness = Build(scheduler);

        var code = await harness.Runner.RunAsync(["schedule", "enable", "CloudBackup", "--interval", "6"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal((MaintenanceTaskKind.CloudBackup, 6, "winprovision.exe"), scheduler.LastEnable);
    }

    [Fact]
    public async Task EnableUsesPerTaskDefaultIntervalWhenNotInformed()
    {
        var scheduler = new FakeScheduler();
        var harness = Build(scheduler);

        await harness.Runner.RunAsync(["schedule", "enable", "SelfUpdate"]);

        Assert.Equal(168, scheduler.LastEnable!.Value.Item2);
    }

    [Fact]
    public async Task ListRendersEachTaskAsJson()
    {
        var harness = Build(new FakeScheduler());

        var code = await harness.Runner.RunAsync(["schedule", "list", "--json"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Contains("CheckUpdates", harness.Output.ToString());
        Assert.Contains("CleanupCache", harness.Output.ToString());
    }

    [Fact]
    public async Task RunReportsPendingExecutorAsFailure()
    {
        var harness = Build(new FakeScheduler());

        var code = await harness.Runner.RunAsync(["schedule", "run", "CheckUpdates"]);

        Assert.Equal(ExitCodes.Failure, code);
    }

    [Fact]
    public async Task ScheduleWithoutSchedulerFailsCleanly()
    {
        var harness = Build(scheduler: null);

        var code = await harness.Runner.RunAsync(["schedule", "list"]);

        Assert.Equal(ExitCodes.Failure, code);
        Assert.Contains("indisponível", harness.Error.ToString());
    }

    private static Harness Build(ISchedulerService? scheduler)
    {
        var registry = new ProviderRegistry();
        var toolsRoot = Path.Combine(Path.GetTempPath(), "wp-schedule-tools-missing");
        var services = new CliServices(
            registry,
            new MultiProviderOrchestrator(registry),
            new NullEngines(),
            Provisioning: null,
            Environment: new ExecutionEnvironment(),
            ToolsRoot: toolsRoot,
            Tools: new ToolRegistry(toolsRoot, "win-x64"),
            LogDirectory: null,
            ExecutablePath: "winprovision.exe",
            Scheduler: scheduler);

        var output = new StringWriter();
        var error = new StringWriter();
        return new Harness(new CliRunner(services, output, error), output, error);
    }

    private sealed record Harness(CliRunner Runner, StringWriter Output, StringWriter Error);

    private sealed class FakeScheduler : ISchedulerService
    {
        public (MaintenanceTaskKind Kind, int Hours, string Exe)? LastEnable { get; private set; }

        public Task<OperationResult<IReadOnlyList<ScheduledTaskInfo>>> ListAsync(bool inspectTaskScheduler, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<ScheduledTaskInfo> tasks =
            [
                new ScheduledTaskInfo(MaintenanceTaskKind.CheckUpdates, false, 24, inspectTaskScheduler ? false : null),
                new ScheduledTaskInfo(MaintenanceTaskKind.CleanupCache, false, 168, null),
            ];
            return Task.FromResult(OperationResults.Ok(tasks));
        }

        public Task<OperationResult> EnableAsync(MaintenanceTaskKind kind, int intervalHours, string executablePath, CancellationToken cancellationToken = default)
        {
            LastEnable = (kind, intervalHours, executablePath);
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> ApplyAsync(MaintenanceTaskKind kind, ScheduleSpec schedule, string executablePath, CancellationToken cancellationToken = default) =>
            EnableAsync(kind, schedule.IntervalMinutes / 60, executablePath, cancellationToken);

        public Task<OperationResult> DisableAsync(MaintenanceTaskKind kind, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult> RunAsync(MaintenanceTaskKind kind, bool background, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Fail(OperationErrorCode.NotSupported, "executor pendente."));
    }

    private sealed class NullEngines : ICliEngines
    {
        public Task<OperationResult<bool>> CheckHealthAsync(string providerId, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(false));

        public Task<OperationResult> ProvisionAsync(string providerId, IProgress<OperationProgress>? progress, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult.Fail(OperationErrorCode.NotSupported, "não usado neste teste."));
    }
}
