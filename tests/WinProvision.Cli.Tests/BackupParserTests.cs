using WinProvision.Cli.Parsing;
using Xunit;

namespace WinProvision.Cli.Tests;

public sealed class BackupParserTests
{
    [Theory]
    [InlineData("backup", "gist", "push")]
    [InlineData("backup", "gist", "push", "--name", "casa")]
    [InlineData("backup", "gist", "pull", "--slot", "2")]
    [InlineData("backup", "gist", "delete", "--slot", "3")]
    public void AcceptsSlotCommands(params string[] args) =>
        Assert.Equal("gist " + args[2], CliParser.Parse(args).Subcommand);

    [Theory]
    [InlineData("backup", "gist", "pull")]
    [InlineData("backup", "gist", "delete")]
    [InlineData("backup", "gist", "pull", "--slot", "4")]
    [InlineData("backup", "gist", "push", "--slot", "1", "--name", "casa")]
    [InlineData("backup", "gist", "list", "--slot", "1")]
    public void RejectsInvalidSlotCommands(params string[] args) =>
        Assert.Throws<CliUsageException>(() => CliParser.Parse(args));
}
