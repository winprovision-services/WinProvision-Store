using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class StoreVersionTextTests
{
    [Theory]
    [InlineData("msstore", null, "")]
    [InlineData("winget", "msstore", "Unknown")]
    public void StoreSearchRowExplainsTheMissingVersion(string provider, string? source, string version)
    {
        var row = PackageRow.FromSearch(new PackageSearchResult(
            new PackageIdentity(provider, "9NBLGGH4NNS1", source), "App", version));

        Assert.Equal(PackageRow.AvailableOnceInstalled, row.VersionDisplay);
        Assert.Equal(version, row.Version);
    }

    [Fact]
    public void StoreUpdateWithoutVersionShowsLatestAndKeepsTheValueEmpty()
    {
        var row = PackageRow.FromInstalled(new InstalledPackage(
            new PackageIdentity("msstore", "9NBLGGH4NNS1"), "App", "1.0", null));

        Assert.Equal(PackageRow.LatestVersion, row.NewVersionDisplay);
        Assert.Null(row.NewVersion);
    }

    [Fact]
    public void OtherSourcesAreUnchanged()
    {
        var row = PackageRow.FromSearch(new PackageSearchResult(new PackageIdentity("winget", "Git.Git", "winget"), "Git", "2.45"));

        Assert.Equal("2.45", row.VersionDisplay);
        Assert.Equal("", row.NewVersionDisplay);
    }
}
