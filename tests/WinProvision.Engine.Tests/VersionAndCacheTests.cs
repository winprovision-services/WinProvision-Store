using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Engine.Base;
using WinProvision.Engine.Base.Caching;
using WinProvision.Engine.Base.Versioning;
using Xunit;

namespace WinProvision.Engine.Tests;

public sealed class VersionComparerTests
{
    [Theory]
    [InlineData("1.2.3", "1.2.10", -1)]
    [InlineData("2.0.0", "1.9.9", 1)]
    [InlineData("1.0", "1.0.0", 0)]
    [InlineData("v1.4.0", "1.4.0", 0)]
    [InlineData("1.0.0+build.7", "1.0.0", 0)]
    [InlineData("1.0.0-beta", "1.0.0", -1)]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.11", -1)]
    [InlineData("1.0.0-alpha", "1.0.0-beta", -1)]
    [InlineData("1.0.0-1", "1.0.0-alpha", -1)]
    [InlineData("10.0.19041.1", "10.0.19041.0", 1)]
    public void ComparesSemanticallyAndAntisymmetrically(string left, string right, int expectedSign)
    {
        Assert.Equal(expectedSign, Math.Sign(VersionComparer.Compare(left, right)));
        Assert.Equal(-expectedSign, Math.Sign(VersionComparer.Compare(right, left)));
    }

    [Fact]
    public void NullSortsLowest()
    {
        Assert.True(VersionComparer.Compare(null, "0.0.1") < 0);
        Assert.Equal(0, VersionComparer.Compare(null, null));
    }

    [Fact]
    public void SortDescendingOrdersHighestFirstAndDropsDuplicates()
    {
        var sorted = VersionComparer.SortDescending(["1.0.0", "2.0.0-beta", "1.10.0", "2.0.0", "1.0.0"]);

        Assert.Equal(["2.0.0", "2.0.0-beta", "1.10.0", "1.0.0"], sorted);
    }
}

public sealed class SnapshotCacheTests
{
    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void ReturnsCachedValueWithinTtlAndExpiresAfterward()
    {
        var clock = new ManualClock();
        using var cache = new SnapshotCache<string>(TimeSpan.FromMinutes(5), clock);

        cache.Store("snapshot");
        clock.Now += TimeSpan.FromMinutes(4);
        Assert.True(cache.TryGet(out var fresh));
        Assert.Equal("snapshot", fresh);

        clock.Now += TimeSpan.FromMinutes(2);
        Assert.False(cache.TryGet(out _));
    }

    [Fact]
    public void DefaultTtlIsFiveMinutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), SnapshotCache<string>.DefaultTtl);
    }

    [Fact]
    public void RejectsNonPositiveTtl()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SnapshotCache<string>(TimeSpan.Zero));
    }

    [Fact]
    public async Task LoadsOnceAndServesLaterCallsFromCache()
    {
        using var cache = new SnapshotCache<string>();
        var loads = 0;
        Task<OperationResult<string>> Loader(CancellationToken _)
        {
            loads++;
            return Task.FromResult(OperationResults.Ok("data"));
        }

        await cache.GetOrLoadAsync(Loader);
        var second = await cache.GetOrLoadAsync(Loader);

        Assert.Equal(1, loads);
        Assert.Equal("data", second.Value);
    }

    [Fact]
    public async Task FailedLoadIsNotCached()
    {
        using var cache = new SnapshotCache<string>();
        var loads = 0;
        Task<OperationResult<string>> FailingLoader(CancellationToken _)
        {
            loads++;
            return Task.FromResult(OperationResults.Fail<string>(OperationErrorCode.ProcessNonZeroExit, "boom"));
        }

        var first = await cache.GetOrLoadAsync(FailingLoader);
        var second = await cache.GetOrLoadAsync(FailingLoader);

        Assert.Equal(OperationStatus.Failed, first.Status);
        Assert.Equal(OperationStatus.Failed, second.Status);
        Assert.Equal(2, loads);
    }

    [Fact]
    public async Task ConcurrentCallersShareOneLoad()
    {
        using var cache = new SnapshotCache<string>();
        var loads = 0;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<OperationResult<string>> SlowLoader(CancellationToken _)
        {
            Interlocked.Increment(ref loads);
            await release.Task;
            return OperationResults.Ok("shared");
        }

        var callers = Enumerable.Range(0, 8).Select(_ => cache.GetOrLoadAsync(SlowLoader)).ToArray();
        release.SetResult();
        var results = await Task.WhenAll(callers);

        Assert.Equal(1, loads);
        Assert.All(results, r => Assert.Equal("shared", r.Value));
    }
}

public sealed class PackageProviderBaseTests
{
    private sealed class TestProvider : PackageProviderBase
    {
        public TestProvider() : base("test-provider") { }

        public void SetHealthForTest(ProviderHealth health) => SetHealth(health);

        public void InvalidateSnapshotForTest() => InvalidateSnapshot();
    }

    private static readonly InstalledPackage Git = new(
        new PackageIdentity("test-provider", "Git.Git"),
        "Git",
        "2.45.0");

    [Fact]
    public void ExposesProviderIdAndStartsUnknown()
    {
        var provider = new TestProvider();

        Assert.Equal("test-provider", provider.ProviderId);
        Assert.Equal(ProviderHealth.Unknown, provider.Health);
    }

    [Fact]
    public void HealthCanBeUpdated()
    {
        var provider = new TestProvider();
        provider.SetHealthForTest(ProviderHealth.Degraded);

        Assert.Equal(ProviderHealth.Degraded, provider.Health);
    }

    [Fact]
    public void IsAlreadySatisfiedMatchesIdCaseInsensitively()
    {
        Assert.True(PackageProviderBase.IsAlreadySatisfied([Git], new PackageIdentity("p", "git.git")));
        Assert.False(PackageProviderBase.IsAlreadySatisfied([Git], new PackageIdentity("p", "Git.Other")));
    }

    [Fact]
    public void IsAlreadySatisfiedRequiresTheRequestedVersion()
    {
        var identity = new PackageIdentity("p", "Git.Git");

        Assert.True(PackageProviderBase.IsAlreadySatisfied([Git], identity, "2.45"));
        Assert.False(PackageProviderBase.IsAlreadySatisfied([Git], identity, "2.46.0"));
    }

    [Fact]
    public void InvalidateSnapshotClearsTheCachedListing()
    {
        var provider = new TestProvider();
        provider.InstalledSnapshot.Store([Git]);

        provider.InvalidateSnapshotForTest();

        Assert.False(provider.InstalledSnapshot.TryGet(out _));
    }
}
