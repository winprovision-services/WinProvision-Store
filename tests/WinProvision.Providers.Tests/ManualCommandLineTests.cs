using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Engine.Base;
using WinProvision.Providers.Chocolatey.Installer;
using Xunit;

namespace WinProvision.Providers.Tests;

public sealed class ManualCommandLineTests
{
    [Fact]
    public void PlainArgumentsStayUnquoted()
    {
        var line = ManualCommandLine.Format("winget", ["install", "--id", "Git.Git", "--exact"]);

        Assert.Equal("winget install --id Git.Git --exact", line.Value);
    }

    [Theory]
    [InlineData("a;calc", "'a;calc'")]
    [InlineData("$(calc)", "'$(calc)'")]
    [InlineData("a,b", "'a,b'")]
    [InlineData("it's", "'it''s'")]
    [InlineData("", "''")]
    public void ShellMetacharactersAreQuoted(string argument, string expected)
    {
        Assert.Equal("choco " + expected, ManualCommandLine.Format("choco", [argument]).Value);
    }

    [Fact]
    public void ControlCharactersAreRefused()
    {
        var line = ManualCommandLine.Format("winget", ["install", "a\rcalc"]);

        Assert.Equal(OperationErrorCode.InvalidArgument, line.ErrorCode);
    }

    [Fact]
    public void ChocolateyInteractiveAndIgnoreChecksumsAreChocoSwitches()
    {
        var args = ChocolateyInstaller.BuildArguments(
            ChocolateyInstallAction.Upgrade,
            new PackageIdentity("chocolatey", "git"),
            customArguments: "--ignore-checksums",
            silent: false);

        Assert.Equal("upgrade git --ignore-checksums --notsilent -y --no-progress", string.Join(' ', args));
    }
}
