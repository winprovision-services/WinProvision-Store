using WinProvision.Contracts.Settings;
using WinProvision.Platform.Icons;
using WinProvision.Platform.Settings;
using Xunit;

namespace WinProvision.Platform.Tests;

/// <summary>BLOCO-132: URL personalizada do banco de ícones e capturas de tela.</summary>
[Collection("PackageMediaDatabase")]
public sealed class PackageMediaUrlTests : IDisposable
{
    public void Dispose() => PackageMediaDatabase.TryConfigure(null);

    [Fact]
    public void OnlyAbsoluteHttpsUrlsAreAccepted()
    {
        Assert.True(PackageMediaDatabase.TryConfigure("https://example.test/db.json"));
        Assert.Equal("https://example.test/db.json", PackageMediaDatabase.ConfiguredUrl?.AbsoluteUri);

        foreach (var bad in new[] { "http://example.test/db.json", "ftp://example.test/db.json", "file:///C:/db.json", "db.json", "não é url" })
            Assert.False(PackageMediaDatabase.TryConfigure(bad));

        // Recusar não derruba a configuração anterior.
        Assert.Equal("https://example.test/db.json", PackageMediaDatabase.ConfiguredUrl?.AbsoluteUri);
    }

    [Fact]
    public void EmptyValueGoesBackToNoRemoteDatabase()
    {
        Assert.True(PackageMediaDatabase.TryConfigure("https://example.test/db.json"));
        Assert.True(PackageMediaDatabase.TryConfigure("  "));
        Assert.Null(PackageMediaDatabase.ConfiguredUrl);
    }

    [Fact]
    public async Task WithoutDatabaseNothingRemoteIsReturned()
    {
        PackageMediaDatabase.TryConfigure(null);
        var media = await PackageMediaDatabase.FindAsync("winget", "Git.Git", "winget");
        Assert.Null(media.IconUrl);
        Assert.Empty(media.ScreenshotUrls);
    }

    [Fact]
    public void CatalogKeyValidatesAndRoundTrips()
    {
        Assert.Null(new AppSettings().Interface.IconDatabaseUrl);
        Assert.True(SettingCatalog.TryFind("interface.iconDatabaseUrl", out var definition));
        var set = SettingCatalog.Apply(new AppSettings(), definition, "https://example.test/db.json").Value!;
        Assert.Equal("https://example.test/db.json", SettingCatalog.Read(set, definition));
        Assert.False(SettingCatalog.Apply(set, definition, "http://example.test/db.json").IsSuccess);
        Assert.Null(SettingCatalog.Apply(set, definition, "").Value!.Interface.IconDatabaseUrl);
    }
}
