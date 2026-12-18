using Xunit;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Tests;

public sealed class ProviderIconsTests
{
    [Theory]
    [InlineData(ProviderIds.WinGet, "brand.winget")]
    [InlineData(ProviderIds.MicrosoftStore, "brand.msstore")]
    [InlineData(ProviderIds.Chocolatey, "brand.chocolatey")]
    [InlineData(ProviderIds.WindowsPowerShell, "brand.powershell")]
    [InlineData(ProviderIcons.WindowsUpdate, "brand.windows-update")]
    [InlineData(ProviderIcons.Gpu, "hardware.gpu")]
    [InlineData(ProviderIds.PowerShell7, "brand.powershell")]
    public void EveryManagerHasItsStandardIconAndTheFileExists(string providerId, string file)
    {
        string? path = ProviderIcons.PathFor(providerId);
        Assert.Equal("icon:" + file, path);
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
