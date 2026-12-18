using Xunit;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Tests;

public sealed class ProviderIconsTests
{
    [Theory]
    [InlineData(ProviderIds.WinGet, "winget.svg")]
    [InlineData(ProviderIds.MicrosoftStore, "msstore.svg")]
    [InlineData(ProviderIds.Chocolatey, "chocolatey.svg")]
    [InlineData(ProviderIds.WindowsPowerShell, "powershell.svg")]
    [InlineData(ProviderIcons.WindowsUpdate, "windows-update.svg")]
    [InlineData(ProviderIcons.Gpu, "gpu.svg")]
    [InlineData(ProviderIds.PowerShell7, "powershell.svg")]
    public void EveryManagerHasItsStandardIconAndTheFileExists(string providerId, string file)
    {
        string? path = ProviderIcons.PathFor(providerId);
        Assert.Equal("avares://WinProvision.Gui/Assets/Icons/Providers/" + file, path);

        string root = AppContext.BaseDirectory;
        while (root is not null && !Directory.Exists(Path.Combine(root, "src", "WinProvision.Gui"))) root = Path.GetDirectoryName(root)!;
        Assert.True(File.Exists(Path.Combine(root!, "src", "WinProvision.Gui", "Assets", "Icons", "Providers", file)));
    }

    [Fact]
    public void UnknownProvidersHaveNoIcon() => Assert.Null(ProviderIcons.PathFor("office"));
}

public sealed class ProviderOrderTests
{
    [Fact]
    public void ManagersAreSortedWinGetStorePowerShell5PowerShell7Chocolatey()
    {
        string[] ids = [ProviderIds.Chocolatey, "office", ProviderIds.PowerShell7, ProviderIds.WinGet, ProviderIds.WindowsPowerShell, ProviderIds.MicrosoftStore];
        Assert.Equal(
            [ProviderIds.WinGet, ProviderIds.MicrosoftStore, ProviderIds.WindowsPowerShell, ProviderIds.PowerShell7, ProviderIds.Chocolatey, "office"],
            ids.OrderBy(id => id, ProviderOrder.Instance));
    }
}
