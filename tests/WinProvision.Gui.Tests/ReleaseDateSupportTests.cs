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

    [Fact]
    public async Task ManagersViewModel_GravaELeAIdadeMinimaDoGerenciador()
    {
        var root = Path.Combine(Path.GetTempPath(), "wp-mgrage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var store = new WinProvision.Platform.Settings.JsonSettingsStore(Path.Combine(root, "settings.json"));
            await store.SaveAsync(new WinProvision.Contracts.Settings.AppSettings());
            var model = new WinProvision.Gui.Features.Managers.ManagersViewModel(
                new FakeEngines(new Dictionary<string, ReleaseDateSupport> { ["winget"] = ReleaseDateSupport.Partial }), settings: store);

            Assert.Null(await model.SetMinimumUpdateAgeAsync("winget", "custom", "12"));
            Assert.Equal(("custom", "12"), await model.GetMinimumUpdateAgeAsync("winget"));
            Assert.Equal(12, (await store.LoadAsync()).Value!.Packages.ResolveMinimumUpdateAgeDays("winget"));

            Assert.Null(await model.SetMinimumUpdateAgeAsync("winget", "3", "ignorado"));
            Assert.Equal(("3", ""), await model.GetMinimumUpdateAgeAsync("winget"));

            Assert.Null(await model.SetMinimumUpdateAgeAsync("winget", "", null));
            Assert.Equal(("", ""), await model.GetMinimumUpdateAgeAsync("winget"));
            Assert.Empty((await store.LoadAsync()).Value!.Packages.ManagerMinimumUpdateAge);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("custom", "abc")]
    [InlineData("custom", "400")]
    [InlineData("custom", "-1")]
    [InlineData("42", null)]
    public async Task ManagersViewModel_RecusaValoresInvalidosSemGravar(string age, string? days)
    {
        var root = Path.Combine(Path.GetTempPath(), "wp-mgrage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var store = new WinProvision.Platform.Settings.JsonSettingsStore(Path.Combine(root, "settings.json"));
            await store.SaveAsync(new WinProvision.Contracts.Settings.AppSettings());
            var model = new WinProvision.Gui.Features.Managers.ManagersViewModel(
                new FakeEngines(new Dictionary<string, ReleaseDateSupport> { ["winget"] = ReleaseDateSupport.Partial }), settings: store);

            Assert.NotNull(await model.SetMinimumUpdateAgeAsync("winget", age, days));
            Assert.Empty((await store.LoadAsync()).Value!.Packages.ManagerMinimumUpdateAge);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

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
