// Testes das opções de instalação, da página Coleções e dos diálogos de dados (BLOCO-34), com provedor falso.
using WinProvision.Core.Storage;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Gui.Features.Bundles;
using WinProvision.Gui.Features.Discover;
using WinProvision.Gui.Features.Updates;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;
using WinProvision.Platform.Icons;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class BundlesAndOptionsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-bundles-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void OptionsMapToInstallRequestAndDropBlankFields()
    {
        var row = new PackageRow(new PackageIdentity("fake", "a", "winget"), "A", "1");
        var options = new PackageInstallOptions("  1.2  ", PackageScope.Machine, Silent: false, Force: true, CustomArguments: " --x ");

        var request = options.ToInstallRequest(row);

        Assert.Equal("1.2", request.Version);
        Assert.Equal(PackageScope.Machine, request.Scope);
        Assert.False(request.Silent);
        Assert.True(request.Force);
        Assert.Equal("--x", request.CustomArguments);

        var blank = PackageInstallOptions.Default.ToInstallRequest(row);
        Assert.Null(blank.Version);
        Assert.Null(blank.CustomArguments);
        Assert.True(blank.Silent, "o padrão segue o motor, que instala em silêncio");
    }

    [Fact]
    public async Task DiscoverInstallPassesChosenOptionsToProvider()
    {
        var provider = new FakeProvider("fake");
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new DiscoverPackagesService(orchestrator, new BoundedIconCache(_root));
        var row = new PackageRow(new PackageIdentity("fake", "a", "winget"), "A", "1");

        var outcome = await service.InstallAsync(row, new PackageInstallOptions("2.0", Force: true), CancellationToken.None);

        var sent = Assert.Single(provider.Installs);
        Assert.Equal("2.0", sent.Version);
        Assert.True(sent.Force);
        Assert.True(outcome.Result.IsSuccess);
    }

    [Fact]
    public async Task UpdateWithOptionsIgnoresExactVersion()
    {
        var provider = new FakeProvider("fake");
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new UpdatesPackagesService(orchestrator, new IgnoredUpdatesStore(Path.Combine(_root, "i.json")), new BoundedIconCache(_root));
        var row = new PackageRow(new PackageIdentity("fake", "a", "winget"), "A", "1", "1.1");

        await service.UpgradeAsync(row, new PackageInstallOptions("9.9", Silent: false), CancellationToken.None);

        var sent = Assert.Single(provider.Upgrades);
        Assert.Null(sent.Version);
        Assert.False(sent.Silent);
    }

    [Fact]
    public void BundleRoundTripKeepsPackagesAndNames()
    {
        var rows = new List<PackageRow>
        {
            new(new PackageIdentity("winget", "Git.Git", "winget"), "Git", "2.45"),
            new(new PackageIdentity("chocolatey", "7zip", "community"), "7-Zip", "24.0"),
        };
        var (bytes, skipped) = BundlesService.Serialize(rows, Engine.Base.Bundles.BundleFormat.UniGetUI);
        var service = new BundlesService(new MultiProviderOrchestrator(new ProviderRegistry()));

        var result = service.Load(bytes);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(0, skipped);
        Assert.Equal(["Git.Git", "7zip"], service.Rows.Select(row => row.Id));
        Assert.Equal("7-Zip", service.Rows[1].Name);
    }

    [Fact]
    public void WingetFormatReportsEntriesItCannotRepresent()
    {
        var rows = new List<PackageRow>
        {
            new(new PackageIdentity("winget", "Git.Git", "winget"), "Git", "2.45"),
            new(new PackageIdentity("chocolatey", "7zip", "community"), "7-Zip", "24.0"),
        };

        var (_, skipped) = BundlesService.Serialize(rows, Engine.Base.Bundles.BundleFormat.Winget);

        Assert.Equal(1, skipped);
    }

    [Fact]
    public void LoadRejectsInvalidJsonAndOversizedFiles()
    {
        var service = new BundlesService(new MultiProviderOrchestrator(new ProviderRegistry()));

        Assert.False(service.Load("{ não é json"u8.ToArray()).IsSuccess);

        var oversized = new byte[BundlesService.MaxBundleBytes + 1];
        var rejected = service.Load(oversized);
        Assert.False(rejected.IsSuccess);
        Assert.Contains("16 MB", rejected.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyInstallsInOrderAndMapsEachResultToItsRow()
    {
        var provider = new FakeProvider("fake") { FailIds = ["b"] };
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new BundlesService(orchestrator);
        var rows = new List<PackageRow>
        {
            new(new PackageIdentity("fake", "a", "winget"), "A", "1"),
            new(new PackageIdentity("fake", "b", "winget"), "B", "1"),
            new(new PackageIdentity("fake", "c", "winget"), "C", "1"),
        };

        var outcomes = await service.ApplyAsync(rows, CancellationToken.None);

        Assert.Equal(["a", "b", "c"], provider.Installs.Select(request => request.Identity.PackageId));
        Assert.Equal(["a", "b", "c"], outcomes.Select(outcome => outcome.Package.Id));
        Assert.False(outcomes[1].Result.IsSuccess);
        Assert.True(outcomes[2].Result.IsSuccess);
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

        public HashSet<string> FailIds { get; init; } = [];

        public List<InstallRequest> Installs { get; } = [];

        public List<InstallRequest> Upgrades { get; } = [];

        public Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(true));

        public Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(string query, int limit = 25, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<PackageSearchResult>>([]));

        public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetInstalledAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>([]));

        public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetUpgradesAsync(bool includeUnknown = false, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>([]));

        public Task<OperationResult> InstallAsync(InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            Installs.Add(request);
            return Task.FromResult(FailIds.Contains(request.Identity.PackageId)
                ? OperationResult.Fail(OperationErrorCode.ProviderUnavailable, "falhou de propósito")
                : OperationResult.Ok());
        }

        public Task<OperationResult> UpgradeAsync(InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            Upgrades.Add(request);
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> UninstallAsync(UninstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());
    }
}
