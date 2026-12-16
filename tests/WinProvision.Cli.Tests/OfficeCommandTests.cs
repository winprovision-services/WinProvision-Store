using System.Xml.Linq;
using WinProvision.Cli.Output;
using WinProvision.Cli.Parsing;
using WinProvision.Cli.Runtime;
using WinProvision.Core.Elevation;
using WinProvision.Core.Tools;
using WinProvision.Orchestration;
using Xunit;

namespace WinProvision.Cli.Tests;

/// <summary>BLOCO-85: sintaxe e comportamento de <c>winprovision office</c> sem motor real.</summary>
public sealed class OfficeCommandTests
{
    [Fact]
    public void ParsesInstallWithLists()
    {
        var cli = CliParser.Parse(["office", "install", "--product", "O365ProPlusRetail", "--arch", "32",
            "--lang", "pt-br,en-us", "--exclude=teams,OneDrive", "--remove-msi"]);

        Assert.Equal("office", cli.Verb);
        Assert.Equal("install", cli.Subcommand);
        Assert.Equal("teams,OneDrive", cli.Value("exclude"));
        Assert.True(cli.Has("remove-msi"));
    }

    [Theory]
    [InlineData("office")]
    [InlineData("office repair --product X")]
    [InlineData("office install")]
    [InlineData("office install --product X --out c:\\a")]
    [InlineData("office download --product X")]
    [InlineData("office export-xml --product X")]
    [InlineData("office install --product X --arch 86")]
    [InlineData("office install --product X --exclude Paint")]
    [InlineData("office export-xml --product X --out a.xml --odt-url https://x")]
    public void RejectsInvalidSyntax(string line)
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(line.Split(' ')));
    }

    [Fact]
    public async Task ExportXmlWritesTheFileWithThePresetChannel()
    {
        var folder = Path.Combine(Path.GetTempPath(), "wp-office-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(folder, "configuration.xml");

            var code = await Run(["office", "export-xml", "--product", "ProPlus2024Volume", "--out", path], new StringWriter());

            Assert.Equal(ExitCodes.Success, code);
            var add = XDocument.Load(path).Descendants("Add").Single();
            Assert.Equal("PerpetualVL2024", add.Attribute("Channel")!.Value);
            Assert.Equal("64", add.Attribute("OfficeClientEdition")!.Value);
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task InvalidProductIsAUsageError()
    {
        var code = await Run(["office", "export-xml", "--product", "a b", "--out", "x.xml"], new StringWriter());

        Assert.Equal(ExitCodes.Usage, code);
    }

    [Fact]
    public async Task InstallWithoutOdtSourceIsAUsageError()
    {
        var errors = new StringWriter();

        var code = await Run(["office", "install", "--product", "O365ProPlusRetail", "--odt-url", "https://example.invalid/odt.exe"], errors);

        Assert.Equal(ExitCodes.Usage, code);
        Assert.Contains("--odt-sha256", errors.ToString());
    }

    private static Task<int> Run(string[] args, StringWriter errors)
    {
        var toolsRoot = Path.GetTempPath();
        var registry = new ProviderRegistry();
        var services = new CliServices(
            registry,
            new MultiProviderOrchestrator(registry),
            Engines: null!,
            Provisioning: null,
            Environment: new ExecutionEnvironment(),
            ToolsRoot: toolsRoot,
            Tools: new ToolRegistry(toolsRoot, "win-x64"),
            LogDirectory: null,
            ExecutablePath: "winprovision.exe");

        return new CliRunner(services, new StringWriter(), errors).RunAsync(args);
    }
}
