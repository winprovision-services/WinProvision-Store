using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;
using WinProvision.Core.Tools;
using WinProvision.Providers.WinGet.Interop;
using Xunit;

namespace WinProvision.Providers.Tests;

public sealed class WinGetInteropTests
{
    private static readonly string[] ExpectedSourceListArguments = ["source", "list", "--disable-interactivity"];

    private static string ToolsRoot => Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tools"));

    [Fact]
    public void ReturnCodeTableIsCompleteAndUsesOfficialNames()
    {
        Assert.Equal(202, WinGetReturnCodes.KnownCount);
        Assert.Equal("APPINSTALLER_CLI_ERROR_INTERNAL_ERROR", WinGetReturnCodes.Describe(-1978335231));
        Assert.Equal("APPINSTALLER_CLI_ERROR_NO_APPLICATIONS_FOUND", WinGetReturnCodes.Describe(unchecked((int)0x8A150014)));
        Assert.Equal("APPINSTALLER_CLI_ERROR_NO_MANIFEST_FOUND", WinGetReturnCodes.Describe(unchecked((int)0x8A150017)));
        Assert.Null(WinGetReturnCodes.Describe(12345));
    }

    [Fact]
    public void WinGetHResultValuesMatchOfficialTable()
    {
        Assert.Equal("APPINSTALLER_CLI_ERROR_NO_MANIFEST_FOUND", WinGetReturnCodes.Describe(unchecked((int)(uint)WinGetHResult.NoManifestFound)));
        Assert.Equal("APPINSTALLER_CLI_ERROR_NO_APPLICATIONS_FOUND", WinGetReturnCodes.Describe(unchecked((int)(uint)WinGetHResult.NoApplicationsFound)));
    }

    [Fact]
    public async Task ResolveWinGetExecutableReturnsNullWhenAliasMissing()
    {
        var client = new WinGetClient(new FakeProcessRunner(_ => new ProcessRunResult(0, "", "", false)), new FakeToolLocator(), new FakeWinGetFiles());

        Assert.Null(client.ResolveWinGetExecutable());
        var run = await client.ListSourcesAsync();
        Assert.Equal(OperationErrorCode.ProviderUnavailable, run.ErrorCode);
    }

    [Fact]
    public async Task ListSourcesPassesNonInteractiveArgumentsAndReturnsExitCode()
    {
        var runner = new FakeProcessRunner(_ => new ProcessRunResult(0, "Name Arg", "", false));
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var client = new WinGetClient(runner, new FakeToolLocator(), files);

        var run = await client.ListSourcesAsync();

        Assert.True(run.IsSuccess);
        Assert.True(run.Value!.Succeeded);
        Assert.Equal(files.WinGetAlias, runner.Calls[0].FileName);
        Assert.Equal(ExpectedSourceListArguments, runner.Calls[0].Arguments.ToArray());
    }

    [Fact]
    public async Task RunWinGetLaunchFailureMapsToProcessLaunchFailed()
    {
        var runner = new FakeProcessRunner(_ => throw new InvalidOperationException("boom"));
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var client = new WinGetClient(runner, new FakeToolLocator(), files);

        var run = await client.RunWinGetAsync(["--version"]);

        Assert.Equal(OperationErrorCode.ProcessLaunchFailed, run.ErrorCode);
    }

    [Fact]
    public async Task ResolvePingetWhenBinaryMissingIsUnavailable()
    {
        // O cliente não pode inventar um caminho: manifesto declara o binário, mas o arquivo não existe.
        var root = Path.Combine(Path.GetTempPath(), "winprovision-pinget-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "pinget", "win-x64"));
        try
        {
            File.WriteAllText(Path.Combine(root, "pinget", "tool.json"),
                """{ "name": "pinget", "binaries": { "win-x64": "win-x64/pinget.exe" }, "sha256": { "win-x64": "0000000000000000000000000000000000000000000000000000000000000000" } }""");
            var registry = new ToolRegistry(root, "win-x64");
            var client = new WinGetClient(new FakeProcessRunner(_ => new ProcessRunResult(0, "", "", false)), registry, new FakeWinGetFiles());

            var pinget = await client.ResolvePingetAsync();

            Assert.False(pinget.IsSuccess);
            Assert.Equal(OperationErrorCode.ProviderUnavailable, pinget.ErrorCode);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ResolveWinRtActivatorVerifiesProvisionedDllHash()
    {
        var registry = new ToolRegistry(ToolsRoot, "win-x64");
        var client = new WinGetClient(new FakeProcessRunner(_ => new ProcessRunResult(0, "", "", false)), registry, new FakeWinGetFiles());

        var activator = await client.ResolveWinRtActivatorAsync();

        Assert.True(activator.IsSuccess, activator.Message);
        Assert.Equal("winget-interop", activator.Value!.Name);
    }
}
