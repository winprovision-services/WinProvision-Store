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
