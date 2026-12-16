using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;
using WinProvision.Core.Tools;
using WinProvision.Providers.WinGet.Bootstrap;
using WinProvision.Providers.WinGet.Interop;
using Xunit;

namespace WinProvision.Providers.Tests;

public sealed class WinGetBootstrapTests
{
    private const int NoManifestFound = unchecked((int)0x8A150017);

    private static ProcessRunResult Ok() => new(0, string.Empty, string.Empty, TimedOut: false);

    private static ProcessRunResult Exit(int code) => new(code, string.Empty, string.Empty, TimedOut: false);

    private static bool IsPowerShell(ProcessRunOptions options) =>
        options.FileName.EndsWith("powershell.exe", StringComparison.OrdinalIgnoreCase);

    private static bool IsSourceList(ProcessRunOptions options) =>
        options.Arguments.Count > 1 && options.Arguments[0] == "source" && options.Arguments[1] == "list";

    private sealed record Harness(WinGetBootstrap Bootstrap, FakeProcessRunner Runner, FakeWinGetFiles Files, FakeToolLocator Tools);

    private static Harness Build(
        PrivilegeLevel privilege,
        FakeWinGetFiles files,
        Func<ProcessRunOptions, ProcessRunResult> handler)
    {
        var runner = new FakeProcessRunner(handler);
        var tools = new FakeToolLocator();
        var client = new WinGetClient(runner, tools, files);
        var bootstrap = new WinGetBootstrap(client, files, new FakeExecutionEnvironment(privilege));
        return new Harness(bootstrap, runner, files, tools);
    }

    [Fact]
    public void EvaluateUserWithHealthyClientAndSourcesIsHealthy()
    {
        var probe = WinGetHealthEvaluator.Evaluate(PrivilegeLevel.Administrator, wingetPresent: true, sourcesHealthy: true, pingetReady: false);

        Assert.Equal(WinGetHealth.Healthy, probe.Health);
        Assert.True(probe.IsUsable);
    }

    [Fact]
    public void EvaluateUserWithoutWinGetIsMissingInUser()
    {
        var probe = WinGetHealthEvaluator.Evaluate(PrivilegeLevel.StandardUser, wingetPresent: false, sourcesHealthy: false, pingetReady: false);

        Assert.Equal(WinGetHealth.MissingInUser, probe.Health);
        Assert.False(probe.IsUsable);
    }

    [Fact]
    public void EvaluateUserWithBrokenSourcesIsBrokenSources()
    {
        var probe = WinGetHealthEvaluator.Evaluate(PrivilegeLevel.StandardUser, wingetPresent: true, sourcesHealthy: false, pingetReady: false);

        Assert.Equal(WinGetHealth.BrokenSources, probe.Health);
        Assert.False(probe.IsUsable);
    }

    [Fact]
    public void EvaluateSystemIsRunningAsSystemAndUsableOnlyWhenPingetReady()
    {
        var ready = WinGetHealthEvaluator.Evaluate(PrivilegeLevel.System, wingetPresent: false, sourcesHealthy: false, pingetReady: true);
        var notReady = WinGetHealthEvaluator.Evaluate(PrivilegeLevel.System, wingetPresent: false, sourcesHealthy: false, pingetReady: false);

        Assert.Equal(WinGetHealth.RunningAsSystem, ready.Health);
        Assert.True(ready.IsUsable);
        Assert.Equal(WinGetHealth.RunningAsSystem, notReady.Health);
        Assert.False(notReady.IsUsable);
    }

    [Fact]
    public async Task HealthyUserDoesNotRepair()
    {
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var h = Build(PrivilegeLevel.StandardUser, files, _ => Ok());

        var result = await h.Bootstrap.EnsureReadyAsync();

        Assert.True(result.IsSuccess);
        Assert.Single(h.Runner.Calls);
        Assert.True(IsSourceList(h.Runner.Calls[0]));
    }

    [Fact]
    public async Task MissingInUserInstallsThroughRepairScriptAndRevalidates()
    {
        var files = new FakeWinGetFiles();
        var h = Build(PrivilegeLevel.StandardUser, files, options =>
        {
            if (IsPowerShell(options))
                files.ExistingFiles.Add(files.WinGetAlias); // the repair makes winget.exe appear
            return Ok();
        });

        var result = await h.Bootstrap.EnsureReadyAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, h.Runner.Calls.Count);
        Assert.True(IsPowerShell(h.Runner.Calls[0]));
        Assert.Contains("-EncodedCommand", h.Runner.Calls[0].Arguments);
        Assert.True(IsSourceList(h.Runner.Calls[1]));
    }

    [Fact]
    public async Task BrokenSourcesClearsCacheRepairsAndRevalidates()
    {
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var repaired = false;
        var h = Build(PrivilegeLevel.StandardUser, files, options =>
        {
            if (IsPowerShell(options))
            {
                repaired = true;
                return Ok();
            }
            return repaired ? Ok() : Exit(1);
        });

        var result = await h.Bootstrap.EnsureReadyAsync();

        Assert.True(result.IsSuccess);
        Assert.Contains(Path.Combine(files.TempDirectory, "WinGet"), files.DeletedDirectories);
        Assert.Equal(3, h.Runner.Calls.Count); // probe, repair, re-probe
    }

    [Fact]
    public async Task LockedCacheDoesNotBlockRepair()
    {
        var files = new FakeWinGetFiles { LockCache = true };
        files.ExistingFiles.Add(files.WinGetAlias);
        var repaired = false;
        var h = Build(PrivilegeLevel.StandardUser, files, options =>
        {
            if (IsPowerShell(options))
            {
                repaired = true;
                return Ok();
            }
            return repaired ? Ok() : Exit(1);
        });

        var result = await h.Bootstrap.EnsureReadyAsync();

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task RepairScriptFailureReportsKnownReturnCodeName()
    {
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var h = Build(PrivilegeLevel.StandardUser, files, options =>
            IsPowerShell(options) ? Exit(NoManifestFound) : Exit(1));

        var result = await h.Bootstrap.EnsureReadyAsync();

        Assert.Equal(OperationStatus.Failed, result.Status);
        Assert.Equal(OperationErrorCode.ProcessNonZeroExit, result.ErrorCode);
        Assert.Equal(NoManifestFound, result.NativeExitCode);
        Assert.Contains("APPINSTALLER_CLI_ERROR_NO_MANIFEST_FOUND", result.Message);
    }

    [Fact]
    public async Task ScriptErrorIsIgnoredWhenTheNewProbeIsHealthy()
    {
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var repaired = false;
        var h = Build(PrivilegeLevel.StandardUser, files, options =>
        {
            if (IsPowerShell(options))
            {
                repaired = true;
                return Exit(1);
            }
            return repaired ? Ok() : Exit(1);
        });

        var result = await h.Bootstrap.EnsureReadyAsync();

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task RepairScriptIsPinnedToTheOfficialRelease()
    {
        var files = new FakeWinGetFiles();
        var h = Build(PrivilegeLevel.StandardUser, files, _ => Ok());

        await h.Bootstrap.EnsureReadyAsync();

        var encoded = h.Runner.Calls.Single(IsPowerShell).Arguments[^1];
        var script = System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(encoded));
        var version = WinGetReleasePins.Official.ReleaseTag.TrimStart('v');
        Assert.Contains($"$version = '{version}'", script);
        Assert.Contains("-RequiredVersion $version", script);
        Assert.DoesNotContain("-Latest", script);
    }

    [Fact]
    public async Task RepairSucceedsButStillBrokenFails()
    {
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var h = Build(PrivilegeLevel.StandardUser, files, options =>
            IsPowerShell(options) ? Ok() : Exit(1));

        var result = await h.Bootstrap.EnsureReadyAsync();

        Assert.Equal(OperationErrorCode.ProviderUnavailable, result.ErrorCode);
    }

    [Fact]
    public async Task TimedOutRepairReportsTimeout()
    {
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var h = Build(PrivilegeLevel.StandardUser, files, options =>
            IsPowerShell(options) ? new ProcessRunResult(-1, string.Empty, string.Empty, TimedOut: true) : Exit(1));

        var result = await h.Bootstrap.EnsureReadyAsync();

        Assert.Equal(OperationErrorCode.Timeout, result.ErrorCode);
    }

    [Fact]
    public async Task SystemWithoutPingetFailsWithoutAnyProcessCall()
    {
        var files = new FakeWinGetFiles();
        var h = Build(PrivilegeLevel.System, files, _ => Ok());

        var result = await h.Bootstrap.EnsureReadyAsync();

        Assert.Equal(OperationErrorCode.ProviderUnavailable, result.ErrorCode);
        Assert.Empty(h.Runner.Calls);
    }

    [Fact]
    public async Task SystemWithVerifiedPingetIsReadyWithoutRepair()
    {
        var files = new FakeWinGetFiles();
        var h = Build(PrivilegeLevel.System, files, _ => Ok());
        h.Tools.Tools[WinGetClient.PingetToolName] = OperationResults.Ok(new ToolLocation("pinget", "0.15.0", "pinget.exe", new string('a', 64)));

        var result = await h.Bootstrap.EnsureReadyAsync();
        var check = await h.Bootstrap.CheckHealthAsync();

        Assert.True(result.IsSuccess);
        Assert.Contains("RunningAsSystem", result.Message);
        Assert.True(check.Value);
        Assert.Empty(h.Runner.Calls);
    }

    [Fact]
    public async Task CheckHealthOnBrokenUserReturnsFalseAndStillSucceeds()
    {
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var h = Build(PrivilegeLevel.StandardUser, files, _ => Exit(1));

        var result = await h.Bootstrap.CheckHealthAsync();

        Assert.True(result.IsSuccess);
        Assert.False(result.Value);
    }

    [Fact]
    public async Task ProvisionAsyncReportsProgressStagedAsBootstrap()
    {
        var files = new FakeWinGetFiles();
        var h = Build(PrivilegeLevel.StandardUser, files, options =>
        {
            if (IsPowerShell(options))
                files.ExistingFiles.Add(files.WinGetAlias);
            return Ok();
        });
        var reports = new List<OperationProgress>();

        var result = await h.Bootstrap.ProvisionAsync(new ListProgress(reports));

        Assert.True(result.IsSuccess);
        Assert.NotEmpty(reports);
        Assert.All(reports, r => Assert.Equal("winget.bootstrap", r.Stage));
    }

    private sealed class ListProgress(List<OperationProgress> sink) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => sink.Add(value);
    }
}
