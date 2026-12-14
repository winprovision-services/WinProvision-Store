using System.Text;
using WinProvision.Contracts.Operations;
using WinProvision.Engine.Base.Bundles;
using Xunit;

namespace WinProvision.Engine.Tests;

public sealed class PackageBundleCodecTests
{
    private static PackageBundle SampleBundle() => new(
    [
        new BundleEntry("winget", "Git.Git", "Git", "2.45.1"),
        new BundleEntry("chocolatey", "7zip", "7-Zip", "24.07"),
        new BundleEntry("msstore", "9NBLGGH4NNS1", "Ubuntu", null)
    ]);

    [Fact]
    public void UniGetUiBundleRoundTripsEveryProvider()
    {
        using var stream = new MemoryStream();
        var omitted = PackageBundleCodec.Write(stream, SampleBundle(), BundleFormat.UniGetUI);
        Assert.Equal(0, omitted);

        var parsed = PackageBundleCodec.Parse(stream.ToArray());
        Assert.True(parsed.IsSuccess);

        var entries = parsed.Value!.Entries;
        Assert.Equal(3, entries.Count);
        Assert.Equal(("winget", "Git.Git", "2.45.1"), (entries[0].ProviderId, entries[0].PackageId, entries[0].Version));
        Assert.Equal(("chocolatey", "7zip", "24.07"), (entries[1].ProviderId, entries[1].PackageId, entries[1].Version));
        Assert.Equal(("msstore", "9NBLGGH4NNS1", ""), (entries[2].ProviderId, entries[2].PackageId, entries[2].Version ?? ""));
    }

    [Fact]
    public void UniGetUiBundleWritesExportVersionAndManagerNames()
    {
        using var stream = new MemoryStream();
        PackageBundleCodec.Write(stream, SampleBundle(), BundleFormat.UniGetUI);
        var json = Encoding.UTF8.GetString(stream.ToArray());

        Assert.Contains("\"export_version\": 3", json);
        Assert.Contains("\"ManagerName\": \"WinGet\"", json);
        Assert.Contains("\"ManagerName\": \"Chocolatey\"", json);
        Assert.Contains("\"ManagerName\": \"Microsoft Store\"", json);
    }

    [Fact]
    public void WingetBundleOmitsUnsupportedProvidersAndRoundTrips()
    {
        using var stream = new MemoryStream();
        var omitted = PackageBundleCodec.Write(stream, SampleBundle(), BundleFormat.Winget);
        Assert.Equal(1, omitted);

        var json = Encoding.UTF8.GetString(stream.ToArray());
        Assert.Contains("\"Version\": \"2.0\"", json);
        Assert.DoesNotContain("7zip", json);

        var parsed = PackageBundleCodec.Parse(stream.ToArray());
        Assert.True(parsed.IsSuccess);

        var entries = parsed.Value!.Entries;
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, e => e.ProviderId == "winget" && e.PackageId == "Git.Git" && e.Version == "2.45.1");
        Assert.Contains(entries, e => e.ProviderId == "msstore" && e.PackageId == "9NBLGGH4NNS1");
    }

    [Fact]
    public void ParsesWingetExportSample()
    {
        const string json = """
            {
              "$schema": "https://aka.ms/winget-packages.schema.2.0.json",
              "Sources": [
                {
                  "Packages": [
                    { "PackageIdentifier": "Microsoft.PowerToys", "Version": "0.85.0" },
                    { "PackageIdentifier": "" }
                  ],
                  "SourceDetails": { "Argument": "https://cdn.winget.microsoft.com/cache", "Name": "winget", "Type": "Microsoft.PreIndexed.Package" }
                }
              ]
            }
            """;

        var parsed = PackageBundleCodec.Parse(Encoding.UTF8.GetBytes(json));

        Assert.True(parsed.IsSuccess);
        var entry = Assert.Single(parsed.Value!.Entries);
        Assert.Equal("winget", entry.ProviderId);
        Assert.Equal("Microsoft.PowerToys", entry.PackageId);
        Assert.Equal("0.85.0", entry.Version);
    }

    [Fact]
    public void ParsesUniGetUiSampleWithAliasesAndLowercaseKeys()
    {
        const string json = """
            {
              "export_version": 2.1,
              "packages": [
                { "Id": "Git.Git", "Name": "Git", "Version": "2.45.1", "Source": "WinGet: winget", "ManagerName": "WinGet" },
                { "Id": "git", "Name": "Git", "Source": "Chocolatey: community" },
                { "Id": "Steam", "Source": "Steam" }
              ]
            }
            """;

        var parsed = PackageBundleCodec.Parse(Encoding.UTF8.GetBytes(json));

        Assert.True(parsed.IsSuccess);
        var entries = parsed.Value!.Entries;
        Assert.Equal(2, entries.Count); // "Steam" has no known manager and is skipped.
        Assert.Equal("winget", entries[0].ProviderId);
        Assert.Equal("chocolatey", entries[1].ProviderId);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"other\": true}")]
    public void RejectsUnknownOrInvalidDocuments(string json)
    {
        var parsed = PackageBundleCodec.Parse(Encoding.UTF8.GetBytes(json));

        Assert.False(parsed.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidArgument, parsed.ErrorCode);
    }

    [Theory]
    [InlineData("winget", "winget")]
    [InlineData("WinGet", "winget")]
    [InlineData("choco", "chocolatey")]
    [InlineData("Microsoft Store", "msstore")]
    [InlineData("pip", null)]
    public void NormalizeProviderMapsAliases(string raw, string? expected)
    {
        Assert.Equal(expected, PackageBundleCodec.NormalizeProvider(raw));
    }
}
