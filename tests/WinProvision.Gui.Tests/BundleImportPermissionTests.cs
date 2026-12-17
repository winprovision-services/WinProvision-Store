using System.Text.Json.Nodes;
using WinProvision.Gui.Features.Bundles;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class BundleImportPermissionTests
{
    private static JsonObject Options() => JsonNode.Parse("""
        {"CustomParameters_Install":["/x"],"CustomArguments":"/y","PreInstallCommand":"calc","PostUpdateCommand":"notepad",
         "KillBeforeOperation":["app.exe"],"CustomInstallLocation":"C:\\x"}
        """)!.AsObject();

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void PolicyDecidesWhatArgumentsAndCommandsSurvive(bool arguments, bool commands)
    {
        var options = Options();

        var findings = BundleImportFilter.Apply(options, new BundleImportPolicy(arguments, commands));

        Assert.Equal(arguments, options.ContainsKey("CustomParameters_Install"));
        Assert.Equal(arguments, options.ContainsKey("CustomArguments"));
        Assert.Equal(commands, options.ContainsKey("PreInstallCommand"));
        Assert.Equal(commands, options.ContainsKey("PostUpdateCommand"));
        Assert.Equal(arguments, findings.Single(f => f.Label.StartsWith("Argumentos personalizados de instalação")).KeptByPermission);
        Assert.Equal(!commands, findings.Single(f => f.Label == "Comando antes da instalação").Removed);
    }

    [Fact]
    public void KillListAndInstallLocationAreAlwaysRemoved()
    {
        var options = Options();

        BundleImportFilter.Apply(options, new BundleImportPolicy(true, true));

        Assert.False(options.ContainsKey("KillBeforeOperation"));
        Assert.False(options.ContainsKey("CustomInstallLocation"));
    }

    [Fact]
    public void DefaultPolicyRemovesEverything()
    {
        var options = Options();

        BundleImportFilter.Apply(options);

        Assert.Empty(options);
    }
}
