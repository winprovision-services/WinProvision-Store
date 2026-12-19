using WinProvision.Contracts.Extensions;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;
using WinProvision.Extensions.Drivers;
using WinProvision.Extensions.GitRepositories.Services;
using WinProvision.Extensions.WindowsUpdate;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class ExtensionsTests
{
    private sealed class Runner(string output) : IProcessRunner
    {
        public ProcessRunOptions? Last { get; private set; }

        public Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default)
        {
            Last = options;
            return Task.FromResult(new ProcessRunResult(0, output, "", false));
        }

        public string Script => System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(Last!.Arguments[^1]));
    }

    private sealed class Elevation(bool allow) : IElevationService
    {
        public Task<OperationResult<ElevatedCommand>> PrepareAsync(
            string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default) =>
            Task.FromResult(allow
                ? OperationResults.Ok(new ElevatedCommand("elevator", [fileName, .. arguments]))
                : OperationResults.Fail<ElevatedCommand>(OperationErrorCode.ElevationRequired, "negado"));
    }

    [Fact]
    public async Task ScanReadsUpdatesAndSeparatesSoftwareFromDrivers()
    {
        var runner = new Runner("""
            WINPROVISION-WUA:{"updates":[{"id":"a","title":"Cumulativa","kb":"KB1","size":10,"optional":true}],"rebootRequired":true}
            """);

        var result = await new SystemUpdatesExtension(runner, new Elevation(false)).ScanAsync();

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.RebootPending);
        Assert.True(Assert.Single(result.Value.Updates).Optional);
        Assert.Contains("Type='Software'", runner.Script.Replace("''", "'"));

        await new DriverUpdatesExtension(runner, new Elevation(false)).ScanAsync();
        Assert.Contains("Type='Driver'", runner.Script.Replace("''", "'"));
    }

    [Fact]
    public async Task InstallNeedsElevationAndRejectsAnythingThatIsNotAnUpdateId()
    {
        var runner = new Runner("");
        var denied = await new SystemUpdatesExtension(runner, new Elevation(false)).InstallAsync([Guid.NewGuid().ToString()]);

        Assert.Equal(OperationErrorCode.ElevationRequired, denied.ErrorCode);
        Assert.Null(runner.Last);
        await Assert.ThrowsAsync<FormatException>(() =>
            new SystemUpdatesExtension(runner, new Elevation(true)).InstallAsync(["'; Remove-Item C:\\ #"]));
    }

    [Fact]
    public async Task WindowsUpdateErrorsBecomeTypedResults()
    {
        var runner = new Runner("""WINPROVISION-WUA:{"error":"x","hResult":-2145107924}""");

        var result = await new DriverUpdatesExtension(runner, new Elevation(false)).ScanAsync();

        Assert.Equal(OperationErrorCode.NetworkUnavailable, result.ErrorCode);
    }

    [Fact]
    public async Task GitListIgnoresFoldersWithoutClones()
    {
        var root = Directory.CreateTempSubdirectory("wp-git-");
        try
        {
            var git = new GitWorkspaceService(Path.Combine(root.FullName, "list.json"));

            Assert.Equal(0, await git.AddFolderAsync(Path.Combine(root.FullName, "nada")));
            Assert.Empty(git.LoadRepositories());
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
