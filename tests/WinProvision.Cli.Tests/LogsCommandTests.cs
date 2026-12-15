using System.IO.Compression;
using WinProvision.Cli.Output;
using WinProvision.Cli.Parsing;
using WinProvision.Cli.Runtime;
using WinProvision.Contracts.Diagnostics;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Core.Tools;
using WinProvision.Orchestration;
using WinProvision.Platform.Logs;
using Xunit;

namespace WinProvision.Cli.Tests;

public sealed class LogsCommandTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-logs-cli-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData("logs")]
    [InlineData("logs frobnicate")]
    [InlineData("logs list extra")]
    [InlineData("logs tail --source choco")]
    [InlineData("logs tail --source all")]
    [InlineData("logs tail --level verbose")]
    [InlineData("logs tail --lines 0")]
    [InlineData("logs tail --lines 1001")]
    [InlineData("logs export")]
    [InlineData("logs export a.zip --source interactive")]
    [InlineData("logs export a.zip --lines 5")]
    [InlineData("search foo --level error")]
    public void ParserRejectsMalformedLogsCommands(string commandLine)
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(commandLine.Split(' ')));
    }

    [Fact]
    public void ParserAcceptsEveryLogsShapeAndKeepsSourceNamesForLogs()
    {
        var tail = CliParser.Parse(["logs", "tail", "--source", "first-logon", "--level", "warning", "--lines", "20", "--json"]);
        var list = CliParser.Parse(["logs", "list"]);
        var clear = CliParser.Parse(["logs", "clear", "--source", "scheduler"]);
        var export = CliParser.Parse(["logs", "export", "C:\\temp\\support.zip"]);

        Assert.Equal("tail", tail.Subcommand);
        Assert.Equal("first-logon", tail.Value("source"));
        Assert.Equal("warning", tail.Value("level"));
        Assert.Equal("20", tail.Value("lines"));
        Assert.True(tail.Has("json"));
        Assert.Equal("list", list.Subcommand);
        Assert.Equal("scheduler", clear.Value("source"));
        Assert.Equal("C:\\temp\\support.zip", export.Positional(0));
    }

    [Fact]
    public async Task TailWithJsonReturnsSanitizedEntriesInOrder()
    {
        var logDir = Path.Combine(_root, "Logs");
        Directory.CreateDirectory(logDir);
        File.WriteAllText(Path.Combine(logDir, "interactive.log"),
            "2026-12-15T10:00:01.0000000Z [Info] [app] inicio" + Environment.NewLine +
            "2026-12-15T10:00:02.0000000Z [Error] [gist] password=hunter2 falhou" + Environment.NewLine);

        var harness = Build(logDir);
        var code = await harness.Runner.RunAsync(["logs", "tail", "--source", "interactive", "--json"]);

        Assert.Equal(ExitCodes.Success, code);
        var output = harness.Output.ToString();
        Assert.Contains("\"command\":\"logs tail\"", output);
        Assert.Contains("inicio", output);
        Assert.Contains("password=***", output);
        Assert.DoesNotContain("hunter2", output);
    }

    [Fact]
    public async Task TailLevelFilterExcludesLowerSeverities()
    {
        var logDir = Path.Combine(_root, "Logs");
        Directory.CreateDirectory(logDir);
        File.WriteAllText(Path.Combine(logDir, "interactive.log"),
            "2026-12-15T10:00:01.0000000Z [Info] [app] ruido" + Environment.NewLine +
            "2026-12-15T10:00:02.0000000Z [Error] [app] problema" + Environment.NewLine);

        var harness = Build(logDir);
        await harness.Runner.RunAsync(["logs", "tail", "--source", "interactive", "--level", "error", "--json"]);

        var output = harness.Output.ToString();
        Assert.Contains("problema", output);
        Assert.DoesNotContain("ruido", output);
    }

    [Fact]
    public async Task ListWithoutLogFolderShowsEverySourceAsAbsent()
    {
        var harness = Build(Path.Combine(_root, "Logs-missing"));

        var code = await harness.Runner.RunAsync(["logs", "list", "--json"]);

        Assert.Equal(ExitCodes.Success, code);
        var output = harness.Output.ToString();
        foreach (var source in LogSources.Known)
            Assert.Contains(source, output);
        Assert.Contains("absent", output);
    }

    [Fact]
    public async Task ExportWritesZipWithDoctorReportAndLogs()
    {
        var logDir = Path.Combine(_root, "Logs");
        Directory.CreateDirectory(logDir);
        File.WriteAllText(Path.Combine(logDir, "setup-complete.log"),
            "2026-12-15T10:00:01.0000000Z [Info] [engine] ok" + Environment.NewLine);

        var harness = Build(logDir);
        var zipPath = Path.Combine(_root, "export", "support.zip");

        var code = await harness.Runner.RunAsync(["logs", "export", zipPath]);

        Assert.Equal(ExitCodes.Success, code);
        using var zip = ZipFile.OpenRead(zipPath);
        var names = zip.Entries.Select(entry => entry.FullName).ToHashSet();
        Assert.Contains("doctor.json", names);
        Assert.Contains("logs/setup-complete.log", names);
        Assert.Contains("tools/manifest.txt", names);
    }

    [Fact]
    public async Task LogsWithoutServiceFailsCleanly()
    {
        var harness = Build(Path.Combine(_root, "Logs"), withLogs: false);

        var code = await harness.Runner.RunAsync(["logs", "list"]);

        Assert.Equal(ExitCodes.Failure, code);
        Assert.Contains("indisponível", harness.Error.ToString());
    }

    private Harness Build(string logDir, bool withLogs = true)
    {
        Directory.CreateDirectory(_root);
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
            LogDirectory: logDir,
            ExecutablePath: "winprovision.exe",
            Settings: null,
            Logs: withLogs ? new LogReaderService(logDir) : null,
            Diagnostics: withLogs ? new DiagnosticsBundleExporter(logDir, toolsRoot) : null);

        var output = new StringWriter();
        var error = new StringWriter();
        return new Harness(new CliRunner(services, output, error), output, error);
    }

    private sealed record Harness(CliRunner Runner, StringWriter Output, StringWriter Error);

    private sealed class NullEngines : ICliEngines
    {
        public Task<OperationResult<bool>> CheckHealthAsync(string providerId, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(false));

        public Task<OperationResult> ProvisionAsync(string providerId, IProgress<OperationProgress>? progress, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult.Fail(OperationErrorCode.NotSupported, "não usado neste teste."));
    }
}
