using WinProvision.Contracts.Packages;
using WinProvision.Providers.Chocolatey.Installer;
using WinProvision.Providers.WinGet.Installer;
using Xunit;

namespace WinProvision.Providers.Tests;

public sealed class WinGetUninstallLadderTests
{
    [Theory]
    [InlineData(unchecked((int)0x8A150030), true)]
    [InlineData(unchecked((int)0x8A150019), true)]
    [InlineData(unchecked((int)0x80073D28), true)]
    [InlineData(unchecked((int)0x8A150014), false)]
    [InlineData(0, false)]
    public void PermissionFailureCodesMatchUniGetUi(int code, bool expected) =>
        Assert.Equal(expected, WinGetInstaller.IsPermissionFailure(code));

    [Fact]
    public void DropSourceAndScopeRemovesBothPairsOnly()
    {
        var args = WinGetInstaller.BuildArguments(
            WinGetInstallAction.Uninstall, new PackageIdentity("winget", "Foo.Bar", "winget"), PackageScope.Machine);
        var relaxed = WinGetInstaller.DropSourceAndScope(args);

        Assert.DoesNotContain("--source", relaxed);
        Assert.DoesNotContain("--scope", relaxed);
        Assert.Contains("Foo.Bar", relaxed);
        Assert.Contains("--exact", relaxed);
    }

    [Fact]
    public void UninstallAcceptsSourceAgreements() =>
        Assert.Contains("--accept-source-agreements",
            WinGetInstaller.BuildArguments(WinGetInstallAction.Uninstall, new PackageIdentity("winget", "Foo.Bar")));
}

public sealed class ChocolateyUninstallOutcomeTests
{
    [Theory]
    [InlineData(1605)]
    [InlineData(1614)]
    public void MsiAlreadyRemovedCodesAreSuccessOnUninstall(int code) =>
        Assert.True(ChocolateyInstaller.MapOutcome(
            ChocolateyInstallAction.Uninstall, code, "x").IsSuccess);

    [Fact]
    public void MsiCodesStillFailOnInstall() =>
        Assert.False(ChocolateyInstaller.MapOutcome(
            ChocolateyInstallAction.Install, 1605, "x").IsSuccess);
}
