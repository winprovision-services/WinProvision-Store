using Xunit;
using WinProvision.Providers.MicrosoftStore.Catalog;
using WinProvision.Providers.MicrosoftStore.Inventory;

namespace WinProvision.Providers.Tests;

public sealed class StoreProductIdLookupTests
{
    private const string Family = "Microsoft.ScreenSketch_8wekyb3d8bbwe";

    [Fact]
    public async Task LookupAsync_returns_first_valid_product_id_in_upper_case_and_caches_it()
    {
        var calls = 0;
        var lookup = new StoreProductIdLookup((_, _) =>
        {
            calls++;
            return Task.FromResult<string?>("""{"Products":[{"ProductId":"invalido"},{"ProductId":"9mz95kl8mr0l"}]}""");
        });

        Assert.Equal("9MZ95KL8MR0L", await lookup.LookupAsync(Family));
        Assert.Equal("9MZ95KL8MR0L", await lookup.LookupAsync(Family));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task LookupAsync_returns_null_when_catalog_does_not_know_the_family()
    {
        var lookup = new StoreProductIdLookup((_, _) => Task.FromResult<string?>(null));
        Assert.Null(await lookup.LookupAsync(Family));
    }

    [Fact]
    public async Task LookupAsync_returns_null_on_network_failure_and_on_invalid_family()
    {
        var calls = 0;
        var lookup = new StoreProductIdLookup((_, _) =>
        {
            calls++;
            throw new HttpRequestException("sem rede");
        });

        Assert.Null(await lookup.LookupAsync(Family));
        Assert.Null(await lookup.LookupAsync("nome com espaços"));
        Assert.Equal(1, calls);
    }
}

public sealed class InstalledAppxIndexLocalizedNameTests
{
    private sealed class FakeSource(params InstalledAppxPackage[] packages) : IAppxPackageSource
    {
        public IReadOnlyList<InstalledAppxPackage> ReadPackages() => packages;
    }

    [Fact]
    public void Find_resolves_ms_resource_display_names_through_the_indirect_string_resolver()
    {
        const string fullName = "Microsoft.ScreenSketch_11.2610.23.0_x64__8wekyb3d8bbwe";
        var source = new FakeSource(new InstalledAppxPackage(fullName, "ms-resource:AppName", @"C:\Windows"));
        var index = new InstalledAppxIndex(source, resolveIndirect: candidate =>
            candidate.EndsWith("/Resources/AppName}", StringComparison.Ordinal) ? "Ferramenta de Captura" : null);

        var found = index.Find([], "Ferramenta de  Captura", "11.2610.23.0");

        Assert.Equal("Microsoft.ScreenSketch_8wekyb3d8bbwe", found?.FamilyName);
    }

    [Fact]
    public void BuildIndirectStringCandidates_tries_resources_map_first_for_bare_keys_and_root_first_for_paths()
    {
        var bare = InstalledAppxIndex.BuildIndirectStringCandidates("App_1.0_x64__abc", "ms-resource:AppName");
        var path = InstalledAppxIndex.BuildIndirectStringCandidates("App_1.0_x64__abc", "ms-resource:Res/AppName");

        Assert.Equal("@{App_1.0_x64__abc?ms-resource://App/Resources/AppName}", bare[0]);
        Assert.Equal("@{App_1.0_x64__abc?ms-resource://App/Res/AppName}", path[0]);
        Assert.Empty(InstalledAppxIndex.BuildIndirectStringCandidates("App_1.0_x64__abc", "Nome literal"));
    }
}
