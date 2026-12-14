using WinProvision.Contracts.Packages;
using WinProvision.Providers.Chocolatey.Catalog;
using WinProvision.Providers.Chocolatey.Installer;
using WinProvision.Providers.WinGet.Installer;
using Xunit;

namespace WinProvision.Providers.Tests;

/// <summary>BLOCO-17: <c>--force</c> reaches only install/upgrade, and Chocolatey source output is parsed from <c>-r</c> lines.</summary>
public sealed class PackageCapabilityArgumentTests
{
    private static readonly PackageIdentity WinGetApp = new("winget", "Some.App");
    private static readonly PackageIdentity ChocoApp = new("chocolatey", "some-app");

    [Fact]
    public void WinGetInstallAddsForceOnlyWhenRequested()
    {
        var without = WinGetInstaller.BuildArguments(WinGetInstallAction.Install, WinGetApp);
        var with = WinGetInstaller.BuildArguments(WinGetInstallAction.Install, WinGetApp, force: true);

        Assert.DoesNotContain("--force", without);
        Assert.Contains("--force", with);
    }

    [Fact]
    public void WinGetUpgradeAddsForceWhenRequested()
    {
        var args = WinGetInstaller.BuildArguments(WinGetInstallAction.Upgrade, WinGetApp, force: true);

        Assert.Contains("--force", args);
    }

    [Fact]
    public void WinGetUninstallNeverAddsForce()
    {
        var args = WinGetInstaller.BuildArguments(WinGetInstallAction.Uninstall, WinGetApp, force: true);

        Assert.DoesNotContain("--force", args);
    }

    [Fact]
    public void ChocolateyInstallAndUpgradeAddForceWhenRequested()
    {
        var install = ChocolateyInstaller.BuildArguments(ChocolateyInstallAction.Install, ChocoApp, force: true);
        var upgrade = ChocolateyInstaller.BuildArguments(ChocolateyInstallAction.Upgrade, ChocoApp, force: true);

        Assert.Contains("--force", install);
        Assert.Contains("--force", upgrade);
    }

    [Fact]
    public void ChocolateyInstallWithoutForceHasNoForceFlag()
    {
        var args = ChocolateyInstaller.BuildArguments(ChocolateyInstallAction.Install, ChocoApp);

        Assert.DoesNotContain("--force", args);
    }

    [Fact]
    public void ChocolateyUninstallNeverAddsForce()
    {
        var args = ChocolateyInstaller.BuildArguments(ChocolateyInstallAction.Uninstall, ChocoApp, force: true);

        Assert.DoesNotContain("--force", args);
    }

    [Fact]
    public void ChocolateySourceListParsesRawPipeLines()
    {
        const string output = "chocolatey|https://community.chocolatey.org/api/v2/|false|0\r\n" +
                              "internal|https://feeds.example.invalid/nuget|true|1\r\n";

        var sources = ChocolateyCatalogParser.ParseSources(output);

        Assert.Equal(2, sources.Count);
        Assert.Equal("chocolatey", sources[0].Name);
        Assert.Equal("https://community.chocolatey.org/api/v2/", sources[0].Url);
        Assert.True(sources[0].IsTrusted);
        Assert.Equal("internal", sources[1].Name);
        Assert.False(sources[1].IsTrusted);
    }

    [Fact]
    public void ChocolateySourceListIgnoresBlankAndMalformedLines()
    {
        var sources = ChocolateyCatalogParser.ParseSources("\n\nnot-a-source-line\n");

        Assert.Empty(sources);
    }
}
