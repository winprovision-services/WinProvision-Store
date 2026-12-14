using WinProvision.Contracts.Operations;
using WinProvision.Core.WindowsApi;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class WindowsApiTests
{
    [Fact]
    public async Task RestartManagerReportsCurrentProcessWhenFileIsHeldOpen()
    {
        var path = Path.Combine(Path.GetTempPath(), $"wp-rm-{Guid.NewGuid():N}.tmp");
        await File.WriteAllTextAsync(path, "lock");

        try
        {
            using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);

            var result = await new RestartManagerLockDetector().DetectAsync([path]);

            Assert.True(result.IsSuccess, result.Message);
            Assert.NotNull(result.Value);
            Assert.Contains(result.Value!, p => p.ProcessId == Environment.ProcessId && p.ApplicationName.Length > 0);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task RestartManagerReturnsEmptyForMissingFiles()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"wp-missing-{Guid.NewGuid():N}.tmp");

        var result = await new RestartManagerLockDetector().DetectAsync([missing]);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task RestartManagerReturnsEmptyForNoFiles()
    {
        var result = await new RestartManagerLockDetector().DetectAsync([]);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task ConnectivityProbeMatchesSystemState()
    {
        var probe = new WindowsConnectivityProbe();

        var result = await probe.EnsureOnlineAsync();

        if (probe.IsOnline())
        {
            Assert.True(result.IsSuccess);
        }
        else
        {
            Assert.Equal(OperationStatus.Failed, result.Status);
            Assert.Equal(OperationErrorCode.NetworkUnavailable, result.ErrorCode);
        }
    }
}
