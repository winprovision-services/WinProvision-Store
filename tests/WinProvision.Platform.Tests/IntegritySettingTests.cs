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

/// <summary>BLOCO-135: chaves do proxy no catálogo.</summary>
public sealed class ProxySettingTests
{
    [Fact]
    public void ProxyKeysValidateAndNeverAcceptEmbeddedCredentials()
    {
        Assert.False(new AppSettings().Proxy.Enabled);
        Assert.True(SettingCatalog.TryFind("proxy.url", out var url));
        var set = SettingCatalog.Apply(new AppSettings(), url, "socks5://proxy:1080").Value!;
        Assert.Equal("socks5://proxy:1080", set.Proxy.Url);

        Assert.False(SettingCatalog.Apply(set, url, "http://ana:senha@proxy:8080").IsSuccess);
        Assert.False(SettingCatalog.Apply(set, url, "ftp://proxy").IsSuccess);
        Assert.Null(SettingCatalog.Apply(set, url, "").Value!.Proxy.Url);

        Assert.True(SettingCatalog.TryFind("proxy.enabled", out var enabled));
        Assert.True(SettingCatalog.Apply(set, enabled, "true").Value!.Proxy.Enabled);
        Assert.True(SettingCatalog.TryFind("proxy.username", out var user));
        Assert.Equal("ana", SettingCatalog.Apply(set, user, " ana ").Value!.Proxy.Username);
    }

    [Fact]
    public void NoSettingKeyCanReadOrWriteThePassword() =>
        Assert.DoesNotContain(SettingCatalog.All, definition => definition.Key.Contains("password", StringComparison.OrdinalIgnoreCase));
}
