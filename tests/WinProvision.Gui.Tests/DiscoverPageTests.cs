using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Gui.Features.Discover;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shell;
using WinProvision.Orchestration;
using WinProvision.Platform.Icons;
using Xunit;

namespace WinProvision.Gui.Tests;

/// <summary>Busca, instalação e busca global da página Descobrir, com provedores falsos (BLOCO-32c).</summary>
public sealed class DiscoverPageTests : IDisposable
{
    private readonly string _iconRoot = Path.Combine(Path.GetTempPath(), "wp-discover-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_iconRoot))
            Directory.Delete(_iconRoot, recursive: true);
    }

    [Fact]
    public void StoreExeRowWinsOverWinGetMsstoreRowWithTheSameId()
    {
        static PackageRow Row(string provider, string id, string? source) =>
            PackageRow.FromSearch(new PackageSearchResult(new PackageIdentity(provider, id, source), "ChatGPT", ""));

        var rows = new[]
        {
            Row("winget", "9PLM9XGG6VKS", "msstore"),
            Row("winget", "OpenAI.ChatGPT", "winget"),
            Row(ProviderIds.MicrosoftStore, "9PLM9XGG6VKS", null),
            Row("winget", "9NT1R1C2HH7J", "msstore"),
        };

        var result = DiscoverPackagesService.WithoutDuplicatedStoreRows(rows);

        Assert.Equal(3, result.Count);
        Assert.DoesNotContain(result, r => r.Identity.ProviderId == "winget" && r.Identity.PackageId == "9PLM9XGG6VKS");
        Assert.Contains(result, r => r.Identity.PackageId == "9NT1R1C2HH7J"); // fallback: o store.exe não o devolveu
    }

    [Fact]
    public async Task EmptyQueryReturnsNothingWithoutQueryingProviders()
    {
        var provider = new FakeProvider("fake");
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new DiscoverPackagesService(orchestrator, new BoundedIconCache(_iconRoot));

        var rows = await service.SearchAsync("   ", CancellationToken.None);

        Assert.Empty(rows);
        Assert.Equal(0, provider.SearchCalls);
    }

    [Fact]
    public async Task SearchMapsProviderResultsToRows()
    {
        var provider = new FakeProvider("fake")
        {
            SearchResults = [new PackageSearchResult(new PackageIdentity("fake", "pkg.one", "winget"), "Pacote Um", "1.0")],
        };
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new DiscoverPackagesService(orchestrator, new BoundedIconCache(_iconRoot));

        var rows = await service.SearchAsync("pacote", CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal("Pacote Um", row.Name);
        Assert.Equal("pkg.one", row.Id);
        Assert.Equal("winget", row.Source.Name);
        Assert.Equal("fake|winget|pkg.one", row.RowKey);
        Assert.Null(row.IconPath);
    }

    [Fact]
    public async Task SearchThrowsWhenEveryProviderFails()
    {
        var provider = new FakeProvider("fake")
        {
            SearchOverride = OperationResults.Fail<IReadOnlyList<PackageSearchResult>>(
                OperationErrorCode.ProviderUnavailable, "fonte indisponível"),
        };
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new DiscoverPackagesService(orchestrator, new BoundedIconCache(_iconRoot));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.SearchAsync("qualquer", CancellationToken.None));

        Assert.Contains("fake", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchAttachesIconPathFromCacheWhenPresent()
    {
        var provider = new FakeProvider("fake")
        {
            SearchResults = [new PackageSearchResult(new PackageIdentity("fake", "pkg.one", "winget"), "Pacote Um", "1.0")],
        };
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var cache = new BoundedIconCache(_iconRoot);
        var stored = await cache.StoreAsync("fake|winget|pkg.one", new MemoryStream(new byte[] { 1, 2, 3 }));
        Assert.True(stored.IsSuccess);
        var service = new DiscoverPackagesService(orchestrator, cache);

        var row = Assert.Single(await service.SearchAsync("pacote", CancellationToken.None));

        Assert.NotNull(row.IconPath);
        Assert.True(File.Exists(row.IconPath));
    }

    [Fact]
    public async Task SearchDeliversProvidersOneAtATimeInRelevanceOrder()
    {
        var registry = new ProviderRegistry();
        foreach (var id in new[] { "chocolatey", "msstore", "winget" })
        {
            var provider = new FakeProvider(id)
            {
                SearchResults = [new PackageSearchResult(new PackageIdentity(id, "pkg"), id, "1.0")],
            };
            registry.Register(id, () => provider);
        }

        using var orchestrator = new MultiProviderOrchestrator(registry);
        var service = new DiscoverPackagesService(orchestrator, new BoundedIconCache(_iconRoot));

        var batches = new List<string[]>();
        await foreach (var rows in service.SearchByPriorityAsync("pkg", CancellationToken.None))
            batches.Add(rows.Select(row => row.Name).ToArray());

        Assert.Equal(3, batches.Count);
        Assert.Equal(["winget"], batches[0]);
        Assert.Equal(["winget", "msstore", "chocolatey"], batches[2]);
    }

    [Fact]
    public async Task InstallSelectionRunsEachPackageInOrder()
    {
        var provider = new FakeProvider("fake");
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new DiscoverPackagesService(orchestrator, new BoundedIconCache(_iconRoot));
        var packages = new List<PackageRow>
        {
            new(new PackageIdentity("fake", "a", "winget"), "A", "1"),
            new(new PackageIdentity("fake", "b", "winget"), "B", "1"),
        };

        var outcomes = await service.InstallAsync(packages, CancellationToken.None);

        Assert.Equal(["a", "b"], provider.Installs.Select(request => request.Identity.PackageId));
        Assert.Equal(2, outcomes.Count);
        Assert.All(outcomes, outcome => Assert.True(outcome.Result.IsSuccess));
    }

    [Fact]
    public void SearchBoxBelongsToTheCurrentPage()
    {
        using var orchestrator = new MultiProviderOrchestrator(new ProviderRegistry());
        var viewModel = new MainWindowViewModel(orchestrator);
        var discover = new RecordingSearchPage("Descobrir");
        var updates = new RecordingSearchPage("Atualizações");
        viewModel.RegisterSearchPage(NavKeys.Discover, discover);
        viewModel.RegisterSearchPage(NavKeys.Updates, updates);

        viewModel.GlobalQueryText = "7zip";
        viewModel.Navigate(NavKeys.Updates);
        Assert.Equal("", viewModel.GlobalQueryText);
        Assert.Equal("Atualizações", viewModel.GlobalSearchPlaceholder);

        viewModel.GlobalQueryText = "git";
        viewModel.SubmitGlobalSearch();
        Assert.Equal(NavKeys.Updates, viewModel.SelectedNav.Key);
        Assert.Equal(["git"], updates.Submitted);
        Assert.Empty(discover.Submitted);

        viewModel.Navigate(NavKeys.Discover);
        Assert.Equal("7zip", viewModel.GlobalQueryText);

        viewModel.Navigate(NavKeys.Logs);
        Assert.False(viewModel.GlobalSearchEnabled);
    }

    private static ProviderRegistry RegistryWith(IPackageProvider provider)
    {
        var registry = new ProviderRegistry();
        registry.Register(provider.ProviderId, () => provider);
        return registry;
    }

    private sealed class RecordingSearchPage(string placeholder) : ISearchBoxPage
    {
        public List<string> Submitted { get; } = [];

        public string SearchBoxPlaceholder => placeholder;

        public string SearchQuery { get; set; } = "";

        public event Action? SearchQueryChanged { add { } remove { } }

        public void SubmitSearch() => Submitted.Add(SearchQuery);
    }

    private sealed class FakeProvider(string providerId) : IPackageProvider
    {
        public string ProviderId { get; } = providerId;

        public List<PackageSearchResult> SearchResults { get; init; } = [];

        public OperationResult<IReadOnlyList<PackageSearchResult>>? SearchOverride { get; init; }

        public int SearchCalls { get; private set; }

        public List<InstallRequest> Installs { get; } = [];

        public Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(true));

        public Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(
            string query,
            int limit = 25,
            CancellationToken cancellationToken = default)
        {
            SearchCalls++;
            return Task.FromResult(SearchOverride ?? OperationResults.Ok<IReadOnlyList<PackageSearchResult>>(SearchResults));
        }

        public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetInstalledAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>([]));

        public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetUpgradesAsync(
            bool includeUnknown = false,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>([]));

        public Task<OperationResult> InstallAsync(
            InstallRequest request,
            IProgress<OperationProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Installs.Add(request);
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> UpgradeAsync(
            InstallRequest request,
            IProgress<OperationProgress>? progress = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult> UninstallAsync(
            UninstallRequest request,
            IProgress<OperationProgress>? progress = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());
    }
}
