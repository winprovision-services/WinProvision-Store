// Testes das páginas Atualizações e Instalados, do store de ignorados e da exportação CSV (BLOCO-33).
using WinProvision.Core.Storage;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Gui.Features.Installed;
using WinProvision.Gui.Features.Updates;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shell;
using WinProvision.Orchestration;
using WinProvision.Platform.Icons;
using WinProvision.Platform.Settings;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class UpdatesInstalledTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-updates-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task UpdatesLoadMapsUpgradesAndReportsCount()
    {
        var provider = new FakeProvider("fake")
        {
            Upgrades = [new InstalledPackage(new PackageIdentity("fake", "a", "winget"), "A", "1.0", "1.1")],
        };
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var store = new IgnoredUpdatesStore(Path.Combine(_root, "ignored.json"));
        var service = new UpdatesPackagesService(orchestrator, store, new BoundedIconCache(_root));
        int? reported = null;
        service.CountChanged += count => reported = count;

        var rows = await service.LoadAsync(CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal("1.1", row.NewVersion);
        Assert.Equal(1, reported);
    }

    [Fact]
    public async Task IgnoredVersionIsHiddenButNewerVersionReappears()
    {
        var provider = new FakeProvider("fake")
        {
            Upgrades = [new InstalledPackage(new PackageIdentity("fake", "a", "winget"), "A", "1.0", "1.1")],
        };
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var store = new IgnoredUpdatesStore(Path.Combine(_root, "ignored.json"));
        var service = new UpdatesPackagesService(orchestrator, store, new BoundedIconCache(_root));
        var first = Assert.Single(await service.LoadAsync(CancellationToken.None));

        service.Ignored.SkipVersion(first);
        Assert.Empty(await service.LoadAsync(CancellationToken.None));

        provider.Upgrades = [new InstalledPackage(new PackageIdentity("fake", "a", "winget"), "A", "1.0", "1.2")];
        Assert.Single(await service.LoadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task UpdatesLoadThrowsWhenEveryProviderFails()
    {
        var provider = new FakeProvider("fake")
        {
            UpgradesOverride = OperationResults.Fail<IReadOnlyList<InstalledPackage>>(
                OperationErrorCode.ProviderUnavailable, "fonte fora do ar"),
        };
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new UpdatesPackagesService(orchestrator, new IgnoredUpdatesStore(Path.Combine(_root, "i.json")), new BoundedIconCache(_root));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.LoadAsync(CancellationToken.None));

        Assert.Contains("fake", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpgradeInvokesProviderForEachRow()
    {
        var provider = new FakeProvider("fake");
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new UpdatesPackagesService(orchestrator, new IgnoredUpdatesStore(Path.Combine(_root, "i.json")), new BoundedIconCache(_root));
        var rows = new List<PackageRow>
        {
            new(new PackageIdentity("fake", "a", "winget"), "A", "1.0", "1.1"),
            new(new PackageIdentity("fake", "b", "winget"), "B", "1.0", "1.1"),
        };

        var outcomes = await service.UpgradeAsync(rows, CancellationToken.None);

        Assert.Equal(["a", "b"], provider.Upgrades2.Select(request => request.Identity.PackageId));
        Assert.All(outcomes, outcome => Assert.True(outcome.Result.IsSuccess));
    }

    [Fact]
    public async Task InstalledLoadListsPackagesFromProviders()
    {
        var provider = new FakeProvider("fake")
        {
            Installed = [new InstalledPackage(new PackageIdentity("fake", "x", "winget"), "X", "2.0")],
        };
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new InstalledPackagesService(orchestrator, new BoundedIconCache(_root));

        var row = Assert.Single(await service.LoadAsync(CancellationToken.None));

        Assert.Equal("X", row.Name);
        Assert.Equal("2.0", row.Version);
    }

    [Fact]
    public async Task UninstallInvokesProviderForEachRow()
    {
        var provider = new FakeProvider("fake");
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new InstalledPackagesService(orchestrator, new BoundedIconCache(_root));
        var rows = new List<PackageRow> { new(new PackageIdentity("fake", "x", "winget"), "X", "2.0") };

        var outcomes = await service.UninstallAsync(rows, CancellationToken.None);

        Assert.Equal(["x"], provider.Uninstalls.Select(request => request.Identity.PackageId));
        Assert.True(Assert.Single(outcomes).Result.IsSuccess);
    }

    [Fact]
    public async Task UninstallThenReinstallRemovesFirstAndClearsTheRowMark()
    {
        var provider = new FakeProvider("fake");
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new InstalledPackagesService(orchestrator, new BoundedIconCache(_root));
        var row = new PackageRow(new PackageIdentity("fake", "x", "winget"), "X", "2.0");

        var outcomes = await service.UninstallThenReinstallAsync(row, CancellationToken.None);

        Assert.True(Assert.Single(outcomes).Result.IsSuccess);
        Assert.Single(provider.Uninstalls);
        Assert.Equal(PackageRowState.Idle, row.State);
    }

    [Fact]
    public void AddingToTheBundleDoesNotRepeatPackages()
    {
        using var orchestrator = new MultiProviderOrchestrator(new ProviderRegistry());
        var service = new WinProvision.Gui.Features.Bundles.BundlesService(orchestrator);
        var row = new PackageRow(new PackageIdentity("fake", "x", "winget"), "X", "2.0");

        service.Add([row]);
        service.Add([row]);

        Assert.Single(service.Rows);
    }

    [Fact]
    public void IgnoredStoreRoundTripsThroughDisk()
    {
        var path = Path.Combine(_root, "ignored.json");
        var row = new PackageRow(new PackageIdentity("fake", "a", "winget"), "A", "1.0", "1.1");

        new IgnoredUpdatesStore(path).Ignore([row]);
        var reloaded = new IgnoredUpdatesStore(path);

        Assert.True(reloaded.IsIgnored(row));
    }

    [Fact]
    public void IgnoreHidesEveryVersionAndRemoveRestoresThem()
    {
        var store = new IgnoredUpdatesStore(Path.Combine(_root, "ignored.json"));
        store.Ignore([Update("1.1")]);

        Assert.True(store.IsIgnored(Update("9.0")));
        store.Remove(Assert.Single(store.Entries).Key);
        Assert.False(store.IsIgnored(Update("1.1")));
    }

    [Fact]
    public void PauseExpiresAfterTheChosenDays()
    {
        var path = Path.Combine(_root, "ignored.json");
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        new IgnoredUpdatesStore(path, new FixedClock(start)).Pause(Update("1.1"), 3);

        Assert.True(new IgnoredUpdatesStore(path, new FixedClock(start)).IsIgnored(Update("1.1")));
        Assert.False(new IgnoredUpdatesStore(path, new FixedClock(start.AddDays(3))).IsIgnored(Update("1.1")));
    }

    [Fact]
    public void IgnoredStoreMigratesTheOldKeyFormat()
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, "ignored.json");
        File.WriteAllText(path, """{ "Keys": ["fake|winget|a@1.1"] }""");
        var store = new IgnoredUpdatesStore(path);

        Assert.True(store.IsIgnored(Update("1.1")));
        Assert.False(store.IsIgnored(Update("1.2")));
    }

    [Fact]
    public async Task AutoInstallRunsOnceAndOnlyWhenEnabled()
    {
        Directory.CreateDirectory(_root);
        var installs = 0;
        var settings = new JsonSettingsStore(Path.Combine(_root, "settings.json"));
        var installer = new UpdatesAutoInstaller(settings, _ => { installs++; return Task.CompletedTask; }, () => false);

        await installer.HandleAsync([Update("1.1")]);
        Assert.Equal(0, installs);

        var config = (await settings.LoadAsync()).Value!;
        await settings.SaveAsync(config with { AutoUpdate = config.AutoUpdate with { Enabled = true } });
        await installer.HandleAsync([Update("1.1")]);
        await installer.HandleAsync([Update("1.1")]);

        Assert.Equal(1, installs);

        await installer.HandleAsync([Update("1.2")]);
        Assert.Equal(2, installs);
    }

    [Fact]
    public async Task UpgradeMarksQueuedRowsAndClearsTheMarkAfterwards()
    {
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(new FakeProvider("fake")));
        var service = new UpdatesPackagesService(orchestrator, new IgnoredUpdatesStore(Path.Combine(_root, "i.json")), new BoundedIconCache(_root));
        var row = Update("1.1");
        var states = new List<PackageRowState>();
        row.StateChanged += (_, _) => states.Add(row.State);

        await service.UpgradeAsync([row], CancellationToken.None);

        Assert.Equal([PackageRowState.Queued, PackageRowState.Processing, PackageRowState.Idle], states);
        Assert.False(service.IsBusy);
        Assert.Null(await service.GetInstallLocationAsync(row));
    }

    private static PackageRow Update(string newVersion) =>
        new(new PackageIdentity("fake", "a", "winget"), "A", "1.0", newVersion);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    [Fact]
    public void IgnoredStoreStartsEmptyWhenFileIsCorrupt()
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, "ignored.json");
        File.WriteAllText(path, "{ isto não é json");
        var row = new PackageRow(new PackageIdentity("fake", "a", "winget"), "A", "1.0", "1.1");

        var store = new IgnoredUpdatesStore(path);

        Assert.False(store.IsIgnored(row));
    }

    [Fact]
    public void CsvEscapesSeparatorsQuotesAndNeutralisesFormulas()
    {
        var rows = new List<PackageRow>
        {
            new(new PackageIdentity("fake", "a,b", "winget"), "Ferramenta \"Pro\"", "1.0"),
            new(new PackageIdentity("fake", "c", "winget"), "=CMD|' /C calc'!A0", "2.0"),
        };

        var csv = PackageCsvWriter.Build(rows);

        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Nome,ID,Versão,Nova versão,Fonte,Provedor", lines[0]);
        Assert.Equal("\"Ferramenta \"\"Pro\"\"\",\"a,b\",1.0,,winget,fake", lines[1]);
        Assert.StartsWith("'=CMD", lines[2], StringComparison.Ordinal);
    }

    [Fact]
    public void NavigationExposesUpdatesBadgeAndSelectionWithoutOpeningWindow()
    {
        using var orchestrator = new MultiProviderOrchestrator(new ProviderRegistry());
        var viewModel = new MainWindowViewModel(orchestrator);

        viewModel.SetUpdatesCount(7);
        var updates = viewModel.NavItems.First(item => item.Key == "Updates");
        viewModel.SelectedNav = updates;

        Assert.Equal(7, updates.BadgeCount);
        Assert.True(updates.HasBadge);
        Assert.Equal("7", updates.BadgeText);
        Assert.True(viewModel.IsUpdatesSelected);
        Assert.False(viewModel.IsPlaceholderSelected);
    }

    private static ProviderRegistry RegistryWith(IPackageProvider provider)
    {
        var registry = new ProviderRegistry();
        registry.Register(provider.ProviderId, () => provider);
        return registry;
    }

    private sealed class FakeProvider(string providerId) : IPackageProvider
    {
        public string ProviderId { get; } = providerId;

        public List<InstalledPackage> Upgrades { get; set; } = [];

        public OperationResult<IReadOnlyList<InstalledPackage>>? UpgradesOverride { get; init; }

        public List<InstalledPackage> Installed { get; set; } = [];

        public List<InstallRequest> Upgrades2 { get; } = [];

        public List<UninstallRequest> Uninstalls { get; } = [];

        public Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(true));

        public Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(
            string query,
            int limit = 25,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<PackageSearchResult>>([]));

        public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetInstalledAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>(Installed));

        public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetUpgradesAsync(
            bool includeUnknown = false,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(UpgradesOverride ?? OperationResults.Ok<IReadOnlyList<InstalledPackage>>(Upgrades));

        public Task<OperationResult> InstallAsync(
            InstallRequest request,
            IProgress<OperationProgress>? progress = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult> UpgradeAsync(
            InstallRequest request,
            IProgress<OperationProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Upgrades2.Add(request);
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> UninstallAsync(
            UninstallRequest request,
            IProgress<OperationProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Uninstalls.Add(request);
            return Task.FromResult(OperationResult.Ok());
        }
    }
}
