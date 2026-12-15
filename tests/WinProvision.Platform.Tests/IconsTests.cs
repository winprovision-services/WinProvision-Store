using System.Text;
using WinProvision.Contracts.Operations;
using WinProvision.Platform.Icons;
using Xunit;

namespace WinProvision.Platform.Tests;

/// <summary>BLOCO-28: catálogo semântico Fluent (resolução de chaves) e cache de ícones com teto de disco.</summary>
public sealed class IconsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-icons-{Guid.NewGuid():N}");

    public IconsTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static string RealAssetsRoot => Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Platform", "Platform.Icons", "Assets", "Icons"));

    [Fact]
    public void RealCatalogResolvesEverySemanticKeyToAnExistingSvg()
    {
        var result = IconCatalog.Load(RealAssetsRoot);

        Assert.True(result.IsSuccess, result.Message);
        var catalog = result.Value!;
        Assert.Equal(63, catalog.Keys.Count);
        foreach (var key in catalog.Keys)
        {
            var icon = catalog.Resolve(key);
            Assert.NotNull(icon);
            Assert.Equal(key, icon.Key);
            Assert.EndsWith(".svg", icon.AbsolutePath, StringComparison.OrdinalIgnoreCase);
            Assert.True(File.Exists(icon.AbsolutePath), icon.AbsolutePath);
            Assert.StartsWith(RealAssetsRoot, icon.AbsolutePath, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void RealCatalogResolvesLegacyAliasToItsTargetIcon()
    {
        var catalog = IconCatalog.Load(RealAssetsRoot).Value!;

        var viaAlias = catalog.Resolve("Alert");
        var viaKey = catalog.Resolve("action.alert");

        Assert.NotNull(viaAlias);
        Assert.Equal("action.alert", viaAlias.Key);
        Assert.Equal(viaKey!.AbsolutePath, viaAlias.AbsolutePath);
    }

    [Fact]
    public void UnknownOrEmptyKeysResolveToNull()
    {
        var catalog = IconCatalog.Load(RealAssetsRoot).Value!;

        Assert.Null(catalog.Resolve("action.does-not-exist"));
        Assert.Null(catalog.Resolve(string.Empty));
    }

    [Fact]
    public void AliasResolvesToTargetInSyntheticCatalog()
    {
        var assets = WriteAssets(
            ("a.svg", "<svg viewBox=\"0 0 20 20\"/>"),
            manifest: """
            {"schemaVersion":1,"icons":[{"key":"action.x","path":"a.svg","style":"regular","size":20,"colorRole":"primary","category":"INTERFACE"}],
             "aliases":{"Legacy":"action.x"}}
            """);

        var catalog = IconCatalog.Load(assets).Value!;

        Assert.Equal("action.x", catalog.Resolve("Legacy")!.Key);
    }

    [Theory]
    [InlineData("../secret.svg")]
    [InlineData("..\\secret.svg")]
    [InlineData("C:/Windows/win.ini")]
    [InlineData("sub/../../secret.svg")]
    public void RejectsIconPathsThatEscapeTheAssetRoot(string path)
    {
        var escaped = path.Replace("\\", "\\\\");
        var manifest = """
            {"schemaVersion":1,"icons":[{"key":"action.x","path":"PATH","style":"regular","size":20,"colorRole":"primary","category":"INTERFACE"}],"aliases":{}}
            """.Replace("PATH", escaped);
        var assets = WriteAssets(("a.svg", "<svg viewBox=\"0 0 20 20\"/>"), manifest);

        var result = IconCatalog.Load(assets);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.CatalogError, result.ErrorCode);
    }

    [Fact]
    public void RejectsManifestReferencingMissingFile()
    {
        var assets = WriteAssets(
            ("a.svg", "<svg viewBox=\"0 0 20 20\"/>"),
            manifest: """
            {"schemaVersion":1,"icons":[{"key":"action.x","path":"nao-existe.svg","style":"regular","size":20,"colorRole":"primary","category":"INTERFACE"}],"aliases":{}}
            """);

        Assert.False(IconCatalog.Load(assets).IsSuccess);
    }

    [Theory]
    [InlineData("""{"schemaVersion":1,"icons":[{"key":"Action.Bad","path":"a.svg","style":"regular","size":20,"colorRole":"primary","category":"INTERFACE"}]}""")]
    [InlineData("""{"schemaVersion":1,"icons":[{"key":"action.x","path":"a.svg","style":"regular","size":32,"colorRole":"primary","category":"INTERFACE"}]}""")]
    [InlineData("""{"schemaVersion":1,"icons":[{"key":"action.x","path":"a.svg","style":"regular","size":20,"colorRole":"neon","category":"INTERFACE"}]}""")]
    [InlineData("""{"schemaVersion":1,"icons":[{"key":"action.x","path":"a.svg","style":"regular","size":20,"colorRole":"primary","category":"OUTRO"}]}""")]
    [InlineData("""{"schemaVersion":1,"icons":[{"key":"action.x","path":"a.svg","style":"regular","size":20,"colorRole":"primary","category":"INTERFACE"},{"key":"action.x","path":"a.svg","style":"regular","size":20,"colorRole":"primary","category":"INTERFACE"}]}""")]
    [InlineData("""{"schemaVersion":1,"icons":[{"key":"action.x","path":"a.svg","style":"regular","size":20,"colorRole":"primary","category":"INTERFACE"}],"aliases":{"action.y":"action.nao-existe"}}""")]
    [InlineData("""{"schemaVersion":2,"icons":[]}""")]
    [InlineData("{ isto nao e json")]
    public void RejectsInvalidManifests(string manifest)
    {
        var assets = WriteAssets(("a.svg", "<svg viewBox=\"0 0 20 20\"/>"), manifest);

        var result = IconCatalog.Load(assets);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.CatalogError, result.ErrorCode);
    }

    [Fact]
    public void DefaultCacheLimitIsFiftyMegabytes()
    {
        Assert.Equal(50L * 1024 * 1024, BoundedIconCache.DefaultMaxBytes);
    }

    [Fact]
    public async Task CacheEvictsLeastRecentlyUsedAndNeverExceedsHardLimit()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var cache = new BoundedIconCache(Path.Combine(_root, "cache"), maxBytes: 100, maxEntryBytes: 60, clock);

        Assert.True((await StoreAsync(cache, "A", 40)).IsSuccess);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await StoreAsync(cache, "B", 40)).IsSuccess);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.NotNull(cache.TryGetPath("A")); // A passa a ser o mais recente.
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await StoreAsync(cache, "C", 40)).IsSuccess);

        Assert.Null(cache.TryGetPath("B"));
        Assert.NotNull(cache.TryGetPath("A"));
        Assert.NotNull(cache.TryGetPath("C"));
        Assert.Equal(80, cache.TotalBytes);
        Assert.True(cache.TotalBytes <= cache.MaxBytes);
        Assert.Equal(2, cache.EntryCount);
    }

    [Fact]
    public async Task RejectsEntriesLargerThanPerEntryLimitWithoutLeavingFiles()
    {
        var cacheRoot = Path.Combine(_root, "cache");
        var cache = new BoundedIconCache(cacheRoot, maxBytes: 100, maxEntryBytes: 60);

        var result = await StoreAsync(cache, "grande", 70);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.Equal(0, cache.TotalBytes);
        Assert.Empty(Directory.GetFiles(cacheRoot));
    }

    [Fact]
    public async Task HostileCacheKeysStayInsideCacheRoot()
    {
        var cacheRoot = Path.Combine(_root, "cache");
        var cache = new BoundedIconCache(cacheRoot, maxBytes: 1_000, maxEntryBytes: 500);

        var result = await StoreAsync(cache, "../../../evil", 10);

        Assert.True(result.IsSuccess);
        Assert.Equal(cacheRoot, Path.GetDirectoryName(result.Value));
    }

    [Fact]
    public async Task ReopeningRestoresIndexAndShrinksToNewLimit()
    {
        var cacheRoot = Path.Combine(_root, "cache");
        var clock = new ManualClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var first = new BoundedIconCache(cacheRoot, maxBytes: 100, maxEntryBytes: 60, clock);
        await StoreAsync(first, "old", 40);
        clock.Advance(TimeSpan.FromMinutes(5));
        await StoreAsync(first, "new", 40);

        var reopened = new BoundedIconCache(cacheRoot, maxBytes: 100, maxEntryBytes: 60);
        Assert.Equal(80, reopened.TotalBytes);
        Assert.NotNull(reopened.TryGetPath("new"));

        var shrunk = new BoundedIconCache(cacheRoot, maxBytes: 50, maxEntryBytes: 50);
        Assert.Equal(40, shrunk.TotalBytes);
        Assert.Equal(1, shrunk.EntryCount);
        Assert.Null(shrunk.TryGetPath("old"));
        Assert.NotNull(shrunk.TryGetPath("new"));
    }

    private static async Task<OperationResult<string>> StoreAsync(BoundedIconCache cache, string key, int size)
    {
        using var content = new MemoryStream(Enumerable.Repeat((byte)7, size).ToArray());
        return await cache.StoreAsync(key, content);
    }

    private string WriteAssets((string Name, string Svg) icon, string manifest)
    {
        var assets = Path.Combine(_root, "assets-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(assets);
        File.WriteAllText(Path.Combine(assets, icon.Name), icon.Svg, Encoding.UTF8);
        File.WriteAllText(Path.Combine(assets, IconCatalog.ManifestFileName), manifest, Encoding.UTF8);
        return assets;
    }

    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }
}
