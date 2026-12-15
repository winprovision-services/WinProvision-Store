using WinProvision.Cli.Output;
using WinProvision.Cli.Parsing;
using WinProvision.Cli.Runtime;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Providers;
using WinProvision.Contracts.Updates;
using WinProvision.Core.Elevation;
using WinProvision.Core.Tools;
using WinProvision.Orchestration;
using Xunit;

namespace WinProvision.Cli.Tests;

public sealed class SelfUpdateCommandTests
{
    [Theory]
    [InlineData("self-update extra")]
    [InlineData("self-update --check --apply")]
    public void ParserRejectsMalformedSelfUpdate(string commandLine)
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(commandLine.Split(' ')));
    }

    [Fact]
    public void ParserAcceptsCheckApplyAndJson()
    {
        var check = CliParser.Parse(["self-update"]);
        var apply = CliParser.Parse(["self-update", "--apply", "--json"]);

        Assert.Equal("self-update", check.Verb);
        Assert.True(apply.Has("apply"));
        Assert.True(apply.Has("json"));
    }

    [Fact]
    public async Task CheckReportsAvailableVersionWithoutApplying()
    {
        var updater = new FakeSelfUpdater(new AppUpdateCheck("1.0.0", "2.0.0", true, null));
        var harness = Build(updater);

        var code = await harness.Runner.RunAsync(["self-update", "--check"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal(0, updater.ApplyCalls);
        Assert.Contains("2.0.0", harness.Output.ToString());
    }

    [Fact]
    public async Task ApplyDelegatesToUpdaterAndReportsFailureCode()
    {
        var updater = new FakeSelfUpdater(new AppUpdateCheck("1.0.0", "2.0.0", true, null))
        {
            ApplyResult = OperationResult.Fail(OperationErrorCode.InstallerLocked, "instalador ocupado."),
        };
        var harness = Build(updater);

        var code = await harness.Runner.RunAsync(["self-update", "--apply"]);

        Assert.Equal(1, updater.ApplyCalls);
        Assert.NotEqual(ExitCodes.Success, code);
    }

    [Fact]
    public async Task MissingUpdaterIsReportedAsUnavailable()
    {
        var harness = Build(updater: null);

        var code = await harness.Runner.RunAsync(["self-update"]);

        Assert.Equal(ExitCodes.Failure, code);
        Assert.Contains("indisponível", harness.Output.ToString() + harness.Error.ToString());
    }

    private static Harness Build(IAppSelfUpdater? updater)
    {
        var registry = new ProviderRegistry();
        var toolsRoot = Path.Combine(Path.GetTempPath(), "wp-selfupdate-tools-missing");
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
            SelfUpdate: updater);

        var output = new StringWriter();
        var error = new StringWriter();
        return new Harness(new CliRunner(services, output, error), output, error);
    }

    private sealed record Harness(CliRunner Runner, StringWriter Output, StringWriter Error);

    private sealed class FakeSelfUpdater(AppUpdateCheck check) : IAppSelfUpdater
    {
        public int ApplyCalls { get; private set; }

        public OperationResult ApplyResult { get; init; } = OperationResult.Ok();

        public Task<OperationResult<AppUpdateCheck>> CheckAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(check));

        public Task<OperationResult> ApplyAsync(CancellationToken cancellationToken = default)
        {
            ApplyCalls++;
            return Task.FromResult(ApplyResult);
        }
    }

    private sealed class NullEngines : ICliEngines
    {
        public Task<OperationResult<bool>> CheckHealthAsync(string providerId, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(false));

        public Task<OperationResult> ProvisionAsync(string providerId, IProgress<OperationProgress>? progress, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult.Fail(OperationErrorCode.NotSupported, "não usado neste teste."));
    }
}
