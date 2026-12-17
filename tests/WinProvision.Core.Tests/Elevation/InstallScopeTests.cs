using WinProvision.Core.Storage;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class InstallScopeTests
{
    [Theory]
    [InlineData("7-Zip 23.01 (x64)", true)]
    [InlineData("Visual Studio Co…", false)]
    [InlineData("Microsoft Visual C…", true)]
    [InlineData("Desconhecido", false)]
    [InlineData(null, false)]
    public void MachineWideMeansRegisteredForAllUsersOnly(string? name, bool expected) =>
        Assert.Equal(expected, ArpRegistryReader.IsOnlyIn(
            name,
            ["7-Zip 23.01 (x64)", "Microsoft Visual C++ 2022", "Visual Studio Code"],
            ["Visual Studio Code"]));

    [Theory]
    [InlineData(@"ARP\Machine\X64\app", true)]
    [InlineData(@"ARP\User\X64\app", false)]
    public void EncodedIdsCarryTheirScope(string id, bool expected) =>
        Assert.Equal(expected, new ArpRegistryReader().IsMachineWide(id, null));
}
