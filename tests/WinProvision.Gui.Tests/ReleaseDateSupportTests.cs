// Testes da tabela de compatibilidade de data de lançamento (BLOCO-123).
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Contracts.Settings;
using WinProvision.Engine.Base.PowerShell;
using WinProvision.Gui.Features.Settings;
using WinProvision.Orchestration;
using WinProvision.Providers.WinGet.Orchestrator;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class ReleaseDateSupportTests
{
    [Fact]
    public void WinGetEPowerShellDeclaramACapacidade()
    {
        Assert.True(typeof(IPackageReleaseDateSupport).IsAssignableFrom(typeof(WinGetOrchestrator)));
        Assert.True(typeof(IPackageReleaseDateSupport).IsAssignableFrom(typeof(PowerShellModuleOrchestrator)));
    }

    [Theory]
    [InlineData(ReleaseDateSupport.Yes, "Informa a data de lançamento")]
    [InlineData(ReleaseDateSupport.Partial, "Informa só para alguns pacotes")]
    [InlineData(ReleaseDateSupport.No, "Não informa a data; a idade mínima não se aplica")]
    public void StatusText(ReleaseDateSupport support, string expected) =>
        Assert.Equal(expected, new ReleaseDateSupportRow("X", support).StatusText);

    internal sealed class FakeEngines(Dictionary<string, ReleaseDateSupport> support) : IEngineManagement
    {
        public IReadOnlyList<string> KnownProviders => [.. support.Keys];

        public ReleaseDateSupport GetReleaseDateSupport(string providerId) => support[providerId];

        public Task<OperationResult<bool>> CheckHealthAsync(string providerId, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(true));

        public Task<OperationResult> RepairAsync(string providerId, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult<IReadOnlyList<PackageSource>>> GetSourcesAsync(string providerId, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<PackageSource>>([]));

        public Task<ManagerExecutableInfo> GetInfoAsync(string providerId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ManagerExecutableInfo(null, string.Empty));

        public Task<OperationResult> AddSourceAsync(string providerId, string name, string url, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult> RemoveSourceAsync(string providerId, string name, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());
    }
}
