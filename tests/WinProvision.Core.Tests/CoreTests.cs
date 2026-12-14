using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class ProcessRunnerTests
{
    [Fact]
    public async Task RunAsync_CapturesStandardOutputAndExitCode()
    {
        var runner = new ProcessRunner();
        var result = await runner.RunAsync(new ProcessRunOptions(
            "cmd.exe",
            ["/c", "echo hello-winprovision"]));

        Assert.Equal(0, result.ExitCode);
        Assert.False(result.TimedOut);
        Assert.Contains("hello-winprovision", result.StandardOutput, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RunAsync_WhenTimeoutExpires_MarksTimedOut()
    {
        var runner = new ProcessRunner();
        var result = await runner.RunAsync(new ProcessRunOptions(
            "powershell.exe",
            ["-NoProfile", "-Command", "Start-Sleep -Seconds 5"],
            Timeout: TimeSpan.FromMilliseconds(250)));

        Assert.True(result.TimedOut);
    }
}

public sealed class ContractsAndEnvironmentTests
{
    [Fact]
    public void OperationResult_OkAndFail_SetExpectedFlags()
    {
        var ok = OperationResult.Ok("done");
        var reboot = OperationResult.RebootRequired("restart");
        var fail = OperationResult.Fail(OperationErrorCode.PackageNotFound, "missing", 404);

        Assert.True(ok.IsSuccess);
        Assert.True(reboot.IsSuccess);
        Assert.False(fail.IsSuccess);
        Assert.Equal(OperationErrorCode.PackageNotFound, fail.ErrorCode);
        Assert.Equal(404, fail.NativeExitCode);
    }

    [Fact]
    public void ExecutionEnvironment_ReturnsArchitectureAndPhase()
    {
        var env = new ExecutionEnvironment();
        var info = env.GetCurrent();

        Assert.False(string.IsNullOrWhiteSpace(info.Architecture));
    }
}
