using WinProvision.Cli.Parsing;
using Xunit;

namespace WinProvision.Cli.Tests;

public sealed class CliParserTests
{
    [Fact]
    public void ParsesSearchWithFlagsAndValues()
    {
        var cli = CliParser.Parse(["search", "git", "--exact", "--limit", "10", "--json"]);

        Assert.Equal("search", cli.Verb);
        Assert.Equal("git", cli.Positional(0));
        Assert.True(cli.Has("exact"));
        Assert.True(cli.Has("json"));
        Assert.Equal("10", cli.Value("limit"));
    }

    [Fact]
    public void AcceptsInlineEqualsSyntax()
    {
        var cli = CliParser.Parse(["install", "Git.Git", "--source=winget", "--version=2.45"]);

        Assert.Equal("winget", cli.Value("source"));
        Assert.Equal("2.45", cli.Value("version"));
    }

    [Fact]
    public void ResolvesAliasesToCanonicalVerbs()
    {
        Assert.Equal("list", CliParser.Parse(["installed"]).Verb);
        Assert.Equal("upgrade", CliParser.Parse(["update", "--all"]).Verb);
    }

    [Fact]
    public void RecognizesHelpAnywhere()
    {
        Assert.True(CliParser.Parse(["search", "--help"]).ShowHelp);
        Assert.True(CliParser.Parse(["-h"]).ShowHelp);
    }

    [Fact]
    public void RejectsUnknownVerb()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["frobnicate"]));
    }

    [Fact]
    public void RejectsUnknownOption()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["search", "x", "--nope"]));
    }

    [Fact]
    public void RejectsOptionThatDoesNotApplyToVerb()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["doctor", "--exact"]));
    }

    [Fact]
    public void RejectsValueOnBooleanFlag()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["doctor", "--json=1"]));
    }

    [Fact]
    public void RejectsValueOptionWithoutValue()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["search", "x", "--source"]));
    }

    [Fact]
    public void InstallRequiresId()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["install"]));
    }

    [Fact]
    public void InstallRejectsSilentWithInteractive()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["install", "x", "--silent", "--interactive"]));
    }

    [Fact]
    public void InstallRejectsAllAsSource()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["install", "x", "--source", "all"]));
    }

    [Fact]
    public void UpgradeNeedsIdOrAllButNotBoth()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["upgrade"]));
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["upgrade", "--all", "Git.Git"]));
        Assert.True(CliParser.Parse(["upgrade", "--all"]).Has("all"));
        Assert.Equal("Git.Git", CliParser.Parse(["upgrade", "Git.Git"]).Positional(0));
    }

    [Fact]
    public void ApplyRequiresKnownPhase()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["apply", "perfil.json"]));
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["apply", "perfil.json", "--phase", "logon"]));
        Assert.Equal("first-logon", CliParser.Parse(["apply", "perfil.json", "--phase", "first-logon"]).Value("phase"));
    }

    [Fact]
    public void SourceListNeedsNoName()
    {
        var cli = CliParser.Parse(["source", "list", "--provider", "winget"]);

        Assert.Equal("source", cli.Verb);
        Assert.Equal("list", cli.Subcommand);
    }

    [Fact]
    public void SourceAddNeedsNameAndUrl()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["source", "add", "--name", "x"]));
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["source", "add", "--url", "https://x"]));

        var cli = CliParser.Parse(["source", "add", "--name", "x", "--url", "https://x"]);
        Assert.Equal("add", cli.Subcommand);
    }

    [Fact]
    public void SourceRejectsUnknownAction()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["source", "purge"]));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1001")]
    [InlineData("dez")]
    public void LimitMustBeBetweenOneAndMax(string limit)
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["search", "x", "--limit", limit]));
    }

    [Fact]
    public void BootstrapValidatesTarget()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["bootstrap", "nope"]));
        Assert.Null(CliParser.Parse(["bootstrap"]).Positional(0));
        Assert.Equal("choco", CliParser.Parse(["bootstrap", "choco", "--force"]).Positional(0));
    }

    [Fact]
    public void ErrorNeedsCode()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["error"]));
        Assert.Equal("0x8A150014", CliParser.Parse(["error", "0x8A150014"]).Positional(0));
    }

    [Fact]
    public void RejectsExtraPositionals()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["search", "a", "b"]));
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["doctor", "extra"]));
    }

    [Fact]
    public void RejectsEmptyInput()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse([]));
    }
}
