// Testes da instalação/atualização/desinstalação manual: o pedido que chega ao provedor.
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Gui.Features.Manual;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class ManualOperationsTests : IDisposable
{
    private readonly FakeProvider _provider = new();
    private readonly MultiProviderOrchestrator _orchestrator;

    public ManualOperationsTests()
    {
        var registry = new ProviderRegistry();
        registry.Register("fake", () => _provider);
        _orchestrator = new MultiProviderOrchestrator(registry);
        ManualOperations.Orchestrator = _orchestrator;
    }

    public void Dispose()
    {
        ManualOperations.Orchestrator = null;
        _orchestrator.Dispose();
    }

    private static PackageRow Row() =>
        PackageRow.FromInstalled(new InstalledPackage(new PackageIdentity("fake", "a", "winget"), "A", "1.0", "1.1"));

    [Fact]
    public async Task InstallKeepsTheChosenVersionAndUpdateDropsIt()
    {
        var options = new PackageInstallOptions(Version: "2.0", Silent: false);

        await ManualOperations.BuildCommandAsync(Row(), options, ManualOperationKind.Install);
        Assert.False(_provider.Update);
        Assert.Equal("2.0", _provider.Install!.Version);
        Assert.False(_provider.Install.Silent);

        await ManualOperations.BuildCommandAsync(Row(), options, ManualOperationKind.Update);
        Assert.True(_provider.Update);
        Assert.Null(_provider.Install.Version);
    }

    [Fact]
    public async Task UninstallSendsAnUninstallRequest()
    {
        var command = await ManualOperations.BuildCommandAsync(
            Row(), new PackageInstallOptions { RemoveData = true }, ManualOperationKind.Uninstall);

        Assert.Equal("cmd", command.Value);
        Assert.True(_provider.Uninstall!.RemoveData);
    }

    private sealed class FakeProvider : IPackageProvider, IPackageManualCommandProvider
    {
        public InstallRequest? Install { get; private set; }

        public UninstallRequest? Uninstall { get; private set; }

        public bool Update { get; private set; }

        public string ProviderId => "fake";

        public OperationResult<string> BuildInstallCommand(InstallRequest request, bool update)
        {
            (Install, Update) = (request, update);
            return OperationResults.Ok("cmd");
        }

        public OperationResult<string> BuildUninstallCommand(UninstallRequest request)
        {
            Uninstall = request;
            return OperationResults.Ok("cmd");
        }

        public Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(
            string query, int limit = 25, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetInstalledAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetUpgradesAsync(
            bool includeUnknown = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<OperationResult> InstallAsync(
            InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<OperationResult> UpgradeAsync(
            InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<OperationResult> UninstallAsync(
            UninstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
