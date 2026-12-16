using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;
using WinProvision.Core.Tools;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class WinProvisionElevationServiceTests
{
    private const string Elevator = @"C:\Tools\gsudo\win-x64\WinProvision Elevator.exe";
    private static readonly IReadOnlyList<string> Args = ["install", "git", "-y"];

    private sealed class FixedEnvironment(PrivilegeLevel privilege) : IExecutionEnvironment
    {
        public ExecutionContextInfo GetCurrent(ExecutionPhase? explicitPhase = null) =>
            new(ExecutionPhase.Interactive, privilege, IsInteractiveSession: true, Architecture: "X64");
    }

    private sealed class Locator(bool available) : IToolLocator
    {
        public Task<OperationResult<ToolLocation>> ResolveAsync(string toolName, CancellationToken cancellationToken = default) =>
            Task.FromResult(available
                ? OperationResults.Ok(new ToolLocation("gsudo", "2.6.1.2", Elevator, new string('a', 64)))
                : OperationResults.Fail<ToolLocation>(OperationErrorCode.ProviderUnavailable, "ausente"));
    }

    private sealed class Policy(ElevationPolicy value) : IElevationPolicyProvider
    {
        public Task<ElevationPolicy> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(value);
    }

    private sealed class Runner(params ProcessRunResult[] results) : IProcessRunner
    {
        private readonly Queue<ProcessRunResult> _results = new(results);
        public List<ProcessRunOptions> Calls { get; } = [];

        public Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default)
        {
            Calls.Add(options);
            return Task.FromResult(_results.Count > 0 ? _results.Dequeue() : new ProcessRunResult(0, "", "", false));
        }
    }

    private static WinProvisionElevationService Build(
        Runner runner,
        PrivilegeLevel privilege = PrivilegeLevel.StandardUser,
        bool interactive = true,
        bool available = true,
        ElevationPolicy? policy = null) =>
        new(new FixedEnvironment(privilege), new Locator(available), () => interactive,
            new Policy(policy ?? new ElevationPolicy()), new ElevationCache(runner));

    [Theory]
    [InlineData(PrivilegeLevel.Administrator)]
    [InlineData(PrivilegeLevel.System)]
    public async Task ElevatedCallersRunTheProgramDirectly(PrivilegeLevel privilege)
    {
        var result = await Build(new Runner(), privilege).PrepareAsync("choco.exe", Args);

        Assert.Equal("choco.exe", result.Value!.FileName);
        Assert.Equal(Args, result.Value.Arguments);
    }

    [Fact]
    public async Task StandardUserIsWrappedByTheElevator()
    {
        var runner = new Runner();
        var result = await Build(runner).PrepareAsync("choco.exe", Args);

        Assert.Equal(Elevator, result.Value!.FileName);
        Assert.Equal(["choco.exe", "install", "git", "-y"], result.Value.Arguments);
        Assert.Empty(runner.Calls);
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public async Task RefusesWhenItCannotOrMustNotElevate(bool interactive, bool available, bool prohibited)
    {
        var result = await Build(new Runner(), interactive: interactive, available: available,
            policy: new ElevationPolicy(prohibited)).PrepareAsync("choco.exe", Args);

        Assert.Null(result.Value);
        Assert.Equal(OperationErrorCode.ElevationRequired, result.ErrorCode);
    }

    [Fact]
    public async Task SessionCacheAsksOnlyOnce()
    {
        var runner = new Runner();
        var service = Build(runner, policy: new ElevationPolicy(CacheMode: ElevationCacheMode.Session));

        await service.PrepareAsync("a.exe", []);
        await service.PrepareAsync("b.exe", []);

        var call = Assert.Single(runner.Calls);
        Assert.Equal(["cache", "on", "--pid", $"{Environment.ProcessId}", "-d", "1"], call.Arguments);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task BatchCacheExpiresAfterFiveIdleMinutes()
    {
        var runner = new Runner();
        var clock = new Clock();
        var cache = new ElevationCache(runner, clock);

        await cache.EnsureAsync(Elevator, ElevationCacheMode.PerBatch);
        clock.Now += TimeSpan.FromSeconds(299);
        await cache.EnsureAsync(Elevator, ElevationCacheMode.PerBatch);
        Assert.Single(runner.Calls);
        Assert.Equal("00:05:00", runner.Calls[0].Arguments[^1]);

        clock.Now += TimeSpan.FromMinutes(5);
        await cache.EnsureAsync(Elevator, ElevationCacheMode.PerBatch);
        Assert.Equal(2, runner.Calls.Count);
    }

    [Fact]
    public async Task CancelledConsentStopsTheOperation()
    {
        var runner = new Runner(new ProcessRunResult(999, "", "", false));
        var result = await Build(runner, policy: new ElevationPolicy(CacheMode: ElevationCacheMode.PerBatch))
            .PrepareAsync("a.exe", []);

        Assert.Equal(OperationErrorCode.ElevationRequired, result.ErrorCode);
    }

    [Fact]
    public async Task TokenSwitchDenialRetriesInPipedMode()
    {
        var inner = new Runner(new ProcessRunResult(999, "", "Setting token failed", false));
        var runner = new TokenSwitchFallbackProcessRunner(inner);

        var result = await runner.RunAsync(new ProcessRunOptions(Elevator, ["a.exe"]));
        await runner.RunAsync(new ProcessRunOptions(Elevator, ["b.exe"]));

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(3, inner.Calls.Count);
        Assert.Equal(["--piped", "--wait", "a.exe"], inner.Calls[1].Arguments);
        Assert.Equal(["--piped", "--wait", "b.exe"], inner.Calls[2].Arguments);
    }
}
