using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Engine.Base.Bundles;
using WinProvision.Orchestration;
using WinProvision.Providers.Chocolatey.Orchestrator;
using WinProvision.Providers.MicrosoftStore.Orchestrator;
using WinProvision.Providers.WinGet.Orchestrator;
using Xunit;

namespace WinProvision.Providers.Tests;

internal sealed class ScriptedPackageProvider(string providerId) : IPackageProvider
{
    public string ProviderId { get; } = providerId;

    public Func<CancellationToken, Task<OperationResult<IReadOnlyList<PackageSearchResult>>>>? OnSearch { get; set; }

    public Func<CancellationToken, Task<OperationResult<IReadOnlyList<InstalledPackage>>>>? OnInstalled { get; set; }

    public Func<InstallRequest, CancellationToken, Task<OperationResult>>? OnInstall { get; set; }

    public Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResults.Ok(true));

    public Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(
        string query, int limit = 25, CancellationToken cancellationToken = default) =>
        OnSearch is null
            ? Task.FromResult(OperationResults.Ok<IReadOnlyList<PackageSearchResult>>([]))
            : OnSearch(cancellationToken);

    public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetInstalledAsync(CancellationToken cancellationToken = default) =>
        OnInstalled is null
            ? Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>([]))
            : OnInstalled(cancellationToken);

    public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetUpgradesAsync(bool includeUnknown = false, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>([]));

    public Task<OperationResult> InstallAsync(
        InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
        OnInstall is null ? Task.FromResult(OperationResult.Ok()) : OnInstall(request, cancellationToken);

    public Task<OperationResult> UpgradeAsync(
        InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResult.Ok());

    public Task<OperationResult> UninstallAsync(
        UninstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResult.Ok());
}

public sealed class OrchestrationTests
{
    private static PackageSearchResult Hit(string provider, string id) =>
        new(new PackageIdentity(provider, id), id, "1.0");

    private static InstalledPackage Installed(string provider, string id) =>
        new(new PackageIdentity(provider, id), id, "1.0");

    [Fact]
    public void ProviderIdsMatchTheOrchestratorIdentities()
    {
        Assert.Equal("winget", ProviderIds.WinGet);
        Assert.Equal("msstore", ProviderIds.MicrosoftStore);
        Assert.Equal("chocolatey", ProviderIds.Chocolatey);
        Assert.Equal(WinGetOrchestrator.Id, ProviderIds.WinGet);
        Assert.Equal(StoreOrchestrator.Id, ProviderIds.MicrosoftStore);
        Assert.Equal(ChocolateyOrchestrator.Id, ProviderIds.Chocolatey);
    }

    [Fact]
    public void RegistryCreatesProvidersLazilyAndOnlyOnce()
    {
        var created = 0;
        var registry = new ProviderRegistry();
        registry.Register("choco", () => { created++; return new ScriptedPackageProvider("choco"); });

        Assert.Equal(0, created);
        Assert.True(registry.Resolve("choco").IsSuccess);
        Assert.True(registry.Resolve("CHOCO").IsSuccess);
        Assert.Equal(1, created);
        Assert.False(registry.Register("choco", () => new ScriptedPackageProvider("choco")));
    }

    [Fact]
    public void RegistryReportsUnknownProvider()
    {
        var result = new ProviderRegistry().Resolve("pip");

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.ProviderUnavailable, result.ErrorCode);
    }

    [Fact]
    public async Task SearchMergesProvidersAndDeduplicates()
    {
        var registry = new ProviderRegistry();
        registry.Register("winget", () => new ScriptedPackageProvider("winget")
        {
            OnSearch = _ => Task.FromResult(OperationResults.Ok<IReadOnlyList<PackageSearchResult>>(
                [Hit("winget", "Git.Git"), Hit("winget", "git.git")]))
        });
        registry.Register("chocolatey", () => new ScriptedPackageProvider("chocolatey")
        {
            OnSearch = _ => Task.FromResult(OperationResults.Ok<IReadOnlyList<PackageSearchResult>>([Hit("chocolatey", "git")]))
        });

        var orchestrator = new MultiProviderOrchestrator(registry);
        var result = await orchestrator.SearchAsync("git");

        Assert.True(result.IsComplete);
        Assert.Equal(2, result.Items.Count); // winget dedupes its own case variants; chocolatey keeps its own id.
        Assert.Contains(result.Items, r => r.Identity.ProviderId == "chocolatey" && r.Identity.PackageId == "git");
    }

    [Fact]
    public async Task SearchReportsFailingProviderWithoutDroppingOthers()
    {
        var registry = new ProviderRegistry();
        registry.Register("winget", () => new ScriptedPackageProvider("winget")
        {
            OnSearch = _ => Task.FromResult(OperationResults.Fail<IReadOnlyList<PackageSearchResult>>(
                OperationErrorCode.CatalogError, "catálogo corrompido"))
        });
        registry.Register("chocolatey", () => new ScriptedPackageProvider("chocolatey")
        {
            OnSearch = _ => Task.FromResult(OperationResults.Ok<IReadOnlyList<PackageSearchResult>>([Hit("chocolatey", "7zip")]))
        });

        var result = await new MultiProviderOrchestrator(registry).SearchAsync("7zip");

        Assert.False(result.IsComplete);
        Assert.Single(result.Items);
        var failure = Assert.Single(result.Failures);
        Assert.Equal("winget", failure.ProviderId);
        Assert.Equal(OperationErrorCode.CatalogError, failure.Result.ErrorCode);
    }

    [Fact]
    public async Task SearchTimesOutSlowProviderPerProvider()
    {
        var registry = new ProviderRegistry();
        registry.Register("msstore", () => new ScriptedPackageProvider("msstore")
        {
            OnSearch = async token =>
            {
                await Task.Delay(Timeout.Infinite, token);
                return OperationResults.Ok<IReadOnlyList<PackageSearchResult>>([]);
            }
        });
        registry.Register("chocolatey", () => new ScriptedPackageProvider("chocolatey")
        {
            OnSearch = _ => Task.FromResult(OperationResults.Ok<IReadOnlyList<PackageSearchResult>>([Hit("chocolatey", "git")]))
        });

        var result = await new MultiProviderOrchestrator(registry)
            .SearchAsync("git", providerTimeout: TimeSpan.FromMilliseconds(50));

        Assert.Single(result.Items);
        var failure = Assert.Single(result.Failures);
        Assert.Equal("msstore", failure.ProviderId);
        Assert.Equal(OperationErrorCode.Timeout, failure.Result.ErrorCode);
    }

    [Fact]
    public async Task DisabledListingTimeoutLetsSlowProviderFinish()
    {
        var registry = new ProviderRegistry();
        registry.Register("msstore", () => new ScriptedPackageProvider("msstore")
        {
            OnSearch = async token =>
            {
                await Task.Delay(300, token);
                return OperationResults.Ok<IReadOnlyList<PackageSearchResult>>([Hit("msstore", "git")]);
            }
        });

        var result = await new MultiProviderOrchestrator(registry) { ListingTimeoutDisabled = () => true }
            .SearchAsync("git", providerTimeout: TimeSpan.FromMilliseconds(50));

        Assert.Single(result.Items);
        Assert.Empty(result.Failures);
    }

    [Fact]
    public async Task WaitsForInternetBeforeQueryingAndOutsideTheProviderTimeout()
    {
        var order = new List<string>();
        var registry = new ProviderRegistry();
        registry.Register("winget", () => new ScriptedPackageProvider("winget")
        {
            OnInstalled = _ =>
            {
                order.Add("query");
                return Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>([Installed("winget", "Git.Git")]));
            }
        });

        var result = await new MultiProviderOrchestrator(registry)
        {
            // A espera dura mais que o limite do provedor e não pode virar timeout.
            WaitForInternet = async _ => { await Task.Delay(200); order.Add("wait"); },
        }.GetInstalledAsync(TimeSpan.FromMilliseconds(100));

        Assert.Equal(["wait", "query"], order);
        Assert.Single(result.Items);
        Assert.Empty(result.Failures);
    }

    [Fact]
    public void DefaultListingTimeoutIsOneMinute() =>
        Assert.Equal(TimeSpan.FromMinutes(1), MultiProviderOrchestrator.DefaultProviderTimeout);

    [Fact]
    public async Task InstalledDeduplicatesSamePackageFromOneProvider()
    {
        var registry = new ProviderRegistry();
        registry.Register("winget", () => new ScriptedPackageProvider("winget")
        {
            OnInstalled = _ => Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>(
                [Installed("winget", "Git.Git"), Installed("winget", "Git.Git"), Installed("winget", "Notepad++.Notepad++")]))
        });

        var result = await new MultiProviderOrchestrator(registry).GetInstalledAsync();

        Assert.Equal(2, result.Items.Count);
    }

    [Fact]
    public async Task MutationsRunOneAtATimeAcrossProviders()
    {
        var active = 0;
        var peak = 0;
        Task<OperationResult> Work(InstallRequest _, CancellationToken __) => Track();

        async Task<OperationResult> Track()
        {
            var now = Interlocked.Increment(ref active);
            InterlockedMax(ref peak, now);
            await Task.Delay(20);
            Interlocked.Decrement(ref active);
            return OperationResult.Ok();
        }

        var registry = new ProviderRegistry();
        registry.Register("winget", () => new ScriptedPackageProvider("winget") { OnInstall = Work });
        registry.Register("chocolatey", () => new ScriptedPackageProvider("chocolatey") { OnInstall = Work });

        var orchestrator = new MultiProviderOrchestrator(registry);
        await Task.WhenAll(
            orchestrator.InstallAsync(new InstallRequest(new PackageIdentity("winget", "A")), null, default),
            orchestrator.InstallAsync(new InstallRequest(new PackageIdentity("chocolatey", "B")), null, default),
            orchestrator.InstallAsync(new InstallRequest(new PackageIdentity("winget", "C")), null, default));

        Assert.Equal(1, peak);
        Assert.Equal(3, orchestrator.History.Count);
    }

    [Fact]
    public async Task MutationForUnknownProviderFailsAndIsRecorded()
    {
        var orchestrator = new MultiProviderOrchestrator(new ProviderRegistry());

        var result = await orchestrator.UninstallAsync(new UninstallRequest(new PackageIdentity("pip", "requests")));

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.ProviderUnavailable, result.ErrorCode);
        var entry = Assert.Single(orchestrator.History.Snapshot());
        Assert.Equal("uninstall", entry.Action);
        Assert.Equal("pip", entry.ProviderId);
    }

    [Fact]
    public async Task ApplyBundleContinuesAfterFailureAndReportsEachEntry()
    {
        var installed = new List<string>();
        var registry = new ProviderRegistry();
        registry.Register("winget", () => new ScriptedPackageProvider("winget")
        {
            OnInstall = (request, _) =>
            {
                installed.Add(request.Identity.PackageId + "@" + (request.Version ?? "latest"));
                return Task.FromResult(request.Identity.PackageId == "Broken.App"
                    ? OperationResult.Fail(OperationErrorCode.PackageNotFound, "não encontrado")
                    : OperationResult.Ok());
            }
        });

        var bundle = new PackageBundle(
        [
            new BundleEntry("winget", "Git.Git", Version: "2.45.1"),
            new BundleEntry("winget", "Broken.App"),
            new BundleEntry("winget", "Notepad++.Notepad++", Version: "")
        ]);

        var results = await new MultiProviderOrchestrator(registry).ApplyBundleAsync(bundle);

        Assert.Equal(3, results.Count);
        Assert.Equal(["Git.Git@2.45.1", "Broken.App@latest", "Notepad++.Notepad++@latest"], installed);
        Assert.True(results[0].Result.IsSuccess);
        Assert.False(results[1].Result.IsSuccess);
        Assert.True(results[2].Result.IsSuccess);
    }

    [Fact]
    public async Task SnapshotBundleExportsInstalledPackagesAndRoundTripsThroughCodec()
    {
        var registry = new ProviderRegistry();
        registry.Register("winget", () => new ScriptedPackageProvider("winget")
        {
            OnInstalled = _ => Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>(
                [new InstalledPackage(new PackageIdentity("winget", "Git.Git"), "Git", "2.45.1")]))
        });

        var snapshot = await new MultiProviderOrchestrator(registry).SnapshotBundleAsync();
        using var stream = new MemoryStream();
        PackageBundleCodec.Write(stream, new PackageBundle(snapshot.Items), BundleFormat.UniGetUI);
        var parsed = PackageBundleCodec.Parse(stream.ToArray());

        var entry = Assert.Single(parsed.Value!.Entries);
        Assert.Equal(("winget", "Git.Git", "2.45.1"), (entry.ProviderId, entry.PackageId, entry.Version));
    }

    [Fact]
    public void HistoryKeepsOnlyTheMostRecentEntries()
    {
        var history = new OperationHistory(capacity: 2);
        var identity = new PackageIdentity("winget", "A");

        history.Add("install", identity, OperationResult.Ok());
        history.Add("install", identity, OperationResult.Ok());
        history.Add("upgrade", identity, OperationResult.Fail(OperationErrorCode.Unknown, "x"));

        var entries = history.Snapshot();
        Assert.Equal(2, entries.Count);
        Assert.Equal("upgrade", entries[1].Action);
        Assert.Equal(OperationStatus.Failed, entries[1].Status);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        do
        {
            current = Volatile.Read(ref target);
            if (value <= current)
                return;
        }
        while (Interlocked.CompareExchange(ref target, value, current) != current);
    }
}
