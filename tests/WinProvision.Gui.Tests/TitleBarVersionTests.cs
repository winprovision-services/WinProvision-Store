using WinProvision.Contracts.Settings;
using WinProvision.Platform.Settings;

using Xunit;

namespace WinProvision.Gui.Tests;

/// <summary>BLOCO-128: opção experimental "mostrar a versão na barra de título".</summary>
public sealed class TitleBarVersionTests
{
    [Fact]
    public void DefaultIsOff() => Assert.False(new AppSettings().Interface.ShowVersionInTitleBar);

    [Fact]
    public void ListingTimeoutOptionRoundTripsThroughCatalog()
    {
        Assert.False(new AppSettings().Interface.DisableListingTimeout);
        Assert.True(SettingCatalog.TryFind("interface.disableListingTimeout", out var definition));
        var on = SettingCatalog.Apply(new AppSettings(), definition, "true").Value!;
        Assert.True(on.Interface.DisableListingTimeout);
        Assert.False(SettingCatalog.Apply(on, definition, "talvez").IsSuccess);
    }

    [Fact]
    public void CatalogRoundTripsAndRejectsInvalid()
    {
        Assert.True(SettingCatalog.TryFind("interface.showVersionInTitleBar", out var definition));
        var on = SettingCatalog.Apply(new AppSettings(), definition, "true").Value!;
        Assert.True(on.Interface.ShowVersionInTitleBar);
        Assert.Equal("true", SettingCatalog.Read(on, definition));
        Assert.False(SettingCatalog.Apply(on, definition, "talvez").IsSuccess);
    }
}
