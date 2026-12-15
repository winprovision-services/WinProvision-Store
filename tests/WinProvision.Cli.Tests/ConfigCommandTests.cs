using WinProvision.Cli.Output;
using WinProvision.Cli.Parsing;
using WinProvision.Cli.Runtime;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Core.Tools;
using WinProvision.Orchestration;
using WinProvision.Platform.Settings;
using Xunit;

namespace WinProvision.Cli.Tests;

public sealed class ConfigCommandTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-config-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData("config")]
    [InlineData("config frobnicate")]
    [InlineData("config get")]
    [InlineData("config set packages.defaultSource")]
    [InlineData("config list extra")]
    [InlineData("config export")]
    public void ParserRejectsMalformedConfigCommands(string commandLine)
    {
        var args = commandLine.Split(' ');

        Assert.Throws<CliUsageException>(() => CliParser.Parse(args));
    }

    [Fact]
    public void ParserAcceptsEverySubcommandShape()
    {
        var get = CliParser.Parse(["config", "get", "logs.maxMegabytes", "--json"]);
        var set = CliParser.Parse(["config", "set", "packages.defaultScope", "user"]);
        var reset = CliParser.Parse(["config", "reset"]);

        Assert.Equal("config", get.Verb);
        Assert.Equal("get", get.Subcommand);
        Assert.Equal("logs.maxMegabytes", get.Positional(0));
        Assert.True(get.Has("json"));
        Assert.Equal("user", set.Positional(1));
        Assert.Equal("reset", reset.Subcommand);
    }

    [Fact]
    public async Task SetThenGetRoundTripsThroughTheFile()
    {
        var harness = Build();

        var set = await harness.Runner.RunAsync(["config", "set", "autoUpdate.intervalHours", "12"]);
        var get = await harness.Runner.RunAsync(["config", "get", "autoUpdate.intervalHours", "--json"]);

        Assert.Equal(ExitCodes.Success, set);
        Assert.Equal(ExitCodes.Success, get);
        Assert.Contains("\"id\":\"autoUpdate.intervalHours\"", harness.Output.ToString());
        Assert.Contains("\"name\":\"12\"", harness.Output.ToString());
        Assert.Equal(12, (await harness.Store.LoadAsync()).Value!.AutoUpdate.IntervalHours);
    }

    [Fact]
    public async Task InvalidValueIsUsageErrorAndLeavesFileUntouched()
    {
        var harness = Build();
        await harness.Runner.RunAsync(["config", "set", "logs.backupCount", "2"]);
        var before = await File.ReadAllBytesAsync(harness.File);

        var code = await harness.Runner.RunAsync(["config", "set", "logs.backupCount", "99"]);

        Assert.Equal(ExitCodes.Usage, code);
        Assert.Equal(before, await File.ReadAllBytesAsync(harness.File));
    }

    [Fact]
    public async Task UnknownKeyIsUsageError()
    {
        var harness = Build();

        var code = await harness.Runner.RunAsync(["config", "get", "chave.inexistente"]);

        Assert.Equal(ExitCodes.Usage, code);
        Assert.Contains("chave de configuração desconhecida", harness.Error.ToString());
    }

    [Fact]
    public async Task ListShowsEveryCatalogKeyWithDefaults()
    {
        var harness = Build();

        var code = await harness.Runner.RunAsync(["config", "list", "--json"]);

        Assert.Equal(ExitCodes.Success, code);
        var output = harness.Output.ToString();
        foreach (var definition in SettingCatalog.All)
            Assert.Contains($"\"id\":\"{definition.Key}\"", output);
    }

    [Fact]
    public async Task ResetRestoresDefaults()
    {
        var harness = Build();
        await harness.Runner.RunAsync(["config", "set", "notifications.enabled", "false"]);

        var code = await harness.Runner.RunAsync(["config", "reset"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.True((await harness.Store.LoadAsync()).Value!.Notifications.Enabled);
    }

    [Fact]
    public async Task ExportAndImportMoveSettingsBetweenFiles()
    {
        var harness = Build();
        await harness.Runner.RunAsync(["config", "set", "packages.defaultSource", "choco"]);
        var exported = Path.Combine(_root, "export", "settings.json");

        var export = await harness.Runner.RunAsync(["config", "export", exported]);
        await harness.Runner.RunAsync(["config", "reset"]);
        var import = await harness.Runner.RunAsync(["config", "import", exported]);

        Assert.Equal(ExitCodes.Success, export);
        Assert.Equal(ExitCodes.Success, import);
        Assert.Equal("choco", (await harness.Store.LoadAsync()).Value!.Packages.DefaultSource);
    }

    [Fact]
    public async Task ConfigWithoutStoreFailsCleanly()
    {
        var harness = Build(useStore: false);

        var code = await harness.Runner.RunAsync(["config", "list"]);

        Assert.Equal(ExitCodes.Failure, code);
        Assert.Contains("indisponível", harness.Error.ToString());
    }

    private Harness Build(bool useStore = true, JsonSettingsStore? store = null)
    {
        Directory.CreateDirectory(_root);
        var file = Path.Combine(_root, "settings.json");
        var settings = store ?? new JsonSettingsStore(file);

        var registry = new ProviderRegistry();
        var toolsRoot = Path.Combine(_root, "tools-missing");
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
            Settings: useStore ? settings : null);

        var output = new StringWriter();
        var error = new StringWriter();
        return new Harness(new CliRunner(services, output, error), output, error, settings, file);
    }

    private sealed record Harness(CliRunner Runner, StringWriter Output, StringWriter Error, JsonSettingsStore Store, string File);

    private sealed class NullEngines : ICliEngines
    {
        public Task<OperationResult<bool>> CheckHealthAsync(string providerId, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(false));

        public Task<OperationResult> ProvisionAsync(string providerId, IProgress<OperationProgress>? progress, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult.Fail(OperationErrorCode.NotSupported, "não usado neste teste."));
    }
}
