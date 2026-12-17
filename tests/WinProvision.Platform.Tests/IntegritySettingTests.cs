using WinProvision.Contracts.Settings;
using WinProvision.Platform.Settings;
using Xunit;

namespace WinProvision.Platform.Tests;

/// <summary>BLOCO-133: opção "verificar a integridade ao iniciar".</summary>
public sealed class IntegritySettingTests
{
    [Fact]
    public void DefaultsOnAndRoundTripsThroughCatalog()
    {
        Assert.True(new AppSettings().Interface.CheckIntegrityAtStartup);
        Assert.True(SettingCatalog.TryFind("interface.checkIntegrityAtStartup", out var definition));
        var off = SettingCatalog.Apply(new AppSettings(), definition, "false").Value!;
        Assert.False(off.Interface.CheckIntegrityAtStartup);
        Assert.False(SettingCatalog.Apply(off, definition, "talvez").IsSuccess);
    }
}

/// <summary>BLOCO-134: opção "aguardar a Internet".</summary>
public sealed class WaitForInternetSettingTests
{
    [Fact]
    public void DefaultsOnAndRoundTripsThroughCatalog()
    {
        Assert.True(new AppSettings().Interface.WaitForInternet);
        Assert.True(SettingCatalog.TryFind("interface.waitForInternet", out var definition));
        Assert.False(SettingCatalog.Apply(new AppSettings(), definition, "false").Value!.Interface.WaitForInternet);
    }
}
