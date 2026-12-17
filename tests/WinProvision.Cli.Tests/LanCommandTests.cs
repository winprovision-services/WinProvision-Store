using System.Net;
using WinProvision.Cli.Output;
using WinProvision.Cli.Parsing;
using WinProvision.Cli.Runtime;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Elevation;
using WinProvision.Core.Tools;
using WinProvision.Orchestration;
using WinProvision.Platform.LanDistribution;
using Xunit;

namespace WinProvision.Cli.Tests;

/// <summary>BLOCO-27: sintaxe de <c>winprovision lan</c> e comportamento do runner sobre um serviço LAN falso.</summary>
public sealed class LanCommandTests
{
    [Fact]
    public void ParsesPeersWithJson()
    {
        var cli = CliParser.Parse(["lan", "peers", "--json"]);

        Assert.Equal("lan", cli.Verb);
        Assert.Equal("peers", cli.Subcommand);
        Assert.True(cli.Has("json"));
    }

    [Fact]
    public void ParsesSendWithTargetAndPin()
    {
        var cli = CliParser.Parse(["lan", "send", @"C:\cache\pkg.exe", "--to", "PC-LAB", "--pin", "1234"]);

        Assert.Equal("send", cli.Subcommand);
        Assert.Equal(@"C:\cache\pkg.exe", cli.Positional(0));
        Assert.Equal("PC-LAB", cli.Value("to"));
        Assert.Equal("1234", cli.Value("pin"));
    }

    [Fact]
    public void ParsesServeWithDirectoryPortAndPin()
    {
        var cli = CliParser.Parse(["lan", "serve", "--dir=C:\\share", "--port", "53318", "--pin", "abcd"]);

        Assert.Equal("serve", cli.Subcommand);
        Assert.Equal("C:\\share", cli.Value("dir"));
        Assert.Equal("53318", cli.Value("port"));
    }

    [Fact]
    public void ParsesPullWithSha256AndSource()
    {
        var sha = new string('c', 64);
        var cli = CliParser.Parse(["lan", "pull", sha, "--from", "192.168.0.20", "--out", "D:\\dl"]);

        Assert.Equal("pull", cli.Subcommand);
        Assert.Equal(sha, cli.Positional(0));
        Assert.Equal("192.168.0.20", cli.Value("from"));
        Assert.Equal("D:\\dl", cli.Value("out"));
    }

    [Fact]
    public void SendWithoutToIsUsageError()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["lan", "send", "pkg.exe"]));
    }

    [Fact]
    public void PullWithoutFromIsUsageError()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["lan", "pull", "pkg.exe"]));
    }

    [Fact]
    public void ServeRejectsOutOfRangePort()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["lan", "serve", "--port", "70000"]));
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["lan", "serve", "--port", "0"]));
    }

    [Fact]
    public void RejectsOptionsOutsideTheirAction()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["lan", "serve", "--to", "PC"]));
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["lan", "send", "pkg.exe", "--to", "PC", "--dir", "x"]));
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["lan", "peers", "--pin", "1234"]));
    }

    [Fact]
    public void RejectsShortPinAndUnknownAction()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["lan", "send", "pkg.exe", "--to", "PC", "--pin", "12"]));
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["lan", "sync"]));
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["lan"]));
    }

    [Fact]
    public async Task PeersJsonListsDiscoveredPeers()
    {
        var lan = new FakeLan { Peers = [new LanPeer(LanNodeIdentity.Create("PC-Lab", "Notebook").ToInfo(53317, download: true), IPAddress.Parse("192.168.0.20"), DateTimeOffset.UtcNow)] };
        var harness = Build(lan);

        var code = await harness.Runner.RunAsync(["lan", "peers", "--json"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Contains("\"command\":\"lan peers\"", harness.Output.ToString());
        Assert.Contains("\"name\":\"PC-Lab\"", harness.Output.ToString());
        Assert.Contains("\"status\":\"seed\"", harness.Output.ToString());
    }

    [Fact]
    public async Task PullDelegatesTargetAndNameAndReportsFile()
    {
        var lan = new FakeLan();
        var harness = Build(lan);

        var code = await harness.Runner.RunAsync(["lan", "pull", "instalador.exe", "--from", "PC-Lab", "--json"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("PC-Lab", lan.PulledTarget);
        Assert.Equal("instalador.exe", lan.PulledName);
        Assert.Contains("\"id\":\"C:\\\\dl\\\\pkg.bin\"", harness.Output.ToString());
    }

    [Fact]
    public async Task SendDirectorySendsTopLevelFilesOnly()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"wp-lan-send-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(folder, "subpasta"));
        try
        {
            File.WriteAllText(Path.Combine(folder, "a.exe"), "a");
            File.WriteAllText(Path.Combine(folder, "b.msi"), "b");
            File.WriteAllText(Path.Combine(folder, "subpasta", "ignorado.txt"), "x");
            var lan = new FakeLan();
            var harness = Build(lan);

            var code = await harness.Runner.RunAsync(["lan", "send", folder, "--to", "PC-Lab"]);

            Assert.Equal(ExitCodes.Success, code);
            Assert.Equal(2, lan.SentFiles.Count);
            Assert.Equal(["a.exe", "b.msi"], lan.SentFiles.Select(p => Path.GetFileName(p) ?? string.Empty).ToArray());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task ServiceFailureMapsToFailureExitWithStableCode()
    {
        var source = Path.GetTempFileName();
        try
        {
            var lan = new FakeLan
            {
                SendResult = OperationResults.Fail<LanSendResult>(OperationErrorCode.NetworkUnavailable, "peer LAN inacessível."),
            };
            var harness = Build(lan);

            var code = await harness.Runner.RunAsync(["lan", "send", source, "--to", "PC-Lab", "--json"]);

            Assert.Equal(ExitCodes.Failure, code);
            Assert.Contains("\"errorCode\":\"NetworkUnavailable\"", harness.Output.ToString());
        }
        finally
        {
            File.Delete(source);
        }
    }

    [Fact]
    public async Task MissingLanServiceReportsUnavailable()
    {
        var harness = Build(lan: null);

        var code = await harness.Runner.RunAsync(["lan", "peers"]);

        Assert.Equal(ExitCodes.Failure, code);
    }

    private static Harness Build(ILanDistributionService? lan)
    {
        var registry = new ProviderRegistry();
        var toolsRoot = Path.Combine(Path.GetTempPath(), $"wp-tools-missing-{Guid.NewGuid():N}");
        var services = new CliServices(
            registry,
            new MultiProviderOrchestrator(registry),
            new StubEngines(),
            Provisioning: null,
            Environment: new ExecutionEnvironment(),
            ToolsRoot: toolsRoot,
            Tools: new ToolRegistry(toolsRoot, "win-x64"),
            LogDirectory: null,
            ExecutablePath: "winprovision.exe",
            Lan: lan);

        var output = new StringWriter();
        var error = new StringWriter();
        return new Harness(new CliRunner(services, output, error), output, error);
    }

    private sealed record Harness(CliRunner Runner, StringWriter Output, StringWriter Error);

    private sealed class StubEngines : ICliEngines
    {
        public Task<OperationResult<bool>> CheckHealthAsync(string providerId, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(true));

        public Task<OperationResult> ProvisionAsync(string providerId, IProgress<OperationProgress>? progress, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult.Ok());
    }

    /// <summary>Serviço LAN falso: registra os argumentos recebidos e devolve resultados pré-definidos.</summary>
    private sealed class FakeLan : ILanDistributionService
    {
        public IReadOnlyList<LanPeer> Peers { get; init; } = [];

        public OperationResult<LanSendResult>? SendResult { get; init; }

        public List<string> SentFiles { get; } = [];

        public string? PulledTarget { get; private set; }

        public string? PulledName { get; private set; }

        public Task<OperationResult<IReadOnlyList<LanPeer>>> DiscoverAsync(CancellationToken ct) =>
            Task.FromResult(OperationResults.Ok(Peers));

        public Task<OperationResult<LanSendResult>> SendAsync(string target, IReadOnlyList<string> filePaths, string? pin, IProgress<OperationProgress>? progress, CancellationToken ct)
        {
            SentFiles.AddRange(filePaths);
            return Task.FromResult(SendResult ?? OperationResults.Ok(new LanSendResult("sessao-teste", filePaths.Count), "enviado."));
        }

        public Task<OperationResult<string>> PullAsync(string target, string fileNameOrSha256, string? outDirectory, string? pin, IProgress<OperationProgress>? progress, CancellationToken ct)
        {
            PulledTarget = target;
            PulledName = fileNameOrSha256;
            return Task.FromResult(OperationResults.Ok(@"C:\dl\pkg.bin", "download verificado por SHA-256."));
        }

        public Task<OperationResult<int>> ServeAsync(LanServeRequest request, Action<string> status, CancellationToken ct) =>
            Task.FromResult(OperationResults.Ok(53317, "servidor LAN encerrado."));
    }
}
